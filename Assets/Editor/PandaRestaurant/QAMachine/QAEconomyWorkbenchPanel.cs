#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine
{
    // Form editor for the existing model contract. Every calculation goes through ModelController.
    public sealed partial class QAEconomyWorkbenchPanel
    {
        const string OutputRoot = "Logs/QAMachineDevelopment/Expansion/05_Economy/05I_ScenarioWorkbench";
        QAEconomySnapshot snapshot;
        QAEconomyModelPlan plan;
        QAEconomyModelReadiness readiness;
        QAEconomyModelStore store;
        QAEconomyComparisonResult comparison;
        readonly Dictionary<string, string> text = new Dictionary<string, string>(), invalid = new Dictionary<string, string>(), amountReasons = new Dictionary<string, string>();
        readonly HashSet<string> pendingAmounts = new HashSet<string>(StringComparer.Ordinal);
        string root, notice, scenarioPath, snapshotPath, resultA, resultB, comparisonDirectory;
        string newName = "새 경제 실험", newDescription = "", newCurrency = "", newAmount = "", newReason = "", newInputName = "사용자 명시 수입";
        string selectedVariables = "";
        bool dirty, showSelection = true, showStart, showIncome, showPurchases, showPeriod, showChanges, showDetails, showNewInput, showComparison = true, showComparisonVariables, showComparisonDetails;
        GUIStyle wrap;

        public void Draw(string projectRoot, GUIStyle wrapStyle, QAEconomySnapshot inputSnapshot, QAEconomyScenario draft)
        {
            root = projectRoot; wrap = wrapStyle;
            EditorGUILayout.LabelField("시나리오 실험·비교", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("원천을 보존한 별도 실험입니다. 모델 시간·명시 사건만 계산하며 실제 프로필·Skip·서버 저장을 호출하지 않습니다. 계산 완료는 경제 적정성 승인이 아닙니다.", MessageType.Info);
            DrawHeader();
            showSelection = EditorGUILayout.Foldout(showSelection, "1. 원천·기존 모델 선택 / 새 실험·복제", true);
            if (showSelection) DrawSelection(inputSnapshot, draft);
            if (plan != null && snapshot != null)
            {
                using (new EditorGUI.DisabledScope(QAEconomyModelController.IsRunning))
                {
                    EditorGUI.BeginChangeCheck();
                    plan.Name = EditorGUILayout.TextField("실험 이름", plan.Name ?? "");
                    if (plan.Experiment != null)
                    {
                        plan.Experiment.Description = EditorGUILayout.TextField("설명", plan.Experiment.Description ?? "");
                        plan.Experiment.Objective = EditorGUILayout.TextField("실험 목적", plan.Experiment.Objective ?? "");
                    }
                    if (EditorGUI.EndChangeCheck()) Edited();
                    Label("선택 입력", snapshot.SnapshotId + " / " + (plan.Experiment?.HistoricalSnapshot == true ? "명시적 과거 조건" : "현행 원천 대응"));
                    if (snapshot.Currencies.Any(x => (x.Id ?? "").IndexOf("Cash", StringComparison.OrdinalIgnoreCase) >= 0)) EditorGUILayout.HelpBox("Cash는 합성 계산 단위입니다. 실제 원화 지출·검증된 결제 상품으로 해석하지 않습니다.", MessageType.Warning);
                    Label("저장 상태", dirty ? "편집 중 · 새 버전 저장 필요" : "저장/고정된 선택값");
                    DrawPolicyEditor();
                    if(plan.CoreGrowth != null)
                    {
                        Label("06C 원천 성장 규칙", plan.CoreGrowth.RuleId + " / " + plan.CoreGrowth.RulesHash);
                        Label("정산·성장 계약", "예정은 입금 아님 → 수거 확정 1회. 별도 팁 미수거. 구매는 소유 점수 재합산 → 다음 TABLE01_02 자격; 장착·수입 증가 없음.");
                        Label("생산 관찰", QAEconomyCoreGrowthLink.SelectionStatus(snapshot,plan));
                        if(GUILayout.Button("저장 생산 관찰 연결 · 실행 없음")) Try(() =>
                        {
                            string path=EditorUtility.OpenFilePanel("06C core-function-economy.json 선택",Path.Combine(root,"Logs/QAMachineRuns"),"json");
                            if(string.IsNullOrEmpty(path))return;
                            notice=QAEconomyCoreGrowthLink.TryLink(root,new QAEconomyExperimentCandidate{Snapshot=snapshot,Plan=plan},QAEconomyCoreGrowthLink.ReadSaved(root,path));
                            dirty=true;readiness=null;
                        });
                    }
                    showStart = EditorGUILayout.Foldout(showStart, "2. 시작 잔액·보유·해금", true);
                    if (showStart) DrawStart();
                    showIncome = EditorGUILayout.Foldout(showIncome, "3. 명시 수입·반복 가정", true);
                    if (showIncome) DrawEvents(true);
                    showPurchases = EditorGUILayout.Foldout(showPurchases, "4. 구매·해금 사건", true);
                    if (showPurchases) DrawEvents(false);
                    showPeriod = EditorGUILayout.Foldout(showPeriod, "5. 기간·목표", true);
                    if (showPeriod) DrawPeriod();
                    showNewInput = EditorGUILayout.Foldout(showNewInput, "금액 입력 추가 · 명시적 사용자 가정", true);
                    if (showNewInput) DrawNewInput();
                    showChanges = EditorGUILayout.Foldout(showChanges, "원천 / 실험 변경 목록·이유·되돌리기", true);
                    if (showChanges) DrawChanges();
                    if (GUILayout.Button("실험·스냅샷 새 버전 저장")) Try(Save);
                }
            }
            if (!string.IsNullOrEmpty(notice)) EditorGUILayout.HelpBox(notice, MessageType.Info);
            foreach (var item in invalid) EditorGUILayout.HelpBox(item.Value, MessageType.Warning);
            if (pendingAmounts.Count > 0) EditorGUILayout.HelpBox("변경 금액은 이유를 입력하고 ‘변경 적용’을 눌러야 계산·저장에 반영됩니다.", MessageType.Warning);
            DrawResult();
            DrawPolicySavedResults();
            DrawComparison();
        }
        void DrawHeader()
        {
            Label("경제 계산 현재 상태", QAEconomyModelController.IsRunning ? "진행 중" : "현재 실행 없음 · 마지막 결과는 아래에 표시");
            if (QAEconomyModelController.IsRunning) Label("현재 경제 실행 ID", QAEconomyModelController.Result?.RunId ?? "미수집");
            Label("선택 시나리오", plan?.Name ?? "없음 · 아래에서 예시 또는 기존 모델을 선택하세요.");
            Label("입력 준비", readiness == null ? "현재 편집본 미확인" : readiness.CanRun ? "실험 계산 준비 완료 · 출시 승인과 별도" : "필수 입력 보완 필요");
            if (readiness != null && !readiness.CanRun)
                foreach (var issue in readiness.Issues.Take(8)) Label(issue.Field, issue.Message);
            bool have = snapshot != null && plan != null;
            bool other = QAMachineController.IsRunning || QAEconomyCenterController.IsRunning || QAUiCenterController.IsRunning;
            using (new EditorGUI.DisabledScope(!have || QAEconomyModelController.IsRunning || Pending))
                if (GUILayout.Button("입력 확인")) Try(Validate);
            using (new EditorGUI.DisabledScope(!have || QAEconomyModelController.IsRunning || other || Pending))
                if (GUILayout.Button("선택 실험 계산 · 순수 모델")) Try(() =>
                {
                    RequireNoPending(); EnsureStore();
                    QAEconomyModelController.Start(root, store.OutputDirectory, snapshot, plan, "UserButton");
                    readiness = QAEconomyModelController.Result?.Readiness;
                    notice = "실행 입력을 깊은 복사해 고정했습니다. 이후 편집은 이번 실행에 섞이지 않습니다.";
                });
            using (new EditorGUI.DisabledScope(!QAEconomyModelController.IsRunning))
                if (GUILayout.Button("계산 중단 (Esc)")) QAEconomyModelController.Stop();
            if (other) EditorGUILayout.HelpBox("다른 QA 실행이 끝난 뒤 계산할 수 있습니다.", MessageType.Warning);
            if (QAEconomyModelController.IsRunning) Label("계산 진행", "처리 " + QAEconomyModelController.Result.Counts.Attempted + "건 · 실제 기간만큼 기다리지 않음");
            if (!string.IsNullOrEmpty(QAEconomyModelController.Error)) EditorGUILayout.HelpBox(QAEconomyModelController.Error, MessageType.Warning);
        }
        void DrawSelection(QAEconomySnapshot inputSnapshot, QAEconomyScenario draft)
        {
            using (new EditorGUI.DisabledScope(QAEconomyModelController.IsRunning))
            {
                DrawPolicySelection();
                if (GUILayout.Button("06C 원천 정산·구매·성장 예시 선택")) Try(() =>
                { var candidate = QAEconomyCoreGrowth.Create(root); Select(candidate.Snapshot, candidate.Plan); var observed = QACoreFunctionEconomyScenarios.LastBundle; string link = QAEconomyCoreGrowthLink.TryLink(root,candidate,observed == null ? null : Newtonsoft.Json.Linq.JObject.FromObject(observed)); notice = "FOOD01 산식 → 예정/수거 → TABLE01_01 구매/평점 → TABLE01_02 자격. " + link + ". 생산 관찰은 자동 실행하지 않습니다."; });
                newName = EditorGUILayout.TextField("생성/복제 이름", newName);
                newDescription = EditorGUILayout.TextField("생성/복제 설명", newDescription);
                if (GUILayout.Button("초기 흐름 실험 예시 선택 · 05C/D 근거")) Try(() =>
                { var candidate = QAEconomyExperiments.CreateEarlyExample(root); Select(candidate.Snapshot, candidate.Plan); notice = "시작 시점·이미 반영한 지급·명시 구매 순서·모델 시각을 아래 그룹에서 확인하세요. 실제 유저 평균 성장 예측이 아닙니다."; });
                if (GUILayout.Button("도구 연결용 작은 실험 예시 선택")) Try(() =>
                { var candidate = QAEconomyExperiments.CreateSyntheticExample(); Select(candidate.Snapshot, candidate.Plan); notice = "독립 도구 확인을 위한 합성 조건입니다. 실제 가격 권고가 아닙니다."; });
                using (new EditorGUI.DisabledScope(inputSnapshot == null))
                    if (GUILayout.Button("선택 원천 스냅샷으로 새 실험")) Try(() =>
                    {
                        var sourcePlan = draft == null ? QAEconomyModelExamples.CreateReferencePlan(inputSnapshot) : QAEconomyModelExamples.CreateBaselinePlan(inputSnapshot, draft);
                        Select(QAEconomyModelEngine.Copy(inputSnapshot), QAEconomyExperiments.Create(inputSnapshot, sourcePlan, newName, newDescription));
                    });
                if (GUILayout.Button("고정 스냅샷 불러오기")) Try(() =>
                {
                    string path = EditorUtility.OpenFilePanel("경제 스냅샷 선택", EconomyDirectory, "json"); if (string.IsNullOrEmpty(path)) return;
                    EnsureStore(); snapshot = store.LoadSnapshot(path); snapshotPath = path; readiness = null; dirty = true;
                    notice = "선택한 고정 스냅샷을 유지합니다. 기존 모델 참조와 다르면 입력 확인에서 차단합니다.";
                });
                if (GUILayout.Button("저장 모델/실험 불러오기")) Try(() =>
                {
                    string path = EditorUtility.OpenFilePanel("저장 경제 모델 선택", EconomyDirectory, "json"); if (string.IsNullOrEmpty(path)) return;
                    EnsureStore(); var loaded = store.LoadPlan(path);
                    if (loaded.Purpose != "EXPERIMENT")
                    {
                        if (snapshot == null) throw new InvalidOperationException("연결된 스냅샷을 먼저 선택하세요.");
                        loaded = QAEconomyExperiments.Create(snapshot, loaded, newName, newDescription);
                    }
                    plan = loaded; scenarioPath = path; ClearBuffers(); readiness = null; dirty = false;
                    notice = "원본 파일은 보존합니다. 연결된 스냅샷과 입력 확인 후 계산하세요.";
                });
                using (new EditorGUI.DisabledScope(plan == null))
                    if (GUILayout.Button("현재 실험을 새 ID로 복제")) Try(() =>
                    {
                        RequireNoPending(); plan = QAEconomyExperiments.Duplicate(plan, newName, newDescription);
                        scenarioPath = null; ClearBuffers(); Edited(); notice = "새 ID의 독립 실험으로 복제했습니다. 기준안과 과거 버전은 보존됩니다.";
                    });
                if (plan?.Experiment != null)
                {
                    EditorGUI.BeginChangeCheck();
                    plan.Experiment.HistoricalSnapshot = EditorGUILayout.Toggle("고정 과거 조건 실험", plan.Experiment.HistoricalSnapshot);
                    if (EditorGUI.EndChangeCheck()) Edited();
                }
            }
        }
        void DrawStart()
        {
            EditorGUILayout.HelpBox("이미 포함된 지급과 이후 수입을 분리합니다. 시작 잔액만 바꾸면 보유·해금은 유지됩니다. 포함된 튜토리얼 지급을 수입 사건에 다시 넣지 마세요.", MessageType.Info);
            foreach (var balance in plan.Starts.ToArray())
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                Label("시작 통화", CurrencyLabel(balance.CurrencyId));
                balance.InputId = InputChoice("시작 잔액 입력", balance.InputId, balance.CurrencyId);
                DrawAmount(balance.InputId);
                if (GUILayout.Button("이 시작 통화 제외")) { plan.Starts.Remove(balance); ForgetUnreferencedAmounts(); Edited(); }
                EditorGUILayout.EndVertical();
            }
            newCurrency = CurrencyChoice("추가 통화", newCurrency);
            if (GUILayout.Button("시작 통화 추가")) Try(() =>
            {
                if (string.IsNullOrEmpty(newCurrency)) throw new InvalidOperationException("통화를 선택하세요.");
                if (plan.Starts.Any(x => x.CurrencyId == newCurrency)) throw new InvalidOperationException("이미 시작 잔액이 있는 통화입니다.");
                plan.Starts.Add(new QAEconomyModelBalance { CurrencyId = newCurrency }); Edited();
            });
            EditLines("처음 보유한 상품 ID · 줄마다 하나", "owned", plan.InitialOwned);
            Label("시작 보유 계약", "선언한 ID마다 1개입니다. 수량 반복 지급은 이후 명시 사건으로 구분합니다.");
            EditLines("처음 해금된 항목 ID · 줄마다 하나", "unlocks", plan.InitialUnlocks);
            Label("이미 반영된 지급·사건", string.Join(" / ", plan.IncludedEventIds));
        }
        void DrawEvents(bool income)
        {
            if (income) EditorGUILayout.HelpBox(plan.CoreGrowth == null ? "금액·횟수·간격은 명시적 가정입니다. 반복 수입은 구매 효과를 수입에 반영하지 않는 고정 수입 가정이며 실제 생산 산식 검증이 아닙니다." : "06C의 예정/수거 사건은 같은 FOOD01 기본 가격 입력에서 정산 산식을 계산합니다. 예정은 delta 0, 수거만 Gold 확정. 기본 가격 override는 가정 산식 입력이며 원본 가격을 바꾸지 않습니다. 반복 주문은 미지원입니다.", MessageType.Info);
            var events = plan.Events.Where(x => (x.Kind == "Income" || x.Kind == "PlannedIncome") == income).ToArray();
            foreach (var e in events)
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                Label("사건", e.Id);
                EditorGUI.BeginChangeCheck();
                if (!income) e.Kind = Choice("사건 종류", e.Kind, new[] { "Purchase", "Unlock" }, new[] { "구매", "해금" });
                e.CurrencyId = CurrencyChoice("통화", e.CurrencyId);
                e.Time = DecimalField("발생 모델 시각", "event." + e.Id + ".time", e.Time, false);
                e.Order = IntField("같은 시각의 처리 순서", "event." + e.Id + ".order", e.Order, false);
                e.RepeatCount = IntField("반복 횟수", "event." + e.Id + ".repeat", e.RepeatCount, false) ?? e.RepeatCount;
                e.RepeatInterval = DecimalField("반복 간격 · 모델 시간", "event." + e.Id + ".interval", e.RepeatInterval, e.RepeatCount == 1);
                if (!income)
                {
                    e.OwnedId = EditorGUILayout.TextField("획득 상품 ID", e.OwnedId ?? "");
                    e.UnlockId = OptionalTextField("해금 대상 ID", e.UnlockId);
                    e.Repurchasable = EditorGUILayout.Toggle("반복 구매 허용", e.Repurchasable);
                    e.AllowFree = EditorGUILayout.Toggle("무료 사건 허용 · 명시적 0 필요", e.AllowFree);
                    EditLines("필요 보유 ID · 줄마다 하나", "required-owned." + e.Id, e.RequiresOwned);
                    EditLines("필요 해금 ID · 줄마다 하나", "required-unlock." + e.Id, e.RequiresUnlock);
                }
                if (EditorGUI.EndChangeCheck()) Edited();
                e.AmountInputId = InputChoice(income ? "수입 입력" : "가격/지출 입력", e.AmountInputId, e.CurrencyId);
                DrawAmount(e.AmountInputId);
                if (GUILayout.Button("이 사건 삭제"))
                {
                    plan.Events.Remove(e);
                    foreach (string key in text.Keys.Where(x => x.StartsWith("event." + e.Id + ".", StringComparison.Ordinal)).ToArray()) { text.Remove(key); invalid.Remove(key); }
                    text.Remove("required-owned." + e.Id); text.Remove("required-unlock." + e.Id); ForgetUnreferencedAmounts(); Edited();
                }
                EditorGUILayout.EndVertical();
            }
            if (GUILayout.Button(income ? "명시 수입 사건 추가" : "구매·해금 사건 추가"))
            {
                plan.Events.Add(new QAEconomyModelEvent { Id = "experiment-event-" + Guid.NewGuid().ToString("N").Substring(0, 8),
                    Scope = "ExplicitExperiment", Kind = income ? "Income" : "Purchase", RepeatCount = 1 });
                Edited();
            }
            EditLines("행동·수입 가정 · 줄마다 하나", "assumptions", plan.Assumptions);
        }
        void DrawPeriod()
        {
            EditorGUI.BeginChangeCheck();
            plan.StartTime = DecimalField("시작 모델 시각", "period.start", plan.StartTime, false);
            plan.EndTime = DecimalField("종료 모델 시각", "period.end", plan.EndTime, false);
            plan.MaxEvents = IntField("최대 처리 사건 · 1~1,000", "period.limit", plan.MaxEvents, false) ?? plan.MaxEvents;
            plan.MaxWallTimeSeconds = DecimalField("계산 실행 제한 초 · 최대 10", "period.wall", plan.MaxWallTimeSeconds, false) ?? plan.MaxWallTimeSeconds;
            if (EditorGUI.EndChangeCheck()) Edited();
            Label("시간 의미", "모델 시간(ModelSecond), 시작·종료 포함. 실제 일수·플레이 분 환산 없음. 난수 시드 미사용.");
            foreach (var goal in plan.Goals.ToArray())
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUI.BeginChangeCheck();
                goal.Id = EditorGUILayout.TextField("목표 이름/ID", goal.Id ?? "");
                goal.Kind = Choice("목표 종류", goal.Kind, plan.CoreGrowth == null ? new[] { "Balance", "Owned", "Unlocked" } : new[] { "Balance", "Owned", "Unlocked", "PurchaseEligible" }, plan.CoreGrowth == null ? new[] { "잔액 확보", "상품 보유", "해금 완료" } : new[] { "잔액 확보", "상품 보유", "해금 완료", "다음 구매 자격" });
                if (goal.Kind == "Balance") { goal.CurrencyId = CurrencyChoice("목표 통화", goal.CurrencyId); goal.AmountInputId = InputChoice("목표 잔액 입력", goal.AmountInputId, goal.CurrencyId); }
                else goal.TargetId = EditorGUILayout.TextField("목표 대상 ID", goal.TargetId ?? "");
                if (EditorGUI.EndChangeCheck()) Edited();
                if (goal.Kind == "Balance") DrawAmount(goal.AmountInputId);
                if (GUILayout.Button("이 목표 삭제")) { plan.Goals.Remove(goal); ForgetUnreferencedAmounts(); Edited(); }
                EditorGUILayout.EndVertical();
            }
            if (GUILayout.Button("목표 추가")) { plan.Goals.Add(new QAEconomyModelGoal { Id = "goal-" + Guid.NewGuid().ToString("N").Substring(0, 8), Kind = "Owned" }); Edited(); }
        }
        void DrawNewInput()
        {
            newInputName = EditorGUILayout.TextField("입력 이름", newInputName);
            newCurrency = CurrencyChoice("통화", newCurrency);
            newAmount = EditorGUILayout.TextField("명시 금액", newAmount);
            newReason = EditorGUILayout.TextField("값·반복 행동의 근거/가정", newReason);
            if (GUILayout.Button("가정 금액 추가 · 이후 사건에서 선택")) Try(() =>
            {
                if (!QAEconomyPolicyEditNumbers.TryDecimal(newAmount, out decimal value)) throw new InvalidOperationException("명시 금액을 정확한 십진수로 입력하세요. 빈 값이나 표현 범위를 넘는 숫자는 0/반올림 값으로 바꾸지 않습니다.");
                var currency = snapshot.Currencies.FirstOrDefault(x => x.Id == newCurrency);
                if (currency == null || string.IsNullOrWhiteSpace(newReason)) throw new InvalidOperationException("지원 통화와 가정 이유가 필요합니다.");
                QAEconomyExperiments.AddAssumption(plan, newInputName, currency.Id, currency.Unit, value, newReason);
                newAmount = ""; newReason = ""; Edited(); notice = "새 입력을 추가했습니다. 시작 잔액·사건·목표의 입력 목록에서 선택하세요.";
            });
        }
        void DrawAmount(string inputId)
        {
            var input = Inputs.FirstOrDefault(x => x.Id == inputId);
            if (input == null) { Label("금액", "입력 선택 필요 · 미정값을 0으로 대체하지 않음"); return; }
            var change = plan.Experiment?.Overrides.FirstOrDefault(x => x.InputId == inputId || x.EffectiveInputId == inputId);
            Label("원천/기준 → 현재", Number(change?.SourceValue ?? input.Value?.Number) + " → " + Number(input.Value?.Number) + " " + input.Unit);
            string key = "amount." + inputId;
            if (!text.ContainsKey(key)) text[key] = NumberInput(input.Value?.Number);
            if (!amountReasons.ContainsKey(inputId)) amountReasons[inputId] = change?.Reason ?? "";
            EditorGUI.BeginChangeCheck(); text[key] = EditorGUILayout.TextField("실험 금액", text[key]);
            if (EditorGUI.EndChangeCheck()) pendingAmounts.Add(inputId);
            amountReasons[inputId] = EditorGUILayout.TextField("변경 이유", amountReasons[inputId]);
            if (GUILayout.Button("변경 적용")) Try(() =>
            {
                if (!QAEconomyPolicyEditNumbers.TryDecimal(text[key], out decimal amount)) throw new InvalidOperationException("실험 금액은 빈 값이 아닌 정확한 십진수여야 합니다. 표현 범위를 넘는 숫자를 반올림하지 않습니다.");
                if (string.IsNullOrWhiteSpace(amountReasons[inputId])) throw new InvalidOperationException("변경 이유를 입력하세요.");
                QAEconomyExperiments.Override(snapshot, plan, inputId, amount, amountReasons[inputId]); ForgetAmount(inputId); Edited();
            });
            if (change != null && GUILayout.Button("이 금액을 원천/기준값으로 되돌리기")) Try(() => { QAEconomyExperiments.Reset(plan, inputId); ForgetAmount(inputId); Edited(); });
        }
        void DrawChanges()
        {
            foreach (var change in plan.Experiment.Overrides)
            {
                Label(change.InputId, Number(change.SourceValue) + " → " + Number(change.Value) + " " + change.Unit + " / " + change.Reason + " / " + string.Join(", ", change.EventIds));
                foreach (var provenance in change.SourceProvenance) Label("원천 근거", provenance.SourcePath + " / " + provenance.Location);
            }
            foreach (string value in QAEconomyExperiments.DescribeChanges(plan)) Label("구조 변경", value);
            foreach (string value in plan.Experiment.Exclusions) Label("제외 범위", value);
            Label("주의", "시작 잔액만 변경하면 보유·해금은 그대로입니다. 여러 조건을 바꾸면 단일 가격 효과라고 해석하지 않습니다.");
        }
        void DrawResult()
        {
            var r = QAEconomyModelController.Result;
            if (r == null) return;
            bool running = QAEconomyModelController.IsRunning;
            EditorGUILayout.Space(); EditorGUILayout.LabelField(running ? "현재 경제 계산 진행 결과" : "마지막 경제 계산 종료 결과", EditorStyles.boldLabel);
            Label(running ? "현재 경제 실행 ID" : "마지막 경제 실행 ID", r.RunId ?? "미수집");
            bool same = snapshot != null && plan != null && !Pending && QAEconomyModelEngine.ComputeInputHash(snapshot, plan) == r.InputHash;
            EditorGUILayout.HelpBox(same ? "현재 편집 입력과 결과의 고정 입력이 일치합니다." : "이전 버전 또는 다른 시나리오의 결과입니다. 현재 편집값의 계산 결과로 표시하지 않습니다.", same ? MessageType.Info : MessageType.Warning);
            Label(running ? "진행 상태" : "종료 상태", StatusLabel(r.Status));
            Label("실행 출처", RequestSourceLabel(r.RequestSource));
            foreach (var c in r.CurrencyTotals) Label(c.CurrencyId, "시작 " + Number(c.Start) + " + 확정 수입 " + Number(c.Income) + " - 확정 지출 " + Number(c.Expense) + (running ? " = 현재 " : " = 종료 ") + Number(c.End));
            foreach (var g in r.Goals) Label("목표 " + g.Id, GoalStatusLabel(g.Status) + " / 도달 모델 시각 " + Number(g.FirstTime));
            Label("사건 처리", "확정 " + r.Counts.Committed + " / 거절 " + r.Counts.Rejected + " / 미처리 " + r.Counts.Unprocessed);
            if(r.CoreGrowth != null) foreach(var pair in QAEconomyCoreGrowthReport.Summary(r)) Label(pair.Key,pair.Value);
            string directory = QAEconomyModelController.ReportDirectory;
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(directory)))
            {
                if (GUILayout.Button("최근 계산 보고서 열기")) Try(() => Open(Path.Combine(directory, "report.html")));
                if (GUILayout.Button("최근 저장 결과를 기준안 A로 선택")) resultA = Path.Combine(directory, "report.json");
                if (GUILayout.Button("최근 저장 결과를 변경안 B로 선택")) resultB = Path.Combine(directory, "report.json");
            }
            showDetails = EditorGUILayout.Foldout(showDetails, "원장·입력 지문·범위 상세", true);
            if (showDetails)
            {
                Label(running ? "진행 상태·사유 원문" : "종료 상태·사유 원문", r.Status + " / " + r.EndReason);
                Label("실행 출처 원문", r.RequestSource ?? "미수집");
                foreach (var goal in r.Goals) Label("목표 판정 원문 " + goal.Id, goal.Status + " / " + goal.Reason);
                Label("고정 지문", r.InputHash); Label("선택/저장 파일", scenarioPath + " / " + snapshotPath);
                Label("보유/해금", string.Join(", ", r.Owned) + " / " + string.Join(", ", r.Unlocked));
                foreach (var issue in r.Readiness.Issues.Concat(r.Problems)) Label(issue.Field, issue.Message);
                foreach (var row in r.Ledger.Take(100)) Label(Number(row.Time) + " · " + row.EventId, row.Outcome + " / " + row.Reason + " / 잔액 " + Number(row.After));
                if (r.Ledger.Count > 100) Label("원장", "화면은 처음 100건입니다. 전체 기록은 보고서/CSV에 있습니다.");
            }
        }
        void DrawComparison()
        {
            showComparison = EditorGUILayout.Foldout(showComparison, "A/B 저장 결과 비교 · 재계산 없음", true);
            if (!showComparison) return;
            if (GUILayout.Button("기준안 A 저장 결과 선택")) { string path = EditorUtility.OpenFilePanel("기준안 report.json", EconomyDirectory, "json"); if (!string.IsNullOrEmpty(path)) resultA = path; }
            Label("기준안 A", resultA ?? "미선택");
            if (GUILayout.Button("변경안 B 저장 결과 선택")) { string path = EditorUtility.OpenFilePanel("변경안 report.json", EconomyDirectory, "json"); if (!string.IsNullOrEmpty(path)) resultB = path; }
            Label("변경안 B", resultB ?? "미선택");
            EditorGUILayout.HelpBox(string.IsNullOrWhiteSpace(selectedVariables)
                ? "금액 변경은 저장된 변경 목록에서 자동 선택합니다. 보통 고급 설정은 비워 두세요."
                : "고급 설정에서 직접 지정한 비교 변수를 사용 중입니다. 비우면 금액 변경을 자동 선택합니다.", MessageType.Info);
            showComparisonVariables = EditorGUILayout.Foldout(showComparisonVariables, "고급 · 비교 변수 직접 지정", true);
            if (showComparisonVariables)
            {
                selectedVariables = EditorGUILayout.TextField("비교 변수 · 비우면 금액 변경 자동", selectedVariables);
                EditorGUILayout.HelpBox("입력 차이에 표시된 원래 입력 ID 또는 조건 그룹명을 쉼표로 구분합니다. 대소문자를 구분하며 자동 선택 목록을 대체합니다. 파일 경로가 아닙니다. 기간·단위가 다른 결과의 비교 제한은 해제하지 않습니다.", MessageType.Info);
            }
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(resultA) || string.IsNullOrEmpty(resultB)))
                if (GUILayout.Button("저장된 A/B 결과 비교·새 보고서 생성")) Try(() =>
                {
                    comparison = QAEconomyComparison.CompareSaved(root, resultA, resultB, string.IsNullOrWhiteSpace(selectedVariables) ? null : selectedVariables.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()));
                    comparison.RequestSource = "UserButton";
                    comparisonDirectory = QAEconomyComparison.Write(root, comparison).ReportDirectory;
                    notice = "이미 저장된 결과만 비교했습니다. 모델 계산·프로필·생산 관찰 추가 실행은 없습니다.";
                });
            if (comparison != null)
            {
                Label("마지막 비교 ID", comparison.ComparisonId);
                Label("비교 보고서 실행 ID", string.IsNullOrEmpty(comparisonDirectory) ? "보고서 없음" : Path.GetFileName(comparisonDirectory));
                Label("비교한 A 실행 ID", comparison.A.RunId);
                Label("비교한 B 실행 ID", comparison.B.RunId);
                Label("비교 상태", ComparisonStatusLabel(comparison.Status));
                Label("비교 범위", comparison.Reason);
                Label("구매 확정 / 거절 / 미처리", "A " + comparison.A.PurchaseCommitted + " / " + comparison.A.PurchaseRejected + " / " + comparison.A.PurchaseUnprocessed
                    + " · B " + comparison.B.PurchaseCommitted + " / " + comparison.B.PurchaseRejected + " / " + comparison.B.PurchaseUnprocessed);
                Label("최초 구매 부족", "A " + Shortage(comparison.A.FirstPurchaseShortage) + " / B " + Shortage(comparison.B.FirstPurchaseShortage));
                foreach (var diff in comparison.Differences) Label("입력 차이 " + DifferenceAxisLabel(diff.Axis), diff.Path + " / A: " + diff.A + " / B: " + diff.B);
                foreach (var c in comparison.Currencies)
                {
                    Label(c.CurrencyId + " " + c.Unit, ComparisonStatusLabel(c.Status) + (string.IsNullOrEmpty(c.Reason) ? "" : " / " + c.Reason));
                    Label("시작 A / B / 차이", Number(c.Start.A) + " / " + Number(c.Start.B) + " / " + Number(c.Start.Delta));
                    Label("수입 A / B / 차이", Number(c.Income.A) + " / " + Number(c.Income.B) + " / " + Number(c.Income.Delta));
                    Label("지출 A / B / 차이", Number(c.Expense.A) + " / " + Number(c.Expense.B) + " / " + Number(c.Expense.Delta));
                    Label("종료 A / B / 차이", Number(c.End.A) + " / " + Number(c.End.B) + " / " + Number(c.End.Delta));
                }
                foreach (var goal in comparison.Goals) Label("목표 " + goal.Id, "A " + GoalStatusLabel(goal.AStatus) + " / B " + GoalStatusLabel(goal.BStatus) + " / 모델 시각 " + Number(goal.AFirstTime) + " / " + Number(goal.BFirstTime) + (string.IsNullOrEmpty(goal.Reason) ? "" : " / " + goal.Reason));
                showComparisonDetails = EditorGUILayout.Foldout(showComparisonDetails, "비교 판정 원문 상세", true);
                if (showComparisonDetails)
                {
                    Label("비교 원문", comparison.Status + " / " + comparison.Reason);
                    foreach (var currency in comparison.Currencies) Label(currency.CurrencyId, currency.Status + " / " + currency.Reason);
                    foreach (var goal in comparison.Goals) Label("목표 " + goal.Id, "A " + goal.AStatus + " / B " + goal.BStatus + " / " + goal.Status + " / " + goal.Reason);
                }
                if (GUILayout.Button("A/B 비교 보고서 열기")) Try(() => Open(Path.Combine(comparisonDirectory, "report.html")));
            }
        }
        void Select(QAEconomySnapshot selectedSnapshot, QAEconomyModelPlan selectedPlan)
        { snapshot = selectedSnapshot; plan = selectedPlan; store = null; readiness = null; scenarioPath = snapshotPath = null; ClearBuffers(); dirty = true; }
        void Validate() { RequireNoPending(); EnsureStore(); readiness = QAEconomyModelValidator.Validate(snapshot, plan, store.ReadCurrentSources(snapshot, plan)); notice = readiness.CanRun ? "실험 계산 준비 완료입니다. 출시 승인/실제 게임 검증과 별도입니다." : "표시된 필수 입력을 보완하세요."; }
        void Save()
        {
            RequireNoPending(); EnsureStore(); snapshotPath = store.SaveSnapshot(snapshot); scenarioPath = store.SavePlan(plan);
            plan = store.LoadPlan(scenarioPath); dirty = false; readiness = null; ClearBuffers(); notice = "새 버전 저장: " + scenarioPath;
        }
        void EnsureStore()
        {
            if (store == null) store = new QAEconomyModelStore(root, Path.Combine(root, OutputRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-user-" + Guid.NewGuid().ToString("N").Substring(0, 8)));
        }
        IEnumerable<QAEconomyInput> Inputs => (snapshot?.Inputs ?? new List<QAEconomyInput>()).Concat(plan?.Inputs ?? new List<QAEconomyInput>()).Where(x => x != null);
        string InputChoice(string label, string value, string currency)
        {
            var choices = Inputs.Where(x => string.IsNullOrEmpty(currency) || x.CurrencyId == currency).ToArray();
            var ids = new[] { "" }.Concat(choices.Select(x => x.Id)).ToArray();
            var labels = new[] { "입력 선택 필요" }.Concat(choices.Select(x => (x.Name ?? x.Id) + " · " + Number(x.Value?.Number) + " " + x.Unit)).ToArray();
            return Choice(label, value, ids, labels);
        }
        string CurrencyChoice(string label, string value)
        {
            var currencies = snapshot?.Currencies ?? new List<QAEconomyCurrency>();
            return Choice(label, value, new[] { "" }.Concat(currencies.Select(x => x.Id)).ToArray(), new[] { "통화 선택" }.Concat(currencies.Select(x => (x.DisplayName ?? x.Id) + " (" + x.Id + ")")).ToArray());
        }
        string CurrencyLabel(string id) => snapshot?.Currencies.FirstOrDefault(x => x.Id == id)?.DisplayName ?? id ?? "미선택";
        static string OptionalTextField(string label, string value)
        {
            string displayed = value ?? "", edited = EditorGUILayout.TextField(label, displayed);
            return edited == displayed ? value : edited;
        }
        string Choice(string label, string value, string[] ids, string[] labels)
        {
            int current = Array.IndexOf(ids, value ?? "");
            if (current < 0) { ids = new[] { value ?? "" }.Concat(ids).ToArray(); labels = new[] { "미확인 선택: " + value }.Concat(labels).ToArray(); current = 0; }
            int selected = EditorGUILayout.Popup(label, current, labels);
            if (selected != current) { Edited(); return ids[selected]; }
            return value;
        }
        decimal? DecimalField(string label, string key, decimal? value, bool allowEmpty)
        {
            if (!text.ContainsKey(key)) text[key] = NumberInput(value);
            string next = EditorGUILayout.TextField(label, text[key]); if (next == text[key]) return value;
            text[key] = next; Edited();
            if (allowEmpty && string.IsNullOrWhiteSpace(next)) { invalid.Remove(key); return null; }
            if (QAEconomyPolicyEditNumbers.TryDecimal(next, out decimal parsed)) { invalid.Remove(key); return parsed; }
            invalid[key] = label + ": 정확한 십진수 입력이 필요합니다. 입력 문자를 보존했고 0으로 바꾸지 않았습니다."; return value;
        }
        int? IntField(string label, string key, int? value, bool allowEmpty)
        {
            if (!text.ContainsKey(key)) text[key] = value?.ToString(CultureInfo.InvariantCulture) ?? "";
            string next = EditorGUILayout.TextField(label, text[key]); if (next == text[key]) return value;
            text[key] = next; Edited();
            if (allowEmpty && string.IsNullOrWhiteSpace(next)) { invalid.Remove(key); return null; }
            if (int.TryParse(next, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int parsed)) { invalid.Remove(key); return parsed; }
            invalid[key] = label + ": 정수 입력이 필요합니다. 0으로 자동 대체하지 않았습니다."; return value;
        }
        void EditLines(string label, string key, List<string> target)
        {
            if (!text.ContainsKey(key)) text[key] = string.Join("\n", target);
            EditorGUILayout.LabelField(label, wrap); string next = EditorGUILayout.TextArea(text[key], GUILayout.MinHeight(38));
            if (next == text[key]) return;
            text[key] = next; target.Clear(); target.AddRange(next.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0)); Edited();
        }
        bool Pending => invalid.Count != 0 || pendingAmounts.Count != 0 || policyPending;
        void RequireNoPending() { if (Pending) throw new InvalidOperationException("잘못 입력된 값 또는 적용 전 금액이 있습니다. 먼저 보완/적용하세요."); }
        void Edited() { dirty = true; readiness = null; }
        void ClearBuffers() { text.Clear(); invalid.Clear(); amountReasons.Clear(); pendingAmounts.Clear(); policyPending = false; }
        void ForgetAmount(string inputId) { text.Remove("amount." + inputId); amountReasons.Remove(inputId); pendingAmounts.Remove(inputId); }
        void ForgetUnreferencedAmounts()
        {
            var referenced = new HashSet<string>(plan.Starts.Select(x => x.InputId).Concat(plan.Events.Select(x => x.AmountInputId))
                .Concat(plan.Goals.Select(x => x.AmountInputId)).Concat(plan.Deliveries.Select(x => x.OverrideAmountInputId))
                .Concat(QAEconomyPolicyValidation.RequiredInputIds(plan.Policies)), StringComparer.Ordinal);
            foreach (string id in pendingAmounts.Where(x => !referenced.Contains(x)).ToArray()) ForgetAmount(id);
        }
        void Label(string label, string value) { EditorGUILayout.LabelField(label, EditorStyles.miniBoldLabel); EditorGUILayout.LabelField(value ?? "미확인", wrap); }
        void Try(Action action) { try { action(); } catch (Exception error) { notice = QAReportWriter.Sanitize(error.GetType().Name + ": " + error.Message); } }
        static void Open(string path) { if (!File.Exists(path)) throw new FileNotFoundException("보고서 파일이 없습니다.", path); Application.OpenURL(new Uri(Path.GetFullPath(path)).AbsoluteUri); }
        static string Number(decimal? value) => value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "미도달/미수집";
        static string NumberInput(decimal? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";
        static string Shortage(QAEconomyComparisonShortage value) => value == null ? "기록 없음" : value.EventId + " · 모델 시각 " + Number(value.Time) + " · 부족 " + Number(value.Shortage) + " " + value.CurrencyId;
        static string StatusLabel(string value)
        {
            switch (value)
            {
                case "COMPLETED": return "선언 사건 처리 완료";
                case "INPUT_BLOCKED": return "필수 입력 차단 · 계산 시작 전";
                case "CANCELLED": return "중단·부분 결과";
                case "READY": return "계산 대기";
                case "RUNNING": return "계산 중";
                case "EVENT_LIMIT": return "사건 수 상한 도달·부분 결과";
                case "TIME_LIMIT": return "계산 실행 시간 상한 도달·부분 결과";
                case "ERROR": return "계산 오류·상세 확인 필요";
                default: return "상태 미확인·상세 원문 확인 필요";
            }
        }
        static string GoalStatusLabel(string value)
        {
            switch (value)
            {
                case "SATISFIED": return "목표 도달";
                case "PENDING": return "평가 중·아직 미도달";
                case "NOT_REACHED": return "기간 내 미도달";
                case "NOT_EVALUATED": return "평가하지 않음";
                case "INTERRUPTED": return "평가 중단";
                default: return "목표 상태 미확인";
            }
        }
        static string RequestSourceLabel(string value) => value == "UserButton" ? "사용자 계산 버튼" : value == "DevelopmentInvocation" ? "명시적 개발 호출" : string.IsNullOrEmpty(value) ? "과거 기록·미수집" : "실행 출처 미확인·상세 확인 필요";
        static string ComparisonStatusLabel(string value) => value == "COMPARABLE" ? "선언 조건 안에서 비교 가능" : value == "PARTIAL" ? "부분 결과·정상 완주 비교 아님" : value == "HELD" ? "차이 계산 보류" : value == "INCOMPATIBLE" ? "비교 조건 불일치" : "비교 상태 미확인";
        static string DifferenceAxisLabel(string value)
        {
            switch (value)
            {
                case "Snapshot": return "원천 스냅샷";
                case "Version": return "모델·시나리오 버전";
                case "Time": return "모델 시간·기간";
                case "Start": return "시작 상태";
                case "Events": return "사건·순서";
                case "Goals": return "목표";
                case "Assumptions": return "가정";
                case "Limits": return "계산 상한";
                case "Input": return "금액 입력";
                default: return "기타 조건";
            }
        }
        string EconomyDirectory => Path.Combine(root, "Logs/QAMachineDevelopment/Expansion/05_Economy");
    }
}
#endif
