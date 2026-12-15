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
        if (string.IsNullOrEmpty(key) || prefab == null || poolParent == null || cancel == null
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
        if (!IsApPrefabApprovedBeforeCreation(ApNormalCustomerKey) || _customerParent == null)
            throw new InvalidOperationException("AP normal customer is not yet approved.");
        NormalCustomer customer;
        if (_normalCustomerPool.Count == 0)
        {
            customer = CreateApActor(ApNormalCustomerKey, _normalCustomerPrefab, _customerParent.transform,
                c => { c.StopMove(); c.StopAllCoroutines(); });
            customer.Init();
        }
        else
        {
            customer = _normalCustomerPool.Peek();
            if (!apOwnedActors.Contains(customer)) throw new InvalidOperationException("Foreign customer in AP pool.");
            _normalCustomerPool.Dequeue();
        }
        if (!TryBorrowApObject(customer, out _)) throw new InvalidOperationException("AP customer lease unavailable.");
        customer.gameObject.SetActive(true);
        customer.transform.SetPositionAndRotation(pos, rot);
        return customer;
    }

    private Staff SpawnApStaff(EquipStaffType type, Vector3 pos, Transform parent)
    {
        string key = ApStaffKey(type); int index = (int)type;
        if (key == null || !IsApPrefabApprovedBeforeCreation(key) || parent == null
            || index < 0 || index >= _staffPools.Length || _staffPools[index] == null
            || _staffParents[index] == null)
            throw new InvalidOperationException("AP staff prefab or owner is not yet approved.");
        Staff staff;
        if (_staffPools[index].Count == 0)
            staff = CreateApActor(key, _staffPrefabs[index], _staffParents[index].transform,
                s => { s.StopMove(); s.StopAllCoroutines(); s.ObjectPoolDespawnEvent(); });
        else
        {
            staff = _staffPools[index].Peek();
            if (!apOwnedActors.Contains(staff)) throw new InvalidOperationException("Foreign staff in AP pool.");
            _staffPools[index].Dequeue();
        }
        if (apStaffTypes.TryGetValue(staff, out var ownedType) && ownedType != type)
            throw new InvalidOperationException("AP staff pool type mismatch.");
        apStaffTypes[staff] = type;
        if (!TryBorrowApObject(staff, out _)) throw new InvalidOperationException("AP staff lease unavailable.");
        staff.gameObject.SetActive(true);
        staff.transform.position = pos; staff.transform.rotation = Quaternion.identity;
        staff.transform.SetParent(parent); staff.ObjectPoolSpawnEvent(type);
        return staff;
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
            customer.StopAllCoroutines();
            customer.gameObject.SetActive(false);
            customer.transform.SetParent(_customerParent.transform);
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
            staff.StopAllCoroutines();
            staff.gameObject.SetActive(false);
            staff.ObjectPoolDespawnEvent();
            staff.transform.SetParent(_staffParents[index].transform);
            _staffPools[index].Enqueue(staff);
            return true;
        }
        catch (Exception) { apActorReturnUncertain = true; return false; }
    }

    // All ordinary return methods are tokenless. Until every caller is wired to
    // a captured lease they are rejected in AP, even if an object looks current.
    private static void RejectApTokenlessActorReturn()
        => throw new InvalidOperationException("AP actor return requires a captured lease.");
}
#endif
