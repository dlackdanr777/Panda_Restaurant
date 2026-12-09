#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace PandaRestaurant.Editor.QAMachine
{
    // Deterministic, in-memory model. It has no Unity, game singleton, persistence or random API.
    public static class QAEconomyModelEngine
    {
        internal static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        { Culture = CultureInfo.InvariantCulture, FloatParseHandling = FloatParseHandling.Decimal,
            DateParseHandling = DateParseHandling.None, TypeNameHandling = TypeNameHandling.None };

        internal static T Copy<T>(T value) => JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(value, JsonSettings), JsonSettings);

        public static string ComputeInputHash(QAEconomySnapshot snapshot, QAEconomyModelPlan plan)
        {
            string text = JsonConvert.SerializeObject(new { snapshot, plan }, Formatting.None, JsonSettings);
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "").ToLowerInvariant();
        }

        public static QAEconomyModelSession Begin(QAEconomySnapshot snapshot, QAEconomyModelPlan plan,
            IList<QAEconomySource> currentSources = null) => new QAEconomyModelSession(snapshot, plan, currentSources);

        public static QAEconomyModelResult Run(QAEconomySnapshot snapshot, QAEconomyModelPlan plan,
            IList<QAEconomySource> currentSources = null)
        {
            var session = Begin(snapshot, plan, currentSources);
            while (!session.IsTerminal) session.Step(64);
            return session.Result;
        }
    }

    public sealed partial class QAEconomyModelSession
    {
        sealed class Cursor
        {
            internal QAEconomyModelEvent Definition;
            internal QAEconomyModelDelivery Delivery;
            internal int Occurrence, LastOccurrence;
            internal decimal Time;
            internal int Order;
            internal string PolicyKind, PolicyPointId, PolicyId, DecisionId, ActionId, TransactionId;
            internal object PolicyPayload;
        }

        readonly QAEconomySnapshot snapshot;
        readonly QAEconomyModelPlan plan;
        readonly Dictionary<string, QAEconomyInput> inputs = new Dictionary<string, QAEconomyInput>(StringComparer.Ordinal);
        readonly Dictionary<string, QAEconomyCurrency> currencies = new Dictionary<string, QAEconomyCurrency>(StringComparer.Ordinal);
        readonly Dictionary<string, QAEconomyModelCurrencyTotal> totals = new Dictionary<string, QAEconomyModelCurrencyTotal>(StringComparer.Ordinal);
        readonly Dictionary<string, int> owned = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly HashSet<string> unlocked = new HashSet<string>(StringComparer.Ordinal);
        readonly Dictionary<string, string> observed = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly List<Cursor> queue = new List<Cursor>();
        readonly Stopwatch wall = new Stopwatch();
        volatile bool cancelRequested;
        bool prepared;
        long scheduled;
        decimal? currentTime;
        public QAEconomyModelResult Result { get; private set; }
        public bool IsTerminal => Result.Status != "READY" && Result.Status != "RUNNING";

        internal QAEconomyModelSession(QAEconomySnapshot source, QAEconomyModelPlan settings, IList<QAEconomySource> currentSources)
        {
            // Never accept a precomputed CanRun flag. Every session validates its own frozen inputs.
            snapshot = QAEconomyModelEngine.Copy(source);
            plan = QAEconomyModelEngine.Copy(settings);
            var sourceEvidence = currentSources == null ? null : QAEconomyModelEngine.Copy(currentSources.ToList());
            var readiness = QAEconomyModelValidator.Validate(snapshot, plan, sourceEvidence);
            Result = new QAEconomyModelResult
            {
                RunId = Guid.NewGuid().ToString("N"), Status = readiness.CanRun ? "READY" : "INPUT_BLOCKED",
                Plan = QAEconomyModelEngine.Copy(plan), Snapshot = QAEconomyModelEngine.Copy(snapshot),
                CurrentSources = sourceEvidence == null ? new List<QAEconomySource>() : QAEconomyModelEngine.Copy(sourceEvidence),
                Readiness = readiness, SnapshotId = snapshot?.SnapshotId, SnapshotFingerprint = snapshot?.SourceFingerprint,
                InputHash = QAEconomyModelEngine.ComputeInputHash(snapshot, plan)
            };
            if (plan?.Goals != null)
                foreach (var goal in plan.Goals.Where(g => g != null))
                    Result.Goals.Add(new QAEconomyModelGoalResult { Id = goal.Id, Kind = goal.Kind });
            if (!readiness.CanRun)
            {
                Result.EndReason = "Required selected inputs or model contract are not ready; execution was not started.";
                Result.FinishedUtc = DateTime.UtcNow.ToString("o");
                foreach (var goal in Result.Goals) goal.Reason = "INPUT_BLOCKED";
                return;
            }
            foreach (var item in snapshot.Inputs.Concat(plan.Inputs)) inputs.Add(item.Id, item);
            foreach (var currency in snapshot.Currencies) currencies.Add(currency.Id, currency);
            foreach (var start in plan.Starts)
            {
                decimal value = Amount(start.InputId);
                totals.Add(start.CurrencyId, new QAEconomyModelCurrencyTotal
                    { CurrencyId = start.CurrencyId, Start = value, End = value, Reconciled = true });
            }
            foreach (string id in plan.InitialOwned) owned.Add(id, 1);
            foreach (string id in plan.InitialUnlocks) unlocked.Add(id);
            // Count intervals arithmetically, never materialize future occurrences.
            foreach (var definition in plan.Events)
            {
                int first, last;
                long within = InPeriod(definition, out first, out last);
                scheduled = checked(scheduled + within);
                Result.Counts.OutOfPeriod = checked(Result.Counts.OutOfPeriod + definition.RepeatCount - within);
            }
            foreach (var delivery in plan.Deliveries)
            {
                if (Within(delivery.Time.Value)) scheduled++;
                else Result.Counts.OutOfPeriod++;
            }
            Result.Counts.Unprocessed = scheduled;
            InitializePolicies();
            InitializeCoreGrowth();
            PublishState();
        }

        public void RequestCancel()
        {
            if (IsTerminal || cancelRequested) return;
            cancelRequested = true;
            Result.CancelRequestedUtc = DateTime.UtcNow.ToString("o");
            Result.CancelRequestedAtModelTime = currentTime;
            Result.CancelRequestedAfterAttempts = Result.Counts.Attempted;
        }

        public void Step(int budget = 1)
        {
            if (IsTerminal) return;
            if (budget < 1) throw new ArgumentOutOfRangeException(nameof(budget));
            budget = Math.Min(budget, 1000);
            if (StopRequested()) return;
            if (Result.Status == "READY")
            {
                Result.Status = "RUNNING";
                Result.StartedUtc = DateTime.UtcNow.ToString("o");
                Result.Counts.ModelStarted = 1;
                wall.Start();
                currentTime = plan.StartTime.Value;
                EvaluateGoals(null, plan.StartTime.Value);
                if (IsTerminal) return;
            }
            try
            {
                if (!prepared && !PrepareQueue()) return;
                for (int step = 0; step < budget; step++)
                {
                    if (StopRequested()) return;
                    if (Result.Counts.Unprocessed == 0 && PolicyControlsRemaining == 0) { Finish("COMPLETED", "All in-period deliveries and policy controls were evaluated."); return; }
                    if (Result.Counts.Attempted >= plan.MaxEvents)
                    { Finish("EVENT_LIMIT", "Configured event processing limit reached at an atomic boundary."); return; }
                    if (queue.Count == 0) { Fail("QUEUE_INCOMPLETE", "In-period deliveries remain without a scheduled cursor."); return; }
                    queue.Sort(CompareCursor);
                    Cursor next = queue[0];
                    if (queue.Count > 1 && next.Time == queue[1].Time && next.Order == queue[1].Order)
                    { Fail("AMBIGUOUS_ORDER", "Two deliveries have the same model time and explicit order."); return; }
                    queue.RemoveAt(0);
                    currentTime = next.Time;
                    if (next.PolicyKind != null) ProcessPolicyControl(next);
                    else Process(next);
                    if (IsTerminal) return;
                    EvaluateGoals(next, next.Time);
                    if (IsTerminal) return;
                    // Only one cursor per repeat definition is ever queued.
                    if (next.PolicyKind == null && next.Delivery == null && next.Occurrence < next.LastOccurrence)
                    {
                        next.Occurrence++;
                        decimal priorTime = next.Time;
                        next.Time = AddExact(next.Time, next.Definition.RepeatInterval.Value);
                        if (next.Time <= priorTime) { Fail("REPEAT_NO_ADVANCE", "Repeated event time did not advance exactly."); return; }
                        if (StopRequested()) return;
                        EnqueueBounded(next);
                    }
                    PublishState();
                }
                if (Result.Counts.Unprocessed == 0 && PolicyControlsRemaining == 0) Finish("COMPLETED", "All in-period deliveries and policy controls were evaluated.");
                else if (Result.Counts.Attempted >= plan.MaxEvents) Finish("EVENT_LIMIT", "Configured event processing limit reached at an atomic boundary.");
            }
            catch (Exception error) when (error is OverflowException || error is ArgumentException || error is InvalidOperationException)
            { Fail("MODEL_OPERATION_ERROR", error.GetType().Name + ": " + error.Message); }
        }

        bool PrepareQueue()
        {
            foreach (var definition in plan.Events)
            {
                if (StopRequested()) return false;
                int first, last;
                if (InPeriod(definition, out first, out last) == 0) continue;
                EnqueueBounded(new Cursor { Definition = definition, Occurrence = first, LastOccurrence = last,
                    Time = OccurrenceTime(definition, first), Order = definition.Order.Value });
            }
            var definitions = plan.Events.ToDictionary(e => e.Id, StringComparer.Ordinal);
            foreach (var delivery in plan.Deliveries)
            {
                if (StopRequested()) return false;
                if (!Within(delivery.Time.Value)) continue;
                EnqueueBounded(new Cursor { Definition = definitions[delivery.EventId], Delivery = delivery,
                    Occurrence = delivery.Occurrence, LastOccurrence = delivery.Occurrence,
                    Time = delivery.Time.Value, Order = delivery.Order.Value });
            }
            if (!PreparePolicyQueue()) return false;
            prepared = true;
            return true;
        }

        void EnqueueBounded(Cursor cursor)
        {
            // Keep the earliest MaxEvents heads. A later omitted head cannot be reached before
            // that many earlier deliveries have consumed the run's entire processing allowance.
            // Repeats add only their next head after removal, so capacity never exceeds the cap.
            int queueCapacity = plan.MaxEvents + (plan.Policies == null ? 0 : 1000);
            if (queue.Count < queueCapacity) queue.Add(cursor);
            else
            {
                int latest = 0;
                for (int i = 1; i < queue.Count; i++) if (CompareCursor(queue[latest], queue[i]) < 0) latest = i;
                if (CompareCursor(cursor, queue[latest]) < 0) queue[latest] = cursor;
            }
            Result.Counts.PeakQueuedCursors = Math.Max(Result.Counts.PeakQueuedCursors, queue.Count);
        }

        void Process(Cursor cursor)
        {
            var e = cursor.Definition;
            string amountId = String.IsNullOrEmpty(cursor.Delivery?.OverrideAmountInputId) ? e.AmountInputId : cursor.Delivery.OverrideAmountInputId;
            decimal amount = CoreAmount(e, amountId);
            var total = totals[e.CurrencyId];
            var row = new QAEconomyModelLedgerEntry
            {
                EventId = e.Id, Scope = e.Scope, Occurrence = cursor.Occurrence,
                DeliveryId = cursor.Delivery?.Id ?? e.Id + ":" + cursor.Occurrence.ToString(CultureInfo.InvariantCulture),
                ProcessingIndex = Result.Counts.Attempted + 1, Time = cursor.Time, TimeUnit = plan.TimeUnit,
                Order = cursor.Order, Kind = e.Kind, CurrencyId = e.CurrencyId, AmountInputId = amountId,
                RequestedAmount = amount, Before = total.End, After = total.End, Delta = 0,
                References = new List<string> { amountId }
            };
            row.PolicyId = cursor.PolicyId; row.DecisionId = cursor.DecisionId;
            row.ActionId = cursor.ActionId; row.TransactionId = cursor.TransactionId;
            if (!String.IsNullOrEmpty(e.RequiresBalanceInputId)) row.References.Add(e.RequiresBalanceInputId);
            string key = e.Scope + "\u001f" + e.Id + "\u001f" + cursor.Occurrence.ToString(CultureInfo.InvariantCulture);
            string content = JsonConvert.SerializeObject(new { e.Kind, e.CurrencyId, amount, e.OwnedId, e.UnlockId,
                e.RequiresOwned, e.RequiresUnlock, e.RequiresBalanceInputId, e.AllowFree, e.Repurchasable }, QAEconomyModelEngine.JsonSettings);
            string prior;
            if (observed.TryGetValue(key, out prior))
            {
                row.Outcome = prior == content ? "DUPLICATE" : "CONFLICT";
                row.Reason = prior == content ? "Same scoped occurrence and economic content was already evaluated." : "Same scoped occurrence was redelivered with different economic content.";
                Record(row);
                return;
            }
            observed.Add(key, content);
            if (cursor.Occurrence == 1 && plan.IncludedEventIds.Contains(e.Id))
            { Reject(row, "DUPLICATE", "This one-time occurrence was explicitly included in the start state."); return; }
            if (CoreSpecialOrReject(e, row)) return;
            if (e.RequiresOwned.Any(id => !owned.ContainsKey(id)) || e.RequiresUnlock.Any(id => !unlocked.Contains(id)))
            { Reject(row, "REJECTED", "A required ownership or unlock condition is not satisfied."); return; }
            if (!String.IsNullOrEmpty(e.RequiresBalanceInputId) && total.End < Amount(e.RequiresBalanceInputId))
            { Reject(row, "REJECTED", "Balance condition is not satisfied; a condition does not itself deduct money."); return; }
            if (e.Kind != "Income" && amount == 0 && !e.AllowFree)
            { Reject(row, "REJECTED", "Free transactions are not allowed by this definition."); return; }
            if (e.Kind != "Income" && total.End < amount)
            { Reject(row, "REJECTED", "Insufficient balance."); return; }
            if (e.Kind == "Purchase" && !e.Repurchasable && owned.ContainsKey(e.OwnedId))
            { Reject(row, "REJECTED", "Ownership policy forbids repurchase."); return; }
            if (e.Kind == "Unlock" && unlocked.Contains(e.UnlockId))
            { Reject(row, "REJECTED", "Target is already unlocked."); return; }
            try
            {
                // Compute and range-check every proposed change before the sole commit section.
                decimal delta = e.Kind == "Income" ? amount : checked(-amount);
                decimal nextBalance = AddExact(total.End, delta);
                CheckBalance(nextBalance, currencies[e.CurrencyId]);
                decimal nextIncome = e.Kind == "Income" ? AddExact(total.Income, amount) : total.Income;
                decimal nextExpense = e.Kind == "Income" ? total.Expense : AddExact(total.Expense, amount);
                int nextOwned = 0;
                if (e.Kind == "Purchase")
                {
                    int previous;
                    owned.TryGetValue(e.OwnedId, out previous);
                    nextOwned = checked(previous + 1);
                }
                decimal nextCoreScore = plan.CoreGrowth == null ? 0 : CoreScore(owned.ContainsKey(plan.CoreGrowth.Purchase.ItemId) || (e.Kind == "Purchase" && e.OwnedId == plan.CoreGrowth.Purchase.ItemId));
                if (StopRequested()) return;
                total.End = nextBalance;
                total.Income = nextIncome;
                total.Expense = nextExpense;
                if (e.Kind == "Purchase") { owned[e.OwnedId] = nextOwned; row.OwnedChanges.Add(e.OwnedId + " +1"); }
                if (e.Kind == "Unlock") { unlocked.Add(e.UnlockId); row.UnlockChanges.Add(e.UnlockId + " unlocked"); }
                CoreCommit(e, nextCoreScore, nextBalance);
                row.Delta = delta; row.After = nextBalance; row.Outcome = "COMMITTED";
                row.Reason = "All required conditions and exact arithmetic checks passed; changes committed together.";
                Result.LastCommittedTime = cursor.Time;
                Result.LastCommittedProcessingIndex = row.ProcessingIndex;
                Record(row);
            }
            catch (Exception error) when (error is OverflowException || error is ArgumentOutOfRangeException)
            {
                row.Outcome = "ERROR"; row.Reason = error.GetType().Name + ": " + error.Message;
                Record(row);
                Fail("ARITHMETIC_OR_RANGE", row.Reason);
            }
            if (!IsTerminal && row.Outcome == "COMMITTED" && e.Kind == "Income" && plan.Policies?.Purchase?.AfterCommittedIncome == true)
            {
                EvaluateGoals(cursor, cursor.Time);
                if (!IsTerminal) DecidePurchaseAfterCommit(cursor, e.Id);
            }
        }

        void Reject(QAEconomyModelLedgerEntry row, string outcome, string reason)
        { row.Outcome = outcome; row.Reason = reason; Record(row); }

        void Record(QAEconomyModelLedgerEntry row)
        {
            Result.Ledger.Add(row);
            RecordCoreTransition(row);
            Result.Counts.Attempted++;
            if (row.Outcome == "COMMITTED") Result.Counts.Committed++;
            else if (row.Outcome == "REJECTED") Result.Counts.Rejected++;
            else if (row.Outcome == "DUPLICATE") Result.Counts.Duplicate++;
            else if (row.Outcome == "CONFLICT") Result.Counts.Conflicts++;
            else if (row.Outcome == "ERROR") Result.Counts.Errors++;
            Result.Counts.Unprocessed = scheduled - Result.Counts.Attempted;
            if (row.PolicyId != null) RecordPolicyTransaction(row, 1);
        }

        void EvaluateGoals(Cursor cause, decimal time)
        {
            for (int i = 0; i < plan.Goals.Count; i++)
            {
                var goal = plan.Goals[i]; var answer = Result.Goals[i];
                if (answer.Status == "SATISFIED") continue;
                bool satisfied = goal.Kind == "Balance" ? totals[goal.CurrencyId].End >= Amount(goal.AmountInputId)
                    : goal.Kind == "Owned" ? owned.ContainsKey(goal.TargetId)
                    : goal.Kind == "PurchaseEligible" ? Result.CoreGrowth?.NextEligible == true : unlocked.Contains(goal.TargetId);
                if (!satisfied) { answer.Status = "PENDING"; continue; }
                answer.Status = "SATISFIED"; answer.FirstTime = time;
                answer.FirstEventId = cause == null ? "START_STATE" : cause.Definition?.Id ?? cause.PolicyPointId;
                answer.FirstOccurrence = cause == null ? (int?)null : cause.Occurrence;
                answer.Reason = cause == null ? "Satisfied by the initial state before start-time events." : "First satisfied after the indicated delivery.";
                if (plan.EmitRealTime)
                {
                    try { answer.RealElapsedSeconds = checked((time - plan.StartTime.Value) * Amount(plan.RealSecondsPerTimeUnitInputId)); }
                    catch (OverflowException error) { Fail("GOAL_TIME_OVERFLOW", error.Message); return; }
                }
            }
        }

        bool StopRequested()
        {
            if (cancelRequested) { Finish("CANCELLED", "Cancellation observed before the next atomic event commit."); return true; }
            if (wall.IsRunning && (decimal)wall.Elapsed.TotalSeconds >= plan.MaxWallTimeSeconds)
            { Finish("TIME_LIMIT", "Real execution duration limit reached; logical model time is independent of wall time."); return true; }
            return false;
        }

        void Fail(string code, string message)
        {
            Result.Problems.Add(new QAEconomyModelProblem { Code = code, Field = "execution", Message = message });
            Finish("ERROR", message);
        }

        void Finish(string status, string reason)
        {
            Result.Status = status; Result.EndReason = reason; Result.FinishedUtc = DateTime.UtcNow.ToString("o");
            Result.Counts.ModelCompleted = status == "COMPLETED" ? 1 : 0;
            Result.Counts.Unprocessed = scheduled - Result.Counts.Attempted;
            wall.Stop();
            foreach (var goal in Result.Goals)
                if (goal.Status != "SATISFIED")
                {
                    goal.Status = Result.Counts.ModelStarted == 0 ? "NOT_EVALUATED" : status == "COMPLETED" ? "NOT_REACHED" : "INTERRUPTED";
                    goal.Reason = Result.Counts.ModelStarted == 0 ? "Execution ended before initial-state evaluation: " + status
                        : status == "COMPLETED" ? "Not reached within the inclusive model period." : "Evaluation ended early: " + status;
                }
            PublishState();
            QAEconomyCoreGrowthLink.UpdateComparison(Result);
        }

        void PublishState()
        {
            PublishPolicyState();
            foreach (var total in totals.Values)
            {
                // Rearranged identity avoids a transient start+income overflow after intervening expenses.
                total.Reconciled = checked(total.End - total.Start) == checked(total.Income - total.Expense);
            }
            Result.CurrencyTotals = totals.Values.OrderBy(t => t.CurrencyId, StringComparer.Ordinal)
                .Select(t => new QAEconomyModelCurrencyTotal { CurrencyId = t.CurrencyId, Start = t.Start,
                    Income = t.Income, Expense = t.Expense, End = t.End, Reconciled = t.Reconciled }).ToList();
            Result.Owned = owned.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
            Result.OwnedQuantities = owned.OrderBy(k => k.Key, StringComparer.Ordinal)
                .Select(k => new QAEconomyModelOwned { Id = k.Key, Count = k.Value }).ToList();
            Result.Unlocked = unlocked.OrderBy(k => k, StringComparer.Ordinal).ToList();
        }

        decimal Amount(string id) => inputs[id].Value.Number.Value;
        bool Within(decimal time) => time >= plan.StartTime.Value && time <= plan.EndTime.Value;
        static int CompareCursor(Cursor a, Cursor b)
        { int time = a.Time.CompareTo(b.Time); return time != 0 ? time : a.Order.CompareTo(b.Order); }

        static decimal OccurrenceTime(QAEconomyModelEvent e, int occurrence)
            => occurrence == 1 ? e.Time.Value : checked(e.Time.Value + checked((occurrence - 1m) * e.RepeatInterval.Value));

        long InPeriod(QAEconomyModelEvent e, out int first, out int last)
        {
            first = 1; last = e.RepeatCount;
            if (e.RepeatCount == 1) return Within(e.Time.Value) ? 1 : 0;
            decimal interval = e.RepeatInterval.Value;
            if (e.Time.Value > plan.EndTime.Value) return 0;
            decimal firstZero = e.Time.Value >= plan.StartTime.Value ? 0 : BoundedRatio(plan.StartTime.Value - e.Time.Value, interval, e.RepeatCount, true);
            decimal lastZero = BoundedRatio(plan.EndTime.Value - e.Time.Value, interval, e.RepeatCount, false);
            if (firstZero >= e.RepeatCount || lastZero < firstZero) return 0;
            first = (int)firstZero + 1;
            last = lastZero >= e.RepeatCount - 1m ? e.RepeatCount : (int)lastZero + 1;
            return (long)last - first + 1;
        }

        static decimal BoundedRatio(decimal distance, decimal interval, int count, bool ceiling)
        {
            try
            {
                decimal quotient = distance / interval;
                if (quotient >= count) return count;
                return ceiling ? Decimal.Ceiling(quotient) : Decimal.Floor(quotient);
            }
            catch (OverflowException) { return count; } // A ratio above decimal's range also exceeds an Int32 repeat count.
        }

        static decimal AddExact(decimal before, decimal delta)
        {
            decimal after = checked(before + delta);
            if (checked(after - before) != delta || checked(after - delta) != before)
                throw new OverflowException("Decimal addition would lose precision; implicit rounding is not permitted.");
            return after;
        }

        static void CheckBalance(decimal value, QAEconomyCurrency currency)
        {
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value), "Model balances cannot be negative.");
            if (currency.StorageType == "Int32" && value > Int32.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(value), "Balance exceeds declared Int32 storage range.");
            if (currency.StorageType == "Int64" && value > Int64.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(value), "Balance exceeds declared Int64 storage range.");
            if (currency.MinimumUnit?.Number > 0 && value % currency.MinimumUnit.Number.Value != 0)
                throw new ArgumentOutOfRangeException(nameof(value), "Balance is not an exact multiple of the declared minimum unit.");
            if (currency.Precision.HasValue && Decimal.Round(value, currency.Precision.Value) != value)
                throw new ArgumentOutOfRangeException(nameof(value), "Balance exceeds declared precision; no implicit rounding is performed.");
        }
    }
}
#endif
