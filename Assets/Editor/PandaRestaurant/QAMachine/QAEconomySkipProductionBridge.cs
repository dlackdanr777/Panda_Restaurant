#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Muks.BackEnd;
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomySkipProductionPoint
    { public string Kind, CapturedUtc; public QAEconomySkipObservationFrame Frame; }
    [Serializable] public sealed class QAEconomySkipRequestLink
    { public string ProductionRequestId, CollectorRequestId, Kind; public long ProductionSequence, CollectorSequence; }
    [Serializable] public sealed class QAEconomySkipProductionRecord
    {
        public string RunId, ProfileId, SourceFingerprint, Acquisition = "ISOLATED_PRODUCTION_CALL", Workspace = "INCONCLUSIVE";
        public string SceneScope = "Owned inactive object; Stage1 source state. No screen/touch/scene observation is implied.";
        public int OwnedObjectConstructions, RestoreInvocations, PreparationPolls, ActualSkipInvocations;
        public int BlockingRequests, CancelledRequests, UnresolvedMemoryWrites;
        public string LastCoordinatorState, LastCoordinatorError;
        public bool? LastCoordinatorHasPendingAutosave;
        public bool CoordinatorSettledAtFinalPoll;
        public bool ProductionCompletionConfirmed;
        public bool LifecycleCompletionConfirmed;
        public QAEconomySaveContentSummary SaveContent;
        public QAEconomyProductionActualCounts ActualCounts;
        public List<string> StageApplications = new List<string>();
        public QAEconomyOwnedDisposalRecord Disposal;
        public QAEconomySkipRunnerRecord Runner;
        public QAEconomySkipCollectedRecord Collector;
        public List<QAEconomySkipProductionPoint> Points = new List<QAEconomySkipProductionPoint>();
        public List<QAEconomySkipRequestLink> RequestLinks = new List<QAEconomySkipRequestLink>();
        public List<QAEconomyProductionMemoryRequest> ProductionRequests = new List<QAEconomyProductionMemoryRequest>();
    }

    // Explicit entry only. Nothing registers this factory with reload, a window, or readiness checks.
    public sealed class QAEconomySkipProductionBridge : IDisposable
    {
        readonly object windowOwner;
        readonly QAEconomyObservationMemorySession observations;
        readonly QAEconomyProductionMemoryKernel kernel;
        readonly QAEconomyProductionMemoryBundle bundle;
        readonly QAEconomySkipCollector collector;
        readonly QAEconomySkipRunner runner;
        readonly QAEconomySkipProductionRecord record;
        readonly QAEconomySkipExpectation expectedContent;
        GameObject ownedObject;
        FirstTutorial tutorial;
        bool responseBusy;

        public static QAEconomySkipProductionBridge CreateOwnedForExplicitObservation(object windowOwner,
            QAEconomyObservationMemoryContract contract, QAEconomySkipExpectation expected, IQAUiClock clock)
            => new QAEconomySkipProductionBridge(windowOwner, contract, expected, clock);

        QAEconomySkipProductionBridge(object windowOwner, QAEconomyObservationMemoryContract contract,
            QAEconomySkipExpectation expected, IQAUiClock clock)
        {
            this.windowOwner = windowOwner ?? throw new ArgumentNullException(nameof(windowOwner));
            expectedContent = QAEconomyObservationMemory.Copy(expected);
            // These objects are pure containers. Backend, Stage, Food and Unity object construction is deferred to Start.
            observations = new QAEconomyObservationMemorySession(contract, new QAEconomyObservationMemoryStore());
            if (!observations.IsCurrent) throw new InvalidOperationException("Owned observation profile could not be created.");
            try
            {
                kernel = new QAEconomyProductionMemoryKernel(contract, observations);
                bundle = new QAEconomyProductionMemoryBundle(kernel);
                collector = new QAEconomySkipCollector(observations, expected, QAEconomySkipCollector.Isolated, clock);
                if (collector.Record.Issues.Count != 0 || collector.Record.MissingFields.Count != 0)
                    throw new InvalidOperationException("Independent expected/source contract is not ready.");
                record = new QAEconomySkipProductionRecord { RunId = kernel.RunId, ProfileId = kernel.ProfileId, SourceFingerprint = kernel.SourceFingerprint };
                kernel.DescribeExpectedContent = ExpectedContent;
                runner = new QAEconomySkipRunner(kernel.OwnerToken, clock, () => kernel.IsCurrent && observations.IsCurrent,
                    () => kernel.Invalidate("Production runner ending"), EnterProduction,
                    () => tutorial == null ? new string[0] : tutorial.EndEditorSkip(kernel.OwnerToken), () => { });
                runner.Own("observation-owner.release", () =>
                {
                    observations.Stop("Production runner released");
                    if (!observations.CleanupConfirmed) throw new InvalidOperationException(string.Join("; ", observations.CleanupErrors));
                });
                runner.Own("production-memory.release", () =>
                {
                    bundle.Dispose();
                    if (bundle.CleanupErrors.Count != 0) throw new InvalidOperationException(string.Join("; ", bundle.CleanupErrors));
                });
                kernel.RequestQueued += OnRequest;
                kernel.ResponseDelivered += OnResponse;
            }
            catch (Exception primary)
            {
                // There are no Unity objects yet. Every pure construction failure still closes its owned store.
                var errors = new List<string>();
                try { kernel?.Invalidate("Bridge construction failed"); } catch (Exception e) { errors.Add("invalidate: " + e.Message); }
                try { bundle?.Dispose(); if (bundle != null) errors.AddRange(bundle.CleanupErrors); } catch (Exception e) { errors.Add("memory: " + e.Message); }
                try { observations.Stop("Bridge construction failed"); errors.AddRange(observations.CleanupErrors); } catch (Exception e) { errors.Add("observation: " + e.Message); }
                if (errors.Count != 0) primary.Data["BridgeConstructionCleanupErrors"] = errors.ToArray();
                throw;
            }
        }
        public bool OwnsWindow(object owner) => ReferenceEquals(windowOwner, owner);
        public bool OnOwnerWindowClosed(object owner)
        { if (!OwnsWindow(owner)) return false; runner.OnOwnerWindowClosed(kernel.OwnerToken); return true; }
        public bool Start() => runner.Start();
        public void Tick() { if (responseBusy) return; runner.Tick(); }
        public void Cancel(string reason = "Explicit production observation cancellation") => runner.Cancel(reason);
        public void Dispose() => runner.Dispose();
        public QAEconomySkipRunnerRecord RunnerRecord => runner.Record;
        public QAEconomySkipCollectedRecord CollectorRecord => collector.Record;
        public QAEconomySkipProductionRecord Record
        {
            get
            {
                var copy = QAEconomyObservationMemory.Copy(record);
                copy.Runner = runner.Record; copy.Collector = collector.Record; copy.ProductionRequests = kernel.Requests();
                copy.Disposal = bundle.DisposalRecord;
                copy.BlockingRequests = copy.ProductionRequests.Count(x => x.Status == "Pending" || x.CallbackRunning);
                copy.CancelledRequests = copy.ProductionRequests.Count(x => x.Status == "Cancelled");
                copy.UnresolvedMemoryWrites = copy.ProductionRequests.Count(x => x.Status != "Success" || !x.CallbackCompleted
                    || x.CallbackRunning || !string.IsNullOrEmpty(x.Error));
                copy.SaveContent = QAEconomySaveContent.Summarize(copy.ProductionRequests.Select(x => x.Content));
                copy.ActualCounts = new QAEconomyProductionActualCounts
                {
                    Profiles = 1, OwnedObjects = copy.OwnedObjectConstructions, RestoreCalls = copy.RestoreInvocations,
                    StageApplications = copy.StageApplications.Count(x => x.EndsWith(":Succeeded", StringComparison.Ordinal)),
                    PreparationRequests = copy.ProductionRequests.Count(x => x.Kind == "Preparation"),
                    ActualSkipInvocations = copy.ActualSkipInvocations, SaveRequests = copy.ProductionRequests.Count,
                    SaveSuccessResponses = copy.ProductionRequests.Count(x => x.Status == "Success"),
                    CompletedCallbacks = copy.ProductionRequests.Count(x => x.CallbackCompleted),
                    Disposals = copy.Runner.DisposeAttempts, PlayRuns = 0
                };
                copy.LifecycleCompletionConfirmed = copy.Runner.Status == "COMPLETED" && copy.Runner.CleanupConfirmed
                    && copy.Collector.SignalsComplete && copy.Collector.ComparisonStatus == "MATCH"
                    && copy.ProductionRequests.Where(x => x.Kind == "Completion").Any()
                    && copy.UnresolvedMemoryWrites == 0 && copy.CoordinatorSettledAtFinalPoll
                    && copy.Disposal.Status == "DISPOSED" && copy.Disposal.After.Disposed
                    && !copy.Disposal.After.RegisteredInstance;
                copy.ProductionCompletionConfirmed = copy.LifecycleCompletionConfirmed && copy.SaveContent.State == "PASS";
                return copy;
            }
        }
        QAEconomySaveContentInput ExpectedContent(QAEconomyProductionMemoryRequest request)
        {
            // Phase is selected by the bridge's actual invocation event, never the received payload.
            string phase = request.Kind == "Completion" || (request.Kind == "Autosave" && record.ActualSkipInvocations > 0)
                ? "Completed" : "BeforeSkip";
            var f = expectedContent.Frames.Single(x => x.Signal == phase).Frame;
            var values = new JObject();
            if (request.Table == "Stage1Data")
            {
                var placements = new JObject();
                foreach (var staff in f.Staff)
                {
                    if (!(placements[staff.Floor] is JObject floor)) placements[staff.Floor] = floor = new JObject();
                    if (floor[staff.Role] != null) throw new InvalidOperationException("Independent placement expectation is ambiguous.");
                    floor[staff.Role] = staff.Id;
                }
                values["EquipStaffDataDic"] = placements;
            }
            else if (request.Table == "GameData")
            {
                values["Money"] = ExactInteger(f.Gold); values["TotalAddMoney"] = ExactInteger(f.TotalAddMoney);
                values["DailyAddMoney"] = ExactInteger(f.DailyAddMoney); values["WeeklyAddMoney"] = ExactInteger(f.WeeklyAddMoney);
                if (!f.IsFirstTutorialClear.HasValue || !f.FirstTutorialStartRewardGranted.HasValue || f.Recipes == null || f.Staff == null)
                    throw new InvalidOperationException("Independent content expectation is incomplete.");
                values["IsFirstTutorialClear"] = f.IsFirstTutorialClear.Value;
                values["FirstTutorialStartRewardGranted"] = f.FirstTutorialStartRewardGranted.Value;
                values["GiveRecipeList"] = new JArray(f.Recipes.Select(x => new JObject { ["Id"] = x.Id, ["Level"] = x.Level }));
                values["Staff"] = new JArray(f.Staff.Select(x => new JObject { ["Id"] = x.Id, ["Level"] = x.Level }));
            }
            return new QAEconomySaveContentInput { ExpectedPhase = phase,
                ExpectedSource = expectedContent.Id + " / " + expectedContent.SourceFingerprint,
                ExpectedJson = values.ToString(Formatting.None) };
        }
        static long ExactInteger(decimal? value)
        {
            if (!value.HasValue || decimal.Truncate(value.Value) != value.Value)
                throw new InvalidOperationException("Independent currency expectation is missing or non-integral.");
            return checked((long)value.Value);
        }
        // A successful memory response is an explicit action; Tick never infers or auto-approves a save.
        public bool ReplyNext(bool success)
        {
            if (!runner.IsCurrent || !runner.Record.Started || responseBusy) return false;
            responseBusy = true;
            try { return runner.DeliverOwnedResponse(() =>
            { using (kernel.Scope.EnterLease(kernel.OwnerToken, "production-response")) return bundle.ReplyNext(success); }); }
            finally { responseBusy = false; }
        }
        IEnumerator EnterProduction()
        {
            using (kernel.Scope.EnterLease(kernel.OwnerToken, "production-entry")) return EnterProductionCore();
        }
        IEnumerator EnterProductionCore()
        {
            // Entry is deliberately not an iterator: all failures before return are handled by the pure runner.
            bundle.CreateOwnedBackend();
            ownedObject = new GameObject("QA-05F-owned-FirstTutorial-" + kernel.RunId);
            runner.Own("inactive-tutorial-object.destroy", () =>
            {
                if (ownedObject != null) UnityEngine.Object.DestroyImmediate(ownedObject);
                ownedObject = null; tutorial = null;
            });
            ownedObject.SetActive(false); // Must precede AddComponent. enabled=false alone does not defer Awake.
            ownedObject.hideFlags = HideFlags.HideAndDontSave;
            tutorial = ownedObject.AddComponent<FirstTutorial>();
            tutorial.BindEditorSkip(kernel.OwnerToken, new FirstTutorial.EditorSkipContext
            {
                Backend = bundle.Backend, State = bundle.State, StageTransport = bundle.TutorialStageTransport,
                GameTransport = bundle.GameTransport, StageLoadTransport = bundle.StageTransport,
                Recipes = bundle.Recipes, FindFood = bundle.FindFood, InventoryReserved = bundle.InventoryReserved,
                IsCurrent = () => runner.IsCurrent && kernel.IsCurrent && observations.IsCurrent,
                RecipeChanged = bundle.RecipeChanged, Release = ReleaseBindings, Observe = ObserveProduction
            });
            record.OwnedObjectConstructions++;
            CapturePoint("NewStateBeforeRestore", null);
            record.RestoreInvocations++; bundle.RestoreOwnedNewState();
            record.StageApplications = bundle.Backend.StageMigrationCollection.Applications
                .Select(x => x.Stage + ":" + x.Status + (string.IsNullOrEmpty(x.Error) ? "" : ":" + x.Error)).ToList();
            return new OwnedEnumerator(ProgressProduction(), kernel.Scope, kernel.OwnerToken);
        }
        sealed class OwnedEnumerator : IEnumerator, IDisposable
        {
            readonly IEnumerator inner;
            readonly GameDataSaveCoordinator.EditorMemoryScope scope;
            readonly object token;
            bool ended;
            internal OwnedEnumerator(IEnumerator inner, GameDataSaveCoordinator.EditorMemoryScope scope, object token)
            { this.inner = inner; this.scope = scope; this.token = token; }
            public bool MoveNext()
            {
                if (ended) return false;
                using (scope.EnterLease(token, "production-MoveNext")) return inner.MoveNext();
            }
            public object Current { get { using (scope.EnterLease(token, "production-Current")) return inner.Current; } }
            public void Reset() => throw new NotSupportedException();
            public void Dispose() { if (ended) return; ended = true; (inner as IDisposable)?.Dispose(); }
        }
        IEnumerator ProgressProduction()
        {
            FirstTutorialExecution preparation = null;
            while (kernel.IsCurrent)
            {
                CheckProductionResponses();
                record.PreparationPolls++;
                bundle.Backend.TryPrepareFirstTutorial(out preparation, out FirstTutorialPreparationStatus status, out string error);
                if (status == FirstTutorialPreparationStatus.Blocked || status == FirstTutorialPreparationStatus.AlreadyCompleted)
                    throw new InvalidOperationException("Selected new preparation cannot progress: " + status + " / " + error);
                if (status == FirstTutorialPreparationStatus.Ready && preparation != null && preparation.IsCurrent && preparation.IsPrepared) break;
                yield return null;
            }
            if (!kernel.IsCurrent || preparation == null || !preparation.IsPrepared) throw new InvalidOperationException("Preparation owner ended before confirmed preparation.");
            CapturePoint("PreparationConfirmedBeforeSkip", preparation);
            IEnumerator completion = null;
            try
            {
                record.ActualSkipInvocations++;
                completion = tutorial.RunEditorSkip(kernel.OwnerToken); // Immediate claim/recipe side effects occur here.
                if (completion == null) throw new InvalidOperationException("Production Skip returned no completion enumerator.");
                while (kernel.IsCurrent)
                {
                    CheckProductionResponses();
                    // ConfirmGameData also queues a normal autosave. Wait for every explicit memory response
                    // before polling the completion iterator, whose final signal stops the observation owner.
                    // No successful response is inferred here; the caller must invoke ReplyNext explicitly.
                    if (kernel.Requests().Any(x => x.Status == "Pending" || x.CallbackRunning))
                    { yield return null; continue; }
                    CheckSettledCoordinator();
                    if (!completion.MoveNext()) { record.CoordinatorSettledAtFinalPoll = true; break; }
                    yield return completion.Current; // The outer runner rejects every value except null.
                }
                if (!collector.Record.SignalsComplete) throw new InvalidOperationException("Production completion ended without the required observed sequence.");
                CheckProductionResponses();
            }
            finally { (completion as IDisposable)?.Dispose(); }
        }
        void CapturePoint(string kind, FirstTutorialExecution operation)
        {
            var f = bundle.CaptureFrame(kind, tutorial != null && tutorial.EditorTutorialStarted, operation);
            record.Points.Add(new QAEconomySkipProductionPoint { Kind = kind, CapturedUtc = f.CapturedUtc, Frame = f });
        }
        void ObserveProduction(string point, FirstTutorialExecution operation)
        {
            if (!runner.IsCurrent || !kernel.IsCurrent || !observations.IsCurrent) throw new InvalidOperationException("Observation owner ended.");
            var f = bundle.CaptureFrame(QAEconomySkipCollector.PointFor(point), tutorial.EditorTutorialStarted, operation);
            if (!observations.ApplyRuntimeSnapshot(observations.RunId, observations.ProfileId, f)) throw new InvalidOperationException("Owned observed snapshot was rejected.");
            var signal = NewSignal(point, f);
            if (point == "Completed")
            {
                var link = record.RequestLinks.SingleOrDefault(x => x.Kind == "Completion");
                if (link == null) throw new InvalidOperationException("Completion has no observed owned memory request.");
                signal.RequestId = link.CollectorRequestId; signal.SaveOrder = link.CollectorSequence;
                signal.CompletionCount = operation?.CompletionCount; signal.Skipped = operation?.Skipped;
            }
            if (!collector.Receive(signal)) throw new InvalidOperationException("Production observation was rejected: " + point);
            record.Points.Add(new QAEconomySkipProductionPoint { Kind = point, CapturedUtc = f.CapturedUtc, Frame = f });
        }
        QAEconomySkipSignal NewSignal(string kind, QAEconomySkipObservationFrame frame) => new QAEconomySkipSignal
        {
            RunId = observations.RunId, ProfileId = observations.ProfileId, SourceFingerprint = observations.SourceFingerprint,
            Kind = kind, Order = collector.Record.AcceptedSignals + 1, CapturedUtc = frame?.CapturedUtc ?? DateTime.UtcNow.ToString("o"), Frame = frame
        };
        void OnRequest(QAEconomyProductionMemoryRequest request)
        {
            if (request.Kind != "Completion") return;
            if (request.RunId != kernel.RunId || request.ProfileId != kernel.ProfileId || record.RequestLinks.Any(x => x.Kind == "Completion"))
                throw new InvalidOperationException("A single exact owned completion request is required.");
            var f = bundle.FrameFromRequest(request, QAEconomySkipCollector.PointFor("CompletionSaveRequested"));
            string mirror = observations.Store.Request(observations, f, "Completion", response =>
            {
                var signal = NewSignal("CompletionSaveResponse", null);
                signal.RequestId = response.RequestId; signal.SaveOrder = response.Sequence;
                signal.ResponseSequence = response.ResponseSequence; signal.SaveDisposition = response.Disposition;
                if (!collector.Receive(signal)) throw new InvalidOperationException("Owned completion memory response was rejected.");
            });
            var mirrored = observations.Store.Requests().Single(x => x.RequestId == mirror);
            record.RequestLinks.Add(new QAEconomySkipRequestLink { Kind = request.Kind, ProductionRequestId = request.RequestId,
                ProductionSequence = request.Sequence, CollectorRequestId = mirror, CollectorSequence = mirrored.Sequence });
            var requested = NewSignal("CompletionSaveRequested", f); requested.RequestId = mirror; requested.SaveOrder = mirrored.Sequence;
            if (!collector.Receive(requested)) throw new InvalidOperationException("Owned completion request was rejected.");
        }
        void OnResponse(QAEconomyProductionMemoryRequest request)
        {
            if (request.Kind != "Completion") return;
            var link = record.RequestLinks.SingleOrDefault(x => x.ProductionRequestId == request.RequestId && x.ProductionSequence == request.Sequence);
            if (link == null || request.RunId != kernel.RunId || request.ProfileId != kernel.ProfileId)
                throw new InvalidOperationException("The completion response is not this owner's recorded request.");
            if (!observations.Store.Complete(link.CollectorRequestId, request.Status == "Success", "Owned production memory receipt: " + request.RequestId))
                throw new InvalidOperationException("Completion response mirror was not delivered; production callback must stop.");
        }
        void CheckProductionResponses()
        {
            var bad = kernel.Requests().FirstOrDefault(x => x.Status == "Failure" || x.Status == "Cancelled" || !string.IsNullOrEmpty(x.Error)
                || ((x.Status == "Success") && !x.CallbackRunning && !x.CallbackCompleted));
            if (bad != null) throw new InvalidOperationException("Owned memory response failed: " + bad.Kind + " / " + bad.RequestId + " / " + bad.Error);
        }
        void CheckSettledCoordinator()
        {
            // These are source getter reads only. Callback delivery alone cannot attest an internally accepted save.
            var coordinator = bundle.Backend.CurrentGameDataSaveCoordinator;
            record.LastCoordinatorState = coordinator?.State.ToString();
            record.LastCoordinatorError = coordinator?.LastError;
            record.LastCoordinatorHasPendingAutosave = coordinator?.HasPendingAutosave;
            if (coordinator == null || coordinator.State != GameDataSaveCoordinatorState.Idle
                || coordinator.HasPendingAutosave || !string.IsNullOrEmpty(coordinator.LastError))
                throw new InvalidOperationException("Production save coordinator is not settled before completion polling: "
                    + (record.LastCoordinatorState ?? "<missing>") + " / " + record.LastCoordinatorError);
        }
        void ReleaseBindings()
        { kernel.RequestQueued -= OnRequest; kernel.ResponseDelivered -= OnResponse; }
    }
}
#endif
