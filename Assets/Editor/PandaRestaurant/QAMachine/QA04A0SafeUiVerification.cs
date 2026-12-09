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
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine
{
    /// <summary>Tool-only entry. No Scene, production UI, SDK, account or existing fixture is invoked.</summary>
    public static class QA04A0SafeUiVerification
    {
        public const string OutputRoot = "Logs/QAMachineDevelopment/Expansion/04_UI/04A0_SafeExecutionFoundation/20261207-182702-a54c3e91";
        public static string LastReportPath { get; private set; }
        public static string LastSummary { get; private set; } = "현재 Editor 세션의 도구 검증: 미실행";
        public static bool IsRunning { get; private set; }
        private static bool batchPending;
        private static double batchBegan;
        private static int batchStableTicks;

        public static void LoadLatestToolEvidence()
        {
            if (IsRunning) return;
            try
            {
                string root = Path.GetFullPath(Path.Combine(OutputRoot, "self-tests"));
                if (!Directory.Exists(root)) return;
                string path = Directory.GetDirectories(root).OrderByDescending(p => p, StringComparer.Ordinal)
                    .Select(p => Path.Combine(p, "verification.json")).FirstOrDefault(File.Exists);
                if (path == null) return;
                var saved = JObject.Parse(File.ReadAllText(path, Encoding.UTF8));
                if ((string)saved["kind"] != "QA_FOUNDATION_TOOL_ONLY_VERIFICATION" || (string)saved["task_id"] != "QA-EXP-04A0") return;
                bool current = (string)saved["source_identity"]?["Value"] == CaptureSourceIdentity().Value;
                string reportPath = Path.Combine(Path.GetDirectoryName(path), "report.json");
                LastReportPath = File.Exists(reportPath) ? reportPath : null;
                LastSummary = "기록된 도구 검증 " + (string)saved["status"] + " · " + (int)saved["tool_cases_pass"]
                    + "/" + (int)saved["tool_semantic_cases"] + " · "
                    + (current ? "현재 QA 소스 해시 일치" : "과거 소스 기록; 현재 검증 아님")
                    + " · 실제 UI 0회 / 시각 미검증";
            }
            catch (Exception error)
            {
                LastReportPath = null;
                LastSummary = "도구 기록 읽기 미확인: " + QAReportWriter.Sanitize(error.Message);
            }
        }

        public static void RunBatch()
        {
            if (!Application.isBatchMode)
            {
                Debug.LogError("QA04A0_BATCH_ONLY: use the QA window tool-only action in an interactive Editor.");
                return;
            }
            if (batchPending) return;
            batchPending = true;
            batchBegan = EditorApplication.timeSinceStartup;
            batchStableTicks = 0;
            EditorApplication.update += BatchTick;
            AssemblyReloadEvents.beforeAssemblyReload += BatchReloaded;
        }

        private static void DetachBatchWait()
        {
            batchPending = false;
            EditorApplication.update -= BatchTick;
            AssemblyReloadEvents.beforeAssemblyReload -= BatchReloaded;
        }

        private static void BatchReloaded()
        {
            DetachBatchWait();
            Debug.LogError("QA04A0_BATCH_BLOCKED: compilation reload during tool preparation; no tool PASS claimed.");
            EditorApplication.Exit(2);
        }

        private static void BatchTick()
        {
            if (!batchPending) return;
            if (EditorApplication.timeSinceStartup - batchBegan > 120)
            {
                DetachBatchWait();
                Debug.LogError("QA04A0_BATCH_BLOCKED: Editor preparation exceeded tool-only 120-second startup budget.");
                EditorApplication.Exit(2);
                return;
            }
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            { batchStableTicks = 0; return; }
            if (++batchStableTicks < 3) return;
            DetachBatchWait();
            try
            {
                bool pass = RunToolChecks();
                Debug.Log("QA04A0_TOOL_FINISHED " + LastSummary + " | " + LastReportPath);
                EditorApplication.Exit(pass ? 0 : 2);
            }
            catch (Exception error)
            {
                Debug.LogError("QA04A0_TOOL_ERROR " + QAReportWriter.Sanitize(error.ToString()));
                EditorApplication.Exit(2);
            }
        }

        // This action is deliberately separate from QAMachineController.Start and game selections.
        public static bool RunToolChecks()
        {
            if (IsRunning || QAMachineController.IsRunning || EditorApplication.isPlayingOrWillChangePlaymode
                || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorUtility.scriptCompilationFailed)
            {
                LastSummary = "도구 검증 시작 차단: 다른 QA 실행, Play 전환 또는 컴파일/갱신 상태입니다.";
                return false;
            }
            IsRunning = true;
            try
            {
                string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                string directory = Path.GetFullPath(Path.Combine(OutputRoot, "self-tests", stamp));
                if (Directory.Exists(directory)) throw new IOException("Tool evidence directory already exists.");
                Directory.CreateDirectory(directory);
                string started = DateTime.UtcNow.ToString("o");
                var identity = CaptureSourceIdentity();
                var foundation = QAUiExecutionFoundationChecks.Run();
                var checks = foundation.Cases.Select(x => x.Verification).ToList();
                checks.Add(CheckExistingSettlementRejection());
                var report = CreateReport(checks, directory, stamp, started, identity);
                NewJson(Path.Combine(directory, "foundation-checks.json"), foundation);
                NewJson(Path.Combine(directory, "production-readiness.json"), new
                {
                    task_id = "QA-EXP-04A0", status = "BLOCKED", actual_production_ui_runs = 0,
                    readiness = QAUiExecutionFoundation.ProductionReadiness,
                    source_contract = QAUiExecutionFoundation.ProductionSourceContract,
                    fixed_plan = QAUiExecutionFoundation.CreateProductionPlan(),
                    actual_objects_or_input_observed = false
                });
                File.WriteAllLines(Path.Combine(directory, "iterations.jsonl"),
                    checks.Select(JsonConvert.SerializeObject), new UTF8Encoding(false));
                QAReportWriter.Write(report);

                // Exercise the current shared presentation/writer, never a copied report formatter.
                var written = JObject.Parse(File.ReadAllText(Path.Combine(directory, "report.json"), Encoding.UTF8));
                var summary = QARunPresentation.Build(report);
                bool writerPass = (bool)written["IsSelfTest"] && (int)written["Completed"] == checks.Count
                    && (int)written["Pass"] == checks.Count(x => x.Status == "PASS")
                    && (string)written["ReportDirectory"] == directory
                    && summary.IsSelfTest == true && summary.Completed == checks.Count
                    && File.Exists(Path.Combine(directory, "report.html")) && File.Exists(Path.Combine(directory, "issues.csv"));
                bool pass = checks.All(x => x.Status == "PASS") && writerPass;
                var result = new JObject
                {
                    ["task_id"] = "QA-EXP-04A0", ["kind"] = "QA_FOUNDATION_TOOL_ONLY_VERIFICATION",
                    ["started_utc"] = started, ["finished_utc"] = DateTime.UtcNow.ToString("o"),
                    ["status"] = pass ? "PASS" : "FAIL", ["tool_run_id"] = stamp,
                    ["tool_semantic_cases"] = checks.Count,
                    ["tool_cases_pass"] = checks.Count(x => x.Status == "PASS"),
                    ["tool_cases_non_pass"] = checks.Count(x => x.Status != "PASS"),
                    ["shared_writer_checks"] = 1, ["shared_writer_pass"] = writerPass,
                    ["actual_production_ui_runs"] = 0, ["actual_game_function_cases"] = 0,
                    ["real_input_events"] = 0, ["visual_verdict"] = "UNVERIFIED",
                    ["new_game_catalog_connections"] = 0, ["game_runtime_report_directory"] = JValue.CreateNull(),
                    ["source_identity"] = JToken.FromObject(identity),
                    ["tool_report_path"] = Path.Combine(directory, "report.json"),
                    ["limits"] = new JArray("Tool boundary doubles drive the actual QA lifecycle; they do not render or emulate production game UI.",
                        "Expected blocked/cancelled/timeout/error session outcomes are nested observations, not game PASS results.",
                        "No QAMachineController.Start, account/global snapshot, SDK, PlayerPrefs, production fixture or Play call.",
                        "Common report counts describe tool checks only. UI stages do not replace common phases or game iteration counts.",
                        "Synchronous bounded tool checks do not establish production frame timing, watchdog values or visual correctness.")
                };
                NewJson(Path.Combine(directory, "verification.json"), result);
                LastReportPath = Path.Combine(directory, "report.json");
                LastSummary = "도구 전용 " + checks.Count(x => x.Status == "PASS") + "/" + checks.Count
                    + " · 공통 기록 " + (writerPass ? "PASS" : "FAIL") + " · 실제 UI 0회 · 시각 미검증";
                return pass;
            }
            catch (Exception error)
            {
                LastSummary = "도구 검증 오류: " + QAReportWriter.Sanitize(error.Message);
                throw;
            }
            finally { IsRunning = false; }
        }

        private static QAIterationResult CheckExistingSettlementRejection()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var c = new QAIterationContext { ScenarioId = "04A0-existing-settlement-rejection", Iteration = 1 };
            var definitions = QAScenarioRegistry.All;
            const string key = "fixture:CustomerPartyCompletionTests.BothCoinAreas_UseExistingCollectionTween_AndOnlyThenCreditMoney";
            var probe = new QAIterationContext { ScenarioId = "g01.11", Iteration = 1 };
            var iterator = QAIsolatedScenarios.Execute(key, probe);
            bool yielded;
            try { yielded = iterator.MoveNext(); }
            finally { (iterator as IDisposable)?.Dispose(); }
            c.Check(!definitions.Any(d => d.AdapterKey == key) && !QAIsolatedScenarios.Supports(key),
                "Known collection fixture remains unregistered", "no catalog/allowlist binding", "supports=" + QAIsolatedScenarios.Supports(key));
            c.Check(QACoreFunctionEconomyScenarios.Supports(QAScenarioRegistry.Find("g01.11")?.AdapterKey),
                "Settlement uses the explicit owned adapter only", "06C owned adapter; unsafe legacy fixture remains unregistered", "adapter=" + QAScenarioRegistry.Find("g01.11")?.AdapterKey);
            c.Check(!yielded && probe.Status == QAStatus.BLOCKED && probe.Random == null && probe.Actions.Count == 0,
                "Existing first admission branch rejects before fixture entry",
                "MoveNext=false; BLOCKED; no input initialization or fixture action",
                "yield=" + yielded + ";status=" + probe.Status + ";randomInitialized=" + (probe.Random != null) + ";actions=" + probe.Actions.Count);
            c.Record("scope", key, "No new guard when the unsafe collection fixture is not connected",
                "Existing Supports early return only; source branch precedes RunFixture/PreviewScene/NUnit construction; no fixture body called.");
            return QAReportWriter.ToResult(c, watch.Elapsed.TotalMilliseconds);
        }

        private static QARunReport CreateReport(List<QAIterationResult> checks, string directory, string stamp,
            string started, QASourceIdentity identity)
        {
            var settings = new QARunSettings { Environment = QAEnvironment.Isolated, Mode = QAMode.Normal, BaseSeed = 0 };
            var report = new QARunReport
            {
                FormatVersion = 2, IsSelfTest = true, RunId = "04A0-tool-" + stamp, ReportDirectory = directory,
                State = checks.All(x => x.Status == "PASS") ? "COMPLETED" : "COMPLETED_WITH_FAILURES", Phase = "ENDED",
                StartedUtc = started, FinishedUtc = DateTime.UtcNow.ToString("o"), TimeZoneId = "UTC",
                Settings = settings, SourceIdentity = identity, UnityVersion = Application.unityVersion,
                OperatingSystem = SystemInfo.operatingSystem, WorkspaceResult = "NOT COLLECTED · 도구 메모리 대역; 파일 보호 비교는 별도 증거",
                StartState = new QAStartStateMetadata { CollectionStatus = "TOOL_DOUBLE_ONLY", Source = "Owned in-memory clock/signals/resources",
                    Reason = "No game account, wallet, Scene or production UI state read." },
                CoverageLimit = "QA 실행 기반의 도구 전용 검사입니다. 실제 게임 UI·생산 기능·시각 검증 결과가 아닙니다."
            };
            foreach (var check in checks)
            {
                settings.Selections.Add(new QASelection { ScenarioId = check.ScenarioId, Iterations = 1 });
                report.Results.Add(new QAScenarioResult
                {
                    ScenarioId = check.ScenarioId, Name = check.ScenarioId, GroupName = "04A0 도구 전용",
                    Environment = "Isolated", Unit = "독립 도구 의미 검사 1건", Support = "도구 전용 / 게임 카탈로그 아님",
                    Detail = check.Summary, Requested = 1, Started = 1, Completed = 1,
                    Pass = check.Status == "PASS" ? 1 : 0, Fail = check.Status == "FAIL" ? 1 : 0,
                    Blocked = check.Status == "BLOCKED" ? 1 : 0, Suspected = check.Status == "SUSPECTED" ? 1 : 0,
                    Inconclusive = check.Status == "INCONCLUSIVE" || check.Status == "NOT_RUN" ? 1 : 0,
                    NotRun = 0, BlockedBeforeStart = 0, Interrupted = 0
                });
            }
            report.FixedPlan = QASelectionPlan.CloneSettings(settings);
            report.Notes.Add("Each tool meaning executes once. Foundation session outcomes and cleanup evidence are in foundation-checks.json.");
            report.Notes.Add("No synthetic result is added to Logs/QAMachineRuns or current game Controller.Report.");
            return report;
        }

        private static QASourceIdentity CaptureSourceIdentity()
        {
            string root = Path.GetFullPath(".");
            var identity = new QASourceIdentity { Algorithm = "SHA-256", Scope = "Current QA C# and meta files; no Git access",
                Limit = "File-byte identity; final compiler PDB correspondence is separate evidence." };
            foreach (string path in Directory.GetFiles(Path.Combine(root, "Assets/Editor/PandaRestaurant/QAMachine"))
                .Where(p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".cs.meta", StringComparison.OrdinalIgnoreCase)).OrderBy(p => p, StringComparer.Ordinal))
                using (var hash = SHA256.Create())
                    identity.Files.Add(path.Substring(root.Length + 1).Replace('\\', '/') + "|" + BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", ""));
            using (var hash = SHA256.Create())
                identity.Value = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", identity.Files)))).Replace("-", "");
            return identity;
        }

        private static void NewJson(string path, object value)
        {
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                writer.Write(JsonConvert.SerializeObject(value, Formatting.Indented));
        }
    }
}
#endif
