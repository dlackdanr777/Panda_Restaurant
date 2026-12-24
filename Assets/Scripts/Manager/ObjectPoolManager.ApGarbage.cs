#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Muks.Tween;
using UnityEngine;

public partial class ObjectPoolManager
{
    private const string ApGarbageKey = "ObjectPool/Garbage/Garbage";
    private static readonly HashSet<PointerDownSpriteRenderer> apOwnedGarbage = new HashSet<PointerDownSpriteRenderer>();
    private static GameObject apInactiveGarbageRoot;
    private static bool apGarbageUncertain;
    internal static bool ApGarbageUncertain => apGarbageUncertain;
    internal static void MarkApGarbageUncertain() => apGarbageUncertain = true;

    private PointerDownSpriteRenderer SpawnApGarbage(Vector3 pos, Quaternion rot)
    {
        // No current approval includes this key. This is an execution fence,
        // not permission to instantiate a merely present prefab.
        if (apGarbageUncertain || !IsApPrefabApprovedBeforeCreation(ApGarbageKey) || _instance == null
            || _garbageParent == null || _garbagePrefab == null || _garbageImages == null || _garbageImages.Length == 0)
            throw new InvalidOperationException("AP garbage is not approved before creation or lease.");
        PointerDownSpriteRenderer garbage;
        if (_garbagePool.Count == 0)
        {
            bool complete = false;
            try
            {
                if (apInactiveGarbageRoot == null)
                {
                    apInactiveGarbageRoot = new GameObject("AP Garbage Creation Fence");
                    apInactiveGarbageRoot.SetActive(false);
                    apInactiveGarbageRoot.transform.SetParent(_instance.transform);
                    if (!ApTrackOwnedObject(apInactiveGarbageRoot.transform, apInactiveGarbageRoot, () => { }))
                        throw new InvalidOperationException("AP garbage creation fence is not tracked.");
                }
                garbage = Instantiate(_garbagePrefab, apInactiveGarbageRoot.transform);
                apOwnedGarbage.Add(garbage);
                if (!ApTrackOwnedObject(garbage, garbage.gameObject, () => {
                    if (garbage != null) { garbage.TweenStop(); garbage.SpriteRenderer.TweenStop(); garbage.RemoveAllEvent(); }
                }) || !TryRecordApCreated(ApGarbageKey, garbage))
                    throw new InvalidOperationException("AP garbage ownership registration failed.");
                garbage.gameObject.SetActive(false);
                garbage.transform.SetParent(_garbageParent.transform);
                complete = true;
            }
            finally { if (!complete) apGarbageUncertain = true; }
        }
        else
        {
            garbage = _garbagePool.Peek();
            if (garbage == null || !apOwnedGarbage.Contains(garbage))
            { apGarbageUncertain = true; throw new InvalidOperationException("Foreign garbage in AP pool."); }
        }
        if (garbage == null || garbage.gameObject.activeSelf || !TryBorrowApObject(garbage, out var lease))
        { apGarbageUncertain = true; throw new InvalidOperationException("AP garbage lease unavailable or queue entry is active."); }
        if (_garbagePool.Count != 0 && ReferenceEquals(_garbagePool.Peek(), garbage)) _garbagePool.Dequeue();
        try
        {
            garbage.transform.SetPositionAndRotation(pos, rot);
            if (!IsApLeaseCurrent(garbage, lease))
                throw new InvalidOperationException("AP garbage lease changed during positioning.");
            garbage.SpriteRenderer.sprite = _garbageImages[UnityEngine.Random.Range(0, _garbageImages.Length)];
            if (!IsApLeaseCurrent(garbage, lease))
                throw new InvalidOperationException("AP garbage lease changed while setting the sprite.");
            _enabledGarbagePool.Add(garbage);
            garbage.gameObject.SetActive(true);
            if (!IsApLeaseCurrent(garbage, lease))
                throw new InvalidOperationException("AP garbage lease changed during activation.");
            return garbage;
        }
        catch { apGarbageUncertain = true; throw; }
    }

    internal static bool TryReturnApGarbage(PointerDownSpriteRenderer garbage, ApLeaseToken lease)
    {
        if (garbage == null || _garbageParent == null || !apOwnedGarbage.Contains(garbage)
            || !_enabledGarbagePool.Contains(garbage) || _garbagePool.Contains(garbage)
            || !IsApLeaseCurrent(garbage, lease) || !TryConfirmApTweenStop(garbage, garbage, lease)
            || !TryConfirmApTweenStop(garbage, garbage.SpriteRenderer, lease) || !TryReturnApObject(garbage, lease))
        { apGarbageUncertain = true; return false; }
        try
        {
            garbage.TweenStop(); EnsureApReturnedOwnerActive(lease);
            if (!TryConfirmApTweenStop(garbage, garbage.SpriteRenderer, lease, true))
                throw new InvalidOperationException("AP garbage renderer Tween ownership changed during return.");
            garbage.SpriteRenderer.TweenStop(); EnsureApReturnedOwnerActive(lease);
            garbage.RemoveAllEvent(); EnsureApReturnedOwnerActive(lease);
            garbage.gameObject.SetActive(false);
            EnsureApReturnedOwnerActive(lease);
            garbage.transform.SetParent(_garbageParent.transform);
            EnsureApReturnedOwnerActive(lease);
            _enabledGarbagePool.Remove(garbage); _garbagePool.Enqueue(garbage);
            return true;
        }
        catch { apGarbageUncertain = true; return false; }
    }
}
#endif
