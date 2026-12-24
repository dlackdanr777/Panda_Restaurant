#if PANDA_QA_PLAYER && !UNITY_EDITOR
namespace PandaRestaurant.Editor.QAMachine.AutoPlay
{
    // Evidence tracker only. A completion signal is not a visual/pixel validation.
    internal sealed class AP01CameraCandidateState
    {
        internal enum Status { Pending, CompletedSignalObserved, Interrupted, OwnerLost, TimedOut, Cancelled, ObservationUnavailable }
        internal Status Current { get; private set; } = Status.Pending;
        private int starts;
        internal void Started(bool owned)
        {
            if (Current != Status.Pending) return;
            if (!owned) { Current = Status.OwnerLost; return; }
            if (++starts != 1) Current = Status.Interrupted;
        }
        internal void Ended(bool owned, bool targetMatches, bool stillMoving)
        {
            if (Current != Status.Pending) return;
            if (!owned) { Current = Status.OwnerLost; return; }
            Current = starts == 1 && targetMatches && !stillMoving ? Status.CompletedSignalObserved : Status.Interrupted;
        }
        internal void Expire(bool owned)
        {
            if (Current == Status.Pending) Current = owned ? Status.TimedOut : Status.OwnerLost;
        }
        internal void Cancel()
        {
            if (Current == Status.Pending) Current = Status.Cancelled;
        }
        internal void Unavailable()
        {
            if (Current == Status.Pending) Current = Status.ObservationUnavailable;
        }
    }
}
#endif
