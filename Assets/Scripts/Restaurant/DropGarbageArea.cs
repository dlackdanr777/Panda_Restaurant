using Muks.Tween;
using System;
using System.Collections.Generic;
using UnityEngine;

public class DropGarbageArea : MonoBehaviour
{
    public event Action OnChangeGarbageCountHandler;

    [Header("Area Options")]
    [SerializeField] private Transform _dropArea;
    [SerializeField] private float _areaRangeX;

    [Space]
    [Header("Coin Options")]
    [SerializeField] private int _maxGarbageCount;
    [SerializeField] private float _garbageEndTime;

    [Space]
    [Header("Audios")]
    [SerializeField] private AudioClip _cleanSound;

    
    private GarbageAreaData _garbageData;
    private List<PointerDownSpriteRenderer> _garbageList = new List<PointerDownSpriteRenderer>();
    public int Count => _garbageList.Count;
    private Vector3[] _rotate = new Vector3[7];

    private ERestaurantFloorType _floor;

    public void Init(GarbageAreaData data, ERestaurantFloorType floor)
    {
        _floor = floor;
        _rotate[0] = new Vector3(0, 0, 0);
        _rotate[1] = new Vector3(0, 0, 90);
        _rotate[2] = new Vector3(0, 0, 180);
        _rotate[3] = new Vector3(0, 0, 270);
        _rotate[4] = new Vector3(0, 0, -90);
        _rotate[5] = new Vector3(0, 0, -180);
        _rotate[6] = new Vector3(0, 0, -270);

        LoadingSceneManager.OnLoadSceneHandler += OnChangeSceneEvent;
        LoadData(data);
    }


    private void LoadData(GarbageAreaData data)
    {
        _garbageData = data;

        if (_maxGarbageCount <= 0)
        {
            DebugLog.LogWarning("DropGarbageArea: _maxGarbageCount가 0 이하입니다.");
            return;
        }

        int count = Mathf.Clamp(_garbageData.Count, 0, _maxGarbageCount);

#if UNITY_EDITOR
        ReturnGarbageList();
#else
        for (int i = 0, cnt = _garbageList.Count; i < cnt; ++i)
            ObjectPoolManager.Instance.DespawnGarbage(_garbageList[i]);
#endif
        _garbageList.Clear();

        for (int i = 0, cnt = count; i < cnt; i++)
        {
            int index = i;
            Vector3 targetPos = _dropArea.position;
            targetPos += new Vector3(-(_areaRangeX * 0.5f) + ((_areaRangeX / _maxGarbageCount) * index), 0, 0);

#if UNITY_EDITOR
            RejectNormalSpawnWithRetainedApGarbage();
#endif
            PointerDownSpriteRenderer garbage = ObjectPoolManager.Instance.SpawnGarbage(targetPos, Quaternion.identity);
#if UNITY_EDITOR
            RememberApGarbage(garbage);
            ObjectPoolManager.ApLeaseToken apLoadedLease = default;
            bool apHasLoadedLease = apGarbageLeases != null && apGarbageLeases.TryGetValue(garbage, out apLoadedLease);
#endif
            garbage.TweenMove(targetPos + new Vector3(0, 0.2f, 0), 2f, Ease.Smootherstep).Loop(LoopType.Yoyo);
#if UNITY_EDITOR
            if (apHasLoadedLease) EnsureCapturedGarbageCurrent(garbage, apLoadedLease);
#endif
#if UNITY_EDITOR
            AddGarbageEvent(garbage);
#else
            garbage.AddEvent(CleanGarbage);
#endif
            _garbageList.Add(garbage);
        }

        if(0 < _garbageList.Count)
            OnChangeGarbageCountHandler?.Invoke();
    }


    public void DropGarbage(Vector3 startPos)
    {
        if (_maxGarbageCount <= 0)
        {
            DebugLog.LogWarning("DropGarbageArea: _maxGarbageCount가 0 이하입니다.");
            return;
        }

#if UNITY_EDITOR
        // The original overflow path leaves an extra unlisted lease; this is
        // an AP-only unsupported boundary, not a claim of gameplay equivalence.
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired && Count >= _maxGarbageCount)
            throw new InvalidOperationException("AP garbage area is full; no untracked excess lease is allowed.");
#endif
#if UNITY_EDITOR
        RejectNormalSpawnWithRetainedApGarbage();
#endif
        PointerDownSpriteRenderer garbage = ObjectPoolManager.Instance.SpawnGarbage(startPos, Quaternion.identity);
#if UNITY_EDITOR
        RememberApGarbage(garbage);
        ObjectPoolManager.ApLeaseToken apLandingLease = default;
        bool apHasLandingLease = apGarbageLeases != null && apGarbageLeases.TryGetValue(garbage, out apLandingLease);
#endif
        garbage.SpriteRenderer.color = Color.white;

        Vector3 targetPos = _dropArea.position;
        targetPos += new Vector3(-(_areaRangeX * 0.5f) + ((_areaRangeX / _maxGarbageCount) * _garbageList.Count), 0, 0);

        if (Count < _maxGarbageCount)
        {
            _garbageList.Add(garbage);
            _garbageData.SetCount(Mathf.Clamp(Count, 0, _maxGarbageCount));
        }

#if UNITY_EDITOR
        if (apHasLandingLease) EnsureCapturedGarbageCurrent(garbage, apLandingLease);
#endif
        Action onLanding = () =>
        {
            if (transform == null)
                return;

            if (_maxGarbageCount < _garbageList.Count)
            {
                garbage.TweenStop();
#if UNITY_EDITOR
                ReturnGarbage(garbage);
#else
                ObjectPoolManager.Instance.DespawnGarbage(garbage);
#endif
                return;
            }

#if UNITY_EDITOR
            AddGarbageEvent(garbage);
#else
            garbage.AddEvent(CleanGarbage);
#endif
            garbage.transform.position = targetPos;
            garbage.TweenMove(targetPos + new Vector3(0, 0.2f, 0), 2f, Ease.Smootherstep).Loop(LoopType.Yoyo);
            OnChangeGarbageCountHandler?.Invoke();
        };
#if UNITY_EDITOR
        onLanding = WrapGarbageCallback(garbage, onLanding);
#endif
        garbage.TweenStop();
#if UNITY_EDITOR
        if (apHasLandingLease) EnsureCapturedGarbageCurrent(garbage, apLandingLease);
#endif
        garbage.TweenRotate(_rotate[UnityEngine.Random.Range(0, _rotate.Length)], 0.5f, Ease.InQuad);
#if UNITY_EDITOR
        if (apHasLandingLease) EnsureCapturedGarbageCurrent(garbage, apLandingLease);
#endif
        garbage.TweenMoveX(targetPos.x, 0.5f);
#if UNITY_EDITOR
        if (apHasLandingLease) EnsureCapturedGarbageCurrent(garbage, apLandingLease);
#endif
        garbage.TweenMoveY(targetPos.y, 0.5f, Ease.InBack).OnComplete(onLanding);
    }


    public string LastCleanupDiagnostic { get; private set; }
    public void CleanGarbage()
    {
        if (_garbageList.Count <= 0)
            return;

        var cleaning = _garbageList.ToArray();
#if UNITY_EDITOR
        Dictionary<PointerDownSpriteRenderer, ObjectPoolManager.ApLeaseToken> capturedCleaningLeases = null;
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired || (apGarbageLeases != null && apGarbageLeases.Count != 0))
        {
            capturedCleaningLeases = new Dictionary<PointerDownSpriteRenderer, ObjectPoolManager.ApLeaseToken>();
            foreach (var item in cleaning)
                if (item != null && apGarbageLeases != null && apGarbageLeases.TryGetValue(item, out var captured))
                    capturedCleaningLeases.Add(item, captured);
                else
                { ObjectPoolManager.MarkApGarbageUncertain(); throw new InvalidOperationException("AP cleaning has no captured lease."); }
        }
#endif
        _garbageList.Clear();
        _garbageData.SetCount(0);
        try { UserInfo.AddCleanCount(); }
        catch (Exception error) { LastCleanupDiagnostic = error.ToString(); }

        try {

        if(UserInfo.IsFirstTutorialClear)
        {
             EffectType effectType = SoundManager.Instance.GetHallEffectType(_floor, RestaurantType.Hall);
             SoundManager.Instance.PlayEffectAudio(effectType, _cleanSound);
        }
        else
        {
            SoundManager.Instance.PlayEffectAudio(EffectType.UI, _cleanSound);
        }

        } catch (Exception error) { LastCleanupDiagnostic = error.ToString(); }
        for (int i = 0; i < cleaning.Length; i++)
        {
            int index = i;
            PointerDownSpriteRenderer garbage = cleaning[index];
#if UNITY_EDITOR
            ObjectPoolManager.ApLeaseToken capturedLease = default;
            if (capturedCleaningLeases != null && capturedCleaningLeases.TryGetValue(garbage, out capturedLease))
                EnsureCapturedGarbageCurrent(garbage, capturedLease);
#endif
#if UNITY_EDITOR
            RemoveGarbageEvent(garbage);
#else
            garbage.RemoveEvent(CleanGarbage);
#endif
            garbage.TweenStop();
#if UNITY_EDITOR
            if (capturedCleaningLeases != null && capturedCleaningLeases.TryGetValue(garbage, out capturedLease))
                EnsureCapturedGarbageCurrent(garbage, capturedLease);
#endif
            garbage.SpriteRenderer.TweenAlpha(0, _garbageEndTime, Ease.Smoothstep);
#if UNITY_EDITOR
            if (capturedCleaningLeases != null && capturedCleaningLeases.TryGetValue(garbage, out capturedLease))
                EnsureCapturedGarbageCurrent(garbage, capturedLease);
#endif
            float targetY = garbage.transform.position.y + 8;
            Action onCleaned = () =>
            {
                garbage.TweenStop();
#if UNITY_EDITOR
                ReturnGarbage(garbage);
#else
                ObjectPoolManager.Instance.DespawnGarbage(garbage);
#endif
            };
#if UNITY_EDITOR
            onCleaned = WrapGarbageCallback(garbage, onCleaned);
#endif
            garbage.TweenMoveY(targetY, _garbageEndTime, Ease.Smoothstep).OnComplete(onCleaned);

        }
        try { OnChangeGarbageCountHandler?.Invoke(); } catch (Exception error) { LastCleanupDiagnostic = error.ToString(); }
    }


    private void OnChangeSceneEvent()
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired || (apGarbageLeases != null && apGarbageLeases.Count != 0))
        {
            try { DespawnGarbage(); }
            finally { LoadingSceneManager.OnLoadSceneHandler -= OnChangeSceneEvent; }
            return;
        }
#endif
        DespawnGarbage();
        LoadingSceneManager.OnLoadSceneHandler -= OnChangeSceneEvent;
    }

    private void OnDestroy()
    {
        LoadingSceneManager.OnLoadSceneHandler -= OnChangeSceneEvent;

        for (int i = 0, cnt = _garbageList.Count; i < cnt; ++i)
        {
            if (_garbageList[i] != null)
#if UNITY_EDITOR
                RemoveGarbageEvent(_garbageList[i]);
#else
                _garbageList[i].RemoveEvent(CleanGarbage);
#endif
        }
    }


    private void DespawnGarbage()
    {
#if UNITY_EDITOR
        ReturnGarbageList();
#else
        for (int i = 0, cnt = _garbageList.Count; i < cnt; ++i)
            ObjectPoolManager.Instance.DespawnGarbage(_garbageList[i]);
#endif

        _garbageList?.Clear();
    }

#if UNITY_EDITOR
    private Dictionary<PointerDownSpriteRenderer, ObjectPoolManager.ApLeaseToken> apGarbageLeases;
    private Dictionary<PointerDownSpriteRenderer, Action> apGarbageEvents;
    private void EnsureCapturedGarbageCurrent(PointerDownSpriteRenderer garbage, ObjectPoolManager.ApLeaseToken expected)
    {
        if (garbage == null || (apGarbageLeases == null || !apGarbageLeases.TryGetValue(garbage, out var actual))
            || expected.Lease.Owner != actual.Lease.Owner || expected.Lease.ObjectId != actual.Lease.ObjectId
            || expected.Lease.Generation != actual.Lease.Generation || !ObjectPoolManager.IsApLeaseCurrent(garbage, expected))
        { ObjectPoolManager.MarkApGarbageUncertain(); throw new InvalidOperationException("AP garbage lease changed during callback."); }
    }
    private void RejectNormalSpawnWithRetainedApGarbage()
    {
        if (!CustomerPartyManualPlayBootstrap.ApProtectionRequired && apGarbageLeases != null && apGarbageLeases.Count != 0)
        { ObjectPoolManager.MarkApGarbageUncertain(); throw new InvalidOperationException("AP garbage ownership remains unresolved."); }
    }
    private void RememberApGarbage(PointerDownSpriteRenderer garbage)
    {
        if (!CustomerPartyManualPlayBootstrap.ApProtectionRequired) return;
        if (garbage == null || (apGarbageLeases != null && apGarbageLeases.ContainsKey(garbage))
            || !ObjectPoolManager.TryCaptureApLease(garbage, out var lease))
        { ObjectPoolManager.MarkApGarbageUncertain(); throw new InvalidOperationException("AP garbage lease unavailable."); }
        if (apGarbageLeases == null) apGarbageLeases = new Dictionary<PointerDownSpriteRenderer, ObjectPoolManager.ApLeaseToken>();
        apGarbageLeases.Add(garbage, lease);
    }
#endif
#if UNITY_EDITOR
    private void ReturnGarbageList()
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired || (apGarbageLeases != null && apGarbageLeases.Count != 0))
        {
            var snapshot = _garbageList.ToArray();
            var leases = new ObjectPoolManager.ApLeaseToken[snapshot.Length];
            for (int i = 0; i < snapshot.Length; i++)
                if (snapshot[i] == null || apGarbageLeases == null || !apGarbageLeases.TryGetValue(snapshot[i], out leases[i]))
                { ObjectPoolManager.MarkApGarbageUncertain(); throw new InvalidOperationException("AP garbage batch lease missing."); }
            for (int i = 0; i < snapshot.Length; i++)
            {
                EnsureCapturedGarbageCurrent(snapshot[i], leases[i]);
                ReturnGarbage(snapshot[i]);
                if (_garbageList.Count != snapshot.Length)
                { ObjectPoolManager.MarkApGarbageUncertain(); throw new InvalidOperationException("AP garbage list changed during batch return."); }
                for (int j = 0; j < snapshot.Length; j++)
                    if (!ReferenceEquals(_garbageList[j], snapshot[j]))
                    { ObjectPoolManager.MarkApGarbageUncertain(); throw new InvalidOperationException("AP garbage list changed during batch return."); }
            }
            return;
        }
#endif
        for (int i = 0, cnt = _garbageList.Count; i < cnt; ++i)
            ReturnGarbage(_garbageList[i]);
    }
    private void ReturnGarbage(PointerDownSpriteRenderer garbage)
    {
#if UNITY_EDITOR
        if (garbage != null && ObjectPoolManager.TryGetApExecutingActorLease(garbage, out var callbackLease))
            EnsureCapturedGarbageCurrent(garbage, callbackLease);
        if (garbage != null && apGarbageLeases != null && apGarbageLeases.TryGetValue(garbage, out var lease))
        {
            if (!ObjectPoolManager.TryReturnApGarbage(garbage, lease))
                throw new InvalidOperationException("AP garbage return was not confirmed.");
            apGarbageLeases.Remove(garbage); apGarbageEvents?.Remove(garbage);
            return;
        }
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
        { ObjectPoolManager.MarkApGarbageUncertain(); throw new InvalidOperationException("AP garbage return has no captured lease."); }
#endif
        ObjectPoolManager.Instance.DespawnGarbage(garbage);
    }
    private Action WrapGarbageCallback(PointerDownSpriteRenderer garbage, Action action)
    {
#if UNITY_EDITOR
        if (garbage != null && apGarbageLeases != null && apGarbageLeases.ContainsKey(garbage))
            return ObjectPoolManager.CaptureApActorCallback(garbage, action);
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
        { ObjectPoolManager.MarkApGarbageUncertain(); throw new InvalidOperationException("AP garbage callback has no captured lease."); }
#endif
        return action;
    }
    private void AddGarbageEvent(PointerDownSpriteRenderer garbage)
    {
#if UNITY_EDITOR
        if (garbage != null && apGarbageLeases != null && apGarbageLeases.ContainsKey(garbage))
        {
            Action handler = WrapGarbageCallback(garbage, CleanGarbage);
            if (apGarbageEvents != null && apGarbageEvents.ContainsKey(garbage))
            { ObjectPoolManager.MarkApGarbageUncertain(); throw new InvalidOperationException("AP garbage event already registered."); }
            if (apGarbageEvents == null) apGarbageEvents = new Dictionary<PointerDownSpriteRenderer, Action>();
            apGarbageEvents.Add(garbage, handler); garbage.AddEvent(handler); return;
        }
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
        { ObjectPoolManager.MarkApGarbageUncertain(); throw new InvalidOperationException("AP garbage event has no captured lease."); }
#endif
        garbage.AddEvent(CleanGarbage);
    }
    private void RemoveGarbageEvent(PointerDownSpriteRenderer garbage)
    {
#if UNITY_EDITOR
        if (garbage != null && apGarbageLeases != null && apGarbageLeases.ContainsKey(garbage))
        {
            if (apGarbageEvents != null && apGarbageEvents.TryGetValue(garbage, out var handler))
            { garbage.RemoveEvent(handler); apGarbageEvents.Remove(garbage); }
            return;
        }
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
        { ObjectPoolManager.MarkApGarbageUncertain(); throw new InvalidOperationException("AP garbage event removal has no lease."); }
#endif
        garbage.RemoveEvent(CleanGarbage);
    }
#endif
}
