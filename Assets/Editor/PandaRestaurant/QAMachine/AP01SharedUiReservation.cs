using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

// Narrow validation for the currently reviewed UI single-run reservation.
// This does not grant launch permission or establish process ownership.
internal static class AP01SharedUiReservation
{
    private static bool Integer(JToken value, long expected) => value?.Type == JTokenType.Integer && (long)value == expected;
    private static bool Text(JToken value, string expected) => value?.Type == JTokenType.String && (string)value == expected;
    private static bool CanonicalId(string id) => Guid.TryParseExact(id, "N", out var parsed) && parsed != Guid.Empty && parsed.ToString("N") == id;
    private static bool Hash(JToken token)
    {
        string value = token?.Type == JTokenType.String ? (string)token : null;
        if (value == null || value.Length != 64) return false;
        foreach (char c in value) if (!(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f')) return false;
        return true;
    }

    private static string ModelOption(JObject record, string field, string legacyDefault)
        => record?[field] == null ? legacyDefault : record[field].Type == JTokenType.String ? (string)record[field] : null;

    private static bool ModelOptionsValid(JObject record)
    {
        bool any = record["psychologyMode"] != null || record["psychologyScenario"] != null || record["psychologyRiskMode"] != null;
        if (!any) return true; // Older retained requests have no model settings.
        if (record["psychologyMode"] == null || record["psychologyScenario"] == null || record["psychologyRiskMode"] == null) return false;
        string mode = ModelOption(record, "psychologyMode", "off"), scenario = ModelOption(record, "psychologyScenario", "base"),
            risk = ModelOption(record, "psychologyRiskMode", "continue");
        return (mode == "off" || mode == "on") && (scenario == "base" || scenario == "conservative" || scenario == "positive") &&
            (risk == "continue" || risk == "stop-at-threshold");
    }

    private static bool VerificationOptionsValid(JObject record)
    {
        string mode = (string)record["runtimeDiagnostic"] ?? "none", scope = (string)record["verificationSlotScope"] ?? "";
        string chip = (string)record["chipDiagnosticInput"] ?? "", chipSha = (string)record["chipDiagnosticSha256"] ?? "";
        if (mode != "none" && mode != "business-stall" && mode != "growth-stall" && mode != "model-end") return false;
        if (scope.Length != 0 && (!CanonicalId(scope) || (int?)record["runCount"] != 1 || ((int?)record["loadSlot"] == 0 && (int?)record["saveSlot"] == 0))) return false;
        if (chip.Length == 0 && chipSha.Length != 0) return false;
        if (chip.Length != 0 && (!System.Text.RegularExpressions.Regex.IsMatch(chip, @"^[A-Za-z0-9_.-]+\.json$") || !Hash(record["chipDiagnosticSha256"]))) return false;
        bool controlled = mode != "none" || chip.Length != 0;
        if (controlled && ((int?)record["runCount"] != 1 || (int?)record["seconds"] > 240 ||
            (string)record["seedMode"] != "fixed" || (string)record["tutorialMode"] != "skip" ||
            (int?)record["loadSlot"] != 0 || (int?)record["saveSlot"] != 0 || scope.Length != 0 ||
            (string)record["goalId"] != "TABLE01_02" || (string)record["recordKind"] != "CONTROLLED_QA" ||
            (mode != "none" && chip.Length != 0))) return false;
        return true;
    }
    private static bool TerminationOptionsValid(JObject record)
    {
        if (record["testPurchaseOptions"] != null) {
            try {
                if (!(record["testPurchaseOptions"] is JObject purchase) ||
                    !JToken.DeepEquals(purchase, AP01QaRunSettings.ValidateTestPurchaseOptions(purchase)) ||
                    !(record["sourceSettings"] is JObject) ||
                    !JToken.DeepEquals(record["sourceSettings"], AP01QaRunSettings.SettingsSnapshot(record))) return false;
            } catch { return false; }
        } else if (record["sourceSettings"] != null) return false;
        bool uiAny = record["executionPurpose"] != null || record["uiObservationEnabled"] != null || record["uiDiagnostic"] != null;
        if (uiAny && ((string)record["executionPurpose"] != "NORMAL_PLAY" && (string)record["executionPurpose"] != "UI_FOCUS" && (string)record["executionPurpose"] != "DIAGNOSTIC" ||
            record["uiObservationEnabled"]?.Type != JTokenType.Boolean || record["uiDiagnostic"]?.Type != JTokenType.Boolean)) return false;
        if (uiAny && (bool)record["uiDiagnostic"] && ((string)record["executionPurpose"] != "DIAGNOSTIC" || (int?)record["loadSlot"] != 0 || (int?)record["saveSlot"] != 0 || (string)record["psychologyMode"] != "off")) return false;
        bool any = record["terminationConditions"] != null || record["soundEnabled"] != null || record["randomConfigurationSeed"] != null || record["skipIntro"] != null;
        if (!any) return true; // Preserve the exact meaning of older retained requests.
        if (!(record["terminationConditions"] is JObject conditions) ||
            !AP01QaPlayerLaunchController.ValidateTerminationConditions(conditions, out _) ||
            !JToken.DeepEquals(conditions["maxObservationSeconds"], record["seconds"]) ||
            record["soundEnabled"]?.Type != JTokenType.Boolean || record["randomConfigurationSeed"]?.Type != JTokenType.String ||
            (record["skipIntro"] != null && record["skipIntro"].Type != JTokenType.Boolean)) return false;
        string seed = (string)record["randomConfigurationSeed"];
        return seed.Length == 0 || (int.TryParse(seed, out int parsed) && parsed > 0 && parsed.ToString(System.Globalization.CultureInfo.InvariantCulture) == seed);
    }
    internal static bool MatchesCurrentRequest(JObject record, string batchId)
    {
        if (record == null || !CanonicalId(batchId) || !Integer(record["schemaVersion"], 2) ||
            !Text(record["batchId"], batchId) || !Text(record["requestId"], batchId) ||
            !CanonicalId((string)record["buildId"]) || !Hash(record["buildHash"]) || !Hash(record["manifestHash"]) || !ModelOptionsValid(record) || !VerificationOptionsValid(record) || !TerminationOptionsValid(record)) return false;
        string route = (string)record["route"], mode = (string)record["seedMode"];
        int? count = (int?)record["runCount"], seconds = (int?)record["seconds"], seed = (int?)record["seed"];
        int? load = (int?)record["loadSlot"], save = (int?)record["saveSlot"];
        return (route == "SHARED_SINGLE_V2" || route == "SHARED_BATCH_V2") &&
            count >= 1 && count <= 10 && (route == "SHARED_SINGLE_V2" ? count == 1 : count >= 2) &&
            seconds >= (record["terminationConditions"] == null ? 30 : 1) && seconds <= 3600 &&
            (long?)count * seconds <= (record["terminationConditions"] == null ? 36000 : 3600) && seed >= 1 &&
            (mode == "fixed" || mode == "increment") && (mode != "increment" || (long?)seed + count - 1 <= int.MaxValue) &&
            load >= 0 && load <= 3 && save >= 0 && save <= 3 &&
            (count == 1 || (load == 0 && save == 0)) &&
            !string.IsNullOrEmpty((string)record["goalId"]) && !string.IsNullOrEmpty((string)record["policyId"]) &&
            !string.IsNullOrEmpty((string)record["tutorialMode"]);
    }

    internal static bool MatchesCurrentPlan(JObject plan, JObject reservation)
    {
        string id = (string)reservation?["batchId"];
        if (!MatchesCurrentRequest(reservation, id) || !Text(plan?["batchId"], id) ||
            !Text(plan?["requestId"], id) || !Text(plan?["seedMode"], (string)reservation["seedMode"]) ||
            !Integer(plan?["baseSeed"], (long)reservation["seed"]) || !(plan?["steps"] is JArray steps) ||
            steps.Count != (int)reservation["runCount"]) return false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < steps.Count; i++)
        {
            if (!(steps[i] is JObject step) || !CanonicalId((string)step["runId"]) || !seen.Add((string)step["runId"])) return false;
            foreach (string field in new[] { "buildId", "goalId", "policyId", "tutorialMode", "buildHash", "manifestHash", "loadSlot", "saveSlot", "recordKind", "runtimeDiagnostic", "verificationSlotScope", "chipDiagnosticInput", "chipDiagnosticSha256", "psychologyConfigSha256", "terminationConditions", "soundEnabled", "randomConfigurationSeed", "skipIntro", "executionPurpose", "uiObservationEnabled", "uiDiagnostic", "testPurchaseOptions" })
                if (!JToken.DeepEquals(step[field], reservation[field])) return false;
            if (!ModelOptionsValid(step) ||
                ModelOption(step, "psychologyMode", "off") != ModelOption(reservation, "psychologyMode", "off") ||
                ModelOption(step, "psychologyScenario", "base") != ModelOption(reservation, "psychologyScenario", "base") ||
                ModelOption(step, "psychologyRiskMode", "continue") != ModelOption(reservation, "psychologyRiskMode", "continue")) return false;
            if (!Integer(step["seconds"], (long)reservation["seconds"]) ||
                !Integer(step["seed"], (long)reservation["seed"] + ((string)reservation["seedMode"] == "increment" ? i : 0)) ||
                !Text(step["requestId"], id)) return false;
            if (reservation["sourceSettings"] != null && !JToken.DeepEquals(step["sourceSettings"], AP01QaRunSettings.SettingsSnapshot(step))) return false;
        }
        return true;
    }

    // Execution outcome and occupancy are independent. This receipt is written
    // by the manager after its marker release; the caller must also hold the
    // shared lease and observe no active marker before treating it as released.
    internal static bool ReleasedReceiptMatches(JObject summary, JObject receipt, string batchId, string summarySha256)
        => CanonicalId(batchId) && summary != null && receipt != null &&
           Integer(summary["schemaVersion"], 2) && Text(summary["batchId"], batchId) && Text(summary["requestId"], batchId) &&
           Text(summary["occupancyState"], "RELEASE_CONFIRMED") && summary["reservationReleaseConfirmed"]?.Type == JTokenType.Boolean &&
           (bool)summary["reservationReleaseConfirmed"] && Integer(receipt["schemaVersion"], 1) &&
           Text(receipt["batchId"], batchId) && Text(receipt["requestId"], batchId) && Text(receipt["status"], "RELEASE_CONFIRMED") &&
           summarySha256 != null && summarySha256.Length == 64 && Text(receipt["summarySha256"], summarySha256);

    internal static bool BeforeStageStopWithoutSeed(JObject report, JObject request)
        => report != null && request != null && ((FreshPreparationStop(report, request)) || (Text(request["tutorialMode"], "observe-complete") &&
           Text(report["stopRequestSource"], "EDITOR_REQUEST") && Text(report["end"], "USER_STOP_BEFORE_STAGE") &&
           Text(report["runnerEnd"], "NOT_STARTED") && Text(report["status"], "INCONCLUSIVE") &&
           report["cleanupConfirmed"]?.Type == JTokenType.Boolean && (bool)report["cleanupConfirmed"] &&
           report["unityRandomSeedApplied"]?.Type == JTokenType.Boolean && !(bool)report["unityRandomSeedApplied"] &&
           Text(report["tutorialObservation"]?["mode"], "observe-complete") &&
           Text(report["tutorialObservation"]?["phase"], "PREPARING")));
    private static bool FreshPreparationStop(JObject report, JObject request)
    {
        var stop = report["stopObservation"] as JObject;
        string phase = (string)stop?["phase"];
        return stop != null && Integer(stop["schemaVersion"], 1) && Text(stop["runId"], (string)report["runId"]) &&
            Text(stop["source"], "EDITOR_REQUEST") && stop["growthStarted"]?.Type == JTokenType.Boolean && !(bool)stop["growthStarted"] &&
            (phase == "INITIALIZATION" || phase == "INTRO" || phase == "TUTORIAL" || phase == "PREPARATION") &&
            Integer(request["loadSlot"], 0) && Integer(request["saveSlot"], 0) && Text(report["stopRequestSource"], "EDITOR_REQUEST") &&
            Text(report["end"], "USER_STOP_BEFORE_STAGE") && Text(report["runnerEnd"], "NOT_STARTED") && Text(report["status"], "INCONCLUSIVE") &&
            report["cleanupConfirmed"]?.Type == JTokenType.Boolean && (bool)report["cleanupConfirmed"] &&
            Text(report["termination"]?["outcome"], "USER_STOP") &&
            report["termination"]?["startSnapshot"]?.Type == JTokenType.Null && report["termination"]?["targetSnapshot"]?.Type == JTokenType.Null && report["termination"]?["finalSnapshot"]?.Type == JTokenType.Null;
    }

    // Exact diagnostic batch only; it is not launch permission. The common
    // owner must independently verify the same reservation and complete plan.
    internal static bool MatchesReviewedBatch(JObject record, string batchId)
    {
        if ((int?)record?["schemaVersion"] == 2) return MatchesCurrentRequest(record, batchId) && Text(record["route"], "SHARED_BATCH_V2");
        if (record == null || !CanonicalId(batchId)) return false;
        return Text(record["batchId"], batchId) && Text(record["route"], "SHARED_BATCH_V2") &&
            Text(record["buildId"], "9d102cd2f4ff4125b554216d3ae2713a") && Integer(record["seed"], 20261215) &&
            Integer(record["seconds"], 30) && Text(record["goalId"], "TABLE01_02") && Text(record["policyId"], "goal") &&
            (Integer(record["runCount"], 3) || Integer(record["runCount"], 10)) && Text(record["seedMode"], "fixed") &&
            Text(record["tutorialMode"], "skip") && Integer(record["loadSlot"], 0) && Integer(record["saveSlot"], 0);
    }

    internal static bool MatchesReviewedBatchPlan(JObject plan, JObject reservation)
    {
        if ((int?)reservation?["schemaVersion"] == 2) return MatchesCurrentPlan(plan, reservation);
        try
        {
            string batchId = (string)reservation?["batchId"];
            if (!MatchesReviewedBatch(reservation, batchId) || plan == null || !Text(plan["batchId"], batchId) ||
                !Text(plan["seedMode"], "fixed") || !Integer(plan["baseSeed"], 20261215) ||
                !(plan["steps"] is JArray steps) || steps.Count != (int)reservation["runCount"]) return false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in steps)
            {
                if (!(item is JObject step)) return false;
                if ((step["loadSlot"] != null || step["saveSlot"] != null) &&
                    (!Integer(step["loadSlot"], 0) || !Integer(step["saveSlot"], 0))) return false;
                string id = (string)step["runId"];
                if (!CanonicalId(id) || !seen.Add(id) || !Text(step["buildId"], "9d102cd2f4ff4125b554216d3ae2713a") ||
                    !Integer(step["seed"], 20261215) || !Integer(step["seconds"], 30) ||
                    !Text(step["goalId"], "TABLE01_02") || !Text(step["policyId"], "goal") ||
                    !Text(step["tutorialMode"], "skip") || !Text(step["profile"], "fresh-temporary-no-slots") ||
                    !Integer(step["plannedStopAfterSeconds"], 0) || !Integer(step["watchdogTestAfterStage1Seconds"], 0) ||
                    !Text(step["buildHash"], "02180502294303adc9c67168b143c6a19fb8d02a8f0c7621b91b1a6b305ffce4") ||
                    !Text(step["manifestHash"], "f30c2e1359711c17d873fa2f610a3537e35ff7b80e77b777053e8094c540a180")) return false;
            }
            return true;
        }
        catch (Exception) { return false; }
    }

    internal static bool Matches(JObject record, string batchId)
    {
        if ((int?)record?["schemaVersion"] == 2) return MatchesCurrentRequest(record, batchId) && Text(record["route"], "SHARED_SINGLE_V2");
        if (record == null || !Guid.TryParseExact(batchId, "N", out var parsed) || parsed == Guid.Empty || parsed.ToString("N") != batchId)
            return false;
        return (string)record["batchId"] == batchId && (string)record["route"] == "SHARED_SINGLE_V2" &&
            (string)record["buildId"] == "27ee0fcbe64342fdbc99e14624310817" &&
            record["seed"]?.Type == JTokenType.Integer && (long)record["seed"] == 20261215 &&
            record["seconds"]?.Type == JTokenType.Integer && (long)record["seconds"] == 600 &&
            (string)record["goalId"] == "TABLE01_02" && (string)record["policyId"] == "goal" &&
            record["runCount"]?.Type == JTokenType.Integer && (long)record["runCount"] == 1 &&
            (string)record["seedMode"] == "fixed" && (string)record["tutorialMode"] == "observe-complete" &&
            record["loadSlot"]?.Type == JTokenType.Integer && (long)record["loadSlot"] == 0 &&
            record["saveSlot"]?.Type == JTokenType.Integer && (long)record["saveSlot"] == 0;
    }

    internal static bool MatchesWorkerPlan(JObject plan, string batchId)
    {
        var steps = plan?["steps"] as JArray;
        if ((string)plan?["batchId"] != batchId || (string)plan?["seedMode"] != "fixed" ||
            plan?["baseSeed"]?.Type != JTokenType.Integer || (long)plan["baseSeed"] != 20261215 ||
            steps?.Count != 1 || !(steps[0] is JObject step)) return false;
        string runId = (string)step["runId"];
        // Both fields may be absent only for older recorded plans. The current
        // reviewed single reservation explicitly requests no slots.
        if ((step["loadSlot"] != null || step["saveSlot"] != null) &&
            (!Integer(step["loadSlot"], 0) || !Integer(step["saveSlot"], 0))) return false;
        return Guid.TryParseExact(runId, "N", out var run) && run != Guid.Empty && run.ToString("N") == runId &&
            (string)step["buildId"] == "27ee0fcbe64342fdbc99e14624310817" &&
            step["seed"]?.Type == JTokenType.Integer && (long)step["seed"] == 20261215 &&
            step["seconds"]?.Type == JTokenType.Integer && (long)step["seconds"] == 600 &&
            (string)step["goalId"] == "TABLE01_02" && (string)step["policyId"] == "goal" &&
            (string)step["tutorialMode"] == "observe-complete" && (string)step["profile"] == "fresh-temporary-no-slots" &&
            (string)step["buildHash"] == "02180502294303adc9c67168b143c6a19fb8d02a8f0c7621b91b1a6b305ffce4" &&
            (string)step["manifestHash"] == "f4b1c43db3fb5013e8a8ffcb1037bd790cbbe4f2dfeb1764c479ff434b4cae8e";
    }
}
