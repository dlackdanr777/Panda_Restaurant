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
    public sealed partial class QAMachineWindow : EditorWindow
    {
        [Serializable] private sealed class SelectionState
        {
            public string Id;
            public bool Selected;
            public int Iterations = 100;
        }
        private static readonly string[] Areas = { "요약", "기능 검사", "플레이·화면", "경제·성장 준비", "실행 기록", "자동 플레이" };
        private static readonly string[] QaPlayerGoalIds = { "TABLE01_01", "TABLE01_02", "TABLE01_03", "TABLE01_05" };
        private static readonly string[] QaPlayerGoalLabels = { "우든 클래식 테이블01", "우든 클래식 테이블02", "우든 클래식 테이블03", "수집 비교 준비 · 우든 클래식 테이블05" };
        private static readonly string[] QaPlayerPolicyIds = { "goal", "operations", "slow", "persona-efficient", "persona-random-buy", "persona-saver",
            "persona-spender", "persona-collector", "persona-staff", "persona-active", "persona-relaxed", "persona-explorer", "persona-stress" };
        private static readonly string[] QaPlayerPolicyLabels = { "목표 구매 우선", "식당 운영 우선", "느린 반응", "효율 투자형", "무작위 구매형", "저축형",
            "적극 소비형", "수집형", "직원 투자형", "활동형", "느긋한 플레이형", "탐색형", "반복 스트레스형" };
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
        [SerializeField] private float qaPlayerMinutes = 10f;
        [SerializeField] private bool qaPsychologyOn;
        [SerializeField] private int qaPsychologyScenario, qaPsychologyRiskMode;
        private static readonly string[] PsychologyScenarios = { "base", "conservative", "positive" };
        private static readonly string[] PsychologyRiskModes = { "continue", "stop-at-threshold" };
        private string psychologyCheckedBuild;
        private bool psychologyBuildAvailable;
        // The shared sequential runner accepts whole seconds. Keep the visible
        // setting and the value passed to both launch paths in agreement.
        private static bool TryQaPlayerDuration(float minutes, out int seconds)
        {
            seconds = 0;
            if (float.IsNaN(minutes) || float.IsInfinity(minutes) || minutes < 0.5f || minutes > 60f)
                return false;
            double requested = (double)minutes * 60d;
            double rounded = Math.Round(requested, MidpointRounding.AwayFromZero);
            // FloatField cannot represent every exact whole-second value in minutes.
            if (Math.Abs(requested - rounded) > 0.001d || rounded < 30d || rounded > 3600d)
                return false;
            seconds = (int)rounded;
            return true;
        }
        internal static bool TryQaTutorialGrowthDuration(bool reviewedTenMinuteBuild, float minutes, out int seconds)
        {
            if (!AP01QaPlayerLaunchController.DevelopmentValidationReady)
            { seconds = reviewedTenMinuteBuild ? 600 : 30; return true; }
            return TryQaPlayerDuration(minutes, out seconds) &&
                AP01QaPlayerLaunchController.DevelopmentPlanWithinLimits(1, seconds, 0, 0);
        }

        internal static bool ExplicitSmokeSeedValid(int seed, string seedMode, int count, int loadSlot, int saveSlot, bool persona)
            => seed > 0 && (seedMode == "fixed" || (seedMode == "increment" && count > 1 && (long)seed + count - 1 <= int.MaxValue)) &&
               ((loadSlot == 0 && saveSlot == 0) || ((persona || seed == 20261215) && seedMode == "fixed"));
        // Explicit batch smoke selects the same fields consumed by the visible
        // start button. This does not enable any general runtime/safety gate.
        internal bool ConfigureExplicitDevelopmentSmoke(string buildId, int seconds, int count, bool observeComplete, out string reason,
            int loadSlot = 0, int saveSlot = 0, string policyId = "goal", int seed = 20261215, string seedMode = "fixed", string goalId = "TABLE01_02",
            string psychologyMode = "off", string psychologyScenario = "base", string psychologyRiskMode = "continue")
        {
            reason = null;
            int policyIndex = Array.IndexOf(QaPlayerPolicyIds, policyId);
            int goalIndex = Array.IndexOf(QaPlayerGoalIds, goalId);
            if (!AP01QaPlayerLaunchController.PsychologyOptionsValid(policyId, psychologyMode, psychologyScenario, psychologyRiskMode))
            { reason = "명시한 심리 모델 설정을 지원하지 않습니다."; return false; }
            if (!ExplicitSmokeSeedValid(seed, seedMode, count, loadSlot, saveSlot, policyIndex >= 3) || !AP01QaPlayerLaunchController.ExplicitHeadlessDevelopmentSmokeReady ||
                !AP01QaPlayerLaunchController.DevelopmentValidationReady || AP01QaPlayerLaunchController.Busy ||
                !AP01QaPlayerLaunchController.DevelopmentValidationBuildAvailable(buildId) ||
                !AP01QaPlayerLaunchController.DevelopmentRequestForConditions(count, seconds, loadSlot, saveSlot, policyIndex >= 3,
                    goalId, policyId, seed, seedMode, observeComplete ? "observe-complete" : "skip") ||
                (observeComplete && (count != 1 || loadSlot != 0 || saveSlot != 0 || policyId != "goal" || goalId != "TABLE01_02")) ||
                goalIndex < 0 || policyIndex < 0 || (policyIndex >= 3 && !AP01QaPlayerLaunchController.DevelopmentRequestWithinLimits(count, seconds, loadSlot, saveSlot, true)))
            { reason = "명시적인 개발 검증 화면 계획이 아닙니다."; return false; }
            string[] builds = AP01QaPlayerLaunchController.AvailableBuildIds();
            int index = Array.IndexOf(builds, buildId);
            if (index < 0) { reason = "지정한 개발 검증 빌드가 목록에 없습니다."; return false; }
            qaPlayerBuilds = builds; qaPlayerBuildIndex = index;
            area = 5; qaPlayerSeed = seed; qaPlayerGoal = goalIndex; qaPlayerPolicy = policyIndex;
            qaLoadSlot = loadSlot; qaSaveSlot = saveSlot; qaSeedMode = seedMode == "fixed" ? 0 : 1; qaRunCountIndex = count - 1;
            qaTutorialMode = observeComplete ? 7 : 0; qaPlayerMinutes = seconds / 60f;
            qaPsychologyOn = psychologyMode == "on";
            qaPsychologyScenario = Array.IndexOf(PsychologyScenarios, psychologyScenario);
            qaPsychologyRiskMode = Array.IndexOf(PsychologyRiskModes, psychologyRiskMode);
            return true;
        }

        internal bool StartSelectedQaPlayer(out string reason)
        {
            reason = null;
            if (qaPlayerBuildIndex < 0 || qaPlayerBuildIndex >= qaPlayerBuilds.Length || qaTutorialMode < 0 || qaTutorialMode > 7)
            { reason = "실행할 QA 빌드 또는 실행 종류를 선택하세요."; return false; }
            string buildId = qaPlayerBuilds[qaPlayerBuildIndex];
            bool tutorial = qaTutorialMode != 0;
            string tutorialName = qaTutorialMode == 1 ? "observe" : qaTutorialMode == 2 ? "observe-clean" : qaTutorialMode == 3 ? "observe-call" :
                qaTutorialMode == 4 ? "observe-guide" : qaTutorialMode == 5 ? "observe-serve" : qaTutorialMode == 6 ? "observe-cleanup" :
                qaTutorialMode == 7 ? "observe-complete" : "skip";
            int seconds;
            if (tutorial)
            {
                seconds = 60;
                if (qaTutorialMode == 7 && !TryQaTutorialGrowthDuration(buildId == "27ee0fcbe64342fdbc99e14624310817", qaPlayerMinutes, out seconds))
                { reason = "개발 검증의 튜토리얼 후 시간은 30·45·60·600초만 지원합니다."; return false; }
            }
            else if (!TryQaPlayerDuration(qaPlayerMinutes, out seconds))
            { reason = "QA 플레이 시간을 초 단위 정수로 입력하세요."; return false; }
            string goal = tutorial ? (qaTutorialMode == 7 ? "TABLE01_02" : "TABLE01_01") :
                qaPlayerGoal >= 0 && qaPlayerGoal < QaPlayerGoalIds.Length ? QaPlayerGoalIds[qaPlayerGoal] : "unsupported";
            string policy = tutorial ? "goal" : qaPlayerPolicy >= 0 && qaPlayerPolicy < QaPlayerPolicyIds.Length ? QaPlayerPolicyIds[qaPlayerPolicy] : "unsupported";
            return AP01QaPlayerLaunchController.StartWithPsychology(buildId, qaPlayerSeed, seconds, goal, policy,
                tutorial ? 0 : qaLoadSlot, tutorial ? 0 : qaSaveSlot, tutorialName, tutorial ? 1 : qaRunCountIndex + 1,
                tutorial || qaRunCountIndex == 0 || qaSeedMode == 0 ? "fixed" : "increment", qaPsychologyOn ? "on" : "off",
                PsychologyScenarios[Mathf.Clamp(qaPsychologyScenario, 0, 2)], PsychologyRiskModes[Mathf.Clamp(qaPsychologyRiskMode, 0, 1)], out reason);
        }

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
        private JObject qaOfflineSummary;
        private JObject qaGrowthComparison;
        private string qaGrowthFirstSummaryPath, qaGrowthSecondSummaryPath, qaGrowthFirstRunId, qaGrowthSecondRunId, qaGrowthComparisonPath;
        private bool showLegacyQaBatchEvidence;
        private string qaReportSummaryPath, qaReportAggregatePath, qaReportBatchPath;
        private JObject qaReportSummary, qaReportAggregate, qaReportBatch, qaReportSuite;
        private string qaReportSuitePath;
        private OfflineSummaryListing qaRecentAnalyses;
        private AP01PoolAssetValidator.Row[] autoPlayAssetRows;
        private string[] qaPlayerBuilds = Array.Empty<string>();
        private int qaPlayerBuildIndex, qaPlayerSeed = 20261215, qaPlayerGoal = 1, qaPlayerPolicy, qaLoadSlot, qaSaveSlot, qaRunCountIndex, qaSeedMode, qaTutorialMode;
        [SerializeField] private string sharedBatchLookup = "";
        private AP01SharedBatchRecordReader.Snapshot sharedBatchSnapshot;

        private void OnInspectorUpdate()
        {
            if (AP01QaOfflineAnalysisLauncher.TryTakeCompleted(out string path, out string runId, out JObject hashes))
            {
                try
                {
                    var summary = ReadOfflineSummary(path, RequireOfflineQaWorkspace());
                    if ((string)summary["runId"] != runId || !JToken.DeepEquals(summary["hashes"], hashes))
                        throw new InvalidOperationException("분석 회차 또는 입력 해시 불일치");
                    qaReportSummary = summary; qaReportSummaryPath = Path.GetFullPath(path); qaOfflineSummary = summary;
                    AcceptSimpleAutoPlayAnalysis(path, runId, false);
                    message = "최근 회차 분석을 열었습니다. 원본 실행 판정과 미확인 범위는 그대로 유지합니다.";
                }
                catch (Exception ex)
                {
                    message = "완료된 분석을 열지 못했습니다. 부분 출력은 보존됩니다. (" + ex.GetType().Name + ")";
                    RejectSimpleAutoPlayAnalysis(runId, false, "완료된 이번 분석 확인 실패: " + ex.Message);
                }
            }
            if (AP01QaOfflineAnalysisLauncher.TryTakeCompletedBatch(out string batchPath, out string batchId, out JObject batchHashes))
            {
                try
                {
                    var batch = ReadOfflineBatch(batchPath, RequireOfflineQaWorkspace());
                    if ((string)batchHashes["batchId"] != batchId || (string)batch["batchHash"] != (string)batchHashes["summary"])
                        throw new InvalidOperationException("묶음 또는 입력 해시 불일치");
                    qaReportBatch = batch; qaReportBatchPath = Path.GetFullPath(batchPath);
                    AcceptSimpleAutoPlayAnalysis(batchPath, batchId, true);
                    message = "묶음 실행 관측을 열었습니다. 원본 판정과 미수집 범위는 그대로 유지합니다.";
                }
                catch (Exception ex)
                {
                    message = "완료된 묶음 분석을 열지 못했습니다. (" + ex.GetType().Name + ")";
                    RejectSimpleAutoPlayAnalysis(batchId, true, "완료된 이번 묶음 분석 확인 실패: " + ex.Message);
                }
            }
            if (AP01QaOfflineAnalysisLauncher.TryTakeCompletedSuite(out string suitePath))
            {
                try { qaReportSuite = AP01QaOfflineAnalysisLauncher.ReadCompletedSuite(suitePath); qaReportSuitePath = suitePath; message = "묶음 오류 관측·개별 행동 보고서를 열었습니다. 원본 판정은 유지합니다."; }
                catch (Exception ex) { message = "성향 묶음 분석을 열지 못했습니다. (" + ex.GetType().Name + ")"; }
            }
            if (AP01QaOfflineAnalysisLauncher.TryTakeCompletedGrowthComparison(out string comparisonPath))
            {
                try { qaGrowthComparison = ReadOfflineComparison(comparisonPath, RequireOfflineQaWorkspace()); qaGrowthComparisonPath = comparisonPath; message = "선택한 두 실행의 경제·입력 비교를 열었습니다. 단순 수치 차이이며 원인 판정이 아닙니다."; }
                catch (Exception ex) { message = "비교 완료 자료를 열지 못했습니다. 출력은 보존됩니다. (" + ex.GetType().Name + ")"; }
            }
            UpdateSimpleAutoPlay();
            if (area == 5 || AP01QaOfflineAnalysisLauncher.Busy) Repaint();
        }

        [MenuItem("Tools/Panda Restaurant/QA Machine/통합 QA 시뮬레이터")]
        public static void Open()
        {
            // GetWindow only docks newly created windows. A restored floating
            // QA panel can be outside the captured Editor surface; recreate only
            // this QA panel and leave its static execution controller untouched.
            if (AP01QaPlayerLaunchController.IsQaProject())
                foreach (var floating in Resources.FindObjectsOfTypeAll<QAMachineWindow>().Where(w => !w.docked).ToArray())
                    floating.Close();
            var window = AP01QaPlayerLaunchController.IsQaProject()
                ? GetWindow<QAMachineWindow>(typeof(SceneView)) : GetWindow<QAMachineWindow>();
            window.titleContent = new GUIContent("통합 QA 시뮬레이터");
            window.minSize = new Vector2(680, 620);
            window.area = 5;
            window.qaSimpleShowAdvanced = false;
            window.bodyScroll = Vector2.zero;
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
            InitializeSimpleAutoPlay();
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
        private static string OfflineQaWorkspace => AP01QaProjectPaths.ProjectRoot;
        private static string RequireOfflineQaWorkspace()
        {
            if (!AP01QaPlayerLaunchController.IsQaProject()) throw new InvalidOperationException("지정된 QA 프로젝트에서만 분석을 사용할 수 있습니다.");
            string root = AP01QaProjectPath.ExpandExistingPath(OfflineQaWorkspace);
            for (var part = new DirectoryInfo(root); part != null; part = part.Parent)
                if ((part.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("QA 작업공간 연결 경로는 사용할 수 없습니다.");
            return root;
        }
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
                else if (AP01QaPlayerLaunchController.ReviewedBatchActive && AP01QaPlayerLaunchController.CanRequestBatchStop)
                {
                    if (!AP01QaPlayerLaunchController.RequestBatchStop(out string batchReason)) message = batchReason;
                    else message = "반복 중단 요청을 접수했습니다. 현재 회차의 실제 수신과 정리를 확인하세요.";
                    Event.current.Use();
                }
                else if (AP01QaPlayerLaunchController.CanRequestSingleStop)
                {
                    if (!AP01QaPlayerLaunchController.RequestSingleStop(out string reason)) message = reason;
                    else message = "중단 요청을 접수했습니다. 전달과 실제 종료·정리는 상태에서 확인하세요.";
                    Event.current.Use();
                }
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
                EditorGUILayout.LabelField("성향과 종료 조건을 고르고, 실제 플레이 결과를 확인합니다.", wrapLabel);
                if (QAMachineController.IsRunning && GUILayout.Button("진행 중인 기능 QA 중단 요청 (Esc)")) QAMachineController.Stop();
            }
            else { DrawCurrentHeader(); DrawPlanBar(); }
            int nextArea = GUILayout.Toolbar(area, Areas, GUILayout.Height(28));
            if (nextArea != area) { GUI.FocusControl(null); area = nextArea; draftDirty = true; RefreshDraft(); }
            if (area == 5) DrawSimpleAutoPlayToolbar();
            if (area != 5 && !string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Warning);
            if (area == 1 || area == 2) DrawCatalog();
            else
            {
                using (var scroll = new EditorGUILayout.ScrollViewScope(bodyScroll))
                {
                    bodyScroll = scroll.scrollPosition;
                    if (area == 0) DrawOverview(); else if (area == 3) DrawEconomy(); else if (area == 5) DrawAutoPlayPreparation(); else DrawHistory();
                }
            }
        }
        private void DrawAutoPlayPreparation()
        {
            DrawSimpleAutoPlayBody();
        }

        private void DrawLegacyAutoPlayPreparation()
        {
            bool isQaProject = AP01QaPlayerLaunchController.IsQaProject();
            if (isQaProject)
            {
                DrawIndependentQaPlayer();
                EditorGUILayout.Space();
            }
            EditorGUILayout.LabelField("Editor 내부 실행 · 시작 차단", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("이 Editor에서 직접 실행하는 별도 경로는 보호·정리 검증이 완료되지 않아 시작할 수 없습니다. 기존 수동 세션은 자동으로 인계받지 않습니다." +
                (isQaProject ? " 위 독립 QA Player 실행 및 결과와는 별개입니다." : ""), MessageType.Warning);
            EditorGUILayout.LabelField("예정 플레이", "일반층 · 목표 구매 우선 · 무과금 · 광고 미이용");
            EditorGUILayout.LabelField("시작 상태", "Stage1 검수용 통제 메모리 · 실제 신규 계정 아님");
            EditorGUILayout.LabelField("목표 가구", "우든 클래식 테이블02 · TABLE01_02");
            using (new EditorGUI.DisabledScope(AP01RunController.HasOwnedRun))
                autoPlayMinutes = Mathf.Clamp(EditorGUILayout.FloatField("Editor 내부 플레이 시간 (분)", autoPlayMinutes), 0.1f, 30f);
            EditorGUILayout.LabelField("Editor 내부 실행 상태", AP01RunController.Status);
            if (GUILayout.Button("Editor 내부 개발 검증 준비 상태 확인 (Play 실행 안 함)"))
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
                if (GUILayout.Button("Editor 내부 자동 플레이 시작"))
                    if (!AP01RunController.Start(autoPlayMinutes * 60d, "TABLE01_02", out string reason)) message = reason;
            using (new EditorGUI.DisabledScope(!AP01RunController.HasOwnedRun))
                if (GUILayout.Button("Editor 내부 자동 플레이 중단 (Esc)")) AP01RunController.Stop();
            string report = Path.Combine(AP01RunController.ReportDirectory, "autoplay-report.html");
            using (new EditorGUI.DisabledScope(!File.Exists(report)))
                if (GUILayout.Button("최근 Editor 내부 자동 플레이 보고서 열기")) Application.OpenURL(new Uri(Path.GetFullPath(report)).AbsoluteUri);
        }
        private void DrawIndependentQaPlayer()
        {
            EditorGUILayout.LabelField("독립 QA Player", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(AP01QaPlayerLaunchController.Busy || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button("현재 원본으로 QA Player 준비"))
                {
                    try { AP01QaWindowsBuild.BuildDevelopment(); qaPlayerBuilds = AP01QaPlayerLaunchController.AvailableBuildIds(); qaPlayerBuildIndex = 0; message = "QA Player 준비 완료 · 새 빌드와 실행 조건을 선택하세요."; }
                    catch (Exception ex) { message = "QA Player 준비 실패 · " + ex.Message; }
                }
            if (AP01QaPlayerLaunchController.DevelopmentValidationEnvironmentReady)
            {
                AP01QaPlayerLaunchController.DevelopmentValidationRequested = EditorGUILayout.Toggle(
                    "QA 로컬 실행 · 검증 조건 적용", AP01QaPlayerLaunchController.DevelopmentValidationRequested);
                if (AP01QaPlayerLaunchController.DevelopmentValidationReady)
                    EditorGUILayout.HelpBox("선택한 QA 빌드를 별도 Player에서 실행합니다. 빌드·요청·서비스 보호·점유 검사를 적용하며 결과는 실행 후 기록으로 확인합니다.", MessageType.Warning);
            }
            EditorGUILayout.HelpBox("이 원본 프로젝트에서 준비한 별도 QA Player를 실행합니다. 성향 보고 계약이 없는 구버전은 시작할 때 차단합니다. 빌드 파일 일치는 서명이나 최신 소스와의 일치를 보장하지 않습니다.", MessageType.Info);
            if (GUILayout.Button("실행 상태·잠금 다시 확인 (읽기 전용)"))
            {
                AP01QaPlayerLaunchController.RefreshSharedExecutionState(out string stateReason);
                message = stateReason;
            }
            EditorGUILayout.LabelField("공통 실행기 기록 조회", EditorStyles.boldLabel);
            sharedBatchLookup = EditorGUILayout.TextField("배치 ID", sharedBatchLookup);
            if (GUILayout.Button("공통 실행기 기록 확인"))
            {
                try { sharedBatchSnapshot = AP01SharedBatchRecordReader.Load(sharedBatchLookup); }
                catch (Exception ex) { sharedBatchSnapshot = null; message = "기록 확인 실패: " + ex.Message; }
            }
            if (sharedBatchSnapshot != null)
            {
                EditorGUILayout.LabelField(sharedBatchSnapshot.State, wrapLabel);
                foreach (string row in sharedBatchSnapshot.Rows) EditorGUILayout.LabelField(row, wrapLabel);
                if (GUILayout.Button("공통 실행기 기록 폴더 열기")) EditorUtility.RevealInFinder(Path.Combine(sharedBatchSnapshot.Folder, "batch-request.json"));
            }
            EditorGUILayout.HelpBox("기록 조회는 읽기 전용입니다. 실행기의 수집 완료와 게임의 원본 판정은 별도로 표시합니다.", MessageType.Info);
            EditorGUILayout.Space();
            showLegacyQaBatchEvidence = EditorGUILayout.Foldout(showLegacyQaBatchEvidence, "과거 인수 기록 · 2026-12-17 / 9d102cd2", true);
            if (showLegacyQaBatchEvidence)
            {
                EditorGUILayout.HelpBox("과거 QA 빌드 9d102cd2의 3회·10회 × 30초 종료·정리 관측 기록입니다. 현재 선택한 빌드의 실행 조건이나 게임 통과 판정이 아닙니다.", MessageType.Info);
                EditorGUILayout.HelpBox("당시 진단 전용 시작 경로는 닫혀 있습니다. 현재 실행은 아래의 빌드·조건 선택과 시작 버튼을 사용하세요. 카메라 자동 이동은 별도 실기 검증이 필요합니다.", MessageType.Info);
            }
            DrawActiveSharedRequestSummary();
            if (GUILayout.Button("사용 가능한 QA 빌드 목록 새로고침"))
            {
                try { qaPlayerBuilds = AP01QaPlayerLaunchController.AvailableBuildIds(); qaPlayerBuildIndex = 0; }
                catch (Exception ex) { qaPlayerBuilds = Array.Empty<string>(); message = "빌드 목록 확인 실패: " + ex.Message; }
            }
            using (new EditorGUI.DisabledScope(AP01QaPlayerLaunchController.Busy))
            {
                if (qaPlayerBuilds.Length > 0)
                {
                    string[] labels = qaPlayerBuilds.Select(id => "QA 빌드 " + id.Substring(0, 8) + "…" + id.Substring(id.Length - 4)).ToArray();
                    qaPlayerBuildIndex = EditorGUILayout.Popup("실행할 QA 빌드", Mathf.Clamp(qaPlayerBuildIndex, 0, qaPlayerBuilds.Length - 1), labels);
                    EditorGUILayout.LabelField("선택한 빌드 ID", qaPlayerBuilds[qaPlayerBuildIndex], wrapLabel);
                    EditorGUILayout.HelpBox("빌드 ID는 실행 파일 묶음의 식별자입니다. 게임 원본 버전과 빌드 간 호환성은 이 목록만으로 확인되지 않습니다.", MessageType.Info);
                }
                else EditorGUILayout.LabelField("QA 빌드", "목록을 새로고침하세요.");
                qaPlayerSeed = EditorGUILayout.IntField("시드", qaPlayerSeed);
                bool reviewedTenMinuteBuild = qaPlayerBuilds.Length > 0 &&
                    qaPlayerBuilds[Mathf.Clamp(qaPlayerBuildIndex, 0, qaPlayerBuilds.Length - 1)] == "27ee0fcbe64342fdbc99e14624310817";
                using (new EditorGUI.DisabledScope(!AP01QaPlayerLaunchController.TutorialObservationAvailable))
                    qaTutorialMode = EditorGUILayout.Popup("실행 종류", qaTutorialMode, new[] { "성장 플레이", "첫 안내 관찰 · 청소 전 대기", "첫 안내와 청소 3회 관찰", "첫 안내·청소·손님 호출 관찰", "손님 안내·테이블 착석 관찰", "주문·서빙·테이블 코인 관찰", "테이블 청소·코인 수거 관찰", AP01QaPlayerLaunchController.DevelopmentValidationReady ? "튜토리얼 자연 진행 후 성장 · 시간 선택" : reviewedTenMinuteBuild ? "튜토리얼 자연 진행 후 성장 10분" : "튜토리얼 자연 진행 후 성장 30초" });
                EditorGUILayout.HelpBox(AP01QaPlayerLaunchController.DevelopmentValidationReady
                    ? "기본 성향의 슬롯 없는 실행은 단일 30·45·60·600초 또는 3·10회×30초를 지원합니다. 추가 성향과 슬롯 실행은 아래 조건을 확인하세요. 시작 전 공통 관리자 검사를 적용합니다."
                    : AP01QaPlayerLaunchController.SharedSingleUiDiagnosticReady
                    ? "QA 전용 화면 연결 진단 중: 지정된 빌드·시드·임시 계정·튜토리얼 후 성장 10분 단일 계획만 시작할 수 있습니다. 반복 실행은 차단됩니다."
                    : "공통 실행 관리자와 화면 연결을 검증하고 있습니다. 단일·반복 시작과 중단은 검증 완료 전까지 차단됩니다. 확인된 단일 후보는 임시 계정·튜토리얼 완료 후 성장 10분입니다.", MessageType.Warning);
                if (!AP01QaPlayerLaunchController.TutorialObservationAvailable)
                    EditorGUILayout.HelpBox("첫 튜토리얼 안내 관찰은 실기 미검증 상태입니다. 검증된 빌드가 등록되기 전까지 선택과 시작이 차단됩니다.", MessageType.Warning);
                bool tutorialMode = qaTutorialMode >= 1 && qaTutorialMode <= 7;
                string tutorialModeName = qaTutorialMode == 1 ? "observe" : qaTutorialMode == 2 ? "observe-clean" : qaTutorialMode == 3 ? "observe-call" : qaTutorialMode == 4 ? "observe-guide" : qaTutorialMode == 5 ? "observe-serve" : qaTutorialMode == 6 ? "observe-cleanup" : qaTutorialMode == 7 ? "observe-complete" : "skip";
                int tutorialGrowthSeconds = reviewedTenMinuteBuild ? 600 : 30;
                bool tutorialGrowthDurationBlocked = false;
                if (qaTutorialMode == 7 && AP01QaPlayerLaunchController.DevelopmentValidationReady)
                {
                    qaPlayerMinutes = EditorGUILayout.FloatField("튜토리얼 후 플레이 시간 (분)", qaPlayerMinutes);
                    tutorialGrowthDurationBlocked = !TryQaTutorialGrowthDuration(reviewedTenMinuteBuild, qaPlayerMinutes, out tutorialGrowthSeconds);
                    if (tutorialGrowthDurationBlocked)
                        EditorGUILayout.HelpBox("튜토리얼 후 개발 검증 시간은 0.5·0.75·1·10분(30·45·60·600초)만 지원합니다.", MessageType.Warning);
                    else EditorGUILayout.LabelField("튜토리얼 후 적용 시간", tutorialGrowthSeconds + "초 · 준비 시간 별도");
                }
                string tutorialGrowthLabel = tutorialGrowthDurationBlocked ? "입력 확인 필요" : tutorialGrowthSeconds == 600 ? "10분" : tutorialGrowthSeconds + "초";
                bool goal03Blocked = false;
                bool candidatePolicyBlocked = false;
                bool durationBlocked = false;
                bool batchPlanBlocked = false;
                qaPsychologyOn = EditorGUILayout.Toggle("동적 심리 · 실제 행동 반영 ON", qaPsychologyOn);
                qaPsychologyScenario = EditorGUILayout.Popup("심리 가정 시나리오", qaPsychologyScenario, new[] { "기본", "보수적", "긍정적" });
                qaPsychologyRiskMode = EditorGUILayout.Popup("가정상 이탈 기준 도달 시", qaPsychologyRiskMode,
                    new[] { "계속 관찰", "기존 중단·정리 경로로 종료" });
                bool modelRequested = qaPsychologyOn || qaPsychologyScenario != 0 || qaPsychologyRiskMode != 0;
                string modelBuild = qaPlayerBuilds.Length == 0 ? null : qaPlayerBuilds[Mathf.Clamp(qaPlayerBuildIndex, 0, qaPlayerBuilds.Length - 1)];
                if (modelRequested && psychologyCheckedBuild != modelBuild)
                { psychologyCheckedBuild = modelBuild; psychologyBuildAvailable = AP01QaPlayerLaunchController.RuntimePsychologyAvailable(modelBuild); }
                bool psychologyBlocked = modelRequested && (tutorialMode || !psychologyBuildAvailable || !AP01QaPlayerLaunchController.DevelopmentValidationReady ||
                    qaPlayerPolicy < 3);
                EditorGUILayout.HelpBox(qaPsychologyOn
                    ? "ON: 관측된 실제 거래 사건으로 변한 가설 상태를 10개 성향의 후보 점수·반응 대기에 반영합니다. 가격·보상·행동 자격은 바꾸지 않습니다. 사람의 감정을 측정하는 기능은 아닙니다."
                    : "OFF: 기존 행동 선택을 유지합니다. 지원 빌드에서는 같은 모델의 관찰값을 기록하지만 점수·반응·이탈을 행동에 적용하지 않습니다.", MessageType.Info);
                if (psychologyBlocked) EditorGUILayout.HelpBox("심리 설정은 지원 빌드·성장 플레이(skip)·10개 성향에서 사용하세요. 자연 튜토리얼 관찰은 기본 OFF 설정을 사용합니다. 미지원 설정을 기존 경로로 대신 실행하지 않습니다.", MessageType.Warning);
                int qaDurationSeconds = 0;
                if (!tutorialMode)
                {
                qaPlayerGoal = EditorGUILayout.Popup("목표 가구", qaPlayerGoal, QaPlayerGoalLabels);
                qaPlayerPolicy = EditorGUILayout.Popup("플레이 성향", qaPlayerPolicy, QaPlayerPolicyLabels);
                string selectedPolicyId = qaPlayerPolicy >= 0 && qaPlayerPolicy < QaPlayerPolicyIds.Length ? QaPlayerPolicyIds[qaPlayerPolicy] : "unsupported";
                string selectedGoalId = qaPlayerGoal >= 0 && qaPlayerGoal < QaPlayerGoalIds.Length ? QaPlayerGoalIds[qaPlayerGoal] : "unsupported";
                EditorGUILayout.LabelField("선택한 성향 / 목표 ID", selectedPolicyId + " / " + selectedGoalId, wrapLabel);
                candidatePolicyBlocked = (qaPlayerPolicy >= 3 || qaPlayerGoal == 3) && !AP01QaPlayerLaunchController.DevelopmentValidationReady;
                if (qaPlayerPolicy >= 3)
                {
                    EditorGUILayout.HelpBox("추가 성향은 슬롯 없이 목표 테이블02에서 60초 1/3/10회 또는 600초 1/3회를 개발 검증합니다. 슬롯은 아래 단일 실행 조건을 적용합니다. 선택 규칙은 가정이며 실제 사람의 행동을 보장하지 않습니다.", MessageType.Info);
                    if (GUILayout.Button("선택한 성향의 검증 조건 채우기 · 1분 / 1회 / 새 계정"))
                    {
                        qaPlayerSeed = 20261215; qaPlayerGoal = 1; qaPlayerMinutes = 1f;
                        qaRunCountIndex = qaSeedMode = qaLoadSlot = qaSaveSlot = 0;
                    }
                }
                if (candidatePolicyBlocked)
                    EditorGUILayout.HelpBox("새 성향은 현재 연결된 단일 목표 가구와 식당 행동만 대상으로 합성 검증했습니다. 빌드별 지원 확인과 실제 플레이 검증 전에는 실행할 수 없습니다.", MessageType.Info);
                qaRunCountIndex = EditorGUILayout.IntSlider("실행 횟수", qaRunCountIndex + 1, 1, 100) - 1;
                if (qaRunCountIndex > 0)
                    qaSeedMode = EditorGUILayout.Popup("반복 시드", qaSeedMode, new[] { "매 회차 같은 시드", "회차마다 시드 1 증가" });
                goal03Blocked = qaPlayerGoal == 2 && (qaRunCountIndex != 0 || qaPlayerBuilds.Length == 0 ||
                    !AP01QaPlayerLaunchController.Goal03ObservedBuildIdAllowed(qaPlayerBuilds[Mathf.Clamp(qaPlayerBuildIndex, 0, qaPlayerBuilds.Length - 1)]));
                if (qaPlayerGoal == 2)
                    EditorGUILayout.HelpBox("테이블03은 10분 성장 경로를 관찰한 빌드의 단일 실행만 지원합니다. 시작 시 실제 빌드 파일과 기록을 대조하며 다른 빌드와 반복 실행은 차단됩니다.", MessageType.Info);
                if (qaPlayerGoal == 3)
                    EditorGUILayout.HelpBox("수집 비교 준비는 목표 구매 우선·고정 시드 20261215·30분·1회·skip 전용입니다. 새 계정 또는 호환 슬롯3에서 시작하여 슬롯3 저장 제안을 만듭니다. 벽지와 테이블01~05만 정상 구매한 뒤 영업을 계속하며, 준비 완료 여부는 실제 잔액·평점·미보유 상품 기록으로 확인합니다.", MessageType.Info);
                qaLoadSlot = EditorGUILayout.Popup("시작 상태 불러오기", qaLoadSlot, new[] { "사용 안 함 · 새 임시 계정", "슬롯 1", "슬롯 2", "슬롯 3" });
                qaSaveSlot = EditorGUILayout.Popup("종료 후 저장", qaSaveSlot, new[] { "저장 안 함", "슬롯 1", "슬롯 2", "슬롯 3" });
                if (qaLoadSlot != 0 || qaSaveSlot != 0)
                    EditorGUILayout.HelpBox(AP01QaPlayerLaunchController.DevelopmentValidationReady
                        ? "슬롯 시험은 고정 시드·단일 실행입니다. 목표 구매 우선은 시드 20261215·1분이며, 수집 비교 준비 목표05는 30분·슬롯3 전용입니다. 추가 성향은 1분 또는 10분을 지원합니다. 불러오기는 저장 당시와 같은 빌드 기록이 필요합니다. 다른 빌드의 유효한 기존 저장이 있어도 새 결과는 제안으로 남기며, 확인 없이 덮어쓰지 않습니다."
                        : "슬롯 실행은 빌드별 지원 확인이 필요합니다. 저장 상태는 아래 확인 창에서 점검할 수 있습니다.", MessageType.Warning);
                if (qaSaveSlot != 0)
                    EditorGUILayout.HelpBox("정상 완료 후 비어 있는 슬롯에 저장합니다. 기존 슬롯이 있으면 새 결과는 별도 대기 항목으로 보존되며, 확인 없이 기존 내용을 바꾸지 않습니다. 불러오기는 저장 당시와 호환되는 빌드에서만 가능합니다.", MessageType.Warning);
                if (GUILayout.Button("기존 슬롯 저장 제안 확인")) AP01QaSlotReview.Open();
                if (qaRunCountIndex > 0)
                    EditorGUILayout.HelpBox(AP01QaPlayerLaunchController.DevelopmentValidationReady
                        ? "기본 성향은 3/10회×30초, 추가 성향은 3/10회×60초 또는 3회×600초를 개발 검증합니다. 각 회차의 초기화·종료 시간은 추가됩니다. 중단하면 현재 회차를 정리하고 남은 회차는 시작하지 않습니다."
                        : "반복은 슬롯 없이 새 계정으로 2~10회, 회당 30~600초, 합계 3,600초 이하를 지원합니다. 같은 시드도 프레임·호출 순서에 따라 결과가 달라질 수 있습니다.", MessageType.Warning);
                qaPlayerMinutes = EditorGUILayout.FloatField("플레이 시간 (분)", qaPlayerMinutes);
                durationBlocked = !TryQaPlayerDuration(qaPlayerMinutes, out qaDurationSeconds) ||
                    (AP01QaPlayerLaunchController.DevelopmentValidationReady &&
                     !AP01QaPlayerLaunchController.DevelopmentRequestForConditions(qaRunCountIndex + 1, qaDurationSeconds, qaLoadSlot, qaSaveSlot, qaPlayerPolicy >= 3,
                         selectedGoalId, selectedPolicyId, qaPlayerSeed, qaSeedMode == 0 ? "fixed" : "increment", "skip"));
                if (durationBlocked)
                    EditorGUILayout.HelpBox(AP01QaPlayerLaunchController.DevelopmentValidationReady
                        ? "현재 개발 검증은 성향별 제한된 반복 시간만 지원합니다. 슬롯 시험은 단일 실행이며 성향별 시간 제한이 적용됩니다."
                        : "30초~60분을 초 단위 정수로 입력하세요. 예: 0.5분 = 30초, 0.7분 = 42초.", MessageType.Warning);
                else
                {
                    EditorGUILayout.LabelField("회당 적용 시간", qaDurationSeconds + "초 · Stage1 성장 관찰 시간", wrapLabel);
                    EditorGUILayout.LabelField("실제 대기 시간", "게임 초기화·튜토리얼·종료 및 결과 수집 시간이 별도로 더해집니다.", wrapLabel);
                    if (qaRunCountIndex > 0)
                        EditorGUILayout.LabelField("계획 플레이 시간", ((qaRunCountIndex + 1) * qaDurationSeconds) + "초 · 준비와 수집 때문에 실제 소요는 더 깁니다.", wrapLabel);
                }
                if (qaRunCountIndex > 0)
                {
                    batchPlanBlocked = qaLoadSlot != 0 || qaSaveSlot != 0 || (!durationBlocked &&
                        !(AP01QaPlayerLaunchController.DevelopmentValidationReady
                            ? AP01QaPlayerLaunchController.DevelopmentRequestForConditions(qaRunCountIndex + 1, qaDurationSeconds, qaLoadSlot, qaSaveSlot, qaPlayerPolicy >= 3,
                                selectedGoalId, selectedPolicyId, qaPlayerSeed, qaSeedMode == 0 ? "fixed" : "increment", "skip")
                            : AP01QaPlayerLaunchController.LegacyBatchPlanWithinLimits(qaRunCountIndex + 1, qaDurationSeconds)));
                    if (batchPlanBlocked)
                        EditorGUILayout.HelpBox(AP01QaPlayerLaunchController.DevelopmentValidationReady
                            ? "성향별 허용 횟수·시간과 슬롯 없음을 확인하세요."
                            : "반복은 2~10회, 회당 30~600초, 합계 3,600초 이하이며 슬롯을 사용할 수 없습니다.", MessageType.Warning);
                }
                }
                else
                    EditorGUILayout.HelpBox(qaTutorialMode == 1
                        ? "신규 임시 계정으로 첫 안내를 관찰하고 청소 입력 대기에서 멈춥니다."
                        : qaTutorialMode == 2
                        ? "신규 임시 계정으로 첫 안내 후 게임의 청소 버튼 이벤트를 세 번 실행하고 대상 비활성 여부를 확인합니다. 그다음 단계는 지원하지 않습니다."
                        : qaTutorialMode == 3
                        ? "신규 임시 계정으로 첫 안내·청소 이후 게임 버튼으로 손님을 호출합니다. 호출과 도착 여부를 따로 기록하며 손님 안내 입력은 지원하지 않습니다."
                        : qaTutorialMode == 4
                        ? "신규 임시 계정으로 첫 안내·청소·호출 후 손님을 테이블에 안내합니다. 배정·도착·착석을 각각 기록하며 다음 주문 입력은 지원하지 않습니다."
                        : qaTutorialMode == 5
                        ? "신규 임시 계정으로 손님 착석 후 주문·서빙·식사와 테이블 코인 표시를 관찰합니다. 코인이 지갑에 수거됐는지는 확인하지 않으며 다음 테이블 청소 입력은 지원하지 않습니다."
                        : qaTutorialMode == 6
                        ? "신규 임시 계정으로 서빙 이후 테이블과 쓰레기를 정리하고 코인 구역 반환과 지갑 금액 변화를 관찰합니다. 지갑 증가의 정확한 출처는 확인할 수 없고 다음 싱크대 입력은 지원하지 않습니다."
                        : "신규 임시 계정으로 첫 튜토리얼을 자연 진행한 뒤 같은 소유 세션에서 목표 우선 성장 플레이를 " + tutorialGrowthLabel + " 실행합니다. 목표는 우든 클래식 테이블02입니다.", MessageType.Info);
                if (tutorialMode)
                    EditorGUILayout.HelpBox(qaTutorialMode == 7
                        ? "한 번만 실행하며 슬롯·반복은 사용하지 않습니다. 튜토리얼 준비 제한 300초와 이후 성장 시간 " + tutorialGrowthLabel + "는 별도입니다. 버튼 이벤트는 물리 터치나 사람의 이해를 측정하지 않습니다."
                        : "한 번만 실행하며 슬롯·반복·성장 플레이는 사용하지 않습니다. 준비·관찰 제한은 180초입니다. 버튼 이벤트는 물리 터치나 사람의 이해를 측정하지 않습니다.", MessageType.Info);
                bool seedBlocked = qaPlayerSeed < 1 || (!tutorialMode && qaRunCountIndex > 0 &&
                    qaSeedMode == 1 && (long)qaPlayerSeed + qaRunCountIndex > int.MaxValue);
                if (seedBlocked)
                    EditorGUILayout.HelpBox("시드는 1 이상의 정수여야 합니다. 반복 시 회차마다 증가하도록 선택했다면 마지막 회차도 정수 범위를 넘어서는 안 됩니다.", MessageType.Warning);
                bool tutorialBlocked = tutorialMode && !AP01QaPlayerLaunchController.DevelopmentValidationReady && (!AP01QaPlayerLaunchController.TutorialObservationAvailable ||
                    qaPlayerBuilds.Length == 0 || !AP01QaPlayerLaunchController.TutorialBuildIdAllowed(
                        tutorialModeName, qaPlayerBuilds[Mathf.Clamp(qaPlayerBuildIndex, 0, qaPlayerBuilds.Length - 1)]));
                bool diagnosticPlanBlocked = AP01QaPlayerLaunchController.SharedSingleUiDiagnosticReady && !AP01QaPlayerLaunchController.DevelopmentValidationReady &&
                    !(reviewedTenMinuteBuild && qaTutorialMode == 7 && qaPlayerSeed == 20261215);
                if (diagnosticPlanBlocked)
                    EditorGUILayout.HelpBox("진단은 지정된 빌드, 시드 20261215, '튜토리얼 자연 진행 후 성장 10분'을 선택해야 합니다.", MessageType.Warning);
                string validationGoalId = tutorialMode ? "TABLE01_02" : qaPlayerGoal >= 0 && qaPlayerGoal < QaPlayerGoalIds.Length ? QaPlayerGoalIds[qaPlayerGoal] : "unsupported";
                string validationPolicyId = tutorialMode ? "goal" : qaPlayerPolicy >= 0 && qaPlayerPolicy < QaPlayerPolicyIds.Length ? QaPlayerPolicyIds[qaPlayerPolicy] : "unsupported";
                bool developmentBlocked = AP01QaPlayerLaunchController.DevelopmentValidationReady &&
                    (qaPlayerBuilds.Length == 0 || !AP01QaPlayerLaunchController.DevelopmentValidationBuildAvailable(
                        qaPlayerBuilds[Mathf.Clamp(qaPlayerBuildIndex, 0, qaPlayerBuilds.Length - 1)]) ||
                    !AP01QaPlayerLaunchController.DevelopmentRequestForConditions(tutorialMode ? 1 : qaRunCountIndex + 1,
                        tutorialMode ? (qaTutorialMode == 7 ? tutorialGrowthSeconds : 60) : qaDurationSeconds,
                        tutorialMode ? 0 : qaLoadSlot, tutorialMode ? 0 : qaSaveSlot, !tutorialMode && qaPlayerPolicy >= 3,
                        validationGoalId, validationPolicyId, qaPlayerSeed, qaSeedMode == 0 ? "fixed" : "increment", tutorialModeName));
                if (developmentBlocked)
                    EditorGUILayout.HelpBox("개발 검증용 빌드와 허용된 성향·시간·계정 조건을 선택하세요.", MessageType.Warning);
                if (tutorialBlocked)
                    EditorGUILayout.HelpBox("선택한 빌드는 첫 튜토리얼 관찰을 검증하지 않았습니다.", MessageType.Warning);
                if ((!tutorialMode && qaRunCountIndex > 0 && !AP01QaPlayerLaunchController.BatchWorkerUiReady) ||
                    ((tutorialMode || qaRunCountIndex == 0) && !AP01QaPlayerLaunchController.SingleWorkerUiReady))
                    EditorGUILayout.HelpBox("새 실행 관리자를 검증하는 동안 시작 버튼이 잠겨 있습니다. 저장된 분석 결과는 아래에서 볼 수 있습니다.", MessageType.Warning);
                using (new EditorGUI.DisabledScope(qaPlayerBuilds.Length == 0 || psychologyBlocked || goal03Blocked || tutorialBlocked || diagnosticPlanBlocked || developmentBlocked || seedBlocked || tutorialGrowthDurationBlocked || (!tutorialMode && (candidatePolicyBlocked || durationBlocked || batchPlanBlocked)) ||
                    ((tutorialMode || qaRunCountIndex == 0) && !AP01QaPlayerLaunchController.SingleWorkerUiReady) ||
                    (!tutorialMode && qaRunCountIndex > 0 && !AP01QaPlayerLaunchController.BatchWorkerUiReady)))
                    if (GUILayout.Button("독립 QA Player 시작"))
                    {
                        if (!StartSelectedQaPlayer(out string reason)) message = reason;
                        else message = "실행 요청을 접수했습니다. Player 생성·진행과 종료 결과는 아래 상태에서 확인하세요.";
                    }
            }
            EditorGUILayout.LabelField("독립 실행 상태", AP01QaPlayerLaunchController.Status, wrapLabel);
            EditorGUILayout.LabelField("첫 튜토리얼 관찰", AP01QaPlayerLaunchController.TutorialStatus, wrapLabel);
            EditorGUILayout.LabelField("단일 실행 중단", AP01QaPlayerLaunchController.SingleStopStatus, wrapLabel);
            using (new EditorGUI.DisabledScope(!AP01QaPlayerLaunchController.CanRequestSingleStop))
                if (GUILayout.Button("현재 단일 실행 중단 요청 · 정리 후 종료"))
                {
                    if (!AP01QaPlayerLaunchController.RequestSingleStop(out string stopReason)) message = stopReason;
                    else message = "중단을 요청했습니다. 실제 수신과 정리 결과는 종료 후 확인하세요.";
                }
            EditorGUILayout.LabelField("요청 조건 대조", AP01QaPlayerLaunchController.ConfigurationStatus, wrapLabel);
            EditorGUILayout.LabelField("슬롯 결과", AP01QaPlayerLaunchController.SlotStatus, wrapLabel);
            EditorGUILayout.LabelField("요청 진행", AP01QaPlayerLaunchController.BatchProgress, wrapLabel);
            EditorGUILayout.LabelField("이번 요청 결과", AP01QaPlayerLaunchController.BatchOutcome, wrapLabel);
            using (new EditorGUI.DisabledScope(!AP01QaPlayerLaunchController.CanRequestBatchStop))
                if (GUILayout.Button(AP01QaPlayerLaunchController.ReviewedBatchActive ? "반복 즉시 중단 요청 · 현재 회차 정리 후 종료 (Esc)" : "반복 실행 중단 요청 · 진행 중인 회차는 종료 후 수집"))
                {
                    if (!AP01QaPlayerLaunchController.RequestBatchStop(out string stopReason)) message = stopReason;
                    else message = AP01QaPlayerLaunchController.ReviewedBatchActive ? "중단 요청을 접수했습니다. 현재 회차의 실제 수신과 정리를 확인하세요." : "중단을 요청했습니다. 진행 중인 회차가 있으면 종료·수집 후 멈추고, 없으면 다음 회차를 시작하지 않습니다.";
                }
            if (!string.IsNullOrEmpty(AP01QaPlayerLaunchController.LastBatchPath))
            {
                EditorGUILayout.LabelField("이번 요청 기록", AP01QaPlayerLaunchController.LastBatchPath, wrapLabel);
                string summary = Path.Combine(AP01QaPlayerLaunchController.LastBatchPath, "batch-summary.json");
                string request = Path.Combine(AP01QaPlayerLaunchController.LastBatchPath, "batch-request.json");
                string reveal = File.Exists(summary) ? summary : File.Exists(request) ? request : null;
                using (new EditorGUI.DisabledScope(reveal == null))
                    if (GUILayout.Button("이번 요청 기록 폴더 열기")) EditorUtility.RevealInFinder(reveal);
            }
            if (!string.IsNullOrEmpty(AP01QaPlayerLaunchController.PreviousRequestOutcome))
            {
                EditorGUILayout.LabelField("이전 요청 결과", AP01QaPlayerLaunchController.PreviousRequestOutcome, wrapLabel);
                EditorGUILayout.LabelField("이전 요청 기록", AP01QaPlayerLaunchController.PreviousRequestPath, wrapLabel);
            }
            if (!string.IsNullOrEmpty(AP01QaPlayerLaunchController.LastLogPath))
                EditorGUILayout.LabelField("실행 로그", AP01QaPlayerLaunchController.LastLogPath, wrapLabel);
            EditorGUILayout.LabelField("결과 수집", AP01QaPlayerLaunchController.CollectionStatus, wrapLabel);
            if (!string.IsNullOrEmpty(AP01QaPlayerLaunchController.LastCollectionPath))
            {
                EditorGUILayout.LabelField("결과 폴더", AP01QaPlayerLaunchController.LastCollectionPath, wrapLabel);
                if (GUILayout.Button("결과 폴더 열기")) EditorUtility.RevealInFinder(Path.Combine(AP01QaPlayerLaunchController.LastCollectionPath, "collection.json"));
            }
            EditorGUILayout.HelpBox("단일 실행 중단은 수신 기능이 포함된 빌드에서만 사용할 수 있습니다. 중단 요청 전달과 실제 수신·정리 완료는 다르므로 종료 후 결과를 확인하세요. 실행 중 실시간 재화는 표시하지 않습니다. 수집 성공과 게임 검증 통과는 별개입니다.", MessageType.Warning);
            DrawOfflineReportLinks();
            DrawOfflineAutoPlaySummary();
            DrawOfflineGrowthComparison();
        }

        private void DrawActiveSharedRequestSummary()
        {
            if (!AP01QaPlayerLaunchController.Busy) return;
            JObject request = AP01QaPlayerLaunchController.ActiveSharedRequestForDisplay;
            if (request == null) return;
            EditorGUILayout.LabelField("연결된 실행 요청 · 읽기 전용", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("요청 ID", OfflineValue(request["batchId"]), wrapLabel);
            EditorGUILayout.LabelField("요청한 빌드 ID", OfflineValue(request["buildId"]), wrapLabel);
            EditorGUILayout.LabelField("요청한 성향", OfflinePolicy(request["policyId"]), wrapLabel);
            EditorGUILayout.LabelField("목표 / 튜토리얼 ID", OfflineValue(request["goalId"]) + " / " + OfflineValue(request["tutorialMode"]), wrapLabel);
            string seedMode = (string)request["seedMode"];
            string seedLabel = seedMode == "fixed" ? "매 회차 같은 시드" : seedMode == "increment" ? "회차마다 시드 1 증가" : "미확인";
            EditorGUILayout.LabelField("시작 시드 / 반복 시드", OfflineValue(request["seed"]) + " / " + seedLabel, wrapLabel);
            EditorGUILayout.LabelField("요청 횟수 / 회당 성장 시간", OfflineValue(request["runCount"]) + "회 / " + OfflineValue(request["seconds"]) + "초", wrapLabel);
            EditorGUILayout.LabelField("불러오기 / 저장 슬롯", OfflineValue(request["loadSlot"]) + " / " + OfflineValue(request["saveSlot"]) + " (0 = 사용 안 함)", wrapLabel);
            EditorGUILayout.HelpBox("위 요약은 연결된 요청 조건입니다. 실제 Player 생성·진행·종료는 아래 상태에서 확인합니다. 아래 입력은 다음 실행 계획이며, 진행 중 요청은 변경하지 않습니다.", MessageType.Info);
        }

        // Read-only links to analyses explicitly selected by the user.
        private void DrawOfflineReportLinks()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("최근 수집 회차 분석", EditorStyles.boldLabel);
            bool canAnalyze = AP01QaOfflineAnalysisLauncher.CanStart(out string analysisRunId, out string analysisReason);
            using (new EditorGUI.DisabledScope(!canAnalyze))
                if (GUILayout.Button("최근 수집 회차 분석하기"))
                {
                    AP01QaOfflineAnalysisLauncher.TryStart(out string analysisMessage); message = analysisMessage;
                }
            EditorGUILayout.LabelField(AP01QaOfflineAnalysisLauncher.Status, wrapLabel);
            if (!AP01QaOfflineAnalysisLauncher.Busy) EditorGUILayout.LabelField(analysisReason, wrapLabel);
            EditorGUILayout.HelpBox("새 플레이 없이 최근 수집 기록을 분석합니다. 실행 실패나 미완료 판정은 바뀌지 않습니다. 분석 중에는 최대 120초까지 기다릴 수 있습니다.", MessageType.Info);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("묶음 실행 관측", EditorStyles.boldLabel);
            bool canAnalyzeBatch = AP01QaOfflineAnalysisLauncher.CanStartBatch(out string analysisBatchId, out string batchReason);
            using (new EditorGUI.DisabledScope(!canAnalyzeBatch))
                if (GUILayout.Button("이 창의 묶음 실행 분석하기"))
                { AP01QaOfflineAnalysisLauncher.TryStartBatch(out string batchMessage); message = batchMessage; }
            if (!AP01QaOfflineAnalysisLauncher.Busy) EditorGUILayout.LabelField(batchReason, wrapLabel);
            EditorGUILayout.HelpBox("반복 요청의 회차별 실행·종료·소유 메모리 표본을 분석합니다. 게임 통과·메모리 누수 판정이 아니며, 성향 열 개를 각각 실행한 suite 전체와는 다릅니다.", MessageType.Info);
            DrawOfflineBatchReport();
            DrawOfflinePersonaSuiteReport();
            using (new EditorGUI.DisabledScope(!AP01QaOfflineAnalysisLauncher.Busy))
                if (GUILayout.Button("기록 분석 중단 요청")) AP01QaOfflineAnalysisLauncher.RequestAnalysisStop();
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("저장된 분석 보고서 열기", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("이미 만든 분석 결과를 선택해 봅니다. 새 플레이나 분석을 실행하지 않습니다. 실제 실행과 합성 자료 여부는 각 보고서의 출처를 확인하세요.", MessageType.Info);
            if (GUILayout.Button("저장된 분석 목록 찾기"))
            {
                try { qaRecentAnalyses = ListOfflineSummaries(RequireOfflineQaWorkspace()); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is InvalidOperationException || ex is System.Security.SecurityException)
                { qaRecentAnalyses = null; message = "QA 작업공간의 저장된 분석을 찾지 못했습니다. (" + ex.GetType().Name + ")"; }
            }
            if (qaRecentAnalyses != null)
            {
                EditorGUILayout.LabelField("찾은 분석 " + qaRecentAnalyses.Items.Count + "개" +
                    (qaRecentAnalyses.Incomplete ? " · 제한에 도달했거나 읽지 못한 항목 있음: 전체 결과가 아닌 일부만 표시" : "") + " · 최신순 아님", wrapLabel);
                // Long report paths must not set the whole scroll view's minimum width.
                var historyButton = new GUIStyle(wrapButton) { wordWrap = true, fixedWidth = 0, fixedHeight = 0, stretchWidth = true };
                float historyWidth = Mathf.Max(1, position.width - 48);
                foreach (var item in qaRecentAnalyses.Items)
                {
                    var execution = item.Item2["execution"];
                    string analysisFolder = Path.GetFileName(Path.GetDirectoryName(item.Item1));
                    if (analysisFolder.Length > 80) analysisFolder = analysisFolder.Substring(0, 80) + "…";
                    string label = OfflineValue(item.Item2["runId"]) + " · 출처 " + OfflineValue(item.Item2["recordKind"]) + " · " +
                        OfflineStatus(execution?["runnerStatus"]) + " / 원본 " + OfflineStatus(execution?["sourceVerdict"]) + " · 분석 폴더 " + analysisFolder;
                    var content = new GUIContent(label, item.Item1);
                    float historyHeight = Mathf.Max(32, historyButton.CalcHeight(content, historyWidth));
                    if (GUILayout.Button(content, historyButton,
                        GUILayout.MinWidth(0), GUILayout.MaxWidth(historyWidth), GUILayout.ExpandWidth(true), GUILayout.Height(historyHeight)))
                    {
                        try
                        {
                            qaReportSummary = ReadOfflineSummary(item.Item1, RequireOfflineQaWorkspace());
                            qaReportSummaryPath = item.Item1; qaOfflineSummary = qaReportSummary;
                            message = "저장된 분석을 선택했습니다. 출처와 원본 판정을 함께 확인하세요.";
                        }
                        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is Newtonsoft.Json.JsonException || ex is InvalidOperationException || ex is System.Security.SecurityException)
                        { qaReportSummary = null; qaReportSummaryPath = null; qaOfflineSummary = null; message = "선택한 분석이 변경됐거나 읽을 수 없습니다."; }
                    }
                }
                EditorGUILayout.HelpBox("목록은 QA 작업공간 evidence에서 최대 3단계·512개 폴더·1,024개 항목·32개 결과만 읽습니다. 파일 형식 확인은 실제 실행·진위를 인증하지 않습니다.", MessageType.Info);
            }
            if (GUILayout.Button("개별 실행 분석 선택 (summary.json)"))
            {
                string workspace = RequireOfflineQaWorkspace();
                string path = EditorUtility.OpenFilePanel("개별 실행 분석 선택", workspace, "json");
                if (!string.IsNullOrEmpty(path))
                {
                    try
                    {
                        qaReportSummary = ReadOfflineSummary(path, workspace);
                        qaReportSummaryPath = Path.GetFullPath(path);
                        qaOfflineSummary = qaReportSummary;
                        message = "개별 분석을 선택했습니다. 아래에서 보고서 종류를 고르세요.";
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is Newtonsoft.Json.JsonException || ex is InvalidOperationException)
                    {
                        qaReportSummary = null; qaReportSummaryPath = null;
                        message = "개별 분석을 읽지 못했습니다. QA 작업공간의 지원되는 summary.json을 선택하세요.";
                    }
                }
            }
            if (qaReportSummary != null)
            {
                EditorGUILayout.LabelField("선택한 실행", OfflineValue(qaReportSummary["runId"]), wrapLabel);
                EditorGUILayout.LabelField("게임 빌드 ID", OfflineValue(qaReportSummary["inputs"]?["gameBuildId"]), wrapLabel);
                EditorGUILayout.LabelField("실행기 / 원본 판정", OfflineStatus(qaReportSummary["execution"]?["runnerStatus"]) + " / " + OfflineStatus(qaReportSummary["execution"]?["sourceVerdict"]), wrapLabel);
                EditorGUILayout.LabelField("선택한 분석 폴더", Path.GetDirectoryName(qaReportSummaryPath), wrapLabel);
                using (new EditorGUI.DisabledScope(AP01QaOfflineAnalysisLauncher.Busy || AP01QaPlayerLaunchController.Busy))
                {
                    if (GUILayout.Button("선택한 보고서의 원기록 재분석 · 원 보고서 보존"))
                    { AP01QaOfflineAnalysisLauncher.TryStartHistoricalSummary(qaReportSummaryPath, out string reanalysisReason); message = reanalysisReason; }
                    EditorGUILayout.BeginHorizontal();
                    if (GUILayout.Button("이 보고서를 비교 A로 선택"))
                    { qaGrowthFirstSummaryPath = qaReportSummaryPath; qaGrowthFirstRunId = (string)qaReportSummary["runId"]; }
                    if (GUILayout.Button("이 보고서를 비교 B로 선택"))
                    { qaGrowthSecondSummaryPath = qaReportSummaryPath; qaGrowthSecondRunId = (string)qaReportSummary["runId"]; }
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.LabelField("비교 A / B 실행", (qaGrowthFirstRunId ?? "미선택") + " / " + (qaGrowthSecondRunId ?? "미선택"), wrapLabel);
                    using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(qaGrowthFirstSummaryPath) || string.IsNullOrEmpty(qaGrowthSecondSummaryPath)))
                        if (GUILayout.Button("선택한 A·B 경제·입력 비교 만들기"))
                        { AP01QaOfflineAnalysisLauncher.TryStartGrowthComparison(qaGrowthFirstSummaryPath, qaGrowthSecondSummaryPath, out string compareReason); message = compareReason; }
                }
                EditorGUILayout.LabelField("서로 다른 가격·빌드도 비교할 수 있습니다. 원 보고서를 변경하지 않으며 조건 차이를 인과효과로 판정하지 않습니다.", wrapLabel);
                if (File.Exists(Path.Combine(Path.GetDirectoryName(qaReportSummaryPath), "overview.html")))
                    DrawSelectedReportButton("전체 결과 보고서 · 설정과 실제 결과", qaReportSummaryPath, "overview.html", false);
                DrawSelectedReportButton("수거 관측 보고서", qaReportSummaryPath, "collection-observed.html", false);
                EditorGUILayout.LabelField("기록에서 관측된 수거만 표시합니다. 기록이 없으면 실제 행동이 없었다고 확정하지 않습니다.", wrapLabel);
                DrawSelectedReportButton("플레이 심리 가설 보고서", qaReportSummaryPath, "psychology.html", false);
                EditorGUILayout.LabelField("행동 기록을 바탕으로 한 검토 가설입니다. 실제 사람의 감정이나 재미를 측정한 결과가 아닙니다.", wrapLabel);
                DrawSelectedReportButton("해당 실행의 이상 후보", qaReportSummaryPath, "issues.html", false);
                EditorGUILayout.LabelField("이상 신호는 게임 결함 확정이 아닙니다. 이 보고서는 여러 회차의 오류 통계와 구분합니다.", wrapLabel);
                DrawSelectedReportButton("경제·성장 흐름", qaReportSummaryPath, "growth-economy.html", false);
                DrawSelectedReportButton("시간별 코인·구매 기록", qaReportSummaryPath, "minute-timeline.html", false);
                DrawSelectedReportButton("플레이 행동 관측", qaReportSummaryPath, "persona-observed.html", false);
                DrawSelectedReportButton("마지막 기록과 종료 관측", qaReportSummaryPath, "continuity.html", false);
                EditorGUILayout.HelpBox("아래 요약도 같은 회차로 선택했습니다. 내보내기는 현재 분석의 CSV·JSON을 새 QA 전용 폴더에 복사하며 원본 기록은 변경하지 않습니다.", MessageType.Info);
                if (GUILayout.Button("선택한 분석 CSV·JSON 내보내기"))
                {
                    try
                    {
                        var exported = ExportOfflineAnalysisFiles(qaReportSummaryPath, RequireOfflineQaWorkspace());
                        message = "분석 파일 " + exported.Item2 + "개를 새 QA 내보내기 폴더에 복사했습니다: " + exported.Item1;
                        RevealOfflineExportAfterGui(Path.Combine(exported.Item1, "summary.json"));
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is Newtonsoft.Json.JsonException || ex is InvalidOperationException || ex is System.Security.SecurityException)
                    { message = "내보내기를 완료하지 못했습니다. 기존 파일은 덮어쓰지 않으며, 일부 복사된 새 폴더가 남았을 수 있습니다. (" + ex.GetType().Name + ")"; }
                }
                if (GUILayout.Button("보고서·사진 함께 내보내기"))
                {
                    try
                    {
                        var exported = ExportOfflineReportPackage(qaReportSummaryPath, RequireOfflineQaWorkspace());
                        message = "보고서 묶음 " + exported.Item2 + "개 파일(기록된 사진 " + exported.Item3 + "장 포함)을 새 폴더에 보존했습니다. 사진 미확보 표시는 그대로 유지됩니다: " + exported.Item1;
                        RevealOfflineExportAfterGui(Path.Combine(exported.Item1, "overview.html"));
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is Newtonsoft.Json.JsonException || ex is InvalidOperationException || ex is System.Security.SecurityException)
                    { message = "보고서 묶음을 완료하지 못했습니다. 원본과 일부 새 출력은 보존됩니다. (" + ex.GetType().Name + ")"; }
                }
            }
            if (GUILayout.Button("여러 실행의 오류 통계 선택 (aggregate.json)"))
            {
                string workspace = RequireOfflineQaWorkspace();
                string path = EditorUtility.OpenFilePanel("오류 통계 선택", workspace, "json");
                if (!string.IsNullOrEmpty(path))
                {
                    try
                    {
                        qaReportAggregate = ReadOfflineAggregate(path, workspace);
                        qaReportAggregatePath = Path.GetFullPath(path);
                        message = "오류 통계를 선택했습니다. 출처와 분모 상태를 보고서에서 확인하세요.";
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is Newtonsoft.Json.JsonException || ex is InvalidOperationException)
                    {
                        qaReportAggregate = null; qaReportAggregatePath = null;
                        message = "통계를 읽지 못했습니다. QA 작업공간의 지원되는 aggregate.json을 선택하세요.";
                    }
                }
            }
            if (qaReportAggregate != null)
            {
                EditorGUILayout.LabelField("선택한 통계 폴더", Path.GetDirectoryName(qaReportAggregatePath), wrapLabel);
                EditorGUILayout.LabelField("입력 실행 수", OfflineValue(qaReportAggregate["runs"]), wrapLabel);
                DrawSelectedReportButton("오류 통계 보고서", qaReportAggregatePath, "index.html", true);
                EditorGUILayout.HelpBox("관측 건수는 중복 신호를 포함할 수 있습니다. 입력 출처와 분모가 미확인이면 발생률이나 실제 유저 비율로 해석하지 않습니다.", MessageType.Warning);
            }
            EditorGUILayout.HelpBox("보고서가 없는 항목은 미생성·미수집입니다. 미실행은 0건이나 통과가 아닙니다. HTML은 브라우저가 다시 여는 경로이므로 검사 이후 교체 가능성을 배제할 수 없으며 파일 진위를 인증하지 않습니다.", MessageType.Warning);
        }

        private void DrawOfflinePersonaSuiteReport()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("묶음 오류 관측·개별 행동 보고서", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(AP01QaOfflineAnalysisLauncher.Busy || AP01QaPlayerLaunchController.Busy || !AP01QaPlayerLaunchController.IsQaProject()))
                if (GUILayout.Button("완료한 성향 묶음 파일 선택·분석"))
                {
                    string path = EditorUtility.OpenFilePanel("완료한 성향 묶음의 result.json 선택", Path.Combine(Path.GetDirectoryName(Application.dataPath), "QASmokeRuns"), "json");
                    if (!string.IsNullOrEmpty(path)) { AP01QaOfflineAnalysisLauncher.TryStartSuite(path, out string reason); message = reason; }
                }
            EditorGUILayout.HelpBox("정확한 10성향 완료 파일만 받습니다. 각 회차 분석·종료 관측과 묶음 오류 집계를 순서대로 만듭니다. 분석 21단계, 단계당 최대 120초·전체 예산 2,592초이며 중단하면 다음 분석은 시작하지 않습니다. 새 플레이는 실행하지 않습니다.", MessageType.Info);
            if (GUILayout.Button("저장된 성향 묶음 분석 선택 (suite-analysis.json)"))
            {
                string path = EditorUtility.OpenFilePanel("성향 묶음 분석 선택", RequireOfflineQaWorkspace(), "json");
                if (!string.IsNullOrEmpty(path))
                {
                    try { qaReportSuite = AP01QaOfflineAnalysisLauncher.ReadCompletedSuite(path); qaReportSuitePath = Path.GetFullPath(path); message = "묶음 오류 관측·개별 행동 보고서를 선택했습니다."; }
                    catch (Exception ex) { qaReportSuite = null; qaReportSuitePath = null; message = "완료한 성향 묶음 분석을 읽지 못했습니다. (" + ex.GetType().Name + ")"; }
                }
            }
            if (qaReportSuite == null) return;
            string folder = Path.GetDirectoryName(qaReportSuitePath);
            EditorGUILayout.LabelField("선택한 성향 묶음", OfflineValue(qaReportSuite["smokeId"]), wrapLabel);
            EditorGUILayout.LabelField("빌드 / 회당 설정 시간", OfflineValue(qaReportSuite["buildId"]) + " / " + OfflineValue(qaReportSuite["seconds"]) + "초", wrapLabel);
            foreach (JObject member in (JArray)qaReportSuite["members"])
            {
                int index = (int)member["index"];
                EditorGUILayout.LabelField(OfflinePolicy(member["policyId"]) + " · " + OfflineValue(member["runId"]), wrapLabel);
                if (GUILayout.Button("이 성향의 개별 행동·오류 분석 선택"))
                    try
                    {
                        AP01QaOfflineAnalysisLauncher.ReadCompletedSuite(qaReportSuitePath);
                        string path = Path.Combine(folder, "run-" + index, "summary.json");
                        qaReportSummary = ReadOfflineSummary(path, RequireOfflineQaWorkspace()); qaReportSummaryPath = path; qaOfflineSummary = qaReportSummary;
                        message = "개별 행동 보고서를 선택했습니다. 행동 접수는 완료나 실제 사람의 성향을 뜻하지 않습니다.";
                    }
                    catch (Exception ex) { message = "개별 분석을 읽지 못했습니다. (" + ex.GetType().Name + ")"; }
                if (GUILayout.Button("이 요청의 종료·메모리 관측 선택"))
                    try
                    {
                        AP01QaOfflineAnalysisLauncher.ReadCompletedSuite(qaReportSuitePath);
                        string path = Path.Combine(folder, "request-" + index, "batch-observation.json");
                        qaReportBatch = ReadOfflineBatch(path, RequireOfflineQaWorkspace()); qaReportBatchPath = path;
                    }
                    catch (Exception ex) { message = "요청 관측을 읽지 못했습니다. (" + ex.GetType().Name + ")"; }
            }
            string aggregate = Path.Combine(folder, "aggregate", "aggregate.json");
            DrawSelectedReportButton("묶음 오류 관측 보고서", aggregate, "index.html", true);
            if (GUILayout.Button("성향 묶음 CSV·JSON 내보내기"))
                try
                {
                    var exported = ExportOfflineSuiteFiles(qaReportSuitePath, RequireOfflineQaWorkspace());
                    message = "성향 묶음 파일 " + exported.Item2 + "개를 새 QA 폴더에 복사했습니다: " + exported.Item1;
                    RevealOfflineExportAfterGui(Path.Combine(exported.Item1, "suite-analysis.json"));
                }
                catch (Exception ex) { message = "묶음 내보내기 실패 · 기존 기록과 부분 새 출력 보존 (" + ex.GetType().Name + ")"; }
            EditorGUILayout.HelpBox("원본 INCONCLUSIVE 판정과 미수집 자료를 유지합니다. 오류 관측 건수는 원인·오류율·성향 간 우열이 아닙니다. 실제 사람의 감정, 동일 조건 성능 우열이나 인과를 확정하지 않습니다. 내보낸 CSV·JSON에는 HTML이 포함되지 않습니다.", MessageType.Warning);
        }

        private static Tuple<string, int> ExportOfflineSuiteFiles(string metadata, string workspace)
        {
            var model = AP01QaOfflineAnalysisLauncher.ReadCompletedSuite(metadata);
            string required = RequireOfflineQaWorkspace();
            if (!AP01QaProjectPath.Matches(workspace, required)) throw new IOException("QA 작업공간 불일치");
            string folder = Path.GetDirectoryName(Path.GetFullPath(metadata)), root = Path.GetFullPath(workspace);
            var files = (JArray)model["outputFiles"].DeepClone();
            files.Add(new JObject { ["path"] = "suite-analysis.json", ["sha256"] = HashOfflineVerifiedFile(metadata) });
            foreach (var file in files)
                if ((string)file["sha256"] != HashOfflineVerifiedFile(Path.Combine(folder, (string)file["path"]))) throw new IOException("내보내기 전 묶음 파일 변경");
            string exports = Path.Combine(root, "QAExports");
            if (Directory.Exists(exports) && (File.GetAttributes(exports) & FileAttributes.ReparsePoint) != 0) throw new IOException("내보내기 연결 경로 거부");
            Directory.CreateDirectory(exports);
            string destination = Path.Combine(exports, "persona-suite-" + Guid.NewGuid().ToString("N"));
            if (File.Exists(destination) || Directory.Exists(destination)) throw new IOException("출력 경로가 이미 있습니다.");
            Directory.CreateDirectory(destination);
            foreach (var file in files)
            {
                string relative = (string)file["path"], target = Path.Combine(destination, relative), parent = Path.GetDirectoryName(target);
                Directory.CreateDirectory(parent);
                for (string part = parent; ; part = Path.GetDirectoryName(part))
                {
                    if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0) throw new IOException("내보내기 연결 경로 거부");
                    if (string.Equals(Path.GetFullPath(part), Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase)) break;
                }
                CopyOfflineVerifiedFile(Path.Combine(folder, relative), target);
                if ((string)file["sha256"] != HashOfflineVerifiedFile(target)) throw new IOException("복사한 묶음 파일 hash 불일치 · 부분 출력 보존");
            }
            return Tuple.Create(destination, files.Count);
        }

        private static string HashOfflineVerifiedFile(string path)
        {
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                CheckOfflineReadHandle(file, path);
                if (file.Length > 8 * 1024 * 1024) throw new IOException("분석 파일 크기 상한 초과");
                using (var hash = System.Security.Cryptography.SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
            }
        }

        private void DrawOfflineBatchReport()
        {
            if (GUILayout.Button("저장된 묶음 관측 선택 (batch-observation.json)"))
            {
                string workspace = RequireOfflineQaWorkspace();
                string path = EditorUtility.OpenFilePanel("묶음 실행 관측 선택", workspace, "json");
                if (!string.IsNullOrEmpty(path))
                {
                    try { qaReportBatch = ReadOfflineBatch(path, workspace); qaReportBatchPath = Path.GetFullPath(path); message = "저장된 묶음 관측을 선택했습니다. 파일 형식 확인은 출처 인증이 아닙니다."; }
                    catch (Exception ex) { qaReportBatch = null; qaReportBatchPath = null; message = "묶음 관측을 읽지 못했습니다. (" + ex.GetType().Name + ")"; }
                }
            }
            if (qaReportBatch == null) return;
            EditorGUILayout.LabelField("요청 / 기록 / 미기록 회차", OfflineValue(qaReportBatch["requestedRuns"]) + " / " + OfflineValue(qaReportBatch["recordedRuns"]) + " / " + OfflineValue(qaReportBatch["unrecordedRuns"]), wrapLabel);
            EditorGUILayout.LabelField("실행기 완료·직접 종료·Job 0 기록", OfflineValue(qaReportBatch["counts"]?["runnerCompleteWithExitAndJobZero"]), wrapLabel);
            EditorGUILayout.LabelField("선택한 묶음 분석 폴더", Path.GetDirectoryName(qaReportBatchPath), wrapLabel);
            if (File.Exists(Path.Combine(Path.GetDirectoryName(qaReportBatchPath), "overview.html")))
                DrawSelectedReportButton("전체 순차 실행 결과 보고서", qaReportBatchPath, "overview.html", false, true);
            foreach (JObject row in (JArray)qaReportBatch["rows"])
            {
                EditorGUILayout.LabelField(OfflineValue(row["runId"]) + " · 실행기 " + OfflineStatus(row["runnerStatus"]) + " · 원본 " + OfflineStatus(row["sourceVerdict"]), wrapLabel);
                EditorGUILayout.LabelField("직접 종료 " + OfflineTriState(row["directExitRecorded"]) + " · 소유 Job 비움 " + OfflineTriState(row["jobEmpty"]) + " · 메모리 표본 " + OfflineValue(row["memory"]?["samples"]), wrapLabel);
            }
            DrawSelectedReportButton("묶음 실행·종료·메모리 관측 보고서", qaReportBatchPath, "batch-observation.html", false, true);
            if (GUILayout.Button("선택한 묶음 CSV·JSON 내보내기"))
            {
                try
                {
                    var exported = ExportOfflineAnalysisFiles(qaReportBatchPath, RequireOfflineQaWorkspace(), true);
                    message = "묶음 파일 " + exported.Item2 + "개를 새 QA 내보내기 폴더에 복사했습니다: " + exported.Item1;
                    RevealOfflineExportAfterGui(Path.Combine(exported.Item1, "batch-observation.json"));
                }
                catch (Exception ex) { message = "묶음 내보내기를 완료하지 못했습니다. 기존 파일은 보존하며 일부 새 출력이 남았을 수 있습니다. (" + ex.GetType().Name + ")"; }
            }
            EditorGUILayout.HelpBox("미기록은 미시작·통과·0건이 아닙니다. 메모리는 직접 소유 Player의 기록된 표본이며 실제 최고점이나 누수를 입증하지 않습니다. 원본 실행 판정은 변경하지 않습니다.", MessageType.Warning);
        }

        private static string OfflineTriState(JToken value) => value?.Type != JTokenType.Boolean ? "미수집" : (bool)value ? "확인" : "미확인 또는 아니요";

        private void RevealOfflineExportAfterGui(string path)
        {
            // Opening Explorer can change focus or re-enter Editor UI. Finish the
            // current IMGUI layout before revealing an already verified export.
            EditorApplication.delayCall += () =>
            {
                if (this == null) return;
                try { EditorUtility.RevealInFinder(path); }
                catch (ExitGUIException) { throw; }
                catch (Exception ex)
                {
                    message = "파일 내보내기는 완료됐지만 폴더를 자동으로 열지 못했습니다. 위 내보내기 경로를 확인하세요. (" + ex.GetType().Name + ")";
                }
                Repaint();
            };
        }

        private static JObject ReadOfflineBatch(string path, string workspace)
        {
            var value = ReadOfflineJson(path, workspace, "batch-observation.json");
            if ((int?)value["schemaVersion"] != 1 || (string)value["tool"] != "qa-batch-observation-v1" ||
                value["requestedRuns"]?.Type != JTokenType.Integer || (int)value["requestedRuns"] < 1 || (int)value["requestedRuns"] > 100 ||
                value["recordedRuns"]?.Type != JTokenType.Integer || !(value["rows"] is JArray rows) || rows.Count != (int)value["recordedRuns"] ||
                rows.Count > (int)value["requestedRuns"] || value["unrecordedRuns"]?.Type != JTokenType.Integer ||
                (int)value["unrecordedRuns"] != (int)value["requestedRuns"] - rows.Count || !(value["counts"] is JObject) ||
                !System.Text.RegularExpressions.Regex.IsMatch((string)value["batchHash"] ?? "", "\\A[a-f0-9]{64}\\z"))
                throw new InvalidOperationException("Unsupported batch observation.");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var token in rows)
                if (!(token is JObject row) || !System.Text.RegularExpressions.Regex.IsMatch((string)row["runId"] ?? "", "\\A[a-f0-9]{32}\\z") || !seen.Add((string)row["runId"]))
                    throw new InvalidOperationException("Invalid batch row.");
            string[] classifications = { "RUNNER_COMPLETE_WITH_EXIT_AND_JOB_ZERO", "TIMEOUT_RECORDED", "NONZERO_EXIT_RECORDED", "NOT_STARTED_RECORDED", "STOP_RECORDED", "UNCONFIRMED" };
            string[] countNames = { "runnerCompleteWithExitAndJobZero", "timeoutRecorded", "nonzeroExitRecorded", "notStartedRecorded", "stopRecorded", "unconfirmed" };
            for (int i = 0; i < countNames.Length; i++)
                if (value["counts"][countNames[i]]?.Type != JTokenType.Integer || (int)value["counts"][countNames[i]] != rows.Count(row => (string)row["classification"] == classifications[i]))
                    throw new InvalidOperationException("Invalid batch counts.");
            if (rows.Any(row => !classifications.Contains((string)row["classification"]))) throw new InvalidOperationException("Invalid batch classification.");
            return value;
        }

        private static JObject ReadOfflineAggregate(string path, string workspace)
        {
            var value = ReadOfflineJson(path, workspace, "aggregate.json");
            if ((int?)value["schemaVersion"] != 1 || (string)value["source"] != "EXPLICIT_OFFLINE_SUMMARIES" ||
                value["runs"]?.Type != JTokenType.Integer || !(value["issueStatistics"] is JObject))
                throw new InvalidOperationException("Unsupported issue statistics.");
            return value;
        }

        private sealed class OfflineSummaryListing
        {
            internal readonly List<Tuple<string, JObject>> Items = new List<Tuple<string, JObject>>();
            internal bool Incomplete;
        }

        private static OfflineSummaryListing ListOfflineSummaries(string workspace)
        {
            string required = RequireOfflineQaWorkspace();
            if (!AP01QaProjectPath.Matches(workspace, required)) throw new InvalidOperationException("QA 작업공간 경로 불일치.");
            var result = new OfflineSummaryListing();
            string evidence = AP01QaProjectPaths.EvidenceRoot;
            if (!Directory.Exists(evidence)) { result.Incomplete = true; return result; }
            if ((File.GetAttributes(evidence) & FileAttributes.ReparsePoint) != 0) throw new IOException("Evidence 연결 경로는 사용할 수 없습니다.");
            var pending = new Queue<Tuple<string, int>>(); pending.Enqueue(Tuple.Create(evidence, 0));
            int visited = 0, inspected = 0; long examinedBytes = 0;
            while (pending.Count > 0)
            {
                if (visited >= 512 || inspected >= 1024 || result.Items.Count >= 32 || examinedBytes >= 8 * 1024 * 1024)
                { result.Incomplete = true; break; }
                var current = pending.Dequeue(); visited++;
                try
                {
                    if ((File.GetAttributes(current.Item1) & FileAttributes.ReparsePoint) != 0) { result.Incomplete = true; continue; }
                    string summary = Path.Combine(current.Item1, "summary.json");
                    if (File.Exists(summary))
                    {
                        long size = new FileInfo(summary).Length;
                        // New summaries include bounded input/UI evidence. Keep
                        // the existing reader's 8 MB limit and the total budget.
                        if (size > 8 * 1024 * 1024 || size > 8 * 1024 * 1024 - examinedBytes) result.Incomplete = true;
                        else
                        {
                            examinedBytes += size;
                            try
                            {
                                var value = ReadOfflineSummary(summary, required);
                                string runId = (string)value["runId"];
                                if (!string.IsNullOrEmpty(runId) && runId.Length <= 100 && runId.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.'))
                                    result.Items.Add(Tuple.Create(Path.GetFullPath(summary), value));
                                else result.Incomplete = true;
                            }
                            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is Newtonsoft.Json.JsonException || ex is InvalidOperationException || ex is System.Security.SecurityException)
                            { result.Incomplete = true; }
                        }
                    }
                    if (current.Item2 >= 3) { result.Incomplete = true; continue; }
                    foreach (string child in Directory.EnumerateDirectories(current.Item1))
                    {
                        if (++inspected > 1024) { result.Incomplete = true; break; }
                        if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0) { result.Incomplete = true; continue; }
                        pending.Enqueue(Tuple.Create(child, current.Item2 + 1));
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is System.Security.SecurityException)
                { result.Incomplete = true; }
            }
            return result;
        }

        private void DrawSelectedReportButton(string label, string metadataPath, string filename, bool aggregate, bool batch = false)
        {
            string candidate = string.IsNullOrEmpty(metadataPath) ? null : Path.Combine(Path.GetDirectoryName(metadataPath), filename);
            bool exists = !string.IsNullOrEmpty(candidate) && File.Exists(candidate);
            using (new EditorGUI.DisabledScope(!exists))
                if (GUILayout.Button(label + (exists ? " 열기" : " · 파일 없음")))
                {
                    try
                    {
                        string workspace = RequireOfflineQaWorkspace();
                        string full = ValidateOfflineReportPath(metadataPath, workspace, filename, aggregate, batch);
                        Application.OpenURL(new Uri(full).AbsoluteUri);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is Newtonsoft.Json.JsonException || ex is InvalidOperationException)
                    { message = "보고서를 열지 못했습니다. 선택한 파일과 QA 작업공간 경로를 확인하세요."; }
                }
        }

        private static string ValidateOfflineReportPath(string metadataPath, string workspace, string filename, bool aggregate, bool batch = false)
        {
            bool allowed = batch ? filename == "batch-observation.html" || filename == "batch-observation.json" || filename == "batch-observation.csv" || filename == "overview.html" || filename == "overview.json" : aggregate ? filename == "index.html" :
                filename == "overview.html" || filename == "overview.json" || filename == "execution-summary.csv" ||
                filename == "collection-observed.html" || filename == "psychology.html" || filename == "issues.html" ||
                filename == "growth-economy.html" || filename == "minute-timeline.html" || filename == "persona-observed.html" || filename == "continuity.html" ||
                filename == "summary.json" || filename == "growth-economy.csv" || filename == "growth-economy.json" || filename == "minute-timeline.csv" ||
                filename == "minute-purchases.csv" || filename == "minute-timeline.json" || filename == "collection-observed.csv" || filename == "collection-observed.json" ||
                filename == "persona-observed.csv" || filename == "persona-observed.json" || filename == "persona-counterfactual.csv" || filename == "psychology.csv" || filename == "psychology.json" ||
                filename == "persona-evaluation.csv" || filename == "persona-evaluation.json" ||
                filename == "issues.csv" || filename == "replay-plan.json" || filename == "feature-coverage.json" || filename == "feature-coverage.csv" ||
                filename == "run-inputs.json" || filename == "run-inputs.csv" || filename == "ui-observations.json" || filename == "ui-observations.csv" ||
                filename == "psychology-config.json";
            if (!allowed) throw new ArgumentException("Unsupported report filename.");
            if (batch) ReadOfflineBatch(metadataPath, workspace); else if (aggregate) ReadOfflineAggregate(metadataPath, workspace); else ReadOfflineSummary(metadataPath, workspace);
            string root = Path.GetFullPath(workspace).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string full = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(metadataPath)), filename));
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Path.GetFileName(full), filename, StringComparison.Ordinal)) throw new ArgumentException("Unsupported report path.");
            for (string part = full; ; part = Path.GetDirectoryName(part))
            {
                if (string.IsNullOrEmpty(part) || (File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Unsupported report path.");
                if (string.Equals(part, root, StringComparison.OrdinalIgnoreCase)) break;
            }
            if (new FileInfo(full).Length > 8 * 1024 * 1024) throw new IOException("Report too large.");
            return full;
        }

        private static Tuple<string, int> ExportOfflineAnalysisFiles(string metadataPath, string workspace, bool batch = false)
        {
            // Validate every existing source before creating any output.
            if (batch) ReadOfflineBatch(metadataPath, workspace); else ReadOfflineSummary(metadataPath, workspace);
            string[] names = batch ? new[] { "batch-observation.json", "batch-observation.csv", "overview.json" } : new[] { "summary.json", "overview.json", "execution-summary.csv", "growth-economy.csv", "growth-economy.json", "minute-timeline.csv", "minute-purchases.csv",
                "minute-timeline.json", "collection-observed.csv", "collection-observed.json", "persona-observed.csv", "persona-observed.json", "persona-counterfactual.csv", "persona-evaluation.csv", "persona-evaluation.json",
                "psychology.csv", "psychology.json", "issues.csv", "replay-plan.json", "feature-coverage.json", "feature-coverage.csv", "run-inputs.json", "run-inputs.csv", "ui-observations.json", "ui-observations.csv" };
            var sources = new List<string>();
            foreach (string name in names)
            {
                string source = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(metadataPath)), name);
                if (File.Exists(source)) sources.Add(ValidateOfflineReportPath(metadataPath, workspace, name, false, batch));
            }
            if (sources.Count == 0 || !sources.Any(p => Path.GetFileName(p) == (batch ? "batch-observation.json" : "summary.json")))
                throw new IOException("Analysis summary unavailable.");
            if (batch && !sources.Any(p => Path.GetFileName(p) == "batch-observation.csv")) throw new IOException("묶음 CSV·JSON 두 파일이 모두 필요합니다.");
            string root = Path.GetFullPath(workspace).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) throw new IOException("Workspace reparse point rejected.");
            string exports = Path.Combine(root, "QAExports");
            if (Directory.Exists(exports) && (File.GetAttributes(exports) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Export path reparse point rejected.");
            Directory.CreateDirectory(exports);
            if ((File.GetAttributes(exports) & FileAttributes.ReparsePoint) != 0) throw new IOException("Export path reparse point rejected.");
            string destination = Path.Combine(exports, "analysis-" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(destination) || File.Exists(destination)) throw new IOException("Export destination already exists.");
            Directory.CreateDirectory(destination);
            if ((File.GetAttributes(destination) & FileAttributes.ReparsePoint) != 0) throw new IOException("Export destination reparse point rejected.");
            foreach (string source in sources)
            {
                // Revalidate immediately before copying. Existing destinations are never overwritten.
                string verified = ValidateOfflineReportPath(metadataPath, workspace, Path.GetFileName(source), false, batch);
                CopyOfflineVerifiedFile(verified, Path.Combine(destination, Path.GetFileName(verified)));
            }
            return Tuple.Create(destination, sources.Count);
        }

        // An explicit, bounded package of one selected analysis. CSV/JSON-only
        // exports above retain their existing contract and filenames.
        private static Tuple<string, int, int> ExportOfflineReportPackage(string metadataPath, string workspace)
        {
            var summary = ReadOfflineSummary(metadataPath, workspace);
            string run = (string)summary["runId"], folder = Path.GetDirectoryName(Path.GetFullPath(metadataPath));
            if (!System.Text.RegularExpressions.Regex.IsMatch(run ?? "", "\\A[a-f0-9]{32}\\z"))
                throw new IOException("보고서 실행 ID가 없습니다.");
            var overview = summary["executionOverview"] as JObject;
            if (overview?["runId"] != null && (string)overview["runId"] != run)
                throw new IOException("보고서 실행 ID가 일치하지 않습니다.");
            string summaryHash = HashOfflineVerifiedFile(metadataPath);
            string[] names = { "summary.json", "overview.json", "overview.html", "execution-summary.csv", "growth-economy.csv", "growth-economy.json", "growth-economy.html",
                "minute-timeline.csv", "minute-purchases.csv", "minute-timeline.json", "minute-timeline.html", "collection-observed.csv", "collection-observed.json", "collection-observed.html",
                "persona-observed.csv", "persona-observed.json", "persona-observed.html", "persona-counterfactual.csv", "persona-evaluation.csv", "persona-evaluation.json",
                "psychology.csv", "psychology.json", "psychology.html", "psychology-config.json", "issues.csv", "issues.html", "continuity.html", "replay-plan.json",
                "feature-coverage.json", "feature-coverage.csv", "run-inputs.json", "run-inputs.csv", "ui-observations.json", "ui-observations.csv" };
            var sources = new Dictionary<string, string>(StringComparer.Ordinal);
            var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
            var sizes = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (string name in names)
                if (File.Exists(Path.Combine(folder, name)))
                {
                    string full = ValidateOfflineReportPath(metadataPath, workspace, name, false);
                    sources.Add(name, full); hashes.Add(name, HashOfflineVerifiedFile(full)); sizes.Add(name, new FileInfo(full).Length);
                }
            if (!sources.ContainsKey("overview.html") || !sources.ContainsKey("summary.json") || hashes["summary.json"] != summaryHash)
                throw new IOException("선택한 전체 보고서 또는 요약을 확인할 수 없습니다.");
            if (sources.ContainsKey("overview.json"))
            {
                var savedOverview = ReadOfflineJson(sources["overview.json"], workspace, "overview.json");
                if ((string)savedOverview["runId"] != run) throw new IOException("다른 실행의 보고서 자료입니다.");
            }
            int imageCount = 0, recordsWithoutImage = 0;
            long imageBytes = 0;
            var ui = summary["uiObservation"] as JObject;
            var shots = ui?["screenshots"] as JArray;
            if (shots != null && shots.Count > 8) throw new IOException("보고서 사진 기록 상한을 넘었습니다.");
            if (shots != null)
                foreach (var token in shots)
                {
                    if (!(token is JObject shot)) throw new IOException("사진 기록 형식이 잘못됐습니다.");
                    string relative = (string)shot["reportPath"];
                    if (string.IsNullOrEmpty(relative)) { recordsWithoutImage++; continue; }
                    if ((string)ui["runId"] != run || (string)ui["binding"] != "SAME_RUN_ID" || (string)shot["status"] != "CAPTURED" ||
                        !System.Text.RegularExpressions.Regex.IsMatch(relative, "\\Aui-evidence/[A-Za-z0-9_-]{1,80}\\.png\\z") || sources.ContainsKey(relative))
                        throw new IOException("사진의 실행 또는 상대경로가 일치하지 않습니다.");
                    string expected = (string)shot["sha256"];
                    if (!System.Text.RegularExpressions.Regex.IsMatch(expected ?? "", "\\A[a-f0-9]{64}\\z"))
                        throw new IOException("사진 SHA가 기록되지 않았습니다.");
                    string full = ValidateOfflinePackageImage(folder, relative);
                    long size = new FileInfo(full).Length;
                    if (++imageCount > 8 || (imageBytes += size) > 24L * 1024 * 1024 || HashOfflineVerifiedFile(full) != expected)
                        throw new IOException("사진 크기 또는 기록된 SHA가 일치하지 않습니다.");
                    sources.Add(relative, full); hashes.Add(relative, expected); sizes.Add(relative, size);
                }
            // Every real local link in the packaged HTML must resolve to a
            // selected file. Missing-image text has no link and remains intact.
            foreach (var item in sources.Where(x => x.Key.EndsWith(".html", StringComparison.Ordinal)))
            {
                string html;
                using (var input = new FileStream(item.Value, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    CheckOfflineReadHandle(input, item.Value);
                    if (input.Length > 8 * 1024 * 1024) throw new IOException("보고서 크기 상한 초과");
                    using (var reader = new StreamReader(input, new UTF8Encoding(false, true))) html = reader.ReadToEnd();
                }
                foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(html,
                    @"\b(?:src|href)\s*=\s*(?:""(?<url>[^""]*)""|'(?<url>[^']*)')", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant))
                {
                    string link = System.Net.WebUtility.HtmlDecode(match.Groups["url"].Value).Trim();
                    if (link.Length == 0 || link.StartsWith("#", StringComparison.Ordinal)) continue;
                    link = Uri.UnescapeDataString(link.Split('#')[0]);
                    if (!sources.ContainsKey(link)) throw new IOException("보고서의 로컬 참조 파일이 없거나 지원하지 않는 경로입니다.");
                }
            }
            if (HashOfflineVerifiedFile(metadataPath) != summaryHash) throw new IOException("선택한 요약이 변경됐습니다.");
            string root = Path.GetFullPath(workspace).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string exports = Path.Combine(root, "QAExports");
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0 ||
                (Directory.Exists(exports) && (File.GetAttributes(exports) & FileAttributes.ReparsePoint) != 0))
                throw new IOException("내보내기 연결 경로 거부");
            Directory.CreateDirectory(exports);
            if ((File.GetAttributes(exports) & FileAttributes.ReparsePoint) != 0) throw new IOException("내보내기 연결 경로 거부");
            string destination = Path.Combine(exports, "report-" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(destination) || File.Exists(destination)) throw new IOException("보고서 출력이 이미 있습니다.");
            Directory.CreateDirectory(destination);
            if ((File.GetAttributes(destination) & FileAttributes.ReparsePoint) != 0) throw new IOException("내보내기 연결 경로 거부");
            var files = new JArray();
            foreach (var source in sources)
            {
                string relative = source.Key, verified = relative.StartsWith("ui-evidence/", StringComparison.Ordinal)
                    ? ValidateOfflinePackageImage(folder, relative) : ValidateOfflineReportPath(metadataPath, workspace, relative, false);
                if (HashOfflineVerifiedFile(verified) != hashes[relative] || new FileInfo(verified).Length != sizes[relative])
                    throw new IOException("내보내기 원본이 변경됐습니다.");
                string target = Path.Combine(destination, relative.Replace('/', Path.DirectorySeparatorChar));
                string parent = Path.GetDirectoryName(target);
                Directory.CreateDirectory(parent);
                for (string part = parent; ; part = Path.GetDirectoryName(part))
                {
                    if (string.IsNullOrEmpty(part) || (File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0) throw new IOException("출력 연결 경로 거부");
                    if (string.Equals(part, destination, StringComparison.OrdinalIgnoreCase)) break;
                }
                CopyOfflineVerifiedFile(verified, target);
                if (HashOfflineVerifiedFile(target) != hashes[relative] || new FileInfo(target).Length != sizes[relative])
                    throw new IOException("복사한 보고서 SHA 또는 크기가 일치하지 않습니다.");
                files.Add(new JObject { ["path"] = relative, ["size"] = sizes[relative], ["sha256"] = hashes[relative] });
            }
            var manifest = new JObject { ["schemaVersion"] = 1, ["kind"] = "QA_REPORT_WITH_RECORDED_IMAGES", ["runId"] = run,
                ["requestId"] = overview?["requestId"]?.DeepClone(), ["buildId"] = (overview?["buildId"] ?? summary["inputs"]?["gameBuildId"])?.DeepClone(),
                ["selectedSummarySha256"] = summaryHash, ["files"] = files, ["copiedImageCount"] = imageCount,
                ["captureRecordsWithoutReportPath"] = recordsWithoutImage,
                ["imageScope"] = "Same-run summary-declared image paths and hashes only. Missing capture states remain in the report; package completion does not confirm every UI suggestion has a capture.",
                ["createdUtc"] = DateTime.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            string manifestPath = Path.Combine(destination, "report-package.json");
            using (var output = new FileStream(manifestPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                CheckOfflineReadHandle(output, manifestPath);
                byte[] bytes = new UTF8Encoding(false).GetBytes(manifest.ToString(Newtonsoft.Json.Formatting.Indented));
                output.Write(bytes, 0, bytes.Length); output.Flush(true);
            }
            if (HashOfflineVerifiedFile(metadataPath) != summaryHash) throw new IOException("내보내기 중 선택 요약이 변경됐습니다.");
            return Tuple.Create(destination, sources.Count + 1, imageCount);
        }

        private static string ValidateOfflinePackageImage(string folder, string relative)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(relative ?? "", "\\Aui-evidence/[A-Za-z0-9_-]{1,80}\\.png\\z"))
                throw new IOException("지원하지 않는 보고서 사진 경로입니다.");
            string root = Path.GetFullPath(folder), full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("사진 경로 이탈");
            for (string part = full; ; part = Path.GetDirectoryName(part))
            {
                if (string.IsNullOrEmpty(part) || (File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0) throw new IOException("사진 연결 경로 거부");
                if (string.Equals(part, root, StringComparison.OrdinalIgnoreCase)) break;
            }
            using (var input = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                CheckOfflineReadHandle(input, full);
                if (input.Length < 8 || input.Length > 8 * 1024 * 1024) throw new IOException("사진 크기 상한 또는 PNG 형식 불일치");
                byte[] signature = new byte[8];
                if (input.Read(signature, 0, 8) != 8 || !signature.SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
                    throw new IOException("PNG 형식 불일치");
            }
            return full;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct OfflineFileInformation
        {
            internal uint Attributes, CreationLow, CreationHigh, AccessLow, AccessHigh, WriteLow, WriteHigh,
                Volume, SizeHigh, SizeLow, NumberOfLinks, IndexHigh, IndexLow;
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle handle, out OfflineFileInformation info);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetFileType(Microsoft.Win32.SafeHandles.SafeFileHandle handle);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle handle, StringBuilder path, uint length, uint flags);

        private static void CheckOfflineReadHandle(FileStream file, string expectedPath)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT || GetFileType(file.SafeFileHandle) != 1 || !GetFileInformationByHandle(file.SafeFileHandle, out var info) ||
                info.NumberOfLinks != 1 || (info.Attributes & ((uint)FileAttributes.ReparsePoint | (uint)FileAttributes.Directory)) != 0)
                throw new IOException("Analysis file handle or link count is unverified.");
            var final = new StringBuilder(32768);
            uint length = GetFinalPathNameByHandle(file.SafeFileHandle, final, (uint)final.Capacity, 0);
            if (length == 0 || length >= final.Capacity) throw new IOException("Analysis final path unavailable.");
            string resolved = final.ToString();
            if (resolved.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) resolved = @"\\" + resolved.Substring(8);
            else if (resolved.StartsWith(@"\\?\", StringComparison.Ordinal)) resolved = resolved.Substring(4);
            if (!string.Equals(Path.GetFullPath(resolved), Path.GetFullPath(expectedPath), StringComparison.OrdinalIgnoreCase))
                throw new IOException("Analysis file was redirected.");
        }

        private static void CopyOfflineVerifiedFile(string source, string destination)
        {
            using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                CheckOfflineReadHandle(input, source);
                long length = input.Length;
                if (length > 8 * 1024 * 1024) throw new IOException("Analysis file too large.");
                using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    CheckOfflineReadHandle(output, destination);
                    input.CopyTo(output);
                    if (input.Position != length || input.Length != length) throw new IOException("Analysis file changed while copying.");
                    output.Flush(true);
                }
            }
        }

        // Presentation only: comparison is produced by the existing offline analyser.
        private void DrawOfflineGrowthComparison()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("두 실행의 경제 기록 비교", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("분석기가 만든 비교 결과를 읽습니다. 서로 다른 빌드가 서로 다른 게임 버전이라는 의미는 아닙니다.", MessageType.Info);
            if (GUILayout.Button("경제 비교 파일 선택 (growth-comparison.json)"))
            {
                string workspace = RequireOfflineQaWorkspace();
                string path = EditorUtility.OpenFilePanel("경제 비교 결과 선택", workspace, "json");
                if (!string.IsNullOrEmpty(path))
                {
                    try { qaGrowthComparison = ReadOfflineComparison(path, workspace); qaGrowthComparisonPath = path; message = "경제 비교 결과를 읽었습니다."; }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is Newtonsoft.Json.JsonException || ex is InvalidOperationException)
                    {
                        qaGrowthComparison = null;
                        message = "비교 파일을 읽지 못했습니다. QA 작업공간의 분석 결과를 선택하세요. (" + ex.GetType().Name + ")";
                    }
                }
            }
            if (qaGrowthComparison == null) return;
            string status = (string)qaGrowthComparison["status"];
            EditorGUILayout.LabelField("비교 상태", status == "DESCRIPTIVE_ONLY_PARTIAL_CONDITIONS_MATCH" ? "일부 조건 일치 · 기록된 값만 비교" : status == "DESCRIPTIVE_DIFFERENT_OR_UNKNOWN_CONDITIONS" ? "조건 차이·미확인 있음 · 단순 수치 대조" : "조건 불일치 또는 정보 부족 · 차이 판정 불가", wrapLabel);
            EditorGUILayout.LabelField("첫 실행", OfflineValue(qaGrowthComparison["firstRunId"]), wrapLabel);
            EditorGUILayout.LabelField("두 번째 실행", OfflineValue(qaGrowthComparison["secondRunId"]), wrapLabel);
            foreach (JObject condition in ((JArray)qaGrowthComparison["conditions"]).OfType<JObject>().Take(24))
            {
                string label;
                switch ((string)condition["key"])
                {
                    case "policyId": label = "성향"; break;
                    case "policyVersion": label = "성향 설정 버전"; break;
                    case "seed": label = "시드"; break;
                    case "profile": label = "시작 계정"; break;
                    case "targetId": label = "목표 가구"; break;
                    case "requestedSeconds": label = "설정 시간"; break;
                    case "tutorialMode": label = "첫 튜토리얼"; break;
                    case "skipIntro": label = "인트로 생략"; break;
                    case "psychologyMode": label = "심리 모드"; break;
                    case "psychologyScenario": label = "심리 시나리오"; break;
                    case "psychologyRiskMode": label = "심리 위험 처리"; break;
                    case "psychologyConfigSha256": label = "심리 설정 식별"; break;
                    case "catalogSha256": label = "당시 가격·상품 입력"; break;
                    case "startStateAtCapture": label = "캡처 시점 계정 핵심값"; break;
                    case "terminationConditions": label = "종료 조건"; break;
                    case "executionPurpose": label = "실행 목적"; break;
                    case "observedGrowthGameSeconds": label = "관측 성장 게임 시간"; break;
                    case "observedGrowthRealtimeSeconds": label = "같은 성장 구간 실제 시간"; break;
                    default: continue;
                }
                string conditionStatus = (string)condition["status"];
                EditorGUILayout.LabelField(label, OfflineComparisonValue(condition["first"]) + " → " + OfflineComparisonValue(condition["second"]) + " · " + (conditionStatus == "MATCH" ? "일치" : conditionStatus == "DIFFERENT" ? "다름" : "미확인"), wrapLabel);
            }
            foreach (JObject field in ((JArray)qaGrowthComparison["fields"]).OfType<JObject>().Take(8))
            {
                string label;
                switch ((string)field["key"])
                {
                    case "tutorialReward": label = "튜토리얼 보상"; break;
                    case "coinCollection": label = "코인 수거"; break;
                    case "furnitureSpend": label = "가구 구매"; break;
                    case "recipeSpend": label = "레시피 구매"; break;
                    case "staffSpend": label = "직원 성장"; break;
                    case "unclassified": label = "출처 미분류"; break;
                    case "closing": label = "마감 잔액"; break;
                    default: continue;
                }
                string difference = status == "DESCRIPTIVE_ONLY_PARTIAL_CONDITIONS_MATCH" || status == "DESCRIPTIVE_DIFFERENT_OR_UNKNOWN_CONDITIONS" ? OfflineValue(field["difference"]) : "비교 불가";
                EditorGUILayout.LabelField(label, OfflineValue(field["first"]) + " → " + OfflineValue(field["second"]) + " · 차이 " + difference, wrapLabel);
            }
            EditorGUILayout.HelpBox("초기 보유 콘텐츠와 실제 관측 시간이 같다고 확인된 것은 아닙니다. 일부 기록의 차이이며 게임 버전의 영향이나 오류 재현을 입증하지 않습니다.", MessageType.Warning);
            if (!string.IsNullOrEmpty(qaGrowthComparisonPath))
            {
                EditorGUILayout.LabelField("비교 출력 폴더", Path.GetDirectoryName(qaGrowthComparisonPath), wrapLabel);
                if (GUILayout.Button("경제·입력 비교 HTML 열기"))
                {
                    string html = Path.Combine(Path.GetDirectoryName(qaGrowthComparisonPath), "growth-comparison.html");
                    if (File.Exists(html))
                    {
                        string selectedComparison = qaGrowthComparisonPath;
                        EditorApplication.delayCall += () =>
                        {
                            if (this == null) return;
                            try
                            {
                                ReadOfflineComparison(selectedComparison, RequireOfflineQaWorkspace());
                                if ((File.GetAttributes(html) & FileAttributes.ReparsePoint) != 0 || new FileInfo(html).Length > 8 * 1024 * 1024)
                                    throw new IOException("비교 HTML 파일 형식 확인 실패");
                                Application.OpenURL(new Uri(html).AbsoluteUri);
                            }
                            catch (Exception ex) { message = "비교 보고서를 열지 못했습니다. (" + ex.GetType().Name + ")"; Repaint(); }
                        };
                    }
                }
            }
            if (GUILayout.Button("경제 비교 닫기")) qaGrowthComparison = null;
        }

        // Reads an explicitly selected offline analysis; it never starts a run or changes the source record.
        private void DrawRuntimePsychologyAndRules(JObject summary)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("실행 중 심리 모델 · 관측과 적용 구분", EditorStyles.boldLabel);
            var model = summary?["runtimePsychology"] as JObject;
            if (model == null)
                EditorGUILayout.LabelField("이전 분석에는 실행 중 모델 관측이 없습니다. 사후 가설 계산과 구분합니다.", wrapLabel);
            else
            {
                string modelMode = (string)model["mode"] == "on" ? "ON" : (string)model["mode"] == "off" ? "OFF" : "미확정";
                string modelScenario = (string)model["scenario"] == "base" ? "기본 가정" : (string)model["scenario"] == "conservative" ? "보수적 가정" :
                    (string)model["scenario"] == "positive" ? "긍정적 가정" : "가정 미확인";
                EditorGUILayout.LabelField("모드 / 가정", modelMode + " / " + modelScenario, wrapLabel);
                EditorGUILayout.LabelField("의사결정 반영", model["behaviorApplied"]?.Type == JTokenType.Boolean
                    ? ((bool)model["behaviorApplied"] ? "기록된 선택 계산에서 사용됨" : "실제 선택에 사용한 기록 없음") : "자료 부족 · 미확정", wrapLabel);
                EditorGUILayout.LabelField("사건 / 적용 / 선택 변경", OfflineValue(model["inputCount"]) + " / " +
                    OfflineValue(model["appliedDecisionCount"]) + " / " + OfflineValue(model["changedSelectionCount"]), wrapLabel);
                EditorGUILayout.LabelField("실제 접수 연결", OfflineValue(model["acceptedDispatchCount"]) + "건 · 접수가 거래 완료를 뜻하지는 않습니다.", wrapLabel);
                EditorGUILayout.LabelField("시간 · 계획 / 관측", OfflineSeconds(summary?["inputs"]?["requestedSeconds"]) + " / " +
                    OfflineSeconds(model["observedPlaySeconds"]) + "초", wrapLabel);
                string modelEnd = (bool?)model["endApplied"] == false && (bool?)model["endRequested"] == false
                    ? "이번 회차에서 요청·적용 없음" : OfflineValue(model["hypotheticalEndReason"] ?? model["endReason"]);
                EditorGUILayout.LabelField("가정상 종료", modelEnd, wrapLabel);
                EditorGUILayout.LabelField("ON 선택만으로 적용 성공은 아닙니다. 입력 사건·상태·보정·선택·접수의 연결은 내보낸 원기록과 함께 확인하세요.", wrapLabel);
            }
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("오류 검사 지원·기회·평가 결과", EditorStyles.boldLabel);
            var checks = summary?["ruleChecks"] as JArray;
            if ((string)summary?["ruleChecksSchema"] != "QA_SIX_RULE_CHECKS_V1" || checks == null)
            { EditorGUILayout.LabelField("지원표가 없는 이전 분석입니다. 후보 0건을 미지원 검사의 통과로 보지 않습니다.", wrapLabel); return; }
            foreach (JObject row in checks.OfType<JObject>().Take(6))
            {
                EditorGUILayout.LabelField(OfflineValue(row["code"]) + " · " + OfflineValue(row["name"]), EditorStyles.boldLabel);
                string state;
                switch ((string)row["status"])
                {
                    case "NOT_REACHED": state = "상황 미도달"; break;
                    case "DATA_MISSING": state = "자료·관찰 시간 부족"; break;
                    case "UNSUPPORTED_CASE": case "UNSUPPORTED": state = "해당 상황 미지원"; break;
                    case "EXCLUDED": state = "정상 대기·정책 등으로 검사 제외"; break;
                    case "CHECKED_NO_FINDING": state = "평가한 범위에서 징후 미관측"; break;
                    case "FINDING": state = "의심 징후 또는 명시적 실패 기록"; break;
                    default: state = "미확정"; break;
                }
                string support = (string)row["support"] == "SUPPORTED_LIMITED" ? "정해진 범위 지원" : OfflineValue(row["support"]);
                EditorGUILayout.LabelField(support + " · " + state + " · 기회 " + OfflineValue(row["opportunities"]) + " / 평가 " + OfflineValue(row["evaluations"]) +
                    " / 사건 " + OfflineValue(row["incidents"]) + " / 영향 회차 " + OfflineValue(row["affectedRuns"]), wrapLabel);
                string detail = (string)row["scope"];
                if ((string)row["status"] == "DATA_MISSING" && (string)row["code"] == "E101")
                    detail = "진행·수입 관측과 정체 판정은 별개입니다. 일시정지 등 필요한 관찰값이 부족한 구간은 정체로 판정하지 않습니다.";
                else if ((string)row["status"] == "DATA_MISSING" && (string)row["code"] == "E601")
                    detail = "자격·정책 의도·일시정지·지속 관찰 중 필요한 근거가 부족합니다. 저축이나 의도 대기를 게임 오류로 세지 않습니다.";
                if (!string.IsNullOrWhiteSpace(detail)) EditorGUILayout.LabelField(detail, wrapLabel);
            }
            EditorGUILayout.HelpBox("대표 범위의 제한 검사입니다. 미도달·미지원·자료 부족은 통과가 아니며, 정체 의심은 게임 결함 확정이 아닙니다. 기회 단위와 제외 조건은 JSON·CSV에 기록합니다.", MessageType.Info);
        }

        private static string OfflineSeconds(JToken token)
        {
            if (token == null || (token.Type != JTokenType.Integer && token.Type != JTokenType.Float)) return "미수집";
            double value = (double)token;
            return double.IsNaN(value) || double.IsInfinity(value) ? "미확정" : value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }

        private void DrawOfflineAutoPlaySummary()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("저장된 자동 플레이 결과", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("독립 QA 작업공간에서 생성한 분석 요약을 선택해 확인합니다. 과거 실행 결과이며 현재 실행 상태가 아닙니다.", MessageType.Info);
            if (GUILayout.Button("분석 요약 파일 선택 (summary.json)"))
            {
                string workspace = RequireOfflineQaWorkspace();
                string path = EditorUtility.OpenFilePanel("자동 플레이 분석 요약 선택", workspace, "json");
                if (!string.IsNullOrEmpty(path))
                {
                    try
                    {
                        qaOfflineSummary = ReadOfflineSummary(path, workspace);
                        qaReportSummary = qaOfflineSummary; qaReportSummaryPath = Path.GetFullPath(path);
                        message = "분석 요약과 보고서 경로를 함께 선택했습니다.";
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is Newtonsoft.Json.JsonException || ex is InvalidOperationException)
                    {
                        qaOfflineSummary = null;
                        message = "요약을 읽지 못했습니다. QA 작업공간의 지원되는 summary.json을 선택하세요. (" + ex.GetType().Name + ")";
                    }
                }
            }
            if (qaOfflineSummary == null) return;
            JObject input = qaOfflineSummary["inputs"] as JObject;
            JObject execution = qaOfflineSummary["execution"] as JObject;
            JObject economy = qaOfflineSummary["economy"] as JObject;
            EditorGUILayout.LabelField("실행 번호", OfflineValue(qaOfflineSummary["runId"]), wrapLabel);
            EditorGUILayout.LabelField("게임 빌드 ID", OfflineValue(input?["gameBuildId"]), wrapLabel);
            EditorGUILayout.LabelField("성향 / 시드", OfflinePolicy(input?["policyId"]) + " / " + OfflineValue(input?["seed"]), wrapLabel);
            EditorGUILayout.LabelField("목표 가구", OfflineTarget(input?["targetId"], qaOfflineSummary), wrapLabel);
            EditorGUILayout.LabelField("실행기 결과 / 원본 판정", OfflineStatus(execution?["runnerStatus"]) + " / " + OfflineStatus(execution?["sourceVerdict"]), wrapLabel);
            DrawVerdictExplanation(qaOfflineSummary["verdictExplanation"] as JObject);
            DrawRuntimePsychologyAndRules(qaOfflineSummary);
            EditorGUILayout.LabelField("기록된 시작 / 종료 코인", OfflineValue(economy?["opening"]) + " / " + OfflineValue(economy?["closing"]), wrapLabel);
            EditorGUILayout.LabelField("원장 판정 / 기록된 순변화", OfflineStatus(economy?["ledgerVerdict"]) + " / " + OfflineValue(economy?["observedNet"]), wrapLabel);
            DrawObservedEconomy(qaOfflineSummary["growthEconomy"] as JObject);
            var purchases = economy?["purchases"] as JArray;
            EditorGUILayout.LabelField("기록된 구매", purchases == null ? "미수집" : purchases.Count + "건", EditorStyles.boldLabel);
            if (purchases != null)
                foreach (JObject purchase in purchases.OfType<JObject>().Take(12))
                    EditorGUILayout.LabelField(OfflineTarget(purchase["targetId"], qaOfflineSummary) + " · 게임 시간 " + OfflineValue(purchase["playSeconds"]) + "초 · 재화 변화 " + OfflineValue(purchase["observed"]), wrapLabel);
            var issues = qaOfflineSummary["issues"] as JArray;
            EditorGUILayout.LabelField("기록된 이상 후보", issues == null ? "미수집" : issues.Count + "건", EditorStyles.boldLabel);
            if (issues != null)
                foreach (JObject issue in issues.OfType<JObject>().Take(12))
                    EditorGUILayout.LabelField(OfflineIssue(issue), wrapLabel);
            EditorGUILayout.HelpBox("분석 파일은 기록된 범위만 보여 주며 진위가 검증된 문서는 아닙니다. 전체 수입·지출의 완전성과 게임 결함 확정을 뜻하지 않습니다.", MessageType.Warning);
            if (GUILayout.Button("선택한 결과 닫기")) qaOfflineSummary = null;
        }

        private void DrawVerdictExplanation(JObject verdict)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("판정 방식과 확인 범위", EditorStyles.boldLabel);
            if (verdict == null)
            {
                EditorGUILayout.HelpBox("이 분석 파일에는 판정 설명이 없습니다. 현재 분석기로 다시 분석하면 기록된 확인 범위를 볼 수 있습니다.", MessageType.Info);
                return;
            }
            bool fixedObservation = verdict["basis"]?.Type == JTokenType.String && verdict["basis"].Value<string>() == "OBSERVATION_ONLY_FIXED";
            EditorGUILayout.LabelField("판정 방식", fixedObservation ? "관측 전용 · 전체 판정 보류로 고정" : "기록에 없음 · 판정 방식을 추정하지 않음", wrapLabel);
            EditorGUILayout.LabelField("시작 시 빌드와 목록", OfflineRecordedBool(verdict["startupBuildMatch"], "일치 기록", "일치 확인 안 됨"), wrapLabel);
            EditorGUILayout.LabelField("빌드 진위·이후 변경", OfflineRecordedBool(verdict["buildAuthenticityVerified"], "확인 기록", "미검증"), wrapLabel);
            EditorGUILayout.LabelField("소유 세션 정리", OfflineRecordedBool(verdict["ownedSessionCleanupConfirmed"], "정리 확인 기록", "정리 확인 안 됨"), wrapLabel);
            EditorGUILayout.LabelField("코인 원장 / 출처", OfflineStatus(verdict["ledgerStatus"]) + " / " + OfflineValue(verdict["ledgerProvenance"]), wrapLabel);
            EditorGUILayout.LabelField("보고서 행동 기록 상한", OfflineRecordedBool(verdict["eventLimitReached"], "상한 도달", "상한 미도달 기록"), wrapLabel);
            EditorGUILayout.HelpBox("시작 시 일치는 진위 보증이 아닙니다. 정리는 소유 세션 범위이며 모든 게임 자원까지 확인한 결과가 아닙니다. 원장은 관측된 거래에 한정됩니다.", MessageType.Info);
        }

        private static string OfflineRecordedBool(JToken value, string whenTrue, string whenFalse)
        {
            return value == null || value.Type != JTokenType.Boolean ? "미수집" : (value.Value<bool>() ? whenTrue : whenFalse);
        }

        private void DrawObservedEconomy(JObject growth)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("기록에서 확인한 코인 흐름", EditorStyles.boldLabel);
            JObject categories = growth?["observedCategories"] as JObject;
            if (categories == null)
            {
                EditorGUILayout.HelpBox("이 분석 파일에는 수입·지출의 종류별 내역이 없습니다. 경제 상세 분석을 생성한 결과를 선택하세요.", MessageType.Info);
                return;
            }
            string[] keys = { "tutorialReward", "coinCollection", "furnitureSpend", "recipeSpend", "unclassified" };
            string[] labels = { "튜토리얼 보상", "코인 수거", "가구 구매", "레시피 구매", "출처 미분류" };
            double max = 0;
            foreach (string key in keys)
                if (TryOfflineNumber(categories[key], out double number)) max = Math.Max(max, Math.Abs(number));
            for (int i = 0; i < keys.Length; i++)
            {
                JToken token = categories[keys[i]];
                EditorGUILayout.LabelField(labels[i], OfflineValue(token) + (token == null || token.Type == JTokenType.Null ? "" : " Gold"), wrapLabel);
                if (TryOfflineNumber(token, out double value) && max > 0)
                {
                    Rect rect = GUILayoutUtility.GetRect(1, 8, GUILayout.ExpandWidth(true));
                    EditorGUI.DrawRect(rect, new Color(0.22f, 0.22f, 0.22f, 1));
                    rect.width = (float)(rect.width * Math.Min(1d, Math.Abs(value) / max));
                    EditorGUI.DrawRect(rect, value < 0 ? new Color(0.87f, 0.40f, 0.35f, 1) : new Color(0.32f, 0.69f, 0.56f, 1));
                }
            }
            JObject windows = growth["incomeWindows"] as JObject;
            JObject before = windows?["beforeFirstPurchase"] as JObject;
            JObject after = windows?["afterLastPurchase"] as JObject;
            if (before != null || after != null)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("구매 전후에 기록된 코인 수거", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("첫 구매 전", OfflineWindow(before), wrapLabel);
                EditorGUILayout.LabelField("마지막 구매 후", OfflineWindow(after), wrapLabel);
                EditorGUILayout.HelpBox("서로 다른 구간을 관찰한 값입니다. 구매가 수입 변화를 일으켰다는 뜻이나 전체 플레이의 평균은 아닙니다.", MessageType.Info);
            }
            EditorGUILayout.HelpBox("이 막대는 원장에 기록된 항목만 표시합니다. 기록 누락 여부가 확인되지 않았다면 전체 수입·지출로 해석할 수 없습니다.", MessageType.Warning);
        }

        private static string OfflineWindow(JObject window)
        {
            if (window == null) return "미수집";
            return OfflineRounded(window["startSeconds"]) + "~" + OfflineRounded(window["endSeconds"]) +
                "초 구간 · 수거 " + OfflineValue(window["observedCoinCollection"]) + " Gold · 분당 " + OfflineValue(window["coinsPerMinute"]) + " Gold";
        }

        private static bool TryOfflineNumber(JToken token, out double value)
        {
            value = 0;
            return token != null && (token.Type == JTokenType.Integer || token.Type == JTokenType.Float) &&
                double.TryParse(token.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value) &&
                !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static JObject ReadOfflineSummary(string path, string workspace)
        {
            JObject result = ReadOfflineJson(path, workspace, "summary.json");
            if ((int?)result["schemaVersion"] != 1 || (string)result["tool"] != "qa-offline-analysis-v1" ||
                (string)result["source"] != "EXISTING_QA_RECORDS" || !(result["execution"] is JObject) || !(result["economy"] is JObject))
                throw new InvalidOperationException("Unsupported analysis summary.");
            return result;
        }

        private static JObject ReadOfflineComparison(string path, string workspace)
        {
            JObject result = ReadOfflineJson(path, workspace, "growth-comparison.json");
            string status = (string)result["status"];
            if ((int?)result["schemaVersion"] != 1 ||
                (status != "DESCRIPTIVE_ONLY_PARTIAL_CONDITIONS_MATCH" && status != "DESCRIPTIVE_DIFFERENT_OR_UNKNOWN_CONDITIONS" && status != "INCOMPARABLE_OR_INCOMPLETE") ||
                !(result["conditions"] is JArray) || !(result["fields"] is JArray))
                throw new InvalidOperationException("Unsupported growth comparison.");
            return result;
        }

        private static JObject ReadOfflineJson(string path, string workspace, string expectedName)
        {
            string required = RequireOfflineQaWorkspace();
            if (!AP01QaProjectPath.Matches(workspace, required)) throw new InvalidOperationException("QA 작업공간 경로 불일치.");
            string root = Path.GetFullPath(workspace).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string full = Path.GetFullPath(path);
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Path.GetFileName(full), expectedName, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Outside QA workspace or unsupported filename.");
            for (string part = full; ; part = Path.GetDirectoryName(part))
            {
                if (string.IsNullOrEmpty(part) || (File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Unsupported path.");
                if (string.Equals(part, root, StringComparison.OrdinalIgnoreCase)) break;
            }
            using (var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                CheckOfflineReadHandle(stream, full);
                if (stream.Length > 8 * 1024 * 1024) throw new IOException("Summary too large.");
                using (var reader = new StreamReader(stream, new UTF8Encoding(false, true)))
                using (var json = new Newtonsoft.Json.JsonTextReader(reader) { MaxDepth = 32 })
                {
                    var result = JObject.Load(json, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                    if (json.Read()) throw new InvalidOperationException("Trailing JSON content.");
                    return result;
                }
            }
        }

        private static string OfflineValue(JToken value)
        {
            if (value == null || (value.Type != JTokenType.String && value.Type != JTokenType.Integer && value.Type != JTokenType.Float && value.Type != JTokenType.Boolean)) return "미수집";
            string text = value.ToString();
            return text.Length <= 160 ? text : text.Substring(0, 160) + "…";
        }

        private static string OfflineComparisonValue(JToken value)
        {
            if (value == null || value.Type == JTokenType.Null) return "미수집";
            if (value.Type != JTokenType.Array && value.Type != JTokenType.Object) return OfflineValue(value);
            string text = value.ToString(Newtonsoft.Json.Formatting.None); return text.Length <= 160 ? text : text.Substring(0, 160) + "…";
        }

        private static string OfflineTarget(JToken value, JObject summary = null)
        {
            string id = OfflineValue(value);
            string recordedName = (string)summary?["inputEvidence"]?["names"]?[id];
            return string.IsNullOrEmpty(recordedName) ? "이름 미확인 / " + id : recordedName + " / " + id;
        }

        private static string OfflineStatus(JToken value)
        {
            string status = OfflineValue(value);
            switch (status)
            {
                case "COMPLETE": return "실행 완료 (COMPLETE)";
                case "TIMED_OUT": return "제한 시간 초과 (TIMED_OUT)";
                case "INCONCLUSIVE": return "판정 보류 (INCONCLUSIVE)";
                case "PASS": return "통과 (PASS)";
                case "FAIL": return "실패 (FAIL)";
                case "OBSERVED_BALANCED": return "기록된 항목의 계산 일치";
                default: return status;
            }
        }

        private static string OfflinePolicy(JToken value)
        {
            string id = OfflineValue(value);
            int index = Array.IndexOf(QaPlayerPolicyIds, id);
            return index >= 0 ? QaPlayerPolicyLabels[index] + " (" + id + ")" : id;
        }

        private static string OfflineIssue(JObject issue)
        {
            string code = OfflineValue(issue["code"]);
            string category = OfflineValue(issue["category"]);
            string title;
            switch (code)
            {
                case "E001": title = "종료 기록이 누락됐을 가능성"; break;
                case "E002": title = "제한 시간 초과"; break;
                case "E003": title = "기록된 게임 시간과 실제 시간의 차이 (실제 " + OfflineRounded(issue["wallSeconds"]) + "초 / 게임 " + OfflineRounded(issue["gameSeconds"]) + "초)"; break;
                case "E004": title = "예외 형태의 로그 발견"; break;
                case "E005": title = "프로세스의 비정상 종료 기록"; break;
                case "E006": title = "긴 프레임 간격 관측 (최대 " + OfflineValue(issue["maxFrameMilliseconds"]) + "ms)"; break;
                case "E201": title = "기록된 거래 금액의 불일치 가능성"; break;
                case "E202": title = "가구 차감 이후 두 차례 미보유 관측 · 대상 " + OfflineTarget(issue["targetId"]) + " · 구매 완료 여부 별도 확인"; break;
                case "E205": title = "기록된 음수 잔액"; break;
                default: title = "분석 파일의 상세 내용 확인 필요"; break;
            }
            return code + " · " + title + " · " + (category == "UNKNOWN" ? "원인 미확정" : category == "GAME_SUSPECT" ? "게임 관련 가능성 · 추가 확인 필요" : category == "PERFORMANCE_WARNING" ? "성능 관찰 경고 · 원인 미확정" : category == "SIMULATOR_ERROR" ? "시뮬레이터 오류" : category);
        }

        private static string OfflineRounded(JToken token)
        {
            return TryOfflineNumber(token, out double value) ? value.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture) : "미수집";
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
