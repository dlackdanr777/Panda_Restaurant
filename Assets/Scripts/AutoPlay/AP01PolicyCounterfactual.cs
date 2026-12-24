#if PANDA_QA_PLAYER && !UNITY_EDITOR && PANDA_QA_POLICY_COMPARE_DIAGNOSTICS
using System;
using System.Collections.Generic;

namespace PandaRestaurant.Editor.QAMachine.AutoPlay
{
    // All choices use fresh policy instances and snapshots. No decision is dispatched.
    internal static class AP01PolicyCounterfactual
    {
        internal static (string goal, string operations) Evaluate(APObservation observation, ISet<string> excluded)
        {
            if (observation == null || excluded == null) throw new ArgumentNullException();
            string Run(string policy)
            {
                var copy = observation.Snapshot();
                var rejected = new HashSet<string>(excluded, StringComparer.Ordinal);
                return AP01PlayerPolicies.Create(policy, 0).Choose(copy, rejected)?.Key;
            }
            return (Run("goal"), Run("operations"));
        }

#if PANDA_QA_EXPERIMENTAL_ACTIONS
        internal sealed class PersonaChoice
        {
            internal string PolicyId, ImmediateKey, FrozenAfterDelayKey, Result;
            internal Dictionary<string, int> Traits;
        }

        private static readonly string[] PersonaIds = { "persona-efficient", "persona-random-buy", "persona-saver",
            "persona-spender", "persona-collector", "persona-staff", "persona-active", "persona-relaxed",
            "persona-explorer", "persona-stress" };

        // Each persona is new: its prior accepted actions and pending reaction timer are
        // unknown. The second choice advances only a cloned processing clock by three
        // seconds, assuming all actual candidates and other game state stay frozen.
        internal static List<PersonaChoice> EvaluatePersonas(APObservation observation, ISet<string> excluded, int seed)
        {
            if (observation == null || excluded == null) throw new ArgumentNullException();
            if (double.IsNaN(observation.ProcessingSeconds) || double.IsInfinity(observation.ProcessingSeconds) ||
                observation.ProcessingSeconds < 0 || double.IsInfinity(observation.ProcessingSeconds + 3) ||
                observation.ProcessingSeconds + 3 <= observation.ProcessingSeconds)
                throw new ArgumentOutOfRangeException(nameof(observation));
            var result = new List<PersonaChoice>(PersonaIds.Length);
            foreach (string id in PersonaIds)
            {
                var policy = AP01PlayerPolicies.CreateUnvalidatedCandidate(id, seed);
                var copy = observation.Snapshot();
                var rejected = new HashSet<string>(excluded, StringComparer.Ordinal);
                var first = policy.Choose(copy, rejected);
                EnsureOffered(observation, excluded, first);
                APDecision later = null;
                if (first == null)
                {
                    copy = observation.Snapshot();
                    copy.ProcessingSeconds += 3;
                    later = policy.Choose(copy, new HashSet<string>(excluded, StringComparer.Ordinal));
                    EnsureOffered(observation, excluded, later);
                }
                var traits = new Dictionary<string, int>(StringComparer.Ordinal);
                if (policy is IAPExperimentalPersona persona)
                    foreach (var trait in persona.Traits) traits.Add(trait.Key, trait.Value);
                result.Add(new PersonaChoice { PolicyId = id, Traits = traits, ImmediateKey = first?.Key,
                    FrozenAfterDelayKey = later?.Key,
                    Result = first != null ? "IMMEDIATE" : later != null ? "FROZEN_AFTER_3_SECONDS" : "NO_VIRTUAL_CHOICE" });
            }
            return result;
        }

        private static void EnsureOffered(APObservation observation, ISet<string> excluded, APDecision decision)
        {
            if (decision == null) return;
            if (excluded.Contains(decision.Key) || !observation.Available.Contains(decision.Action) ||
                !observation.Targets.TryGetValue(decision.Action, out var targets) || targets == null ||
                !targets.Contains(decision.TargetId))
                throw new InvalidOperationException("Virtual choice was not admitted by the captured snapshot.");
        }
#endif
    }
}
#endif
