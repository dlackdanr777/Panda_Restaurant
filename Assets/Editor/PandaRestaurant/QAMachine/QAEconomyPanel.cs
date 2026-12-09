#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine
{
    /// <summary>Model inputs and explicit owned initial-state observation remain distinct tabs.</summary>
    public sealed class QAEconomyPanel
    {
        private static readonly string[] Tabs = { "원천 자료", "시나리오 초안", "입력 검증", "계산 모델·결과", "Skip 관찰 준비", "시나리오 실험·비교" };
        private readonly QAEconomyModelPanel modelPanel = new QAEconomyModelPanel();
        private readonly QAEconomyObservationPanel observationPanel = new QAEconomyObservationPanel();
        private readonly QAEconomyWorkbenchPanel workbenchPanel = new QAEconomyWorkbenchPanel();
        private static readonly string[] States = { "Known", "Missing", "Unresolved", "Conflict", "NotApplicable" };
        private static readonly string[] Approvals = { "Pending", "Approved", "Rejected" };
        private QAEconomySnapshot snapshot;
        private readonly List<QAEconomyScenario> drafts = new List<QAEconomyScenario>();
        private readonly HashSet<QAEconomyScenario> unsavedDrafts = new HashSet<QAEconomyScenario>();
        private QAEconomyInput sourceDetail, draftDetail;
        private QAEconomyValidationResult validation;
        private QAEconomyStore store;
        private GUIStyle wrap;
        private string projectRoot, notice, sourceSearch = "", scenarioSearch = "", issueSearch = "";
        private string snapshotPath, scenarioPath, reportPath;
        private int tab, draftIndex, sourceFilter, issueFilter, sourcePage, scenarioPage;
        private bool showEvents, showSources, showReferences;
        private const int PageSize = 24;
        private QAEconomyScenario Draft => draftIndex >= 0 && draftIndex < drafts.Count ? drafts[draftIndex] : null;

        public void OnOwnerWindowClosed() => observationPanel.OnOwnerWindowClosed();
        internal void ShowObservation() { tab = 4; }
        internal void StartObservationForDevelopment(string readinessPath)
        { tab = 4; observationPanel.StartExplicit("DevelopmentInvocation", readinessPath); }
        public void StopObservation() => observationPanel.Stop();

        public void Draw(string root, GUIStyle wrapStyle)
        {
            projectRoot = root; wrap = wrapStyle;
            EditorGUILayout.LabelField("경제 입력·계산 · 05A / 05B", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("정적 자료·계산 모델과 Skip 초기 상태 관찰은 별도 경로입니다. Skip 관찰은 명시적으로 새 소유 메모리에서 생산 로직을 호출합니다. 장기 행동 AI·가격 적정성 판단은 실행하지 않습니다.", MessageType.Info);
            DrawSummary();
            if (!string.IsNullOrEmpty(notice)) EditorGUILayout.HelpBox(notice, MessageType.Info);
            int next = GUILayout.SelectionGrid(tab, Tabs, EditorGUIUtility.currentViewWidth < 850 ? 2 : Tabs.Length);
            if (next != tab) { GUI.FocusControl(null); tab = next; }
            if (tab == 0) DrawSources(); else if (tab == 1) DrawScenario(); else if (tab == 2) DrawValidation();
            else if (tab == 3) modelPanel.Draw(root, wrapStyle, snapshot, Draft);
            else if (tab == 4) observationPanel.Draw(root, wrapStyle);
            else workbenchPanel.Draw(root, wrapStyle, snapshot, Draft);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("외부 검사·모델 계산·실제 관찰의 증거를 구분합니다. 관찰의 저장 내용·정리·Workspace 결과는 해당 실행 보고서에서 확인하세요.", wrap);
        }

        private void DrawSummary()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            Label("선택 스냅샷", snapshot == null ? "없음 · 명시적으로 가져오기 또는 불러오기" : snapshot.SnapshotId + " / " + snapshot.ImportStatus);
            Label("선택 시나리오", Draft == null ? "없음" : Draft.Name + " / " + Draft.Status + " / 승인 " + Draft.Approval + (unsavedDrafts.Contains(Draft) ? " · 저장되지 않은 편집" : ""));
            if (unsavedDrafts.Count > 0) Label("미저장 초안", unsavedDrafts.Count + "개 · 각 초안을 새 버전으로 저장하세요.");
            if (snapshot != null)
            {
                var inputs = (snapshot.Inputs ?? new List<QAEconomyInput>()).Where(x => x != null).ToList();
                Label("원천 / 입력", (snapshot.Sources == null ? 0 : snapshot.Sources.Count) + "파일 / " + inputs.Count + "레코드 · 게임 연결 추가 0");
                Label("원천 입력 상태", "누락/미확정 " + inputs.Count(x => x.Value == null || x.Value.State == "Missing" || x.Value.State == "Unresolved")
                    + " · 상충 " + inputs.Count(x => x.Value != null && x.Value.State == "Conflict") + " · 미승인 " + inputs.Count(x => x.Approval != "Approved"));
            }
            Label("05A 선택 초안 입력 준비", validation == null ? "미검증 · 입력 검증 버튼으로 확인" : validation.Readiness + " / 구조 " + validation.StructuralCount + " · 근거 " + validation.EvidenceCount + " · 승인 " + validation.ApprovalCount);
            if (store != null) Label("새 기록 폴더", store.OutputDirectory);
            EditorGUILayout.EndVertical();
        }

        private void DrawSources()
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("현재 원천 가져오기")) Run(() =>
            {
                if (!ConfirmReplace()) return;
                var imported = QAEconomyImporter.Import(projectRoot);
                snapshot = imported; snapshotPath = null; sourceDetail = null; validation = null;
                NewStore(); SetDrafts(QAEconomyStore.CreateDrafts(snapshot));
                notice = "현행 파일을 정적으로 읽었습니다. 런타임 적용값·출시 승인은 미확인입니다. 스냅샷과 초안은 새 버전 저장 버튼으로 보존하세요.";
            });
            if (GUILayout.Button("스냅샷 불러오기")) Run(LoadSnapshot);
            using (new EditorGUI.DisabledScope(snapshot == null))
                if (GUILayout.Button("스냅샷 새 파일 저장")) Run(() =>
                { EnsureStore(); snapshotPath = store.SaveSnapshot(snapshot); notice = "스냅샷 저장: " + snapshotPath; });
            EditorGUILayout.EndHorizontal();
            if (snapshot == null) { EditorGUILayout.HelpBox("자동 가져오기는 없습니다. 현재 원천 가져오기 또는 기존 05A 스냅샷을 선택하세요.", MessageType.Info); return; }
            Label("원천 지문", snapshot.SourceFingerprint); Label("스냅샷 내용 SHA256", snapshot.ContentHash);
            if (!string.IsNullOrEmpty(snapshotPath)) Label("선택 파일", snapshotPath);
            EditorGUI.BeginChangeCheck();
            sourceSearch = EditorGUILayout.TextField("ID·이름·단위 검색", sourceSearch);
            sourceFilter = EditorGUILayout.Popup("값 상태", sourceFilter, new[] { "전체", "Known", "Missing", "Unresolved", "Conflict", "NotApplicable" });
            if (EditorGUI.EndChangeCheck()) sourcePage = 0;
            var rows = (snapshot.Inputs ?? new List<QAEconomyInput>()).Where(x => x != null)
                .Where(x => Matches(sourceSearch, x.Id, x.Name, x.Category, x.Unit, x.CurrencyId))
                .Where(x => sourceFilter == 0 || (x.Value == null ? "Missing" : x.Value.State) == States[sourceFilter - 1]).ToList();
            PageControls(rows.Count, ref sourcePage);
            foreach (var input in rows.Skip(sourcePage * PageSize).Take(PageSize))
                if (GUILayout.Button(input.Id + " · " + input.Name + " · " + ValueLabel(input.Value) + " " + input.Unit, wrapButton)) sourceDetail = input;
            if (sourceDetail != null)
            {
                EditorGUILayout.Space(); EditorGUILayout.LabelField("선택 원천 상세 · 읽기 전용", EditorStyles.boldLabel);
                ShowInput(sourceDetail);
                using (new EditorGUI.DisabledScope(Draft == null))
                    if (GUILayout.Button("선택 원천을 별도 초안 입력으로 복사"))
                    {
                        var copy = JsonConvert.DeserializeObject<QAEconomyInput>(QAEconomyStore.ToJson(sourceDetail), QAEconomyStore.JsonSettings);
                        copy.Id = "draft." + sourceDetail.Id + "." + Guid.NewGuid().ToString("N").Substring(0, 8);
                        copy.References = copy.References ?? new List<string>();
                        if (!copy.References.Contains(sourceDetail.Id)) copy.References.Add(sourceDetail.Id);
                        copy.Approval = "Pending"; copy.ApprovalEvidence = "원천에서 복사한 분석 초안; 승인 재확인 필요";
                        Draft.Inputs = Draft.Inputs ?? new List<QAEconomyInput>(); Draft.Inputs.Add(copy); draftDetail = copy;
                        Changed(); tab = 1; notice = "고유 ID의 별도 초안 입력을 만들고 참조에 원천 ID를 보존했습니다. 원천 자동 대체(override)가 아니며 시작 상태는 원본 스냅샷을 참조합니다. 편집한 값은 현행 관측값이 아닙니다.";
                    }
            }
            showSources = EditorGUILayout.Foldout(showSources, "원천 파일 상태·재화·시작 기준", true);
            if (showSources)
            {
                foreach (var s in snapshot.Sources ?? new List<QAEconomySource>()) if (s != null) Label(s.Path, s.Status + " / SHA256 " + s.Sha256 + " / " + s.Error);
                foreach (var c in snapshot.Currencies ?? new List<QAEconomyCurrency>()) if (c != null) Label("재화 " + c.Id, c.DisplayName + " / " + c.Unit + " / " + c.StorageType + " / 최소단위 " + ValueLabel(c.MinimumUnit));
                foreach (var s in snapshot.Starts ?? new List<QAEconomyStart>()) if (s != null) Label("시작 " + s.Id, s.Name + " / " + s.Status + " / " + s.Condition);
                foreach (var note in snapshot.Notes ?? new List<string>()) Label("범위", note);
            }
        }

        private GUIStyle wrapButton => new GUIStyle(EditorStyles.miniButton) { wordWrap = true, alignment = TextAnchor.MiddleLeft };
        private void DrawScenario()
        {
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(snapshot == null))
                if (GUILayout.Button("기본 정책 초안 3종 새로 만들기"))
                    if (ConfirmReplace()) { SetDrafts(QAEconomyStore.CreateDrafts(snapshot)); notice = "미승인 DRAFT입니다. 임의 예산·접속 시간·광고 횟수를 채우지 않았습니다."; }
            if (GUILayout.Button("시나리오 불러오기")) Run(LoadScenario);
            using (new EditorGUI.DisabledScope(Draft == null))
                if (GUILayout.Button("시나리오 새 버전 저장")) Run(() =>
                {
                    EnsureStore(); var previousDraft = Draft; scenarioPath = store.SaveScenario(previousDraft);
                    drafts[draftIndex] = store.LoadScenario(scenarioPath); unsavedDrafts.Remove(previousDraft); draftDetail = null; validation = null;
                    notice = "기존 파일을 보존하고 새 DRAFT 버전을 저장했습니다: " + scenarioPath;
                });
            EditorGUILayout.EndHorizontal();
            if (Draft == null) { EditorGUILayout.HelpBox("원천을 가져오면 3개 정책 초안을 편집할 수 있습니다. 기존 시나리오만 먼저 불러오는 것도 가능합니다.", MessageType.Info); return; }
            int nextDraft = EditorGUILayout.Popup("선택 초안", draftIndex, drafts.Select(x => x == null ? "빈 초안" : x.Name ?? x.ScenarioId ?? "이름 없음").ToArray());
            if (nextDraft != draftIndex) { draftIndex = nextDraft; draftDetail = null; validation = null; scenarioPage = 0; GUI.FocusControl(null); }
            var d = Draft;
            Label("안정 ID / 저장 버전", d.ScenarioId + " / " + (d.Version.HasValue ? d.Version.ToString() : "미수집") + " / " + (d.RevisionId ?? "미저장"));
            Label("연결 스냅샷", d.SnapshotId + " / " + d.SnapshotFingerprint);
            if (snapshot != null && (d.SnapshotId != snapshot.SnapshotId || d.SnapshotFingerprint != snapshot.SourceFingerprint))
                EditorGUILayout.HelpBox("선택 원천과 초안의 스냅샷 연결이 다릅니다. 과거 원천 파일을 불러오거나 새 정책 초안을 만드세요. 자동 재연결하지 않습니다.", MessageType.Warning);
            EditorGUI.BeginChangeCheck();
            d.Name = EditorGUILayout.TextField("시나리오 이름", d.Name ?? "");
            d.StartId = Choice("시작 기준", d.StartId, (snapshot?.Starts ?? new List<QAEconomyStart>()).Where(x => x != null).Select(x => x.Id).ToArray());
            d.ReleaseAnalysis = EditorGUILayout.Toggle("출시 경제 분석용", d.ReleaseAnalysis);
            d.HistoricalSelection = EditorGUILayout.Toggle("과거 스냅샷 명시적 재현", d.HistoricalSelection);
            if (EditorGUI.EndChangeCheck()) Changed();
            EditorGUI.BeginChangeCheck();
            d.Approval = Choice("시나리오 승인 상태", d.Approval, Approvals);
            d.ApprovalEvidence = EditorGUILayout.TextField("승인 근거·판본·범위", d.ApprovalEvidence ?? "");
            if (EditorGUI.EndChangeCheck()) Changed(false);
            EditorGUILayout.HelpBox("신규 저장·튜토리얼 사건·Editor 디버그 상태를 구분합니다. 튜토리얼 지급액은 완료 잔액이 아닙니다. 초안 편집은 메모리에 있으므로 새 버전으로 저장하세요.", MessageType.Info);
            scenarioSearch = EditorGUILayout.TextField("초안 입력 검색", scenarioSearch);
            d.Inputs = d.Inputs ?? new List<QAEconomyInput>();
            var rows = d.Inputs.Where(x => x != null && Matches(scenarioSearch, x.Id, x.Name, x.Unit)).ToList();
            PageControls(rows.Count, ref scenarioPage);
            foreach (var input in rows.Skip(scenarioPage * PageSize).Take(PageSize))
                if (GUILayout.Button(input.Id + " · " + input.Name + " · " + ValueLabel(input.Value) + " " + input.Unit, wrapButton)) draftDetail = input;
            if (GUILayout.Button("입력 필드 추가"))
            { draftDetail = new QAEconomyInput { Id = "draft." + Guid.NewGuid().ToString("N").Substring(0, 8), Name = "새 입력", Category = "BehaviorAssumption" }; d.Inputs.Add(draftDetail); Changed(); }
            if (draftDetail != null && d.Inputs.Contains(draftDetail)) EditInput(draftDetail);
            DrawEvents(d);
            if (!string.IsNullOrEmpty(scenarioPath)) Label("마지막 선택·저장 파일", scenarioPath);
        }

        private void EditInput(QAEconomyInput input)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("초안 입력 상세 · 원천 파일은 변경하지 않음", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("초안 값은 원천·시작 잔액을 자동으로 대체하지 않습니다. 참조 ID는 출처 연결이며 계산 변환은 아닙니다.", wrap);
            input.Value = input.Value ?? new QAEconomyValue();
            EditorGUI.BeginChangeCheck();
            input.Id = EditorGUILayout.TextField("입력 ID", input.Id ?? "");
            input.Name = EditorGUILayout.TextField("표시명", input.Name ?? "");
            input.Category = EditorGUILayout.TextField("범주", input.Category ?? "");
            input.Value.State = Choice("값 상태", input.Value.State, States);
            string original = input.Value.Raw ?? (input.Value.Number.HasValue ? input.Value.Number.Value.ToString(CultureInfo.InvariantCulture) : "");
            string edited = EditorGUILayout.TextField("수치 원문 · 빈칸은 미정", original);
            if (edited != original)
            {
                input.Value.Raw = edited;
                decimal number;
                input.Value.Number = decimal.TryParse(edited, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number) ? (decimal?)number : null;
            }
            input.Value.Text = EditorGUILayout.TextField("문자 값·미정 이유", input.Value.Text ?? "");
            bool precisionKnown = EditorGUILayout.Toggle("소수 자릿수 지정", input.Value.DecimalPlaces.HasValue);
            input.Value.DecimalPlaces = precisionKnown ? (int?)EditorGUILayout.IntField("소수 자릿수", input.Value.DecimalPlaces ?? 0) : null;
            input.Unit = EditorGUILayout.TextField("단위", input.Unit ?? "");
            input.CurrencyId = EditorGUILayout.TextField("재화 ID", input.CurrencyId ?? "");
            input.TimeBasis = EditorGUILayout.TextField("시간 기준", input.TimeBasis ?? "");
            input.Condition = EditorGUILayout.TextField("적용·발생 조건", input.Condition ?? "");
            input.CommitPoint = EditorGUILayout.TextField("확정 시점", input.CommitPoint ?? "");
            input.Recurrence = EditorGUILayout.TextField("일회성·반복성", input.Recurrence ?? "");
            input.EventScope = EditorGUILayout.TextField("사건 범위", input.EventScope ?? "");
            input.Required = EditorGUILayout.Toggle("필수 입력", input.Required);
            input.IsDebug = EditorGUILayout.Toggle("Editor 디버그 전용", input.IsDebug);
            string references = EditorGUILayout.TextField("참조 ID · 세미콜론 구분", string.Join(";", input.References ?? new List<string>()));
            input.References = references.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToList();
            if (EditorGUI.EndChangeCheck()) { input.Approval = "Pending"; Changed(); }
            EditorGUI.BeginChangeCheck();
            input.Approval = Choice("입력 승인 상태", input.Approval, Approvals);
            input.ApprovalEvidence = EditorGUILayout.TextField("입력 승인 근거", input.ApprovalEvidence ?? "");
            if (EditorGUI.EndChangeCheck()) Changed();
            ShowProvenance(input.Provenance);
            showReferences = EditorGUILayout.Foldout(showReferences, "추가 근거 편집", true);
            if (showReferences)
            {
                input.Provenance = input.Provenance ?? new List<QAEconomyProvenance>();
                if (GUILayout.Button("행동 가정 근거 추가"))
                { input.Provenance.Add(new QAEconomyProvenance { EvidenceKind = "BehaviorAssumption", ExtractedUtc = DateTime.UtcNow.ToString("o") }); input.Approval = "Pending"; Changed(); }
                foreach (var p in input.Provenance.Where(x => x != null))
                {
                    EditorGUI.BeginChangeCheck();
                    p.EvidenceKind = EditorGUILayout.TextField("근거 종류", p.EvidenceKind ?? "");
                    p.SourcePath = EditorGUILayout.TextField("원천 상대 경로", p.SourcePath ?? "");
                    p.SourceSha256 = EditorGUILayout.TextField("원천 SHA256", p.SourceSha256 ?? "");
                    p.Location = EditorGUILayout.TextField("추출 위치·행/열", p.Location ?? "");
                    p.RecordId = EditorGUILayout.TextField("원천 레코드 ID", p.RecordId ?? "");
                    p.Member = EditorGUILayout.TextField("코드 멤버", p.Member ?? "");
                    if (EditorGUI.EndChangeCheck()) { input.Approval = "Pending"; Changed(); }
                }
            }
            if (GUILayout.Button("초안에서 이 입력 제거")) { Draft.Inputs.Remove(input); draftDetail = null; Changed(); }
            EditorGUILayout.EndVertical();
        }

        private void DrawEvents(QAEconomyScenario draft)
        {
            showEvents = EditorGUILayout.Foldout(showEvents, "시작 상태에 포함된 지급 / 이후 사건", true);
            if (!showEvents) return;
            draft.Events = draft.Events ?? new List<QAEconomyEventUse>();
            EditorGUILayout.HelpBox("일회성 지급은 같은 사건 범위에서 중복 반영하지 않습니다. 정상 반복 보상은 서로 다른 발생 ID·범위를 명시하세요.", MessageType.Info);
            if (GUILayout.Button("사건 사용 추가")) { draft.Events.Add(new QAEconomyEventUse { Id = "event-use." + Guid.NewGuid().ToString("N").Substring(0, 8) }); Changed(); }
            QAEconomyEventUse remove = null;
            foreach (var item in draft.Events.Where(x => x != null))
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox); EditorGUI.BeginChangeCheck();
                item.Id = EditorGUILayout.TextField("사용 ID", item.Id ?? "");
                item.EventInputId = EditorGUILayout.TextField("사건 입력 ID", item.EventInputId ?? "");
                item.Scope = EditorGUILayout.TextField("사건 범위", item.Scope ?? "");
                item.OccurrenceId = EditorGUILayout.TextField("발생 ID", item.OccurrenceId ?? "");
                item.IncludedInStart = EditorGUILayout.Toggle("시작 상태에 이미 포함", item.IncludedInStart);
                item.Enabled = EditorGUILayout.Toggle("사용", item.Enabled);
                if (EditorGUI.EndChangeCheck()) Changed();
                if (GUILayout.Button("이 사건 사용 제거")) remove = item;
                EditorGUILayout.EndVertical();
            }
            if (remove != null) { draft.Events.Remove(remove); Changed(); }
        }

        private void DrawValidation()
        {
            EditorGUILayout.HelpBox("검증 버튼은 현재 원천 지문을 다시 읽고 선택 입력·초안을 검사합니다. 미승인·누락 때문에 NOT_READY여도 초안 저장은 가능합니다. 계산 모델 탭의 선택 범위 판정은 별도이며 이 초안을 자동 승인하지 않습니다.", MessageType.Info);
            using (new EditorGUI.DisabledScope(snapshot == null || Draft == null))
            {
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("입력 검증")) Run(() => Validate(false));
                if (GUILayout.Button("입력 검증 + 새 보고서")) Run(() => Validate(true));
                EditorGUILayout.EndHorizontal();
            }
            if (!string.IsNullOrEmpty(reportPath))
            {
                Label("마지막 작성 보고서 · 현재 편집본과 다를 수 있음", reportPath);
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("HTML 보고서 열기")) Run(() => Application.OpenURL(new Uri(Path.Combine(reportPath, "report.html")).AbsoluteUri));
                if (GUILayout.Button("보고서 폴더")) Run(() => EditorUtility.RevealInFinder(reportPath));
                EditorGUILayout.EndHorizontal();
            }
            if (validation == null) return;
            EditorGUILayout.LabelField("현재 입력 계산 준비: " + validation.Readiness, EditorStyles.boldLabel);
            issueSearch = EditorGUILayout.TextField("필드·이유 검색", issueSearch);
            issueFilter = EditorGUILayout.Popup("문제 종류", issueFilter, new[] { "전체", "STRUCTURE", "EVIDENCE", "APPROVAL" });
            var rows = (validation.Issues ?? new List<QAEconomyValidationIssue>()).Where(x => x != null)
                .Where(x => issueFilter == 0 || x.Kind == new[] { "", "STRUCTURE", "EVIDENCE", "APPROVAL" }[issueFilter])
                .Where(x => Matches(issueSearch, x.Code, x.Field, x.InputId, x.Reason)).ToList();
            Label("검증 문제", rows.Count + "개 표시 · 게임 결함 수에 합산하지 않음");
            foreach (var issue in rows)
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                Label(issue.Kind + " / " + issue.Code, (issue.BlocksCalculation ? "계산 차단" : "안내") + " / " + issue.Field + " / " + issue.InputId);
                EditorGUILayout.LabelField(issue.Reason ?? "이유 정보 없음", wrap); ShowProvenance(issue.Provenance);
                EditorGUILayout.EndVertical();
            }
        }

        private void Validate(bool write)
        {
            var current = QAEconomyImporter.CheckCurrent(projectRoot, snapshot);
            validation = QAEconomyValidator.Validate(snapshot, Draft, current);
            if (write)
            {
                EnsureStore(); string directory = Path.Combine(store.OutputDirectory, "input-validation", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                var report = QAEconomyReportAdapter.Write(snapshot, Draft, validation, directory, projectRoot); reportPath = report.ReportDirectory;
                notice = "공통 writer로 새 HTML/JSON/경제 CSV를 작성했습니다. 계산 준비 상태: " + validation.Readiness;
            }
            else notice = "입력 검증 완료: " + validation.Readiness + " · 저장/게임 실행/경제 계산은 수행하지 않았습니다.";
        }

        private void LoadSnapshot()
        {
            if (!ConfirmReplace()) return;
            string path = EditorUtility.OpenFilePanel("05A 입력 스냅샷", Path.Combine(projectRoot, QAEconomyStore.RelativeOutputRoot), "json");
            if (string.IsNullOrEmpty(path)) return;
            EnsureStore(); var loaded = store.LoadSnapshot(path); snapshot = loaded; snapshotPath = path; sourceDetail = null;
            SetDrafts(QAEconomyStore.CreateDrafts(snapshot)); notice = "스냅샷을 읽었습니다. 현재 원본과의 차이는 입력 검증에서 확인합니다.";
        }
        private void LoadScenario()
        {
            string path = EditorUtility.OpenFilePanel("05A 시나리오 초안", Path.Combine(projectRoot, QAEconomyStore.RelativeOutputRoot), "json");
            if (string.IsNullOrEmpty(path)) return;
            EnsureStore(); var loaded = store.LoadScenario(path); drafts.Add(loaded); draftIndex = drafts.Count - 1;
            scenarioPath = path; draftDetail = null; validation = null; notice = "과거 파일을 수정하지 않고 초안을 불러왔습니다. 변경 내용은 새 버전으로 저장하세요.";
        }
        private void NewStore() => store = new QAEconomyStore(projectRoot, Path.Combine(projectRoot, QAEconomyStore.RelativeOutputRoot,
            DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-input-" + Guid.NewGuid().ToString("N").Substring(0, 8)));
        private void EnsureStore() { if (store == null) NewStore(); }
        private void SetDrafts(List<QAEconomyScenario> values)
        { drafts.Clear(); drafts.AddRange(values); unsavedDrafts.Clear(); foreach (var value in values) unsavedDrafts.Add(value); draftIndex = 0; draftDetail = null; scenarioPath = null; validation = null; }
        private bool ConfirmReplace() => unsavedDrafts.Count == 0 || EditorUtility.DisplayDialog("저장되지 않은 경제 초안", "현재 메모리 초안을 바꾸게 됩니다. 보존하려면 취소 후 새 버전으로 저장하세요.", "초안 교체", "취소");
        private void Changed(bool invalidateApproval = true)
        { validation = null; if (Draft != null) { unsavedDrafts.Add(Draft); if (invalidateApproval) Draft.Approval = "Pending"; } }
        private void Run(Action action) { try { action(); } catch (Exception error) { notice = QAReportWriter.Sanitize(error.Message); } }
        private static bool Matches(string query, params string[] values) => string.IsNullOrWhiteSpace(query) || values.Any(x => (x ?? "").IndexOf(query.Trim(), StringComparison.OrdinalIgnoreCase) >= 0);
        private void Label(string label, string value) { EditorGUILayout.LabelField(label, EditorStyles.miniBoldLabel); EditorGUILayout.LabelField(value ?? "정보 없음", wrap); }
        private void ShowInput(QAEconomyInput input)
        {
            Label(input.Id + " / " + input.Name, ValueLabel(input.Value) + " / 단위 " + input.Unit + " / 재화 " + input.CurrencyId + " / 시간 " + input.TimeBasis);
            Label("조건 / 확정 / 반복 / 범위", input.Condition + " / " + input.CommitPoint + " / " + input.Recurrence + " / " + input.EventScope);
            Label("승인", input.Approval + " / " + input.ApprovalEvidence);
            Label("참조", string.Join("; ", input.References ?? new List<string>())); ShowProvenance(input.Provenance);
            foreach (var candidate in input.Value?.Candidates ?? new List<QAEconomyCandidate>())
                if (candidate != null) { Label("상충 후보", ValueLabel(candidate.Value)); ShowProvenance(candidate.Provenance); }
        }
        private void ShowProvenance(IEnumerable<QAEconomyProvenance> values)
        {
            foreach (var p in values ?? Enumerable.Empty<QAEconomyProvenance>()) if (p != null)
                Label("원천 · " + p.EvidenceKind, p.SourcePath + " # " + p.Location + " / " + p.RecordId + " / " + p.Member + " / 행 " + p.Line + " 열 " + p.Column + "\nSHA256 " + p.SourceSha256 + " / " + p.ExtractedUtc);
        }
        private static string ValueLabel(QAEconomyValue value) => value == null ? "Missing · 값 없음" : value.State + " · " +
            (value.Number.HasValue ? value.Number.Value.ToString(CultureInfo.InvariantCulture) : value.Text ?? "수치 미확정");
        private static string Choice(string label, string current, string[] options)
        {
            var values = options.Where(x => x != null).Distinct().ToList();
            if (!values.Contains(current ?? "")) values.Insert(0, current ?? "");
            int index = values.IndexOf(current ?? "");
            return values[EditorGUILayout.Popup(label, index, values.Select(x => string.IsNullOrEmpty(x) ? "미지정" : x).ToArray())];
        }
        private static void PageControls(int count, ref int page)
        {
            int pages = Math.Max(1, (count + PageSize - 1) / PageSize); page = Math.Max(0, Math.Min(page, pages - 1));
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(page == 0)) if (GUILayout.Button("이전", GUILayout.Width(60))) page--;
            EditorGUILayout.LabelField(count + "개 · " + (page + 1) + "/" + pages + "쪽 (쪽당 " + PageSize + ")");
            using (new EditorGUI.DisabledScope(page >= pages - 1)) if (GUILayout.Button("다음", GUILayout.Width(60))) page++;
            EditorGUILayout.EndHorizontal();
        }
    }
}
#endif
