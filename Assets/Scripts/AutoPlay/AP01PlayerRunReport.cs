#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using PandaRestaurant.Editor.QAMachine.AutoPlay;
using UnityEngine;

[Serializable] internal sealed class AP01TutorialObservationEvent
{
    public string kind, detail;
    public double seconds;
}

[Serializable] internal sealed class AP01TutorialObservation
{
    public string mode, phase, reason, scope;
    public double preparationSeconds, firstDescriptionSeconds = -1, firstCleaningSeconds = -1;
    public int descriptionAdvances;
    public AP01TutorialObservationEvent[] events;
}

// Writes an observation to the caller-selected Unity Player log only. It does
// not create a report file in a user profile or claim an acceptance result.
internal static class AP01PlayerRunReport
{
    [Serializable] private sealed class Event
    {
        public double playSeconds, processingSeconds;
        public string kind, detail, gold, diamonds, lifetimeIncome, score, waitingPeople, goalOwned, goalEquipped,
            targetId, targetOwned, targetEquipped;
    }
    [Serializable] private sealed class Report
    {
        public string status, verdictBasis, runId, end, runnerEnd, detail, goalId, buildHashSupplied, contentHashSupplied, stopRequestSource, scope,
            policyId, policyVersion, policyRandomScope, unityRandomScope, slotLoadStatus, slotSaveStatus;
        public bool cleanupConfirmed, hashIdentityVerified, buildManifestMatchedAtStartup, ledgerAvailable, eventLimitReached, unityRandomSeedApplied;
        public AP01TutorialObservation tutorialObservation;
        public int seed, policySeed;
        public double durationSeconds;
        public Event[] events;
        public AP01PlayerGoldLedger.Result ledger;
        public DecisionDiagnostics decisions;
    }
    [Serializable] private sealed class DecisionDiagnostics
    {
        public int observationCount, noAvailableObservations, noPolicyDecisionObservations, decisionsSelected, actionsAccepted, actionsRejected;
        public string[] lastAvailableKeys, suppressedKeys;
        public string lastVisibleProgress, scope;
        public double lastPlaySeconds;
    }
    internal static void Emit(AP01QaPlayerContract contract, APOwnedRunner runner,
        AP01PlayerGoldLedger ledger, string end, bool cleanupConfirmed, string failureDetail, string stopRequestSource,
        string policyId, bool unityRandomSeedApplied, string slotLoadStatus, string slotSaveStatus,
        AP01TutorialObservation tutorialObservation, AP01RuntimePsychology psychology = null,
        double observedPlaySeconds = -1, double observedProcessingSeconds = -1, bool ruleObservationFailed = false,
        AP01TerminationConditions termination = null, bool soundEnabled = true, string randomConfigurationSeed = "",
        bool? skipIntro = null, JObject introObservation = null, JObject timing = null, JObject stopObservation = null,
        string executionPurpose = "NORMAL_PLAY", bool uiObservationEnabled = true, bool uiDiagnostic = false, JObject inputEvidence = null, JObject uiObservation = null,
        JObject actualSettings = null, JObject testPurchase = null, JObject personaEvaluationEvidence = null)
    {
        if (contract == null) throw new ArgumentNullException(nameof(contract));
        var report = new Report { status = "INCONCLUSIVE", verdictBasis = "OBSERVATION_ONLY_FIXED", runId = contract.Config.RunId,
            end = end, runnerEnd = runner == null ? "NOT_STARTED" : runner.End.ToString(),
            detail = string.IsNullOrEmpty(runner?.Detail) ? failureDetail : runner.Detail, goalId = contract.Config.GoalId, seed = contract.Config.Seed,
            durationSeconds = contract.Config.DurationSeconds, cleanupConfirmed = cleanupConfirmed, stopRequestSource = stopRequestSource,
            policyId = policyId, policyVersion = AP01PlayerPolicies.Version, policySeed = contract.Config.Seed,
            slotLoadStatus = slotLoadStatus, slotSaveStatus = slotSaveStatus,
            tutorialObservation = tutorialObservation,
            policyRandomScope = policyId == "slow" ? "xorshift32 seeded from policySeed; 1-3 second realtime candidate delay"
                : policyId == "explore" ? "xorshift32 seeded from policySeed; offered action-target choices only"
                : policyId == "saving" ? "policySeed selects 1500-2500 Gold as shop-entry balance threshold; not a post-purchase reserve"
                : policyId != null && policyId.StartsWith("persona-", StringComparison.Ordinal)
                    ? "experimental candidate: xorshift32 seeded traits and bounded scoring variation; offered action-target choices only; no game outcome guaranteed"
                : "no policy randomness",
            unityRandomSeedApplied = unityRandomSeedApplied,
            unityRandomScope = "When applied, Unity Random.InitState(seed) runs immediately before the intro/Stage1 load; earlier initialization is not seeded. Timing, frame and callback order can differ, so identical seed does not guarantee identical outcomes.",
            hashIdentityVerified = false, buildManifestMatchedAtStartup = contract.BuildEvidenceMatchedAtStartup,
            ledgerAvailable = ledger != null, buildHashSupplied = contract.Config.BuildSha256,
            contentHashSupplied = contract.Config.ContentSha256,
            eventLimitReached = runner != null && runner.Session.EventLimitReached,
            ledger = ledger?.Snapshot(), decisions = runner == null ? null : Diagnostics(runner.Session),
            scope = "Observed actions only. Build and unsigned manifest matched at startup when indicated; hashIdentityVerified remains false because authenticity and later changes are not verified. Duration is configured, not elapsed. Cleanup confirms owned memory/session stop, not all game resources. Ledger unavailable when ledgerAvailable is false. Acceptance and complete trade coverage are not established.",
            events = runner == null ? Array.Empty<Event>() : runner.Session.Events.Select(item => new Event {
                playSeconds = item.PlaySeconds, processingSeconds = item.ProcessingSeconds,
                kind = item.Kind, detail = item.Detail, gold = Text(item.Gold), diamonds = Text(item.Diamonds),
                lifetimeIncome = Text(item.LifetimeIncome), score = Text(item.Score), waitingPeople = Text(item.WaitingPeople),
                goalOwned = Text(item.GoalOwned), goalEquipped = Text(item.GoalEquipped), targetId = item.TargetId,
                targetOwned = Text(item.TargetOwned), targetEquipped = Text(item.TargetEquipped) }).ToArray() };
        var json = JObject.Parse(JsonUtility.ToJson(report));
        json["plannedDurationSeconds"] = contract.Config.DurationSeconds;
        json["observedPlaySeconds"] = observedPlaySeconds;
        json["observedProcessingSeconds"] = observedProcessingSeconds;
        json["psychology"] = psychology?.Snapshot();
        json["psychologyMode"] = psychology?.Mode ?? "off";
        json["psychologyScenario"] = psychology?.Scenario ?? "base";
        json["psychologyRiskMode"] = psychology?.RiskMode ?? "continue";
        json["modelHypotheticalEndRequested"] = psychology?.HypotheticalEndRequested ?? false;
        json["modelHypotheticalEndApplied"] = psychology?.HypotheticalEndApplied ?? false;
        json["modelHypotheticalEndReason"] = psychology?.HypotheticalEndReason;
        json["ruleObservationFailed"] = ruleObservationFailed;
        json["termination"] = termination?.Snapshot();
        json["soundEnabled"] = soundEnabled;
        json["randomConfigurationSeed"] = randomConfigurationSeed;
        json["skipIntro"] = skipIntro.HasValue ? (JToken)new JValue(skipIntro.Value) : JValue.CreateNull();
        json["actualSettings"] = new JObject { ["skipIntro"] = skipIntro.HasValue ? (JToken)new JValue(skipIntro.Value) : JValue.CreateNull() };
        json["introObservation"] = introObservation?.DeepClone();
        json["timing"] = timing?.DeepClone();
        json["stopObservation"] = stopObservation?.DeepClone();
        json["executionPurpose"] = executionPurpose;
        json["actualSettings"]["executionPurpose"] = executionPurpose; json["actualSettings"]["uiObservationEnabled"] = uiObservationEnabled; json["actualSettings"]["uiDiagnostic"] = uiDiagnostic;
        if (actualSettings != null) json["actualSettings"] = actualSettings.DeepClone();
        json["testPurchase"] = testPurchase?.DeepClone();
        json["personaEvaluationEvidence"] = personaEvaluationEvidence?.DeepClone();
        json["inputEvidence"] = inputEvidence?.DeepClone(); json["uiObservation"] = uiObservation?.DeepClone();
        json["ledgerEntryObserverFailed"] = ledger?.EntryObserverFailed ?? false;
        Debug.Log("AP01_PLAYER_RUN_REPORT " + json.ToString(Newtonsoft.Json.Formatting.None));
    }
    private static DecisionDiagnostics Diagnostics(APPlaySession session)
    {
        var state = session.LastObservation;
        return new DecisionDiagnostics { observationCount = session.ObservationCount,
            noAvailableObservations = session.NoAvailableObservations,
            noPolicyDecisionObservations = session.NoPolicyDecisionObservations,
            decisionsSelected = session.DecisionsSelected, actionsAccepted = session.ActionsAccepted,
            actionsRejected = session.ActionsRejected, lastAvailableKeys = session.LastAvailableKeys(),
            suppressedKeys = session.SuppressedKeys(), lastVisibleProgress = state?.VisibleProgress,
            lastPlaySeconds = state?.PlaySeconds ?? 0,
            scope = "Bridge-offered candidates only; an empty list does not explain which game prerequisites were unmet. Suppression follows rejected dispatches. Counts are observations, not player actions." };
    }
    private static string Text<T>(T? value) where T : struct
        => value.HasValue ? Convert.ToString(value.Value, CultureInfo.InvariantCulture) : null;
}
#endif
