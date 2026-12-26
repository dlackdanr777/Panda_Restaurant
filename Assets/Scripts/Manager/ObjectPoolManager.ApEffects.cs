#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// AP-only effects. Every asset gate is deliberately closed: a file candidate
// and a lifecycle implementation are not an approval to load or instantiate.
public partial class ObjectPoolManager
{
    private const string ApSmokeKey = "ObjectPool/SmokeParticle";
    private const string ApTouchKey = "ObjectPool/TouchEffect";
    private static readonly Dictionary<Component, string> apOwnedEffects = new Dictionary<Component, string>();
    private static GameObject apEffectCreationRoot;
    private static bool apEffectsUncertain;
    internal static bool ApEffectsUncertain => apEffectsUncertain;
    private static bool ApEffectAssetApproved(string key) => false;

    private static string ApUiEffectKey(UIEffectType type)
    {
        // AP-01L found two files claiming the second type. Do not infer a
        // one-to-one mapping from a candidate file name to that type slot.
        int slot = (int)type;
        return slot == 0 ? "ObjectPool/Effect/UIEffect1" : null;
    }

    private static void EnsureApEffectOwner(string owner)
    {
        if (!IsApTransactionOwnerCurrent(owner))
            throw new InvalidOperationException("AP effect owner changed.");
    }

    private static T CreateApEffect<T>(string key, T prefab, Transform target) where T : Component
    {
        if (apEffectsUncertain || string.IsNullOrEmpty(key) || !ApEffectAssetApproved(key)
            || !IsApPrefabApprovedBeforeCreation(key) || prefab == null || _instance == null
            || !IsApTrackedVisualParent(_instance.transform) || !IsApTrackedVisualParent(target)
            || !ApTrackedDestructionHierarchyIsKnown(target.gameObject)
            || !TryCaptureApTransactionOwner(out var owner))
            throw new InvalidOperationException("AP effect asset, owner or target parent is not approved.");
        bool complete = false;
        try
        {
            if (apEffectCreationRoot == null)
            {
                apEffectCreationRoot = new GameObject("AP effect creation fence");
                apEffectCreationRoot.SetActive(false);
                EnsureApEffectOwner(owner);
                apEffectCreationRoot.transform.SetParent(_instance.transform);
                if (!ApTrackOwnedObject(apEffectCreationRoot.transform, apEffectCreationRoot, () => { }))
                    throw new InvalidOperationException("AP effect creation fence tracking failed.");
            }
            EnsureApEffectOwner(owner);
            if (!IsApTrackedVisualParent(apEffectCreationRoot.transform))
                throw new InvalidOperationException("AP effect creation fence is not tracked.");
            // An inactive parent prevents OnEnable before the lease is bound.
            // Awake can still run, so per-asset approval must cover it first.
            T item = Instantiate(prefab, apEffectCreationRoot.transform);
            apOwnedEffects.Add(item, key);
            EnsureApEffectOwner(owner);
            if (!ApTrackOwnedObject(item, item.gameObject, () => CancelApEffectCallbacks(item))
                || !TryRecordApCreated(key, item))
                throw new InvalidOperationException("AP effect tracking failed.");
            if (!ApTrackedDestructionHierarchyIsKnown(item.gameObject))
                throw new InvalidOperationException("AP effect creation hierarchy changed.");
            BindApEffectOwnership(item);
            EnsureApEffectOwner(owner);
            if (!ApTrackedDestructionHierarchyIsKnown(item.gameObject))
                throw new InvalidOperationException("AP effect hierarchy changed during binding.");
            item.gameObject.SetActive(false);
            EnsureApEffectOwner(owner);
            if (!IsApTrackedVisualParent(target) || !ApTrackedDestructionHierarchyIsKnown(target.gameObject)
                || !ApTrackedDestructionHierarchyIsKnown(item.gameObject))
                throw new InvalidOperationException("AP effect target or hierarchy lost ownership.");
            item.transform.SetParent(target);
            EnsureApEffectOwner(owner);
            if (item.transform.parent != target) throw new InvalidOperationException("AP effect target changed.");
            complete = true;
            return item;
        }
        finally { if (!complete) apEffectsUncertain = true; }
    }

    private static void BindApEffectOwnership(Component item)
    {
        if (item is UIParticleEffect ui) ui.ApBindOwnership();
        else if (item is SmokeParticle smoke) smoke.ApBindOwnership();
        else if (item is TouchEffect touch) touch.ApBindOwnership();
        else throw new InvalidOperationException("Unsupported AP effect component.");
    }

    private static void BindApEffectLease(Component item, ApLeaseToken lease)
    {
        if (item is UIParticleEffect ui) ui.ApBindLease(lease);
        else if (item is SmokeParticle smoke) smoke.ApBindLease(lease);
        else if (item is TouchEffect touch) touch.ApBindLease(lease);
        else throw new InvalidOperationException("Unsupported AP effect component.");
    }

    private static void CancelApEffectCallbacks(Component item)
    {
        if (item == null) return;
        if (item is UIParticleEffect ui) ui.ApCancelCallbacks();
        else if (item is SmokeParticle smoke) smoke.ApCancelCallbacks();
        else if (item is TouchEffect touch) touch.ApCancelCallbacks();
        else throw new InvalidOperationException("Unsupported AP effect component.");
    }

    private static T SpawnApEffect<T>(string key, T prefab, Queue<T> queue, Transform parent,
        Vector3 position, Quaternion rotation, out ApLeaseToken lease) where T : Component
    {
        lease = default;
        if (apEffectsUncertain || string.IsNullOrEmpty(key) || !ApEffectAssetApproved(key)
            || !IsApPrefabApprovedBeforeCreation(key) || queue == null || !IsApTrackedVisualParent(parent)
            || !ApTrackedDestructionHierarchyIsKnown(parent.gameObject))
            throw new InvalidOperationException("AP effect asset, queue or parent is not approved.");
        try
        {
            bool queued = queue.Count > 0;
            T item = queued ? queue.Peek() : CreateApEffect(key, prefab, parent);
            if (item == null || item.gameObject.activeSelf || !apOwnedEffects.TryGetValue(item, out var actual)
                || !string.Equals(actual, key, StringComparison.Ordinal) || !IsApTrackedVisualParent(item.transform.parent)
                || !ApTrackedDestructionHierarchyIsKnown(item.gameObject) || !TryBorrowApObject(item, out lease))
                throw new InvalidOperationException("AP effect is foreign, active or cannot be borrowed.");
            if (queued) queue.Dequeue();
            BindApEffectLease(item, lease);
            if (!IsApLeaseCurrent(item, lease) || !ApTrackedDestructionHierarchyIsKnown(item.gameObject))
                throw new InvalidOperationException("AP effect changed during lease binding.");
            item.transform.SetParent(parent);
            if (!IsApLeaseCurrent(item, lease) || !IsApTrackedVisualParent(parent) || item.transform.parent != parent)
                throw new InvalidOperationException("AP effect lease or parent changed.");
            item.transform.SetPositionAndRotation(position, rotation);
            if (!IsApLeaseCurrent(item, lease) || !ApTrackedDestructionHierarchyIsKnown(item.gameObject))
                throw new InvalidOperationException("AP effect lease or hierarchy changed during placement.");
            item.gameObject.SetActive(true);
            if (!IsApLeaseCurrent(item, lease) || !ApTrackedDestructionHierarchyIsKnown(item.gameObject))
                throw new InvalidOperationException("AP effect lease or hierarchy changed during activation.");
            return item;
        }
        catch { apEffectsUncertain = true; throw; }
    }

    private UIParticleEffect SpawnApUiEffect(UIEffectType type, Vector3 pos, Quaternion rot)
    {
        int i = (int)type;
        if (i < 0 || i >= _uiEffectPrefabs.Length || _uiEffectPool == null || i >= _uiEffectPool.Length
            || _uiCanvas == null || _uiEffectPrefabs[i] == null || _uiEffectPrefabs[i].Type != type)
            throw new InvalidOperationException("AP UI effect type slot is unavailable.");
        return SpawnApEffect(ApUiEffectKey(type), _uiEffectPrefabs[i], _uiEffectPool[i], _uiCanvas.transform, pos, rot, out _);
    }

    private SmokeParticle SpawnApSmokeEffect(Vector3 pos, Quaternion rot, float scale)
    {
        if (_particleParent == null) throw new InvalidOperationException("AP smoke parent is unavailable.");
        var item = SpawnApEffect(ApSmokeKey, _smokeParticlePrefab, _smokeParitclePool, _particleParent.transform, pos, rot, out var lease);
        if (!IsApLeaseCurrent(item, lease) || !ApTrackedDestructionHierarchyIsKnown(item.gameObject))
        { apEffectsUncertain = true; throw new InvalidOperationException("AP smoke lease lost before scaling."); }
        item.SetScale(scale);
        if (!IsApLeaseCurrent(item, lease)) { apEffectsUncertain = true; throw new InvalidOperationException("AP smoke lease lost during scaling."); }
        item.ApEmit(lease);
        if (!IsApLeaseCurrent(item, lease)) { apEffectsUncertain = true; throw new InvalidOperationException("AP smoke lease lost during emission."); }
        return item;
    }

    private static TouchEffect SpawnApTouchEffect(Transform parent, Vector2 pos)
    {
        var item = SpawnApEffect(ApTouchKey, _touchEffectPrefab, _touchEffectPool, parent, pos, Quaternion.identity, out var lease);
        if (!IsApLeaseCurrent(item, lease) || !ApTrackedDestructionHierarchyIsKnown(item.gameObject)
            || !ApTrackedDestructionHierarchyIsKnown(parent.gameObject))
        { apEffectsUncertain = true; throw new InvalidOperationException("AP touch lease lost before effect."); }
        item.StartEffect(pos);
        if (!IsApLeaseCurrent(item, lease)) { apEffectsUncertain = true; throw new InvalidOperationException("AP touch lease lost during effect."); }
        return item;
    }

    // Called with the generation captured at scheduling, never reacquired by
    // the callback. Mark returned before deactivation to prevent OnDisable
    // from returning the same effect twice.
    internal static bool TryReturnApEffect(Component item, ApLeaseToken lease)
    {
        ObjectPoolManager instance = _instance;
        if (instance == null || apEffectsUncertain || item == null || !apOwnedEffects.TryGetValue(item, out var key)
            || !IsApLeaseCurrent(item, lease)) return false;
        try
        {
            if (!IsApTrackedVisualParent(item.transform.parent) || !ApTrackedDestructionHierarchyIsKnown(item.gameObject))
                throw new InvalidOperationException("AP effect return parent or hierarchy is not tracked.");
            Transform home;
            Action enqueue;
            if (item is UIParticleEffect ui)
            {
                int i = (int)ui.Type;
                if (key != ApUiEffectKey(ui.Type) || _uiCanvas == null || instance._uiEffectPool == null
                    || i < 0 || i >= instance._uiEffectPool.Length || instance._uiEffectPool[i] == null
                    || instance._uiEffectPool[i].Contains(ui))
                    throw new InvalidOperationException("AP UI effect queue or type is invalid.");
                home = _uiCanvas.transform; enqueue = () => instance._uiEffectPool[i].Enqueue(ui);
            }
            else if (item is SmokeParticle smoke)
            {
                if (key != ApSmokeKey || instance._particleParent == null || instance._smokeParitclePool.Contains(smoke))
                    throw new InvalidOperationException("AP smoke queue is invalid.");
                home = instance._particleParent.transform; enqueue = () => instance._smokeParitclePool.Enqueue(smoke);
            }
            else if (item is TouchEffect touch)
            {
                if (key != ApTouchKey || _touchEffectParent == null || _touchEffectPool.Contains(touch))
                    throw new InvalidOperationException("AP touch queue is invalid.");
                home = _touchEffectParent.transform; enqueue = () => _touchEffectPool.Enqueue(touch);
            }
            else throw new InvalidOperationException("AP effect type is invalid.");
            if (!IsApTrackedVisualParent(home) || !ApTrackedDestructionHierarchyIsKnown(home.gameObject)
                || !TryReturnApObject(item, lease))
                throw new InvalidOperationException("AP effect lease or home is invalid.");
            // Stop and deactivate without removing Touch's event subscription;
            // the exact subscription is removed during owned cleanup.
            SuspendApEffect(item);
            if (!IsApLeaseOwnerActive(lease) || !IsApTrackedVisualParent(home)
                || !ApTrackedDestructionHierarchyIsKnown(item.gameObject)) throw new InvalidOperationException("AP effect owner or hierarchy lost.");
            item.gameObject.SetActive(false);
            if (!IsApLeaseOwnerActive(lease) || !IsApTrackedVisualParent(home)
                || !ApTrackedDestructionHierarchyIsKnown(home.gameObject)
                || !ApTrackedDestructionHierarchyIsKnown(item.gameObject)) throw new InvalidOperationException("AP effect owner or hierarchy lost on disable.");
            item.transform.SetParent(home);
            if (!IsApLeaseOwnerActive(lease) || item.transform.parent != home) throw new InvalidOperationException("AP effect owner lost on return.");
            enqueue();
            return true;
        }
        catch { apEffectsUncertain = true; return false; }
    }

    private static void SuspendApEffect(Component item)
    {
        if (item is UIParticleEffect ui) ui.ApSuspend();
        else if (item is SmokeParticle smoke) smoke.ApSuspend();
        else if (item is TouchEffect touch) touch.ApSuspend();
        else throw new InvalidOperationException("Unsupported AP effect component.");
    }

    private static bool TryDetachApEffectQueues(string owner)
    {
        ObjectPoolManager instance = _instance;
        if (instance == null || apEffectsUncertain || !ApOwnerIsIntact(owner)
            || !string.Equals(owner, apOwnershipOwner, StringComparison.Ordinal)) return false;
        try
        {
            foreach (var item in apOwnedEffects.Keys)
                if (item == null || !apCleanupEntries.TryGetValue(item.GetInstanceID(), out var entry)
                    || !ReferenceEquals(entry.Component, item)) return false;
            if (instance._uiEffectPool != null)
                for (int i = 0; i < instance._uiEffectPool.Length; i++)
                    if (instance._uiEffectPool[i] != null)
                        instance._uiEffectPool[i] = new Queue<UIParticleEffect>(
                            instance._uiEffectPool[i].Where(x => x == null || !apOwnedEffects.ContainsKey(x)));
            instance._smokeParitclePool = new Queue<SmokeParticle>(
                instance._smokeParitclePool.Where(x => x == null || !apOwnedEffects.ContainsKey(x)));
            _touchEffectPool = new Queue<TouchEffect>(_touchEffectPool.Where(x => x == null || !apOwnedEffects.ContainsKey(x)));
            return ApOwnerIsIntact(owner);
        }
        catch { apEffectsUncertain = true; return false; }
    }
}
#endif
