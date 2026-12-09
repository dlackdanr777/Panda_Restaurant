#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine
{
    // Explicit normal-Editor path. Owns only the resources created for one run, never the Editor process.
    public static class QAEconomyCenterController
    {
        sealed class Clock : IQAUiClock { public double Now => EditorApplication.timeSinceStartup; }
        public sealed class Readiness
        {
            public bool Ready;
            public string Reason, Path;
            public readonly Dictionary<string, string> Inputs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
        const string DevelopmentRoot = "Logs/QAMachineDevelopment/Expansion/05_Economy/05H_SaveContentAndCenterRun";
        static readonly string[] RequiredInputs = {
            "Assets/Editor/PandaRestaurant/QAMachine/QAEconomyCenterController.cs",
            "Assets/Editor/PandaRestaurant/QAMachine/QAEconomyCenterRunContext.cs",
            "Assets/Editor/PandaRestaurant/QAMachine/QAEconomyObservationPanel.cs",
            "Assets/Editor/PandaRestaurant/QAMachine/QAEconomyPanel.cs",
            "Assets/Editor/PandaRestaurant/QAMachine/QAMachineWindow.cs",
            "Assets/Editor/PandaRestaurant/QAMachine/QAEconomySkipProductionBridge.cs",
            "Assets/Editor/PandaRestaurant/QAMachine/QAEconomyProductionMemoryKernel.cs",
            "Assets/Editor/PandaRestaurant/QAMachine/QAEconomyProductionMemoryAdapters.cs",
            "Assets/Editor/PandaRestaurant/QAMachine/QAEconomySdkValues.cs",
            "Assets/Editor/PandaRestaurant/QAMachine/QAEconomySaveContent.cs",
            "Assets/Editor/PandaRestaurant/QAMachine/QAReportWriter.cs",
            "Assets/Editor/PandaRestaurant/QAMachine/QAModels.cs",
            "Assets/Editor/PandaRestaurant/QAMachine/QARunPresentation.cs",
            "Assets/Editor/PandaRestaurant/QAMachine/QAEconomyObservationMemory.cs",
            "Assets/Editor/PandaRestaurant/QAMachine/QAMachineController.cs",
            "Assets/Editor/PandaRestaurant/QAMachine/QAEconomyModelController.cs",
            "Assets/TheBackend/Plugins/Backend.dll", "Assets/TheBackend/Plugins/LitJSON.dll",
            "Library/PackageCache/com.unity.nuget.newtonsoft-json/Runtime/Newtonsoft.Json.dll"
        };
        static QAEconomyCenterRunContext context;
        static QAEconomyObservationPanel owner;
        static QAEconomySkipProductionBridge bridge;
        static QAWorkspaceSnapshot before, after;
        static QAEconomyObservationMemoryContract contract;
        static QAEconomySkipExpectation expectation;
        static Readiness readiness;
        static string output, startedUtc, firstError;
        static double beganAt, observationAt, cleanupAt;
        static bool finishing;
        static QAEconomySkipProductionRecord latest;
        public static event Action Changed;
        public static bool IsRunning => context != null && !context.Ended;
        public static string Phase => context?.Phase ?? "IDLE";
        public static string LastReportDirectory { get; private set; }
        public static JObject LastExecution { get; private set; }
        public static string LastError => firstError;
        public static QAEconomySkipProductionRecord CurrentRecord => latest;
        public static int ProfileAttempts => context?.ProfileAttempts ?? 0;
        public static int ReportOpenRequests { get; private set; }

        public static Readiness GetReadiness(string projectRoot, string requestedPath = null)
        {
            var result = new Readiness();
            try
            {
                string root = Path.GetFullPath(projectRoot);
                string allowed = Path.GetFullPath(Path.Combine(root, DevelopmentRoot)) + Path.DirectorySeparatorChar;
                result.Path = requestedPath;
                if (string.IsNullOrEmpty(result.Path) && Directory.Exists(allowed))
                    result.Path = Directory.EnumerateDirectories(allowed).OrderByDescending(x => x, StringComparer.Ordinal)
                        .Select(x => Path.Combine(x, "center-readiness.json")).FirstOrDefault(File.Exists);
                if (string.IsNullOrEmpty(result.Path)) throw new InvalidOperationException("실제 SDK·저장 내용 검사 준비 증거가 없습니다.");
                result.Path = Path.GetFullPath(result.Path);
                if (!result.Path.StartsWith(allowed, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("준비 증거 경로가 05H 개발 폴더 밖입니다.");
                var document = JObject.Parse(File.ReadAllText(result.Path));
                if ((string)document["schema"] != "QA05H-CENTER-READINESS-1") throw new InvalidOperationException("준비 증거 형식이 다릅니다.");
                foreach (var entry in document["inputs"] as JArray ?? new JArray())
                {
                    string relative = (string)entry["path"], expected = (string)entry["sha256"];
                    string path = ProjectFile(root, relative);
                    if (result.Inputs.ContainsKey(relative)) throw new InvalidOperationException("중복 준비 입력: " + relative);
                    if (!string.Equals(Hash(path), expected, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("현재 소스/SDK 지문이 검사 당시와 다릅니다: " + relative);
                    result.Inputs.Add(relative, expected);
                }
                foreach (string required in RequiredInputs)
                    if (!result.Inputs.ContainsKey(required)) throw new InvalidOperationException("필수 준비 입력 누락: " + required);
                var kinds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var check in document["checks"] as JArray ?? new JArray())
                {
                    string kind = (string)check["kind"], path = ProjectFile(root, (string)check["path"]);
                    if (!string.Equals(Hash(path), (string)check["sha256"], StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("외부 검사 결과 파일 지문이 다릅니다.");
                    var value = JObject.Parse(File.ReadAllText(path)).SelectToken((string)check["passPointer"]);
                    if (value == null || value.Type != JTokenType.Boolean || !(bool)value) throw new InvalidOperationException("외부 검사 통과 근거 미확인: " + kind);
                    kinds.Add(kind);
                }
                if (!kinds.Contains("sdkBoundary") || !kinds.Contains("contentValidator")) throw new InvalidOperationException("실제 SDK/내용 불일치 검출 검사가 모두 필요합니다.");
                result.Ready = true; result.Reason = "현재 소스·SDK와 외부 변환/내용 검사 근거 일치. 실행 중 저장 내용은 별도 판정합니다.";
            }
            catch (Exception error) { result.Reason = QAReportWriter.Sanitize(error.Message); }
            return result;
        }
        public static string CanStart(string root, Readiness proof)
        {
            if (IsRunning) return "이 센터의 관찰/정리가 진행 중입니다.";
            if (QAUiCenterController.IsRunning) return "UI 관찰/정리가 진행 중입니다.";
            if (Application.isBatchMode) return "일반 Editor 전용입니다. batch 소유 진입점과 분리됩니다.";
            if (!string.Equals(Path.GetFullPath(root), ProjectRoot, StringComparison.OrdinalIgnoreCase)) return "현재 프로젝트와 요청 프로젝트가 다릅니다.";
            if (QAMachineController.IsRunning || QAEconomyModelController.IsRunning) return "다른 QA 실행이 진행 중입니다.";
            if (!QAExecutionSafety.CanRun(false, out string reason)) return reason;
            return proof?.Ready == true ? null : proof?.Reason ?? "준비 증거를 확인해 주세요.";
        }
        internal static void Start(QAEconomyObservationPanel panel, string requestSource, string proofPath = null)
        {
            if (panel == null) throw new ArgumentNullException(nameof(panel));
            if (IsRunning) throw new InvalidOperationException("An owned center run is already active.");
            var proof = GetReadiness(ProjectRoot, proofPath); // Explicit request rechecks every pinned input.
            string blocked = CanStart(ProjectRoot, proof);
            if (blocked != null) throw new InvalidOperationException(blocked);
            string id = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-05H-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var next = new QAEconomyCenterRunContext(panel, id, requestSource);
            if (!next.TryClaim(panel, new QAEconomyCenterRunContext.Admission(true, !Application.isBatchMode,
                !EditorApplication.isPlayingOrWillChangePlaymode, !EditorApplication.isCompiling && !EditorApplication.isUpdating && !EditorUtility.scriptCompilationFailed,
                !QAMachineController.IsRunning && !QAEconomyModelController.IsRunning && !QAUiCenterController.IsRunning, true, proof.Ready, true), out string reason))
                throw new InvalidOperationException(reason);
            string nextOutput = QAReportWriter.CreateDirectory(id); // IO failure must not claim the global active slot.
            owner = panel; context = next; readiness = proof; bridge = null; latest = null; before = after = null;
            firstError = null; finishing = false; LastExecution = null; ReportOpenRequests = 0;
            output = nextOutput; startedUtc = DateTime.UtcNow.ToString("o"); beganAt = EditorApplication.timeSinceStartup;
            Subscribe();
            try
            {
                Write("explicit-request.json", new { runId = id, requestSource, utc = startedUtc, project = ProjectRoot,
                    memoryDestination = "New owned memory profile and transport only", readinessPath = proof.Path,
                    readinessSha256 = Hash(proof.Path), normalEditor = !Application.isBatchMode, observationSeconds = 60, cleanupSeconds = 30 });
                contract = QAEconomyObservationMemory.ReadContract(ProjectRoot);
                var start = QAEconomySourceStartBuilder.ReadContract(ProjectRoot);
                if (!contract.CanCreate || contract.Issues.Count != 0 || !start.SourceComplete || start.Issues.Count != 0)
                    throw new InvalidOperationException("Independent current source contract is incomplete.");
                expectation = QAEconomySkipSourceExpectation.Build(contract, start);
                Write("source-contract.json", contract); Write("independent-expectation.json", expectation);
                Write("loaded-assemblies.json", new[] { typeof(Muks.BackEnd.GameDataSaveCoordinator).Assembly.Location, typeof(QAEconomyCenterController).Assembly.Location }
                    .Select(path => new { path, sha256 = Hash(path) }).ToArray());
                before = QAExecutionSafety.CaptureWorkspace(true);
                Status();
            }
            catch (Exception error) { Fail(error); BeginEnd(firstError); }
            Notify();
        }
        public static bool Stop(object candidate, string reason = "User requested Stop")
        {
            if (!IsRunning || !context.Owns(candidate)) return false;
            BeginEnd(reason); return true;
        }
        public static void OpenLastReport()
        {
            string path = string.IsNullOrEmpty(LastReportDirectory) ? null : Path.Combine(LastReportDirectory, "report.html");
            if (path == null || !File.Exists(path)) return;
            Application.OpenURL(new Uri(Path.GetFullPath(path)).AbsoluteUri);
            ReportOpenRequests++;
            File.WriteAllText(Path.Combine(LastReportDirectory, "report-open-requests.json"), JsonConvert.SerializeObject(new {
                requests = ReportOpenRequests, lastRequestedUtc = DateTime.UtcNow.ToString("o"), meaning = "OpenURL requested; external viewer rendering is not asserted."
            }, Formatting.Indented));
            Notify();
        }
        static void Tick()
        {
            if (!IsRunning) return;
            try
            {
                if (context.Phase == "CLEANUP") { CompleteIfReady(false); return; }
                if (firstError != null) { BeginEnd(firstError); return; }
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                    throw new InvalidOperationException("Editor state changed while observation was owned.");
                if (bridge == null)
                {
                    if (EditorApplication.timeSinceStartup - beganAt >= 180) throw new TimeoutException("Workspace admission exceeded 180 seconds.");
                    if (before == null || !before.IsComplete) return;
                    if (!string.IsNullOrEmpty(before.Error)) throw new InvalidOperationException("Workspace baseline: " + before.Error);
                    if (!QAExecutionSafety.CanRun(false, out string gate) || QAMachineController.IsRunning || QAEconomyModelController.IsRunning || QAUiCenterController.IsRunning)
                        throw new InvalidOperationException("Admission changed: " + gate);
                    Write("workspace-before.json", Workspace(before));
                    if (!context.TryEnterProfile(owner)) throw new InvalidOperationException("Owned profile entry is closed or already used.");
                    observationAt = EditorApplication.timeSinceStartup;
                    bridge = QAEconomySkipProductionBridge.CreateOwnedForExplicitObservation(owner, contract, expectation, new Clock());
                    owner.AttachOwnedBridge(bridge);
                    Status();
                    bridge.Start();
                }
                else
                {
                    if (EditorApplication.timeSinceStartup - observationAt >= 60) throw new TimeoutException("Observation exceeded 60 seconds.");
                    // This explicit controller is the sole authority for successful memory-only replies.
                    if (bridge.Record.ProductionRequests.Any(x => x.Status == "Pending")) bridge.ReplyNext(true);
                    if (firstError != null) { BeginEnd(firstError); return; }
                    bridge.Tick();
                }
                latest = bridge.Record; Write("production-progress.json", latest); Status(); Notify();
                if (bridge.RunnerRecord.Ended) BeginEnd(null);
            }
            catch (Exception error)
            {
                Fail(error);
                if (context.Phase != "CLEANUP") BeginEnd(firstError);
                else EmergencyFinish(error);
            }
        }
        static void BeginEnd(string reason)
        {
            if (!IsRunning || !context.BeginCleanup(owner, reason)) return;
            cleanupAt = EditorApplication.timeSinceStartup;
            try { if (reason != null) bridge?.Cancel(reason); bridge?.Dispose(); latest = bridge?.Record; }
            catch (Exception error) { Fail(error); }
            try { after = QAExecutionSafety.CaptureWorkspace(true); } catch (Exception error) { Fail(error); }
            Status(); Notify();
        }
        static void CompleteIfReady(bool reload)
        {
            if (finishing || context == null || context.Ended) return;
            if (!reload && after != null && !after.IsComplete && EditorApplication.timeSinceStartup - cleanupAt < 30) return;
            finishing = true;
            try
            {
                bool workspace = QAExecutionSafety.CompareWorkspace(before, after, out string workspaceReason);
                if (after != null) Write("workspace-after.json", Workspace(after));
                latest = bridge?.Record;
                if (latest != null) { latest.Workspace = workspace ? "PASS" : "INCONCLUSIVE"; Write("production-final.json", latest); }
                var execution = Execution(latest, workspace, workspaceReason);
                bool attempted = latest?.Runner.Started == true;
                bool contentFail = (string)execution["SaveContent"] == "FAIL";
                bool complete = (string)execution["Execution"] == "PASS" && (string)execution["SaveContent"] == "PASS"
                    && (string)execution["SaveResponses"] == "PASS" && (string)execution["ReadConversion"] == "PASS"
                    && (string)execution["Cleanup"] == "PASS" && workspace && firstError == null;
                var settings = new QARunSettings { Environment = QAEnvironment.Isolated, Mode = QAMode.Normal, MaxSeconds = 60,
                    Selections = new List<QASelection> { new QASelection { ScenarioId = "05H-center-direct-skip", Iterations = 1 } } };
                var report = new QARunReport { FormatVersion = QARunPresentation.CurrentFormatVersion, Phase = "ENDED", TimeZoneId = "Asia/Seoul",
                    RunId = context.RunId, State = complete ? "COMPLETED" : contentFail ? "COMPLETED_WITH_FAILURES" : attempted ? "INCONCLUSIVE" : "BLOCKED",
                    StartedUtc = startedUtc, FinishedUtc = DateTime.UtcNow.ToString("o"), ReportDirectory = output,
                    UnityVersion = Application.unityVersion, OperatingSystem = SystemInfo.operatingSystem,
                    WorkspaceResult = workspace ? "PASS: source/configuration/Scene witness" : "INCONCLUSIVE: " + workspaceReason,
                    StopReason = firstError ?? context.StopReason, Settings = settings, FixedPlan = settings, IsSelfTest = false,
                    EconomyExecution = execution,
                    SourceIdentity = new QASourceIdentity { Scope = "Current SDK/content readiness inputs and loaded Unity assemblies", Algorithm = "SHA256", Value = contract?.SourceFingerprint,
                        Files = readiness.Inputs.Select(x => x.Key + " " + x.Value).ToList(), Limit = "Owned memory serialization only; no server durability or full profile reload proof." },
                    StartState = new QAStartStateMetadata { CollectionStatus = latest != null && latest.Points.Count > 0 ? "COLLECTED" : "NOT_COLLECTED",
                        Source = "production-final.json", Reason = "Initial profile and preparation are separate captured production points." } };
                report.Results.Add(new QAScenarioResult { ScenarioId = "05H-center-direct-skip", Name = "센터 신규 메모리 초기 상태·직접 Skip", GroupName = "경제 초기 상태 확인",
                    Environment = "Normal Editor / owned memory", Unit = "single explicit owned profile", Support = "Production direct call",
                    Detail = "Request source: " + context.RequestSource + "; execution/save content/cleanup/Workspace assessed separately.",
                    Requested = 1, Started = attempted ? 1 : 0, Completed = attempted ? 1 : 0, Interrupted = attempted && !complete ? 1 : 0,
                    BlockedBeforeStart = attempted ? 0 : 1, Pass = complete ? 1 : 0, Fail = contentFail ? 1 : 0,
                    Inconclusive = attempted && !complete && !contentFail ? 1 : 0, Blocked = attempted ? 0 : 1 });
                report.Notes.Add("Actual controller/Bridge counts are in EconomyExecution. Pure Runner counters and general Collector NOT_VERIFIED remain unchanged.");
                report.Notes.Add("Initial-state tool only. No long economy, prices/rewards approval, server persistence, ads/payments, game UI animation or Play validation.");
                QAReportWriter.Write(report); LastReportDirectory = output; LastExecution = execution;
                context.CompleteCleanup(owner); Status();
            }
            finally { ReleaseSubscriptions(); owner?.DetachOwnedBridge(bridge); before?.Cancel(); after?.Cancel(); Notify(); }
        }
        static JObject Execution(QAEconomySkipProductionRecord record, bool workspace, string workspaceReason)
        {
            return new JObject {
                ["RequestSource"] = context.RequestSource, ["RunId"] = context.RunId, ["Phase"] = "FINISHED",
                ["Execution"] = record?.LifecycleCompletionConfirmed == true && firstError == null ? "PASS" : "INCONCLUSIVE",
                ["SaveResponses"] = record != null && record.ProductionRequests.Count > 0 && record.ProductionRequests.All(x => x.Status == "Success" && x.CallbackCompleted && !x.CallbackRunning) ? "PASS" : "INCONCLUSIVE",
                ["SaveContent"] = record?.SaveContent?.State ?? "INCONCLUSIVE",
                ["ReadConversion"] = record?.SaveContent?.Records.Count > 0 && record.SaveContent.Records.All(x => x.ReadbackState == "PASS") ? "PASS"
                    : record?.SaveContent?.Records.Any(x => x.ReadbackState == "FAIL") == true ? "FAIL" : "INCONCLUSIVE",
                ["ReadConversionScope"] = "Actual SDK FlattenRows of committed memory rows; full profile reload remains NOT_VERIFIED.",
                ["FullProfileReload"] = "NOT_VERIFIED", ["Cleanup"] = record?.Runner.CleanupConfirmed == true && record.Disposal?.Status == "DISPOSED" ? "PASS" : "INCONCLUSIVE",
                ["Workspace"] = workspace ? "PASS" : "INCONCLUSIVE", ["WorkspaceReason"] = workspaceReason,
                ["ProfileAttempts"] = context.ProfileAttempts, ["PreparationRuns"] = record?.Points.Count(x => x.Kind == "PreparationConfirmedBeforeSkip") ?? 0,
                ["SkipCalls"] = record?.ActualSkipInvocations ?? 0, ["SaveRequests"] = record?.ProductionRequests.Count ?? 0,
                ["SaveResponseCount"] = record?.ProductionRequests.Count(x => x.Status == "Success" && x.CallbackCompleted) ?? 0,
                ["CleanupAttempts"] = context.CleanupAttempts, ["PlayRuns"] = 0, ["ReportOpenRequests"] = ReportOpenRequests,
                ["CounterSource"] = "CONTROLLER_ENTRY_AND_BRIDGE_EVENTS_AND_OWNED_TRANSPORT", ["Production"] = record == null ? JValue.CreateNull() : JObject.FromObject(record),
                ["Limits"] = "Memory serialization/initial-state observation only. No full account/server reload, economy balance or game UI animation validation."
            };
        }
        static void OnReload()
        {
            if (!IsRunning) return;
            Fail(new InvalidOperationException("Assembly reload requested during owned center observation."));
            BeginEnd(firstError);
            try { CompleteIfReady(true); } catch (Exception error) { EmergencyFinish(error); }
        }
        static void OnLog(string message, string stack, LogType type)
        { if (IsRunning && (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)) Fail(new InvalidOperationException("Unity log: " + message)); }
        static void OnPlayMode(PlayModeStateChange state)
        { if (IsRunning && state != PlayModeStateChange.EnteredEditMode) { Fail(new InvalidOperationException("Play state changed.")); BeginEnd(firstError); } }
        static void Fail(Exception error) { if (firstError == null) firstError = QAReportWriter.Sanitize(error.GetType().Name + ": " + error.Message); }
        static void EmergencyFinish(Exception error)
        {
            try { Fail(error); bridge?.Dispose(); Write("finalization-error.json", new { firstError, utc = DateTime.UtcNow.ToString("o"), phase = Phase }); }
            finally { context?.CompleteCleanup(owner); ReleaseSubscriptions(); before?.Cancel(); after?.Cancel(); owner?.DetachOwnedBridge(bridge); Notify(); }
        }
        static void Subscribe()
        { EditorApplication.update += Tick; AssemblyReloadEvents.beforeAssemblyReload += OnReload; Application.logMessageReceived += OnLog; EditorApplication.playModeStateChanged += OnPlayMode; }
        static void ReleaseSubscriptions()
        { EditorApplication.update -= Tick; AssemblyReloadEvents.beforeAssemblyReload -= OnReload; Application.logMessageReceived -= OnLog; EditorApplication.playModeStateChanged -= OnPlayMode; }
        static void Status() => Write("center-status.json", new { runId = context.RunId, phase = Phase, requestSource = context.RequestSource,
            utc = DateTime.UtcNow.ToString("o"), context.ProfileAttempts, context.CleanupAttempts, firstError, reportDirectory = output });
        static void Write(string name, object value) => File.WriteAllText(Path.Combine(output, name), JsonConvert.SerializeObject(value, Formatting.Indented));
        static object Workspace(QAWorkspaceSnapshot s) => new { s.IsComplete, s.Error, s.FileCount, s.Fingerprint, s.Files, sceneFingerprint = s.SceneWitness?.Fingerprint, s.IncludesSceneObjects };
        static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        static string ProjectFile(string root, string relative)
        {
            if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative)) throw new InvalidOperationException("Relative project evidence path is required.");
            string path = Path.GetFullPath(Path.Combine(root, relative));
            if (!path.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Evidence path is outside the project.");
            return path;
        }
        static string Hash(string path) { using (var sha = SHA256.Create()) using (var file = File.OpenRead(path)) return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", ""); }
        static void Notify() { Changed?.Invoke(); }
    }
}
#endif
