#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomySkipExpectedFrame
    { public string Signal; public QAEconomySkipObservationFrame Frame; }
    [Serializable] public sealed class QAEconomySkipExpectation
    {
        public string Id, SourceFingerprint, BranchId = QAEconomySkipObservation.Branch;
        public int? ExpectedCompletionCount = 1;
        public bool? ExpectedSkipped = true;
        public string ExpectedSaveDisposition = "Success";
        public List<QAEconomySkipExpectedFrame> Frames = new List<QAEconomySkipExpectedFrame>();
        public List<QAEconomyProvenance> Evidence = new List<QAEconomyProvenance>();
    }
    [Serializable] public sealed class QAEconomySkipSignal
    {
        public string RunId, ProfileId, SourceFingerprint, Kind, CapturedUtc, RequestId, SaveDisposition;
        public int? Order, CompletionCount;
        public long? SaveOrder, ResponseSequence;
        public bool? Skipped;
        public QAEconomySkipObservationFrame Frame;
    }
    [Serializable] public sealed class QAEconomySkipDifference
    { public string Signal, Field, Expected, Actual; }
    [Serializable] public sealed class QAEconomySkipCollectedRecord
    {
        public int SchemaVersion = 1;
        public string ObservationKind, RunId, ProfileId, SourceFingerprint, BranchId, Status = "COLLECTING", ComparisonStatus = "NOT_COMPARED",
            Workspace = "INCONCLUSIVE", GameComparison = "NOT_VERIFIED", Reason;
        public bool SignalsComplete, CleanupConfirmed, Cancelled, TimedOut, Ended;
        public int AcceptedSignals, RejectedSignals, LateSignalsRejected, SyntheticCollectorRuns, IsolatedProductionCalls, ScreenSkipObservations;
        public double ElapsedSeconds;
        public QAEconomySkipExpectation Expectation;
        public QAEconomySkipObservationFrame Before, After;
        public List<QAEconomySkipSignal> Signals = new List<QAEconomySkipSignal>();
        public List<QAEconomyModelProblem> Issues = new List<QAEconomyModelProblem>();
        public List<QAEconomySkipDifference> Differences = new List<QAEconomySkipDifference>();
        public List<string> MissingFields = new List<string>();
        public List<string> IncompleteReasons = new List<string>(), CleanupErrors = new List<string>();
        public List<QAEconomyObservationSaveRequest> StoreRequests = new List<QAEconomyObservationSaveRequest>();
    }

    // Receives detached snapshots. It never calls Skip, pays rewards, applies a profile or reads a game object.
    // All calls, like the reused 04A0 owner primitives, belong on the single owning caller thread.
    public sealed class QAEconomySkipCollector : IDisposable
    {
        public const string Synthetic = "SYNTHETIC_COLLECTOR_TEST", Isolated = "ISOLATED_PRODUCTION_CALL", Screen = "SCREEN_SKIP_OBSERVATION";
        static readonly string[] Sequence = { "BeforeSkip", "AfterRecipeGrant", "CompletionSaveRequested", "CompletionSaveResponse", "Completed", "PresentationClosed" };
        static readonly string[] ExpectedPoints = { "BeforeSkip", "AfterRecipeGrant", "Completed", "PresentationClosed" };
        readonly QAEconomyObservationMemorySession owner;
        readonly IQAUiClock clock;
        readonly double beganAt, timeout;
        readonly QAEconomySkipCollectedRecord record;
        double lastClock;
        DateTimeOffset? lastCaptured;
        bool released, finishing, ended, expectationReady;
        string saveId;
        long? saveOrder;

        public QAEconomySkipCollectedRecord Record
        {
            get { if (ended) RefreshFinalStatus(); return Copy(record); }
        }
        public QAEconomySkipCollector(QAEconomyObservationMemorySession session, QAEconomySkipExpectation expectation,
            string observationKind, IQAUiClock sourceClock, double timeoutSeconds = 60)
        {
            owner = session ?? throw new ArgumentNullException(nameof(session)); clock = sourceClock ?? throw new ArgumentNullException(nameof(sourceClock));
            if (double.IsNaN(timeoutSeconds) || double.IsInfinity(timeoutSeconds) || timeoutSeconds <= 0 || timeoutSeconds > 60) throw new ArgumentOutOfRangeException(nameof(timeoutSeconds));
            beganAt = lastClock = clock.Now;
            if (!Finite(beganAt)) throw new ArgumentException("Clock must be finite.", nameof(sourceClock));
            timeout = timeoutSeconds;
            record = new QAEconomySkipCollectedRecord { ObservationKind = observationKind, RunId = owner.RunId, ProfileId = owner.ProfileId,
                SourceFingerprint = owner.SourceFingerprint, BranchId = QAEconomySkipObservation.Branch, Expectation = Copy(expectation),
                SyntheticCollectorRuns = observationKind == Synthetic ? 1 : 0 };
            if (observationKind != Synthetic && observationKind != Isolated && observationKind != Screen) Problem("COLLECTOR_KIND", "ObservationKind", "Unknown acquisition label.");
            if (!owner.IsCurrent || owner.Store == null) Problem("COLLECTOR_OWNER", "Owner", "Current run-owned memory profile and store are required; no fallback exists.");
            ValidateExpectation(); expectationReady = record.Issues.Count == 0 && record.MissingFields.Count == 0;
            if (owner.IsCurrent) owner.Own(QAUiOwnedKind.Callback, "Skip collector callbacks", OnOwnerStopped);
            else { ended = true; record.Ended = true; record.Reason = "Owner unavailable before collection."; RefreshFinalStatus(); }
        }
        public static string PointFor(string signal)
        {
            switch (signal)
            {
                case "BeforeSkip": return QAEconomySkipObservation.BeforePoint;
                case "AfterRecipeGrant": return "AFTER_SKIP_GIVE_RECIPE";
                case "CompletionSaveRequested": return "COMPLETION_SAVE_REQUESTED";
                case "CompletionSaveResponse": return "COMPLETION_SAVE_RESPONSE";
                case "Completed": return "COMPLETION_CONFIRMED_BEFORE_CLOSE";
                case "PresentationClosed": return QAEconomySkipObservation.AfterPoint;
                default: return null;
            }
        }
        public bool Receive(QAEconomySkipSignal supplied)
        {
            Tick();
            if (ended || !owner.IsCurrent) { record.LateSignalsRejected++; return false; }
            if (!expectationReady) return Reject("COLLECTOR_EXPECTATION", "Expectation", "Expectation/source contract is incomplete; supplied data is not corrected.");
            if (supplied == null) return Reject("COLLECTOR_SIGNAL_MISSING", "Signal", "No signal supplied.");
            var signal = Copy(supplied);
            if (signal.RunId != owner.RunId || signal.ProfileId != owner.ProfileId || signal.SourceFingerprint != owner.SourceFingerprint)
                return Reject("COLLECTOR_IDENTITY", signal.Kind, "Run/profile/source identity differs from this owner.");
            if (record.AcceptedSignals >= Sequence.Length || signal.Order != record.AcceptedSignals + 1 || signal.Kind != Sequence[record.AcceptedSignals])
                return Reject("COLLECTOR_SIGNAL_ORDER", signal.Kind, "Explicit source signals must follow the required order; missing steps are not inferred from elapsed frames.");
            if (!Utc(signal.CapturedUtc, out DateTimeOffset captured) || (lastCaptured.HasValue && captured < lastCaptured.Value))
                return Reject("COLLECTOR_TIME", signal.Kind, "A nondecreasing explicit UTC timestamp is required.");
            bool needsFrame = signal.Kind != "CompletionSaveResponse";
            if (needsFrame || signal.Frame != null) ValidateFrame(signal.Frame, signal.Kind, true);
            if (signal.Frame != null && signal.Frame.CapturedUtc != signal.CapturedUtc)
                Problem("COLLECTOR_FRAME_TIME", signal.Kind, "Signal and frame timestamp differ.");
            if (signal.Kind == "CompletionSaveRequested" || signal.Kind == "CompletionSaveResponse" || signal.Kind == "Completed") ValidateSaveSignal(signal);
            if (signal.Kind == "Completed")
            {
                if (!signal.CompletionCount.HasValue) Missing(signal.Kind + ".CompletionCount");
                if (!signal.Skipped.HasValue) Missing(signal.Kind + ".Skipped");
                CompareValue(signal.Kind, "CompletionCount", record.Expectation.ExpectedCompletionCount, signal.CompletionCount);
                CompareValue(signal.Kind, "Skipped", record.Expectation.ExpectedSkipped, signal.Skipped);
            }
            if (ExpectedPoints.Contains(signal.Kind))
            {
                var expected = record.Expectation.Frames.Single(x => x.Signal == signal.Kind);
                CompareFrame(signal.Kind, expected.Frame, signal.Frame);
            }
            // Only copied caller-supplied data enters the record. Expected frames never supply observed fields.
            record.Signals.Add(signal); record.AcceptedSignals++; lastCaptured = captured;
            if (signal.Kind == "BeforeSkip") record.Before = Copy(signal.Frame);
            if (signal.Kind == "PresentationClosed") { record.After = Copy(signal.Frame); Finish(); }
            return true;
        }
        public void Tick()
        {
            if (ended) return;
            double now = clock.Now;
            if (!Finite(now) || now < lastClock) { Problem("COLLECTOR_CLOCK", "Clock", "The monotonic clock is invalid or moved backwards."); End("Invalid clock", false, false); return; }
            lastClock = now; record.ElapsedSeconds = now - beganAt;
            if (!owner.IsCurrent) { End("Owner ended before all required observations", false, false); return; }
            if (record.ElapsedSeconds >= timeout) End("Observation deadline reached with no synthetic completion inference", false, true);
        }
        public QAEconomySkipCollectedRecord Finish()
        { End("Caller finished collection", false, false); return Record; }
        public void Cancel(string reason = "Collector cancelled") => End(reason, true, false);
        public void Dispose() { if (!ended) Cancel("Collector disposed"); }

        void ValidateExpectation()
        {
            var e = record.Expectation;
            if (e == null) { Problem("COLLECTOR_EXPECTATION", "Expectation", "Independent expected state is required."); return; }
            if (String.IsNullOrWhiteSpace(e.Id) || e.SourceFingerprint != owner.SourceFingerprint || e.BranchId != QAEconomySkipObservation.Branch
                || e.ExpectedCompletionCount != 1 || e.ExpectedSkipped != true || e.ExpectedSaveDisposition != "Success")
                Problem("COLLECTOR_EXPECTATION", "Expectation", "The selected Skip expectation must pin the source and explicit completion-success condition.");
            if (e.Evidence == null || e.Evidence.Count == 0 || e.Evidence.Any(x => x == null || String.IsNullOrWhiteSpace(x.SourcePath) || String.IsNullOrWhiteSpace(x.SourceSha256)))
                Problem("COLLECTOR_EXPECTATION_SOURCE", "Expectation.Evidence", "Expected values need independent source or explicitly synthetic fixture provenance.");
            if (e.Frames == null || e.Frames.Count != ExpectedPoints.Length || e.Frames.Any(x => x == null)
                || !e.Frames.Select(x => x.Signal).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(ExpectedPoints.OrderBy(x => x, StringComparer.Ordinal)))
            { Problem("COLLECTOR_EXPECTATION_POINTS", "Expectation.Frames", "Exactly four independent expected state points are required."); return; }
            foreach (var f in e.Frames) ValidateFrame(f.Frame, f.Signal, false);
        }
        void ValidateSaveSignal(QAEconomySkipSignal s)
        {
            if (String.IsNullOrWhiteSpace(s.RequestId) || !s.SaveOrder.HasValue || s.SaveOrder <= 0)
            { Missing(s.Kind + ".RequestId/SaveOrder"); return; }
            var request = owner.Store?.Requests().SingleOrDefault(x => x.RequestId == s.RequestId);
            if (request == null || request.RunId != owner.RunId || request.ProfileId != owner.ProfileId || request.SourceFingerprint != owner.SourceFingerprint
                || request.Sequence != s.SaveOrder || request.Purpose != "Completion")
            { Problem("COLLECTOR_SAVE_IDENTITY", s.Kind, "The signal is not the run-owned Completion memory-store request."); return; }
            if (s.Kind == "CompletionSaveRequested")
            {
                saveId = s.RequestId; saveOrder = s.SaveOrder;
                if (request.Status != "Pending") Problem("COLLECTOR_SAVE_REQUEST_ORDER", s.Kind, "Request signal must be captured before the store response.");
                if (!FrameEquals(request.Snapshot?.State, s.Frame)) Problem("COLLECTOR_SAVE_SNAPSHOT", s.Kind, "Reported request state differs from the independent memory-store request snapshot.");
            }
            else
            {
                if (saveId != s.RequestId || saveOrder != s.SaveOrder) Problem("COLLECTOR_SAVE_REFERENCE", s.Kind, "Completion is not tied to the previously observed request.");
                if (s.Kind == "CompletionSaveResponse")
                {
                    if (!s.ResponseSequence.HasValue || s.ResponseSequence <= 0 || request.ResponseSequence != s.ResponseSequence)
                        Missing(s.Kind + ".ResponseSequence");
                    if (s.SaveDisposition != request.Status || (s.SaveDisposition != "Success" && s.SaveDisposition != "Failure"))
                        Problem("COLLECTOR_SAVE_RESPONSE", s.Kind, "Supplied disposition does not match the memory-store response.");
                    CompareValue(s.Kind, "SaveDisposition", record.Expectation.ExpectedSaveDisposition, s.SaveDisposition);
                    if (s.SaveDisposition != "Success") Problem("COLLECTOR_SAVE_NOT_CONFIRMED", s.Kind, "Failure/unknown save cannot satisfy the chosen successful-save completion condition.");
                }
                if (s.Kind == "Completed" && request.Status != "Success") Problem("COLLECTOR_COMPLETION_WITHOUT_SAVE", s.Kind, "Completed arrived without a matching memory-store success response.");
            }
        }
        void ValidateFrame(QAEconomySkipObservationFrame f, string signal, bool observed)
        {
            string prefix = (observed ? "Observed." : "Expected.") + signal;
            if (f == null) { Missing(prefix + ".Frame"); return; }
            if (observed && (!Utc(f.CapturedUtc, out _) || f.Point != PointFor(signal))) Problem("COLLECTOR_FRAME_POINT", prefix, "Actual frame needs explicit source point and UTC capture time.");
            if (f.ScenePath != "Assets/Scenes/Stage1.unity") Problem("COLLECTOR_FRAME_SCENE", prefix, "The selected original Stage1 scene path is required.");
            if (String.IsNullOrWhiteSpace(f.UnlockFloor)) Missing(prefix + ".UnlockFloor");
            Number(f.Gold, long.MaxValue, prefix + ".Gold"); Number(f.TotalAddMoney, long.MaxValue, prefix + ".TotalAddMoney");
            Number(f.DailyAddMoney, long.MaxValue, prefix + ".DailyAddMoney"); Number(f.WeeklyAddMoney, long.MaxValue, prefix + ".WeeklyAddMoney");
            Number(f.Score, int.MaxValue, prefix + ".Score"); Number(f.Tip, int.MaxValue, prefix + ".Tip");
            Single(f.SatisfactionRaw, prefix + ".SatisfactionRaw"); Single(f.FeverGaugeRaw, prefix + ".FeverGaugeRaw");
            Flag(f.IsTutorialStart, prefix + ".IsTutorialStart"); Flag(f.IsFirstTutorialClear, prefix + ".IsFirstTutorialClear");
            Flag(f.FirstTutorialStartRewardGranted, prefix + ".FirstTutorialStartRewardGranted"); Flag(f.OperationCurrent, prefix + ".OperationCurrent");
            Ids(f.OwnedFurnitureIds, prefix + ".OwnedFurnitureIds"); Ids(f.OwnedKitchenIds, prefix + ".OwnedKitchenIds");
            Ids(f.EquippedFurnitureIds, prefix + ".EquippedFurnitureIds"); Ids(f.EquippedKitchenIds, prefix + ".EquippedKitchenIds");
            if (f.Recipes == null) Missing(prefix + ".Recipes");
            else { Ids(f.Recipes.Select(x => x?.Id).ToList(), prefix + ".Recipes"); if (f.Recipes.Any(x => x == null || !x.Level.HasValue || x.Level < 1)) Problem("COLLECTOR_LEVEL", prefix + ".Recipes", "Collected recipe IDs and positive levels are required."); }
            if (f.Staff == null) Missing(prefix + ".Staff");
            else { Ids(f.Staff.Select(x => x?.Id).ToList(), prefix + ".Staff"); if (f.Staff.Any(x => x == null || !x.Level.HasValue || x.Level < 1 || String.IsNullOrWhiteSpace(x.Floor) || String.IsNullOrWhiteSpace(x.Role))) Problem("COLLECTOR_STAFF", prefix + ".Staff", "Collected staff levels/placement are required."); }
        }
        void CompareFrame(string signal, QAEconomySkipObservationFrame expected, QAEconomySkipObservationFrame actual)
        {
            if (expected == null || actual == null) { CompareValue(signal, "Frame", expected, actual); return; }
            var e = FrameToken(expected); var a = FrameToken(actual);
            foreach (var property in e.Properties()) if (!JToken.DeepEquals(property.Value, a[property.Name])) Difference(signal, property.Name, property.Value, a[property.Name]);
        }
        static JObject FrameToken(QAEconomySkipObservationFrame f)
        {
            var copy = Copy(f);
            if (copy.OwnedFurnitureIds != null) copy.OwnedFurnitureIds.Sort(StringComparer.Ordinal);
            if (copy.OwnedKitchenIds != null) copy.OwnedKitchenIds.Sort(StringComparer.Ordinal);
            if (copy.EquippedFurnitureIds != null) copy.EquippedFurnitureIds.Sort(StringComparer.Ordinal);
            if (copy.EquippedKitchenIds != null) copy.EquippedKitchenIds.Sort(StringComparer.Ordinal);
            if (copy.Recipes != null) copy.Recipes = copy.Recipes.OrderBy(x => x?.Id, StringComparer.Ordinal).ToList();
            if (copy.Staff != null) copy.Staff = copy.Staff.OrderBy(x => x?.Id, StringComparer.Ordinal).ToList();
            var token = JObject.FromObject(copy, JsonSerializer.Create(QAEconomyStore.JsonSettings)); token.Remove("capturedUtc"); token.Remove("point"); return token;
        }
        static bool FrameEquals(QAEconomySkipObservationFrame a, QAEconomySkipObservationFrame b) => a != null && b != null && JToken.DeepEquals(FrameToken(a), FrameToken(b));
        void CompareValue(string signal, string field, object expected, object actual)
        {
            var e = expected == null ? JValue.CreateNull() : JToken.FromObject(expected);
            var a = actual == null ? JValue.CreateNull() : JToken.FromObject(actual);
            if (!JToken.DeepEquals(e, a)) Difference(signal, field, e, a);
        }
        void Difference(string signal, string field, JToken expected, JToken actual) => record.Differences.Add(new QAEconomySkipDifference
        { Signal = signal, Field = field, Expected = expected?.ToString(Formatting.None) ?? "<missing>", Actual = actual?.ToString(Formatting.None) ?? "<missing>" });
        void End(string reason, bool cancelled, bool timedOut)
        {
            if (ended || finishing) return;
            finishing = true; record.Reason = reason; record.Cancelled |= cancelled; record.TimedOut |= timedOut;
            CheckDeliveryAtFinish();
            owner.Stop(reason); ended = true; record.Ended = true; finishing = false; RefreshFinalStatus();
        }
        void OnOwnerStopped()
        {
            released = true;
            if (!finishing) { CheckDeliveryAtFinish(); ended = true; record.Ended = true; record.Reason = owner.StopReason ?? "Owner stopped"; }
        }
        void CheckDeliveryAtFinish()
        {
            var requests = owner.Store?.Requests() ?? new List<QAEconomyObservationSaveRequest>();
            if (requests.Any(x => x.CallbackRunning))
                Problem("COLLECTOR_CALLBACK_ACTIVE_ON_FINISH", "Store", "Finish occurred inside an unfinished store callback; it cannot later promote this record to complete.");
            if (requests.Any(x => !String.IsNullOrEmpty(x.CallbackError)))
                Problem("COLLECTOR_CALLBACK_FAILED", "Store", "A memory-store callback failed; response success alone is not completion.");
        }
        void RefreshFinalStatus()
        {
            record.SignalsComplete = record.AcceptedSignals == Sequence.Length;
            record.CleanupConfirmed = released && owner.CleanupConfirmed;
            record.StoreRequests = owner.Store?.Requests() ?? new List<QAEconomyObservationSaveRequest>();
            record.CleanupErrors = owner.CleanupErrors.ToList();
            var matched = record.StoreRequests.SingleOrDefault(x => x.RequestId == saveId);
            bool delivered = matched != null && matched.Status == "Success" && !matched.CallbackRunning && matched.CallbackCompleted && String.IsNullOrEmpty(matched.CallbackError);
            record.IncompleteReasons.Clear();
            if (!record.SignalsComplete) record.IncompleteReasons.Add("Missing signals: " + String.Join(", ", Sequence.Skip(record.AcceptedSignals)));
            if (!record.CleanupConfirmed) record.IncompleteReasons.Add("Owned cleanup not confirmed: " + String.Join("; ", record.CleanupErrors));
            if (!delivered) record.IncompleteReasons.Add("Matching Completion store response/callback delivery not fully successful.");
            if (record.Cancelled) record.IncompleteReasons.Add("Cancelled.");
            if (record.TimedOut) record.IncompleteReasons.Add("Deadline reached.");
            if (record.MissingFields.Count != 0) record.IncompleteReasons.Add("Missing fields: " + String.Join(", ", record.MissingFields));
            if (record.Issues.Count != 0) record.IncompleteReasons.Add("Validation or delivery issues remain.");
            bool complete = expectationReady && record.SignalsComplete && record.CleanupConfirmed && delivered && !record.Cancelled && !record.TimedOut && record.Issues.Count == 0 && record.MissingFields.Count == 0;
            record.ComparisonStatus = !complete ? "INCOMPLETE" : record.Differences.Count == 0 ? "MATCH" : "MISMATCH";
            record.Status = !complete ? "INCOMPLETE" : record.ObservationKind == Synthetic ? (record.Differences.Count == 0 ? "SYNTHETIC_COMPLETE" : "SYNTHETIC_MISMATCH") : "UNVERIFIED_SUPPLIED_SEQUENCE";
            // These counts are not caller-controlled attestations. No execution path exists in this collector.
            record.IsolatedProductionCalls = 0; record.ScreenSkipObservations = 0; record.GameComparison = "NOT_VERIFIED"; record.Workspace = "INCONCLUSIVE";
        }
        bool Reject(string code, string field, string message) { record.RejectedSignals++; Problem(code, field, message); return false; }
        void Problem(string code, string field, string message) => record.Issues.Add(new QAEconomyModelProblem { Code = code, Field = field, Message = message });
        void Missing(string field) { if (!record.MissingFields.Contains(field)) record.MissingFields.Add(field); }
        void Number(decimal? v, decimal max, string field) { if (!v.HasValue) Missing(field); else if (v < 0 || v > max || decimal.Truncate(v.Value) != v.Value) Problem("COLLECTOR_INTEGER", field, "Preserve exact source nonnegative integer range; no rounding."); }
        void Flag(bool? v, string field) { if (!v.HasValue) Missing(field); }
        void Single(string s, string field) { if (String.IsNullOrWhiteSpace(s)) Missing(field); else if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) || float.IsNaN(v) || float.IsInfinity(v)) Problem("COLLECTOR_SINGLE", field, "Finite source Single invariant text required."); }
        void Ids(List<string> ids, string field) { if (ids == null) Missing(field); else if (ids.Any(String.IsNullOrWhiteSpace) || ids.Distinct(StringComparer.Ordinal).Count() != ids.Count) Problem("COLLECTOR_IDS", field, "Explicit unique nonempty IDs required; null is not an empty list."); }
        static bool Utc(string text, out DateTimeOffset value) { value = default(DateTimeOffset); return !String.IsNullOrWhiteSpace(text) && (text.EndsWith("Z", StringComparison.Ordinal) || text.EndsWith("+00:00", StringComparison.Ordinal)) && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out value); }
        static bool Finite(double n) => !double.IsNaN(n) && !double.IsInfinity(n);
        static T Copy<T>(T value) where T : class => QAEconomyObservationMemory.Copy(value);
    }
}
#endif
