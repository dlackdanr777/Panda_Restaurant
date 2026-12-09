#if UNITY_EDITOR
using System;
using System.Collections.Generic;

namespace PandaRestaurant.Editor.QAMachine
{
    // Plain input DTOs. No production type, singleton, Unity object or execution is required.
    [Serializable] public sealed class QAEconomyValue
    {
        public string State = "Missing";
        public decimal? Number;
        public string Text, Raw;
        public int? DecimalPlaces;
        public List<QAEconomyCandidate> Candidates = new List<QAEconomyCandidate>();
        public static QAEconomyValue Known(decimal value, string raw = null, int precision = 0)
            => new QAEconomyValue { State = "Known", Number = value, Raw = raw, DecimalPlaces = precision };
        public static QAEconomyValue Unknown(string reason, string state = "Unresolved")
            => new QAEconomyValue { State = state, Text = reason };
    }
    [Serializable] public sealed class QAEconomyCandidate
    {
        public QAEconomyValue Value;
        public List<QAEconomyProvenance> Provenance = new List<QAEconomyProvenance>();
    }
    [Serializable] public sealed class QAEconomyProvenance
    {
        public string SourcePath, SourceSha256, Location, RecordId, Member, EvidenceKind, ExtractedUtc;
        public int? Line, Column;
    }
    [Serializable] public sealed class QAEconomySource
    {
        public string Path, Sha256, AfterSha256, PriorSha256, Status, ReadUtc, Error;
    }
    [Serializable] public sealed class QAEconomyInput
    {
        public string Id, Category, Name, Unit, CurrencyId, TimeBasis, Condition, CommitPoint,
            Recurrence, EventScope, Approval = "Pending", ApprovalEvidence;
        public QAEconomyValue Value = new QAEconomyValue();
        public bool Required, IsDebug;
        public List<string> References = new List<string>();
        public List<QAEconomyProvenance> Provenance = new List<QAEconomyProvenance>();
    }
    [Serializable] public sealed class QAEconomyCurrency
    {
        public string Id, OriginalId, DisplayName, Unit, StorageType, Approval = "Pending", ApprovalEvidence;
        public int? Precision;
        public QAEconomyValue MinimumUnit = new QAEconomyValue();
        public List<QAEconomyProvenance> Provenance = new List<QAEconomyProvenance>();
    }
    [Serializable] public sealed class QAEconomyStart
    {
        public string Id, Kind, Name, Status, Condition;
        public bool IsDebug;
        public List<string> BalanceInputIds = new List<string>();
        public List<string> OwnedInputIds = new List<string>();
        public List<string> IncludedEventIds = new List<string>();
        public List<string> PendingEventIds = new List<string>();
    }
    [Serializable] public sealed class QAEconomySnapshot
    {
        public int? SchemaVersion = 1;
        public string SnapshotId, SourceFingerprint, ContentHash, CreatedUtc, ImportStatus, Scope;
        public List<QAEconomySource> Sources = new List<QAEconomySource>();
        public List<QAEconomyInput> Inputs = new List<QAEconomyInput>();
        public List<QAEconomyCurrency> Currencies = new List<QAEconomyCurrency>();
        public List<QAEconomyStart> Starts = new List<QAEconomyStart>();
        public List<string> Notes = new List<string>();
    }
    [Serializable] public sealed class QAEconomyEventUse
    {
        public string Id, EventInputId, Scope, OccurrenceId;
        public bool IncludedInStart, Enabled = true;
    }
    [Serializable] public sealed class QAEconomyScenario
    {
        public int? SchemaVersion = 1, Version = 1;
        public string ScenarioId, RevisionId, ParentRevisionId, SnapshotId, SnapshotFingerprint,
            Name, Status = "DRAFT", StartId, Approval = "Pending", ApprovalEvidence;
        public bool ReleaseAnalysis = true, HistoricalSelection;
        public List<QAEconomyInput> Inputs = new List<QAEconomyInput>();
        public List<QAEconomyEventUse> Events = new List<QAEconomyEventUse>();
    }
}
#endif
