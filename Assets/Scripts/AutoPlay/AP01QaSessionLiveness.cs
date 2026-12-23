#if PANDA_QA_PLAYER
using System;

// Pure session lifetime check. It never approves the Player protection gate.
internal sealed class AP01QaSessionLiveness
{
    private readonly AP01QaPlayerContract contract;
    private readonly Func<bool> ownerPublished;
    private bool ownerEstablished;

    internal AP01QaSessionLiveness(AP01QaPlayerContract contract, Func<bool> ownerPublished)
    {
        this.contract = contract ?? throw new ArgumentNullException(nameof(contract));
        this.ownerPublished = ownerPublished ?? throw new ArgumentNullException(nameof(ownerPublished));
    }

    internal bool IsCurrent()
    {
        if (!contract.IsCurrentOwner(contract.Owner, contract.Config.RunId, contract.Profile)) return false;
        return !ownerEstablished || ownerPublished();
    }

    internal void EstablishOwner()
    {
        if (ownerEstablished || !IsCurrent() || !ownerPublished())
            throw new InvalidOperationException("The QA owner was not published by this current session.");
        ownerEstablished = true;
    }
}
#endif
