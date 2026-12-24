#if PANDA_QA_PLAYER && PANDA_QA_REPLAY_DIAGNOSTICS && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine.AutoPlay
{
    // A bounded, explicitly owned diagnostic. It defers real policy requests;
    // observations, prices, eligibility, clocks and model inputs remain real.
    internal sealed class AP01RuntimeDiagnostic
    {
        internal const string ModelEndConfigSha256 = "010d818bd21b7388d0ca9ac25f3073e5d2bbc4933f016d619b6fa0af342f6721";
        private readonly string runId;
        private readonly Action<JObject> emit;
        private double firstDeferred = -1;
        private int deferredCount;
        private bool released;

        private AP01RuntimeDiagnostic(string id, string purpose, Action<JObject> sink)
        { runId = id; Purpose = purpose; emit = sink; }

        internal string Purpose { get; }
        internal bool ModelEnd => Purpose == "model-end";
        // Keep normal popup exclusions intact. The 240-second growth diagnostic
        // leaves a contiguous 120-second eligible window after the first hint,
        // plus time to observe release and the original policy's next request.
        private double HoldSeconds => Purpose == "business-stall" ? 45d : 215d;

        internal static AP01RuntimeDiagnostic Create(string runId, string diagnosticRunId, string purpose,
            double durationSeconds, string tutorialMode, int loadSlot, int saveSlot,
            bool replayRequested, string psychologyMode, string psychologyRiskMode, Action<JObject> sink)
        {
            if (diagnosticRunId == null && purpose == null) return null;
            if (diagnosticRunId != runId || !Guid.TryParseExact(runId, "N", out var id) || id == Guid.Empty || id.ToString("N") != runId ||
                (purpose != "business-stall" && purpose != "growth-stall" && purpose != "model-end") ||
                double.IsNaN(durationSeconds) || double.IsInfinity(durationSeconds) || durationSeconds <= 0 || durationSeconds > 240 ||
                tutorialMode != "skip" || loadSlot != 0 || saveSlot != 0 || replayRequested || sink == null)
                throw new ArgumentException("Runtime diagnostic requires its exact run, bounded duration and a fresh temporary profile.");
            if (purpose == "model-end" ? psychologyMode != "on" || psychologyRiskMode != "stop-at-threshold" : psychologyMode != "off")
                throw new ArgumentException("Runtime diagnostic psychology configuration does not match its purpose.");
            return new AP01RuntimeDiagnostic(runId, purpose, sink);
        }

        internal IAPDecisionPolicy WrapPolicy(IAPDecisionPolicy inner)
        {
            if (inner == null) throw new ArgumentNullException(nameof(inner));
            return ModelEnd ? inner : new Policy(this, inner);
        }

        private bool ShouldDefer(APDecision decision, APObservation state)
        {
            if (ModelEnd || released || decision == null || !Matches(decision.Action)) return false;
            double processingSeconds = state.ProcessingSeconds;
            if (double.IsNaN(processingSeconds) || double.IsInfinity(processingSeconds) || processingSeconds < 0)
                throw new InvalidOperationException("Runtime diagnostic clock is unavailable.");
            if (!state.Available.Contains(decision.Action) || !state.Targets.TryGetValue(decision.Action, out var targets) ||
                targets == null || !targets.Contains(decision.TargetId))
                throw new InvalidOperationException("Diagnostic policy decision is not an actual admitted candidate.");
            if (firstDeferred < 0)
            {
                firstDeferred = processingSeconds;
                Record("POLICY_DECISION_DEFERRAL_STARTED", processingSeconds, decision);
            }
            if (processingSeconds - firstDeferred >= HoldSeconds)
            {
                released = true;
                Record("POLICY_DECISION_DEFERRAL_RELEASED", processingSeconds, decision);
                return false;
            }
            deferredCount++;
            if (deferredCount <= 32) Record("ACTUAL_INNER_POLICY_DECISION_DEFERRED", processingSeconds, decision);
            return true;
        }

        internal JObject Snapshot() => new JObject {
            ["recordClass"] = "DIAGNOSTIC", ["purpose"] = Purpose, ["runId"] = runId,
            ["holdSeconds"] = ModelEnd ? (JToken)null : new JValue(HoldSeconds),
            ["firstDeferredProcessingSeconds"] = firstDeferred < 0 ? (JToken)null : new JValue(firstDeferred),
            ["deferredDecisionCount"] = deferredCount, ["deferralReleased"] = released,
            ["observationSource"] = "ACTUAL_OWNED_GAME_BRIDGE",
            ["scope"] = "Controlled QA diagnostic; never a naturally occurring game defect or an ordinary run." };

        private bool Matches(APAction action)
        {
            if (Purpose == "growth-stall") return action == APAction.OpenGoalShop;
            return action == APAction.Call || action == APAction.Guide || action == APAction.Order ||
                action == APAction.Serve || action == APAction.Clean || action == APAction.Collect || action == APAction.Wash;
        }

        private void Record(string phase, double processingSeconds, APDecision decision)
        {
            JObject row = Snapshot();
            row["type"] = "RUNTIME_DIAGNOSTIC";
            row["phase"] = phase;
            row["processingSeconds"] = processingSeconds;
            row["action"] = decision.Action.ToString();
            row["targetId"] = decision.TargetId;
            row["actualInnerPolicyDecisionEvaluated"] = true;
            row["actualCandidateAdmissionChecked"] = true;
            row["dispatchInvoked"] = false;
            emit(row);
        }

        private sealed class Policy : IAPDecisionPolicy
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            , IAPExperimentalPersona
#endif
        {
            private readonly AP01RuntimeDiagnostic diagnostic;
            private readonly IAPDecisionPolicy inner;
            internal Policy(AP01RuntimeDiagnostic owner, IAPDecisionPolicy actual) { diagnostic = owner; inner = actual; }
            public APDecision Choose(APObservation state, ISet<string> rejected = null)
            {
                APDecision decision = inner.Choose(state, rejected);
                // No pending action, failed acknowledgement or rejected key is
                // created while the diagnostic defers this real selection.
                return diagnostic.ShouldDefer(decision, state) ? null : decision;
            }
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            private static readonly IReadOnlyDictionary<string, int> NoTraits = new Dictionary<string, int>();
            public IReadOnlyDictionary<string, int> Traits => (inner as IAPExperimentalPersona)?.Traits ?? NoTraits;
            public string WaitingReason => (inner as IAPExperimentalPersona)?.WaitingReason;
            public void ObserveDispatch(APDecision decision, bool accepted)
                => (inner as IAPExperimentalPersona)?.ObserveDispatch(decision, accepted);
#endif
        }
    }
}
#endif
