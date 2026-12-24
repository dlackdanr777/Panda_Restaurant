#if PANDA_QA_PLAYER
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using BackEnd;
using Muks.BackEnd;
using Newtonsoft.Json.Linq;

// An in-memory implementation of the game's actual GameData transport.
// Its caller must provide a Player-owned identity, local value conversion and
// response provenance; this class does not approve or launch a Player.
internal sealed class AP01PlayerGameMemoryTransport : IGameDataBackendTransport, IDisposable
{
    private sealed class RefComparer : IEqualityComparer<BackendReturnObject>
    {
        public bool Equals(BackendReturnObject x, BackendReturnObject y) => ReferenceEquals(x, y);
        public int GetHashCode(BackendReturnObject value) => RuntimeHelpers.GetHashCode(value);
    }
    private sealed class ReadRecord { internal JObject Row; internal string Raw; }
    private readonly int thread = System.Threading.Thread.CurrentThread.ManagedThreadId;
    internal AP01QaPlayerContract.OwnerToken OwnerIdentity { get; }
    internal string AccountIdentity => account;
    private readonly string account, row;
    private readonly Func<bool> isCurrent;
    private readonly Func<Param, JObject> convert;
    private readonly Func<JObject, string, string, BackendReturnObject> responseForRow;
    private readonly Func<BackendReturnObject> responseForWrite;
    private readonly Action<BackendReturnObject, JObject, string, string> register;
    private readonly Action<BackendReturnObject> revoke;
    private readonly Func<BackendReturnObject, bool> restore;
    private readonly Func<Param> latest;
    private readonly Func<IReadOnlyList<StaffData>> catalog;
    private readonly Func<bool> gameplaySaveAllowed;
    private readonly Dictionary<BackendReturnObject, ReadRecord> reads =
        new Dictionary<BackendReturnObject, ReadRecord>(new RefComparer());
    private JObject values;
    private bool stopped, busy, revocationFailed;

    internal AP01PlayerGameMemoryTransport(AP01QaPlayerContract.OwnerToken owner, string account, string row, JObject initial,
        Func<bool> isCurrent, Func<Param, JObject> convert,
        Func<JObject, string, string, BackendReturnObject> responseForRow,
        Func<BackendReturnObject> responseForWrite,
        Action<BackendReturnObject, JObject, string, string> register,
        Action<BackendReturnObject> revoke, Func<BackendReturnObject, bool> restore,
        Func<Param> latest, Func<IReadOnlyList<StaffData>> catalog, Func<bool> gameplaySaveAllowed)
    {
        if (owner == null || string.IsNullOrWhiteSpace(account) || string.IsNullOrWhiteSpace(row) || initial == null)
            throw new ArgumentException("A synthetic account, row and initial GameData are required.");
        OwnerIdentity = owner;
        this.account = account; this.row = row;
        this.isCurrent = isCurrent ?? throw new ArgumentNullException(nameof(isCurrent));
        this.convert = convert ?? throw new ArgumentNullException(nameof(convert));
        this.responseForRow = responseForRow ?? throw new ArgumentNullException(nameof(responseForRow));
        this.responseForWrite = responseForWrite ?? throw new ArgumentNullException(nameof(responseForWrite));
        this.register = register ?? throw new ArgumentNullException(nameof(register));
        this.revoke = revoke ?? throw new ArgumentNullException(nameof(revoke));
        this.restore = restore ?? throw new ArgumentNullException(nameof(restore));
        this.latest = latest ?? throw new ArgumentNullException(nameof(latest));
        this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        this.gameplaySaveAllowed = gameplaySaveAllowed ?? throw new ArgumentNullException(nameof(gameplaySaveAllowed));
        Guard(); RejectIdentity(initial); values = (JObject)initial.DeepClone();
    }

    private void Guard()
    {
        if (thread != System.Threading.Thread.CurrentThread.ManagedThreadId || stopped || !isCurrent() || stopped)
            throw new InvalidOperationException("GameData memory owner is stopped, stale, or on a different thread.");
    }
    private void Begin()
    {
        if (busy || stopped || revocationFailed || thread != System.Threading.Thread.CurrentThread.ManagedThreadId)
            throw new InvalidOperationException("GameData memory operation reentered, stopped, or has unresolved cleanup.");
        busy = true;
        try { Guard(); } catch { busy = false; throw; }
    }
    private void End() { busy = false; }
    internal JObject SnapshotForSlot()
    {
        Begin();
        try { Guard(); return (JObject)values.DeepClone(); }
        finally { End(); }
    }
    private static void RejectIdentity(JObject input)
    {
        if (input.Property("inDate") != null || input.Property("owner_inDate") != null)
            throw new InvalidOperationException("GameData values cannot replace the memory row identity.");
    }
    public bool LoggedIn { get { Guard(); return true; } }
    public bool NativeLoggedIn { get { Guard(); return true; } }
    public string AccountInDate { get { Guard(); return account; } }
    public bool GameplaySaveAllowed { get { Guard(); bool result = gameplaySaveAllowed(); Guard(); return result; } }
    public IReadOnlyList<StaffData> ReadCatalog() { Guard(); var result = catalog(); Guard(); return result ?? throw new InvalidOperationException("Staff catalog unavailable."); }
    public Param LatestValues() { Guard(); var result = latest(); Guard(); return result ?? throw new InvalidOperationException("GameData values unavailable."); }
    public Param InitialValues() => throw new InvalidOperationException("The synthetic GameData row already exists.");
    public void Insert(Param ignored, Action<BackendReturnObject> reply) =>
        throw new InvalidOperationException("A second synthetic GameData row is not allowed.");

    public void Get(string requestedAccount, Action<BackendReturnObject> reply)
    {
        if (reply == null) throw new ArgumentNullException(nameof(reply));
        BackendReturnObject response;
        Begin();
        try
        {
            if (!string.Equals(account, requestedAccount, StringComparison.Ordinal))
                throw new InvalidOperationException("Different synthetic GameData account.");
            if (reads.Count >= 4096) throw new InvalidOperationException("GameData response limit reached.");
            JObject snapshot = (JObject)values.DeepClone();
            response = responseForRow((JObject)snapshot.DeepClone(), account, row);
            Guard();
            if (response == null || reads.ContainsKey(response)) throw new InvalidOperationException("GameData response identity is invalid.");
            var record = new ReadRecord { Row = snapshot, Raw = response.GetReturnValue() };
            reads.Add(response, record);
            try { register(response, (JObject)snapshot.DeepClone(), account, row); Guard(); }
            catch (Exception original)
            {
                try { revoke(response); reads.Remove(response); }
                catch (Exception cleanup)
                {
                    revocationFailed = true;
                    throw new AggregateException("Registration failed and response revocation remains unresolved.", original, cleanup);
                }
                throw;
            }
        }
        finally { End(); }
        Guard(); reply(response);
    }

    public bool Restore(BackendReturnObject response)
    {
        Begin();
        try
        {
            if (response == null || !reads.TryGetValue(response, out var record)
                || !string.Equals(record.Raw, response.GetReturnValue(), StringComparison.Ordinal)
                || !JToken.DeepEquals(record.Row, values))
                throw new InvalidOperationException("Unknown, changed or stale GameData response.");
            bool result = restore(response); Guard(); return result;
        }
        finally { End(); }
    }

    public void Update(GameDataSaveTarget target, Param input, Action<BackendReturnObject> reply)
    {
        if (reply == null) throw new ArgumentNullException(nameof(reply));
        BackendReturnObject response;
        Begin();
        try
        {
            if (target == null || !string.Equals(target.AccountInDate, account, StringComparison.Ordinal)
                || !string.Equals(target.RowInDate, row, StringComparison.Ordinal) || input == null)
                throw new InvalidOperationException("Different GameData memory target or missing values.");
            JObject patch = convert(input); Guard();
            if (patch == null) throw new InvalidOperationException("Local GameData conversion failed.");
            RejectIdentity(patch);
            JObject next = (JObject)values.DeepClone();
            foreach (JProperty property in patch.Properties()) next[property.Name] = property.Value.DeepClone();
            response = responseForWrite(); Guard();
            if (response == null || !response.IsSuccess()) throw new InvalidOperationException("GameData write response is missing or unsuccessful.");
            values = next;
        }
        finally { End(); }
        Guard(); reply(response);
    }

    public void Dispose()
    {
        if (thread != System.Threading.Thread.CurrentThread.ManagedThreadId || busy)
            throw new InvalidOperationException("GameData memory cleanup requires its owner thread and no active operation.");
        stopped = true; values = null;
        var failures = new List<Exception>();
        foreach (var response in new List<BackendReturnObject>(reads.Keys))
        {
            try { revoke(response); reads.Remove(response); }
            catch (Exception error) { failures.Add(error); }
        }
        if (failures.Count != 0) throw new AggregateException("GameData response revocation failed; identities retained.", failures);
    }
}
#endif
