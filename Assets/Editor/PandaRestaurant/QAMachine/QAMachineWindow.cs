#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using PandaRestaurant.Editor.QAMachine.AutoPlay;

namespace PandaRestaurant.Editor.QAMachine
{
    /// <summary>Draft selection, current execution, and read-only history have independent state.</summary>
    public sealed class QAMachineWindow : EditorWindow
    {
        [Serializable] private sealed class SelectionState
        {
            public string Id;
            public bool Selected;
            public int Iterations = 100;
        }
        private static readonly string[] Areas = { "요약", "기능 검사", "플레이·화면", "경제·성장 준비", "실행 기록", "자동 플레이" };
        private static readonly string[] EnvironmentLabels = { "MODE A · 격리 검사", "MODE B · 원본 메모리 Play" };
        private static readonly string[] ModeLabels = { "정상 반복", "경계 상황", "시드 랜덤", "복합 스트레스" };
        private static readonly QAMode[] Modes = { QAMode.Normal, QAMode.Boundary, QAMode.Random, QAMode.Combined };
        private static readonly string[] ConnectionLabels = { "연결 전체", "연결됨", "미연결" };
        private static readonly string[] MethodLabels = { "검사 방법 전체", "고정 NUnit Fixture", "시드·메모리 거래", "실제 프레임 관찰", "미연결" };
        private static readonly string[] SupportModeLabels = { "지원 방식 전체", "정상", "경계", "시드 랜덤", "복합" };
        private static readonly string[] ResultLabels = { "결과 전체", "PASS", "FAIL", "SUSPECTED", "BLOCKED", "INCONCLUSIVE", "NOT RUN", "기록 없음" };
        private static readonly string[] HistoryLabels = { "전체 판정 전체", "PASS", "FAIL", "SUSPECTED", "BLOCKED", "INCONCLUSIVE", "NOT RUN", "손상된 기록" };
        [SerializeField] private QARunSettings settings = new QARunSettings();
        [SerializeField] private List<SelectionState> selection = new List<SelectionState>();
        [SerializeField] private bool[] expandedGroups;
        [SerializeField] private int area, connectionFilter, methodFilter, supportModeFilter, resultFilter, historyVerdict;
        [SerializeField] private string search = "", detailId, issueId, historySearch = "", historyEnvironment = "", historyMode = "";
        [SerializeField] private bool selectedOnly, showSettings, showCurrentResults, showDeveloper;
        [SerializeField] private bool showUiFoundation;
        [SerializeField] private float autoPlayMinutes = 10f;
        private QAScenarioDefinition[] catalog = Array.Empty<QAScenarioDefinition>();
        private string[] groupIds = Array.Empty<string>();
        private List<QAScenarioDefinition> visible = new List<QAScenarioDefinition>();
        private QASelectionPlan draftPlan;
        private bool draftDirty = true;
        private QARunSummary currentSummary;
        private QAHistoryStore history;
        private QAHistoricalRun historicalDetail;
        private bool toolVerificationPreview;
        private readonly Dictionary<string, QAHistoryEntry> recentRuns = new Dictionary<string, QAHistoryEntry>(StringComparer.Ordinal);
        private readonly Dictionary<string, QAScenarioSummary> recentResults = new Dictionary<string, QAScenarioSummary>(StringComparer.Ordinal);
        private AuditReference audit;
        private QAEconomyPanel economyPanel;
        private QAUiCenterPanel uiPanel;
        private Vector2 bodyScroll, listScroll, detailScroll, historyScroll;
        private GUIStyle wrapLabel, wrapButton;
        private string message;
        private AP01PoolAssetValidator.Row[] autoPlayAssetRows;

        [MenuItem("Tools/Panda Restaurant/QA Machine/통합 QA 시뮬레이터")]
        public static void Open()
        {
            var window = GetWindow<QAMachineWindow>();
            window.titleContent = new GUIContent("통합 QA 시뮬레이터");
            window.minSize = new Vector2(680, 620);
            window.Show();
        }

        // Explicit preview never writes Controller.Report or imports a selection.
        public static void OpenToolVerification(string reportJsonPath)
        {
            Open();
            var window = GetWindow<QAMachineWindow>();
            window.historicalDetail = QAHistoryStore.LoadFile(reportJsonPath);
            window.toolVerificationPreview = true;
            window.area = 4;
            window.draftDirty = true;
            window.Repaint();
        }

        private void OnEnable()
        {
            settings = settings ?? new QARunSettings();
            selection = selection ?? new List<SelectionState>();
            catalog = QAScenarioRegistry.All.ToArray();
            groupIds = catalog.Select(x => x.GroupId).Distinct().ToArray();
            if (expandedGroups == null || expandedGroups.Length != groupIds.Length)
                expandedGroups = Enumerable.Repeat(true, groupIds.Length).ToArray();
            foreach (var definition in catalog)
                if (FindSelection(definition.Id) == null)
                    selection.Add(new SelectionState { Id = definition.Id, Iterations = Math.Min(100, Math.Max(1, definition.MaxIterations)) });
            history = new QAHistoryStore(Path.Combine(ProjectRoot, "Logs", "QAMachineRuns"));
            audit = AuditReference.Load(ProjectRoot);
            RefreshHistory();
            UpdateCurrentSummary();
            draftDirty = true;
            QAMachineController.Changed -= OnChanged;
            QAMachineController.Changed += OnChanged;
            QAEconomyModelController.Changed -= Repaint;
            QAEconomyModelController.Changed += Repaint;
            QAEconomyCenterController.Changed -= OnCenterChanged;
            QAEconomyCenterController.Changed += OnCenterChanged;
            QAUiCenterController.Changed -= OnUiChanged;
            QAUiCenterController.Changed += OnUiChanged;
            QA04A0SafeUiVerification.LoadLatestToolEvidence();
        }

        private void OnDisable()
        {
            economyPanel?.OnOwnerWindowClosed();
            uiPanel?.OnOwnerWindowClosed();
            QAUiCenterController.Changed -= OnUiChanged;
            QAEconomyCenterController.Changed -= OnCenterChanged;
            QAMachineController.Changed -= OnChanged;
            QAEconomyModelController.Changed -= Repaint;
            QAEconomyModelController.Stop();
        }
        private void OnChanged()
        {
            UpdateCurrentSummary();
            if (!QAMachineController.IsRunning) RefreshHistory();
            Repaint();
        }
        private void OnCenterChanged()
        {
            if (!QAEconomyCenterController.IsRunning) RefreshHistory();
            Repaint();
        }
        private void OnUiChanged()
        {
            if (!QAUiCenterController.IsRunning) RefreshHistory();
            Repaint();
        }
        public static void OpenEconomyObservation()
        {
            Open();
            var window = GetWindow<QAMachineWindow>();
            if (window.economyPanel == null) window.economyPanel = new QAEconomyPanel();
            window.economyPanel.ShowObservation(); window.area = 3; window.Repaint();
        }
        private static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);
        private SelectionState FindSelection(string id) => selection.FirstOrDefault(x => x != null && x.Id == id);
        private List<QASelection> Selected() => selection.Where(x => x != null && x.Selected)
            .Select(x => new QASelection { ScenarioId = x.Id, Iterations = x.Iterations }).ToList();
        private void UpdateCurrentSummary() => currentSummary = QAMachineController.Report == null ? null :
            QARunPresentation.Build(QAMachineController.Report, QAMachineController.IsRunning);

        private void RefreshHistory()
        {
            if (history == null) return;
            history.Refresh();
            recentRuns.Clear(); recentResults.Clear();
            foreach (var entry in history.Entries)
            {
                if (entry.IsCorrupt || entry.Summary == null || entry.Summary.IsSelfTest == true) continue;
                foreach (var row in entry.Summary.Scenarios)
                    if (!string.IsNullOrEmpty(row.Id) && row.Requested.GetValueOrDefault() > 0 && !recentRuns.ContainsKey(row.Id))
                    { recentRuns[row.Id] = entry; recentResults[row.Id] = row; }
            }
            draftDirty = true;
        }
        private void RefreshDraft()
        {
            if (!draftDirty) return;
            visible = catalog.Where(Visible).ToList();
            draftPlan = QASelectionPlan.Analyze(settings, Selected(), catalog,
                new HashSet<string>(visible.Select(x => x.Id), StringComparer.Ordinal));
            draftDirty = false;
        }
        private void OnGUI()
        {
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
            {
                if (AP01RunController.HasOwnedRun) { AP01RunController.Stop(); Event.current.Use(); }
                else if (QAUiCenterController.IsRunning) { QAUiCenterController.Stop(); Event.current.Use(); }
                else if (QAEconomyCenterController.IsRunning) { economyPanel?.StopObservation(); Event.current.Use(); }
                else if (QAEconomyModelController.IsRunning) { QAEconomyModelController.Stop(); Event.current.Use(); }
                else if (QAMachineController.IsRunning) { QAMachineController.Stop(); Event.current.Use(); }
            }
            if (wrapLabel == null)
            {
                wrapLabel = new GUIStyle(EditorStyles.label) { wordWrap = true };
                wrapButton = new GUIStyle(EditorStyles.miniButton) { wordWrap = true, alignment = TextAnchor.MiddleLeft };
            }
            RefreshDraft();
            EditorGUILayout.LabelField("모두의 레스토랑 · 통합 QA 시뮬레이터", EditorStyles.boldLabel);
            if (QAEconomyModelController.IsRunning)
            {
                EditorGUILayout.LabelField("경제 모델 진행 중 · 메모리 계산 / 내부 사건 " + QAEconomyModelController.Result.Counts.Attempted, wrapLabel);
                if (GUILayout.Button("경제 모델 중단 요청 (Esc)")) QAEconomyModelController.Stop();
            }
            if (area == 3)
            {
                EditorGUILayout.LabelField("경제 입력 영역 · 기능 QA 선택·MODE·현재 결과는 별도로 보존합니다.", wrapLabel);
                if (QAMachineController.IsRunning && GUILayout.Button("진행 중인 기능 QA 중단 요청 (Esc)")) QAMachineController.Stop();
            }
            else if (area == 5)
            {
                EditorGUILayout.LabelField("자동 플레이 준비 영역 · 기능 검사와 경제 실험은 기존 메뉴에서 사용합니다.", wrapLabel);
                if (QAMachineController.IsRunning && GUILayout.Button("진행 중인 기능 QA 중단 요청 (Esc)")) QAMachineController.Stop();
            }
            else { DrawCurrentHeader(); DrawPlanBar(); }
            int nextArea = GUILayout.Toolbar(area, Areas, GUILayout.Height(28));
            if (nextArea != area) { GUI.FocusControl(null); area = nextArea; draftDirty = true; RefreshDraft(); }
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Warning);
            if (area == 1 || area == 2) DrawCatalog();
            else
            {
                bodyScroll = EditorGUILayout.BeginScrollView(bodyScroll);
                if (area == 0) DrawOverview(); else if (area == 3) DrawEconomy(); else if (area == 5) DrawAutoPlayPreparation(); else DrawHistory();
                EditorGUILayout.EndScrollView();
            }
        }
        private void DrawAutoPlayPreparation()
        {
            EditorGUILayout.LabelField("자동 플레이 · 준비 중", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("실제 Stage1 자동 플레이와 외부 요청 차단·정리의 Unity 검증이 완료되지 않아 시작할 수 없습니다. 기존 수동 세션은 자동으로 인계받지 않습니다.", MessageType.Warning);
            EditorGUILayout.LabelField("예정 플레이", "일반층 · 목표 구매 우선 · 무과금 · 광고 미이용");
            EditorGUILayout.LabelField("시작 상태", "Stage1 검수용 통제 메모리 · 실제 신규 계정 아님");
            EditorGUILayout.LabelField("목표 가구", "우든 클래식 테이블02 · TABLE01_02");
            using (new EditorGUI.DisabledScope(AP01RunController.HasOwnedRun))
                autoPlayMinutes = Mathf.Clamp(EditorGUILayout.FloatField("플레이 시간 (분)", autoPlayMinutes), 0.1f, 30f);
            EditorGUILayout.LabelField("실행 상태", AP01RunController.Status);
            if (GUILayout.Button("개발 검증 준비 상태 확인 (Play 실행 안 함)"))
            {
                message = AP01RunController.CheckDevelopmentReadiness();
                autoPlayAssetRows = null;
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                    message += "\n자산 판정은 Edit Mode에서만 실행합니다.";
                else
                {
                    try { autoPlayAssetRows = AP01PoolAssetValidator.InspectAll(); }
                    catch (Exception ex) { message += "\n자산 판정 미완료: " + ex.GetType().Name; }
                }
            }
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Info);
            // Loading referenced Unity assets may run deserialization/lifecycle
            // callbacks. Keep this new diagnostic unavailable until those
            // paths have been reviewed; the previous result remains visible.
            using (new EditorGUI.DisabledScope(true))
            if (GUILayout.Button("풀 자산만 확인·기록 (안전 경로 확인 중)"))
            {
                autoPlayAssetRows = null;
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                    message = "자산 확인은 컴파일·갱신이 끝난 Edit Mode에서만 가능합니다.";
                else
                {
                    try
                    {
                        autoPlayAssetRows = AP01PoolAssetValidator.InspectAllAndRecord();
                        message = string.IsNullOrEmpty(AP01PoolAssetValidator.LastEvidenceError)
                            ? "풀 자산 확인 기록: " + AP01PoolAssetValidator.LastEvidencePath
                            : "풀 자산 기록 실패: " + AP01PoolAssetValidator.LastEvidenceError;
                    }
                    catch (Exception ex) { message = "풀 자산 확인 실패: " + ex.GetType().Name; }
                }
            }
            if (autoPlayAssetRows != null)
            {
                EditorGUILayout.LabelField("풀 자산 기본 확인 · 전체 실행 승인과 별도", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("확인 그룹", autoPlayAssetRows.Length + " / 11");
                EditorGUILayout.LabelField("자산 기본 조건 충족", autoPlayAssetRows.Count(r => r.BasicAssetChecksPass) + " / 11");
                EditorGUILayout.LabelField("전체 실행 승인", autoPlayAssetRows.Count(r => r.BasicAssetChecksPass && r.SourceConfigurationMatches && r.ExecutableOwnershipReviewed) + " / 11");
                foreach (var row in autoPlayAssetRows)
                    EditorGUILayout.LabelField(row.Group + " · " + row.BasicAssetsPassed + "/" + row.Candidates + " · " + row.FirstFailure, wrapLabel);
                EditorGUILayout.HelpBox("이 검사는 프리팹을 생성하거나 실행을 시작하지 않습니다. 자산 기본 확인만으로 생성·대여·정리의 안전성이 승인되지는 않습니다.", MessageType.Warning);
            }
            var observation = AP01RunController.Current;
            if (observation != null)
            {
                EditorGUILayout.LabelField("경과 시간", observation.PlaySeconds.ToString("F1") + "초");
                EditorGUILayout.LabelField("현재 코인", observation.Gold.HasValue ? observation.Gold.Value.ToString("N0") : "미수집");
                EditorGUILayout.LabelField("누적 양수 재화", observation.LifetimeIncome.HasValue ? observation.LifetimeIncome.Value.ToString("N0") : "미수집");
                EditorGUILayout.LabelField("목표 보유·배치", (observation.GoalOwned?.ToString() ?? "미수집") + " / " + (observation.GoalEquipped?.ToString() ?? "미수집"));
                EditorGUILayout.LabelField("최근 행동", AP01RunController.LastEvent ?? "아직 없음", wrapLabel);
            }
            using (new EditorGUI.DisabledScope(!AP01RunController.RuntimeValidated || AP01RunController.HasOwnedRun))
                if (GUILayout.Button("자동 플레이 시작"))
                    if (!AP01RunController.Start(autoPlayMinutes * 60d, "TABLE01_02", out string reason)) message = reason;
            using (new EditorGUI.DisabledScope(!AP01RunController.HasOwnedRun))
                if (GUILayout.Button("자동 플레이 중단 (Esc)")) AP01RunController.Stop();
            string report = Path.Combine(AP01RunController.ReportDirectory, "autoplay-report.html");
            using (new EditorGUI.DisabledScope(!File.Exists(report)))
                if (GUILayout.Button("최근 자동 플레이 보고서 열기")) Application.OpenURL(new Uri(Path.GetFullPath(report)).AbsoluteUri);
        }
        private void DrawCurrentHeader()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            if (currentSummary == null)
            {
                EditorGUILayout.LabelField("기능 검사: 현재 실행 없음 · 이 Editor의 결과 없음 (NOT RUN)", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("기능 검사 준비 상태: 미확인 · 경제·화면 결과는 각 영역에 표시합니다. 저장된 과거 결과는 실행 기록에서 확인하세요.", wrapLabel);
            }
            else
            {
                EditorGUILayout.LabelField((QAMachineController.IsRunning ? "현재 기능 실행 ID: " : "마지막 기능 실행 ID: ") + QARunPresentation.Text(currentSummary.RunId), wrapLabel);
                if (currentSummary.IsSelfTest == true) EditorGUILayout.LabelField("도구 자체검증 · 게임 실행 결과 아님", EditorStyles.boldLabel);
                EditorGUILayout.LabelField((QAMachineController.IsRunning ? "기능 검사 진행: " : "기능 검사 현재 실행 없음 · 마지막 상태: ") + currentSummary.PhaseLabel + "  |  기능 판정: " + currentSummary.VerdictLabel, EditorStyles.boldLabel);
                EditorGUILayout.LabelField(currentSummary.Reason ?? "판정 이유 정보 없음", wrapLabel);
                EditorGUILayout.LabelField("요청 " + C(currentSummary.Requested) + " · 시작 " + C(currentSummary.Started) +
                    " · 종료 처리 " + C(currentSummary.Completed) + " · 시작 전 차단 " + C(currentSummary.BlockedBeforeStart), wrapLabel);
                EditorGUILayout.LabelField(ResultCounts(currentSummary), wrapLabel);
                if (QAMachineController.IsRunning)
                {
                    Rect rect = GUILayoutUtility.GetRect(1, 18, GUILayout.ExpandWidth(true));
                    EditorGUI.ProgressBar(rect, Mathf.Clamp01(QAMachineController.Progress),
                        "요청 반복 기준 · " + (QAMachineController.CurrentLabel ?? "실행 중"));
                }
            }
            EditorGUILayout.EndVertical();
        }
        private void DrawPlanBar()
        {
            EditorGUILayout.LabelField("다음 기능 검사 계획: " + draftPlan.SelectedCount + "개 선택 / " + draftPlan.RequestedIterations.ToString("N0") +
                "회 · 필터로 숨김 " + draftPlan.HiddenSelectedCount + "개 · 제외 사유 " + draftPlan.Excluded.Count + "건", wrapLabel);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(QAMachineController.IsRunning || !draftPlan.CanStart))
                if (GUILayout.Button(new GUIContent("계획대로 시작", "표시한 ID·반복·환경·방식·시드의 복사본으로 시작합니다. 준비 상태는 시작 시 검사합니다."), GUILayout.Height(25))) StartSelected();
            using (new EditorGUI.DisabledScope(!QAMachineController.IsRunning))
                if (GUILayout.Button("중단 요청 (Esc)", GUILayout.Height(25))) QAMachineController.Stop();
            if (GUILayout.Button("선택·제외 사유 확인", GUILayout.Height(25))) { area = 0; draftDirty = true; }
            EditorGUILayout.EndHorizontal();
            if (QAMachineController.IsRunning)
                EditorGUILayout.LabelField("실행 계획 고정됨 · 필터·기록 조회는 현재 조건을 바꾸지 않습니다. 동기 Fixture는 현재 호출이 반환된 뒤 중단·정리합니다.", wrapLabel);
        }
        private void DrawOverview()
        {
            EditorGUILayout.LabelField("검사 범위", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("등록 " + catalog.Length + " · 연결 " + catalog.Count(x => x.IsSupported) +
                " · 미연결 " + catalog.Count(x => !x.IsSupported) + " · 그룹 " + groupIds.Length, wrapLabel);
            EditorGUILayout.HelpBox("연결은 코드가 호출 가능하다는 정적 정보입니다. 현재 환경에서 실행 가능한지는 아직 확인하지 않았습니다. PASS는 명시된 검사 범위의 결과이며 게임 전체의 무결함을 뜻하지 않습니다.", MessageType.Info);
            DrawSettings(true); DrawPlanDetails();
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(QAMachineController.IsRunning ? "현재 기능 검사 진행 결과" : "마지막 기능 검사 결과", EditorStyles.boldLabel);
            DrawReportButtons(QAMachineController.LastReportDirectory);
            if (currentSummary == null)
            {
                EditorGUILayout.LabelField("현재 메모리 결과가 없습니다. Editor 재로드 이전에 저장된 결과는 실행 기록에서 확인하세요.", wrapLabel);
                return;
            }
            DrawSummary(currentSummary);
            showCurrentResults = EditorGUILayout.Foldout(showCurrentResults, "현재 항목 결과·결함 상세", true);
            if (!showCurrentResults) return;
            DrawScenarioResults(currentSummary);
            foreach (var issue in QAMachineController.Report.Issues) DrawIssue(issue);
        }
        private void DrawSettings(bool advanced)
        {
            using (new EditorGUI.DisabledScope(QAMachineController.IsRunning))
            {
                EditorGUI.BeginChangeCheck();
                EditorGUILayout.BeginHorizontal();
                settings.Environment = (QAEnvironment)EditorGUILayout.Popup((int)settings.Environment, EnvironmentLabels);
                settings.Mode = Modes[Math.Max(0, EditorGUILayout.Popup(Math.Max(0, Array.IndexOf(Modes, settings.Mode)), ModeLabels))];
                EditorGUILayout.EndHorizontal();
                settings.BaseSeed = EditorGUILayout.IntField("계획의 기본 시드", settings.BaseSeed);
                if (advanced)
                {
                    showSettings = EditorGUILayout.Foldout(showSettings, "시간·중단·기록·메모리 제한", true);
                    if (showSettings)
                    {
                        settings.MaxSeconds = Clamp(EditorGUILayout.DoubleField("최대 실행 시간 (초)", settings.MaxSeconds), 1, 7200, 300);
                        settings.StopOnIssue = EditorGUILayout.Toggle("이상 징후 발견 시 중단", settings.StopOnIssue);
                        settings.MaxIssues = Mathf.Clamp(EditorGUILayout.IntField("최대 고유 오류 기록 수", settings.MaxIssues), 1, 10000);
                        settings.MaxMemoryGrowthMB = Mathf.Clamp(EditorGUILayout.IntField("메모리 증가 제한 (MB)", settings.MaxMemoryGrowthMB), 16, 4096);
                        settings.MaxStepMilliseconds = Clamp(EditorGUILayout.DoubleField("실행 단위 시간 제한 (ms)", settings.MaxStepMilliseconds), 10, 10000, 1000);
                    }
                }
                if (EditorGUI.EndChangeCheck()) draftDirty = true;
            }
            EditorGUILayout.LabelField("현재 준비: 미확인 · 시작 시 기존 안전 검사 적용 · 반복·시드 변경은 다음 실행 계획에만 적용", wrapLabel);
        }
        private void DrawPlanDetails()
        {
            RefreshDraft();
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("선택 계획 확인", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(settings.Environment + " / " + settings.Mode + " / 기본 시드 " + settings.BaseSeed +
                " · 선택 " + draftPlan.SelectedCount + "개 / 요청 " + draftPlan.RequestedIterations.ToString("N0") + "회", wrapLabel);
            EditorGUILayout.LabelField("반복 1회는 항목마다 다릅니다. 고정 Fixture 호출·메모리 거래·프레임 관찰을 구분하며 NUnit case 수와 같지 않습니다.", wrapLabel);
            if (draftPlan.Excluded.Count > 0)
            {
                EditorGUILayout.HelpBox("다음 선택을 조용히 제외하지 않습니다. 환경·방식·반복 수를 수정하거나 해당 선택을 해제해야 시작할 수 있습니다.", MessageType.Warning);
                foreach (var excluded in draftPlan.Excluded)
                {
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.LabelField(excluded.ScenarioId + ": " + excluded.Reason, wrapLabel);
                    using (new EditorGUI.DisabledScope(QAMachineController.IsRunning))
                        if (GUILayout.Button("해제", GUILayout.Width(45)))
                        { foreach (var item in selection.Where(x => x != null && x.Id == excluded.ScenarioId)) item.Selected = false; draftDirty = true; }
                    EditorGUILayout.EndHorizontal();
                }
            }
            using (new EditorGUI.DisabledScope(QAMachineController.IsRunning))
                if (GUILayout.Button("숨겨진 선택까지 모두 해제")) ClearSelection();
            foreach (var item in selection.Where(x => x != null && x.Selected))
            {
                var definition = catalog.FirstOrDefault(x => x.Id == item.Id);
                EditorGUILayout.BeginHorizontal();
                string name = definition?.Name ?? "카탈로그에 없는 항목";
                EditorGUILayout.LabelField(item.Id + " · " + name + " · " + item.Iterations + "회" +
                    (visible.Any(x => x.Id == item.Id) ? "" : " [필터로 숨김]"), wrapLabel);
                if (definition != null && GUILayout.Button("상세", GUILayout.Width(45)))
                { detailId = item.Id; area = 1; draftDirty = true; }
                using (new EditorGUI.DisabledScope(QAMachineController.IsRunning))
                    if (GUILayout.Button("해제", GUILayout.Width(45))) { item.Selected = false; draftDirty = true; }
                EditorGUILayout.EndHorizontal();
            }
        }
        private void DrawCatalog()
        {
            bool wide = position.width >= 1000;
            if (!wide) bodyScroll = EditorGUILayout.BeginScrollView(bodyScroll);
            if (area == 2)
            {
                EditorGUILayout.HelpBox("플레이·화면: 현재 연결된 실제 프레임 관찰만 표시합니다. 자동 조작·AI 완주·화면 이동 전체 검증은 준비되지 않았습니다. MODE B는 원본 Stage1 메모리 Play 세션이 필요합니다.", MessageType.Info);
                if (uiPanel == null) uiPanel = new QAUiCenterPanel();
                uiPanel.Draw(wrapLabel);
                DrawUiFoundation();
            }
            DrawSettings(false);
            EditorGUI.BeginChangeCheck();
            search = EditorGUILayout.TextField("기능 검색", search);
            EditorGUILayout.BeginHorizontal();
            connectionFilter = EditorGUILayout.Popup(connectionFilter, ConnectionLabels);
            methodFilter = EditorGUILayout.Popup(methodFilter, MethodLabels);
            supportModeFilter = EditorGUILayout.Popup(supportModeFilter, SupportModeLabels);
            resultFilter = EditorGUILayout.Popup(resultFilter, ResultLabels);
            EditorGUILayout.EndHorizontal();
            selectedOnly = EditorGUILayout.ToggleLeft("선택한 항목만 보기 (선택은 유지)", selectedOnly);
            if (EditorGUI.EndChangeCheck()) draftDirty = true;
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("필터 초기화")) { search = ""; connectionFilter = methodFilter = supportModeFilter = resultFilter = 0; selectedOnly = false; draftDirty = true; }
            if (GUILayout.Button("펼치기")) SetExpansion(true);
            if (GUILayout.Button("접기")) SetExpansion(false);
            using (new EditorGUI.DisabledScope(QAMachineController.IsRunning))
            {
                if (GUILayout.Button("보이는 적격 항목 선택")) SelectVisible();
                if (GUILayout.Button("전체 해제")) ClearSelection();
            }
            EditorGUILayout.EndHorizontal();
            RefreshDraft();
            EditorGUILayout.LabelField("표시 " + visible.Count + "개 · 선택 중 숨김 " + draftPlan.HiddenSelectedCount +
                "개 · 최근 결과는 항목 판정과 해당 실행의 전체 판정을 함께 표시", wrapLabel);
            if (wide) EditorGUILayout.BeginHorizontal();
            EditorGUILayout.BeginVertical(wide ? GUILayout.Width(position.width * 0.60f) : GUILayout.ExpandWidth(true));
            listScroll = EditorGUILayout.BeginScrollView(listScroll, wide ? GUILayout.ExpandHeight(true) : GUILayout.Height(Math.Max(120, position.height * 0.25f)));
            foreach (string id in groupIds) DrawGroup(id);
            if (visible.Count == 0) EditorGUILayout.LabelField("필터에 맞는 항목이 없습니다. 기존 선택은 유지됩니다.", wrapLabel);
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, wide ? GUILayout.ExpandHeight(true) : GUILayout.Height(165));
            detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
            DrawDetail();
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
            if (wide) EditorGUILayout.EndHorizontal();
            if (!wide) EditorGUILayout.EndScrollView();
        }

        private void DrawUiFoundation()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            showUiFoundation = EditorGUILayout.Foldout(showUiFoundation, "04A0 · 기존 도구 검사 근거", true);
            if (showUiFoundation)
            {
                EditorGUILayout.LabelField("기반: 소유권 준비 검사 · 단계 진행 · 중단/시간 제한 · 소유 자원 정리 · 세션 증거", wrapLabel);
                EditorGUILayout.LabelField("계획: 열기 → 입장 관찰 → 닫기 → 재진입 → 재입장 관찰 → 최종 닫기/정리", wrapLabel);
                EditorGUILayout.HelpBox("생산 어댑터 차단: 사운드·글꼴·상위 화면·입력·콜백/저장 경계의 소유권이 미확정입니다. 이 과거 선언 경로는 계속 차단됩니다. 위 06A의 소유 실행은 별도 준비 조건을 확인합니다. MODE B와 별도이며 게임 연결 수에 포함하지 않습니다.", MessageType.Warning);
                EditorGUILayout.LabelField(QA04A0SafeUiVerification.LastSummary, wrapLabel);
                using (new EditorGUI.DisabledScope(true))
                    GUILayout.Button("실제 토큰 교환소 실행 · 차단됨");
                using (new EditorGUI.DisabledScope(QAMachineController.IsRunning || QAEconomyModelController.IsRunning || QAEconomyCenterController.IsRunning || QAUiCenterController.IsRunning || QA04A0SafeUiVerification.IsRunning
                    || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating))
                {
                    if (GUILayout.Button("도구 전용 대역 검증 · 실제 게임 UI 실행 없음"))
                    {
                        try { QA04A0SafeUiVerification.RunToolChecks(); }
                        catch (Exception error) { message = "04A0 도구 검증 오류: " + QAReportWriter.Sanitize(error.Message); }
                        Repaint();
                    }
                }
                if (!string.IsNullOrEmpty(QA04A0SafeUiVerification.LastReportPath)
                    && GUILayout.Button("04A0 도구 검증 기록 보기"))
                    OpenToolVerification(QA04A0SafeUiVerification.LastReportPath);
                EditorGUILayout.LabelField("실제 화면·입력·애니메이션 및 작은/넓은 창 가독성은 미검증입니다.", EditorStyles.miniLabel);
            }
            EditorGUILayout.EndVertical();
        }
        private bool Visible(QAScenarioDefinition d)
        {
            if (area == 2 && d.Environment != QAEnvironment.Stage1MemoryPlay) return false;
            if (connectionFilter == 1 && !d.IsSupported || connectionFilter == 2 && d.IsSupported) return false;
            if (methodFilter > 0 && MethodIndex(d) != methodFilter) return false;
            if (supportModeFilter > 0 && (!d.IsSupported || (d.SupportedModes & Modes[supportModeFilter - 1]) == 0)) return false;
            if (selectedOnly && FindSelection(d.Id)?.Selected != true) return false;
            if (resultFilter > 0)
            {
                bool found = recentResults.TryGetValue(d.Id, out var recent);
                if (resultFilter == 7 ? found : !found || recent.Verdict != ResultLabels[resultFilter].Replace(" ", "_")) return false;
            }
            return string.IsNullOrWhiteSpace(search) ||
                (d.Id + " " + d.GroupName + " " + d.Name + " " + d.Description).IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
        }
        private void DrawGroup(string id)
        {
            var rows = visible.Where(x => x.GroupId == id).ToList();
            if (rows.Count == 0) return;
            int index = Array.IndexOf(groupIds, id);
            var group = catalog.Where(x => x.GroupId == id).ToArray();
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            expandedGroups[index] = EditorGUILayout.Foldout(expandedGroups[index],
                id + " · " + group[0].GroupName + " (표시 " + rows.Count + "/" + group.Length +
                ", 선택 " + group.Count(x => FindSelection(x.Id)?.Selected == true) + ")", true);
            if (expandedGroups[index] || !string.IsNullOrWhiteSpace(search))
                foreach (var d in rows) DrawScenario(d);
            EditorGUILayout.EndVertical();
        }
        private void DrawScenario(QAScenarioDefinition d)
        {
            var item = FindSelection(d.Id);
            bool eligible = QASelectionPlan.EligibilityReason(d, settings) == null;
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(QAMachineController.IsRunning || !eligible && !item.Selected))
            {
                bool chosen = GUILayout.Toggle(item.Selected, GUIContent.none, GUILayout.Width(18));
                if (chosen != item.Selected) { item.Selected = chosen; draftDirty = true; }
            }
            if (GUILayout.Button(new GUIContent(d.Name, d.Description), wrapButton, GUILayout.MinHeight(32))) { GUI.FocusControl(null); detailId = d.Id; detailScroll = Vector2.zero; }
            GUILayout.Label((d.IsSupported ? "연결됨" : "미연결") + "\n" + ShortMethod(d), EditorStyles.miniLabel, GUILayout.Width(78));
            string latest = recentResults.TryGetValue(d.Id, out var row) ? row.Verdict + "\n전체 " + recentRuns[d.Id].Summary.Verdict : "기록 없음";
            GUILayout.Label(latest, EditorStyles.miniLabel, GUILayout.Width(115));
            EditorGUILayout.EndHorizontal();
        }
        private void DrawDetail()
        {
            var d = catalog.FirstOrDefault(x => x.Id == detailId);
            EditorGUILayout.LabelField("검사 상세", EditorStyles.boldLabel);
            if (d == null) { EditorGUILayout.LabelField("목록의 기능 이름을 눌러 범위·반복·선행 조건을 확인하세요.", wrapLabel); return; }
            EditorGUILayout.LabelField(d.Name, EditorStyles.boldLabel);
            EditorGUILayout.LabelField(d.Id + " · " + d.GroupName, wrapLabel);
            EditorGUILayout.LabelField("정적 연결: " + (d.IsSupported ? "연결됨" : "미연결") + " · 현재 준비: 미확인", wrapLabel);
            EditorGUILayout.LabelField(d.Description ?? "설명 정보 없음", wrapLabel);
            EditorGUILayout.LabelField(d.SupportReason ?? "지원 근거 정보 없음", wrapLabel);
            string reason = QASelectionPlan.EligibilityReason(d, settings);
            if (reason != null) EditorGUILayout.HelpBox(reason, MessageType.Warning);
            EditorGUILayout.LabelField("반복 1회: " + (d.IterationUnit ?? "연결 전 · 정의 없음"), wrapLabel);
            EditorGUILayout.LabelField("지원 방식: " + (d.IsSupported ? ModeNames(d.SupportedModes) : "없음"), wrapLabel);
            var item = FindSelection(d.Id);
            using (new EditorGUI.DisabledScope(QAMachineController.IsRunning || !d.IsSupported))
            {
                EditorGUI.BeginChangeCheck();
                int next = EditorGUILayout.IntField("기능별 반복 (상한 " + d.MaxIterations + ")", item.Iterations);
                if (EditorGUI.EndChangeCheck()) { item.Iterations = Mathf.Clamp(next, 1, Math.Max(1, d.MaxIterations)); draftDirty = true; }
            }
            EditorGUILayout.LabelField("기본 시드 " + settings.BaseSeed + " · 실제 반복 시드는 ID와 반복 번호로 파생됩니다.", wrapLabel);
            if (d.Environment == QAEnvironment.Stage1MemoryPlay)
                EditorGUILayout.HelpBox("선행 조건: Tools → Panda Restaurant → Customer Parties → Manual Play (Original) → 원본 Stage1 메모리 Play 시작. 시작 자산 Assets/Scenes/Stage1.unity. QA 머신은 이 세션을 읽기 전용으로 관찰하며 자동 시작·중지하지 않습니다.", MessageType.Info);
            else EditorGUILayout.LabelField("선행 조건: Edit Mode 및 안전 검사 통과. 격리 데이터·Fixture 검증은 화면 애니메이션과 실제 PlayerLoop 통과를 의미하지 않습니다.", wrapLabel);
            if (audit != null && audit.Coverage.TryGetValue(d.Id, out var auditRow))
            {
                EditorGUILayout.LabelField("1차 정적 감사 참고 (현재 준비 상태 아님)", EditorStyles.miniBoldLabel);
                foreach (string key in new[] { "exclusion_scope", "prerequisite", "blocker_reason", "next_action" })
                    if (auditRow.TryGetValue(key, out string value) && !string.IsNullOrWhiteSpace(value)) EditorGUILayout.LabelField(key + ": " + value, wrapLabel);
            }
            if (recentRuns.TryGetValue(d.Id, out var entry))
            {
                var row = recentResults[d.Id];
                EditorGUILayout.LabelField("최근 항목 " + row.Verdict + " · 전체 실행 " + entry.Summary.VerdictLabel, wrapLabel);
                EditorGUILayout.LabelField(entry.RunId + " · " + QARunPresentation.Text(entry.Summary.StartedUtc), wrapLabel);
                EditorGUILayout.LabelField("요청 " + C(row.Requested) + " / 종료 처리 " + C(row.Completed) + " / PASS " + C(row.Pass) + " / FAIL " + C(row.Fail), wrapLabel);
                if (GUILayout.Button("이 기록의 상세 보기")) SelectHistory(entry);
            }
            else EditorGUILayout.LabelField("최근 실행 정보 없음", wrapLabel);
            showDeveloper = EditorGUILayout.Foldout(showDeveloper, "개발자 근거", true);
            if (showDeveloper)
            {
                EditorGUILayout.LabelField("AdapterKey: " + (d.AdapterKey ?? "미연결"), wrapLabel);
                EditorGUILayout.LabelField("동일 호출 키 공유: " + (d.IsSupported ? string.Join(", ", catalog.Where(x => x.AdapterKey == d.AdapterKey).Select(x => x.Id)) : "해당 없음"), wrapLabel);
            }
        }
        private void SelectVisible()
        {
            RefreshDraft();
            var selected = Selected();
            QASelectionPlan.SelectVisible(selected, visible, settings);
            foreach (var added in selected)
            {
                var item = FindSelection(added.ScenarioId);
                if (item != null) item.Selected = true;
            }
            draftDirty = true;
        }
        private void ClearSelection()
        {
            foreach (var item in selection) if (item != null) item.Selected = false;
            draftDirty = true;
        }
        private void SetExpansion(bool expanded)
        { for (int i = 0; i < expandedGroups.Length; i++) expandedGroups[i] = expanded; }
        private void StartSelected()
        {
            if (QAUiCenterController.IsRunning) { message = "화면 관찰/정리가 진행 중입니다. 종료 후 기능 QA를 시작하세요."; return; }
            if (QAEconomyCenterController.IsRunning) { message = "초기 상태 관찰/정리가 진행 중입니다. 종료 후 기능 QA를 시작하세요."; return; }
            if (QAEconomyModelController.IsRunning) { message = "경제 모델이 진행 중입니다. 중단 또는 종료 후 기능 QA를 시작하세요."; return; }
            draftDirty = true; RefreshDraft();
            if (draftPlan.CanStart) TryAction(() => QAMachineController.Start(draftPlan.CreateSettings(), "UserButton"));
        }
        private void DrawEconomy()
        {
            if (economyPanel == null) economyPanel = new QAEconomyPanel();
            economyPanel.Draw(ProjectRoot, wrapLabel);
        }
        private void DrawHistory()
        {
            EditorGUILayout.LabelField("실행 기록 · 읽기 전용", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("기록을 열어도 현재 실행·선택·설정을 바꾸지 않습니다. 누락된 구버전 정보는 추정하지 않습니다.", wrapLabel);
            historySearch = EditorGUILayout.TextField("Run ID / 시각 검색", historySearch);
            EditorGUILayout.BeginHorizontal();
            historyEnvironment = EditorGUILayout.TextField(new GUIContent("환경 포함"), historyEnvironment);
            historyMode = EditorGUILayout.TextField(new GUIContent("방식 포함"), historyMode);
            EditorGUILayout.EndHorizontal();
            historyVerdict = EditorGUILayout.Popup("전체 판정 필터", historyVerdict, HistoryLabels);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("기록 새로고침")) RefreshHistory();
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(QAFoundationVerification.LastPreviewPath)))
                if (GUILayout.Button("도구 검증 합성 자료 보기")) OpenToolVerification(QAFoundationVerification.LastPreviewPath);
            if (GUILayout.Button("검증 JSON 선택"))
            {
                string path = EditorUtility.OpenFilePanel("도구 검증용 JSON 미리보기", Path.Combine(ProjectRoot, "Logs", "QAMachineDevelopment"), "json");
                if (!string.IsNullOrEmpty(path)) OpenToolVerification(path);
            }
            EditorGUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(history?.LastError)) EditorGUILayout.HelpBox(history.LastError, MessageType.Warning);
            historyScroll = EditorGUILayout.BeginScrollView(historyScroll, GUILayout.Height(175));
            foreach (var entry in history?.Entries ?? Array.Empty<QAHistoryEntry>())
            {
                if (!HistoryVisible(entry)) continue;
                string label = entry.IsCorrupt ? "손상된 기록 · " + entry.RunId :
                    entry.Summary.VerdictLabel + " · " + entry.RunId + " · " + QARunPresentation.Text(entry.Summary.StartedUtc) +
                    " · " + entry.Summary.Environment + "/" + entry.Summary.Mode + (entry.Summary.IsSelfTest == true ? " [도구 자체검증]" : "");
                if (GUILayout.Button(label, wrapButton, GUILayout.MinHeight(27))) SelectHistory(entry);
            }
            EditorGUILayout.EndScrollView();
            if (historicalDetail == null) { EditorGUILayout.LabelField("기록을 선택하면 전체 판정과 항목 결과를 분리해 표시합니다.", wrapLabel); return; }
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(toolVerificationPreview ? "도구 검증용 합성 자료 · 게임 실행 결과 아님" : "선택한 과거 기록", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(historicalDetail.ReportPath ?? "기록 경로 정보 없음", wrapLabel);
            DrawReportButtons(string.IsNullOrEmpty(historicalDetail.ReportPath) ? null : Path.GetDirectoryName(historicalDetail.ReportPath));
            if (historicalDetail.IsCorrupt) { EditorGUILayout.HelpBox(historicalDetail.Error ?? "기록을 읽을 수 없습니다.", MessageType.Warning); return; }
            DrawSummary(historicalDetail.Summary); DrawScenarioResults(historicalDetail.Summary);
        }
        private bool HistoryVisible(QAHistoryEntry entry)
        {
            if (!Contains((entry.RunId ?? "") + " " + entry.Summary?.StartedUtc, historySearch)) return false;
            if (!Contains(entry.Summary?.Environment, historyEnvironment) || !Contains(entry.Summary?.Mode, historyMode)) return false;
            return historyVerdict == 0 || (historyVerdict == 7 ? entry.IsCorrupt :
                !entry.IsCorrupt && entry.Summary?.Verdict == HistoryLabels[historyVerdict].Replace(" ", "_"));
        }
        private void SelectHistory(QAHistoryEntry entry)
        {
            historicalDetail = history.LoadDetail(entry); toolVerificationPreview = false; area = 4; draftDirty = true;
        }
        private void DrawSummary(QARunSummary s)
        {
            if (s == null) { EditorGUILayout.LabelField("해석 가능한 요약 정보 없음", wrapLabel); return; }
            if (s.IsSelfTest == true)
                EditorGUILayout.HelpBox("도구 자체검증 기록입니다. 의도한 오류·합성 자료가 포함될 수 있으며 게임 기능 검증 결과가 아닙니다.", MessageType.Warning);
            EditorGUILayout.LabelField("진행: " + s.PhaseLabel + "  |  전체 판정: " + s.VerdictLabel, EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(s.Reason ?? "판정 근거 정보 없음", s.Verdict == "PASS" ? MessageType.Info : MessageType.Warning);
            EditorGUILayout.LabelField("선택 기능 " + C(s.SelectedFeatures) + " · 요청 반복 " + C(s.Requested) +
                " · 실제 시작 " + C(s.Started) + " · 종료 처리 " + C(s.Completed) +
                " · 중도 종료 " + C(s.Interrupted) + " · 시작 전 차단 " + C(s.BlockedBeforeStart), wrapLabel);
            EditorGUILayout.LabelField(ResultCounts(s), wrapLabel);
            EditorGUILayout.LabelField("NUnit case 수: " + C(s.NUnitCases) + " · 환경 " + s.Environment + " · 방식 " + s.Mode +
                " · 기본 시드 " + C(s.BaseSeed), wrapLabel);
            EditorGUILayout.LabelField("시작 " + QARunPresentation.Text(s.StartedUtc) + " / 종료 " + QARunPresentation.Text(s.FinishedUtc), wrapLabel);
            EditorGUILayout.LabelField("원본 상태 " + QARunPresentation.Text(s.RawState) + " · 형식 버전 " + C(s.FormatVersion), wrapLabel);
            foreach (string limitation in s.Limitations) EditorGUILayout.LabelField("제한: " + limitation, wrapLabel);
            EditorGUILayout.LabelField("코드 기준: " + QARunPresentation.Text(s.SourceIdentitySummary), wrapLabel);
            EditorGUILayout.LabelField("시작 상태: " + QARunPresentation.Text(s.StartStateSummary), wrapLabel);
        }
        private void DrawScenarioResults(QARunSummary summary)
        {
            if (summary == null) return;
            EditorGUILayout.LabelField("항목별 결과 (전체 실행 판정과 별도)", EditorStyles.boldLabel);
            foreach (var row in summary.Scenarios.Where(x => !x.Requested.HasValue || x.Requested > 0))
            {
                EditorGUILayout.LabelField(row.Name + " [" + row.Verdict + "] · 요청 " + C(row.Requested) +
                    " / 시작 " + C(row.Started) + " / 종료 처리 " + C(row.Completed) +
                    " / 시작 전 차단 " + C(row.BlockedBeforeStart), wrapLabel);
                EditorGUILayout.LabelField("PASS " + C(row.Pass) + " · FAIL " + C(row.Fail) + " · SUSPECTED " + C(row.Suspected) +
                    " · BLOCKED " + C(row.Blocked) + " · INCONCLUSIVE " + C(row.Inconclusive) + " · NOT RUN " + C(row.NotRun), wrapLabel);
                EditorGUILayout.LabelField("반복 단위: " + QARunPresentation.Text(row.Unit), wrapLabel);
                if (row.PurchaseRequests.GetValueOrDefault() > 0 || row.AcquisitionCount.GetValueOrDefault() > 0)
                    EditorGUILayout.LabelField("구매 요청 " + C(row.PurchaseRequests) + " / 획득 결과 " + C(row.AcquisitionCount), wrapLabel);
            }
        }
        private void DrawIssue(QAIssue issue)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            bool expanded = EditorGUILayout.Foldout(issueId == issue.Id,
                "[" + issue.Severity + "/" + issue.Status + "] " + issue.Summary + " (" + issue.Occurrences + "회)", true);
            if (expanded) issueId = issue.Id; else if (issueId == issue.Id) issueId = null;
            if (issueId == issue.Id)
            {
                EditorGUILayout.LabelField(issue.Id + " · " + issue.ScenarioId + " · 시드 " + issue.FirstSeed + " · 반복 " + issue.FirstIteration, wrapLabel);
                EditorGUILayout.LabelField("예상: " + issue.Expected + "\n실제: " + issue.Actual, wrapLabel);
                EditorGUILayout.LabelField(issue.ReplayReason ?? "재현 범위 정보 없음", wrapLabel);
                using (new EditorGUI.DisabledScope(QAMachineController.IsRunning || QAEconomyModelController.IsRunning || QAEconomyCenterController.IsRunning || QAUiCenterController.IsRunning || !issue.Replayable))
                    if (GUILayout.Button("이 실패 시드 재현")) TryAction(() => QAMachineController.Replay(issue, "UserButton"));
                if (issue.Actions != null)
                    foreach (var action in issue.Actions) EditorGUILayout.LabelField(action.Order + ". " + action.Action + " | " + action.Actual, wrapLabel);
                if (!string.IsNullOrEmpty(issue.StackTrace)) EditorGUILayout.SelectableLabel(issue.StackTrace, wrapLabel, GUILayout.Height(80));
            }
            EditorGUILayout.EndVertical();
        }
        private void DrawReportButtons(string directory)
        {
            bool exists = !string.IsNullOrEmpty(directory) && Directory.Exists(directory);
            EditorGUILayout.BeginHorizontal();
            FileButton("HTML 보기", exists ? Path.Combine(directory, "report.html") : null);
            FileButton("JSON 보기", exists ? Path.Combine(directory, "report.json") : null);
            FileButton("CSV 보기", exists ? Path.Combine(directory, "issues.csv") : null);
            using (new EditorGUI.DisabledScope(!exists))
                if (GUILayout.Button("폴더 열기")) TryAction(() => EditorUtility.RevealInFinder(Path.GetFullPath(directory)));
            EditorGUILayout.EndHorizontal();
        }
        private void FileButton(string label, string path)
        {
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(path) || !File.Exists(path)))
                if (GUILayout.Button(label)) TryAction(() => Application.OpenURL(new Uri(Path.GetFullPath(path)).AbsoluteUri));
        }
        private void TryAction(Action action)
        {
            message = null;
            try { action(); }
            catch (Exception error) { message = error.GetType().Name + ": " + error.Message; }
        }
        private static int MethodIndex(QAScenarioDefinition d) => !d.IsSupported ? 4 :
            d.Environment == QAEnvironment.Stage1MemoryPlay ? 3 : d.AdapterKey.StartsWith("fixture:", StringComparison.Ordinal) ? 1 : 2;
        private static string ShortMethod(QAScenarioDefinition d) => new[] { "", "고정 Fixture", "시드·메모리", "프레임 관찰", "연결 전" }[MethodIndex(d)];
        private static bool Contains(string value, string query) => string.IsNullOrWhiteSpace(query) || (value ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        private static string C(int? value) => QARunPresentation.Count(value);
        private static string ResultCounts(QARunSummary s) => "항목 결과 · PASS " + C(s.Pass) + " · FAIL " + C(s.Fail) + " · SUSPECTED " + C(s.Suspected) +
            " · BLOCKED " + C(s.Blocked) + " · INCONCLUSIVE " + C(s.Inconclusive) + " · NOT RUN " + C(s.NotRun);
        private static double Clamp(double value, double min, double max, double fallback)
            => double.IsNaN(value) || double.IsInfinity(value) ? fallback : Math.Max(min, Math.Min(max, value));
        private static string ModeNames(QAMode modes) => string.Join(" · ", Modes.Select((mode, index) =>
            (modes & mode) != 0 ? ModeLabels[index] : null).Where(x => x != null));

        // Cached, read-only reference data. No CSV or JSON parsing occurs during repaint.
        private sealed class AuditReference
        {
            public string Directory, Error;
            public bool HasIndex;
            public int? EconomyRows;
            public readonly Dictionary<string, int> Categories = new Dictionary<string, int>();
            public readonly Dictionary<string, Dictionary<string, string>> Coverage = new Dictionary<string, Dictionary<string, string>>();
            public static AuditReference Load(string projectRoot)
            {
                var result = new AuditReference();
                var errors = new List<string>();
                try
                {
                    string root = Path.Combine(projectRoot, "Logs", "QAMachineDevelopment", "Expansion", "01_Audit");
                    if (!System.IO.Directory.Exists(root)) { result.Error = "1차 감사 폴더 정보 없음"; return result; }
                    result.Directory = System.IO.Directory.EnumerateDirectories(root).OrderByDescending(x => x, StringComparer.Ordinal)
                        .FirstOrDefault(x => File.Exists(Path.Combine(x, "audit-index.json")) || File.Exists(Path.Combine(x, "economy-inventory.csv")));
                    if (result.Directory == null) { result.Error = "1차 감사 산출물 정보 없음"; return result; }
                    TryRead(() => { JObject.Parse(ReadBounded(Path.Combine(result.Directory, "audit-index.json"))); result.HasIndex = true; }, "인덱스", errors);
                    TryRead(() =>
                    {
                        var rows = ReadCsv(Path.Combine(result.Directory, "coverage.csv"), "item_id");
                        foreach (var row in rows) if (!string.IsNullOrEmpty(row["item_id"])) result.Coverage[row["item_id"]] = row;
                    }, "기능 감사", errors);
                    TryRead(() =>
                    {
                        var rows = ReadCsv(Path.Combine(result.Directory, "economy-inventory.csv"), "rule_id", "category");
                        result.EconomyRows = rows.Count;
                        foreach (var row in rows)
                        {
                            string category = row["category"];
                            if (!result.Categories.ContainsKey(category)) result.Categories[category] = 0;
                            result.Categories[category]++;
                        }
                    }, "경제 인벤토리", errors);
                }
                catch (Exception error) { errors.Add(error.Message); }
                result.Error = string.Join("\n", errors);
                return result;
            }
            private static void TryRead(Action read, string label, List<string> errors)
            { try { read(); } catch (Exception error) { errors.Add(label + ": 정보 없음 (" + error.Message + ")"); } }
            private static string ReadBounded(string path)
            {
                var info = new FileInfo(path);
                if (!info.Exists) throw new FileNotFoundException("자료 파일 없음", path);
                if (info.Length > 32 * 1024 * 1024) throw new IOException("참조 파일 크기 제한 초과");
                return File.ReadAllText(path, Encoding.UTF8);
            }
            private static List<Dictionary<string, string>> ReadCsv(string path, params string[] required)
            {
                string text = ReadBounded(path).TrimStart('\uFEFF');
                var records = new List<List<string>>();
                var row = new List<string>();
                var value = new StringBuilder();
                bool quoted = false;
                for (int i = 0; i < text.Length; i++)
                {
                    char c = text[i];
                    if (c == '"')
                    {
                        if (quoted && i + 1 < text.Length && text[i + 1] == '"') { value.Append('"'); i++; }
                        else quoted = !quoted;
                    }
                    else if (c == ',' && !quoted) { row.Add(value.ToString()); value.Length = 0; }
                    else if ((c == '\r' || c == '\n') && !quoted)
                    {
                        if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                        row.Add(value.ToString()); value.Length = 0;
                        if (row.Any(x => x.Length > 0)) records.Add(row);
                        row = new List<string>();
                    }
                    else value.Append(c);
                }
                if (quoted) throw new FormatException("CSV 인용부호가 닫히지 않음");
                if (value.Length > 0 || row.Count > 0) { row.Add(value.ToString()); records.Add(row); }
                if (records.Count == 0) throw new FormatException("CSV 헤더 없음");
                var headers = records[0];
                if (headers.Distinct().Count() != headers.Count || required.Any(x => !headers.Contains(x)))
                    throw new FormatException("CSV 필수 헤더가 없거나 중복됨");
                var result = new List<Dictionary<string, string>>();
                foreach (var cells in records.Skip(1))
                {
                    if (cells.Count != headers.Count) throw new FormatException("CSV 열 수 불일치");
                    var item = new Dictionary<string, string>();
                    for (int i = 0; i < headers.Count; i++) item[headers[i]] = cells[i];
                    result.Add(item);
                }
                return result;
            }
        }
    }
}
#endif
