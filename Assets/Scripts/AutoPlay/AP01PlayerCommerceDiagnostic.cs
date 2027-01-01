#if PANDA_QA_PLAYER && !UNITY_EDITOR && PANDA_QA_EXPERIMENTAL_ACTIONS
using System;
using System.Collections.Generic;
using System.Linq;
using Muks.BackEnd;
using Newtonsoft.Json.Linq;
using PandaRestaurant.Editor.QAMachine.AutoPlay;

// Explicit, bounded test stimulus. It uses the same local transaction service
// and bridge-offered shop actions; none of these choices count as persona evidence.
internal sealed class AP01PlayerCommerceDiagnostic : IAPDecisionPolicy
{
    private readonly IAPDecisionPolicy normal;
    private readonly AP01PlayerTestPayments payments;
    private readonly BackendManager backend;
    private readonly string mode, runId;
    private readonly Action<JObject> record;
    private bool prefixDone, completed, vipRequested;
    private const string VipId = "FLOWER11"; // Test selection from the unchanged current game catalog, not a special purchase implementation.
    internal AP01PlayerCommerceDiagnostic(string mode, string runId, IAPDecisionPolicy normal,
        AP01PlayerTestPayments payments, BackendManager backend, Action<JObject> record)
    { this.mode = mode; this.runId = runId; this.normal = normal; this.payments = payments; this.backend = backend; this.record = record; }
    private void Log(string phase, JObject facts) => record(new JObject { ["type"] = "COMMERCE_DIAGNOSTIC",
        ["recordClass"] = "DIAGNOSTIC", ["mode"] = mode, ["phase"] = phase, ["facts"] = facts,
        ["scope"] = "Explicit QA transactions; excluded from spontaneous persona assessment. No currency/price/unlock override." });
    public APDecision Choose(APObservation state, ISet<string> rejected = null)
    {
        if (!payments.CanAct) return null;
        if (state.Available.Contains(APAction.CloseStartupNotice) || state.Available.Contains(APAction.ConfirmCustomerIntroduction))
            return normal.Choose(state, rejected);
        if (!prefixDone)
        {
            // Execute only once after normal startup notices have been handled.
            prefixDone = true;
            Log("STARTING_STATE", new JObject { ["source"] = mode == "all-spends" ? "CURRENT_DEFAULT_QA_PROFILE_NO_OVERRIDES" : "OWNED_VERIFICATION_SLOT",
                ["gold"] = UserInfo.Money, ["diamonds"] = UserInfo.Dia, ["score"] = UserInfo.Score,
                ["floor2Unlocked"] = UserInfo.IsFloorValid(UserInfo.CurrentStage, ERestaurantFloorType.Floor2),
                ["commerceState"] = payments.CaptureForSlot(), ["persistentState"] = PersistentState() });
            if (mode == "all-spends")
            {
                bool purchase = payments.RequestPurchase(runId + ":controlled-package", "dia_140", "Explicit current-catalog package for three real spend paths", true);
                bool duplicate = payments.RequestPurchase(runId + ":controlled-package", "dia_140", "Duplicate request; must not pay twice", true);
                bool invalid = payments.RequestPurchase(runId + ":invalid", "not-a-product", "Unknown product rejection", true);
                bool budget = payments.RequestPurchase(runId + ":over-budget", "dia_800", "Insufficient remaining per-run budget rejection", true);
                bool exchange = payments.ExchangeGold("gold_100000", "Controlled existing 10D exchange; not business income", true);
                bool draw = payments.Draw(StaffGachaPurchaseType.Multi, "Controlled existing multi draw and duplicate handling", true);
                Log("PREFIX", new JObject { ["purchase"] = purchase, ["duplicateGranted"] = duplicate, ["invalidGranted"] = invalid,
                    ["overBudgetGranted"] = budget, ["exchange"] = exchange, ["multiDraw"] = draw });
            }
            else
            {
                var ids = payments.CaptureForSlot()["processedPurchaseIds"] as JObject;
                var old = ids?.Properties().FirstOrDefault();
                bool duplicate = old != null && payments.RequestPurchase(old.Name, (string)old.Value, "Restored purchase ID retry; no second grant", true);
                bool exchange = payments.ExchangeGold("gold_100000", "Next actual action after new-Player restore", true);
                bool draw = payments.Draw(StaffGachaPurchaseType.Single, "Existing seeded single draw after restore; observe owned-staff duplicate reward", true);
                Log("RESTORE_NEXT_ACTION", new JObject { ["previousPurchaseIdPresent"] = old != null,
                    ["duplicateGranted"] = duplicate, ["exchange"] = exchange, ["singleDraw"] = draw,
                    ["wallet"] = new JObject { ["gold"] = UserInfo.Money, ["diamonds"] = UserInfo.Dia },
                    ["persistentStateAfterActions"] = PersistentState(), ["persistedCommerce"] = payments.CaptureForSlot() });
                completed = true;
            }
            return null; // Require a fresh bridge observation after synchronous wallet changes.
        }
        if (!completed)
        {
            // Finish the existing shop transaction once opened. Its normal
            // selection/purchase/equip/close methods still validate real state.
            if (state.Available.Contains(APAction.SelectGoal) || state.Available.Contains(APAction.BuyGoal) ||
                state.Available.Contains(APAction.EquipGoal) || state.Available.Contains(APAction.CloseGoalShop))
            {
                var transaction = normal.Choose(state, rejected);
                if (transaction != null) transaction.Reason = "DIAGNOSTIC: " + transaction.Reason;
                return transaction;
            }
            var item = FurnitureDataManager.Instance.GetFurnitureData(VipId);
            if (item != null && UserInfo.IsGiveFurniture(UserInfo.CurrentStage, VipId))
            {
                var equipped = UserInfo.GetEquipFurniture(UserInfo.CurrentStage, item.FloorType, item.Type);
                if (equipped != null && equipped.Id == VipId)
                {
                    completed = true;
                    Log("VIP_PLACED", new JObject { ["productId"] = VipId, ["price"] = item.BuyPrice,
                        ["currency"] = item.MoneyType.ToString(), ["floor"] = item.FloorType.ToString(), ["owned"] = true, ["equipped"] = true });
                }
            }
            if (!completed && state.Targets.TryGetValue(APAction.OpenGoalShop, out var targets) && targets.Contains(VipId))
            {
                var decision = new APDecision { Action = APAction.OpenGoalShop, TargetId = VipId, Reason = "DIAGNOSTIC: existing VIP purchase and placement path" };
                if (rejected == null || !rejected.Contains(decision.Key)) { vipRequested = true; return decision; }
            }
        }
        // Preserve ordinary Gold/restaurant actions after this explicit test.
        // Reserve remaining diamonds for the declared save/new-Player test.
        var rest = state.Snapshot();
        rest.Available.RemoveAll(a => a == APAction.TestPurchase || a == APAction.ExchangeGold || a == APAction.StaffDraw);
        if (rest.Targets.TryGetValue(APAction.OpenGoalShop, out var goods))
            goods.RemoveAll(id => rest.FurnitureOptions.TryGetValue(id, out var f) && f.Currency == "Dia");
        return normal.Choose(rest, rejected);
    }
    internal JObject Summary() => new JObject { ["mode"] = mode, ["prefixAttempted"] = prefixDone, ["vipRequested"] = vipRequested,
        ["declaredStepsCompleted"] = completed, ["recordClass"] = "DIAGNOSTIC" };
    private JObject PersistentState()
    {
        if (!payments.CanAct || backend == null || !backend.QaOwnerPublished) throw new InvalidOperationException("Current QA owner required for commerce restore observation.");
        var staff = backend.StaffRuntime.Snapshot;
        var furniture = FurnitureDataManager.Instance.GetFurnitureData(VipId);
        var equipped = furniture == null ? null : UserInfo.GetEquipFurniture(UserInfo.CurrentStage, furniture.FloorType, furniture.Type);
        return new JObject { ["schemaVersion"] = 1, ["gold"] = UserInfo.Money, ["diamonds"] = UserInfo.Dia,
            ["pandaTokens"] = UserInfo.PandaTokens.HasValue ? new JValue(UserInfo.PandaTokens.Value) : JValue.CreateNull(),
            ["staffMode"] = backend.StaffRuntime.Mode.ToString(), ["staffCount"] = staff?.Staff.Count,
            ["staffIncomplete"] = staff == null || staff.Staff.Count > 64,
            ["staff"] = staff == null ? null : new JArray(staff.Staff.OrderBy(x => x.Id, StringComparer.Ordinal).Take(64).Select(x => new JObject { ["id"] = x.Id, ["level"] = x.Level })),
            ["staffPandaTokens"] = staff == null ? JValue.CreateNull() : new JValue(staff.PandaTokens),
            ["vip"] = new JObject { ["id"] = VipId, ["floor"] = furniture?.FloorType.ToString(),
                ["owned"] = UserInfo.IsGiveFurniture(UserInfo.CurrentStage, VipId), ["equipped"] = equipped != null && equipped.Id == VipId },
            ["scope"] = "Owned verification account: currency, acquired staff/levels/duplicate tokens and the declared VIP placement. No whole scene or account-state equivalence claim." };
    }
}
#endif
