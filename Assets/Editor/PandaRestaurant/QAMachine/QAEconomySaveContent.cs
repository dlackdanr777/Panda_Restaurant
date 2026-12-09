#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomySaveContentInput
    {
        public string RequestId, Kind, Table, ExpectedPhase, ExpectedSource, ResponseStatus;
        public long Sequence;
        public string ExpectedJson, PayloadJson, CommittedRowJson, ReadbackJson, CaptureError;
    }
    [Serializable] public sealed class QAEconomySaveContentResult
    {
        public string RequestId, Kind, Table, ExpectedPhase, ExpectedSource;
        public long Sequence;
        public string State = "INCONCLUSIVE", ResponseState = "NOT_VERIFIED", PayloadState = "NOT_VERIFIED",
            CommittedRowState = "NOT_VERIFIED", ReadbackState = "NOT_VERIFIED";
        public string Cause = "NOT_DETERMINED_BY_CONTENT_COMPARISON";
        public string ExpectedJson, PayloadJson, CommittedRowJson, ReadbackJson;
        public List<string> Issues = new List<string>();
    }
    [Serializable] public sealed class QAEconomySaveContentSummary
    {
        public string State = "INCONCLUSIVE", Scope = "OWNED_MEMORY_SAVE_BOUNDARY",
            FullProfileReload = "NOT_VERIFIED", ServerDurability = "NOT_VERIFIED";
        public int RequestCount, Passed, Failed, Unverified, ResponseSuccesses;
        public List<QAEconomySaveContentResult> Records = new List<QAEconomySaveContentResult>();
    }
    [Serializable] public sealed class QAEconomyProductionActualCounts
    {
        public string Provenance = "BRIDGE_EVENTS_AND_OWNED_TRANSPORT";
        public int Profiles, OwnedObjects, RestoreCalls, StageApplications, PreparationRequests,
            ActualSkipInvocations, SaveRequests, SaveSuccessResponses, CompletedCallbacks, Disposals, PlayRuns;
    }

    // Value-only verification. Expected JSON is frozen from the independent source contract;
    // payload, committed row, and SDK FlattenRows readback are separate observed inputs.
    public static class QAEconomySaveContent
    {
        static readonly string[] MoneyFields = { "Money", "TotalAddMoney", "DailyAddMoney", "WeeklyAddMoney" };
        public static QAEconomySaveContentResult Validate(QAEconomySaveContentInput input)
        {
            if (input == null) return new QAEconomySaveContentResult { Issues = new List<string> { "No request evidence." } };
            var r = new QAEconomySaveContentResult { RequestId = input.RequestId, Sequence = input.Sequence,
                Kind = input.Kind, Table = input.Table, ExpectedPhase = input.ExpectedPhase, ExpectedSource = input.ExpectedSource,
                ExpectedJson = input.ExpectedJson, PayloadJson = input.PayloadJson, CommittedRowJson = input.CommittedRowJson,
                ReadbackJson = input.ReadbackJson, ResponseState = input.ResponseStatus == "Success" ? "PASS" : input.ResponseStatus ?? "NOT_VERIFIED" };
            var expected = Read(input.ExpectedJson, "independent expectation", r);
            var payload = Read(input.PayloadJson, "request payload", r);
            var row = Read(input.CommittedRowJson, "committed row", r);
            var readback = Read(input.ReadbackJson, "SDK readback", r);
            if (!string.IsNullOrEmpty(input.CaptureError)) r.Issues.Add("Capture: " + input.CaptureError);
            if (string.IsNullOrEmpty(input.RequestId) || input.Sequence <= 0 || string.IsNullOrEmpty(input.ExpectedSource)
                || string.IsNullOrEmpty(input.ExpectedPhase)) r.Issues.Add("Request/phase/source identity is missing.");
            bool validExpected = ValidateExpected(expected, input.Table, r);
            if (validExpected && payload != null) r.PayloadState = CheckContract(expected, payload, input.Kind, input.Table, false, r, "payload") ? "PASS" : "FAIL";
            if (validExpected && row != null)
            {
                bool good = CheckContract(expected, row, input.Kind, input.Table, true, r, "committed row");
                if (payload != null) foreach (var p in payload.Properties())
                    if (!JToken.DeepEquals(p.Value, row[p.Name])) { good = false; r.Issues.Add("Committed row differs from request field: " + p.Name); }
                r.CommittedRowState = good ? "PASS" : "FAIL";
            }
            if (row != null && readback != null)
            {
                // SDK row metadata belongs to the response envelope; all stored fields remain exact.
                var normalized = (JObject)readback.DeepClone(); normalized.Remove("owner_inDate"); normalized.Remove("inDate");
                bool same = JToken.DeepEquals(row, normalized);
                r.ReadbackState = same ? "PASS" : "FAIL";
                if (!same) r.Issues.Add("Actual SDK FlattenRows readback differs from the committed row.");
            }
            if (r.PayloadState == "FAIL" || r.CommittedRowState == "FAIL" || r.ReadbackState == "FAIL") r.State = "FAIL";
            else if (r.ResponseState == "PASS" && r.PayloadState == "PASS" && r.CommittedRowState == "PASS"
                && r.ReadbackState == "PASS" && r.Issues.Count == 0) r.State = "PASS";
            return r;
        }
        public static QAEconomySaveContentSummary Summarize(IEnumerable<QAEconomySaveContentInput> requests)
        {
            var s = new QAEconomySaveContentSummary();
            if (requests != null) foreach (var request in requests) s.Records.Add(Validate(request));
            s.RequestCount = s.Records.Count; s.Passed = s.Records.Count(x => x.State == "PASS");
            s.Failed = s.Records.Count(x => x.State == "FAIL"); s.Unverified = s.RequestCount - s.Passed - s.Failed;
            s.ResponseSuccesses = s.Records.Count(x => x.ResponseState == "PASS");
            if (s.Failed != 0) s.State = "FAIL";
            else if (s.RequestCount > 0 && s.Unverified == 0) s.State = "PASS";
            return s;
        }
        static JObject Read(string text, string label, QAEconomySaveContentResult r)
        {
            if (string.IsNullOrWhiteSpace(text)) { r.Issues.Add("Missing " + label + "."); return null; }
            try { using (var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal }) return JObject.Load(reader); }
            catch (Exception e) { r.Issues.Add("Unreadable " + label + ": " + e.GetType().Name); return null; }
        }
        static bool ValidateExpected(JObject expected, string table, QAEconomySaveContentResult r)
        {
            if (expected == null) return false;
            bool good = table == "Stage1Data" ? expected["EquipStaffDataDic"] is JObject : table == "GameData"
                && MoneyFields.All(x => expected[x]?.Type == JTokenType.Integer)
                && expected["IsFirstTutorialClear"]?.Type == JTokenType.Boolean
                && expected["FirstTutorialStartRewardGranted"]?.Type == JTokenType.Boolean
                && expected["GiveRecipeList"] is JArray && expected["Staff"] is JArray;
            if (!good) r.Issues.Add("Independent expected fields are missing or unsupported.");
            return good;
        }
        static bool CheckContract(JObject expected, JObject actual, string kind, string table, bool fullRow,
            QAEconomySaveContentResult r, string label)
        {
            bool good = true;
            if (table == "Stage1Data")
            {
                var placements = actual["EquipStaffDataDic"] as JObject;
                if (placements == null) { r.Issues.Add(label + ": missing staff placement map."); return false; }
                var expectedPlacements = expected["EquipStaffDataDic"] as JObject;
                foreach (var floor in expectedPlacements.Properties()) foreach (var role in ((JObject)floor.Value).Properties())
                    if (!JToken.DeepEquals(role.Value, placements[floor.Name]?[role.Name])) { good = false; r.Issues.Add(label + ": placement differs: " + floor.Name + "/" + role.Name); }
                foreach (var floor in placements.Properties())
                {
                    if (!(floor.Value is JObject roles)) { good = false; continue; }
                    foreach (var role in roles.Properties())
                        if (role.Value.Type != JTokenType.String || ((string)role.Value != ""
                            && !JToken.DeepEquals(role.Value, expectedPlacements[floor.Name]?[role.Name])))
                        { good = false; r.Issues.Add(label + ": unexpected staff placement: " + floor.Name + "/" + role.Name); }
                }
                return good;
            }
            if (table != "GameData" || (kind != "Preparation" && kind != "Completion" && kind != "Autosave"))
            { r.Issues.Add(label + ": unsupported request kind/table."); return false; }
            var required = new List<string>(MoneyFields) { "FirstTutorialStartRewardGranted" };
            if (fullRow || kind != "Preparation") { required.Add("IsFirstTutorialClear"); required.Add("GiveRecipeList"); }
            foreach (string field in required)
                if (!JToken.DeepEquals(expected[field], actual[field])) { good = false; r.Issues.Add(label + ": contract mismatch: " + field); }
            // Preparation may omit recipe/clear fields; if present, they still must match this phase.
            foreach (string field in new[] { "GiveRecipeList", "IsFirstTutorialClear" })
                if (!required.Contains(field) && actual[field] != null && !JToken.DeepEquals(expected[field], actual[field]))
                { good = false; r.Issues.Add(label + ": supplied optional field differs: " + field); }
            var staffText = actual["StaffAccount"];
            JObject staff = null;
            if (staffText?.Type == JTokenType.String) staff = Read((string)staffText, label + " StaffAccount", r);
            if (staff == null || !JToken.DeepEquals(expected["Staff"], staff["Staff"]))
            { good = false; r.Issues.Add(label + ": staff Id/Level content differs or is missing."); }
            return good;
        }
    }
}
#endif
