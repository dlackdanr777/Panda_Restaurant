#if UNITY_EDITOR
using System;
using System.Collections.Generic;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomyComparisonSource
    {
        public string RunId, ReportPath, FileSha256, InputHash, Status, EndReason;
        public QAEconomyModelResult Result;
        public long PurchaseCommitted, PurchaseRejected;
        public long? PurchaseUnprocessed;
        public QAEconomyComparisonShortage FirstPurchaseShortage;
    }
    [Serializable] public sealed class QAEconomyComparisonShortage
    { public string EventId, CurrencyId, Reason; public int Occurrence; public decimal Time; public decimal? Before, Requested, Shortage; }
    [Serializable] public sealed class QAEconomyComparisonDifference
    { public string Axis, Path, A, B; public bool SelectedVariable; }
    [Serializable] public sealed class QAEconomyComparisonMetric
    { public decimal? A, B, Delta, Percent; public string Status, Reason, RatioStatus; }
    [Serializable] public sealed class QAEconomyComparisonCurrency
    {
        public string CurrencyId, Unit, Status, Reason;
        public QAEconomyComparisonMetric Start, Income, Expense, End;
    }
    [Serializable] public sealed class QAEconomyComparisonGoal
    {
        public string Id, Kind, Status, Reason, AStatus, BStatus;
        public decimal? AFirstTime, BFirstTime, DeltaTime;
        public string ADefinition, BDefinition;
    }
    [Serializable] public sealed class QAEconomyComparisonOwned
    { public string Kind, Id; public int? AStart, AEnd, BStart, BEnd, DeltaEnd; public string Status, Reason; }
    [Serializable] public sealed class QAEconomyComparisonPolicyMetric
    { public string Id, Unit; public QAEconomyComparisonMetric Value; }
    [Serializable] public sealed class QAEconomyComparisonResult
    {
        public string Domain = "ECONOMY_SAVED_RESULT_COMPARISON", ComparisonId, CreatedUtc, Status, Reason;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string RequestSource;
        public string GameComparison = "NOT_VERIFIED", EconomicAssessment = "NOT_EVALUATED", ScreenVerification = "NOT_VERIFIED";
        public string SeedUsage = "NOT_USED", TimeUnit, ReportDirectory;
        public int ModelAttempts = 0, ProductionObservations = 0;
        public bool OnlySelectedConditionsDiffer, MultipleEconomicConditionsDiffer;
        public QAEconomyComparisonSource A, B;
        public List<string> SelectedVariables = new List<string>(), Limitations = new List<string>();
        public List<QAEconomyComparisonDifference> Differences = new List<QAEconomyComparisonDifference>();
        // Raw input differences remain evidence. Semantic normalization is narrowly documented,
        // and generated actions are outputs, not replacement input conditions.
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public List<QAEconomyComparisonDifference> RawDifferences;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public List<QAEconomyComparisonDifference> GeneratedActionDifferences;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public List<string> ComparisonRules;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public List<QAEconomyComparisonPolicyMetric> PolicyMetrics;
        public List<QAEconomyComparisonCurrency> Currencies = new List<QAEconomyComparisonCurrency>();
        public List<QAEconomyComparisonGoal> Goals = new List<QAEconomyComparisonGoal>();
        public List<QAEconomyComparisonOwned> Ownership = new List<QAEconomyComparisonOwned>();
    }
}
#endif
