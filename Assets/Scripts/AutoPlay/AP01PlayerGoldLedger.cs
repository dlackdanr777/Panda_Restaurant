#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using Newtonsoft.Json.Linq;
using PandaRestaurant.Editor.QAMachine.AutoPlay;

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

    internal static bool TryAddStaffUpgradeCost(long amount)
    {
        var scope = staffDebitScope;
        if (scope == null || scope.consumed || scope.amount != amount || string.IsNullOrEmpty(scope.transactionId))
        {
            if (scope != null) scope.consumed = true; // A mismatch cannot later become attributed.
            return UserInfo.TryAddMoney(amount);
        }
        scope.consumed = true; // Claim before invoking game code, including exceptions and reentry.
        return TryObserveMoney(amount, "STAFF_UPGRADE", scope.reference, scope.transactionId);
    }

    internal static void AddObservedMoney(long amount, string source, string reference, string transactionId = null)
    {
        if (!TryObserveMoney(amount, source, reference, transactionId))
            Debug.LogError("[QA] Gold mutation rejected.");
    }

    internal static bool TrySpendObservedGold(long cost, string source, string reference, string transactionId)
        => cost >= 0 && TryObserveMoney(-cost, source, reference, transactionId);

    // TryBuyGold is the game's atomic two-wallet path; its QA-only notification
    // below consumes this same short-lived source marker without another grant.
    internal static bool ObserveGoldExchange(long amount, string reference, string transactionId, Func<bool> exchange)
    {
        if (amount <= 0 || exchange == null) return false;
        var prior = pendingSource;
        var context = AP01PlayerTransactionEvidence.Enter(transactionId, "GOLD_EXCHANGE", reference);
        pendingSource = new SourceMarker { amount = amount, source = "GOLD_EXCHANGE", reference = reference, present = true };
        try { return exchange(); }
        finally { pendingSource = prior; AP01PlayerTransactionEvidence.Leave(context); }
    }

    private static bool TryObserveMoney(long amount, string source, string reference, string transactionId)
    {
        var prior = pendingSource;
        var priorContext = AP01PlayerTransactionEvidence.Enter(transactionId, source, reference);
        var current = new SourceMarker { amount = amount, source = source, reference = reference, present = true };
        pendingSource = current;
        try { return UserInfo.TryAddMoney(amount); }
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

// Immutable execution-local OR goals. This observes actual committed game
// effects; it cannot offer actions, change policy scores or mutate game data.
internal sealed class AP01TerminationConditions
{
    private static AP01TerminationConditions active;
    private readonly JObject conditions;
    private readonly int timeSeconds, customerCount, maximum;
    private readonly long goldAmount;
    private readonly string purchaseId, goldBasis;
    private readonly HashSet<CustomerVisitMember> settledVisits = new HashSet<CustomerVisitMember>();
    private readonly Dictionary<string, AP01PlayerTransactionEvidence.Event> purchaseDebits = new Dictionary<string, AP01PlayerTransactionEvidence.Event>(StringComparer.Ordinal);
    private AP01PlayerStage1Bridge bridge;
    private bool started, detached, initiallyOwned, purchaseConfirmed;
    private string purchaseTransactionId;
    private long businessIncome;
    private int unknownGrowthCredits;
    private JObject startSnapshot, targetSnapshot, finalSnapshot;
    private JObject lastCustomerCompletion;
    private JArray matched = new JArray();
    internal string Outcome { get; private set; } = "RUNNING";
    internal Action<JObject> ProgressObserved;
    internal JObject Configuration => (JObject)conditions.DeepClone();

    private AP01TerminationConditions(JObject value)
    {
        conditions = (JObject)value.DeepClone();
        timeSeconds = (int)value["timeSeconds"]; customerCount = (int)value["customerCount"];
        maximum = (int)value["maxObservationSeconds"]; goldAmount = (long)value["goldAmount"];
        purchaseId = (string)value["purchaseId"]; goldBasis = (string)value["goldBasis"];
    }

    internal static AP01TerminationConditions Parse(string json, double runLimit)
    {
        if (json == null) return null; // Preserve established legacy requests.
        if (json.Length > 4096) throw new ArgumentException("Termination configuration is too large.");
        var value = JObject.Parse(json, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        var names = new HashSet<string>(new[] { "schemaVersion", "combination", "timeSeconds", "purchaseId", "customerCount", "goldBasis", "goldAmount", "maxObservationSeconds" }, StringComparer.Ordinal);
        foreach (var property in value.Properties())
            if (!names.Remove(property.Name)) throw new ArgumentException("Unknown or duplicate termination field.");
        if (names.Count != 0 || Integer(value, "schemaVersion", 1, 1) != 1 || (string)value["combination"] != "OR")
            throw new ArgumentException("Termination requires complete schema version 1 OR conditions.");
        long time = Integer(value, "timeSeconds", 0, 3600), customers = Integer(value, "customerCount", 0, 10000);
        long amount = Integer(value, "goldAmount", 0, 1000000000), max = Integer(value, "maxObservationSeconds", 1, 3600);
        if (time > max || max != runLimit) throw new ArgumentException("Termination maximum and actual run limit must agree.");
        if (value["purchaseId"].Type != JTokenType.String || value["goldBasis"].Type != JTokenType.String)
            throw new ArgumentException("Termination product and Gold basis must be strings.");
        string id = (string)value["purchaseId"], basis = (string)value["goldBasis"];
        if (id.Length > 96) throw new ArgumentException("Termination product ID is too long.");
        foreach (char c in id) if (!char.IsLetterOrDigit(c) && c != '_' && c != '-') throw new ArgumentException("Invalid termination product ID.");
        if (basis != "business-income" && basis != "current-balance") throw new ArgumentException("Unknown termination Gold basis.");
        if (time == 0 && customers == 0 && amount == 0 && id.Length == 0) throw new ArgumentException("Select at least one termination condition.");
        return new AP01TerminationConditions(value);
    }

    private static long Integer(JObject value, string key, long min, long max)
    {
        if (value[key] == null || value[key].Type != JTokenType.Integer) throw new ArgumentException("Termination integer required: " + key);
        long number = (long)value[key];
        if (number < min || number > max) throw new ArgumentException("Termination value out of range: " + key);
        return number;
    }

    internal void Begin(AP01PlayerStage1Bridge ownedBridge)
    {
        if (started || active != null || ownedBridge == null || !ownedBridge.IsExactOwnedSession())
            throw new InvalidOperationException("Termination observation requires one exact owned growth session.");
        bridge = ownedBridge;
        if (purchaseId.Length != 0)
        {
            var item = FurnitureDataManager.Instance.GetFurnitureData(purchaseId);
            if (item == null || item.BuyPrice < 0 || item.UnlockData == null ||
                !((item.FloorType == ERestaurantFloorType.Floor1 && item.MoneyType == MoneyType.Gold) ||
                  (item.FloorType == ERestaurantFloorType.Floor2 && item.MoneyType == MoneyType.Dia)))
                throw new ArgumentException("Purchase termination requires supported registered Stage1 Gold or VIP diamond furniture: " + purchaseId);
            initiallyOwned = UserInfo.IsGiveFurniture(UserInfo.CurrentStage, purchaseId);
        }
        started = true; active = this;
        startSnapshot = Capture(0, 0);
        ProgressObserved?.Invoke((JObject)startSnapshot.DeepClone());
    }

    internal void ObserveLedger(AP01PlayerGoldLedger.Entry entry)
    {
        if (!CanObserve() || entry == null) return;
        if (entry.source == "COIN_COLLECTION" && entry.observed > 0 && entry.observed == entry.requested)
            businessIncome = checked(businessIncome + entry.observed);
        else if (entry.source == "UNATTRIBUTED" && entry.observed > 0) unknownGrowthCredits++;
    }

    internal void ObserveTransaction(AP01PlayerTransactionEvidence.Event item)
    {
        if (!CanObserve() || item == null || purchaseId.Length == 0 || initiallyOwned || item.afterStop || item.reference != purchaseId || string.IsNullOrEmpty(item.id)) return;
        if (item.kind == "BALANCE_MUTATION" && item.source == "FURNITURE_PURCHASE" && item.amount <= 0 && item.after - item.before == item.amount)
            purchaseDebits[item.id] = item;
        else if (item.kind == "GAME_CONFIRMATION" && item.source == "FURNITURE_OWNERSHIP" && item.condition && item.amount >= 0 &&
            purchaseDebits.TryGetValue(item.id, out var debit) && debit.amount == -item.amount && UserInfo.IsGiveFurniture(UserInfo.CurrentStage, purchaseId))
        { purchaseConfirmed = true; purchaseTransactionId = item.id; }
    }

    // Only the exact owned bridge calls this after invoking the existing shop
    // button and independently observing its registered price and new ownership.
    internal static void ObserveLocalDiamondPurchase(string id, int before, int after, bool owned, string transactionId)
    {
        var observer = active;
        if (observer == null || !observer.CanObserve() || observer.initiallyOwned || observer.purchaseId != id ||
            string.IsNullOrWhiteSpace(transactionId) || before < 0 || after < 0 || !owned) return;
        var item = FurnitureDataManager.Instance.GetFurnitureData(id);
        if (item == null || item.MoneyType != MoneyType.Dia || item.FloorType != ERestaurantFloorType.Floor2 ||
            item.BuyPrice < 0 || (long)before - after != item.BuyPrice || !UserInfo.IsGiveFurniture(UserInfo.CurrentStage, id)) return;
        observer.purchaseConfirmed = true; observer.purchaseTransactionId = transactionId;
    }

    // Called only after the existing normal settlement path has committed.
    // A member is a runtime visit identity, unlike a reusable customer type ID.
    internal static void ObserveSettledVisit(TableUseIdentity use, CustomerVisitMember member, string source = "NORMAL_SETTLEMENT_CALLBACK")
    {
        var observer = active;
        if (observer == null || !observer.CanObserve() || use == null || member == null || !use.SettlementCompleted ||
            use.ServiceAborted || !ReferenceEquals(member.Party, use.Party) || use.Stage != EStage.Stage1) return;
        if (observer.settledVisits.Add(member))
        {
            observer.lastCustomerCompletion = new JObject { ["source"] = source,
                ["visitCompletionSequence"] = observer.settledVisits.Count,
                ["identityBasis"] = "DISTINCT_CUSTOMER_VISIT_MEMBER_OBJECT_NOT_CUSTOMER_TYPE_ID",
                ["playSeconds"] = observer.bridge.CurrentPlaySeconds };
            observer.ProgressObserved?.Invoke(observer.Capture(observer.bridge.CurrentPlaySeconds, observer.bridge.CurrentProcessingSeconds));
        }
    }

    private bool CanObserve() => started && !detached && bridge != null && bridge.IsExactOwnedSession();

    internal bool Evaluate(APObservation observation)
    {
        if (Outcome != "RUNNING") return true;
        if (!CanObserve() || observation == null || double.IsNaN(observation.PlaySeconds) || double.IsInfinity(observation.PlaySeconds) || observation.PlaySeconds < 0)
            throw new InvalidOperationException("Termination observation unavailable.");
        var snapshot = Capture(observation.PlaySeconds, observation.ProcessingSeconds);
        var reached = new JArray();
        if (timeSeconds > 0 && observation.PlaySeconds >= timeSeconds) reached.Add("time");
        if (purchaseId.Length > 0 && (bool)snapshot["purchaseNewlyOwned"] && purchaseConfirmed) reached.Add("purchase");
        if (customerCount > 0 && settledVisits.Count >= customerCount) reached.Add("customers");
        if (goldAmount > 0 && (goldBasis == "current-balance" ? (long)snapshot["gold"] : businessIncome) >= goldAmount) reached.Add("gold");
        if (reached.Count > 0 || observation.PlaySeconds >= maximum)
        {
            Outcome = reached.Count > 0 ? "TARGET_REACHED" : "MAX_OBSERVATION_REACHED";
            matched = reached; targetSnapshot = snapshot;
            snapshot["outcome"] = Outcome;
            snapshot["matchedConditions"] = reached.DeepClone();
            ProgressObserved?.Invoke((JObject)snapshot.DeepClone());
            return true;
        }
        return false;
    }

    private JObject Capture(double play, double processing)
    {
        long gold = UserInfo.Money;
        return new JObject { ["utc"] = DateTime.UtcNow.ToString("O"), ["playSeconds"] = play, ["processingSeconds"] = processing,
            ["growthRealtimeSeconds"] = processing,
            ["clockBasis"] = "UNITY_TIME_GAME_VS_REALTIME_SAME_STAGE_BRIDGE_ORIGIN", ["outcome"] = Outcome,
            ["gold"] = gold, ["businessIncome"] = businessIncome, ["completedCustomers"] = settledVisits.Count,
            ["businessIncomeUnknownSourceCount"] = unknownGrowthCredits,
            ["lastCustomerCompletion"] = lastCustomerCompletion?.DeepClone(),
            ["businessIncomeBasis"] = "ATTRIBUTED_GROWTH_COIN_COLLECTION_ONLY_STARTING_BALANCE_AND_REWARDS_EXCLUDED",
            ["purchaseId"] = purchaseId, ["purchaseOwnedAtStart"] = initiallyOwned,
            ["purchaseNewlyOwned"] = purchaseId.Length > 0 && !initiallyOwned && UserInfo.IsGiveFurniture(UserInfo.CurrentStage, purchaseId),
            ["purchaseTransactionConfirmed"] = purchaseConfirmed, ["purchaseTransactionId"] = purchaseTransactionId,
            ["initialGoldConditionSatisfied"] = goldAmount > 0 && goldBasis == "current-balance" && (startSnapshot == null ? gold : (long)startSnapshot["gold"]) >= goldAmount };
    }

    internal JObject CurrentSnapshot() => CanObserve() ? Capture(bridge.CurrentPlaySeconds, bridge.CurrentProcessingSeconds) : finalSnapshot == null ? null : (JObject)finalSnapshot.DeepClone();
    internal void RecordExternalEnd(string outcome)
    {
        if (Outcome != "RUNNING") return;
        Outcome = outcome;
        if (CanObserve()) targetSnapshot = Capture(bridge.CurrentPlaySeconds, bridge.CurrentProcessingSeconds);
    }
    internal void FinishObservation()
    {
        if (detached) return;
        if (CanObserve()) finalSnapshot = Capture(bridge.CurrentPlaySeconds, bridge.CurrentProcessingSeconds);
        detached = true;
        if (ReferenceEquals(active, this)) active = null;
    }
    internal JObject Snapshot() => new JObject { ["schemaVersion"] = 1, ["conditions"] = Configuration, ["outcome"] = Outcome,
        ["matchedConditions"] = matched.DeepClone(), ["startSnapshot"] = startSnapshot?.DeepClone(),
        ["targetSnapshot"] = targetSnapshot?.DeepClone(), ["finalSnapshot"] = finalSnapshot?.DeepClone(),
        ["customerCompletionBasis"] = "NORMAL_SETTLEMENT_COMPLETED_DISTINCT_RUNTIME_VISIT_MEMBERS_NOT_CALLS_OR_TEAMS" };
}
#endif
