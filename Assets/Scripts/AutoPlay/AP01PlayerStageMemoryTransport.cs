#if PANDA_QA_PLAYER
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using BackEnd;
using Muks.BackEnd;
using Newtonsoft.Json.Linq;

// Candidate adapter for the game's existing Stage transport interfaces. It is
// not installed into BackendManager, and is not evidence that a Player is safe
// to build or launch. All delegates require a separately verified QA owner.
internal sealed class AP01PlayerStageMemoryTransport : IStageDataLoadTransport, IStageDataWriteTransport, IDisposable
{
    private sealed class ReferenceComparer : IEqualityComparer<BackendReturnObject>
    {
        public bool Equals(BackendReturnObject a, BackendReturnObject b) => ReferenceEquals(a, b);
        public int GetHashCode(BackendReturnObject value) => RuntimeHelpers.GetHashCode(value);
    }

    private sealed class ResponseRecord
    {
        internal JObject Snapshot;
        internal bool RegistrationInProgress, RevocationInProgress;
        internal Exception RevocationError;
    }

    private readonly EStage stage;
    internal AP01QaPlayerContract.OwnerToken OwnerIdentity { get; }
    internal EStage StageIdentity => stage;
    internal string AccountIdentity => account;
    internal string RowIdentity => row;
    private readonly string account, row;
    private readonly int threadId;
    private readonly Func<bool> ownsSession;
    private readonly Func<Param, JObject> localParam;
    private readonly Func<JObject, string, string, BackendReturnObject> createReadResponse;
    private readonly Func<BackendReturnObject> createSuccessResponse;
    private readonly Action<BackendReturnObject, JObject, string, string> registerResponse;
    private readonly Action<BackendReturnObject> revokeResponse;
    private readonly Func<EStage, BackendReturnObject, Func<bool>, bool, bool> apply;
    private readonly Func<EStage, StaffStageRuntimeSnapshot> readStaff;
    private readonly Dictionary<BackendReturnObject, ResponseRecord> responses =
        new Dictionary<BackendReturnObject, ResponseRecord>(new ReferenceComparer());
    private JObject values;
    private bool stopped, operationInProgress, cleanupInProgress;

    internal AP01PlayerStageMemoryTransport(AP01QaPlayerContract.OwnerToken owner, EStage stage, string account, string row, JObject initialValues,
        Func<bool> ownsSession, Func<Param, JObject> localParam,
        Func<JObject, string, string, BackendReturnObject> createReadResponse,
        Func<BackendReturnObject> createSuccessResponse,
        Action<BackendReturnObject, JObject, string, string> registerResponse,
        Action<BackendReturnObject> revokeResponse,
        Func<EStage, BackendReturnObject, Func<bool>, bool, bool> apply,
        Func<EStage, StaffStageRuntimeSnapshot> readStaff)
    {
        if (owner == null || string.IsNullOrWhiteSpace(account) || string.IsNullOrWhiteSpace(row) || initialValues == null)
            throw new ArgumentException("Synthetic Stage account, row, and initial values are required.");
        OwnerIdentity = owner;
        this.stage = stage; this.account = account; this.row = row;
        this.ownsSession = ownsSession ?? throw new ArgumentNullException(nameof(ownsSession));
        this.localParam = localParam ?? throw new ArgumentNullException(nameof(localParam));
        this.createReadResponse = createReadResponse ?? throw new ArgumentNullException(nameof(createReadResponse));
        this.createSuccessResponse = createSuccessResponse ?? throw new ArgumentNullException(nameof(createSuccessResponse));
        this.registerResponse = registerResponse ?? throw new ArgumentNullException(nameof(registerResponse));
        this.revokeResponse = revokeResponse ?? throw new ArgumentNullException(nameof(revokeResponse));
        this.apply = apply ?? throw new ArgumentNullException(nameof(apply));
        this.readStaff = readStaff ?? throw new ArgumentNullException(nameof(readStaff));
        threadId = System.Threading.Thread.CurrentThread.ManagedThreadId;
        Guard(stage, account, () => true);
        RejectIdentityFields(initialValues);
        values = (JObject)initialValues.DeepClone();
    }

    private void Guard(EStage requestedStage, string requestedAccount, Func<bool> current)
    {
        if (stopped || threadId != System.Threading.Thread.CurrentThread.ManagedThreadId
            || requestedStage != stage || !string.Equals(account, requestedAccount, StringComparison.Ordinal)
            || current == null || !ownsSession() || !current() || stopped || !ownsSession() || stopped)
            throw new InvalidOperationException("Stage memory owner, account, stage, thread, or current request is invalid.");
    }

    // Callbacks provided by callers may begin another operation after this one
    // finishes. In contrast, injected conversion, identity and ownership hooks
    // must never reenter while a read or write is being assembled.
    private void BeginOperation()
    {
        if (stopped || operationInProgress || threadId != System.Threading.Thread.CurrentThread.ManagedThreadId)
            throw new InvalidOperationException("Stage memory operation is stopped, reentered, or on the wrong thread.");
        foreach (var record in responses.Values)
            if (record.RevocationError != null)
                throw new InvalidOperationException("Stage response revocation is unresolved; stop and explicitly retry cleanup.");
        operationInProgress = true;
    }

    private void EndOperation() { operationInProgress = false; }

    internal JObject SnapshotForSlot()
    {
        BeginOperation();
        try { Guard(stage, account, () => true); return (JObject)values.DeepClone(); }
        finally { EndOperation(); }
    }

    private static void RejectIdentityFields(JObject candidate)
    {
        if (candidate.Property("inDate") != null || candidate.Property("owner_inDate") != null)
            throw new InvalidOperationException("Stage values cannot replace the row identity.");
    }

    public BackendReturnObject Get(EStage requestedStage, string requestedAccount, Func<bool> current)
    {
        BeginOperation();
        try { return ReadCore(requestedStage, requestedAccount, current); }
        finally { EndOperation(); }
    }

    private BackendReturnObject ReadCore(EStage requestedStage, string requestedAccount, Func<bool> current)
    {
        Guard(requestedStage, requestedAccount, current);
        if (responses.Count >= 4096) throw new InvalidOperationException("Stage response limit reached.");
        var captured = (JObject)values.DeepClone();
        var response = createReadResponse((JObject)captured.DeepClone(), account, row);
        Guard(requestedStage, requestedAccount, current);
        if (response == null || responses.ContainsKey(response))
            throw new InvalidOperationException("Stage response identity is invalid or reused.");
        var record = new ResponseRecord { Snapshot = captured, RegistrationInProgress = true };
        responses.Add(response, record);
        try
        {
            registerResponse(response, (JObject)captured.DeepClone(), account, row);
            record.RegistrationInProgress = false;
            Guard(requestedStage, requestedAccount, current);
        }
        catch (Exception original)
        {
            record.RegistrationInProgress = false;
            try { RevokeOnce(response, record); }
            catch (Exception cleanup)
            {
                throw new AggregateException("Stage response registration failed and revocation also failed.", original, cleanup);
            }
            throw;
        }
        return response;
    }

    public void Get(EStage requestedStage, string requestedAccount, Func<bool> current, Action<BackendReturnObject> reply)
    {
        if (reply == null) throw new ArgumentNullException(nameof(reply));
        BackendReturnObject response;
        BeginOperation();
        try
        {
            response = ReadCore(requestedStage, requestedAccount, current);
            try { Guard(requestedStage, requestedAccount, current); }
            catch (Exception original)
            {
                if (responses.TryGetValue(response, out var record))
                {
                    if (record.RevocationError != null)
                        throw new AggregateException("Undelivered Stage response remains unrevoked.", original, record.RevocationError);
                    try { RevokeOnce(response, record); }
                    catch (Exception cleanup)
                    {
                        throw new AggregateException("Stage response delivery failed and revocation also failed.", original, cleanup);
                    }
                }
                throw;
            }
        }
        finally { EndOperation(); }
        reply(response);
    }

    public bool Apply(EStage requestedStage, BackendReturnObject response, Func<bool> current, bool asynchronous)
    {
        BeginOperation();
        try
        {
            Guard(requestedStage, account, current);
            if (response == null || !responses.ContainsKey(response))
                throw new InvalidOperationException("Stage response was not issued by this memory owner.");
            // The injected apply must independently verify the registered response's
            // bytes and provenance; identity alone is not a serialization guarantee.
            bool result = apply(requestedStage, response, current, asynchronous);
            Guard(requestedStage, account, current);
            return result;
        }
        finally { EndOperation(); }
    }

    public StaffStageRuntimeSnapshot ReadStaff(EStage requestedStage)
    {
        BeginOperation();
        try
        {
            Guard(requestedStage, account, () => true);
            var result = readStaff(requestedStage);
            Guard(requestedStage, account, () => true);
            return result;
        }
        finally { EndOperation(); }
    }

    public void ReadForSave(EStage requestedStage, string requestedAccount, Func<bool> current,
        bool asynchronous, Action<BackendReturnObject> reply) => Get(requestedStage, requestedAccount, current, reply);

    public void Update(EStage requestedStage, string requestedAccount, string requestedRow, Func<Param> latestValues,
        Func<bool> current, bool asynchronous, Action<BackendReturnObject> reply)
    {
        BackendReturnObject response;
        BeginOperation();
        try
        {
            Guard(requestedStage, requestedAccount, current);
            if (!string.Equals(row, requestedRow, StringComparison.Ordinal) || latestValues == null || reply == null)
                throw new InvalidOperationException("Stage row, values, or callback is invalid.");
            var param = latestValues();
            Guard(requestedStage, requestedAccount, current);
            if (param == null) throw new InvalidOperationException("Stage values are missing.");
            var patch = localParam(param);
            Guard(requestedStage, requestedAccount, current);
            if (patch == null) throw new InvalidOperationException("Stage local conversion failed.");
            RejectIdentityFields(patch);
            var merged = (JObject)values.DeepClone();
            foreach (var property in patch.Properties()) merged[property.Name] = property.Value.DeepClone();
            response = createSuccessResponse();
            Guard(requestedStage, requestedAccount, current);
            if (response == null || !response.IsSuccess())
                throw new InvalidOperationException("Stage update response is missing or unsuccessful; row is unchanged.");
            values = merged;
        }
        finally { EndOperation(); }
        reply(response);
    }

    public void Dispose()
    {
        if (threadId != System.Threading.Thread.CurrentThread.ManagedThreadId)
            throw new InvalidOperationException("Stage memory must stop on its owner thread.");
        if (stopped)
        {
            if (responses.Count != 0)
                throw new InvalidOperationException("Stage memory is stopped but response cleanup remains incomplete.");
            return;
        }
        stopped = true;
        values = null;
        CleanupResponses(false);
    }

    // Identity is retained until its exact revocation hook succeeds. A failed
    // cleanup is observable and is not retried by a later Dispose call.
    internal int UnrevokedResponseCount => responses.Count;
    internal bool HasUnrevokedResponse(BackendReturnObject response) => response != null && responses.ContainsKey(response);
    internal Exception RevocationFailure(BackendReturnObject response) =>
        response != null && responses.TryGetValue(response, out var record) ? record.RevocationError : null;

    internal void RetryPendingRevocations()
    {
        if (!stopped || operationInProgress || cleanupInProgress
            || threadId != System.Threading.Thread.CurrentThread.ManagedThreadId)
            throw new InvalidOperationException("Explicit response cleanup requires a stopped owner on its original thread.");
        CleanupResponses(true);
    }

    private void RevokeOnce(BackendReturnObject response, ResponseRecord record)
    {
        if (record.RevocationInProgress) throw new InvalidOperationException("Stage response revocation is already in progress.");
        record.RevocationInProgress = true;
        try
        {
            revokeResponse(response);
            record.RevocationError = null;
            responses.Remove(response);
        }
        catch (Exception error) { record.RevocationError = error; throw; }
        finally { record.RevocationInProgress = false; }
    }

    private void CleanupResponses(bool retryFailures)
    {
        if (cleanupInProgress) throw new InvalidOperationException("Stage response cleanup is already running.");
        cleanupInProgress = true;
        var failures = new List<Exception>();
        try
        {
            var pending = new List<KeyValuePair<BackendReturnObject, ResponseRecord>>(responses);
            foreach (var entry in pending)
            {
                if (entry.Value.RegistrationInProgress || entry.Value.RevocationInProgress)
                {
                    failures.Add(new InvalidOperationException("Stage response registration or revocation is still in progress."));
                    continue;
                }
                if (!retryFailures && entry.Value.RevocationError != null)
                { failures.Add(entry.Value.RevocationError); continue; }
                try { RevokeOnce(entry.Key, entry.Value); }
                catch (Exception error) { failures.Add(error); }
            }
        }
        finally { cleanupInProgress = false; }
        if (failures.Count != 0) throw new AggregateException("Stage response revocation failed; identities remain retained.", failures);
    }
}
#endif
