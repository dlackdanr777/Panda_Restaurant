#if PANDA_QA_PLAYER
using System;
using System.Collections.Generic;
using BackEnd;
using Muks.BackEnd;

// The game's existing load sequence queries all three stages. Route each
// request to its distinct, explicitly supplied synthetic-memory row.
internal sealed class AP01PlayerStageMemoryRouter : IStageDataLoadTransport, IStageDataWriteTransport, IDisposable
{
    private readonly Dictionary<EStage, AP01PlayerStageMemoryTransport> stages;
    internal AP01QaPlayerContract.OwnerToken OwnerIdentity { get; }
    internal string AccountIdentity { get; }
    internal string Stage1RowIdentity => stages[EStage.Stage1].RowIdentity;
    private readonly Func<bool> current;
    private readonly int thread = System.Threading.Thread.CurrentThread.ManagedThreadId;
    private bool stopped;
    internal AP01PlayerStageMemoryRouter(AP01PlayerStageMemoryTransport first,
        AP01PlayerStageMemoryTransport second, AP01PlayerStageMemoryTransport third, Func<bool> current)
    {
        if (first == null || second == null || third == null || current == null
            || ReferenceEquals(first, second) || ReferenceEquals(first, third) || ReferenceEquals(second, third)
            || !ReferenceEquals(first.OwnerIdentity, second.OwnerIdentity) || !ReferenceEquals(first.OwnerIdentity, third.OwnerIdentity)
            || first.StageIdentity != EStage.Stage1 || second.StageIdentity != EStage.Stage2 || third.StageIdentity != EStage.Stage3
            || !string.Equals(first.AccountIdentity, second.AccountIdentity, StringComparison.Ordinal)
            || !string.Equals(first.AccountIdentity, third.AccountIdentity, StringComparison.Ordinal)
            || string.Equals(first.RowIdentity, second.RowIdentity, StringComparison.Ordinal)
            || string.Equals(first.RowIdentity, third.RowIdentity, StringComparison.Ordinal)
            || string.Equals(second.RowIdentity, third.RowIdentity, StringComparison.Ordinal))
            throw new InvalidOperationException("Three distinct synthetic Stage rows are required.");
        OwnerIdentity = first.OwnerIdentity;
        AccountIdentity = first.AccountIdentity;
        this.current = current;
        stages = new Dictionary<EStage, AP01PlayerStageMemoryTransport>
        { [EStage.Stage1] = first, [EStage.Stage2] = second, [EStage.Stage3] = third };
        Guard();
    }
    private void Guard()
    {
        if (stopped || thread != System.Threading.Thread.CurrentThread.ManagedThreadId || !current())
            throw new InvalidOperationException("QA Stage router owner is stopped, stale or on a different thread.");
    }
    private AP01PlayerStageMemoryTransport Stage(EStage stage)
    {
        Guard();
        if (!stages.TryGetValue(stage, out var result)) throw new InvalidOperationException("Unknown synthetic Stage.");
        return result;
    }
    public BackendReturnObject Get(EStage stage, string account, Func<bool> isCurrent) => Stage(stage).Get(stage, account, isCurrent);
    public void Get(EStage stage, string account, Func<bool> isCurrent, Action<BackendReturnObject> callback) => Stage(stage).Get(stage, account, isCurrent, callback);
    public bool Apply(EStage stage, BackendReturnObject response, Func<bool> isCurrent, bool asynchronous) => Stage(stage).Apply(stage, response, isCurrent, asynchronous);
    public StaffStageRuntimeSnapshot ReadStaff(EStage stage) => Stage(stage).ReadStaff(stage);
    public void ReadForSave(EStage stage, string account, Func<bool> isCurrent, bool asynchronous, Action<BackendReturnObject> reply) => Stage(stage).ReadForSave(stage, account, isCurrent, asynchronous, reply);
    public void Update(EStage stage, string account, string row, Func<Param> latest, Func<bool> isCurrent, bool asynchronous, Action<BackendReturnObject> reply) => Stage(stage).Update(stage, account, row, latest, isCurrent, asynchronous, reply);
    public void Dispose()
    {
        if (thread != System.Threading.Thread.CurrentThread.ManagedThreadId) throw new InvalidOperationException("QA Stage router must stop on its owner thread.");
        stopped = true;
        var failures = new List<Exception>();
        foreach (var stage in stages.Values)
        {
            try { stage.Dispose(); }
            catch (Exception error) { failures.Add(error); }
        }
        if (failures.Count != 0) throw new AggregateException("One or more Stage memory rows could not be cleaned up.", failures);
    }
}
#endif
