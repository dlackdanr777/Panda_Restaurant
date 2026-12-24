#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Muks.Tween;
using UnityEditor;
using UnityEngine;

public partial class ObjectPoolManager
{
    internal const string ApCoinPrefabKey = "ObjectPool/Coin";
    // This key is necessary but not sufficient: every actual create must also
    // pass the current asset, script and component fingerprint below.
    private static readonly string[] ApApprovedPrefabs = { ApCoinPrefabKey };
    private static readonly HashSet<PointerDownSpriteRenderer> apOwnedCoins = new HashSet<PointerDownSpriteRenderer>();
    private static readonly HashSet<int> apCoinComponentIds = new HashSet<int>();
    private static readonly HashSet<int> apCoinGameObjectIds = new HashSet<int>();
    // A reserved coin has an active lease but is not yet visible or in the
    // enabled list. It is still included in apOwnedCoins for Stop cleanup.
    private static readonly Dictionary<PointerDownSpriteRenderer, ApLeaseToken> apReservedCoins = new Dictionary<PointerDownSpriteRenderer, ApLeaseToken>();
    private static GameObject apInactiveCoinRoot;
    private static int apInactiveCoinRootId;
    private static bool apCoinCreationUncertain, apCoinCleanupRequested, apCoinCleanupRequestCompleted, apCoinCleanupFailed;
    private static AP01PoolOwnership apOwnership;
    private static string apOwnershipOwner;
    private const string ApPreStartOwnerKey = "Panda.AP01.PoolPreStartOwner";
    private const string ApPreStartStateKey = "Panda.AP01.PoolPreStartState";
    private static string apPreStartOwner;
    private static bool apPreStartMayCreate;

    public readonly struct ApLeaseToken
    {
        internal readonly AP01PoolOwnership.Lease Lease;
        internal ApLeaseToken(AP01PoolOwnership.Lease lease) { Lease = lease; }
    }

    private static bool ApOwnerIsIntact(string owner)
    {
        return !string.IsNullOrEmpty(owner)
            && CustomerPartyManualPlayBootstrap.HasExactApFenceOwner(owner)
            && SessionState.GetBool(CustomerPartyManualPlayBootstrap.SessionKey, false)
            && string.Equals(owner, SessionState.GetString("Panda.PartyManual.OwnerNonce", ""), StringComparison.Ordinal)
            && string.Equals(owner, SessionState.GetString("Panda.AP01.MemoryStateOwner", ""), StringComparison.Ordinal);
    }

    private static bool ApOwnerIsRunning(string owner) => ApOwnerIsIntact(owner)
        && !SessionState.GetBool("Panda.AP01.StopRequested", false);

    // This witnesses only a same-domain, pre-Play start attempt. Losing the
    // static half (including domain reload) can never establish non-creation.
    public static bool TryBeginApPreStart(string owner)
    {
        if (string.IsNullOrEmpty(owner) || EditorApplication.isPlayingOrWillChangePlaymode
            || !string.Equals(owner, SessionState.GetString("Panda.AP01.OwnedSessionId", ""), StringComparison.Ordinal)
            || SessionState.GetBool(CustomerPartyManualPlayBootstrap.SessionKey, false)
            || !string.IsNullOrEmpty(SessionState.GetString(ApPreStartOwnerKey, ""))
            || !string.IsNullOrEmpty(SessionState.GetString(ApPreStartStateKey, ""))
            || !string.IsNullOrEmpty(apPreStartOwner) || apOwnership != null || apOwnedCoins.Count != 0
            || !ReferenceEquals(apInactiveCoinRoot, null)) return false;
        if (CustomerPartyManualPlayBootstrap.ApExternalFenceArmed
            ? !CustomerPartyManualPlayBootstrap.HasExactApFenceOwner(owner)
            : !string.IsNullOrEmpty(SessionState.GetString("Panda.AP01.ExternalFenceOwner", ""))) return false;
        apPreStartOwner = owner; apPreStartMayCreate = false;
        SessionState.SetString(ApPreStartOwnerKey, owner);
        SessionState.SetString(ApPreStartStateKey, "preparing");
        return true;
    }

    public static bool TryConfirmApPreStartUncreated(string owner)
    {
        if (string.IsNullOrEmpty(owner) || apPreStartMayCreate
            || !string.Equals(owner, apPreStartOwner, StringComparison.Ordinal)
            || !string.Equals(owner, SessionState.GetString(ApPreStartOwnerKey, ""), StringComparison.Ordinal)
            || !string.Equals("preparing", SessionState.GetString(ApPreStartStateKey, ""), StringComparison.Ordinal)
            || !string.Equals(owner, SessionState.GetString("Panda.AP01.OwnedSessionId", ""), StringComparison.Ordinal)
            || EditorApplication.isPlayingOrWillChangePlaymode
            || SessionState.GetBool(CustomerPartyManualPlayBootstrap.SessionKey, false)
            || apOwnership != null || apOwnedCoins.Count != 0 || !ReferenceEquals(apInactiveCoinRoot, null)) return false;
        return CustomerPartyManualPlayBootstrap.ApExternalFenceArmed
            ? CustomerPartyManualPlayBootstrap.HasExactApFenceOwner(owner)
            : string.IsNullOrEmpty(SessionState.GetString("Panda.AP01.ExternalFenceOwner", ""));
    }

    public static bool MarkApMayCreate(string owner)
    {
        if (!TryConfirmApPreStartUncreated(owner)) return false;
        // The in-process bit also prevents a stale SessionState rollback from
        // converting an attempted launch back into a pre-start success.
        apPreStartMayCreate = true;
        SessionState.SetString(ApPreStartStateKey, "may-create");
        return true;
    }

    public static bool TryClearApPreStartUncreated(string owner)
    {
        if (!TryConfirmApPreStartUncreated(owner)) return false;
        SessionState.EraseString(ApPreStartOwnerKey);
        SessionState.EraseString(ApPreStartStateKey);
        apPreStartOwner = null;
        return true;
    }

    // Binds an in-memory registry only if there is no pre-existing pool to
    // adopt. A domain reload drops this registry and all APIs then fail closed.
    private static void TryPrepareApOwnershipFromMarkers()
    {
        if (apOwnership != null || _instance != null) return;
        var owner = SessionState.GetString("Panda.AP01.OwnedSessionId", "");
        if (!ApOwnerIsRunning(owner)) return;
        if (!APTweenEditorBridge.TryInstall(TryEnterApTweenUpdate, ExitApLeaseCallback,
            MarkApTweenUpdateFailed, StopApWaitFromReference, CompleteApWait))
        {
            apTweenUncertain = true;
            throw new InvalidOperationException("AP Tween bridge is unavailable or owned by a different handler.");
        }
        apOwnershipOwner = owner;
        apOwnership = new AP01PoolOwnership(owner, ApOwnerIsIntact, ApApprovedPrefabs);
    }

    // This check is intended to be made *before* Instantiate. The production
    // allocator is currently blocked unconditionally; there is no bypass.
    internal static bool IsApPrefabApprovedBeforeCreation(string prefabKey)
        => apOwnership != null && ApOwnerIsRunning(apOwnershipOwner)
            // This validator currently inspects multiple assets. Never call it
            // for a non-coin key merely because the ownership allow-list was
            // expanded; each future candidate needs its own reviewed pre-load gate.
            && string.Equals(prefabKey, ApCoinPrefabKey, StringComparison.Ordinal)
            && apOwnership.MayCreate(apOwnershipOwner, prefabKey)
            && AP01PoolAssetValidator.IsPrefabCreationApproved(prefabKey)
            && ApCoinPrefabMatches();

    private static bool ApHashMatches(string path, string expected)
    {
        try
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return string.Equals(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", ""), expected, StringComparison.Ordinal);
        }
        catch (Exception) { return false; }
    }

    private static bool ApCoinPrefabMatches()
    {
        const string prefabPath = "Assets/Resources/ObjectPool/Coin.prefab";
        if (_coinPrefab == null || AssetDatabase.GetAssetPath(_coinPrefab) != prefabPath
            || AssetDatabase.AssetPathToGUID(prefabPath) != "c5ec60f07e45f2e40b4d2449645367a6"
            || AssetDatabase.GUIDToAssetPath("f7568fe40097c6a4099303d55c2c4b08") != "Assets/Scripts/Restaurant/PointerDownSpriteRenderer.cs"
            || !ApHashMatches(prefabPath, "ADC9D358D19DF7ADEE91D1624C3A9CD9BFCE3379139211EDC0D22F06E776A9BD")
            || !ApHashMatches(prefabPath + ".meta", "346F9BCBE1B407D1836A679AE88340584F177637DFF9E401CE34FECE9B1DD0BB")
            || !ApHashMatches("Assets/Scripts/Restaurant/PointerDown.cs", "4E1A4EFFD1D306D74396247E84B1D9DFD1C879F846C4B63FAA6F6F58AC641AD7")
            || !ApHashMatches("Assets/Scripts/Restaurant/PointerDown.cs.meta", "5A4CEDF7B463A5CA861A1BD261B2DBABCCA25B34C252208776C598F5CAACD485")
            || !ApHashMatches("Assets/Scripts/Restaurant/PointerDownSpriteRenderer.cs", "FCD3CB7A38A48AC60B96D053BBE024B21C523C821A036E1A255D74F771DDF2CA")
            || !ApHashMatches("Assets/Scripts/Restaurant/PointerDownSpriteRenderer.cs.meta", "69FC1EAD773C621F87859312BBBC356D09897749FCA00A1E9EE1E8490FBD647B")
            || !ApHashMatches("Assets/Sprites/UI/UI공통 이미지/재화.png", "04B731A894B8335953361DD927318D926461B3D345CF00C4E12AC7D542190455")
            || !ApHashMatches("Assets/Sprites/UI/UI공통 이미지/재화.png.meta", "4B5D302AC94C3508F12D5BD905244F02657AD361D55409FB5E13AD1BAD0511D1")) return false;
        var parts = _coinPrefab.GetComponentsInChildren<Component>(true);
        if (parts.Length != 4 || parts.Any(part => part == null || part.gameObject != _coinPrefab.gameObject)) return false;
        return parts.Count(p => p.GetType() == typeof(Transform)) == 1
            && parts.Count(p => p.GetType() == typeof(SpriteRenderer)) == 1
            && parts.Count(p => p.GetType() == typeof(BoxCollider2D)) == 1
            && parts.Count(p => p.GetType() == typeof(PointerDownSpriteRenderer)) == 1
            && _coinPrefab.SpriteRenderer != null
            && _coinPrefab.SpriteRenderer == _coinPrefab.GetComponent<SpriteRenderer>()
            && _coinPrefab.SpriteRenderer.sprite != null
            && AssetDatabase.GetAssetPath(_coinPrefab.SpriteRenderer.sprite) == "Assets/Sprites/UI/UI공통 이미지/재화.png";
    }

    // Called only from the AP CoinPooling / exhaustion paths. The inactive
    // parent is an additional fence, not a claim about Unity serialization.
    private static PointerDownSpriteRenderer CreateApCoinBeforeActivation()
    {
        if (!IsApPrefabApprovedBeforeCreation(ApCoinPrefabKey) || _coinParent == null)
            throw new InvalidOperationException("AP coin prefab or owner is not verified before Instantiate.");
        bool complete = false;
        try
        {
            if (apInactiveCoinRoot == null)
            {
                apInactiveCoinRoot = new GameObject("AP Coin Creation Fence");
                apInactiveCoinRootId = apInactiveCoinRoot.GetInstanceID();
                apInactiveCoinRoot.SetActive(false);
                apInactiveCoinRoot.transform.SetParent(_instance.transform);
                if (!ApTrackOwnedObject(apInactiveCoinRoot.transform, apInactiveCoinRoot, () => { }))
                    throw new InvalidOperationException("AP coin creation root tracking failed; cleanup remains uncertain.");
            }
            var coin = Instantiate(_coinPrefab, apInactiveCoinRoot.transform);
            // Retain exact Unity references and IDs before ownership registration.
            // If Instantiate throws without returning a reference, uncertainty is
            // sticky and cleanup cannot be declared successful.
            apOwnedCoins.Add(coin);
            apCoinComponentIds.Add(coin.GetInstanceID());
            apCoinGameObjectIds.Add(coin.gameObject.GetInstanceID());
            if (!ApTrackOwnedObject(coin, coin.gameObject, () => { if (coin != null) { coin.TweenStop(); coin.RemoveAllEvent(); } }))
                throw new InvalidOperationException("AP coin cleanup tracking failed; creation remains uncertain.");
            if (!TryRecordApCreated(ApCoinPrefabKey, coin))
                throw new InvalidOperationException("AP coin created but ownership registration failed; cleanup remains unverified.");
            coin.gameObject.SetActive(false);
            coin.transform.SetParent(_coinParent.transform);
            complete = true;
            return coin;
        }
        finally { if (!complete) apCoinCreationUncertain = true; }
    }

    private PointerDownSpriteRenderer SpawnApCoin(Vector3 pos, Quaternion rot)
    {
        // Use the same owner/lease and queue-preservation contract as the
        // transaction path. A failed activation remains tracked and uncertain.
        if (!TryReserveApCoin(out var coin, out var token))
            throw new InvalidOperationException("AP coin reservation failed; spawn remains blocked.");
        if (!TryActivateApCoinReservation(coin, token, pos, rot))
        {
            apCoinCreationUncertain = true;
            throw new InvalidOperationException("AP coin activation failed; cleanup remains unverified.");
        }
        return coin;
    }

    // Reserve the actual inactive object and its lease before a settlement
    // mutates Gold or Stage data. Today the common pool remains disabled and
    // CanStartApCoinSpawn returns false; do not bypass that gate.
    internal static bool TryReserveApCoin(out PointerDownSpriteRenderer coin, out ApLeaseToken token)
    {
        coin = null; token = default;
        if (!CanStartApCoinSpawn() || _instance == null || _coinParent == null
            || apCoinCleanupRequested || apCoinCleanupFailed || apCoinCreationUncertain) return false;
        try
        {
            bool queued = _coinPool.Count != 0;
            coin = queued ? _coinPool.Peek() : CreateApCoinBeforeActivation();
            // Never dequeue a foreign or otherwise unapproved object.
            if (coin == null || coin.gameObject.activeSelf || !apOwnedCoins.Contains(coin)
                || apReservedCoins.ContainsKey(coin) || !TryBorrowApObject(coin, out token))
            { apCoinCreationUncertain = true; return false; }
            if (queued) _coinPool.Dequeue();
            apReservedCoins.Add(coin, token);
            return true;
        }
        catch (Exception) { apCoinCreationUncertain = true; return false; }
    }

    internal static bool IsApCoinReservationCurrent(PointerDownSpriteRenderer coin, ApLeaseToken token)
        => coin != null && apReservedCoins.TryGetValue(coin, out var reserved)
            && reserved.Lease.Owner == token.Lease.Owner && reserved.Lease.ObjectId == token.Lease.ObjectId
            && reserved.Lease.Generation == token.Lease.Generation && IsApLeaseCurrent(coin, token);

    internal static bool TryActivateApCoinReservation(PointerDownSpriteRenderer coin, ApLeaseToken token, Vector3 pos, Quaternion rot)
    {
        if (!IsApCoinReservationCurrent(coin, token) || coin.gameObject.activeSelf) return false;
        try
        {
            coin.transform.SetPositionAndRotation(pos, rot);
            _enabledCoinPool.Add(coin);
            coin.gameObject.SetActive(true);
            apReservedCoins.Remove(coin);
            return true;
        }
        catch (Exception) { apCoinCreationUncertain = true; return false; }
    }

    internal static bool TryCancelApCoinReservation(PointerDownSpriteRenderer coin, ApLeaseToken token)
    {
        // Ownership loss and Stop leave the object in tracked cleanup; never
        // hand it to another session or infer cancellation from missing state.
        if (!IsApCoinReservationCurrent(coin, token) || coin.gameObject.activeSelf) return false;
        try
        {
            if (!TryReturnApObject(coin, token)) return false;
            apReservedCoins.Remove(coin);
            _coinPool.Enqueue(coin);
            return true;
        }
        catch (Exception) { apCoinCreationUncertain = true; return false; }
    }

    public static bool TryReturnApCoin(PointerDownSpriteRenderer coin, ApLeaseToken token)
    {
        if (coin == null || _coinParent == null || !apOwnedCoins.Contains(coin)
            || !_enabledCoinPool.Contains(coin) || !IsApLeaseCurrent(coin, token)
            || !TryConfirmApTweenStop(coin, coin, token) || !TryReturnApObject(coin, token)) return false;
        try
        {
            coin.gameObject.SetActive(false);
            if (!TryConfirmApTweenStop(coin, coin, token, true))
                throw new InvalidOperationException("AP coin Tween ownership changed during deactivation.");
            coin.TweenStop();
            coin.RemoveAllEvent();
            coin.transform.SetParent(_coinParent.transform);
            _coinPool.Enqueue(coin);
            _enabledCoinPool.Remove(coin);
            return true;
        }
        // The lease has already been returned above. An exception may leave
        // activation, callbacks, parent or shared queues only partly updated.
        catch (Exception) { apCoinCreationUncertain = true; return false; }
    }

    // An asset decision is necessary but is not proof of whole-pool setup,
    // transaction completion or teardown. Keep the final fence closed until
    // those independent contracts have been demonstrated for this run.
    internal static bool CanStartApCoinSpawn()
    {
        // The full-session contract is not validated. Do not invoke the asset
        // validator while closed: it can load assets and run callbacks. A
        // future opening must first review the validator and reintroduce all
        // owner, cleanup, asset and code-basis prerequisites as a single gate.
        return false;
    }

    // A reservation without a visible coin still belongs to one exact run.
    // Never use the current run as a replacement for the captured owner.
    internal static bool TryCaptureApTransactionOwner(out string owner)
    {
        owner = apOwnershipOwner;
        if (apOwnership == null || !ApOwnerIsRunning(owner)
            || !apOwnership.IsOwnerActive(owner)) { owner = null; return false; }
        return true;
    }

    internal static bool IsApTransactionOwnerCurrent(string owner)
        => !string.IsNullOrEmpty(owner) && apOwnership != null
            && string.Equals(owner, apOwnershipOwner, StringComparison.Ordinal)
            && ApOwnerIsRunning(owner) && apOwnership.IsOwnerActive(owner);

    internal static bool TryRecordApCreated(string prefabKey, UnityEngine.Object obj)
        => obj != null && IsApPrefabApprovedBeforeCreation(prefabKey)
            && apOwnership.RegisterCreated(apOwnershipOwner, prefabKey, obj.GetInstanceID());

    internal static bool TryBorrowApObject(UnityEngine.Object obj, out ApLeaseToken token)
    {
        token = default;
        if (obj == null || apOwnership == null || !ApOwnerIsRunning(apOwnershipOwner)
            || ApTweenUpdateInProgress(obj)
            || !apOwnership.TryBorrow(apOwnershipOwner, obj.GetInstanceID(), out var lease)) return false;
        token = new ApLeaseToken(lease);
        return true;
    }

    public static bool TryCaptureApLease(UnityEngine.Object obj, out ApLeaseToken token)
    {
        token = default;
        if (obj == null || apOwnership == null || !ApOwnerIsRunning(apOwnershipOwner)
            || !apOwnership.TryCapture(apOwnershipOwner, obj.GetInstanceID(), out var lease)) return false;
        token = new ApLeaseToken(lease);
        return true;
    }

    public static bool IsApLeaseCurrent(UnityEngine.Object obj, ApLeaseToken token)
        => obj != null && apOwnership != null && ApOwnerIsRunning(apOwnershipOwner)
            && token.Lease.ObjectId == obj.GetInstanceID() && apOwnership.IsCurrent(token.Lease);

    // Allows an already validated callback to recheck its original owner after
    // a return; it is not proof that the old object lease is still current.
    public static bool IsApLeaseOwnerActive(ApLeaseToken token)
        => apOwnership != null && ApOwnerIsRunning(apOwnershipOwner)
            && string.Equals(token.Lease.Owner, apOwnershipOwner, StringComparison.Ordinal)
            && apOwnership.IsOwnerActive(apOwnershipOwner);

    internal static bool TryReturnApObject(UnityEngine.Object obj, ApLeaseToken token)
        => IsApLeaseCurrent(obj, token) && apOwnership.TryReturn(token.Lease);

    public static bool TryStopApPoolOwnership(string owner)
        => apOwnership != null && ApOwnerIsIntact(owner)
            && string.Equals(owner, apOwnershipOwner, StringComparison.Ordinal)
            && apOwnership.TryStop(owner);

    // Detach this owner's coin reservations and queues. Tracked coin objects
    // are destroyed only by TryRequestApTrackedPoolCleanup; true here means
    // this phase completed, not that coin destruction has been requested or
    // observed. An untracked object is not touched and makes cleanup fail.
    // The method never accesses ObjectPoolManager.Instance.
    public static bool TryRequestApCoinCleanup(string owner)
    {
        if (apOwnership == null || !ApOwnerIsIntact(owner)
            || !string.Equals(owner, apOwnershipOwner, StringComparison.Ordinal)
            || !apOwnership.TryStop(owner) || apCoinCleanupFailed) return false;
        if (apCoinCleanupRequested) return apCoinCleanupRequestCompleted && !apCoinCleanupFailed;
        apCoinCleanupRequested = true;
        try
        {
            // A retained reference alone does not prove that its current
            // descendants are AP-owned. Leave unknown hierarchies untouched.
            if (apInactiveCoinRoot != null && !apCleanupEntries.ContainsKey(apInactiveCoinRoot.transform.GetInstanceID()))
            { apCoinCleanupFailed = true; return false; }
            foreach (var coin in apOwnedCoins)
                if (coin != null && !apCleanupEntries.ContainsKey(coin.GetInstanceID()))
                { apCoinCleanupFailed = true; return false; }
            _coinPool = new Queue<PointerDownSpriteRenderer>(_coinPool.Where(coin => !apOwnedCoins.Contains(coin)));
            _enabledCoinPool.RemoveAll(coin => apOwnedCoins.Contains(coin));
            apReservedCoins.Clear(); // all entries belong to the exact owner checked above
            if (!ApOwnerIsIntact(owner)) { apCoinCleanupFailed = true; return false; }
            // The common tracker owns cancellation, hierarchy checks and
            // destruction for both the root and every registered coin.
            apCoinCleanupRequestCompleted = true;
            return !apCoinCleanupFailed;
        }
        catch (Exception) { apCoinCleanupFailed = true; return false; }
    }

    // No zero-object or missing-registry inference: a positive creation record,
    // exact owner, same-domain state and observed absence of each ID are needed.
    public static bool TryConfirmApCoinCleanup(string owner)
    {
        if (apOwnership == null || !ApOwnerIsIntact(owner)
            || !string.Equals(owner, apOwnershipOwner, StringComparison.Ordinal)
            || !apCoinCleanupRequested || !apCoinCleanupRequestCompleted || apCoinCleanupFailed || apCoinCreationUncertain
            || apCoinComponentIds.Count == 0 || apCoinComponentIds.Count != apCoinGameObjectIds.Count) return false;
        try
        {
            if (Resources.FindObjectsOfTypeAll<PointerDownSpriteRenderer>()
                .Any(coin => coin != null && apCoinComponentIds.Contains(coin.GetInstanceID()))) return false;
            if (Resources.FindObjectsOfTypeAll<GameObject>()
                .Any(go => go != null && (apCoinGameObjectIds.Contains(go.GetInstanceID()) || go.GetInstanceID() == apInactiveCoinRootId))) return false;
            return !_coinPool.Any(coin => coin != null && apCoinComponentIds.Contains(coin.GetInstanceID()))
                && !_enabledCoinPool.Any(coin => coin != null && apCoinComponentIds.Contains(coin.GetInstanceID()));
        }
        catch (Exception) { return false; }
    }

    // No real Unity ownership/destruction observer is connected yet. An empty
    // model or a lost static registry is never evidence of successful cleanup.
    public static bool TryConfirmApPoolCleanup(string owner) => TryConfirmApTrackedPoolCleanup(owner);
}
#endif
