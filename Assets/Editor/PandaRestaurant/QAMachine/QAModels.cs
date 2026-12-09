#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    public enum QAEnvironment { Isolated, Stage1MemoryPlay }
    [Flags] public enum QAMode { Normal = 1, Boundary = 2, Random = 4, Combined = 8 }
    public enum QAStatus { PASS, FAIL, SUSPECTED, BLOCKED, INCONCLUSIVE, NOT_RUN }

    public sealed class QAScenarioDefinition
    {
        public string Id, GroupId, GroupName, Name, Description, SupportReason, IterationUnit, AdapterKey;
        public QAEnvironment Environment;
        public int MaxIterations = 10000;
        public QAMode SupportedModes = QAMode.Normal;
        public bool IsSupported => !string.IsNullOrEmpty(AdapterKey);
    }

    [Serializable] public sealed class QASelection
    {
        public string ScenarioId;
        public int Iterations = 100;
    }

    [Serializable] public sealed class QARunSettings
    {
        public QAEnvironment Environment;
        public QAMode Mode = QAMode.Normal;
        public int BaseSeed = 20261202;
        public double MaxSeconds = 300;
        public bool StopOnIssue;
        public int MaxIssues = 100;
        public int MaxMemoryGrowthMB = 256;
        public double MaxStepMilliseconds = 1000;
        public List<QASelection> Selections = new List<QASelection>();
        // A replay preserves the original one-based iteration, including its derived seed.
        public int ReplayIteration;
    }

    [Serializable] public sealed class QAActionRecord
    {
        public int Order;
        public string Action, Input, Expected, Actual;
    }

    public sealed class QAIterationContext
    {
        public string ScenarioId;
        public int BaseSeed, Seed, Iteration;
        public QAMode Mode;
        public Random Random;
        public QAStatus Status = QAStatus.PASS;
        public string Summary = "명시된 불변식 충족", Severity = "P1", Expected, Actual, StackTrace, Components;
        public int PurchaseRequests, AcquisitionCount;
        public bool ExistingFixtureOwnsLogs;
        public readonly List<QAActionRecord> Actions = new List<QAActionRecord>();

        public void Record(string action, string input, string expected, string actual)
        {
            if (Actions.Count >= 200) return;
            Actions.Add(new QAActionRecord { Order = Actions.Count + 1, Action = action, Input = input, Expected = expected, Actual = actual });
        }
        public void Check(bool condition, string invariant, string expected, string actual, string severity = "P1")
        {
            Record(invariant, "invariant", expected, actual);
            if (!condition)
            {
                if (Status != QAStatus.FAIL) { Summary = invariant; Expected = expected; Actual = actual; Severity = severity; }
                Status = QAStatus.FAIL;
            }
        }
        public void Mark(QAStatus status, string summary, string severity = "P1")
        {
            if (Status == QAStatus.FAIL && status != QAStatus.FAIL) return;
            if (status == QAStatus.PASS && Status != QAStatus.PASS) return;
            Status = status; Summary = summary; Severity = severity;
        }
    }

    public static class QASeed
    {
        public static int Derive(int baseSeed, string scenarioId, int iteration)
        {
            unchecked
            {
                uint hash = 2166136261;
                foreach (char c in scenarioId ?? "") { hash ^= c; hash *= 16777619; }
                hash ^= (uint)baseSeed; hash *= 16777619;
                hash ^= (uint)iteration; hash *= 16777619;
                return (int)(hash & 0x7fffffff);
            }
        }
    }

    [Serializable] public sealed class QAIterationResult
    {
        public string ScenarioId, Status, Summary, Expected, Actual;
        public int BaseSeed, Seed, Iteration, PurchaseRequests, AcquisitionCount;
        public double Milliseconds;
        public List<QAActionRecord> Actions;
    }

    [Serializable] public sealed class QAIssue
    {
        public string Id, ScenarioId, Severity, Summary, Status, StackTrace, Expected, Actual, Components;
        public string Fingerprint, EvidencePath, Environment, Mode;
        public int Occurrences, BaseSeed, FirstSeed, FirstIteration;
        public bool Replayable;
        public string ReplayReason;
        public QARunSettings ReplaySettings;
        public List<QAActionRecord> Actions = new List<QAActionRecord>();
    }

    [Serializable] public sealed class QAScenarioResult
    {
        public string ScenarioId, Name, GroupName, Environment, Unit, Support, Detail;
        public int Requested, Completed, Pass, Fail, Suspected, Blocked, Inconclusive, NotRun;
        public int PurchaseRequests, AcquisitionCount;
        // Null means this version did not collect the counter. Completed retains its
        // original meaning: iterations closed, including interrupted iterations.
        public int? Started, BlockedBeforeStart, Interrupted;
        public string Status => Requested == 0 ? "NOT RUN" : Fail > 0 ? "FAIL" : Suspected > 0 ? "SUSPECTED"
            : Blocked > 0 ? "BLOCKED" : Inconclusive > 0 ? "INCONCLUSIVE"
            : NotRun > 0 || Completed < Requested ? "NOT RUN" : Pass == Requested ? "PASS" : "INCONCLUSIVE";
    }

    [Serializable] public sealed class QARunReport
    {
        public int? FormatVersion;
        public string Phase, TimeZoneId;
        public QARunSettings FixedPlan;
        public QASourceIdentity SourceIdentity;
        public QAStartStateMetadata StartState;
        public QARunSummary Presentation;
        // Optional provenance and derived cross-module view. Missing legacy values stay unknown.
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string RequestSource;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public QARunConnection Connection;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public Newtonsoft.Json.Linq.JObject UiExecution;
        // Optional domain metadata. Economy input validation never contributes to
        // game scenario/iteration counts; older reports simply omit this field.
        public QAEconomyReportMetadata EconomyInput;
        public QAEconomyModelReportMetadata EconomyModel;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public QAEconomyComparisonResult EconomyComparison;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public QAEconomyObservationReportMetadata EconomyObservation;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public Newtonsoft.Json.Linq.JObject EconomyExecution;
        public string RunId, State, StartedUtc, FinishedUtc, StopReason, ReportDirectory;
        public string UnityVersion, OperatingSystem, SourceBaseline, WorkspaceResult;
        public string CoverageLimit = "연결된 검사와 명시된 불변식만 검증합니다. PASS는 전체 게임 무결함을 의미하지 않습니다. MODE A는 화면 애니메이션/실제 PlayerLoop 검증이 아닙니다. MODE B 물리/프레임 타이밍은 완전 결정적이지 않습니다.";
        public QARunSettings Settings;
        public bool IsSelfTest;
        public List<QAScenarioResult> Results = new List<QAScenarioResult>();
        public List<QAIssue> Issues = new List<QAIssue>();
        public List<string> Notes = new List<string>();
        public int Planned => Results.Sum(r => r.Requested);
        public int Completed => Results.Sum(r => r.Completed);
        public int Pass => Results.Sum(r => r.Pass);
        public int Fail => Results.Sum(r => r.Fail);
        public int Suspected => Results.Sum(r => r.Suspected);
        public int Blocked => Results.Sum(r => r.Blocked);
        public int Inconclusive => Results.Sum(r => r.Inconclusive);
        public int NotRun => Results.Sum(r => r.NotRun);
    }

    [Serializable] public sealed class QASourceIdentity
    {
        public string Scope, Value, Algorithm, Limit;
        public List<string> Files = new List<string>();
    }

    [Serializable] public sealed class QAStartStateMetadata
    {
        public string CollectionStatus, Source, Reason;
    }

    [Serializable] public sealed class QAEconomyReportMetadata
    {
        public string Domain = "ECONOMY_INPUT_VALIDATION";
        public string SnapshotId, SourceFingerprint, SnapshotContentHash, ScenarioId, ScenarioRevisionId;
        public string ScenarioName, ScenarioState, ScenarioApproval, ScenarioContentHash, Readiness, Scope;
        public int SourceCount, InputCount, MissingCount, ConflictCount, UnapprovedCount;
        public int StructuralCount, EvidenceCount, ApprovalCount;
        public int GameFeatureCount; // Always zero: input records are not game connections.
        public bool HistoricalSelection;
        public List<QAEconomyReportSource> Sources = new List<QAEconomyReportSource>();
        public List<QAEconomyReportFinding> Findings = new List<QAEconomyReportFinding>();
    }

    [Serializable] public sealed class QAEconomyReportSource
    {
        public string Path, Sha256, AfterSha256, PriorSha256, Status;
    }

    [Serializable] public sealed class QAEconomyReportFinding
    {
        public string Code, Kind, Field, InputId, Reason, Source;
        public bool BlocksCalculation;
    }
}
#endif
