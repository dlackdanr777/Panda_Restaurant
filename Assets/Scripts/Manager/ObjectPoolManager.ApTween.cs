#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Muks.Tween;
using UnityEngine;

public partial class ObjectPoolManager
{
    // A component is bound only by a caller holding the original lease.
    // These records never confer ownership on unknown hierarchy members.
    private sealed class ApTweenBinding
    {
        internal Component Owner;
        internal ApLeaseToken Lease;
    }
    private static readonly Dictionary<TweenData, ApTweenBinding> apTweenBindings = new Dictionary<TweenData, ApTweenBinding>();
    private static readonly Dictionary<int, int> apTweenCallbackDepth = new Dictionary<int, int>();
    private static bool apTweenUncertain, apTweenCreationInProgress;
    internal static bool ApTweenUncertain => apTweenUncertain;
    internal static bool ApTweenHasActiveUpdates => apTweenCreationInProgress || apTweenCallbackDepth.Count != 0;

    // Reviewed source types only: their Awake resolves to TweenData.Awake,
    // which builds its local easing dictionary; none declares OnEnable.
    // This is not approval of an asset or of an entire game path.
    private static bool IsApReviewedTweenType(Type type)
        => type == typeof(TweenTransformMoveY) || type == typeof(TweenSpriteRendererColor)
            || type == typeof(TweenTMPColor) || type == typeof(TweenRectTransformAnchoredPosition)
            || type == typeof(TweenJump);

    // Must be called before the ordinary extension method, with the exact
    // component lease captured at scheduling time, not captured on callback.
    // In particular, a foreign existing component is never adopted.
    public static bool TryPrepareApTween<T>(Component owner, Component target, ApLeaseToken lease) where T : TweenData
    {
        if (apTweenUncertain || !APTweenEditorBridge.IsInstalled || apTweenCreationInProgress || owner == null || target == null
            || !IsApReviewedTweenType(typeof(T)) || !IsApLeaseCurrent(owner, lease)) return false;
        if (!apCleanupEntries.TryGetValue(owner.GetInstanceID(), out var entry)
            || !ReferenceEquals(entry.Component, owner) || entry.Root == null) return false;
        try
        {
            var targetObject = target.gameObject;
            if (targetObject == null || !entry.GameObjects.TryGetValue(targetObject.GetInstanceID(), out var recorded)
                || !ReferenceEquals(recorded, targetObject) || !entry.ComponentIds.Contains(target.GetInstanceID())
                || !entry.Components.TryGetValue(target.GetInstanceID(), out var recordedTarget)
                || !ReferenceEquals(recordedTarget, target)
                || !ApTrackedDestructionHierarchyIsKnown(entry.Root)) return false;
            var candidates = targetObject.GetComponents<T>();
            if (candidates.Length > 1) return false;
            T tween;
            if (candidates.Length == 1)
            {
                tween = candidates[0];
                if (tween == null || tween.GetType() != typeof(T) || !entry.ComponentIds.Contains(tween.GetInstanceID())
                    || !entry.Components.TryGetValue(tween.GetInstanceID(), out var recordedTween)
                    || !ReferenceEquals(recordedTween, tween)) return false;
            }
            else
            {
                // Set before AddComponent: Unity may call Awake/OnEnable
                // synchronously before returning the created component.
                apTweenCreationInProgress = true;
                bool registered = false;
                try
                {
                    tween = targetObject.AddComponent<T>();
                    if (tween == null || tween.GetType() != typeof(T) || tween.gameObject != targetObject
                        || !IsApLeaseCurrent(owner, lease) || !entry.ComponentIds.Add(tween.GetInstanceID())
                        || entry.Components.ContainsKey(tween.GetInstanceID())) return false;
                    entry.Components.Add(tween.GetInstanceID(), tween);
                    if (!ApTrackedDestructionHierarchyIsKnown(entry.Root)) return false;
                    registered = true;
                }
                finally
                {
                    apTweenCreationInProgress = false;
                    if (!registered) apTweenUncertain = true;
                }
            }
            if (!IsApLeaseCurrent(owner, lease)) return false;
            if (apTweenBindings.TryGetValue(tween, out var previous)
                && (!ReferenceEquals(previous.Owner, owner)
                    || (previous.Lease.Lease.Generation != lease.Lease.Generation && ApTweenUpdateInProgress(owner)))) return false;
            apTweenBindings[tween] = new ApTweenBinding { Owner = owner, Lease = lease };
            // The assembly-local fast path is enabled only after exact
            // component registration and its original lease were recorded.
            tween.EditorApMarkBound();
            return true;
        }
        catch (Exception) { apTweenUncertain = true; return false; }
    }

    // This scope spans the complete derived Update, not merely base.Update.
    // Unbound tweens keep their normal path; this cannot establish that every
    // AP call site has been bound. Player builds contain none of this code.
    internal static bool TryEnterApTweenUpdate(TweenData tween, out int scopeId)
    {
        scopeId = 0;
        // The bridge calls this only for an AP-marked component. A lost
        // registry is uncertainty, not an ordinary Tween to be adopted.
        if (!apTweenBindings.TryGetValue(tween, out var binding)) { apTweenUncertain = true; return false; }
        return TryEnterApLeaseCallback(binding.Owner, binding.Lease, out scopeId);
    }

    internal static bool TryEnterApLeaseCallback(Component owner, ApLeaseToken lease, out int scopeId)
    {
        scopeId = 0;
        if (apTweenUncertain || owner == null || !IsApLeaseCurrent(owner, lease)) return false;
        try
        {
            int id = owner.GetInstanceID();
            if (id == 0 || id != lease.Lease.ObjectId) return false;
            apTweenCallbackDepth.TryGetValue(id, out var depth);
            if (depth == int.MaxValue) { apTweenUncertain = true; return false; }
            apTweenCallbackDepth[id] = depth + 1;
            scopeId = id;
            return true;
        }
        catch (Exception) { apTweenUncertain = true; return false; }
    }

    internal static void ExitApLeaseCallback(int scopeId)
    {
        if (scopeId == 0) return; // normal, non-AP Tween
        if (!apTweenCallbackDepth.TryGetValue(scopeId, out var depth) || depth <= 0)
        { apTweenUncertain = true; return; }
        if (depth == 1) apTweenCallbackDepth.Remove(scopeId);
        else apTweenCallbackDepth[scopeId] = depth - 1;
    }

    internal static void MarkApTweenUpdateFailed(int scopeId)
    {
        if (scopeId != 0) apTweenUncertain = true;
    }

    internal static bool ApTweenUpdateInProgress(UnityEngine.Object owner)
        => owner != null && apTweenCallbackDepth.ContainsKey(owner.GetInstanceID());

    // TweenStop calls virtual Clear on every TweenData attached to the target.
    // Check exact captured references and the reviewed Clear implementations
    // before invoking it; an unknown component must never be stopped by AP.
    internal static bool TryConfirmApTweenStop(Component owner, Component target, ApLeaseToken lease, bool leaseReturned = false)
    {
        if (apTweenUncertain || owner == null || target == null || owner.GetInstanceID() != lease.Lease.ObjectId
            || (leaseReturned ? !IsApLeaseOwnerActive(lease) || !apOwnership.IsReturnedGeneration(lease.Lease)
                : !IsApLeaseCurrent(owner, lease))) return false;
        try
        {
            if (!apCleanupEntries.TryGetValue(owner.GetInstanceID(), out var entry)
                || !ReferenceEquals(entry.Component, owner) || entry.Root == null || target.gameObject == null
                || !entry.GameObjects.TryGetValue(target.gameObject.GetInstanceID(), out var go)
                || !ReferenceEquals(go, target.gameObject)
                || !entry.Components.TryGetValue(target.GetInstanceID(), out var part)
                || !ReferenceEquals(part, target) || !ApTrackedDestructionHierarchyIsKnown(entry.Root))
            { apTweenUncertain = true; return false; }
            foreach (var tween in target.GetComponents<TweenData>())
                if (tween == null || !IsApReviewedTweenType(tween.GetType())
                    || !entry.Components.TryGetValue(tween.GetInstanceID(), out var recorded)
                    || !ReferenceEquals(recorded, tween))
                { apTweenUncertain = true; return false; }
            return true;
        }
        catch (Exception) { apTweenUncertain = true; return false; }
    }
}
#endif
