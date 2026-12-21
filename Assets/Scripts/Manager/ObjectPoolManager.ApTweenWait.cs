#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Muks.Tween;
using UnityEngine;

public partial class ObjectPoolManager
{
    // These are separate owned wait objects, never borrowed from or returned to
    // the game's global queue. Entries remain as cleanup evidence until the
    // owner is released. The original actor lease is never reacquired.
    private sealed class ApWaitEntry
    {
        internal string Owner;
        internal Customer Actor;
        internal ApLeaseToken Lease;
        internal TweenWait Wait;
        internal GameObject Root;
        internal object Key;
        internal bool Active;
        internal bool Executing;
    }
    private static readonly Dictionary<TweenWait, ApWaitEntry> apWaits = new Dictionary<TweenWait, ApWaitEntry>();
    private static bool apWaitUncertain;

    internal static TweenWait ScheduleApCustomerWait(Customer actor, float duration, Action callback)
    {
        if (apWaitUncertain || !APTweenEditorBridge.IsInstalled || actor == null || !TryGetApExecutingActorLease(actor, out var lease)
            || !IsApLeaseCurrent(actor, lease))
            throw new InvalidOperationException("AP wait requires an active actor lease.");
        string owner = lease.Lease.Owner;
        // A newly added component must not execute custom lifecycle hooks
        // before it has been registered. Fail closed if the reviewed type changes.
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        if (typeof(TweenWait).GetMethod("Awake", flags) != null
            || typeof(TweenWait).GetMethod("OnEnable", flags) != null
            || typeof(TweenWait).GetMethod("OnDisable", flags) != null
            || typeof(TweenWait).GetMethod("OnDestroy", flags) != null)
            throw new InvalidOperationException("AP wait lifecycle has not been reviewed.");

        // The root starts without user components; it is made inactive before
        // AddComponent, configured while inactive, then tracked before activation.
        try
        {
            if (!IsApLeaseCurrent(actor, lease)) throw new InvalidOperationException("AP wait lease lost before creation.");
            var root = new GameObject("AP owned TweenWait");
            root.SetActive(false);
            if (!IsApLeaseCurrent(actor, lease)) throw new InvalidOperationException("AP wait lease lost during creation.");
            var wait = root.AddComponent<TweenWait>();
            wait.enabled = false;
            var key = new object();
            wait.EditorApBind(key);
            if (wait.GetType() != typeof(TweenWait) || root.GetComponents<Component>().Length != 2
                || !IsApLeaseCurrent(actor, lease)
                || !ApTrackOwnedObject(wait, root, () => CancelApWaitForCleanup(wait, owner)))
                throw new InvalidOperationException("AP wait component could not be tracked.");
            var entry = new ApWaitEntry { Owner = owner, Actor = actor, Lease = lease,
                Wait = wait, Root = root, Key = key, Active = true };
            apWaits.Add(wait, entry);
            var guarded = CaptureApActorCallbackWithLease(actor, lease, callback);
            if (!IsApLeaseCurrent(actor, lease)) throw new InvalidOperationException("AP wait lease lost before scheduling.");
            wait.EditorApSetData(key, Mathf.Max(0.001f, duration), guarded);
            root.SetActive(true);
            if (!IsApLeaseCurrent(actor, lease) || !ReferenceEquals(wait.gameObject, root))
                throw new InvalidOperationException("AP wait lease or root changed during activation.");
            wait.enabled = true;
            return wait;
        }
        catch { apWaitUncertain = true; throw; }
    }

    private static bool IsExactApWait(ApWaitEntry entry, string owner)
        => entry != null && entry.Wait != null && entry.Root != null
            && ReferenceEquals(entry.Wait.gameObject, entry.Root)
            && string.Equals(entry.Owner, owner, StringComparison.Ordinal)
            && string.Equals(owner, apOwnershipOwner, StringComparison.Ordinal) && ApOwnerIsIntact(owner);

    private static bool SameApWaitLease(ApLeaseToken a, ApLeaseToken b)
        => string.Equals(a.Lease.Owner, b.Lease.Owner, StringComparison.Ordinal)
            && a.Lease.ObjectId == b.Lease.ObjectId && a.Lease.Generation == b.Lease.Generation;

    // Called while the actor's original lease is still valid. A currently
    // executing callback is allowed to finish, but its callback scope prevents
    // reborrow and global cleanup until the finally block has run.
    internal static bool TryCancelApActorWaits(Customer actor, ApLeaseToken lease)
    {
        if (apWaitUncertain || actor == null || !IsApLeaseCurrent(actor, lease)) return false;
        try
        {
            foreach (var entry in apWaits.Values.ToArray())
            {
                if (!ReferenceEquals(entry.Actor, actor) || !SameApWaitLease(entry.Lease, lease)) continue;
                if (!IsExactApWait(entry, lease.Lease.Owner)) { apWaitUncertain = true; return false; }
                if (!entry.Active || entry.Executing) continue;
                entry.Wait.EditorApCancelWithoutCallback(entry.Key);
                entry.Active = false;
            }
            return IsApLeaseCurrent(actor, lease);
        }
        catch { apWaitUncertain = true; return false; }
    }

    internal static void StopApWaitFromReference(TweenWait wait)
    {
        if (wait == null || !apWaits.TryGetValue(wait, out var entry)
            || !IsExactApWait(entry, entry.Owner) || !IsApLeaseCurrent(entry.Actor, entry.Lease)
            || entry.Executing)
        { apWaitUncertain = true; throw new InvalidOperationException("AP wait reference is stale or executing."); }
        if (!entry.Active) return;
        try { wait.EditorApCancelWithoutCallback(entry.Key); entry.Active = false; }
        catch { apWaitUncertain = true; throw; }
    }

    internal static void CompleteApWait(TweenWait wait)
    {
        if (wait == null || !apWaits.TryGetValue(wait, out var entry)
            || !IsExactApWait(entry, entry.Owner) || !entry.Active || entry.Executing)
        { apWaitUncertain = true; throw new InvalidOperationException("AP wait completion is not owned."); }
        // A stale lease never enters user code; the object remains tracked for
        // exact-owner cleanup and is never recycled through the global queue.
        if (!IsApLeaseCurrent(entry.Actor, entry.Lease))
        { wait.EditorApFinishCompletion(entry.Key); entry.Active = false; return; }
        if (!TryEnterApLeaseCallback(entry.Actor, entry.Lease, out var scopeId))
        { apWaitUncertain = true; throw new InvalidOperationException("AP wait callback scope unavailable."); }
        entry.Executing = true;
        try { wait.EditorApTakeCallback(entry.Key)?.Invoke(); }
        catch { apWaitUncertain = true; MarkApTweenUpdateFailed(scopeId); throw; }
        finally
        {
            entry.Executing = false;
            if (wait != null) wait.EditorApFinishCompletion(entry.Key);
            else apWaitUncertain = true;
            entry.Active = false;
            ExitApLeaseCallback(scopeId);
        }
    }

    private static void CancelApWaitForCleanup(TweenWait wait, string owner)
    {
        if (wait == null || !apWaits.TryGetValue(wait, out var entry) || !IsExactApWait(entry, owner)
            || entry.Executing) { apWaitUncertain = true; throw new InvalidOperationException("AP wait cleanup is not owned or is executing."); }
        if (!entry.Active) return;
        entry.Wait.EditorApCancelWithoutCallback(entry.Key);
        entry.Active = false;
    }

    internal static bool TryCancelAllApWaits(string owner)
    {
        if (apWaitUncertain || apOwnership == null || !ApOwnerIsIntact(owner)
            || !string.Equals(owner, apOwnershipOwner, StringComparison.Ordinal)) return false;
        try
        {
            foreach (var entry in apWaits.Values.ToArray())
            {
                if (!IsExactApWait(entry, owner) || entry.Executing) return false;
                CancelApWaitForCleanup(entry.Wait, owner);
            }
            return true;
        }
        catch { apWaitUncertain = true; return false; }
    }

    internal static bool TryConfirmApWaitsQuiescent(string owner)
    {
        if (apWaitUncertain || apOwnership == null || !ApOwnerIsIntact(owner)
            || !string.Equals(owner, apOwnershipOwner, StringComparison.Ordinal)) return false;
        foreach (var entry in apWaits.Values)
            if (!string.Equals(entry.Owner, owner, StringComparison.Ordinal) || entry.Active || entry.Executing) return false;
        return true;
    }
}
#endif
