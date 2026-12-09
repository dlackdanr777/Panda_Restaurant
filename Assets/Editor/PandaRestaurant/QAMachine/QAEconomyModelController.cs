#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;

namespace PandaRestaurant.Editor.QAMachine
{
    /// <summary>Explicit Editor scheduling only. Each update processes at most one model delivery.</summary>
    public static class QAEconomyModelController
    {
        private static QAEconomyModelSession session;
        private static string projectRoot, outputDirectory;
        private static bool faulted, reportAttempted;
        private static string requestSource;
        public static event Action Changed;
        public static QAEconomyModelResult Result => session?.Result;
        public static bool IsRunning => session != null && !session.IsTerminal && !faulted;
        public static string ReportDirectory { get; private set; }
        public static string Error { get; private set; }
        public static string RequestSource => requestSource;
        public static int StartedRequests { get; private set; }

        public static void Start(string root, string directory, QAEconomySnapshot snapshot, QAEconomyModelPlan plan,
            string source = "UserButton")
        {
            if (IsRunning) throw new InvalidOperationException("진행 중인 모델을 먼저 중단하세요.");
            if (QAUiCenterController.IsRunning) throw new InvalidOperationException("UI 관찰/정리가 진행 중입니다. 종료 후 모델을 시작하세요.");
            if (QAEconomyCenterController.IsRunning) throw new InvalidOperationException("Skip 관찰이 실행 중입니다. 정리 후 다시 시작하세요.");
            if (QAMachineController.IsRunning) throw new InvalidOperationException("기능 QA가 실행 중입니다. 서로 다른 실행을 동시에 시작하지 않습니다.");
            if (source != "UserButton" && source != "DevelopmentInvocation") throw new ArgumentException("명시적 실행 출처가 필요합니다.", nameof(source));
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("컴파일·가져오기·Play가 끝난 일반 Editor에서 계산하세요.");
            var store = new QAEconomyModelStore(root, directory);
            QAEconomyModelStore.RequireOutputDirectory(root, directory, plan?.Purpose);
            var current = store.ReadCurrentSources(snapshot, plan);
            // Begin clones the inputs and performs the same preparation as the external harness.
            var next = QAEconomyModelEngine.Begin(snapshot, plan, current);
            Unsubscribe(); session = next; faulted = false; reportAttempted = false; requestSource = source; StartedRequests++;
            session.Result.RequestSource = source;
            projectRoot = Path.GetFullPath(root); outputDirectory = store.OutputDirectory;
            ReportDirectory = null; Error = null;
            if (session.IsTerminal) { try { Complete(); } catch (Exception error) { HandleFailure(error); } }
            else
            {
                EditorApplication.update -= Tick; EditorApplication.update += Tick;
                AssemblyReloadEvents.beforeAssemblyReload -= Stop; AssemblyReloadEvents.beforeAssemblyReload += Stop;
            }
            Changed?.Invoke();
        }
        public static void Stop()
        {
            if (!IsRunning) return;
            session.RequestCancel();
            // Consume the cancellation at the next transaction boundary immediately.
            Tick();
        }
        private static void Tick()
        {
            if (!IsRunning) { Unsubscribe(); return; }
            try
            {
                session.Step(1);
                if (session.IsTerminal) Complete();
            }
            catch (Exception error)
            {
                HandleFailure(error);
            }
            Changed?.Invoke();
        }
        private static void Complete()
        {
            Unsubscribe();
            if (reportAttempted) return;
            reportAttempted = true;
            string directory = Path.Combine(outputDirectory, "model-runs", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            var r = session.Result;
            var report = QAEconomyModelReportAdapter.Write(r.Snapshot, r.Plan, r, directory, projectRoot,
                "NOT_ASSESSED · 모델 계산 실행은 독립 기대값 도구 검사와 다름", new[] {
                    "Explicit QA center model request: " + requestSource + "; one delivery per Editor update; no production game API",
                    "Frozen input hash: " + r.InputHash + "; model completion is not economic suitability approval.",
                    "Actual profile / production Bridge / Skip / game save / Play calls: 0.",
                    Error ?? "Controller scheduling completed without an outer error." });
            ReportDirectory = report.ReportDirectory;
        }
        private static void HandleFailure(Exception error)
        {
            Error = "모델 실행/보고서 기록 중 오류: " + QAReportWriter.Sanitize(error.Message);
            Unsubscribe();
            try
            {
                // Cancel is consumed before the next atomic model event. Never leave a running flag
                // with no update subscription, and never retry a failed report writer implicitly.
                if (session != null && !session.IsTerminal) { session.RequestCancel(); session.Step(1); }
                if (session != null && session.IsTerminal && !reportAttempted) Complete();
            }
            catch (Exception ending) { Error += " / 종료 기록: " + QAReportWriter.Sanitize(ending.Message); }
            finally { faulted = true; Unsubscribe(); }
        }
        private static void Unsubscribe()
        {
            EditorApplication.update -= Tick;
            AssemblyReloadEvents.beforeAssemblyReload -= Stop;
        }
    }
}
#endif
