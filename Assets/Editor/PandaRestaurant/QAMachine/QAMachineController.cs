#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine
{
    [InitializeOnLoad]
    public static class QAMachineController
    {
        public static bool IsRunning { get; private set; }
        public static QARunReport Report { get; private set; }
        public static string LastReportDirectory => Report?.ReportDirectory ?? SessionState.GetString("Panda.QAMachine.LastReport", "");
        public static string CurrentLabel { get; private set; } = "대기";
        public static float Progress => Report == null || Report.Planned == 0 ? 0 : Mathf.Clamp01((float)Report.Completed / Report.Planned);
        public static event Action Changed;

        private static QAWorkspaceSnapshot before, after;
        private static readonly List<QAScenarioDefinition> queue = new List<QAScenarioDefinition>();
        private static int scenarioIndex, iteration, flushCount;
        private static QAScenarioResult currentResult;
        private static QAIterationContext context;
        private static IEnumerator routine;
        private static StreamWriter evidence;
        private static bool stopRequested, finishing, executing, reloadEnding, evidenceFailed;
        private static double started, iterationStarted;
        private static long initialMemory;
        private static Func<string, QAIterationContext, IEnumerator> verificationExecutor;
        // Detached execution settings: editing the next draft or viewing history cannot change this run.
        private static QARunSettings activeSettings;

        static QAMachineController()
        {
            AssemblyReloadEvents.beforeAssemblyReload += OnReload;
            EditorApplication.quitting += OnReload;
        }

        public static void Start(QARunSettings settings, string requestSource = "DevelopmentInvocation") => Begin(settings, null, requestSource);
        internal static void StartVerification(QARunSettings settings, Func<string, QAIterationContext, IEnumerator> executor) => Begin(settings, executor, "ToolVerification");

        private static void Begin(QARunSettings settings, Func<string, QAIterationContext, IEnumerator> executor, string requestSource)
        {
            if (IsRunning) return;
            if (QAUiCenterController.IsRunning) throw new InvalidOperationException("UI 관찰/정리가 진행 중입니다. 종료 후 기능 QA를 시작하세요.");
            if (QAEconomyModelController.IsRunning) throw new InvalidOperationException("경제 모델이 실행 중입니다. 종료 후 기능 QA를 시작하세요.");
            if (QAEconomyCenterController.IsRunning) throw new InvalidOperationException("Skip 관찰이 실행 중입니다. 정리 후 다시 시작하세요.");
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            settings = QASelectionPlan.CloneSettings(settings);
            if (double.IsNaN(settings.MaxSeconds) || double.IsInfinity(settings.MaxSeconds)) settings.MaxSeconds = 300;
            if (double.IsNaN(settings.MaxStepMilliseconds) || double.IsInfinity(settings.MaxStepMilliseconds)) settings.MaxStepMilliseconds = 1000;
            settings.MaxSeconds = Math.Max(1, Math.Min(7200, settings.MaxSeconds));
            settings.MaxIssues = Math.Max(1, Math.Min(10000, settings.MaxIssues));
            settings.MaxMemoryGrowthMB = Math.Max(16, Math.Min(4096, settings.MaxMemoryGrowthMB));
            settings.MaxStepMilliseconds = Math.Max(10, Math.Min(10000, settings.MaxStepMilliseconds));
            var suppliedSelections = settings.Selections ?? new List<QASelection>();
            int nullSelections = suppliedSelections.Count(s => s == null);
            int duplicateSelections = suppliedSelections.Where(s => s != null).GroupBy(s => s.ScenarioId).Sum(g => Math.Max(0, g.Count() - 1));
            settings.Selections = suppliedSelections.Where(s => s != null).GroupBy(s => s.ScenarioId).Select(s => s.First()).ToList();
            if (settings.Selections.Count == 0) { CurrentLabel = "실행할 검사를 선택하세요."; Notify(); return; }
            long boundedRequests = settings.Selections.Sum(s => (long)Math.Max(1, Math.Min(QAScenarioRegistry.Find(s.ScenarioId)?.MaxIterations ?? 100000, s.Iterations)));
            if (boundedRequests > 100000)
            {
                CurrentLabel = "실행 시작 차단: 한 실행의 총 요청 반복 상한은 100,000회입니다. 요청 " + boundedRequests + "회.";
                Notify(); return;
            }
            Report = new QARunReport
            {
                RunId = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8),
                State = "PREPARING", StartedUtc = DateTime.UtcNow.ToString("o"), Settings = settings,
                RequestSource = string.IsNullOrEmpty(requestSource) ? "DevelopmentInvocation" : requestSource,
                UnityVersion = Application.unityVersion, OperatingSystem = SystemInfo.operatingSystem,
                IsSelfTest = executor != null
            };
            Report.FormatVersion = 2;
            if (nullSelections > 0 || duplicateSelections > 0)
                Report.Notes.Add("직접 호출 선택 정규화: null 항목 " + nullSelections + "개, 중복 ID " + duplicateSelections + "개를 기존 규칙에 따라 제외했습니다. 창의 실행 계획은 이 입력을 실행 전에 차단합니다.");
            Report.Phase = "PREPARING";
            Report.TimeZoneId = "UTC";
            Report.StartState = new QAStartStateMetadata
            {
                CollectionStatus = "NOT_COLLECTED",
                Source = settings.Environment == QAEnvironment.Isolated ? "각 격리 fixture/어댑터의 개별 입력" : "이미 실행 중인 원본 Stage1 메모리 검수 세션",
                Reason = "공통 시작 상태 snapshot을 제공하는 안전한 어댑터 계약이 없습니다. 다른 Editor 계정·재화·보유품을 대신 읽지 않았습니다. 개별 반복 행동 기록의 입력만 해당 검사 증거입니다."
            };
            Report.SourceIdentity = new QASourceIdentity { Algorithm = "SHA-256", Scope = "QA 전용 코드와 명시한 관련 설정; Git 식별 없음", Limit = "준비 중: Workspace 파일 스캔 완료 전이므로 미수집" };
            queue.Clear();
            foreach (var d in QAScenarioRegistry.All)
            {
                var selection = settings.Selections.Find(s => s.ScenarioId == d.Id);
                int count = selection == null ? 0 : Math.Max(1, Math.Min(d.MaxIterations, selection.Iterations));
                if (selection != null && selection.Iterations != count)
                {
                    Report.Notes.Add(d.Id + " 반복 요청 " + selection.Iterations + " → 허용 범위 " + count + "로 제한됨. 실행 계획에는 실제 요청 수를 기록합니다.");
                    selection.Iterations = count;
                }
                Report.Results.Add(new QAScenarioResult { ScenarioId = d.Id, Name = d.Name, GroupName = d.GroupName,
                    Environment = d.Environment.ToString(), Requested = count, NotRun = count, Unit = d.IterationUnit,
                    Started = 0, BlockedBeforeStart = 0, Interrupted = 0,
                    Support = d.IsSupported ? "연결됨" : "미지원 / NOT RUN", Detail = d.SupportReason ?? d.Description });
                if (selection != null) queue.Add(d);
            }
            foreach (var selection in settings.Selections.Where(s => QAScenarioRegistry.Find(s.ScenarioId) == null))
            {
                int count = Math.Max(1, Math.Min(100000, selection.Iterations));
                if (count != selection.Iterations) Report.Notes.Add("미등록 ID의 반복 요청을 허용 범위 1~100000으로 제한했습니다.");
                selection.Iterations = count;
                Report.Results.Add(new QAScenarioResult { ScenarioId = selection.ScenarioId, Name = "등록되지 않은 검사", Requested = count, Blocked = count,
                    Started = 0, BlockedBeforeStart = count, Interrupted = 0, Support = "미지원", Detail = "시나리오 ID를 찾지 못했습니다. 요청 전부를 시작 전 차단으로 기록합니다." });
            }
            Report.FixedPlan = QASelectionPlan.CloneSettings(settings);
            activeSettings = QASelectionPlan.CloneSettings(settings);
            Report.Settings = QASelectionPlan.CloneSettings(settings);
            try
            {
                Report.ReportDirectory = QAReportWriter.CreateDirectory(Report.RunId);
                evidence = new StreamWriter(Path.Combine(Report.ReportDirectory, "iterations.jsonl"), false, new System.Text.UTF8Encoding(false));
            }
            catch (Exception e)
            {
                CurrentLabel = "보고서 생성 불가: " + QAReportWriter.Sanitize(e.Message);
                BlockAll(CurrentLabel); Report.Phase = "ENDED"; Report.FinishedUtc = DateTime.UtcNow.ToString("o");
                try { evidence?.Dispose(); } catch { /* Preserve the original creation failure. */ }
                evidence = null; Report.WorkspaceResult = "NOT RUN · 보고서 생성 전 차단"; Notify(); return;
            }
            SessionState.SetString("Panda.QAMachine.LastReport", Report.ReportDirectory);
            scenarioIndex = iteration = flushCount = 0;
            context = null; routine = null; before = after = null; currentResult = null;
            stopRequested = finishing = reloadEnding = evidenceFailed = false;
            verificationExecutor = executor;
            started = EditorApplication.timeSinceStartup;
            initialMemory = GC.GetTotalMemory(false);
            IsRunning = true;
            EditorApplication.update += Tick;
            Application.logMessageReceived += OnLog;
            if (!QAExecutionSafety.CanRun(settings.Environment == QAEnvironment.Stage1MemoryPlay, out string reason))
            {
                BlockAll(reason); FinishWithoutWitness(); return;
            }
            if (Report.Planned > 100000)
            {
                BlockAll("한 실행의 총 반복 상한은 100,000회입니다."); FinishWithoutWitness(); return;
            }
            try { before = QAExecutionSafety.CaptureWorkspace(settings.Environment == QAEnvironment.Isolated); }
            catch (Exception error)
            {
                BlockAll("초기 Workspace 증거 수집 실패: " + QAReportWriter.Sanitize(error.ToString()));
                FinishWithoutWitness();
                return;
            }
            CurrentLabel = "안전 점검 · Workspace SHA-256 기록 중";
            Notify();
        }

        public static void Stop()
        {
            if (!IsRunning) return;
            stopRequested = true;
            Report.Phase = "STOP_REQUESTED";
            Report.StopReason = "사용자 중단 요청";
            CurrentLabel = "중단 요청됨 · 현재 실행 단위의 안전 정리";
            Notify();
        }

        public static void Replay(QAIssue issue, string requestSource = "DevelopmentInvocation")
        {
            if (issue == null || IsRunning || !issue.Replayable) return;
            var d = QAScenarioRegistry.Find(issue.ScenarioId);
            if (d == null || !d.IsSupported) return;
            if (issue.ReplaySettings != null) { Start(issue.ReplaySettings, requestSource); return; }
            Start(new QARunSettings { Environment = d.Environment, Mode = (QAMode)Enum.Parse(typeof(QAMode), issue.Mode), BaseSeed = issue.BaseSeed,
                ReplayIteration = issue.FirstIteration, Selections = new List<QASelection> { new QASelection { ScenarioId = issue.ScenarioId, Iterations = 1 } } }, requestSource);
        }

        private static void Tick()
        {
            if (!IsRunning) return;
            try
            {
                if (finishing) { PollFinish(); return; }
                if (stopRequested) { Finish(evidenceFailed ? "INCONCLUSIVE" : "CANCELLED"); return; }
                if (EditorApplication.timeSinceStartup - started >= activeSettings.MaxSeconds)
                {
                    Report.StopReason = "최대 실행 시간 도달. 남은 반복은 NOT RUN.";
                    Finish("TIMEOUT"); return;
                }
                if (before == null || !before.IsComplete) return;
                if (!string.IsNullOrEmpty(before.Error)) { BlockAll(before.Error); FinishWithoutWitness(); return; }
                Report.SourceBaseline = before.Fingerprint;
                if (Report.SourceIdentity.Value == null) QARunSourceIdentity.Capture(Report, before.Files);
                if (!QAExecutionSafety.CanRun(activeSettings.Environment == QAEnvironment.Stage1MemoryPlay, out string reason))
                {
                    Report.StopReason = reason;
                    if (context != null) { context.Mark(QAStatus.BLOCKED, reason, "환경 문제"); CloseIteration(true); }
                    BlockRemaining(reason); Finish("BLOCKED"); return;
                }
                Report.State = "RUNNING";
                Report.Phase = "RUNNING";
                if (routine == null)
                {
                    // Check after the asynchronous baseline and after the preceding iteration's
                    // cleanup. A source scan must not give permission to overwrite later user edits.
                    if (activeSettings.Environment == QAEnvironment.Isolated
                        && !QAExecutionSafety.CompareSceneWorkspace(before, out string workspaceReason))
                    {
                        Report.StopReason = workspaceReason;
                        BlockRemaining(workspaceReason);
                        Finish("BLOCKED");
                        return;
                    }
                    if (!NextIteration()) { Finish(Report.Fail > 0 ? "COMPLETED_WITH_FAILURES" : Report.Blocked > 0 ? "COMPLETED_WITH_BLOCKED" : Report.Suspected > 0 ? "COMPLETED_WITH_SUSPECTED" : Report.Inconclusive > 0 ? "INCONCLUSIVE" : "COMPLETED"); return; }
                }
                var watch = Stopwatch.StartNew();
                var random = UnityEngine.Random.state;
                bool more;
                bool stepThrew = false;
                try
                {
                    executing = true;
                    more = routine.MoveNext();
                }
                catch (Exception error)
                {
                    stepThrew = true;
                    context.Mark(QAStatus.FAIL, "예상하지 않은 예외: " + error.GetType().Name, "P1");
                    context.Actual = error.Message; context.StackTrace = error.StackTrace;
                    more = false;
                }
                finally { UnityEngine.Random.state = random; executing = false; watch.Stop(); }
                if (watch.Elapsed.TotalMilliseconds > activeSettings.MaxStepMilliseconds)
                {
                    if (context.Status == QAStatus.PASS) context.Mark(QAStatus.SUSPECTED, "단일 실행 단위 시간 예산 초과", "미확정");
                    context.Record("step-budget", watch.Elapsed.TotalMilliseconds.ToString("F1"), "<= " + activeSettings.MaxStepMilliseconds + "ms", "초과; 동기 호출은 안전하게 강제 선점할 수 없음");
                    Report.StopReason = "단일 실행 단위 시간 예산 초과"; stopRequested = true; Report.Phase = "STOP_REQUESTED";
                }
                if (GC.GetTotalMemory(false) - initialMemory > (long)activeSettings.MaxMemoryGrowthMB * 1024 * 1024)
                {
                    if (context.Status == QAStatus.PASS) context.Mark(QAStatus.SUSPECTED, "관리 메모리 증가 예산 초과", "미확정");
                    Report.StopReason = "관리 메모리 증가 상한 도달(누수 원인 미확정)"; stopRequested = true; Report.Phase = "STOP_REQUESTED";
                }
                if (!more) CloseIteration(stepThrew);
                Notify();
            }
            catch (Exception error)
            {
                Report.StopReason = "QA 제어기 오류: " + QAReportWriter.Sanitize(error.ToString());
                Finish("INCONCLUSIVE");
            }
        }

        private static bool NextIteration()
        {
            while (scenarioIndex < queue.Count)
            {
                var d = queue[scenarioIndex];
                currentResult = Report.Results.Find(r => r.ScenarioId == d.Id);
                if (iteration >= currentResult.Requested) { scenarioIndex++; iteration = 0; continue; }
                if (!d.IsSupported || d.Environment != activeSettings.Environment || (d.SupportedModes & activeSettings.Mode) == 0)
                {
                    currentResult.Blocked = currentResult.Requested; currentResult.NotRun = 0;
                    currentResult.BlockedBeforeStart = currentResult.Requested;
                    currentResult.Detail = !d.IsSupported ? "미지원 검사는 실행하지 않았습니다." : "실행 환경 또는 행동 모드를 지원하지 않습니다.";
                    scenarioIndex++; iteration = 0; continue;
                }
                iteration++;
                int originalIteration = activeSettings.ReplayIteration > 0 ? activeSettings.ReplayIteration : iteration;
                int seed = QASeed.Derive(activeSettings.BaseSeed, d.Id, originalIteration);
                context = new QAIterationContext { ScenarioId = d.Id, BaseSeed = activeSettings.BaseSeed, Seed = seed,
                    Iteration = originalIteration, Random = new System.Random(seed), Mode = activeSettings.Mode };
                context.Record("iteration", "seed=" + seed + ";iteration=" + originalIteration + ";mode=" + context.Mode, d.IterationUnit, "시작");
                currentResult.Started = (currentResult.Started ?? 0) + 1;
                iterationStarted = EditorApplication.timeSinceStartup;
                routine = verificationExecutor != null ? verificationExecutor(d.AdapterKey, context)
                    : d.AdapterKey == "stage1.memory.observe" ? QAStage1Scenario.Execute(context) : QAIsolatedScenarios.Execute(d.AdapterKey, context);
                if (routine == null) throw new InvalidOperationException("어댑터가 실행기를 반환하지 않았습니다.");
                CurrentLabel = d.GroupName + " / " + d.Name + " · " + iteration + "/" + currentResult.Requested;
                return true;
            }
            return false;
        }

        private static void CloseIteration(bool interrupted = false)
        {
            if (context == null) return;
            DisposeRoutine();
            // Finalize each iteration once even if the evidence sink or collector fails.
            // Finish/OnReload must never see this already completed context again.
            var closed = context;
            context = null;
            try
            {
                evidence.WriteLine(JsonConvert.SerializeObject(QAReportWriter.ToResult(closed, (EditorApplication.timeSinceStartup - iterationStarted) * 1000)));
                if (++flushCount % 100 == 0) evidence.Flush();
            }
            catch (Exception error)
            {
                evidenceFailed = stopRequested = true; Report.Phase = "STOP_REQUESTED";
                Report.StopReason = "반복 증거 기록 실패: " + QAReportWriter.Sanitize(error.Message);
                if (closed.Status == QAStatus.PASS) closed.Mark(QAStatus.INCONCLUSIVE, "반복 증거 기록 실패", "환경 문제");
                closed.Record("evidence-write", "iterations.jsonl", "반복 증거 저장", QAReportWriter.Sanitize(error.Message));
                Report.Notes.Add("증거 파일이 불완전할 수 있습니다. 후속 검사를 중단했습니다.");
            }
            currentResult.Completed++;
            if (interrupted) currentResult.Interrupted = (currentResult.Interrupted ?? 0) + 1;
            currentResult.NotRun = Math.Max(0, currentResult.NotRun - 1);
            switch (closed.Status)
            {
                case QAStatus.PASS: currentResult.Pass++; break;
                case QAStatus.FAIL: currentResult.Fail++; break;
                case QAStatus.SUSPECTED: currentResult.Suspected++; break;
                case QAStatus.BLOCKED: currentResult.Blocked++; break;
                default: currentResult.Inconclusive++; break;
            }
            currentResult.PurchaseRequests += closed.PurchaseRequests;
            currentResult.AcquisitionCount += closed.AcquisitionCount;
            if (closed.Status != QAStatus.PASS)
            {
                QAIssueCollector.Add(Report, closed);
                if (!evidenceFailed && (activeSettings.StopOnIssue || Report.Issues.Count >= activeSettings.MaxIssues))
                { stopRequested = true; Report.Phase = "STOP_REQUESTED"; Report.StopReason = activeSettings.StopOnIssue ? "오류 발생 시 중단 설정" : "최대 고유 오류 기록 수 도달"; }
            }
        }

        private static void DisposeRoutine()
        {
            if (routine == null) return;
            var random = UnityEngine.Random.state;
            try { executing = true; (routine as IDisposable)?.Dispose(); }
            catch (Exception e)
            {
                context?.Mark(QAStatus.FAIL, "임시 상태 정리 실패", "P1");
                if (context != null) { context.Actual = e.Message; context.StackTrace = e.StackTrace; }
            }
            finally { executing = false; UnityEngine.Random.state = random; routine = null; }
        }

        private static void OnLog(string message, string stack, LogType type)
        {
            if (context == null || context.ExistingFixtureOwnsLogs || (type != LogType.Error && type != LogType.Exception && type != LogType.Assert)) return;
            if (!executing && activeSettings.Environment == QAEnvironment.Isolated) return;
            if (context.Status == QAStatus.PASS) context.Mark(QAStatus.SUSPECTED, "예상하지 않은 Console " + type, "미확정");
            context.Record("Console", type.ToString(), "예상하지 않은 오류 로그 없음", QAReportWriter.Sanitize(message));
            context.StackTrace = QAReportWriter.Sanitize(stack);
        }

        private static void Finish(string state)
        {
            if (finishing) return;
            if (context != null)
            {
                if (context.Status == QAStatus.PASS) context.Mark(QAStatus.INCONCLUSIVE, "반복 완료 전 실행 중단", "미확정");
                CloseIteration(true);
            }
            finishing = true;
            Report.Phase = "CLEANUP";
            Report.State = evidenceFailed ? "INCONCLUSIVE" : state;
            CurrentLabel = "안전 정리 · Workspace 변경 확인 중";
            try
            {
                if (!evidenceFailed) evidence?.Flush();
                after = QAExecutionSafety.CaptureWorkspace(activeSettings.Environment == QAEnvironment.Isolated);
            }
            catch (Exception error)
            {
                before?.Cancel();
                Report.State = "INCONCLUSIVE";
                Report.WorkspaceResult = "INCONCLUSIVE · 종료 Workspace 증거 수집 실패";
                Report.Notes.Add("종료 증거 수집 실패; 사용자 상태를 자동 복원하지 않습니다. " + QAReportWriter.Sanitize(error.ToString()));
                Complete();
                return;
            }
            Notify();
        }

        private static void PollFinish()
        {
            if (after == null || !after.IsComplete || (before != null && !before.IsComplete)) return;
            string reason = "시작 전 Workspace 기준선 없음";
            bool equal = before != null && QAExecutionSafety.CompareWorkspace(before, after, out reason);
            if (before == null) reason = "시작 전 Workspace 기준선 없음";
            if (equal && activeSettings.Environment == QAEnvironment.Isolated)
                equal = QAExecutionSafety.CompareSceneWorkspace(before, out reason);
            Report.WorkspaceResult = equal
                ? activeSettings.Environment == QAEnvironment.Isolated
                    ? "PASS · 원본 파일 해시와 사용자 Scene 상태 보존"
                    : "PASS · 원본 파일 해시·Editor 설정 보존 (실행 중 Scene 객체 변화는 비교 대상에서 제외)"
                : "INCONCLUSIVE · " + reason;
            if (!equal)
            {
                Report.State = "INCONCLUSIVE";
                Report.Notes.Add("Workspace 차이가 감지되었습니다. 도구는 파일을 복원하거나 사용자 변경을 폐기하지 않습니다. " + reason);
            }
            QARunSourceIdentity.Compare(Report, after.Files);
            Complete();
        }

        private static void BlockAll(string reason)
        {
            Report.State = "BLOCKED"; Report.StopReason = reason;
            BlockRemaining(reason);
        }
        private static void BlockRemaining(string reason)
        {
            foreach (var r in Report.Results.Where(r => r.NotRun > 0))
            {
                r.BlockedBeforeStart = (r.BlockedBeforeStart ?? 0) + r.NotRun;
                r.Blocked += r.NotRun; r.NotRun = 0; r.Detail = reason;
            }
            Report.Notes.Add(reason);
        }
        private static void FinishWithoutWitness()
        {
            Report.WorkspaceResult = "NOT RUN · 사전 안전 점검에서 실행 차단";
            Complete();
        }
        private static void Complete()
        {
            IsRunning = false;
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            try { evidence?.Dispose(); }
            catch (Exception error)
            {
                Report.State = "INCONCLUSIVE";
                Report.Notes.Add("반복 증거 파일 종료 실패: " + QAReportWriter.Sanitize(error.ToString()));
            }
            finally { evidence = null; }
            Report.FinishedUtc = DateTime.UtcNow.ToString("o");
            Report.Phase = "ENDED";
            try { QAReportWriter.Write(Report); }
            catch (Exception e) { Report.State = "INCONCLUSIVE"; Report.StopReason += " / 보고서 기록 실패: " + QAReportWriter.Sanitize(e.Message); }
            verificationExecutor = null;
            CurrentLabel = Report.State + " · 종료된 반복 " + Report.Completed + "/" + Report.Planned + " (중도 종료 포함)";
            Notify();
        }
        private static void OnReload()
        {
            if (!IsRunning || reloadEnding) return;
            reloadEnding = true;
            if (context != null) { context.Mark(QAStatus.INCONCLUSIVE, "Editor 종료 또는 스크립트 재로드", "환경 문제"); CloseIteration(true); }
            before?.Cancel(); after?.Cancel();
            Report.State = "INCONCLUSIVE";
            Report.StopReason = "Editor 종료 또는 스크립트 재로드로 중단";
            Report.WorkspaceResult = "INCONCLUSIVE · 종료 전 비교 미완료";
            Complete();
        }
        private static void Notify() { Changed?.Invoke(); }
    }
}
#endif
