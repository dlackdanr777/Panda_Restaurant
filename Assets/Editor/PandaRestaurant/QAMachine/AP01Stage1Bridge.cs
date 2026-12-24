#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Muks.MobileUI;
using System.Reflection;

namespace PandaRestaurant.Editor.QAMachine.AutoPlay
{
    // Production gameplay calls on the original Stage1 scene. This bridge is not
    // an owner: it cannot claim an existing manual session, start Play or decide
    // how a user workspace is restored. Until the explicit AP owner exists, no
    // production UI offers a path to construct or run it.
    internal sealed class AP01Stage1Bridge : IAPOwnedGameBridge
    {
        internal const string OwnedSessionKey = "Panda.AP01.OwnedSessionId";
        private readonly string sessionId;
        private readonly CustomerPartyOwnedMemory memory;
        private readonly Action closeExactOwnedSession;
        private readonly FurnitureData goal;
        private readonly double startedPlay, startedProcessing;
        private readonly Dictionary<string, TableData> tables = new Dictionary<string, TableData>();
        private readonly Dictionary<string, DropCoinArea> coins = new Dictionary<string, DropCoinArea>();
        private CustomerController customers;
        private TableManager tableManager;
        private UIAddCutomerController customerButton;
        private UIMainCanvas mainCanvas;
        private UIFurniture shop;
        private MobileUINavigation navigation;
        private bool openedShop;
        private double nextCall;

        internal AP01Stage1Bridge(string id, CustomerPartyOwnedMemory owner, Action close, string goalId)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("실행 소유 ID가 필요합니다.");
            sessionId = id; memory = owner ?? throw new ArgumentNullException(nameof(owner));
            closeExactOwnedSession = close ?? throw new ArgumentNullException(nameof(close));
            if (!IsExactOwnedSession()) throw new InvalidOperationException("AP가 소유한 안전한 원본 Stage1 세션이 아닙니다.");
            var scene = SceneManager.GetSceneByPath(CustomerPartyStage1Preview.ScenePath);
            customers = One<CustomerController>(scene);
            tableManager = One<TableManager>(scene);
            customerButton = One<UIAddCutomerController>(scene);
            mainCanvas = One<UIMainCanvas>(scene);
            shop = One<UIFurniture>(scene);
            navigation = mainCanvas.GetComponent<MobileUINavigation>();
            goal = FurnitureDataManager.Instance.GetFurnitureData(goalId);
            if (navigation == null || goal == null || goal.FloorType != ERestaurantFloorType.Floor1
                || goal.MoneyType != MoneyType.Gold || goal.UnlockData == null)
                throw new InvalidOperationException("일반층 Gold 목표 가구 또는 상점 탐색이 준비되지 않았습니다.");
            startedPlay = Time.timeAsDouble; startedProcessing = EditorApplication.timeSinceStartup;
        }

        public bool IsExactOwnedSession()
        {
            if (!CustomerPartyManualPlayBootstrap.HasExactApFenceOwner(sessionId)
                || SessionState.GetBool(AP01OwnedStage1Session.StopKey, false)) return false;
            return IsSameSessionForStop()
                && QAExecutionSafety.TryGetMemorySession(out var current, out _)
                && ReferenceEquals(current, memory);
        }

        // This only identifies the original memory session; it never permits a
        // new action. It lets a user stop that session if its safety fence is lost.
        internal bool IsSameSessionForStop()
        {
            if (!AP01OwnedStage1Session.HasExactBootstrap(sessionId)
                || !string.Equals(memory.SessionNonce, sessionId, StringComparison.Ordinal)
                || !EditorApplication.isPlaying || !CustomerPartyManualPlayBootstrap.Active) return false;
            var field = typeof(CustomerPartyStage1Preview).GetField("memory", BindingFlags.Static | BindingFlags.NonPublic);
            return field != null && ReferenceEquals(field.GetValue(null), memory);
        }

        public APObservation Observe()
        {
            RequireActionReady();
            if (customers == null || tableManager == null || customerButton == null)
                throw new InvalidOperationException("원본 Stage1 행동 대상이 사라졌습니다.");
            var state = new APObservation { PlaySeconds = Time.timeAsDouble - startedPlay,
                ProcessingSeconds = EditorApplication.timeSinceStartup - startedProcessing,
                Gold = UserInfo.Money, Diamonds = UserInfo.Dia, Score = UserInfo.Score,
                WaitingPeople = customers.WaitingPersonCount, LifetimeIncome = UserInfo.TotalAddMoney,
                GoalOwned = UserInfo.IsGiveFurniture(UserInfo.CurrentStage, goal.Id), TargetName = goal.Name };
            var equipped = UserInfo.GetEquipFurniture(UserInfo.CurrentStage, ERestaurantFloorType.Floor1, goal.Type);
            state.GoalEquipped = equipped != null && equipped.Id == goal.Id;
            tables.Clear(); coins.Clear();
            bool inShop = openedShop && mainCanvas.IsRestaurantAdminOpenOrOpening;
            if (inShop)
            {
                state.VisibleProgress = "목표 가구 상점 진행 중; 선택=" + (shop.SelectedData == null ? "미선택" : shop.SelectedData.Id);
                // Let navigation/tween completion happen before another UI event.
                if (!navigation.ViewsVisibleStateCheck()) return state;
                if (shop.gameObject.activeInHierarchy && shop.VisibleState == VisibleState.Appeared)
                {
                    if (shop.SelectedData == null || shop.SelectedData.Id != goal.Id)
                        Offer(state, APAction.SelectGoal, goal.Id);
                    else if (state.GoalOwned == false && Clickable(shop.BuyButtonRect) != null)
                        Offer(state, APAction.BuyGoal, goal.Id);
                    else if (state.GoalOwned == true && state.GoalEquipped == false && Clickable(shop.EquipButtonRect) != null)
                        Offer(state, APAction.EquipGoal, goal.Id);
                    else if (state.GoalEquipped == true)
                        Offer(state, APAction.CloseGoalShop, "UIFurniture");
                }
                else if (state.GoalEquipped == true && navigation.CheckActiveView("RestaurantAdminUI"))
                    Offer(state, APAction.CloseGoalShop, "RestaurantAdminUI");
                return state;
            }
            if (openedShop && !mainCanvas.IsRestaurantAdminOpenOrOpening) openedShop = false;
            if (!openedShop && !mainCanvas.IsRestaurantAdminOpenOrOpening && navigation.ViewsVisibleStateCheck()
                && ((state.GoalOwned == false && UserInfo.IsScoreValid(goal) && UserInfo.IsMoneyValid(goal)
                    && UnlockConditionManager.GetConditionEnabled(goal.UnlockData))
                    || (state.GoalOwned == true && state.GoalEquipped == false)))
                Offer(state, APAction.OpenGoalShop, goal.Id);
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
                + string.Join(", ", tables.Select(x => x.Key + "=" + x.Value.TableState))
                + "; 수거 가능=" + coins.Count;
            if (!HasStaff(EquipStaffType.Manager) && customers.FirstReadyParty != null && tableManager.GetTableType(ERestaurantFloorType.Floor1, ETableState.Empty) != null)
                Offer(state, APAction.Guide, "Floor1/first-ready-party");
            if (!HasStaff(EquipStaffType.Marketer) && !CustomerController.IsMaxCount && customerButton.gameObject.activeInHierarchy
                && EditorApplication.timeSinceStartup >= nextCall)
                Offer(state, APAction.Call, "Floor1/customer-call");
            return state;
        }

        public bool Dispatch(APDecision decision, out string detail)
        {
            RequireActionReady();
            if (decision == null || string.IsNullOrEmpty(decision.TargetId)) throw new ArgumentException("행동 대상 누락");
            detail = "생산 코드 명령; 물리 포인터·터치 검증 아님";
            switch (decision.Action)
            {
                case APAction.OpenGoalShop:
                    if (decision.TargetId != goal.Id || openedShop || mainCanvas.IsRestaurantAdminOpenOrOpening || !navigation.ViewsVisibleStateCheck()) return false;
                    var shortcut = typeof(UIMainCanvas).GetMethod("ShowFurnitureShortcut", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (shortcut == null) throw new MissingMethodException("UIMainCanvas.ShowFurnitureShortcut");
                    shortcut.Invoke(mainCanvas, new object[] { goal.Type });
                    openedShop = mainCanvas.IsRestaurantAdminOpenOrOpening;
                    detail = "생산 상점 바로가기 명령; 상점 표시 완료는 별도 관찰";
                    return openedShop;
                case APAction.SelectGoal:
                    if (decision.TargetId != goal.Id || !openedShop || !shop.gameObject.activeInHierarchy || shop.VisibleState != VisibleState.Appeared) return false;
                    detail = "생산 상점 상품 선택 명령; 물리 포인터 입력 아님";
                    return shop.TrySelectFurniture(goal.Id) && shop.SelectedData != null && shop.SelectedData.Id == goal.Id;
                case APAction.BuyGoal:
                case APAction.EquipGoal:
                    if (decision.TargetId != goal.Id || !openedShop || shop.SelectedData == null || shop.SelectedData.Id != goal.Id) return false;
                    Button button = Clickable(decision.Action == APAction.BuyGoal ? shop.BuyButtonRect : shop.EquipButtonRect);
                    if (button == null) return false;
                    button.onClick.Invoke();
                    detail = "상점 Button.onClick 이벤트 전달; 소유·배치·차감은 별도 관찰, 물리 포인터 입력 아님";
                    return true;
                case APAction.CloseGoalShop:
                    if (!openedShop || !navigation.ViewsVisibleStateCheck()) return false;
                    if (decision.TargetId == "UIFurniture" && navigation.CheckActiveView("UIFurniture")) navigation.Pop("UIFurniture");
                    else if (decision.TargetId == "RestaurantAdminUI" && navigation.CheckActiveView("RestaurantAdminUI")) navigation.Pop("RestaurantAdminUI");
                    else return false;
                    detail = "상점 탐색 닫기 명령; 닫힘 완료는 별도 관찰"; return true;
                case APAction.Call:
                    if (decision.TargetId != "Floor1/customer-call" || HasStaff(EquipStaffType.Marketer) || CustomerController.IsMaxCount || !customerButton.gameObject.activeInHierarchy) return false;
                    int before = customers.TabCount;
                    customerButton.OnAddCustomerButtonClicked(false);
                    nextCall = EditorApplication.timeSinceStartup + 0.5;
                    detail += "; callCounter=" + before + "→" + customers.TabCount + "; 생성 완료는 별도 관찰";
                    return true;
                case APAction.Guide:
                    return decision.TargetId == "Floor1/first-ready-party" && !HasStaff(EquipStaffType.Manager) && customers.FirstReadyParty != null
                        && tableManager.OnCustomerGuideEvent(ERestaurantFloorType.Floor1);
                case APAction.Order:
                    if (HasStaff(EquipStaffType.Waiter) || !tables.TryGetValue(decision.TargetId, out var orderTable) || orderTable == null || !tableManager.HasPendingOrder(orderTable)) return false;
                    tableManager.OnCustomerOrder(orderTable);
                    return !tableManager.HasPendingOrder(orderTable);
                case APAction.Serve:
                    if (HasStaff(EquipStaffType.Waiter) || !tables.TryGetValue(decision.TargetId, out var serveTable) || serveTable == null) return false;
                    var order = tableManager.GetReadyServingOrder(serveTable);
                    return order != null && tableManager.TryDeliverFood(order, null);
                case APAction.Clean:
                    if (HasStaff(EquipStaffType.Cleaner) || !tables.TryGetValue(decision.TargetId, out var cleanTable) || cleanTable == null
                        || cleanTable.TableFurniture == null || !cleanTable.TableFurniture.CanClean) return false;
                    cleanTable.TableFurniture.OnCleanAction();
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

        public void CloseOwnedSession() { RequireOwner(); closeExactOwnedSession(); }
        private void RequireOwner() { if (!IsExactOwnedSession()) throw new InvalidOperationException("자동 플레이 소유권 또는 오프라인 조건이 해제되었습니다."); }
        private void RequireActionReady()
        {
            RequireOwner();
            if (EditorApplication.isPaused || Math.Abs(Time.timeScale - 1f) > 0.0001f || !QAExecutionSafety.CanRun(true, out _))
                throw new InvalidOperationException("자동 행동을 실행할 수 없는 Editor 또는 시간 상태입니다.");
        }
        private static bool HasStaff(EquipStaffType role) => UserInfo.GetEquipStaff(UserInfo.CurrentStage, ERestaurantFloorType.Floor1, role) != null;
        private static Button Clickable(RectTransform root)
        {
            if (root == null || !root.gameObject.activeInHierarchy) return null;
            var button = root.GetComponentInChildren<Button>(true);
            return button != null && button.gameObject.activeInHierarchy && button.interactable ? button : null;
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
