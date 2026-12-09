#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine
{
    /// <summary>Explicit, isolated engine tests. Deliberate failures never enter production gameplay.</summary>
    [InitializeOnLoad]
    public static class QADevelopmentVerification
    {
        private sealed class Job
        {
            public string Name;
            public QARunSettings Settings;
            public Func<string, QAIterationContext, IEnumerator> Fixture;
            public int ExpectedCompleted = -1, CancelAfter;
            public bool ExpectedFailure, CancelActive, EvidenceFailure;
        }
        private static readonly Queue<Job> jobs = new Queue<Job>();
        private static readonly List<object> outcomes = new List<object>();
        private static Job active;
        private static bool running, batch, cancelled, holdEntered, randomRestored;
        private static UnityEngine.Random.State holdRandomBefore;
        private static string directory, sameSeedEvidence;
        private static double deadline, nextPoll;
        private static int failures;
        private const string Request = "Temp/QAMachineDevelopment/request.txt";

        static QADevelopmentVerification() { EditorApplication.update += PollRequest; }

        private static void PollRequest()
        {
            if (running || EditorApplication.timeSinceStartup < nextPoll || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            nextPoll = EditorApplication.timeSinceStartup + 1;
            if (!File.Exists(Request)) return;
            string command = File.ReadAllText(Request).Trim();
            File.Delete(Request); // Only this tool's explicit disposable request file.
            if (command == "verify") RunMenu();
            else if (command == "focused") RunFocusedGui();
            else if (command == "open") EditorApplication.ExecuteMenuItem("Tools/Panda Restaurant/QA Machine/통합 QA 시뮬레이터");
        }

        [MenuItem("Tools/Panda Restaurant/QA Machine/QA 엔진 자체 검사")]
        public static void RunMenu() { batch = false; Begin(); }

        public static void RunBatch() { batch = true; Begin(); }

        public static void RunFocusedGui() { batch = false; QAMachineWindow.Open(); Begin(true); }

        private static void Begin(bool focused = false)
        {
            if (running || QAMachineController.IsRunning) return;
            directory = Path.GetFullPath(Path.Combine("Logs", "QAMachineDevelopment", "validation-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6)));
            Directory.CreateDirectory(directory);
            outcomes.Clear(); jobs.Clear(); failures = 0; sameSeedEvidence = null;
            try { CoreChecks(); }
            catch (Exception e) { failures++; outcomes.Add(new { check = "engine-core", status = "FAIL", error = e.ToString() }); }
            var safetyChecks = QAExecutionSafetyVerification.RunSelfChecks();
            outcomes.Add(new { check = "read-only-safety-guards", details = safetyChecks });
            failures += safetyChecks.Count(line => line.StartsWith("FAIL", StringComparison.Ordinal));

            var all = QAScenarioRegistry.All.Where(d => d.IsSupported && d.Environment == QAEnvironment.Isolated && (d.SupportedModes & QAMode.Normal) != 0).Select(d => d.Id).ToArray();
            jobs.Enqueue(new Job { Name = "all-connected-once", Settings = Settings(all, 1, QAMode.Normal), ExpectedCompleted = all.Length });
            string[] gacha = { "g06.01", "g06.02", "g07.01", "g07.02" };
            jobs.Enqueue(new Job { Name = "gacha-10", Settings = Settings(gacha, 10, QAMode.Normal), ExpectedCompleted = 40 });
            jobs.Enqueue(new Job { Name = "gacha-normal-100", Settings = Settings(gacha, 100, QAMode.Normal), ExpectedCompleted = 400 });
            jobs.Enqueue(new Job { Name = "gacha-normal-1000", Settings = Settings(gacha, 1000, QAMode.Normal), ExpectedCompleted = 4000 });
            jobs.Enqueue(new Job { Name = "gacha-boundary-100", Settings = Settings(gacha, 100, QAMode.Boundary), ExpectedCompleted = 400 });
            jobs.Enqueue(new Job { Name = "gacha-random-1000", Settings = Settings(gacha, 1000, QAMode.Random), ExpectedCompleted = 4000 });
            jobs.Enqueue(new Job { Name = "same-seed-original", Settings = Settings(gacha, 10, QAMode.Random), ExpectedCompleted = 40 });
            jobs.Enqueue(new Job { Name = "same-seed-repeat", Settings = Settings(gacha, 10, QAMode.Random), ExpectedCompleted = 40 });
            var different = Settings(gacha, 10, QAMode.Combined); different.BaseSeed = 731;
            jobs.Enqueue(new Job { Name = "different-seed-combined", Settings = different, ExpectedCompleted = 40 });
            jobs.Enqueue(new Job { Name = "injected-detection-dedup", Settings = Settings(new[] { "g06.01" }, 10, QAMode.Normal), Fixture = InjectedFailure, ExpectedCompleted = 10, ExpectedFailure = true });
            var failStop = Settings(new[] { "g06.01" }, 100, QAMode.Normal); failStop.StopOnIssue = true;
            jobs.Enqueue(new Job { Name = "injected-stop-on-failure", Settings = failStop, Fixture = InjectedFailure, ExpectedCompleted = 1, ExpectedFailure = true });
            jobs.Enqueue(new Job { Name = "injected-user-cancel", Settings = Settings(new[] { "g06.01" }, 100, QAMode.Normal), Fixture = InjectedSuccess, ExpectedCompleted = 3, CancelAfter = 3 });
            jobs.Enqueue(new Job { Name = "injected-exception-cleanup", Settings = Settings(new[] { "g06.01" }, 1, QAMode.Normal), Fixture = InjectedException, ExpectedCompleted = 1, ExpectedFailure = true });
            jobs.Enqueue(new Job { Name = "memory-play-closed-block", Settings = new QARunSettings { Environment = QAEnvironment.Stage1MemoryPlay, Selections = new List<QASelection> { new QASelection { ScenarioId = "stage1.memory.observe", Iterations = 1 } } }, ExpectedCompleted = 0 });
            if (focused)
            {
                jobs.Clear();
                jobs.Enqueue(new Job { Name = "guarantee-order-boundary-100", Settings = Settings(gacha, 100, QAMode.Boundary), ExpectedCompleted = 400 });
                jobs.Enqueue(new Job { Name = "guarantee-order-random-100", Settings = Settings(gacha, 100, QAMode.Random), ExpectedCompleted = 400 });
                jobs.Enqueue(new Job { Name = "duplicate-ownership-100", Settings = Settings(new[] { "g06.06", "g07.06" }, 100, QAMode.Normal), ExpectedCompleted = 200 });
                jobs.Enqueue(new Job { Name = "injected-active-cancel-cleanup-random", Settings = Settings(new[] { "g06.01" }, 100, QAMode.Normal), Fixture = InjectedHold, ExpectedCompleted = 1, CancelActive = true });
                jobs.Enqueue(new Job { Name = "injected-evidence-write-failure", Settings = Settings(new[] { "g06.01" }, 100, QAMode.Normal), Fixture = InjectedEvidenceFailure, ExpectedCompleted = 1, EvidenceFailure = true });
            }
            running = true; active = null;
            EditorApplication.update += Tick;
            Tick();
        }

        private static QARunSettings Settings(IEnumerable<string> ids, int count, QAMode mode)
            => new QARunSettings { Mode = mode, MaxSeconds = 600, MaxStepMilliseconds = 10000, MaxMemoryGrowthMB = 1024,
                Selections = ids.Select(id => new QASelection { ScenarioId = id, Iterations = count }).ToList() };

        private static void CoreChecks()
        {
            Require(QAScenarioRegistry.All.Count == 251, "catalog exact 250 features + observer");
            Require(QAScenarioRegistry.All.Select(d => d.Id).Distinct().Count() == 251, "catalog unique IDs");
            Require(QASeed.Derive(5, "x", 2) == QASeed.Derive(5, "x", 2), "seed stable");
            Require(QASeed.Derive(5, "x", 2) != QASeed.Derive(5, "y", 2), "scenario independent seed");
            Require(QASeed.Derive(5, "x", 2) != QASeed.Derive(5, "x", 3), "iteration independent seed");
            Require(!QAReportWriter.Sanitize("access_token=secret-value Bearer private-token user@example.com").Contains("secret-value"), "secret redaction");
            var report = new QARunReport { Settings = new QARunSettings(), IsSelfTest = true };
            var context = new QAIterationContext { ScenarioId = "selftest", Seed = 3, Iteration = 1 };
            context.Check(false, "injected invariant", "1", "2", "P0");
            Require(context.Status == QAStatus.FAIL, "injected invariant detected");
            QAIssueCollector.Add(report, context); context.Iteration = 2; QAIssueCollector.Add(report, context);
            Require(report.Issues.Count == 1 && report.Issues[0].Occurrences == 2, "dedup preserves frequency");
            Require(!report.Issues[0].Replayable, "selftest cannot launch production replay");
            context.StackTrace = "at Game.A() in C:/x/Assets/Foo.cs:line 10"; QAIssueCollector.Add(report, context);
            context.StackTrace = "at Game.B() in C:/x/Assets/Foo.cs:line 20"; QAIssueCollector.Add(report, context);
            Require(report.Issues.Count == 3, "distinct exception sites not merged");
            foreach (string input in new[] { "authorization=Bearer SYNTHETIC_SECRET", "\"accountId\":\"SYNTHETIC_SECRET WITH SPACES\"", "password=\"SYNTHETIC_SECRET WITH SPACES\"" })
                Require(!QAReportWriter.Sanitize(input).Contains("SYNTHETIC_SECRET"), "secret redaction variant");
            outcomes.Add(new { check = "engine-core", status = "PASS", assertions = 13 });
        }

        private static IEnumerator InjectedFailure(string key, QAIterationContext context)
        {
            context.Record("isolated-fixture", "deliberate discrepancy", "balance=10", "balance=9");
            context.Check(false, "SELFTEST deliberate discrepancy", "10", "9", "P0");
            yield break;
        }
        private static IEnumerator InjectedSuccess(string key, QAIterationContext context)
        {
            context.Check(true, "SELFTEST deterministic step", "1", "1");
            yield break;
        }
        private static IEnumerator InjectedException(string key, QAIterationContext context)
        {
            try { throw new InvalidOperationException("SELFTEST deliberate exception"); }
            finally { context.Record("cleanup-finally", "injected exception", "cleanup executed", "cleanup executed"); }
#pragma warning disable CS0162
            yield break;
#pragma warning restore CS0162
        }

        private static IEnumerator InjectedHold(string key, QAIterationContext context)
        {
            holdRandomBefore = UnityEngine.Random.state;
            try
            {
                UnityEngine.Random.InitState(context.Seed);
                holdEntered = true;
                while (true) yield return null;
            }
            finally
            {
                UnityEngine.Random.InitState(context.Seed + 1);
                context.Record("cleanup-finally", "active coroutine cancelled", "cleanup executed", "cleanup executed");
            }
        }

        private static IEnumerator InjectedEvidenceFailure(string key, QAIterationContext context)
        {
            // Close only this self-test run's private writer; never modify permissions,
            // consume disk space or touch a gameplay/production file to induce failure.
            var field = typeof(QAMachineController).GetField("evidence", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            ((StreamWriter)field.GetValue(null)).Dispose();
            context.Check(true, "SELFTEST evidence sink failure", "controller terminates once", "writer deliberately closed");
            yield break;
        }

        private static void Tick()
        {
            if (!running) return;
            if (active != null)
            {
                if (QAMachineController.IsRunning)
                {
                    if (!cancelled && active.CancelActive && holdEntered)
                    {
                        randomRestored = UnityEngine.Random.state.Equals(holdRandomBefore);
                        cancelled = true; QAMachineController.Stop();
                    }
                    if (!cancelled && active.CancelAfter > 0 && QAMachineController.Report.Completed >= active.CancelAfter)
                    { cancelled = true; QAMachineController.Stop(); }
                    if (EditorApplication.timeSinceStartup > deadline) { QAMachineController.Stop(); deadline += 60; }
                    return;
                }
                Validate(active, QAMachineController.Report);
                // A user's Stop/Escape ends the whole development suite, too. Only
                // cancellation deliberately requested by this self-test may continue.
                if (!cancelled && !active.ExpectedFailure && QAMachineController.Report?.StopReason == "사용자 중단 요청")
                {
                    jobs.Clear();
                    outcomes.Add(new { check = "remaining-development-jobs", status = "NOT RUN", reason = "사용자 중단 요청으로 후속 작업 취소" });
                }
                active = null;
            }
            if (jobs.Count == 0)
            {
                running = false; EditorApplication.update -= Tick;
                File.WriteAllText(Path.Combine(directory, "validation.json"), JsonConvert.SerializeObject(new { utc = DateTime.UtcNow.ToString("o"), failures, outcomes }, Formatting.Indented));
                File.WriteAllText("Logs/QAMachineDevelopment/latest-validation.txt", directory);
                Debug.Log("QA_MACHINE_VALIDATION " + (failures == 0 ? "PASS" : "FAIL") + " " + directory);
                if (batch) EditorApplication.Exit(failures == 0 ? 0 : 2);
                return;
            }
            active = jobs.Dequeue(); cancelled = holdEntered = randomRestored = false; deadline = EditorApplication.timeSinceStartup + 720;
            try
            {
                if (active.Fixture == null) QAMachineController.Start(active.Settings);
                else QAMachineController.StartVerification(active.Settings, active.Fixture);
            }
            catch (Exception e)
            {
                failures++; outcomes.Add(new { check = active.Name, status = "FAIL", error = e.ToString() }); active = null;
            }
        }

        private static void Validate(Job job, QARunReport report)
        {
            try
            {
                Require(report != null, "report exists");
                Require(report.Completed == job.ExpectedCompleted, "exact repetitions " + report.Completed + " expected " + job.ExpectedCompleted);
                Require(report.Planned == report.Pass + report.Fail + report.Suspected + report.Blocked + report.Inconclusive + report.NotRun, "accounted requested iterations");
                Require(File.Exists(Path.Combine(report.ReportDirectory, "report.html")), "HTML exists");
                var json = JObject.Parse(File.ReadAllText(Path.Combine(report.ReportDirectory, "report.json")));
                Require((int)json["Completed"] == report.Completed, "JSON counters match");
                Require(File.Exists(Path.Combine(report.ReportDirectory, "issues.csv")), "CSV exists");
                var lines = File.ReadAllLines(Path.Combine(report.ReportDirectory, "iterations.jsonl"));
                Require(lines.Length == (job.EvidenceFailure ? 0 : report.Completed), "one evidence record per completed iteration, except explicitly failed sink");
                foreach (string line in lines)
                {
                    var record = JObject.Parse(line);
                    Require((int)record["Seed"] == QASeed.Derive((int)record["BaseSeed"], (string)record["ScenarioId"], (int)record["Iteration"]), "evidence seed replay");
                }
                if (job.ExpectedFailure)
                {
                    Require(report.Fail == report.Completed && report.Issues.Count == 1 && report.Issues[0].Occurrences == report.Completed, "injected failures deduplicated");
                    Require(report.IsSelfTest, "selftest not counted as game regression");
                }
                else if (job.EvidenceFailure)
                {
                    Require(report.IsSelfTest && report.State == "INCONCLUSIVE" && report.Inconclusive == 1 && report.NotRun == 99, "failed evidence write terminates with exactly one finalized iteration");
                    Require(report.Fail == 0 && report.Issues.Count == 1, "writer failure remains a QA environment issue");
                }
                else if (job.CancelActive)
                {
                    Require(report.IsSelfTest && report.State == "CANCELLED" && report.Inconclusive == 1 && report.NotRun == 99, "active cancellation preserves incomplete and unexecuted work");
                    Require(report.Fail == 0 && report.Blocked == 0 && report.Suspected == 0, "active cancellation has no unexplained failure");
                    Require(report.Issues.Count == 1 && report.Issues[0].Actions.Any(a => a.Action == "cleanup-finally"), "active coroutine disposal executes finally");
                    Require(randomRestored && UnityEngine.Random.state.Equals(holdRandomBefore), "global Unity random restored after MoveNext and Dispose");
                }
                else if (job.Name == "memory-play-closed-block") Require(report.Blocked == 1 && report.State == "BLOCKED", "Play safety blocks closed session");
                else Require(report.Fail == 0 && report.Blocked == 0 && report.Suspected == 0 && report.Inconclusive == 0, "no unexplained result failures");
                if (job.Name != "memory-play-closed-block") Require(report.WorkspaceResult.StartsWith("PASS", StringComparison.Ordinal), "workspace preserved: " + report.WorkspaceResult);
                if (job.CancelAfter > 0) Require(report.State == "CANCELLED" && report.NotRun == 97, "cancel keeps unexecuted iterations NOT RUN");
                if (job.Name == "injected-exception-cleanup") Require(report.Issues[0].Actions.Any(a => a.Action == "cleanup-finally"), "exception cleanup finally executed");
                string deterministic = string.Join("\n", lines.Select(line => { var token = JObject.Parse(line); token.Remove("Milliseconds"); return token.ToString(Formatting.None); }));
                if (job.Name == "same-seed-original") sameSeedEvidence = deterministic;
                if (job.Name == "same-seed-repeat") Require(sameSeedEvidence == deterministic, "same seed reproduces full actions and inputs");
                outcomes.Add(new { check = job.Name, status = "PASS", report = report.ReportDirectory, completed = report.Completed, failures = report.Fail, issues = report.Issues.Count });
            }
            catch (Exception e)
            {
                failures++; outcomes.Add(new { check = job.Name, status = "FAIL", report = report?.ReportDirectory, error = e.Message });
            }
            File.WriteAllText(Path.Combine(directory, "progress.json"), JsonConvert.SerializeObject(outcomes, Formatting.Indented));
        }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
#endif
