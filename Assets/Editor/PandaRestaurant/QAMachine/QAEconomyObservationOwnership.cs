#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    // Value-only ownership admission. No process queries, files, claims, or Unity calls.
    public static class QAEconomyObservationOwnership
    {
        public sealed class ProcessValues
        {
            public int? Pid { get; }
            public DateTime? Started { get; }
            public string Executable { get; }
            public string ExecutableSha256 { get; }
            public string PidError { get; }
            public string StartedError { get; }
            public string ExecutableError { get; }
            public string HashError { get; }
            public ProcessValues(int? pid, DateTime? started, string executable, string executableSha256,
                string pidError = null, string startedError = null, string executableError = null, string hashError = null)
            {
                Pid = pid; Started = started; Executable = executable; ExecutableSha256 = executableSha256;
                PidError = pidError; StartedError = startedError; ExecutableError = executableError; HashError = hashError;
            }
        }
        public sealed class Condition
        {
            public string Id { get; }
            public string Expected { get; }
            public string Actual { get; }
            public string ExpectedSource { get; }
            public string ActualSource { get; }
            public string Status { get; }
            public string Reason { get; }
            public bool Passed => Status == "PASS";
            internal Condition(string id, string expected, string actual, string expectedSource, string actualSource, string status, string reason)
            { Id = id; Expected = expected; Actual = actual; ExpectedSource = expectedSource; ActualSource = actualSource; Status = status; Reason = reason; }
        }
        public sealed class TimeValue
        {
            public string OriginalField { get; internal set; }
            public string TokenKind { get; internal set; }
            public string ValueType { get; internal set; }
            public string TypedRoundTrip { get; internal set; }
            public string Kind { get; internal set; }
            public string Offset { get; internal set; }
            public string Utc { get; internal set; }
            public long? UtcTicks { get; internal set; }
            public string Status { get; internal set; }
            public string Reason { get; internal set; }
        }
        public sealed class Result
        {
            public bool Passed { get; }
            public ReadOnlyCollection<Condition> Conditions { get; }
            public TimeValue ExpectedStart { get; }
            public TimeValue ActualStart { get; }
            public long? StartDeltaTicks { get; }
            public string DateParseHandling => "DateTime (raw lexeme: None; same frozen text)";
            public string TimeContract => "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'; exact UTC ticks; no tolerance";
            internal Result(List<Condition> conditions, TimeValue expected, TimeValue actual)
            {
                Conditions = conditions.AsReadOnly(); ExpectedStart = expected; ActualStart = actual;
                Passed = conditions.TrueForAll(x => x.Passed);
                if (expected.UtcTicks.HasValue && actual.UtcTicks.HasValue) StartDeltaTicks = actual.UtcTicks.Value - expected.UtcTicks.Value;
            }
        }

        public static Result Evaluate(string planText, string identityText, string[] frozenArgs, bool isBatchMode,
            string actualProject, string expectedPlanPath, ProcessValues actual, bool validatedOutput, string identityReadError = null)
        {
            var args = frozenArgs == null ? new string[0] : (string[])frozenArgs.Clone();
            var conditions = new List<Condition>();
            string planError, identityError, rawError;
            var plan = Parse(planText, DateParseHandling.DateTime, out planError);
            var identity = Parse(identityText, DateParseHandling.DateTime, out identityError);
            var rawIdentity = Parse(identityText, DateParseHandling.None, out rawError);
            if (identityReadError != null) identityError = identityReadError;
            conditions.Add(new Condition("plan-json", "readable object", planError == null ? "readable object" : null,
                "fixed launcher plan", "single plan text snapshot", planError == null ? "PASS" : planText == null ? "UNAVAILABLE" : "INVALID", planError ?? "Frozen plan parsed."));
            conditions.Add(new Condition("identity-json", "readable object", identityError == null && rawError == null ? "readable object" : null,
                "launcher ownership record", "single identity text snapshot", identityError == null && rawError == null ? "PASS" : identityText == null || identityReadError != null ? "UNAVAILABLE" : "INVALID", identityError ?? rawError ?? "Frozen identity parsed."));
            Add(conditions, "batch-mode", "True", isBatchMode.ToString(), "required entry contract", "Application.isBatchMode");
            Add(conditions, "validated-output", "True", validatedOutput.ToString(), "R2 child output guard", "entry path validation before diagnostic I/O");
            string planRun = Text(plan, "runId"), identityRun = Text(identity, "runId");
            Add(conditions, "run-id-present", "nonempty", string.IsNullOrWhiteSpace(planRun) ? null : "nonempty", "fixed plan contract", "plan.runId");
            Add(conditions, "identity-run-id", planRun, identityRun, "plan.runId", "identity.runId");
            Add(conditions, "command-run-id", planRun, Argument(args, "-qa05gRunId"), "plan.runId", "frozen command -qa05gRunId");
            PathCondition(conditions, "command-plan", expectedPlanPath, Argument(args, "-qa05gPlan"), "single plan read path", "frozen command -qa05gPlan", false);
            PathCondition(conditions, "plan-project", actualProject, Text(plan, "project"), "Application.dataPath parent", "plan.project", true);
            PathCondition(conditions, "identity-project", actualProject, Text(identity, "project"), "Application.dataPath parent", "identity.project", false);
            PathCondition(conditions, "command-project", actualProject, Argument(args, "-projectPath"), "Application.dataPath parent", "frozen command -projectPath", false);
            string expectedPid = null;
            var pidToken = identity?["pid"];
            if (pidToken?.Type == JTokenType.Integer)
            {
                long pid;
                if (long.TryParse(pidToken.ToString(Formatting.None), NumberStyles.Integer, CultureInfo.InvariantCulture, out pid) && pid > 0 && pid <= int.MaxValue)
                    expectedPid = pid.ToString(CultureInfo.InvariantCulture);
            }
            Add(conditions, "pid", expectedPid, actual?.Pid?.ToString(CultureInfo.InvariantCulture), "identity.pid (positive Int32)", "Process.Id", actual?.PidError);
            var expectedStart = ReadExpectedTime(identity?["startedUtc"], rawIdentity?["startedUtc"]);
            var actualStart = ReadActualTime(actual?.Started, actual?.StartedError);
            string timeStatus = expectedStart.Status != "PASS" ? expectedStart.Status : actualStart.Status != "PASS" ? actualStart.Status
                : expectedStart.UtcTicks == actualStart.UtcTicks ? "PASS" : "MISMATCH";
            conditions.Add(new Condition("process-start", expectedStart.Utc, actualStart.Utc, "identity.startedUtc typed date", "Process.StartTime (OS creation time)", timeStatus,
                expectedStart.Status != "PASS" ? expectedStart.Reason : actualStart.Status != "PASS" ? actualStart.Reason : timeStatus == "PASS" ? "Exact UTC ticks match." : "UTC ticks differ; zero tolerance."));
            PathCondition(conditions, "executable", Text(identity, "exe"), actual?.Executable, "identity.exe", "Process.MainModule.FileName", false, actual?.ExecutableError);
            Add(conditions, "executable-sha256", Text(plan, "exeSha256"), actual?.ExecutableSha256, "plan.exeSha256", "SHA256 of the captured process executable path", actual?.HashError);
            return new Result(conditions, expectedStart, actualStart);
        }

        static JObject Parse(string text, DateParseHandling dates, out string error)
        {
            error = null;
            if (text == null) { error = "Input text was not collected."; return null; }
            try
            {
                using (var source = new StringReader(text))
                using (var reader = new JsonTextReader(source) { DateParseHandling = dates, DateTimeZoneHandling = DateTimeZoneHandling.RoundtripKind })
                {
                    var result = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                    if (reader.Read()) { error = "Unexpected content after JSON object."; return null; }
                    return result;
                }
            }
            catch (JsonException) { error = "Invalid JSON object or duplicate property."; return null; }
        }
        static string Text(JObject obj, string field) => obj?[field]?.Type == JTokenType.String ? (string)obj[field] : null;
        static string Argument(string[] args, string key)
        {
            string value = null; int count = 0;
            for (int i = 0; i < args.Length; i++) if (args[i] == key) { count++; if (i + 1 < args.Length) value = args[i + 1]; }
            return count == 1 && !string.IsNullOrWhiteSpace(value) && !value.StartsWith("-", StringComparison.Ordinal) ? value : null;
        }
        static void Add(List<Condition> rows, string id, string expected, string actual, string expectedSource, string actualSource, string queryError = null)
        {
            string status = queryError != null ? "UNAVAILABLE" : expected == null || actual == null ? "MISSING" : expected == actual ? "PASS" : "MISMATCH";
            rows.Add(new Condition(id, expected, actual, expectedSource, actualSource, status,
                queryError ?? (status == "PASS" ? "Exact values match." : status == "MISSING" ? "Required value absent, invalid type, or command field not unique." : "Values differ.")));
        }
        static void PathCondition(List<Condition> rows, string id, string expected, string actual, string expectedSource, string actualSource, bool caseSensitive, string queryError = null)
        {
            if (queryError != null || expected == null || actual == null) { Add(rows, id, expected, actual, expectedSource, actualSource, queryError); return; }
            try
            {
                expected = Path.GetFullPath(expected); actual = Path.GetFullPath(actual);
                bool equal = string.Equals(expected, actual, caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
                rows.Add(new Condition(id, expected, actual, expectedSource + " (GetFullPath)", actualSource + " (GetFullPath)", equal ? "PASS" : "MISMATCH", equal ? "Normalized paths match." : "Normalized paths differ."));
            }
            catch (Exception error) when (error is ArgumentException || error is NotSupportedException || error is PathTooLongException || error is System.Security.SecurityException)
            { rows.Add(new Condition(id, expected, actual, expectedSource, actualSource, "INVALID", "Path normalization failed: " + error.GetType().Name)); }
        }
        static TimeValue ReadExpectedTime(JToken typed, JToken raw)
        {
            var result = new TimeValue { OriginalField = raw?.Type == JTokenType.String ? (string)raw : null,
                TokenKind = typed?.Type.ToString(), ValueType = (typed as JValue)?.Value?.GetType().FullName, Status = "INVALID" };
            if (typed == null) { result.Status = "MISSING"; result.Reason = "startedUtc was not supplied."; return result; }
            var date = (typed as JValue)?.Value;
            if (date is DateTime)
            {
                var typedDate = (DateTime)date;
                result.Kind = typedDate.Kind.ToString(); result.TypedRoundTrip = typedDate.ToString("o", CultureInfo.InvariantCulture);
            }
            DateTime syntax;
            if (result.OriginalField == null || result.OriginalField.Length != 28 || result.OriginalField[27] != 'Z'
                || !DateTime.TryParseExact(result.OriginalField, "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out syntax))
            { result.Reason = "Expected the launcher's UTC Z string with seven fractional digits; missing/ambiguous/offset/out-of-range inputs are rejected."; return result; }
            if (!(date is DateTime)) { result.Reason = "Expected a typed DateTime token from the explicit reader."; return result; }
            var value = (DateTime)date;
            result.Kind = value.Kind.ToString();
            if (value.Kind != DateTimeKind.Utc) { result.Reason = "Identity DateTime must be UTC, never an inferred local/unspecified time."; return result; }
            result.Offset = "+00:00"; result.Utc = value.ToString("o", CultureInfo.InvariantCulture); result.UtcTicks = value.Ticks;
            if (value.Ticks != syntax.Ticks) { result.Reason = "Typed date does not preserve the raw UTC literal."; return result; }
            result.Status = "PASS"; result.Reason = "Typed UTC ticks and all seven fractional digits preserved."; return result;
        }
        static TimeValue ReadActualTime(DateTime? started, string error)
        {
            var result = new TimeValue { TokenKind = "OS value (not JSON)", ValueType = "System.DateTime", Status = "UNAVAILABLE", Reason = error };
            if (error != null || !started.HasValue) { result.Reason = error ?? "OS process start time was not collected."; return result; }
            var value = started.Value;
            result.OriginalField = value.ToString("o", CultureInfo.InvariantCulture); result.TypedRoundTrip = result.OriginalField; result.Kind = value.Kind.ToString();
            if (value.Kind == DateTimeKind.Unspecified) { result.Status = "INVALID"; result.Reason = "OS start Kind is Unspecified; no local-time guess is allowed."; return result; }
            var utc = value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();
            result.Offset = value.Kind == DateTimeKind.Utc ? "+00:00" : new DateTimeOffset(value).Offset.ToString();
            result.Utc = utc.ToString("o", CultureInfo.InvariantCulture); result.UtcTicks = utc.Ticks;
            result.Status = "PASS"; result.Reason = "OS UTC value or one Local-to-UTC conversion; no truncation."; return result;
        }
    }
}
#endif
