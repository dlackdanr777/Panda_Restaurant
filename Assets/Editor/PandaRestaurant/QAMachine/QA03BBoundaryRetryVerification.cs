#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PandaRestaurant.Editor.QAMachine
{
    /// <summary>One explicitly scoped batch entry point. Never starts Play or a broad verification campaign.</summary>
    public static class QA03BBoundaryRetryVerification
    {
        public const string OutputRoot = "Logs/QAMachineDevelopment/Expansion/03_Functional/03B_BoundariesRetry/20261207-170526-80a1f3f2";
        private const string BaselineHash = "8C19269E0AE32441E5A0E077B84CF4B9ED1F40BE9D8950A5B82D24485E027ACA";
        private static readonly string[] SelectedIds = { "g09.07", "g09.19" };
        private static readonly string[] SelectedKeys = { "exchange:poor", "exchange:failure" };
        private static bool active, started, stopping, ending;
        private static double began, stableSince, stopAt;
        private static int stableTicks;
        private static string directory, toolDirectory, runId, startedUtc;
        private static JObject manifest;

        // Invoke using Unity -batchmode -executeMethod with no -quit. This method owns only its batch process exit.
        public static void RunBatch()
        {
            if (!Application.isBatchMode)
            {
                Debug.LogError("QA-EXP-03B: dedicated batch entry point only; no operation was started.");
                return;
            }
            if (active || QAMachineController.IsRunning)
            {
                Debug.LogError("QA-EXP-03B: another QA execution is active; no operation was started.");
                return;
            }
            try
            {
                string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                directory = Path.GetFullPath(Path.Combine(OutputRoot, "evidence", "execution-" + stamp));
                toolDirectory = Path.GetFullPath(Path.Combine(OutputRoot, "self-tests", stamp));
                Directory.CreateDirectory(directory);
                Directory.CreateDirectory(toolDirectory);
                began = EditorApplication.timeSinceStartup;
                startedUtc = DateTime.UtcNow.ToString("o");
                manifest = new JObject
                {
                    ["task_id"] = "QA-EXP-03B", ["kind"] = "PRODUCTION_LOGIC_ISOLATED_CONNECTION_VERIFICATION",
                    ["started_utc"] = startedUtc, ["selected_ids"] = new JArray(SelectedIds),
                    ["requested_iterations"] = 2, ["iterations_per_id"] = 1, ["mode"] = "Normal", ["environment"] = "Isolated",
                    ["base_seed_metadata"] = 20261207, ["uses_derived_runner_seed_for_inputs"] = false,
                    ["actual_input_seed_values"] = new JArray(),
                    ["selected_adapter_keys"] = new JArray(SelectedKeys),
                    ["seed_limit"] = "Normal iteration1 selects the first sorted original item; added cases use fixed GOTCHA01/price40 and persisted display. Neither consumes random input; changing QA seed adds no new cases.",
                    ["entry"] = "QAMachineController.Start; registered catalog and actual QAIsolatedScenarios dispatch",
                    ["self_test_directory"] = toolDirectory,
                    ["limits"] = new JArray("No Play/MODE B, UI automation, production account, PlayerPrefs, server, advertisement or payment entry point.",
                        "No broad RunBatch/StartVerification/fixture fallback. Guard failure blocks execution.",
                        "No user Scene/Selection/Undo restore. Dedicated batch requires empty clean scenes.",
                        "180 second wall deadline, then Stop and 30 second cleanup grace. A synchronous MoveNext cannot be forcibly interrupted by Editor update callbacks.")
                };
                NewJson(Path.Combine(directory, "execution-plan.json"), manifest);
                active = true;
                EditorApplication.update += Tick;
                AssemblyReloadEvents.beforeAssemblyReload += Reloaded;
                Debug.Log("QA03B_PREPARING " + directory);
            }
            catch (Exception error)
            {
                Debug.LogError("QA03B_PREPARATION_ERROR " + QAReportWriter.Sanitize(error.ToString()));
                EditorApplication.Exit(2);
            }
        }

        private static void Tick()
        {
            if (!active || ending) return;
            try
            {
                double now = EditorApplication.timeSinceStartup;
                if (!started)
                {
                    if (now - began > 180) { End("BLOCKED", "Editor did not reach a stable admissible startup state within the deadline.", 2); return; }
                    if (EditorApplication.isCompiling || EditorApplication.isUpdating)
                    { stableSince = now; stableTicks = 0; return; }
                    if (++stableTicks < 3 || now - Math.Max(began, stableSince) < 3) return;
                    BeginSelected();
                    return;
                }
                if (!QAMachineController.IsRunning) { CompleteRun(); return; }
                if (!stopping && now - began > 180)
                {
                    stopping = true; stopAt = now;
                    QAMachineController.Report?.Notes.Add("QA-EXP-03B harness deadline reached; requested normal controller Stop and preserved incomplete evidence.");
                    QAMachineController.Stop();
                }
                else if (stopping && now - stopAt > 30)
                    End("INCONCLUSIVE", "Stop cleanup exceeded 30 seconds; no PASS claimed. Batch exit invokes the controller's existing quitting cleanup.", 3);
            }
            catch (Exception error)
            {
                if (started && QAMachineController.IsRunning)
                {
                    QAMachineController.Stop();
                    if (!stopping) { stopping = true; stopAt = EditorApplication.timeSinceStartup; }
                    manifest["harness_error"] = QAReportWriter.Sanitize(error.ToString());
                }
                else End("QA_TOOL_ERROR", QAReportWriter.Sanitize(error.ToString()), 2);
            }
        }

        private static void BeginSelected()
        {
            if (File.Exists("Temp/QAMachineDevelopment/request.txt") || File.Exists("Temp/PopupStoreVerification/request.txt")
                || File.Exists("Temp/GachaReview20260917-2213/tests-request.txt"))
            { End("BLOCKED", "An existing runner request is pending; it was not consumed or deleted.", 2); return; }
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!EditorSceneManager.IsPreviewScene(scene) && (scene.isDirty || scene.rootCount != 0))
                { End("BLOCKED", "Dedicated batch requires an empty clean Scene; existing Scene was not saved, closed or replaced.", 2); return; }
            }
            if (!QAExecutionSafety.CanRun(false, out string reason))
            { End("BLOCKED", reason, 2); return; }
            var settings = Settings();
            var toolChecks = CheckPlanAndCatalog(settings);
            NewJson(Path.Combine(toolDirectory, "tool-check-results.json"), toolChecks);
            if ((int)toolChecks["failed"] != 0)
            { End("QA_TOOL_ERROR", "Selected catalog/plan self-check failed; no production logic was executed.", 2); return; }

            // The controller still performs its own guards, async source snapshot and scene witness before dispatch.
            QAMachineController.Start(settings);
            var report = QAMachineController.Report;
            if (report == null) { End("BLOCKED", "Controller did not produce an execution record.", 2); return; }
            runId = report.RunId;
            report.Notes.Add("Purpose: QA-EXP-03B selected production-logic isolated connection verification; 2 selected IDs, Normal, 1 iteration each; six independent memory sessions (four new fixed conditions and two preserved controls). Not a synthetic report test or a broad game campaign.");
            report.Notes.Add("BaseSeed 20261207 is runner metadata. Normal legacy controls and fixed extensions do not consume the derived seed. Two QA iterations contain six separately identified memory cases; request and case units differ.");
            manifest["run_id"] = runId;
            manifest["report_directory"] = report.ReportDirectory;
            started = true;
            Debug.Log("QA03B_STARTED " + runId + " selected=2 requested=2");
        }

        private static QARunSettings Settings() => new QARunSettings
        {
            Environment = QAEnvironment.Isolated, Mode = QAMode.Normal, BaseSeed = 20261207,
            MaxSeconds = 120, MaxStepMilliseconds = 10000, MaxMemoryGrowthMB = 256, MaxIssues = 20,
            StopOnIssue = false,
            Selections = SelectedIds.Select(id => new QASelection { ScenarioId = id, Iterations = 1 }).ToList()
        };

        private static JObject CheckPlanAndCatalog(QARunSettings settings)
        {
            var cases = new JArray();
            var definitions = QAScenarioRegistry.All;
            Check(cases, "01-catalog-count-and-exact-selected-admission", () =>
            {
                var selected = SelectedIds.Select(QAScenarioRegistry.Find).ToArray();
                bool ok = definitions.Count == 251 && definitions.Select(x => x.Id).Distinct().Count() == 251
                    && definitions.Count(x => x.IsSupported) == 81
                    && selected.All(x => x != null && x.IsSupported && x.Environment == QAEnvironment.Isolated
                        && x.SupportedModes == (QAMode.Normal | QAMode.Boundary | QAMode.Random | QAMode.Combined) && x.MaxIterations == 10000 && x.Description.Contains("03B") && QAIsolatedScenarios.Supports(x.AdapterKey))
                    && selected.Select(x => x?.AdapterKey).SequenceEqual(SelectedKeys);
                return Observation(ok, "registered=251, connected=81; exactly two selected isolated supported IDs; original four modes and max10000 preserved; this harness explicitly selects Normal1 each",
                    new { registered = definitions.Count, connected = definitions.Count(x => x.IsSupported), selected = selected });
            });
            Check(cases, "02-prior-catalog-connections-preserved", () =>
            {
                string path = Path.GetFullPath(Path.Combine(OutputRoot, "evidence", "catalog-before.json"));
                if (Hash(path) != BaselineHash) throw new InvalidOperationException("Task-start catalog evidence hash mismatch.");
                var baseline = JObject.Parse(File.ReadAllText(path));
                var differences = new JArray(); int priorConnected = 0;
                foreach (var row in (JArray)baseline["entries"])
                {
                    string id = (string)row["id"]; var now = QAScenarioRegistry.Find(id);
                    if (now == null || now.Name != (string)row["name"] || now.GroupId != (string)row["group"])
                    { differences.Add(id + ": identity changed"); continue; }
                    var binding = row["binding"] as JObject;
                    if (binding == null) continue;
                    priorConnected++;
                    QAMode modes = 0;
                    foreach (var mode in (JArray)binding["modes"]) modes |= (QAMode)Enum.Parse(typeof(QAMode), (string)mode);
                    var expectedEnvironment = id == "stage1.memory.observe" ? QAEnvironment.Stage1MemoryPlay : QAEnvironment.Isolated;
                    if (now.AdapterKey != (string)binding["key"] || now.MaxIterations != (int)binding["maximum"] || now.SupportedModes != modes
                        || now.Environment != expectedEnvironment)
                        differences.Add(id + ": key, environment, maximum or modes changed");
                }
                return Observation(priorConnected == 81 && differences.Count == 0,
                    "All 251 IDs and names/groups remain; previous 81 keys/modes/maxima remain. Description preservation is separately reviewed from source.",
                    new { prior_connected = priorConnected, differences, baseline_path = path, baseline_sha256 = BaselineHash });
            });
            Check(cases, "03-two-once-fixed-plan-and-environment-rejection", () =>
            {
                var plan = QASelectionPlan.Analyze(settings, settings.Selections, definitions);
                string frozen = JsonConvert.SerializeObject(plan.CreateSettings());
                var copy = plan.CreateSettings(); copy.Selections[0].Iterations = 100; copy.Mode = QAMode.Random;
                bool detached = frozen == JsonConvert.SerializeObject(plan.CreateSettings());
                var repeated = QASelectionPlan.Analyze(settings, new[] { new QASelection { ScenarioId = SelectedIds[0], Iterations = 2 } }, definitions);
                var wrongEnvironment = Settings(); wrongEnvironment.Environment = QAEnvironment.Stage1MemoryPlay;
                var wrongMode = QASelectionPlan.Analyze(wrongEnvironment, wrongEnvironment.Selections, definitions);
                return Observation(plan.CanStart && plan.SelectedCount == 2 && plan.EligibleCount == 2 && plan.RequestedIterations == 2
                    && detached && repeated.CanStart && !wrongMode.CanStart,
                    "selected=eligible=requested=2; every ID once; detached plan; legacy repeat2 remains supported but is not executed; MODE B environment rejected",
                    new { plan.SelectedCount, plan.EligibleCount, plan.RequestedIterations, plan.CanStart, detached,
                        legacy_repeat_two_admissible_not_executed = repeated.CanStart, mode_b_environment_rejected = !wrongMode.CanStart, fixed_plan = plan.CreateSettings() });
            });
            return new JObject { ["task_id"] = "QA-EXP-03B", ["kind"] = "SYNTHETIC_TOOL_ONLY_AND_CATALOG_METADATA",
                ["synthetic"] = true, ["production_logic_executed"] = false, ["captured_utc"] = DateTime.UtcNow.ToString("o"),
                ["cases"] = cases, ["passed"] = cases.Count(x => (string)x["status"] == "PASS"),
                ["failed"] = cases.Count(x => (string)x["status"] != "PASS") };
        }

        private static JObject Observation(bool ok, string expected, object actual) => new JObject
        { ["status"] = ok ? "PASS" : "FAIL", ["expected"] = expected, ["actual"] = JToken.FromObject(actual) };
        private static void Check(JArray cases, string id, Func<JObject> body)
        {
            JObject result;
            try { result = body(); }
            catch (Exception error) { result = new JObject { ["status"] = "FAIL", ["error"] = QAReportWriter.Sanitize(error.ToString()) }; }
            result["id"] = id; cases.Add(result);
        }

        private static void CompleteRun()
        {
            var report = QAMachineController.Report;
            if (report == null || report.RunId != runId)
            { End("INCONCLUSIVE", "Controller record identity changed; no substitute run accepted.", 3); return; }
            var selected = report.Results.Where(x => x.Requested > 0).ToArray();
            bool scope = !report.IsSelfTest && report.Planned == 2 && selected.Length == 2
                && selected.Select(x => x.ScenarioId).OrderBy(x => x).SequenceEqual(SelectedIds.OrderBy(x => x))
                && selected.All(x => x.Requested == 1);
            bool closed = scope && selected.All(x => x.Started == 1 && x.Completed == 1 && x.BlockedBeforeStart == 0 && x.Interrupted == 0);
            manifest["actual_summary"] = JToken.FromObject(QARunPresentation.Build(report));
            manifest["selected_results"] = JToken.FromObject(selected);
            manifest["scope_matches_frozen_plan"] = scope;
            manifest["all_selected_iterations_started_and_closed"] = closed;
            manifest["report_path"] = Path.Combine(report.ReportDirectory ?? "", "report.json");
            var conditionResults = new JArray();
            string iterationsPath = Path.Combine(report.ReportDirectory ?? "", "iterations.jsonl");
            if (File.Exists(iterationsPath))
                foreach (string line in File.ReadLines(iterationsPath).Where(x => !string.IsNullOrWhiteSpace(x)))
                    foreach (var action in (JArray)JObject.Parse(line)["Actions"])
                        if ((string)action["Action"] == "03B.condition.end")
                        {
                            var condition = JObject.Parse((string)action["Actual"]);
                            if ((string)condition["condition_id"] != (string)action["Input"])
                                throw new InvalidDataException("Condition record identity mismatch.");
                            conditionResults.Add(condition);
                        }
            string[] expectedConditions = {
                "existing:exchange:poor-zero", "03B-balance-minus-unit", "03B-balance-exact", "03B-balance-plus-unit",
                "existing:exchange:failure-same-before-retry", "03B-retry-token-state-changed"
            };
            bool conditionsClosed = conditionResults.Count == 6
                && conditionResults.Select(x => (string)x["condition_id"]).OrderBy(x => x).SequenceEqual(expectedConditions.OrderBy(x => x))
                && conditionResults.All(x => (bool?)x["executed"] == true && ((string)x["verdict"] == "PASS" || (string)x["verdict"] == "FAIL"));
            manifest["condition_results"] = conditionResults;
            manifest["all_six_memory_cases_executed_and_recorded"] = conditionsClosed;
            bool completedState = report.State == "COMPLETED" || report.State == "COMPLETED_WITH_FAILURES" || report.State == "COMPLETED_WITH_SUSPECTED";
            bool clean = closed && conditionsClosed && completedState && (report.WorkspaceResult ?? "").StartsWith("PASS · ", StringComparison.Ordinal)
                && report.Blocked == 0 && report.Inconclusive == 0 && report.NotRun == 0
                && File.Exists(Path.Combine(report.ReportDirectory ?? "", "report.json"));
            End(clean ? (report.Fail > 0 ? "EXECUTED_WITH_FUNCTION_FAILURES" : report.Suspected > 0 ? "EXECUTED_WITH_SUSPECTED_RESULTS" : "EXECUTED") : "INCONCLUSIVE",
                clean ? "Actual registered production-logic adapter path completed; inspect functional verdict independently." : "Execution or preservation evidence is incomplete; item PASS values do not override the raw overall state.", clean ? 0 : 3);
        }

        private static void Reloaded()
        {
            if (!active) return;
            if (started && QAMachineController.IsRunning) QAMachineController.Stop();
            End("INCONCLUSIVE", "Unexpected domain reload interrupted this bounded execution; no automatic restart.", 3);
        }

        private static void End(string status, string reason, int exitCode)
        {
            if (ending) return;
            ending = true; active = false;
            EditorApplication.update -= Tick;
            AssemblyReloadEvents.beforeAssemblyReload -= Reloaded;
            try
            {
                manifest["status"] = status; manifest["reason"] = reason;
                manifest["finished_utc"] = DateTime.UtcNow.ToString("o");
                manifest["controller_running_at_harness_close"] = QAMachineController.IsRunning;
                manifest["functional_run_was_started"] = started;
                NewJson(Path.Combine(directory, "execution-result.json"), manifest);
                Debug.Log("QA03B_FINISHED status=" + status + " run=" + (runId ?? "NONE") + " evidence=" + directory);
            }
            catch (Exception error) { Debug.LogError("QA03B_EVIDENCE_ERROR " + QAReportWriter.Sanitize(error.ToString())); exitCode = 2; }
            EditorApplication.Exit(exitCode);
        }

        private static string Hash(string path)
        {
            using (var sha = SHA256.Create()) using (var stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }
        private static void NewJson(string path, JObject value)
        {
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false))) writer.Write(value.ToString(Formatting.Indented));
        }
    }
}
#endif
