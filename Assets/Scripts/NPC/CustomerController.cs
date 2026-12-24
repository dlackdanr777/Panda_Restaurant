using Muks.PathFinding.AStar;
using Muks.WeightedRandom;
using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.UI;

public partial class CustomerController : MonoBehaviour
{
    private const string TIME_TAG = "customerBreakTime";


    public event Action OnChangeCustomerHandler;
    public event Action OnGuideCustomerHandler;

    [Header("Components")]
    [SerializeField] private TableManager _tableManager;
    [SerializeField] private FeverSystem _feverSystem;
    [SerializeField] private UIAddCutomerController _uiController;
    public Image MarketerSkillEffect => _uiController.MarketerSkillEffect;
    [SerializeField] private SatisfactionSystem _satisfactionSystem;
    [SerializeField] private UICustomerTutorial _uiCustomerTutorial;

    [Space]
    [Header("Option")]
    [Range(1, 10)][SerializeField] private int _lineSpacingGrid;
    [SerializeField] private Transform _startLine;
    [SerializeField] private List<Vector3> _specialCustomerTargetPosList;
    [SerializeField] private Transform[] _gatecrasherCustomer2TargetPos;





    private GatecrasherCustomer[] _gatecrasherCustomers = new global::GatecrasherCustomer[(int)ERestaurantFloorType.Length];
#if UNITY_EDITOR
    private readonly Action[] _apGatecrasherReturns = new Action[(int)ERestaurantFloorType.Length];
#endif

    private void AssignGatecrasherCustomer(int floorIndex)
    {
        var customer = ObjectPoolManager.Instance.SpawnGatecrasherCustomer(GameManager.Instance.OutDoorPos, Quaternion.identity);
#if UNITY_EDITOR
        // Bind controller-side removal to the lease issued for this spawn.
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
            _apGatecrasherReturns[floorIndex] = ObjectPoolManager.CaptureApExceptionalCustomerReturn(customer);
#endif
        _gatecrasherCustomers[floorIndex] = customer;
    }
    private bool _breakCustomerEnabled = true;



    // Lifetime ownership includes entering, waiting and seated visits. This is a
    // registry only; CustomerPartyQueue owns waiting order, capacity and persistence.
    private readonly List<CustomerVisitParty> _visitParties = new List<CustomerVisitParty>();
    private object _visitExecution = new object();
    internal object VisitExecution => _visitExecution;
    public string LastVisitDiagnostic { get; private set; }
    internal bool IsVisitExecutionCurrent(object execution) => execution != null
        && ReferenceEquals(execution, _visitExecution);
    internal void RegisterVisitParty(CustomerVisitParty party) { _visitParties.Add(party); }
    internal void UnregisterVisitParty(CustomerVisitParty party, bool preserveWaitingSave)
    { _visitParties.Remove(party); OnWaitingPartyEnded(party, preserveWaitingSave); }

    internal bool CreateSingleVisit(NormalCustomer customer)
    {
        bool created = CustomerVisitParty.TryCreate(this, new[] { customer }, out _, out string reason);
        LastVisitDiagnostic = reason;
        return created;
    }

    internal bool TryGetSingleVisit(NormalCustomer customer, bool requireUnseated, out CustomerVisitMember member)
    {
        member = customer == null ? null : customer.VisitMember;
        var party = member?.Party;
        if (party == null || !party.IsActive || !ReferenceEquals(party.Owner, this))
            LastVisitDiagnostic = "InvalidVisit";
        else if (party.Members.Count != 1)
            LastVisitDiagnostic = "UnsupportedPartySize";
        else if (!ReferenceEquals(party.Members[0], member) || !member.IsVisitCurrent)
            LastVisitDiagnostic = "VisitMemberMismatch";
        else if (requireUnseated && party.CurrentUse != null)
            LastVisitDiagnostic = "VisitAlreadySeated";
        else { LastVisitDiagnostic = "SingleVisitAccepted"; return true; }
        member = null;
        return false;
    }

    internal void EndVisitParties()
    {
        bool restoring = _restoringWaiting;
        _restoringWaiting = true;
        try
        {
            while (_visitParties.Count > 0)
            {
                var party = _visitParties[_visitParties.Count - 1];
                party.End(); ReturnPartyMembers(party);
            }
            _waitingTeams.Clear();
            InvalidateWaitingSnapshots();
        }
        finally { _restoringWaiting = restoring; }
    }

    private void OnEnable()
    {
        EndVisitParties();
        _visitExecution = new object();
        LoadingSceneManager.OnLoadSceneHandler += EndVisitExecution;
        UserInfo.OnWaitingPartiesLoaded += OnWaitingPartiesLoaded;
    }

    private void OnWaitingPartiesLoaded(EStage stage)
    {
        if (stage == UserInfo.CurrentStage && _visitExecution != null) LoadWaitingCustomers();
    }

    private void EndVisitExecution()
    {
        _visitExecution = null;
        EndVisitParties();
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
            for (int i = 0; i < _gatecrasherCustomers.Length; ++i)
            { _gatecrasherCustomers[i] = null; _apGatecrasherReturns[i] = null; }
#endif
    }

    private void OnDisable()
    {
        EndVisitExecution();
        LoadingSceneManager.OnLoadSceneHandler -= EndVisitExecution;
        UserInfo.OnWaitingPartiesLoaded -= OnWaitingPartiesLoaded;
    }

    private void OnDestroy() { OnDisable(); }

    private bool RefreshVisitParties()
    {
        using var lease = ListPool<CustomerVisitParty>.Get(out var visits);
        visits.AddRange(_visitParties);
        bool current = true;
        for (int i = visits.Count - 1; i >= 0; i--)
            if (!visits[i].IsActive) current = false; // EndCore may reenter and change either list.
        return current;
    }

    public Transform[] _GatecrasherCustomer2TargetPos => _gatecrasherCustomer2TargetPos;
    public GatecrasherCustomer[] GatecrasherCustomer => _gatecrasherCustomers;



    //// UI관련 변수
    private static readonly ProfilerMarker UpdateMarker =
        new ProfilerMarker("Restaurant.CustomerController.Update");

    public event Action OnAddCustomerHandler;
    public event Action OnAddTabCountHandler;
    public event Action OnMaxCustomerHandler;

    private int _tabCount = 0;
    public int TabCount => _tabCount;


    public void AddTabCount()
    {
        if (GameManager.Instance.TotalTabCount - 1 <= _tabCount)
        {
            if (IsMaxCount)
            {
                OnMaxCustomerHandler?.Invoke();
                return;
            }

            _tabCount = 0; // Consume the existing complete call opportunity even on allocation failure.
            TryAddCustomerCore(out bool created);
            if (created) OnAddCustomerHandler?.Invoke();
            return;
        }
        _tabCount++;
        OnAddTabCountHandler?.Invoke();
    }

    private static readonly ProfilerMarker CandidateMarker = new ProfilerMarker("CustomerController.BuildCandidates");
    public void AddCustomer() => TryAddCustomer();

    // False also stops a fill operation after a technical failure: never redraw
    // a representative or companion to conceal a failed team allocation.
    public bool TryAddCustomer() => TryAddCustomerCore(out _);

    private bool TryAddCustomerCore(out bool created)
    {
        created = false;
        if (IsMaxCount || _visitExecution == null)
            return false;
        using var normalLease = ListPool<NormalCustomerData>.Get(out var normalCustomerDataList);
        using var specialLease = ListPool<SpecialCustomerData>.Get(out var specialCustomerDataList);
        using var gateLease = ListPool<GatecrasherCustomerData>.Get(out var gatecrasherCustomerDataList);
        int cnt = GameManager.Instance.AddPromotionCustomer;
        // Promotions must snapshot eligibility before the first spawn can change it.
        bool exceptionalReady = cnt > 1;
        using (CandidateMarker.Auto())
        {
            CustomerDataManager.Instance.FillAppearNormalCustomers(normalCustomerDataList);
            bool sensitive = _satisfactionSystem.CheckCustomerTendency(CustomerTendencyType.Sensitive);
            bool highlySensitive = _satisfactionSystem.CheckCustomerTendency(CustomerTendencyType.HighlySensitive);
            if (!sensitive || !highlySensitive)
            {
                int kept = 0;
                for (int i = 0; i < normalCustomerDataList.Count; i++)
                {
                    var candidate = normalCustomerDataList[i];
                    if ((!sensitive && candidate.TendencyType == CustomerTendencyType.Sensitive)
                        || (!highlySensitive && candidate.TendencyType == CustomerTendencyType.HighlySensitive)) continue;
                    normalCustomerDataList[kept++] = candidate;
                }
                // No writes when none qualify: keep the original fallback population.
                if (kept > 0) normalCustomerDataList.RemoveRange(kept, normalCustomerDataList.Count - kept);
            }
            if (exceptionalReady)
                CustomerDataManager.Instance.FillExceptionalCustomers(specialCustomerDataList, gatecrasherCustomerDataList);
        }
        for (int i = 0; i < cnt; i++)
        {
            if (IsMaxCount)
                break;

            int randSpawnProbability = UnityEngine.Random.Range(0, 100);
            float timer = TimeManager.Instance.GetTime(TIME_TAG);
            if (!UserInfo.IsTutorialStart && !GameManager.Instance.IsMiniGameStart && _breakCustomerEnabled && timer <= 0 && randSpawnProbability < ConstValue.DEFAULT_EXCEPTIONAL_CUSTOMER_SPAWN_PERCENT)
            {
                CustomerData getData;
                using (CandidateMarker.Auto())
                {
                    if (!exceptionalReady)
                    {
                        CustomerDataManager.Instance.FillExceptionalCustomers(specialCustomerDataList, gatecrasherCustomerDataList);
                        exceptionalReady = true;
                    }
                    using var weightedLease = GenericPool<WeightedRandom<CustomerData>>.Get(out var weights);
                    try
                    {
                        foreach (var special in specialCustomerDataList)
                            weights.Add(special, special.SpawnChance * GameManager.Instance.AddSpecialCustomerSpawnMul);
                        foreach (var gate in gatecrasherCustomerDataList)
                            weights.Add(gate, gate.SpawnChance);
                        // Keep the original probability redraw; substituting a normal spawn changes RNG.
                        if (weights.Count == 0) { i--; continue; }
                        using var sortLease = ListPool<KeyValuePair<CustomerData, float>>.Get(out var scratch);
                        getData = weights.GetRamdomItem(scratch);
                    }
                    finally { weights.GetList().Clear(); }
                }
                ERestaurantFloorType visitFloor = (ERestaurantFloorType)UnityEngine.Random.Range(0, (int)UserInfo.GetUnlockFloor(UserInfo.CurrentStage) + 1);
                //TODO: 나중에 삭제 후 위에꺼 쓰기(임시로 1층만 사용)
                //ERestaurantFloorType visitFloor = ERestaurantFloorType.Floor1;
                if (getData is SpecialCustomerData)
                {
                    TimeManager.Instance.SetTime(TIME_TAG, ConstValue.DEFAULT_CUSTOMER_BREAK_TIME);
                    _breakCustomerEnabled = false;
                    SpecialCustomer specialCustomer = ObjectPoolManager.Instance.SpawnSpecialCustomer(GameManager.Instance.OutDoorPos, Quaternion.identity);
                    specialCustomer.transform.position = GameManager.Instance.OutDoorPos;
                    specialCustomer.SetData(getData, this, _tableManager);
                    specialCustomer.SetVisitFloor(visitFloor);
                    specialCustomer.SetFeverSystem(_feverSystem);
                    specialCustomer.StartEvent(_specialCustomerTargetPosList, OnCustomerEvent);
                    UserInfo.AddVisitSpecialCustomerCount();
                    _uiCustomerTutorial.ShowTutorial(getData);
                }
                else if (getData is GatecrasherCustomerData)
                {
                    TimeManager.Instance.SetTime(TIME_TAG, ConstValue.DEFAULT_CUSTOMER_BREAK_TIME);
                    _breakCustomerEnabled = false;

                    int floorIndex = (int)visitFloor;
                    AssignGatecrasherCustomer(floorIndex);
                    _gatecrasherCustomers[floorIndex].transform.position = GameManager.Instance.OutDoorPos;
                    _gatecrasherCustomers[floorIndex].SetData(getData, this, _tableManager);
                    _gatecrasherCustomers[floorIndex].SetVisitFloor(visitFloor);
                    if (getData is GatecrasherCustomer1Data)
                    {
                        _gatecrasherCustomers[floorIndex].StartGatecreasherCustomer1Event(_tableManager.GetDropCoinAreaList(visitFloor), _specialCustomerTargetPosList, OnCustomerEvent, () => _uiCustomerTutorial.ShowTutorial(getData));
                    }
                    else if (getData is GatecrasherCustomer2Data)
                    {
                        _uiCustomerTutorial.ShowTutorial(getData);
                        _gatecrasherCustomers[floorIndex].StartGatecreasherCustomer2Event(_gatecrasherCustomer2TargetPos[(int)visitFloor].position, _tableManager, OnCustomerEvent);
                    }
                }
            }

            else
            {
                if (normalCustomerDataList.Count == 0) { LastVisitDiagnostic = "NoAvailableGeneralCustomer"; return false; }
                int randInt = UnityEngine.Random.Range(0, normalCustomerDataList.Count);
                NormalCustomerData customerData = normalCustomerDataList[randInt];
                var members = SelectNaturalPartyMembers(customerData, normalCustomerDataList);
                if (!SpawnWaitingParty(members, false, out _, false)) return false;
                UserInfo.AddPromotionCount();
            }
            created = true;
            OnChangeCustomerHandler?.Invoke();
        }
        return created;
    }



    private void Awake()
    {
        _queueOwner = this;
        _breakCustomerEnabled = true;
        OnChangeCustomerHandler += UpdateWaitingCustomerSave;
    }

    private void Start()
    {
        LoadWaitingCustomers();
    }

    private void Update()
    {
        using (UpdateMarker.Auto())
        {
            bool visitsCurrent = RefreshVisitParties();
            TickPartyClocksCore(Time.timeAsDouble, visitsCurrent);
            CheckGatecrasherCustomer();
        }
    }


    private void CheckGatecrasherCustomer()
    {
        if (!UserInfo.IsTutorialStart)
            return;

        for (int i = 0, cnt = _gatecrasherCustomers.Length; i < cnt; i++)
        {
            if (_gatecrasherCustomers[i] == null)
                continue;

#if UNITY_EDITOR
            if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
            {
                var returnForSpawn = _apGatecrasherReturns[i];
                if (returnForSpawn == null) throw new InvalidOperationException("AP gatecrasher return lease is unavailable.");
                returnForSpawn();
                _apGatecrasherReturns[i] = null;
            }
            else
#endif
                ObjectPoolManager.Instance.DespawnGatecrasherCustomer(_gatecrasherCustomers[i]);
            _gatecrasherCustomers[i] = null;
        }

    }


    private void OnCustomerEvent(Customer customer)
    {
        _breakCustomerEnabled = true;

        for (int i = 0, cnt = _gatecrasherCustomers.Length; i < cnt; ++i)
        {
            if (_gatecrasherCustomers[i] != customer)
                continue;

            _gatecrasherCustomers[i] = null;
#if UNITY_EDITOR
            if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) _apGatecrasherReturns[i] = null;
#endif
            return;
        }

    }


    public void SpawnCustomer(string id)
    {
        CustomerData data = CustomerDataManager.Instance.GetCustomerData(id);
        _uiCustomerTutorial.ShowTutorial(data);

        ERestaurantFloorType visitFloor = (ERestaurantFloorType)UnityEngine.Random.Range(0, (int)UserInfo.GetUnlockFloor(UserInfo.CurrentStage) + 1);
        //TODO: 나중에 삭제 후 위에꺼 쓰기(임시로 1층만 사용)
        //ERestaurantFloorType visitFloor = ERestaurantFloorType.Floor1;
        int floorIndex = (int)visitFloor;
        if (data is GatecrasherCustomer1Data)
        {
            AssignGatecrasherCustomer(floorIndex);
            _gatecrasherCustomers[floorIndex].SetData(data, this, _tableManager);
            _gatecrasherCustomers[floorIndex].SetVisitFloor(visitFloor);
            _gatecrasherCustomers[floorIndex].StartGatecreasherCustomer1Event(_tableManager.GetDropCoinAreaList(visitFloor), _specialCustomerTargetPosList, OnCustomerEvent);
        }
        else if (data is GatecrasherCustomer2Data)
        {
            AssignGatecrasherCustomer(floorIndex);
            _gatecrasherCustomers[floorIndex].SetData(data, this, _tableManager);
            _gatecrasherCustomers[floorIndex].SetVisitFloor(visitFloor);
            _gatecrasherCustomers[floorIndex].StartGatecreasherCustomer2Event(_gatecrasherCustomer2TargetPos[(int)visitFloor].position, _tableManager, OnCustomerEvent);
        }

        else if (data is SpecialCustomerData)
        {
            SpecialCustomer specialCustomer = ObjectPoolManager.Instance.SpawnSpecialCustomer(GameManager.Instance.OutDoorPos, Quaternion.identity);
            specialCustomer.SetData(data, this, _tableManager);
            specialCustomer.SetVisitFloor(visitFloor);
            specialCustomer.SetFeverSystem(_feverSystem);
            specialCustomer.StartEvent(_specialCustomerTargetPosList, OnCustomerEvent);
        }

        else
        {
            if (SpawnWaitingParty(new[] { data.Id }, false, out _, false)) UserInfo.AddPromotionCount();
        }
        OnChangeCustomerHandler?.Invoke();
    }
}
