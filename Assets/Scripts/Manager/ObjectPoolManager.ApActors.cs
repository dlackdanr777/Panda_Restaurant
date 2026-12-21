#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

public partial class ObjectPoolManager
{
    // These keys are deliberately absent from the AP approved-prefab list.
    // A key is only a candidate; the actual prefab, component graph and
    // callback paths must be verified before IsApPrefabApprovedBeforeCreation
    // can authorize it. Current execution remains blocked before Instantiate.
    private const string ApNormalCustomerKey = "ObjectPool/NormalCustomer";
    private static readonly HashSet<Component> apOwnedActors = new HashSet<Component>();
    private static readonly Dictionary<Staff, EquipStaffType> apStaffTypes = new Dictionary<Staff, EquipStaffType>();
    private static GameObject apActorInactiveRoot;
    private static bool apActorCreationUncertain, apActorReturnUncertain;
    internal static bool ApActorCreationUncertain => apActorCreationUncertain || apActorReturnUncertain;

    private static string ApStaffKey(EquipStaffType type)
    {
        switch (type)
        {
            case EquipStaffType.Manager: return "ObjectPool/Staff/Staff";
            case EquipStaffType.Chef: return "ObjectPool/Staff/Chef";
            case EquipStaffType.Waiter: return "ObjectPool/Staff/Waiter";
            case EquipStaffType.Cleaner: return "ObjectPool/Staff/Cleaner";
            case EquipStaffType.Marketer: return "ObjectPool/Staff/Marketer";
            case EquipStaffType.Guard: return "ObjectPool/Staff/Guard";
            default: return null;
        }
    }

    private static T CreateApActor<T>(string key, T prefab, Transform poolParent, Action<T> cancel) where T : Component
    {
        if (ApActorCreationUncertain || string.IsNullOrEmpty(key) || prefab == null || poolParent == null || cancel == null
            || _instance == null || !IsApPrefabApprovedBeforeCreation(key))
            throw new InvalidOperationException("AP actor prefab or owner is not verified before creation.");
        bool complete = false;
        try
        {
            if (apActorInactiveRoot == null)
            {
                apActorInactiveRoot = new GameObject("AP actor creation fence");
                apActorInactiveRoot.SetActive(false);
                apActorInactiveRoot.transform.SetParent(_instance.transform);
                if (!ApTrackOwnedObject(apActorInactiveRoot.transform, apActorInactiveRoot, () => { }))
                    throw new InvalidOperationException("AP actor creation root could not be tracked.");
            }
            T actor = Instantiate(prefab, apActorInactiveRoot.transform);
            apOwnedActors.Add(actor); // retain the exact reference even if later tracking fails
            if (!ApTrackOwnedObject(actor, actor.gameObject, () => cancel(actor))
                || !TryRecordApCreated(key, actor))
                throw new InvalidOperationException("AP actor was created but ownership registration failed.");
            actor.gameObject.SetActive(false);
            actor.transform.SetParent(poolParent);
            complete = true;
            return actor;
        }
        finally { if (!complete) apActorCreationUncertain = true; }
    }

    private NormalCustomer SpawnApNormalCustomer(Vector3 pos, Quaternion rot)
    {
        // Even an already queued object requires the same explicit approval.
        if (ApActorCreationUncertain || !IsApPrefabApprovedBeforeCreation(ApNormalCustomerKey) || _customerParent == null)
            throw new InvalidOperationException("AP normal customer is not yet approved.");
        try
        {
            bool queued = _normalCustomerPool.Count != 0;
            NormalCustomer customer;
            if (!queued)
            {
                customer = CreateApActor(ApNormalCustomerKey, _normalCustomerPrefab, _customerParent.transform,
                    c => { c.StopMove(); c.StopAllCoroutines(); });
                customer.Init();
            }
            else customer = _normalCustomerPool.Peek();

            // A failed lease must not remove the object from the queue. A
            // newly created object remains tracked if a later step fails.
            if (customer == null || customer.gameObject.activeSelf || !apOwnedActors.Contains(customer)
                || !TryBorrowApObject(customer, out var lease))
                throw new InvalidOperationException("AP customer lease unavailable or queue entry is foreign.");
            if (queued) _normalCustomerPool.Dequeue();
            customer.gameObject.SetActive(true);
            if (!IsApLeaseCurrent(customer, lease))
                throw new InvalidOperationException("AP customer lease changed during activation.");
            customer.transform.SetPositionAndRotation(pos, rot);
            if (!IsApLeaseCurrent(customer, lease))
                throw new InvalidOperationException("AP customer lease changed during positioning.");
            return customer;
        }
        catch (Exception) { apActorCreationUncertain = true; throw; }
    }

    private Staff SpawnApStaff(EquipStaffType type, Vector3 pos, Transform parent)
    {
        string key = ApStaffKey(type); int index = (int)type;
        if (ApActorCreationUncertain || key == null || !IsApPrefabApprovedBeforeCreation(key) || parent == null
            || index < 0 || index >= _staffPools.Length || _staffPools[index] == null
            || _staffParents[index] == null)
            throw new InvalidOperationException("AP staff prefab or owner is not yet approved.");
        try
        {
            bool queued = _staffPools[index].Count != 0;
            Staff staff = queued ? _staffPools[index].Peek()
                : CreateApActor(key, _staffPrefabs[index], _staffParents[index].transform,
                    s => { s.StopMove(); s.StopAllCoroutines(); s.ObjectPoolDespawnEvent(); });
            if (staff == null || staff.gameObject.activeSelf || !apOwnedActors.Contains(staff)
                || (apStaffTypes.TryGetValue(staff, out var ownedType) && ownedType != type))
                throw new InvalidOperationException("AP staff pool entry is foreign, active or has the wrong type.");
            if (!TryBorrowApObject(staff, out var lease))
                throw new InvalidOperationException("AP staff lease unavailable.");
            if (queued) _staffPools[index].Dequeue();
            apStaffTypes[staff] = type;
            staff.gameObject.SetActive(true);
            if (!IsApLeaseCurrent(staff, lease))
                throw new InvalidOperationException("AP staff lease changed during activation.");
            staff.transform.position = pos; staff.transform.rotation = Quaternion.identity;
            staff.transform.SetParent(parent);
            if (!IsApLeaseCurrent(staff, lease))
                throw new InvalidOperationException("AP staff lease changed during positioning.");
            staff.ObjectPoolSpawnEvent(type);
            if (!IsApLeaseCurrent(staff, lease))
                throw new InvalidOperationException("AP staff lease changed during spawn event.");
            return staff;
        }
        catch (Exception) { apActorCreationUncertain = true; throw; }
    }

    public static bool TryReturnApNormalCustomer(NormalCustomer customer, ApLeaseToken lease)
    {
        if (customer == null || _customerParent == null || !apOwnedActors.Contains(customer)
            || _normalCustomerPool.Contains(customer) || !IsApLeaseCurrent(customer, lease)
            || !TryReturnApObject(customer, lease)) return false;
        try
        {
            // The path service may still hold a completion from this lease.
            // Advance its movement sequence before the actor is reused.
            customer.StopMove();
            EnsureApReturnedOwnerActive(lease);
            customer.StopAllCoroutines();
            EnsureApReturnedOwnerActive(lease);
            customer.gameObject.SetActive(false);
            EnsureApReturnedOwnerActive(lease);
            customer.transform.SetParent(_customerParent.transform);
            EnsureApReturnedOwnerActive(lease);
            _normalCustomerPool.Enqueue(customer);
            return true;
        }
        catch (Exception) { apActorReturnUncertain = true; return false; }
    }

    public static bool TryReturnApStaff(EquipStaffType type, Staff staff, ApLeaseToken lease)
    {
        int index = (int)type;
        if (staff == null || index < 0 || index >= _staffPools.Length || _staffPools[index] == null
            || _staffParents[index] == null || !apOwnedActors.Contains(staff)
            || !apStaffTypes.TryGetValue(staff, out var ownedType) || ownedType != type
            || _staffPools[index].Contains(staff) || !IsApLeaseCurrent(staff, lease)
            || !TryReturnApObject(staff, lease)) return false;
        try
        {
            // Invalidate movement generations before this instance can be
            // returned and rented to the next owner of the same lease slot.
            staff.StopMove();
            EnsureApReturnedOwnerActive(lease);
            staff.StopAllCoroutines();
            EnsureApReturnedOwnerActive(lease);
            staff.gameObject.SetActive(false);
            EnsureApReturnedOwnerActive(lease);
            staff.ObjectPoolDespawnEvent();
            EnsureApReturnedOwnerActive(lease);
            staff.transform.SetParent(_staffParents[index].transform);
            EnsureApReturnedOwnerActive(lease);
            _staffPools[index].Enqueue(staff);
            return true;
        }
        catch (Exception) { apActorReturnUncertain = true; return false; }
    }

    // The object lease has been returned, but its exact run must remain active
    // after each callback-capable step and before changing a shared queue.
    private static void EnsureApReturnedOwnerActive(ApLeaseToken lease)
    {
        if (!IsApLeaseOwnerActive(lease))
            throw new InvalidOperationException("AP owner changed while returning a pooled object.");
    }

    // All ordinary return methods are tokenless. Until every caller is wired to
    // a captured lease they are rejected in AP, even if an object looks current.
    private static void RejectApTokenlessActorReturn()
        => throw new InvalidOperationException("AP actor return requires a captured lease.");
}
#endif
