#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;

namespace PandaRestaurant.Editor.QAMachine
{
    public enum QAUiDependencyOwnership { SessionOwned = 1, VerifiedReadOnly = 2, RuntimeOwnedMutable = 3, Unknown = 4 }
    public enum QAUiStage { Preparing, OpenRequested, ObserveEntrance, CloseRequested, ObserveClosed, ReenterRequested, ObserveReentry, FinalClose, Cleanup, Ended }
    public enum QAUiSignal { EntranceObserved, ClosedObserved }
    public enum QAUiOwnedKind { Resource, Subscription, Callback }

    [Serializable]
    public sealed class QAUiDependency
    {
        public string Id { get; private set; }
        public QAUiDependencyOwnership Ownership { get; private set; }
        public bool Required { get; private set; }
        public string Evidence { get; private set; }
        public QAUiDependency(string id, QAUiDependencyOwnership ownership, bool required, string evidence)
        { Id = id; Ownership = ownership; Required = required; Evidence = evidence; }
        internal QAUiDependency Copy() { return new QAUiDependency(Id, Ownership, Required, Evidence); }
    }

    // This is a frozen, single lifecycle plan, not a general scenario language.
    public sealed class QAUiScenarioPlan
    {
        readonly List<QAUiDependency> dependencies;
        public string ScenarioId { get; private set; }
        public bool IsProduction { get; private set; }
        public double? StageTimeoutSeconds { get; private set; }
        public string TimeoutBasis { get; private set; }
        public IReadOnlyList<QAUiDependency> Dependencies { get { return dependencies.AsReadOnly(); } }
        public QAUiScenarioPlan(string scenarioId, bool isProduction, double? stageTimeoutSeconds,
            string timeoutBasis, IEnumerable<QAUiDependency> declarations)
        {
            if (string.IsNullOrEmpty(scenarioId)) throw new ArgumentException("Scenario ID required.");
            if ((!isProduction && !stageTimeoutSeconds.HasValue) || (stageTimeoutSeconds.HasValue &&
                (double.IsNaN(stageTimeoutSeconds.Value) || double.IsInfinity(stageTimeoutSeconds.Value) || stageTimeoutSeconds.Value <= 0)))
                throw new ArgumentOutOfRangeException("stageTimeoutSeconds");
            ScenarioId = scenarioId; IsProduction = isProduction;
            StageTimeoutSeconds = stageTimeoutSeconds; TimeoutBasis = timeoutBasis ?? "Unspecified";
            dependencies = new List<QAUiDependency>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var declaration in declarations ?? new QAUiDependency[0])
            {
                if (declaration == null || string.IsNullOrEmpty(declaration.Id) || !ids.Add(declaration.Id))
                    throw new ArgumentException("Dependency IDs must be non-empty and unique.");
                dependencies.Add(declaration.Copy());
            }
        }
        internal QAUiScenarioPlan Copy()
        { return new QAUiScenarioPlan(ScenarioId, IsProduction, StageTimeoutSeconds, TimeoutBasis, dependencies); }
    }

    public interface IQAUiClock { double Now { get; } }

    // Boundary implementations must be inert when constructed. 04A0 supplies only a
    // test boundary and an inert, fail-closed production declaration. No UI is simulated.
    public interface IQAUiLifecycleBoundary
    {
        void Prepare(QAUiSessionServices services);
        void RequestOpen(Action<QAUiSignal> observe);
        void RequestClose(Action<QAUiSignal> observe);
    }

    // Implemented only by the sealed, audited owned production boundary. The public
    // constructor below remains fail-closed even for an optimistic implementation.
    internal interface IQAUiVerifiedProductionBoundary : IQAUiLifecycleBoundary
    {
        bool ValidatePreparedReadiness(out string reason);
        void Tick(float deltaSeconds);
    }

    public sealed class QAUiSessionServices
    {
        readonly Action<QAUiOwnedKind, string, string, Action> own;
        public string SessionId { get; private set; }
        internal QAUiSessionServices(string sessionId, Action<QAUiOwnedKind, string, string, Action> register)
        { SessionId = sessionId; own = register; }
        public void Own(QAUiOwnedKind kind, string dependencyId, string label, Action release)
        { own(kind, dependencyId, label, release); }
    }

    [Serializable]
    public sealed class QAUiOwnershipRecord
    {
        public string Kind, DependencyId, Label;
        public int ReleaseAttempts;
        public bool Released;
        public string Error;
    }

    [Serializable]
    public sealed class QAUiSessionSnapshot
    {
        public string SessionId, ScenarioId, Stage, Phase, Outcome, Status, Reason, TimeoutBasis;
        public bool IsProduction, Started, LifecycleCompleted, CancellationRequested, Cancelled, TimedOut, ExecutionException, CleanupAttempted, CleanupFailed, Ended;
        public int PrepareCalls, OpenCalls, CloseCalls, ProductionEntryCalls, AcceptedSignals, RejectedSignals, StaleCallbacksRejected, CleanupPasses;
        public double ElapsedSeconds, CleanupElapsedSeconds;
        public bool ProductionAuthorized;
        public double? StageTimeoutSeconds;
        public List<string> Stages = new List<string>();
        public List<QAUiDependency> Dependencies = new List<QAUiDependency>();
        public List<QAUiOwnershipRecord> Ownership = new List<QAUiOwnershipRecord>();
        public List<QAActionRecord> Actions = new List<QAActionRecord>();
    }

    // Cooperative synchronous executor: callbacks and Tick must run on the owning
    // caller thread. It does not claim to preempt a blocked external call or validate
    // Unity PlayerLoop timing. Only explicit observations advance observation stages.
    public sealed class QAUiExecutionSession : IDisposable
    {
        sealed class Owned
        {
            public QAUiOwnershipRecord Record;
            public Action Release;
        }
        readonly QAUiScenarioPlan plan;
        readonly IQAUiLifecycleBoundary boundary;
        readonly IQAUiClock clock;
        readonly QAIterationContext context;
        readonly List<Owned> owned = new List<Owned>();
        readonly List<string> stages = new List<string>();
        readonly string sessionId = Guid.NewGuid().ToString("N");
        readonly double beganAt;
        readonly bool productionAuthorized;
        readonly bool singlePass;
        readonly double productionDeadline;
        double cleanupElapsedSeconds;
        double stageAt, lastNow;
        QAUiStage stage;
        string outcome = "NotStarted", reason = "Waiting for dependency preflight";
        bool started, completed, cancelled, timedOut, executionException, cleanupAttempted, cleanupFailed;
        bool signalObserved, finalCloseRequested, ticking, cancellationRequested;
        string cancellationReason;
        int callbackGeneration, prepareCalls, openCalls, closeCalls, productionEntryCalls;
        int acceptedSignals, rejectedSignals, staleCallbacks, cleanupPasses;

        public string SessionId { get { return sessionId; } }
        public QAUiStage Stage { get { return stage; } }
        public bool IsEnded { get { return stage == QAUiStage.Ended; } }
        public QAUiScenarioPlan FixedPlan { get { return plan.Copy(); } }

        public QAUiExecutionSession(QAUiScenarioPlan sourcePlan, IQAUiLifecycleBoundary sourceBoundary,
            IQAUiClock sourceClock, QAIterationContext iteration)
            : this(sourcePlan, sourceBoundary, sourceClock, iteration, false) { }

        internal static QAUiExecutionSession CreateVerified(QAUiTokenExchangeBoundary sourceBoundary,
            IQAUiClock sourceClock, QAIterationContext iteration)
        {
            if (sourceBoundary == null) throw new ArgumentNullException(nameof(sourceBoundary));
            return new QAUiExecutionSession(QAUiTokenExchangeBoundary.CreatePlan(), sourceBoundary, sourceClock, iteration, true);
        }

        internal static QAUiExecutionSession CreateVerified(QAUiShopBoundary sourceBoundary,
            IQAUiClock sourceClock, QAIterationContext iteration)
        {
            if (sourceBoundary == null) throw new ArgumentNullException(nameof(sourceBoundary));
            return new QAUiExecutionSession(QAUiShopBoundary.CreatePlan(), sourceBoundary, sourceClock, iteration, true, true);
        }

        QAUiExecutionSession(QAUiScenarioPlan sourcePlan, IQAUiLifecycleBoundary sourceBoundary,
            IQAUiClock sourceClock, QAIterationContext iteration, bool trustedProductionFactory, bool onePass = false)
        {
            if (sourcePlan == null || sourceBoundary == null || sourceClock == null || iteration == null)
                throw new ArgumentNullException("Session arguments");
            plan = sourcePlan.Copy(); boundary = sourceBoundary; clock = sourceClock; context = iteration;
            productionAuthorized = trustedProductionFactory && (sourceBoundary is QAUiTokenExchangeBoundary || sourceBoundary is QAUiShopBoundary);
            singlePass = productionAuthorized && onePass && sourceBoundary is QAUiShopBoundary;
            productionDeadline = singlePass ? 120 : 60;
            if (context.Actions.Count != 0 || context.Status != QAStatus.PASS)
                throw new ArgumentException("Use a fresh QAIterationContext for this dedicated tool session.");
            beganAt = lastNow = stageAt = clock.Now;
            if (double.IsNaN(beganAt) || double.IsInfinity(beganAt)) throw new ArgumentException("Clock must be finite.");
            context.ScenarioId = plan.ScenarioId;
            context.Mark(QAStatus.NOT_RUN, "UI lifecycle has not completed.");
            Enter(QAUiStage.Preparing);
        }

        public void Tick()
        {
            if (IsEnded) return;
            if (ticking) throw new InvalidOperationException("Reentrant Tick is not supported.");
            ticking = true;
            try
            {
                double previousNow = lastNow;
                var now = ReadClock();
                if (cancellationRequested) { FinishCancellation(); return; }
                if (productionAuthorized && started && now - beganAt >= productionDeadline)
                { timedOut = true; Finish(QAStatus.INCONCLUSIVE, "TimedOut", "Owned UI observation exceeded its total " + productionDeadline.ToString(CultureInfo.InvariantCulture) + " second deadline."); return; }
                if (stage != QAUiStage.Preparing && plan.StageTimeoutSeconds.HasValue && now - stageAt >= plan.StageTimeoutSeconds.Value)
                {
                    timedOut = true;
                    Finish(QAStatus.INCONCLUSIVE, "TimedOut", "Test-controlled stage deadline reached: " + stage);
                    return;
                }
                if (productionAuthorized && started && boundary is IQAUiVerifiedProductionBoundary pump)
                {
                    pump.Tick((float)Math.Max(0, now - previousNow));
                    if (cancellationRequested) { FinishCancellation(); return; }
                }
                switch (stage)
                {
                    case QAUiStage.Preparing:
                        if (!DependenciesReady()) { Finish(QAStatus.BLOCKED, "Blocked", reason); break; }
                        // Production readiness is intentionally not overridable by a
                        // caller supplying optimistic dependency declarations.
                        if (plan.IsProduction && !productionAuthorized)
                        { Finish(QAStatus.BLOCKED, "Blocked", QAUiExecutionFoundation.ProductionReadiness); break; }
                        if (productionAuthorized && (!(boundary is IQAUiVerifiedProductionBoundary verified) ||
                            !verified.ValidatePreparedReadiness(out reason)))
                        { Finish(QAStatus.BLOCKED, "Blocked", reason ?? "Verified production readiness failed."); break; }
                        started = true; outcome = "Running";
                        prepareCalls++; DispatchRecord("prepare");
                        boundary.Prepare(new QAUiSessionServices(sessionId, Own));
                        Enter(QAUiStage.OpenRequested);
                        break;
                    case QAUiStage.OpenRequested:
                        RequestOpen(QAUiStage.ObserveEntrance); break;
                    case QAUiStage.ObserveEntrance:
                        if (signalObserved) Enter(QAUiStage.CloseRequested); break;
                    case QAUiStage.CloseRequested:
                        RequestClose(false); break;
                    case QAUiStage.ObserveClosed:
                        if (signalObserved)
                        {
                            if (singlePass) Finish(QAStatus.PASS, "Completed", "Owned shop observations and one close explicitly completed.");
                            else Enter(QAUiStage.ReenterRequested);
                        }
                        break;
                    case QAUiStage.ReenterRequested:
                        RequestOpen(QAUiStage.ObserveReentry); break;
                    case QAUiStage.ObserveReentry:
                        if (signalObserved) Enter(QAUiStage.FinalClose); break;
                    case QAUiStage.FinalClose:
                        if (!finalCloseRequested) RequestClose(true);
                        else if (signalObserved) Finish(QAStatus.PASS, "Completed", "Both entrances and both closes explicitly observed.");
                        break;
                }
            }
            catch (Exception error)
            {
                executionException = true;
                context.Record("ui.exception", stage.ToString(), "No exception", error.GetType().Name + ": " + error.Message);
                context.StackTrace = error.StackTrace;
                Finish(QAStatus.FAIL, "Exception", error.GetType().Name + ": " + error.Message);
            }
            finally
            {
                ticking = false;
                if (cancellationRequested && !IsEnded) FinishCancellation();
            }
        }

        public void Cancel(string cancellationMessage = "Tool session cancelled")
        {
            if (IsEnded) return;
            if (!cancellationRequested)
            {
                cancellationRequested = true; cancellationReason = cancellationMessage;
                context.Record("ui.cancel.requested", sessionId, "Finalize only after owned cleanup; failures retain priority", cancellationMessage ?? "Tool session cancelled");
            }
            if (!ticking && !cleanupAttempted) FinishCancellation();
        }

        public void Dispose() { Cancel("Owner disposed"); }

        void FinishCancellation()
        {
            Finish(QAStatus.INCONCLUSIVE, "Cancelled", cancellationReason ?? "Tool session cancelled");
        }

        bool DependenciesReady()
        {
            bool ready = true;
            var blockers = new List<string>();
            bool callbacksOwned = false;
            foreach (var item in plan.Dependencies)
            {
                var allowed = item.Ownership == QAUiDependencyOwnership.SessionOwned || item.Ownership == QAUiDependencyOwnership.VerifiedReadOnly;
                context.Record("ui.dependency", item.Id, "Required dependencies: owned or verified read-only",
                    ((int)item.Ownership).ToString(CultureInfo.InvariantCulture) + " " + item.Ownership + "; " + item.Evidence);
                if (item.Id == "session_callbacks" && item.Ownership == QAUiDependencyOwnership.SessionOwned) callbacksOwned = true;
                if (item.Required && (!allowed || string.IsNullOrEmpty(item.Evidence)))
                { ready = false; blockers.Add(item.Id + "=" + item.Ownership); }
            }
            if (!callbacksOwned) { ready = false; blockers.Add("session_callbacks must be session-owned"); }
            if (!ready) reason = "Blocked before boundary preparation: " + string.Join("; ", blockers.ToArray());
            return ready;
        }

        void RequestOpen(QAUiStage observationStage)
        {
            Enter(observationStage);
            var callback = Observation(QAUiSignal.EntranceObserved, observationStage);
            openCalls++; DispatchRecord("open");
            boundary.RequestOpen(callback);
        }

        void RequestClose(bool final)
        {
            if (final) { signalObserved = false; finalCloseRequested = true; }
            else Enter(QAUiStage.ObserveClosed);
            var callback = Observation(QAUiSignal.ClosedObserved, final ? QAUiStage.FinalClose : QAUiStage.ObserveClosed);
            closeCalls++; DispatchRecord("close");
            boundary.RequestClose(callback);
        }

        Action<QAUiSignal> Observation(QAUiSignal expectedSignal, QAUiStage expectedStage)
        {
            int generation = ++callbackGeneration;
            string owner = sessionId;
            bool revoked = false, consumed = false;
            Own(QAUiOwnedKind.Callback, "session_callbacks", expectedStage + " observation #" + generation, () => revoked = true);
            return observed =>
            {
                if (revoked || consumed || owner != sessionId || generation != callbackGeneration || IsEnded || stage != expectedStage)
                {
                    staleCallbacks++;
                    context.Record("ui.callback.ignored", owner + "/" + generation, "Old/repeated callback cannot advance a session", stage.ToString());
                    return;
                }
                if (observed != expectedSignal)
                {
                    rejectedSignals++;
                    context.Record("ui.observation.rejected", observed.ToString(), expectedSignal.ToString(), "No stage advancement");
                    return;
                }
                consumed = true; signalObserved = true; acceptedSignals++;
                context.Record("ui.observation", owner + "/" + expectedStage, expectedSignal.ToString(), observed.ToString());
            };
        }

        void Own(QAUiOwnedKind kind, string dependencyId, string label, Action release)
        {
            if (cleanupAttempted || IsEnded) throw new InvalidOperationException("Ownership cannot be added during or after cleanup.");
            QAUiDependency declaration = null;
            foreach (var item in plan.Dependencies) if (item.Id == dependencyId) declaration = item;
            if (declaration == null || declaration.Ownership != QAUiDependencyOwnership.SessionOwned || release == null)
                throw new InvalidOperationException("Only declared session-owned resources may be registered: " + dependencyId);
            owned.Add(new Owned { Record = new QAUiOwnershipRecord { Kind = kind.ToString(), DependencyId = dependencyId, Label = label }, Release = release });
            context.Record("ui.ownership.register", dependencyId, "Session-owned release obligation", kind + ": " + label);
        }

        void DispatchRecord(string action)
        {
            if (plan.IsProduction) productionEntryCalls++;
            context.Record("ui.boundary." + action, sessionId, productionAuthorized ? (singlePass ? "Owned production UI; selected memory-only purchase, no live trade/Play" : "Owned production boundary; no trade or Play") : "Test boundary only; no production UI", stage.ToString());
        }

        double ReadClock()
        {
            double now = clock.Now;
            if (double.IsNaN(now) || double.IsInfinity(now) || now < lastNow)
                throw new InvalidOperationException("Clock must be finite and monotonic.");
            lastNow = now;
            return now;
        }

        void Enter(QAUiStage next)
        {
            stage = next; signalObserved = false;
            // Cleanup must remain possible even when the supplied clock has failed.
            stageAt = lastNow;
            stages.Add(next.ToString());
            context.Record("ui.stage", sessionId, "Explicit lifecycle stage", next.ToString());
        }

        void Finish(QAStatus status, string ending, string detail)
        {
            if (IsEnded || cleanupAttempted) return;
            outcome = ending; reason = detail;
            Enter(QAUiStage.Cleanup);
            cleanupAttempted = true; cleanupPasses++; callbackGeneration++;
            var cleanupTimer = System.Diagnostics.Stopwatch.StartNew();
            for (int index = owned.Count - 1; index >= 0; index--)
            {
                var entry = owned[index];
                if (entry.Record.ReleaseAttempts != 0) continue;
                entry.Record.ReleaseAttempts++;
                try
                {
                    entry.Release(); entry.Record.Released = true;
                    context.Record("ui.cleanup.release", entry.Record.Label, "Release exactly once", "Released");
                }
                catch (Exception error)
                {
                    cleanupFailed = true;
                    entry.Record.Error = error.GetType().Name + ": " + error.Message;
                    context.Record("ui.cleanup.failure", entry.Record.Label, "Release exactly once", entry.Record.Error);
                }
                finally { entry.Release = null; }
            }
            cleanupTimer.Stop(); cleanupElapsedSeconds = cleanupTimer.Elapsed.TotalSeconds;
            if (productionAuthorized && cleanupElapsedSeconds >= 30)
            {
                cleanupFailed = true;
                context.Record("ui.cleanup.timeout", sessionId, "Owned cleanup below 30 seconds", cleanupElapsedSeconds.ToString(CultureInfo.InvariantCulture));
            }
            if (cleanupFailed)
            {
                status = QAStatus.FAIL;
                reason = detail + "; one or more owned releases failed. No automatic retry or global recovery was attempted.";
                outcome = "CleanupFailed";
            }
            // A boundary or release action can retain the dedicated context. Never
            // erase an assertion failure raised there, including during cleanup.
            if (context.Status == QAStatus.FAIL && status != QAStatus.FAIL)
            {
                status = QAStatus.FAIL; outcome = "ContextRejected";
                reason = detail + "; preserved context failure: " + context.Summary;
            }
            else if (status == QAStatus.PASS && context.Status != QAStatus.NOT_RUN && context.Status != QAStatus.PASS)
            {
                status = context.Status; outcome = "ContextRejected";
                reason = detail + "; preserved context verdict: " + context.Summary;
            }
            // A release callback may request cancellation while normal completion
            // is already cleaning up. Observe that request before terminal PASS.
            if (cancellationRequested)
            {
                if (status != QAStatus.FAIL)
                {
                    status = QAStatus.INCONCLUSIVE; outcome = "Cancelled";
                    reason = cancellationReason ?? "Tool session cancelled";
                }
                else reason += "; cancellation requested, failure verdict retained.";
            }
            cancelled = outcome == "Cancelled" && status == QAStatus.INCONCLUSIVE;
            completed = status == QAStatus.PASS && ending == "Completed" && !cleanupFailed;
            // The dedicated context begins NOT_RUN, so successful finalization is
            // assigned only here, after every owned release has been attempted.
            context.Status = status; context.Summary = reason;
            context.Record("ui.session.end", sessionId, "Cleanup before terminal verdict", status + "; " + outcome);
            Enter(QAUiStage.Ended);
        }

        public QAUiSessionSnapshot Snapshot()
        {
            var value = new QAUiSessionSnapshot
            {
                SessionId = sessionId, ScenarioId = plan.ScenarioId, Stage = stage.ToString(),
                Phase = IsEnded ? "ENDED" : "RUNNING", Outcome = outcome, Status = context.Status.ToString(), Reason = reason,
                IsProduction = plan.IsProduction, ProductionAuthorized = productionAuthorized, CleanupElapsedSeconds = cleanupElapsedSeconds, Started = started, LifecycleCompleted = completed, CancellationRequested = cancellationRequested, Cancelled = cancelled,
                TimedOut = timedOut, ExecutionException = executionException, CleanupAttempted = cleanupAttempted,
                CleanupFailed = cleanupFailed, Ended = IsEnded, PrepareCalls = prepareCalls, OpenCalls = openCalls,
                CloseCalls = closeCalls, ProductionEntryCalls = productionEntryCalls, AcceptedSignals = acceptedSignals,
                RejectedSignals = rejectedSignals, StaleCallbacksRejected = staleCallbacks, CleanupPasses = cleanupPasses,
                ElapsedSeconds = Math.Max(0, lastNow - beganAt), StageTimeoutSeconds = plan.StageTimeoutSeconds, TimeoutBasis = plan.TimeoutBasis,
                Stages = new List<string>(stages)
            };
            foreach (var item in plan.Dependencies) value.Dependencies.Add(item.Copy());
            foreach (var item in owned)
                value.Ownership.Add(new QAUiOwnershipRecord { Kind = item.Record.Kind, DependencyId = item.Record.DependencyId,
                    Label = item.Record.Label, ReleaseAttempts = item.Record.ReleaseAttempts, Released = item.Record.Released, Error = item.Record.Error });
            foreach (var action in context.Actions)
                value.Actions.Add(new QAActionRecord { Order = action.Order, Action = action.Action, Input = action.Input, Expected = action.Expected, Actual = action.Actual });
            return value;
        }
    }

    public static class QAUiExecutionFoundation
    {
        public const string ProductionReadiness = "BLOCKED: production UI execution disabled. Sound ownership, inactive host/font/input injection, cleanup and production timeout contracts are not approved.";
        public const string ProductionSourceContract =
            "TokenExchangeView.Bind(theme, snapshot, purchase, refresh, closed); SetVisible(true/false); IsOpen; IsEntering; TickPresentation(float). " +
            "UIGacha.BindCollectionEconomy supplies the actual private ReadExchangeSnapshot projection. " +
            "These existing source members are declarations only: 04A0 never creates, binds, activates, observes or closes a production object. " +
            "SetVisible(false) alone does not invalidate pending purchase replies; ResetSession changes the request generation. No purchases in this lifecycle.";

        public static QAUiScenarioPlan CreateProductionPlan()
        {
            return new QAUiScenarioPlan("tool.ui.token-exchange.lifecycle", true, null,
                "Production deadline is unknown and has not been approved; no production invocation", new[] {
                new QAUiDependency("ui_owned_object", QAUiDependencyOwnership.Unknown, true, "An inactive, independently owned production hierarchy has not been established."),
                new QAUiDependency("authored_assets_readonly", QAUiDependencyOwnership.VerifiedReadOnly, true, "Source contract metadata only; this adapter never loads or instantiates authored assets."),
                new QAUiDependency("presentation_sound", QAUiDependencyOwnership.RuntimeOwnedMutable, true, "TokenExchangeView.Bind/SetVisible/UpdateStamp/OnDisable can use existing SoundManager and preload/play/stop."),
                new QAUiDependency("tmp_font_material_atlas", QAUiDependencyOwnership.Unknown, true, "All font/material/atlas/fallback ownership, including newly built HUD text, is unproven before activation."),
                new QAUiDependency("native_projection_host", QAUiDependencyOwnership.Unknown, true, "UIGachaCollection projection host activation may reach BackendManager; destruction also accesses FadeManager ownership."),
                new QAUiDependency("input_event_system", QAUiDependencyOwnership.Unknown, true, "An independently owned input/event system contract is not installed."),
                new QAUiDependency("session_callbacks", QAUiDependencyOwnership.SessionOwned, true, "Only pure executor callback leases belong to this session; no production callbacks are installed."),
                new QAUiDependency("memory_service_store", QAUiDependencyOwnership.Unknown, true, "No production service/store is constructed or bound by this declaration.")
            });
        }

        public static QAUiExecutionSession CreateProductionSession(QAIterationContext context, IQAUiClock clock)
        { return new QAUiExecutionSession(CreateProductionPlan(), new DeclaredProductionBoundary(), clock, context); }

        internal static QAUiExecutionSession CreateVerifiedTokenExchangeSession(QAUiTokenExchangeBoundary boundary,
            IQAUiClock clock, QAIterationContext context)
        { return QAUiExecutionSession.CreateVerified(boundary, clock, context); }

        internal static QAUiExecutionSession CreateVerifiedShopSession(QAUiShopBoundary boundary,
            IQAUiClock clock, QAIterationContext context)
        { return QAUiExecutionSession.CreateVerified(boundary, clock, context); }

        sealed class DeclaredProductionBoundary : IQAUiLifecycleBoundary
        {
            public void Prepare(QAUiSessionServices services) { throw new InvalidOperationException(ProductionReadiness); }
            public void RequestOpen(Action<QAUiSignal> observe) { throw new InvalidOperationException(ProductionReadiness); }
            public void RequestClose(Action<QAUiSignal> observe) { throw new InvalidOperationException(ProductionReadiness); }
        }
    }
}
#endif
