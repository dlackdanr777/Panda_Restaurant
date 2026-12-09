#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine
{
    // Opt-in command-line entry. No InitializeOnLoad, menu, request watcher, or readiness side effect.
    public static class QAEconomySkipExplicitObservationEntry
    {
        sealed class Clock : IQAUiClock { public double Now => EditorApplication.timeSinceStartup; }
        static bool claimed, ownedProcess, ending;
        static string output, runId, startedUtc, firstError;
        static double cleanupAt;
        static QAEconomySkipProductionBridge bridge;
        static QAWorkspaceSnapshot before, after;
        static QAEconomyObservationMemoryContract contract;
        static QAEconomySkipExpectation expectation;
        static Dictionary<string, string> pinnedSources;
        static JObject plan;
        static int profileAttempts, responseAttempts;

        public static void Run()
        {
            if (claimed) throw new InvalidOperationException("The explicit entry was already claimed.");
            claimed = true;
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-qa05gPlan");
            if (!Application.isBatchMode || index < 0 || index + 1 >= args.Length)
                throw new InvalidOperationException("Only the explicitly owned batch process may enter.");
            string planPath = Path.GetFullPath(args[index + 1]);
            string planText = File.ReadAllText(planPath); // Frozen input; never reread during admission/claim.
            plan = JObject.Parse(planText);
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            output = Path.GetFullPath((string)plan["output"]);
            runId = (string)plan["runId"];
            string allowed = Path.Combine(root, "Logs/QAMachineDevelopment/Expansion/05_Economy/05G_R2_MetaGuidAndObservation");
            if (!output.StartsWith(Path.GetFullPath(allowed) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The fixed project/output identity differs.");
            string identityText = null, identityReadError = null;
            try { identityText = File.ReadAllText(Path.Combine(output, "launch-identity.json")); }
            catch (Exception error) { identityReadError = error.GetType().Name + ": launch identity could not be read."; }
            var processValues = CaptureProcessValues();
            var ownership = QAEconomyObservationOwnership.Evaluate(planText, identityText, args,
                Application.isBatchMode, root, planPath, processValues, true, identityReadError);
            // Value-only evidence is permitted only after the fixed R2 output guard. Never overwrite a prior diagnostic.
            using (var file = new FileStream(Path.Combine(output, "ownership-diagnostic.json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var writer = new StreamWriter(file)) writer.Write(JsonConvert.SerializeObject(new {
                runId, entryUtc = DateTime.UtcNow.ToString("o"), planPath, ownership
            }, Formatting.Indented));
            if (!ownership.Passed) throw new InvalidOperationException("This is not the launcher-owned process. See ownership-diagnostic.json.");
            ownedProcess = true;
            try
            {
                if (File.Exists(Path.Combine(output, "stop-request.json"))) throw new InvalidOperationException("Launcher deadline reached before entry.");
                using (var file = new FileStream(Path.Combine(output, "entry-claim.json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                using (var writer = new StreamWriter(file)) writer.Write(JsonConvert.SerializeObject(new { runId, pid = processValues.Pid, utc = DateTime.UtcNow.ToString("o") }));
                pinnedSources = plan["sources"].ToObject<Dictionary<string, string>>();
                foreach (var source in pinnedSources)
                    if (Hash(Path.Combine(root, source.Key)) != source.Value) throw new InvalidOperationException("Pinned source changed: " + source.Key);
                Admission();
                contract = QAEconomyObservationMemory.ReadContract(root);
                var start = QAEconomySourceStartBuilder.ReadContract(root);
                if (!contract.CanCreate || contract.Issues.Count != 0 || !start.SourceComplete || start.Issues.Count != 0)
                    throw new InvalidOperationException("Independent source contract is incomplete.");
                expectation = QAEconomySkipSourceExpectation.Build(contract, start);
                Write("source-contract.json", contract); Write("independent-expectation.json", expectation);
                Write("loaded-assemblies.json", new[] { typeof(Muks.BackEnd.GameDataSaveCoordinator).Assembly.Location, typeof(QAEconomySkipExplicitObservationEntry).Assembly.Location }
                    .Select(path => new { path, sha256 = Hash(path) }).ToArray());
                before = QAExecutionSafety.CaptureWorkspace(true);
                startedUtc = DateTime.UtcNow.ToString("o");
                Status("WORKSPACE_BEFORE");
                EditorApplication.update += Tick;
                AssemblyReloadEvents.beforeAssemblyReload += OnReload;
                Application.logMessageReceived += OnLog;
            }
            catch (Exception error) { Fail(error); BeginEnd(); }
        }
        static QAEconomyObservationOwnership.ProcessValues CaptureProcessValues()
        {
            int? pid = null; DateTime? started = null; string exe = null, hash = null;
            string pidError = null, startedError = null, exeError = null, hashError = null;
            try
            {
                using (var process = Process.GetCurrentProcess())
                {
                    try { pid = process.Id; } catch (Exception error) { pidError = error.GetType().Name; }
                    try { started = process.StartTime; } catch (Exception error) { startedError = error.GetType().Name; }
                    try { exe = process.MainModule.FileName; } catch (Exception error) { exeError = error.GetType().Name; }
                    if (exe != null) { try { hash = Hash(exe); } catch (Exception error) { hashError = error.GetType().Name; } }
                    else hashError = "Executable path unavailable.";
                }
            }
            catch (Exception error) { pidError = startedError = exeError = hashError = error.GetType().Name; }
            return new QAEconomyObservationOwnership.ProcessValues(pid, started, exe, hash, pidError, startedError, exeError, hashError);
        }
        static void Admission()
        {
            if (QAMachineController.IsRunning || QAEconomyModelController.IsRunning)
                throw new InvalidOperationException("An existing QA controller is running.");
            if (!QAExecutionSafety.CanRun(false, out var reason))
                throw new InvalidOperationException("Existing controller/safety gate: " + reason);
        }
        static void Tick()
        {
            try
            {
                if (ending) { CompleteIfReady(); return; }
                if (File.Exists(Path.Combine(output, "stop-request.json"))) { Fail(new TimeoutException("Launcher fixed deadline reached.")); BeginEnd(); return; }
                if (firstError != null) { BeginEnd(); return; }
                if (bridge == null)
                {
                    if (!before.IsComplete) return;
                    if (!string.IsNullOrEmpty(before.Error)) throw new InvalidOperationException("Workspace baseline: " + before.Error);
                    Admission();
                    Write("workspace-before.json", Workspace(before));
                    profileAttempts++; // Includes any constructor failure; there is no retry.
                    bridge = QAEconomySkipProductionBridge.CreateOwnedForExplicitObservation(new object(), contract, expectation, new Clock());
                    Status("OBSERVATION");
                    bridge.Start();
                    if (firstError != null) { BeginEnd(); return; }
                }
                else
                {
                    if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                        throw new InvalidOperationException("Editor changed state during the owned observation.");
                    var state = bridge.Record;
                    if (state.ProductionRequests.Any(x => x.Status == "Pending")) { responseAttempts++; bridge.ReplyNext(true); }
                    if (firstError != null) { BeginEnd(); return; }
                    bridge.Tick();
                }
                Write("production-progress.json", bridge.Record);
                if (bridge.RunnerRecord.Ended) BeginEnd();
            }
            catch (Exception error)
            {
                Fail(error);
                if (!ending) { BeginEnd(); return; }
                // A failed final writer is not retried and cannot become a completed report.
                try { Write("finalization-error.json", new { error = firstError, finalization = error.ToString(), utc = DateTime.UtcNow.ToString("o") }); }
                finally { EditorApplication.update -= Tick; if (ownedProcess) EditorApplication.Exit(3); }
            }
        }
        static void Fail(Exception error) { if (firstError == null) firstError = error.GetType().Name + ": " + error.Message; }
        static void OnLog(string message, string stack, LogType type)
        { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) Fail(new InvalidOperationException("Unity log: " + message)); }
        static void OnReload() { Fail(new InvalidOperationException("Unexpected assembly reload during observation.")); BeginEnd(); }
        static void BeginEnd()
        {
            if (ending) return;
            ending = true; cleanupAt = EditorApplication.timeSinceStartup;
            try { bridge?.Dispose(); } catch (Exception error) { Fail(error); }
            try { after = QAExecutionSafety.CaptureWorkspace(true); } catch (Exception error) { Fail(error); }
            // Error before subscription still needs the bounded completion writer.
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
            Status("CLEANUP");
        }
        static void CompleteIfReady()
        {
            if (after != null && !after.IsComplete && EditorApplication.timeSinceStartup - cleanupAt < 30) return;
            string reason;
            bool workspace = QAExecutionSafety.CompareWorkspace(before, after, out reason);
            if (after != null) Write("workspace-after.json", Workspace(after));
            var record = bridge?.Record;
            if (record != null) { record.Workspace = workspace ? "PASS" : "INCONCLUSIVE"; Write("production-final.json", record); }
            bool complete = record != null && record.ProductionCompletionConfirmed && firstError == null;
            bool attempted = record?.Runner.Started == true;
            var settings = new QARunSettings { Environment = QAEnvironment.Isolated, Mode = QAMode.Normal, MaxSeconds = 60,
                Selections = new List<QASelection> { new QASelection { ScenarioId = "05G-direct-skip", Iterations = 1 } } };
            var report = new QARunReport { FormatVersion = QARunPresentation.CurrentFormatVersion, Phase = "ENDED", TimeZoneId = "Asia/Seoul",
                RunId = runId, State = complete ? (workspace ? "COMPLETED" : "INCONCLUSIVE") : attempted ? "INCONCLUSIVE" : "BLOCKED",
                StartedUtc = startedUtc, FinishedUtc = DateTime.UtcNow.ToString("o"), ReportDirectory = output,
                UnityVersion = Application.unityVersion, OperatingSystem = SystemInfo.operatingSystem,
                WorkspaceResult = workspace ? "PASS: source/configuration/Scene witness" : "INCONCLUSIVE: " + reason,
                StopReason = firstError, Settings = settings, FixedPlan = settings, IsSelfTest = false,
                SourceIdentity = new QASourceIdentity { Scope = "Pinned current sources and loaded Unity assemblies", Algorithm = "SHA256", Value = contract?.SourceFingerprint,
                    Files = pinnedSources?.Select(x => x.Key + " " + x.Value).ToList() ?? new List<string>(), Limit = "No Player build or external persistence proof." },
                StartState = new QAStartStateMetadata { CollectionStatus = record != null && record.Points.Count > 0 ? "COLLECTED" : "NOT_COLLECTED", Source = "production-final.json", Reason = "Owned new Gold 0 is confirmed only by the captured initial point; production preparation precedes direct Skip." } };
            report.Results.Add(new QAScenarioResult { ScenarioId = "05G-direct-skip", Name = "신규 소유 메모리 직접 Skip", GroupName = "경제 생산 대조",
                Environment = "Isolated Editor", Unit = "single owned profile", Support = "Direct production call", Detail = "No Play, UI click, real login or server save",
                Requested = 1, Started = attempted ? 1 : 0, Completed = attempted ? 1 : 0, Interrupted = attempted && !complete ? 1 : 0,
                BlockedBeforeStart = attempted ? 0 : 1, Pass = complete ? 1 : 0, Inconclusive = attempted && !complete ? 1 : 0, Blocked = attempted ? 0 : 1 });
            report.Notes.Add("Preparation gold is not Skip income. Transaction, resource cleanup and Workspace are separate in production-final.json.");
            report.Notes.Add("UI/touch/animation, normal login/server loader, persistence, long economy, ads/payments and Unity cancellation scenario remain unverified.");
            QAReportWriter.Write(report);
            Status("FINISHED");
            before?.Cancel(); after?.Cancel();
            EditorApplication.update -= Tick; AssemblyReloadEvents.beforeAssemblyReload -= OnReload; Application.logMessageReceived -= OnLog;
            if (ownedProcess) EditorApplication.Exit(complete && workspace ? 0 : 2);
        }
        static object Workspace(QAWorkspaceSnapshot s) => new { s.IsComplete, s.Error, s.FileCount, s.Fingerprint, s.Files,
            sceneFingerprint = s.SceneWitness?.Fingerprint, s.IncludesSceneObjects };
        static void Status(string phase) => Write("entry-status.json", new { runId, phase, utc = DateTime.UtcNow.ToString("o"), profileAttempts, responseAttempts, firstError });
        static void Write(string name, object value) => File.WriteAllText(Path.Combine(output, name), JsonConvert.SerializeObject(value, Formatting.Indented));
        static string Hash(string path) { using (var sha = SHA256.Create()) using (var file = File.OpenRead(path)) return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", ""); }
    }
}
#endif
