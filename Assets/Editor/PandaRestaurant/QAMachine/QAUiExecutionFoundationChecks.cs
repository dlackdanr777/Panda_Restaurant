#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable]
    public sealed class QAUiFoundationCheckResult
    {
        public string Name, SemanticRequirement;
        public QAIterationResult Verification;
        public List<QAUiSessionSnapshot> Sessions = new List<QAUiSessionSnapshot>();
    }

    [Serializable]
    public sealed class QAUiFoundationCheckReport
    {
        public string Scope = "04A0 tool-only executor checks; no production UI execution";
        public string CaseCountBasis = "Six required semantics, with execution exception and cleanup failure checked separately: seven checks, once each; twelve internal session snapshots include the cleanup-time cancellation regression.";
        public string ProductionReadiness = QAUiExecutionFoundation.ProductionReadiness;
        public string ProductionSourceContract = QAUiExecutionFoundation.ProductionSourceContract;
        public int Pass, Fail, ProductionCalls, ActualProductionUiRuns;
        public List<QAUiFoundationCheckResult> Cases = new List<QAUiFoundationCheckResult>();
        public List<string> Limitations = new List<string> {
            "Signals, clock and owned release actions are supplied by the test-only boundary; the same implemented executor handles every check.",
            "PASS here means the tool correctly handled the injected situation. Session BLOCKED/INCONCLUSIVE/FAIL statuses are expected evidence, not gameplay findings.",
            "No production object, asset, font, EventSystem, singleton, account, store, SDK, PlayerPrefs, scene or Play mode is used.",
            "No animation, frame rate, real input, actual UI appearance or production timeout has been validated.",
            "The executor is cooperative and synchronous. It does not preempt blocked code or prove cross-thread callback safety."
        };
    }

    public static class QAUiExecutionFoundationChecks
    {
        sealed class ManualClock : IQAUiClock
        {
            public double Now { get; private set; }
            public void Advance(double seconds)
            {
                if (seconds < 0 || double.IsNaN(seconds) || double.IsInfinity(seconds)) throw new ArgumentOutOfRangeException("seconds");
                Now += seconds;
            }
        }

        // This boundary represents external signals and ownership obligations only.
        // It contains no game state, exchange projection, balance or animation rules.
        sealed class TestBoundary : IQAUiLifecycleBoundary
        {
            public bool AutoObserve = true, ThrowOnOpen, ThrowOnSubscriptionRelease;
            public int PrepareCalls, OpenCalls, CloseCalls, ResourceReleases, SubscriptionReleases, ExternalCallbackReleases;
            public Action<QAUiSignal> LastOpen;
            public Action BeforeRelease;
            public void Prepare(QAUiSessionServices services)
            {
                PrepareCalls++;
                services.Own(QAUiOwnedKind.Resource, "ui_owned_object", "test-owned resource", () => {
                    if (BeforeRelease != null) BeforeRelease();
                    ResourceReleases++;
                });
                services.Own(QAUiOwnedKind.Subscription, "session_callbacks", "test-owned subscription", () => {
                    if (BeforeRelease != null) BeforeRelease();
                    SubscriptionReleases++;
                    if (ThrowOnSubscriptionRelease) throw new InvalidOperationException("Injected owned subscription cleanup failure");
                });
                services.Own(QAUiOwnedKind.Callback, "session_callbacks", "test-owned external callback lease", () => {
                    if (BeforeRelease != null) BeforeRelease();
                    ExternalCallbackReleases++;
                });
            }
            public void RequestOpen(Action<QAUiSignal> observe)
            {
                OpenCalls++; LastOpen = observe;
                if (ThrowOnOpen) throw new InvalidOperationException("Injected open boundary exception");
                if (AutoObserve) observe(QAUiSignal.EntranceObserved);
            }
            public void RequestClose(Action<QAUiSignal> observe)
            {
                CloseCalls++;
                if (AutoObserve) observe(QAUiSignal.ClosedObserved);
            }
        }

        public static QAUiFoundationCheckReport Run()
        {
            var report = new QAUiFoundationCheckReport();
            RunCheck(report, "04A0-01-required-dependency-block", "1: required unknown/mutable dependencies block before any entry call", CheckDependencyBlock);
            RunCheck(report, "04A0-02-owned-lifecycle", "2: prepare, two explicit entrances, two closes, ownership cleanup and records", CheckLifecycle);
            RunCheck(report, "04A0-03-cancel", "3: cancellation performs owned cleanup exactly once before ending", CheckCancellation);
            RunCheck(report, "04A0-04-timeout", "4: controlled test deadline records INCONCLUSIVE and cleanup", CheckTimeout);
            RunCheck(report, "04A0-05-stale-callback", "5: an ended session's late callback cannot mutate the new session", CheckStaleCallback);
            RunCheck(report, "04A0-06-execution-exception", "6a: boundary exception cannot be hidden by PASS", CheckException);
            RunCheck(report, "04A0-07-cleanup-failure", "6b: cleanup failure cannot be hidden by PASS; remaining releases continue", CheckCleanupFailure);
            foreach (var item in report.Cases)
            {
                if (item.Verification.Status == QAStatus.PASS.ToString()) report.Pass++; else report.Fail++;
                foreach (var session in item.Sessions) report.ProductionCalls += session.ProductionEntryCalls;
            }
            // There is no production invocation implementation in this stage.
            report.ActualProductionUiRuns = 0;
            return report;
        }

        static void RunCheck(QAUiFoundationCheckReport report, string id, string requirement,
            Action<QAIterationContext, QAUiFoundationCheckResult> check)
        {
            var context = new QAIterationContext { ScenarioId = id, Iteration = 1, Mode = QAMode.Normal };
            var result = new QAUiFoundationCheckResult { Name = id, SemanticRequirement = requirement };
            var timer = Stopwatch.StartNew();
            try
            {
                context.Record("ui.foundation.semantic", id, requirement, "Runs the actual QAUiExecutionSession with a test-only boundary");
                check(context, result);
                if (context.Status == QAStatus.PASS) context.Summary = "Tool-only executor invariant satisfied; production UI not executed.";
            }
            catch (Exception error)
            {
                context.Check(false, "Tool check threw unexpectedly", "No uncaught check exception", error.GetType().Name + ": " + error.Message);
                context.StackTrace = error.StackTrace;
            }
            timer.Stop();
            result.Verification = new QAIterationResult { ScenarioId = id, Status = context.Status.ToString(), Summary = context.Summary,
                Expected = context.Expected, Actual = context.Actual, BaseSeed = 0, Seed = 0, Iteration = 1,
                PurchaseRequests = 0, AcquisitionCount = 0, Milliseconds = timer.Elapsed.TotalMilliseconds,
                Actions = new List<QAActionRecord>(context.Actions) };
            report.Cases.Add(result);
        }

        static QAUiScenarioPlan ToolPlan(QAUiDependencyOwnership resourceOwnership = QAUiDependencyOwnership.SessionOwned)
        {
            return new QAUiScenarioPlan("tool.ui.token-exchange.lifecycle", false, 0.5,
                "Controlled test-only 0.5-second stage deadline, not a production animation deadline", new[] {
                    new QAUiDependency("ui_owned_object", resourceOwnership, true, "Test-only pure managed ownership token; no Unity object"),
                    new QAUiDependency("authored_assets_readonly", QAUiDependencyOwnership.VerifiedReadOnly, true, "Immutable source contract text only; no asset read"),
                    new QAUiDependency("session_callbacks", QAUiDependencyOwnership.SessionOwned, true, "Session-owned release actions and callback gates")
                });
        }

        static QAUiExecutionSession Session(TestBoundary boundary, ManualClock clock,
            QAUiDependencyOwnership ownership = QAUiDependencyOwnership.SessionOwned)
        { return new QAUiExecutionSession(ToolPlan(ownership), boundary, clock, new QAIterationContext()); }

        static void Pump(QAUiExecutionSession session)
        {
            for (int step = 0; step < 32 && !session.IsEnded; step++) session.Tick();
            if (!session.IsEnded)
            {
                session.Cancel("Tool check step budget exhausted");
                throw new InvalidOperationException("Check step budget reached without terminal state.");
            }
        }

        static QAUiSessionSnapshot Save(QAUiFoundationCheckResult result, QAUiExecutionSession session)
        {
            var snapshot = session.Snapshot(); result.Sessions.Add(snapshot); return snapshot;
        }

        static void AssertOwnedReleased(QAIterationContext check, QAUiSessionSnapshot snapshot, TestBoundary boundary)
        {
            bool released = snapshot.CleanupAttempted && !snapshot.CleanupFailed && snapshot.CleanupPasses == 1;
            foreach (var entry in snapshot.Ownership) released &= entry.ReleaseAttempts == 1 && entry.Released;
            check.Check(released, "Every owned obligation released exactly once", "All owned records: one successful attempt; one cleanup pass",
                "cleanup=" + snapshot.CleanupPasses + ", owned=" + snapshot.Ownership.Count + ", cleanupFailed=" + snapshot.CleanupFailed);
            check.Check(boundary.ResourceReleases == 1 && boundary.SubscriptionReleases == 1 && boundary.ExternalCallbackReleases == 1,
                "Boundary release counters", "resource=1 subscription=1 callback=1",
                "resource=" + boundary.ResourceReleases + " subscription=" + boundary.SubscriptionReleases + " callback=" + boundary.ExternalCallbackReleases);
        }

        static void CheckDependencyBlock(QAIterationContext check, QAUiFoundationCheckResult result)
        {
            foreach (var ownership in new[] { QAUiDependencyOwnership.Unknown, QAUiDependencyOwnership.RuntimeOwnedMutable })
            {
                var boundary = new TestBoundary(); var session = Session(boundary, new ManualClock(), ownership);
                session.Tick();
                var state = Save(result, session);
                check.Check(state.Status == "BLOCKED" && state.Ended && !state.Started && state.Ownership.Count == 0,
                    "Required dependency blocks before preparation: " + ownership, "BLOCKED, not started, no resources", state.Status + "; started=" + state.Started);
                check.Check(boundary.PrepareCalls == 0 && boundary.OpenCalls == 0 && boundary.CloseCalls == 0 && state.ProductionEntryCalls == 0,
                    "No boundary entry after dependency rejection", "prepare/open/close/production=0",
                    boundary.PrepareCalls + "/" + boundary.OpenCalls + "/" + boundary.CloseCalls + "/" + state.ProductionEntryCalls);
            }
            var production = QAUiExecutionFoundation.CreateProductionSession(new QAIterationContext(), new ManualClock());
            production.Tick();
            var declared = Save(result, production);
            check.Check(declared.Status == "BLOCKED" && !declared.Started && declared.ProductionEntryCalls == 0 && declared.PrepareCalls == 0,
                "Declared production adapter remains fail-closed", "BLOCKED before constructor/getter/Bind/activation entry", declared.Status + "; calls=" + declared.ProductionEntryCalls);
            check.Check(declared.Dependencies.Count == 8, "Production dependency declarations retained", "8 explicit dependency declarations", declared.Dependencies.Count.ToString());
            check.Check(!declared.StageTimeoutSeconds.HasValue, "Unknown production deadline remains null", "No fabricated production deadline", declared.StageTimeoutSeconds.HasValue ? declared.StageTimeoutSeconds.Value.ToString() : "null");
        }

        static void CheckLifecycle(QAIterationContext check, QAUiFoundationCheckResult result)
        {
            var clock = new ManualClock(); var boundary = new TestBoundary { AutoObserve = false };
            var session = Session(boundary, clock);
            bool cleanupBeforeEnd = true;
            boundary.BeforeRelease = () => { var current = session.Snapshot(); cleanupBeforeEnd &= current.Stage == "Cleanup" && !current.Ended && !current.LifecycleCompleted && current.Status != "PASS"; };
            try
            {
                session.Tick(); session.Tick();
                clock.Advance(0.25); session.Tick();
                var waiting = session.Snapshot();
                check.Check(waiting.Stage == "ObserveEntrance" && waiting.AcceptedSignals == 0 && waiting.Status != "PASS",
                    "Time alone cannot confirm entrance", "Waiting for an explicit boundary observation", waiting.Stage + "; observed=" + waiting.AcceptedSignals);
                boundary.AutoObserve = true; boundary.LastOpen(QAUiSignal.EntranceObserved);
                Pump(session);
                var state = Save(result, session);
                check.Check(state.Status == "PASS" && state.Ended && state.LifecycleCompleted && state.Outcome == "Completed",
                    "Normal lifecycle ends only after cleanup", "PASS / Completed / ENDED", state.Status + "/" + state.Outcome + "/" + state.Phase);
                check.Check(state.PrepareCalls == 1 && state.OpenCalls == 2 && state.CloseCalls == 2 && state.AcceptedSignals == 4 && state.ProductionEntryCalls == 0,
                    "Actual executor dispatch and observation counts", "prepare1 open2 close2 explicitSignals4 production0",
                    state.PrepareCalls + "/" + state.OpenCalls + "/" + state.CloseCalls + "/" + state.AcceptedSignals + "/" + state.ProductionEntryCalls);
                var expected = "Preparing,OpenRequested,ObserveEntrance,CloseRequested,ObserveClosed,ReenterRequested,ObserveReentry,FinalClose,Cleanup,Ended";
                check.Check(string.Join(",", state.Stages.ToArray()) == expected, "Fixed lifecycle stage order", expected, string.Join(",", state.Stages.ToArray()));
                check.Check(cleanupBeforeEnd, "No premature completion during owned cleanup", "Cleanup stage with non-PASS status during every release", cleanupBeforeEnd.ToString());
                check.Check(state.Ownership.Count == 7 && state.Actions.Count < 200, "Owned callback and resource records fit common evidence cap", "3 boundary obligations + 4 observation callbacks; below 200 actions", "owned=" + state.Ownership.Count + "; actions=" + state.Actions.Count);
                AssertOwnedReleased(check, state, boundary);
            }
            finally { if (!session.IsEnded) session.Cancel("Check cleanup"); }
        }

        static void CheckCancellation(QAIterationContext check, QAUiFoundationCheckResult result)
        {
            var boundary = new TestBoundary { AutoObserve = false }; var session = Session(boundary, new ManualClock());
            session.Tick(); session.Tick(); session.Cancel("Injected cancellation while awaiting entrance");
            session.Cancel("Repeated cancellation must be inert"); session.Dispose(); session.Dispose(); session.Tick();
            var state = Save(result, session);
            check.Check(state.Cancelled && state.Status == "INCONCLUSIVE" && state.Outcome == "Cancelled" && !state.LifecycleCompleted && state.Ended,
                "Cancellation is distinct from PASS", "Cancelled / INCONCLUSIVE / ENDED after cleanup", state.Outcome + "/" + state.Status + "/" + state.Phase);
            check.Check(state.CloseCalls == 0 && !state.TimedOut && !state.ExecutionException,
                "Cancellation does not invent a close observation", "No close call, timeout or execution exception", "close=" + state.CloseCalls);
            AssertOwnedReleased(check, state, boundary);
            var cleanupBoundary = new TestBoundary(); var cleanupSession = Session(cleanupBoundary, new ManualClock());
            cleanupBoundary.BeforeRelease = () => cleanupSession.Cancel("Injected cancellation from an owned release callback");
            Pump(cleanupSession); cleanupSession.Dispose(); cleanupSession.Dispose();
            var cleanupState = Save(result, cleanupSession);
            check.Check(cleanupState.CancellationRequested && cleanupState.Cancelled && cleanupState.Status == "INCONCLUSIVE"
                && cleanupState.Outcome == "Cancelled" && !cleanupState.LifecycleCompleted && cleanupState.Ended,
                "Cleanup-time cancellation survives finalization", "Requested cancellation / Cancelled / INCONCLUSIVE after cleanup",
                cleanupState.CancellationRequested + "/" + cleanupState.Outcome + "/" + cleanupState.Status);
            check.Check(cleanupState.AcceptedSignals == 4 && cleanupState.Reason.Contains("owned release callback"),
                "Successful observations cannot erase cleanup-time cancellation", "Four observations retained; terminal reason is cancellation", "signals=" + cleanupState.AcceptedSignals + "; " + cleanupState.Reason);
            AssertOwnedReleased(check, cleanupState, cleanupBoundary);
        }

        static void CheckTimeout(QAIterationContext check, QAUiFoundationCheckResult result)
        {
            var clock = new ManualClock(); var boundary = new TestBoundary { AutoObserve = false }; var session = Session(boundary, clock);
            session.Tick(); session.Tick(); clock.Advance(0.5); session.Tick(); session.Tick();
            var state = Save(result, session);
            check.Check(state.TimedOut && !state.Cancelled && state.Status == "INCONCLUSIVE" && state.Outcome == "TimedOut" && !state.LifecycleCompleted && state.Ended,
                "Controlled deadline records a limit, not a game failure", "TimedOut / INCONCLUSIVE / ENDED", state.Outcome + "/" + state.Status + "/" + state.Phase);
            check.Check(state.AcceptedSignals == 0 && state.ElapsedSeconds == 0.5 && state.Reason.Contains("ObserveEntrance") && state.TimeoutBasis.Contains("test-only"),
                "Timeout evidence retains unobserved stage and test-only source", "0 observations; 0.5 seconds; ObserveEntrance; test-only deadline", state.Reason + "; " + state.ElapsedSeconds + "; " + state.TimeoutBasis);
            AssertOwnedReleased(check, state, boundary);
        }

        static void CheckStaleCallback(QAIterationContext check, QAUiFoundationCheckResult result)
        {
            var oldBoundary = new TestBoundary { AutoObserve = false }; var oldSession = Session(oldBoundary, new ManualClock());
            var newBoundary = new TestBoundary { AutoObserve = false }; var newSession = Session(newBoundary, new ManualClock());
            try
            {
                oldSession.Tick(); oldSession.Tick(); var late = oldBoundary.LastOpen; oldSession.Cancel("Old session ended");
                newSession.Tick(); newSession.Tick();
                var before = newSession.Snapshot();
                late(QAUiSignal.EntranceObserved);
                var after = newSession.Snapshot(); var oldState = oldSession.Snapshot();
                check.Check(before.SessionId != oldState.SessionId && before.SessionId == after.SessionId && before.Stage == after.Stage && before.AcceptedSignals == after.AcceptedSignals && before.Actions.Count == after.Actions.Count && before.Ownership.Count == after.Ownership.Count,
                    "Ended session callback cannot mutate new session", "New session identity, stage, observations, actions and ownership unchanged", "new=" + after.SessionId + "; stage=" + after.Stage + "; signals=" + after.AcceptedSignals);
                check.Check(oldState.StaleCallbacksRejected == 1 && oldState.Status == "INCONCLUSIVE" && oldState.Outcome == "Cancelled" && oldState.CleanupPasses == 1,
                    "Old callback rejection is observable without reopening old session", "One ignored callback; terminal cancellation preserved", "ignored=" + oldState.StaleCallbacksRejected + "; " + oldState.Outcome);
                newBoundary.AutoObserve = true; newBoundary.LastOpen(QAUiSignal.EntranceObserved); Pump(newSession);
                var final = Save(result, newSession); Save(result, oldSession);
                check.Check(final.Status == "PASS" && final.AcceptedSignals == 4, "New session progresses only on its own signals", "PASS with four current-session observations", final.Status + "; signals=" + final.AcceptedSignals);
                AssertOwnedReleased(check, final, newBoundary); AssertOwnedReleased(check, oldState, oldBoundary);
            }
            finally
            {
                if (!oldSession.IsEnded) oldSession.Cancel("Check cleanup");
                if (!newSession.IsEnded) newSession.Cancel("Check cleanup");
            }
        }

        static void CheckException(QAIterationContext check, QAUiFoundationCheckResult result)
        {
            var boundary = new TestBoundary { ThrowOnOpen = true }; var session = Session(boundary, new ManualClock());
            Pump(session); var state = Save(result, session);
            check.Check(state.ExecutionException && !state.CleanupFailed && state.Status == "FAIL" && state.Outcome == "Exception" && !state.LifecycleCompleted && state.Ended,
                "Execution exception is never hidden by PASS", "Exception / FAIL / cleanup / ENDED", state.Outcome + "/" + state.Status + "/" + state.Phase);
            check.Check(state.AcceptedSignals == 0 && state.Reason.Contains("Injected open boundary exception"),
                "Exception stage has no invented observation", "Original injected exception retained; no accepted signal", state.Reason + "; signals=" + state.AcceptedSignals);
            AssertOwnedReleased(check, state, boundary);
            var retainedContext = new QAIterationContext();
            var assertedBoundary = new TestBoundary();
            var asserted = new QAUiExecutionSession(ToolPlan(), assertedBoundary, new ManualClock(), retainedContext);
            assertedBoundary.BeforeRelease = () => retainedContext.Check(false, "Injected retained-context assertion", "Preserve failure", "Injected failure during release");
            Pump(asserted); var assertedState = Save(result, asserted);
            check.Check(assertedState.Status == "FAIL" && assertedState.Outcome == "ContextRejected" && !assertedState.LifecycleCompleted,
                "Finalization preserves a failure raised through the retained context", "FAIL survives successful observations and release actions", assertedState.Status + "/" + assertedState.Outcome);
            AssertOwnedReleased(check, assertedState, assertedBoundary);
        }

        static void CheckCleanupFailure(QAIterationContext check, QAUiFoundationCheckResult result)
        {
            var boundary = new TestBoundary { ThrowOnSubscriptionRelease = true }; var session = Session(boundary, new ManualClock());
            boundary.BeforeRelease = () => session.Cancel("Cancellation cannot hide an owned cleanup failure");
            Pump(session); session.Cancel("No retry after terminal cleanup failure"); session.Tick();
            var state = Save(result, session);
            check.Check(state.CleanupFailed && !state.ExecutionException && state.CancellationRequested && !state.Cancelled
                && state.Status == "FAIL" && state.Outcome == "CleanupFailed" && !state.LifecycleCompleted && state.Ended,
                "Cleanup failure overrides otherwise completed lifecycle", "CleanupFailed / FAIL / not completed / ENDED", state.Outcome + "/" + state.Status + "/" + state.Phase);
            int failed = 0; bool once = true;
            foreach (var entry in state.Ownership) { once &= entry.ReleaseAttempts == 1; if (!entry.Released && !string.IsNullOrEmpty(entry.Error)) failed++; }
            check.Check(once && failed == 1 && state.CleanupPasses == 1 && boundary.ResourceReleases == 1 && boundary.SubscriptionReleases == 1 && boundary.ExternalCallbackReleases == 1,
                "Failure preserves remaining cleanup attempts and does not retry", "Each obligation attempted once; one explicit failure; other releases complete",
                "failed=" + failed + "; cleanupPasses=" + state.CleanupPasses + "; resource/subscription/callback=" + boundary.ResourceReleases + "/" + boundary.SubscriptionReleases + "/" + boundary.ExternalCallbackReleases);
            check.Check(state.AcceptedSignals == 4 && state.Reason.Contains("No automatic retry or global recovery"),
                "Cleanup outcome remains separate from successful observations", "Four observations do not erase cleanup failure", "signals=" + state.AcceptedSignals + "; " + state.Reason);
        }
    }
}
#endif
