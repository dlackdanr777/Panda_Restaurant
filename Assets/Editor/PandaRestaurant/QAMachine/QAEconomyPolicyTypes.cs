#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace PandaRestaurant.Editor.QAMachine
{
    // Explicit analytical policies. Absence of this contract preserves the legacy fixed-event model.
    [Serializable] public sealed class QAEconomyPolicyConfiguration
    {
        public int SchemaVersion = 1;
        public string Id, Version = "1", Source, EvidenceKind = "ModelAssumption", Assumption;
        public decimal DayLength = 10, DayOrigin;
        public string DayBoundary = "HalfOpen", CooldownBasis = "LastSuccessfulCommit", SameTimeOrder = "ExplicitOrderThenCommittedPurchaseDecision";
        public int MaxDecisions = 1000, MaxCandidates = 1000;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public QAEconomyPurchasePolicy Purchase;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public QAEconomyAdvertisementPolicy Advertisement;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public QAEconomyPaidPolicy Paid;
    }
    [Serializable] public sealed class QAEconomyPolicyPoint { public string Id; public decimal Time; public int Order; }
    [Serializable] public sealed class QAEconomyPurchasePolicy
    {
        public string Id, Version = "1", Source, EvidenceKind = "ModelAssumption";
        public bool AfterCommittedIncome = true;
        public QAEconomyModelEvent Target;
        public List<QAEconomyPolicyPoint> Decisions = new List<QAEconomyPolicyPoint>();
    }
    [Serializable] public sealed class QAEconomyAdvertisementPolicy
    {
        public string Id, Version = "1", Source, EvidenceKind = "ModelAssumption", CurrencyId, RewardAmountInputId;
        public int DailySuccessLimit = 1;
        public decimal Cooldown = 3;
        public List<QAEconomyPolicyPoint> Requests = new List<QAEconomyPolicyPoint>();
        public List<QAEconomyAdCompletion> Completions = new List<QAEconomyAdCompletion>();
        public List<QAEconomyAdDelivery> Deliveries = new List<QAEconomyAdDelivery>();
    }
    [Serializable] public sealed class QAEconomyAdCompletion
    { public string Id, RequestId, TransactionId, Outcome = "Success"; public decimal Time; public int Order; }
    [Serializable] public sealed class QAEconomyAdDelivery
    { public string Id, CompletionId, OverrideAmountInputId; public decimal Time; public int Order; }
    [Serializable] public sealed class QAEconomyPolicyGrant { public string CurrencyId, AmountInputId; }
    [Serializable] public sealed class QAEconomyPaidPolicy
    {
        public string Id, Version = "1", Source, EvidenceKind = "ModelAssumption", ProductId, ProductVersion = "1";
        public string CashCurrencyId = "KRW", CashUnit = "KRW", PriceInputId, BudgetInputId;
        public decimal CashMinimumUnit = 1;
        public int CashPrecision, PurchaseLimit = 1;
        public List<QAEconomyPolicyGrant> Grants = new List<QAEconomyPolicyGrant>();
        public List<QAEconomyPaidDecision> Decisions = new List<QAEconomyPaidDecision>();
        public List<QAEconomyPaidDelivery> Deliveries = new List<QAEconomyPaidDelivery>();
    }
    [Serializable] public sealed class QAEconomyPaidDecision
    { public string Id, TransactionId; public decimal Time; public int Order; }
    [Serializable] public sealed class QAEconomyPaidDelivery
    {
        public string Id, DecisionId, OverridePriceInputId; public decimal Time; public int Order;
        public Dictionary<string, string> OverrideGrantAmountInputIds = new Dictionary<string, string>(StringComparer.Ordinal);
    }
    [Serializable] public sealed class QAEconomyPolicyCounts
    {
        public long Decisions, Waiting, Skipped, Proposals, Candidates, Redeliveries, ControlsProcessed, ControlsUnprocessed, ControlsOutOfPeriod, UnprocessedActions, Committed, Rejected, Duplicate, Conflicts, Errors;
        public int PeakQueuedControls;
    }
    [Serializable] public sealed class QAEconomyPolicyDecisionRecord
    {
        public string PolicyId, DecisionId, TriggerId, Kind, StateFingerprint, Outcome, Reason, ActionId;
        public decimal Time; public int Order;
    }
    [Serializable] public sealed class QAEconomyPolicyActionRecord
    {
        public string PolicyId, DecisionId, ActionId, TransactionId, DeliveryId, Kind, Outcome, Reason;
        public bool IsRedelivery;
        public decimal Time; public int Order;
    }
    [Serializable] public sealed class QAEconomyPolicyTransactionRecord
    {
        public string PolicyId, DecisionId, ActionId, TransactionId, DeliveryId, Kind, Outcome, Reason, ProductId;
        public decimal Time; public long ProcessingIndex; public int LedgerRows;
    }
    [Serializable] public sealed class QAEconomyAdRecord
    {
        public string PolicyId, RequestId, CompletionId, TransactionId, DeliveryId, Stage, Outcome, Reason;
        public decimal Time, DayIndex; public int DaySuccessCount; public decimal? LastSuccessfulTime;
    }
    [Serializable] public sealed class QAEconomyAdvertisementResult
    {
        public bool Enabled;
        public string State = "DISABLED", Basis = "Analytical assumption; no advertisement SDK";
        public long Requests, RequestAllowed, RequestRejected, MockCompletions, Failed, Cancelled, SuccessCommits, CapRejected, CooldownRejected, Duplicate, Conflicts;
        public decimal? LastSuccessfulTime;
        public Dictionary<string, int> SuccessesByDay = new Dictionary<string, int>(StringComparer.Ordinal);
        public List<QAEconomyAdRecord> Records = new List<QAEconomyAdRecord>();
    }
    [Serializable] public sealed class QAEconomyCashResult
    {
        public bool Enabled;
        public string State = "DISABLED", CurrencyId, Unit, ProductId, ProductVersion, Basis = "Analytical assumed product; not an actual payment receipt";
        public decimal? InitialBudget, RemainingBudget;
        public decimal Spent;
        public int Purchases;
        public List<QAEconomyPolicyGrantTotal> Grants = new List<QAEconomyPolicyGrantTotal>();
    }
    [Serializable] public sealed class QAEconomyPolicyGrantTotal { public string CurrencyId; public decimal Amount; }
    [Serializable] public sealed class QAEconomyPolicyResult
    {
        public string ConfigurationId, ConfigurationVersion, InputFingerprint, Source, EvidenceKind, Assumption;
        public string TimeMeaning = "ModelSecond only; inclusive execution interval, half-open synthetic days; not actual play time";
        public string IncomeLimitation = "Explicit fixed incomes; purchase or growth does not change future income";
        public QAEconomyPolicyCounts Counts = new QAEconomyPolicyCounts();
        public List<QAEconomyPolicyDecisionRecord> Decisions = new List<QAEconomyPolicyDecisionRecord>();
        public List<QAEconomyPolicyActionRecord> Actions = new List<QAEconomyPolicyActionRecord>();
        public List<QAEconomyPolicyTransactionRecord> Transactions = new List<QAEconomyPolicyTransactionRecord>();
        public QAEconomyAdvertisementResult Advertisement = new QAEconomyAdvertisementResult();
        public QAEconomyCashResult Cash = new QAEconomyCashResult();
    }
}
#endif
