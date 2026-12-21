#if UNITY_EDITOR
using System;
using UnityEngine;

public partial class ObjectPoolManager
{
    [ThreadStatic] private static UnityEngine.Object apExecutingActor;
    [ThreadStatic] private static ApLeaseToken apExecutingLease;
    [ThreadStatic] private static bool apExecutingActorCallback;

    internal static bool TryGetApExecutingActorLease(UnityEngine.Object actor, out ApLeaseToken token)
    {
        token = apExecutingLease;
        return apExecutingActorCallback && ReferenceEquals(apExecutingActor, actor);
    }

    // Only use in a callback registered by Customer.Move, which captures the lease.
    internal static void ReturnApCustomerAtValidatedBoundary(NormalCustomer customer)
    {
        if (!CustomerPartyManualPlayBootstrap.ApProtectionRequired || customer == null
            || !apExecutingActorCallback || !ReferenceEquals(apExecutingActor, customer)
            || !IsApLeaseCurrent(customer, apExecutingLease)
            || !TryReturnApNormalCustomer(customer, apExecutingLease))
        {
            apActorReturnUncertain = true;
            throw new InvalidOperationException("AP customer return was not confirmed.");
        }
    }

    // Synchronous visit cleanup captures before StopMove, event dispatch, or
    // any other work that could reenter and rent the same object again.
    internal static Action CaptureApCustomerReturn(NormalCustomer customer)
    {
        if (!CustomerPartyManualPlayBootstrap.ApProtectionRequired || customer == null
            || !TryCaptureApLease(customer, out var lease))
        {
            apActorReturnUncertain = true;
            throw new InvalidOperationException("AP customer cleanup lease is unavailable.");
        }
        return () =>
        {
            if (!IsApLeaseCurrent(customer, lease) || !TryReturnApNormalCustomer(customer, lease))
            {
                apActorReturnUncertain = true;
                throw new InvalidOperationException("AP customer cleanup return was not confirmed.");
            }
        };
    }

    // Capture at callback registration, not when the callback eventually runs:
    // the same Unity object may have been returned and borrowed again by then.
    internal static Action CaptureApActorCallback(UnityEngine.Object actor, Action callback)
    {
        if (callback == null || !CustomerPartyManualPlayBootstrap.ApProtectionRequired)
            return callback;
        if (actor == null || !TryCaptureApLease(actor, out var lease))
            throw new InvalidOperationException("AP actor callback requires a current owned lease.");
        return CaptureApActorCallbackWithLease(actor, lease, callback);
    }

    // For a callback nested inside an already captured callback: never replace
    // the original generation by looking up the actor's current generation.
    internal static Action CaptureApActorCallbackWithLease(UnityEngine.Object actor, ApLeaseToken lease, Action callback)
    {
        if (callback == null) return null;
        if (actor == null || !IsApLeaseCurrent(actor, lease))
            throw new InvalidOperationException("AP actor callback lease is stale.");
        return () =>
        {
            if (!IsApLeaseCurrent(actor, lease)) return;
            var previousActor = apExecutingActor;
            var previousLease = apExecutingLease;
            var previouslyExecuting = apExecutingActorCallback;
            apExecutingActor = actor;
            apExecutingLease = lease;
            apExecutingActorCallback = true;
            try { callback(); }
            finally
            {
                apExecutingActor = previousActor;
                apExecutingLease = previousLease;
                apExecutingActorCallback = previouslyExecuting;
            }
        };
    }
}
#endif
