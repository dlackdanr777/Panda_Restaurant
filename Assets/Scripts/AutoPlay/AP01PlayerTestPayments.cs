#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Muks.BackEnd;
using Newtonsoft.Json.Linq;
using UnityEngine;
using PandaRestaurant.Editor.QAMachine.AutoPlay;

// Owned local QA transactions only. No IAPManager, receipt, PaymentInfo or online transport.
internal sealed class AP01PlayerTestPayments : IDisposable
{
    internal const string Version = "qa-local-payment-v1";
    private readonly Func<bool> current;
    private readonly BackendManager backend;
    private readonly string runId, accountId, policyId;
    private readonly int thread = System.Threading.Thread.CurrentThread.ManagedThreadId, seed;
    private readonly JObject options, opening, catalog;
    private readonly Dictionary<string, string> processed = new Dictionary<string, string>(StringComparer.Ordinal);
    private readonly JArray entries = new JArray(), movements = new JArray();
    private readonly System.Random drawRandom;
    private long spent, cumulative, previousGold, netGold, netDiamonds, exchangeGold;
    private int previousDia, sequence, drawIndex;
    private bool stopped, disposed, observing, incomplete;
    private readonly bool historicalSpendUnknown;
    private string pendingId, pendingKind;
    private JObject lastWallet;
    internal bool Enabled => (bool)options["enabled"];
    internal bool CanAct => !stopped && !disposed && current() && thread == System.Threading.Thread.CurrentThread.ManagedThreadId;
    internal long GoldExchangeInflow => exchangeGold;
    internal int DiamondReserve => (int)options["diamondReserve"];
    internal long MinimumGold => (long)options["minimumGold"];
    internal JObject Options => (JObject)options.DeepClone();

    internal static JObject NormalizeOptions(JObject source) => AP01QaRunSettings.ValidateTestPurchaseOptions(source);
    internal AP01PlayerTestPayments(Func<bool> current, BackendManager backend, string runId, string accountId,
        JObject options, string policyId, int seed, JObject saved, bool legacyCommerce = false, string expectedManifestSha256 = null)
    {
        this.current = current ?? throw new ArgumentNullException(nameof(current)); this.backend = backend ?? throw new ArgumentNullException(nameof(backend));
        this.runId = runId; this.accountId = accountId; this.options = NormalizeOptions(options); this.policyId = policyId; this.seed = seed;
        drawRandom = new System.Random(unchecked(seed ^ 0x54a1f0));
        historicalSpendUnknown = legacyCommerce || saved?["historicalSpendUnknown"]?.Value<bool>() == true;
        if (!CanAct || string.IsNullOrWhiteSpace(runId) || string.IsNullOrWhiteSpace(accountId)) throw new InvalidOperationException("Current QA payment owner required.");
        if (saved != null)
        {
            if (saved["schemaVersion"]?.Value<int>() != 1 || saved["cumulativeSpentKrw"]?.Type != JTokenType.Integer || saved["processedPurchaseIds"] is not JObject ids
                || ids.Count > 4096 || ids.Properties().Any(p => string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > 200 || p.Value.Type != JTokenType.String)) throw new ArgumentException("Invalid saved QA commerce state.");
            cumulative = saved["cumulativeSpentKrw"].Value<long>(); if (cumulative < 0) throw new ArgumentException("Invalid saved virtual spend.");
            foreach (var item in ids.Properties()) processed.Add(item.Name, (string)item.Value);
        }
        catalog = CaptureAndValidateCatalog(expectedManifestSha256); opening = Wallet(); opening["cumulativeSpentKrw"] = historicalSpendUnknown ? JValue.CreateNull() : new JValue(cumulative);
        opening["knownCumulativeSpentKrw"] = cumulative; previousGold = UserInfo.Money; previousDia = UserInfo.Dia;
        UserInfo.OnChangeMoneyHandler += ObserveWallet; UserInfo.OnChangeDiaHandler += ObserveWallet; observing = true;
    }
    private static JObject CaptureAndValidateCatalog(string expectedManifestSha256)
        => ValidateBuildCatalog(Application.dataPath, expectedManifestSha256);

    // Located separately only for source-contract tests. Production uses the
    // engine's current data path and the already verified owned build digest.
    internal static JObject ValidateBuildCatalog(string dataPath, string expectedManifestSha256)
    {
        string data = Path.GetFullPath(dataPath);
        if (Path.GetFileName(data) != "PandaRestaurant-Autoplay-QA_Data" || !IsHash(expectedManifestSha256))
            throw new InvalidOperationException("Owned QA payment build context is missing.");
        AP01QaProjectPaths.RequirePlainAncestors(data);
        var build = Directory.GetParent(data);
        if (build == null || !Guid.TryParseExact(build.Name, "N", out var id) || id == Guid.Empty || id.ToString("N") != build.Name)
            throw new InvalidOperationException("Owned QA payment build ID is invalid.");
        byte[] proofBytes = ReadBoundedPlain(Path.Combine(build.FullName, "qa-build-evidence.json"));
        if (Hash(proofBytes) != expectedManifestSha256) throw new InvalidOperationException("QA payment build proof changed after ownership validation.");
        JObject proof = ParseObject(proofBytes);
        byte[] inputBytes = ReadBoundedPlain(Path.Combine(build.FullName, "game-inputs.json"));
        string inputHash = Hash(inputBytes);
        if ((string)proof["buildId"] != build.Name || (string)proof["gameInputsSha256"] != inputHash)
            throw new InvalidOperationException("QA payment game input hash binding mismatch.");
        JObject inputs = ParseObject(inputBytes);
        if ((int?)inputs["schemaVersion"] != 1 || (string)inputs["buildId"] != build.Name || !(inputs["qaPaymentCatalog"] is JObject receipt) ||
            receipt.Count != 8 || (int?)receipt["schemaVersion"] != 1 || (string)receipt["status"] != "VALID" ||
            (string)receipt["sourcePath"] != "Assets/Resources/IAPProductCatalog.json" || !IsHash((string)receipt["sourceSha256"]) ||
            (string)receipt["catalogVersion"] != PaymentProductCatalog.Version || !IsHash((string)receipt["catalogSha256"]))
            throw new InvalidOperationException("Sanitized QA payment catalog receipt is missing or unsupported.");
        var hashInput = (JObject)receipt.DeepClone(); hashInput.Remove("catalogSha256");
        if (Hash(Encoding.UTF8.GetBytes(hashInput.ToString(Formatting.None))) != (string)receipt["catalogSha256"])
            throw new InvalidOperationException("Sanitized QA payment catalog digest mismatch.");
        if (!(inputs["files"] is JArray files)) throw new InvalidOperationException("QA payment source hash list missing.");
        var source = files.OfType<JObject>().Where(x => (string)x["path"] == (string)receipt["sourcePath"]).ToArray();
        if (source.Length != 1 || (string)source[0]["sha256"] != (string)receipt["sourceSha256"])
            throw new InvalidOperationException("QA payment local source receipt is not bound to the captured game input.");
        var products = new JArray(PaymentProductCatalog.DiamondProducts.Select(x => new JObject { ["id"] = x.Id, ["priceKrw"] = x.PriceKrw, ["diamonds"] = x.Diamonds }));
        var exchanges = new JArray(PaymentProductCatalog.GoldExchanges.Select(x => new JObject { ["id"] = x.Id, ["diamondCost"] = x.DiamondCost, ["gold"] = x.Gold }));
        if (!JToken.DeepEquals(receipt["products"], products) || !JToken.DeepEquals(receipt["exchanges"], exchanges) ||
            PaymentProductCatalog.DiamondProducts.Any(x => !PaymentProductCatalog.ProductDiaMap.TryGetValue(x.Id, out int grant) || grant != x.Diamonds))
            throw new InvalidOperationException("Sanitized QA prices/grants differ from the actual shared game catalog.");
        return new JObject { ["version"] = PaymentProductCatalog.Version, ["source"] = "BUILD_BOUND_SANITIZED_LOCAL_PRICE_RECEIPT",
            ["sourcePath"] = receipt["sourcePath"].DeepClone(), ["sourceSha256"] = receipt["sourceSha256"].DeepClone(),
            ["catalogSha256"] = receipt["catalogSha256"].DeepClone(), ["buildId"] = build.Name, ["gameInputsSha256"] = inputHash,
            ["liveStorePriceVerified"] = false, ["products"] = products, ["exchanges"] = exchanges };
    }
    private static byte[] ReadBoundedPlain(string path)
    {
        AP01QaProjectPaths.RequirePlainAncestors(path);
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (stream.Length <= 0 || stream.Length > 4 * 1024 * 1024) throw new IOException("QA payment build receipt exceeds its bound.");
            var bytes = new byte[(int)stream.Length]; int offset = 0;
            while (offset < bytes.Length) { int count = stream.Read(bytes, offset, bytes.Length - offset); if (count == 0) throw new IOException("QA payment build receipt ended early."); offset += count; }
            if (stream.Length != bytes.Length) throw new IOException("QA payment build receipt changed during capture.");
            return bytes;
        }
    }
    private static JObject ParseObject(byte[] bytes)
    {
        using (var reader = new JsonTextReader(new StringReader(new UTF8Encoding(false, true).GetString(bytes))) { DateParseHandling = DateParseHandling.None, MaxDepth = 32 })
        {
            var result = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new IOException("Unexpected trailing QA payment receipt data.");
            return result;
        }
    }
    private static bool IsHash(string value) => value != null && Regex.IsMatch(value, "^[a-f0-9]{64}$");
    private static string Hash(byte[] bytes)
    { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
    internal bool Allows(string kind) => ((JArray)options["allowedSpends"]).Any(t => (string)t == kind);
    internal PaymentProductCatalog.DiamondProduct SelectTopUp(int requiredDiamonds)
    {
        if (!CanAct || !Enabled || requiredDiamonds <= UserInfo.Dia) return null;
        long remaining = (long)options["budgetKrw"] - spent;
        return PaymentProductCatalog.DiamondProducts.Where(p => p.PriceKrw <= remaining && p.Diamonds >= (long)requiredDiamonds - UserInfo.Dia
            && UserInfo.Dia <= int.MaxValue - p.Diamonds).OrderBy(p => p.PriceKrw).ThenBy(p => p.Diamonds).FirstOrDefault();
    }
    internal GachaStaffData DrawStaff(IReadOnlyList<GachaData> candidates)
    {
        if (!CanAct) throw new InvalidOperationException("Staff draw owner stopped.");
        return StaffGachaRandomSelector.Select(candidates, bound => { drawIndex++; return drawRandom.Next(bound); }, bound => { drawIndex++; return drawRandom.Next(bound); });
    }
    internal void OnStaffCommitted(StaffGachaPurchaseExecution operation)
    {
        if (!CanAct || operation == null || !operation.IsCompleted) return;
        if (operation.Plan.AccountResult.Acquisition.NewStaffIds.Count > 0) UserInfo.OnGiveStaffEvent();
        UserInfo.AddUserGachaMachineCount(operation.Plan.ResultCount);
    }
    internal bool RequestPurchase(string requestId, string productId, string reason, bool controlled = false)
    {
        if (string.IsNullOrWhiteSpace(requestId) || requestId.Length > 200) throw new ArgumentException("A bounded virtual request ID is required.");
        var product = PaymentProductCatalog.DiamondProducts.SingleOrDefault(p => p.Id == productId);
        var before = Wallet(); var row = Begin(requestId, "TEST_PURCHASE", productId, reason, controlled, before);
        if (!CanAct) return Finish(row, "CANCELLED", "QA owner stopped", before);
        if (processed.TryGetValue(requestId, out string prior)) return Finish(row, prior == productId ? "ALREADY_COMPLETED" : "REJECTED", "Duplicate virtual request; no grant", before);
        if (!Enabled || product == null || product.PriceKrw > (long)options["budgetKrw"] - spent || processed.Count >= 4096
            || UserInfo.Dia < 0 || UserInfo.Dia > int.MaxValue - (product?.Diamonds ?? 0) || cumulative > long.MaxValue - (product?.PriceKrw ?? 0))
            return Finish(row, "REJECTED", "Disabled, invalid product, budget, balance or idempotency limit", before);
        // Claim synchronously before calling any game listener. There is no asynchronous grant or retry queue.
        processed.Add(requestId, productId); spent += product.PriceKrw; cumulative += product.PriceKrw;
        row["virtualKrw"] = product.PriceKrw; row["grantedDiamonds"] = product.Diamonds;
        try { pendingId = (string)row["transactionId"]; pendingKind = "TEST_PURCHASE"; UserInfo.AddDia(product.Diamonds); }
        catch (Exception e) { incomplete = true; return Finish(row, "INDETERMINATE", e.GetType().Name, Wallet()); }
        finally { pendingId = pendingKind = null; }
        var after = Wallet(); bool valid = UserInfo.Dia == (int)before["diamonds"] + product.Diamonds;
        Persist(); return Finish(row, valid ? "COMPLETED" : "INDETERMINATE", valid ? reason : "Grant delta mismatch", after);
    }
    internal bool ExchangeGold(string id, string reason, bool controlled = false)
    {
        var before = Wallet(); var row = Begin(null, "GOLD_EXCHANGE", id, reason, controlled, before);
        var item = PaymentProductCatalog.GoldExchanges.SingleOrDefault(x => x.Id == id);
        if (!CanAct || !Allows("GOLD_EXCHANGE") || item == null || UserInfo.Dia - (long)item.DiamondCost < DiamondReserve)
            return Finish(row, !CanAct ? "CANCELLED" : "REJECTED", "Exchange unavailable or reserve", before);
        bool accepted = false; string error = null;
        try { pendingId = (string)row["transactionId"]; pendingKind = "GOLD_EXCHANGE"; accepted = AP01PlayerGoldLedger.ObserveGoldExchange(item.Gold, item.Id, pendingId, () => UserInfo.TryBuyGold(item.DiamondCost, item.Gold, out error)); }
        catch (Exception e) { incomplete = true; error = e.GetType().Name; }
        finally { ObserveWallet(); pendingId = pendingKind = null; }
        var after = Wallet(); bool valid = accepted && UserInfo.Money - (long)before["gold"] == item.Gold && UserInfo.Dia - (int)before["diamonds"] == -item.DiamondCost;
        if (valid) exchangeGold = checked(exchangeGold + item.Gold);
        Persist(); return Finish(row, valid ? "COMPLETED" : accepted ? "INDETERMINATE" : "REJECTED", error ?? reason, after);
    }
    internal bool Draw(StaffGachaPurchaseType type, string reason, bool controlled = false)
    {
        var before = Wallet(); var row = Begin(null, "STAFF_GACHA", type.ToString(), reason, controlled, before);
        if (!CanAct || !Allows("STAFF_GACHA") || !StaffGachaPurchasePlanCalculator.TryGetPolicy(type, out int cost, out _) || UserInfo.Dia - (long)cost < DiamondReserve)
            return Finish(row, !CanAct ? "CANCELLED" : "REJECTED", "Draw unavailable or reserve", before);
        bool accepted = false; StaffGachaPurchaseExecution operation = null; string error = null; int startIndex = drawIndex;
        try { pendingId = (string)row["transactionId"]; pendingKind = "STAFF_GACHA"; accepted = backend.TryStartStaffPurchase(type, out operation, out error); }
        catch (Exception e) { incomplete = true; error = e.GetType().Name; }
        finally { ObserveWallet(); pendingId = pendingKind = null; }
        row["rng"] = new JObject { ["algorithm"] = "System.Random with existing StaffGachaRandomSelector grade+staff selection", ["seed"] = seed ^ 0x54a1f0, ["startIndex"] = startIndex, ["endIndex"] = drawIndex, ["scope"] = "QA staff draw only; not whole game determinism" };
        if (operation?.Plan != null)
            row["result"] = new JObject { ["executionRequestId"] = operation.Identity.RequestId, ["costDiamonds"] = operation.Plan.DiamondCost,
                ["resultCount"] = operation.Plan.ResultCount, ["completed"] = operation.IsCompleted, ["completionCount"] = operation.CompletionCount,
                ["staff"] = new JArray(operation.Plan.AccountResult.Acquisition.Items.Select(x => new JObject { ["id"] = x.StaffId, ["rank"] = x.Rank.ToString(), ["isNew"] = x.IsNew, ["pandaTokenReward"] = x.PandaTokenReward })) };
        bool valid = accepted && operation != null && operation.IsCompleted && operation.CompletionCount == 1 && UserInfo.Dia == (int)before["diamonds"] - cost;
        Persist(); return Finish(row, valid ? "COMPLETED" : accepted ? "INDETERMINATE" : "REJECTED", error ?? reason, Wallet());
    }
    internal JObject BeginFurniture(FurnitureData item, bool equip, string reason, bool controlled = false)
    { return Begin(null, equip ? "VIP_FURNITURE_EQUIP" : "VIP_FURNITURE_PURCHASE", item.Id, reason, controlled, Wallet()); }
    internal void FinishFurniture(JObject row, FurnitureData item, bool equip, JObject placement = null)
    {
        ObserveWallet(); bool owned = UserInfo.IsGiveFurniture(UserInfo.CurrentStage, item.Id);
        var placed = UserInfo.GetEquipFurniture(UserInfo.CurrentStage, item.FloorType, item.Type);
        bool equipped = placed != null && placed.Id == item.Id;
        var before = (JObject)row["before"];
        row["result"] = new JObject { ["owned"] = owned, ["equipped"] = equipped, ["floor"] = item.FloorType.ToString(), ["currency"] = item.MoneyType.ToString(), ["price"] = item.BuyPrice,
            ["floorUnlocked"] = UserInfo.IsFloorValid(UserInfo.CurrentStage, item.FloorType), ["score"] = UserInfo.Score, ["requiredScore"] = item.BuyScore,
            ["runtimePlacement"] = placement };
        bool valid = equip ? owned && equipped && placement?["status"]?.Value<string>() == "OBSERVED_PLACED" : owned && (long)before["diamonds"] - UserInfo.Dia == item.BuyPrice;
        if (!equip && valid) AP01TerminationConditions.ObserveLocalDiamondPurchase(item.Id, (int)before["diamonds"], UserInfo.Dia, owned, (string)row["transactionId"]);
        Persist(); Finish(row, valid ? "COMPLETED" : "INDETERMINATE", valid ? "Existing game shop and placement path observed" : "Purchase or placement effect unconfirmed", Wallet());
    }
    private JObject Begin(string requestId, string kind, string id, string reason, bool controlled, JObject before)
    {
        ObserveWallet();
        if (entries.Count >= 4096) throw new InvalidOperationException("QA transaction record limit reached.");
        var row = new JObject { ["transactionId"] = runId + ":commerce:" + (++sequence), ["requestId"] = requestId,
            ["runId"] = runId, ["accountId"] = accountId, ["kind"] = kind, ["productId"] = id, ["reason"] = reason,
            ["controlled"] = controlled, ["status"] = "PREPARED", ["priceCatalogVersion"] = PaymentProductCatalog.Version, ["utc"] = DateTime.UtcNow.ToString("o"), ["before"] = before,
            ["virtualKrw"] = 0, ["grantedDiamonds"] = 0 };
        entries.Add(row); return row;
    }
    private bool Finish(JObject row, string status, string reason, JObject after)
    {
        row["status"] = status; row["reason"] = reason; row["after"] = after;
        var before = (JObject)row["before"];
        row["goldDelta"] = (long)after["gold"] - (long)before["gold"];
        row["diamondDelta"] = (long)after["diamonds"] - (long)before["diamonds"];
        row["pandaTokenDelta"] = (long)after["pandaTokens"] - (long)before["pandaTokens"];
        return status == "COMPLETED";
    }
    private JObject Wallet()
    {
        // A late rejected request may record the sealed wallet but may not
        // re-enter BackendManager.Instance or observe another profile.
        if (disposed || !current()) return lastWallet == null ? new JObject() : (JObject)lastWallet.DeepClone();
        lastWallet = new JObject { ["gold"] = UserInfo.Money, ["diamonds"] = UserInfo.Dia,
            ["pandaTokens"] = backend.StaffRuntime.Snapshot?.PandaTokens ?? 0 };
        return (JObject)lastWallet.DeepClone();
    }
    private void ObserveWallet()
    {
        if (!observing || disposed) return;
        if (thread != System.Threading.Thread.CurrentThread.ManagedThreadId || !current()) { incomplete = true; return; }
        long gold = UserInfo.Money; int dia = UserInfo.Dia;
        if (gold == previousGold && dia == previousDia) return;
        if (movements.Count >= 10000) { incomplete = true; return; }
        long dg = checked(gold - previousGold), dd = (long)dia - previousDia;
        movements.Add(new JObject { ["transactionId"] = pendingId, ["kind"] = pendingKind ?? "NORMAL_GAME_UNATTRIBUTED", ["beforeGold"] = previousGold, ["afterGold"] = gold, ["goldDelta"] = dg,
            ["beforeDiamonds"] = previousDia, ["afterDiamonds"] = dia, ["diamondDelta"] = dd, ["utc"] = DateTime.UtcNow.ToString("o") });
        netGold = checked(netGold + dg); netDiamonds = checked(netDiamonds + dd); previousGold = gold; previousDia = dia;
    }
    private void Persist() { if (CanAct) backend.RequestGameDataAutosave(); }
    internal JObject CaptureForSlot()
    {
        var ids = new JObject(); foreach (var pair in processed) ids.Add(pair.Key, pair.Value);
        return new JObject { ["schemaVersion"] = 1, ["cumulativeSpentKrw"] = cumulative, ["processedPurchaseIds"] = ids,
            ["historicalSpendUnknown"] = historicalSpendUnknown,
            ["sourceRunId"] = runId, ["priceCatalogVersion"] = PaymentProductCatalog.Version };
    }
    internal JObject Snapshot()
    {
        ObserveWallet(); var close = Wallet(); close["cumulativeSpentKrw"] = historicalSpendUnknown ? JValue.CreateNull() : new JValue(cumulative);
        close["knownCumulativeSpentKrw"] = cumulative;
        bool goldBalanced = !incomplete && (long)opening["gold"] + netGold == (long)close["gold"], diaBalanced = !incomplete && (long)opening["diamonds"] + netDiamonds == (long)close["diamonds"];
        return new JObject { ["schemaVersion"] = 1, ["kind"] = "QA_LOCAL_TEST_ONLY", ["version"] = Version,
            ["runId"] = runId, ["accountId"] = accountId, ["policyId"] = policyId, ["available"] = true, ["enabled"] = Enabled, ["options"] = options.DeepClone(),
            ["priceCatalog"] = catalog.DeepClone(), ["opening"] = opening.DeepClone(), ["closing"] = close,
            ["spentKrw"] = spent, ["cumulativeSpentKrw"] = historicalSpendUnknown ? JValue.CreateNull() : new JValue(cumulative), ["knownCumulativeSpentKrw"] = cumulative,
            ["historicalSpendUnknown"] = historicalSpendUnknown, ["goldExchangeInflow"] = exchangeGold,
            ["stopped"] = stopped, ["entries"] = entries.DeepClone(), ["currencyMovements"] = movements.DeepClone(),
            ["reconciliation"] = new JObject { ["gold"] = goldBalanced ? "OBSERVED_BALANCED" : "INCONCLUSIVE", ["diamonds"] = diaBalanced ? "OBSERVED_BALANCED" : "INCONCLUSIVE",
                ["goldObservedNet"] = netGold, ["diamondsObservedNet"] = netDiamonds, ["scope"] = "Wallet changes after restored/declared QA starting state. Exchange inflow is not business income; unidentified free rewards remain NORMAL_GAME_UNATTRIBUTED." } };
    }
    internal void Stop() { if (stopped) return; ObserveWallet(); Wallet(); stopped = true; }
    public void Dispose()
    {
        if (disposed) return; Stop(); disposed = true;
        if (observing) { UserInfo.OnChangeMoneyHandler -= ObserveWallet; UserInfo.OnChangeDiaHandler -= ObserveWallet; observing = false; }
    }
}
#endif
