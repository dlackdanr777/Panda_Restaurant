#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine.AutoPlay
{
    // The existing planning-hypothesis equations, evaluated once per observed
    // ledger sequence. This class never changes game data, dispatches or stops.
    internal sealed class AP01RuntimePsychology
    {
        internal const string BindingVersion = "fixed-profile-and-collection-delta-v1";
        private const int RecordLimit = 10000;
        private static readonly string[] Keys = { "fun", "achievement", "expectation", "attachment", "frustration", "fatigue", "boredom" };
        private static readonly string[] Kinds = { "tutorialReward", "coinCollection", "furnitureSpend", "recipeSpend" };
        private readonly string runId;
        private readonly JObject config;
        private readonly JObject fixedTraits;
        private readonly Dictionary<string, double> state = new Dictionary<string, double>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> repetitions = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<int, string> seen = new Dictionary<int, string>();
        private readonly Action<JObject> emit;
        private readonly double factor, initialCollection, initialFatigue;
        private double prior, previousSample = -1, riskSince = -1, sustainedAt = -1;
        private long decisionSequence;
        private int acceptedEvents, duplicateEvents, invalidEvents, emittedRecords, eventWriteFailures;
        private int lastInputSequence;
        private bool initialEmitted, conflictedInput, recordLimitReached;
        private string lastDecisionKey;
        private bool dispatchRecorded;

        private AP01RuntimePsychology(string id, JObject model, JObject traits, string mode, string scenario,
            string riskMode, string rawHash, string normalizedHash, Action<JObject> sink)
        {
            runId = id; config = model; fixedTraits = traits; Mode = mode; Scenario = scenario;
            RiskMode = riskMode; RawConfigSha256 = rawHash; NormalizedConfigSha256 = normalizedHash;
            BoundConfigSha256 = Hash(Encoding.UTF8.GetBytes(config.ToString(Formatting.None)));
            emit = sink; factor = Number(config["modes"][scenario]);
            foreach (string key in Keys) state[key] = Number(config["baseline"][key]);
            initialFatigue = state["fatigue"]; initialCollection = CollectionValue();
            ModelVersion = (string)config["modelVersion"];
        }

        internal static AP01RuntimePsychology Create(string runId, byte[] rawConfig, string expectedRawSha256,
            string mode, string scenario, string riskMode, IReadOnlyDictionary<string, int> fixedTraits, Action<JObject> emit)
        {
            if (!Guid.TryParseExact(runId, "N", out var id) || id == Guid.Empty || id.ToString("N") != runId ||
                rawConfig == null || rawConfig.Length == 0 || rawConfig.Length > 65536 ||
                !string.Equals(Hash(rawConfig), expectedRawSha256, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Psychology run/config identity mismatch.");
            if (mode != "off" && mode != "on") throw new ArgumentException("Unsupported psychology mode.");
            if (scenario != "base" && scenario != "conservative" && scenario != "positive") throw new ArgumentException("Unsupported psychology scenario.");
            if (riskMode != "continue" && riskMode != "stop-at-threshold") throw new ArgumentException("Unsupported psychology risk mode.");
            JObject model;
            using (var reader = new JsonTextReader(new System.IO.StringReader(new UTF8Encoding(false, true).GetString(rawConfig).TrimStart('\uFEFF')))
                { DateParseHandling = DateParseHandling.None, MaxDepth = 24 })
            {
                model = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (reader.Read()) throw new ArgumentException("Trailing psychology config data.");
            }
            Validate(model);
            string normalizedHash = Hash(Encoding.UTF8.GetBytes(model.ToString(Formatting.None)));
            var traitRecord = new JObject();
            if (fixedTraits != null)
            {
                foreach (var trait in fixedTraits)
                {
                    if (trait.Value < 0 || trait.Value > 100) throw new ArgumentException("Invalid fixed psychology trait.");
                    traitRecord[trait.Key] = trait.Value;
                }
                if (!fixedTraits.TryGetValue("collection", out int collection) || !fixedTraits.TryGetValue("patience", out int patience))
                    throw new ArgumentException("Missing bound psychology traits.");
                // The baseline state remains unchanged. Both OFF and ON use
                // the same actual profile traits and the same bound config.
                model["player"]["collection"] = collection;
                model["player"]["patience"] = patience;
            }
            else if (mode == "on") throw new ArgumentException("Dynamic psychology requires an actual persona profile.");
            return new AP01RuntimePsychology(runId, model, traitRecord, mode, scenario, riskMode,
                Hash(rawConfig), normalizedHash, emit);
        }

        internal bool Enabled => Mode == "on";
        internal string Mode { get; }
        internal string Scenario { get; }
        internal string RiskMode { get; }
        internal string ModelVersion { get; }
        internal string RawConfigSha256 { get; }
        internal string NormalizedConfigSha256 { get; }
        internal string BoundConfigSha256 { get; }
        internal bool BehaviorApplied { get; private set; }
        internal bool HypotheticalEndRequested { get; private set; }
        internal bool HypotheticalEndApplied { get; private set; }
        internal string HypotheticalEndReason => HypotheticalEndRequested ? "MODEL_THRESHOLD_AT_OBSERVED_LEDGER_EVENTS; sustainedAtLedgerSeconds=" + sustainedAt.ToString("R", CultureInfo.InvariantCulture) : null;
        internal string ModelIntent { get; private set; } = "NONE";
        internal string CurrentDecisionId { get; private set; }
        internal int AppliedDecisionCount { get; private set; }
        internal int ChangedSelectionCount { get; private set; }
        internal double CollectionDelta => Enabled ? CollectionValue() - initialCollection : 0;
        internal double DelayCorrection(int baseActivity) => Enabled ? Math.Min(Math.Max(0, baseActivity), Math.Max(0, state["fatigue"] - initialFatigue)) * 0.02 : 0;

        internal void ObserveLedger(AP01PlayerGoldLedger.Entry entry)
        {
            EnsureInitial();
            if (entry == null) { invalidEvents++; return; }
            string kind = Category(entry.source, entry.observed);
            if (entry.sequence <= 0 || !Finite(entry.processingSeconds) || entry.processingSeconds < 0 || kind == "staffSpend")
            { invalidEvents++; return; } // The existing JS model has no staff-spend effect.
            string signature = new JArray(kind, entry.source, entry.sourceReference, entry.processingSeconds,
                entry.before, entry.after, entry.observed).ToString(Formatting.None);
            if (seen.TryGetValue(entry.sequence, out var old))
            {
                if (old == signature) duplicateEvents++;
                else { invalidEvents++; conflictedInput = true; }
                return;
            }
            if (conflictedInput || seen.Count >= 10000 || entry.processingSeconds < prior)
            { invalidEvents++; conflictedInput = true; return; }
            seen.Add(entry.sequence, signature);
            JObject before = StateRecord();
            double elapsed = (entry.processingSeconds - prior) / 60;
            prior = entry.processingSeconds;
            state["fatigue"] = Clamp(state["fatigue"] + elapsed * Number(config["minutes"]["fatigueGrowth"]));
            state["boredom"] = Clamp(state["boredom"] + elapsed * Number(config["minutes"]["boredomGrowth"]));
            state["frustration"] = Clamp(state["frustration"] + elapsed * Number(config["minutes"]["frustrationGrowth"]));
            repetitions.TryGetValue(kind, out int count); repetitions[kind] = ++count;
            double scale = factor / (1 + (count - 1) * Number(config["repeatDiminishing"]));
            if (config["eventEffects"][kind] is JObject effects)
                foreach (var effect in effects) state[effect.Key] = Clamp(state[effect.Key] + Number(effect.Value) * scale);
            if (kind == "coinCollection" || kind == "tutorialReward")
                state["boredom"] = Clamp(state["boredom"] - Number(config["minutes"]["recoveryPerObservedReward"]) * scale);
            double risk = RiskValue();
            if (risk >= Number(config["dropout"]["threshold"]))
            {
                if (riskSince < 0 || previousSample < 0 || prior - previousSample > Number(config["dropout"]["maxEvidenceGapSeconds"])) riskSince = prior;
                if (sustainedAt < 0 && prior - riskSince >= Number(config["dropout"]["sustainSeconds"])) sustainedAt = prior;
            }
            else riskSince = -1;
            previousSample = prior; acceptedEvents++; lastInputSequence = entry.sequence;
            var record = Record("INPUT");
            record["inputSequence"] = entry.sequence; record["inputKind"] = kind;
            record["source"] = entry.source; record["reference"] = entry.sourceReference;
            record["ledgerProcessingSeconds"] = entry.processingSeconds;
            record["observedGoldDelta"] = entry.observed; record["observedGoldAfter"] = entry.after;
            record["beforeState"] = before; record["afterState"] = StateRecord();
            Emit(record);
            if (Enabled && RiskMode == "stop-at-threshold" && sustainedAt >= 0 && !HypotheticalEndRequested && !conflictedInput)
            {
                HypotheticalEndRequested = true; ModelIntent = "END";
                var end = Record("END_REQUEST"); end["reason"] = HypotheticalEndReason;
                end["ledgerProcessingSeconds"] = prior; end["state"] = StateRecord(); Emit(end);
            }
        }

        // Called only after the ordinary real-candidate scoring path used the
        // effective collection/delay. Protected popup and transaction paths do
        // not call it and are never marked behavior-applied by configuration.
        internal void RecordDecision(APObservation observation, int candidateCount, APDecision baseSelected, APDecision selected,
            int baseSelectedScore, int selectedScore, int selectedBaseScore, double baseDelay, double appliedDelay, bool waiting)
        {
            EnsureInitial();
            CurrentDecisionId = runId + "/psych/" + (++decisionSequence).ToString(CultureInfo.InvariantCulture);
            lastDecisionKey = selected?.Key; dispatchRecorded = false;
            bool applied = Enabled && candidateCount > 0 && selected != null;
            bool changed = baseSelected?.Key != selected?.Key;
            if (applied) { BehaviorApplied = true; AppliedDecisionCount++; if (changed) ChangedSelectionCount++; }
            if (!HypotheticalEndRequested) ModelIntent = applied && waiting && appliedDelay > baseDelay ? "WAIT" : "NONE";
            var record = Record("DECISION"); record["decisionId"] = CurrentDecisionId;
            record["playSeconds"] = observation?.PlaySeconds; record["processingSeconds"] = observation?.ProcessingSeconds;
            record["decisionClock"] = "STAGE_BRIDGE_PROCESSING_SECONDS_NOT_LEDGER_CLOCK";
            record["state"] = StateRecord(); record["currentInputSequence"] = lastInputSequence;
            record["candidateCount"] = candidateCount; record["baseSelectedKey"] = baseSelected?.Key;
            record["selectedKey"] = selected?.Key; record["selectionChanged"] = changed;
            record["baseSelectedScore"] = candidateCount > 0 ? (JToken)new JValue(baseSelectedScore) : JValue.CreateNull();
            record["selectedScore"] = candidateCount > 0 ? (JToken)new JValue(selectedScore) : JValue.CreateNull();
            record["selectedBaseScore"] = candidateCount > 0 ? (JToken)new JValue(selectedBaseScore) : JValue.CreateNull();
            record["selectedCorrection"] = candidateCount > 0 ? (JToken)new JValue(selectedScore - selectedBaseScore) : JValue.CreateNull();
            record["collectionCorrection"] = CollectionDelta; record["delayBaseSeconds"] = baseDelay;
            record["delayAppliedSeconds"] = appliedDelay; record["delayCorrectionSeconds"] = appliedDelay - baseDelay;
            record["appliedInDecision"] = applied; record["waiting"] = waiting; Emit(record);
        }

        internal void ObserveDispatch(APDecision decision, bool accepted)
        {
            if (decision == null || CurrentDecisionId == null || decision.Key != lastDecisionKey || dispatchRecorded)
            { if (!HypotheticalEndRequested) ModelIntent = "NONE"; return; }
            dispatchRecorded = true;
            var record = Record("DISPATCH"); record["decisionId"] = CurrentDecisionId;
            record["selectedKey"] = decision.Key; record["accepted"] = accepted;
            record["scope"] = "Actual adapter acknowledgement; acceptance is not completed acquisition or growth.";
            Emit(record);
        }

        internal void PreserveTransaction()
        {
            CurrentDecisionId = null; lastDecisionKey = null;
            if (!HypotheticalEndRequested) ModelIntent = "NONE";
        }

        internal void RecordEndApplied(double playSeconds, double processingSeconds)
        {
            if (!Enabled || !HypotheticalEndRequested || HypotheticalEndApplied) return;
            HypotheticalEndApplied = true; BehaviorApplied = true; ModelIntent = "END";
            var record = Record("END_APPLIED"); record["reason"] = HypotheticalEndReason;
            record["playSeconds"] = playSeconds; record["processingSeconds"] = processingSeconds;
            record["scope"] = "Model hypothesis requests the existing owner-checked cooperative UserStop; cleanup is verified separately.";
            Emit(record);
        }

        internal JObject Snapshot()
        {
            var record = Record("SUMMARY"); record["state"] = StateRecord();
            record["fixedTraits"] = fixedTraits.DeepClone(); record["initialState"] = InitialStateRecord();
            record["acceptedEvents"] = acceptedEvents; record["duplicateEventsIgnored"] = duplicateEvents;
            record["invalidEventsSkipped"] = invalidEvents; record["conflictingInput"] = conflictedInput;
            record["lastInputSequence"] = lastInputSequence; record["ledgerProcessingSeconds"] = prior;
            record["appliedDecisionCount"] = AppliedDecisionCount; record["changedSelectionCount"] = ChangedSelectionCount;
            record["eventWriteFailures"] = eventWriteFailures; record["observationLimitReached"] = recordLimitReached;
            record["hypotheticalEndRequested"] = HypotheticalEndRequested; record["hypotheticalEndApplied"] = HypotheticalEndApplied;
            record["hypotheticalEndReason"] = HypotheticalEndReason;
            record["scope"] = "Planning hypothesis over observed ledger events only; no human measurement, game rewards, eligibility changes, hidden static state or full-session reconstruction.";
            return record;
        }

        private void EnsureInitial()
        {
            if (initialEmitted) return;
            initialEmitted = true; var record = Record("INITIAL");
            record["fixedTraits"] = fixedTraits.DeepClone(); record["initialState"] = InitialStateRecord(); Emit(record);
        }
        private JObject Record(string phase) => new JObject { ["type"] = "PSYCHOLOGY_OBSERVATION", ["schemaVersion"] = 1,
            ["runId"] = runId, ["phase"] = phase, ["mode"] = Mode, ["scenario"] = Scenario, ["riskMode"] = RiskMode,
            ["modelVersion"] = ModelVersion, ["rawConfigSha256"] = RawConfigSha256, ["normalizedConfigSha256"] = NormalizedConfigSha256,
            ["boundConfigSha256"] = BoundConfigSha256, ["bindingVersion"] = BindingVersion,
            ["behaviorApplied"] = BehaviorApplied, ["modelIntent"] = ModelIntent,
            ["modelClock"] = "LEDGER_PROCESSING_SECONDS_SINCE_LEDGER_START" };
        private void Emit(JObject record)
        {
            if (emittedRecords >= RecordLimit) { recordLimitReached = true; return; }
            emittedRecords++;
            try { emit?.Invoke(record); } catch (Exception) { eventWriteFailures++; }
        }
        private JObject StateRecord()
        {
            var value = new JObject(); foreach (string key in Keys) value[key] = Round(state[key]);
            value["collection"] = Round(CollectionValue()); value["dropoutRiskPartial"] = Round(RiskValue()); return value;
        }
        private JObject InitialStateRecord()
        {
            var value = (JObject)config["baseline"].DeepClone();
            value["collection"] = Round(initialCollection); return value;
        }
        private double CollectionValue()
        {
            double trait = Number(config["player"]["collection"]), middle = Number(config["collection"]["middleTrait"]);
            string left = trait <= middle ? "low" : "balanced", right = trait <= middle ? "balanced" : "high";
            double fraction = trait <= middle ? trait / middle : (trait - middle) / (100 - middle);
            double basis = Number(config["collection"][left]["base"]), amplitude = Number(config["collection"][left]["increase"]);
            basis += (Number(config["collection"][right]["base"]) - basis) * fraction;
            amplitude += (Number(config["collection"][right]["increase"]) - amplitude) * fraction;
            double x = ((bool)config["collection"]["linkEnabled"] ? state["fun"] : Number(config["baseline"]["fun"])) / 100;
            return Clamp(basis + amplitude * (3 * x * x - 2 * x * x * x));
        }
        private double RiskValue()
        {
            var weights = config["dropoutModel"]; double value = Number(weights["bias"]);
            foreach (string key in Keys) value += Number(weights[key]) * state[key];
            value += Number(weights["collection"]) * CollectionValue() + Number(weights["patience"]) * Number(config["player"]["patience"]);
            return Clamp(value);
        }
        private static string Category(string source, long observed)
        {
            if ((source == "TUTORIAL_START_REWARD" || source == "TUTORIAL_COMPLETION_REWARD") && observed >= 0) return "tutorialReward";
            if (source == "COIN_COLLECTION" && observed >= 0) return "coinCollection";
            if (source == "FURNITURE_PURCHASE" && observed <= 0) return "furnitureSpend";
            if (source == "RECIPE_PURCHASE" && observed <= 0) return "recipeSpend";
            if (source == "STAFF_UPGRADE" && observed <= 0) return "staffSpend";
            return "unclassified";
        }
        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        private static double Number(JToken token)
        {
            if (token == null || (token.Type != JTokenType.Float && token.Type != JTokenType.Integer)) throw new ArgumentException("Missing psychology number.");
            double value = (double)token; if (!Finite(value)) throw new ArgumentException("Nonfinite psychology number."); return value;
        }
        private static void Range(JToken value, double min, double max)
        { double number = Number(value); if (number < min || number > max) throw new ArgumentException("Out-of-range psychology parameter."); }
        private static double Clamp(double value) => Math.Max(0, Math.Min(100, value));
        private static double Round(double value) => Math.Floor(value * 100 + 0.5) / 100;
        private static string Hash(byte[] bytes)
        { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
        private static void Validate(JObject c)
        {
            if (c == null || string.IsNullOrWhiteSpace((string)c["modelVersion"]) || !(c["eventEffects"] is JObject) || !(c["dropoutModel"] is JObject)) throw new ArgumentException("Incomplete psychology model.");
            foreach (string key in Keys) Range(c["baseline"]?[key], 0, 100);
            foreach (string key in new[] { "collection", "patience", "spending" }) Range(c["player"]?[key], 0, 100);
            Range(c["player"]?["virtualBudget"], 0, 1000000000);
            if (c["player"]?["freeOnly"]?.Type != JTokenType.Boolean || c["collection"]?["linkEnabled"]?.Type != JTokenType.Boolean) throw new ArgumentException("Invalid psychology boolean.");
            foreach (string mode in new[] { "base", "conservative", "positive" }) Range(c["modes"]?[mode], 0, 10);
            Range(c["repeatDiminishing"], 0, 10);
            foreach (string key in new[] { "fatigueGrowth", "boredomGrowth", "frustrationGrowth", "recoveryPerObservedReward" }) Range(c["minutes"]?[key], 0, 100);
            foreach (string curve in new[] { "low", "balanced", "high" }) foreach (string key in new[] { "base", "increase" }) Range(c["collection"]?[curve]?[key], 0, 100);
            Range(c["collection"]?["middleTrait"], 0.01, 99.99);
            foreach (string kind in Kinds) if (c["eventEffects"][kind] is JObject effects) foreach (var effect in effects)
            { if (Array.IndexOf(Keys, effect.Key) < 0) throw new ArgumentException("Unknown psychology event effect."); Range(effect.Value, -100, 100); }
            Range(c["dropout"]?["threshold"], 0, 100); Range(c["dropout"]?["sustainSeconds"], 1, 86400); Range(c["dropout"]?["maxEvidenceGapSeconds"], 1, 86400);
            Range(c["dropoutModel"]?["bias"], -1000, 1000);
            foreach (string key in Keys) Range(c["dropoutModel"]?[key], -10, 10);
            Range(c["dropoutModel"]?["collection"], -10, 10); Range(c["dropoutModel"]?["patience"], -10, 10);
        }
    }
}
#endif
