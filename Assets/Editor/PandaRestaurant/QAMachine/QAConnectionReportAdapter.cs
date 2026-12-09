#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    // A report projection, not another runner, ledger or verdict state machine.
    [Serializable] public sealed class QARunConnection
    {
        public int Version = 1;
        public string Module, Purpose, RequestSource, ScenarioId, ScenarioVersion, InputReference, InputFingerprint;
        public string SourceAndAssumptions, Units, Readiness, Phase, ExecutionState, EvidenceKind;
        public string InputVersion, OutputVersion;
        public Dictionary<string, string> Axes = new Dictionary<string, string>();
        public Dictionary<string, string> References = new Dictionary<string, string>();
    }

    public static class QAConnectionReportAdapter
    {
        public const string Unknown = "NOT_COLLECTED";
        public static QARunConnection Read(JObject raw)
        {
            var c = new QARunConnection { Module = Unknown, Purpose = Unknown, RequestSource = Unknown,
                ScenarioId = Unknown, ScenarioVersion = Unknown, InputReference = Unknown, InputFingerprint = Unknown,
                SourceAndAssumptions = Unknown, Units = Unknown, Readiness = Unknown, Phase = Unknown,
                ExecutionState = Unknown, EvidenceKind = Unknown, InputVersion = Unknown, OutputVersion = Unknown };
            foreach (string key in new[] { "Execution", "Checks", "SaveContent", "Cleanup", "Workspace", "EconomicAssessment", "ScreenVerification" }) c.Axes[key] = Unknown;
            if (raw == null) return c;
            c.RequestSource = Value(raw["RequestSource"]); c.Phase = Value(raw["Phase"]); c.ExecutionState = Value(raw["State"]);
            c.OutputVersion = Value(raw["FormatVersion"]); c.Axes["Workspace"] = Value(raw["WorkspaceResult"]);
            c.References["RawState"] = "State"; c.References["RunId"] = Value(raw["RunId"]);
            c.References["Workspace"] = "WorkspaceResult";
            var ui = raw["UiExecution"] as JObject;
            var execution = raw["EconomyExecution"] as JObject;
            var model = raw["EconomyModel"] as JObject;
            var comparison = raw["EconomyComparison"] as JObject;
            if (ui != null)
            {
                c.Module = "PRODUCTION_UI"; c.Purpose = Value(ui["Purpose"]); c.EvidenceKind = Value(ui["InputMethod"]);
                c.RequestSource = Value(ui["RequestSource"]); c.ScenarioId = Value(ui["ScenarioId"]); c.ScenarioVersion = Value(ui["ScenarioVersion"]);
                c.InputReference = Value(ui["InputReference"]); c.InputFingerprint = Value(ui["InputFingerprint"]);
                c.SourceAndAssumptions = Value(ui["InitialState"]); c.Units = Value(ui["TimeUnit"]); c.Readiness = Value(ui["Readiness"]);
                c.InputVersion = c.ScenarioVersion;
                foreach (string key in c.Axes.Keys.ToArray()) c.Axes[key] = Value(ui[key]);
                c.References["Input"] = "UiExecution"; c.References["ObservedStages"] = "UiExecution.Stages";
            }
            else if (execution != null)
            {
                c.Module = "PRODUCTION_OBSERVATION"; c.Purpose = "OWNED_MEMORY_INITIAL_STATE_SKIP";
                c.RequestSource = Value(execution["RequestSource"]); c.EvidenceKind = "RECORDED_PRODUCTION_BRIDGE_EVENTS";
                c.InputReference = "FixedPlan / source-contract.json / independent-expectation.json";
                c.InputFingerprint = Value((raw["SourceIdentity"] as JObject)?["Value"]);
                c.SourceAndAssumptions = Value((raw["StartState"] as JObject)?["Source"]);
                c.ScenarioId = SelectedIds(raw); c.Units = "single owned memory profile / observed callbacks";
                foreach (string key in new[] { "Execution", "SaveContent", "Cleanup", "Workspace", "SaveResponses", "ReadConversion" }) c.Axes[key] = Value(execution[key]);
                c.References["Axes"] = "EconomyExecution";
            }
            else if (comparison != null)
            {
                c.Module = "ECONOMY_COMPARISON"; c.Purpose = "SAVED_RESULT_COMPARISON"; c.RequestSource = First(comparison["RequestSource"], raw["RequestSource"]);
                c.EvidenceKind = "SAVED_RESULTS_NO_RECALCULATION"; c.Readiness = Value(comparison["Status"]);
                c.ScenarioId = Value(comparison["ComparisonId"]); c.InputReference = "EconomyComparison.A / B";
                c.InputFingerprint = Value((comparison["A"] as JObject)?["FileSha256"]) + " / " + Value((comparison["B"] as JObject)?["FileSha256"]);
                c.SourceAndAssumptions = "EconomyComparison.A.Result.Plan / B.Result.Plan"; c.Units = Value(comparison["TimeUnit"]);
                c.Axes["Execution"] = Value(comparison["Status"]);
                foreach (string key in new[] { "EconomicAssessment", "ScreenVerification", "GameComparison" }) c.Axes[key] = Value(comparison[key]);
                c.References["Inputs"] = "EconomyComparison.A.ReportPath / B.ReportPath";
            }
            else if (model != null)
            {
                var r = model["Result"] as JObject; var p = r?["Plan"] as JObject;
                c.Module = "ECONOMY_MODEL"; c.Purpose = Value(p?["Purpose"]); c.RequestSource = First(r?["RequestSource"], raw["RequestSource"]);
                c.ScenarioId = Value(p?["ModelId"]); c.ScenarioVersion = Value(p?["RevisionId"]);
                c.InputVersion = Value(p?["SchemaVersion"]) + " / model " + Value(p?["ModelVersion"]);
                c.InputReference = "EconomyModel.Result.Snapshot / Plan"; c.InputFingerprint = Value(r?["InputHash"]);
                c.SourceAndAssumptions = "EconomyModel.Result.Plan.Source / Assumptions / Experiment";
                c.Units = Value(p?["TimeUnit"]) + "; separate currency units in Snapshot.Currencies";
                c.Readiness = Value((r?["Readiness"] as JObject)?["Status"]); c.EvidenceKind = "PURE_MODEL";
                c.Axes["Execution"] = Value(r?["Status"]); c.Axes["Checks"] = Value(model["ToolTestStatus"]);
                c.Axes["EconomicAssessment"] = Value(r?["EconomicAssessment"]); c.Axes["GameComparison"] = Value(r?["GameComparison"]);
                c.References["TransactionOutcomes"] = "EconomyModel.Result.Ledger.Outcome (REJECTED is not a tool failure)";
                c.References["Cancellation"] = "EconomyModel.Result.CancelRequestedUtc / Counts / EndReason";
                if (p?["Policies"] is JObject)
                {
                    c.SourceAndAssumptions += " / Policies.Source / Policies.EvidenceKind / Policies.Assumption";
                    c.References["PolicyInput"] = "EconomyModel.Result.Plan.Policies";
                    c.References["PolicyDecisions"] = "EconomyModel.Result.Policy.Decisions / Actions / Transactions";
                    c.References["TransactionLedgerLink"] = "PolicyId / DecisionId / ActionId / TransactionId / DeliveryId; ledger row count differs from transaction count";
                    c.References["Advertisement"] = "EconomyModel.Result.Policy.Advertisement (analytical completions; no SDK)";
                    c.References["Cash"] = "EconomyModel.Result.Policy.Cash (model cash budget; no payment receipt)";
                }
            }
            else if (raw["EconomyInput"] is JObject input)
            {
                c.Module = "ECONOMY_INPUT"; c.Purpose = Value(input["Scope"]); c.Readiness = Value(input["Readiness"]);
                c.ScenarioId = Value(input["ScenarioId"]); c.ScenarioVersion = Value(input["ScenarioRevisionId"]);
                c.InputFingerprint = Value(input["SnapshotContentHash"]) + " / " + Value(input["ScenarioContentHash"]);
                c.InputReference = "EconomyInput"; c.EvidenceKind = "INPUT_VALIDATION_ONLY";
            }
            else if (raw["EconomyObservation"] is JObject observation)
            {
                c.Module = "OBSERVATION_PREPARATION"; c.Readiness = Value(observation["ExecutionAuthorization"]);
                c.EvidenceKind = "PREPARATION_RECORD"; c.InputReference = "EconomyObservation";
            }
            else
            {
                c.Module = raw["IsSelfTest"]?.Type == JTokenType.Boolean && (bool)raw["IsSelfTest"] ? "TOOL_CHECK" : "FUNCTION_QA";
                c.Purpose = "SELECTED_REGISTERED_SCENARIOS"; c.ScenarioId = SelectedIds(raw);
                c.InputReference = raw["FixedPlan"] is JObject ? "FixedPlan / iterations.jsonl" : "Settings (legacy; fixed plan missing)";
                if (raw["FixedPlan"] is JObject plan) c.InputFingerprint = Hash(plan.ToString(Formatting.None));
                c.SourceAndAssumptions = Value((raw["StartState"] as JObject)?["Source"]);
                c.Units = "scenario iterations; not model events or UI sessions";
                c.EvidenceKind = raw["IsSelfTest"]?.Type == JTokenType.Boolean && (bool)raw["IsSelfTest"] ? "TOOL_CHECK_RECORD" : "REGISTERED_EXECUTOR_RECORD";
                c.References["SelectionAndCounters"] = "FixedPlan.Selections / Results";
            }
            return c;
        }
        static string SelectedIds(JObject raw)
        {
            var plan = raw["FixedPlan"] as JObject ?? raw["Settings"] as JObject;
            var selected = plan?["Selections"] as JArray;
            return selected == null ? Unknown : string.Join(", ", selected.OfType<JObject>().Select(x => Value(x["ScenarioId"])));
        }
        static string First(JToken a, JToken b) => Value(a) != Unknown ? Value(a) : Value(b);
        public static string Value(JToken token) => token == null || token.Type == JTokenType.Null || token.Type == JTokenType.Undefined
            ? Unknown : token.Type == JTokenType.String ? (string)token ?? Unknown : token.ToString(Formatting.None);
        static string Hash(string value) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", ""); }
    }
}
#endif
