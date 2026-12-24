#if PANDA_QA_PLAYER
using System;

// An interrupted invalidation can have partial effects; do not retry it and
// silently turn that unknown outcome into a completed owner cleanup.
internal sealed class AP01QaOwnerCleanup
{
    private bool completed, running;
    private Exception failure;
    internal bool Completed => completed;

    internal void Complete(Action invalidateWrites, Action invalidateRestore, Action releaseOwner)
    {
        if (completed) return;
        if (failure != null) throw new InvalidOperationException("QA owner cleanup previously failed; its partial state is unresolved.", failure);
        if (running) throw new InvalidOperationException("QA owner cleanup reentered.");
        if (invalidateWrites == null || invalidateRestore == null || releaseOwner == null) throw new ArgumentNullException("All QA owner cleanup steps are required.");
        running = true;
        try
        {
            invalidateWrites();
            invalidateRestore();
            releaseOwner();
            completed = true;
        }
        catch (Exception error) { failure = error; throw; }
        finally { running = false; }
    }
}
#endif
