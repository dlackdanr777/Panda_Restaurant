#if UNITY_EDITOR
using System;
using System.Collections.Generic;

// Pure AP ownership contract. This does not create, activate or destroy Unity
// objects, and must not be used as proof that those operations were observed.
internal sealed class AP01PoolOwnership
{
    internal readonly struct Lease
    {
        internal readonly string Owner;
        internal readonly int ObjectId;
        internal readonly long Generation;
        internal Lease(string owner, int objectId, long generation)
        { Owner = owner; ObjectId = objectId; Generation = generation; }
    }

    private sealed class Entry
    {
        internal long Generation;
        internal bool Borrowed;
    }

    private readonly string owner;
    private readonly Func<string, bool> ownerIsCurrent;
    private readonly HashSet<string> allowedPrefabs;
    private readonly Dictionary<int, Entry> objects = new Dictionary<int, Entry>();
    private bool stopped;

    internal AP01PoolOwnership(string owner, Func<string, bool> ownerIsCurrent, IEnumerable<string> allowedPrefabs)
    {
        if (string.IsNullOrEmpty(owner)) throw new ArgumentException("AP owner required", nameof(owner));
        this.owner = owner;
        this.ownerIsCurrent = ownerIsCurrent ?? throw new ArgumentNullException(nameof(ownerIsCurrent));
        this.allowedPrefabs = new HashSet<string>(allowedPrefabs ?? throw new ArgumentNullException(nameof(allowedPrefabs)), StringComparer.Ordinal);
    }

    private bool HasOwner(string requested) => string.Equals(owner, requested, StringComparison.Ordinal) && ownerIsCurrent(owner);
    internal bool MayCreate(string requested, string prefab) => !stopped && HasOwner(requested)
        && !string.IsNullOrEmpty(prefab) && allowedPrefabs.Contains(prefab);

    // Caller must check MayCreate before creating an object, then register it.
    internal bool RegisterCreated(string requested, string prefab, int objectId)
    {
        if (!MayCreate(requested, prefab) || objectId == 0 || objects.ContainsKey(objectId)) return false;
        objects.Add(objectId, new Entry());
        return true;
    }

    internal bool TryBorrow(string requested, int objectId, out Lease lease)
    {
        lease = default;
        if (stopped || !HasOwner(requested) || !objects.TryGetValue(objectId, out var entry)
            || entry.Borrowed || entry.Generation == long.MaxValue) return false;
        entry.Generation++;
        entry.Borrowed = true;
        lease = new Lease(owner, objectId, entry.Generation);
        return true;
    }

    internal bool IsCurrent(Lease lease) => !stopped && HasOwner(lease.Owner)
        && objects.TryGetValue(lease.ObjectId, out var entry) && entry.Borrowed
        && entry.Generation == lease.Generation && lease.Generation != 0;

    // Rechecks the same generation after return and before further callbacks.
    // Merely retaining the run owner does not establish that the object was
    // not synchronously borrowed again during a Unity lifecycle callback.
    internal bool IsReturnedGeneration(Lease lease) => !stopped && HasOwner(lease.Owner)
        && objects.TryGetValue(lease.ObjectId, out var entry) && !entry.Borrowed
        && entry.Generation == lease.Generation && lease.Generation != 0;

    internal bool IsOwnerActive(string requested) => !stopped && HasOwner(requested);

    internal bool TryCapture(string requested, int objectId, out Lease lease)
    {
        lease = default;
        if (!IsOwnerActive(requested) || !objects.TryGetValue(objectId, out var entry) || !entry.Borrowed)
            return false;
        lease = new Lease(owner, objectId, entry.Generation);
        return true;
    }

    internal bool TryReturn(Lease lease)
    {
        if (!IsCurrent(lease)) return false;
        objects[lease.ObjectId].Borrowed = false;
        return true;
    }

    // Stop invalidates all ordinary callbacks immediately. Cleanup requires
    // the exact owner and explicit evidence from the caller for each object.
    internal bool TryStop(string requested)
    {
        if (!HasOwner(requested)) return false;
        stopped = true;
        return true;
    }

    internal int[] CleanupObjectIds(string requested)
    {
        if (!stopped || !HasOwner(requested)) throw new InvalidOperationException("AP cleanup owner mismatch");
        var ids = new int[objects.Count];
        objects.Keys.CopyTo(ids, 0);
        return ids;
    }

    internal bool AcknowledgeDestroyed(string requested, int objectId, bool destructionObserved)
        => stopped && HasOwner(requested) && destructionObserved && objects.Remove(objectId);

    internal bool IsCleanupComplete(string requested) => stopped && HasOwner(requested) && objects.Count == 0;
}
#endif
