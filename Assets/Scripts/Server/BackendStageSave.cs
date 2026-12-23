using System;
using System.Collections.Generic;
using BackEnd;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Muks.BackEnd
{
    public enum StageSaveStatus { Pending, Succeeded, Failed, Held, Superseded, Indeterminate }

    // A Stage request receipt, not a global dirty flag. Success confirms only its
    // transmitted fields; an omitted waiting queue remains protected/unvalidated.
    public sealed class StageSaveRequest
    {
        private StageSaveStatus _status = StageSaveStatus.Pending;
        internal Func<bool> Current;
        internal Action Start;
        internal Action CheckTimeout;
        internal Action<StageSaveRequest> Completed;
        internal GameDataRestoreQuery Query;
        internal bool Finished;
        internal bool Started, WriteStarted;
        internal bool Indeterminate;
        public StageSaveStatus Status => !Finished && Current != null && !Current() ? StageSaveStatus.Superseded : _status;
        public string Reason { get; internal set; }
        public bool WaitingQueuePreserved { get; internal set; }
        public string TransmittedJson { get; internal set; }
        public Func<StageSaveRequest> Retry { get; internal set; }
        internal void Finish(StageSaveStatus status, string reason)
        { if (Finished) return; Finished = true; _status = status; Reason = reason; Completed?.Invoke(this); }
        internal void MarkIndeterminate(string reason)
        {
            if (Finished || Indeterminate) return;
            Indeterminate = true; _status = StageSaveStatus.Indeterminate; Reason = reason;
            Debug.LogWarning("[BackendManager] Stage update result is unknown; subsequent writes to the row are blocked.");
            // This notification is followed by a separate completion only if the
            // original request later returns a confirmed success.
            if (Current == null || Current()) Completed?.Invoke(this);
        }
        internal static StageSaveRequest Held(string reason, Action<StageSaveRequest> completed = null)
        { var request = new StageSaveRequest { Completed = completed }; request.Finish(StageSaveStatus.Held, reason); return request; }
    }

    // Thin extension of the existing Stage GET boundary. No Insert and no global
    // GameData transaction framework: only ordinary existing-Stage partial updates.
    public interface IStageDataWriteTransport
    {
        void ReadForSave(EStage stage, string account, Func<bool> current, bool asynchronous, Action<BackendReturnObject> reply);
        void Update(EStage stage, string account, string row, Func<Param> latestValues,
            Func<bool> current, bool asynchronous, Action<BackendReturnObject> reply);
    }

    public partial class BackendManager
    {
        private sealed class StageDestination
        { internal GameDataRestoreQuery Query; internal StageInfo Source; internal string Row; }
        private sealed class StageSaveQueue
        {
            internal string Account;
            internal EStage Stage;
            internal readonly Queue<StageSaveRequest> Requests = new Queue<StageSaveRequest>();
            internal bool Completing;
        }
        private readonly Dictionary<EStage, StageDestination> _stageSaveDestinations = new Dictionary<EStage, StageDestination>();
        private static readonly Dictionary<string, StageSaveQueue> LiveStageSaveQueues = new Dictionary<string, StageSaveQueue>();
        private readonly Dictionary<string, StageSaveQueue> _offlineStageSaveQueues = new Dictionary<string, StageSaveQueue>();
        private Dictionary<string, StageSaveQueue> StageSaveQueues => IsOfflineOwner ? _offlineStageSaveQueues : LiveStageSaveQueues;
#if PANDA_QA_PLAYER && !UNITY_EDITOR
        // An observation, not a lock. Recheck inside the owner-thread capture.
        internal bool QaStageSaveQueuesIdle
        {
            get
            {
                if (!IsOfflineOwner || !QaOwnerPublished || _destroyCleanupDone) return false;
                foreach (var gate in _offlineStageSaveQueues.Values)
                    if (gate.Completing || gate.Requests.Count != 0) return false;
                return true;
            }
        }
#endif
        private const double StageResponseTimeoutSeconds = 30;
        private Func<double> _stageMonotonicSeconds = () => (double)System.Diagnostics.Stopwatch.GetTimestamp() / System.Diagnostics.Stopwatch.Frequency;
        private Func<double> _stageWallSeconds = () => (double)DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond;
        private readonly List<StageSaveRequest> _stageTimeoutHeads = new List<StageSaveRequest>();
        private bool _pollingStageTimeouts;

#if UNITY_EDITOR
        public void SetEditorStageSaveClocks(Func<double> monotonic, Func<double> wall)
        {
            if (!IsOfflineOwner || monotonic == null || wall == null)
                throw new InvalidOperationException("An offline owner and explicit Stage clocks are required.");
            foreach (var gate in StageSaveQueues.Values)
                if (gate.Requests.Count != 0) throw new InvalidOperationException("Stage requests are already pending.");
            _stageMonotonicSeconds = monotonic;
            _stageWallSeconds = wall;
        }

        public void PollEditorStageSaveTimeouts()
        {
            if (!IsOfflineOwner) throw new InvalidOperationException("Only an offline owner can poll Stage test clocks.");
            PollStageSaveTimeouts();
        }
#endif

        private void PollStageSaveTimeouts()
        {
            if (_pollingStageTimeouts) return;
            _pollingStageTimeouts = true;
            try
            {
                foreach (var gate in StageSaveQueues.Values)
                    if (gate.Requests.Count != 0 && gate.Requests.Peek().CheckTimeout != null)
                        _stageTimeoutHeads.Add(gate.Requests.Peek());
                foreach (var head in _stageTimeoutHeads) head.CheckTimeout?.Invoke();
            }
            finally { _stageTimeoutHeads.Clear(); _pollingStageTimeouts = false; }
        }

        internal void BindStageSaveDestination(EStage stage, StageInfo source, BackendReturnObject response)
        {
            var query = GameDataRestore.LegacyQuery;
            if (query != null && TryStageRow(response, query.AccountInDate, out string row))
            {
                if (_stageSaveDestinations.TryGetValue(stage, out var old) && ReferenceEquals(old.Query, query)
                    && ReferenceEquals(old.Source, source) && old.Row == row) return;
                _stageSaveDestinations[stage] = new StageDestination { Query = query, Source = source, Row = row };
            }
        }
        internal void ForgetStageSaveDestination(EStage stage) => _stageSaveDestinations?.Remove(stage);

        private static bool TryStageRow(BackendReturnObject response, string account, out string row)
        {
            row = null;
            if (response == null || !response.IsSuccess()) return false;
            try
            {
                var root = WaitingPartySaveData.ParseRawObject(response.GetReturnValue());
                if (!(root["rows"] is JArray rows) || rows.Count != 1 || !(rows[0] is JObject value)
                    || root["firstKey"] != null && root["firstKey"].Type != JTokenType.Null
                    || (string)value["owner_inDate"]?["S"] != account) return false;
                row = (string)value["inDate"]?["S"];
                return !string.IsNullOrWhiteSpace(row);
            }
            catch { return false; }
        }

        internal StageSaveRequest RequestStageSave(EStage stage, StageInfo source, bool asynchronous,
            Func<bool> sameDestination, Action<StageSaveRequest> completed)
        {
            var query = GameDataRestore.LegacyQuery;
            if (!_stageSaveDestinations.TryGetValue(stage, out var binding)
                || !ReferenceEquals(binding.Query, query) || !ReferenceEquals(binding.Source, source))
                return StageSaveRequest.Held("Stage has no successfully loaded row in this account session", completed);
            var request = new StageSaveRequest { Query = query, Completed = completed };
            request.Current = () => !_destroyCleanupDone && SavingEnabledForOwner && GameDataTransport.LoggedIn
                && GameDataRestore.IsCurrent(query) && ReferenceEquals(GameDataRestore.LegacyQuery, query)
                && sameDestination() && _stageSaveDestinations.TryGetValue(stage, out var current)
                && ReferenceEquals(current, binding);
            request.Retry = () => !request.Current() ? StageSaveRequest.Held("Retry belongs to an expired Stage/account")
                : request.WriteStarted && !request.Finished ? StageSaveRequest.Held("Stage write result is unresolved; retry is blocked")
                : RequestStageSave(stage, source, asynchronous, sameDestination, completed);
            if (!request.Current()) { request.Finish(StageSaveStatus.Held, "Stage save session is unavailable"); return request; }

            string key = query.AccountInDate + ":" + stage + ":" + binding.Row;
            var queues = StageSaveQueues;
            if (!queues.TryGetValue(key, out var gate))
                queues[key] = gate = new StageSaveQueue { Account = query.AccountInDate, Stage = stage };
            var queue = gate.Requests;
            // An expired GET/queued intent can be dropped. A sent write to this
            // same account/row must retain the gate until its response arrives.
            void StartHead()
            {
                if (!gate.Completing && queue.Count > 0) queue.Peek().Start();
            }
            void HoldUnknown(string reason)
            {
                request.CheckTimeout = null;
                bool wasCompleting = gate.Completing;
                gate.Completing = true;
                try { request.MarkIndeterminate(reason); }
                finally { gate.Completing = wasCompleting; StartHead(); }
            }
            void Finish(StageSaveStatus status, string reason)
            {
                if (request.Finished) return;
                request.CheckTimeout = null;
                bool current = request.Current();
                if (!current) { status = StageSaveStatus.Superseded; request.Completed = null; }
                bool ownsHead = queue.Count > 0 && ReferenceEquals(queue.Peek(), request);
                if (ownsHead) queue.Dequeue();
                bool wasCompleting = gate.Completing;
                gate.Completing = true;
                try { request.Finish(status, reason); }
                finally { gate.Completing = wasCompleting; if (ownsHead) StartHead(); }
            }
            void ArmTimeout(Action timeout)
            {
                double monotonicStart = _stageMonotonicSeconds();
                double wallStart = _stageWallSeconds();
                request.CheckTimeout = () =>
                {
                    if (request.Finished) { request.CheckTimeout = null; return; }
                    // The wall clock counts suspension; monotonic time also handles a
                    // backwards wall-clock adjustment. A forward adjustment can expire early.
                    if (_stageMonotonicSeconds() - monotonicStart < StageResponseTimeoutSeconds
                        && _stageWallSeconds() - wallStart < StageResponseTimeoutSeconds) return;
                    request.CheckTimeout = null;
                    timeout();
                };
            }
            request.Start = () =>
            {
                if (request.Started || request.Finished) return;
                request.Started = true;
                if (!request.Current()) { Finish(StageSaveStatus.Superseded, "Stage save session changed"); return; }
                var writer = StageDataTransport as IStageDataWriteTransport;
                if (writer == null) { Finish(StageSaveStatus.Held, "Stage write transport unavailable"); return; }
                ArmTimeout(() => Finish(StageSaveStatus.Failed, "Stage read timed out before transmission"));
                bool readHandled = false;
                void Receive(BackendReturnObject response)
                {
                    request.CheckTimeout?.Invoke();
                    if (readHandled || request.Finished) return; readHandled = true;
                    request.CheckTimeout = null;
                    if (!request.Current()) { Finish(StageSaveStatus.Superseded, "Late Stage read"); return; }
                    if (response == null || !response.IsSuccess()) { Finish(StageSaveStatus.Failed, "Stage read failed"); return; }
                    // Never decode the protected queue to locate the row. Never insert
                    // a partial payload if the original row is missing or has changed.
                    if (!TryStageRow(response, query.AccountInDate, out string row) || row != binding.Row)
                    { Finish(StageSaveStatus.Held, "Exact existing Stage row unavailable"); return; }
                    Param Latest()
                    {
                        request.CheckTimeout?.Invoke();
                        if (!request.Current() || request.Finished) throw new InvalidOperationException("Stale Stage save");
                        var values = source.SaveData().GetParam(true);
                        if (!BindFirstTutorialStageSaveGuard(stage + "Data", values, request.Current)())
                            throw new InvalidOperationException("Tutorial Stage save held");
                        request.WaitingQueuePreserved = !source.WaitingParties.CanSave;
                        request.TransmittedJson = UserInfo.ParamJsonForApOrSdk(values);
                        request.WriteStarted = true;
                        ArmTimeout(() => HoldUnknown("Stage write response timed out; later saves are blocked"));
                        return values;
                    }
                    bool callbackThrew = false;
                    void ReceiveWrite(BackendReturnObject reply)
                    {
                        try
                        {
                            request.CheckTimeout?.Invoke();
                            if (request.Finished) return;
                            if (reply != null && reply.IsSuccess() && request.WriteStarted)
                                Finish(StageSaveStatus.Succeeded, null);
                            else if (!request.WriteStarted)
                                Finish(StageSaveStatus.Failed, "Stage write rejected before transmission");
                            else
                                HoldUnknown("Stage write result is unknown; later saves are blocked");
                        }
                        catch { callbackThrew = true; throw; }
                    }
                    try
                    {
                        ArmTimeout(() =>
                        {
                            if (!request.WriteStarted)
                                Finish(StageSaveStatus.Failed, "Stage write timed out before transmission");
                        });
                        writer.Update(stage, query.AccountInDate, row, Latest,
                            () => !request.Finished && request.Current(), asynchronous, ReceiveWrite);
                    }
                    catch (Exception error)
                    {
                        if (callbackThrew || request.Finished) throw;
                        if (request.WriteStarted)
                            HoldUnknown("Stage write result is unknown after " + error.GetType().Name);
                        else Finish(StageSaveStatus.Held, "Stage write rejected before transmission: " + error.Message);
                    }
                }
                try
                {
                    writer.ReadForSave(stage, query.AccountInDate, () => !request.Finished && request.Current(), asynchronous, Receive);
                }
                catch (Exception error)
                {
                    if (request.Finished || request.WriteStarted) throw;
                    Finish(StageSaveStatus.Failed, "Stage read failed: " + error.GetType().Name);
                }
            };
            queue.Enqueue(request);
            // Superseded unsent requests are finished by Start; their callbacks are not
            // delivered into a different session.
            if (queue.Count > 1 && !queue.Peek().WriteStarted && !queue.Peek().Current())
            {
                var expired = queue.Dequeue();
                expired.Completed = null;
                expired.Finish(StageSaveStatus.Superseded, "Stage save session changed before transmission");
            }
            StartHead();
            return request;
        }

        private bool HasOrdinaryStage1SaveInFlight(string account, out bool unknown)
        {
            unknown = false;
            bool found = false;
            foreach (var gate in StageSaveQueues.Values)
            {
                if (gate.Stage != EStage.Stage1 || gate.Account != account || gate.Requests.Count == 0) continue;
                var request = gate.Requests.Peek();
                if (!request.WriteStarted || request.Finished) continue;
                found = true;
                unknown |= request.Indeterminate;
            }
            return found;
        }

        private void ReadStageForSave(EStage stage, string account, Func<bool> current, bool asynchronous, Action<BackendReturnObject> reply)
        {
#if PANDA_QA_PLAYER
            // This is the production SDK fallback, never an owned memory transport.
            throw new InvalidOperationException("QA Player cannot use the live Stage read fallback.");
#else
            // This method is the live SDK fallback, never the injected AP memory transport.
            RequireLiveBackendOwner();
            var where = new Where(); where.Equal("owner_inDate", account);
            // A save failure retries a save, never a Stage reload over unsaved changes.
            if (asynchronous)
            {
                BackendReturnObject last = null;
                ProcessBackendAPI(stage + " save row lookup", callback =>
                {
                    bool received = false;
                    try { Backend.GameData.Get(stage + "Data", where, response =>
                    { if (received) return; received = true; last = response; if (current()) callback(response); else reply(response); }); }
                    catch (Exception)
                    {
                        if (received) throw;
                        received = true; reply(null);
                    }
                },
                    reply, _ => reply(last), 2, false, current);
            }
            else reply(ProcessBackendAPISync(stage + " save row lookup", () => Backend.GameData.Get(stage + "Data", where), 2, false, current));
#endif // PANDA_QA_PLAYER
        }

        private void WriteStageValues(EStage stage, string account, string row, Func<Param> latest,
            Func<bool> current, bool asynchronous, Action<BackendReturnObject> reply)
        {
#if PANDA_QA_PLAYER
            // Never evaluate payload callbacks or send a production SDK write.
            throw new InvalidOperationException("QA Player cannot use the live Stage write fallback.");
#else
            // Check before evaluating a potentially stale payload or accessing the SDK.
            RequireLiveBackendOwner();
            string table = stage + "Data";
            if (!current() || _gameDataInitializationPolicy == null || !_gameDataInitializationPolicy.IsSupported)
                throw new InvalidOperationException("Stage write SDK policy or session unavailable");
            var values = latest();
            if (asynchronous)
                ObserveOrdinaryStageWrite(table,
                    done => { RequireLiveBackendOwner(); Backend.GameData.UpdateV2(table, row, account, values, response => done(response)); }, reply);
            else reply(ObserveOrdinaryStageWrite(table, () => { RequireLiveBackendOwner(); return Backend.GameData.UpdateV2(table, row, account, values); }));
#endif // PANDA_QA_PLAYER
        }
    }
}
