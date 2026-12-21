#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

public partial class ObjectPoolManager
{
    // Candidates only. Neither key is on the approved prefab list: this code
    // does not grant creation permission or bypass the AP initialization gate.
    private const string ApSpecialCustomerKey = "ObjectPool/SpecialCustomer";
    private const string ApGatecrasherCustomerKey = "ObjectPool/GatecrasherCustomer";

    // Loading these prefabs can invoke unreviewed dependencies. This explicit
    // gate precedes even the broader validator, independently of the current
    // ownership allow-list. Replace only with evidence for the actual asset.
    private static bool ApExceptionalPrefabInspectionApproved(string key) => false;

    internal static string CaptureApExceptionalCleanupOwner(Customer customer)
    {
        string owner = apOwnershipOwner;
        EnsureApExceptionalCleanupOwner(customer, owner);
        return owner;
    }

    internal static void EnsureApExceptionalCleanupOwner(Customer customer, string owner)
    {
        if (customer == null || apOwnership == null || !apOwnedActors.Contains(customer)
            || !string.Equals(owner, apOwnershipOwner, StringComparison.Ordinal) || !ApOwnerIsIntact(owner))
        {
            apActorReturnUncertain = true;
            throw new InvalidOperationException("AP exceptional cleanup ownership was lost.");
        }
    }

    private T SpawnApExceptionalCustomer<T>(string key, T prefab, Queue<T> pool,
        Vector3 position, Quaternion rotation, Action<T> cancel) where T : Customer
    {
        if (ApActorCreationUncertain || pool == null || _customerParent == null
            || !ApExceptionalPrefabInspectionApproved(key)
            || !IsApPrefabApprovedBeforeCreation(key))
            throw new InvalidOperationException("AP exceptional customer is not approved for creation.");
        try
        {
            bool queued = pool.Count != 0;
            T customer = queued ? pool.Peek() : CreateApActor(key, prefab, _customerParent.transform, cancel);
            if (!queued) customer.Init();
            if (customer == null || customer.gameObject.activeSelf || !apOwnedActors.Contains(customer)
                || !TryBorrowApObject(customer, out var lease))
                throw new InvalidOperationException("AP exceptional customer lease is unavailable or foreign.");
            if (queued) pool.Dequeue();
            customer.gameObject.SetActive(true);
            if (!IsApLeaseCurrent(customer, lease))
                throw new InvalidOperationException("AP customer lease changed during activation.");
            customer.transform.SetPositionAndRotation(position, rotation);
            if (!IsApLeaseCurrent(customer, lease))
                throw new InvalidOperationException("AP customer lease changed during positioning.");
            return customer;
        }
        catch (Exception) { apActorCreationUncertain = true; throw; }
    }

    private SpecialCustomer SpawnApSpecialCustomer(Vector3 position, Quaternion rotation)
        => SpawnApExceptionalCustomer(ApSpecialCustomerKey, _specialCustomerPrefab, _specialCustomerPool,
            position, rotation, c => c.StopApExceptionalCallbacks());

    private GatecrasherCustomer SpawnApGatecrasherCustomer(Vector3 position, Quaternion rotation)
        => SpawnApExceptionalCustomer(ApGatecrasherCustomerKey, _gatecrasherCustomerPrefab, _gatecrasherCustomerPool,
            position, rotation, c => c.StopApExceptionalCallbacks());

    private static bool TryReturnApExceptionalCustomer<T>(T customer, Queue<T> pool, ApLeaseToken lease,
        Action<T> cancel) where T : Customer
    {
        if (customer == null || pool == null || _customerParent == null || !apOwnedActors.Contains(customer)
            || pool.Contains(customer) || !IsApLeaseCurrent(customer, lease)
            || !TryCancelApActorWaits(customer, lease) || !TryReturnApObject(customer, lease))
            return false;
        try
        {
            cancel(customer);
            EnsureApReturnedOwnerActive(lease);
            customer.gameObject.SetActive(false);
            EnsureApReturnedOwnerActive(lease);
            customer.transform.SetParent(_customerParent.transform);
            EnsureApReturnedOwnerActive(lease);
            pool.Enqueue(customer);
            return true;
        }
        catch (Exception) { apActorReturnUncertain = true; return false; }
    }

    internal static void ReturnApExceptionalCustomerAtValidatedBoundary(Customer customer)
    {
        if (!CustomerPartyManualPlayBootstrap.ApProtectionRequired || customer == null
            || !TryGetApExecutingActorLease(customer, out var lease) || !IsApLeaseCurrent(customer, lease))
        { apActorReturnUncertain = true; throw new InvalidOperationException("AP exceptional return has no captured lease."); }
        bool returned = customer is SpecialCustomer special
            ? TryReturnApExceptionalCustomer(special, _specialCustomerPool, lease, c => c.StopApExceptionalCallbacks())
            : customer is GatecrasherCustomer gatecrasher
                && TryReturnApExceptionalCustomer(gatecrasher, _gatecrasherCustomerPool, lease, c => c.StopApExceptionalCallbacks());
        if (!returned)
        { apActorReturnUncertain = true; throw new InvalidOperationException("AP exceptional return was not confirmed."); }
    }

    internal static Action CaptureApExceptionalCustomerReturn(Customer customer)
    {
        if (!CustomerPartyManualPlayBootstrap.ApProtectionRequired || customer == null
            || !TryCaptureApLease(customer, out var lease))
        { apActorReturnUncertain = true; throw new InvalidOperationException("AP exceptional return lease is unavailable."); }
        // This synchronous controller path is bound at spawn, not when a later
        // tutorial or scene update asks for a return.
        return () =>
        {
            if (!IsApLeaseCurrent(customer, lease))
            { apActorReturnUncertain = true; throw new InvalidOperationException("AP exceptional return lease is stale."); }
            bool returned = customer is SpecialCustomer special
                ? TryReturnApExceptionalCustomer(special, _specialCustomerPool, lease, c => c.StopApExceptionalCallbacks())
                : customer is GatecrasherCustomer gatecrasher
                    && TryReturnApExceptionalCustomer(gatecrasher, _gatecrasherCustomerPool, lease, c => c.StopApExceptionalCallbacks());
            if (!returned)
            { apActorReturnUncertain = true; throw new InvalidOperationException("AP exceptional return failed."); }
        };
    }
}
#endif
