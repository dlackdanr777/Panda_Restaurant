using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class StageInfo
{
    public event Action OnChangeFloorHandler;
    public event Action OnChangeTipHandler;

    public event Action<ERestaurantFloorType, EquipStaffType> OnChangeStaffHandler;
    public event Action OnGiveStaffHandler;
    public event Action OnUpgradeStaffHandler;
    public event Action OnChangeStaffSkinHandler;


    public event Action<ERestaurantFloorType, FurnitureType> OnChangeFurnitureHandler;
    public event Action OnGiveFurnitureHandler;
    public event Action<ERestaurantFloorType, KitchenUtensilType> OnChangeKitchenUtensilHandler;
    public event Action OnGiveKitchenUtensilHandler;

    public event Action OnChangeSinkBowlHandler;
    public event Action OnChangeMaxSinkBowlHandler;

    public event Action OnChangeSatisfactionHandler;
    public event Action OnChangeFeverGaugeHandler;

    private EStage _stage;
    public EStage Stage => _stage;


    private ERestaurantFloorType _unlockFloor = ERestaurantFloorType.Floor2;
    public ERestaurantFloorType UnlockFloor => _unlockFloor;


    private int _score;
    public int Score => _score;

    private int _tip;
    public int Tip => _tip;

    private float _satisfaction;
    public float Satisfaction => _satisfaction;

    private float _feverGauge;
    public float FeverGauge => _feverGauge;
    public void SetFeverGauge(float value)
    {
        _feverGauge = value;
        OnChangeFeverGaugeHandler?.Invoke();
    }

    private WaitingPartySaveData _waitingParties = WaitingPartySaveData.FromTeams(Array.Empty<string[]>());
    public WaitingPartySaveData WaitingParties => _waitingParties;
    public IReadOnlyList<string> WaitingCustomerIdList => _waitingParties.Teams.SelectMany(t => t).ToArray();
    public void SetWaitingCustomerIds(List<string> ids)
    {
        if (!_waitingParties.CanSave || _waitingParties.Teams.Any(t => t.Count > 1)) return;
        _waitingParties = WaitingPartySaveData.FromLegacy(ids);
    }
    public bool SetWaitingParties(IEnumerable<IEnumerable<string>> teams)
    {
        if (!_waitingParties.CanSave) return false;
        _waitingParties = WaitingPartySaveData.FromTeams(teams); return true;
    }
    public void ProtectWaitingParties(string reason) { _waitingParties = _waitingParties.Protect(reason); }
    internal void ProtectWaitingParties(WaitingPartySaveData rejected) { _waitingParties = rejected; }
    private Dictionary<ERestaurantFloorType, Dictionary<EquipStaffType, StaffData>> _equipStaffTypeDic = new Dictionary<ERestaurantFloorType, Dictionary<EquipStaffType, StaffData>>();
#if PANDA_QA_PLAYER && !UNITY_EDITOR && PANDA_QA_EXPERIMENTAL_ACTIONS
    // Read the actual underlying slots, not GetEquipStaff's ownership-filtered
    // view. This method never mutates or normalizes the stored data.
    internal bool QaRawStaffSlotCanAssign(ERestaurantFloorType floor, EquipStaffType role, StaffData staff)
    {
        if (staff == null || _equipStaffTypeDic == null) return false;
        var snapshot = new Dictionary<int, IReadOnlyDictionary<int, string>>();
        foreach (var entry in _equipStaffTypeDic)
        {
            if (entry.Value == null) return false;
            var roles = new Dictionary<int, string>();
            foreach (var cell in entry.Value)
            {
                var value = cell.Value;
                if (!ReferenceEquals(value, null) && (value == null || string.IsNullOrWhiteSpace(value.Id))) return false;
                roles.Add((int)cell.Key, ReferenceEquals(value, null) ? null : value.Id);
            }
            snapshot.Add((int)entry.Key, roles);
        }
        return PandaRestaurant.Editor.QAMachine.AutoPlay.APStaffRawSlots.CanAssign(snapshot,
            (int)ERestaurantFloorType.Length, (int)EquipStaffType.Length, (int)floor, (int)role, staff.Id);
    }
#endif
    private Dictionary<string, SaveStaffData> _giveStaffDic = new Dictionary<string, SaveStaffData>();
    private readonly object _staffRuntimeOwnerToken = new object();
    private object _staffRuntimeChangeToken = new object();
    private int _staffRuntimeApplyDepth;
    private readonly Func<StaffAccountRuntime> _staffAccountRuntime;
    private readonly IStaffUpgradeWallet _staffUpgradeWallet;
    public bool IsApplying => _staffRuntimeApplyDepth != 0;

    // Capture actual dictionary values, including invalid/null records, without SaveData or runtime correction.
    public StaffStageRuntimeSnapshot CaptureStaffRuntimeSnapshot()
    {
        var records = new List<StaffStageRuntimeRecord>(_giveStaffDic.Count);
        foreach (var entry in _giveStaffDic)
            records.Add(new StaffStageRuntimeRecord(entry.Key, entry.Value?.Id, entry.Value?.Level, entry.Value?.SkinId));
        return new StaffStageRuntimeSnapshot(_staffRuntimeOwnerToken, _staffRuntimeChangeToken, IsApplying, records);
    }

    private void MarkStaffRuntimeChanged()
    {
        _staffRuntimeChangeToken = new object();
    }

    private static SaveStaffData CopyStaffRecord(SaveStaffData source)
    {
        if (source == null) return null;
        var copy = new SaveStaffData(source.Id, source.Level);
        copy.SetSkinId(source.SkinId);
        return copy;
    }

    private StaffAccountRuntime ReadStaffAccountRuntime()
    {
        try { return _staffAccountRuntime?.Invoke(); }
        catch { return null; }
    }

    private bool CanMutateStaffState()
    {
        if (_staffAccountRuntime == null) return true;
        StaffAccountRuntime runtime = ReadStaffAccountRuntime();
        return runtime != null && runtime.Mode != StaffAccountRuntimeMode.Unavailable && runtime.CanMutate;
    }

    private bool CanExposeStaff(StaffData data)
    {
        if (_staffAccountRuntime == null) return true;
        StaffAccountRuntime runtime = ReadStaffAccountRuntime();
        if (runtime == null || runtime.Mode == StaffAccountRuntimeMode.Unavailable) return false;
        return runtime.Mode == StaffAccountRuntimeMode.Legacy || (data != null && runtime.IsOwned(data.Id));
    }


    private List<string> _giveFurnitureList = new List<string>();
    private FurnitureData[,] _equipFurnitureDatas = new FurnitureData[(int)ERestaurantFloorType.Length, (int)FurnitureType.Length];

    private List<string> _giveKitchenUtensilList = new List<string>();
    private KitchenUtensilData[,] _equipKitchenUtensilDatas = new KitchenUtensilData[(int)ERestaurantFloorType.Length, (int)KitchenUtensilType.Length];

    private SaveKitchenData[] _saveKitchenDatas = new SaveKitchenData[(int)ERestaurantFloorType.Length];
    private SaveTableData[,] _saveTableDatas = new SaveTableData[(int)ERestaurantFloorType.Length, (int)TableType.Length];
    private CoinAreaData[,] _coinAreaDatas = new CoinAreaData[(int)ERestaurantFloorType.Length, (int)TableType.Length * 2];
    private GarbageAreaData[,] _garbageAreaDatas = new GarbageAreaData[(int)ERestaurantFloorType.Length, (int)TableType.Length];

    private FoodType[] _furnitureEnabledFoodType = new FoodType[(int)ERestaurantFloorType.Length];
    private FoodType[] _kitchenuntensilEnabledFoodType = new FoodType[(int)ERestaurantFloorType.Length];



    //서버에 저장 X
    private List<string> _collectFurnitureSetDataList = new List<string>();
    private List<string> _collectKitchenUtensilSetDataList = new List<string>();
    private List<FurnitureData> _giveFurnitureDataList = new List<FurnitureData>();
    private List<KitchenUtensilData> _giveKitchenUtensilDataList = new List<KitchenUtensilData>();
    private List<StaffData> _giveStaffDataList = new List<StaffData>();


    public StageInfo(Func<StaffAccountRuntime> runtime, IStaffUpgradeWallet wallet) : this()
    {
        _staffAccountRuntime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _staffUpgradeWallet = wallet;
    }

    public StageInfo()
    {
        _equipStaffTypeDic = new Dictionary<ERestaurantFloorType, Dictionary<EquipStaffType, StaffData>>();
        for (int i = 0, cnt = (int)ERestaurantFloorType.Length; i < cnt; ++i)
        {
            ERestaurantFloorType floor = (ERestaurantFloorType)i;
            _equipStaffTypeDic.Add(floor, new Dictionary<EquipStaffType, StaffData>());
            for (int j = 0, cntJ = (int)EquipStaffType.Length; j < cntJ; ++j)
            {
                EquipStaffType type = (EquipStaffType)j;
                _equipStaffTypeDic[floor].Add(type, null);
            }
        }
        
        for (int i = 0, cnt = (int)ERestaurantFloorType.Length; i < cnt; ++i)
        {
            ERestaurantFloorType floor = (ERestaurantFloorType)i;
            for (int j = 0, cntJ = (int)TableType.Length; j < cntJ; ++j)
            {
                TableType type = (TableType)j;
                _saveTableDatas[i, j] = new SaveTableData(floor, type);
            }
        }

        for (int i = 0, cnt = (int)ERestaurantFloorType.Length; i < cnt; ++i)
        {
            _saveKitchenDatas[i] = new SaveKitchenData();
            _saveKitchenDatas[i].SetFloorType((ERestaurantFloorType)i);
        }
    }

    #region StageData
    public void AddSatisfaction(float value)
    {
        if(value == 0)
            return;

        _satisfaction = Mathf.Clamp(_satisfaction + value, ConstValue.MIN_SATISFACTION, ConstValue.MAX_SATISFACTION);
        OnChangeSatisfactionHandler?.Invoke();
    }

    public void ChangeUnlockFloor(ERestaurantFloorType floor)
    {
        //TODO: 테스트로 인한 임시 비활성화
        // if (floor <= _unlockFloor)
        //     return;

        _unlockFloor = floor;
        OnChangeFloorHandler?.Invoke();
    }

    public void TipCollection(bool isWatchingAds = false)
    {
        int addMoneyValue = isWatchingAds ? _tip * 2 : _tip;
        UserInfo.AddMoney(addMoneyValue);
        _tip = 0;

        OnChangeTipHandler?.Invoke();
    }


    public void TipCollection(int value, bool isWatchingAds = false)
    {
        if (_tip < value)
        {
            DebugLog.LogError("보유 팁 보다 많은 팁을 회수하려고 합니다(Tip: " + _tip + ", Value: " + value + ")");
            return;
        }

        _tip -= value;
        int addMoneyValue = isWatchingAds ? value * 2 : value;
        UserInfo.AddMoney(addMoneyValue);
        OnChangeTipHandler?.Invoke();
    }

    public void AddTip(int value)
    {
        if (GameManager.Instance.MaxTipVolume <= _tip)
            return;

        _tip = Mathf.Clamp(_tip + value, 0, GameManager.Instance.MaxTipVolume);
        OnChangeTipHandler?.Invoke();
    }

    #endregion

    #region StaffData

    public bool GiveStaff(StaffData data)
    {
        if (_staffAccountRuntime != null)
        {
            StaffAccountRuntime runtime = ReadStaffAccountRuntime();
            if (runtime == null || runtime.Mode == StaffAccountRuntimeMode.Unavailable || !runtime.CanMutate)
                return false;
            if (runtime.Mode == StaffAccountRuntimeMode.Common)
                return runtime.TryGive(data, () => OnGiveStaffHandler?.Invoke(), out _);
        }
        if (_giveStaffDic.ContainsKey(data.Id))
        {
            DebugLog.Log("이미 가지고 있습니다.");
            return true;
        }

        SaveStaffData saveData = new SaveStaffData(data.Id, 1);
        _giveStaffDic.Add(data.Id, saveData);
        MarkStaffRuntimeChanged();
        _giveStaffDataList.Add(data);
        OnGiveStaffHandler?.Invoke();
        return true;
    }

    public bool GiveStaff(string id)
    {
        if (_staffAccountRuntime != null)
        {
            StaffAccountRuntime runtime = ReadStaffAccountRuntime();
            if (runtime == null || runtime.Mode == StaffAccountRuntimeMode.Unavailable || !runtime.CanMutate) return false;
            if (runtime.Mode == StaffAccountRuntimeMode.Common)
            {
                StaffData commonData = StaffDataManager.Instance.GetStaffData(id);
                return commonData != null && GiveStaff(commonData);
            }
        }
        if (_giveStaffDic.ContainsKey(id))
        {
            DebugLog.Log("이미 가지고 있습니다.");
            return true;
        }

        StaffData data = StaffDataManager.Instance.GetStaffData(id);
        if (data == null)
        {
            DebugLog.Log("존재하지 않는 ID입니다: " + id);
            return false;
        }

        return GiveStaff(data);
    }


    public bool IsGiveStaff(string id)
    {
        if (_staffAccountRuntime != null)
        {
            StaffAccountRuntime runtime = ReadStaffAccountRuntime();
            if (runtime == null || runtime.Mode == StaffAccountRuntimeMode.Unavailable) return false;
            if (runtime.Mode == StaffAccountRuntimeMode.Common) return runtime.IsOwned(id);
        }
        return _giveStaffDic.ContainsKey(id);
    }


    public bool IsGiveStaff(StaffData data)
    {
        return data != null && IsGiveStaff(data.Id);
    }


    public bool IsEquipStaff(ERestaurantFloorType floor, StaffData data)
    {
        if (!CanExposeStaff(data)) return false;
        foreach (var kvp in _equipStaffTypeDic[floor])
        {
            if (kvp.Value == data)
                return true;
        }

        return false;
    }

    public bool IsEquipStaff(ERestaurantFloorType floor, EquipStaffType type)
    {
        StaffData data = _equipStaffTypeDic[floor][type];
        return data != null && CanExposeStaff(data);
    }

    public bool IsEquipStaff(StaffData data)
    {
        foreach (var floorKvp in _equipStaffTypeDic)
        {
            if (IsEquipStaff(floorKvp.Key, data))
                return true;
        }

        return false;
    }

    public EquipStaffType GetEquipStaffType(StaffData data)
    {
        if (!CanExposeStaff(data)) return EquipStaffType.Length;
        foreach (var floorKvp in _equipStaffTypeDic)
        {
            foreach (var typeKvp in floorKvp.Value)
            {
                if (typeKvp.Value == null || typeKvp.Value.Id != data.Id)
                    continue;

                return typeKvp.Key;
            }
        }

        DebugLog.LogError("해당 스탭이 장착되어있지 않습니다:" + data.Id);
        return EquipStaffType.Length;
    }

    public ERestaurantFloorType GetEquipStaffFloorType(StaffData data)
    {
        if (!CanExposeStaff(data)) return ERestaurantFloorType.Error;
        foreach (var floorKvp in _equipStaffTypeDic)
        {
            foreach (var typeKvp in floorKvp.Value)
            {
                if (typeKvp.Value == null || typeKvp.Value.Id != data.Id)
                    continue;

                return floorKvp.Key;
            }
        }

        return ERestaurantFloorType.Error;
    }
    
    public List<StaffData> GetGiveStaffDataList()
    {
        if (_staffAccountRuntime != null)
        {
            StaffAccountRuntime runtime = ReadStaffAccountRuntime();
            if (runtime == null || runtime.Mode == StaffAccountRuntimeMode.Unavailable) return new List<StaffData>();
            if (runtime.Mode == StaffAccountRuntimeMode.Common) return runtime.GetOwnedStaff();
        }
        return _giveStaffDataList;
    }


    public void SetEquipStaff(ERestaurantFloorType floorType, EquipStaffType equipType, StaffData data)
    {
        if (!CanMutateStaffState()) return;
        if (!IsGiveStaff(data))
        {
            DebugLog.LogError("해당 스탭은 현재 가지고 있지 않습니다: " + data.Id);
            return;
        }

        List<EquipStaffType> equipStaffTypeList = StaffDataManager.Instance.GetEquipStaffTypeList(data);
        if (!equipStaffTypeList.Contains(equipType))
        {
            DebugLog.LogError("해당 스탭과 관련 없는 장착 슬롯입니다: (스탭 타입 " + StaffDataManager.Instance.GetStaffGroupType(data) + ")(장착 슬롯" + equipType + ")");
            return;
        }
        
        _equipStaffTypeDic[floorType][equipType] = data;
        OnChangeStaffHandler?.Invoke(floorType, equipType);
    }

    public void SetEquipStaff(ERestaurantFloorType floorType, EquipStaffType equipType, string id)
    {
        if (!CanMutateStaffState()) return;
        StaffData data = StaffDataManager.Instance.GetStaffData(id);
        if (data == null)
            throw new Exception("해당 Id를 가진 스탭이 없습니다: " + id);

        SetEquipStaff(floorType, equipType, data);
    }


    public void SetNullEquipStaff(ERestaurantFloorType floorType, EquipStaffType type)
    {
        if (!CanMutateStaffState()) return;
        _equipStaffTypeDic[floorType][type] = null;
        OnChangeStaffHandler?.Invoke(floorType, type);
    }

    public void SetNullEquipStaff(ERestaurantFloorType floorType, StaffData data)
    {
        if (!CanMutateStaffState()) return;
        if(data == null)
        {
            DebugLog.LogError("Null이 들어왔습니다.");
            return;
        }

        foreach (var typeKvp in _equipStaffTypeDic[floorType])
        {
            if (typeKvp.Value == null)
                continue;

            if (typeKvp.Value.Id != data.Id)
                continue;

            _equipStaffTypeDic[floorType][typeKvp.Key] = null;
            OnChangeStaffHandler?.Invoke(floorType, typeKvp.Key);
            return;
        }

        DebugLog.LogError("해당 스탭이 장착되어 있지 않습니다: " + data.Id);
    }


    public StaffData GetEquipStaff(ERestaurantFloorType floorType, EquipStaffType type)
    {
        StaffData data = _equipStaffTypeDic[floorType][type];
        return CanExposeStaff(data) ? data : null;
    }

    internal string CaptureTutorialPlacement()
    {
        var values = new Dictionary<string, Dictionary<string, string>>();
        foreach (var floor in _equipStaffTypeDic)
            values.Add(floor.Key.ToString(), floor.Value.ToDictionary(p => p.Key.ToString(), p => p.Value?.Id ?? string.Empty));
        return Newtonsoft.Json.JsonConvert.SerializeObject(values);
    }

    internal bool TryCommitTutorialPlacement(Muks.BackEnd.FirstTutorialExecution operation, StaffData staff, string before, out string error)
    {
        error = null;
        if (operation == null || !operation.CanCommitPlacement(this) || staff == null || staff.Id != "STAFF11"
            || StaffDataManager.GetStaffGroupTypeFromData(staff) != StaffGroupType.Marketer || CaptureTutorialPlacement() != before
            || !IsGiveStaff(staff) || !_equipStaffTypeDic.ContainsKey(ERestaurantFloorType.Floor1))
        { error = "직원 배치 저장 후 현재 배치를 적용할 수 없습니다."; return false; }
        _equipStaffTypeDic[ERestaurantFloorType.Floor1][EquipStaffType.Marketer] = staff;
        return true;
    }
    internal void NotifyTutorialPlacement() => OnChangeStaffHandler?.Invoke(ERestaurantFloorType.Floor1, EquipStaffType.Marketer);


    public int GetStaffLevel(StaffData data)
    {
        if (_staffAccountRuntime != null)
        {
            StaffAccountRuntime runtime = ReadStaffAccountRuntime();
            if (runtime == null || runtime.Mode == StaffAccountRuntimeMode.Unavailable) return 0;
            if (runtime.Mode == StaffAccountRuntimeMode.Common) return data == null ? 0 : runtime.GetLevel(data.Id) ?? 0;
        }
        if (_giveStaffDic.TryGetValue(data.Id, out SaveStaffData saveData))
        {
            return data.GetRuntimeLevel(saveData.Level);
        }

        throw new Exception("가지고 있지 않은 스태프 입니다: " + data.Id);
    }


    public int GetStaffLevel(string id)
    {
        if (_staffAccountRuntime != null)
        {
            StaffAccountRuntime runtime = ReadStaffAccountRuntime();
            if (runtime == null || runtime.Mode == StaffAccountRuntimeMode.Unavailable) return 0;
            if (runtime.Mode == StaffAccountRuntimeMode.Common) return runtime.GetLevel(id) ?? 0;
        }
        if (_giveStaffDic.TryGetValue(id, out SaveStaffData saveData))
        {
            StaffData data = StaffDataManager.Instance.GetStaffData(id);
            return data != null
                ? data.GetRuntimeLevel(saveData.Level)
                : Mathf.Clamp(saveData.Level, 1, StaffData.OfficialMaxLevel);
        }

        throw new Exception("가지고 있지 않은 스태프 입니다: " + id);
    }


    public bool UpgradeStaff(StaffData data)
    {
        if (_staffAccountRuntime != null)
        {
            StaffAccountRuntime runtime = ReadStaffAccountRuntime();
            return runtime != null && runtime.TryUpgrade(this, data, _staffUpgradeWallet,
                () => OnUpgradeStaffHandler?.Invoke(), out _);
        }
        if (_giveStaffDic.TryGetValue(data.Id, out SaveStaffData saveData))
        {
            if (data.CanUpgradeFromSavedLevel(saveData.Level))
            {
                _giveStaffDic[data.Id].LevelUp();
                MarkStaffRuntimeChanged();
                OnUpgradeStaffHandler?.Invoke();
                return true;
            }

            DebugLog.LogError("레벨 초과: " + data.Id);
            return false;
        }

        DebugLog.LogError("소유중이지 않음: " + data.Id);
        return false;
    }

    public bool CanUpgradeStaff(StaffData data)
    {
        if (_staffAccountRuntime != null)
        {
            StaffAccountRuntime runtime = ReadStaffAccountRuntime();
            if (runtime == null || runtime.Mode == StaffAccountRuntimeMode.Unavailable || !runtime.CanMutate) return false;
            if (runtime.Mode == StaffAccountRuntimeMode.Common) return runtime.CanUpgrade(data);
        }
        return data != null
               && _giveStaffDic.TryGetValue(data.Id, out SaveStaffData saveData)
               && data.CanUpgradeFromSavedLevel(saveData.Level);
    }


    public bool UpgradeStaff(string id)
    {
        if (!CanMutateStaffState()) return false;
        StaffData data = StaffDataManager.Instance.GetStaffData(id);
        return UpgradeStaff(data);
    }

    internal bool TryGetLegacyStaffLevel(string id, out int level)
    {
        level = 0;
        if (id == null || !_giveStaffDic.TryGetValue(id, out SaveStaffData staff) || staff == null) return false;
        level = staff.Level;
        return true;
    }

    internal void CommitLegacyStaffUpgrade(string id)
    {
        _giveStaffDic[id].LevelUp();
        MarkStaffRuntimeChanged();
    }

    
    public void SetStaffSkin(StaffData staff, StaffSkinData skinData)
    {
        TrySetStaffSkin(staff, skinData);
    }

    public bool TrySetStaffSkin(StaffData staff, StaffSkinData skinData)
    {
        if (!CanMutateStaffState()) return false;
        if (staff == null)
        {
            DebugLog.LogError("직원 데이터가 null입니다.");
            return false;
        }

        if (!IsGiveStaff(staff))
        {
            DebugLog.LogError("해당 직원이 활성화되지 않았습니다: " + staff.Id);
            return false;
        }
        if (!_giveStaffDic.TryGetValue(staff.Id, out SaveStaffData saveData))
        {
            StaffAccountRuntime runtime = ReadStaffAccountRuntime();
            int? commonLevel = runtime != null && runtime.Mode == StaffAccountRuntimeMode.Common
                ? runtime.GetLevel(staff.Id) : null;
            if (!commonLevel.HasValue || !runtime.CanMutate) return false;
            // A local record is created only for an explicit skin selection, never by copying common ownership.
            saveData = new SaveStaffData(staff.Id, commonLevel.Value);
            _giveStaffDic.Add(staff.Id, saveData);
            MarkStaffRuntimeChanged();
        }
        if (saveData == null) return false;
        string skinId = skinData == null ? string.Empty : skinData.Id;
        bool changed = !string.Equals(saveData.SkinId, skinId, StringComparison.Ordinal);
        saveData.SetSkinId(skinId);
        if (changed) MarkStaffRuntimeChanged();
        OnChangeStaffSkinHandler?.Invoke();
        return true;
    }


    public void SetStaffSkin(StaffData staff, string skinId)
    {
        TrySetStaffSkin(staff, skinId);
    }

    public bool TrySetStaffSkin(StaffData staff, string skinId)
    {
        if (!CanMutateStaffState()) return false;
        if (staff == null)
        {
            DebugLog.LogError("직원 데이터가 null입니다.");
            return false;
        }

        StaffSkinData skinData = SkinDataManager.Instance.GetStaffSkinData(skinId);
        if (skinData == null)
        {
            DebugLog.LogError("해당 스킨 아이디가 존재하지 않습니다: " + skinId);
            return false;
        }
        return TrySetStaffSkin(staff, skinData);
    }

    public StaffSkinData GetEquipStaffSkin(StaffData staff)
    {
        if (!CanExposeStaff(staff)) return null;
        if (staff == null)
        {
            DebugLog.LogError("직원 데이터가 null입니다.");
            return null;
        }

        if (!_giveStaffDic.TryGetValue(staff.Id, out SaveStaffData saveData))
        {
            if (_staffAccountRuntime != null && ReadStaffAccountRuntime()?.Mode == StaffAccountRuntimeMode.Common)
                return null;
            DebugLog.LogError("해당 직원이 활성화되지 않았습니다: " + staff.Id);
            return null;
        }


        string skinId = saveData.SkinId;
        if (string.IsNullOrEmpty(skinId))
        {
            DebugLog.Log("직원 스킨이 설정되어 있지 않습니다: " + staff.Id);
            return null;
        }
        DebugLog.Log("직원 스킨 아이디: " + skinId);
        StaffSkinData skinData = SkinDataManager.Instance.GetStaffSkinData(skinId);
        if (skinData == null)
        {
            DebugLog.LogError("해당 스킨 아이디가 존재하지 않습니다: " + skinId);
            return null;
        }

        return skinData;
    }

    public StaffSkinData GetEquipStaffSkin(string staffId)
    {
        if (_staffAccountRuntime != null)
        {
            StaffAccountRuntime runtime = ReadStaffAccountRuntime();
            if (runtime == null || runtime.Mode == StaffAccountRuntimeMode.Unavailable) return null;
        }
        if (string.IsNullOrWhiteSpace(staffId))
        {
            DebugLog.LogError("직원 ID가 비어있습니다.");
            return null;
        }

        StaffData staff = StaffDataManager.Instance.GetStaffData(staffId);
        if (staff == null)
        {
            DebugLog.LogError("해당 Id값에 일치하는 직원 정보가 없습니다: " + staffId);
            return null;
        }

        return GetEquipStaffSkin(staff);
    }




    #endregion

    #region Furniture & Kitchen Data

    public int GetFurnitureAndKitchenUtensilCount()
    {
        return _giveKitchenUtensilList.Count + _giveFurnitureList.Count;
    }


    #endregion

    #region FurnitureData

#if UNITY_EDITOR
    private object _editorFurnitureOwner;
    private Func<bool> _editorFurnitureCurrent;
    private Func<string, FurnitureData> _editorFurnitureResolver;
    public void BindEditorOwnedFurniture(object owner, Func<bool> current, Func<string, FurnitureData> resolver)
    {
        if (owner == null || current == null || !current() || resolver == null || _editorFurnitureOwner != null
            || _giveFurnitureList.Count != 0 || _giveFurnitureDataList.Count != 0)
            throw new System.InvalidOperationException("Fresh owned Stage furniture dependency required.");
        _editorFurnitureOwner = owner; _editorFurnitureCurrent = current; _editorFurnitureResolver = resolver;
    }
    public void CloseEditorOwnedFurniture(object owner)
    {
        if (!ReferenceEquals(owner, _editorFurnitureOwner)) throw new System.InvalidOperationException("Different Stage owner.");
        _editorFurnitureCurrent = () => false; _editorFurnitureResolver = null; OnGiveFurnitureHandler = null;
    }
    private void RequireEditorFurniture()
    {
        if (_editorFurnitureOwner != null && (_editorFurnitureCurrent == null || !_editorFurnitureCurrent()))
            throw new System.InvalidOperationException("Stage furniture owner ended; no global fallback.");
    }
#endif
    private FurnitureData ResolveOwnedFurniture(string id)
    {
#if UNITY_EDITOR
        if (_editorFurnitureOwner != null) { RequireEditorFurniture(); return _editorFurnitureResolver(id); }
#endif
        return FurnitureDataManager.Instance.GetFurnitureData(id);
    }

    public void GiveFurniture(FurnitureData data)
    {
#if UNITY_EDITOR
        RequireEditorFurniture();
#endif
        if (_giveFurnitureList.Contains(data.Id))
        {
            DebugLog.Log("이미 가지고 있습니다.");
            return;
        }

        _giveFurnitureList.Add(data.Id);
        _giveFurnitureDataList.Add(data);
        CheckCollectFurnitureSetData();
        OnGiveFurnitureHandler?.Invoke();
    }


    public void GiveFurniture(string id)
    {
        if (_giveFurnitureList.Contains(id))
        {
            DebugLog.Log("이미 가지고 있습니다.");
            return;
        }

        FurnitureData data = ResolveOwnedFurniture(id);
        if (data == null)
        {
            DebugLog.Log("존재하지 않는 ID입니다" + id);
            return;
        }

        GiveFurniture(data);
    }

    public int GetGiveFurnitureCount()
    {
        return _giveFurnitureList.Count;
    }

    public List<FurnitureData> GetGiveFurnitureDataList()
    {
        return _giveFurnitureDataList;
    }


    public bool IsGiveFurniture(string id)
    {
        return _giveFurnitureList.Contains(id);
    }

    public bool IsGiveFurniture(FurnitureData data)
    {
        return _giveFurnitureList.Contains(data.Id);
    }


    public bool IsEquipFurniture(ERestaurantFloorType floor, FurnitureData data)
    {
        int floorIndex = (int)floor;
        int typeIndex = (int)data.Type;
        FurnitureData equipData = _equipFurnitureDatas[floorIndex, typeIndex];

        return equipData != null && equipData.Id == data.Id;
    }


    public bool IsEquipFurniture(ERestaurantFloorType floor, FurnitureType type)
    {
        int floorIndex = (int)floor;
        int typeIndex = (int)type;
        return _equipFurnitureDatas[floorIndex, typeIndex] != null;
    }

    public bool IsEquipFurniture(FurnitureData data)
    {

        int typeIndex = (int)data.Type;
        for(int i = 0, cnt = (int)ERestaurantFloorType.Length; i < cnt; ++i)
        {
            if (_equipFurnitureDatas[i, typeIndex] == null)
                continue;

            if (_equipFurnitureDatas[i, typeIndex].Id == data.Id)
                return true;
        }

        return false;
    }


    public ERestaurantFloorType GetEquipFurnitureFloorType(FurnitureData data)
    {
        int typeIndex = (int)data.Type;

        for (int i = 0, cnt = (int)ERestaurantFloorType.Length; i < cnt; ++i)
        {
            if (_equipFurnitureDatas[i, typeIndex] == null)
                continue;

            if (_equipFurnitureDatas[i, typeIndex].Id == data.Id)
                return (ERestaurantFloorType)i;
        }

        return ERestaurantFloorType.Error;
    }

    public ERestaurantFloorType GetEquipFurnitureFloorType(string id)
    {
        FurnitureData data = FurnitureDataManager.Instance.GetFurnitureData(id);
        if (data == null)
        {
            DebugLog.LogError("존재하지 않는 ID입니다" + id);
            return ERestaurantFloorType.Error;
        }

        return GetEquipFurnitureFloorType(data);
    }


    public void SetEquipFurniture(ERestaurantFloorType type, FurnitureData data)
    {
        if (!_giveFurnitureList.Contains(data.Id))
        {
            DebugLog.LogError("현재 가구를 보유하지 않았습니다: " + data.Id);
            return;
        }

        _equipFurnitureDatas[(int)type, (int)data.Type] = data;
        CheckFurnitureFoodType(type);
        OnChangeFurnitureHandler?.Invoke(type, data.Type);
    }

    public void SetEquipFurniture(ERestaurantFloorType type, string id)
    {
        FurnitureData data = FurnitureDataManager.Instance.GetFurnitureData(id);
        if (data == null)
        {
            DebugLog.Log("존재하지 않는 ID입니다" + id);
            return;
        }
        SetEquipFurniture(type, data);
    }


    public void SetNullEquipFurniture(ERestaurantFloorType floor, FurnitureType type)
    {
        _equipFurnitureDatas[(int)floor, (int)type] = null;
        CheckFurnitureFoodType(floor);
        OnChangeFurnitureHandler?.Invoke(floor, type);
    }


    public FurnitureData GetEquipFurniture(ERestaurantFloorType floor, FurnitureType type)
    {
        return _equipFurnitureDatas[(int)floor, (int)type];
    }

    #endregion

    #region KitchenData

    public void GiveKitchenUtensil(KitchenUtensilData data)
    {
        if (_giveKitchenUtensilList.Contains(data.Id))
        {
            DebugLog.Log("이미 가지고 있습니다.");
            return;
        }

        _giveKitchenUtensilList.Add(data.Id);
        _giveKitchenUtensilDataList.Add(data);
        CheckCollectKitchenUtensilSetData();
        OnGiveKitchenUtensilHandler?.Invoke();
    }


    public void GiveKitchenUtensil(string id)
    {
        KitchenUtensilData data = KitchenUtensilDataManager.Instance.GetKitchenUtensilData(id);
        if (data == null)
        {
            DebugLog.Log("존재하지 않는 ID입니다" + id);
            return;
        }
        GiveKitchenUtensil(data);
    }

    public int GetGiveKitchenUtensilCount()
    {
        return _giveKitchenUtensilList.Count;
    }

    public List<KitchenUtensilData> GetGiveKitchenUtensilDataList()
    {
        return _giveKitchenUtensilDataList;
    }


    public bool IsGiveKitchenUtensil(string id)
    {
        return _giveKitchenUtensilList.Contains(id);
    }

    public bool IsGiveKitchenUtensil(KitchenUtensilData data)
    {
        return _giveKitchenUtensilList.Contains(data.Id);
    }


    public bool IsEquipKitchenUtensil(ERestaurantFloorType floor, KitchenUtensilData data)
    {
        int floorIndex = (int)floor;
        int typeIndex = (int)data.Type;
        KitchenUtensilData equipData = _equipKitchenUtensilDatas[floorIndex, typeIndex];
        return equipData != null && equipData.Id == data.Id;
    }

        public bool IsEquipKitchenUtensil(ERestaurantFloorType floor, KitchenUtensilType type)
    {
        int floorIndex = (int)floor;
        int typeIndex = (int)type;
        return _equipKitchenUtensilDatas[floorIndex, typeIndex] != null;
    }

    public bool IsEquipKitchenUtensil(KitchenUtensilData data)
    {

        int typeIndex = (int)data.Type;
        for (int i = 0, cnt = (int)ERestaurantFloorType.Length; i < cnt; ++i)
        {
            if (_equipKitchenUtensilDatas[i, typeIndex] == null)
                continue;

            if (_equipKitchenUtensilDatas[i, typeIndex].Id == data.Id)
                return true;
        }

        return false;
    }



    public ERestaurantFloorType GetEquipKitchenUtensilFloorType(KitchenUtensilData data)
    {
        int typeIndex = (int)data.Type;

        for (int i = 0, cnt = (int)ERestaurantFloorType.Length; i < cnt; ++i)
        {
            if (_equipKitchenUtensilDatas[i, typeIndex] == null)
                continue;

            if (_equipKitchenUtensilDatas[i, typeIndex].Id == data.Id)
                return (ERestaurantFloorType)i;
        }

        return ERestaurantFloorType.Error;
    }

    public ERestaurantFloorType GetEquipKitchenUtensilFloorType(string id)
    {
        KitchenUtensilData data = KitchenUtensilDataManager.Instance.GetKitchenUtensilData(id);
        if (data == null)
        {
            DebugLog.LogError("존재하지 않는 ID입니다" + id);
            return ERestaurantFloorType.Error;
        }

        return GetEquipKitchenUtensilFloorType(data);
    }


    public void SetEquipKitchenUtensil(ERestaurantFloorType type, KitchenUtensilData data)
    {
        if (!_giveKitchenUtensilList.Contains(data.Id))
        {
            DebugLog.LogError("현재 주방 기구를 보유하지 않았습니다: " + data.Id);
            return;
        }

        _equipKitchenUtensilDatas[(int)type, (int)data.Type] = data;
        CheckKitchenUtensilFoodType(type);
        OnChangeKitchenUtensilHandler?.Invoke(type, data.Type);
    }

    public void SetEquipKitchenUtensil(ERestaurantFloorType type, string id)
    {
        KitchenUtensilData data = KitchenUtensilDataManager.Instance.GetKitchenUtensilData(id);
        if (data == null)
        {
            DebugLog.LogError("존재하지 않는 ID입니다" + id);
            return;
        }

        SetEquipKitchenUtensil(type, data);
    }


    public void SetNullEquipKitchenUtensil(ERestaurantFloorType floor, KitchenUtensilType type)
    {
        _equipKitchenUtensilDatas[(int)floor, (int)type] = null;
        CheckKitchenUtensilFoodType(floor);
        OnChangeKitchenUtensilHandler?.Invoke(floor, type);
    }

    public KitchenUtensilData GetEquipKitchenUtensil(ERestaurantFloorType floor, KitchenUtensilType type)
    {
        return _equipKitchenUtensilDatas[(int)floor, (int)type];
    }

    #endregion

    #region EffectSetData


    public FoodType GetEquipFurnitureFoodType(ERestaurantFloorType type)
    {
        return _furnitureEnabledFoodType[(int)type];
    }


    public FoodType GetEquipKitchenFoodType(ERestaurantFloorType type)
    {
        return _kitchenuntensilEnabledFoodType[(int)type];
    }


    public List<string> GetCollectKitchenUtensilSetDataList()
    {
        return _collectKitchenUtensilSetDataList;
    }

    public List<string> GetCollectFurnitureSetDataList()
    {
        return _collectFurnitureSetDataList;
    }


    public void CheckKitchenUtensilFoodType()
    {
        for(int i = 0, cnt = (int)ERestaurantFloorType.Length; i < cnt; ++i)
        {
            ERestaurantFloorType floor = (ERestaurantFloorType)i;
            CheckFurnitureFoodType(floor);
        }
    }

    public void CheckFurnitureFoodType()
    {
        for (int i = 0, cnt = (int)ERestaurantFloorType.Length; i < cnt; ++i)
        {
            ERestaurantFloorType floor = (ERestaurantFloorType)i;
            CheckKitchenUtensilFoodType(floor);
        }
    }

    private void CheckFurnitureFoodType(ERestaurantFloorType floor)
    {
        int floorIndex = (int)floor;

        if (_equipFurnitureDatas[floorIndex, 0] == null)
        {
            _furnitureEnabledFoodType[floorIndex] = FoodType.None;
            return;
        }
        FoodType foodType = _equipFurnitureDatas[floorIndex, 0].FoodType;
        
        if(foodType == FoodType.None)
        {
            _furnitureEnabledFoodType[floorIndex] = FoodType.None;
            return;
        }

        // 각 음식 타입의 개수를 세기 위한 딕셔너리
        Dictionary<FoodType, int> foodTypeCount = new Dictionary<FoodType, int>();
        
        // 첫 번째 가구의 음식 타입 추가
        if (foodTypeCount.ContainsKey(foodType))
            foodTypeCount[foodType]++;
        else
            foodTypeCount[foodType] = 1;

        for (int i = 1, cnt = (int)FurnitureType.Length; i < cnt; ++i)
        {
            FurnitureData data = _equipFurnitureDatas[floorIndex, i];
            if (data == null)
            {
                _furnitureEnabledFoodType[floorIndex] = FoodType.None;
                return;
            }

            // 각 음식 타입의 개수 카운트
            if (foodTypeCount.ContainsKey(data.FoodType))
                foodTypeCount[data.FoodType]++;
            else
                foodTypeCount[data.FoodType] = 1;
        }

        // 가장 많은 개수를 가진 음식 타입 찾기
        FoodType mostFrequentType = FoodType.None;
        int maxCount = 0;

        foreach (var kvp in foodTypeCount)
        {
            if (kvp.Key != FoodType.None && kvp.Value > maxCount)
            {
                maxCount = kvp.Value;
                mostFrequentType = kvp.Key;
            }
        }

        // 전체 가구 개수 계산
        int totalCount = (int)FurnitureType.Length;
        // 가장 많은 타입이 아닌 나머지 개수 계산
        int differentCount = totalCount - maxCount;
        
        // 다른 타입이 2개를 초과하면 None으로 설정
        if (differentCount > 2)
        {
            _furnitureEnabledFoodType[floorIndex] = FoodType.None;
            return;
        }

        _furnitureEnabledFoodType[floorIndex] = mostFrequentType;
    }


    private void CheckKitchenUtensilFoodType(ERestaurantFloorType floor)
    {
        int floorIndex = (int)floor;
        KitchenUtensilData data = _equipKitchenUtensilDatas[floorIndex, 0];
        if (data == null)
        {
            _kitchenuntensilEnabledFoodType[floorIndex] = FoodType.None;
            return;
        }
        FoodType foodType = _equipKitchenUtensilDatas[floorIndex, 0].FoodType;

        if (foodType == FoodType.None)
        {
            _kitchenuntensilEnabledFoodType[floorIndex] = FoodType.None;
            return;
        }

        // 각 음식 타입의 개수를 세기 위한 딕셔너리
        Dictionary<FoodType, int> foodTypeCount = new Dictionary<FoodType, int>();
        
        // 첫 번째 주방기구의 음식 타입 추가
        if (foodTypeCount.ContainsKey(foodType))
            foodTypeCount[foodType]++;
        else
            foodTypeCount[foodType] = 1;

        for (int i = 1, cnt = (int)KitchenUtensilType.Length; i < cnt; ++i)
        {
            data = _equipKitchenUtensilDatas[floorIndex, i];
            if (data == null)
            {
                _kitchenuntensilEnabledFoodType[floorIndex] = FoodType.None;
                return;
            }

            // 각 음식 타입의 개수 카운트
            if (foodTypeCount.ContainsKey(data.FoodType))
                foodTypeCount[data.FoodType]++;
            else
                foodTypeCount[data.FoodType] = 1;
        }

        // 가장 많은 개수를 가진 음식 타입 찾기
        FoodType mostFrequentType = FoodType.None;
        int maxCount = 0;

        foreach (var kvp in foodTypeCount)
        {
            if (kvp.Key != FoodType.None && kvp.Value > maxCount)
            {
                maxCount = kvp.Value;
                mostFrequentType = kvp.Key;
            }
        }

        // 전체 주방기구 개수 계산
        int totalCount = (int)KitchenUtensilType.Length;
        // 가장 많은 타입이 아닌 나머지 개수 계산
        int differentCount = totalCount - maxCount;
        
        // 다른 타입이 2개를 초과하면 None으로 설정
        if (differentCount > 2)
        {
            _kitchenuntensilEnabledFoodType[floorIndex] = FoodType.None;
            return;
        }

        _kitchenuntensilEnabledFoodType[floorIndex] = mostFrequentType;
    }

    private void CheckCollectFurnitureSetData()
    {
        _collectFurnitureSetDataList.Clear();
       Dictionary<string, int> _setDataCountDic = new Dictionary<string, int>();
        for(int i = 0, cnt = _giveFurnitureList.Count; i < cnt; ++i)
        {
            FurnitureData data = ResolveOwnedFurniture(_giveFurnitureList[i]);
            if (data == null)
                throw new Exception("해당 id를 가진 가구 데이터가 존재하지 않습니다: " + _giveFurnitureList[i]);

            if (_setDataCountDic.ContainsKey(data.Id))
                _setDataCountDic[data.Id]++;
            else
                _setDataCountDic.Add(data.Id, 1);

        }

        foreach(var v in _setDataCountDic)
        {
            if (v.Value < ConstValue.SET_EFFECT_ENABLE_FURNITURE_COUNT)
                continue;

            _collectFurnitureSetDataList.Add(v.Key);
        }
    }

    private void CheckCollectKitchenUtensilSetData()
    {
        _collectKitchenUtensilSetDataList.Clear();
        Dictionary<string, int> _setDataCountDic = new Dictionary<string, int>();
        for (int i = 0, cnt = _giveKitchenUtensilList.Count; i < cnt; ++i)
        {
            KitchenUtensilData data = KitchenUtensilDataManager.Instance.GetKitchenUtensilData(_giveKitchenUtensilList[i]);
            if (data == null)
                throw new Exception("해당 id를 가진 주방 기구 데이터가 존재하지 않습니다: " + _giveKitchenUtensilList[i]);

            if (_setDataCountDic.ContainsKey(data.Id))
                _setDataCountDic[data.Id]++;
            else
                _setDataCountDic.Add(data.Id, 1);

        }

        foreach (var v in _setDataCountDic)
        {
            if (v.Value < ConstValue.SET_EFFECT_ENABLE_KITCHEN_UTENSIL_COUNT)
                continue;

            _collectKitchenUtensilSetDataList.Add(v.Key);
        }
    }

    #endregion

    #region TableData

    public SaveTableData GetTableData(ERestaurantFloorType floor, TableType type)
    {
        int floorIndex = (int)floor;
        int typeIndex = (int)type;

        return _saveTableDatas[floorIndex, typeIndex];
    }

    #endregion


    #region KitchenData

    public int GetSinkBowlCount(ERestaurantFloorType floor)
    {
        int floorIndex = (int)floor;
        return _saveKitchenDatas[floorIndex].SinkBowlCount;
    }

    public void SetMaxSinkBowlCount(ERestaurantFloorType floor, int maxBowlCount)
    {
        int floorIndex = (int)floor;
        maxBowlCount = Mathf.Max(6, maxBowlCount);
        _saveKitchenDatas[floorIndex].SetMaxSinkBowlCount(maxBowlCount);
        OnChangeMaxSinkBowlHandler?.Invoke();
    }

    public int GetMaxSinkBowlCount(ERestaurantFloorType floor)
    {
        int floorIndex = (int)floor;
        return _saveKitchenDatas[floorIndex].MaxSinkBowlCount;
    }

    // Same saved table and kitchen snapshot; notify only after both are committed.
    internal bool TryProcessCleaningBowl(ERestaurantFloorType floor, TableType type, SaveTableData expected = null)
    {
        var table = GetTableData(floor, type);
        if (expected != null && !ReferenceEquals(expected, table)) return false;
        if (table.CleaningBowlProcessed) return true;
        var kitchen = _saveKitchenDatas[(int)floor];
        if (!kitchen.GetBowlAddEnabled()) return false;
        table.SetNeedCleaning(true);
        table.SetCleaningBowlProcessed(true);
        kitchen.AddSinkBowlCount();
        OnChangeSinkBowlHandler?.Invoke();
        return true;
    }

    public void AddSinkBowlCount(ERestaurantFloorType floor)
    {
        int floorIndex = (int)floor;
        if (!_saveKitchenDatas[floorIndex].GetBowlAddEnabled())
        {
            DebugLog.LogError("현재 씽크대가 꽉찼습니다:" + _saveKitchenDatas[floorIndex].SinkBowlCount + "/" + _saveKitchenDatas[floorIndex].MaxSinkBowlCount);
            return;
        }

        _saveKitchenDatas[floorIndex].AddSinkBowlCount();
        OnChangeSinkBowlHandler?.Invoke();
    }

    public void SubSinkBowlCount(ERestaurantFloorType floor)
    {
        int floorIndex = (int)floor;
        if (_saveKitchenDatas[floorIndex].SinkBowlCount <= 0)
        {
            DebugLog.LogError("현재 씽크대가 비어있습니다.");
            return;
        }

        _saveKitchenDatas[floorIndex].SubSinkBowlCount();
        OnChangeSinkBowlHandler?.Invoke();
    }

    public bool GetBowlAddEnabled(ERestaurantFloorType floor)
    {
        int floorIndex = (int)floor;
        return _saveKitchenDatas[floorIndex].GetBowlAddEnabled();
    }

    #endregion

    #region ServerData

    public ServerStageData SaveData()
    {
        ServerStageData data = new ServerStageData();

        data.UnlockFloor = _unlockFloor;
        data.Score = _score;
        data.Tip = _tip;
        data.Satisfaction = _satisfaction;
        data.FeverGauge = _feverGauge;
        data.WaitingParties = _waitingParties;

        data.SaveKitchenDataList = ConvertKitchenDataToList();
        data.SaveTableDataList = ConvertTableDataToList();
        data.CoinAreaDataList = ConvertCoinAreaDataToList();
        data.GarbageAreaDataList = ConvertGarbageAreaDataToList();

        // ✅ 딕셔너리 형태로 저장
        data.EquipStaffDataDic = new Dictionary<string, Dictionary<string, string>>();
        foreach (var floorKvp in _equipStaffTypeDic)
        {
            string floorKey = floorKvp.Key.ToString();
            data.EquipStaffDataDic[floorKey] = new Dictionary<string, string>();

            foreach (var typeKvp in floorKvp.Value)
            {
                string equipKey = typeKvp.Key.ToString();
                string staffId = typeKvp.Value?.Id ?? "";
                data.EquipStaffDataDic[floorKey][equipKey] = staffId;
            }
        }

        // 직원 정보 복사
        data.GiveStaffList = _giveStaffDic.Values.Select(CopyStaffRecord).ToList();

        // 획득한 가구 정보 (List 그대로 할당)
        data.GiveFurnitureList = new List<string>(_giveFurnitureList);

        // 장착된 가구 데이터 변환 (FurnitureData[,] → List<List<string>>)
        data.EquipFurnitureList = new List<List<string>>();
        for (int i = 0; i < (int)ERestaurantFloorType.Length; i++)
        {
            List<string> furnitureList = new List<string>();
            for (int j = 0; j < (int)FurnitureType.Length; j++)
            {
                furnitureList.Add(_equipFurnitureDatas[i, j] != null ? _equipFurnitureDatas[i, j].Id : "");
            }
            data.EquipFurnitureList.Add(furnitureList);
        }

        // 획득한 주방 기구 정보 (List 그대로 할당)
        data.GiveKitchenUtensilList = new List<string>(_giveKitchenUtensilList);

        // 장착된 주방 기구 데이터 변환 (KitchenUtensilData[,] → List<List<string>>)
        data.EquipKitchenUtensilList = new List<List<string>>();
        for (int i = 0; i < (int)ERestaurantFloorType.Length; i++)
        {
            List<string> kitchenUtensilList = new List<string>();
            for (int j = 0; j < (int)KitchenUtensilType.Length; j++)
            {
                kitchenUtensilList.Add(_equipKitchenUtensilDatas[i, j] != null ? _equipKitchenUtensilDatas[i, j].Id : "");
            }
            data.EquipKitchenUtensilList.Add(kitchenUtensilList);
        }

        return data;
    }

public bool LoadData(ServerStageData loadData)
{
    if (loadData == null)
        return false;
    if (_staffAccountRuntime != null)
    {
        StaffAccountRuntime runtime = ReadStaffAccountRuntime();
        if (runtime == null || runtime.IsMigrationProtected) return false;
    }

    // Reapplying even identical data invalidates an older baseline. Keep the guard until all legacy callbacks return.
    MarkStaffRuntimeChanged();
    _staffRuntimeApplyDepth++;
    try
    {
    _unlockFloor = loadData.UnlockFloor;
    _score = loadData.Score;
    _tip = loadData.Tip;
    _satisfaction = Mathf.Clamp(loadData.Satisfaction, ConstValue.MIN_SATISFACTION, ConstValue.MAX_SATISFACTION);
    _feverGauge = loadData.FeverGauge;
    _waitingParties = loadData.WaitingParties ?? WaitingPartySaveData.FromLegacy(loadData.WaitingCustomerIdList);


        _giveStaffDic.Clear();
        for (int i = 0, cnt = loadData.GiveStaffList.Count; i < cnt; ++i)
        {
            if (string.IsNullOrWhiteSpace(loadData.GiveStaffList[i].Id))
                throw new Exception("아이디 값이 이상합니다: " + loadData.GiveStaffList[i].Id);

            _giveStaffDic.Add(loadData.GiveStaffList[i].Id, CopyStaffRecord(loadData.GiveStaffList[i]));
    }

    // ✅ 딕셔너리에서 로드 (하위 호환성 포함)
    if (loadData.EquipStaffDataDic != null && loadData.EquipStaffDataDic.Count > 0)
    {
        // 새로운 딕셔너리 형태로 저장된 데이터 로드
        foreach (var floorKvp in loadData.EquipStaffDataDic)
        {
            // ✅ Floor enum 파싱 실패 시 스킵
            if (!System.Enum.TryParse<ERestaurantFloorType>(floorKvp.Key, out ERestaurantFloorType floor))
            {
                DebugLog.LogError($"알 수 없는 Floor 타입입니다. 스킵합니다: {floorKvp.Key}");
                continue;
            }

            // 딕셔너리에 해당 floor가 없으면 초기화
            if (!_equipStaffTypeDic.ContainsKey(floor))
            {
                _equipStaffTypeDic[floor] = new Dictionary<EquipStaffType, StaffData>();
                for (int j = 0, cntJ = (int)EquipStaffType.Length; j < cntJ; ++j)
                {
                    _equipStaffTypeDic[floor][(EquipStaffType)j] = null;
                }
            }

            foreach (var typeKvp in floorKvp.Value)
            {
                // ✅ EquipStaff enum 파싱 실패 시 스킵
                if (!System.Enum.TryParse<EquipStaffType>(typeKvp.Key, out EquipStaffType equipType))
                {
                    DebugLog.LogError($"알 수 없는 EquipStaff 타입입니다. 스킵합니다: {typeKvp.Key}");
                    continue;
                }

                // 딕셔너리에 해당 equipType이 없으면 추가
                if (!_equipStaffTypeDic[floor].ContainsKey(equipType))
                {
                    _equipStaffTypeDic[floor][equipType] = null;
                }

                string staffId = typeKvp.Value;
                if (string.IsNullOrWhiteSpace(staffId))
                {
                    _equipStaffTypeDic[floor][equipType] = null;
                }
                else
                {
                    StaffData staffData = StaffDataManager.Instance.GetStaffData(staffId);
                    _equipStaffTypeDic[floor][equipType] = staffData;
                }
            }
        }
    }
    else
    {
        DebugLog.LogError("EquipStaffDataDic가 비어있거나 null입니다. 기본값으로 초기화합니다.");
        // 기본값으로 초기화
        for (int i = 0; i < (int)ERestaurantFloorType.Length; i++)
        {
            ERestaurantFloorType floor = (ERestaurantFloorType)i;
            if (!_equipStaffTypeDic.ContainsKey(floor))
            {
                _equipStaffTypeDic[floor] = new Dictionary<EquipStaffType, StaffData>();
            }
            
            for (int j = 0; j < (int)EquipStaffType.Length; j++)
            {
                EquipStaffType equipType = (EquipStaffType)j;
                if (!_equipStaffTypeDic[floor].ContainsKey(equipType))
                {
                    _equipStaffTypeDic[floor][equipType] = null;
                }
            }
        }
    }

    // ✅ 가구 정보 로드
    _giveFurnitureList = loadData.GiveFurnitureList;
    _giveFurnitureDataList.Clear();
    for (int i = 0, cnt = _giveFurnitureList.Count; i < cnt; ++i)
    {
        FurnitureData data = FurnitureDataManager.Instance.GetFurnitureData(_giveFurnitureList[i]);
        if (data == null)
        {
            DebugLog.LogError("존재하지 않는 가구 ID입니다: " + _giveFurnitureList[i]);
            continue;
        }
        _giveFurnitureDataList.Add(data);
    }

    // ✅ 장착된 가구 데이터 로드
    for (int i = 0, cnt = loadData.EquipFurnitureList.Count; i < cnt; ++i)
    {
        for (int j = 0, cntJ = loadData.EquipFurnitureList[i].Count; j < cntJ; ++j)
        {
            string furnitureId = loadData.EquipFurnitureList[i][j];
            if (string.IsNullOrWhiteSpace(furnitureId))
                continue;

            FurnitureData data = FurnitureDataManager.Instance.GetFurnitureData(furnitureId);
            SetEquipFurniture((ERestaurantFloorType)i, data);
        }
    }

    // ✅ 주방 기구 정보 로드
    _giveKitchenUtensilList = loadData.GiveKitchenUtensilList;
    _giveKitchenUtensilDataList.Clear();
    for (int i = 0, cnt = _giveKitchenUtensilList.Count; i < cnt; ++i)
    {
        KitchenUtensilData data = KitchenUtensilDataManager.Instance.GetKitchenUtensilData(_giveKitchenUtensilList[i]);
        if (data == null)
        {
            DebugLog.LogError("존재하지 않는 주방 기구 ID입니다: " + _giveKitchenUtensilList[i]);
            continue;
        }
        _giveKitchenUtensilDataList.Add(data);
    }

    // ✅ 장착된 주방 기구 데이터 로드
    for (int i = 0, cnt = loadData.EquipKitchenUtensilList.Count; i < cnt; ++i)
    {
        for (int j = 0, cntJ = loadData.EquipKitchenUtensilList[i].Count; j < cntJ; ++j)
        {
            string kitchenUtensilId = loadData.EquipKitchenUtensilList[i][j];
            if (string.IsNullOrWhiteSpace(kitchenUtensilId))
                continue;

            KitchenUtensilData data = KitchenUtensilDataManager.Instance.GetKitchenUtensilData(kitchenUtensilId);
            SetEquipKitchenUtensil((ERestaurantFloorType)i, data);
        }
    }

    // ✅ 주방 데이터 로드
    for(int i = 0; i < loadData.SaveKitchenDataList.Count; ++i)
    {
        SaveKitchenData kitchenData = loadData.SaveKitchenDataList[i];

        int floorIndex = (int)kitchenData.FloorType;
        _saveKitchenDatas[floorIndex] = kitchenData;
    }

    // ✅ 테이블 데이터 로드
    for (int i = 0; i < loadData.SaveTableDataList.Count; i++)
    {
        var floorList = loadData.SaveTableDataList[i];
        for (int j = 0; j < floorList.Count; j++)
        {
            SaveTableData tableData = floorList[j];

            // enum 인덱스 변환
            int floorIndex = (int)tableData.FloorType;
            int tableIndex = (int)tableData.TableType;

            // 배열 범위 체크
            if (floorIndex >= 0 && floorIndex < (int)ERestaurantFloorType.Length &&
                tableIndex >= 0 && tableIndex < (int)TableType.Length)
            {
                _saveTableDatas[floorIndex, tableIndex] = tableData;
            }
            else
            {
                DebugLog.LogError($"[LoadData] 잘못된 테이블 인덱스 floor:{floorIndex}, table:{tableIndex}");
            }
        }
    }

    // ✅ 코인 및 가비지 영역 데이터 로드
    ConvertListToCoinAreaDataArray(loadData.CoinAreaDataList);
    ConvertListToGarbageAreaDataArray(loadData.GarbageAreaDataList);

    // ✅ 직원 데이터 리스트 재구성
    _giveStaffDataList.Clear();
    foreach (var staffSaveData in _giveStaffDic.Values)
    {
        StaffData staffData = StaffDataManager.Instance.GetStaffData(staffSaveData.Id);
        if (staffData != null)
        {
            _giveStaffDataList.Add(staffData);
        }
    }

    // ✅ 음식 타입 및 세트 효과 체크
    CheckKitchenUtensilFoodType();
    CheckFurnitureFoodType();

    CheckCollectKitchenUtensilSetData();
    CheckCollectFurnitureSetData();

    return true;
    }
    finally
    {
        _staffRuntimeApplyDepth--;
    }
}


    private List<List<CoinAreaData>> ConvertCoinAreaDataToList()
    {
        List<List<CoinAreaData>> list = new List<List<CoinAreaData>>();
        for (int i = 0; i < (int)ERestaurantFloorType.Length; i++)
        {
            List<CoinAreaData> row = new List<CoinAreaData>();
            for (int j = 0; j < (int)TableType.Length * 2; j++)
            {
                CoinAreaData data = _coinAreaDatas[i, j];
                row.Add(data ?? new CoinAreaData()); // NULL 방지
            }
            list.Add(row);
        }
        return list;
    }

    private List<List<SaveTableData>> ConvertTableDataToList()
    {
        List<List<SaveTableData>> list = new List<List<SaveTableData>>();
        for (int i = 0; i < (int)ERestaurantFloorType.Length; i++)
        {
            List<SaveTableData> row = new List<SaveTableData>();
            for (int j = 0; j < (int)TableType.Length; j++)
            {
                SaveTableData data = _saveTableDatas[i, j];
                row.Add(data ?? new SaveTableData((ERestaurantFloorType)i, (TableType)j)); // NULL 방지
            }
            list.Add(row);
        }
        return list;
    }

    private List<SaveKitchenData> ConvertKitchenDataToList()
    {
        List<SaveKitchenData> list = new List<SaveKitchenData>();
        for (int i = 0; i < _saveKitchenDatas.Length; i++)
        {
            SaveKitchenData data = _saveKitchenDatas[i];
            list.Add(data);
        }

        return list;
    }

    // 🔹 `GarbageAreaData[,]` → `List<List<GarbageAreaData>>` 변환
    private List<List<GarbageAreaData>> ConvertGarbageAreaDataToList()
    {
        List<List<GarbageAreaData>> list = new List<List<GarbageAreaData>>();
        for (int i = 0; i < (int)ERestaurantFloorType.Length; i++)
        {
            List<GarbageAreaData> row = new List<GarbageAreaData>();
            for (int j = 0; j < (int)TableType.Length; j++)
            {
                GarbageAreaData data = _garbageAreaDatas[i, j];
                row.Add(data ?? new GarbageAreaData()); // NULL 방지
            }
            list.Add(row);
        }
        return list;
    }


    private void ConvertListToCoinAreaDataArray(List<List<CoinAreaData>> list)
    {
        for (int i = 0; i < list.Count; i++)
        {
            for (int j = 0; j < list[i].Count; j++)
            {
                if (_coinAreaDatas[i, j] == null)
                    _coinAreaDatas[i, j] = new CoinAreaData(); // NULL 방지

                _coinAreaDatas[i, j].SetCoinCount(list[i][j].CoinCount);
                _coinAreaDatas[i, j].SetMoney(list[i][j].Money);
            }
        }
    }

    // 🔹 `List<List<GarbageAreaData>>` → `GarbageAreaData[,]` 변환 함수
    private void ConvertListToGarbageAreaDataArray(List<List<GarbageAreaData>> list)
    {
        for (int i = 0; i < list.Count; i++)
        {
            for (int j = 0; j < list[i].Count; j++)
            {
                if (_garbageAreaDatas[i, j] == null)
                    _garbageAreaDatas[i, j] = new GarbageAreaData(); // NULL 방지

                _garbageAreaDatas[i, j].SetCount(list[i][j].Count);
            }
        }
    }

    #endregion
}
