#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

// QA-only observation. Profile initialization and direct state replacement are not covered.
internal sealed class AP01PlayerGoldLedger : IDisposable
{
    [Serializable] internal sealed class Entry
    {
        public double playSeconds, processingSeconds;
        public long before, after, requested, observed;
        public int sequence;
        public string source, sourceReference;
    }
    [Serializable] internal sealed class Result
    {
        public string status, issue, scope, provenanceStatus;
        public long opening, closing, observedNet;
        public int attributedCount, unknownSourceCount, requestedDeltaMismatchCount;
        public bool closingObserved, netObserved, eventLimitReached, discontinuity;
        public Entry[] entries;
        public AP01PlayerCoinObservation.Result coinObservation;
    }
    private const int Limit = 10000;
    private readonly Func<bool> owns;
    private readonly List<Entry> entries = new List<Entry>();
    private readonly double startPlay, startProcessing;
    private readonly long opening;
    private long previous, closing, net;
    private bool active, sealedOnce, closingObserved, incomplete, overflow, limit, discontinuity;
    private int attributedCount, unknownSourceCount, requestedDeltaMismatchCount;
    private string issue;
    // Non-authoritative consumer of already committed ledger entries. A
    // consumer cannot retry, reject or change the observed game mutation.
    internal Action<Entry> EntryObserved;
    internal bool EntryObserverFailed { get; private set; }

    // A short-lived, single-use marker at selected actual game AddMoney call sites.
    // Nested and other calls are unknown unless they set their own marker.
    private struct SourceMarker { internal string source, reference; internal long amount; internal bool present; }
    [ThreadStatic] private static SourceMarker pendingSource;

    // Only an owned QA staff operation creates this scope. It is consumed at
    // the exact staff-wallet call site; other mutations remain unattributed.
    private sealed class StaffDebitScope
    {
        internal string reference, transactionId;
        internal long amount;
        internal bool consumed;
    }
    [ThreadStatic] private static StaffDebitScope staffDebitScope;

    internal static bool ObserveStaffUpgrade(string staffId, int level, long cost, Func<bool> operation)
    {
        if (operation == null) throw new ArgumentNullException(nameof(operation));
        var prior = staffDebitScope;
        staffDebitScope = new StaffDebitScope { reference = staffId,
            amount = -cost, transactionId = AP01PlayerTransactionEvidence.NewId() };
        try { return operation(); }
        finally { staffDebitScope = prior; }
    }

    internal static void AddStaffUpgradeCost(long amount)
    {
        var scope = staffDebitScope;
        if (scope == null || scope.consumed || scope.amount != amount || string.IsNullOrEmpty(scope.transactionId))
        {
            if (scope != null) scope.consumed = true; // A mismatch cannot later become attributed.
            UserInfo.AddMoney(amount);
            return;
        }
        scope.consumed = true; // Claim before invoking game code, including exceptions and reentry.
        AddObservedMoney(amount, "STAFF_UPGRADE", scope.reference, scope.transactionId);
    }

    internal static void AddObservedMoney(long amount, string source, string reference, string transactionId = null)
    {
        var prior = pendingSource;
        var priorContext = AP01PlayerTransactionEvidence.Enter(transactionId, source, reference);
        var current = new SourceMarker { amount = amount, source = source, reference = reference, present = true };
        pendingSource = current;
        try { UserInfo.AddMoney(amount); }
        finally { pendingSource = prior; AP01PlayerTransactionEvidence.Leave(priorContext); }
    }

    internal AP01PlayerGoldLedger(Func<bool> owner)
    {
        owns = owner ?? throw new ArgumentNullException(nameof(owner));
        if (!owns()) throw new InvalidOperationException("QA Gold ledger requires its exact owner.");
        opening = previous = UserInfo.Money;
        startPlay = Time.timeAsDouble; startProcessing = Time.realtimeSinceStartupAsDouble;
        active = true;
        UserInfo.QaPlayerGoldMutationObserved += Observe;
    }

    private void Observe(long before, long after, long requested)
    {
        var marker = pendingSource;
        pendingSource = default;
        try
        {
            if (!active) return;
            if (!owns()) { incomplete = true; issue = "owner-lost-during-mutation"; return; }
            if (entries.Count >= Limit) { limit = incomplete = true; issue = "event-limit"; return; }
            if (before != previous) discontinuity = true;
            long delta = checked(after - before);
            net = checked(net + delta);
            bool attributed = marker.present && marker.amount == requested && !string.IsNullOrEmpty(marker.source);
            if (attributed) attributedCount++; else unknownSourceCount++;
            if (delta != requested) requestedDeltaMismatchCount++;
            var entry = new Entry { playSeconds = Time.timeAsDouble - startPlay,
                processingSeconds = Time.realtimeSinceStartupAsDouble - startProcessing,
                before = before, after = after, requested = requested, observed = delta,
                sequence = entries.Count + 1, source = attributed ? marker.source : "UNATTRIBUTED",
                sourceReference = attributed ? marker.reference : null };
            entries.Add(entry);
            previous = after;
            try { EntryObserved?.Invoke(entry); }
            catch (Exception) { EntryObserverFailed = true; }
        }
        catch (Exception error) { incomplete = true; overflow |= error is OverflowException; issue = "mutation-observation-failed"; }
    }

    internal void Seal()
    {
        if (sealedOnce) return;
        sealedOnce = true;
        try
        {
            if (!owns()) { incomplete = true; issue = "owner-lost-at-seal"; return; }
            closing = UserInfo.Money; closingObserved = true;
            if (closing != previous || checked(closing - opening) != net) discontinuity = true;
        }
        catch (Exception error) { incomplete = true; overflow |= error is OverflowException; issue = "seal-failed"; }
        finally { Dispose(); }
    }

    internal Result Snapshot()
    {
        string status = !sealedOnce || !closingObserved || incomplete || overflow ? "INCONCLUSIVE"
            : discontinuity ? "MISMATCH" : entries.Count == 0 ? "NO_OBSERVED_TRANSACTIONS" : "OBSERVED_BALANCED";
        return new Result { status = status, issue = issue, opening = opening, closing = closing,
            closingObserved = closingObserved, observedNet = net, netObserved = entries.Count != 0 && !overflow,
            eventLimitReached = limit, discontinuity = discontinuity, entries = entries.ToArray(),
            provenanceStatus = !sealedOnce || !closingObserved || incomplete || overflow || discontinuity || unknownSourceCount != 0 || requestedDeltaMismatchCount != 0
                ? "INCONCLUSIVE" : entries.Count == 0 ? "NO_OBSERVED_TRANSACTIONS" : "CALL_SITES_OBSERVED_LIMITED",
            attributedCount = attributedCount, unknownSourceCount = unknownSourceCount,
            requestedDeltaMismatchCount = requestedDeltaMismatchCount,
            coinObservation = AP01PlayerCoinObservation.Snapshot(),
            scope = "Observed AddMoney only after synthetic profile restoration until cleanup. Selected call-site labels do not independently prove delivery, price, uniqueness or complete coverage; profile initialization and direct state replacement are not covered." };
    }
    public void Dispose()
    {
        if (!active) return;
        active = false; UserInfo.QaPlayerGoldMutationObserved -= Observe;
    }
}

// QA-only, non-authoritative observation. These IDs do not guard game behavior.
internal static class AP01PlayerCoinObservation
{
    [Serializable] internal sealed class Attempt
    {
        public long attemptId, generation, amount;
        public int instanceId;
        public bool leaseKnown, callbackObserved, returnObserved, creditStarted, creditReturned;
        public string reference;
    }
    [Serializable] internal sealed class Result
    {
        public bool incomplete, limitReached;
        public int unresolvedCount;
        public string scope;
        public Attempt[] attempts;
    }
    private sealed class Lease { internal long generation; internal bool active; internal Attempt scheduled; }
    private const int Limit = 10000;
    private static readonly Dictionary<int, Lease> leases = new Dictionary<int, Lease>();
    private static readonly List<Attempt> attempts = new List<Attempt>();
    private static long nextGeneration, nextAttempt;
    private static bool incomplete, limitReached;
    internal static void Spawned(UnityEngine.Object coin)
    {
        try {
            int id = coin.GetInstanceID();
            if (leases.TryGetValue(id, out var previous) && previous.active) incomplete = true;
            if (nextGeneration == long.MaxValue || (!leases.ContainsKey(id) && leases.Count >= Limit)) { incomplete = limitReached = true; return; }
            leases[id] = new Lease { generation = ++nextGeneration, active = true };
        } catch { incomplete = true; }
    }
    internal static void Returned(UnityEngine.Object coin)
    {
        try {
            int id = coin.GetInstanceID();
            if (!leases.TryGetValue(id, out var lease) || !lease.active) { incomplete = true; return; }
            lease.active = false;
            var a = lease.scheduled;
            if (a != null && a.generation == lease.generation && a.callbackObserved && !a.creditStarted) a.returnObserved = true;
        } catch { incomplete = true; }
    }
    internal static Attempt Begin(UnityEngine.Object coin)
    {
        try {
            if (attempts.Count >= Limit || nextAttempt == long.MaxValue) { incomplete = limitReached = true; return null; }
            int id = coin.GetInstanceID();
            bool known = leases.TryGetValue(id, out var lease) && lease.active;
            if (!known) incomplete = true;
            var a = new Attempt { attemptId = ++nextAttempt, instanceId = id, generation = known ? lease.generation : 0, leaseKnown = known };
            a.reference = "coin-attempt:" + a.attemptId + ":generation:" + a.generation;
            if (known) { if (lease.scheduled != null) incomplete = true; else lease.scheduled = a; }
            attempts.Add(a); return a;
        } catch { incomplete = true; return null; }
    }
    internal static void Callback(Attempt a) { try {
        if (a == null) { incomplete = true; return; }
        a.callbackObserved = true;
        if (!leases.TryGetValue(a.instanceId, out var lease) || !lease.active || lease.generation != a.generation || !ReferenceEquals(lease.scheduled, a)) incomplete = true;
    } catch { incomplete = true; } }
    internal static void CreditStart(Attempt a, long amount) { try { if (a != null) { a.amount = amount; a.creditStarted = true; } else incomplete = true; } catch { incomplete = true; } }
    internal static void CreditReturned(Attempt a) { try { if (a != null) a.creditReturned = true; else incomplete = true; } catch { incomplete = true; } }
    internal static string Reference(Attempt a) { try { return a == null ? null : a.reference; } catch { incomplete = true; return null; } }
    internal static Result Snapshot()
    {
        try {
            int unresolved = 0;
            foreach (var a in attempts)
                if (!a.leaseKnown || !a.callbackObserved || !a.returnObserved || !a.creditStarted || !a.creditReturned) unresolved++;
            return new Result { incomplete = incomplete || unresolved != 0, limitReached = limitReached, unresolvedCount = unresolved, attempts = attempts.ToArray(),
            scope = "QA observation only; attempt IDs and observed pool generations do not enforce ownership. Missing callbacks, unobserved early lifecycle, failed observation, and direct state changes remain inconclusive." }; }
        catch { return new Result { incomplete = true, scope = "Coin observation snapshot failed." }; }
    }
}

// Separate, bounded observation stream. This deliberately cannot promote a
// v1 report to PASS: neither full mutation coverage nor post-report callbacks
// can be proved by these in-process hooks.
internal static class AP01PlayerTransactionEvidence
{
    [Serializable] internal sealed class Event
    {
        public int sequence;
        public string kind, id, source, reference;
        public long before, after, amount;
        public bool condition, afterStop;
        public double realtime;
    }
    [Serializable] private sealed class Report
    {
        public string schema = "AP01-transaction-observation-v2", runId, status = "INCONCLUSIVE", finishReason, scope;
        public int restoreCount;
        public bool eventLimitReached, observationFailed, finishBoundaryObserved, balanceDiscontinuity,
            mutationBeforeRestore, postReportCallbacksUnknown = true;
        public Event[] events;
    }
    internal struct Context { internal string id, source, reference; }
    [ThreadStatic] private static Context context;
    private const int Limit = 10000;
    private static readonly List<Event> events = new List<Event>();
    private static bool active, failed, limit, stopping, hasBalance, balanceDiscontinuity, mutationBeforeRestore;
    private static long lastBalance;
    private static int restores;
    private static int nextSequence;
    private static string runId, finishReason;
    internal static Action<Event> EventObserved;

    internal static void Begin(string id)
    {
        try { events.Clear(); context = default; restores = 0; nextSequence = 0; failed = limit = stopping = hasBalance = balanceDiscontinuity = mutationBeforeRestore = false; lastBalance = 0; runId = id; finishReason = null; active = true; }
        catch { failed = true; active = false; }
    }
    internal static Context Enter(string id, string source, string reference)
    { var old = context; context = new Context { id = id, source = source, reference = reference }; return old; }
    internal static void Leave(Context old) { context = old; }
    internal static string NewId()
    { try { return Guid.NewGuid().ToString("N"); } catch { failed = true; return null; } }
    internal static void MarkIncomplete() { failed = true; }
    internal static void Restore(long before, long after)
    { try { if (!active) return; if (hasBalance && before != lastBalance) balanceDiscontinuity = true; restores++; hasBalance = true; lastBalance = after; Add("PROFILE_RESTORE", null, null, null, before, after, 0, true); } catch { failed = true; } }
    internal static void Mutation(long before, long after, long amount)
    { try { if (!active) return; var observed = context; context = default; if (!hasBalance) mutationBeforeRestore = true; else if (before != lastBalance) balanceDiscontinuity = true; hasBalance = true; lastBalance = after; Add("BALANCE_MUTATION", observed.id, observed.source, observed.reference, before, after, amount, true); } catch { failed = true; } }
    internal static void Confirmation(string id, string source, string reference, long amount, bool condition)
    { try { Add("GAME_CONFIRMATION", id, source, reference, 0, 0, amount, condition); } catch { failed = true; } }
    internal static void Stop(string reason)
    { try { if (!active) return; finishReason = reason; Checkpoint("BEFORE_FINISH", UserInfo.Money); stopping = true; Add("FINISH_BOUNDARY", null, reason, null, 0, 0, 0, true); } catch { failed = true; } }
    internal static void Checkpoint(string reason, long balance)
    { try { if (!active) return; if (hasBalance && lastBalance != balance) balanceDiscontinuity = true; hasBalance = true; lastBalance = balance; Add("BALANCE_CHECKPOINT", null, reason, null, balance, balance, 0, true); } catch { failed = true; } }
    private static void Add(string kind, string id, string source, string reference, long before, long after, long amount, bool condition)
    {
        if (!active) return;
        if (nextSequence == int.MaxValue) { limit = failed = true; return; }
        var item = new Event { sequence = ++nextSequence, kind = kind, id = id, source = source,
            reference = reference, before = before, after = after, amount = amount, condition = condition,
            afterStop = stopping, realtime = Time.realtimeSinceStartupAsDouble };
        try { EventObserved?.Invoke(item); } catch (Exception) { failed = true; }
        if (events.Count >= Limit) { limit = failed = true; return; }
        events.Add(item);
    }
    internal static void Emit()
    {
        try
        {
            if (!active) return;
            var report = new Report { runId = runId, restoreCount = restores, eventLimitReached = limit,
                observationFailed = failed, finishBoundaryObserved = stopping, finishReason = finishReason, balanceDiscontinuity = balanceDiscontinuity,
                mutationBeforeRestore = mutationBeforeRestore, events = events.ToArray(),
                scope = "QA hooks only. Profile restore and AddMoney are observed; direct writes elsewhere, incomplete callbacks, delayed work after report, all game resources and transaction completeness are not proven. Confirmations are call-site observations, not independent external receipts." };
            Debug.Log("AP01_PLAYER_TRANSACTION_EVIDENCE_V2 " + JsonUtility.ToJson(report));
        }
        catch { failed = true; }
        finally { active = false; }
    }
}
#endif
