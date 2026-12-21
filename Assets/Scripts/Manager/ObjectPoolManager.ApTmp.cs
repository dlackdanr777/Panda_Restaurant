#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Muks.Tween;
using TMPro;
using UnityEngine;

public partial class ObjectPoolManager
{
    // A candidate key is not an approval. TMP's font/material callbacks and
    // the actual asset graph have not been reviewed, and the common registry
    // currently approves Coin only. Never call an asset loader here.
    private const string ApTmpPrefabKey = "ObjectPool/TMP";
    private static bool ApTmpCreationApproved => false;
    private static readonly HashSet<TextMeshProUGUI> apOwnedTmp = new HashSet<TextMeshProUGUI>();
    private static GameObject apTmpInactiveRoot;
    private static bool apTmpUncertain;
    internal static bool ApTmpUncertain => apTmpUncertain;

    private static bool ApTmpPrewarmApproved()
        => ApTmpCreationApproved && !apTmpUncertain && _instance != null
            && IsApPrefabApprovedBeforeCreation(ApTmpPrefabKey);

    private static void CreateApTmpPoolParent()
    {
        if (!ApTmpPrewarmApproved() || _tmpParent != null || !TryCaptureApTransactionOwner(out var owner))
            throw new InvalidOperationException("AP TMP prewarm or owner is not approved.");
        bool complete = false;
        try
        {
            _tmpParent = new GameObject("TmpParent");
            EnsureApTmpCreationOwner(owner);
            if (!ApTrackOwnedObject(_tmpParent.transform, _tmpParent, () => { }))
                throw new InvalidOperationException("AP TMP pool parent tracking failed.");
            EnsureApTmpCreationOwner(owner);
            _tmpParent.transform.SetParent(_instance.transform);
            EnsureApTmpCreationOwner(owner);
            complete = true;
        }
        finally { if (!complete) apTmpUncertain = true; }
    }

    private static TextMeshProUGUI CreateApTmp()
    {
        if (!ApTmpCreationApproved || apTmpUncertain || _instance == null || _tmpPrefab == null || _tmpParent == null
            || !IsApPrefabApprovedBeforeCreation(ApTmpPrefabKey))
            throw new InvalidOperationException("AP TMP asset and its complete callback graph are not approved.");
        if (!TryCaptureApTransactionOwner(out var owner))
            throw new InvalidOperationException("AP TMP creation has no current owner.");
        bool complete = false;
        try
        {
            if (apTmpInactiveRoot == null)
            {
                apTmpInactiveRoot = new GameObject("AP TMP creation fence");
                apTmpInactiveRoot.SetActive(false);
                EnsureApTmpCreationOwner(owner);
                apTmpInactiveRoot.transform.SetParent(_instance.transform);
                EnsureApTmpCreationOwner(owner);
                if (!ApTrackOwnedObject(apTmpInactiveRoot.transform, apTmpInactiveRoot, () => { }))
                    throw new InvalidOperationException("AP TMP creation fence tracking failed.");
            }
            var tmp = Instantiate(_tmpPrefab, apTmpInactiveRoot.transform);
            apOwnedTmp.Add(tmp);
            EnsureApTmpCreationOwner(owner);
            if (!ApTrackOwnedObject(tmp, tmp.gameObject, () => { if (tmp != null) tmp.TweenStop(); })
                || !TryRecordApCreated(ApTmpPrefabKey, tmp))
                throw new InvalidOperationException("AP TMP ownership registration failed.");
            EnsureApTmpCreationOwner(owner);
            tmp.gameObject.SetActive(false);
            EnsureApTmpCreationOwner(owner);
            tmp.transform.SetParent(_tmpParent.transform);
            EnsureApTmpCreationOwner(owner);
            complete = true;
            return tmp;
        }
        finally { if (!complete) apTmpUncertain = true; }
    }

    private static void EnsureApTmpCreationOwner(string owner)
    {
        if (!IsApTransactionOwnerCurrent(owner))
            throw new InvalidOperationException("AP TMP creation owner changed.");
    }

    private static void EnsureApTmpLease(TextMeshProUGUI tmp, ApLeaseToken lease)
    {
        if (!IsApLeaseCurrent(tmp, lease))
            throw new InvalidOperationException("AP TMP lease changed.");
    }

    private TextMeshProUGUI SpawnApTmp(Vector3 pos, Quaternion rot, RectTransform parent)
    {
        // Check the closed candidate gate before inspecting/loading any asset.
        if (!ApTmpCreationApproved || apTmpUncertain || parent == null || _tmpParent == null
            || !IsApPrefabApprovedBeforeCreation(ApTmpPrefabKey)
            || !apCleanupEntries.Values.Any(entry => entry.ComponentIds.Contains(parent.GetInstanceID())))
            throw new InvalidOperationException("AP TMP or its destination parent is not approved and tracked.");
        try
        {
            bool queued = _tmpPool.Count != 0;
            var tmp = queued ? _tmpPool.Peek() : CreateApTmp();
            if (tmp == null || tmp.gameObject.activeSelf || !apOwnedTmp.Contains(tmp)
                || _enabledTmpPool.Contains(tmp) || !TryBorrowApObject(tmp, out var lease))
                throw new InvalidOperationException("AP TMP lease unavailable or pool entry is foreign.");
            if (queued) _tmpPool.Dequeue();
            tmp.transform.SetParent(parent);
            EnsureApTmpLease(tmp, lease);
            tmp.transform.SetPositionAndRotation(pos, rot);
            EnsureApTmpLease(tmp, lease);
            tmp.color = Color.white;
            EnsureApTmpLease(tmp, lease);
            _enabledTmpPool.Add(tmp);
            tmp.gameObject.SetActive(true);
            EnsureApTmpLease(tmp, lease);
            return tmp;
        }
        catch (Exception) { apTmpUncertain = true; throw; }
    }

    public static bool TryReturnApTmp(TextMeshProUGUI tmp, ApLeaseToken lease)
    {
        if (tmp == null || _tmpParent == null || !apOwnedTmp.Contains(tmp) || !_enabledTmpPool.Contains(tmp)
            || _tmpPool.Contains(tmp) || !IsApLeaseCurrent(tmp, lease)
            || !TryConfirmApTweenStop(tmp, tmp, lease) || !TryReturnApObject(tmp, lease)) return false;
        try
        {
            tmp.TweenStop();
            EnsureApReturnedOwnerActive(lease);
            tmp.gameObject.SetActive(false);
            EnsureApReturnedOwnerActive(lease);
            tmp.transform.SetParent(_tmpParent.transform);
            EnsureApReturnedOwnerActive(lease);
            tmp.alignment = TextAlignmentOptions.Midline;
            EnsureApReturnedOwnerActive(lease);
            _tmpPool.Enqueue(tmp);
            _enabledTmpPool.Remove(tmp);
            return true;
        }
        catch (Exception) { apTmpUncertain = true; return false; }
    }

    // After Stop invalidates leases, detach only previously registered objects.
    // Common cleanup stops tweens and requests destruction of tracked roots.
    private static bool TryDetachApTmpPoolReferences(string owner)
    {
        if (apTmpUncertain || !ApOwnerIsIntact(owner) || !string.Equals(owner, apOwnershipOwner, StringComparison.Ordinal)) return false;
        try
        {
            foreach (var tmp in apOwnedTmp)
                if (tmp == null || !apCleanupEntries.TryGetValue(tmp.GetInstanceID(), out var entry)
                    || !ReferenceEquals(entry.Component, tmp)) return false;
            var remaining = new Queue<TextMeshProUGUI>(_tmpPool.Where(item => !apOwnedTmp.Contains(item)));
            var enabled = _enabledTmpPool.Where(item => !apOwnedTmp.Contains(item)).ToList();
            if (!ApOwnerIsIntact(owner)) return false;
            _tmpPool = remaining;
            _enabledTmpPool = enabled;
            return ApOwnerIsIntact(owner);
        }
        catch (Exception) { apTmpUncertain = true; return false; }
    }
}
#endif
