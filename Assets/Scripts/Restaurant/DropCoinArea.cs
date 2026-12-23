using Muks.Tween;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

public class DropCoinArea : MonoBehaviour
{
#if UNITY_EDITOR
    // Bound only to a detached, inactive Editor instance before Init. No ambient/global override.
    public interface IEditorSettlementOwner
    {
        object Token { get; }
        bool IsCurrent { get; }
        IDictionary<PointerDownSpriteRenderer, object> Collections { get; }
        PointerDownSpriteRenderer SpawnCoin(Vector3 position, Quaternion rotation);
        void DespawnCoin(PointerDownSpriteRenderer coin);
        void StopAnimation(PointerDownSpriteRenderer coin);
        void MoveX(PointerDownSpriteRenderer coin, float target, float seconds);
        void MoveY(PointerDownSpriteRenderer coin, float target, float seconds, System.Action completed);
        void Idle(PointerDownSpriteRenderer coin, Vector3 target);
        void Collect(PointerDownSpriteRenderer coin, Vector3 target, float seconds, System.Action completed);
        void Sound(ERestaurantFloorType floor, bool collecting);
        object CaptureAccount();
        bool IsAccountCurrent(object account);
        void AddMoney(long amount);
    }
    private IEditorSettlementOwner _editorSettlementOwner;
    private bool _editorSettlementOwnerWasBound;
    public void BindEditorSettlementOwner(IEditorSettlementOwner owner)
    {
        if (owner == null || owner.Token == null || !owner.IsCurrent || gameObject.activeInHierarchy
            || _data != null || _coinList.Count != 0 || _editorSettlementOwnerWasBound)
            throw new System.InvalidOperationException("A fresh inactive coin area and current explicit owner are required.");
        _editorSettlementOwner = owner;
        _editorSettlementOwnerWasBound = true;
    }
    public void ReleaseEditorSettlementOwner(object token)
    {
        if (_editorSettlementOwner == null || !ReferenceEquals(_editorSettlementOwner.Token, token)
            || _editorSettlementOwner.IsCurrent)
            throw new System.InvalidOperationException("Only the ended exact settlement owner may release this area.");
        foreach (var coin in _coinList) _editorSettlementOwner.DespawnCoin(coin);
        _coinList.Clear(); _data = null; _editorSettlementOwner = null;
    }
    public bool IsEditorSettlementOwnedBy(object token) => _editorSettlementOwner != null
        && _editorSettlementOwner.IsCurrent && ReferenceEquals(_editorSettlementOwner.Token, token);
    private void RequireEditorSettlementOwner()
    {
        if (_editorSettlementOwnerWasBound && (_editorSettlementOwner == null || !_editorSettlementOwner.IsCurrent))
            throw new System.InvalidOperationException("Settlement owner ended; production fallback is forbidden.");
    }

    // A failure is attached to the exact AP run, never to the real account.
    // The Editor controller decides whether that same session can be stopped.
    private static void RecordApTransactionFailure(string reason, string expectedOwner = null)
    {
        if (!CustomerPartyManualPlayBootstrap.ApProtectionRequired) return;
        string owner = SessionState.GetString("Panda.AP01.OwnedSessionId", "");
        if (string.IsNullOrEmpty(owner) || (expectedOwner != null && expectedOwner != owner)) return;
        if (!string.IsNullOrEmpty(SessionState.GetString("Panda.AP01.TransactionFailureOwner", ""))) return;
        SessionState.SetString("Panda.AP01.TransactionFailureOwner", owner);
        SessionState.SetString("Panda.AP01.TransactionFailureReason", reason);
    }

    internal static void ReportApTransactionFailure(string reason) => RecordApTransactionFailure(reason);

    public static bool ApTransactionFailed
    {
        get { var owner = SessionState.GetString("Panda.AP01.OwnedSessionId", "");
            return !string.IsNullOrEmpty(owner) && !string.IsNullOrEmpty(SessionState.GetString("Panda.AP01.TransactionFailureOwner", "")); }
    }

    private int _apPendingDrops;
    public sealed class ApDropReservation
    {
        internal DropCoinArea Area;
        internal PointerDownSpriteRenderer Coin;
        internal ObjectPoolManager.ApLeaseToken Lease;
        internal string Owner;
        internal bool HasCoin, Consumed;
    }

    // A table can call this before setting its irreversible CoinDropped flag.
    public bool TryReserveApDrop(out ApDropReservation reservation)
    {
        reservation = null;
        if (_editorSettlementOwner != null || !CustomerPartyManualPlayBootstrap.ApProtectionRequired
            || !ObjectPoolManager.CanStartApCoinSpawn()
            || !ObjectPoolManager.TryCaptureApTransactionOwner(out var owner))
        { RecordApTransactionFailure("drop-reservation-unavailable"); return false; }
        var item = new ApDropReservation { Area = this, Owner = owner, HasCoin = Count + _apPendingDrops < _maxCoinCount };
        if (item.HasCoin && !ObjectPoolManager.TryReserveApCoin(out item.Coin, out item.Lease))
        { RecordApTransactionFailure("drop-reservation-unavailable"); return false; }
        _apPendingDrops++;
        reservation = item;
        return true;
    }

    public void CancelApDrop(ApDropReservation reservation)
    {
        if (reservation == null || !ReferenceEquals(reservation.Area, this) || reservation.Consumed) return;
        if (!ObjectPoolManager.IsApTransactionOwnerCurrent(reservation.Owner))
        { RecordApTransactionFailure("drop-reservation-owner-lost", reservation.Owner); return; }
        reservation.Consumed = true;
        _apPendingDrops--;
        if (reservation.HasCoin && !ObjectPoolManager.TryCancelApCoinReservation(reservation.Coin, reservation.Lease))
            RecordApTransactionFailure("drop-reservation-cancel-unconfirmed");
    }

    public void DropCoinReserved(Vector3 startPos, int moneyValue, bool isolateSoundFailure, ApDropReservation reservation)
    {
        if (reservation == null || !ReferenceEquals(reservation.Area, this) || reservation.Consumed
            || !CustomerPartyManualPlayBootstrap.ApProtectionRequired || !ObjectPoolManager.CanStartApCoinSpawn()
            || !ObjectPoolManager.IsApTransactionOwnerCurrent(reservation.Owner))
        { RecordApTransactionFailure("drop-reservation-invalid", reservation?.Owner); throw new System.InvalidOperationException("AP drop reservation is not current."); }
        if (reservation.HasCoin && !ObjectPoolManager.IsApCoinReservationCurrent(reservation.Coin, reservation.Lease))
        { RecordApTransactionFailure("drop-reservation-invalid", reservation.Owner); throw new System.InvalidOperationException("AP coin lease expired before settlement."); }
        if (reservation.HasCoin && !ObjectPoolManager.TryActivateApCoinReservation(reservation.Coin, reservation.Lease, startPos, Quaternion.identity))
        { RecordApTransactionFailure("drop-activation-unconfirmed", reservation.Owner); throw new System.InvalidOperationException("AP coin activation was not confirmed."); }
        reservation.Consumed = true;
        _apPendingDrops--;
        if (!ObjectPoolManager.IsApTransactionOwnerCurrent(reservation.Owner)
            || (reservation.HasCoin && !ObjectPoolManager.IsApLeaseCurrent(reservation.Coin, reservation.Lease)))
        { RecordApTransactionFailure("drop-owner-lost", reservation.Owner); throw new System.InvalidOperationException("AP coin owner changed before settlement."); }
        try
        {
            _currentMoney += moneyValue;
            _data.SetMoney(_currentMoney);
            if (isolateSoundFailure)
            {
                try { PlayDropSound(); }
                catch (System.Exception error) { LastDropDiagnostic = error.ToString(); }
            }
            else PlayDropSound();
            if (!reservation.HasCoin) return;
            PointerDownSpriteRenderer coin = reservation.Coin;
            var lease = reservation.Lease;
            CollectionOwners.Remove(coin);
            coin.AddEvent(GiveCoin);
            Vector3 targetPos = _dropArea.position;
            targetPos += new Vector3(-(_areaRangeX * 0.5f) + ((_areaRangeX / _maxCoinCount) * Count), 0, 0);
            if (Count < _maxCoinCount)
            {
                _coinList.Add(coin);
                _data.SetCoinCount(Mathf.Clamp(Count, 0, _maxCoinCount));
            }
            StopCoin(coin);
            MoveCoinX(coin, targetPos.x, 0.45f);
            MoveCoinY(coin, targetPos.y, 0.45f, () =>
            {
                if (!ObjectPoolManager.IsApLeaseCurrent(coin, lease)) return;
                if (!_coinList.Contains(coin)) return;
                coin.transform.position = targetPos;
                IdleCoin(coin, targetPos);
            });
        }
        catch (System.Exception)
        {
            // The data setter or later presentation may already have run.
            // Never reverse or retry an unknown game transaction here.
            RecordApTransactionFailure("drop-commit-uncertain", reservation.Owner);
            throw;
        }
    }
#endif

    [Header("Area Options")]
    [SerializeField] private Transform _dropArea;
    [SerializeField] private float _areaRangeX;

    [Space]
    [Header("Coin Options")]
    [SerializeField] private Transform _coinEndTr;
    [SerializeField] private int _maxCoinCount;
    [SerializeField] private float _coinEndTime;
    [SerializeField] private float _coinAnimeInterval;

    [Space]
    [SerializeField] private AudioClip _dropCoinSound;


    private CoinAreaData _data;
    private List<PointerDownSpriteRenderer> _coinList = new List<PointerDownSpriteRenderer>();
    // A collecting image outlives its area during scene changes. A later spawn
    // invalidates only that image lease, not the already-clicked payment.
    private static readonly Dictionary<PointerDownSpriteRenderer, object> _collections = new Dictionary<PointerDownSpriteRenderer, object>();
    private long _currentMoney;
    public long CurrentMoney => _currentMoney;

    public int Count => _coinList.Count;

    private ERestaurantFloorType _floor;


    public void Init(CoinAreaData data, ERestaurantFloorType floor)
    {
#if UNITY_EDITOR
        RequireEditorSettlementOwner();
#endif
        _data = data;
        _currentMoney = 0;
        _floor = floor;
        for (int i = 0; i < _coinList.Count; i++)
        {
            ReturnCoin(_coinList[i]);
        }
        _coinList.Clear();

#if UNITY_EDITOR
        if (_editorSettlementOwner == null)
#endif
        {
            LoadingSceneManager.OnLoadSceneHandler -= OnChangeSceneEvent;
            LoadingSceneManager.OnLoadSceneHandler += OnChangeSceneEvent;
        }
        LoadData(data);
    }


    public void LoadData(CoinAreaData data)
    {
#if UNITY_EDITOR
        RequireEditorSettlementOwner();
#endif
        int count = Mathf.Clamp(data.CoinCount, 0, _maxCoinCount);
        _currentMoney = data.Money;

        for(int i = 0, cnt = _coinList.Count; i < cnt; ++i)
        {
            ReturnCoin(_coinList[i]);
        }
        _coinList.Clear();

        for(int i = 0, cnt = count;  i < cnt; i++)
        {
            int index = i;
            Vector3 targetPos = _dropArea.position;
            targetPos += new Vector3(-(_areaRangeX * 0.5f) + ((_areaRangeX / _maxCoinCount) * index), 0, 0);

            PointerDownSpriteRenderer coin = CreateCoin(targetPos, Quaternion.identity);
            CollectionOwners.Remove(coin);
            IdleCoin(coin, targetPos);
            coin.AddEvent(GiveCoin);
            _coinList.Add(coin);
        }
    }


    public void DropCoin(Vector3 startPos, int moneyValue, bool isolateSoundFailure = false)
    {
#if UNITY_EDITOR
        RequireEditorSettlementOwner();
        bool apDrop = _editorSettlementOwner == null && CustomerPartyManualPlayBootstrap.ApProtectionRequired;
        bool editorOwnedDrop = _editorSettlementOwner != null;
        if (apDrop)
        {
            if (!TryReserveApDrop(out var reservation))
                throw new System.InvalidOperationException("AP coin reservation is unavailable before settlement.");
            try { DropCoinReserved(startPos, moneyValue, isolateSoundFailure, reservation); }
            finally { CancelApDrop(reservation); }
            return;
        }
#endif
        _currentMoney += moneyValue;
        _data.SetMoney(_currentMoney);
        if (isolateSoundFailure)
        {
            try { PlayDropSound(); }
            catch (System.Exception error) { LastDropDiagnostic = error.ToString(); }
        }
        else PlayDropSound();
        // Existing displayed coins also represent subsequent drops at the display cap.
        // Do not create an untracked pooled image which collection cannot return.
        if (Count >= _maxCoinCount) return;
        PointerDownSpriteRenderer coin = CreateCoin(startPos, Quaternion.identity);
#if UNITY_EDITOR
        ObjectPoolManager.ApLeaseToken apDropLease = default;
        if (apDrop && !ObjectPoolManager.TryCaptureApLease(coin, out apDropLease))
            throw new System.InvalidOperationException("AP coin lease could not be confirmed before movement.");
#endif
        CollectionOwners.Remove(coin);
        coin.AddEvent(GiveCoin);
        Vector3 targetPos = _dropArea.position;
        targetPos += new Vector3(-(_areaRangeX * 0.5f) + (( _areaRangeX / _maxCoinCount) * Count), 0, 0);

        if(Count < _maxCoinCount)
        {
            _coinList.Add(coin);
            _data.SetCoinCount(Mathf.Clamp(Count, 0, _maxCoinCount));
        }

        StopCoin(coin);
        MoveCoinX(coin, targetPos.x, 0.45f);
        MoveCoinY(coin, targetPos.y, 0.45f, () =>
        {
#if UNITY_EDITOR
            if (apDrop && !ObjectPoolManager.IsApLeaseCurrent(coin, apDropLease)) return;
            if (!apDrop && !editorOwnedDrop && CustomerPartyManualPlayBootstrap.ApProtectionRequired) return;
#endif
            if (!_coinList.Contains(coin)) return;

            coin.transform.position = targetPos;
            IdleCoin(coin, targetPos);
        });

    }

    public string LastDropDiagnostic { get; private set; }
    private void PlayDropSound()
    {
#if UNITY_EDITOR
        if (_editorSettlementOwner != null) { _editorSettlementOwner.Sound(_floor, false); return; }
#endif
        if (UserInfo.IsFirstTutorialClear)
        {
            EffectType effectType = SoundManager.Instance.GetHallEffectType(_floor, RestaurantType.Hall);
            SoundManager.Instance.PlayEffectAudio(effectType, _dropCoinSound, 0.05f);
        }
        else
        {
            SoundManager.Instance.PlayEffectAudio(EffectType.UI, _dropCoinSound, 0.05f);
        }

    }

    public void OnCoinStealEvent(Vector3 targetPos)
    {
#if UNITY_EDITOR
        if (_editorSettlementOwnerWasBound) throw new System.InvalidOperationException("Coin stealing is outside this owned settlement scope.");
#endif
        if (_coinList.Count <= 0)
            return;

        float endTime = _coinEndTime;
        long currentMoney = _currentMoney;
        _currentMoney = 0;
        _data.SetMoney(_currentMoney);
        _data.SetCoinCount(0);
        EffectType effectType = SoundManager.Instance.GetHallEffectType(_floor, RestaurantType.Hall);
        SoundManager.Instance.PlayEffectAudio(effectType, SoundEffectType.GoldSound);

        for (int i = 0; i < _coinList.Count; i++)
        {
            int coinIndex = i;
            PointerDownSpriteRenderer coin = _coinList[coinIndex];
            coin.TweenStop();
            coin.TweenMove(targetPos, 0.2f, Ease.Smoothstep).
                OnComplete(() =>
                {
                    coin.TweenStop();
                    ObjectPoolManager.Instance.DespawnCoin(coin);
                });

            endTime -= _coinAnimeInterval;
        }
        _coinList.Clear();
    }


    public void GiveCoin()
    {
#if UNITY_EDITOR
        RequireEditorSettlementOwner();
#endif
        if (_coinList.Count <= 0)
            return;

        float endTime = _coinEndTime;
        long currentMoney = _currentMoney;
        int currentCoinCount = Count;
#if UNITY_EDITOR
        var editorOwner = _editorSettlementOwner;
        object editorAccount = editorOwner == null ? null : editorOwner.CaptureAccount();
        bool apCollect = editorOwner == null && CustomerPartyManualPlayBootstrap.ApProtectionRequired;
        ObjectPoolManager.ApLeaseToken[] apLeases = null;
        if (apCollect)
        {
            // Capture all leases before clearing the pending Gold or coin list.
            apLeases = new ObjectPoolManager.ApLeaseToken[_coinList.Count];
            for (int i = 0; i < _coinList.Count; i++)
                if (!ObjectPoolManager.TryCaptureApLease(_coinList[i], out apLeases[i]))
                { RecordApTransactionFailure("collection-lease-unavailable"); throw new System.InvalidOperationException("AP coin lease could not be confirmed before collection."); }
        }
        var backend = editorOwner == null ? Muks.BackEnd.BackendManager.ExistingInstance : null;
#else
        var backend = Muks.BackEnd.BackendManager.ExistingInstance;
#endif
        var account = backend == null ? null : backend.CurrentMailReceiveQuery;
        var collectionOwners = CollectionOwners;
#if UNITY_EDITOR
        try
        {
#endif
        _currentMoney = 0;
        _data.SetMoney(_currentMoney);
        _data.SetCoinCount(0);

#if UNITY_EDITOR
        if (editorOwner != null) editorOwner.Sound(_floor, true);
        else
#endif
        if(UserInfo.IsFirstTutorialClear)
        {
            EffectType effectType = SoundManager.Instance.GetHallEffectType(_floor, RestaurantType.Hall);
            SoundManager.Instance.PlayEffectAudio(effectType, SoundEffectType.GoldSound);
        }
        else
        {
            SoundManager.Instance.PlayEffectAudio(EffectType.UI, SoundEffectType.GoldSound);
        }

        for (int i = 0; i < _coinList.Count; i++)
        {
            int coinIndex = i;
            PointerDownSpriteRenderer coin = _coinList[coinIndex];
            bool collected = false;
            var imageLease = new object();
            collectionOwners[coin] = imageLease;
#if PANDA_QA_PLAYER && !UNITY_EDITOR
            var qaCoinAttempt = AP01PlayerCoinObservation.Begin(coin);
#endif
#if UNITY_EDITOR
            ObjectPoolManager.ApLeaseToken apLease = apCollect ? apLeases[coinIndex] : default;
#endif
            StopCoin(coin);
            CollectCoin(coin, _coinEndTr.position, endTime, () =>
                {
#if UNITY_EDITOR
                    if (apCollect)
                    {
                        if (!ObjectPoolManager.IsApLeaseCurrent(coin, apLease)
                            || !collectionOwners.TryGetValue(coin, out var apImageOwner)
                            || !ReferenceEquals(apImageOwner, imageLease)
                            || coin == null || !coin.gameObject.activeSelf)
                        { RecordApTransactionFailure("collection-callback-lease-expired", apLease.Lease.Owner); return; }
                    }
                    else if (editorOwner == null && CustomerPartyManualPlayBootstrap.ApProtectionRequired)
                        return;
#endif
                    if (collected) return;
                    collected = true;
#if PANDA_QA_PLAYER && !UNITY_EDITOR
                    AP01PlayerCoinObservation.Callback(qaCoinAttempt);
#endif
                    if (collectionOwners.TryGetValue(coin, out var owner) && ReferenceEquals(owner, imageLease))
                    {
                        collectionOwners.Remove(coin);
                        if (coin != null && coin.gameObject.activeSelf)
                        {
#if UNITY_EDITOR
                            if (editorOwner != null) { editorOwner.StopAnimation(coin); editorOwner.DespawnCoin(coin); }
                            else if (apCollect)
                            {
                                if (!ObjectPoolManager.TryReturnApCoin(coin, apLease))
                                { RecordApTransactionFailure("collection-return-unconfirmed", apLease.Lease.Owner); return; }
                            }
                            else
#endif
                            { coin.TweenStop(); ObjectPoolManager.Instance.DespawnCoin(coin); }
                        }
                    }
                    // Money belongs to the account that clicked. A normal stage
                    // transition or area destruction must not discard that amount.
                    long collectedAmount = currentMoney / currentCoinCount
                        + (coinIndex == currentCoinCount - 1 ? currentMoney % currentCoinCount : 0);
#if UNITY_EDITOR
                    if (editorOwner != null)
                    {
                        if (!editorOwner.IsAccountCurrent(editorAccount)) return;
                        editorOwner.AddMoney(collectedAmount);
                        return;
                    }
                    // Returning an object can invoke lifecycle callbacks. Stop
                    // or ownership loss during return must prevent late credit.
                    if (apCollect && !ObjectPoolManager.IsApLeaseOwnerActive(apLease))
                    { RecordApTransactionFailure("collection-owner-lost", apLease.Lease.Owner); return; }
#endif
                    if (!ReferenceEquals(backend, Muks.BackEnd.BackendManager.ExistingInstance)
                        || (!ReferenceEquals(backend, null) && (backend == null || account == null || !backend.IsCurrentGameDataQuery(account))))
                    {
#if UNITY_EDITOR
                        if (apCollect) RecordApTransactionFailure("collection-account-mismatch", apLease.Lease.Owner);
#endif
                        return;
                    }
#if UNITY_EDITOR
                    if (apCollect)
                    {
                        try { UserInfo.AddMoney(collectedAmount); }
                        catch { RecordApTransactionFailure("collection-credit-uncertain", apLease.Lease.Owner); throw; }
                        return;
                    }
#endif
#if PANDA_QA_PLAYER && !UNITY_EDITOR
                    AP01PlayerCoinObservation.CreditStart(qaCoinAttempt, collectedAmount);
                    AP01PlayerGoldLedger.AddObservedMoney(collectedAmount, "COIN_COLLECTION", AP01PlayerCoinObservation.Reference(qaCoinAttempt), AP01PlayerCoinObservation.Reference(qaCoinAttempt));
                    AP01PlayerCoinObservation.CreditReturned(qaCoinAttempt);
                    AP01PlayerTransactionEvidence.Confirmation(AP01PlayerCoinObservation.Reference(qaCoinAttempt), "COIN_CREDIT_CALL_RETURNED", null, collectedAmount, true);
#else
                    UserInfo.AddMoney(collectedAmount);
#endif
                });

            endTime -= _coinAnimeInterval;
        }
        _coinList.Clear();
#if UNITY_EDITOR
        }
        catch
        {
            if (apCollect) RecordApTransactionFailure("collection-schedule-uncertain");
            throw;
        }
#endif
    }


    private void OnChangeSceneEvent()
    {
        DespawnCoin();
        LoadingSceneManager.OnLoadSceneHandler -= OnChangeSceneEvent;
    }


    private void DespawnCoin()
    {
        for(int i = 0, cnt = _coinList.Count; i < cnt; ++i)
        {
            ReturnCoin(_coinList[i]);
        }

        _coinList?.Clear();
    }

    private IDictionary<PointerDownSpriteRenderer, object> CollectionOwners
    {
        get
        {
#if UNITY_EDITOR
            if (_editorSettlementOwner != null) return _editorSettlementOwner.Collections;
#endif
            return _collections;
        }
    }
    private PointerDownSpriteRenderer CreateCoin(Vector3 position, Quaternion rotation)
    {
#if UNITY_EDITOR
        if (_editorSettlementOwner != null) return _editorSettlementOwner.SpawnCoin(position, rotation);
#endif
        return ObjectPoolManager.Instance.SpawnCoin(position, rotation);
    }
    private void ReturnCoin(PointerDownSpriteRenderer coin)
    {
#if UNITY_EDITOR
        if (_editorSettlementOwner != null) { _editorSettlementOwner.DespawnCoin(coin); return; }
#endif
        ObjectPoolManager.Instance.DespawnCoin(coin);
    }
    private void StopCoin(PointerDownSpriteRenderer coin)
    {
#if UNITY_EDITOR
        if (_editorSettlementOwner != null) { _editorSettlementOwner.StopAnimation(coin); return; }
#endif
        coin.TweenStop();
    }
    private void MoveCoinX(PointerDownSpriteRenderer coin, float target, float seconds)
    {
#if UNITY_EDITOR
        if (_editorSettlementOwner != null) { _editorSettlementOwner.MoveX(coin, target, seconds); return; }
#endif
        coin.TweenMoveX(target, seconds);
    }
    private void MoveCoinY(PointerDownSpriteRenderer coin, float target, float seconds, System.Action completed)
    {
#if UNITY_EDITOR
        if (_editorSettlementOwner != null) { _editorSettlementOwner.MoveY(coin, target, seconds, completed); return; }
#endif
        coin.TweenMoveY(target, seconds, Ease.InBack).OnComplete(completed);
    }
    private void IdleCoin(PointerDownSpriteRenderer coin, Vector3 target)
    {
#if UNITY_EDITOR
        if (_editorSettlementOwner != null) { _editorSettlementOwner.Idle(coin, target); return; }
#endif
        coin.TweenMove(target + new Vector3(0, 0.2f, 0), 2f, Ease.Smootherstep).Loop(LoopType.Yoyo);
    }
    private void CollectCoin(PointerDownSpriteRenderer coin, Vector3 target, float seconds, System.Action completed)
    {
#if UNITY_EDITOR
        if (_editorSettlementOwner != null) { _editorSettlementOwner.Collect(coin, target, seconds, completed); return; }
#endif
        coin.TweenMove(target, seconds, Ease.Smoothstep).OnComplete(completed);
    }
}
