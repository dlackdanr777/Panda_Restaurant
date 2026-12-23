#if PANDA_QA_PLAYER
using System;
using Muks.BackEnd;

// The game state has already been restored from the owned synthetic profile.
// Never use this adapter for a live account or after the owner is lost.
internal sealed class AP01PlayerAttendanceState : IAttendanceState
{
    private readonly IAttendanceState state;
    private readonly Func<bool> current;

    internal AP01PlayerAttendanceState(IAttendanceState state, Func<bool> current)
    {
        this.state = state ?? throw new ArgumentNullException(nameof(state));
        this.current = current ?? throw new ArgumentNullException(nameof(current));
    }

    public AttendanceMemory Read()
    {
        if (!current()) throw new InvalidOperationException("The QA attendance owner is no longer current.");
        return state.Read();
    }

    public bool TryCommit(AttendanceClaim claim, out string error)
    {
        if (!current()) { error = "The QA attendance owner is no longer current."; return false; }
        return state.TryCommit(claim, out error);
    }

    public void Notify(MoneyType type)
    {
        if (current()) state.Notify(type);
    }
}
#endif
