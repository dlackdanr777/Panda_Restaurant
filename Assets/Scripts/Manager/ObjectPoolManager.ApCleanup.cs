#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

// Observes the actual objects handed to the AP pool; it does not claim that
// unregistered or unsupported pool groups have been covered.
public partial class ObjectPoolManager
{
    private sealed class ApCleanupEntry
    {
        internal Component Component;
        internal GameObject Root;
        internal Action CancelCallbacks;
        internal readonly Dictionary<int, GameObject> GameObjects = new Dictionary<int, GameObject>();
        internal readonly HashSet<int> ComponentIds = new HashSet<int>();
        internal readonly Dictionary<int, Component> Components = new Dictionary<int, Component>();
    }

    private static readonly Dictionary<int, ApCleanupEntry> apCleanupEntries = new Dictionary<int, ApCleanupEntry>();
    private static bool apCleanupUncertain, apTrackedCleanupRequested, apTrackedCleanupRequestCompleted;

    // Called immediately after Instantiate returns, before registration or
    // activation. Captures every existing child so reparenting cannot hide it.
    // The caller must also preserve its own creation uncertainty on failure.
    internal static bool ApTrackOwnedObject(Component component, GameObject target, Action cancelCallbacks)
    {
        if (apTrackedCleanupRequested || apCleanupUncertain || apOwnership == null
            || !ApOwnerIsRunning(apOwnershipOwner) || component == null || target == null
            || component.gameObject != target || cancelCallbacks == null)
        { apCleanupUncertain = true; return false; }
        try
        {
            int componentId = component.GetInstanceID();
            if (componentId == 0 || apCleanupEntries.ContainsKey(componentId))
            { apCleanupUncertain = true; return false; }
            var entry = new ApCleanupEntry { Component = component, Root = target, CancelCallbacks = cancelCallbacks };
            foreach (var transform in target.GetComponentsInChildren<Transform>(true))
            {
                if (transform == null || transform.gameObject == null || !transform.gameObject.scene.IsValid())
                { apCleanupUncertain = true; return false; }
                entry.GameObjects.Add(transform.gameObject.GetInstanceID(), transform.gameObject);
            }
            foreach (var part in target.GetComponentsInChildren<Component>(true))
            {
                if (part == null || !entry.ComponentIds.Add(part.GetInstanceID()))
                { apCleanupUncertain = true; return false; }
                entry.Components.Add(part.GetInstanceID(), part);
            }
            if (!entry.ComponentIds.Contains(componentId) || !entry.GameObjects.ContainsKey(target.GetInstanceID()))
            { apCleanupUncertain = true; return false; }
            apCleanupEntries.Add(componentId, entry);
            return true;
        }
        catch (Exception) { apCleanupUncertain = true; return false; }
    }

    // Instantiated roots can acquire children or components later. Destroying a
    // recorded parent would also destroy those descendants and invoke their
    // callbacks, so never infer their ownership from the parent relationship.
    // A known child may have been reparented between tracked roots; compare
    // against the complete registry, not just the entry for this one root.
    private static bool ApTrackedDestructionHierarchyIsKnown(GameObject target)
    {
        if (target == null) return true;
        try
        {
            foreach (var child in target.GetComponentsInChildren<Transform>(true))
                if (child == null || child.gameObject == null || !apCleanupEntries.Values.Any(e =>
                    e.GameObjects.TryGetValue(child.gameObject.GetInstanceID(), out var recorded)
                    && ReferenceEquals(recorded, child.gameObject)))
                    return false;
            foreach (var component in target.GetComponentsInChildren<Component>(true))
                if (component == null || !apCleanupEntries.Values.Any(e =>
                    e.Components.TryGetValue(component.GetInstanceID(), out var recorded)
                    && ReferenceEquals(recorded, component))) return false;
            return true;
        }
        catch (Exception) { return false; }
    }

    // Stop has invalidated the leases before this is called. Only references
    // belonging to this registry are detached; unrelated pool entries remain
    // in order. This does not clear scene-owned lists or prove destruction.
    private static bool TryDetachApActorAndGarbagePoolReferences(string owner)
    {
        if (!ApOwnerIsIntact(owner) || !string.Equals(owner, apOwnershipOwner, StringComparison.Ordinal)) return false;
        try
        {
            // Do not infer ownership merely from a queue or parent. Each live
            // candidate must have the exact cleanup record captured at creation.
            foreach (var actor in apOwnedActors)
                if (actor == null || !apCleanupEntries.TryGetValue(actor.GetInstanceID(), out var entry)
                    || !ReferenceEquals(entry.Component, actor)) return false;
            foreach (var garbage in apOwnedGarbage)
                if (garbage == null || !apCleanupEntries.TryGetValue(garbage.GetInstanceID(), out var entry)
                    || !ReferenceEquals(entry.Component, garbage)) return false;

            var normal = new Queue<NormalCustomer>(_normalCustomerPool.Where(item => !apOwnedActors.Contains(item)));
            var special = new Queue<SpecialCustomer>(_specialCustomerPool.Where(item => !apOwnedActors.Contains(item)));
            var gatecrasher = new Queue<GatecrasherCustomer>(_gatecrasherCustomerPool.Where(item => !apOwnedActors.Contains(item)));
            var staff = new Queue<Staff>[_staffPools.Length];
            for (int i = 0; i < _staffPools.Length; ++i)
                if (_staffPools[i] != null)
                    staff[i] = new Queue<Staff>(_staffPools[i].Where(item => !apOwnedActors.Contains(item)));
            var garbageQueue = new Queue<PointerDownSpriteRenderer>(_garbagePool.Where(item => !apOwnedGarbage.Contains(item)));
            var garbageEnabled = _enabledGarbagePool.Where(item => !apOwnedGarbage.Contains(item)).ToList();
            if (!ApOwnerIsIntact(owner)) return false;
            _normalCustomerPool = normal;
            _specialCustomerPool = special;
            _gatecrasherCustomerPool = gatecrasher;
            for (int i = 0; i < staff.Length; ++i) if (staff[i] != null) _staffPools[i] = staff[i];
            _garbagePool = garbageQueue;
            _enabledGarbagePool = garbageEnabled;
            return ApOwnerIsIntact(owner);
        }
        catch (Exception) { return false; }
    }

    // This request is not a destruction observation. Tokens are stopped first;
    // only exact tracked objects (including children moved elsewhere) are touched.
    public static bool TryRequestApTrackedPoolCleanup(string owner)
    {
        if (apOwnership == null || !ApOwnerIsIntact(owner)
            || !string.Equals(owner, apOwnershipOwner, StringComparison.Ordinal)
            || !apOwnership.TryStop(owner) || apCleanupEntries.Count == 0) return false;
        // A re-entrant request must not report completion while callbacks run.
        // A failed request remains failed and must never repeat side effects.
        if (apTrackedCleanupRequested) return apTrackedCleanupRequestCompleted && !apCleanupUncertain;
        apTrackedCleanupRequested = true;
        try
        {
            // Waits live in a shared global pool; cancel only requests bound
            // to this exact stopped owner before destroying tracked objects.
            if (!TryCancelAllApWaits(owner) || ApTweenUncertain || ApTweenHasActiveUpdates)
            { apCleanupUncertain = true; return false; }
            if (!TryDetachApActorAndGarbagePoolReferences(owner)
                || !TryDetachApVisualCurrencyQueues(owner)
                || !TryDetachApTmpPoolReferences(owner)
                || !TryDetachApEffectQueues(owner))
            { apCleanupUncertain = true; return false; }
            var destructionAttempted = new HashSet<int>();
            foreach (var entry in apCleanupEntries.Values.ToArray())
            {
                if (!ApOwnerIsIntact(owner)) { apCleanupUncertain = true; return false; }
                // A cancellation callback may itself deactivate its root.
                // Do not invoke it through an already-unknown hierarchy.
                if (entry.Root != null && !ApTrackedDestructionHierarchyIsKnown(entry.Root))
                { apCleanupUncertain = true; continue; }
                try { entry.CancelCallbacks(); }
                catch (Exception) { apCleanupUncertain = true; continue; }
                foreach (var go in entry.GameObjects.Values.ToArray())
                {
                    if (!ApOwnerIsIntact(owner)) { apCleanupUncertain = true; return false; }
                    if (go == null || !destructionAttempted.Add(go.GetInstanceID())) continue;
                    // Do not deactivate a foreign descendant: even SetActive
                    // can invoke its callbacks. Other tracked subtrees can
                    // still receive best-effort cleanup independently.
                    if (!ApTrackedDestructionHierarchyIsKnown(go)) { apCleanupUncertain = true; continue; }
                    try { go.SetActive(false); }
                    catch (Exception) { apCleanupUncertain = true; continue; }
                    // Deactivation may invoke user callbacks. Do not proceed if
                    // one changed or destroyed this AP session's ownership.
                    if (!ApOwnerIsIntact(owner)) { apCleanupUncertain = true; return false; }
                    // OnDisable may have changed the tree. A request is not
                    // safe merely because it was safe before deactivation.
                    if (go != null && !ApTrackedDestructionHierarchyIsKnown(go)) { apCleanupUncertain = true; continue; }
                    try { if (go != null) UnityEngine.Object.Destroy(go); }
                    catch (Exception) { apCleanupUncertain = true; }
                }
            }
            apTrackedCleanupRequestCompleted = true;
            return !apCleanupUncertain;
        }
        catch (Exception) { apCleanupUncertain = true; return false; }
    }

    // A same-domain observation of the tracked subset, not overall cleanup.
    // A zero registry, a lost domain, any uncertainty, or a surviving ID fails.
    public static bool TryObserveApTrackedObjectsGone(string owner)
    {
        if (apOwnership == null || !ApOwnerIsIntact(owner)
            || !string.Equals(owner, apOwnershipOwner, StringComparison.Ordinal)
            || !apTrackedCleanupRequested || !apTrackedCleanupRequestCompleted || apCleanupUncertain || apCoinCreationUncertain
            || apCoinCleanupFailed || ApActorCreationUncertain || ApGarbageUncertain || ApVisualCurrencyUncertain || ApTmpUncertain
            || ApTweenUncertain || ApEffectsUncertain || ApTweenHasActiveUpdates || !TryConfirmApWaitsQuiescent(owner)
            || apCleanupEntries.Count == 0) return false;
        try
        {
            var componentIds = new HashSet<int>(apCleanupEntries.Values.SelectMany(e => e.ComponentIds));
            var objectIds = new HashSet<int>(apCleanupEntries.Values.SelectMany(e => e.GameObjects.Keys));
            if (Resources.FindObjectsOfTypeAll<Component>().Any(c => c != null && componentIds.Contains(c.GetInstanceID()))) return false;
            if (Resources.FindObjectsOfTypeAll<GameObject>().Any(go => go != null && objectIds.Contains(go.GetInstanceID()))) return false;
            return true;
        }
        catch (Exception) { return false; }
    }

    // Captures only the actually observed subset while the same-domain owner
    // registry still exists. This is not an all-pool or callback guarantee.
    public static bool TryCaptureApTrackedCleanupEvidence(string owner, out string fingerprint, out int trackedCount)
    {
        fingerprint = null; trackedCount = 0;
        if (!TryObserveApTrackedObjectsGone(owner)) return false;
        try
        {
            trackedCount = apCleanupEntries.Count;
            var objectIds = apCleanupEntries.Values.SelectMany(e => e.GameObjects.Keys).Distinct().OrderBy(id => id);
            var componentIds = apCleanupEntries.Values.SelectMany(e => e.ComponentIds).Distinct().OrderBy(id => id);
            string identities = "objects:" + string.Join(",", objectIds) + ";components:" + string.Join(",", componentIds);
            using (var sha = SHA256.Create())
                fingerprint = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(identities))).Replace("-", "");
            return trackedCount > 0 && !string.IsNullOrEmpty(fingerprint);
        }
        catch (Exception) { fingerprint = null; trackedCount = 0; return false; }
    }

    // Diagnostic only: these values cannot release the owner or fence. The
    // pre-creation case has a separate same-domain witness in
    // TryConfirmApPreStartUncreated and must not be inferred from an empty list.
    public static string DescribeApTrackedPoolCleanup(string owner)
    {
        if (apOwnership == null) return "ownership-registry-unavailable";
        if (!ApOwnerIsIntact(owner) || !string.Equals(owner, apOwnershipOwner, StringComparison.Ordinal))
            return "owner-mismatch-or-lost";
        if (apCleanupUncertain || apCoinCreationUncertain || apCoinCleanupFailed || ApActorCreationUncertain
            || ApGarbageUncertain || ApVisualCurrencyUncertain || ApTmpUncertain || ApTweenUncertain || ApEffectsUncertain)
            return "creation-or-cleanup-uncertain";
        if (ApTweenHasActiveUpdates || !TryConfirmApWaitsQuiescent(owner))
            return "owned-callback-or-wait-not-quiescent";
        if (!apTrackedCleanupRequested) return "cleanup-not-requested";
        if (!apTrackedCleanupRequestCompleted) return "request-in-progress-or-incomplete";
        if (!TryObserveApTrackedObjectsGone(owner)) return "tracked-destruction-not-observed";
        return "tracked-subset-observed-full-coverage-unverified";
    }

    internal static bool TryConfirmApTrackedPoolCleanup(string owner)
    {
        if (!string.Equals(DescribeApTrackedPoolCleanup(owner),
            "tracked-subset-observed-full-coverage-unverified", StringComparison.Ordinal)) return false;
        // The manager root, queues, remaining initialization groups and their
        // late callbacks do not yet have complete registration contracts. Do
        // not promote a tracked subset into whole-pool destruction evidence.
        return false;
    }
}
#endif
