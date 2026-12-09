#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomySkipRunnerRecord
    {
        public string Status = "CREATED", Reason, FirstError, Workspace = "INCONCLUSIVE";
        public bool Started, Ended, Cancelled, TimedOut, CleanupAttempted, CleanupConfirmed, TokenCurrent = true;
        public int EntryInvocations, MoveNextCalls, NullYields, RejectedOwnerCloseCalls, DisposeAttempts, EndEntryAttempts;
        // These counters are not execution attestations. The pure runner only knows injected delegates.
        public int UnityRuns, PlayRuns, ProductionPreparationRuns, ActualSkipRuns, WholeGameQaRuns;
        public double ElapsedSeconds;
        public List<string> CleanupErrors = new List<string>(), Trace = new List<string>();
    }

    // Single-thread, cooperative runner. Construction and queries never invoke the entry delegate.
    // Only null may be yielded. No Unity objects, Coroutine, scheduler, sleep or production API is referenced here.
    public sealed class QAEconomySkipRunner : IDisposable
    {
        sealed class Resource { internal string Label; internal Action Release; }
        readonly object ownerToken;
        readonly IQAUiClock clock;
        readonly Func<bool> ownerIsCurrent;
        readonly Action invalidateOwner, releaseResources;
        readonly Func<IEnumerator> entry;
        readonly Func<IReadOnlyList<string>> endEntry;
        readonly double timeout;
        readonly List<Resource> resources = new List<Resource>();
        readonly QAEconomySkipRunnerRecord record = new QAEconomySkipRunnerRecord();
        IEnumerator enumerator;
        double beganAt, lastClock;
        bool busy, finishing, stopRequested, clockStarted, ownerInvalidationAttempted, invalidating;
        string requestedStatus, requestedReason;

        public QAEconomySkipRunner(object ownerToken, IQAUiClock clock, Func<bool> ownerIsCurrent,
            Action invalidateOwner, Func<IEnumerator> entry, Func<IReadOnlyList<string>> endEntry,
            Action releaseResources, double timeoutSeconds = 60)
        {
            this.ownerToken = ownerToken ?? throw new ArgumentNullException(nameof(ownerToken));
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            this.ownerIsCurrent = ownerIsCurrent ?? throw new ArgumentNullException(nameof(ownerIsCurrent));
            this.invalidateOwner = invalidateOwner ?? throw new ArgumentNullException(nameof(invalidateOwner));
            this.entry = entry ?? throw new ArgumentNullException(nameof(entry));
            this.endEntry = endEntry ?? throw new ArgumentNullException(nameof(endEntry));
            this.releaseResources = releaseResources ?? throw new ArgumentNullException(nameof(releaseResources));
            if (double.IsNaN(timeoutSeconds) || double.IsInfinity(timeoutSeconds) || timeoutSeconds <= 0 || timeoutSeconds > 60)
                throw new ArgumentOutOfRangeException(nameof(timeoutSeconds));
            timeout = timeoutSeconds;
        }
        public bool IsCurrent => record.TokenCurrent && !record.Ended && !stopRequested;
        public QAEconomySkipRunnerRecord Record => new QAEconomySkipRunnerRecord
        {
            Status = record.Status, Reason = record.Reason, FirstError = record.FirstError, Workspace = record.Workspace,
            Started = record.Started, Ended = record.Ended, Cancelled = record.Cancelled, TimedOut = record.TimedOut,
            CleanupAttempted = record.CleanupAttempted, CleanupConfirmed = record.CleanupConfirmed, TokenCurrent = record.TokenCurrent,
            EntryInvocations = record.EntryInvocations, MoveNextCalls = record.MoveNextCalls, NullYields = record.NullYields,
            RejectedOwnerCloseCalls = record.RejectedOwnerCloseCalls, DisposeAttempts = record.DisposeAttempts, EndEntryAttempts = record.EndEntryAttempts,
            UnityRuns = record.UnityRuns, PlayRuns = record.PlayRuns, ProductionPreparationRuns = record.ProductionPreparationRuns,
            ActualSkipRuns = record.ActualSkipRuns, WholeGameQaRuns = record.WholeGameQaRuns, ElapsedSeconds = record.ElapsedSeconds,
            CleanupErrors = new List<string>(record.CleanupErrors), Trace = new List<string>(record.Trace)
        };
        public void Own(string label, Action release)
        {
            if (!IsCurrent || string.IsNullOrWhiteSpace(label) || release == null) throw new InvalidOperationException("A current runner and explicit owned release are required.");
            resources.Add(new Resource { Label = label, Release = release });
        }
        public bool Start()
        {
            if (record.Started || record.Ended || busy || stopRequested) return false;
            busy = true;
            try
            {
                if (!CheckCurrentAndClock(true)) return false;
                record.Started = true; record.Status = "RUNNING";
                record.EntryInvocations++; record.Trace.Add("entry.invoke");
                // This call may mutate or throw before returning an enumerator. All cleanup is already installed.
                enumerator = entry();
                if (enumerator == null) throw new InvalidOperationException("Entry returned no enumerator.");
                record.Trace.Add("entry.returned");
                if (!stopRequested && !ownerIsCurrent()) RequestStop("OWNER_ENDED", "Owner ended during entry invocation.");
                return !stopRequested;
            }
            catch (Exception e) { Fail("Entry", e); return false; }
            finally { busy = false; FinishRequested(); }
        }
        public void Tick()
        {
            if (!record.Started || record.Ended || busy || stopRequested) return;
            busy = true;
            try
            {
                if (!CheckCurrentAndClock(false)) return;
                record.MoveNextCalls++; record.Trace.Add("enumerator.move");
                bool moved = enumerator.MoveNext();
                if (stopRequested) return;
                if (!CheckClock(false)) return;
                // A final collector signal may stop its memory owner inside MoveNext. A false return still means
                // this enumerator finished; cleanup is deferred until the stack has returned, never re-entered.
                if (!moved) { RequestStop("COMPLETED", "Injected enumerator completed."); return; }
                if (!ownerIsCurrent()) { RequestStop("OWNER_ENDED", "Owner ended during progress."); return; }
                object yielded = enumerator.Current;
                if (yielded != null) throw new NotSupportedException("Only null yield is supported; received " + yielded.GetType().FullName + ".");
                record.NullYields++;
                CheckCurrentAndClock(false);
            }
            catch (Exception e) { Fail("Progress", e); }
            finally { busy = false; FinishRequested(); }
        }
        public bool DeliverOwnedResponse(Func<bool> deliver)
        {
            if (deliver == null) throw new ArgumentNullException(nameof(deliver));
            if (!record.Started || record.Ended || busy || stopRequested) return false;
            busy = true;
            try
            {
                if (!CheckCurrentAndClock(false)) return false;
                bool delivered = deliver();
                if (!stopRequested) CheckCurrentAndClock(false);
                return delivered && !stopRequested;
            }
            catch (Exception e) { Fail("Owned response", e); return false; }
            finally { busy = false; FinishRequested(); }
        }
        public void Cancel(string reason = "Explicit cancellation")
        { if (record.Ended || finishing) return; record.Cancelled = true; RequestStop("CANCELLED", reason); FinishRequested(); }
        public bool OnOwnerWindowClosed(object expectedOwner)
        {
            if (!ReferenceEquals(expectedOwner, ownerToken)) { record.RejectedOwnerCloseCalls++; return false; }
            Cancel("Owning window closed"); return true;
        }
        public void Dispose() { if (!record.Ended) Cancel("Runner disposed"); }
        bool CheckCurrentAndClock(bool first)
        {
            if (!IsCurrent || !ownerIsCurrent()) { RequestStop("OWNER_ENDED", "Run owner is no longer current."); return false; }
            return CheckClock(first);
        }
        bool CheckClock(bool first)
        {
            double now = clock.Now;
            if (double.IsNaN(now) || double.IsInfinity(now) || (clockStarted && now < lastClock)) throw new InvalidOperationException("Injected monotonic clock is invalid or moved backwards.");
            if (first) { beganAt = now; clockStarted = true; }
            lastClock = now; record.ElapsedSeconds = now - beganAt;
            if (clockStarted && record.ElapsedSeconds >= timeout)
            { record.TimedOut = true; RequestStop("TIMED_OUT", "Injected deadline reached."); return false; }
            return true;
        }
        void Fail(string phase, Exception error)
        {
            if (record.FirstError == null) record.FirstError = phase + ": " + error.GetType().Name + ": " + error.Message;
            RequestStop("ERROR", record.FirstError);
        }
        void RequestStop(string status, string reason)
        {
            if (record.Ended || finishing) return;
            // Preserve the first operational failure; explicit cancellation already requested also stays terminal.
            if (!stopRequested) { requestedStatus = status; requestedReason = reason; }
            stopRequested = true; record.TokenCurrent = false;
            // The transport must see invalidation before returning to its next callback-delivery guard.
            // Resource disposal remains deferred when cancellation occurs inside entry/MoveNext/response.
            if (!ownerInvalidationAttempted)
            {
                ownerInvalidationAttempted = true; invalidating = true;
                try { Cleanup("owner.invalidate", invalidateOwner); } finally { invalidating = false; }
            }
        }
        void FinishRequested()
        {
            if (!stopRequested || busy || invalidating || finishing || record.Ended) return;
            finishing = true; record.CleanupAttempted = true; record.TokenCurrent = false;
            var captured = enumerator; enumerator = null;
            if (captured is IDisposable disposable)
            { record.DisposeAttempts++; Cleanup("enumerator.dispose", disposable.Dispose); }
            record.EndEntryAttempts++;
            Cleanup("entry.end", () =>
            {
                var errors = endEntry();
                if (errors == null) throw new InvalidOperationException("End entry returned no cleanup result.");
                foreach (var error in errors) if (!string.IsNullOrWhiteSpace(error)) record.CleanupErrors.Add("entry.end: " + error);
            });
            Cleanup("resources.release", releaseResources);
            for (int i = resources.Count - 1; i >= 0; i--)
            { var item = resources[i]; Cleanup(item.Label, item.Release); item.Release = null; }
            resources.Clear();
            record.CleanupConfirmed = record.CleanupErrors.Count == 0;
            record.Status = record.CleanupConfirmed ? requestedStatus : "CLEANUP_FAILED";
            record.Reason = requestedReason; record.Ended = true; finishing = false;
        }
        void Cleanup(string label, Action release)
        {
            record.Trace.Add(label);
            try { release(); }
            catch (Exception e) { record.CleanupErrors.Add(label + ": " + e.GetType().Name + ": " + e.Message); }
        }
    }
}
#endif
