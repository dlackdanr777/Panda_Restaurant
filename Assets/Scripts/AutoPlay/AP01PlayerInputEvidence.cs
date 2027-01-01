#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

// A small immutable observation of already-loaded QA game inputs. It never
// loads a CSV, changes prices, grants currency, or reads an operating account.
internal static class AP01PlayerInputEvidence
{
    internal static JObject Capture(string outputDirectory, string runId, string buildId,
        string contentHash, string purpose, string diagnosticLabel = null, JObject commerceInput = null, JObject evaluationRules = null)
    {
        var descriptor = new JObject { ["schemaVersion"] = 1, ["runId"] = runId,
            ["status"] = "NOT_CAPTURED", ["fileName"] = "input-evidence.json" };
        try
        {
            if (string.IsNullOrEmpty(runId) || !System.Text.RegularExpressions.Regex.IsMatch(runId, "^[a-f0-9]{32}$") ||
                !Directory.Exists(outputDirectory) || (File.GetAttributes(outputDirectory) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Invalid owned run evidence directory.");
            // Called only after the existing GameData initialization. Find
            // existing managers so observation cannot create singleton objects.
            var furniture = UnityEngine.Object.FindFirstObjectByType<FurnitureDataManager>();
            var foods = UnityEngine.Object.FindFirstObjectByType<FoodDataManager>();
            var staff = UnityEngine.Object.FindFirstObjectByType<StaffDataManager>();
            if (furniture == null || foods == null || staff == null)
                throw new InvalidOperationException("Loaded input managers are not ready.");
            var furnitureRows = new JArray(furniture.GetFurnitureDataList().Where(x => x != null)
                .OrderBy(x => x.Id, StringComparer.Ordinal).Take(2048).Select(x => new JObject {
                    ["id"] = x.Id, ["name"] = x.Name, ["setId"] = x.SetId, ["type"] = x.Type.ToString(),
                    ["floor"] = x.FloorType.ToString(), ["moneyType"] = x.MoneyType.ToString(),
                    ["buyPrice"] = x.BuyPrice, ["buyScore"] = x.BuyScore, ["addScore"] = x.AddScore,
                    ["effectType"] = x.EquipEffectType.ToString(), ["effectValue"] = x.EffectValue }));
            var foodRows = new JArray(foods.GetFoodDataList().Where(x => x != null)
                .OrderBy(x => x.Id, StringComparer.Ordinal).Take(2048).Select(x => new JObject {
                    ["id"] = x.Id, ["name"] = x.Name, ["moneyType"] = x.MoneyType.ToString(),
                    ["buyPrice"] = x.BuyPrice, ["buyScore"] = x.BuyScore, ["baseSellPrice"] = x.SellPrice,
                    ["sellPricesByLevel"] = new JArray(Enumerable.Range(1, 10).Select(level => x.GetSellPrice(level))),
                    ["upgradePricesByFromLevel"] = new JArray(Enumerable.Range(0, 10).Select(level => new JObject {
                        ["fromLevel"] = level, ["price"] = x.TryGetUpgradePrice(level, out int cost) ? (JToken)new JValue(cost) : JValue.CreateNull() })),
                    ["cookingSeconds"] = x.CookingTime }));
            var staffRows = new JArray(Enum.GetValues(typeof(StaffGroupType)).Cast<StaffGroupType>()
                .Where(group => group != StaffGroupType.Length).SelectMany(group => staff.GetStaffDataList(group))
                .Where(x => x != null).GroupBy(x => x.Id, StringComparer.Ordinal).Select(group => group.First())
                .OrderBy(x => x.Id, StringComparer.Ordinal).Take(2048).Select(x => new JObject {
                    ["id"] = x.Id, ["name"] = x.Name, ["floor"] = x.FloorType.ToString(),
                    ["moneyType"] = x.MoneyType.ToString(), ["buyPrice"] = x.BuyPrice, ["buyScore"] = x.BuyScore,
                    ["maxLevel"] = x.MaxLevel,
                    ["upgrades"] = new JArray(Enumerable.Range(1, Math.Max(0, Math.Min(x.MaxLevel, StaffData.OfficialMaxLevel) - 1))
                        .Select(level => { var cost = x.GetUpgradeMoneyData(level); return new JObject {
                            ["fromLevel"] = level, ["price"] = cost == null ? (JToken)JValue.CreateNull() : new JValue(cost.Price),
                            ["moneyType"] = cost?.MoneyType.ToString(), ["minimumScore"] = x.GetUpgradeMinScore(level) }; })) }));
            var game = UnityEngine.Object.FindFirstObjectByType<GameManager>();
            var catalog = new JObject { ["furniture"] = furnitureRows, ["food"] = foodRows, ["staff"] = staffRows,
                ["loadedBaseTipMultiplier"] = game == null ? (JToken)JValue.CreateNull() : new JValue(game.TipMul),
                ["scope"] = "Loaded catalog purchase inputs and food sell prices; observed rewards remain in the same-run Gold ledger. This is not every game rule or every runtime multiplier." };
            string catalogHash = Hash(Encoding.UTF8.GetBytes(catalog.ToString(Formatting.None)));
            var evidence = new JObject { ["schemaVersion"] = 1, ["tool"] = "qa-player-input-evidence-v1",
                ["runId"] = runId, ["buildId"] = buildId, ["contentHash"] = contentHash,
                ["capturedUtc"] = DateTime.UtcNow.ToString("O"), ["capturedFrame"] = Time.frameCount,
                ["source"] = "PLAYER_LOADED_DATA", ["purpose"] = purpose, ["diagnosticLabel"] = diagnosticLabel,
                ["catalogSha256"] = catalogHash, ["catalog"] = catalog,
                ["featureScope"] = AP01FeatureScopeEvidence.Capture(outputDirectory, buildId),
                ["commerceInput"] = commerceInput?.DeepClone(),
                ["personaEvaluationRules"] = evaluationRules?.DeepClone(),
                ["accountAtCapture"] = new JObject { ["gold"] = UserInfo.Money, ["lifetimeIncome"] = UserInfo.TotalAddMoney,
                    ["stage"] = UserInfo.CurrentStage.ToString(), ["firstTutorialClear"] = UserInfo.IsFirstTutorialClear,
                    ["firstTutorialRewardGranted"] = UserInfo.FirstTutorialStartRewardGranted },
                ["scope"] = "QA-created memory account only. Capture time is explicit; this is not a full initial inventory or deterministic replay state." };
            byte[] bytes = new UTF8Encoding(false).GetBytes(evidence.ToString(Formatting.Indented) + "\n");
            if (bytes.Length > 2 * 1024 * 1024) throw new InvalidOperationException("Input snapshot exceeds the bounded size.");
            using (var file = new FileStream(Path.Combine(outputDirectory, "input-evidence.json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                file.Write(bytes, 0, bytes.Length);
            descriptor["status"] = "CAPTURED"; descriptor["source"] = "PLAYER_LOADED_DATA";
            descriptor["sha256"] = Hash(bytes); descriptor["catalogSha256"] = catalogHash;
            descriptor["capturedUtc"] = evidence["capturedUtc"]; descriptor["purpose"] = purpose;
        }
        catch (Exception error) { descriptor["reason"] = error.GetType().Name + ": " + error.Message; }
        return descriptor;
    }
    private static string Hash(byte[] bytes)
    { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
}
#endif
