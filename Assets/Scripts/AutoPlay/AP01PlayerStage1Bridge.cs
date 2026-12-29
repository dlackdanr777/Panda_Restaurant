#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Muks.MobileUI;
using Muks.DataBind;
using System.Reflection;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine.AutoPlay
{
    // Runtime port of the existing Stage1 bridge. It remains unusable until the
    // exact synthetic owner, memory binding and Player protection are proven.
    // This class does not initialise Unity, open a scene or create an account.
    internal sealed class AP01PlayerStage1Bridge : IAPOwnedGameBridge, IAPOwnedTransientInput, IAPOwnedAsyncCleanup
    {
        private readonly AP01QaPlayerContract contract;
        private readonly AP01QaPlayerContract.OwnerToken owner;
        private readonly AP01QaPlayerContract.SyntheticProfile profile;
        private readonly string runId;
        private readonly Action closeExactOwnedSession;
        private readonly FurnitureData goal;
        private readonly FurnitureData scorePrerequisite;
        private readonly FurnitureData secondPrerequisite;
        private readonly FurnitureData wallpaperPrerequisite;
        private readonly Dictionary<string, FurnitureData> preparationRoute = new Dictionary<string, FurnitureData>(StringComparer.Ordinal);
        private string lastPreparationEvidence;
        private FurnitureData shopTarget;
        private AP01PlayerTestPayments payments;
        internal void EnablePayments(AP01PlayerTestPayments service) { RequireOwner(); if (payments != null || service == null) throw new InvalidOperationException("Commerce already bound or missing."); payments = service; }
        private readonly double startedPlay, startedProcessing;
        private readonly Dictionary<string, TableData> tables = new Dictionary<string, TableData>();
        private readonly Dictionary<string, DropCoinArea> coins = new Dictionary<string, DropCoinArea>();
        private readonly Dictionary<string, double> diagnosticTransitionFirst = new Dictionary<string, double>();
        private static readonly FieldInfo FloorFurnitureReference = typeof(FurnitureGroup).GetField("_furniture", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo DiagnosticViewDictionary = typeof(MobileUINavigation).GetField("_viewDic", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo NoticeBindId = typeof(ButtonGetter).GetField("_bindId", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo NoticeBoundAction = typeof(ButtonGetter).GetField("_action", BindingFlags.Instance | BindingFlags.NonPublic);
        private UIAttendance noticeCloseView;
        private double noticeCloseDeadline;
        private PopupManager.QaCustomerIntroduction offeredIntroduction, pendingIntroduction;
        private double introductionCloseDeadline;
        private string lastPopupEvidence;
        private string lastDispatchEvidence = "none";
        private double lastDispatchProcessing;
        internal Action<JObject> RuleObserved;
#if PANDA_QA_REPLAY_DIAGNOSTICS
        internal AP01QaChipDiagnostic ChipDiagnostic;
#endif
        internal bool RuleObservationFailed { get; private set; }
        internal double CurrentPlaySeconds => Time.timeAsDouble - startedPlay;
        internal double CurrentProcessingSeconds => Time.realtimeSinceStartupAsDouble - startedProcessing;
        internal double GrowthStartedRealtime => startedProcessing;
        internal double GrowthStartedGameClock => startedPlay;
        private double nextRuleState;
        private int ruleStateSequence;
        private string introductionOpportunityId;
        private static readonly FieldInfo RecipeButtonReference = typeof(UIButtonAndText).GetField("_button", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo CustomerCallFillReference = typeof(UIAddCutomerController).GetField("_addCustomerButton", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo CustomerCallButtonReference = typeof(FillAmountButton).GetField("_button", BindingFlags.Instance | BindingFlags.NonPublic);
#if PANDA_QA_EXPERIMENTAL_ACTIONS
        private static readonly FieldInfo StaffGroupSlots = typeof(StaffGroup).GetField("_staffDic", BindingFlags.Instance | BindingFlags.NonPublic);
#endif
        private CustomerController customers;
        private TableManager tableManager;
        private UIAddCutomerController customerButton;
        private UIMainCanvas mainCanvas;
        private UIFurniture shop;
        private MobileUINavigation navigation;
        private KitchenSystem kitchenSystem;
        private SinkKitchenUtensil heldSink;
        private int washStartCount, washTimeoutCount = -1;
        private double washStarted;
        private bool washHeld;
        private bool openedShop;
        private bool ownedClosePrepared;
        private APOwnedFurnitureLease furnitureLease;
        private Action furnitureNavigationObserved;
        private Coroutine furnitureShortcut;
        private UIRestaurantAdmin furnitureAdmin;
        private bool uiFocus;
        private int uiFocusPhase;
        private double uiFocusNext, uiFocusDeadline;
        internal Action<string, string> UiFocusObserved;
        internal void EnableUiFocus(double seconds) { RequireOwner(); uiFocus = true; uiFocusDeadline = Time.realtimeSinceStartupAsDouble + Math.Min(25, seconds); }
        private double nextCall;
        // Closed candidate API: no policy or user start path calls this yet.
        private CameraController candidateCamera;
        private AP01CameraCandidateState candidateCameraState;
        private Action candidateCameraStart;
        private Action<ERestaurantFloorType, RestaurantType> candidateCameraEnd;
        private RestaurantType candidateCameraTarget;
        private double candidateCameraDeadline;
        // Closed candidate; the production policy and all user launch paths leave it unused.
        private AP01RecipeCandidateState candidateRecipe;
        private FoodData candidateRecipeData;
        private UIRestaurantAdmin candidateRecipeAdmin;
        private Coroutine candidateRecipeShortcut;
#if PANDA_QA_EXPERIMENTAL_ACTIONS
        // Only an explicitly owned, diagnostic-only policy may enable this path.
        private bool experimentalActions;
        private bool experimentalFurniture;
        private bool experimentalPersonaRecipe;
        private int experimentalPhase; // 0 kitchen, 1 kitchen moving, 2 hall, 3 hall moving, 4 recipe eligible, 5 opening, 6 selected, 7 close, 8 closing, 9 done
        private bool experimentalCameraUnresolved;
        private bool experimentalRecipeReadyRecorded;
        internal Action<string, string> ExperimentalObservation;
        private double experimentalDeadline;
        internal void EnableExperimentalActions(string expectedRunId)
        {
            RequireOwner();
            if (!string.Equals(runId, expectedRunId, StringComparison.Ordinal)) throw new InvalidOperationException("Experimental run identity mismatch.");
            experimentalActions = true;
        }
        internal void EnableExperimentalFurniture(string expectedRunId)
        {
            RequireOwner();
            if (!string.Equals(runId, expectedRunId, StringComparison.Ordinal)) throw new InvalidOperationException("Experimental run identity mismatch.");
            experimentalFurniture = true;
            // Reuse the existing bounded FOOD02 transaction for a persona run;
            // its opening competes with other admitted actions instead of
            // automatically running the UI diagnostic sequence.
            experimentalPersonaRecipe = true;
            experimentalPhase = 4;
        }
#endif

        internal AP01PlayerStage1Bridge(AP01QaPlayerContract contract,
            AP01QaPlayerContract.OwnerToken owner, AP01QaPlayerContract.SyntheticProfile profile,
            string runId, Action close, string goalId)
        {
            this.contract = contract ?? throw new ArgumentNullException(nameof(contract));
            this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
            this.profile = profile ?? throw new ArgumentNullException(nameof(profile));
            this.runId = runId;
            closeExactOwnedSession = close ?? throw new ArgumentNullException(nameof(close));
            if (string.IsNullOrEmpty(goalId) || !string.Equals(goalId, contract.Config.GoalId, StringComparison.Ordinal))
                throw new ArgumentException("Goal must match the immutable run configuration.", nameof(goalId));
            if (goalId != "TABLE01_01" && goalId != "TABLE01_02" && goalId != "TABLE01_03" && goalId != "TABLE01_05")
                throw new ArgumentException("Unsupported Stage1 growth goal: " + goalId, nameof(goalId));
            // No caller-supplied boolean or delegate can approve this boundary.
            if (!IsExactOwnedSession()) throw new InvalidOperationException("QA Player protection and ownership are not validated.");
            var scene = SceneManager.GetSceneByPath("Assets/Scenes/Stage1.unity");
            customers = One<CustomerController>(scene);
            tableManager = One<TableManager>(scene);
            kitchenSystem = One<KitchenSystem>(scene);
            mainCanvas = One<UIMainCanvas>(scene);
            customerButton = OneActiveCustomerControl(scene, mainCanvas);
            shop = One<UIFurniture>(scene);
            navigation = mainCanvas.GetComponent<MobileUINavigation>();
            goal = FurnitureDataManager.Instance.GetFurnitureData(goalId);
            if (navigation == null || goal == null || goal.FloorType != ERestaurantFloorType.Floor1
                || goal.MoneyType != MoneyType.Gold || goal.UnlockData == null)
                throw new InvalidOperationException("Stage1 goal or shop is not ready.");
            if (goal.Id == "TABLE01_05")
            {
                var ids = new[] { "WALLPAPER01", "TABLE01_01", "TABLE01_02", "TABLE01_03", "TABLE01_04", "TABLE01_05" };
                var types = new[] { FurnitureType.Wallpaper, FurnitureType.Table1, FurnitureType.Table2,
                    FurnitureType.Table3, FurnitureType.Table4, FurnitureType.Table5 };
                for (int i = 0; i < ids.Length; i++)
                {
                    var item = FurnitureDataManager.Instance.GetFurnitureData(ids[i]);
                    if (!IsRouteFurniture(item, ids[i], types[i], goal.FloorType))
                        throw new InvalidOperationException("Normal preparation route furniture unavailable: " + ids[i]);
                    preparationRoute.Add(ids[i], item);
                }
            }
            else if (goal.Id == "TABLE01_02" || goal.Id == "TABLE01_03")
            {
                scorePrerequisite = FurnitureDataManager.Instance.GetFurnitureData("TABLE01_01");
                if (scorePrerequisite == null || scorePrerequisite.Id != "TABLE01_01"
                    || scorePrerequisite.Type != FurnitureType.Table1
                    || goal.Type != (goal.Id == "TABLE01_02" ? FurnitureType.Table2 : FurnitureType.Table3)
                    || scorePrerequisite.FloorType != goal.FloorType
                    || scorePrerequisite.MoneyType != MoneyType.Gold || scorePrerequisite.UnlockData == null)
                    throw new InvalidOperationException("Stage1 score prerequisite is not ready; goal=" + DescribeFurniture(goal)
                        + "; prerequisite=" + DescribeFurniture(scorePrerequisite));
                if (goal.Id == "TABLE01_03")
                {
                    secondPrerequisite = FurnitureDataManager.Instance.GetFurnitureData("TABLE01_02");
                    wallpaperPrerequisite = FurnitureDataManager.Instance.GetFurnitureData("WALLPAPER01");
                    if (!IsRouteFurniture(secondPrerequisite, "TABLE01_02", FurnitureType.Table2, goal.FloorType)
                        || !IsRouteFurniture(wallpaperPrerequisite, "WALLPAPER01", FurnitureType.Wallpaper, goal.FloorType))
                        throw new InvalidOperationException("Stage1 table 3 route is not ready; table2="
                            + DescribeFurniture(secondPrerequisite) + "; wallpaper=" + DescribeFurniture(wallpaperPrerequisite));
                }
            }
            startedPlay = Time.timeAsDouble; startedProcessing = Time.realtimeSinceStartupAsDouble;
        }

        public bool IsExactOwnedSession()
        {
            // Require both the validated local build/memory boundary and the
            // exact marker belonging to this owned Player session.
            if (contract.GameInitializationDecision() != AP01QaPlayerContract.Decision.Allowed)
                return false;
            return contract.ReadMemory(owner, runId, profile, "stage1_bridge_owner", out var marker)
                == AP01QaPlayerContract.Decision.Allowed && marker.Length == 1 && marker[0] == 1;
        }

        // A read-only snapshot of the top view, not every transition.
        internal void DiagnosticTopView(out int count, out string type, out string state)
        {
            count = -1; type = "unavailable"; state = "unavailable";
            if (navigation == null) return;
            count = navigation.Count;
            var view = navigation.FirstView;
            if (view == null) { type = "none"; state = "none"; return; }
            type = view.GetType().Name;
            state = view.VisibleState.ToString();
        }

        // The game's transition guard checks all registered views, not only the
        // top view. Observe the same registry without calling the noisy guard or
        // changing a view. Age is only time since first sampled, not actual age.
        internal void DiagnosticTransitions(out int count, out string detail)
        {
            count = -1; detail = "unavailable";
            try
            {
                if (navigation == null || DiagnosticViewDictionary == null ||
                    !(DiagnosticViewDictionary.GetValue(navigation) is Dictionary<string, MobileUIView> views)) return;
                double now = Time.realtimeSinceStartupAsDouble;
                var current = new HashSet<string>(); var rows = new List<string>(); count = 0;
                foreach (var pair in views)
                {
                    var view = pair.Value;
                    if (view == null || (view.VisibleState != VisibleState.Appearing && view.VisibleState != VisibleState.Disappearing)) continue;
                    count++;
                    string key = pair.Key + "/" + view.VisibleState;
                    current.Add(key);
                    if (!diagnosticTransitionFirst.TryGetValue(key, out double first)) diagnosticTransitionFirst[key] = first = now;
                    if (rows.Count < 8) rows.Add(key + "/" + view.GetType().Name + "/active=" + view.gameObject.activeInHierarchy
                        + "/sampledFor=" + Math.Max(0, now - first).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + "s");
                }
                foreach (string key in diagnosticTransitionFirst.Keys.Where(k => !current.Contains(k)).ToArray()) diagnosticTransitionFirst.Remove(key);
                detail = rows.Count == 0 ? "none" : string.Join("; ", rows);
            }
            catch (Exception) { count = -1; detail = "unavailable"; }
        }

        public APObservation Observe()
        {
            RequireActionReady();
#if PANDA_QA_REPLAY_DIAGNOSTICS
            ChipDiagnostic?.ObserveNewProductProgress();
#endif
            if (customers == null || tableManager == null || customerButton == null)
                throw new InvalidOperationException("원본 Stage1 행동 대상이 사라졌습니다.");
            int bowlCount = UserInfo.GetSinkBowlCount(UserInfo.CurrentStage, ERestaurantFloorType.Floor1);
            int maxBowls = UserInfo.GetMaxSinkBowlCount(UserInfo.CurrentStage, ERestaurantFloorType.Floor1);
            var observedSink = kitchenSystem.GetSinkKitchenUtensil(ERestaurantFloorType.Floor1);
            if (washTimeoutCount >= 0 && bowlCount != washTimeoutCount) washTimeoutCount = -1;
            if (washHeld && (bowlCount < washStartCount || !SinkReady(heldSink)
                || Time.realtimeSinceStartupAsDouble - washStarted >= 15d))
            {
                if (bowlCount >= washStartCount) washTimeoutCount = bowlCount;
                ReleaseOwnedInput();
            }
            var state = new APObservation { PlaySeconds = Time.timeAsDouble - startedPlay,
                ProcessingSeconds = Time.realtimeSinceStartupAsDouble - startedProcessing,
                Gold = UserInfo.Money, Diamonds = UserInfo.Dia, Score = UserInfo.Score,
                WaitingPeople = customers.WaitingPersonCount, LifetimeIncome = UserInfo.TotalAddMoney,
                GoalOwned = UserInfo.IsGiveFurniture(UserInfo.CurrentStage, goal.Id), TargetName = goal.Name };
            var equipped = UserInfo.GetEquipFurniture(UserInfo.CurrentStage, ERestaurantFloorType.Floor1, goal.Type);
            state.GoalEquipped = equipped != null && equipped.Id == goal.Id;
            if (payments != null) { state.MinimumGoldReserve = payments.MinimumGold; state.DiamondReserve = payments.DiamondReserve; }
            ObservePreparationEvidence(state);
            ObservePopupEvidence(state);
            if (ObserveCustomerIntroduction(state)) return ObserveRuleState(state, pendingIntroduction != null
                ? "EXACT_POPUP_CALLBACK_WAIT" : "POPUP_PRESENTATION");
            tables.Clear(); coins.Clear();
            bool inShop = openedShop && mainCanvas.IsRestaurantAdminOpenOrOpening;
            if (openedShop && !mainCanvas.IsRestaurantAdminOpenOrOpening && !TryFinalizeOwnedFurniture())
            { state.VisibleProgress = "소유 가구 상점 종료 관측 대기; " + FurnitureCloseStatus(); return ObserveRuleState(state, "OWNED_SHOP_CLOSE_WAIT"); }
            if (noticeCloseView != null)
            {
                if (!navigation.CheckActiveView("UIAttendance") && noticeCloseView.VisibleState == VisibleState.Disappeared)
                {
                    noticeCloseView = null;
                    state.VisibleProgress = "출석 창 닫힘 관측; 실제 보상·광고는 실행하지 않음";
                    return ObserveRuleState(state, "ATTENDANCE_CLOSED");
                }
                if (Time.realtimeSinceStartupAsDouble >= noticeCloseDeadline)
                    throw new InvalidOperationException("Attendance close completion unconfirmed.");
                state.VisibleProgress = "출석 창 닫기 요청 접수; 닫힘 완료 대기";
                return ObserveRuleState(state, "ATTENDANCE_CLOSE_WAIT");
            }
            if (!openedShop && AttendanceCloseButton() != null)
            {
                state.VisibleProgress = "출석 창 닫기 버튼 확인됨; 요청 전";
                Offer(state, APAction.CloseStartupNotice, "UIAttendance");
                return ObserveRuleState(state, "ATTENDANCE_ACTION_AVAILABLE");
            }
            if (uiFocus && UiFocusStep(state)) return ObserveRuleState(state, "UI_FOCUS_VISIT");
            var target = openedShop ? shopTarget : ResolveTarget();
            if (target == null) throw new InvalidOperationException("진행 중인 상점 대상이 확인되지 않습니다.");
            bool targetOwned = UserInfo.IsGiveFurniture(UserInfo.CurrentStage, target.Id);
            var targetEquippedData = UserInfo.GetEquipFurniture(UserInfo.CurrentStage, target.FloorType, target.Type);
            bool targetEquipped = targetEquippedData != null && targetEquippedData.Id == target.Id;
            state.TargetId = target.Id; state.TargetName = target.Name;
            state.TargetOwned = targetOwned; state.TargetEquipped = targetEquipped;
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            if ((experimentalActions || (experimentalPersonaRecipe && experimentalPhase >= 5 && experimentalPhase <= 8))
                && PopulateExperimentalActions(state)) return ObserveRuleState(state, "EXPERIMENTAL_ACTION_SCOPE", target);
#endif
            // Report actual prerequisites without constructing a missing GameManager.
            // WaitingPersonCount alone excludes pending queue reservations.
            // These are observations, not proof that the equipped staff is active or ticking.
            string marketerId = "none", marketerLevel = "not-applicable";
            try
            {
                StaffData marketer = UserInfo.GetEquipStaff(UserInfo.CurrentStage, ERestaurantFloorType.Floor1, EquipStaffType.Marketer);
                if (marketer != null)
                {
                    marketerId = marketer.Id ?? "unavailable";
                    try { marketerLevel = UserInfo.GetStaffLevel(UserInfo.CurrentStage, marketer).ToString(); }
                    catch (Exception) { marketerLevel = "unavailable"; }
                }
            }
            catch (Exception) { marketerId = "unavailable"; marketerLevel = "unavailable"; }
            string callDiagnostics = "; callPrerequisites: marketerEquipped=" + HasStaff(EquipStaffType.Marketer)
                + ", marketerId=" + marketerId + ", marketerLevel=" + marketerLevel
                + ", callCounter=" + customers.TabCount
                + ", callsRequired=" + (GameManager.HasInstance ? GameManager.Instance.TotalTabCount.ToString() : "unavailable")
                + ", maxCount=" + (GameManager.HasInstance ? CustomerController.IsMaxCount.ToString() : "unavailable")
                + ", waitingTeams=" + customers.Count
                + ", maxWaitingTeams=" + (GameManager.HasInstance ? GameManager.Instance.MaxWaitCustomerCount.ToString() : "unavailable")
                + ", callUiActiveInHierarchy=" + customerButton.gameObject.activeInHierarchy
                + ", callUiComponentEnabled=" + customerButton.isActiveAndEnabled
                + ", callUiButtonReady=" + CustomerCallInputReady()
                + ", cooldownReady=" + (Time.realtimeSinceStartupAsDouble >= nextCall)
                + ", tutorialClear=" + UserInfo.IsFirstTutorialClear + ", tutorialActive=" + UserInfo.IsTutorialStart
                + ", navOpenViews=" + navigation.Count + ", adminOpenOrOpening=" + mainCanvas.IsRestaurantAdminOpenOrOpening
                + ", cleanerEquipped=" + HasStaff(EquipStaffType.Cleaner) + ", chefEquipped=" + HasStaff(EquipStaffType.Chef)
                + ", sinkBowls=" + bowlCount + "/" + maxBowls + ", sinkCanAccept=" + UserInfo.GetBowlAddEnabled(UserInfo.CurrentStage, ERestaurantFloorType.Floor1)
                + ", sinkActive=" + (observedSink == null ? "unavailable" : observedSink.isActiveAndEnabled.ToString())
                + ", sinkStaffWashing=" + (observedSink == null ? "unavailable" : observedSink.IsStaffWashing.ToString())
                + ", sinkStaffAssigned=" + (observedSink == null ? "unavailable" : (observedSink.UseStaff != null).ToString())
                + ", washHeld=" + washHeld + ", washNoProgress=" + (washTimeoutCount >= 0)
                + ", bindingsPresent=" + (customers != null && tableManager != null && customerButton != null && mainCanvas != null && navigation != null);
            if (inShop)
            {
                state.VisibleProgress = "가구 상점 진행 중; 작업 대상=" + target.Id + "; 최종 목표=" + goal.Id + "; 선택=" + (shop.SelectedData == null ? "미선택" : shop.SelectedData.Id) + callDiagnostics;
                // Let navigation/tween completion happen before another UI event.
                if (!navigation.ViewsVisibleStateCheck()) return state;
                if (shop.gameObject.activeInHierarchy && shop.VisibleState == VisibleState.Appeared)
                {
                    if (shop.SelectedData == null || shop.SelectedData.Id != target.Id)
                        Offer(state, APAction.SelectGoal, target.Id);
                    else if (!targetOwned && CanBuy(target) && Clickable(shop.BuyButtonRect) != null)
                        Offer(state, APAction.BuyGoal, target.Id);
                    else if (targetOwned && !targetEquipped && Clickable(shop.EquipButtonRect) != null)
                        Offer(state, APAction.EquipGoal, target.Id);
                    else if (targetEquipped
#if PANDA_QA_EXPERIMENTAL_ACTIONS
                        || (experimentalFurniture && !targetOwned && !CanBuy(target))
#endif
                    )
                        Offer(state, APAction.CloseGoalShop, "UIFurniture");
                }
                else if (targetEquipped && navigation.CheckActiveView("RestaurantAdminUI"))
                    Offer(state, APAction.CloseGoalShop, "RestaurantAdminUI");
                return state;
            }
            // The owned shortcut supports an empty navigation stack only.
            // In particular, do not advertise the ordinary furniture route
            // while the game could have an active quest shortcut context.
            if (!openedShop && navigation.Count == 0 && !mainCanvas.IsRestaurantAdminOpenOrOpening && navigation.ViewsVisibleStateCheck()
                && ((!targetOwned && CanBuy(target)) || (targetOwned && !targetEquipped)))
            {
#if PANDA_QA_EXPERIMENTAL_ACTIONS
                // A free placement still follows the existing goal route. Every
                // new experimental purchase must pass the bounded candidate path.
                if (!experimentalFurniture || targetOwned)
#endif
                    Offer(state, APAction.OpenGoalShop, target.Id);
            }
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            if (experimentalFurniture && !openedShop && !mainCanvas.IsRestaurantAdminOpenOrOpening
                && navigation.Count == 0 && navigation.ViewsVisibleStateCheck() && UserInfo.IsFirstTutorialClear && !UserInfo.IsTutorialStart)
            {
                foreach (var option in ExperimentalFurnitureCandidates())
                {
                    if (!state.Targets.TryGetValue(APAction.OpenGoalShop, out var offered) || !offered.Contains(option.Id))
                        Offer(state, APAction.OpenGoalShop, option.Id);
                    state.FurnitureOptions.Add(option.Id, FurnitureOption(option));
                }
            }
#endif
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            PopulatePaymentActions(state);
#endif
            foreach (var table in tableManager.GetTableDataList(ERestaurantFloorType.Floor1))
            {
                if (table == null || !table.gameObject.activeInHierarchy) continue;
                string id = table.FloorType + "/" + table.TableType + "/" + table.GetInstanceID();
                if (tables.ContainsKey(id)) throw new InvalidOperationException("중복 테이블 식별자");
                tables.Add(id, table);
                if (!HasStaff(EquipStaffType.Waiter) && tableManager.HasPendingOrder(table)) Offer(state, APAction.Order, id);
                if (!HasStaff(EquipStaffType.Waiter) && tableManager.GetReadyServingOrder(table) != null) Offer(state, APAction.Serve, id);
                if (!HasStaff(EquipStaffType.Cleaner) && table.TableFurniture != null && table.TableFurniture.CanClean) Offer(state, APAction.Clean, id);
            }
            foreach (var area in tableManager.GetDropCoinAreaList(ERestaurantFloorType.Floor1))
            {
                if (HasStaff(EquipStaffType.Cleaner) || area == null || !area.gameObject.activeInHierarchy || area.Count <= 0 || area.CurrentMoney <= 0) continue;
                string id = "Floor1/coin/" + area.GetInstanceID();
                if (coins.ContainsKey(id)) continue;
                coins.Add(id, area); Offer(state, APAction.Collect, id);
            }
            state.VisibleProgress = "대기 인원=" + customers.WaitingPersonCount + "; "
                + string.Join(", ", tables.Select(x => x.Key + "=" + x.Value.TableState
                    + "(canClean=" + (x.Value.TableFurniture != null && x.Value.TableFurniture.CanClean)
                    + ",bowlProcessed=" + (UserInfo.GetTableData(UserInfo.CurrentStage, ERestaurantFloorType.Floor1, x.Value.TableType)?.CleaningBowlProcessed.ToString() ?? "unavailable") + ")"))
                + "; 수거 가능=" + coins.Count + "; 작업 대상=" + target.Id + "; 최종 목표=" + goal.Id
                + "; 대상 조건: 보유=" + targetOwned + ", 평점=" + UserInfo.IsScoreValid(target)
                + ", 코인=" + UserInfo.IsMoneyValid(target) + ", 해금=" + UnlockConditionManager.GetConditionEnabled(target.UnlockData)
                + ", 가격=" + target.BuyPrice + callDiagnostics
                + (navigation.Count == 0 ? "" : "; 화면이 열려 가구 상점 시작 보류: 퀘스트 화면 연계 미지원");
            if (!HasStaff(EquipStaffType.Manager) && customers.FirstReadyParty != null && tableManager.GetTableType(ERestaurantFloorType.Floor1, ETableState.Empty) != null)
                Offer(state, APAction.Guide, "Floor1/first-ready-party");
            if (!washHeld && washTimeoutCount < 0 && bowlCount > 0 && !UserInfo.GetBowlAddEnabled(UserInfo.CurrentStage, ERestaurantFloorType.Floor1)
                && SinkReady(observedSink))
                Offer(state, APAction.Wash, "Floor1/sink");
            if (!CustomerController.IsMaxCount && CustomerCallInputReady()
                && Time.realtimeSinceStartupAsDouble >= nextCall)
                Offer(state, APAction.Call, "Floor1/customer-call");
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            if (experimentalPersonaRecipe && experimentalPhase == 4 && ExperimentalRecipeAvailable())
            {
                // RecipeEligible has already checked the actual catalog and money.
                var food = FoodDataManager.Instance.GetFoodDataList().Find(item => item != null && item.Id == "FOOD02");
                if (food != null)
                {
                    state.RecipePrice = food.BuyPrice;
                    Offer(state, APAction.RecipeOpen, food.Id);
                }
            }
            if (experimentalFurniture && !openedShop && !washHeld && !mainCanvas.IsRestaurantAdminOpenOrOpening
                && navigation.Count == 0 && navigation.ViewsVisibleStateCheck() && UserInfo.CurrentStage == EStage.Stage1
                && UserInfo.IsFirstTutorialClear && !UserInfo.IsTutorialStart && Math.Abs(Time.timeScale - 1f) <= 0.0001f)
            {
                var questStaff = ExperimentalQuestStaffOffer();
                if (questStaff != null)
                    Offer(state, APAction.QuestStaffGrant, questStaff.QuestId + "/" + questStaff.StaffId);
                foreach (var staff in ExperimentalStaffCandidates())
                {
                    int level = UserInfo.GetStaffLevel(EStage.Stage1, staff);
                    var cost = staff.GetUpgradeMoneyData(level);
                    state.StaffOptions.Add(staff.Id, new APStaffOption(staff.Id, staff.Name, level, cost.Price));
                    Offer(state, APAction.StaffUpgrade, staff.Id);
                }
                foreach (var option in ExperimentalStaffEquipCandidates())
                {
                    state.StaffEquipOptions.Add(option.Target, option);
                    Offer(state, APAction.StaffEquip, option.Target);
                }
            }
#endif
            return ObserveRuleState(state, null, target);
        }

        // Bounded samples of already observed Stage1 state, not an NPC/world
        // audit. A permanently stalled main thread cannot emit a heartbeat.
        private APObservation ObserveRuleState(APObservation state, string normalWaitReason, FurnitureData target = null)
        {
            if (state.ProcessingSeconds < nextRuleState) return state;
            nextRuleState = state.ProcessingSeconds + 1d;
            try
            {
                string progress = state.VisibleProgress;
                int end = progress == null ? -1 : progress.IndexOf("; 작업 대상=", StringComparison.Ordinal);
                string businessKey = end < 0 || end > 2048 ? null : progress.Substring(0, end) + "; observedTotalIncome=" + state.LifetimeIncome;
                bool transition = navigation != null && !navigation.ViewsVisibleStateCheck();
                bool blocking = PopupManager.IsCustomerEncounterPresentationBlocked ||
                    (navigation != null && navigation.Count != 0 && !openedShop);
                bool business = state.Available.Any(action => action == APAction.Call || action == APAction.Guide ||
                    action == APAction.Order || action == APAction.Serve || action == APAction.Clean ||
                    action == APAction.Collect || action == APAction.Wash);
                bool offered = target != null &&
                    ((state.Targets.TryGetValue(APAction.BuyGoal, out var buyTargets) && buyTargets.Contains(target.Id)) ||
                    (state.Targets.TryGetValue(APAction.OpenGoalShop, out var openTargets) && openTargets.Contains(target.Id)));
                var facts = new JObject {
                    ["businessProgressKey"] = businessKey, ["businessActionOffered"] = business,
                    ["gameplayReady"] = UserInfo.IsFirstTutorialClear && !UserInfo.IsTutorialStart,
                    ["timeScale"] = Time.timeScale, ["blockingUi"] = blocking, ["transitionPending"] = transition,
                    ["targetId"] = state.TargetId, ["goalOwned"] = state.GoalOwned, ["goalEquipped"] = state.GoalEquipped,
                    ["targetOwned"] = state.TargetOwned, ["targetEquipped"] = state.TargetEquipped,
                    ["gold"] = state.Gold, ["targetPrice"] = target == null ? (JToken)null : new JValue(target.BuyPrice),
                    ["scoreEligible"] = target == null ? (JToken)null : new JValue(UserInfo.IsScoreValid(target)),
                    ["unlockEligible"] = target == null ? (JToken)null : new JValue(UnlockConditionManager.GetConditionEnabled(target.UnlockData)),
                    ["affordable"] = target == null ? (JToken)null : new JValue(UserInfo.IsMoneyValid(target)),
                    ["candidateOffered"] = target == null ? (JToken)null : new JValue(offered),
                    ["candidateSource"] = "BRIDGE_ADMITTED_ACTUAL_ACTIONS"
                };
                EmitRule(null, "state", "state-" + (++ruleStateSequence), facts, state,
                    normalWaitReason ?? (transition ? "VIEW_TRANSITION" : blocking ? "BLOCKING_UI" : null),
                    businessKey != null && target != null);
            }
            catch (Exception) { RuleObservationFailed = true; }
            return state;
        }

        private void EmitRule(string ruleId, string phase, string opportunityId, JObject facts,
            APObservation state = null, string normalWaitReason = null, bool? evaluationReady = null)
        {
            try
            {
                var row = new JObject { ["type"] = "QA_RULE_OBSERVATION", ["schemaVersion"] = 1,
                    ["runId"] = runId, ["ruleId"] = ruleId, ["phase"] = phase,
                    ["opportunityId"] = opportunityId, ["playSeconds"] = state?.PlaySeconds ?? CurrentPlaySeconds,
                    ["processingSeconds"] = state?.ProcessingSeconds ?? CurrentProcessingSeconds,
                    ["normalWaitReason"] = normalWaitReason, ["evaluationReady"] = evaluationReady,
                    ["facts"] = facts };
                if (ruleId == null) row["ruleIds"] = new JArray("E101", "E601");
                RuleObserved?.Invoke(row);
            }
            catch (Exception) { RuleObservationFailed = true; }
        }

#if PANDA_QA_EXPERIMENTAL_ACTIONS
        private bool? ObserveStaffAssignment(string phase, APDecision decision, APStaffEquipOption candidate,
            Staff runtimeStaff, string resultStatus, bool? uniquenessAllowed)
        {
            try
            {
                if (phase == "request_before")
                {
                    var data = StaffDataManager.Instance.GetStaffData(candidate.Id);
                    uniquenessAllowed = data != null && !UserInfo.IsEquipStaff(EStage.Stage1, data) &&
                        UserInfo.QaRawStaffSlotCanAssign(EStage.Stage1, ERestaurantFloorType.Floor1,
                            (EquipStaffType)candidate.RoleCode, data);
                }
                var assigned = UserInfo.GetEquipStaff(EStage.Stage1, ERestaurantFloorType.Floor1, (EquipStaffType)candidate.RoleCode);
                EmitRule("E301", phase, "staff-" + decision.Sequence, new JObject {
                    ["action"] = "StaffEquip", ["staffId"] = candidate.Id, ["roleCode"] = candidate.RoleCode,
                    ["floor"] = "Floor1", ["requestInvoked"] = phase == "request_after",
                    ["requestAccepted"] = resultStatus == null || resultStatus == "UNCONFIRMED" ? (JToken)null : new JValue(resultStatus == "OBSERVED_EQUIPPED"),
                    ["resultStatus"] = resultStatus, ["existingUniquenessAllowed"] = uniquenessAllowed,
                    ["savedStaffObserved"] = true, ["savedStaffId"] = assigned == null ? null : assigned.Id,
                    ["runtimeStaffObserved"] = true,
                    ["runtimeStaffId"] = runtimeStaff == null || runtimeStaff.StaffData == null ? null : runtimeStaff.StaffData.Id,
                    ["runtimeActive"] = runtimeStaff != null && runtimeStaff.gameObject.activeInHierarchy });
            }
            catch (Exception) { RuleObservationFailed = true; }
            return uniquenessAllowed;
        }
#endif

        private bool IntroductionContextReady()
            => !openedShop && noticeCloseView == null && !mainCanvas.IsRestaurantAdminOpenOrOpening && navigation != null &&
               navigation.Count == 0 && navigation.ViewsVisibleStateCheck() && UserInfo.IsFirstTutorialClear && !UserInfo.IsTutorialStart &&
               (candidateRecipe == null || candidateRecipe.CleanupObserved) &&
               (candidateCameraState == null || candidateCameraState.Current != AP01CameraCandidateState.Status.Pending);
        private Button IntroductionButton(PopupManager.QaCustomerIntroduction value)
        {
            if (!PopupManager.QaSameCustomerIntroduction(value) || value.ConfirmWidget == null || !value.Popup.QaConfirmReady || RecipeButtonReference == null ||
                !(RecipeButtonReference.GetValue(value.ConfirmWidget) is Button button)) return null;
            if (button.transform != value.ConfirmWidget.transform && !button.transform.IsChildOf(value.ConfirmWidget.transform)) return null;
            return button.isActiveAndEnabled && button.gameObject.activeInHierarchy && button.IsInteractable() ? button : null;
        }
        private bool ObserveCustomerIntroduction(APObservation state)
        {
            if (pendingIntroduction != null)
            {
                if (!PopupManager.QaSameCustomerIntroduction(pendingIntroduction))
                {
                    EmitIntroduction("identity_lost", false, null);
                    throw new InvalidOperationException("고객 소개 확인 후 정확한 popup/callback 식별자가 변경됨 · 재시도하지 않음");
                }
                int callbacks = pendingIntroduction.Popup.QaConfirmInvocationSerial - pendingIntroduction.InvocationSerial;
                if (callbacks == 1 && !PopupManager.IsShowPopup && !pendingIntroduction.Popup.gameObject.activeInHierarchy)
                {
                    EmitIntroduction("confirm_closed", true, callbacks);
                    state.VisibleProgress = "고객 소개 확인 callback 반환·카드 비활성 관측 · " + pendingIntroduction.Target +
                        " · MarkSeen 반환값·물리 입력은 별도 검증";
                    pendingIntroduction = offeredIntroduction = null;
                    introductionOpportunityId = null;
                    return true;
                }
                if (callbacks < 0 || callbacks > 1 || Time.realtimeSinceStartupAsDouble >= introductionCloseDeadline)
                {
                    EmitIntroduction("confirm_deadline", true, callbacks);
                    throw new InvalidOperationException("고객 소개 확인 callback 또는 카드 닫힘 미확인 · 재시도하지 않음");
                }
                state.VisibleProgress = "고객 소개 확인 요청 후 같은 callback 반환·카드 닫힘 관측 대기 · " + pendingIntroduction.Target;
                return true;
            }
            offeredIntroduction = null;
            if (!PopupManager.IsCustomerEncounterPresentationBlocked) return false;
            if (washHeld) ReleaseOwnedInput();
            if (!PopupManager.QaTryGetCustomerIntroduction(out var candidate))
            { state.VisibleProgress = "활성 팝업 식별 미확인 · 임의 확인 없이 영업 명령 대기"; return true; }
            if (!IntroductionContextReady() || IntroductionButton(candidate) == null)
            { state.VisibleProgress = "정확한 고객 소개 카드 확인됨 · 기존 UI 전환 또는 확인 버튼 준비 대기 · " + candidate.Target; return true; }
            offeredIntroduction = candidate;
            state.VisibleProgress = "고객 소개 카드의 전용 확인 버튼 입력 대기 · " + candidate.Target;
            Offer(state, APAction.ConfirmCustomerIntroduction, candidate.Target);
            return true;
        }
        // Normal purchases/income only. A threshold observation is not a persona
        // choice or permission to bypass the real shop's eligibility checks.
        private void ObservePreparationEvidence(APObservation state)
        {
            if (goal.Id != "TABLE01_05") return;
            var ids = new[] { "WALLPAPER01", "TABLE01_01", "TABLE01_02", "TABLE01_03", "TABLE01_04", "TABLE01_05" };
            var owned = new JObject(); var placed = new JObject();
            foreach (string id in ids)
            {
                var item = preparationRoute[id];
                owned[id] = UserInfo.IsGiveFurniture(UserInfo.CurrentStage, id);
                var current = UserInfo.GetEquipFurniture(UserInfo.CurrentStage, ERestaurantFloorType.Floor1, item.Type);
                placed[id] = current != null && current.Id == id;
            }
            bool flowerOwned = UserInfo.IsGiveFurniture(UserInfo.CurrentStage, "FLOWER01");
            bool table2Owned = UserInfo.IsGiveFurniture(UserInfo.CurrentStage, "TABLE02_01");
            string key = owned.ToString(Newtonsoft.Json.Formatting.None) + placed.ToString(Newtonsoft.Json.Formatting.None)
                + "/" + UserInfo.Score + "/" + (UserInfo.Money >= 9000) + "/" + (UserInfo.Money >= 30000)
                + "/" + flowerOwned + "/" + table2Owned;
            if (lastPreparationEvidence == key) return;
            lastPreparationEvidence = key;
            var row = new JObject { ["type"] = "NORMAL_PREPARATION_STATE", ["runId"] = runId,
                ["utc"] = DateTime.UtcNow.ToString("o"), ["playSeconds"] = state.PlaySeconds,
                ["gold"] = UserInfo.Money, ["score"] = UserInfo.Score, ["owned"] = owned, ["equipped"] = placed,
                ["FLOWER01Owned"] = flowerOwned, ["TABLE02_01Owned"] = table2Owned,
                ["paidStaffGoldThresholdReached"] = UserInfo.Money >= 30000,
                ["scope"] = "Normal growth preparation only; actual simultaneous offered candidates and persona choice require the comparison run." };
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            var flower = FurnitureDataManager.Instance.GetFurnitureData("FLOWER01");
            var newTable = FurnitureDataManager.Instance.GetFurnitureData("TABLE02_01");
            var flowerOption = flower == null ? null : FurnitureOption(flower);
            var tableOption = newTable == null ? null : FurnitureOption(newTable);
            row["FLOWER01SetId"] = flowerOption?.SetId;
            row["FLOWER01IsNewSet"] = flowerOption?.IsNewSet;
            row["TABLE02_01SetId"] = tableOption?.SetId;
            row["TABLE02_01IsNewSet"] = tableOption?.IsNewSet;
            row["FLOWER01CanBuyByGameRules"] = CanBuy(flower) && !flowerOwned;
            row["TABLE02_01CanBuyByGameRules"] = CanBuy(newTable) && !table2Owned;
            row["comparisonPreparationReady"] = UserInfo.Score >= 100 && UserInfo.Money >= 9000 &&
                !flowerOwned && !table2Owned && flowerOption?.IsNewSet == false && tableOption?.IsNewSet == true &&
                CanBuy(flower) && CanBuy(newTable);
#endif
            Debug.Log("AP01_PREPARATION_STATE " + row.ToString(Newtonsoft.Json.Formatting.None));
        }
        private void ObservePopupEvidence(APObservation state)
        {
            bool blocked = PopupManager.IsCustomerEncounterPresentationBlocked;
            if (!blocked && lastPopupEvidence == null) return;
            var evidence = PopupManager.QaPresentationEvidence();
            evidence["phase"] = !blocked ? "released" : pendingIntroduction != null ? "callback_close_wait" : "presentation_blocked";
            string fingerprint = evidence.ToString(Newtonsoft.Json.Formatting.None);
            if (string.Equals(lastPopupEvidence, fingerprint, StringComparison.Ordinal)) return;
            string transition = !blocked ? "RELEASE" : lastPopupEvidence == null ? "ENTRY" : "CHANGE";
            var row = new JObject {
                ["type"] = "POPUP_PRESENTATION_TRANSITION", ["runId"] = runId,
                ["utc"] = DateTime.UtcNow.ToString("o"), ["transition"] = transition,
                ["playSeconds"] = state.PlaySeconds, ["processingSeconds"] = state.ProcessingSeconds,
                ["previousDispatchRequest"] = lastDispatchEvidence,
                ["previousDispatchProcessingSeconds"] = lastDispatchProcessing,
                ["state"] = evidence };
            Debug.Log("AP01_POPUP_STATE " + row.ToString(Newtonsoft.Json.Formatting.None));
            EmitRule("E401", "popup_transition", introductionOpportunityId ?? "popup-presentation",
                new JObject { ["transition"] = transition, ["presentation"] = evidence.DeepClone(),
                    ["targetId"] = pendingIntroduction?.Target,
                    ["registeredExact"] = evidence["registeredExact"]?.DeepClone() }, state);
            lastPopupEvidence = blocked ? fingerprint : null;
        }

        private void EmitIntroduction(string phase, bool exactIdentity, int? callbacks)
        {
            try
            {
                var pending = pendingIntroduction;
                EmitRule("E401", phase, introductionOpportunityId, new JObject {
                    ["targetId"] = pending?.Target, ["exactIdentity"] = exactIdentity,
                    ["invocationSerialBefore"] = pending == null ? (JToken)null : new JValue(pending.InvocationSerial),
                    ["callbackDelta"] = callbacks,
                    ["deadlineProcessingSeconds"] = introductionCloseDeadline - startedProcessing,
                    ["blocked"] = PopupManager.IsCustomerEncounterPresentationBlocked,
                    ["popupActive"] = pending?.Popup == null ? (JToken)null : new JValue(pending.Popup.gameObject.activeInHierarchy),
                    ["requestAccepted"] = phase == "confirm_attempt" ? (JToken)null : new JValue(phase != "identity_lost") });
            }
            catch (Exception) { RuleObservationFailed = true; }
        }
        public bool Dispatch(APDecision decision, out string detail)
        {
            RequireActionReady();
            if (decision == null || string.IsNullOrEmpty(decision.TargetId)) throw new ArgumentException("행동 대상 누락");
            lastDispatchEvidence = decision.Action + "/" + decision.TargetId;
            lastDispatchProcessing = Time.realtimeSinceStartupAsDouble - startedProcessing;
            detail = "생산 코드 명령; 물리 포인터·터치 검증 아님";
            if (decision.Action == APAction.ConfirmCustomerIntroduction)
            {
                var candidate = offeredIntroduction;
                if (candidate == null || pendingIntroduction != null || decision.TargetId != candidate.Target || !IntroductionContextReady() ||
                    !PopupManager.QaTryGetCustomerIntroduction(out var current) || !ReferenceEquals(candidate, current)) return false;
                var button = IntroductionButton(candidate);
                if (button == null || candidate.Popup.QaConfirmInvocationSerial != candidate.InvocationSerial) return false;
                // Record before invoking the same serialized Button.onClick; never invoke Hide or MarkSeen directly.
                pendingIntroduction = candidate; introductionCloseDeadline = Time.realtimeSinceStartupAsDouble + 15d;
                introductionOpportunityId = "popup-" + decision.Sequence;
                EmitIntroduction("confirm_attempt", true, 0);
                button.onClick.Invoke();
                EmitIntroduction("confirm_returned", true, candidate.Popup.QaConfirmInvocationSerial - candidate.InvocationSerial);
                detail = "정확한 고객 소개 확인 Button.onClick 전달 · Hide+MarkSeen 기존 callback · 반환·닫힘 별도 관측 · 물리 입력 아님";
                return true;
            }
            if (pendingIntroduction != null || PopupManager.IsCustomerEncounterPresentationBlocked)
            { detail = "팝업 또는 확인 결과 관측 중 · 다른 영업 명령 대기"; return false; }
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            if ((experimentalActions || experimentalPersonaRecipe) && TryDispatchExperimental(decision, out bool experimentalAccepted, out string experimentalDetail))
            { detail = experimentalDetail; return experimentalAccepted; }
            if ((experimentalActions || experimentalPersonaRecipe) && (experimentalPhase == 1 || experimentalPhase == 2 || experimentalPhase == 3 ||
                experimentalPhase == 5 || experimentalPhase == 6 || experimentalPhase == 7 || experimentalPhase == 8))
            { detail = "미검증 비동기 행동·정리 중 다른 행동 차단"; return false; }
#endif
            if (candidateRecipe != null && !candidateRecipe.CleanupObserved)
            { detail = "레시피 후보 상점 정리 전 다른 행동 차단"; return false; }
            switch (decision.Action)
            {
                case APAction.CloseStartupNotice:
                    if (decision.TargetId != "UIAttendance" || openedShop || noticeCloseView != null) return false;
                    var noticeButton = AttendanceCloseButton();
                    if (noticeButton == null || !(navigation.FirstView is UIAttendance attendance)) return false;
                    // Record before invoking game code: an exception or interrupted callback is not a completed close.
                    noticeCloseView = attendance;
                    noticeCloseDeadline = Time.realtimeSinceStartupAsDouble + 15d;
                    noticeButton.onClick.Invoke();
                    detail = "출석 창 실제 닫기 버튼 이벤트 전달; 닫힘 완료는 별도 관찰, 물리 터치 아님";
                    return true;
#if PANDA_QA_EXPERIMENTAL_ACTIONS
                case APAction.TestPurchase:
                case APAction.ExchangeGold:
                case APAction.StaffDraw:
                    if (payments == null || !payments.CanAct || washHeld || openedShop || mainCanvas.IsRestaurantAdminOpenOrOpening || navigation.Count != 0 || !navigation.ViewsVisibleStateCheck()) return false;
                    var paymentState = new APObservation(); PopulatePaymentActions(paymentState);
                    if (!paymentState.PaymentOptions.TryGetValue(decision.TargetId, out var paymentOption)) return false;
                    detail = paymentOption.Reason + "; local QA transaction, not a store purchase";
                    if (decision.Action == APAction.TestPurchase && paymentOption.Kind == "TEST_PURCHASE")
                        return payments.RequestPurchase(runId + ":policy:" + decision.Sequence, decision.TargetId, decision.Reason);
                    if (decision.Action == APAction.ExchangeGold && paymentOption.Kind == "GOLD_EXCHANGE") return payments.ExchangeGold(decision.TargetId, decision.Reason);
                    if (decision.Action == APAction.StaffDraw && paymentOption.Kind == "STAFF_GACHA" && Enum.TryParse(decision.TargetId, out StaffGachaPurchaseType drawType)) return payments.Draw(drawType, decision.Reason);
                    return false;
                case APAction.QuestStaffGrant:
                    if (!experimentalFurniture || washHeld || openedShop || mainCanvas.IsRestaurantAdminOpenOrOpening ||
                        navigation.Count != 0 || !navigation.ViewsVisibleStateCheck()) return false;
                    var questStaffOffer = ExperimentalQuestStaffOffer();
                    if (questStaffOffer == null || decision.TargetId != questStaffOffer.QuestId + "/" + questStaffOffer.StaffId) return false;
                    var grantResult = AP01StaffCandidate.TryGrantCurrentQuestStaff(this, questStaffOffer.QuestId, questStaffOffer.StaffId);
                    detail = "현재 고용 퀘스트의 실제 무료 직원 획득 메서드 호출; UI 입력 아님; 퀘스트=" + questStaffOffer.QuestId +
                        "; 직원=" + questStaffOffer.StaffData.Name + "(" + questStaffOffer.StaffId + "); 결과=" + grantResult.Status +
                        "; " + grantResult.Detail + "; 배치·직원 업무·새 Player 복원은 별도 관찰";
                    if (grantResult.Status == "UNCONFIRMED") throw new InvalidOperationException("Quest staff grant outcome is unconfirmed; no automatic retry: " + detail);
                    return grantResult.Status == "OBSERVED_GRANTED";
                case APAction.StaffEquip:
                    if (!experimentalFurniture || washHeld || openedShop || mainCanvas.IsRestaurantAdminOpenOrOpening ||
                        navigation.Count != 0 || !navigation.ViewsVisibleStateCheck()) return false;
                    var equipCandidate = ExperimentalStaffEquipCandidates().SingleOrDefault(item => item.Target == decision.TargetId);
                    if (equipCandidate == null) return false;
                    var runtimeStaff = OwnedFloorStaffSlot((EquipStaffType)equipCandidate.RoleCode);
                    if (runtimeStaff == null || runtimeStaff.StaffData != null) return false;
                    bool? uniquenessAllowed = ObserveStaffAssignment("request_before", decision, equipCandidate, runtimeStaff, null, null);
                    var equipResult = AP01StaffCandidate.TryEquip(this, equipCandidate.Id, (EquipStaffType)equipCandidate.RoleCode);
                    ObserveStaffAssignment("request_after", decision, equipCandidate, runtimeStaff, equipResult.Status, uniquenessAllowed);
                    detail = "보유 직원의 실제 게임 배치 메서드 호출; UI 입력 아님; 직원=" + equipCandidate.Name + "(" + equipCandidate.Id +
                        "), 역할=" + equipCandidate.Role + "; 결과=" + equipResult.Status + "; 저장 및 이후 업무는 별도 관찰; " + equipResult.Detail;
                    if (equipResult.Status == "UNCONFIRMED") throw new InvalidOperationException("Staff equip requested but outcome is unconfirmed; no automatic retry: " + detail);
                    if (equipResult.Status != "OBSERVED_EQUIPPED") return false;
                    if (!IsExactOwnedSession() || runtimeStaff == null || runtimeStaff.StaffData == null ||
                        runtimeStaff.StaffData.Id != equipCandidate.Id || !runtimeStaff.gameObject.activeInHierarchy)
                        throw new InvalidOperationException("Staff assignment state changed but runtime activation is unconfirmed; no automatic retry.");
                    detail += "; 해당 역할의 실제 직원 객체 활성화·직원 ID 관찰";
                    return true;
                case APAction.StaffUpgrade:
                    if (!experimentalFurniture || washHeld || openedShop || mainCanvas.IsRestaurantAdminOpenOrOpening
                        || navigation.Count != 0 || !navigation.ViewsVisibleStateCheck() ||
                        !ExperimentalStaffCandidates().Any(item => item.Id == decision.TargetId)) return false;
                    var staffResult = AP01StaffCandidate.TryUpgradeGold(this, decision.TargetId);
                    detail = "직원 성장 실제 게임 메서드 호출; UI 입력 아님; 직원=" + staffResult.StaffName + "(" + staffResult.StaffId +
                        "); 결과=" + staffResult.Status + "; 레벨=" + staffResult.BeforeLevel + "→" + staffResult.AfterLevel +
                        "; Gold=" + staffResult.BeforeGold + "→" + staffResult.AfterGold + "; 실제 가격=" + staffResult.ExpectedGoldCost +
                        "; 원장 출처·저장 확인 별도; " + staffResult.Detail;
                    if (staffResult.Status == "UNCONFIRMED") throw new InvalidOperationException("Staff upgrade requested but outcome is unconfirmed; no automatic retry: " + detail);
                    return staffResult.Status == "OBSERVED_UPGRADE";
#endif
                case APAction.OpenGoalShop:
                    var candidate = ResolveTarget();
#if PANDA_QA_EXPERIMENTAL_ACTIONS
                    if (experimentalFurniture && !(decision.TargetId == candidate.Id && UserInfo.IsGiveFurniture(UserInfo.CurrentStage, candidate.Id)))
                    {
                        // Re-read the owned session and game conditions immediately before
                        // dispatch; arbitrary IDs or stale offered choices are not accepted.
                        if (!UserInfo.IsFirstTutorialClear || UserInfo.IsTutorialStart || navigation.Count != 0) return false;
                        candidate = ExperimentalFurnitureCandidates().SingleOrDefault(item => item.Id == decision.TargetId);
                        if (candidate == null) return false;
                    }
#endif
                    bool candidateOwned = UserInfo.IsGiveFurniture(UserInfo.CurrentStage, candidate.Id);
                    var candidateEquipped = UserInfo.GetEquipFurniture(UserInfo.CurrentStage, candidate.FloorType, candidate.Type);
                    if (decision.TargetId != candidate.Id || openedShop || mainCanvas.IsRestaurantAdminOpenOrOpening || !navigation.ViewsVisibleStateCheck()
                        || (!candidateOwned && !CanBuy(candidate)) || (candidateOwned && candidateEquipped != null && candidateEquipped.Id == candidate.Id)) return false;
                    if (!BeginOwnedFurniture(candidate)) return false;
                    detail = "소유 코루틴으로 생산 상점 바로가기 명령; 상점 표시 완료는 별도 관찰";
                    return true;
                case APAction.SelectGoal:
                    if (shopTarget == null || decision.TargetId != shopTarget.Id || !openedShop || !shop.gameObject.activeInHierarchy || shop.VisibleState != VisibleState.Appeared) return false;
                    detail = "생산 상점 상품 선택 명령; 물리 포인터 입력 아님";
                    return shop.TrySelectFurniture(shopTarget.Id) && shop.SelectedData != null && shop.SelectedData.Id == shopTarget.Id;
                case APAction.BuyGoal:
                case APAction.EquipGoal:
                    if (shopTarget == null || decision.TargetId != shopTarget.Id || !openedShop || shop.SelectedData == null || shop.SelectedData.Id != shopTarget.Id) return false;
                    bool owned = UserInfo.IsGiveFurniture(UserInfo.CurrentStage, shopTarget.Id);
                    var current = UserInfo.GetEquipFurniture(UserInfo.CurrentStage, shopTarget.FloorType, shopTarget.Type);
                    if (decision.Action == APAction.BuyGoal && (owned || !CanBuy(shopTarget))) return false;
#if PANDA_QA_EXPERIMENTAL_ACTIONS
                    if (experimentalFurniture && decision.Action == APAction.BuyGoal &&
                        !ExperimentalFurnitureCandidates().Any(item => ReferenceEquals(item, shopTarget))) return false;
#endif
                    if (decision.Action == APAction.EquipGoal && (!owned || (current != null && current.Id == shopTarget.Id))) return false;
                    Button button = Clickable(decision.Action == APAction.BuyGoal ? shop.BuyButtonRect : shop.EquipButtonRect);
                    if (button == null) return false;
#if PANDA_QA_REPLAY_DIAGNOSTICS
                    long diagnosticPurchaseBefore = UserInfo.Money;
                    FurnitureData diagnosticPurchaseData = shop.SelectedData;
                    if (decision.Action == APAction.BuyGoal)
                        ChipDiagnostic?.RecordUiPurchase(diagnosticPurchaseData, decision.TargetId, diagnosticPurchaseBefore, false);
#endif
                    JObject qaCommerceRow = shopTarget.MoneyType == MoneyType.Dia && payments != null
                        ? payments.BeginFurniture(shopTarget, decision.Action == APAction.EquipGoal, decision.Reason,
                            decision.Reason != null && decision.Reason.StartsWith("DIAGNOSTIC:", StringComparison.Ordinal)) : null;
                    try { button.onClick.Invoke(); }
                    finally { if (qaCommerceRow != null) payments.FinishFurniture(qaCommerceRow, shopTarget, decision.Action == APAction.EquipGoal,
                        decision.Action == APAction.EquipGoal ? ObserveRuntimePlacement(shopTarget) : null); }
#if PANDA_QA_REPLAY_DIAGNOSTICS
                    if (decision.Action == APAction.BuyGoal)
                        ChipDiagnostic?.RecordUiPurchase(diagnosticPurchaseData, decision.TargetId, diagnosticPurchaseBefore, true);
#endif
                    detail = "상점 Button.onClick 이벤트 전달; 소유·배치·차감은 별도 관찰, 물리 포인터 입력 아님";
                    return true;
                case APAction.CloseGoalShop:
                    if (!openedShop || !navigation.ViewsVisibleStateCheck()) return false;
                    if (!TryPopOwnedFurniture(decision.TargetId)) return false;
                    detail = "상점 탐색 닫기 명령; 닫힘 완료는 별도 관찰"; return true;
                case APAction.Call:
                    if (decision.TargetId != "Floor1/customer-call" || CustomerController.IsMaxCount || !CustomerCallInputReady() || Time.realtimeSinceStartupAsDouble < nextCall) return false;
                    int before = customers.TabCount;
                    customerButton.OnAddCustomerButtonClicked(false);
                    nextCall = Time.realtimeSinceStartupAsDouble + 0.5;
                    detail += "; callCounter=" + before + "→" + customers.TabCount + "; 생성 완료는 별도 관찰";
                    return true;
                case APAction.Wash:
                    var sink = kitchenSystem.GetSinkKitchenUtensil(ERestaurantFloorType.Floor1);
                    int bowls = UserInfo.GetSinkBowlCount(UserInfo.CurrentStage, ERestaurantFloorType.Floor1);
                    if (decision.TargetId != "Floor1/sink" || washHeld || washTimeoutCount >= 0 || bowls <= 0
                        || UserInfo.GetBowlAddEnabled(UserInfo.CurrentStage, ERestaurantFloorType.Floor1)
                        || !SinkReady(sink)) return false;
                    heldSink = sink; washStartCount = bowls; washStarted = Time.realtimeSinceStartupAsDouble; washHeld = true;
                    try { sink.TouchDownEvent(); }
                    catch { ReleaseOwnedInput(); throw; }
                    detail = "실제 싱크 누르기 시작; 그릇 감소는 별도 관측 후 입력 해제";
                    return true;
                case APAction.Guide:
                    return decision.TargetId == "Floor1/first-ready-party" && !HasStaff(EquipStaffType.Manager) && customers.FirstReadyParty != null
                        && tableManager.OnCustomerGuideEvent(ERestaurantFloorType.Floor1);
                case APAction.Order:
                    if (HasStaff(EquipStaffType.Waiter) || !tables.TryGetValue(decision.TargetId, out var orderTable) || orderTable == null || !tableManager.HasPendingOrder(orderTable)) return false;
                    TableUseIdentity observedUse = null;
                    TableOrderIdentity observedOrder = null;
                    PartyOrderBatch observedBatch = null;
                    try { observedUse = orderTable.CurrentUse; if (observedUse != null) { if (observedUse.IsSingle) observedOrder = orderTable.CurrentFood.Identity; else observedBatch = observedUse.Orders; } }
                    catch (Exception) { /* Optional observation must not change dispatch. */ }
                    tableManager.OnCustomerOrder(orderTable);
                    try
                    {
                        bool sameUse = observedUse != null && ReferenceEquals(orderTable.CurrentUse, observedUse) && observedUse.IsPartyCurrent(orderTable);
                        bool acceptedOrder = sameUse && ((observedOrder != null && observedOrder.IsCurrent(orderTable) && observedOrder.OrderAccepted)
                            || (observedBatch != null && ReferenceEquals(observedUse.Orders, observedBatch) && observedBatch.State == PartyOrderBatchState.Accepted));
                        if (acceptedOrder) detail += "; qaEffect=ORDER_ACCEPTED";
                    }
                    catch (Exception) { /* Missing evidence stays unknown. */ }
                    return !tableManager.HasPendingOrder(orderTable);
                case APAction.Serve:
                    if (HasStaff(EquipStaffType.Waiter) || !tables.TryGetValue(decision.TargetId, out var serveTable) || serveTable == null) return false;
                    var order = tableManager.GetReadyServingOrder(serveTable);
                    bool servingStarted = order != null && tableManager.TryDeliverFood(order, null);
                    try { if (servingStarted && order.IsCurrent(serveTable) && order.ServingStarted) detail += "; qaEffect=SERVING_STARTED"; }
                    catch (Exception) { /* Missing evidence stays unknown. */ }
                    return servingStarted;
                case APAction.Clean:
                    if (HasStaff(EquipStaffType.Cleaner) || !tables.TryGetValue(decision.TargetId, out var cleanTable) || cleanTable == null
                        || cleanTable.TableFurniture == null || !cleanTable.TableFurniture.CanClean) return false;
                    var observedFurniture = cleanTable.TableFurniture;
                    observedFurniture.OnCleanAction();
                    try { if (ReferenceEquals(cleanTable.TableFurniture, observedFurniture) && cleanTable.TableState == ETableState.Empty) detail += "; qaEffect=TABLE_EMPTY_AFTER_CLEAN"; }
                    catch (Exception) { /* Missing evidence stays unknown. */ }
                    return !cleanTable.TableFurniture.CanClean;
                case APAction.Collect:
                    if (HasStaff(EquipStaffType.Cleaner) || !coins.TryGetValue(decision.TargetId, out var area) || area == null || area.Count <= 0 || area.CurrentMoney <= 0) return false;
                    long amount = area.CurrentMoney;
                    area.GiveCoin();
                    detail += "; 수거 요청 금액=" + amount + "; 지연 지급·원장 일치는 별도 관찰";
                    return area.Count == 0;
                default:
                    detail = "미지원 행동"; return false;
            }
        }

#if PANDA_QA_EXPERIMENTAL_ACTIONS
        private Staff OwnedFloorStaffSlot(EquipStaffType role)
        {
            if (StaffGroupSlots == null || !IsExactOwnedSession()) return null;
            var scene = SceneManager.GetSceneByPath("Assets/Scenes/Stage1.unity");
            if (!scene.IsValid() || !scene.isLoaded) return null;
            var groups = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<StaffGroup>(true))
                .Where(group => group != null && group.isActiveAndEnabled && group.gameObject.activeInHierarchy &&
                    group.FloorType == ERestaurantFloorType.Floor1).ToArray();
            if (groups.Length != 1 || !(StaffGroupSlots.GetValue(groups[0]) is Dictionary<EquipStaffType, Staff> slots) ||
                slots.Count != (int)EquipStaffType.Length || !slots.TryGetValue(role, out var staff) || staff == null ||
                staff.EquipStaffType != role || staff.gameObject.scene != scene) return null;
            return staff;
        }
        private Muks.BackEnd.QuestStaffOffer ExperimentalQuestStaffOffer()
        {
            if (!IsExactOwnedSession() || UserInfo.CurrentStage != EStage.Stage1 || !UserInfo.IsFirstTutorialClear ||
                UserInfo.IsTutorialStart || Math.Abs(Time.timeScale - 1f) > 0.0001f) return null;
            var backend = Muks.BackEnd.BackendManager.Instance;
            if (backend == null || !backend.QaStageSaveQueuesIdle || backend.CurrentGameDataSaveCoordinator == null ||
                !backend.CurrentGameDataSaveCoordinator.CanStartPurchase || backend.StaffRuntime.Mode != StaffAccountRuntimeMode.Common)
                return null;
            return backend.TryGetCurrentQuestStaffOffer(out var offer, out _) ? offer : null;
        }
        private List<APStaffEquipOption> ExperimentalStaffEquipCandidates()
        {
            var result = new List<APStaffEquipOption>();
            if (!IsExactOwnedSession() || UserInfo.CurrentStage != EStage.Stage1 || !UserInfo.IsFirstTutorialClear ||
                UserInfo.IsTutorialStart || Math.Abs(Time.timeScale - 1f) > 0.0001f || !UserInfo.IsFloorValid(EStage.Stage1, ERestaurantFloorType.Floor1))
                return result;
            var backend = Muks.BackEnd.BackendManager.Instance; // QA Player Instance rejects any non-owned backend.
            if (backend == null || !backend.QaStageSaveQueuesIdle || backend.CurrentGameDataSaveCoordinator == null ||
                !backend.CurrentGameDataSaveCoordinator.CanStartPurchase) return result;
            var owned = UserInfo.GetGiveStaffDataList(EStage.Stage1);
            if (owned == null) return result;
            foreach (var group in owned.Where(item => item != null && !string.IsNullOrWhiteSpace(item.Id))
                .GroupBy(item => item.Id, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
            {
                if (group.Count() != 1) continue;
                var staff = group.Single();
                if (!UserInfo.IsGiveStaff(EStage.Stage1, staff) || UserInfo.IsEquipStaff(EStage.Stage1, staff) ||
                    (staff.FloorType != ERestaurantFloorType.None && staff.FloorType != ERestaurantFloorType.Floor1)) continue;
                var roles = StaffDataManager.Instance.GetEquipStaffTypeList(staff);
                if (roles == null) continue;
                foreach (var role in roles.Distinct().OrderBy(role => (int)role))
                {
                    if ((int)role < 0 || (int)role >= (int)EquipStaffType.Length ||
                        !UserInfo.QaRawStaffSlotCanAssign(EStage.Stage1, ERestaurantFloorType.Floor1, role, staff) ||
                        UserInfo.GetEquipStaff(EStage.Stage1, ERestaurantFloorType.Floor1, role) != null) continue;
                    var runtimeStaff = OwnedFloorStaffSlot(role);
                    if (runtimeStaff == null || runtimeStaff.StaffData != null) continue;
                    string target = staff.Id + "/" + (int)role;
                    result.Add(new APStaffEquipOption(target, staff.Id, staff.Name, role.ToString(), (int)role));
                    if (result.Count >= 32) return result;
                }
            }
            return result;
        }
        private List<StaffData> ExperimentalStaffCandidates()
        {
            if (!IsExactOwnedSession() || UserInfo.CurrentStage != EStage.Stage1 || !UserInfo.IsFirstTutorialClear ||
                UserInfo.IsTutorialStart || Math.Abs(Time.timeScale - 1f) > 0.0001f) return new List<StaffData>();
            var owned = UserInfo.GetGiveStaffDataList(EStage.Stage1);
            if (owned == null) return new List<StaffData>();
            var result = new List<StaffData>();
            foreach (var group in owned.Where(item => item != null && !string.IsNullOrWhiteSpace(item.Id))
                .GroupBy(item => item.Id, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
            {
                if (group.Count() != 1) continue;
                var staff = group.Single();
                if (!UserInfo.IsGiveStaff(EStage.Stage1, staff) || !UserInfo.CanUpgradeStaff(EStage.Stage1, staff)) continue;
                int level = UserInfo.GetStaffLevel(EStage.Stage1, staff);
                var cost = staff.GetUpgradeMoneyData(level);
                if (cost == null || cost.MoneyType != MoneyType.Gold || cost.Price < 0 ||
                    !UserInfo.IsScoreValid(staff.GetUpgradeMinScore(level)) || !UserInfo.IsMoneyValid(cost.Price)) continue;
                result.Add(staff);
                if (result.Count >= 32) break;
            }
            return result;
        }
        private bool ExperimentalCameraAvailable(RestaurantType from, RestaurantType to)
        {
            if (washHeld || openedShop || mainCanvas == null || mainCanvas.IsRestaurantAdminOpenOrOpening || navigation == null
                || navigation.Count != 0 || !navigation.ViewsVisibleStateCheck() || UserInfo.CurrentStage != EStage.Stage1) return false;
            var camera = One<CameraController>(SceneManager.GetSceneByPath("Assets/Scenes/Stage1.unity"));
            return camera != null && camera.isActiveAndEnabled && camera.gameObject.activeInHierarchy &&
                camera.CurrentFloor == ERestaurantFloorType.Floor1 && camera.CurrentRestaurant == from && camera.CurrentRestaurant != to && !camera.IsCameraMoving;
        }
        private bool ExperimentalRecipeAvailable()
        {
            if (candidateRecipe != null || washHeld || openedShop || mainCanvas == null || mainCanvas.IsRestaurantAdminOpenOrOpening
                || navigation == null || navigation.Count != 0 || !navigation.ViewsVisibleStateCheck() || UserInfo.CurrentStage != EStage.Stage1
                || !UserInfo.IsFirstTutorialClear || UserInfo.IsTutorialStart || FoodDataManager.Count <= 0) return false;
            var food = FoodDataManager.Instance.GetFoodDataList().Find(x => x != null && x.Id == "FOOD02");
            var admin = One<UIRestaurantAdmin>(SceneManager.GetSceneByPath("Assets/Scenes/Stage1.unity"));
            return admin != null && admin.RecipeView != null && RecipeEligible(food) && !UserInfo.IsGiveRecipe(food.Id);
        }
        // When an asynchronous diagnostic action owns the view, no unrelated game action is offered.
        private bool PopulateExperimentalActions(APObservation state)
        {
            if (experimentalPhase == 1 || experimentalPhase == 3)
            {
                var camera = ObserveCameraCandidate();
                state.VisibleProgress = "미검증 카메라 이동 관측: " + (camera?.ToString() ?? "미확인");
                if (camera == AP01CameraCandidateState.Status.Pending) return true;
                if (camera != AP01CameraCandidateState.Status.CompletedSignalObserved)
                    throw new InvalidOperationException("Experimental camera completion and cleanup unconfirmed: " + state.VisibleProgress);
                experimentalCameraUnresolved = false;
                ExperimentalObservation?.Invoke(experimentalPhase == 1 ? "CameraKitchen" : "CameraHall", "COMPLETED_SIGNAL_OBSERVED");
                experimentalPhase = experimentalPhase == 1 ? 2 : 4;
            }
            if (experimentalPhase == 0 && ExperimentalCameraAvailable(RestaurantType.Hall, RestaurantType.Kitchen))
            { Offer(state, APAction.CameraKitchen, "Floor1/Kitchen"); state.VisibleProgress = "미검증 주방 화면 이동 후보"; return true; }
            if (experimentalPhase == 2)
            {
                state.VisibleProgress = "미검증 홀 화면 복귀 대기";
                if (ExperimentalCameraAvailable(RestaurantType.Kitchen, RestaurantType.Hall)) Offer(state, APAction.CameraHall, "Floor1/Hall");
                if (Time.realtimeSinceStartupAsDouble >= experimentalDeadline) throw new InvalidOperationException("Experimental camera return readiness timeout.");
                return true;
            }
            if (experimentalPhase == 4 && ExperimentalRecipeAvailable())
            { Offer(state, APAction.RecipeOpen, "FOOD02"); state.VisibleProgress = "미검증 레시피 구매 후보"; return true; }
            if (experimentalPhase == 5 || experimentalPhase == 6 || experimentalPhase == 7)
            {
                state.VisibleProgress = "미검증 레시피 동작 단계=" + experimentalPhase + "; 화면과 구매 결과는 별도 관측";
                if (experimentalPhase == 5 && RecipeViewReady())
                {
                    if (!experimentalRecipeReadyRecorded) { ExperimentalObservation?.Invoke("RecipeOpen", "OWNED_VIEW_READY_OBSERVED"); experimentalRecipeReadyRecorded = true; }
                    Offer(state, APAction.RecipeSelect, "FOOD02");
                }
                else if (experimentalPhase == 6 && RecipeViewReady() && candidateRecipeAdmin.RecipeView.SelectedData == candidateRecipeData
                    && RecipeClickable(candidateRecipeAdmin.RecipeView.BuyButtonRect) != null && RecipeEligible(candidateRecipeData)
                    && !UserInfo.IsGiveRecipe("FOOD02")) Offer(state, APAction.RecipeBuy, "FOOD02");
                else if (experimentalPhase == 7 || Time.realtimeSinceStartupAsDouble >= experimentalDeadline) Offer(state, APAction.RecipeClose, "FOOD02");
                return true;
            }
            if (experimentalPhase == 8)
            {
                state.VisibleProgress = "미검증 레시피 화면 정리 확인 대기";
                if (candidateRecipe != null && candidateRecipe.CleanupRequested && !mainCanvas.IsRestaurantAdminOpenOrOpening
                    && !navigation.CheckActiveView("RestaurantAdminUI") && candidateRecipeAdmin != null
                    && candidateRecipeAdmin.VisibleState == VisibleState.Disappeared && navigation.ViewsVisibleStateCheck())
                { candidateRecipe.CleanupObserved = true; candidateRecipe.NoteCleanup("VIEW_ABSENT_AND_TRANSITIONS_SETTLED"); ExperimentalObservation?.Invoke("RecipeClose", "OWNED_VIEW_CLEANUP_OBSERVED"); experimentalPhase = 9; }
                else if (Time.realtimeSinceStartupAsDouble >= experimentalDeadline) throw new InvalidOperationException("Experimental recipe cleanup not confirmed.");
                return experimentalPhase != 9;
            }
            return false;
        }
        private bool TryDispatchExperimental(APDecision decision, out bool accepted, out string detail)
        {
            accepted = false; detail = "실험 경로 미지원";
            switch (decision.Action)
            {
                case APAction.CameraKitchen:
                case APAction.CameraHall:
                    bool kitchen = decision.Action == APAction.CameraKitchen;
                    if ((kitchen ? experimentalPhase != 0 || decision.TargetId != "Floor1/Kitchen" : experimentalPhase != 2 || decision.TargetId != "Floor1/Hall")
                        || !ExperimentalCameraAvailable(kitchen ? RestaurantType.Hall : RestaurantType.Kitchen, kitchen ? RestaurantType.Kitchen : RestaurantType.Hall)) return true;
                    // Latch before calling game code: an exception does not establish that movement stopped.
                    experimentalCameraUnresolved = true;
                    accepted = TryBeginCameraCandidate(kitchen ? RestaurantType.Kitchen : RestaurantType.Hall);
                    if (!accepted) throw new InvalidOperationException("Experimental camera request or ownership unconfirmed.");
                    experimentalPhase = kitchen ? 1 : 3; experimentalDeadline = Time.realtimeSinceStartupAsDouble + 15;
                    detail = "카메라 이동 요청 접수; 완료 신호·정리는 별도 관측"; return true;
                case APAction.RecipeOpen:
                    if (experimentalPhase != 4 || decision.TargetId != "FOOD02" || !ExperimentalRecipeAvailable()) return true;
                    accepted = TryBeginRecipeCandidate();
                    if (!accepted) throw new InvalidOperationException("Experimental recipe open ownership unconfirmed.");
                    experimentalPhase = 5; experimentalDeadline = Time.realtimeSinceStartupAsDouble + 15;
                    detail = "FOOD02 레시피 화면 열기 요청 접수; 화면 준비는 별도 관측"; return true;
                case APAction.RecipeSelect:
                    if (experimentalPhase != 5 || decision.TargetId != "FOOD02") return true;
                    accepted = TrySelectRecipeCandidate();
                    if (!accepted) throw new InvalidOperationException("Experimental recipe selection unconfirmed.");
                    experimentalPhase = 6; detail = "FOOD02 레시피 선택 관측; 구매 전"; return true;
                case APAction.RecipeBuy:
                    if (experimentalPhase != 6 || decision.TargetId != "FOOD02") return true;
                    accepted = TryPurchaseRecipeCandidate();
                    if (!accepted) throw new InvalidOperationException("Experimental recipe purchase request unconfirmed.");
                    experimentalPhase = 7;
                    detail = "FOOD02 구매 입력 접수; 잔액=" + (candidateRecipe.GoldBefore?.ToString() ?? "미확인") + "→" + (candidateRecipe.GoldAfter?.ToString() ?? "미확인")
                        + "; 보유=" + (candidateRecipe.OwnedAfter?.ToString() ?? "미확인") + "; 원장 대조 별도"; return true;
                case APAction.RecipeClose:
                    if ((experimentalPhase != 5 && experimentalPhase != 6 && experimentalPhase != 7) || decision.TargetId != "FOOD02") return true;
                    bool finished = TryCloseRecipeCandidate();
                    if (!finished && (candidateRecipe == null || !candidateRecipe.CleanupRequested))
                        throw new InvalidOperationException("Experimental recipe owned close request unconfirmed.");
                    if (finished) ExperimentalObservation?.Invoke("RecipeClose", "OWNED_VIEW_CLEANUP_OBSERVED");
                    accepted = true; experimentalPhase = finished ? 9 : 8; experimentalDeadline = Time.realtimeSinceStartupAsDouble + 15;
                    detail = finished ? "레시피 화면 정리 관측" : "레시피 화면 닫기 요청; 정리 완료 별도 관측"; return true;
                default: return false;
            }
        }
#endif
        private bool UiFocusStep(APObservation state)
        {
            state.VisibleProgress = "UI 집중점검 · 지원 화면 정상 방문 · 단계 " + uiFocusPhase;
            if (Time.realtimeSinceStartupAsDouble >= uiFocusDeadline || uiFocusPhase >= 6)
            {
                if (furnitureLease != null && !TryPrepareOwnedFurnitureClose()) return true;
                uiFocus = false; UiFocusObserved?.Invoke("VISIT_END", "정상 화면 정리 관측; 미방문 화면은 보고서에서 미도달"); return false;
            }
            if (!navigation.ViewsVisibleStateCheck() || PopupManager.IsShowPopup || Time.realtimeSinceStartupAsDouble < uiFocusNext) return true;
            if (uiFocusPhase == 0)
            {
                if (!BeginOwnedFurniture(goal)) return true;
                uiFocusPhase = 1; UiFocusObserved?.Invoke("FURNITURE_OPEN_REQUEST", goal.Id); return true;
            }
            if (uiFocusPhase == 1)
            {
                if (navigation.FirstView != shop || shop.VisibleState != VisibleState.Appeared) return true;
                UiFocusObserved?.Invoke("FURNITURE_VIEW_OBSERVED", goal.Id); uiFocusPhase = 2; uiFocusNext = Time.realtimeSinceStartupAsDouble + 3; return true;
            }
            if (uiFocusPhase == 2)
            {
                if (!TryPopOwnedFurniture("UIFurniture")) return true;
                uiFocusPhase = 3; uiFocusNext = Time.realtimeSinceStartupAsDouble + 2; return true;
            }
            if (navigation.FirstView != furnitureAdmin || !furnitureAdmin.IsReadyForDetail) return true;
            if (uiFocusPhase == 3)
            { furnitureAdmin.ShowStaffTab(); UiFocusObserved?.Invoke("STAFF_TAB_REQUEST", "기존 ShowStaffTab; 구매·고용 없음"); uiFocusPhase = 4; uiFocusNext = Time.realtimeSinceStartupAsDouble + 3; return true; }
            if (uiFocusPhase == 4)
            { furnitureAdmin.ShowRecipeTab(); UiFocusObserved?.Invoke("RECIPE_TAB_REQUEST", "기존 ShowRecipeTab; 구매 없음"); uiFocusPhase = 5; uiFocusNext = Time.realtimeSinceStartupAsDouble + 3; return true; }
            if (uiFocusPhase == 5)
            { furnitureAdmin.ShowFurnitureTab(); uiFocusPhase = 6; return true; }
            return true;
        }
        private bool BeginOwnedFurniture(FurnitureData candidate)
        {
            RequireOwner();
            // A quest panel is an active navigation view. Its original product
            // shortcut semantics are deliberately not replaced with a generic
            // category opening: nonempty stacks remain unsupported here.
            if (candidate == null || furnitureLease != null || navigation == null || navigation.Count != 0 ||
                !navigation.ViewsVisibleStateCheck() || mainCanvas.IsRestaurantAdminOpenOrOpening) return false;
            var admin = One<UIRestaurantAdmin>(SceneManager.GetSceneByPath("Assets/Scenes/Stage1.unity"));
            if (admin == null || admin.VisibleState != VisibleState.Disappeared || shop == null || shop.VisibleState != VisibleState.Disappeared)
                return false;
            var lease = new APOwnedFurnitureLease();
            furnitureLease = lease; furnitureAdmin = admin;
            furnitureNavigationObserved = lease.OnNavigationChanged;
            navigation.OnShowUIHandler += furnitureNavigationObserved;
            navigation.OnHideUIHandler += furnitureNavigationObserved;
            try
            {
                bool started = mainCanvas.QaBeginRecipeShortcut(() =>
                {
                    try
                    {
                        if (!ReferenceEquals(furnitureLease, lease) || !IsExactOwnedSession() ||
                            !lease.CanPushDetail(navigation.FirstView == admin, navigation.Count) || !navigation.ViewsVisibleStateCheck())
                        { lease.Revoke(); return; }
                        if (candidate.FloorType == ERestaurantFloorType.Floor1) admin.ShowUIFurniture(candidate.Type);
                        else if (!admin.ShowQuestFurniture(candidate.Id)) throw new InvalidOperationException("Existing VIP floor shop route did not accept the registered product.");
                        lease.DetailPushed(navigation.FirstView == shop, navigation.Count);
                    }
                    catch (Exception) { lease.Revoke(); }
                }, pushed =>
                {
                    try
                    {
                        if (!ReferenceEquals(furnitureLease, lease) || !IsExactOwnedSession()) { lease.Revoke(); return; }
                        lease.AdminPushed(pushed, navigation.FirstView == admin, navigation.Count);
                    }
                    catch (Exception) { lease.Revoke(); }
                }, out furnitureShortcut);
                if (!started || furnitureShortcut == null)
                {
                    // An unconfirmed start may still have affected a view; fail closed.
                    lease.Revoke(); openedShop = true; shopTarget = candidate;
                    throw new InvalidOperationException("Furniture shortcut ownership unconfirmed.");
                }
                openedShop = true; shopTarget = candidate;
                return true;
            }
            catch { lease.Revoke(); throw; }
        }

        private JObject ObserveRuntimePlacement(FurnitureData item)
        {
            RequireOwner();
            var scene = SceneManager.GetSceneByPath("Assets/Scenes/Stage1.unity");
            var groups = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<FurnitureGroup>(true))
                .Where(group => group != null && group.FloorType == item.FloorType).ToArray();
            var rows = new JArray(); bool matched = groups.Length == 1;
            if (matched && FloorFurnitureReference?.GetValue(groups[0]) is Furniture[] slots)
            {
                foreach (var slot in slots.Where(x => x != null && x.Type == item.Type))
                {
                    var field = slot is TableFurniture ? typeof(TableFurniture).GetField("_tableFurnitureData", BindingFlags.Instance | BindingFlags.NonPublic)
                        : typeof(Furniture).GetField("_data", BindingFlags.Instance | BindingFlags.NonPublic);
                    var actual = field?.GetValue(slot) as FurnitureData;
                    bool same = actual != null && ReferenceEquals(actual, item) && slot.GetComponentInParent<FurnitureGroup>() == groups[0];
                    matched &= same;
                    rows.Add(new JObject { ["instanceId"] = slot.GetInstanceID(), ["type"] = slot.Type.ToString(),
                        ["activeInHierarchy"] = slot.gameObject.activeInHierarchy, ["dataId"] = actual?.Id, ["sameCatalogObject"] = same });
                }
            }
            else matched = false;
            return new JObject { ["status"] = matched && rows.Count > 0 ? "OBSERVED_PLACED" : "INCOMPLETE",
                ["floor"] = item.FloorType.ToString(), ["groupCount"] = groups.Length, ["instances"] = rows,
                ["scope"] = "Existing scene furniture binding and applied catalog object; does not claim animation or VIP business simulation." };
        }

        private bool TryPopOwnedFurniture(string name)
        {
            RequireOwner();
            var lease = furnitureLease;
            if (lease == null || navigation == null || !navigation.ViewsVisibleStateCheck() ||
                !mainCanvas.QaRecipeShortcutIsUnchanged(furnitureShortcut)) return false;
            if (name == "UIFurniture")
            {
                if (!lease.CanPopDetail(navigation.FirstView == shop, navigation.Count)) return false;
                navigation.Pop(name);
                return lease.DetailPopped(navigation.FirstView == furnitureAdmin, navigation.Count);
            }
            if (name == "RestaurantAdminUI")
            {
                if (!lease.CanPopAdmin(navigation.FirstView == furnitureAdmin, navigation.Count)) return false;
                navigation.Pop(name);
                return lease.AdminPopped(navigation.Count);
            }
            return false;
        }

        private string FurnitureCloseStatus()
        {
            return "lease=" + (furnitureLease == null ? "missing" : furnitureLease.Describe())
                + "; navCount=" + (navigation == null ? "unknown" : navigation.Count.ToString())
                + "; admin=" + (furnitureAdmin == null ? "unknown" : furnitureAdmin.VisibleState.ToString())
                + "; detail=" + (shop == null ? "unknown" : shop.VisibleState.ToString())
                + "; shortcut=" + (mainCanvas == null ? "unknown" : mainCanvas.IsRestaurantAdminOpenOrOpening.ToString());
        }

        // Admit only the exact existing Stage1 attendance close binding, never rewards,
        // ads or an arbitrary navigation Pop. No listener is added or rebound.
        private Button AttendanceCloseButton()
        {
            if (openedShop || navigation == null || mainCanvas == null || noticeCloseView != null ||
                NoticeBindId == null || NoticeBoundAction == null || navigation.Count != 1 ||
                !(navigation.FirstView is UIAttendance view) || view.VisibleState != VisibleState.Appeared ||
                !view.isActiveAndEnabled || !view.gameObject.activeInHierarchy ||
                UserInfo.CurrentStage != EStage.Stage1 || view.gameObject.scene.path != "Assets/Scenes/Stage1.unity" ||
                view.gameObject.scene != mainCanvas.gameObject.scene || !view.transform.IsChildOf(mainCanvas.transform) ||
                !navigation.CheckActiveView("UIAttendance") || !navigation.ViewsVisibleStateCheck()) return null;
            try
            {
                var matches = view.GetComponentsInChildren<ButtonGetter>(true)
                    .Where(item => item != null && string.Equals(NoticeBindId.GetValue(item) as string, "HideAttendanceUI", StringComparison.Ordinal)).ToArray();
                if (matches.Length != 1 || !matches[0].isActiveAndEnabled) return null;
                var button = matches[0].GetComponent<Button>();
                var action = NoticeBoundAction.GetValue(matches[0]) as UnityEngine.Events.UnityAction;
                if (button == null || !button.isActiveAndEnabled || !button.gameObject.activeInHierarchy || !button.IsInteractable() ||
                    action == null || !ReferenceEquals(action.Target, mainCanvas) || action.Method.Name != "OnHideAttendanceUI") return null;
                return button;
            }
            catch (Exception) { return null; }
        }
        private bool TryFinalizeOwnedFurniture()
        {
            if (furnitureLease == null) return !openedShop;
            if (!IsExactOwnedSession() || navigation == null || mainCanvas == null ||
                !mainCanvas.QaRecipeShortcutIsUnchanged(furnitureShortcut) || mainCanvas.IsRestaurantAdminOpenOrOpening ||
                !furnitureLease.CanFinalize(navigation.Count) || furnitureAdmin == null || shop == null ||
                furnitureAdmin.VisibleState != VisibleState.Disappeared || shop.VisibleState != VisibleState.Disappeared ||
                !navigation.ViewsVisibleStateCheck()) return false;
            navigation.OnShowUIHandler -= furnitureNavigationObserved;
            navigation.OnHideUIHandler -= furnitureNavigationObserved;
            furnitureNavigationObserved = null; furnitureLease = null; furnitureShortcut = null; furnitureAdmin = null;
            openedShop = false; shopTarget = null;
            return true;
        }

        private bool TryPrepareOwnedFurnitureClose()
        {
            if (furnitureLease == null) return !openedShop;
            if (!mainCanvas.QaRecipeShortcutIsUnchanged(furnitureShortcut)) return false;
            mainCanvas.QaCancelExactRecipeShortcut(furnitureShortcut);
            if (TryFinalizeOwnedFurniture()) return true;
            if (!navigation.ViewsVisibleStateCheck()) return false;
            if (navigation.FirstView == shop) TryPopOwnedFurniture("UIFurniture");
            else if (navigation.FirstView == furnitureAdmin) TryPopOwnedFurniture("RestaurantAdminUI");
            return false; // Pop request and animation completion are separate observations.
        }
        internal bool TryBeginCameraCandidate(RestaurantType target)
        {
            RequireActionReady();
            if (target != RestaurantType.Hall && target != RestaurantType.Kitchen) return false;
            if (candidateRecipe != null && !candidateRecipe.CleanupObserved) return false;
            if (candidateCameraState != null && candidateCameraState.Current == AP01CameraCandidateState.Status.Pending) return false;
            DetachCameraCandidate();
            var scene = SceneManager.GetSceneByPath("Assets/Scenes/Stage1.unity");
            var camera = One<CameraController>(scene);
            if (camera == null || !camera.isActiveAndEnabled || !camera.gameObject.activeInHierarchy
                || UserInfo.CurrentStage != EStage.Stage1 || camera.CurrentFloor != ERestaurantFloorType.Floor1
                || camera.CurrentRestaurant == target || camera.IsCameraMoving || washHeld || openedShop
                || navigation == null || navigation.Count != 0 || !navigation.ViewsVisibleStateCheck()) return false;
            candidateCamera = camera;
            candidateCameraTarget = target;
            candidateCameraState = new AP01CameraCandidateState();
            candidateCameraDeadline = Time.realtimeSinceStartupAsDouble + 10d;
            var observedState = candidateCameraState;
            candidateCameraStart = () =>
            {
                if (!ReferenceEquals(candidateCameraState, observedState)) return;
                try
                {
                    bool owned = IsExactOwnedSession();
                    if (!owned || Time.realtimeSinceStartupAsDouble >= candidateCameraDeadline) observedState.Expire(owned);
                    else observedState.Started(true);
                }
                catch { observedState.Unavailable(); }
                if (observedState.Current != AP01CameraCandidateState.Status.Pending) DetachCameraCandidate();
            };
            candidateCameraEnd = (floor, restaurant) =>
            {
                if (!ReferenceEquals(candidateCameraState, observedState)) return;
                try
                {
                    bool owned = IsExactOwnedSession();
                    if (!owned || Time.realtimeSinceStartupAsDouble >= candidateCameraDeadline) observedState.Expire(owned);
                    else
                    {
                        bool matches = candidateCamera != null && floor == ERestaurantFloorType.Floor1
                            && restaurant == candidateCameraTarget && candidateCamera.CurrentFloor == floor
                            && candidateCamera.CurrentRestaurant == restaurant;
                        observedState.Ended(true, matches, candidateCamera == null || candidateCamera.IsCameraMoving);
                    }
                }
                catch { observedState.Unavailable(); }
                DetachCameraCandidate();
            };
            camera.OnStartMoveCameraHandler += candidateCameraStart;
            camera.OnEndMoveCameraHandler += candidateCameraEnd;
            try { camera.MoveCamera(target); }
            catch { candidateCameraState.Cancel(); DetachCameraCandidate(); throw; }
            return candidateCameraState.Current == AP01CameraCandidateState.Status.Pending
                || candidateCameraState.Current == AP01CameraCandidateState.Status.CompletedSignalObserved;
        }
        internal AP01CameraCandidateState.Status? ObserveCameraCandidate()
        {
            if (candidateCameraState == null) return null;
            if (candidateCameraState.Current == AP01CameraCandidateState.Status.Pending)
            {
                try
                {
                    bool owned = IsExactOwnedSession();
                    if (!owned || Time.realtimeSinceStartupAsDouble >= candidateCameraDeadline)
                        candidateCameraState.Expire(owned);
                    else if (candidateCamera == null) candidateCameraState.Unavailable();
                }
                catch { candidateCameraState.Unavailable(); }
                if (candidateCameraState.Current != AP01CameraCandidateState.Status.Pending) DetachCameraCandidate();
            }
            return candidateCameraState.Current;
        }
        internal void CancelCameraCandidate()
        {
            candidateCameraState?.Cancel();
            DetachCameraCandidate();
        }
        private void DetachCameraCandidate()
        {
            if (candidateCamera != null)
            {
                if (candidateCameraStart != null) candidateCamera.OnStartMoveCameraHandler -= candidateCameraStart;
                if (candidateCameraEnd != null) candidateCamera.OnEndMoveCameraHandler -= candidateCameraEnd;
            }
            candidateCameraStart = null; candidateCameraEnd = null; candidateCamera = null;
        }
        internal AP01RecipeCandidateState RecipeCandidateObservation => candidateRecipe;
        internal bool TryBeginRecipeCandidate()
        {
            RequireActionReady();
            if (candidateRecipe != null || (candidateCameraState != null && candidateCameraState.Current == AP01CameraCandidateState.Status.Pending)
                || washHeld || openedShop || mainCanvas.IsRestaurantAdminOpenOrOpening || navigation == null || navigation.Count != 0
                || !navigation.ViewsVisibleStateCheck() || UserInfo.CurrentStage != EStage.Stage1 || !UserInfo.IsFirstTutorialClear || UserInfo.IsTutorialStart
                || FoodDataManager.Count <= 0) return false;
            var food = FoodDataManager.Instance.GetFoodDataList().Find(x => x != null && x.Id == "FOOD02");
            if (!RecipeEligible(food) || UserInfo.IsGiveRecipe(food.Id)) return false;
            var admin = One<UIRestaurantAdmin>(SceneManager.GetSceneByPath("Assets/Scenes/Stage1.unity"));
            if (admin == null || admin.RecipeView == null) return false;
            candidateRecipeData = food; candidateRecipeAdmin = admin;
            candidateRecipe = new AP01RecipeCandidateState(food.Id, food.BuyPrice);
            var observed = candidateRecipe;
            // Actual game's asynchronous open, with only its exact coroutine ticket owned.
            bool requested = mainCanvas.QaBeginRecipeShortcut(() =>
            {
                try
                {
                    if (ReferenceEquals(observed, candidateRecipe) && IsExactOwnedSession()
                        && navigation != null && navigation.FirstView == candidateRecipeAdmin
                        && candidateRecipeAdmin != null && candidateRecipeAdmin.IsReadyForDetail)
                        observed.ObserveOwnedViewReady();
                }
                catch { observed.NoteCleanup("OPEN_READY_OBSERVATION_UNAVAILABLE"); }
            }, pushed =>
            {
                try
                {
                    if (pushed && ReferenceEquals(observed, candidateRecipe) && IsExactOwnedSession()
                        && navigation != null && navigation.CheckActiveView("RestaurantAdminUI"))
                        observed.ObserveOwnedViewPush();
                }
                catch { observed.NoteCleanup("OWNED_PUSH_OBSERVATION_UNAVAILABLE"); }
            }, out candidateRecipeShortcut);
            if (!requested || candidateRecipeShortcut == null) { observed.NoteCleanup("OPEN_REQUEST_UNCONFIRMED"); return false; }
            candidateRecipe.ObserveOpenRequest();
            return true;
        }
        internal bool TrySelectRecipeCandidate()
        {
            RequireActionReady();
            if (!RecipeViewReady() || candidateRecipe.StopLatched || candidateRecipe.PurchaseRequested || !RecipeEligible(candidateRecipeData)
                || UserInfo.IsGiveRecipe(candidateRecipe.TargetId)) return false;
            return candidateRecipeAdmin.ShowQuestRecipe(candidateRecipe.TargetId)
                && candidateRecipeAdmin.RecipeView.SelectedData == candidateRecipeData;
        }
        internal bool TryPurchaseRecipeCandidate()
        {
            RequireActionReady();
            if (!RecipeViewReady() || candidateRecipeAdmin.RecipeView.SelectedData != candidateRecipeData) return false;
            Button button = RecipeClickable(candidateRecipeAdmin.RecipeView.BuyButtonRect);
            if (button == null || !candidateRecipe.TryClaim(IsExactOwnedSession(), true,
                UserInfo.IsGiveRecipe(candidateRecipe.TargetId), RecipeEligible(candidateRecipeData), candidateRecipeData.BuyPrice, UserInfo.Money)) return false;
            bool returned = false;
            try { button.onClick.Invoke(); returned = true; }
            finally
            {
                // Never assume debit or ownership from button dispatch. After lost ownership they remain unknown.
                bool owned = false;
                try { owned = IsExactOwnedSession(); } catch { }
                try
                {
                    if (owned) candidateRecipe.RecordAfter(true, returned, UserInfo.Money, UserInfo.IsGiveRecipe(candidateRecipe.TargetId));
                    else candidateRecipe.RecordAfter(false, returned, 0, false);
                }
                catch { candidateRecipe.RecordAfter(false, returned, 0, false); }
            }
            return returned;
        }
        internal bool TryCloseRecipeCandidate()
        {
            RequireOwner();
            if (candidateRecipe == null) return false;
            candidateRecipe.BeginStop();
            if (candidateRecipeShortcut != null && mainCanvas.QaCancelExactRecipeShortcut(candidateRecipeShortcut))
                candidateRecipe.ObserveShortcutCancelled();
            if (!mainCanvas.QaRecipeShortcutIsUnchanged(candidateRecipeShortcut))
            { candidateRecipe.NoteCleanup("OTHER_SHORTCUT_ACTIVE"); return false; }
            if (!mainCanvas.IsRestaurantAdminOpenOrOpening && !navigation.CheckActiveView("RestaurantAdminUI")
                && candidateRecipeAdmin != null && candidateRecipeAdmin.VisibleState == VisibleState.Disappeared && navigation.ViewsVisibleStateCheck())
            { candidateRecipe.CleanupObserved = true; candidateRecipe.NoteCleanup("VIEW_ABSENT_AND_TRANSITIONS_SETTLED"); return true; }
            if (!candidateRecipe.CleanupRequested && RecipeCloseReady())
            {
                candidateRecipe.CleanupRequested = true;
                navigation.Pop("RestaurantAdminUI");
            }
            candidateRecipe.NoteCleanup(candidateRecipe.OwnedViewReadyObserved ? "WAITING_FOR_OWNED_VIEW_CLOSE" : "VIEW_OWNERSHIP_OR_TRANSITION_UNCONFIRMED");
            return false;
        }
        private bool RecipeViewReady() => candidateRecipe != null && candidateRecipe.OpenRequestObserved && candidateRecipe.OwnedViewReadyObserved
            && mainCanvas.QaRecipeShortcutIsUnchanged(candidateRecipeShortcut) && candidateRecipeData != null && candidateRecipeAdmin != null
            && !candidateRecipe.CleanupRequested && navigation != null && navigation.ViewsVisibleStateCheck()
            && navigation.CheckActiveView("RestaurantAdminUI") && navigation.FirstView == candidateRecipeAdmin
            && candidateRecipeAdmin.IsReadyForDetail && candidateRecipeAdmin.RecipeView != null;
        private bool RecipeCloseReady() => candidateRecipe != null && candidateRecipe.OpenRequestObserved && candidateRecipe.OwnedViewPushObserved
            && mainCanvas.QaRecipeShortcutIsUnchanged(candidateRecipeShortcut) && candidateRecipeAdmin != null
            && navigation != null && navigation.ViewsVisibleStateCheck() && navigation.CheckActiveView("RestaurantAdminUI")
            && navigation.FirstView == candidateRecipeAdmin && candidateRecipeAdmin.IsReadyForDetail;
        private static bool RecipeEligible(FoodData food) => food != null && food.Id == "FOOD02" && food.MoneyType == MoneyType.Gold
            && food.BuyPrice >= 0 && !food.MiniGameNeeded && string.IsNullOrWhiteSpace(food.NeedItem)
            && FoodDataManager.Count > 0 && FoodDataManager.Instance.GetFoodDataList().Contains(food)
            && UserInfo.IsScoreValid(food) && UserInfo.IsMoneyValid(food);
        public bool TryPrepareOwnedClose(out string detail)
        {
            RequireOwner();
            if (ownedClosePrepared) { detail = "소유 화면·입력 정리 준비 완료"; return true; }
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            if (experimentalActions && experimentalCameraUnresolved)
            {
                var cameraState = ObserveCameraCandidate();
                if (cameraState == AP01CameraCandidateState.Status.Pending)
                { detail = "소유 카메라 이동 완료 대기"; return false; }
                if (cameraState != AP01CameraCandidateState.Status.CompletedSignalObserved)
                    throw new InvalidOperationException("Experimental camera completion is unconfirmed.");
                experimentalCameraUnresolved = false;
            }
#endif
            if (candidateRecipe != null && !candidateRecipe.CleanupObserved && !TryCloseRecipeCandidate())
            { detail = candidateRecipe.CleanupDetail; return false; }
            if (pendingIntroduction != null)
            {
                if (!PopupManager.QaSameCustomerIntroduction(pendingIntroduction))
                { detail = "소유 고객 소개 popup/callback 식별자 미확인"; return false; }
                if (pendingIntroduction.Popup.QaConfirmInvocationSerial - pendingIntroduction.InvocationSerial != 1 ||
                    PopupManager.IsShowPopup || pendingIntroduction.Popup.gameObject.activeInHierarchy)
                { detail = "소유 고객 소개 확인 callback 반환·카드 닫힘 관측 대기"; return false; }
                pendingIntroduction = offeredIntroduction = null;
            }
            if (noticeCloseView != null)
            {
                if (navigation == null || navigation.CheckActiveView("UIAttendance") ||
                    noticeCloseView.VisibleState != VisibleState.Disappeared)
                { detail = "출석 창 닫힘 완료 미확인"; return false; }
                noticeCloseView = null;
            }
            if (!TryPrepareOwnedFurnitureClose())
            { detail = "소유 가구 상점 종료 요청 또는 관찰 대기; " + FurnitureCloseStatus(); return false; }
            // A Pop removes the active-list entry before Hide completes.
            UIRestaurantAdmin admin;
            try { admin = One<UIRestaurantAdmin>(SceneManager.GetSceneByPath("Assets/Scenes/Stage1.unity")); }
            catch (Exception) { detail = "상점 화면 객체 미확인"; return false; }
            bool? shortcutOpen = mainCanvas == null ? (bool?)null : mainCanvas.IsRestaurantAdminOpenOrOpening;
            bool? adminDisappeared = admin == null ? (bool?)null : admin.VisibleState == VisibleState.Disappeared;
            bool? navigationSettled = navigation == null || shortcutOpen != false || adminDisappeared != true
                ? (bool?)null : navigation.ViewsVisibleStateCheck();
            if (!APOwnedViewReadiness.IsReady(shortcutOpen, adminDisappeared, navigationSettled))
            { detail = "가구 상점 또는 화면 전환 종료 미확인"; return false; }
            openedShop = false; shopTarget = null;
            // All potentially failing input and camera detachment occurs before
            // the caller is allowed to capture or replace a save slot.
            CancelCameraCandidate();
            RequireOwner();
            ReleaseOwnedInput();
            RequireOwner();
            ownedClosePrepared = true;
            detail = "소유 화면·입력 정리 준비 완료";
            return true;
        }
        public void CloseOwnedSession()
        {
            if (!ownedClosePrepared) throw new InvalidOperationException("Owned close preparation is unconfirmed.");
            RequireOwner();
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            if (experimentalActions && experimentalCameraUnresolved &&
                candidateCameraState?.Current != AP01CameraCandidateState.Status.CompletedSignalObserved)
                throw new InvalidOperationException("Experimental camera movement cleanup is unconfirmed.");
#endif
            if (pendingIntroduction != null || washHeld || (candidateRecipe != null && !candidateRecipe.CleanupObserved))
                throw new InvalidOperationException("Owned input, customer introduction or recipe cleanup changed after preparation.");
            // Releasing the owned session is intentionally the last operation.
            // A failure here remains a cleanup failure even if a slot was saved.
            closeExactOwnedSession();
        }
        internal JArray SlotWaitingSnapshot()
        {
            RequireOwner();
            if (washHeld || customers == null || UserInfo.CurrentStage != EStage.Stage1)
            {
                Debug.LogError("AP01_SLOT_WAITING_FAILED gate=context washHeld=" + washHeld +
                    " controllerPresent=" + (customers != null) + " stage1=" + (UserInfo.CurrentStage == EStage.Stage1));
                throw new InvalidOperationException("Slot waiting queue is not ready.");
            }
            var saved = UserInfo.GetWaitingPartySave(EStage.Stage1);
            var parties = customers.WaitingParties;
            var observedWaitCount = -1;
            // Persisted queue contains member IDs, not arrival/animation state. The complete
            // active-party, member-data and exact saved-ID checks below remain mandatory.
            if (saved == null || !saved.CanSave || parties == null || customers.Count != parties.Count)
            {
                Debug.LogError("AP01_SLOT_WAITING_FAILED gate=reservation_or_validation savedPresent=" + (saved != null) +
                    " canSave=" + (saved != null && saved.CanSave) + " protected=" + (saved != null && saved.IsProtected) +
                    " needsValidation=" + (saved != null && saved.NeedsValidation) + " partiesPresent=" + (parties != null) +
                    " partyCount=" + (parties == null ? -1 : parties.Count) + " count=" + customers.Count +
                    " waitCount=" + (observedWaitCount < 0 ? "NOT_QUERIED" : observedWaitCount.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                throw new InvalidOperationException("Waiting queue has a reservation or unvalidated party.");
            }
            // Preserve the original one-time getter observation after all preceding guards.
            // It can retire an invalid Party via IsActive, so recheck cardinality afterwards.
            observedWaitCount = customers.WaitCount;
            if (customers.Count != parties.Count)
            {
                Debug.LogError("AP01_SLOT_WAITING_FAILED gate=count_changed_during_readiness_observation" +
                    " partyCount=" + parties.Count + " count=" + customers.Count);
                throw new InvalidOperationException("Waiting queue changed during readiness observation.");
            }
            var actual = new JArray();
            foreach (var party in parties)
            {
                if (party == null || !party.IsActive)
                {
                    Debug.LogError("AP01_SLOT_WAITING_FAILED gate=party_inactive");
                    throw new InvalidOperationException("Waiting party is no longer active.");
                }
                var team = new JArray();
                foreach (var member in party.Members)
                {
                    var data = member.Customer == null ? null : member.Customer.NormalCustomerData;
                    if (data == null || string.IsNullOrEmpty(data.Id))
                    {
                        Debug.LogError("AP01_SLOT_WAITING_FAILED gate=member_data_missing");
                        throw new InvalidOperationException("Waiting customer data is missing.");
                    }
                    team.Add(data.Id);
                }
                actual.Add(team);
            }
            var expected = new JArray(saved.Teams.Select(team => new JArray(team)));
            if (!JToken.DeepEquals(actual, expected))
            {
                Debug.LogError("AP01_SLOT_WAITING_FAILED gate=runtime_saved_mismatch actualTeams=" + actual.Count + " savedTeams=" + expected.Count);
                throw new InvalidOperationException("Runtime and saved waiting queues differ.");
            }
            RequireOwner();
            Debug.Log("AP01_SLOT_WAITING_VALIDATED teamCount=" + actual.Count +
                " readyCount=" + observedWaitCount + " savedTeams=" + saved.Teams.Count + " canSave=" + saved.CanSave +
                " scope=persisted_member_ids_only_not_movement_or_scene_restore");
            return actual;
        }
        public void ReleaseOwnedInput()
        {
            if (!washHeld) return;
            RequireOwner();
            // Only the exact sink receiving this bridge's touch is released.
            // Latch before invocation: an exception may follow partial side effects.
            var sink = heldSink; heldSink = null; washHeld = false;
            if (sink != null) sink.TouchUpEvent();
        }
        private bool SinkReady(SinkKitchenUtensil sink)
        {
            var scene = SceneManager.GetSceneByPath("Assets/Scenes/Stage1.unity");
            return sink != null && scene.IsValid() && scene.isLoaded && sink.gameObject.scene == scene
                && kitchenSystem != null && kitchenSystem.GetSinkKitchenUtensil(ERestaurantFloorType.Floor1) == sink
                && sink.isActiveAndEnabled && sink.gameObject.activeInHierarchy && sink.Type == KitchenUtensilType.Sink
                && UserInfo.IsFloorValid(UserInfo.CurrentStage, ERestaurantFloorType.Floor1)
                && !sink.IsStaffWashing && sink.UseStaff == null;
        }
        private void RequireOwner() { if (!IsExactOwnedSession()) throw new InvalidOperationException("자동 플레이 소유권 또는 오프라인 조건이 해제되었습니다."); }
        private void RequireActionReady()
        {
            RequireOwner();
            if (Math.Abs(Time.timeScale - 1f) > 0.0001f)
                throw new InvalidOperationException("자동 행동을 실행할 수 없는 Editor 또는 시간 상태입니다.");
        }
        // The production call button remains usable while a marketer is equipped.
        // Read its exact serialized binding; do not infer readiness from staff absence
        // or select an unrelated child button. Missing/changed bindings fail closed.
        private bool CustomerCallInputReady()
        {
            var scene = SceneManager.GetSceneByPath("Assets/Scenes/Stage1.unity");
            if (!scene.IsValid() || !scene.isLoaded || mainCanvas == null || customerButton == null ||
                !customerButton.isActiveAndEnabled || !customerButton.gameObject.activeInHierarchy ||
                customerButton.gameObject.scene != scene || mainCanvas.gameObject.scene != scene ||
                (customerButton.transform != mainCanvas.transform && !customerButton.transform.IsChildOf(mainCanvas.transform)) ||
                CustomerCallFillReference == null || CustomerCallButtonReference == null ||
                !(CustomerCallFillReference.GetValue(customerButton) is FillAmountButton fill) ||
                !fill.isActiveAndEnabled || fill.gameObject.scene != scene ||
                (fill.transform != customerButton.transform && !fill.transform.IsChildOf(customerButton.transform)) ||
                !(CustomerCallButtonReference.GetValue(fill) is Button button) ||
                button.gameObject.scene != scene ||
                (button.transform != fill.transform && !button.transform.IsChildOf(fill.transform))) return false;
            return button.isActiveAndEnabled && button.gameObject.activeInHierarchy && button.IsInteractable();
        }
        private static bool HasStaff(EquipStaffType role) => UserInfo.GetEquipStaff(UserInfo.CurrentStage, ERestaurantFloorType.Floor1, role) != null;
        private static string DescribeFurniture(FurnitureData data) => data == null ? "unavailable"
            : data.Id + "/type=" + data.Type + "/floor=" + data.FloorType + "/currency=" + data.MoneyType
                + "/unlock=" + (data.UnlockData == null ? "unavailable" : data.UnlockData.UnlockType.ToString());
        private FurnitureData ResolveTarget()
        {
            string selected = AP01GrowthRoute.Target(goal.Id, UserInfo.IsGiveFurniture(UserInfo.CurrentStage, goal.Id),
                UserInfo.IsScoreValid(goal), id => UserInfo.IsGiveFurniture(UserInfo.CurrentStage, id));
            if (preparationRoute.TryGetValue(selected, out var prepared)) return prepared;
            if (selected == goal.Id) return goal;
            if (scorePrerequisite != null && selected == scorePrerequisite.Id) return scorePrerequisite;
            if (secondPrerequisite != null && selected == secondPrerequisite.Id) return secondPrerequisite;
            if (wallpaperPrerequisite != null && selected == wallpaperPrerequisite.Id) return wallpaperPrerequisite;
            throw new InvalidOperationException("Unsupported Stage1 growth target: " + selected);
        }
        private static bool IsRouteFurniture(FurnitureData data, string id, FurnitureType type, ERestaurantFloorType floor)
            => data != null && data.Id == id && data.Type == type && data.FloorType == floor
                && data.MoneyType == MoneyType.Gold && data.UnlockData != null;
        private static bool CanBuy(FurnitureData target) => target != null && target.UnlockData != null
            && UserInfo.IsFloorValid(UserInfo.CurrentStage, target.FloorType) && UserInfo.IsScoreValid(target)
            && (target.MoneyType == MoneyType.Gold ? UserInfo.IsMoneyValid(target) : target.MoneyType == MoneyType.Dia && UserInfo.IsDiaValid(target))
            && UnlockConditionManager.GetConditionEnabled(target.UnlockData);
#if PANDA_QA_EXPERIMENTAL_ACTIONS
        // Reuse the actual shop and placement route for the owned Stage1 floor.
        // Eligibility comes from the live catalog, scene bindings and game rules;
        // offering a candidate is not evidence that its purchase/effect completed.
        private void PopulatePaymentActions(APObservation state)
        {
            if (payments == null || !payments.CanAct || openedShop || washHeld || navigation == null || navigation.Count != 0 ||
                mainCanvas.IsRestaurantAdminOpenOrOpening || !navigation.ViewsVisibleStateCheck() || !UserInfo.IsFirstTutorialClear || UserInfo.IsTutorialStart) return;
            var catalog = FurnitureDataManager.Instance.GetFurnitureDataList();
            if (catalog == null || catalog.Count > 2048) return;
            var eligible = catalog.Where(x => x != null && !string.IsNullOrWhiteSpace(x.Id) && x.BuyPrice >= 0 && x.UnlockData != null &&
                !UserInfo.IsGiveFurniture(UserInfo.CurrentStage, x.Id) && UserInfo.IsFloorValid(UserInfo.CurrentStage, x.FloorType) && UserInfo.IsScoreValid(x) && UnlockConditionManager.GetConditionEnabled(x.UnlockData)).ToArray();
            int required = 0;
            bool goldNeed = payments.Allows("GOLD_EXCHANGE") && eligible.Any(x => x.FloorType == ERestaurantFloorType.Floor1 && x.MoneyType == MoneyType.Gold && x.BuyPrice > UserInfo.Money);
            if (goldNeed)
            {
                var exchange = PaymentProductCatalog.GoldExchanges[0];
                if (UserInfo.Dia - (long)exchange.DiamondCost >= payments.DiamondReserve)
                { Offer(state, APAction.ExchangeGold, exchange.Id); state.PaymentOptions[exchange.Id] = new APTestSpendOption(exchange.Id, "GOLD_EXCHANGE", "Dia", exchange.DiamondCost, exchange.Gold, "Current eligible Gold investment exceeds wallet; existing exchange rate"); }
                else required = Math.Max(required, checked(exchange.DiamondCost + payments.DiamondReserve));
            }
            if (payments.Allows("STAFF_GACHA") && StaffGachaPurchasePlanCalculator.TryGetPolicy(StaffGachaPurchaseType.Single, out int drawCost, out int drawCount))
            {
                var backend = Muks.BackEnd.BackendManager.ExistingInstance;
                if (UserInfo.Dia - (long)drawCost >= payments.DiamondReserve && backend != null && backend.CanStartStaffPurchase(StaffGachaPurchaseType.Single, out _))
                { const string id = "Single"; Offer(state, APAction.StaffDraw, id); state.PaymentOptions[id] = new APTestSpendOption(id, "STAFF_GACHA", "Dia", drawCost, drawCount, "Existing single staff draw cost, grade selection and duplicate reward rules"); }
                else if (backend != null && backend.StaffRuntime.Mode == StaffAccountRuntimeMode.Common && backend.CurrentGameDataSaveCoordinator != null && backend.CurrentGameDataSaveCoordinator.CanStartPurchase &&
                    Muks.BackEnd.StaffGachaPurchaseExecution.TryReadCandidates(backend.ReadStaffPurchaseCatalog(), backend.StaffRuntime.Snapshot, out _, out _)) required = required == 0 ? checked(drawCost + payments.DiamondReserve) : Math.Min(required, checked(drawCost + payments.DiamondReserve));
            }
            if (payments.Allows("VIP_FURNITURE"))
            {
                var vip = eligible.Where(x => x.FloorType == ERestaurantFloorType.Floor2 && x.MoneyType == MoneyType.Dia).OrderBy(x => x.BuyPrice).FirstOrDefault();
                if (vip != null && UserInfo.Dia < (long)vip.BuyPrice + payments.DiamondReserve) required = required == 0 ? checked(vip.BuyPrice + payments.DiamondReserve) : Math.Min(required, checked(vip.BuyPrice + payments.DiamondReserve));
            }
            var product = payments.SelectTopUp(required);
            if (product != null)
            { Offer(state, APAction.TestPurchase, product.Id); state.PaymentOptions[product.Id] = new APTestSpendOption(product.Id, "TEST_PURCHASE", "KRW_VIRTUAL", product.PriceKrw, product.Diamonds, "Enabled per-run budget; cheapest local package covering an eligible supported spend need"); }
        }
        private List<FurnitureData> ExperimentalFurnitureCandidates()
        {
            var results = new List<FurnitureData>();
            if (!IsExactOwnedSession() || UserInfo.CurrentStage != EStage.Stage1 || !UserInfo.IsFirstTutorialClear ||
                UserInfo.IsTutorialStart || Math.Abs(Time.timeScale - 1f) > 0.0001f ||
                !UserInfo.IsFloorValid(UserInfo.CurrentStage, ERestaurantFloorType.Floor1)) return results;
            var catalog = FurnitureDataManager.Instance.GetFurnitureDataList();
            if (catalog == null) return results;
            if (catalog.Count > 2048) throw new InvalidOperationException("Furniture catalog exceeds the bounded candidate contract.");
            var scene = SceneManager.GetSceneByPath("Assets/Scenes/Stage1.unity");
            if (!scene.IsValid() || !scene.isLoaded) return results;
            foreach (var floorType in new[] { ERestaurantFloorType.Floor1, ERestaurantFloorType.Floor2 })
            {
                if (floorType != ERestaurantFloorType.Floor1 && (payments == null || !payments.Allows("VIP_FURNITURE"))) continue;
                if (!UserInfo.IsFloorValid(UserInfo.CurrentStage, floorType)) continue;
                var groups = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<FurnitureGroup>(true))
                    .Where(group => group != null && group.FloorType == floorType).ToArray();
                if (groups.Length != 1) throw new InvalidOperationException("Owned furniture group is unavailable or ambiguous: " + floorType);
                var floor = groups[0];
                if (FloorFurnitureReference == null || FloorFurnitureReference.FieldType != typeof(Furniture[]) ||
                    !(FloorFurnitureReference.GetValue(floor) is Furniture[] placement) || placement.Length == 0 || placement.Length > 256)
                    throw new InvalidOperationException("Owned serialized placement bindings are unavailable: " + floorType);
                var supportedTypes = new HashSet<FurnitureType>(placement
                    .Where(item => item != null && item.gameObject.scene == scene && item.GetComponentInParent<FurnitureGroup>() == floor && (int)item.Type >= 0 && item.Type < FurnitureType.Length)
                    .Select(item => item.Type));
                foreach (var group in catalog.Where(item => item != null && !string.IsNullOrWhiteSpace(item.Id))
                    .GroupBy(item => item.Id, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
                {
                    if (group.Count() != 1) continue;
                    var item = group.Single();
                    if (!supportedTypes.Contains(item.Type) || item.FloorType != floorType || item.BuyPrice < 0 || item.UnlockData == null ||
                        (floorType == ERestaurantFloorType.Floor1 ? item.MoneyType != MoneyType.Gold : item.MoneyType != MoneyType.Dia) ||
                        (item.MoneyType == MoneyType.Dia && (payments == null || UserInfo.Dia - (long)item.BuyPrice < payments.DiamondReserve)) ||
                        item.Sprite == null || item.ThumbnailSprite == null || string.IsNullOrWhiteSpace(item.Name) ||
                        UserInfo.IsGiveFurniture(UserInfo.CurrentStage, item.Id) || !CanBuy(item)) continue;
                    if (item.Type <= FurnitureType.Table5 && !(item is TableFurnitureData)) continue;
                    var typedCatalog = FurnitureDataManager.Instance.GetFurnitureDataList(item.Type);
                    if (typedCatalog == null || typedCatalog.Count(entry => entry != null && entry.Id == item.Id) != 1 || !typedCatalog.Any(entry => ReferenceEquals(entry, item))) continue;
                    results.Add(item);
                }
            }
            return results;
        }
#if PANDA_QA_REPLAY_DIAGNOSTICS
        internal JArray CaptureDiagnosticFurnitureCandidates()
        {
            RequireOwner();
            return new JArray(ExperimentalFurnitureCandidates().Select(item => new JObject {
                ["id"] = item.Id, ["price"] = item.BuyPrice }));
        }
#endif
        private static APFurnitureOption FurnitureOption(FurnitureData item)
        {
            bool? newSet = null;
            var catalog = FurnitureDataManager.Instance.GetFurnitureDataList();
            if (!string.IsNullOrWhiteSpace(item.SetId) && catalog != null)
            {
                var sameSet = catalog.Where(other => other != null && !string.IsNullOrWhiteSpace(other.Id)
                    && string.Equals(other.SetId, item.SetId, StringComparison.Ordinal)).ToArray();
                if (sameSet.Length > 0 && sameSet.Select(other => other.Id).Distinct(StringComparer.Ordinal).Count() == sameSet.Length)
                    newSet = !sameSet.Any(other => UserInfo.IsGiveFurniture(UserInfo.CurrentStage, other.Id));
            }
            return new APFurnitureOption(item.Id, item.Name, item.SetId, item.BuyPrice, item.AddScore, newSet, item.MoneyType.ToString(), item.FloorType.ToString());
        }
#endif
        private static Button Clickable(RectTransform root)
        {
            if (root == null || !root.gameObject.activeInHierarchy) return null;
            var button = root.GetComponentInChildren<Button>(true);
            return button != null && button.gameObject.activeInHierarchy && button.interactable ? button : null;
        }
        private static Button RecipeClickable(RectTransform root)
        {
            if (root == null || !root.gameObject.activeInHierarchy || RecipeButtonReference == null) return null;
            var wrappers = root.GetComponents<UIButtonAndText>();
            if (wrappers.Length != 1 || !(RecipeButtonReference.GetValue(wrappers[0]) is Button button)) return null;
            if (button.transform != root && !button.transform.IsChildOf(root)) return null;
            return button.isActiveAndEnabled && button.gameObject.activeInHierarchy && button.IsInteractable() ? button : null;
        }
        // Stage1 has a second controller under Tutorial Canvas. Use only the
        // enabled controller owned by UIMainCanvas; ambiguous states fail closed.
        private static UIAddCutomerController OneActiveCustomerControl(Scene scene, UIMainCanvas canvas)
        {
            if (!scene.IsValid() || !scene.isLoaded || canvas == null || canvas.gameObject.scene != scene)
                throw new InvalidOperationException("Stage1 메인 UI 소유권을 확인할 수 없습니다.");
            var found = canvas.GetComponentsInChildren<UIAddCutomerController>(true)
                .Where(item => item != null && item.isActiveAndEnabled && item.gameObject.scene == scene).ToArray();
            if (found.Length != 1)
                throw new InvalidOperationException("Stage1 메인 UI의 활성 손님 호출 컨트롤러 개수=" + found.Length);
            return found[0];
        }
        private static T One<T>(Scene scene) where T : Component
        {
            if (!scene.IsValid() || !scene.isLoaded) throw new InvalidOperationException("Stage1이 로드되지 않았습니다.");
            var found = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();
            if (found.Length != 1) throw new InvalidOperationException(typeof(T).Name + " 개수=" + found.Length);
            return found[0];
        }
        private static void Offer(APObservation state, APAction action, string target)
        {
            if (!state.Targets.TryGetValue(action, out var targets))
            { targets = new List<string>(); state.Targets.Add(action, targets); state.Available.Add(action); }
            targets.Add(target);
        }
    }
}
#endif
