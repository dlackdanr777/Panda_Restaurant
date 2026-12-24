using BackEnd;
using LitJson;
using Muks.BackEnd;
using System;
using System.Collections.Generic;

public class LoadUserData
{
    public bool IsValid { get; private set; }
    public CustomerEncounterLoadStatus EncounterLoadStatus { get; private set; }
    public List<CustomerEncounterSaveData> CustomerEncounterRecords { get; private set; } = new List<CustomerEncounterSaveData>();

    public bool IsFirstTutorialClear;
    // null means an older row has no payment evidence; it is not permission to grant retroactive gold.
    public bool? FirstTutorialStartRewardGranted;
    public int? QuestStaffGrantMask;
    public bool IsMiniGameTutorialClear;
    public bool IsFeverTutorialClear;
    public bool IsGatecrasher1TutorialClear;
    public bool IsGatecrasher2TutorialClear;
    public bool IsSpecialCustomer1TutorialClear;
    public bool IsSpecialCustomer2TutorialClear;
    public bool IsFurnitureTutorialClear;
    public bool IsRecipeTutorialClear;

    public EStage _unlockStage;
    public int Dia;
    public long Money;
    public long TotalAddMoney;
    public long DailyAddMoney;
    public long WeeklyAddMoney;
    public int Score;
    public int TotalCookCount;
    public int DailyCookCount;
    public int WeeklyCookCount;
    public int TotalCumulativeCustomerCount;
    public int DailyCumulativeCustomerCount;
    public int WeeklyCumulativeCustomerCount;
    public int PromotionCount;
    public int TotalAdvertisingViewCount;
    public int DailyAdvertisingViewCount;
    public int TotalCleanCount;
    public int DailyCleanCount;
    public int WeeklyCleanCount;
    public int TotalVisitSpecialCustomerCount;
    public int TotalExterminationGatecrasherCustomer1Count;
    public int TotalExterminationGatecrasherCustomer2Count;
    public int WeeklyExterminationGatecrasherCustomerCount;
    public int TotalUseGachaMachineCount;

    public string UserId;
    public string FirstAccessTime;
    public string LastAccessTime;
    public string LastAttendanceTime;
    public int TotalAttendanceDays;

    public Dictionary<string, int> GiveRecipeLevelDic = new Dictionary<string, int>();
    public Dictionary<string, int> RecipeCookCountDic = new Dictionary<string, int>();

    public Dictionary<string, int> GiveGachaItemCountDic = new Dictionary<string, int>();
    public Dictionary<string, int> GiveGachaItemLevelDic = new Dictionary<string, int>();

    public HashSet<string> GiveStaffSkinSet = new HashSet<string>();
    public HashSet<string> DoneMainChallengeSet = new HashSet<string>();
    public HashSet<string> ClearMainChallengeSet = new HashSet<string>();
    public HashSet<string> DoneAllTimeChallengeSet = new HashSet<string>();
    public HashSet<string> ClearAllTimeChallengeSet = new HashSet<string>();
    public HashSet<string> DoneDailyChallengeSet = new HashSet<string>();
    public HashSet<string> ClearDailyChallengeSet = new HashSet<string>();
    public HashSet<string> DoneWeeklyChallengeSet = new HashSet<string>();
    public HashSet<string> ClearWeeklyChallengeSet = new HashSet<string>();

    public Dictionary<string, SaveCustomerData> EnabledCustomerDataDic = new Dictionary<string, SaveCustomerData>();
    public HashSet<string> GiveCustomerSkinSet = new HashSet<string>();

    public HashSet<string> NotificationMessageSet = new HashSet<string>();
    public HashSet<string> ClearNotificationMessageSet = new HashSet<string>();

    public Dictionary<string, SaveTimeData> TimeDataDic = new Dictionary<string, SaveTimeData>();


    //#####광고 관련 변수#############

    public int AddCustomerAdCount;
    public int FeverAdCount;
    public int DoubleTipCounterAdCount;
    public int AddCustomerDiaCount;
    public int FeverDiaCount;

    public int DailyAdGoldRewardCount;
    public int DailyAdDiaRewardCount;

    //###############################

    /// <summary>
    /// 현재 최초 실행의 정적 기본값을 별도 메모리 자료로 만든다. 기존 계정의 UserInfo/타이머를 읽지 않는다.
    /// 기존 GetSaveUserData의 컬럼 표현을 유지하며, 호출되지 않던 SetFirstAccessTime 보상은 활성화하지 않는다.
    /// 인증에서 신규 생성이 확인된 경로에서만 사용한다. 행 부재나 복원 실패의 대체값이 아니다.
    /// </summary>
    public static Param CreateInitialGameData(DateTime lastAccessTime)
    {
#if UNITY_EDITOR
        // Avoid SDK Add/Parse during AP fixture construction; validate fence ownership.
        if (UserInfo.EditorHasAnyApMarker()) return EditorCreateApInitialGameData(lastAccessTime);
#endif
        var param = new Param();
#if PANDA_QA_PLAYER && !UNITY_EDITOR
        UserInfo.PlayerApAdd(param, GameDataRestoreContext.FirstTutorialStartRewardGrantedFieldName, false);
#else
        param.Add(GameDataRestoreContext.FirstTutorialStartRewardGrantedFieldName, false);
#endif
#if PANDA_QA_PLAYER && !UNITY_EDITOR
        UserInfo.PlayerApAdd(param, QuestStaffTutorialPolicy.GrantFieldName, 0);
#else
        param.Add(QuestStaffTutorialPolicy.GrantFieldName, 0);
#endif
        foreach (string field in new[]
        {
            "IsFirstTutorialClear", "IsMiniGameTutorialClear", "IsFeverTutorialClear",
            "IsGatecrasher1TutorialClear", "IsGatecrasher2TutorialClear",
            "IsSpecialCustomer1TutorialClear", "IsSpecialCustomer2TutorialClear",
            "IsFurnitureTutorialClear", "IsRecipeTutorialClear"
        })
#if PANDA_QA_PLAYER && !UNITY_EDITOR
            UserInfo.PlayerApAdd(param, field, false);
#else
            param.Add(field, false);
#endif

        foreach (string field in new[]
        {
            "UnlockStage", "Dia", "Score", "TotalCookCount", "DailyCookCount", "WeeklyCookCount",
            "TotalCumulativeCustomerCount", "DailyCumulativeCustomerCount", "WeeklyCumulativeCustomerCount",
            "PromotionCount", "TotalAdvertisingViewCount", "DailyAdvertisingViewCount",
            "TotalCleanCount", "DailyCleanCount", "WeeklyCleanCount", "TotalVisitSpecialCustomerCount",
            "TotalExterminationGatecrasherCustomer1Count", "TotalExterminationGatecrasherCustomer2Count",
            "WeeklyExterminationGatecrasherCustomerCount", "TotalUseGachaMachineCount", "TotalAttendanceDays",
            "AddCustomerAdCount", "DoubleTipCounterAdCount", "FeverAdCount",
            "AddCustomerDiaCount", "FeverDiaCount", "DailyAdGoldRewardCount", "DailyAdDiaRewardCount"
        })
#if PANDA_QA_PLAYER && !UNITY_EDITOR
            UserInfo.PlayerApAdd(param, field, 0);
#else
            param.Add(field, 0);
#endif

        foreach (string field in new[] { "Money", "TotalAddMoney", "DailyAddMoney", "WeeklyAddMoney" })
#if PANDA_QA_PLAYER && !UNITY_EDITOR
            UserInfo.PlayerApAdd(param, field, 0L);
#else
            param.Add(field, 0L);
#endif
        foreach (string field in new[] { "UserId", "FirstAccessTime", "LastAttendanceTime" })
#if PANDA_QA_PLAYER && !UNITY_EDITOR
            UserInfo.PlayerApAdd(param, field, string.Empty);
#else
            param.Add(field, string.Empty);
#endif
#if PANDA_QA_PLAYER && !UNITY_EDITOR
        UserInfo.PlayerApAdd(param, "LastAccessTime", lastAccessTime.ToString());
#else
        param.Add("LastAccessTime", lastAccessTime.ToString());
#endif

        foreach (string field in new[]
        {
            "GiveRecipeList", "RecipeCookCountList", "GiveGachaItemCountList", "GiveGachaItemLevelList",
            "GiveStaffSkinList", "EnabledCustomerDataList", "GiveCustomerSkinList",
            "DoneMainChallengeList", "ClearMainChallengeList", "DoneAllTimeChallengeList", "ClearAllTimeChallengeList",
            "DoneDailyChallengeList", "ClearDailyChallengeList", "DoneWeeklyChallengeList", "ClearWeeklyChallengeList",
            "NotificationMessageList", "ClearNotificationMessageList", "TimeDataList", CustomerEncounterCatalog.StateListField
        })
#if PANDA_QA_PLAYER && !UNITY_EDITOR
            UserInfo.PlayerApAdd(param, field, new object[0]);
#else
            param.Add(field, new object[0]);
#endif
#if PANDA_QA_PLAYER && !UNITY_EDITOR
        UserInfo.PlayerApAdd(param, CustomerEncounterCatalog.StateVersionField, CustomerEncounterCatalog.StateVersion);
#else
        param.Add(CustomerEncounterCatalog.StateVersionField, CustomerEncounterCatalog.StateVersion);
#endif
        return param;
    }


#if UNITY_EDITOR
    private static Param EditorCreateApInitialGameData(DateTime lastAccessTime)
    {
        var param = new Param();
        string owner = UnityEditor.SessionState.GetString("Panda.AP01.OwnedSessionId", "");
        UserInfo.EditorApParamObject(param, owner);
        UserInfo.EditorApAdd(param, GameDataRestoreContext.FirstTutorialStartRewardGrantedFieldName, false);
        UserInfo.EditorApAdd(param, QuestStaffTutorialPolicy.GrantFieldName, 0);
        foreach (string field in new[]
        {
            "IsFirstTutorialClear", "IsMiniGameTutorialClear", "IsFeverTutorialClear",
            "IsGatecrasher1TutorialClear", "IsGatecrasher2TutorialClear",
            "IsSpecialCustomer1TutorialClear", "IsSpecialCustomer2TutorialClear",
            "IsFurnitureTutorialClear", "IsRecipeTutorialClear"
        })
            UserInfo.EditorApAdd(param, field, false);

        foreach (string field in new[]
        {
            "UnlockStage", "Dia", "Score", "TotalCookCount", "DailyCookCount", "WeeklyCookCount",
            "TotalCumulativeCustomerCount", "DailyCumulativeCustomerCount", "WeeklyCumulativeCustomerCount",
            "PromotionCount", "TotalAdvertisingViewCount", "DailyAdvertisingViewCount",
            "TotalCleanCount", "DailyCleanCount", "WeeklyCleanCount", "TotalVisitSpecialCustomerCount",
            "TotalExterminationGatecrasherCustomer1Count", "TotalExterminationGatecrasherCustomer2Count",
            "WeeklyExterminationGatecrasherCustomerCount", "TotalUseGachaMachineCount", "TotalAttendanceDays",
            "AddCustomerAdCount", "DoubleTipCounterAdCount", "FeverAdCount",
            "AddCustomerDiaCount", "FeverDiaCount", "DailyAdGoldRewardCount", "DailyAdDiaRewardCount"
        })
            UserInfo.EditorApAdd(param, field, 0);

        foreach (string field in new[] { "Money", "TotalAddMoney", "DailyAddMoney", "WeeklyAddMoney" })
            UserInfo.EditorApAdd(param, field, 0L);
        foreach (string field in new[] { "UserId", "FirstAccessTime", "LastAttendanceTime" })
            UserInfo.EditorApAdd(param, field, string.Empty);
        UserInfo.EditorApAdd(param, "LastAccessTime", lastAccessTime.ToString());

        foreach (string field in new[]
        {
            "GiveRecipeList", "RecipeCookCountList", "GiveGachaItemCountList", "GiveGachaItemLevelList",
            "GiveStaffSkinList", "EnabledCustomerDataList", "GiveCustomerSkinList",
            "DoneMainChallengeList", "ClearMainChallengeList", "DoneAllTimeChallengeList", "ClearAllTimeChallengeList",
            "DoneDailyChallengeList", "ClearDailyChallengeList", "DoneWeeklyChallengeList", "ClearWeeklyChallengeList",
            "NotificationMessageList", "ClearNotificationMessageList", "TimeDataList", CustomerEncounterCatalog.StateListField
        })
            UserInfo.EditorApAdd(param, field, new object[0]);
        UserInfo.EditorApAdd(param, CustomerEncounterCatalog.StateVersionField, CustomerEncounterCatalog.StateVersion);
        UserInfo.EditorApParamObject(param, owner);
        return param;
    }
#endif

    public LoadUserData(JsonData json)
    {
        if (json == null || json.Count == 0)
            return;

        try
        {
            JsonData data = json[0];

            // The grant marker is evidence, unlike optional legacy convenience fields. Never coerce it.
            if (data.ContainsKey(GameDataRestoreContext.FirstTutorialStartRewardGrantedFieldName))
            {
                JsonData granted = data[GameDataRestoreContext.FirstTutorialStartRewardGrantedFieldName];
                if (granted == null || !granted.IsBoolean) return;
                FirstTutorialStartRewardGranted = (bool)granted;
            }

            if (data.ContainsKey(QuestStaffTutorialPolicy.GrantFieldName))
            {
                JsonData grants = data[QuestStaffTutorialPolicy.GrantFieldName];
                if (grants == null || (!grants.IsInt && !grants.IsLong)
                    || !QuestStaffTutorialPolicy.TryParseGrantMask(grants.ToString(), out int mask)) return;
                QuestStaffGrantMask = mask;
            }

            // 안전한 데이터 가져오기 헬퍼 함수
            bool GetBool(string key) => data.ContainsKey(key) && data[key].ToString().ToLower() == "true";
            int GetInt(string key) => data.ContainsKey(key) && int.TryParse(data[key].ToString(), out int value) ? value : 0;
            long GetLong(string key) => data.ContainsKey(key) && long.TryParse(data[key].ToString(), out long value) ? value : 0;
            string GetString(string key) => data.ContainsKey(key) ? data[key].ToString() : string.Empty;

            IsFirstTutorialClear = GetBool("IsFirstTutorialClear");
            IsMiniGameTutorialClear = GetBool("IsMiniGameTutorialClear");
            IsFeverTutorialClear = GetBool("IsFeverTutorialClear");
            IsGatecrasher1TutorialClear = GetBool("IsGatecrasher1TutorialClear");
            IsGatecrasher2TutorialClear = GetBool("IsGatecrasher2TutorialClear");
            IsSpecialCustomer1TutorialClear = GetBool("IsSpecialCustomer1TutorialClear");
            IsSpecialCustomer2TutorialClear = GetBool("IsSpecialCustomer2TutorialClear");
            IsFurnitureTutorialClear = GetBool("IsFurnitureTutorialClear");
            IsRecipeTutorialClear = GetBool("IsRecipeTutorialClear");

            Dia = GetInt("Dia");
            Money = GetLong("Money");
            TotalAddMoney = GetLong("TotalAddMoney");
            DailyAddMoney = GetLong("DailyAddMoney");
            Score = GetInt("Score");
            TotalCookCount = GetInt("TotalCookCount");
            DailyCookCount = GetInt("DailyCookCount");
            TotalCumulativeCustomerCount = GetInt("TotalCumulativeCustomerCount");
            DailyCumulativeCustomerCount = GetInt("DailyCumulativeCustomerCount");
            PromotionCount = GetInt("PromotionCount");
            TotalAdvertisingViewCount = GetInt("TotalAdvertisingViewCount");
            DailyAdvertisingViewCount = GetInt("DailyAdvertisingViewCount");
            TotalCleanCount = GetInt("TotalCleanCount");
            DailyCleanCount = GetInt("DailyCleanCount");
            TotalVisitSpecialCustomerCount = GetInt("TotalVisitSpecialCustomerCount");
            TotalExterminationGatecrasherCustomer1Count = GetInt("TotalExterminationGatecrasherCustomer1Count");
            TotalExterminationGatecrasherCustomer2Count = GetInt("TotalExterminationGatecrasherCustomer2Count");
            TotalUseGachaMachineCount = GetInt("TotalUseGachaMachineCount");
            TotalAttendanceDays = GetInt("TotalAttendanceDays");

            WeeklyAddMoney = GetLong("WeeklyAddMoney");
            WeeklyCookCount = GetInt("WeeklyCookCount");
            WeeklyCumulativeCustomerCount = GetInt("WeeklyCumulativeCustomerCount");
            WeeklyCleanCount = GetInt("WeeklyCleanCount");
            WeeklyExterminationGatecrasherCustomerCount = GetInt("WeeklyExterminationGatecrasherCustomerCount");

            UserId = GetString("UserId");
            FirstAccessTime = GetString("FirstAccessTime");
            LastAccessTime = GetString("LastAccessTime");
            LastAttendanceTime = GetString("LastAttendanceTime");

            LoadDictionaryData(data, "GiveRecipeList", GiveRecipeLevelDic, "Id", "Level");
            LoadDictionaryData(data, "RecipeCookCountList", RecipeCookCountDic, "Id", "Count");
            LoadDictionaryData(data, "GiveGachaItemCountList", GiveGachaItemCountDic, "Id", "Count");
            LoadDictionaryData(data, "GiveGachaItemLevelList", GiveGachaItemLevelDic, "Id", "Level");
            LoadDictionaryData(data, "TimeDataList", TimeDataDic, "Id", "Time");

            LoadCustomerDataList(data);
            LoadCustomerEncounterState(data);
            LoadStringSet(data, "GiveCustomerSkinList", GiveCustomerSkinSet);
            LoadTimeData(data);
            foreach (var item in TimeDataDic)
            {
                DebugLog.Log($"TimeDataDic: {item.Key} - {item.Value.Time}");
            }

            LoadStringSet(data, "GiveStaffSkinList", GiveStaffSkinSet);
            LoadStringSet(data, "DoneMainChallengeList", DoneMainChallengeSet);
            LoadStringSet(data, "ClearMainChallengeList", ClearMainChallengeSet);
            LoadStringSet(data, "DoneAllTimeChallengeList", DoneAllTimeChallengeSet);
            LoadStringSet(data, "ClearAllTimeChallengeList", ClearAllTimeChallengeSet);
            LoadStringSet(data, "DoneDailyChallengeList", DoneDailyChallengeSet);
            LoadStringSet(data, "ClearDailyChallengeList", ClearDailyChallengeSet);
            LoadStringSet(data, "DoneWeeklyChallengeList", DoneWeeklyChallengeSet);
            LoadStringSet(data, "ClearWeeklyChallengeList", ClearWeeklyChallengeSet);

            LoadStringSet(data, "NotificationMessageList", NotificationMessageSet);
            LoadStringSet(data, "ClearNotificationMessageList", ClearNotificationMessageSet);

            AddCustomerAdCount = GetInt("AddCustomerAdCount");
            FeverAdCount = GetInt("FeverAdCount");
            DoubleTipCounterAdCount = GetInt("DoubleTipCounterAdCount");
            AddCustomerDiaCount = GetInt("AddCustomerDiaCount");
            FeverDiaCount = GetInt("FeverDiaCount");

            DailyAdGoldRewardCount = GetInt("DailyAdGoldRewardCount");
            DailyAdDiaRewardCount = GetInt("DailyAdDiaRewardCount");

            IsValid = true;
        }
        catch (Exception e)
        {
            IsValid = false;
            DebugLog.LogError($"Failed to load user data: {e.Message}");
        }
    }

    // 문자열 세트를 로드하는 헬퍼 메서드
    private void LoadStringSet(JsonData data, string key, HashSet<string> targetSet)
    {
        targetSet.Clear();
        if (data.ContainsKey(key) && data[key].IsArray)
        {
            foreach (JsonData item in data[key])
            {
                try
                {
                    targetSet.Add(item.ToString());
                }
                catch (Exception) { /* 오류 항목 스킵 */ }
            }
        }
    }

    // 딕셔너리 데이터를 로드하는 헬퍼 메서드
    private void LoadDictionaryData<T>(JsonData data, string key, Dictionary<string, T> targetDict,
        string keyField, string valueField)
    {
        targetDict.Clear();
        if (data.ContainsKey(key) && data[key].IsArray)
        {
            foreach (JsonData item in data[key])
            {
                try
                {
                    if (item.ContainsKey(keyField) && item.ContainsKey(valueField))
                    {
                        string dictKey = item[keyField].ToString();
                        if (typeof(T) == typeof(int))
                        {
                            int value;
                            if (int.TryParse(item[valueField].ToString(), out value))
                                targetDict[dictKey] = (T)(object)value;
                        }
                        // 다른 타입이 필요하다면 여기에 추가
                    }
                }
                catch (Exception) { /* 오류 항목 스킵 */ }
            }
        }
    }

    // 고객 데이터 목록 로드 (특별한 구조를 가진 데이터)
    private void LoadCustomerDataList(JsonData data)
    {
        EnabledCustomerDataDic.Clear();
        if (data.ContainsKey("EnabledCustomerDataList") && data["EnabledCustomerDataList"].IsArray)
        {
            foreach (JsonData item in data["EnabledCustomerDataList"])
            {
                try
                {
                    if (item.ContainsKey("Id") && item.ContainsKey("VisitCount"))
                    {
                        string id = item["Id"].ToString();
                        string skinId = item.ContainsKey("SkinId") ? item["SkinId"].ToString() : string.Empty;
                        int visitCount;
                        if (int.TryParse(item["VisitCount"].ToString(), out visitCount))
                            EnabledCustomerDataDic.Add(id, new SaveCustomerData(id, skinId, visitCount));
                    }
                }
                catch (Exception) { /* 오류 항목 스킵 */ }
            }
        }
    }

    private void LoadCustomerEncounterState(JsonData data)
    {
        bool hasVersion = data.ContainsKey(CustomerEncounterCatalog.StateVersionField);
        bool hasList = data.ContainsKey(CustomerEncounterCatalog.StateListField);
        if (!hasVersion && !hasList)
        {
            EncounterLoadStatus = CustomerEncounterLoadStatus.LegacyMissing;
            return;
        }
        if (!hasVersion || !hasList)
        {
            EncounterLoadStatus = CustomerEncounterLoadStatus.ProtectedInvalid;
            return;
        }

        JsonData versionData = data[CustomerEncounterCatalog.StateVersionField];
        JsonData recordsData = data[CustomerEncounterCatalog.StateListField];
        if (versionData == null || (!versionData.IsInt && !versionData.IsLong)
            || !int.TryParse(versionData.ToString(), out int version)
            || version != CustomerEncounterCatalog.StateVersion || recordsData == null || !recordsData.IsArray)
        {
            EncounterLoadStatus = CustomerEncounterLoadStatus.ProtectedInvalid;
            return;
        }

        var records = new List<CustomerEncounterSaveData>();
        foreach (JsonData item in recordsData)
        {
            if (item == null || !item.IsObject || !item.ContainsKey("CustomerId") || !item["CustomerId"].IsString
                || !item.ContainsKey("EventKind") || (!item["EventKind"].IsInt && !item["EventKind"].IsLong)
                || !item.ContainsKey("VisitMilestone") || (!item["VisitMilestone"].IsInt && !item["VisitMilestone"].IsLong)
                || !item.ContainsKey("State") || (!item["State"].IsInt && !item["State"].IsLong))
            {
                EncounterLoadStatus = CustomerEncounterLoadStatus.ProtectedInvalid;
                CustomerEncounterRecords.Clear();
                return;
            }
            if (!int.TryParse(item["EventKind"].ToString(), out int eventKind)
                || !int.TryParse(item["VisitMilestone"].ToString(), out int milestone)
                || !int.TryParse(item["State"].ToString(), out int state))
            {
                EncounterLoadStatus = CustomerEncounterLoadStatus.ProtectedInvalid;
                CustomerEncounterRecords.Clear();
                return;
            }
            string customerId = item["CustomerId"].ToString();
            if (!CustomerEncounterCatalog.IsValidEventKey(customerId, eventKind, milestone)
                || (state != (int)CustomerEncounterEventState.Pending && state != (int)CustomerEncounterEventState.Seen))
            {
                EncounterLoadStatus = CustomerEncounterLoadStatus.ProtectedInvalid;
                CustomerEncounterRecords.Clear();
                return;
            }
            records.Add(new CustomerEncounterSaveData(customerId,
                (CustomerEncounterEventKind)eventKind, milestone, (CustomerEncounterEventState)state));
        }

        if (!CustomerEncounterProgressData.TryRestore(records, out _, out _))
        {
            EncounterLoadStatus = CustomerEncounterLoadStatus.ProtectedInvalid;
            CustomerEncounterRecords.Clear();
            return;
        }
        CustomerEncounterRecords = records;
        EncounterLoadStatus = CustomerEncounterLoadStatus.Valid;
    }

    // 타이머 데이터 목록 로드 (특별한 구조를 가진 데이터)
    private void LoadTimeData(JsonData data)
    {
        TimeDataDic.Clear();
        if (data.ContainsKey("TimeDataList") && data["TimeDataList"].IsArray)
        {
            foreach (JsonData item in data["TimeDataList"])
            {
                try
                {
                    if (item.ContainsKey("Id") && item.ContainsKey("Time"))
                    {
                        string id = item["Id"].ToString();
                        int time;
                        if (int.TryParse(item["Time"].ToString(), out time))
                        {
                            TimeDataDic.Add(id, new SaveTimeData(id, time));
                            DebugLog.Log($"타이머 데이터 로드: {id} - {time}초");
                        }
                    }
                }
                catch (Exception ex)
                {
                    DebugLog.LogError($"타이머 데이터 로드 오류: {ex.Message}");
                }
            }
        }
        else
        {
            DebugLog.Log("TimeDataList 없음 또는 배열 형식이 아님");
        }
    }


}

public enum CustomerEncounterLoadStatus
{
    LegacyMissing,
    Valid,
    ProtectedInvalid
}

public class SaveLevelData
{
    public string Id;
    public int Level;

    public SaveLevelData(string id, int level)
    {
        Id = id;
        Level = level;
    }
}

public class SaveCountData
{
    public string Id;
    public int Count;

    public SaveCountData(string id, int count)
    {
        Id = id;
        Count = count;
    }
}

[Serializable]
public class CoinAreaData
{
    private int _coinCount;
    public int CoinCount => _coinCount;

    private long _money;
    public long Money => _money;

    public CoinAreaData()
    {
    }

    public void SetCoinCount(int count)
    {
        _coinCount = count;
    }

    public void SetMoney(long money)
    {
        _money = money;
    }

    public void AddMoney(long money)
    {
        _money += money;
    }
}

[Serializable]
public class GarbageAreaData
{
    private int _count;
    public int Count => _count;

    public GarbageAreaData()
    {
    }

    public void SetCount(int count)
    {
        _count = count;
    }
}
