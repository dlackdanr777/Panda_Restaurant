#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine
{
    /// <summary>View inside the existing economy area. Import/edit never starts a model.</summary>
    public sealed class QAEconomyModelPanel
    {
        private QAEconomySnapshot snapshot;
        private QAEconomyModelPlan plan;
        private QAEconomyModelReadiness readiness;
        private QAEconomyModelStore store;
        private GUIStyle wrap;
        private string projectRoot, message, modelPath, snapshotPath, jsonDraft = "", ledgerSearch = "";
        private bool showJson, showLedger, showRequirements, dirty;
        private int ledgerFilter, ledgerPage;
        private QAEconomyModelLedgerEntry selectedEntry;
        private const int PageSize = 20;

        public void Draw(string root, GUIStyle wrapStyle, QAEconomySnapshot inputSnapshot, QAEconomyScenario draft)
        {
            projectRoot = root; wrap = wrapStyle;
            EditorGUILayout.LabelField("경제 계산·원천 검토 모델 · 05B / 05C / 05D", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("명시한 사건·가정의 메모리 계산입니다. 도구 검증용 사례·가격 참조 예시와 실제 경제 초안은 별도입니다. 실제 게임 대조·가격 적정성은 미검증이며 원래 05A 초안을 승인하지 않습니다.", MessageType.Info);
            using (new EditorGUI.DisabledScope(QAEconomyModelController.IsRunning))
            {
                DrawSelection(inputSnapshot, draft);
                DrawPlan();
            }
            DrawExecution();
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Info);
            if (!string.IsNullOrEmpty(QAEconomyModelController.Error)) EditorGUILayout.HelpBox(QAEconomyModelController.Error, MessageType.Warning);
            DrawResult();
        }

        private void DrawSelection(QAEconomySnapshot inputSnapshot, QAEconomyScenario draft)
        {
            if (GUILayout.Button("초기 소수 구매 흐름 만들기 · 05D")) Try(() =>
            {
                if (!ConfirmReplace()) return;
                var candidate = QAEconomyEarlyFlow.CreateCandidate(projectRoot);
                snapshot = candidate.Snapshot; plan = candidate.Plan; NewPlan();
                message = "고정 초기 목표의 구매 계획을 만들었습니다. 준비 확인·메모리 실행은 별도 버튼이며 실제 관찰은 미연결입니다.";
            });
            if (GUILayout.Button("별도 지급 경로 연결 계획 만들기 · 05D")) Try(() =>
            {
                if (!ConfirmReplace()) return;
                var candidate = QAEconomyEarlyFlow.CreateCandidate(projectRoot, true);
                snapshot = candidate.Snapshot; plan = candidate.Plan; NewPlan();
                message = "같은 시작 상태의 정산·팁 수거와 1회 구매 계획입니다. 자연 구매의 필요 수입과 분리된 연결 검사입니다.";
            });
            if (GUILayout.Button("현행 소스 검토 후보 만들기")) Try(() =>
            {
                if (!ConfirmReplace()) return;
                var candidate = QAEconomySourceReview.CreateCandidate(projectRoot);
                snapshot = candidate.Snapshot; plan = candidate.Plan; NewPlan();
                message = "현행 소스를 읽어 별도 검토 후보를 만들었습니다. 원천 확인값·분석 조건·미확정은 구분하며 출시 기준 승인이나 자동 모델 실행은 수행하지 않습니다.";
            });
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("도구 검증용 모델 만들기")) Try(() =>
            {
                if (!ConfirmReplace()) return;
                snapshot = QAEconomyModelExamples.CreateSelfTestSnapshot(); plan = QAEconomyModelExamples.CreateSelfTestPlan(snapshot); NewPlan();
            });
            using (new EditorGUI.DisabledScope(inputSnapshot == null))
                if (GUILayout.Button("05A 가격 참조 예시 만들기")) Try(() =>
                {
                    if (!ConfirmReplace()) return;
                    snapshot = Copy(inputSnapshot); plan = QAEconomyModelExamples.CreateReferencePlan(snapshot); NewPlan();
                });
            using (new EditorGUI.DisabledScope(inputSnapshot == null || draft == null))
                if (GUILayout.Button("선택 실제 초안의 모델 만들기")) Try(() =>
                {
                    if (!ConfirmReplace()) return;
                    snapshot = Copy(inputSnapshot); plan = QAEconomyModelExamples.CreateBaselinePlan(snapshot, draft); NewPlan();
                });
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("모델 스냅샷 불러오기")) Try(() =>
            {
                if (!ConfirmReplace()) return;
                string path = EditorUtility.OpenFilePanel("05A 또는 05B 스냅샷 JSON", Path.Combine(projectRoot, "Logs", "QAMachineDevelopment", "Expansion", "05_Economy"), "json");
                if (string.IsNullOrEmpty(path)) return;
                EnsureStore(); snapshot = store.LoadSnapshot(path); snapshotPath = path; readiness = null;
                message = "스냅샷만 불러왔습니다. 모델 연결 지문이 다르면 실행 전 차단합니다.";
            });
            if (GUILayout.Button("저장 모델 불러오기")) Try(() =>
            {
                if (!ConfirmReplace()) return;
                string path = EditorUtility.OpenFilePanel("경제 모델 JSON · 05B / 05C", Path.Combine(projectRoot, "Logs", "QAMachineDevelopment", "Expansion", "05_Economy"), "json");
                if (string.IsNullOrEmpty(path)) return;
                EnsureStore(); plan = store.LoadPlan(path); modelPath = path; readiness = null; dirty = false; jsonDraft = QAEconomyStore.ToJson(plan);
                message = "기존 모델을 읽었습니다. 연결된 스냅샷을 함께 선택하세요. 자동 실행·초안 승인은 없습니다.";
            });
            using (new EditorGUI.DisabledScope(plan == null || snapshot == null))
                if (GUILayout.Button("모델·스냅샷 새 버전 저장")) Try(() =>
                {
                    EnsureStore(); snapshotPath = store.SaveSnapshot(snapshot); modelPath = store.SavePlan(plan); plan = store.LoadPlan(modelPath);
                    jsonDraft = QAEconomyStore.ToJson(plan); dirty = false; readiness = null;
                    message = "기존 파일을 보존하고 " + (plan.Purpose == "EARLY_FLOW" ? "05D" : plan.Purpose == "SOURCE_REVIEW" ? "05C" : "05B") + " 폴더에 새 모델과 입력 스냅샷을 저장했습니다.";
                });
            EditorGUILayout.EndHorizontal();
        }
        private void DrawPlan()
        {
            Label("선택 스냅샷", snapshot == null ? "없음" : snapshot.SnapshotId + " / 원천 지문 " + snapshot.SourceFingerprint);
            if (plan == null) { EditorGUILayout.HelpBox("모델을 명시적으로 만들거나 불러오세요. 입력 가져오기·Editor 초기화·일반 QA 실행으로 모델이 실행되지는 않습니다.", MessageType.Info); return; }
            Label("모델 목적", QAEconomyModelReportAdapter.PurposeLabel(plan.Purpose));
            if (plan.Purpose == "EARLY_FLOW") DrawEarlyFlow(plan, null);
            if (plan.Purpose == "SOURCE_REVIEW")
            {
                EditorGUILayout.HelpBox("현행 소스와 고정 분석 조건에 따른 검토 결과, 실제 플레이 대조 전", MessageType.Info);
                DrawSourceReview(plan, null);
            }
            Label("모델 계약 / 저장 개정", plan.ModelVersion + " / " + plan.Revision + " / " + (plan.RevisionId ?? "미저장"));
            Label("원래 초안 상태", (plan.OriginalDraftStatus ?? "해당 없음") + " / 준비 " + (plan.OriginalDraftReadiness ?? "해당 없음"));
            Label("선택 범위 필수 입력", readiness == null ? "현재 편집본 미검증" : readiness.Status + " / 잔액 " + readiness.BalanceReady + " / 모델 시각 " + readiness.ModelTimeReady + " / 현실시간 " + readiness.RealTimeReady);
            Label("가정", string.Join("\n", plan.Assumptions ?? new List<string>()));
            if (plan.Purpose == "REFERENCE_SAMPLE") EditorGUILayout.HelpBox("가격은 원천 참조, 시작 상태·수입·사건 시각은 합성. 실제 유저 수익·구매 소요일·가격 적정성으로 해석하지 않습니다.", MessageType.Warning);
            EditorGUI.BeginChangeCheck();
            plan.Name = EditorGUILayout.TextField("모델 이름", plan.Name ?? "");
            plan.StartTime = DecimalField("시작 모델 시각", plan.StartTime);
            plan.EndTime = DecimalField("종료 모델 시각", plan.EndTime);
            plan.MaxEvents = EditorGUILayout.IntField("최대 처리 사건 (1~1,000)", plan.MaxEvents);
            plan.MaxWallTimeSeconds = DecimalField("실시간 제한 초 (최대 10)", plan.MaxWallTimeSeconds) ?? 0;
            if (EditorGUI.EndChangeCheck()) Edited();
            Label("모델 시간·처리 계약", plan.TimeUnit + " / " + plan.Boundaries + " / 같은 시각은 선언 순서 · 난수 시드 미사용");
            Label("편집 상태", dirty ? "메모리 편집본 · 새 버전 저장 필요" : "저장 모델 / 실행 결과와 편집본의 대응은 지문으로 확인");
            showJson = EditorGUILayout.Foldout(showJson, "사건·금액·목표·선행 조건 JSON 편집", true);
            if (showJson)
            {
                EditorGUILayout.HelpBox("원천 스냅샷을 고치지 않고 별도 모델 Inputs/Events/Goals를 편집합니다. 값 상태·단위·근거·목적 검사를 동일하게 적용하며 임의 통과 플래그는 없습니다. JSON 입력은 아래 적용 버튼으로만 반영합니다.", MessageType.Info);
                jsonDraft = EditorGUILayout.TextArea(jsonDraft ?? "", GUILayout.MinHeight(180));
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("JSON 편집을 모델에 적용")) Try(() =>
                {
                    using (var reader = new JsonTextReader(new StringReader(jsonDraft)))
                    {
                        reader.FloatParseHandling = FloatParseHandling.Decimal; reader.DateParseHandling = DateParseHandling.None;
                        var obj = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                        if (obj.GetValue("schemaVersion", StringComparison.OrdinalIgnoreCase) == null) obj["schemaVersion"] = null;
                        if (obj.GetValue("revision", StringComparison.OrdinalIgnoreCase) == null) obj["revision"] = null;
                        foreach (string required in new[] { "modelVersion", "timeUnit", "boundaries" })
                            if (obj.GetValue(required, StringComparison.OrdinalIgnoreCase) == null) obj[required] = null;
                        plan = obj.ToObject<QAEconomyModelPlan>(JsonSerializer.Create(QAEconomyStore.JsonSettings));
                    }
                    Edited(); message = "별도 모델 편집본에 반영했습니다. 준비 검사와 실행 시 모두 다시 검증합니다.";
                });
                if (GUILayout.Button("현재 모델로 JSON 다시 표시")) jsonDraft = QAEconomyStore.ToJson(plan);
                EditorGUILayout.EndHorizontal();
            }
            if (!string.IsNullOrEmpty(modelPath)) Label("선택/저장 모델", modelPath);
            if (!string.IsNullOrEmpty(snapshotPath)) Label("선택/저장 스냅샷", snapshotPath);
            showRequirements = EditorGUILayout.Foldout(showRequirements, "필수 입력·차단 이유·범위 제외 이유", true);
            if (showRequirements && readiness != null)
            {
                Label("필수 입력", string.Join("; ", readiness.RequiredInputIds));
                foreach (var issue in readiness.Issues) Label(issue.Code + " / " + issue.Field, issue.Message);
                foreach (var excluded in readiness.ExcludedInputs) Label("범위 제외 " + excluded.InputId, excluded.Reason);
            }
        }
        private void DrawExecution()
        {
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(plan == null || snapshot == null || QAEconomyModelController.IsRunning))
                if (GUILayout.Button("선택 범위 준비 확인")) Try(() =>
                {
                    EnsureStore(); readiness = QAEconomyModelValidator.Validate(snapshot, plan, store.ReadCurrentSources(snapshot, plan));
                    message = "준비 판정: " + readiness.Status + " · 모델 실행·기존 초안 승인 변경 없음";
                });
            using (new EditorGUI.DisabledScope(plan == null || snapshot == null || QAEconomyModelController.IsRunning || QAMachineController.IsRunning))
                if (GUILayout.Button("모델 실행 · 메모리 계산")) Try(() =>
                {
                    EnsureStore(); QAEconomyModelController.Start(projectRoot, store.OutputDirectory, snapshot, plan);
                    readiness = QAEconomyModelController.Result?.Readiness; selectedEntry = null; ledgerPage = 0;
                    message = "선택 모델을 고정해 계산합니다. 차단이면 시작 0회로 별도 기록하며, 종료 경계 후 새 공통 보고서를 작성합니다.";
                });
            using (new EditorGUI.DisabledScope(!QAEconomyModelController.IsRunning))
                if (GUILayout.Button("모델 중단 요청 (Esc)")) QAEconomyModelController.Stop();
            EditorGUILayout.EndHorizontal();
        }
        private void DrawResult()
        {
            var r = QAEconomyModelController.Result;
            if (r == null) return;
            EditorGUILayout.Space(); EditorGUILayout.LabelField("마지막 모델 실행 결과 · 편집본과 독립", EditorStyles.boldLabel);
            Label("실행 상태", r.Status + " / " + r.EndReason);
            Label("도구 검사 / 실제 게임 / 적정성", "이 실행 자체는 독립 기대값 검사 아님 / 실제 게임 미검증 / 경제 적정성 이번 미평가");
            Label("실행 범위", "모델 시도 1 · 시작 " + r.Counts.ModelStarted + " · 정상 완료 " + r.Counts.ModelCompleted + " / 내부 사건 시도 " + r.Counts.Attempted + " · 확정 " + r.Counts.Committed + " · 거절 " + r.Counts.Rejected + " · 중복 " + r.Counts.Duplicate + " · 충돌 " + r.Counts.Conflicts + " · 오류 " + r.Counts.Errors + " · 기간 내 미처리 " + r.Counts.Unprocessed + " · 기간 밖 " + r.Counts.OutOfPeriod);
            Label("입력/실행 지문", r.SnapshotId + " / " + r.Plan?.ModelId + " / " + r.InputHash);
            if (r.Plan?.Purpose == "SOURCE_REVIEW") DrawSourceReview(r.Plan, r);
            if (r.Plan?.Purpose == "EARLY_FLOW") DrawEarlyFlow(r.Plan, r);
            foreach (var c in r.CurrencyTotals) Label(c.CurrencyId + " · 시작 / 수입 / 지출 / 종료", N(c.Start) + " / " + N(c.Income) + " / " + N(c.Expense) + " / " + N(c.End) + " · 원장 등식 " + (c.Reconciled ? "일치" : "불일치"));
            if (r.CurrencyTotals.Count == 0) Label("잔액", "입력 차단/미계산 · 미확인 금액을 0으로 표시하지 않음");
            foreach (var g in r.Goals) Label("목표 " + g.Id + " / " + g.Kind, g.Status + " / 첫 사건 " + (g.FirstEventId ?? "없음") + " / 모델 시각 " + N(g.FirstTime) + " / 현실초 " + N(g.RealElapsedSeconds) + " / " + g.Reason);
            foreach (var issue in r.Readiness.Issues.Concat(r.Problems)) Label(issue.Code, issue.Field + " / " + issue.Message);
            Label("보유 / 해금", string.Join("; ", r.OwnedQuantities.Select(x => x.Id + " × " + x.Count)) + " / " + string.Join("; ", r.Unlocked));
            string report = QAEconomyModelController.ReportDirectory;
            if (!string.IsNullOrEmpty(report))
            {
                Label("새 모델 보고서", report);
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("모델 HTML 열기")) Try(() => Application.OpenURL(new Uri(Path.Combine(report, "report.html")).AbsoluteUri));
                if (GUILayout.Button("모델 JSON 열기")) Try(() => Application.OpenURL(new Uri(Path.Combine(report, "report.json")).AbsoluteUri));
                if (GUILayout.Button("원장 CSV 열기")) Try(() => Application.OpenURL(new Uri(Path.Combine(report, "economy-ledger.csv")).AbsoluteUri));
                if (GUILayout.Button("결과 폴더")) Try(() => EditorUtility.RevealInFinder(report));
                EditorGUILayout.EndHorizontal();
            }
            showLedger = EditorGUILayout.Foldout(showLedger, "원장 조회 · 접기/필터/선택 사건 근거", true);
            if (!showLedger) return;
            EditorGUI.BeginChangeCheck();
            ledgerSearch = EditorGUILayout.TextField("사건·재화·이유 검색", ledgerSearch);
            var filters = new[] { "전체", "COMMITTED", "REJECTED", "DUPLICATE", "CONFLICT", "ERROR" };
            ledgerFilter = EditorGUILayout.Popup("사건 결과", ledgerFilter, filters);
            if (EditorGUI.EndChangeCheck()) ledgerPage = 0;
            var rows = r.Ledger.Where(x => (ledgerFilter == 0 || x.Outcome == filters[ledgerFilter]) &&
                (string.IsNullOrWhiteSpace(ledgerSearch) || (x.EventId + " " + x.CurrencyId + " " + x.Reason).IndexOf(ledgerSearch, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            int pages = Math.Max(1, (rows.Count + PageSize - 1) / PageSize); ledgerPage = Math.Max(0, Math.Min(ledgerPage, pages - 1));
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(ledgerPage == 0)) if (GUILayout.Button("이전", GUILayout.Width(60))) ledgerPage--;
            EditorGUILayout.LabelField(rows.Count + "개 / " + (ledgerPage + 1) + "/" + pages + "쪽");
            using (new EditorGUI.DisabledScope(ledgerPage == pages - 1)) if (GUILayout.Button("다음", GUILayout.Width(60))) ledgerPage++;
            EditorGUILayout.EndHorizontal();
            foreach (var e in rows.Skip(ledgerPage * PageSize).Take(PageSize))
                if (GUILayout.Button("#" + e.ProcessingIndex + " " + N(e.Time) + " / " + e.EventId + " / " + e.CurrencyId + " / " + e.Outcome,
                    new GUIStyle(EditorStyles.miniButton) { wordWrap = true, alignment = TextAnchor.MiddleLeft })) selectedEntry = e;
            if (selectedEntry != null)
            {
                var e = selectedEntry; EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                Label("선택 사건", e.EventId + " / 범위 " + e.Scope + " / 회차 " + e.Occurrence + " / 전달 " + e.DeliveryId);
                Label("시각 / 선언 순서 / 처리 순서", N(e.Time) + " " + e.TimeUnit + " / " + e.Order + " / " + e.ProcessingIndex);
                Label("요청 금액 / 확정 증감 / 이전 / 이후", N(e.RequestedAmount) + " / " + N(e.Delta) + " / " + N(e.Before) + " / " + N(e.After));
                Label("결과·이유", e.Outcome + " / " + e.Reason); Label("보유 / 해금 변화", string.Join("; ", e.OwnedChanges) + " / " + string.Join("; ", e.UnlockChanges));
                Label("금액 입력 / 근거", e.AmountInputId + " / " + string.Join("; ", e.References));
                var source = (r.Snapshot?.Inputs ?? new List<QAEconomyInput>()).Concat(r.Plan?.Inputs ?? new List<QAEconomyInput>()).FirstOrDefault(x => x != null && x.Id == e.AmountInputId);
                if (source != null) foreach (var origin in source.Provenance ?? new List<QAEconomyProvenance>()) if (origin != null)
                    Label("출처 " + origin.EvidenceKind, origin.SourcePath + " # " + origin.Location + " / SHA256 " + origin.SourceSha256 + " / " + origin.ExtractedUtc);
                EditorGUILayout.EndVertical();
            }
        }
        private void NewPlan() { dirty = true; readiness = null; modelPath = null; snapshotPath = null; jsonDraft = QAEconomyStore.ToJson(plan); message = "새 모델 편집본을 만들었습니다. 실행하려면 모델 실행 버튼을 누르세요."; }
        private void Edited() { dirty = true; readiness = null; jsonDraft = QAEconomyStore.ToJson(plan); }
        private bool ConfirmReplace() => !dirty || EditorUtility.DisplayDialog("저장되지 않은 모델", "현재 모델 편집본을 교체합니다. 보존하려면 취소 후 새 버전으로 저장하세요.", "교체", "취소");
        private bool showSourceReviewDetails;
        private Vector2 sourceReviewDetailScroll;
        private void DrawSourceReview(QAEconomyModelPlan selected, QAEconomyModelResult result)
        {
            var c = selected.SourceReview;
            if (c == null) { Label("원천 검토 계약", "미수집 · 준비 검사에서 차단"); return; }
            Label("검토 후보 / 기획 승인", c.CandidateId + " / " + c.PlanningApproval + " · 검토 실행 준비와 별도");
            Label("Gold 시작 상태", "신규 " + N(c.NewGold) + " / 튜토리얼 지급 " + N(c.TutorialGranted) + " − 소비 " + N(c.TutorialSpent) + " = 순증감 " + N(c.TutorialNet) + " / 분석 시작 " + N(c.StartGold));
            Label("선택 정산 1건", "예정액 " + N(c.ExpectedSettlementGold) + " / 확정 조건 충족 시 지급액 " + N(c.ConfirmedSettlementGold) + " Gold");
            Label("대표 구매 목표", c.TargetProductId + " / 가격 " + N(c.PurchaseCost) + " / 부족액 " + N(c.InitialDeficit));
            Label("시작 상태에서의 목표", "이미 보유 " + Flag(c.AlreadyOwned) + " / 이미 구매 가능 " + Flag(c.InitiallyAffordable) + " / 추가 확정 지급 필요 " + (c.AdditionalConfirmedPaymentsRequired.HasValue ? c.AdditionalConfirmedPaymentsRequired.Value.ToString(CultureInfo.InvariantCulture) : "미산출") + "건");
            if (result != null)
                Label("이번 모델 반영 확정 지급", result.Ledger.Count(x => x.Kind == "Income" && x.Outcome == "COMMITTED" && (x.EventId ?? "").StartsWith("01source-payment", StringComparison.Ordinal)) + "건 · 영업회·현실시간으로 환산하지 않음");
            Label("적용한 분석 정책", c.Policy);
            showSourceReviewDetails = EditorGUILayout.Foldout(showSourceReviewDetails, "원천·파생값·분석 조건·제외 효과·미확정 상세", true);
            if (showSourceReviewDetails)
            {
                string detail = QAEconomyStore.ToJson(c);
                sourceReviewDetailScroll = EditorGUILayout.BeginScrollView(sourceReviewDetailScroll, GUILayout.Height(280));
                EditorGUILayout.SelectableLabel(detail, wrap, GUILayout.Height(Math.Max(240, wrap.CalcHeight(new GUIContent(detail), Math.Max(320, EditorGUIUtility.currentViewWidth - 100)))));
                EditorGUILayout.EndScrollView();
            }
        }
        private static string Flag(bool? value) => value.HasValue ? (value.Value ? "예" : "아니오") : "미확정";
        private bool showEarlyDetails;
        private void DrawEarlyFlow(QAEconomyModelPlan p, QAEconomyModelResult r)
        {
            foreach (var value in QAEconomyEarlyFlow.Summary(p, r)) Label(value.Key, value.Value);
            showEarlyDetails = EditorGUILayout.Foldout(showEarlyDetails, "05D 계획 투영 상세 · 실제 확정은 실행 원장", true);
            if (showEarlyDetails) EditorGUILayout.TextArea(QAEconomyStore.ToJson(p.EarlyFlow), GUILayout.MaxHeight(300));
        }
        private void EnsureStore()
        {
            string requiredRoot = Path.GetFullPath(Path.Combine(projectRoot, plan?.Purpose == "EARLY_FLOW" ? QAEconomyEarlyFlow.RelativeOutputRoot : plan?.Purpose == "SOURCE_REVIEW" ? QAEconomySourceReview.RelativeOutputRoot : QAEconomyModelStore.RelativeOutputRoot));
            if (store == null || !store.OutputDirectory.StartsWith(requiredRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                store = new QAEconomyModelStore(projectRoot, Path.Combine(requiredRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-model-" + Guid.NewGuid().ToString("N").Substring(0, 8)));
        }
        private void Try(Action action) { try { action(); } catch (Exception error) { message = QAReportWriter.Sanitize(error.Message); } }
        private void Label(string label, string value) { EditorGUILayout.LabelField(label, EditorStyles.miniBoldLabel); EditorGUILayout.LabelField(value ?? "정보 없음", wrap); }
        private static decimal? DecimalField(string label, decimal? value) { string text = EditorGUILayout.TextField(label, value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : ""); decimal parsed; return decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out parsed) ? (decimal?)parsed : null; }
        private static string N(decimal? value) => value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "미확인/해당 없음";
        private static T Copy<T>(T value) => JsonConvert.DeserializeObject<T>(QAEconomyStore.ToJson(value), QAEconomyStore.JsonSettings);
    }
}
#endif
