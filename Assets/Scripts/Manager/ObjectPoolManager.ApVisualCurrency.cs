#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Muks.Tween;
using UnityEngine;

// AP-only UI currency lifecycle. Approval of a particular asset and complete
// pool initialization remains an independent prerequisite; currently no UI
// asset is approved. Ordinary game paths never enter these methods.
public partial class ObjectPoolManager
{
    private const string ApUiCoinKey = "ObjectPool/UICoin";
    private const string ApUiDiaKey = "ObjectPool/UIDia";
    private const string ApUiScoreKey = "ObjectPool/UIScore";
    private static readonly Dictionary<RectTransform, string> apVisualCurrency = new Dictionary<RectTransform, string>();
    private static GameObject apVisualCreationRoot;
    private static bool apVisualCurrencyUncertain;
    internal static bool ApVisualCurrencyUncertain => apVisualCurrencyUncertain;

    // No UI asset has an audited, current pre-load safety basis. Merely adding
    // a key to the ownership allow-list must not invoke an asset inspector.
    private static bool ApVisualCurrencyAssetSupported(string key) => false;

    // Parent identity is established by the common creation registry, never
    // by hierarchy, name or an instance ID alone. Manager/Canvas tracking is
    // not complete today, so a future asset approval cannot bypass this gate.
    private static bool IsApTrackedVisualParent(Transform parent)
    {
        if (parent == null || apOwnership == null || !ApOwnerIsRunning(apOwnershipOwner)) return false;
        try
        {
            var gameObject = parent.gameObject;
            if (gameObject == null) return false;
            foreach (var entry in apCleanupEntries.Values)
                if (entry.GameObjects.TryGetValue(gameObject.GetInstanceID(), out var registered)
                    && ReferenceEquals(registered, gameObject) && entry.ComponentIds.Contains(parent.GetInstanceID()))
                    return true;
            return false;
        }
        catch (Exception) { return false; }
    }

    public static bool TryApproveApVisualParent(Transform parent, ApLeaseToken lease)
    {
        if (!apVisualCurrencyUncertain && IsApLeaseOwnerActive(lease) && IsApTrackedVisualParent(parent)) return true;
        apVisualCurrencyUncertain = true;
        return false;
    }

    public static bool TryConfirmApVisualAttachment(RectTransform item, Transform parent, ApLeaseToken lease)
    {
        if (!apVisualCurrencyUncertain && item != null && IsApLeaseCurrent(item, lease)
            && IsApTrackedVisualParent(parent) && item.parent == parent) return true;
        apVisualCurrencyUncertain = true;
        return false;
    }

    private static RectTransform CreateApVisualCurrency(string key, RectTransform prefab)
    {
        // The approval check is before both Instantiate and creation of the
        // temporary parent. It must never trigger Resources.Load here.
        if (!ApVisualCurrencyAssetSupported(key) || !IsApPrefabApprovedBeforeCreation(key)
            || prefab == null || _instance == null || _uiCanvas == null)
            throw new InvalidOperationException("AP UI currency asset is not approved before creation.");
        if (!IsApTrackedVisualParent(_instance.transform) || !IsApTrackedVisualParent(_uiCanvas.transform))
        {
            apVisualCurrencyUncertain = true;
            throw new InvalidOperationException("AP UI currency parent ownership is not verified.");
        }
        bool complete = false;
        try
        {
            if (apVisualCreationRoot == null)
            {
                apVisualCreationRoot = new GameObject("AP UI currency creation fence");
                apVisualCreationRoot.SetActive(false);
                apVisualCreationRoot.transform.SetParent(_instance.transform);
                if (!ApOwnerIsRunning(apOwnershipOwner) || !IsApTrackedVisualParent(_instance.transform))
                    throw new InvalidOperationException("AP UI currency manager ownership lost during creation.");
                if (!ApTrackOwnedObject(apVisualCreationRoot.transform, apVisualCreationRoot, () => { }))
                    throw new InvalidOperationException("AP UI currency creation fence tracking failed.");
            }
            if (!IsApTrackedVisualParent(apVisualCreationRoot.transform))
                throw new InvalidOperationException("AP UI currency creation fence ownership is not verified.");
            var item = Instantiate(prefab, apVisualCreationRoot.transform);
            apVisualCurrency.Add(item, key);
            if (!ApTrackOwnedObject(item, item.gameObject, () => { if (item != null) item.TweenStop(); })
                || !TryRecordApCreated(key, item))
                throw new InvalidOperationException("AP UI currency tracking or registration failed.");
            item.gameObject.SetActive(false);
            if (!IsApTrackedVisualParent(_uiCanvas.transform)) throw new InvalidOperationException("AP UI currency canvas ownership lost during creation.");
            item.SetParent(_uiCanvas.transform);
            if (!IsApTrackedVisualParent(_uiCanvas.transform) || item.parent != _uiCanvas.transform)
                throw new InvalidOperationException("AP UI currency owner or parent changed during creation.");
            complete = true;
            return item;
        }
        finally { if (!complete) apVisualCurrencyUncertain = true; }
    }

    private static RectTransform SpawnApVisualCurrency(string key, RectTransform prefab,
        Queue<RectTransform> queue, Vector3 position, Quaternion rotation)
    {
        if (apVisualCurrencyUncertain || !ApVisualCurrencyAssetSupported(key)
            || !IsApPrefabApprovedBeforeCreation(key) || _uiCanvas == null)
            throw new InvalidOperationException("AP UI currency unavailable or not approved.");
        bool queued = queue.Count != 0;
        var item = queued ? queue.Peek() : CreateApVisualCurrency(key, prefab);
        if (item == null || item.gameObject.activeSelf || !apVisualCurrency.TryGetValue(item, out var actualKey)
            || !string.Equals(actualKey, key, StringComparison.Ordinal) || !IsApTrackedVisualParent(item.parent)
            || !TryBorrowApObject(item, out var lease))
        {
            apVisualCurrencyUncertain = true;
            throw new InvalidOperationException("AP UI currency lease or parent unavailable; queue retained.");
        }
        Transform expectedParent = item.parent;
        try
        {
            if (queued) queue.Dequeue();
            if (!TryConfirmApVisualAttachment(item, expectedParent, lease)) throw new InvalidOperationException("AP UI currency lease or parent lost before placement.");
            item.SetPositionAndRotation(position, rotation);
            if (!TryConfirmApVisualAttachment(item, expectedParent, lease)) throw new InvalidOperationException("AP UI currency lease or parent lost during placement.");
            item.gameObject.SetActive(true);
            if (!TryConfirmApVisualAttachment(item, expectedParent, lease)) throw new InvalidOperationException("AP UI currency lease or parent lost during activation.");
            return item;
        }
        catch { apVisualCurrencyUncertain = true; throw; }
    }

    public static bool TryCaptureApVisualCurrencyLease(RectTransform item, out ApLeaseToken lease)
    {
        lease = default;
        if (!apVisualCurrencyUncertain && item != null && apVisualCurrency.ContainsKey(item)
            && TryCaptureApLease(item, out lease)) return true;
        // The object may have been created or borrowed before its caller
        // failed to bind a callback. Keep it tracked and prevent success.
        apVisualCurrencyUncertain = true;
        return false;
    }

    // Called with the token captured at creation of the callback, never a
    // token looked up at callback time. The bool permits the caller to skip
    // subsequent visual callbacks after Stop, a stale generation or failure.
    public static bool TryReturnApVisualCurrency(RectTransform item, ApLeaseToken lease)
    {
        if (apVisualCurrencyUncertain || item == null || _uiCanvas == null
            || !apVisualCurrency.TryGetValue(item, out var key) || !IsApLeaseCurrent(item, lease)) return false;
        Queue<RectTransform> queue;
        if (key == ApUiCoinKey) queue = _uiCoinPool;
        else if (key == ApUiDiaKey) queue = _uiDiaPool;
        else if (key == ApUiScoreKey) queue = _uiScorePool;
        else return false;
        if (queue.Contains(item) || !TryConfirmApTweenStop(item, item, lease) || !TryReturnApObject(item, lease)) return false;
        try
        {
            if (!IsApTrackedVisualParent(item.parent) || !IsApTrackedVisualParent(_uiCanvas.transform))
                throw new InvalidOperationException("AP UI currency parent ownership is not verified.");
            item.TweenStop();
            if (!IsApLeaseOwnerActive(lease) || !IsApTrackedVisualParent(_uiCanvas.transform) || !IsApTrackedVisualParent(item.parent))
                throw new InvalidOperationException("AP UI currency owner or parent lost during return.");
            item.SetParent(_uiCanvas.transform);
            if (!IsApLeaseOwnerActive(lease) || !IsApTrackedVisualParent(_uiCanvas.transform) || item.parent != _uiCanvas.transform)
                throw new InvalidOperationException("AP UI currency owner or parent lost during return.");
            item.gameObject.SetActive(false);
            if (!IsApLeaseOwnerActive(lease) || !IsApTrackedVisualParent(_uiCanvas.transform) || item.parent != _uiCanvas.transform)
                throw new InvalidOperationException("AP UI currency owner or parent lost during return.");
            queue.Enqueue(item);
            return true;
        }
        catch { apVisualCurrencyUncertain = true; return false; }
    }

    // Must run after Stop and before tracked destruction; it only detaches
    // objects created by this owner, and never touches foreign queue entries.
    internal static bool TryDetachApVisualCurrencyQueues(string owner)
    {
        if (apOwnership == null || !ApOwnerIsIntact(owner)
            || !string.Equals(owner, apOwnershipOwner, StringComparison.Ordinal)
            || !apOwnership.TryStop(owner) || apVisualCurrencyUncertain) return false;
        try
        {
            foreach (var item in apVisualCurrency.Keys)
                if (item != null && !apCleanupEntries.ContainsKey(item.GetInstanceID())) return false;
            _uiCoinPool = new Queue<RectTransform>(System.Linq.Enumerable.Where(_uiCoinPool, item => !apVisualCurrency.ContainsKey(item)));
            _uiDiaPool = new Queue<RectTransform>(System.Linq.Enumerable.Where(_uiDiaPool, item => !apVisualCurrency.ContainsKey(item)));
            _uiScorePool = new Queue<RectTransform>(System.Linq.Enumerable.Where(_uiScorePool, item => !apVisualCurrency.ContainsKey(item)));
            return ApOwnerIsIntact(owner);
        }
        catch { apVisualCurrencyUncertain = true; return false; }
    }
}
#endif
