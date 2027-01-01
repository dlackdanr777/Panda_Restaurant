#if UNITY_EDITOR || PANDA_QA_PLAYER
using System;
using System.Linq;
using Newtonsoft.Json.Linq;

// Data-only contract shared by the existing Editor and QA Player. It grants
// no account, wallet, payment or launch permission.
internal static class AP01QaRunSettings
{
    internal const long MaximumVirtualBudgetKrw = 1000000000;
    private static readonly string[] SpendKinds = { "GOLD_EXCHANGE", "STAFF_GACHA", "VIP_FURNITURE" };
    private static readonly string[] PurchaseFields = { "version", "enabled", "budgetKrw", "budgetUnit", "trigger", "packageSelection", "allowedSpends", "minimumGold", "diamondReserve" };

    internal static JObject DefaultTestPurchaseOptions() => new JObject {
        ["version"] = 1, ["enabled"] = false, ["budgetKrw"] = 0, ["budgetUnit"] = "PER_RUN",
        ["trigger"] = "WHEN_SUPPORTED_SPEND_BLOCKED", ["packageSelection"] = "MINIMUM_COST_TO_COVER_NEED",
        ["allowedSpends"] = new JArray(SpendKinds), ["minimumGold"] = 0, ["diamondReserve"] = 0 };

    internal static JObject ValidateTestPurchaseOptions(JObject value)
    {
        if (value == null) return DefaultTestPurchaseOptions();
        if (value.Count != PurchaseFields.Length || PurchaseFields.Any(key => value[key] == null) ||
            value["version"].Type != JTokenType.Integer || (long)value["version"] != 1 ||
            value["enabled"].Type != JTokenType.Boolean || (string)value["budgetUnit"] != "PER_RUN" ||
            (string)value["trigger"] != "WHEN_SUPPORTED_SPEND_BLOCKED" ||
            (string)value["packageSelection"] != "MINIMUM_COST_TO_COVER_NEED")
            throw new ArgumentException("Invalid local test-purchase contract.");
        foreach (string field in new[] { "budgetKrw", "minimumGold", "diamondReserve" })
            if (value[field].Type != JTokenType.Integer || (long)value[field] < 0 || (long)value[field] > MaximumVirtualBudgetKrw)
                throw new ArgumentException("Virtual budget and reserves must be bounded non-negative integers.");
        if (!(value["allowedSpends"] is JArray kinds) || kinds.Count < 1 || kinds.Count > SpendKinds.Length ||
            kinds.Any(item => item.Type != JTokenType.String || !SpendKinds.Contains((string)item, StringComparer.Ordinal)) ||
            kinds.Select(item => (string)item).Distinct(StringComparer.Ordinal).Count() != kinds.Count ||
            (!(bool)value["enabled"] && (long)value["budgetKrw"] != 0))
            throw new ArgumentException("Invalid spending scope or disabled purchase budget.");
        var clean = (JObject)value.DeepClone();
        clean["allowedSpends"] = new JArray(SpendKinds.Where(kind => kinds.Any(item => (string)item == kind)));
        return clean;
    }

    // Fixed contracts remain in the denominator when a later hop is missing.
    // The values come from this run's immutable request, never current UI state.
    internal static JObject SettingsSnapshot(JObject run)
    {
        if (run == null) throw new ArgumentNullException(nameof(run));
        return new JObject {
            ["policyId"] = run["policyId"]?.DeepClone(), ["seed"] = run["seed"]?.DeepClone(),
            ["tutorialMode"] = run["tutorialMode"]?.DeepClone(), ["skipIntro"] = run["skipIntro"]?.DeepClone(),
            ["terminationConditions"] = run["terminationConditions"]?.DeepClone(),
            ["psychologyMode"] = run["psychologyMode"]?.DeepClone(), ["soundEnabled"] = run["soundEnabled"]?.DeepClone(),
            ["uiObservationEnabled"] = run["uiObservationEnabled"]?.DeepClone(), ["executionPurpose"] = run["executionPurpose"]?.DeepClone(),
            ["loadSlot"] = run["loadSlot"]?.DeepClone(), ["saveSlot"] = run["saveSlot"]?.DeepClone(),
            ["testPurchaseEnabled"] = run["testPurchaseOptions"]?["enabled"]?.DeepClone(),
            ["budgetKrw"] = run["testPurchaseOptions"]?["budgetKrw"]?.DeepClone(),
            ["budgetUnit"] = run["testPurchaseOptions"]?["budgetUnit"]?.DeepClone() };
    }
}
#endif
