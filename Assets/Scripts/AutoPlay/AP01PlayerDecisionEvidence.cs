#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PandaRestaurant.Editor.QAMachine.AutoPlay;

// Passive evidence for the independent evaluator. It never runs a policy,
// changes a candidate, dispatches input, or treats an acknowledgement as its effect.
internal sealed class AP01PlayerDecisionEvidence
{
    internal const string RulesVersion = "qa-persona-evaluation-20261229-v1";
    internal const string RulesSha256 = "3722f3837a712b22cd35ea13e5b5ca57d0e7adc85a99c797d7a009b495959660";
    private const int MaxOpportunities = 256, MaxCandidates = 128, MaxBytes = 4 * 1024 * 1024;
    private readonly string directory, runId, policyId, recordClass;
    private readonly int seed;
    private readonly JObject rules;
    private readonly JArray opportunities = new JArray();
    private readonly Dictionary<string, JObject> bySignature = new Dictionary<string, JObject>(StringComparer.Ordinal);
    private readonly HashSet<string> attempted = new HashSet<string>(StringComparer.Ordinal);
    private string lastAcceptedAction, lastFailure, fileSha256;
    private int acceptedGeneration;
    private bool closed, limitReached, observerFailed;

    internal AP01PlayerDecisionEvidence(string outputDirectory, string runId, string policyId, int seed, string recordClass, JObject rules)
    {
        directory = Path.GetFullPath(outputDirectory); this.runId = runId; this.policyId = policyId; this.seed = seed; this.recordClass = recordClass;
        this.rules = rules == null ? null : (JObject)rules.DeepClone();
        if (!Regex.IsMatch(runId ?? "", "^[a-f0-9]{32}$") || !Directory.Exists(directory) || (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("Decision evidence requires an existing owned run directory.");
        if ((string)rules?["version"] != RulesVersion || (string)rules?["sha256"] != RulesSha256 || !(rules?["definition"] is JObject))
        { observerFailed = true; lastFailure = "PREPLAY_RULES_UNAVAILABLE_OR_UNBOUND"; }
    }
    internal static JObject LoadRules(string qaRoot)
    {
        string root = Path.GetFullPath(qaRoot), file = Path.Combine(root, "Tools", "QA", "analysis", "qa-evaluation-rules.json");
        for (string item = file; !string.Equals(item, root, StringComparison.OrdinalIgnoreCase); item = Path.GetDirectoryName(item))
            if (string.IsNullOrEmpty(item) || (File.GetAttributes(item) & FileAttributes.ReparsePoint) != 0) throw new InvalidOperationException("Evaluation rules reparse path rejected.");
        if (new FileInfo(file).Length > 256 * 1024) throw new InvalidOperationException("Evaluation rules exceed the bound.");
        byte[] bytes = File.ReadAllBytes(file); string sha = Hash(bytes);
        if (sha != RulesSha256) throw new InvalidOperationException("Evaluation rules integrity mismatch.");
        var definition = JObject.Parse(Encoding.UTF8.GetString(bytes), new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        if ((string)definition["version"] != RulesVersion || (int?)definition["schemaVersion"] != 1) throw new InvalidOperationException("Evaluation rules version mismatch.");
        return new JObject { ["version"] = RulesVersion, ["sha256"] = sha, ["definition"] = definition };
    }
    internal void Observe(APObservation state, ISet<string> excluded, APDecision selected, JObject decisionContext)
    {
        if (closed || observerFailed || state == null) return;
        try
        {
            ResolveObservedEffects(state);
            var candidates = Candidates(state, excluded, out bool incomplete);
            if (candidates.Count == 0 && !incomplete) return;
            string desired = selected?.Key ?? Text(decisionContext?["waitingKey"]);
            bool pending = selected == null && !string.IsNullOrEmpty(desired);
            // No clocks, polling counts or changing cash counters in this identity.
            // An acknowledgement increments the generation; the next real bridge
            // snapshot must offer the action again before it is a new repeat.
            string signature = acceptedGeneration + "|" + (desired ?? "@wait") + "|" + candidates.ToString(Formatting.None);
            if (!bySignature.TryGetValue(signature, out var item))
            {
                if (opportunities.Count >= MaxOpportunities) { limitReached = true; return; }
                item = new JObject { ["id"] = "opportunity-" + (opportunities.Count + 1), ["firstObservedSeconds"] = state.ProcessingSeconds,
                    ["firstPlaySeconds"] = state.PlaySeconds, ["firstObservedUtc"] = DateTime.UtcNow.ToString("O"), ["candidates"] = candidates,
                    ["lastAcceptedAction"] = lastAcceptedAction, ["attemptedActionKinds"] = new JArray(attempted.OrderBy(x => x, StringComparer.Ordinal)),
                    ["reeligibleAfterAccepted"] = acceptedGeneration > 0 && lastAcceptedAction != null && candidates.Any(row => (string)row["action"] == lastAcceptedAction),
                    ["accepted"] = JValue.CreateNull(), ["acceptedSeconds"] = JValue.CreateNull(), ["effectStatus"] = "NOT_COLLECTED", ["effectEvidence"] = JValue.CreateNull(),
                    ["openingGold"] = Number(state.Gold), ["openingDiamonds"] = Number(state.Diamonds),
                    ["openingTargetId"] = state.TargetId, ["openingTargetOwned"] = Boolean(state.TargetOwned), ["openingTargetEquipped"] = Boolean(state.TargetEquipped),
                    ["observationCount"] = 0 };
                bySignature.Add(signature, item); opportunities.Add(item);
            }
            item["lastObservedSeconds"] = state.ProcessingSeconds; item["observationCount"] = (int)item["observationCount"] + 1;
            item["decisionSeconds"] = state.ProcessingSeconds; item["selectedKey"] = selected?.Key;
            item["choicePending"] = pending; item["candidateListIncomplete"] = incomplete;
            item["gold"] = Number(state.Gold); item["diamonds"] = Number(state.Diamonds);
            item["reserveGold"] = decisionContext?["reserveGold"]?.Type == JTokenType.Integer ? decisionContext["reserveGold"].DeepClone() : JValue.CreateNull();
            item["declaredDelaySeconds"] = decisionContext?["declaredDelaySeconds"]?.DeepClone() ?? JValue.CreateNull();
            item["timeBasis"] = "PROCESSING_SECONDS"; item["waitAllowed"] = true;
            bool controlled = recordClass == "DIAGNOSTIC" || recordClass == "UI_FOCUS" || Bool(decisionContext?["controlled"]) || (selected != null && candidates.Any(row => (string)row["key"] == selected.Key && (bool?)row["controlled"] == true));
            string selectedAction = selected?.Action.ToString() ?? (desired == null ? null : desired.Split('|')[0]);
            bool placementOnly = desired != null && candidates.Any(row => (string)row["key"] == desired && (bool?)row["placementOnly"] == true);
            item["decisionClass"] = controlled ? "CONTROLLED" : Mandatory(selectedAction) || placementOnly ? "MANDATORY" : "OPTIONAL";
            item["blockedByModal"] = Bool(decisionContext?["blockedByModal"]); item["cooldownActive"] = Bool(decisionContext?["cooldownActive"]); item["mandatoryWait"] = Bool(decisionContext?["mandatoryWait"]);
            if (decisionContext?["traits"] is JObject traits && traits.Count <= 16) item["traits"] = traits.DeepClone();
            if (decisionContext?["randomProof"] is JObject proof && proof["candidateKeys"] is JArray keys && keys.Count <= MaxCandidates && proof.ToString(Formatting.None).Length < 65536)
                item["randomProof"] = proof.DeepClone();
        }
        catch (Exception error) { observerFailed = true; lastFailure = error.GetType().Name + ": " + error.Message; }
    }
    private static JArray Candidates(APObservation state, ISet<string> excluded, out bool incomplete)
    {
        incomplete = false; var result = new JArray(); var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var action in state.Available.Distinct().OrderBy(x => x.ToString(), StringComparer.Ordinal))
        {
            if (!state.Targets.TryGetValue(action, out var targets) || targets == null) { incomplete = true; continue; }
            foreach (string target in targets.OrderBy(x => x, StringComparer.Ordinal))
            {
                string key = action + "|" + target;
                if (string.IsNullOrWhiteSpace(target) || key.Length > 250) { incomplete = true; continue; }
                if (!seen.Add(key) || excluded != null && excluded.Contains(key)) continue;
                if (result.Count >= MaxCandidates) { incomplete = true; continue; }
                string actionName = action.ToString();
                var row = new JObject { ["key"] = key, ["action"] = actionName, ["targetId"] = target, ["eligible"] = true,
                    ["price"] = JValue.CreateNull(), ["currency"] = JValue.CreateNull(), ["effectValue"] = JValue.CreateNull(), ["effectUnit"] = JValue.CreateNull(),
                    ["isNewSet"] = JValue.CreateNull(), ["investment"] = false, ["staffAction"] = false, ["controlled"] = false };
#if PANDA_QA_EXPERIMENTAL_ACTIONS
                if (actionName == "OpenGoalShop" && state.TargetId == target && state.TargetOwned == true && state.TargetEquipped == false)
                {
                    // The bridge reuses its shop shortcut to place an already
                    // owned target. It is not a new purchase/collection option.
                    row["price"] = 0; row["currency"] = "Gold"; row["placementOnly"] = true; row["ownedAtOffer"] = true;
                    row["collectionCandidate"] = false; row["investment"] = false;
                }
                else if (state.FurnitureOptions.TryGetValue(target, out var furniture) && furniture != null && actionName == "OpenGoalShop")
                {
                    row["price"] = furniture.Price; row["currency"] = furniture.Currency; row["effectValue"] = furniture.AddScore; row["effectUnit"] = "SCORE";
                    row["isNewSet"] = Boolean(furniture.IsNewSet); row["investment"] = true; row["collectionCandidate"] = true; row["floor"] = furniture.Floor;
                }
                else if (actionName == "RecipeOpen") { row["investment"] = true; row["price"] = Number(state.RecipePrice); row["currency"] = "Gold"; }
                else if (actionName == "StaffUpgrade")
                {
                    row["investment"] = true; row["staffAction"] = true;
                    if (state.StaffOptions.TryGetValue(target, out var staff) && staff != null) { row["price"] = staff.Price; row["currency"] = "Gold"; row["staffLevel"] = staff.Level; }
                }
                else if (actionName == "StaffEquip" || actionName == "QuestStaffGrant")
                { row["investment"] = true; row["staffAction"] = true; row["price"] = 0; row["currency"] = "Gold"; }
                if (state.PaymentOptions.TryGetValue(target, out var payment) && payment != null)
                {
                    row["price"] = payment.Price; row["currency"] = payment.Currency; row["paymentKind"] = payment.Kind; row["grant"] = payment.Grant; row["controlled"] = payment.Controlled;
                    row["investment"] = true; row["staffAction"] = actionName == "StaffDraw";
                }
#endif
                result.Add(row);
            }
        }
        return result;
    }
    internal void RecordAction(APEvent record, double? acknowledgementProcessingSeconds = null)
    {
        if (closed || observerFailed || record == null || (record.Kind != "행동 접수" && record.Kind != "행동 실패")) return;
        try
        {
            int separator = (record.Detail ?? "").IndexOf(": ", StringComparison.Ordinal); if (separator < 1) return;
            string key = record.Detail.Substring(0, separator);
            var item = opportunities.OfType<JObject>().LastOrDefault(row => (string)row["selectedKey"] == key && row["accepted"]?.Type == JTokenType.Null);
            if (item == null) return;
            bool accepted = record.Kind == "행동 접수"; item["accepted"] = accepted;
            item["acceptedSeconds"] = acknowledgementProcessingSeconds.HasValue && !double.IsNaN(acknowledgementProcessingSeconds.Value) && !double.IsInfinity(acknowledgementProcessingSeconds.Value) && acknowledgementProcessingSeconds.Value >= record.ProcessingSeconds
                ? (JToken)new JValue(acknowledgementProcessingSeconds.Value) : JValue.CreateNull();
            item["acknowledgement"] = new JObject { ["kind"] = record.Kind, ["detail"] = record.Detail.Substring(0, Math.Min(record.Detail.Length, 2048)),
                ["preDispatchObservationProcessingSeconds"] = record.ProcessingSeconds, ["actualAcknowledgementProcessingSeconds"] = item["acceptedSeconds"].DeepClone(),
                ["scope"] = "The APEvent clock is the pre-dispatch observation, not an acknowledgement timestamp. Only the separately supplied same-bridge clock is used for reaction timing. Request acknowledgement is not automatic effect completion." };
            if (accepted)
            {
                lastAcceptedAction = key.Split('|')[0]; attempted.Add(lastAcceptedAction); acceptedGeneration++;
                string detail = record.Detail;
                var counter = Regex.Match(detail, @"callCounter=(\d+)→(\d+)");
                if (lastAcceptedAction == "Call" && counter.Success && counter.Groups[1].Value != counter.Groups[2].Value)
                    CompleteEffect(item, "OBSERVED_CALL_COUNTER_CHANGE", new JObject { ["before"] = counter.Groups[1].Value, ["after"] = counter.Groups[2].Value, ["scope"] = "Call counter changed; customer creation is separate." });
                else if (lastAcceptedAction == "StaffUpgrade" && detail.Contains("결과=OBSERVED_UPGRADE") && Regex.IsMatch(detail, @"레벨=\d+→\d+"))
                    CompleteEffect(item, "OBSERVED_STAFF_LEVEL_AND_COST_RESULT", new JObject { ["detail"] = detail.Substring(0, Math.Min(detail.Length, 2048)) });
                else if ((lastAcceptedAction == "StaffEquip" && detail.Contains("결과=OBSERVED_EQUIPPED")) || (lastAcceptedAction == "QuestStaffGrant" && detail.Contains("결과=OBSERVED_GRANTED")))
                    CompleteEffect(item, "OBSERVED_STAFF_GAME_RESULT", new JObject { ["detail"] = detail.Substring(0, Math.Min(detail.Length, 2048)) });
                else if (detail.Contains("qaEffect=TABLE_EMPTY_AFTER_CLEAN")) CompleteEffect(item, "TABLE_EMPTY_AFTER_CLEAN", new JObject { ["source"] = "SAME_TARGET_POST_GAME_STATE" });
            }
            else { item["effectStatus"] = "FAILED"; item["effectEvidence"] = new JObject { ["basis"] = "REQUEST_REJECTED", ["scope"] = "Request failed; no successful game effect claimed." }; }
        }
        catch (Exception error) { observerFailed = true; lastFailure = error.GetType().Name + ": " + error.Message; }
    }
    private void ResolveObservedEffects(APObservation state)
    {
        foreach (var item in opportunities.OfType<JObject>().Where(row => (bool?)row["accepted"] == true && (string)row["effectStatus"] == "NOT_COLLECTED"))
        {
            string selected = (string)item["selectedKey"]; int separator = selected?.IndexOf('|') ?? -1; if (separator < 1) continue;
            string action = selected.Substring(0, separator), target = selected.Substring(separator + 1);
            if ((action == "OpenGoalShop" || action == "BuyGoal") && target == state.TargetId && (string)item["openingTargetId"] == target && state.TargetOwned == true && (bool?)item["openingTargetOwned"] == false)
            {
                CompleteEffect(item, "SAME_TARGET_LATER_OWNERSHIP_OBSERVED", new JObject { ["targetId"] = target, ["owned"] = true, ["processingSeconds"] = state.ProcessingSeconds, ["scope"] = "Later same-target ownership after the selected shop path; original purchase receipt is separate." });
                if (action == "BuyGoal")
                    foreach (var opening in opportunities.OfType<JObject>().Where(row => (string)row["selectedKey"] == "OpenGoalShop|" + target && (bool?)row["accepted"] == true && (string)row["effectStatus"] == "NOT_COLLECTED" && (double?)row["firstObservedSeconds"] <= (double?)item["firstObservedSeconds"]))
                        CompleteEffect(opening, "LINKED_BUY_AND_LATER_SAME_TARGET_OWNERSHIP", new JObject { ["targetId"] = target, ["purchaseOpportunityId"] = item["id"].DeepClone(), ["processingSeconds"] = state.ProcessingSeconds });
            }
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            if (action == "StaffUpgrade" && state.StaffOptions.TryGetValue(target, out var staff))
            {
                var candidate = ((JArray)item["candidates"]).FirstOrDefault(row => (string)row["key"] == selected);
                if (staff != null && (int?)candidate?["staffLevel"] is int oldLevel && staff.Level > oldLevel)
                    CompleteEffect(item, "SAME_STAFF_LATER_LEVEL_OBSERVED", new JObject { ["staffId"] = target, ["beforeLevel"] = oldLevel, ["afterLevel"] = staff.Level });
            }
#endif
        }
    }
    private static void CompleteEffect(JObject item, string basis, JObject evidence)
    { item["effectStatus"] = "COMPLETED"; evidence["basis"] = basis; item["effectEvidence"] = evidence; }
    private static bool Mandatory(string action) => new[] { "ConfirmCustomerIntroduction", "CloseStartupNotice", "SelectGoal", "BuyGoal", "EquipGoal", "CloseGoalShop", "RecipeSelect", "RecipeBuy", "RecipeClose" }.Contains(action);
    internal void Complete()
    {
        if (closed) return; closed = true;
        try
        {
            JObject content = Content(); byte[] bytes = new UTF8Encoding(false).GetBytes(content.ToString(Formatting.Indented) + "\n");
            while (bytes.Length > MaxBytes && opportunities.Count > 0)
            { opportunities.RemoveAt(opportunities.Count - 1); limitReached = true; content = Content(); bytes = new UTF8Encoding(false).GetBytes(content.ToString(Formatting.Indented) + "\n"); }
            if (bytes.Length > MaxBytes || (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) throw new InvalidOperationException("Bounded evidence output invalid.");
            using (var stream = new FileStream(Path.Combine(directory, "persona-evaluation-evidence.json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
            fileSha256 = Hash(bytes);
        }
        catch (Exception error) { observerFailed = true; lastFailure = error.GetType().Name + ": " + error.Message; }
    }
    private JObject Content() => new JObject { ["schemaVersion"] = 1, ["runId"] = runId, ["policyId"] = policyId, ["seed"] = seed,
        ["rulesVersion"] = (string)rules?["version"], ["rulesSha256"] = (string)rules?["sha256"], ["capturedBeforePlay"] = rules != null,
        ["recordClass"] = recordClass, ["limitReached"] = limitReached, ["observerFailed"] = observerFailed, ["lastFailure"] = lastFailure,
        ["opportunities"] = opportunities, ["scope"] = "Actual bridge-admitted optional opportunities only. Repeated waiting polls share one identity; accepted requests and observed effects are separate. No policy final score is recorded." };
    internal JObject Summary() => new JObject { ["schemaVersion"] = 1, ["runId"] = runId, ["fileName"] = "persona-evaluation-evidence.json",
        ["status"] = fileSha256 == null ? closed ? "INCOMPLETE" : "COLLECTING" : observerFailed || limitReached ? "PARTIAL" : "CAPTURED", ["sha256"] = fileSha256,
        ["rulesVersion"] = (string)rules?["version"], ["rulesSha256"] = (string)rules?["sha256"], ["opportunityCount"] = opportunities.Count,
        ["limitReached"] = limitReached, ["observerFailed"] = observerFailed, ["lastFailure"] = lastFailure };
    private static string Text(JToken token) => token?.Type == JTokenType.String ? (string)token : null;
    private static bool Bool(JToken token) => token?.Type == JTokenType.Boolean && (bool)token;
    private static JToken Number(long? value) => value.HasValue ? (JToken)new JValue(value.Value) : JValue.CreateNull();
    private static JToken Boolean(bool? value) => value.HasValue ? (JToken)new JValue(value.Value) : JValue.CreateNull();
    private static string Hash(byte[] bytes) { using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
}
#endif
