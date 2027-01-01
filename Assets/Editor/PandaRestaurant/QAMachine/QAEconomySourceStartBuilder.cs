#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomySourceStartContract
    {
        public string BranchId = "CONFIRMED_NEW_STAGE1_EARLY_TUTORIAL_SKIP";
        public decimal InitialGold, TutorialGold, InitialScore, Satisfaction, FeverGauge;
        public string UnlockedFloor, StaffId, RecipeId;
        public int StaffLevel, RecipeLevel;
        public bool SourceComplete;
        public List<QAEconomySourceFact> Facts = new List<QAEconomySourceFact>();
        public List<QAEconomySource> Sources = new List<QAEconomySource>();
        public List<QAEconomyModelProblem> Issues = new List<QAEconomyModelProblem>();
    }
    [Serializable] public sealed class QAEconomySourceStaffState
    {
        public string Id, Floor, Role;
        public int Level;
    }
    [Serializable] public sealed class QAEconomySourceRecipeState
    {
        public string Id;
        public int Level;
    }
    [Serializable] public sealed class QAEconomySourceStartEvent
    {
        public int Order;
        public string Id, Kind, Condition, Description;
        public decimal GoldBefore, GoldDelta, GoldAfter;
        public List<string> AddedOwnedIds = new List<string>();
        public List<QAEconomyProvenance> Evidence = new List<QAEconomyProvenance>();
    }
    [Serializable] public sealed class QAEconomySourceStartState
    {
        public string BranchId;
        public bool CanUse, TutorialComplete, StartRewardGranted;
        public decimal Gold, Score, Satisfaction, FeverGauge;
        public string UnlockedFloor;
        public List<string> OwnedFurnitureIds = new List<string>(), OwnedKitchenIds = new List<string>(),
            EquippedFurnitureIds = new List<string>(), EquippedKitchenIds = new List<string>();
        public List<QAEconomySourceStaffState> Staff = new List<QAEconomySourceStaffState>();
        public List<QAEconomySourceRecipeState> Recipes = new List<QAEconomySourceRecipeState>();
        public List<QAEconomySourceStartEvent> Timeline = new List<QAEconomySourceStartEvent>();
        public List<QAEconomySourceFact> Facts = new List<QAEconomySourceFact>();
        public List<QAEconomySource> Sources = new List<QAEconomySource>();
        public List<QAEconomyModelProblem> Issues = new List<QAEconomyModelProblem>();
    }

    // A deliberately narrow static adapter. It does not construct UserInfo/StageInfo or call game APIs.
    public static class QAEconomySourceStartBuilder
    {
        const string Initial = "Assets/Scripts/Save/LoadUserData.cs";
        const string Stage = "Assets/Scripts/UserData/StageInfo.cs";
        const string Backend = "Assets/Scripts/Server/BackendFirstTutorial.cs";
        const string Execution = "Assets/Scripts/Server/FirstTutorialExecution.cs";
        const string Commit = "Assets/Scripts/UserData/UserFirstTutorialState.cs";
        const string Tutorial = "Assets/Scripts/Tutorial/FirstTutorial.cs";
        const string Description = "Assets/Scripts/Tutorial/UITutorialDescriptionNPC.cs";
        const string Skip = "Assets/Scripts/Tutorial/UITutorialSkip.cs";
        const string User = "Assets/Scripts/UserData/UserInfo.cs";

        public static QAEconomySourceStartContract ReadContract(string projectRoot)
        {
            var c = new QAEconomySourceStartContract();
            var r = new QAEconomySourceReader(projectRoot);
            try
            {
                var initialMoney = Match(r.Text(Initial), @"foreach\s*\(string field in new\[\]\s*\{\s*""Money"",\s*""TotalAddMoney"",\s*""DailyAddMoney"",\s*""WeeklyAddMoney""\s*\}\s*\)\s*#if PANDA_QA_PLAYER && !UNITY_EDITOR\s*UserInfo\.PlayerApAdd\(param,\s*field,\s*(?<v>\d+)L\);\s*#else\s*param\.Add\(field,\s*\k<v>L\)", "new-save Gold with equal QA/ordinary writes");
                c.InitialGold = Number(initialMoney.Groups["v"].Value);
                Need(r, Initial, "FirstTutorialStartRewardGrantedFieldName, false", "CreateInitialGameData");
                Need(r, Initial, "\"IsFirstTutorialClear\", \"IsMiniGameTutorialClear\"", "CreateInitialGameData");
                Need(r, Initial, "\"UnlockStage\", \"Dia\", \"Score\"", "CreateInitialGameData");
                var initialScore = Match(r.Text(Initial), @"foreach\s*\(string field in new\[\]\s*\{\s*""UnlockStage"",\s*""Dia"",\s*""Score""[\s\S]*?\}\s*\)\s*#if PANDA_QA_PLAYER && !UNITY_EDITOR\s*UserInfo\.PlayerApAdd\(param,\s*field,\s*(?<v>\d+)\);\s*#else\s*param\.Add\(field,\s*\k<v>\)", "new-save score with equal QA/ordinary writes");
                c.InitialScore = Number(initialScore.Groups["v"].Value);
                Need(r, Initial, "\"GiveRecipeList\", \"RecipeCookCountList\", \"GiveGachaItemCountList\", \"GiveGachaItemLevelList\"", "CreateInitialGameData");
                Need(r, Initial, "param.Add(field, new object[0]);", "CreateInitialGameData");
                Need(r, Backend, "HasConfirmedInitialCreation(collection.Query)", "TryInitializeNewTutorialStage");
                Need(r, Backend, "rows.Count != 0", "TryInitializeNewTutorialStage");
                Need(r, Backend, "new StageInfo().SaveData().GetParam()", "TryInitializeNewTutorialStage");
                c.Facts.Add(Fact("new-save-gold", "SourceFact", "Gold", c.InitialGold,
                    "신규 GameData 생성의 Money 값. 기존 계정/복구 계정의 잔액이 아니다.",
                    "신규 생성 및 빈 Stage1 저장 확인 성공 분기", r.Evidence(Initial, initialMoney.Value, "CreateInitialGameData"),
                    r.Evidence(Backend, "new StageInfo().SaveData().GetParam()", "TryInitializeNewTutorialStage")));

                c.UnlockedFloor = Match(r.Text(Stage), @"_unlockFloor\s*=\s*ERestaurantFloorType\.(?<v>\w+)\s*;", "initial unlock floor").Groups["v"].Value;
                Need(r, Stage, "private int _score;", "StageInfo fields");
                Need(r, Stage, "private float _satisfaction;", "StageInfo fields");
                Need(r, Stage, "private float _feverGauge;", "StageInfo fields");
                Need(r, Stage, "private List<string> _giveFurnitureList = new List<string>();", "StageInfo fields");
                Need(r, Stage, "private List<string> _giveKitchenUtensilList = new List<string>();", "StageInfo fields");
                Need(r, Stage, "private FurnitureData[,] _equipFurnitureDatas = new FurnitureData[", "StageInfo fields");
                Need(r, Stage, "private KitchenUtensilData[,] _equipKitchenUtensilDatas = new KitchenUtensilData[", "StageInfo fields");
                c.Satisfaction = 0; c.FeverGauge = 0; // C# zero-initialized primitive fields in the new StageInfo path.
                Need(r, User, "Score => GameManager.Instance.AddScore + _score", "Score");
                const string game = "Assets/Scripts/Manager/GameManager.cs";
                Need(r, game, "AddScore => _addFurnitureScore + _addKitchenUtensilScore + _addGiveGachaItemScore", "AddScore");
                Need(r, game, "_addFurnitureScore = 0;", "OnGiveFurnitureEffectCheck");
                Need(r, game, "_addKitchenUtensilScore = 0;", "OnGiveKitchenUtensilEffectCheck");
                Need(r, game, "_addGiveGachaItemScore = 0;", "OnGiveGachaItemEffectCheck");
                c.Facts.Add(Fact("new-stage-ownership", "Derived", "ItemId", null,
                    "가구/주방도구 소유 목록은 빈 목록, 장착 배열은 null 원소. 기본 Table1/Burner1 물리 슬롯은 구매 상품 소유가 아니다.",
                    "신규 StageInfo 생성 분기", r.Evidence(Stage, "private List<string> _giveFurnitureList", "StageInfo fields"),
                    r.Evidence(Stage, "private List<string> _giveKitchenUtensilList", "StageInfo fields")));
                c.Facts.Add(Fact("new-stage-score-and-progress", "Derived", "Score", c.InitialScore,
                    "GameData Score=" + c.InitialScore + ". Stage score/satisfaction/feverGauge 무초기화 값형 필드는 0. 원천 UnlockFloor=" + c.UnlockedFloor + "를 보존한다.",
                    "가구/주방도구/가챠 보유 추가 점수 없음; 진행·고객·피버 액션 전",
                    r.Evidence(Stage, "private int _score;", "StageInfo fields"),
                    r.Evidence(Stage, "private float _satisfaction;", "StageInfo fields"),
                    r.Evidence(Stage, "private float _feverGauge;", "StageInfo fields"),
                    r.Evidence(Stage, "_unlockFloor =", "StageInfo fields"),
                    r.Evidence(Initial, initialScore.Value, "CreateInitialGameData"),
                    r.Evidence(game, "AddScore =>", "AddScore")));
                Need(r, Stage, "private Dictionary<string, SaveStaffData> _giveStaffDic = new Dictionary<string, SaveStaffData>();", "StageInfo fields");
                Need(r, Stage, "data.GiveStaffList = _giveStaffDic.Values.Select(CopyStaffRecord).ToList();", "SaveData");
                Need(r, "Assets/Scripts/Save/StaffAccountLoadPlanner.cs", "foreach (StaffAccountMigrationCandidate candidate in plan.Candidates)", "Plan");
                c.Facts.Add(Fact("new-staff-account-condition", "AnalysisCondition", "StaffId", null,
                    "정상 신규 계정의 필요한 Stage 원본이 비어 있고 공용 직원 조회/이전 저장이 성공 확인된 분기를 선택한다. 기존·복구·누락 계정의 staff를 비어 있음으로 치환하지 않는다.",
                    "조회/저장 자체를 실행하지 않는 선택 분기; 실제 계정 응답 미검수",
                    r.Evidence(Stage, "data.GiveStaffList = _giveStaffDic.Values.Select(CopyStaffRecord).ToList();", "SaveData"),
                    r.Evidence("Assets/Scripts/Save/StaffAccountLoadPlanner.cs", "foreach (StaffAccountMigrationCandidate candidate in plan.Candidates)", "Plan")));

                var grant = Match(r.Text(Execution), @"Gold\s*=\s*!completion\s*&&\s*Before\.RewardGranted\s*==\s*false\s*\?\s*(?<v>\d+)L\s*:\s*0L;", "confirmed tutorial reward");
                c.TutorialGold = Number(grant.Groups["v"].Value);
                var staff = Match(r.Text(Execution), @"new StaffAccountStaffRecord\(""(?<id>[^""]+)"",\s*(?<level>\d+)\)", "tutorial staff");
                c.StaffId = staff.Groups["id"].Value; c.StaffLevel = checked((int)Number(staff.Groups["level"].Value));
                Need(r, Execution, "placements[\"Floor1\"][\"Marketer\"] = \"" + c.StaffId + "\";", "FirstTutorialExecution");
                Need(r, Execution, "SuccessConfirmed", "ValidateCoreCommit/AfterGameDataConfirmed");
                Need(r, Commit, "if (operation.Gold != 0) AddMoney(operation.Gold);", "CommitFirstTutorialMemory");
                Need(r, Commit, "if (operation.IsCompletion) IsFirstTutorialClear = true;", "CommitFirstTutorialMemory");
                Need(r, Stage, "_equipStaffTypeDic[ERestaurantFloorType.Floor1][EquipStaffType.Marketer] = staff;", "TryCommitTutorialPlacement");
                string staffAsset = "Assets/Resources/StaffData/" + c.StaffId + ".asset";
                Need(r, staffAsset, "_id: " + c.StaffId, "serialized staff ID");
                Need(r, staffAsset, "_marketerLevelData:", "serialized MarketerData");
                c.Facts.Add(Fact("tutorial-confirmed-gold", "SourceFact", "Gold", c.TutorialGold,
                    "미지급 marker 및 preparation에만 지급. 완료 요청 자체는 0 Gold이며 재시도 중복 지급을 가정하지 않는다.",
                    "신규 저장의 reward marker=false; 보상/직원/배치 저장 성공 확인",
                    r.Evidence(Execution, grant.Value, "FirstTutorialExecution"), r.Evidence(Commit, "if (operation.Gold != 0)", "CommitFirstTutorialMemory")));
                c.Facts.Add(Fact("tutorial-staff-placement", "SourceFact", "Level", c.StaffLevel,
                    c.StaffId + " level " + c.StaffLevel + ", Floor1 Marketer. Chef/Waiter를 임의로 추가하지 않는다.",
                    "신규 staff 미보유 및 빈 배치; 저장 성공 확인",
                    r.Evidence(Execution, staff.Value, "FirstTutorialExecution"),
                    r.Evidence(Stage, "_equipStaffTypeDic[ERestaurantFloorType.Floor1][EquipStaffType.Marketer] = staff;", "TryCommitTutorialPlacement"),
                    r.Evidence(staffAsset, "_marketerLevelData:", "MarketerData")));

                string skipBody = Between(r.Text(Tutorial), "private void OnSkipButtonClicked()", "private IEnumerator CompleteTutorialRoutine");
                var recipe = Match(skipBody, @"UserInfo\.GiveRecipe\(""(?<v>[^""]+)""\)", "skip recipe");
                c.RecipeId = recipe.Groups["v"].Value;
                string recipeWrapper = Between(r.Text(User), "public static void GiveRecipe(string id)", "\n    }");
                if (!recipeWrapper.Contains("FirstTutorialRecipeGrant.Apply(id, _giveRecipeLevelDic,"))
                    throw new InvalidDataException("Normal GiveRecipe no longer delegates to the shared body.");
                string sharedRecipe = r.Text(User).Substring(r.Text(User).IndexOf("public static class FirstTutorialRecipeGrant", StringComparison.Ordinal));
                var recipeLevel = Match(sharedRecipe, @"recipes\.Add\(id,\s*(?<v>\d+)\);", "FirstTutorialRecipeGrant.Apply level");
                c.RecipeLevel = checked((int)Number(recipeLevel.Groups["v"].Value));
                Need(r, Tutorial, "StartCoroutine(CompleteTutorialRoutine(true));", "OnSkipButtonClicked");
                Need(r, Tutorial, "_uiDescriptionNPC.OnSkipOkButtonClicked(OnSkipButtonClicked);", "StartTutorialRoutine");
                Need(r, Tutorial, "if (_completion != null && _completion.IsCompleted)", "CompleteTutorialRoutine");
                Need(r, Description, "_skipButton.onClick.AddListener(OnSkipButtonClicked);", "Init");
                Need(r, Description, "_skipButton.gameObject.SetActive(true);", "Show");
                Need(r, Description, "_tutorialSkip.ShowSkipUI(_onSkipOkButtonClicked);", "OnSkipButtonClicked");
                Need(r, Skip, "_okButton.onClick.AddListener(OnOkButtonClicked);", "Init");
                Need(r, Skip, "confirmed?.Invoke();", "OnOkButtonClicked");
                if (Regex.IsMatch(skipBody, @"\b(AddMoney|TrySpendDia|BuyFurniture|GiveFurniture|GiveKitchenUtensil)\s*\("))
                    throw new InvalidDataException("Early Skip now contains an unmodeled economic action.");
                string presentation = Between(r.Text(Tutorial), "private IEnumerator StartTutorialRoutine()", "UserInfo.GiveRecipe(");
                if (!presentation.Contains("_uiDescriptionNPC.OnSkipOkButtonClicked(OnSkipButtonClicked);"))
                    throw new InvalidDataException("Skip binding before first recipe/customer step is not confirmed.");
                ValidateSceneBindings(r);
                c.Facts.Add(Fact("tutorial-ui-static-wiring", "SourceFact", "SerializedReference", null,
                    "Stage1 FirstTutorial → DescriptionNPC → Skip dialog → OK button 참조와 script GUID를 정적으로 확인했다. 실제 UI 실행 성공 증거는 아니다.",
                    "현재 Stage1 직렬화 참조 유지",
                    r.Evidence("Assets/Scenes/Stage1.unity", "_uiDescriptionNPC: {fileID: 888678792}", "FirstTutorial serialized component"),
                    r.Evidence("Assets/Scenes/Stage1.unity", "_tutorialSkip: {fileID: 995548682}", "UITutorialDescriptionNPC serialized component"),
                    r.Evidence("Assets/Scenes/Stage1.unity", "_okButton: {fileID: 2102056811}", "UITutorialSkip serialized component")));
                c.Facts.Add(Fact("early-skip-policy", "AnalysisCondition", "Branch", null,
                    "첫 설명 UI에서 Skip→확인을 선택하고 완료 저장이 확인된 직후, 첫 고객 호출/요리/수금/추가 구매 전에 관찰한다. 모든 튜토리얼 완료 상태의 보편값이 아니다.",
                    c.BranchId, r.Evidence(Tutorial, "_uiDescriptionNPC.OnSkipOkButtonClicked(OnSkipButtonClicked);", "StartTutorialRoutine"),
                    r.Evidence(Description, "_skipButton.gameObject.SetActive(true);", "Show"),
                    r.Evidence(Skip, "confirmed?.Invoke();", "OnOkButtonClicked")));
                c.Facts.Add(Fact("skip-recipe", "SourceFact", "Level", c.RecipeLevel,
                    "Skip 완료 경로의 " + c.RecipeId + " 신규 획득. 정식 FoodData 등록은 정산 계약에서 별도로 검증한다.",
                    "해당 FoodData 존재 및 이미 보유하지 않은 신규 상태; 예약 경제 작업 없음",
                    r.Evidence(Tutorial, recipe.Value, "BeginSkip"), r.Evidence(User, recipeLevel.Value, "FirstTutorialRecipeGrant.Apply")));
                c.Facts.Add(Fact("tutorial-branch-omissions", "Excluded", "Scope", null,
                    "일반 튜토리얼 고객 판매·팁 수금 분기, 임의 경과 시간, 광고/유료/오프라인 보상/퀘스트 수령은 이 명시 분기에 넣지 않는다. 실제 서버 응답·UI 실행은 확인하지 않았다.",
                    "분기 선택 전제이며 출시 승인이나 사용자 행동 예측이 아님", r.Evidence(Tutorial, "private void OnSkipButtonClicked()", "OnSkipButtonClicked")));
                Need(r, "Assets/Scripts/Tutorial/FurnitureTutorial.cs", "_uiFurniture.OnBuyEvent += OnFurnitureBought;", "RefreshFurnitureBuyEventBinding");
                Need(r, "Assets/Scripts/Tutorial/RecipeTutorial.cs", "_uiRecipeTab.OnBuyEvent += OnRecipeBought;", "RefreshRecipeBuyEventBinding");
                c.Facts.Add(Fact("later-tutorial-boundary", "AnalysisCondition", "ActionBoundary", null,
                    "이후 가구/레시피 구매 이벤트 튜토리얼 및 퀘스트 무료 뽑기·보상 수령 액션 전을 선택한다. MainReward01 매니저 등 후속 직원은 자동으로 보유/배치한 것으로 넣지 않는다.",
                    "첫 튜토리얼 명시 Skip 완료와 이후 자율 액션 사이 경계",
                    r.Evidence("Assets/Scripts/Tutorial/FurnitureTutorial.cs", "_uiFurniture.OnBuyEvent += OnFurnitureBought;", "RefreshFurnitureBuyEventBinding"),
                    r.Evidence("Assets/Scripts/Tutorial/RecipeTutorial.cs", "_uiRecipeTab.OnBuyEvent += OnRecipeBought;", "RefreshRecipeBuyEventBinding"),
                    r.Evidence("Assets/Scripts/Tutorial/QuestProgressGuidance.cs", "Current-quest shop hints only.", "QuestProgressGuidance scope")));
                c.SourceComplete = true;
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is FormatException || e is OverflowException || e is ArgumentException || e is InvalidOperationException)
            { c.Issues.Add(Problem("START_SOURCE_UNCONFIRMED", e.Message)); }
            c.Sources = r.Sources.ToList();
            return c;
        }

        public static QAEconomySourceStartState Build(QAEconomySourceStartContract c)
        {
            var s = new QAEconomySourceStartState();
            if (c == null) { s.Issues.Add(Problem("START_CONTRACT_MISSING", "시작 계약 없음")); return s; }
            s.BranchId = c.BranchId; s.Sources = new List<QAEconomySource>(c.Sources); s.Facts = new List<QAEconomySourceFact>(c.Facts);
            s.Issues.AddRange(c.Issues);
            if (!c.SourceComplete || c.Issues.Count != 0 || c.InitialGold < 0 || c.TutorialGold < 0 || c.StaffLevel < 1 || c.RecipeLevel < 1
                || string.IsNullOrWhiteSpace(c.StaffId) || string.IsNullOrWhiteSpace(c.RecipeId) || string.IsNullOrWhiteSpace(c.UnlockedFloor))
            { if (s.Issues.Count == 0) s.Issues.Add(Problem("START_CONTRACT_INCOMPLETE", "시작 원천 계약 미완료")); return s; }
            try
            {
                s.Gold = checked(c.InitialGold + c.TutorialGold);
                if (s.Gold > long.MaxValue || decimal.Truncate(s.Gold) != s.Gold) throw new OverflowException("Gold Int64 범위/정수 계약 위반");
                s.Score = c.InitialScore; s.Satisfaction = c.Satisfaction; s.FeverGauge = c.FeverGauge; s.UnlockedFloor = c.UnlockedFloor;
                s.Staff.Add(new QAEconomySourceStaffState { Id = c.StaffId, Level = c.StaffLevel, Floor = "Floor1", Role = "Marketer" });
                s.Recipes.Add(new QAEconomySourceRecipeState { Id = c.RecipeId, Level = c.RecipeLevel });
                s.StartRewardGranted = true; s.TutorialComplete = true;
                s.Timeline.Add(Event(c, 1, "new-save", "Initial", 0, c.InitialGold, "신규 GameData/빈 Stage1 생성", "new-save-gold"));
                s.Timeline.Add(Event(c, 2, "confirmed-start-reward", "ConfirmedGrant", c.InitialGold, c.TutorialGold, "시작 보상 저장 확인", "tutorial-confirmed-gold"));
                var staff = Event(c, 3, "confirmed-staff-placement", "ConfirmedOwnershipAndPlacement", s.Gold, 0, "직원 획득 및 Floor1 Marketer 배치 확인", "tutorial-staff-placement");
                staff.AddedOwnedIds.Add(c.StaffId); s.Timeline.Add(staff);
                var recipe = Event(c, 4, "early-skip-recipe", "Unlock", s.Gold, 0, "첫 설명 UI Skip 확인으로 메뉴 획득", "skip-recipe");
                recipe.AddedOwnedIds.Add(c.RecipeId); s.Timeline.Add(recipe);
                s.Timeline.Add(Event(c, 5, "confirmed-tutorial-completion", "Boundary", s.Gold, 0, "완료 저장 확인 후 첫 자율 영업 직전; 추가 수입·소비 없음", "early-skip-policy"));
                s.Facts.Add(Fact("first-autonomous-gold", "Derived", "Gold", s.Gold,
                    "신규 잔액 + 확인된 시작 지급. 이 EarlySkip 분기의 필수 소비/영업 정산은 0.", c.BranchId,
                    c.Facts.Single(x => x.Id == "new-save-gold").Evidence.Concat(c.Facts.Single(x => x.Id == "tutorial-confirmed-gold").Evidence).ToArray()));
                s.CanUse = true;
            }
            catch (Exception e) when (e is OverflowException || e is InvalidOperationException)
            { s.Issues.Add(Problem("START_BUILD_BLOCKED", e.Message)); }
            return s;
        }

        static void ValidateSceneBindings(QAEconomySourceReader r)
        {
            const string scene = "Assets/Scenes/Stage1.unity";
            string text = r.Text(scene);
            RequireBlock(text, "1598902970", "guid: 1a95861d6c88a3d4da67f2cd4612823e", "_uiDescriptionNPC: {fileID: 888678792}");
            RequireBlock(text, "888678792", "guid: 99e25bd4162642d4d83fdbea6aa9e3a6", "_tutorialSkip: {fileID: 995548682}", "_skipButton: {fileID: 1255359104}");
            RequireBlock(text, "995548682", "guid: c27d3e16e06a7bb4ca83af7ba86f2242", "_okButton: {fileID: 2102056811}");
            RequireBlock(text, "1255359104", "MonoBehaviour:");
            RequireBlock(text, "2102056811", "MonoBehaviour:");
            Need(r, "Assets/Scripts/Tutorial/FirstTutorial.cs.meta", "guid: 1a95861d6c88a3d4da67f2cd4612823e", "script GUID");
            Need(r, "Assets/Scripts/Tutorial/UITutorialDescriptionNPC.cs.meta", "guid: 99e25bd4162642d4d83fdbea6aa9e3a6", "script GUID");
            Need(r, "Assets/Scripts/Tutorial/UITutorialSkip.cs.meta", "guid: c27d3e16e06a7bb4ca83af7ba86f2242", "script GUID");
        }
        static void RequireBlock(string text, string id, params string[] needles)
        {
            string marker = "--- !u!114 &" + id;
            int start = text.IndexOf(marker + "\n", StringComparison.Ordinal);
            if (start < 0) start = text.IndexOf(marker + "\r\n", StringComparison.Ordinal);
            if (start < 0) throw new InvalidDataException("Scene component missing: " + id);
            int end = text.IndexOf("\n--- !u!", start, StringComparison.Ordinal);
            string block = text.Substring(start, (end < 0 ? text.Length : end) - start);
            foreach (string n in needles) if (!block.Contains(n)) throw new InvalidDataException("Scene connection missing: " + id + " / " + n);
        }
        static QAEconomySourceStartEvent Event(QAEconomySourceStartContract c, int order, string id, string kind, decimal before, decimal delta, string description, string fact)
        { return new QAEconomySourceStartEvent { Order = order, Id = id, Kind = kind, GoldBefore = before, GoldDelta = delta, GoldAfter = checked(before + delta), Description = description, Condition = c.BranchId, Evidence = new List<QAEconomyProvenance>(c.Facts.Single(x => x.Id == fact).Evidence) }; }
        static string Between(string text, string first, string last)
        {
            int a = text.IndexOf(first, StringComparison.Ordinal), b = a < 0 ? -1 : text.IndexOf(last, a + first.Length, StringComparison.Ordinal);
            if (a < 0 || b < 0) throw new InvalidDataException("Selected source boundary missing: " + first);
            return text.Substring(a, b - a);
        }
        static Match Match(string text, string pattern, string name)
        { var m = Regex.Match(text, pattern, RegexOptions.CultureInvariant); if (!m.Success) throw new InvalidDataException("Selected source extraction failed: " + name); return m; }
        static decimal Number(string value) => decimal.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
        static void Need(QAEconomySourceReader r, string path, string text, string member) => r.RequireContains(path, text, member);
        static QAEconomyModelProblem Problem(string code, string message) => new QAEconomyModelProblem { Code = code, Field = "SourceStart", Message = message };
        static QAEconomySourceFact Fact(string id, string classification, string unit, decimal? number, string text, string condition, params QAEconomyProvenance[] evidence)
        { return new QAEconomySourceFact { Id = id, Classification = classification, Status = classification == "AnalysisCondition" ? "Selected" : classification == "Excluded" ? "Excluded" : "ConfirmedFromSource", Unit = unit, Number = number, Text = text, Condition = condition, Evidence = evidence.ToList() }; }
    }
}
#endif
