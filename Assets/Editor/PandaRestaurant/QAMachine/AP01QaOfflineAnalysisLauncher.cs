#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEditor;

namespace PandaRestaurant.Editor.QAMachine
{
    // Explicit user action only. No Player launch, reservation writes, PID reopen, or recovery.
    internal static class AP01QaOfflineAnalysisLauncher
    {
        private static string Workspace => AP01QaProjectPaths.ProjectRoot;
        private static string Qa => AP01QaProjectPaths.ProjectRoot;
        private static string Node => AP01QaProjectPaths.Node;
        private const string NodeHash = "c817b866ab733d09e1a996acda3ce713fb6aa57cb950a276f94da5836998bd62";
        // Complete local require-closure files plus the Node binary.
        private static readonly Dictionary<string, string> Pins = new Dictionary<string, string> {
            { "qa-analyze.js", "f7f53cd7255a469dd34db5eb22cc44d4bcc5dcfd08fe66b98fbfbcfdd80a853a" },
            { "qa-run-context.js", "351a65b426d6d134da658dbb5328826c1448e01758e95039246e9faa5cbaf689" },
            { "qa-overview.js", "70f73e23656bca7ecbe40a49c41a27296b3ab599943a1b1e26665e730217c813" },
            { "qa-a7-overview.js", "5451dab571d93d5169d2263d710cd8929d5d2f4304b01bcba2a47efa1323f2c6" },
            { "qa-a7-report.js", "57dab6be591bfc2f2debba6690af4847eefdcc292b648832befe14620396cefe" },
            { "qa-a7-records.js", "55d1cc1c3aa9809b57fa22713aaa6921fbdc07a35989c520a13240dc5d9f8b46" },
            { "qa-a8-reader.js", "126b3dc61fb0d251462e2d9e9783d699437f49fa15b334afa59391740b372e50" },
            { "qa-a8-ui-evidence.js", "a42a7d4701a9128d0b3807bb9ba8122964bdc51459db0903f35477c1fd077fe8" },
            { "qa-a8-interactions.js", "267dedecc9c5b08787632431bd98b4ecdec9382e2b772687861d2c2355088b2a" },
            { "qa-evaluation.js", "d5391b2bb94eeea22fe7891087bd24d1d8d41caa85c8e9a04e7436839d88f712" },
            { "qa-evaluation-rules.json", "3722f3837a712b22cd35ea13e5b5ca57d0e7adc85a99c797d7a009b495959660" },
            { "qa-feature-scope.js", "c765541d4e43f5e202f579651f0572549456c74359cf1748faac35967577a576" },
            { "qa-defined-rules.js", "a4a8992b86c074de030898832685b893c7598bb31bea504519cb1ea3df161a2c" },
            { "qa-economy.js", "518260a8cba7910029cac2f9ef2283f630456e29e6d458e44781d8fcc486a5fb" },
            { "qa-performance.js", "0cab18950e40c9e88ec2ee9536487c91d6c06071aeff98974ed2a9f5d2e0270c" },
            { "qa-persona.js", "32c6ff3be8786ec6b878becc302f06ba9fcb6aee803a011aad2a01746539e0f7" },
            { "qa-batch.js", "49355249453d9f625c348c02b83085777a8160cdbdd77066e774df36b35291e4" },
            { "qa-memory.js", "8d157006f0a049b21926828a994fb288be0f609dc6089a2babaf304852f1d501" },
            { "qa-minute-timeline.js", "661aab06cab58a514ea778ee33a1817386ca46ff4af7896a00d6c43bea5362b6" },
            { "qa-collection.js", "253bb9af7fb2f66449dca5befa7baea03cd5ea0e6fad7b8bbb72e86858850adf" },
            { "qa-issue-statistics.js", "91f32837461d7f0b786b0b787e8f044655101bd07f746e9240c729f3d00f1f9c" },
            { "qa-psychology.js", "b9a2cd5e19c417c4fb8a93ccdc6512d35144d0d52e08eafc57fa985c938265d9" },
            { "qa-psychology-default.json", "7a2fa6dc789cfe98f93431f92d80c6f913949e78c182bb6e134fafa13ed9db63" },
            { "qa-psychology-report.js", "62173e7685e47d0ad2ddb786bd2aedee7c1ebbbe2df9be7a417f979d276d7954" }
        };
        private static readonly string[] InputKeys = { "request", "result", "report", "stream", "playerLog", "diagnostic", "inputEvidence", "uiObservation", "personaEvaluationEvidence", "runnerSettingsReceipt" };
        private static readonly string[] InputNames = { "request.json", "run-result.json", "collected/player-report.json", "simulation-events-v1.jsonl", "player.log", "player-diagnostic-v1.jsonl", "input-evidence.json", "ui-observations.json", "persona-evaluation-evidence.json", "runner-applied-settings.json" };
        private static Process child;
        private static Stopwatch clock;
        private static Task stdoutDrain, stderrDrain;
        private static readonly object OutputGate = new object();
        private static readonly StringBuilder Stdout = new StringBuilder(), Stderr = new StringBuilder();
        private static bool outputTruncated, stopSent, receiptWritten, creationAttempted, reloadLocked;
        private static double exitObservedAt = -1, stopSentAt;
        private static string runDirectory, runId, outputDirectory, receiptPath, stopReason, metadataHash;
        private static JObject toolchainIdentity;
        private static JObject inputHashes;
        private static string completedPath, completedId;
        private static string completedComparisonPath, firstComparisonPath, secondComparisonPath, historicalSourcePath, historicalSourceHash, analysisMode;
        private static bool batchAnalysis, completedBatch;
        private static JObject suiteSelection;
        private static JArray suiteOutputs;
        private static string suiteSourcePath, suiteDirectory, completedSuitePath;
        private static Stopwatch suiteClock;
        private static int suiteStep;
        private static bool suiteStopRequested, suiteTerminalWritten, suiteAggregating;
        private const int SuiteNodeCount = 21;
        private const int SuiteBudgetSeconds = SuiteNodeCount * 122 + 30;
        private static readonly string[] SuitePolicies = { "persona-efficient", "persona-random-buy", "persona-saver", "persona-spender", "persona-collector", "persona-staff", "persona-active", "persona-relaxed", "persona-explorer", "persona-stress" };
        private static readonly string[] SuiteRunFiles = { "summary.json", "replay-plan.json", "issues.csv", "growth-economy.csv", "growth-economy.json", "minute-timeline.csv", "minute-purchases.csv", "minute-timeline.json", "collection-observed.csv", "collection-observed.json", "persona-observed.csv", "persona-observed.json", "persona-counterfactual.csv", "psychology.csv", "psychology.json", "persona-evaluation.json", "persona-evaluation.csv" };
        public static bool Busy => child != null || suiteSelection != null;
        public static string Status { get; private set; } = "최근 수집 회차를 선택해 분석할 수 있습니다.";

        static AP01QaOfflineAnalysisLauncher()
        {
            EditorApplication.update += Poll;
            AssemblyReloadEvents.beforeAssemblyReload += StopBeforeReload;
            EditorApplication.quitting += StopBeforeReload;
            EditorApplication.wantsToQuit += CanQuit;
        }

        public static bool CanStart(out string id, out string reason)
        {
            id = null;
            if (Busy) { reason = Status; return false; }
            if (!AP01QaPlayerLaunchController.IsQaProject() || AP01QaPlayerLaunchController.Busy)
            { reason = "플레이 실행이 종료되고 수집 기록이 확인된 뒤 분석할 수 있습니다."; return false; }
            string collected = AP01QaPlayerLaunchController.LastCollectionPath;
            string log = AP01QaPlayerLaunchController.LastLogPath;
            if (string.IsNullOrEmpty(collected) || string.IsNullOrEmpty(log))
            { reason = "이번 창에서 수집 검증을 마친 회차가 없습니다."; return false; }
            try
            {
                string run = Path.GetDirectoryName(Path.GetFullPath(collected));
                id = Path.GetFileName(run);
                if (!System.Text.RegularExpressions.Regex.IsMatch(id, "\\A[a-f0-9]{32}\\z") ||
                    !Same(run, Path.Combine(Qa, "QARuns", id)) || !Same(collected, Path.Combine(run, "collected")) ||
                    !Same(log, Path.Combine(run, "player.log")) || !File.Exists(Path.Combine(collected, "collection.json")) ||
                    !File.Exists(Path.Combine(collected, "player-report.json"))) throw new IOException("수집 경로 불일치");
                reason = "최근 수집 검증 회차 " + id + " · 원본 판정 유지"; return true;
            }
            catch (Exception ex) { id = null; reason = "최근 수집 경로를 확인하지 못했습니다. (" + ex.GetType().Name + ")"; return false; }
        }

        public static bool TryStart(out string reason)
        {
            if (!CanStart(out string id, out reason)) return false;
            try
            {
                string tool = VerifiedToolDirectory();
                batchAnalysis = false;
                runId = id; runDirectory = Path.Combine(Qa, "QARuns", id);
                inputHashes = Snapshot(runDirectory);
                var request = ReadJson(Path.Combine(runDirectory, "request.json"));
                var result = ReadJson(Path.Combine(runDirectory, "run-result.json"));
                var report = ReadJson(Path.Combine(runDirectory, "collected", "player-report.json"));
                string metadata = Path.Combine(runDirectory, "collected", "collection.json");
                var collection = ReadJson(metadata); metadataHash = Hash(metadata);
                if ((string)request["runId"] != id || (string)result["runId"] != id || (string)report["runId"] != id ||
                    (string)collection["runId"] != id || !Same((string)collection["sourceLog"], Path.Combine(runDirectory, "player.log")) ||
                    (string)collection["sourceLogSha256"] != (string)inputHashes["playerLog"] ||
                    (string)collection["sourceStatus"] != (string)report["status"]) throw new IOException("최근 수집 회차 또는 원본 로그 불일치");
                return StartOwnedAnalysis(tool, "analyze", Quote(runDirectory), out reason);
            }
            catch (Exception ex)
            {
                Status = reason = "분석 시작 실패 · " + ex.Message;
                PreserveOrReleaseFailedStart();
                return false;
            }
        }

        // A current request can produce a useful partial report even when the
        // Player never wrote its collected report. This is read-only analysis;
        // it does not release reservations or infer current process ownership.
        public static bool TryStartBoundRun(string selectedRunId, string selectedRequestId, out string reason)
        {
            if (Busy || !AP01QaPlayerLaunchController.IsQaProject() || AP01QaPlayerLaunchController.Busy)
            { reason = "실행과 수집이 끝난 뒤 이번 기록을 분석할 수 있습니다."; return false; }
            try
            {
                if (!CanonicalId(selectedRunId) || !CanonicalId(selectedRequestId)) throw new IOException("요청·실행 ID 형식 불일치");
                string intentPath = Path.Combine(Qa, "QARuns", "ui-requests", selectedRequestId + ".json");
                var intent = ReadJson(intentPath);
                if (!AP01SharedUiReservation.MatchesCurrentRequest(intent, selectedRequestId)) throw new IOException("고정 UI 요청 검증 실패");
                string selectedDirectory = Path.Combine(Qa, "QARuns", selectedRunId);
                var request = ReadJson(Path.Combine(selectedDirectory, "request.json"));
                var result = ReadJson(Path.Combine(selectedDirectory, "run-result.json"));
                if ((string)request["runId"] != selectedRunId || (string)request["requestId"] != selectedRequestId ||
                    (string)result["runId"] != selectedRunId || (string)result["requestId"] != selectedRequestId ||
                    string.IsNullOrEmpty((string)result["status"]) || (string)result["status"] == "RUNNING")
                    throw new IOException("이번 고정 요청과 종료 기록의 실행 관계 불일치");
                string tool = VerifiedToolDirectory();
                batchAnalysis = false; runId = selectedRunId; runDirectory = selectedDirectory;
                inputHashes = Snapshot(runDirectory);
                string metadata = Path.Combine(runDirectory, "collected", "collection.json");
                metadataHash = File.Exists(metadata) ? Hash(metadata) : null;
                return StartOwnedAnalysis(tool, "analyze", Quote(runDirectory), out reason);
            }
            catch (Exception ex)
            {
                Status = reason = "이번 기록 분석 시작 실패 · " + ex.Message;
                PreserveOrReleaseFailedStart(); return false;
            }
        }

        // Reanalysis is read-only and does not reuse execution reservations.
        // Only the existing raw request bound to the explicitly selected summary
        // is accepted. Missing archived raw input never falls back to current CSV.
        public static bool TryStartHistoricalSummary(string summaryPath, out string reason)
        {
            if (Busy || AP01QaPlayerLaunchController.Busy || !AP01QaPlayerLaunchController.IsQaProject())
            { reason = "실행·분석 종료 후 저장된 보고서를 재분석할 수 있습니다."; return false; }
            try
            {
                var original = ReadSelectedSummary(summaryPath);
                string id = (string)original["runId"], directory = Path.Combine(Qa, "QARuns", id);
                string request = Path.Combine(directory, "request.json");
                if (!File.Exists(request) || (string)ReadJson(request)["runId"] != id ||
                    (string)original["hashes"]?["request"] != Hash(request))
                    throw new IOException("선택 보고서와 결합된 원 실행 입력이 현재 QARuns에 없습니다. 보고서 열람은 계속 가능합니다.");
                batchAnalysis = false; runId = id; runDirectory = directory; inputHashes = Snapshot(directory);
                foreach (string key in InputKeys)
                    if (original["hashes"]?[key]?.Type == JTokenType.String && (string)original["hashes"][key] != (string)inputHashes[key])
                        throw new IOException("선택한 원 분석 이후 실행 자료가 달라졌습니다: " + key);
                historicalSourcePath = Path.GetFullPath(summaryPath); historicalSourceHash = Hash(historicalSourcePath);
                string metadata = Path.Combine(directory, "collected", "collection.json"); metadataHash = File.Exists(metadata) ? Hash(metadata) : null;
                return StartOwnedAnalysis(VerifiedToolDirectory(), "reanalyze", Quote(directory) + " " + Quote(historicalSourcePath), out reason);
            }
            catch (Exception ex) { Status = reason = "원본 보존 재분석 시작 실패 · " + ex.Message; PreserveOrReleaseFailedStart(); return false; }
        }

        public static bool TryStartGrowthComparison(string firstSummaryPath, string secondSummaryPath, out string reason)
        {
            if (Busy || AP01QaPlayerLaunchController.Busy || !AP01QaPlayerLaunchController.IsQaProject())
            { reason = "실행·분석 종료 후 두 보고서를 비교할 수 있습니다."; return false; }
            try
            {
                var first = ReadSelectedSummary(firstSummaryPath); var second = ReadSelectedSummary(secondSummaryPath);
                if (!(first["growthEconomy"] is JObject) || !(second["growthEconomy"] is JObject)) throw new IOException("구형 요약은 원본 보존 재분석 후 비교하세요.");
                if ((string)first["runId"] == (string)second["runId"]) throw new IOException("서로 다른 실행의 보고서를 선택하세요.");
                firstComparisonPath = Path.GetFullPath(firstSummaryPath); secondComparisonPath = Path.GetFullPath(secondSummaryPath);
                batchAnalysis = false; runId = (string)first["runId"]; runDirectory = null;
                inputHashes = new JObject { ["first"] = Hash(firstComparisonPath), ["second"] = Hash(secondComparisonPath) };
                return StartOwnedAnalysis(VerifiedToolDirectory(), "compare-growth", Quote(firstComparisonPath) + " " + Quote(secondComparisonPath), out reason);
            }
            catch (Exception ex) { Status = reason = "경제·입력 비교 시작 실패 · " + ex.Message; PreserveOrReleaseFailedStart(); return false; }
        }

        private static JObject ReadSelectedSummary(string path)
        {
            string full = Path.GetFullPath(path), root = Path.GetFullPath(Qa).TrimEnd('\\', '/');
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || Path.GetFileName(full) != "summary.json")
                throw new IOException("현재 프로젝트 안의 summary.json을 선택하세요.");
            var value = ReadJson(full);
            if ((int?)value["schemaVersion"] != 1 || (string)value["tool"] != "qa-offline-analysis-v1" || !CanonicalId((string)value["runId"]) ||
                !(value["inputs"] is JObject) || !(value["execution"] is JObject))
                throw new IOException("지원되는 개별 분석 형식이 아닙니다.");
            return value;
        }

        public static bool CanStartBatch(out string id, out string reason)
        {
            id = null;
            if (Busy) { reason = Status; return false; }
            if (!AP01QaPlayerLaunchController.IsQaProject() || AP01QaPlayerLaunchController.Busy)
            { reason = "묶음 실행이 종료된 뒤 기록을 분석할 수 있습니다."; return false; }
            try
            {
                string folder = AP01QaPlayerLaunchController.LastBatchPath;
                if (string.IsNullOrEmpty(folder)) { reason = "이 창에 연결된 묶음 실행 기록이 없습니다."; return false; }
                string name = Path.GetFileName(Path.GetFullPath(folder).TrimEnd('\\', '/'));
                id = name.StartsWith("sequential-", StringComparison.Ordinal) ? name.Substring(11) : null;
                if (!CanonicalId(id) || !Same(folder, Path.Combine(AP01QaProjectPaths.EvidenceRoot, "sequential-" + id)))
                    throw new IOException("묶음 기록 경로 불일치");
                NoReparse(folder);
                foreach (string namePart in new[] { "batch-request.json", "batch-summary.json", "batch-release.json" })
                    if (!File.Exists(Path.Combine(folder, namePart))) throw new IOException("종료·해제 기록 없음");
                var intent = ReadJson(Path.Combine(Qa, "QARuns", "ui-requests", id + ".json"));
                if (!AP01SharedUiReservation.MatchesCurrentRequest(intent, id) || (string)intent["route"] != "SHARED_BATCH_V2")
                    throw new IOException("현재 UI 묶음 요청 아님");
                reason = "이 창의 묶음 요청 " + id + " · 시작 시 종료 영수증과 입력을 다시 검증합니다."; return true;
            }
            catch (Exception ex) { id = null; reason = "묶음 분석 대기 · " + ex.Message; return false; }
        }

        public static bool TryStartBatch(out string reason)
        {
            if (!CanStartBatch(out string id, out reason)) return false;
            try
            {
                string tool = VerifiedToolDirectory();
                batchAnalysis = true; runId = id;
                runDirectory = Path.Combine(AP01QaProjectPaths.EvidenceRoot, "sequential-" + id);
                inputHashes = SnapshotBatch(runDirectory, id); metadataHash = null;
                return StartOwnedAnalysis(tool, "batch", Quote(Path.Combine(runDirectory, "batch-summary.json")) + " " + Quote(Path.Combine(Qa, "QARuns")), out reason);
            }
            catch (Exception ex)
            {
                Status = reason = "묶음 분석 시작 실패 · " + ex.Message;
                PreserveOrReleaseFailedStart(); return false;
            }
        }

        private static string VerifiedToolDirectory()
        {
            AP01QaProjectPaths.VerifyToolchain(true);
            string tool = AP01QaProjectPaths.AnalysisToolRoot;
            if (Hash(Node) != NodeHash) throw new IOException("Node 해시 불일치");
            foreach (var pin in Pins) if (Hash(Path.Combine(tool, pin.Key)) != pin.Value) throw new IOException("분석기 해시 불일치: " + pin.Key);
            return tool;
        }

        private static bool StartOwnedAnalysis(string tool, string mode, string arguments, out string reason, string selectedOutput = null)
        {
            analysisMode = mode;
            if (mode != "reanalyze") historicalSourcePath = historicalSourceHash = null;
            completedComparisonPath = null;
            AP01QaProjectPaths.PrepareOutputs();
            toolchainIdentity = AP01QaProjectPaths.VerifyToolchain(true);
            string evidence = AP01QaProjectPaths.EvidenceRoot; NoReparse(evidence);
            string invocation = Guid.NewGuid().ToString("N");
            outputDirectory = selectedOutput ?? Path.Combine(evidence, (batchAnalysis ? "ui-batch-analysis-" : "ui-analysis-") + runId + "-" + invocation);
            NoReparse(outputDirectory);
            receiptPath = Path.Combine(evidence, "ui-analysis-launch-" + invocation + ".json");
            if (File.Exists(outputDirectory) || Directory.Exists(outputDirectory)) throw new IOException("분석 출력 경로가 이미 있습니다.");
            completedPath = completedId = null; completedBatch = false; stopReason = null; stopSent = receiptWritten = false; exitObservedAt = -1;
            lock (OutputGate) { Stdout.Clear(); Stderr.Clear(); outputTruncated = false; }
            var start = new ProcessStartInfo { FileName = Node, WorkingDirectory = tool, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                Arguments = Quote(Path.Combine(tool, "qa-analyze.js")) + " " + mode + " " + (mode == "aggregate" ? Quote(outputDirectory) + " " + arguments : arguments + " " + Quote(outputDirectory)) };
            start.EnvironmentVariables.Remove("NODE_OPTIONS"); start.EnvironmentVariables.Remove("NODE_PATH");
            if (!reloadLocked) { EditorApplication.LockReloadAssemblies(); reloadLocked = true; }
            creationAttempted = false; child = new Process { StartInfo = start };
            clock = Stopwatch.StartNew();
            creationAttempted = true;
            if (!child.Start()) throw new IOException("분석 프로세스 생성 결과 미확인");
            // Retain the direct original process object/handle until confirmed exit; never reopen a PID.
            var ownedHandle = child.Handle;
            stdoutDrain = Drain(child.StandardOutput, Stdout); stderrDrain = Drain(child.StandardError, Stderr);
            Status = reason = (suiteSelection != null ? "묶음 오류 관측·개별 행동 보고서 " + (suiteStep + 1) + "/21 · " : batchAnalysis ? "묶음 실행 분석 중 · " : "최근 회차 분석 중 · ") + runId + " · 단계당 최대 120초 · 원본 판정 유지";
            return true;
        }

        private static bool CanonicalId(string id) => Guid.TryParseExact(id, "N", out var value) && value != Guid.Empty && value.ToString("N") == id;

        private static JToken OptionalHash(string file)
        {
            NoReparse(file);
            if (Directory.Exists(file)) throw new IOException("입력 파일이 디렉터리입니다.");
            return File.Exists(file) ? (JToken)new JValue(Hash(file)) : JValue.CreateNull();
        }

        private static JObject SnapshotBatch(string folder, string id, bool suiteSingle = false)
        {
            if (!CanonicalId(id) || !Same(folder, Path.Combine(AP01QaProjectPaths.EvidenceRoot, "sequential-" + id))) throw new IOException("묶음 경로 불일치");
            string planPath = Path.Combine(folder, "batch-request.json"), summaryPath = Path.Combine(folder, "batch-summary.json"),
                releasePath = Path.Combine(folder, "batch-release.json"), intentPath = Path.Combine(Qa, "QARuns", "ui-requests", id + ".json");
            var plan = ReadJson(planPath); var summary = ReadJson(summaryPath); var release = ReadJson(releasePath); var intent = ReadJson(intentPath);
            string summaryHash = Hash(summaryPath);
            if (((string)intent["route"] != "SHARED_BATCH_V2" && !(suiteSingle && (string)intent["route"] == "SHARED_SINGLE_V2")) || !AP01SharedUiReservation.MatchesCurrentPlan(plan, intent) ||
                !AP01SharedUiReservation.ReleasedReceiptMatches(summary, release, id, summaryHash) ||
                !(plan["steps"] is JArray steps) || !(summary["runs"] is JArray rows) ||
                summary["requestedRuns"]?.Type != JTokenType.Integer || (int)summary["requestedRuns"] != steps.Count ||
                summary["recordedRuns"]?.Type != JTokenType.Integer || (int)summary["recordedRuns"] != rows.Count || rows.Count > steps.Count ||
                !new[] { "COMPLETE", "INCOMPLETE", "STOPPED", "STOPPED_AFTER_CURRENT" }.Contains((string)summary["status"]))
                throw new IOException("UI 묶음 계획·종료 결과·기록된 해제 영수증 불일치");
            var inputs = new JArray();
            for (int i = 0; i < rows.Count; i++)
            {
                string run = (string)steps[i]["runId"];
                if (!(rows[i] is JObject row) || (string)row["runId"] != run) throw new IOException("묶음 회차 순서 불일치");
                string directory = Path.Combine(Qa, "QARuns", run), requestPath = Path.Combine(directory, "request.json");
                var hashes = new JObject { ["request"] = OptionalHash(requestPath), ["result"] = OptionalHash(Path.Combine(directory, "run-result.json")),
                    ["job"] = OptionalHash(Path.Combine(directory, "job-drain-observation.json")), ["memory"] = OptionalHash(Path.Combine(directory, "owned-process-memory-v1.jsonl")) };
                if (File.Exists(requestPath))
                {
                    var expected = (JObject)steps[i].DeepClone(); expected["logPath"] = Path.Combine(directory, "player.log");
                    if (!JToken.DeepEquals(ReadJson(requestPath), expected)) throw new IOException("회차 원본 요청이 고정 계획과 다릅니다.");
                }
                string resultPath = Path.Combine(directory, "run-result.json");
                if (File.Exists(resultPath) && (string)ReadJson(resultPath)["runId"] != run) throw new IOException("회차 결과 ID 불일치");
                string memoryPath = Path.Combine(directory, "owned-process-memory-v1.jsonl");
                var analyzerHashes = (JObject)hashes.DeepClone();
                if (File.Exists(memoryPath) && new FileInfo(memoryPath).Length > 8 * 1024 * 1024) analyzerHashes["memory"] = JValue.CreateNull();
                inputs.Add(new JObject { ["runId"] = run, ["hashes"] = hashes, ["analyzerHashes"] = analyzerHashes,
                    ["reportInputs"] = File.Exists(requestPath) ? (JToken)Snapshot(directory) : JValue.CreateNull() });
            }
            // This is historical evidence validation only. It never releases or claims current occupancy.
            return new JObject { ["batchId"] = id, ["plan"] = Hash(planPath), ["summary"] = summaryHash,
                ["release"] = Hash(releasePath), ["intent"] = Hash(intentPath), ["requestedRuns"] = steps.Count,
                ["recordedRuns"] = rows.Count, ["status"] = summary["status"].DeepClone(), ["runs"] = inputs };
        }

        private static void ValidateBatchOutput(JObject summary, JObject snapshot)
        {
            if ((int?)summary["schemaVersion"] != 1 || (string)summary["tool"] != "qa-batch-observation-v1" ||
                (string)summary["batchHash"] != (string)snapshot["summary"] ||
                !JToken.DeepEquals(summary["requestedRuns"], snapshot["requestedRuns"]) || !JToken.DeepEquals(summary["recordedRuns"], snapshot["recordedRuns"]) ||
                !JToken.DeepEquals(summary["status"], snapshot["status"]) || (int?)summary["unrecordedRuns"] != (int)snapshot["requestedRuns"] - (int)snapshot["recordedRuns"] ||
                !(summary["rows"] is JArray rows) || !(snapshot["runs"] is JArray inputs) || rows.Count != inputs.Count)
                throw new IOException("묶음 분석 결과의 입력 또는 개수 불일치");
            for (int i = 0; i < rows.Count; i++)
                if ((string)rows[i]["runId"] != (string)inputs[i]["runId"] || !JToken.DeepEquals(rows[i]["hashes"], inputs[i]["analyzerHashes"]))
                    throw new IOException("묶음 분석 회차 또는 입력 해시 불일치");
            if (summary["executionReports"] is JArray reports)
            {
                if (reports.Count != inputs.Count) throw new IOException("묶음 상세 보고서 개수 불일치");
                for (int i = 0; i < reports.Count; i++)
                {
                    if ((string)reports[i]["runId"] != (string)inputs[i]["runId"]) throw new IOException("묶음 상세 보고서 실행 ID 불일치");
                    if (reports[i]["overview"] is JObject overview &&
                        ((string)overview["runId"] != (string)inputs[i]["runId"] ||
                        !JToken.DeepEquals(overview["sourceHashes"], inputs[i]["reportInputs"])))
                        throw new IOException("묶음 상세 보고서 입력 해시 불일치");
                }
            }
        }

        public static bool TryStartSuite(string resultPath, out string reason)
        {
            if (Busy || !AP01QaPlayerLaunchController.IsQaProject() || AP01QaPlayerLaunchController.Busy)
            { reason = "실행과 다른 기록 분석이 끝난 뒤 완료한 성향 묶음을 선택하세요."; return false; }
            try
            {
                suiteDirectory = null; suiteTerminalWritten = suiteStopRequested = suiteAggregating = false;
                suiteClock = Stopwatch.StartNew();
                completedSuitePath = null; suiteSourcePath = Path.GetFullPath(resultPath);
                var selected = SnapshotSuite(suiteSourcePath);
                string folder = Path.Combine(AP01QaProjectPaths.EvidenceRoot, "ui-persona-suite-analysis-" + (string)selected["smokeId"] + "-" + Guid.NewGuid().ToString("N"));
                NoReparse(folder);
                if (File.Exists(folder) || Directory.Exists(folder)) throw new IOException("분석 출력이 이미 있습니다.");
                Directory.CreateDirectory(folder); suiteDirectory = folder; suiteSelection = selected;
                WriteNewJson(Path.Combine(folder, "source-selection.json"), selected);
                suiteOutputs = new JArray(); suiteStep = 0;
                StartNextSuiteStep(); reason = Status; return child != null;
            }
            catch (Exception ex)
            {
                Status = reason = "성향 묶음 분석 시작 실패 · " + ex.Message;
                PreserveOrReleaseFailedStart(); FailSuite(Status); return false;
            }
        }

        public static void RequestAnalysisStop()
        {
            RequestStop("USER_ANALYSIS_STOP");
            if (child == null && suiteSelection != null) FailSuite("USER_ANALYSIS_STOP");
        }

        public static bool TryTakeCompletedSuite(out string path)
        { path = completedSuitePath; completedSuitePath = null; return path != null; }

        private static JObject SnapshotSuite(string resultPath)
        {
            string folder = Path.GetDirectoryName(Path.GetFullPath(resultPath)), id = Path.GetFileName(folder);
            if (!CanonicalId(id) || !Same(resultPath, Path.Combine(Qa, "QASmokeRuns", id, "result.json"))) throw new IOException("명시한 성향 묶음 result.json 경로가 아닙니다.");
            var result = ReadJson(resultPath); var started = ReadJson(Path.Combine(folder, "started.json"));
            string kind = (string)result["case"], build = (string)result["buildId"];
            int seconds = kind == "persona-suite10" ? 60 : kind == "persona-suite10-600" ? 600 : 0;
            var policies = new JArray(SuitePolicies);
            if (seconds == 0 || !CanonicalId(build) || (string)result["smokeId"] != id || (string)result["status"] != "PASS_SCOPED" ||
                (string)result["executionManager"] != "development-v4" || (bool?)result["sourceVerdictsPromoted"] != false ||
                (int?)result["separateRequestCount"] != 10 || (int?)result["verifiedSeparateRequests"] != 10 ||
                !JToken.DeepEquals(result["personaPolicies"], policies) || !(result["verifiedRequests"] is JArray verified) || verified.Count != 10 ||
                (string)started["smokeId"] != id || (string)started["case"] != kind || (string)started["buildId"] != build ||
                (int?)started["seconds"] != seconds || (int?)started["runCount"] != 1 || (int?)started["separateRequestCount"] != 10 ||
                (string)started["executionManager"] != "development-v4" || !JToken.DeepEquals(started["personaPolicies"], policies))
                throw new IOException("완료한 정확한 10성향 PASS_SCOPED 묶음이 아닙니다.");
            var entries = new JArray(); var requests = new HashSet<string>(StringComparer.Ordinal); var runs = new HashSet<string>(StringComparer.Ordinal);
            var identities = new HashSet<string>(StringComparer.Ordinal); string buildHash = null, manifestHash = null;
            for (int i = 0; i < 10; i++)
            {
                string verifiedPath = Path.Combine(folder, "verified-request-" + i + ".json");
                var entry = ReadJson(verifiedPath);
                if (!JToken.DeepEquals(entry, verified[i]) || (int?)entry["suiteIndex"] != i || (string)entry["policyId"] != SuitePolicies[i] ||
                    (string)entry["status"] != "COMPLETE" || (bool?)entry["sourceVerdictsPromoted"] != false)
                    throw new IOException("검증 회차 파일과 묶음 참조가 다릅니다.");
                string requestId = (string)entry["requestId"], batch = Path.Combine(AP01QaProjectPaths.EvidenceRoot, "sequential-" + requestId);
                if (!CanonicalId(requestId) || !requests.Add(requestId) || !Same((string)entry["batchPath"], batch) ||
                    !Same((string)entry["summaryPath"], Path.Combine(batch, "batch-summary.json")) ||
                    (string)entry["summarySha256"] != Hash(Path.Combine(batch, "batch-summary.json"))) throw new IOException("묶음 요청 출처가 다르거나 중복입니다.");
                var batchInputs = SnapshotBatch(batch, requestId, true);
                var intent = ReadJson(Path.Combine(Qa, "QARuns", "ui-requests", requestId + ".json"));
                var plan = ReadJson(Path.Combine(batch, "batch-request.json")); var summary = ReadJson(Path.Combine(batch, "batch-summary.json"));
                if ((string)intent["route"] != "SHARED_SINGLE_V2" || (int?)intent["runCount"] != 1 || (int?)intent["seconds"] != seconds ||
                    (string)intent["buildId"] != build || (string)intent["policyId"] != SuitePolicies[i] || (string)intent["goalId"] != "TABLE01_02" ||
                    (int?)intent["seed"] != 20261215 || (string)intent["seedMode"] != "fixed" || (string)intent["tutorialMode"] != "skip" ||
                    (int?)intent["loadSlot"] != 0 || (int?)intent["saveSlot"] != 0 || (string)summary["status"] != "COMPLETE" ||
                    (int?)summary["recordedRuns"] != 1 || (int?)summary["requestedRuns"] != 1)
                    throw new IOException("성향 묶음의 빌드·조건·단일 요청이 섞였습니다.");
                if (i == 0) { buildHash = (string)intent["buildHash"]; manifestHash = (string)intent["manifestHash"]; }
                if ((string)intent["buildHash"] != buildHash || (string)intent["manifestHash"] != manifestHash) throw new IOException("성향 묶음의 실제 빌드 hash가 다릅니다.");
                var step = (JObject)plan["steps"][0]; var row = (JObject)summary["runs"][0]; string run = (string)step["runId"];
                if (!runs.Add(run) || (string)row["status"] != "COMPLETE" || !(entry["runs"] is JArray entryRuns) || entryRuns.Count != 1 ||
                    (string)entryRuns[0]["runId"] != run) throw new IOException("성향 회차가 중복이거나 미완료입니다.");
                string runFolder = Path.Combine(Qa, "QARuns", run), reportPath = Path.Combine(runFolder, "collected", "player-report.json"), log = Path.Combine(runFolder, "player.log");
                var report = ReadJson(reportPath); var collection = ReadJson(Path.Combine(runFolder, "collected", "collection.json"));
                var runInputs = Snapshot(runFolder);
                if ((string)report["runId"] != run || (string)report["status"] != "INCONCLUSIVE" || (string)report["end"] != "Complete" || (string)report["runnerEnd"] != "Complete" ||
                    (bool?)report["cleanupConfirmed"] != true || (int?)report["seed"] != 20261215 || (double?)report["durationSeconds"] != seconds ||
                    (string)report["policyId"] != SuitePolicies[i] || (string)report["goalId"] != "TABLE01_02" || (string)report["buildHashSupplied"] != buildHash ||
                    (string)report["contentHashSupplied"] != manifestHash || (bool?)report["buildManifestMatchedAtStartup"] != true ||
                    (string)report["slotLoadStatus"] != "NOT_REQUESTED" || (string)report["slotSaveStatus"] != "NOT_REQUESTED" ||
                    (string)row["sourceStatus"] != "INCONCLUSIVE" || !Same((string)row["collectionPath"], reportPath) ||
                    (string)collection["runId"] != run || (string)collection["sourceStatus"] != "INCONCLUSIVE" || !Same((string)collection["sourceLog"], log) ||
                    (string)collection["sourceLogSha256"] != (string)runInputs["playerLog"] ||
                    !AP01QaPlayerLaunchController.CollectedMatchesUniqueLogReport(log, reportPath, (string)runInputs["playerLog"], report) ||
                    !Same((string)entryRuns[0]["reportPath"], reportPath) || !Same((string)entryRuns[0]["log"], log) ||
                    (string)entryRuns[0]["sourceVerdict"] != "INCONCLUSIVE" || (bool?)entryRuns[0]["cleanupConfirmed"] != true)
                    throw new IOException("회차의 원본 보고서·고정 조건·수집 로그가 다릅니다.");
                {
                    var token = report["decisions"]?["lastPlaySeconds"];
                    double time = token != null && (token.Type == JTokenType.Integer || token.Type == JTokenType.Float) ? (double)token : double.NaN;
                    if (double.IsNaN(time) || double.IsInfinity(time) || time < seconds) throw new IOException("요청한 실제 관측 시간 도달 근거가 없습니다.");
                }
                var physical = entry["physicalRelease"] as JObject;
                string resultFile = Path.Combine(runFolder, "run-result.json"), releaseFile = Path.Combine(runFolder, "reservation-release.json"),
                    supervisorFile = Path.Combine(Qa, "QARuns", "ui-requests", "supervisors", requestId, "supervisor-result.json");
                var durable = ReadJson(resultFile); var release = ReadJson(releaseFile); var supervisor = ReadJson(supervisorFile); var exit = durable["processExitEvidence"] as JObject;
                if (physical == null || (string)physical["runId"] != run || !Same((string)physical["resultPath"], resultFile) || (string)physical["resultSha256"] != Hash(resultFile) ||
                    !Same((string)physical["runReleasePath"], releaseFile) || (string)physical["runReleaseSha256"] != Hash(releaseFile) ||
                    !Same((string)physical["supervisorPath"], supervisorFile) || (string)physical["supervisorSha256"] != Hash(supervisorFile) ||
                    (bool?)physical["ownedJobEmptyObserved"] != true || (string)physical["terminationCause"] != "NORMAL_COMPLETION_OBSERVED" ||
                    !JToken.DeepEquals(durable, row) || (string)durable["requestId"] != requestId || (string)durable["status"] != "COMPLETE" ||
                    (string)durable["occupancyState"] != "RELEASE_CONFIRMED" || (string)durable["internalCleanup"] != "CONFIRMED" ||
                    (bool?)durable["ownedJobEmptyObserved"] != true || (bool?)durable["ownedChildDisposed"] != true ||
                    (bool?)durable["creationAttempted"] != true || (string)durable["creationState"] != "CREATED" || (bool?)durable["forceTerminationRequested"] != false ||
                    (int?)durable["exitCode"] != 0 || ((int?)durable["pid"] ?? 0) <= 0 || exit == null || (int?)exit["schemaVersion"] != 2 ||
                    (string)exit["source"] != "CREATION_OWNED_EXIT_OBSERVATION" || (string)exit["runId"] != run || (bool?)exit["exitConfirmed"] != true ||
                    (int?)exit["exitCode"] != 0 || (int?)exit["pid"] != (int?)durable["pid"] || ((long?)exit["startUtcTicks"] ?? 0) <= 0 || (string)exit["exeSha256"] != buildHash ||
                    (string)physical["startUtcTicks"] != (string)exit["startUtcTicks"] || (int?)physical["pid"] != (int?)durable["pid"] ||
                    (int?)release["schemaVersion"] != 2 || (string)release["runId"] != run || (string)release["status"] != "RELEASED" ||
                    (int?)release["pid"] != (int?)durable["pid"] || (string)release["resultSha256"] != Hash(resultFile) ||
                    !identities.Add((string)durable["pid"] + ":" + (string)exit["startUtcTicks"]) ||
                    (string)supervisor["batchId"] != requestId || (string)supervisor["requestId"] != requestId ||
                    (string)supervisor["occupancyState"] != "RELEASE_CONFIRMED" || (bool?)supervisor["reservationReleaseConfirmed"] != true ||
                    (string)supervisor["reservationReleaseState"] != "WORKER_RELEASE_CONFIRMED" || (bool?)supervisor["creationCoverageComplete"] != true ||
                    (bool?)supervisor["managerExitEvidence"]?["exitConfirmed"] != true || (int?)supervisor["managerExitEvidence"]?["exitCode"] != 0 ||
                    (bool?)supervisor["managerDeathTest"]?["armed"] != false || !(supervisor["groups"] is JArray groups) || groups.Count != 1 ||
                    (string)groups[0]["runId"] != run || (bool?)groups[0]["emptyConfirmed"] != true || (bool?)groups[0]["released"] != true)
                    throw new IOException("검증 파일의 원본 종료·해제 source hash graph가 다릅니다.");
                entries.Add(new JObject { ["index"] = i, ["policyId"] = SuitePolicies[i], ["requestId"] = requestId, ["runId"] = run,
                    ["verifiedRequestSha256"] = Hash(verifiedPath), ["batchInputs"] = batchInputs, ["runInputs"] = runInputs,
                    ["collectionSha256"] = Hash(Path.Combine(runFolder, "collected", "collection.json")), ["runReleaseSha256"] = Hash(releaseFile), ["supervisorSha256"] = Hash(supervisorFile) });
            }
            if ((string)result["requestId"] != (string)entries[9]["requestId"] || !Same((string)result["batchPath"], Path.Combine(AP01QaProjectPaths.EvidenceRoot, "sequential-" + (string)entries[9]["requestId"])))
                throw new IOException("최종 회차 참조가 10번째 검증 회차와 다릅니다.");
            return new JObject { ["smokeId"] = id, ["buildId"] = build, ["case"] = kind, ["seconds"] = seconds,
                ["resultSha256"] = Hash(resultPath), ["startedSha256"] = Hash(Path.Combine(folder, "started.json")), ["entries"] = entries };
        }

        private static void StartNextSuiteStep()
        {
            if (suiteStopRequested || suiteClock.Elapsed.TotalSeconds >= SuiteBudgetSeconds) { FailSuite("SUITE_STOP_OR_TOTAL_BUDGET"); return; }
            if (!JToken.DeepEquals(SnapshotSuite(suiteSourcePath), suiteSelection)) throw new IOException("분석 단계 사이 성향 묶음 원본 변경");
            string tool = VerifiedToolDirectory(), mode, arguments, selectedOutput;
            suiteAggregating = suiteStep == 20;
            if (suiteAggregating)
            {
                batchAnalysis = false; runId = (string)suiteSelection["smokeId"]; runDirectory = suiteDirectory; metadataHash = null;
                inputHashes = SnapshotSuiteSummaries(); mode = "aggregate";
                arguments = string.Join(" ", Enumerable.Range(0, 10).Select(i => Quote(Path.Combine(suiteDirectory, "run-" + i, "summary.json"))));
                selectedOutput = Path.Combine(suiteDirectory, "aggregate");
            }
            else
            {
                int i = suiteStep / 2; var entry = suiteSelection["entries"][i]; batchAnalysis = suiteStep % 2 == 1;
                runId = (string)entry[batchAnalysis ? "requestId" : "runId"];
                runDirectory = batchAnalysis ? Path.Combine(AP01QaProjectPaths.EvidenceRoot, "sequential-" + runId) : Path.Combine(Qa, "QARuns", runId);
                inputHashes = batchAnalysis ? SnapshotBatch(runDirectory, runId, true) : Snapshot(runDirectory);
                metadataHash = batchAnalysis ? null : Hash(Path.Combine(runDirectory, "collected", "collection.json"));
                mode = batchAnalysis ? "batch" : "analyze";
                arguments = batchAnalysis ? Quote(Path.Combine(runDirectory, "batch-summary.json")) + " " + Quote(Path.Combine(Qa, "QARuns")) : Quote(runDirectory);
                selectedOutput = Path.Combine(suiteDirectory, (batchAnalysis ? "request-" : "run-") + i);
            }
            if (suiteStopRequested || suiteClock.Elapsed.TotalSeconds >= SuiteBudgetSeconds) { FailSuite("SUITE_STOP_OR_TOTAL_BUDGET"); return; }
            StartOwnedAnalysis(tool, mode, arguments, out string ignored, selectedOutput);
        }

        private static JObject SnapshotSuiteSummaries()
        {
            var hashes = new JArray();
            for (int i = 0; i < 10; i++) hashes.Add(Hash(Path.Combine(suiteDirectory, "run-" + i, "summary.json")));
            return new JObject { ["summaries"] = hashes };
        }

        private static void CompleteSuiteStep(string metadata, string receipt)
        {
            if (suiteStopRequested || suiteClock.Elapsed.TotalSeconds >= SuiteBudgetSeconds) { FailSuite("SUITE_STOP_OR_TOTAL_BUDGET"); return; }
            if (!JToken.DeepEquals(SnapshotSuite(suiteSourcePath), suiteSelection)) throw new IOException("분석 중 성향 묶음 원본 변경");
            if (suiteStopRequested || suiteClock.Elapsed.TotalSeconds >= SuiteBudgetSeconds) { FailSuite("SUITE_STOP_OR_TOTAL_BUDGET"); return; }
            suiteOutputs.Add(new JObject { ["step"] = suiteStep, ["metadataSha256"] = Hash(metadata), ["receiptPath"] = receipt, ["receiptSha256"] = Hash(receipt) });
            suiteStep++;
            if (suiteStep < SuiteNodeCount) { StartNextSuiteStep(); return; }
            var files = new JArray();
            foreach (string relative in SuiteDataFiles(true)) files.Add(new JObject { ["path"] = relative, ["sha256"] = Hash(Path.Combine(suiteDirectory, relative)) });
            var model = new JObject { ["schemaVersion"] = 1, ["tool"] = "qa-ui-persona-suite-analysis-v1", ["source"] = "EXPLICIT_PASS_SCOPED_SUITE",
                ["status"] = "COMPLETE", ["smokeId"] = suiteSelection["smokeId"], ["buildId"] = suiteSelection["buildId"], ["case"] = suiteSelection["case"],
                ["seconds"] = suiteSelection["seconds"], ["members"] = suiteSelection["entries"], ["steps"] = suiteOutputs, ["outputFiles"] = files,
                ["sourceVerdictsPromoted"] = false, ["perNodeBudgetSeconds"] = 120, ["totalBudgetSeconds"] = SuiteBudgetSeconds,
                ["assessmentSchemaVersion"] = 1,
                ["scope"] = "묶음 오류 관측·개별 행동 보고서. 행동 접수는 완료가 아니며 실제 사람의 감정·동일 조건 성능 우열·인과를 확정하지 않습니다." };
            if (suiteStopRequested || suiteClock.Elapsed.TotalSeconds >= SuiteBudgetSeconds) { FailSuite("SUITE_STOP_OR_TOTAL_BUDGET"); return; }
            string path = Path.Combine(suiteDirectory, "suite-analysis.json"); WriteNewJson(path, model); ReadCompletedSuite(path);
            completedSuitePath = path; suiteTerminalWritten = true; ClearSuite(); Status = "묶음 오류 관측·개별 행동 보고서 완료 · 원본 판정 유지";
        }

        private static IEnumerable<string> SuiteDataFiles(bool includeEvaluation = false)
        {
            yield return "source-selection.json";
            for (int i = 0; i < 10; i++)
            {
                foreach (string file in SuiteRunFiles)
                    if (includeEvaluation || (file != "persona-evaluation.json" && file != "persona-evaluation.csv")) yield return "run-" + i + "/" + file;
                yield return "request-" + i + "/batch-observation.json"; yield return "request-" + i + "/batch-observation.csv";
            }
            yield return "aggregate/aggregate.json"; yield return "aggregate/issues.csv";
        }

        internal static JObject ReadCompletedSuite(string path)
        {
            string root = Path.GetFullPath(Workspace).TrimEnd('\\', '/'), full = Path.GetFullPath(path), folder = Path.GetDirectoryName(full);
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || Path.GetFileName(full) != "suite-analysis.json") throw new IOException("성향 묶음 분석 경로 불일치");
            var model = ReadJson(full);
            if ((int?)model["schemaVersion"] != 1 || (string)model["tool"] != "qa-ui-persona-suite-analysis-v1" || (string)model["status"] != "COMPLETE" ||
                (string)model["source"] != "EXPLICIT_PASS_SCOPED_SUITE" || (bool?)model["sourceVerdictsPromoted"] != false || !CanonicalId((string)model["smokeId"]) ||
                !CanonicalId((string)model["buildId"]) || !(model["members"] is JArray members) || members.Count != 10 || !(model["steps"] is JArray steps) || steps.Count != 21 ||
                !(((string)model["case"] == "persona-suite10" && (int?)model["seconds"] == 60) || ((string)model["case"] == "persona-suite10-600" && (int?)model["seconds"] == 600)) ||
                (int?)model["perNodeBudgetSeconds"] != 120 || (int?)model["totalBudgetSeconds"] != SuiteBudgetSeconds ||
                !(model["outputFiles"] is JArray files)) throw new IOException("완료한 성향 묶음 분석 형식이 아닙니다.");
            var expected = new HashSet<string>(SuiteDataFiles((int?)model["assessmentSchemaVersion"] == 1), StringComparer.Ordinal); var seenRuns = new HashSet<string>(StringComparer.Ordinal); var seenRequests = new HashSet<string>(StringComparer.Ordinal);
            foreach (var file in files)
            {
                string relative = (string)file["path"];
                if (relative == null || !expected.Remove(relative) || (string)file["sha256"] != Hash(Path.Combine(folder, relative))) throw new IOException("성향 묶음 출력 파일 hash 불일치");
            }
            if (expected.Count != 0) throw new IOException("성향 묶음 CSV·JSON 출력 누락");
            var selection = ReadJson(Path.Combine(folder, "source-selection.json"));
            foreach (string field in new[] { "smokeId", "buildId", "case", "seconds" })
                if (!JToken.DeepEquals(model[field], selection[field])) throw new IOException("성향 묶음 분석의 선택 출처 불일치");
            if (!JToken.DeepEquals(members, selection["entries"])) throw new IOException("성향 묶음 분석의 회차 출처 불일치");
            for (int i = 0; i < 10; i++)
            {
                if ((int?)members[i]["index"] != i || (string)members[i]["policyId"] != SuitePolicies[i] || !CanonicalId((string)members[i]["runId"]) ||
                    !CanonicalId((string)members[i]["requestId"]) || !seenRuns.Add((string)members[i]["runId"]) || !seenRequests.Add((string)members[i]["requestId"]))
                    throw new IOException("성향 묶음 출력 회차 중복 또는 순서 불일치");
                var single = ReadJson(Path.Combine(folder, "run-" + i, "summary.json"));
                if ((string)single["runId"] != (string)members[i]["runId"] || (string)single["tool"] != "qa-offline-analysis-v1" ||
                    (string)single["source"] != "EXISTING_QA_RECORDS" || !JToken.DeepEquals(single["hashes"], members[i]["runInputs"])) throw new IOException("개별 분석의 원본 입력 출처 불일치");
                ValidateBatchOutput(ReadJson(Path.Combine(folder, "request-" + i, "batch-observation.json")), (JObject)members[i]["batchInputs"]);
            }
            var aggregate = ReadJson(Path.Combine(folder, "aggregate", "aggregate.json"));
            if ((string)aggregate["source"] != "EXPLICIT_OFFLINE_SUMMARIES" || (int?)aggregate["runs"] != 10 || !(aggregate["issueStatistics"] is JObject)) throw new IOException("묶음 오류 관측 출처 불일치");
            return model;
        }

        private static void FailSuite(string reason)
        {
            if (suiteSelection == null) return;
            suiteStopRequested = true;
            if (!suiteTerminalWritten && suiteDirectory != null)
                try { WriteNewJson(Path.Combine(suiteDirectory, "suite-failure.json"), new JObject { ["status"] = "FAILED_PARTIAL_PRESERVED", ["reason"] = reason,
                    ["completedSteps"] = suiteStep, ["steps"] = suiteOutputs ?? new JArray(), ["sourceVerdictsPromoted"] = false }); suiteTerminalWritten = true; } catch { }
            Status = "성향 묶음 분석 중단·실패 · 다음 단계 없음 · 부분 출력 보존";
            if (child == null) ClearSuite(); else RequestStop("SUITE_FAILURE");
        }

        private static void ClearSuite()
        { suiteSelection = null; suiteAggregating = false; suiteClock?.Stop(); UnlockReload(); }

        private static void WriteNewJson(string path, JObject value)
        {
            NoReparse(path);
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var writer = new StreamWriter(file, new UTF8Encoding(false))) writer.Write(value.ToString());
        }

        private static async Task Drain(StreamReader reader, StringBuilder target)
        {
            var buffer = new char[4096];
            for (int read; (read = await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) != 0; )
                lock (OutputGate)
                {
                    int keep = Math.Min(read, 65536 - target.Length);
                    if (keep > 0) target.Append(buffer, 0, keep);
                    if (keep < read) outputTruncated = true;
                }
        }

        private static void Poll()
        {
            if (child == null) return;
            try
            {
                if (suiteSelection != null && suiteClock.Elapsed.TotalSeconds >= SuiteBudgetSeconds) RequestStop("SUITE_TOTAL_BUDGET");
                if (!child.HasExited)
                {
                    if (!stopSent && clock.Elapsed.TotalSeconds >= 120) RequestStop("TIMEOUT_120_SECONDS");
                    if (stopSent && clock.Elapsed.TotalSeconds - stopSentAt >= 2 && !receiptWritten)
                    { Status = "분석 종료 미확인 · 새 분석 차단 · 부분 출력 보존"; WriteReceipt(false, null, Status); }
                    return;
                }
                if (exitObservedAt < 0) exitObservedAt = clock.Elapsed.TotalSeconds;
                bool drained = stdoutDrain != null && stderrDrain != null && stdoutDrain.IsCompleted && stderrDrain.IsCompleted;
                if (!drained && clock.Elapsed.TotalSeconds - exitObservedAt < 2) return;
                int exit = child.ExitCode;
                if (stopSent || exit != 0 || !drained || stdoutDrain.IsFaulted || stderrDrain.IsFaulted)
                    throw new IOException("분석 미완료 · " + (stopReason ?? "EXIT_OR_DRAIN_FAILURE") + " · exit " + exit);
                string summaryPath = Path.Combine(outputDirectory, analysisMode == "compare-growth" ? "growth-comparison.json" : suiteAggregating ? "aggregate.json" : batchAnalysis ? "batch-observation.json" : "summary.json");
                var summary = ReadJson(summaryPath);
                if (analysisMode == "compare-growth")
                {
                    if ((int?)summary["schemaVersion"] != 1 || !(summary["conditions"] is JArray) || !(summary["fields"] is JArray) ||
                        (string)summary["firstRunId"] != (string)ReadSelectedSummary(firstComparisonPath)["runId"] ||
                        (string)summary["secondRunId"] != (string)ReadSelectedSummary(secondComparisonPath)["runId"] ||
                        (string)inputHashes["first"] != Hash(firstComparisonPath) || (string)inputHashes["second"] != Hash(secondComparisonPath))
                        throw new IOException("선택한 두 분석과 비교 결과의 출처 불일치");
                    completedComparisonPath = summaryPath; Status = "경제·입력 비교 완료 · 조건 차이와 단순 수치 대조 · 원인·우열 판정 아님";
                    WriteReceipt(true, exit, Status); DisposeExited(); return;
                }
                if (analysisMode == "reanalyze" && (Hash(historicalSourcePath) != historicalSourceHash ||
                    (string)summary["analysisProvenance"]?["originalAnalysisSha256"] != historicalSourceHash))
                    throw new IOException("재분석 중 원 분석이 변경됐거나 연결 근거가 없습니다.");
                if (suiteAggregating)
                {
                    if ((int?)summary["schemaVersion"] != 1 || (string)summary["source"] != "EXPLICIT_OFFLINE_SUMMARIES" || (int?)summary["runs"] != 10 || !(summary["issueStatistics"] is JObject) ||
                        !JToken.DeepEquals(SnapshotSuiteSummaries(), inputHashes)) throw new IOException("묶음 오류 통계 또는 요약 입력 불일치");
                }
                else if (batchAnalysis)
                {
                    ValidateBatchOutput(summary, inputHashes);
                    if (!JToken.DeepEquals(SnapshotBatch(runDirectory, runId, suiteSelection != null), inputHashes)) throw new IOException("분석 중 묶음 입력 변경");
                }
                else if ((int?)summary["schemaVersion"] != 1 || (string)summary["tool"] != "qa-offline-analysis-v1" ||
                    (string)summary["source"] != "EXISTING_QA_RECORDS" || (string)summary["runId"] != runId ||
                    !JToken.DeepEquals(summary["hashes"], inputHashes) || !JToken.DeepEquals(Snapshot(runDirectory), inputHashes) ||
                    !OptionalMetadataMatches())
                    throw new IOException("분석 결과의 회차 또는 입력 파일 해시 불일치");
                if (suiteSelection != null)
                {
                    WriteReceipt(true, exit, Status);
                    if (!receiptWritten) throw new IOException("소유 분석 종료 영수증 미저장");
                    string stepReceipt = receiptPath;
                    DisposeExited(); CompleteSuiteStep(summaryPath, stepReceipt); return;
                }
                completedPath = summaryPath; completedId = runId; completedBatch = batchAnalysis;
                Status = (batchAnalysis ? "묶음 분석 완료 · " : "분석 완료 · ") + runId + " · 원본 실행 판정 유지";
                WriteReceipt(true, exit, Status);
                DisposeExited();
            }
            catch (Exception ex)
            {
                Status = "분석 실패 · 부분 출력 보존 · " + ex.Message;
                WriteReceipt(false, SafeExit(), Status);
                if (SafeExit().HasValue) DisposeExited(); else RequestStop("OBSERVATION_FAILURE");
                if (suiteSelection != null) FailSuite(Status);
            }
        }

        public static bool TryTakeCompleted(out string path, out string id, out JObject hashes)
        {
            if (completedBatch) { path = id = null; hashes = null; return false; }
            path = completedPath; id = completedId; hashes = path == null ? null : (JObject)inputHashes.DeepClone();
            completedPath = completedId = null; return path != null;
        }

        public static bool TryTakeCompletedGrowthComparison(out string path)
        { path = completedComparisonPath; completedComparisonPath = null; return path != null; }

        private static bool OptionalMetadataMatches()
        {
            string file = Path.Combine(runDirectory, "collected", "collection.json");
            return metadataHash == null ? !File.Exists(file) : File.Exists(file) && Hash(file) == metadataHash;
        }

        public static bool TryTakeCompletedBatch(out string path, out string id, out JObject hashes)
        {
            if (!completedBatch) { path = id = null; hashes = null; return false; }
            path = completedPath; id = completedId; hashes = path == null ? null : (JObject)inputHashes.DeepClone();
            completedPath = completedId = null; completedBatch = false; return path != null;
        }

        private static void RequestStop(string reason)
        {
            if (suiteSelection != null) suiteStopRequested = true;
            if (child == null || stopSent) return;
            stopSent = true; stopReason = reason; stopSentAt = clock == null ? 0 : clock.Elapsed.TotalSeconds;
            try { if (!child.HasExited) child.Kill(); } catch { /* Direct exit remains unconfirmed; keep this handle and block another launch. */ }
        }
        private static int? SafeExit() { try { return child != null && child.HasExited ? (int?)child.ExitCode : null; } catch { return null; } }
        private static void PreserveOrReleaseFailedStart()
        {
            // Once Start is called, an exception/false return is not proof that native creation never occurred.
            if (child != null && creationAttempted) { RequestStop("START_FAILURE"); return; }
            child?.Dispose(); child = null; clock?.Stop(); UnlockReload();
        }
        private static void UnlockReload()
        {
            if (!reloadLocked || suiteSelection != null) return;
            EditorApplication.UnlockReloadAssemblies(); reloadLocked = false;
        }
        private static void DisposeExited()
        {
            if (!SafeExit().HasValue) return;
            try { child.StandardOutput.Close(); child.StandardError.Close(); } catch { }
            child.Dispose(); child = null; creationAttempted = false; stdoutDrain = stderrDrain = null; clock?.Stop(); UnlockReload();
        }
        private static bool CanQuit()
        {
            if (child == null) { if (suiteSelection != null) FailSuite("EDITOR_QUIT_REQUEST"); return true; }
            RequestStop("EDITOR_QUIT_REQUEST"); Poll();
            return child == null;
        }
        private static void StopBeforeReload()
        {
            if (child == null) { if (suiteSelection != null) FailSuite("EDITOR_RELOAD_OR_QUIT"); return; }
            RequestStop("EDITOR_RELOAD_OR_QUIT");
            // Our per-session reload lock remains held until the original handle confirms exit.
            // An unexpected callback never abandons an unconfirmed owned process.
            Poll();
            if (child != null) Status = "분석 종료 확인 대기 · Editor 재로드/종료 보류 · 부분 출력 보존";
        }
        private static void WriteReceipt(bool success, int? exit, string detail)
        {
            if (receiptWritten || string.IsNullOrEmpty(receiptPath)) return;
            try
            {
                JObject receipt;
                lock (OutputGate) receipt = new JObject { ["schemaVersion"] = 1, ["source"] = "UI_OWNED_OFFLINE_ANALYSIS", ["mode"] = analysisMode ?? (suiteAggregating ? "aggregate" : batchAnalysis ? "batch" : "analyze"),
                    ["runId"] = batchAnalysis || suiteAggregating ? (JToken)JValue.CreateNull() : new JValue(runId), ["batchId"] = batchAnalysis ? (JToken)new JValue(runId) : JValue.CreateNull(), ["suiteSmokeId"] = suiteSelection == null ? (JToken)JValue.CreateNull() : suiteSelection["smokeId"].DeepClone(),
                    ["success"] = success, ["directExitConfirmed"] = exit.HasValue, ["exitCode"] = exit, ["outputDirectory"] = outputDirectory,
                    ["toolchain"] = toolchainIdentity, ["inputHashes"] = inputHashes, ["detail"] = detail, ["stopReason"] = stopReason, ["stdout"] = Stdout.ToString(),
                    ["stderr"] = Stderr.ToString(), ["outputTruncated"] = outputTruncated, ["utc"] = DateTime.UtcNow.ToString("o") };
                using (var file = new FileStream(receiptPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                using (var writer = new StreamWriter(file, new UTF8Encoding(false))) writer.Write(receipt.ToString());
                receiptWritten = true;
            }
            catch { /* Never remove the analyzer's partial output, alter a verdict, or claim receipt persistence. */ }
        }
        private static JObject Snapshot(string run)
        {
            var hashes = new JObject();
            for (int i = 0; i < InputKeys.Length; i++)
            {
                string file = Path.Combine(run, InputNames[i]); NoReparse(file);
                hashes[InputKeys[i]] = File.Exists(file) ? (JToken)Hash(file) : JValue.CreateNull();
            }
            string requestPath = Path.Combine(run, "request.json");
            if (File.Exists(requestPath))
            {
                var request = ReadJson(requestPath);
                int? slot = (int?)request["saveSlot"]; string id = (string)request["runId"], scope = (string)request["verificationSlotScope"] ?? "";
                bool validScope = scope.Length == 0 || CanonicalId(scope);
                if (slot >= 1 && slot <= 3 && CanonicalId(id) && validScope && Same(run, Path.Combine(Qa, "QARuns", id)))
                {
                    string root = scope.Length == 0 ? Path.Combine(Qa, "QASlots") : Path.Combine(Qa, "QASlots", "verification", scope);
                    string artifact = Path.Combine(root, "pending", "slot-" + slot + "-" + id + ".json");
                    NoReparse(artifact);
                    if (!File.Exists(artifact))
                    {
                        string published = Path.Combine(root, "slot-" + slot + ".json"); NoReparse(published);
                        if (File.Exists(published) && (string)ReadJson(published)["sourceRunId"] == id) artifact = published;
                    }
                    if (File.Exists(artifact) && new FileInfo(artifact).Length <= 8 * 1024 * 1024) hashes["slotArtifact"] = Hash(artifact);
                }
            }
            return hashes;
        }
        private static JObject ReadJson(string path)
        {
            NoReparse(path);
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (file.Length > 8 * 1024 * 1024) throw new IOException("JSON 크기 상한 초과");
                using (var reader = new StreamReader(file, new UTF8Encoding(false, true)))
                using (var json = new Newtonsoft.Json.JsonTextReader(reader) { MaxDepth = 32 })
                {
                    var result = JObject.Load(json, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                    if (json.Read()) throw new IOException("JSON 뒤의 추가 내용"); return result;
                }
            }
        }
        private static string Hash(string path)
        {
            NoReparse(path);
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
        }
        private static void NoReparse(string path)
        {
            for (string part = Path.GetFullPath(path); !string.IsNullOrEmpty(part); part = Path.GetDirectoryName(part))
                if ((File.Exists(part) || Directory.Exists(part)) && (File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("연결 경로는 사용할 수 없습니다.");
        }
        private static bool Same(string left, string right) => !string.IsNullOrEmpty(left) && !string.IsNullOrEmpty(right) &&
            string.Equals(Path.GetFullPath(left).TrimEnd('\\', '/'), Path.GetFullPath(right).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        private static string Quote(string value) => "\"" + value.Replace("\"", "\\\"") + "\"";
    }
}
#endif

