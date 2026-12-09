#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace PandaRestaurant.Editor.QAMachine
{
    // This view owns copies. Policy decisions cannot write the engine's wallet, ownership or ledger.
    public sealed class QAEconomyCommittedPolicyState
    {
        public decimal Time { get; private set; }
        public IReadOnlyDictionary<string, decimal> Balances { get; private set; }
        public IReadOnlyCollection<string> Owned { get; private set; }
        public IReadOnlyCollection<string> Unlocked { get; private set; }
        internal QAEconomyCommittedPolicyState(decimal time, Dictionary<string, decimal> balances, IEnumerable<string> owned, IEnumerable<string> unlocked)
        { Time = time; Balances = new ReadOnlyDictionary<string, decimal>(balances); Owned = Array.AsReadOnly(owned.ToArray()); Unlocked = Array.AsReadOnly(unlocked.ToArray()); }
    }
    public static class QAEconomyPurchasePolicyDecision
    {
        public static string Evaluate(QAEconomyPurchasePolicy p, QAEconomyCommittedPolicyState state, decimal price, decimal? requiredBalance)
        {
            var e = p.Target;
            if (state.Owned.Contains(e.OwnedId)) return "ALREADY_OWNED";
            if (e.RequiresOwned.Any(id => !state.Owned.Contains(id)) || e.RequiresUnlock.Any(id => !state.Unlocked.Contains(id))) return "WAIT_PREREQUISITE";
            decimal balance; if (!state.Balances.TryGetValue(e.CurrencyId, out balance)) return "WAIT_CURRENCY";
            if (requiredBalance.HasValue && balance < requiredBalance.Value) return "WAIT_BALANCE_CONDITION";
            if (balance < price) return "WAIT_BALANCE";
            return "PROPOSE";
        }
    }

    public sealed partial class QAEconomyModelSession
    {
        long policyControlsScheduled, policyControlsProcessed;
        readonly Dictionary<string, string> policyTransactions = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly Dictionary<string, bool> adRequestAllowed = new Dictionary<string, bool>(StringComparer.Ordinal);
        readonly Dictionary<string, int> adSuccesses = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, string> lastPurchaseState = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly Dictionary<string, decimal> paidGrantTotals = new Dictionary<string, decimal>(StringComparer.Ordinal);
        decimal? lastAdSuccess;
        decimal cashBudget, cashSpent;
        int paidPurchases;
        long PolicyControlsRemaining => policyControlsScheduled - policyControlsProcessed;

        void InitializePolicies()
        {
            var p = plan.Policies; if (p == null) return;
            Result.Policy = new QAEconomyPolicyResult { ConfigurationId = p.Id, ConfigurationVersion = p.Version,
                InputFingerprint = Result.InputHash, Source = p.Source, EvidenceKind = p.EvidenceKind, Assumption = p.Assumption };
            foreach (var c in PolicySchedule()) if (Within(c.Time)) policyControlsScheduled++; else Result.Policy.Counts.ControlsOutOfPeriod++;
            Result.Policy.Counts.ControlsUnprocessed = policyControlsScheduled;
            if (p.Advertisement != null) { Result.Policy.Advertisement.Enabled = true; Result.Policy.Advertisement.State = "ENABLED"; }
            if (p.Paid != null)
            {
                cashBudget = Amount(p.Paid.BudgetInputId);
                Result.Policy.Cash = new QAEconomyCashResult { Enabled = true, State = "ENABLED", CurrencyId = p.Paid.CashCurrencyId,
                    Unit = p.Paid.CashUnit, ProductId = p.Paid.ProductId, ProductVersion = p.Paid.ProductVersion,
                    InitialBudget = cashBudget, RemainingBudget = cashBudget };
            }
        }

        IEnumerable<Cursor> PolicySchedule()
        {
            var p = plan.Policies; if (p == null) yield break;
            if (p.Purchase != null) foreach (var d in p.Purchase.Decisions) yield return PolicyCursor("PurchaseDecision", d.Id, d.Time, d.Order, d);
            if (p.Advertisement != null)
            {
                foreach (var d in p.Advertisement.Requests) yield return PolicyCursor("AdRequest", d.Id, d.Time, d.Order, d);
                foreach (var d in p.Advertisement.Completions) yield return PolicyCursor("AdCompletion", d.Id, d.Time, d.Order, d);
                foreach (var d in p.Advertisement.Deliveries) yield return PolicyCursor("AdDelivery", d.Id, d.Time, d.Order, d);
            }
            if (p.Paid != null)
            {
                foreach (var d in p.Paid.Decisions) yield return PolicyCursor("PaidDecision", d.Id, d.Time, d.Order, d);
                foreach (var d in p.Paid.Deliveries) yield return PolicyCursor("PaidDelivery", d.Id, d.Time, d.Order, d);
            }
        }
        static Cursor PolicyCursor(string kind, string id, decimal time, int order, object payload)
            => new Cursor { PolicyKind = kind, PolicyPointId = id, Time = time, Order = order, PolicyPayload = payload, Occurrence = 1, LastOccurrence = 1 };
        bool PreparePolicyQueue()
        {
            foreach (var c in PolicySchedule())
            {
                if (StopRequested()) return false;
                if (!Within(c.Time)) continue;
                EnqueueBounded(c);
                Result.Policy.Counts.PeakQueuedControls = Math.Max(Result.Policy.Counts.PeakQueuedControls, queue.Count(x => x.PolicyKind != null));
            }
            return true;
        }
        void ProcessPolicyControl(Cursor c)
        {
            if (StopRequested()) return;
            if (!c.PolicyKind.EndsWith("Delivery", StringComparison.Ordinal) && Result.Policy.Counts.Decisions >= plan.Policies.MaxDecisions)
            { Finish("POLICY_DECISION_LIMIT", "Policy decision limit reached before the next scheduled control."); return; }
            if ((c.PolicyKind == "AdCompletion" || c.PolicyKind == "AdDelivery" || c.PolicyKind == "PaidDecision" || c.PolicyKind == "PaidDelivery")
                && Result.Policy.Counts.Candidates >= plan.Policies.MaxCandidates)
            { Finish("POLICY_CANDIDATE_LIMIT", "Policy candidate limit reached before the next scheduled control."); return; }
            policyControlsProcessed++; Result.Policy.Counts.ControlsProcessed = policyControlsProcessed;
            Result.Policy.Counts.ControlsUnprocessed = PolicyControlsRemaining;
            switch (c.PolicyKind)
            {
                case "PurchaseDecision": DecidePurchase(c, c.PolicyPointId); break;
                case "AdRequest": ProcessAdRequest(c); break;
                case "AdCompletion": ProcessAdCompletion(c, (QAEconomyAdCompletion)c.PolicyPayload, null); break;
                case "AdDelivery":
                    var ad = (QAEconomyAdDelivery)c.PolicyPayload;
                    ProcessAdCompletion(c, plan.Policies.Advertisement.Completions.First(x => x.Id == ad.CompletionId), ad); break;
                case "PaidDecision": ProcessPaid(c, (QAEconomyPaidDecision)c.PolicyPayload, null); break;
                case "PaidDelivery":
                    var paid = (QAEconomyPaidDelivery)c.PolicyPayload;
                    ProcessPaid(c, plan.Policies.Paid.Decisions.First(x => x.Id == paid.DecisionId), paid); break;
            }
        }
        QAEconomyCommittedPolicyState CommittedState(decimal time) => new QAEconomyCommittedPolicyState(time,
            totals.ToDictionary(x => x.Key, x => x.Value.End, StringComparer.Ordinal), owned.Keys.OrderBy(x => x, StringComparer.Ordinal), unlocked.OrderBy(x => x, StringComparer.Ordinal));
        string StateFingerprint(QAEconomyCommittedPolicyState state)
            => Hash(JsonConvert.SerializeObject(new { state.Time, state.Balances, state.Owned, state.Unlocked, cashSpent, paidPurchases, lastAdSuccess, adSuccesses }, QAEconomyModelEngine.JsonSettings));
        static string Hash(string value)
        { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "").ToLowerInvariant(); }

        QAEconomyPolicyDecisionRecord Decision(string policyId, string id, string kind, Cursor c, string trigger)
        {
            if (StopRequested()) return null;
            if (Result.Policy.Counts.Decisions >= plan.Policies.MaxDecisions)
            { Finish("POLICY_DECISION_LIMIT", "Explicit policy decision limit reached; committed state is preserved."); return null; }
            var d = new QAEconomyPolicyDecisionRecord { PolicyId = policyId, DecisionId = id, Kind = kind, TriggerId = trigger,
                Time = c.Time, Order = c.Order, StateFingerprint = StateFingerprint(CommittedState(c.Time)) };
            Result.Policy.Decisions.Add(d); Result.Policy.Counts.Decisions++; return d;
        }
        QAEconomyPolicyActionRecord Action(string policyId, string decisionId, string tx, string deliveryId, string kind, Cursor c, bool redelivery = false)
        {
            if (StopRequested()) return null;
            if (Result.Policy.Counts.Candidates >= plan.Policies.MaxCandidates)
            { Finish("POLICY_CANDIDATE_LIMIT", "Policy candidate limit reached before another atomic transaction; committed state is preserved."); return null; }
            if (Result.Counts.Attempted >= plan.MaxEvents)
            { Finish("EVENT_LIMIT", "Configured transaction processing limit reached before policy proposal commit."); return null; }
            var a = new QAEconomyPolicyActionRecord { PolicyId = policyId, DecisionId = decisionId, ActionId = policyId + ":action:" + decisionId,
                TransactionId = tx, DeliveryId = deliveryId, Kind = kind, Time = c.Time, Order = c.Order, Outcome = "PROPOSED", IsRedelivery = redelivery };
            Result.Policy.Actions.Add(a); Result.Policy.Counts.Candidates++;
            if (redelivery) Result.Policy.Counts.Redeliveries++; else Result.Policy.Counts.Proposals++;
            scheduled++; Result.Counts.Unprocessed = scheduled - Result.Counts.Attempted; return a;
        }
        void DecidePurchaseAfterCommit(Cursor c, string trigger)
        { if (plan.Policies?.Purchase?.AfterCommittedIncome == true) DecidePurchase(c, "after:" + trigger + ":" + Result.Counts.Attempted.ToString(CultureInfo.InvariantCulture)); }
        void DecidePurchase(Cursor c, string trigger)
        {
            var p = plan.Policies?.Purchase; if (p == null) return;
            string id = p.Id + ":decision:" + trigger;
            var d = Decision(p.Id, id, "Purchase", c, trigger); if (d == null) return;
            var state = CommittedState(c.Time);
            string outcome = QAEconomyPurchasePolicyDecision.Evaluate(p, state, Amount(p.Target.AmountInputId),
                string.IsNullOrEmpty(p.Target.RequiresBalanceInputId) ? (decimal?)null : Amount(p.Target.RequiresBalanceInputId));
            string previous;
            if (lastPurchaseState.TryGetValue(p.Id, out previous) && previous == d.StateFingerprint && outcome == "PROPOSE") outcome = "WAIT_UNCHANGED_STATE";
            d.Outcome = outcome; d.Reason = outcome == "PROPOSE" ? "Confirmed state meets one-time purchase conditions." : "No purchase transaction was submitted: " + outcome;
            lastPurchaseState[p.Id] = d.StateFingerprint;
            if (outcome != "PROPOSE")
            {
                if (outcome.StartsWith("WAIT_", StringComparison.Ordinal)) Result.Policy.Counts.Waiting++;
                else Result.Policy.Counts.Skipped++;
                return;
            }
            string tx = plan.Policies.Id + ":purchase:" + id;
            var a = Action(p.Id, id, tx, id + ":delivery", "Purchase", c);
            if (a == null) { d.Outcome = "UNPROCESSED"; d.Reason = Result.EndReason; return; }
            d.ActionId = a.ActionId;
            var e = QAEconomyModelEngine.Copy(p.Target); e.Id = a.ActionId; e.Time = c.Time; e.Order = c.Order; e.RepeatCount = 1; e.RepeatInterval = null;
            var action = new Cursor { Definition = e, Occurrence = 1, LastOccurrence = 1, Time = c.Time, Order = c.Order,
                PolicyId = p.Id, DecisionId = id, ActionId = a.ActionId, TransactionId = tx,
                Delivery = new QAEconomyModelDelivery { Id = a.DeliveryId, EventId = e.Id, Occurrence = 1, Time = c.Time, Order = c.Order } };
            if (StopRequested()) return;
            Process(action); if (!IsTerminal) EvaluateGoals(action, c.Time);
        }
        decimal Day(decimal time)
        {
            // Decimal division can round a large quotient upward before Floor. Remove the exact
            // remainder first so division produces an integer, or reject an unrepresentable intermediate.
            decimal distance = AddExact(time, checked(-plan.Policies.DayOrigin));
            decimal remainder = distance % plan.Policies.DayLength;
            decimal quotient = AddExact(distance, checked(-remainder)) / plan.Policies.DayLength;
            return remainder < 0 ? AddExact(quotient, -1) : quotient;
        }
        string DayKey(decimal time) => Day(time).ToString(CultureInfo.InvariantCulture);
        string AdAllowance(decimal time)
        {
            int count; adSuccesses.TryGetValue(DayKey(time), out count);
            if (count >= plan.Policies.Advertisement.DailySuccessLimit) return "DAILY_CAP";
            if (lastAdSuccess.HasValue && AddExact(time, checked(-lastAdSuccess.Value)) < plan.Policies.Advertisement.Cooldown) return "COOLDOWN";
            return "ALLOWED";
        }
        void ProcessAdRequest(Cursor c)
        {
            var p = plan.Policies.Advertisement;
            var d = Decision(p.Id, p.Id + ":request-decision:" + c.PolicyPointId, "AdRequest", c, c.PolicyPointId); if (d == null) return;
            string allowance = AdAllowance(c.Time); bool allowed = allowance == "ALLOWED";
            adRequestAllowed.Add(c.PolicyPointId, allowed);
            var r = Result.Policy.Advertisement; r.Requests++; if (allowed) r.RequestAllowed++; else r.RequestRejected++;
            if (allowance == "DAILY_CAP") r.CapRejected++; else if (allowance == "COOLDOWN") r.CooldownRejected++;
            d.Outcome = allowed ? "REQUEST_ALLOWED" : "REQUEST_REJECTED"; d.Reason = allowance;
            AdRecord(c, c.PolicyPointId, null, null, null, "REQUEST", d.Outcome, allowance);
        }
        void AdRecord(Cursor c, string req, string completion, string tx, string delivery, string stage, string outcome, string reason)
        {
            int count; adSuccesses.TryGetValue(DayKey(c.Time), out count);
            Result.Policy.Advertisement.Records.Add(new QAEconomyAdRecord { PolicyId = plan.Policies.Advertisement.Id, RequestId = req,
                CompletionId = completion, TransactionId = tx, DeliveryId = delivery, Stage = stage, Outcome = outcome, Reason = reason,
                Time = c.Time, DayIndex = Day(c.Time), DaySuccessCount = count, LastSuccessfulTime = lastAdSuccess });
        }
        void ProcessAdCompletion(Cursor c, QAEconomyAdCompletion completion, QAEconomyAdDelivery delivery)
        {
            var p = plan.Policies.Advertisement; var r = Result.Policy.Advertisement;
            string decisionId = p.Id + ":completion-decision:" + completion.Id;
            if (delivery == null)
            {
                var d = Decision(p.Id, decisionId, "AdCompletion", c, completion.Id); if (d == null) return;
                d.Outcome = "PROPOSE"; d.Reason = "Mock completion is explicit input; commit rechecks current limits.";
            }
            var a = Action(p.Id, decisionId, completion.TransactionId, delivery?.Id ?? completion.Id, "AdReward", c, delivery != null); if (a == null) return;
            string amountId = string.IsNullOrEmpty(delivery?.OverrideAmountInputId) ? p.RewardAmountInputId : delivery.OverrideAmountInputId;
            decimal amount = Amount(amountId); var t = totals[p.CurrencyId];
            var row = PolicyRow(c, a, "AdReward", p.CurrencyId, amountId, amount, t.End);
            string payload = JsonConvert.SerializeObject(new { PolicyId = p.Id, p.Version, CompletionId = completion.Id, completion.RequestId, completion.Outcome, p.CurrencyId,
                amount, InputCurrency = inputs[amountId].CurrencyId, inputs[amountId].Unit }, QAEconomyModelEngine.JsonSettings);
            string duplicate = ObservePolicyTransaction(a.TransactionId, payload);
            if (duplicate != null)
            {
                row.Outcome = duplicate; row.Reason = duplicate == "DUPLICATE" ? "Same completion transaction was already evaluated; no counters or cooldown changed." : "Transaction ID conflicts with a different payload.";
                if (duplicate == "DUPLICATE") r.Duplicate++; else r.Conflicts++;
                Record(row); AdRecord(c, completion.RequestId, completion.Id, a.TransactionId, a.DeliveryId, "DELIVERY", row.Outcome, row.Reason); return;
            }
            r.MockCompletions++;
            string rejected = null; bool request;
            if (completion.Outcome == "Failure") { r.Failed++; rejected = "MOCK_FAILURE"; }
            else if (completion.Outcome == "Cancelled") { r.Cancelled++; rejected = "MOCK_CANCELLED"; }
            else if (!adRequestAllowed.TryGetValue(completion.RequestId, out request) || !request) rejected = "REQUEST_NOT_ALLOWED";
            else rejected = AdAllowance(c.Time);
            if (rejected != "ALLOWED")
            {
                if (rejected == "DAILY_CAP") r.CapRejected++; else if (rejected == "COOLDOWN") r.CooldownRejected++;
                row.Outcome = "REJECTED"; row.Reason = rejected;
                Record(row); AdRecord(c, completion.RequestId, completion.Id, a.TransactionId, a.DeliveryId, "COMPLETION", row.Outcome, row.Reason); return;
            }
            try
            {
                ValidateGrant(amountId, p.CurrencyId);
                decimal nextBalance = AddExact(t.End, amount), nextIncome = AddExact(t.Income, amount); CheckBalance(nextBalance, currencies[p.CurrencyId]);
                string day = DayKey(c.Time); int old; adSuccesses.TryGetValue(day, out old); int nextCount = checked(old + 1);
                if (StopRequested()) return;
                // Sole ad commit: reward, counter and last successful time move together.
                t.End = nextBalance; t.Income = nextIncome; adSuccesses[day] = nextCount; lastAdSuccess = c.Time;
                r.SuccessCommits++; r.LastSuccessfulTime = lastAdSuccess; r.SuccessesByDay = new Dictionary<string, int>(adSuccesses, StringComparer.Ordinal);
                row.After = nextBalance; row.Delta = amount; row.Outcome = "COMMITTED"; row.Reason = "Reward, day count and successful-commit cooldown were committed together.";
                Result.LastCommittedTime = c.Time; Result.LastCommittedProcessingIndex = row.ProcessingIndex;
                Record(row); AdRecord(c, completion.RequestId, completion.Id, a.TransactionId, a.DeliveryId, "COMPLETION", row.Outcome, row.Reason);
            }
            catch (Exception error) when (error is OverflowException || error is ArgumentException)
            { row.Outcome = "REJECTED"; row.Reason = "AD_ATOMIC_VALIDATION: " + error.Message; Record(row); AdRecord(c, completion.RequestId, completion.Id, a.TransactionId, a.DeliveryId, "COMPLETION", row.Outcome, row.Reason); }
            if (!IsTerminal && row.Outcome == "COMMITTED") { EvaluateGoals(c, c.Time); if (!IsTerminal) DecidePurchaseAfterCommit(c, a.ActionId); }
        }

        void ProcessPaid(Cursor c, QAEconomyPaidDecision decision, QAEconomyPaidDelivery delivery)
        {
            var p = plan.Policies.Paid; string decisionId = p.Id + ":decision:" + decision.Id;
            if (delivery == null)
            {
                var d = Decision(p.Id, decisionId, "PaidPurchase", c, decision.Id); if (d == null) return;
                d.Outcome = "PROPOSE"; d.Reason = "Explicit purchase intent; engine validates current budget, purchase limit and every grant before committing.";
            }
            var a = Action(p.Id, decisionId, decision.TransactionId, delivery?.Id ?? decision.Id, "PaidPurchase", c, delivery != null); if (a == null) return;
            string priceId = string.IsNullOrEmpty(delivery?.OverridePriceInputId) ? p.PriceInputId : delivery.OverridePriceInputId;
            decimal price = Amount(priceId);
            var grants = p.Grants.Select(g => new QAEconomyPolicyGrant { CurrencyId = g.CurrencyId, AmountInputId = delivery?.OverrideGrantAmountInputIds != null && delivery.OverrideGrantAmountInputIds.ContainsKey(g.CurrencyId) ? delivery.OverrideGrantAmountInputIds[g.CurrencyId] : g.AmountInputId }).ToList();
            string payload = JsonConvert.SerializeObject(new { p.Id, p.Version, p.ProductId, p.ProductVersion, p.CashCurrencyId, p.CashUnit,
                price, PriceUnit = inputs[priceId].Unit, PriceCurrency = inputs[priceId].CurrencyId,
                Grants = grants.Select(g => new { g.CurrencyId, Amount = Amount(g.AmountInputId), InputCurrency = inputs[g.AmountInputId].CurrencyId, inputs[g.AmountInputId].Unit }).ToList() }, QAEconomyModelEngine.JsonSettings);
            var rows = new List<QAEconomyModelLedgerEntry> { PolicyRow(c, a, "CashCost", p.CashCurrencyId, priceId, price, cashBudget - cashSpent) };
            foreach (var g in grants) rows.Add(PolicyRow(c, a, "PaidGrant", g.CurrencyId, g.AmountInputId, Amount(g.AmountInputId), totals[g.CurrencyId].End));
            string duplicate = ObservePolicyTransaction(a.TransactionId, payload);
            if (duplicate != null) { FinishPolicyBundle(rows, duplicate, duplicate == "DUPLICATE" ? "Already evaluated identical product transaction; no cash, grants or count change." : "Transaction ID has conflicting product or payment payload.", p.ProductId); return; }
            if (paidPurchases >= p.PurchaseLimit) { FinishPolicyBundle(rows, "REJECTED", "PRODUCT_LIMIT", p.ProductId); return; }
            if (cashBudget - cashSpent < price) { FinishPolicyBundle(rows, "REJECTED", "INSUFFICIENT_CASH_BUDGET", p.ProductId); return; }
            try
            {
                ValidateCash(priceId, p);
                decimal nextSpent = AddExact(cashSpent, price), remaining = AddExact(cashBudget, checked(-nextSpent));
                if (remaining < 0) throw new ArgumentOutOfRangeException("cash", "Cash budget cannot be negative.");
                int nextPurchases = checked(paidPurchases + 1);
                var nextBalances = new Dictionary<string, decimal>(StringComparer.Ordinal); var nextIncomes = new Dictionary<string, decimal>(StringComparer.Ordinal);
                var nextGrantTotals = new Dictionary<string, decimal>(StringComparer.Ordinal);
                foreach (var g in grants)
                {
                    if (StopRequested()) return;
                    ValidateGrant(g.AmountInputId, g.CurrencyId); decimal amount = Amount(g.AmountInputId); var t = totals[g.CurrencyId];
                    decimal balance = AddExact(t.End, amount); CheckBalance(balance, currencies[g.CurrencyId]);
                    nextBalances.Add(g.CurrencyId, balance); nextIncomes.Add(g.CurrencyId, AddExact(t.Income, amount));
                    decimal prior; paidGrantTotals.TryGetValue(g.CurrencyId, out prior); nextGrantTotals.Add(g.CurrencyId, AddExact(prior, amount));
                }
                if (StopRequested()) return;
                // Sole multi-currency commit. Everything above is a local proposal; no partial payment is observable.
                cashSpent = nextSpent; paidPurchases = nextPurchases;
                foreach (var g in grants) { totals[g.CurrencyId].End = nextBalances[g.CurrencyId]; totals[g.CurrencyId].Income = nextIncomes[g.CurrencyId]; paidGrantTotals[g.CurrencyId] = nextGrantTotals[g.CurrencyId]; }
                rows[0].Delta = -price; rows[0].After = remaining;
                for (int i = 0; i < grants.Count; i++) { rows[i + 1].Delta = rows[i + 1].RequestedAmount; rows[i + 1].After = nextBalances[grants[i].CurrencyId]; }
                Result.Policy.Cash.Spent = cashSpent; Result.Policy.Cash.RemainingBudget = remaining; Result.Policy.Cash.Purchases = paidPurchases;
                Result.Policy.Cash.Grants = paidGrantTotals.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => new QAEconomyPolicyGrantTotal { CurrencyId = x.Key, Amount = x.Value }).ToList();
                Result.LastCommittedTime = c.Time; Result.LastCommittedProcessingIndex = rows[0].ProcessingIndex;
                FinishPolicyBundle(rows, "COMMITTED", "Cash cost, budget, all grants and model product record committed atomically.", p.ProductId);
            }
            catch (Exception error) when (error is OverflowException || error is ArgumentException)
            { FinishPolicyBundle(rows, "REJECTED", "PAID_ATOMIC_VALIDATION: " + error.Message, p.ProductId); }
            if (!IsTerminal && rows[0].Outcome == "COMMITTED") { EvaluateGoals(c, c.Time); if (!IsTerminal) DecidePurchaseAfterCommit(c, a.ActionId); }
        }

        void ValidateCash(string inputId, QAEconomyPaidPolicy p)
        {
            var value = inputs[inputId]; decimal number = Amount(inputId);
            if (!string.IsNullOrEmpty(value.CurrencyId) || value.Unit != p.CashUnit || number < 0 || number % p.CashMinimumUnit != 0 || Decimal.Round(number, p.CashPrecision) != number)
                throw new ArgumentOutOfRangeException(inputId, "Cash amount has incompatible currency/unit, range or precision.");
        }
        void ValidateGrant(string inputId, string currencyId)
        {
            var value = inputs[inputId]; var currency = currencies[currencyId];
            if (value.CurrencyId != currencyId || value.Unit != currency.Unit) throw new ArgumentOutOfRangeException(inputId, "Grant currency/unit differs from the declared grant.");
            CheckBalance(Amount(inputId), currency);
        }
        string ObservePolicyTransaction(string id, string content)
        {
            string prior; if (policyTransactions.TryGetValue(id, out prior)) return prior == content ? "DUPLICATE" : "CONFLICT";
            policyTransactions.Add(id, content); return null;
        }
        QAEconomyModelLedgerEntry PolicyRow(Cursor c, QAEconomyPolicyActionRecord a, string kind, string currencyId, string inputId, decimal amount, decimal balance)
            => new QAEconomyModelLedgerEntry { PolicyId = a.PolicyId, DecisionId = a.DecisionId, ActionId = a.ActionId, TransactionId = a.TransactionId,
                EventId = a.ActionId, Scope = plan.Scope, DeliveryId = a.DeliveryId, TimeUnit = plan.TimeUnit, Kind = kind, CurrencyId = currencyId,
                AmountInputId = inputId, Occurrence = 1, Order = c.Order, ProcessingIndex = Result.Counts.Attempted + 1, Time = c.Time,
                RequestedAmount = amount, Delta = 0, Before = balance, After = balance, References = new List<string> { inputId } };
        void FinishPolicyBundle(List<QAEconomyModelLedgerEntry> rows, string outcome, string reason, string productId)
        {
            foreach (var row in rows) { row.Outcome = outcome; row.Reason = reason; }
            // The existing counts count transactions/deliveries, never the number of multi-currency ledger rows.
            Record(rows[0]);
            for (int i = 1; i < rows.Count; i++) Result.Ledger.Add(rows[i]);
            var tx = Result.Policy.Transactions[Result.Policy.Transactions.Count - 1]; tx.Kind = "PaidPurchase"; tx.LedgerRows = rows.Count; tx.ProductId = productId;
        }
        void RecordPolicyTransaction(QAEconomyModelLedgerEntry row, int ledgerRows)
        {
            var r = Result.Policy;
            r.Transactions.Add(new QAEconomyPolicyTransactionRecord { PolicyId = row.PolicyId, DecisionId = row.DecisionId, ActionId = row.ActionId,
                TransactionId = row.TransactionId, DeliveryId = row.DeliveryId, Kind = row.Kind, Outcome = row.Outcome, Reason = row.Reason,
                Time = row.Time, ProcessingIndex = row.ProcessingIndex, LedgerRows = ledgerRows });
            var action = r.Actions.LastOrDefault(x => x.DeliveryId == row.DeliveryId && x.TransactionId == row.TransactionId);
            if (action != null) { action.Outcome = row.Outcome; action.Reason = row.Reason; }
            if (row.Outcome == "COMMITTED") r.Counts.Committed++; else if (row.Outcome == "REJECTED") r.Counts.Rejected++;
            else if (row.Outcome == "DUPLICATE") r.Counts.Duplicate++; else if (row.Outcome == "CONFLICT") r.Counts.Conflicts++; else if (row.Outcome == "ERROR") r.Counts.Errors++;
        }
        void PublishPolicyState()
        {
            if (Result.Policy == null) return;
            Result.Policy.Counts.ControlsUnprocessed = PolicyControlsRemaining;
            Result.Policy.Counts.UnprocessedActions = Result.Policy.Actions.LongCount(x => x.Outcome == "PROPOSED")
                + Result.Policy.Decisions.LongCount(x => x.Outcome == "UNPROCESSED");
        }
    }
}
#endif
