#if UNITY_EDITOR
using System;
using System.Collections.Generic;

namespace PandaRestaurant.Editor.QAMachine
{
    // Separate schema from 05A. No model status approves or edits a release draft.
    [Serializable] public sealed class QAEconomyModelPlan
    {
        public int? SchemaVersion = 1;
        public int? Revision = 1;
        public string RevisionId, ParentRevisionId;
        public string ModelVersion = "1", ModelId, Name, Purpose, PurposeEvidence, Source, ScenarioSource;
        public string SnapshotId, SnapshotFingerprint, ScenarioId, ScenarioRevisionId,
            OriginalDraftStatus, OriginalDraftReadiness, Scope;
        public string TimeUnit = "ModelSecond", Boundaries = "InclusiveStartAndEnd";
        public decimal? StartTime, EndTime;
        public int MaxEvents = 1000;
        public decimal MaxWallTimeSeconds = 10;
        public bool EmitRealTime;
        public string RealSecondsPerTimeUnitInputId;
        public List<QAEconomyInput> Inputs = new List<QAEconomyInput>();
        public List<QAEconomyModelBalance> Starts = new List<QAEconomyModelBalance>();
        public List<string> InitialOwned = new List<string>(), InitialUnlocks = new List<string>(),
            IncludedEventIds = new List<string>(), Assumptions = new List<string>(), RequiredInputIds = new List<string>();
        public List<QAEconomyModelEvent> Events = new List<QAEconomyModelEvent>();
        public List<QAEconomyModelDelivery> Deliveries = new List<QAEconomyModelDelivery>();
        public List<QAEconomyModelGoal> Goals = new List<QAEconomyModelGoal>();
        // Optional source-review context; absent in all preserved 05B models.
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public QAEconomySourceReviewContext SourceReview;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public QAEconomyEarlyFlowContext EarlyFlow;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public QAEconomyExperimentContext Experiment;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public QAEconomyPolicyConfiguration Policies;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public QAEconomyCoreGrowthConfiguration CoreGrowth;
    }
    [Serializable] public sealed class QAEconomyModelBalance { public string CurrencyId, InputId; }
    [Serializable] public sealed class QAEconomyModelEvent
    {
        public string Id, Scope, Kind, CurrencyId, AmountInputId, RequiresBalanceInputId, OwnedId, UnlockId;
        public decimal? Time, RepeatInterval;
        public int? Order;
        public int RepeatCount = 1;
        public bool Repurchasable, AllowFree;
        public List<string> RequiresOwned = new List<string>(), RequiresUnlock = new List<string>();
    }
    // Redelivery is separate from definitions. An override must itself be a validated input.
    [Serializable] public sealed class QAEconomyModelDelivery
    {
        public string Id, EventId, OverrideAmountInputId;
        public int Occurrence = 1;
        public decimal? Time;
        public int? Order;
    }
    [Serializable] public sealed class QAEconomyModelGoal
    {
        public string Id, Kind, CurrencyId, AmountInputId, TargetId;
    }
    [Serializable] public sealed class QAEconomyModelProblem { public string Code, Field, Message; }
    [Serializable] public sealed class QAEconomyModelExcludedInput { public string InputId, Reason; }
    [Serializable] public sealed class QAEconomyModelReadiness
    {
        public string Status = "NOT_READY", OriginalDraftStatus, OriginalDraftReadiness;
        public bool CanRun;
        public bool BalanceReady, ModelTimeReady, RealTimeReady;
        public List<string> RequiredInputIds = new List<string>();
        public List<QAEconomyModelExcludedInput> ExcludedInputs = new List<QAEconomyModelExcludedInput>();
        public List<QAEconomyModelProblem> Issues = new List<QAEconomyModelProblem>();
    }
    [Serializable] public sealed class QAEconomyModelCurrencyTotal
    {
        public string CurrencyId;
        public decimal Start, Income, Expense, End;
        public bool Reconciled;
    }
    [Serializable] public sealed class QAEconomyModelLedgerEntry
    {
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string PolicyId, DecisionId, ActionId, TransactionId;
        public string EventId, Scope, DeliveryId, TimeUnit, Kind, CurrencyId, AmountInputId, Outcome, Reason;
        public int Occurrence, Order;
        public long ProcessingIndex;
        public decimal Time;
        public decimal? RequestedAmount, Delta, Before, After;
        public List<string> OwnedChanges = new List<string>(), UnlockChanges = new List<string>(), References = new List<string>();
    }
    [Serializable] public sealed class QAEconomyModelGoalResult
    {
        public string Id, Kind, Status = "NOT_EVALUATED", FirstEventId, Reason;
        public int? FirstOccurrence;
        public decimal? FirstTime, RealElapsedSeconds;
    }
    [Serializable] public sealed class QAEconomyModelCounts
    {
        public int ModelStarted, ModelCompleted;
        public int PeakQueuedCursors;
        public long Attempted, Committed, Rejected, Duplicate, Conflicts, Errors, Unprocessed, OutOfPeriod;
    }
    [Serializable] public sealed class QAEconomyModelOwned { public string Id; public int Count; }
    [Serializable] public sealed class QAEconomyModelResult
    {
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public QAEconomyPolicyResult Policy;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public QAEconomyCoreGrowthResult CoreGrowth;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string RequestSource;
        public string RunId, Status, EndReason, StartedUtc, FinishedUtc, InputHash, SnapshotId, SnapshotFingerprint;
        public string SeedUsage = "NOT_USED", GameComparison = "NOT_VERIFIED", EconomicAssessment = "NOT_EVALUATED";
        public string WorkspaceResult = "INCONCLUSIVE", WorkspaceReason = "Existing workspace verification limitation remains; model execution does not clear it.";
        public QAEconomyModelPlan Plan;
        public QAEconomySnapshot Snapshot;
        public List<QAEconomySource> CurrentSources = new List<QAEconomySource>();
        public QAEconomyModelReadiness Readiness;
        public QAEconomyModelCounts Counts = new QAEconomyModelCounts();
        public decimal? CancelRequestedAtModelTime, LastCommittedTime;
        public string CancelRequestedUtc;
        public long? CancelRequestedAfterAttempts, LastCommittedProcessingIndex;
        public List<QAEconomyModelCurrencyTotal> CurrencyTotals = new List<QAEconomyModelCurrencyTotal>();
        public List<QAEconomyModelLedgerEntry> Ledger = new List<QAEconomyModelLedgerEntry>();
        public List<QAEconomyModelGoalResult> Goals = new List<QAEconomyModelGoalResult>();
        public List<string> Owned = new List<string>(), Unlocked = new List<string>();
        public List<QAEconomyModelOwned> OwnedQuantities = new List<QAEconomyModelOwned>();
        public List<QAEconomyModelProblem> Problems = new List<QAEconomyModelProblem>();
    }
}
#endif
