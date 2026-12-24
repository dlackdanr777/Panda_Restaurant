using BackEnd;
using Muks.BackEnd;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Unity.Profiling;

public class GameManager : MonoBehaviour
{
    private const int TargetFrameRate = 120;

    private static readonly ProfilerMarker SaveDataPreparationMarker =
        new ProfilerMarker("Panda.Backend.GameDataPreparation");

    public static GameManager Instance
    {
        get
        {
            if (_instance == null)
            {
                GameObject obj = new GameObject("GameManager");
                _instance = obj.AddComponent<GameManager>();
                DontDestroyOnLoad(_instance.gameObject);
            }

            return _instance;
        }
    }
    private static GameManager _instance;
    private Coroutine _stageAutosaveRoutine;
    private Func<bool> _pendingStageSave;
    private int _autosaveGeneration;
    public static bool HasInstance => _instance != null;

    public static bool TryGetExistingInstance(out GameManager instance)
    {
        instance = _instance;
        return instance != null;
    }

    public event Action OnChangeTipPerMinuteHandler;
    public event Action OnChangeScoreHandler;
    public event Action OnChangeStaffSkillValueHandler;
    public event Action OnChangeMaxWaitCustomerCountHandler;

    private readonly StaffSkillEffectRegistry _staffSkillEffectRegistry =
        new StaffSkillEffectRegistry();
    public StaffSkillEffectRegistry StaffSkillEffectRegistry => _staffSkillEffectRegistry;
    public int ActiveStaffSkillEffectSourceCount => _staffSkillEffectRegistry.TotalSourceCount;

    private readonly FeverRuntimeContext _feverRuntimeContext =
        new FeverRuntimeContext();
    public FeverRuntimeContext FeverRuntimeContext => _feverRuntimeContext;

    public Vector2 OutDoorPos => new Vector2(24.6f, 7.64f);

    private bool _isMiniGameStart;
    public bool IsMiniGameStart => _isMiniGameStart;
    public bool SetMiniGameStart(bool value) => _isMiniGameStart = value;


    [SerializeField] private int _totalTabCount = 8;
    public int TotalTabCount => _totalTabCount;

    [SerializeField] private float _foodPriceMul = 0;

    private float[] _foodTypePriceMul = new float[(int)FoodType.Length];


    [SerializeField] private float _totalAddSpeedMul = 0;

    private int _addPromotionCustomer = 1;
    public int AddPromotionCustomer => _addPromotionCustomer;

    private int _maxWaitCustomerCount = 10;
    public int MaxWaitCustomerCount => Mathf.Clamp(_maxWaitCustomerCount + _addGachaItemWaitCustomerMaxCount /*+ _addEquipStaffMaxWaitCustomerCount*/, 0, 30);
    public float AddCustomerSpeedMul => 1 + _totalAddSpeedMul + (0.01f * _addGachaItemCustomerSpeedPercent);
    public float AddSpecialCustomerSpawnMul => 1;
    public float AddGatecrasherCustomerDamageMul => 1;
    

    [SerializeField] private float _cookingSpeedMul = 1;
    public float SubCookingTime => _addGachaItemAllCookingTimeMul;


    public int AddScore => _addFurnitureScore + _addKitchenUtensilScore + _addGiveGachaItemScore;
    // FOOD_TIP_POLICY_2026_08_19_V1
    private const float BaseFoodTipMultiplier = 0.5f;
    public float TipMul => BaseFoodTipMultiplier;

    public int TipPerMinute => _addEquipFurnitureTipPerMinute + _addEquipKitchenUtensilTipPerMinute + _addGiveGachaItemTipPerMinute;
    public int MaxTipVolume => Math.Max(3000, _addEquipFurnitureMaxTipVolume + _addEquipKitchenUtensilTipVolume);

    public float AddFerverTime => _addGachaItemFeverTime;

    [SerializeField] private int _addFurnitureScore;
    [SerializeField] private int _addEquipFurnitureCookSpeedMul;
    [SerializeField] private int _addEquipFurnitureTipPerMinute;
    [SerializeField] private int _addEquipFurnitureMaxTipVolume;

    [SerializeField] private int _addKitchenUtensilScore;
    [SerializeField] private float _addEquipKitchenUtensilCookSpeedMul;
    [SerializeField] private int _addEquipKitchenUtensilTipPerMinute;
    [SerializeField] private int _addEquipKitchenUtensilTipVolume;
    [SerializeField] private float[] _addEquipKitchenUtensilDishWashSpeedMul = new float[(int)ERestaurantFloorType.Length]; // 주방기구 설비 효과 - 설거지 속도 증가 n%

    private float[,] _addSetFoodPriceMul = new float[(int)ERestaurantFloorType.Length, (int)FoodType.Length]; //음식 가격 증가 비율
    private float[,] _addSetCookSpeedMul = new float[(int)ERestaurantFloorType.Length, (int)FoodType.Length]; //음식 조리 속도





    [SerializeField] private int _addGiveGachaItemScore;
    [SerializeField] private int _addGiveGachaItemTipPerMinute;
    [SerializeField] private int _addGiveRecipeMiniGameTime;


    [SerializeField] private float _addGachaItemCustomerSpeedPercent; //손님 스피드 상승 n% (UPGRADE01)

    [SerializeField] private float _addGachaItemAllCookingTimeMul; //전체 요리 시간 n% 단축 (UPGRADE02)
    [SerializeField] private Dictionary<FoodType, float> _addGachaItemFoodCookingTimeMulDic = new Dictionary<FoodType, float>(); //속성 요리 시간 n%초 단축 (UPGRADE03 ~ 09)

    [SerializeField] private float _addGachaItemAllFoodPriceMul; //전체 음식 가격 증가 n% (UPGRADE10)
    private Dictionary<FoodType, float> _addGachaItemFoodPriceMulDic = new Dictionary<FoodType, float>(); //속성 음식 가격 증가 n% (UPGRADE11 ~ 17)

    [SerializeField] private float _addGachaItemStaffSkillTime; //전체 스탭 스킬 유지 시간 증가(+) (UPGRADE18)
    [SerializeField] private Dictionary<StaffGroupType, float> _addGachaItemStaffSkillTimeDic = new Dictionary<StaffGroupType, float>(); //스탭 스킬 타임 증가 n% (UPGRADE18 ~ 24)

    [SerializeField] private Dictionary<StaffGroupType, float> _addGachaItemStaffSpeedMulDic = new Dictionary<StaffGroupType, float>(); //스탭 스피드 증가 n% (UPGRADE25 ~ 28)

    [SerializeField] private float _addGachaItemFeverTime; //피버 타임 시간 증가 + (UPGRADE29)

    [SerializeField] private int _addGachaItemWaitCustomerMaxCount; //최대 줄서기 손님 증가 + (UPGRADE30)

    private Dictionary<UpgradeType, float> _upgradeTypeValueDic = new Dictionary<UpgradeType, float>()
    {
        { UpgradeType.UPGRADE01, 0 },
        { UpgradeType.UPGRADE02, 0 },
        { UpgradeType.UPGRADE03, 0 },
        { UpgradeType.UPGRADE04, 0 },
        { UpgradeType.UPGRADE05, 0 },
        { UpgradeType.UPGRADE06, 0 },
        { UpgradeType.UPGRADE07, 0 },
        { UpgradeType.UPGRADE08, 0 },
        { UpgradeType.UPGRADE09, 0 },
        { UpgradeType.UPGRADE10, 0 },
        { UpgradeType.UPGRADE11, 0 },
        { UpgradeType.UPGRADE12, 0 },
        { UpgradeType.UPGRADE13, 0 },
        { UpgradeType.UPGRADE14, 0 },
        { UpgradeType.UPGRADE15, 0 },
        { UpgradeType.UPGRADE16, 0 },
        { UpgradeType.UPGRADE17, 0 },
        { UpgradeType.UPGRADE18, 0 },
        { UpgradeType.UPGRADE19, 0 },
        { UpgradeType.UPGRADE20, 0 },
        { UpgradeType.UPGRADE21, 0 },
        { UpgradeType.UPGRADE22, 0 },
        { UpgradeType.UPGRADE23, 0 },
        { UpgradeType.UPGRADE24, 0 },
        { UpgradeType.UPGRADE25, 0 },
        { UpgradeType.UPGRADE26, 0 },
        { UpgradeType.UPGRADE27, 0 },
        { UpgradeType.UPGRADE28, 0 },
        { UpgradeType.UPGRADE29, 0 },
        { UpgradeType.UPGRADE30, 0 },
        {UpgradeType.None, 0}
    };


    public void OnChangeScoreEvent()
    {
        OnChangeScoreHandler?.Invoke();
    }


    public float GetStaffSpeedMul(StaffGroupType type)
    {
        if (_addGachaItemStaffSpeedMulDic.TryGetValue(type, out float value))
            return _totalAddSpeedMul + (value * 0.01f);

        DebugLog.LogError("스탭 스피드 증가 효과를 찾을 수 없습니다: " + type);
        return _totalAddSpeedMul;
    }

    public float GetStaffMoveSpeedMul(StaffGroupType type)
    {
        return GetStaffSpeedMul(type);
    }

    public float GetStaffWorkSpeedMul()
    {
        return _totalAddSpeedMul;
    }

    public float GetGuardEliminationSpeedMul()
    {
        return GetStaffSpeedMul(StaffGroupType.Guard);
    }

    public float GetStaffSkillTimeMul(StaffGroupType type)
    {
        if (_addGachaItemStaffSkillTimeDic.TryGetValue(type, out float value))
            return (_addGachaItemStaffSkillTime * 0.01f) + (value * 0.01f);

        DebugLog.LogError("스탭 스킬 시간 증가 효과를 찾을 수 없습니다: " + type);
        return 0;
    }

    public float GetGachaItemUpgradeValue(UpgradeType type)
    {
        if (_upgradeTypeValueDic.TryGetValue(type, out float value))
            return value;

        DebugLog.LogError("업그레이드 타입을 찾을 수 없습니다: " + type);
        return 0;
    }
    
    public float GetEquipKitchenUtensilDishWashSpeedMul(ERestaurantFloorType floor)
    {
        return 1 + (_addEquipKitchenUtensilDishWashSpeedMul[(int)floor] * 0.01f);
    }

    private void OnUpgradeGachaItemCheck()
    {
        _addGachaItemCustomerSpeedPercent = 0;
        _addGachaItemAllCookingTimeMul = 0;
        _addGachaItemAllFoodPriceMul = 0;
        _addGachaItemStaffSkillTime = 0;
        _addGachaItemFeverTime = 0;
        _addGachaItemWaitCustomerMaxCount = 0;


        foreach (var key in _upgradeTypeValueDic.Keys.ToArray())
        {
            _upgradeTypeValueDic[key] = 0;
        }

        for (int i = 0, cnt = (int)FoodType.Length; i < cnt; ++i)
        {
            _addGachaItemFoodCookingTimeMulDic[(FoodType)i] = 0;
            _addGachaItemFoodPriceMulDic[(FoodType)i] = 0;
        }

        for (int i = 0, cnt = (int)StaffGroupType.Length; i < cnt; ++i)
        {
            _addGachaItemStaffSkillTimeDic[(StaffGroupType)i] = 0;
            _addGachaItemStaffSpeedMulDic[(StaffGroupType)i] = 0;
        }

        Dictionary<string, int> giveGachaItemLevelDic = UserInfo.GetGiveGachaItemLevelDic();
        GachaItemData gachaItemData;

        foreach (var data in giveGachaItemLevelDic)
        {
            gachaItemData = ItemManager.Instance.GetGachaItemData(data.Key);
            if (gachaItemData == null)
            {
                DebugLog.LogError("아이템 정보가 데이터베이스에 존재하지 않습니다: " + data.Key);
                continue;
            }

            if (!UserInfo.IsGiveGachaItem(gachaItemData))
            {
                DebugLog.LogError("해당 아이템의 레벨은 존재하나 보유중이지 않습니다: " + data.Key);
                continue;
            }

            float addValue = UserInfo.GetGiveGachaItemValue(gachaItemData);
            _upgradeTypeValueDic[gachaItemData.UpgradeType] += addValue;
            switch (gachaItemData.UpgradeType)
            {
                case UpgradeType.UPGRADE01:
                    _addGachaItemCustomerSpeedPercent += addValue;
                    break;

                case UpgradeType.UPGRADE02:
                    _addGachaItemAllCookingTimeMul += addValue;
                    break;

                case UpgradeType.UPGRADE03:
                    _addGachaItemFoodCookingTimeMulDic[FoodType.Natural] += addValue;
                    break;

                case UpgradeType.UPGRADE04:
                    _addGachaItemFoodCookingTimeMulDic[FoodType.Modern] += addValue;
                    break;

                case UpgradeType.UPGRADE05:
                    _addGachaItemFoodCookingTimeMulDic[FoodType.Vintage] += addValue;
                    break;

                case UpgradeType.UPGRADE06:
                    _addGachaItemFoodCookingTimeMulDic[FoodType.Traditional] += addValue;
                    break;

                case UpgradeType.UPGRADE07:
                    _addGachaItemFoodCookingTimeMulDic[FoodType.Tropical] += addValue;
                    break;

                case UpgradeType.UPGRADE08:
                    _addGachaItemFoodCookingTimeMulDic[FoodType.Luxury] += addValue;
                    break;

                case UpgradeType.UPGRADE09:
                    _addGachaItemFoodCookingTimeMulDic[FoodType.Cozy] += addValue;
                    break;

                case UpgradeType.UPGRADE10:
                    _addGachaItemAllFoodPriceMul += (int)addValue;
                    break;

                case UpgradeType.UPGRADE11:
                    _addGachaItemFoodPriceMulDic[FoodType.Natural] += (int)addValue;
                    break;

                case UpgradeType.UPGRADE12:
                    _addGachaItemFoodPriceMulDic[FoodType.Modern] += (int)addValue;
                    break;

                case UpgradeType.UPGRADE13:
                    _addGachaItemFoodPriceMulDic[FoodType.Vintage] += (int)addValue;
                    break;

                case UpgradeType.UPGRADE14:
                    _addGachaItemFoodPriceMulDic[FoodType.Traditional] += (int)addValue;
                    break;

                case UpgradeType.UPGRADE15:
                    _addGachaItemFoodPriceMulDic[FoodType.Tropical] += (int)addValue;
                    break;

                case UpgradeType.UPGRADE16:
                    _addGachaItemFoodPriceMulDic[FoodType.Luxury] += (int)addValue;
                    break;

                case UpgradeType.UPGRADE17:
                    _addGachaItemFoodPriceMulDic[FoodType.Cozy] += (int)addValue;
                    break;

                case UpgradeType.UPGRADE18:
                    _addGachaItemStaffSkillTime += addValue;
                    break;

                case UpgradeType.UPGRADE19:
                    _addGachaItemStaffSkillTimeDic[StaffGroupType.Manager] += addValue;
                    break;

                case UpgradeType.UPGRADE20:
                    _addGachaItemStaffSkillTimeDic[StaffGroupType.Waiter] += addValue;
                    break;

                case UpgradeType.UPGRADE21:
                    _addGachaItemStaffSkillTimeDic[StaffGroupType.Chef] += addValue;
                    break;

                case UpgradeType.UPGRADE22:
                    _addGachaItemStaffSkillTimeDic[StaffGroupType.Marketer] += addValue;
                    break;

                case UpgradeType.UPGRADE23:
                    _addGachaItemStaffSkillTimeDic[StaffGroupType.Cleaner] += addValue;
                    break;

                case UpgradeType.UPGRADE24:
                    _addGachaItemStaffSkillTimeDic[StaffGroupType.Guard] += addValue;
                    break;

                case UpgradeType.UPGRADE25:
                    _addGachaItemStaffSpeedMulDic[StaffGroupType.Manager] += addValue;
                    break;

                case UpgradeType.UPGRADE26:
                    _addGachaItemStaffSpeedMulDic[StaffGroupType.Chef] += addValue;
                    break;

                case UpgradeType.UPGRADE27:
                    _addGachaItemStaffSpeedMulDic[StaffGroupType.Cleaner] += addValue;
                    break;

                case UpgradeType.UPGRADE28:
                    _addGachaItemStaffSpeedMulDic[StaffGroupType.Guard] += addValue;
                    break;

                case UpgradeType.UPGRADE29:
                    _addGachaItemFeverTime += addValue;
                    break;

                case UpgradeType.UPGRADE30:
                    _addGachaItemWaitCustomerMaxCount += (int)addValue;
                    break;

            }
        }

        OnChangeScoreHandler?.Invoke();
        OnChangeStaffSkillValueHandler?.Invoke();
        OnChangeMaxWaitCustomerCountHandler?.Invoke();
    }





    public void AddFoodPriceMul(float value)
    {
        _foodPriceMul = Mathf.Clamp(_foodPriceMul + value * 0.01f, 0f, 1000000f);
    }

    public float GetCookingSpeedMul(ERestaurantFloorType floor, FoodType type)
    {
        float cookSpeedMul = 1 + _totalAddSpeedMul + (_addSetCookSpeedMul[(int)floor, (int)type] * 0.01f);
        cookSpeedMul += (_addGachaItemAllCookingTimeMul * 0.01f) + _addGachaItemFoodCookingTimeMulDic[type] * 0.01f;
        return cookSpeedMul;
    }

    public float GetFoodPriceMul(ERestaurantFloorType floor, FoodType type)
    {
        float foodPriceMul = 1 + _foodPriceMul + (_addSetFoodPriceMul[(int)floor, (int)type] * 0.01f);
        foodPriceMul += (_addGachaItemAllFoodPriceMul * 0.01f) + _addGachaItemFoodPriceMulDic[type] * 0.01f;
        foodPriceMul += _foodTypePriceMul[(int)type] * 0.01f;
        float staffSkillMultiplier =
            _staffSkillEffectRegistry.GetMultiplier(
                StaffSkillEffectType.FoodPricePercent);
        return foodPriceMul * staffSkillMultiplier;
    }

    public void AppendPromotionCustomer(int value)
    {
        _addPromotionCustomer = Mathf.Clamp(_addPromotionCustomer + value, 1, 100);
    }

    public void SetGameSpeed(float value)
    {
        value = Mathf.Clamp(value, 0, 5);
        _totalAddSpeedMul = value;
    }


    public void SaveGameData()
    {
        // Pause/quit also use the shared asynchronous path; completion before app termination is not guaranteed.
        AsyncSaveGameData();
    }

    public void AsyncSaveGameData()
    {
        using (SaveDataPreparationMarker.Auto())
        {
            var owner = BackendManager.Instance;
            if (!isActiveAndEnabled || !owner.CanSaveLegacyGameData) return;
            if (!UserInfo.IsFirstTutorialClear || UserInfo.IsTutorialStart)
                return;

            var query = owner.CurrentMailReceiveQuery;
            int generation = _autosaveGeneration;
            bool Current() => this != null && generation == _autosaveGeneration && isActiveAndEnabled
                && ReferenceEquals(this, _instance) && owner != null && ReferenceEquals(owner, BackendManager.ExistingInstance)
                && ReferenceEquals(query, owner.CurrentMailReceiveQuery) && owner.IsCurrentGameDataQuery(query)
                && owner.CanSaveLegacyGameData && UserInfo.IsFirstTutorialClear && !UserInfo.IsTutorialStart;
            owner.RequestGameDataAutosave((bro) =>{
                if (!Current()) return;
                QueueStageAutosave(Current);
                DebugLog.Log("[GameManager] GameData 저장 성공. StageData 비동기 저장을 요청했습니다.");
            }, (state) =>
            {
                DebugLog.LogError("[GameManager] GameData 저장 완료가 확인되지 않아 StageData 저장을 시작하지 않습니다.");
            }, requireGameplay: true);
        }
    }

    private void QueueStageAutosave(Func<bool> current)
    {
        _pendingStageSave = current;
        if (_stageAutosaveRoutine == null)
            _stageAutosaveRoutine = StartCoroutine(SaveStagesForAutosave((stage, guard) =>
            {
                var request = UserInfo.SaveStageDataAsync(stage, guard);
                if (request.Status == StageSaveStatus.Held)
                    Debug.LogWarning($"[GameManager] {stage} autosave held: {request.Reason}");
            }));
    }

    private IEnumerator SaveStagesForAutosave(Action<EStage, Func<bool>> save)
    {
        int generation = _autosaveGeneration;
        try
        {
            yield return null;
            while (_pendingStageSave != null)
            {
                var current = _pendingStageSave;
                _pendingStageSave = null;
                for (int i = 0; i < (int)EStage.Length && current(); i++)
                {
                    save((EStage)i, current);
                    yield return null;
                }
            }
        }
        finally
        {
            if (generation == _autosaveGeneration) _stageAutosaveRoutine = null;
        }
    }

    private void OnDisable()
    {
        _autosaveGeneration++;
        _pendingStageSave = null;
        if (_stageAutosaveRoutine != null) StopCoroutine(_stageAutosaveRoutine);
        _stageAutosaveRoutine = null;
    }

    public void ChanceScene()
    {
        _staffSkillEffectRegistry.ClearAll();
        _feverRuntimeContext.Reset();
        _foodPriceMul = 0;
        _totalAddSpeedMul = 0;
        _addPromotionCustomer = 1;
        //OnEquipStaffEffectCheck();
        OnEquipFurnitureEffectCheck();
        OnEquipKitchenUtensilEffectCheck();
        OnGiveFurnitureEffectCheck();
        OnGiveKitchenUtensilEffectCheck();
        UserInfo.DataBindTip(UserInfo.CurrentStage);
        UserInfo.DataBindMoney();

        for (int i = 0, cnt = (int)ERestaurantFloorType.Length; i < cnt; ++i)
        {
            ERestaurantFloorType floor = (ERestaurantFloorType)i;
            CheckSetDataEffect(floor);
        }
    }


    private void Awake()
    {
#if UNITY_EDITOR
        if (_editorFurnitureOwner != null) { RequireEditorFurnitureRating(); return; }
#endif
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = TargetFrameRate;
        UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 1;
        Debug.Log(
            "[FRAME-PACING] targetFPS=" + Application.targetFrameRate
            + ", renderInterval=" + UnityEngine.Rendering.OnDemandRendering.renderFrameInterval
            + ", refreshHz=" + Screen.currentResolution.refreshRateRatio.value.ToString("F2"));
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        UserInfo.DataBindTip(UserInfo.CurrentStage);
        UserInfo.DataBindMoney();

        //UserInfo.OnChangeStaffHandler += (floor, type) => OnEquipStaffEffectCheck();
        //UserInfo.OnUpgradeStaffHandler += OnEquipStaffEffectCheck;
        UserInfo.OnChangeFurnitureHandler += OnChangeFurnitureEffectEvent;
        UserInfo.OnChangeKitchenUtensilHandler += OnChangeKitchenUtensilEffectEvent;
        UserInfo.OnGiveFurnitureHandler += OnGiveFurnitureEffectCheck;
        UserInfo.OnGiveKitchenUtensilHandler += OnGiveKitchenUtensilEffectCheck;

        UserInfo.OnChangeFurnitureHandler += OnChangeFurnitureSetDataEvent;
        UserInfo.OnChangeKitchenUtensilHandler += OnChangeKitchenUtensilSetDataEvent;
        UserInfo.OnGiveRecipeHandler += OnGiveRecipeCheck;
        UserInfo.OnGiveGachaItemHandler += OnGiveGachaItemEffectCheck;
        UserInfo.OnGiveGachaItemHandler += OnUpgradeGachaItemCheck;
        UserInfo.OnUpgradeGachaItemHandler += OnUpgradeGachaItemCheck;
        BackendManager.OnExitHandler += SaveGameData;
        // pause(광고 전환 등) 시 동기 저장으로 인한 프레임 정지 방지
        BackendManager.OnPauseHandler += AsyncSaveGameData;

        //OnEquipStaffEffectCheck();
        OnEquipFurnitureEffectCheck();
        OnEquipKitchenUtensilEffectCheck();
        OnGiveFurnitureEffectCheck();
        OnGiveKitchenUtensilEffectCheck();
        
        OnGiveGachaItemEffectCheck();
        OnGiveRecipeCheck();
        OnUpgradeGachaItemCheck();
        for (int i = 0, cnt = (int)ERestaurantFloorType.Length; i < cnt; ++i)
        {
            ERestaurantFloorType floor = (ERestaurantFloorType)i;
            CheckSetDataEffect(floor);
        }
    }



    private void OnChangeFurnitureEffectEvent(ERestaurantFloorType floor, FurnitureType type) => OnEquipFurnitureEffectCheck();
    private void OnChangeKitchenUtensilEffectEvent(ERestaurantFloorType floor, KitchenUtensilType type) => OnEquipKitchenUtensilEffectCheck();
    private void OnChangeFurnitureSetDataEvent(ERestaurantFloorType floor, FurnitureType type) => CheckSetDataEffect(floor);
    private void OnChangeKitchenUtensilSetDataEvent(ERestaurantFloorType floor, KitchenUtensilType type) => CheckSetDataEffect(floor);

    private void OnApplicationQuit()
    {
        _staffSkillEffectRegistry.ClearAll();
        _feverRuntimeContext.Reset();
    }

    private void OnDestroy()
    {
#if UNITY_EDITOR
        if (_editorFurnitureOwner != null) { CloseEditorOwnedFurnitureRating(_editorFurnitureOwner); return; }
#endif
        _staffSkillEffectRegistry.ClearAll();
        _feverRuntimeContext.Reset();
        UserInfo.OnChangeFurnitureHandler -= OnChangeFurnitureEffectEvent;
        UserInfo.OnChangeKitchenUtensilHandler -= OnChangeKitchenUtensilEffectEvent;
        UserInfo.OnGiveFurnitureHandler -= OnGiveFurnitureEffectCheck;
        UserInfo.OnGiveKitchenUtensilHandler -= OnGiveKitchenUtensilEffectCheck;
        UserInfo.OnChangeFurnitureHandler -= OnChangeFurnitureSetDataEvent;
        UserInfo.OnChangeKitchenUtensilHandler -= OnChangeKitchenUtensilSetDataEvent;
        UserInfo.OnGiveRecipeHandler -= OnGiveRecipeCheck;
        UserInfo.OnGiveGachaItemHandler -= OnGiveGachaItemEffectCheck;
        UserInfo.OnGiveGachaItemHandler -= OnUpgradeGachaItemCheck;
        UserInfo.OnUpgradeGachaItemHandler -= OnUpgradeGachaItemCheck;
        BackendManager.OnExitHandler -= SaveGameData;
        BackendManager.OnPauseHandler -= AsyncSaveGameData;
    }

#if UNITY_EDITOR
    private object _editorFurnitureOwner;
    private Func<bool> _editorFurnitureCurrent;
    private Func<List<FurnitureData>> _editorFurnitureList;
    public void BindEditorOwnedFurnitureRating(object owner, Func<bool> current, Func<List<FurnitureData>> ownedList)
    {
        if (owner == null || current == null || !current() || ownedList == null || _editorFurnitureOwner != null
            || gameObject.activeInHierarchy || ReferenceEquals(_instance, this))
            throw new InvalidOperationException("Fresh inactive owned rating host required.");
        _editorFurnitureOwner = owner; _editorFurnitureCurrent = current; _editorFurnitureList = ownedList;
    }
    private void RequireEditorFurnitureRating()
    {
        if (_editorFurnitureOwner == null || _editorFurnitureCurrent == null || !_editorFurnitureCurrent())
            throw new InvalidOperationException("Owned rating host ended; no global fallback.");
    }
    public void InvokeEditorOwnedFurnitureRating(object owner)
    {
        RequireEditorFurnitureRating();
        if (!ReferenceEquals(owner, _editorFurnitureOwner)) throw new InvalidOperationException("Different rating owner.");
        OnGiveFurnitureEffectCheck();
    }
    public void CloseEditorOwnedFurnitureRating(object owner)
    {
        if (!ReferenceEquals(owner, _editorFurnitureOwner)) throw new InvalidOperationException("Different rating owner.");
        _editorFurnitureCurrent = () => false; _editorFurnitureList = null; OnChangeScoreHandler = null;
    }
#endif

    private void OnGiveFurnitureEffectCheck()
    {
        _addFurnitureScore = 0;
        int addScore = 0;
        List<FurnitureData> furnitureDataList;
#if UNITY_EDITOR
        if (_editorFurnitureOwner != null) { RequireEditorFurnitureRating(); furnitureDataList = _editorFurnitureList(); }
        else
#endif
            furnitureDataList = UserInfo.GetGiveFurnitureDataList(UserInfo.CurrentStage);
        for (int i = 0, cnt = furnitureDataList.Count; i < cnt; ++i)
        {
            FurnitureData data = furnitureDataList[i];
            if (data == null)
                continue;

            addScore += data.AddScore;
        }

        _addFurnitureScore = addScore;
        OnChangeScoreHandler?.Invoke();
    }

    private void OnGiveKitchenUtensilEffectCheck()
    {
        _addKitchenUtensilScore = 0;
        int addScore = 0;
        List<KitchenUtensilData> kitchenUtensilDataList = UserInfo.GetGiveKitchenUtensilDataList(UserInfo.CurrentStage);
        for (int i = 0, cnt = kitchenUtensilDataList.Count; i < cnt; ++i)
        {
            KitchenUtensilData data = kitchenUtensilDataList[i];
            if (data == null)
                continue;

            addScore += data.AddScore;
        }

        _addKitchenUtensilScore = addScore;
        OnChangeScoreHandler?.Invoke();
    }

    private void OnEquipFurnitureEffectCheck()
    {
        _addEquipFurnitureMaxTipVolume = 0;
        _addEquipFurnitureTipPerMinute = 0;
        int maxTipVolume = 0;
        int tipPerMinute = 0;
        int cookSpeedMul = 0;

        for (int i = 0, cnt = (int)ERestaurantFloorType.Length; i < cnt; ++i)
        {
            for (int j = 0, cntJ = (int)FurnitureType.Length; j < cntJ; ++j)
            {
                FurnitureData data = UserInfo.GetEquipFurniture(UserInfo.CurrentStage, (ERestaurantFloorType)i, (FurnitureType)j);

                if (data == null)
                    continue;

                if (data.EquipEffectType == EquipEffectType.AddMaxTip)
                    maxTipVolume += data.EffectValue;

                else if (data.EquipEffectType == EquipEffectType.AddTipPerMinute)
                    tipPerMinute += data.EffectValue;

                else if (data.EquipEffectType == EquipEffectType.AddCookSpeed)
                    cookSpeedMul += data.EffectValue;
            }
        }

        _addEquipFurnitureMaxTipVolume = maxTipVolume;
        _addEquipFurnitureTipPerMinute = tipPerMinute;
        _addEquipFurnitureCookSpeedMul = cookSpeedMul;
        OnChangeTipPerMinuteHandler?.Invoke();
    }


    private void OnEquipKitchenUtensilEffectCheck()
    {
        for (int i = 0, cnt = (int)ERestaurantFloorType.Length; i < cnt; ++i)
        {
            _addEquipKitchenUtensilDishWashSpeedMul[i] = 0;
        }
        _addEquipKitchenUtensilTipVolume = 0;
        _addEquipKitchenUtensilCookSpeedMul = 0;
        _addEquipKitchenUtensilTipPerMinute = 0;
        int maxTipVolume = 0;
        int tipPerMinute = 0;

        for(int i = 0, cnt = (int)ERestaurantFloorType.Length; i < cnt; ++i)
        {
            for (int j = 0, cntJ = (int)KitchenUtensilType.Length; j < cntJ; ++j)
            {
                KitchenUtensilData data = UserInfo.GetEquipKitchenUtensil(UserInfo.CurrentStage, (ERestaurantFloorType)i, (KitchenUtensilType)j);

                if (data == null)
                    continue;

                if (data.EquipEffectType == EquipEffectType.AddMaxTip)
                    maxTipVolume += (int)data.EffectValue;

                else if (data.EquipEffectType == EquipEffectType.AddTipPerMinute)
                    tipPerMinute += (int)data.EffectValue;

                else if (data.EquipEffectType == EquipEffectType.AddDishWashSpeedMul)
                    _addEquipKitchenUtensilDishWashSpeedMul[i] += data.EffectValue;
            }
        }
      
        _addEquipKitchenUtensilTipVolume = maxTipVolume;
        _addEquipKitchenUtensilTipPerMinute = tipPerMinute;
        OnChangeTipPerMinuteHandler?.Invoke();
    }


    private void OnGiveRecipeCheck()
    {
        _addGiveRecipeMiniGameTime = 0;
        List<string> giveRecipeList = UserInfo.GetGiveRecipeList();
        FoodData foodData;
        for(int i = 0, cnt = giveRecipeList.Count; i < cnt; ++i)
        {
            foodData = FoodDataManager.Instance.GetFoodData(giveRecipeList[i]);

            if(foodData == null)
                throw new Exception("보유중인 레시피이지만 데이터베이스에 등록되어있지 않습니다: " + giveRecipeList[i]);

            if(!FoodDataManager.Instance.IsNeedMiniGame(giveRecipeList[i]))
                continue;
        }
    }


    private void CheckSetDataEffect(ERestaurantFloorType floor)
    {
        int floorIndex = (int)floor;
        for(int i = 0, cnt = (int)FoodType.Length; i < cnt; ++i)
        {
            int foodTypeIndex = i;
            _addSetCookSpeedMul[floorIndex, foodTypeIndex] = 0;
            _addSetFoodPriceMul[floorIndex, foodTypeIndex] = 0;
        }

        FoodType kitchenFoodType = UserInfo.GetEquipKitchenUtensilFoodType(UserInfo.CurrentStage, floor);
        FoodType furnitureFoodType = UserInfo.GetEquipFurnitureFoodType(UserInfo.CurrentStage, floor);

        float effectValue = kitchenFoodType != FoodType.None && furnitureFoodType != FoodType.None && kitchenFoodType == furnitureFoodType ? 15f : 10f;
        if(kitchenFoodType != FoodType.None)
        {
            _addSetCookSpeedMul[floorIndex, (int)kitchenFoodType] += effectValue;
        }

        if(furnitureFoodType != FoodType.None)
        {
            _addSetFoodPriceMul[floorIndex, (int)furnitureFoodType] += effectValue;
        }
    }



    private void OnGiveGachaItemEffectCheck()
    {
        _addGiveGachaItemScore = 0;
        _addGiveGachaItemTipPerMinute = 0;
        int addScore = 0;
        int addTipPerMinute = 0;

        Dictionary<string, int> giveGachaItemDic = UserInfo.GetGiveGachaItemDic();

        foreach(string id in giveGachaItemDic.Keys)
        {
            if (!ItemManager.Instance.IsGachaItem(id))
                continue;

            GachaItemData data = ItemManager.Instance.GetGachaItemData(id);
            addScore += data.AddScore;
            addTipPerMinute += data.TipPerMinute;
        }

        _addGiveGachaItemScore = addScore;
        _addGiveGachaItemTipPerMinute = addTipPerMinute;
        OnChangeScoreHandler?.Invoke();
    }
}
