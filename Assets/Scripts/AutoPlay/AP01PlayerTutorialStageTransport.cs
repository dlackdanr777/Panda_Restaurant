#if PANDA_QA_PLAYER
using System;
using BackEnd;
using Muks.BackEnd;

// Placement writes from the actual tutorial are directed to the same owned
// Stage1 row. This does not grant a reward or skip the tutorial.
internal sealed class AP01PlayerTutorialStageTransport : IFirstTutorialStageTransport
{
    private readonly AP01PlayerStageMemoryRouter stages;
    private readonly Func<bool> current;
    internal AP01PlayerTutorialStageTransport(AP01PlayerStageMemoryRouter stages, Func<bool> current)
    { this.stages = stages ?? throw new ArgumentNullException(nameof(stages)); this.current = current ?? throw new ArgumentNullException(nameof(current)); }
    public void InsertInitial(EStage stage, Param values, Action<BackendReturnObject> response) =>
        throw new InvalidOperationException("QA initial Stage rows already exist; no SDK insert fallback.");
    public void UpdatePlacement(GameDataSaveTarget target, Param values, Action<BackendReturnObject> response)
    {
        if (!current() || target == null || values == null || response == null
            || !string.Equals(target.AccountInDate, stages.AccountIdentity, StringComparison.Ordinal)
            || !string.Equals(target.RowInDate, stages.Stage1RowIdentity, StringComparison.Ordinal))
            throw new InvalidOperationException("Different or stopped QA tutorial Stage target.");
        stages.Update(EStage.Stage1, target.AccountInDate, target.RowInDate,
            () => values, current, true, response);
    }
}
#endif
