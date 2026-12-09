#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine
{
    // One explicit, non-Play owned UI lifecycle. The existing session handles all
    // transitions; this adapter owns scheduling, Workspace witnesses and reporting.
    public enum QAUiCenterScenario { TokenExchange, BasicShop, BasicShopButtonCorrection }

    public static class QAUiCenterController
    {
        sealed class Clock : IQAUiClock { public double Now => EditorApplication.timeSinceStartup; }
        static QAUiExecutionSession session;
        static QAUiTokenExchangeBoundary boundary;
        static QAUiShopBoundary shopBoundary;
        static QAUiCenterScenario activeScenario;
        static bool IsShop => activeScenario != QAUiCenterScenario.TokenExchange;
        static bool IsCorrection => activeScenario == QAUiCenterScenario.BasicShopButtonCorrection;
        static string[] SelectedCases => IsCorrection ? new[] { "fault-button" } : IsShop ? new[] { "normal", "fault-gold", "fault-button" } : new string[0];
        static string ScenarioId => IsShop ? "UI.BASIC_SHOP.GOLD_TABLE01_01" : "UI.TOKEN_EXCHANGE.OWNED.OPEN_CLOSE_REENTER";
        static string ScenarioName => manualStopReview ? "기본 상점 QA 수동 중단 검수" : IsCorrection ? "기본 상점 구매 버튼 오류 보완" : IsShop ? "기본 상점 Gold·TABLE01_01 정상·오류 검출" : "토큰 교환소 열기·닫기·재진입";
        static int UiDeadline => IsShop ? 120 : 60;
        static string InputMethod => IsCorrection ? "Authored shop open; owned required-button visibility injection only; no purchase/checkpoint" : IsShop ? "Authored shop open; production buy Button event; explicit owned memory checkpoint; no physical pointer" : "Open SetVisible API / close production Button.onClick handler; no physical touch";
        static string Purpose => manualStopReview ? "QA 수동 검수 지점에서의 실제 중단: 실제 구매·저장 확정 후 다음 사례 전; 자연 진행 중단 전체의 검증이 아닙니다." : IsCorrection ? "구매 버튼 오류 보완 1사례만 관찰; 정상·Gold 오류는 최초 보고서 증거 재사용, 이번 횟수·판정에 병합하지 않음; 구매·저장 0" : IsShop ? "기본 상점 Gold 표시·필수 구매 버튼 검사; 정상 1 + 의도한 표시 오류 2; 주입 화면 FAIL과 검사기 검증을 분리" : "Owned production UI structure/state/transition/reentry";
        static JObject BoundaryEvidence() => IsShop ? shopBoundary?.Snapshot() ?? new JObject() : boundary == null ? new JObject() : JObject.FromObject(boundary.Snapshot());
        static JToken Count(JObject evidence,string key) => evidence["Counts"]?[key]?.DeepClone() ?? evidence[key]?.DeepClone() ?? JValue.CreateNull();
        static QAIterationContext iteration;
        static QASourceIdentity sourceIdentity;
        static QAWorkspaceSnapshot before, after;
        static string runId, output, startedUtc, requestSource, firstError, pendingStop;
        static double admittedAt, endingAt;
        static bool running, ticking, finishing, endStarted;
        static List<object> workspaceTimeline;
        static QAUndoInputEvidence undoInput;
        static QAUndoObservation lastWaitingUndo;
        static bool uiEntryRecorded, manualStopReview, manualCheckpointRecorded, pendingContinue;
        public static event Action Changed;
        public static bool IsRunning => running;
        public static string RunningRunId => running ? runId : null;
        public static string Phase => !running ? "IDLE" : endStarted ? "CLEANUP" : session?.Stage.ToString() ?? "PREPARING";
        public static string LastReportDirectory { get; private set; }
        public static JObject LastExecution { get; private set; }
        public static string LastError => firstError;
        public static int ExplicitRequests { get; private set; }
        public static RenderTexture PreviewTexture => IsShop ? shopBoundary?.PreviewTexture : boundary?.PreviewTexture;
        public static bool IsManualStopReview => running && manualStopReview;
        public static bool IsManualStopCheckpointWaiting => running && !endStarted && shopBoundary?.IsManualStopCheckpointWaiting == true;
        public static QAUiSessionSnapshot CurrentSnapshot => session?.Snapshot();
        static string ProjectRoot => Path.GetFullPath(Path.GetDirectoryName(Application.dataPath));

        public static string CanStart(QAUiCenterScenario selected = QAUiCenterScenario.TokenExchange)
        {
            if (running) return "화면 관찰 또는 소유 정리가 진행 중입니다.";
            if (Application.isBatchMode) return "일반 Editor의 명시적 요청만 지원합니다.";
            if (QAMachineController.IsRunning || QAEconomyModelController.IsRunning || QAEconomyCenterController.IsRunning)
                return "다른 QA 실행이 진행 중입니다. 해당 실행의 정리가 끝난 뒤 시작하세요.";
            if (!QAExecutionSafety.CanRun(false, out string reason)) return reason;
            if (selected != QAUiCenterScenario.TokenExchange && selected != QAUiCenterScenario.BasicShop && selected != QAUiCenterScenario.BasicShopButtonCorrection) return "지원하지 않는 화면 선택입니다.";
            if (selected != QAUiCenterScenario.TokenExchange)
            {
                var shop = new QAUiShopBoundary(new QAIterationContext(), null, selected == QAUiCenterScenario.BasicShopButtonCorrection);
                return shop.ValidatePreparedReadiness(out reason) ? null : reason;
            }
            var candidate = new QAUiTokenExchangeBoundary(new QAIterationContext());
            return candidate.ValidatePreparedReadiness(out reason) ? null : reason;
        }

        public static void Start(string source = "DevelopmentInvocation", QAUiCenterScenario selected = QAUiCenterScenario.TokenExchange, bool useManualStopCheckpoint = false)
        {
            if (source != "UserButton" && source != "DevelopmentInvocation") throw new ArgumentException("Explicit request source required.");
            if (useManualStopCheckpoint && selected != QAUiCenterScenario.BasicShop)
                throw new ArgumentException("수동 중단 검수 지점은 기본 상점의 명시 검수에서만 사용할 수 있습니다.");
            string blocked = CanStart(selected);
            if (blocked != null) throw new InvalidOperationException(blocked);
            activeScenario = selected;
            string id = DateTime.UtcNow.AddHours(9).ToString("yyyyMMdd-HHmmss") + (IsShop ? "-06D-shop-ui-" : "-06A-ui-") + Guid.NewGuid().ToString("N").Substring(0, 8);
            string directory = QAReportWriter.CreateDirectory(id);
            runId = id; output = directory; startedUtc = DateTime.UtcNow.ToString("o"); requestSource = source;
            firstError = pendingStop = null; sourceIdentity = null; session = null; boundary = null; shopBoundary = null; before = after = null;
            running = true; ticking = finishing = endStarted = false; admittedAt = EditorApplication.timeSinceStartup;
            workspaceTimeline = new List<object>(); uiEntryRecorded = false;
            undoInput = new QAUndoInputEvidence { RunId = runId }; lastWaitingUndo = null;
            manualStopReview = useManualStopCheckpoint; manualCheckpointRecorded = pendingContinue = false;
            LastExecution = null; LastReportDirectory = null; ExplicitRequests++;
            iteration = new QAIterationContext { Iteration = 1, Mode = QAMode.Normal };
            Subscribe();
            try
            {
                Write("explicit-request.json", new { runId, requestSource, startedUtc, project = ProjectRoot,
                    scenario = ScenarioId, version = "1", normalEditor = true,
                    loadedEditorMvid = typeof(QAUiCenterController).Assembly.ManifestModule.ModuleVersionId.ToString(),
                    workspaceContract = manualStopReview ? "shop-manual-stop-observed-v1" : "original-strict-v1",
                    uiSeconds = UiDeadline, cleanupSeconds = 30, profileMaximum = IsCorrection ? 1 : IsShop ? 3 : 1, playSessions = 0,
                    plannedNormalPurchases = IsCorrection ? 0 : IsShop ? 1 : 0, plannedFaultInjections = IsCorrection ? 1 : IsShop ? 2 : 0, selectedCases = SelectedCases,
                    manualStopCheckpoint = manualStopReview,
                    manualStopCheckpointScope = manualStopReview ? "QA 수동 검수 지점: 실제 구매·저장 확정 후 다음 사례 전입니다. 자연 진행 중단 전체의 검증이 아닙니다. 기존 120초 제한을 유지합니다." : null,
                    inputMethod = InputMethod, purpose = Purpose });
                sourceIdentity = CaptureSourceIdentity();
                Write("source-identity.json", sourceIdentity);
                before = QAExecutionSafety.CaptureWorkspace(true);
                WorkspaceMarker("before-source-scan", "Start");
            }
            catch (Exception error) { Fail(error); pendingStop = firstError; }
            Notify();
        }

        public static void Stop(string reason = "User requested Stop", string inputSource = "Unspecified")
        {
            if (!running) return;
            if (pendingStop == null)
            {
                if (manualStopReview) undoInput.Handler = ReadUndoObservation("Handler", inputSource, false);
                WorkspaceMarker("stop-request-before-cleanup", inputSource);
                pendingStop = reason;
            }
            // Never dispose from a production callback. The update's finally block
            // consumes cancellation only after the current boundary call returns.
            if (!ticking) Tick();
        }

        public static void ContinueManualStopReview()
        {
            if (!IsManualStopCheckpointWaiting || pendingStop != null || pendingContinue) return;
            WorkspaceMarker("manual-checkpoint-continue-request", "ContinueButton");
            pendingContinue = true;
        }

        static void Tick()
        {
            if (!running || ticking || finishing) return;
            ticking = true;
            try
            {
                if (endStarted) { CompleteIfReady(false); return; }
                if (pendingStop != null)
                {
                    session?.Cancel(pendingStop);
                    // Cancel returns only after the foundation's synchronous owned cleanup.
                    if (manualStopReview) undoInput.AfterCancel = ReadUndoObservation("AfterCancel",
                        session == null ? "CancelNotCalledNoSession" : "CancelReturnedWithCleanup", false);
                    BeginEnd(); return;
                }
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                    throw new InvalidOperationException("Editor state changed during the owned UI request.");
                if (session == null)
                {
                    if (EditorApplication.timeSinceStartup - admittedAt >= 180) throw new TimeoutException("Workspace preparation exceeded 180 seconds.");
                    if (before == null || !before.IsComplete) return;
                    if (!string.IsNullOrEmpty(before.Error)) throw new InvalidOperationException("Workspace baseline: " + before.Error);
                    if (!QAExecutionSafety.CanRun(false, out string gate) || QAMachineController.IsRunning || QAEconomyModelController.IsRunning || QAEconomyCenterController.IsRunning)
                        throw new InvalidOperationException("UI admission changed: " + gate);
                    Write("workspace-before.json", Workspace(before));
                    if (IsShop)
                    {
                        shopBoundary = new QAUiShopBoundary(iteration, output, IsCorrection, manualStopReview);
                        session = QAUiExecutionFoundation.CreateVerifiedShopSession(shopBoundary, new Clock(), iteration);
                    }
                    else
                    {
                        boundary = new QAUiTokenExchangeBoundary(iteration);
                        session = QAUiExecutionFoundation.CreateVerifiedTokenExchangeSession(boundary, new Clock(), iteration);
                    }
                }
                if (pendingContinue)
                {
                    pendingContinue = false;
                    shopBoundary?.ReleaseManualStopCheckpoint();
                }
                session.Tick();
                if (!uiEntryRecorded && session.Stage == QAUiStage.ObserveEntrance)
                {
                    uiEntryRecorded = true;
                    WorkspaceMarker("owned-ui-entered", "EditorUpdate");
                }
                if (!manualCheckpointRecorded && shopBoundary?.IsManualStopCheckpointWaiting == true)
                {
                    manualCheckpointRecorded = true;
                    WorkspaceMarker("manual-checkpoint-after-purchase-before-next-case", "EditorUpdate");
                }
                SampleWaitingUndo();
                Write("ui-progress.json", Evidence());
                if (session.IsEnded) BeginEnd();
            }
            catch (Exception error)
            {
                Fail(error); pendingStop = firstError;
                if (!endStarted) { session?.Cancel(firstError); BeginEnd(); }
                else EmergencyFinish();
            }
            finally
            {
                ticking = false;
                if (running && pendingStop != null && !endStarted)
                { session?.Cancel(pendingStop); BeginEnd(); }
                Notify();
            }
        }

        static void BeginEnd()
        {
            if (endStarted) return;
            endStarted = true; endingAt = EditorApplication.timeSinceStartup;
            if (session != null && !session.IsEnded) session.Cancel(pendingStop ?? firstError ?? "Owned controller ending");
            try
            {
                after = QAExecutionSafety.CaptureWorkspace(true);
                WorkspaceMarker(session == null ? "ending-without-session" : "after-owned-cleanup", "BeginEnd");
                if (manualStopReview) undoInput.AfterCleanup = ReadUndoObservation("AfterCleanup",
                    session == null ? "CleanupNotRequiredNoSession" : "BeginEnd", false);
            }
            catch (Exception error) { Fail(error); }
            // Preserve committed purchase/save and cleanup evidence even if the Workspace capture fails.
            try { Write("ui-final.json", Evidence()); }
            catch (Exception error) { Fail(error); }
        }

        static void CompleteIfReady(bool reload)
        {
            if (!running || finishing) return;
            if (!reload && after != null && !after.IsComplete && EditorApplication.timeSinceStartup - endingAt < 30) return;
            finishing = true;
            try
            {
                // A Stop during source hashing can precede the normal pre-session write.
                // Preserve captured evidence without recapturing or replacing an existing baseline.
                WriteWorkspaceEvidence("workspace-before.json", before, true);
                WriteWorkspaceEvidence("workspace-after.json", after, false);
                bool rawWorkspace = QAExecutionSafety.CompareWorkspace(before, after, out string rawWorkspaceReason);
                var snapshot = session?.Snapshot();
                var evidence = BoundaryEvidence();
                bool started = snapshot?.Started == true;
                bool cleanup = snapshot?.CleanupAttempted == true && !snapshot.CleanupFailed && snapshot.Ownership.All(x => x.Released)
                    && (bool?)evidence["CleanupConfirmed"] == true;
                QAWorkspaceProtectionResult protection = null;
                if (activeScenario == QAUiCenterScenario.BasicShop && manualStopReview)
                {
                    bool beforeComplete = before?.IsComplete == true && string.IsNullOrEmpty(before.Error)
                        && before.IncludesSceneObjects && before.SceneWitness != null;
                    bool afterComplete = after?.IsComplete == true && string.IsNullOrEmpty(after.Error)
                        && after.IncludesSceneObjects && after.SceneWitness != null;
                    var gate = evidence["ManualStopCheckpoint"];
                    protection = QAWorkspaceProtection.Evaluate(new QAWorkspaceProtectionInput {
                        RunId = runId, Before = before?.SceneWitness?.CapturedProtectionFields(),
                        After = after?.SceneWitness?.CapturedProtectionFields(),
                        BeforeComplete = beforeComplete, AfterComplete = afterComplete,
                        BeforeUndoHistoryAvailable = before?.SceneWitness?.HasUndoHistoryEvidence == true,
                        AfterUndoHistoryAvailable = after?.SceneWitness?.HasUndoHistoryEvidence == true,
                        FilesObserved = beforeComplete && afterComplete,
                        FilesEqual = beforeComplete && afterComplete && before.Fingerprint == after.Fingerprint,
                        EditorConfigurationEqual = beforeComplete && afterComplete && before.EditorConfiguration != null
                            && before.EditorConfiguration == after.EditorConfiguration,
                        CleanupConfirmed = cleanup && firstError == null,
                        IsolatedStopConfirmed = cleanup && snapshot?.Cancelled == true && snapshot.ProductionAuthorized
                            && !snapshot.TimedOut && !snapshot.ExecutionException && firstError == null
                            && (bool?)gate?["Reached"] == true && (bool?)gate?["CleanupWhileWaiting"] == true
                            && (bool?)gate?["NextFaultCaseStarted"] == false
                            && (int?)Count(evidence, "FaultInjections") == 0,
                        // Narrow 06H review of this source-identified shop path: getters only.
                        // This is not a claim that every project/native callback was audited.
                        UndoCallPathReviewed = sourceIdentity != null && firstError == null,
                        Input = undoInput
                    });
                }
                bool workspace = protection == null ? rawWorkspace : protection.ProtectedStatus == "PASS";
                string workspaceReason = protection == null ? rawWorkspaceReason : protection.Reason + " " + protection.ObservedScope;
                try { Write("workspace-difference.json", new {
                    schema = "workspace-components-v1", runId,
                    comparison = before?.SceneWitness?.CompareCaptured(after?.SceneWitness),
                    beforeEditorConfigurationHash = before == null ? null : HashText(before.EditorConfiguration),
                    afterEditorConfigurationHash = after == null ? null : HashText(after.EditorConfiguration),
                    timeline = workspaceTimeline, originalWorkspacePass = rawWorkspace, originalWorkspaceReason = rawWorkspaceReason,
                    protection, undoInput,
                    contract = protection == null ? "original-strict-v1" : "shop-manual-stop-observed-v1",
                    limit = "원시 전체 비교는 유지합니다. 상점 수동 검수의 보호 판정만 별도이며 Undo 이력 관찰은 이름 목록·커서까지입니다. 입력 전 값은 직전 EditorUpdate 관찰이며 Unity 내부 증가 직전 시점이 아닙니다."
                }); }
                catch (Exception error) { Fail(error); }
                bool statePass = snapshot?.LifecycleCompleted == true && snapshot.AcceptedSignals == (IsShop ? 2 : 4);
                string execution = statePass ? "PASS" : started ? "INCONCLUSIVE" : "BLOCKED";
                string checks = iteration?.Status == QAStatus.FAIL ? "FAIL" : IsShop ?
                    ((string)evidence["Checks"] == "PASS" || (string)evidence["Checks"] == "FAIL" ? (string)evidence["Checks"] : started ? "INCONCLUSIVE" : "NOT_RUN") : statePass ? "PASS" : started ? "INCONCLUSIVE" : "NOT_RUN";
                var stages = new JArray();
                if (snapshot != null) foreach (string stage in snapshot.Stages) stages.Add(new JObject { ["Stage"] = stage,
                    ["Status"] = "RECORDED", ["Reason"] = "Session transition; explicit signals are in SessionSnapshot.Actions", ["Evidence"] = "ui-final.json" });
                LastExecution = new JObject {
                    ["Domain"] = "PRODUCTION_UI", ["RunId"] = runId, ["RequestSource"] = requestSource, ["ScenarioId"] = ScenarioId,
                    ["ScenarioVersion"] = "1", ["Purpose"] = Purpose, ["SelectedCases"] = new JArray(SelectedCases),
                    ["InputReference"] = "explicit-request.json; ui-final.json BoundaryEvidence",
                    ["InputFingerprint"] = HashText(JsonConvert.SerializeObject(IsShop ? QAUiShopBoundary.CreatePlan() : QAUiTokenExchangeBoundary.CreatePlan()) + "|" + string.Join(",", SelectedCases) + "|" + (string)evidence["FixedInputFingerprint"] + "|" + (string)evidence["MemoryBeforeDisplayHash"] + "|" + sourceIdentity?.Value + "|manualStopReview=" + manualStopReview + "|workspaceContract=" + (manualStopReview ? "shop-manual-stop-observed-v1" : "original-strict-v1")),
                    ["InitialState"] = IsShop ? (string)evidence["InitialState"] ?? "명시 준비 상태; 전체 Skip 재실행 없음" : "One UI-only owned QA memory profile; not a completed new-player session",
                    ["TimeUnit"] = "Editor monotonic seconds; actual production animation completion signals",
                    ["InputMethod"] = IsShop ? (string)evidence["InputMethod"] ?? InputMethod : InputMethod,
                    ["Readiness"] = started ? "READY_AT_ENTRY" : "BLOCKED", ["Phase"] = "ENDED", ["Execution"] = execution,
                    ["Checks"] = checks, ["SaveContent"] = IsShop ? (string)evidence["SaveContent"] ?? "NOT_VERIFIED" : "NOT_APPLICABLE", ["Cleanup"] = cleanup ? "PASS" : started ? "INCONCLUSIVE" : "NOT_REQUIRED",
                    ["Workspace"] = workspace ? "PASS" : "INCONCLUSIVE", ["WorkspaceReason"] = workspaceReason,
                    ["RawWorkspace"] = rawWorkspace ? "PASS" : "INCONCLUSIVE", ["RawWorkspaceReason"] = rawWorkspaceReason,
                    ["WorkspaceContract"] = protection == null ? "original-strict-v1" : "shop-manual-stop-observed-v1",
                    ["WorkspaceProtection"] = protection == null ? JValue.CreateNull() : JObject.FromObject(protection),
                    ["UndoGroupDiagnostic"] = protection?.UndoDiagnostic ?? "STRICT_CONTRACT",
                    ["WorkspaceObservedScope"] = protection?.ObservedScope ?? "기존 엄격 Workspace 비교",
                    ["UndoInputEvidence"] = undoInput == null ? JValue.CreateNull() : JObject.FromObject(undoInput),
                    ["ScreenVerification"] = IsShop ? (string)evidence["ScreenVerification"] ?? "NOT_VERIFIED" : "NOT_VERIFIED", ["EconomicAssessment"] = "NOT_EVALUATED",
                    ["Stages"] = stages, ["Cases"] = evidence["Cases"]?.DeepClone() ?? new JArray(), ["BoundaryEvidence"] = evidence, ["SessionSnapshot"] = snapshot == null ? JValue.CreateNull() : JObject.FromObject(snapshot),
                    ["Counts"] = new JObject { ["ProfileAttempts"] = IsShop ? Count(evidence,"ProfilesCreated") : evidence["ProfileAttempts"]?.DeepClone() ?? new JValue(0),
                        ["ProfilesCreated"] = Count(evidence,"ProfilesCreated"), ["ProfilesDisposed"] = Count(evidence,"ProfilesDisposed"),
                        ["PurchaseRequests"] = Count(evidence,"PurchaseRequests"), ["Acquisitions"] = Count(evidence,"Acquisitions"),
                        ["SaveRequests"] = Count(evidence,"SaveRequests"), ["ConfirmedWrites"] = Count(evidence,"ConfirmedWrites"), ["FaultInjections"] = Count(evidence,"FaultInjections"), ["RenderCaptures"] = Count(evidence,"RenderCaptures"),
                        ["OpenCalls"] = snapshot?.OpenCalls ?? 0, ["CloseCalls"] = snapshot?.CloseCalls ?? 0, ["PlaySessions"] = 0,
                        ["OwnedObjectsRemaining"] = Count(evidence,"OwnedObjectsRemaining"), ["SubscriptionsRemaining"] = Count(evidence,"SubscriptionsRemaining"),
                        ["CallbacksRemaining"] = Count(evidence,"CallbacksRemaining"), ["LeasesRemaining"] = Count(evidence,"LeasesRemaining") },
                    ["ToolError"] = firstError ?? (snapshot?.ExecutionException == true ? snapshot.Reason : null),
                    ["FailureClassification"] = firstError != null || snapshot?.ExecutionException == true || snapshot?.CleanupFailed == true ? "QA_TOOL_OR_BOUNDARY_ERROR" : checks == "FAIL" ? "OBSERVED_INVARIANT_FAILURE" : "NONE", ["StopRequest"] = pendingStop,
                    ["ManualStopReview"] = manualStopReview,
                    ["Reason"] = firstError ?? pendingStop ?? snapshot?.Reason ?? "Blocked before preparation"
                };
                var settings = new QARunSettings { Environment = QAEnvironment.Isolated, Mode = QAMode.Normal, MaxSeconds = UiDeadline,
                    Selections = new List<QASelection> { new QASelection { ScenarioId = ScenarioId, Iterations = 1 } } };
                bool pass = statePass && checks == "PASS" && cleanup && workspace && firstError == null;
                var report = new QARunReport { FormatVersion = QARunPresentation.CurrentFormatVersion, Phase = "ENDED", TimeZoneId = "Asia/Seoul",
                    RequestSource = requestSource, SourceIdentity = sourceIdentity, RunId = runId, State = pass ? "COMPLETED" : checks == "FAIL" ? "COMPLETED_WITH_FAILURES" : started ? "INCONCLUSIVE" : "BLOCKED",
                    StartedUtc = startedUtc, FinishedUtc = DateTime.UtcNow.ToString("o"), ReportDirectory = output,
                    UnityVersion = Application.unityVersion, OperatingSystem = SystemInfo.operatingSystem, Settings = settings, FixedPlan = settings,
                    StopReason = firstError ?? pendingStop, UiExecution = LastExecution,
                    WorkspaceResult = (workspace ? "PASS: " : "INCONCLUSIVE: ") + workspaceReason,
                    StartState = new QAStartStateMetadata { CollectionStatus = started ? "COLLECTED" : "NOT_COLLECTED", Source = "ui-final.json",
                        Reason = "Explicit UI-only memory initial state; authored assets read-only" },
                    CoverageLimit = manualStopReview ? "QA 수동 검수 지점에서의 중단 관찰입니다. 실제 구매·저장 확정 뒤 다음 사례 진행을 보류하며, 실제 접수/시간 초과/미실행 사례는 원시 결과로 구분합니다. 자연 진행 중단 전체·실계정·전체 UI 검증이 아닙니다." : IsCorrection ? "Required TABLE01_01 button visibility fault only; no normal purchase or Gold-fault replay. Previous normal/Gold observations remain in their original report and are not counted or merged into this run. No pointer/pixel occlusion/full shop/economy suitability validation." : IsShop ? "Selected authored shop Gold/required TABLE01_01 buy button only. One memory purchase and two owned display faults. Non-Play UI event delivery is not physical hit-testing, full pixel occlusion, user account/server or economy suitability validation." : "One token exchange view: structure, state, transition and reentry. Visual quality, clipping, touch, purchases, rewards, server and Play are not assessed." };
                report.Results.Add(new QAScenarioResult { ScenarioId = ScenarioId, Name = ScenarioName, GroupName = "소유 화면 관찰",
                    Environment = "Normal Editor / owned preview scene", Unit = manualStopReview ? "QA 수동 검수 지점 1회 / 실제 구매·저장·중단·미실행 사례는 개별 기록" : IsCorrection ? "one owned state / purchase0 + required-button fault1" : IsShop ? "three independent owned states / normal purchase1 + injected screen faults2" : "single owned UI profile", Support = IsCorrection ? "Production UI view; owned visibility injection only" : IsShop ? "Production UI button event; owned memory" : "Production UI direct calls",
                    Detail = "Explicit production completion observations. State results and visual verification remain separate.",
                    PurchaseRequests = IsShop ? (int?)Count(evidence, "PurchaseRequests") ?? 0 : 0, AcquisitionCount = IsShop ? (int?)Count(evidence, "Acquisitions") ?? 0 : 0,
                    Requested = 1, Started = started ? 1 : 0, Completed = (IsShop ? statePass : started) ? 1 : 0, BlockedBeforeStart = started ? 0 : 1,
                    Interrupted = started && !statePass ? 1 : 0, Pass = pass ? 1 : 0, Fail = checks == "FAIL" ? 1 : 0,
                    Inconclusive = started && !pass && checks != "FAIL" ? 1 : 0, Blocked = started ? 0 : 1 });
                report.Notes.Add(IsShop ? "주입 사례의 ScreenStatus FAIL은 의도한 UI 오류입니다. ToolVerification은 이를 정상 검사기가 검출했는지 별도 판단합니다. 실제 게임 결함·기능 카탈로그 연결 수에 합산하지 않습니다. 실서버/광고/결제/Skip/사용자singleton교체/사용자Scene조작 없음." : "No transaction, ad, payment, server save, Skip, user singleton replacement or user Scene action.");
                QAReportWriter.Write(report); LastReportDirectory = output;
            }
            catch (Exception error) { Fail(error); try { Write("report-error.json", new { firstError, runId }); } catch { } }
            finally { running = false; Unsubscribe(); before?.Cancel(); after?.Cancel(); Notify(); }
        }

        static object Evidence() => new { SessionSnapshot = session?.Snapshot(), BoundaryEvidence = BoundaryEvidence(), requestSource, firstError, pendingStop, manualStopReview, WorkspaceTimeline = workspaceTimeline, UndoInputEvidence = undoInput };
        static void EmergencyFinish() { try { CompleteIfReady(true); } catch { running = false; Unsubscribe(); } }
        static void WriteWorkspaceEvidence(string name, QAWorkspaceSnapshot value, bool preserveExisting)
        {
            try
            {
                if (preserveExisting && File.Exists(Path.Combine(output, name))) return;
                Write(name, value == null ? (object)new { IsComplete = false, Error = "Workspace capture unavailable" } : Workspace(value));
            }
            catch (Exception error) { Fail(error); }
        }
        static object Workspace(QAWorkspaceSnapshot value)
        {
            bool complete = value.IsComplete;
            return new { IsComplete = complete, Error = complete ? value.Error : "Source hash scan incomplete; file map unavailable",
                value.FileCount, Fingerprint = complete ? value.Fingerprint : null,
                // Never enumerate the background worker's dictionary before completion.
                Files = complete ? value.Files : null,
                sceneFingerprint = value.SceneWitness?.Fingerprint, value.IncludesSceneObjects,
                sceneComponents = value.SceneWitness?.CapturedDiagnostics(),
                editorConfigurationHash = HashText(value.EditorConfiguration) };
        }
        static void WorkspaceMarker(string phase, string source)
        {
            try
            {
                workspaceTimeline?.Add(new { phase, source, utc = DateTime.UtcNow.ToString("o"),
                    editorSeconds = EditorApplication.timeSinceStartup, sessionStage = session?.Stage.ToString(),
                    uiEvent = Event.current?.rawType.ToString(),
                    interaction = GachaCollectionPreviewSceneWitness.ReadInteractionDiagnostics() });
            }
            catch (Exception error)
            {
                // Diagnostic getters must never prevent an admitted Stop or owned cleanup.
                workspaceTimeline?.Add(new { phase, source, diagnosticError = error.GetType().Name });
            }
        }
        static QAUndoObservation ReadUndoObservation(string phase, string eventType, bool inside)
        {
            try { return new QAUndoObservation { RunId = runId, Phase = phase, EventType = eventType,
                Utc = DateTime.UtcNow.ToString("o"), Seconds = EditorApplication.timeSinceStartup,
                Group = Undo.GetCurrentGroup(), InsideStopButton = inside }; }
            catch (Exception error)
            {
                if (undoInput != null) undoInput.Error = error.GetType().Name;
                return null; // Never prevent Stop/cleanup because a diagnostic getter failed.
            }
        }

        static void SampleWaitingUndo()
        {
            if (!IsManualStopCheckpointWaiting || undoInput == null || undoInput.MouseDown != null) return;
            var observed = ReadUndoObservation("Previous", "EditorUpdate", false);
            if (lastWaitingUndo != null && observed != null && lastWaitingUndo.Group != observed.Group)
                undoInput.ConflictingInput = true; // Change preceding a related input remains unexplained.
            lastWaitingUndo = observed;
        }

        // Called only from this QA window, before evaluating its actual Stop button.
        // Unity may increment the group before OnGUI. Previous is a real prior update,
        // not a fabricated observation immediately before the native increment.
        public static void ObserveStopButtonInput(Event input, Rect buttonRect)
        {
            if (!IsManualStopCheckpointWaiting || undoInput == null || input == null) return;
            bool inside = buttonRect.Contains(input.mousePosition);
            if (input.rawType == EventType.MouseDown)
            {
                if (input.button != 0 || !inside || undoInput.MouseDown != null)
                { undoInput.ConflictingInput = true; return; }
                undoInput.Previous = lastWaitingUndo;
                undoInput.MouseDown = ReadUndoObservation("MouseDown", "MouseDown", inside);
            }
            else if (input.rawType == EventType.MouseUp)
            {
                if (input.button != 0 || !inside || undoInput.MouseDown == null || undoInput.MouseUp != null)
                    undoInput.ConflictingInput = true;
                undoInput.MouseUp = ReadUndoObservation("MouseUp", "MouseUp", inside);
            }
            else if (input.rawType == EventType.KeyDown || input.rawType == EventType.ScrollWheel
                || (input.rawType == EventType.MouseDrag && !inside))
                undoInput.ConflictingInput = true;
        }

        static void Write(string name, object value) => File.WriteAllText(Path.Combine(output, name), JsonConvert.SerializeObject(value, Formatting.Indented));
        static QASourceIdentity CaptureSourceIdentity()
        {
            var identity = new QASourceIdentity { Scope = IsShop ? "06D selected shop owned UI source files and current assembly images" : "06A owned UI source files and current assembly images", Algorithm = "SHA256",
                Limit = "Disk source and assembly fingerprints only; matching loaded PDB/source identity is recorded by the separate final load verification." };
            foreach (string relative in IsShop ? new[] {
                "Assets/Editor/PandaRestaurant/QAMachine/QAUiExecutionFoundation.cs", "Assets/Editor/PandaRestaurant/QAMachine/QAUiCenterController.cs",
                "Assets/Editor/PandaRestaurant/QAMachine/QAUiCenterPanel.cs", "Assets/Editor/PandaRestaurant/QAMachine/QAUiShopBoundary.cs",
                "Assets/Editor/PandaRestaurant/StaffDataValidation/GachaCollectionPreviewSafetyTests.cs",
                "Assets/Editor/PandaRestaurant/QAMachine/QAExecutionSafety.cs",
                "Assets/Editor/PandaRestaurant/QAMachine/QAWorkspaceProtection.cs",
                "Assets/Scripts/UI/FurnitureUI/UIFurniture.cs", "Assets/Scripts/UI/FurnitureUI/UIFurniturePreview.cs",
                "Assets/Scripts/UI/MainUI/UIMoney.cs", "Assets/Scripts/UserData/UserInfo.cs",
                "Assets/Editor/PandaRestaurant/QAMachine/QACore06PurchaseFixture.cs",
                "Assets/Scripts/UI/UIButtonAndText.cs", "Assets/Scripts/Muks/DataBind/ButtonGetter.cs",
                "Assets/Editor/PandaRestaurant/QAMachine/QAReportWriter.cs" } : new[] {
                "Assets/Editor/PandaRestaurant/QAMachine/QAUiExecutionFoundation.cs",
                "Assets/Editor/PandaRestaurant/QAMachine/QAUiTokenExchangeBoundary.cs",
                "Assets/Editor/PandaRestaurant/QAMachine/QAUiCenterController.cs",
                "Assets/Scripts/UI/GachaUI/TokenExchangeView.cs", "Assets/Scripts/UI/GachaUI/UIGacha.cs",
                "Assets/Scripts/UI/GachaUI/UIGachaCollection.cs",
                "Assets/Scripts/UI/GachaUI/GachaButtonInputSound.cs" })
            {
                string path = Path.Combine(ProjectRoot, relative);
                using (var sha = System.Security.Cryptography.SHA256.Create())
                using (var stream = File.OpenRead(path)) identity.Files.Add(relative + " | " + BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", ""));
            }
            foreach (string path in new[] { typeof(QAUiCenterController).Assembly.Location, (IsShop ? typeof(UIFurniture) : typeof(TokenExchangeView)).Assembly.Location })
                using (var sha = System.Security.Cryptography.SHA256.Create())
                using (var stream = File.OpenRead(path)) identity.Files.Add(path + " | " + BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", ""));
            identity.Value = HashText(string.Join("\n", identity.Files));
            return identity;
        }
        static string HashText(string value)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(value))).Replace("-", "");
        }
        static void Fail(Exception error) { if (firstError == null) firstError = QAReportWriter.Sanitize(error.GetType().Name + ": " + error.Message); }
        static void Notify() { Changed?.Invoke(); }
        static void BeforeReload()
        {
            if (!running) return;
            pendingStop = "Assembly reload requested";
            if (ticking) return;
            session?.Cancel(pendingStop); BeginEnd(); CompleteIfReady(true);
        }
        static void Subscribe() { EditorApplication.update -= Tick; EditorApplication.update += Tick; AssemblyReloadEvents.beforeAssemblyReload -= BeforeReload; AssemblyReloadEvents.beforeAssemblyReload += BeforeReload; }
        static void Unsubscribe() { EditorApplication.update -= Tick; AssemblyReloadEvents.beforeAssemblyReload -= BeforeReload; }
        public static void OpenLastReport()
        {
            if (string.IsNullOrEmpty(LastReportDirectory)) return;
            string path = Path.Combine(LastReportDirectory, "report.html");
            if (!File.Exists(path)) return;
            Application.OpenURL(new Uri(Path.GetFullPath(path)).AbsoluteUri);
            Write("report-open-request.json", new { runId, utc = DateTime.UtcNow.ToString("o"), source = "UserButton", meaning = "OpenURL requested; browser rendering not asserted" });
        }
    }
}
#endif
