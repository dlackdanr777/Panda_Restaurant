#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace PandaRestaurant.Editor.QAMachine
{
    // Product IDs are data keys, never property names: preserve their exact source spelling.
    [Serializable, JsonDictionary(NamingStrategyType = typeof(DefaultNamingStrategy))]
    public sealed class QAEconomyEarlyOwnedQuantities : Dictionary<string, int>
    {
        public QAEconomyEarlyOwnedQuantities() : base(StringComparer.Ordinal) { }
    }
    [Serializable] public sealed class QAEconomyEarlyProduct
    {
        public string Id, Name, Kind, Type, Floor, CurrencyId, UnlockCondition, CatalogPath;
        public decimal Price, RequiredScore, OwnedScore;
        public bool InitialEligible, StaticRegistered, Selected;
        public List<string> ExclusionReasons = new List<string>();
        public List<QAEconomyProvenance> Evidence = new List<QAEconomyProvenance>();
    }
    [Serializable] public sealed class QAEconomyEarlyPurchaseContract
    {
        public string Status = "BLOCKED", ContentHash, Floor = "Floor1";
        public decimal InitialScore;
        public bool PurchaseDoesNotEquip, OwnershipOnlyScore;
        public List<QAEconomyEarlyProduct> Catalog = new List<QAEconomyEarlyProduct>();
        public List<string> TargetIds = new List<string>(), InitiallyOwnedIds = new List<string>();
        public List<QAEconomySource> Sources = new List<QAEconomySource>();
        public List<QAEconomySourceFact> Facts = new List<QAEconomySourceFact>();
        public List<QAEconomyModelProblem> Issues = new List<QAEconomyModelProblem>();
    }
    [Serializable] public sealed class QAEconomyEarlyPurchaseState
    {
        public decimal Gold, BaseScore, Score;
        public string UnlockedFloor;
        public bool CanUse, CanContinueIncome;
        // Only furniture/kitchen inventory. Staff/recipes remain in the source start profile.
        public QAEconomyEarlyOwnedQuantities OwnedQuantities = new QAEconomyEarlyOwnedQuantities();
        public List<string> EquippedFurnitureIds = new List<string>(), EquippedKitchenIds = new List<string>(), IncomeBlockReasons = new List<string>();
        public List<QAEconomyModelProblem> Issues = new List<QAEconomyModelProblem>();
    }
    [Serializable] public sealed class QAEconomyEarlyPurchaseAssessment
    {
        public bool Eligible, CanPurchase, AlreadyOwned;
        public decimal MissingGold;
        public List<string> Reasons = new List<string>();
    }
    [Serializable] public sealed class QAEconomyEarlyPurchaseResult
    {
        public string Id, Outcome = "REJECTED";
        public decimal BeforeGold, AfterGold, BeforeScore, AfterScore;
        public int BeforeQuantity, AfterQuantity;
        public bool CanContinueIncome;
        public List<string> Reasons = new List<string>();
    }

    // Narrow, pure QA state projection; never invokes a game type or production purchase method.
    public static class QAEconomyEarlyPurchase
    {
        const string Furniture = "Assets/Scripts/Manager/FurnitureDataManager.cs";
        const string Kitchen = "Assets/Scripts/Manager/KitchenUtensilDataManager.cs";
        const string UI = "Assets/Scripts/UI/FurnitureUI/UIFurniture.cs";
        const string KitchenUI = "Assets/Scripts/UI/Kitchen/UIKitchen.cs";
        const string Stage = "Assets/Scripts/UserData/StageInfo.cs";
        const string Game = "Assets/Scripts/Manager/GameManager.cs";
        const string User = "Assets/Scripts/UserData/UserInfo.cs";
        const string Utility = "Assets/Scripts/Utility/Utility.cs";

        public static QAEconomyEarlyPurchaseContract ReadContract(string projectRoot, QAEconomySourceStartState start)
        {
            var c = new QAEconomyEarlyPurchaseContract(); var r = new QAEconomySourceReader(projectRoot);
            try
            {
                if (start == null || !start.CanUse || start.Issues.Count != 0) throw new InvalidDataException("Confirmed source start profile required.");
                c.InitialScore = start.Score;
                c.InitiallyOwnedIds = start.OwnedFurnitureIds.Concat(start.OwnedKitchenIds).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
                ReadRuleGuards(r, c);
                string[] furniture = { "Table", "Counter", "Rack", "Frame", "Flower", "Acc", "Wallpaper" };
                string[] kitchen = { "Cooker", "Fridge", "Cabinet", "Window", "CookTool", "KitchenRack", "Sink" };
                foreach (string type in furniture) ReadRows(r, c, start, "Furniture", type);
                foreach (string type in kitchen) ReadRows(r, c, start, "Kitchen", type);
                ReadRecipeExclusions(r, c, start);
                if (c.Catalog.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != c.Catalog.Count)
                    throw new InvalidDataException("Duplicate product ID in selected current catalogs.");
                foreach (var item in c.Catalog.Where(x => x.ExclusionReasons.Count == 0))
                {
                    if (item.Kind == "Recipe") throw new InvalidDataException("An initially eligible recipe now requires a new, explicitly reviewed purchase adapter: " + item.Id);
                    CheckResource(r, projectRoot, item);
                    item.StaticRegistered = true; item.InitialEligible = true;
                }
                c.TargetIds = c.Catalog.Where(x => x.InitialEligible).OrderBy(x => x.Price).ThenBy(x => x.Id, StringComparer.Ordinal).Take(3).Select(x => x.Id).ToList();
                foreach (var item in c.Catalog.Where(x => x.InitialEligible))
                {
                    item.Selected = c.TargetIds.Contains(item.Id);
                    if (!item.Selected) item.ExclusionReasons.Add("INITIAL_ELIGIBLE_AFTER_FIXED_FIRST_THREE");
                }
                if (c.TargetIds.Count == 0) throw new InvalidDataException("No source-confirmed initial Gold target.");
                Add(c, r, "fixed-target-policy", "AnalysisCondition", "ProductId", null, Furniture,
                    "public List<FurnitureData> GetSortFurnitureDataList", "GetSortFurnitureDataList",
                    "같은 일반 Floor1의 초기 미보유·진열·해금·평점 자격을 고정하고 가격 오름차순/ID ordinal 순 최대3개 선택. 잔액은 선택 후 별도 검사. 새 해금으로 목표를 교체하지 않는다.");
                c.Status = "READY";
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is InvalidOperationException || e is ArgumentException || e is FormatException || e is OverflowException)
            { c.Issues.Add(Problem("EARLY_PURCHASE_SOURCE_BLOCKED", e.Message)); }
            c.Sources = r.Sources.ToList(); c.ContentHash = ContractHash(c); return c;
        }

        public static QAEconomyEarlyPurchaseState CreateState(QAEconomySourceStartState start, QAEconomyEarlyPurchaseContract c)
        {
            var s = new QAEconomyEarlyPurchaseState();
            if (!ContractReady(c) || start == null || !start.CanUse || start.Issues.Count != 0)
            { s.Issues.Add(Problem("EARLY_START_BLOCKED", "시작 프로필 또는 구매 원천 계약 미확정")); return s; }
            s.Gold = start.Gold; s.Score = start.Score; s.UnlockedFloor = start.UnlockedFloor;
            s.EquippedFurnitureIds = start.EquippedFurnitureIds.ToList(); s.EquippedKitchenIds = start.EquippedKitchenIds.ToList();
            foreach (string id in start.OwnedFurnitureIds.Concat(start.OwnedKitchenIds))
            {
                if (s.OwnedQuantities.ContainsKey(id)) { s.Issues.Add(Problem("EARLY_START_DUPLICATE", id)); return s; }
                s.OwnedQuantities.Add(id, 1);
            }
            try
            {
                if (!s.OwnedQuantities.Keys.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(c.InitiallyOwnedIds))
                    throw new InvalidDataException("Fixed selection and start ownership disagree.");
                if (start.Score != c.InitialScore) throw new InvalidDataException("Fixed selection and initial source score disagree.");
                decimal owned = SumOwned(c, s.OwnedQuantities);
                s.BaseScore = checked(start.Score - owned);
                if (s.BaseScore < 0 || decimal.Truncate(s.BaseScore) != s.BaseScore || s.Score > int.MaxValue || s.Gold < 0 || s.Gold > long.MaxValue || decimal.Truncate(s.Gold) != s.Gold)
                    throw new InvalidDataException("Invalid initial Gold/base-score unit or range.");
                s.CanUse = true; RefreshIncomeCompatibility(c, s);
            }
            catch (Exception e) when (e is InvalidDataException || e is InvalidOperationException || e is OverflowException)
            { s.Issues.Add(Problem("EARLY_START_STATE", e.Message)); }
            return s;
        }

        public static QAEconomyEarlyPurchaseState CloneState(QAEconomyEarlyPurchaseState state)
            => state == null ? null : JsonConvert.DeserializeObject<QAEconomyEarlyPurchaseState>(QAEconomyStore.ToJson(state), QAEconomyStore.JsonSettings);

        public static QAEconomyEarlyPurchaseAssessment Assess(QAEconomyEarlyPurchaseContract c, QAEconomyEarlyPurchaseState s, string id)
        {
            var a = new QAEconomyEarlyPurchaseAssessment();
            if (!ContractReady(c) || s == null || !s.CanUse || s.Issues == null || s.Issues.Count != 0)
            { a.Reasons.Add("SOURCE_OR_STATE_UNCONFIRMED"); return a; }
            try
            {
                var item = c.Catalog.SingleOrDefault(x => x.Id == id);
                if (item == null || !item.InitialEligible || !item.StaticRegistered) { a.Reasons.Add("NOT_CONFIRMED_INITIAL_ELIGIBLE_PRODUCT"); return a; }
                if (s.OwnedQuantities == null || s.EquippedFurnitureIds == null || s.EquippedKitchenIds == null) throw new InvalidDataException("Required inventory/equipment state missing.");
                decimal score = checked(s.BaseScore + SumOwned(c, s.OwnedQuantities));
                if (s.BaseScore < 0 || decimal.Truncate(s.BaseScore) != s.BaseScore || score != s.Score || score > int.MaxValue)
                    a.Reasons.Add("OWNERSHIP_RECOMPUTED_SCORE_MISMATCH");
                if (s.Gold < 0 || s.Gold > long.MaxValue || decimal.Truncate(s.Gold) != s.Gold) a.Reasons.Add("GOLD_INT64_UNIT_RANGE");
                a.AlreadyOwned = s.OwnedQuantities.TryGetValue(id, out int quantity) && quantity > 0;
                if (a.AlreadyOwned) a.Reasons.Add("ALREADY_OWNED_NONREPURCHASABLE");
                if (item.CurrencyId != "Gold" || item.Price < 0 || decimal.Truncate(item.Price) != item.Price) a.Reasons.Add("GOLD_PRICE_UNCONFIRMED");
                if (item.Floor != c.Floor && item.Floor != "None") a.Reasons.Add("DISPLAY_FLOOR_CHANGED");
                if (!new[] { "Floor1", "Floor2", "Floor3" }.Contains(s.UnlockedFloor)) a.Reasons.Add("FLOOR_ACCESS_UNCONFIRMED");
                if (item.UnlockCondition != "None") a.Reasons.Add("UNSUPPORTED_UNLOCK_CONDITION");
                if (s.Score < item.RequiredScore) a.Reasons.Add("SCORE_REQUIREMENT_NOT_MET");
                a.Eligible = a.Reasons.Count == 0;
                a.MissingGold = Math.Max(0, item.Price - s.Gold);
                if (a.MissingGold > 0) a.Reasons.Add("INSUFFICIENT_GOLD");
                a.CanPurchase = a.Reasons.Count == 0;
            }
            catch (Exception e) when (e is InvalidDataException || e is InvalidOperationException || e is ArgumentException || e is OverflowException || e is NullReferenceException)
            { a.Reasons.Add("PURCHASE_STATE_INVALID: " + e.Message); a.Eligible = false; a.CanPurchase = false; }
            return a;
        }

        // Commit only after every check succeeds; failures leave the supplied QA state untouched.
        public static QAEconomyEarlyPurchaseResult Apply(QAEconomyEarlyPurchaseContract c, QAEconomyEarlyPurchaseState s, string id)
        {
            var result = new QAEconomyEarlyPurchaseResult { Id = id, BeforeGold = s?.Gold ?? 0, AfterGold = s?.Gold ?? 0,
                BeforeScore = s?.Score ?? 0, AfterScore = s?.Score ?? 0, CanContinueIncome = s?.CanContinueIncome ?? false };
            if (s?.OwnedQuantities != null && s.OwnedQuantities.TryGetValue(id ?? "", out int before)) result.BeforeQuantity = result.AfterQuantity = before;
            var assessment = Assess(c, s, id); result.Reasons.AddRange(assessment.Reasons);
            if (!assessment.CanPurchase) return result;
            try
            {
                var next = CloneState(s); var item = c.Catalog.Single(x => x.Id == id);
                next.Gold = checked(next.Gold - item.Price); next.OwnedQuantities.Add(item.Id, 1);
                next.Score = checked(next.BaseScore + SumOwned(c, next.OwnedQuantities));
                if (next.Gold < 0 || next.Score > int.MaxValue) throw new OverflowException("Post-purchase range.");
                RefreshIncomeCompatibility(c, next);
                s.Gold = next.Gold; s.Score = next.Score; s.OwnedQuantities = next.OwnedQuantities;
                s.CanContinueIncome = next.CanContinueIncome; s.IncomeBlockReasons = next.IncomeBlockReasons;
                result.AfterGold = s.Gold; result.AfterScore = s.Score; result.AfterQuantity = 1;
                result.CanContinueIncome = s.CanContinueIncome; result.Outcome = "COMMITTED";
            }
            catch (Exception e) when (e is InvalidOperationException || e is ArgumentException || e is InvalidDataException || e is OverflowException)
            { result.Reasons.Add("ATOMIC_PROJECTION_REJECTED: " + e.Message); }
            return result;
        }

        public static string ContractHash(QAEconomyEarlyPurchaseContract c)
        {
            if (c == null) return null;
            var token = JObject.FromObject(c, JsonSerializer.Create(QAEconomyStore.JsonSettings)); token.Remove("contentHash");
            return QAEconomyStore.Hash(Encoding.UTF8.GetBytes(token.ToString(Formatting.None)));
        }
        static bool ContractReady(QAEconomyEarlyPurchaseContract c) => c != null && c.Status == "READY" && c.Issues != null && c.Issues.Count == 0 && c.ContentHash == ContractHash(c);
        static decimal SumOwned(QAEconomyEarlyPurchaseContract c, Dictionary<string, int> owned)
        {
            decimal total = 0;
            foreach (var entry in owned)
            {
                var item = c.Catalog.SingleOrDefault(x => x.Id == entry.Key);
                if (item == null || (item.Kind != "Furniture" && item.Kind != "Kitchen") || entry.Value != 1)
                    throw new InvalidDataException("Unknown/unsupported inventory quantity: " + entry.Key);
                total = checked(total + item.OwnedScore); // unique source ownership list, not incremental cached score.
            }
            return total;
        }
        static void RefreshIncomeCompatibility(QAEconomyEarlyPurchaseContract c, QAEconomyEarlyPurchaseState s)
        {
            s.IncomeBlockReasons = IncomeCompatibilityIssues(c, s);
            s.CanContinueIncome = s.CanUse && s.IncomeBlockReasons.Count == 0;
        }

        // Re-evaluate immediately before another receipt; a stored readiness flag is not permission.
        public static List<string> IncomeCompatibilityIssues(QAEconomyEarlyPurchaseContract c, QAEconomyEarlyPurchaseState s)
        {
            var issues = new List<string>();
            if (!ContractReady(c) || s == null || !s.CanUse || s.Issues == null || s.Issues.Count != 0)
            { issues.Add("SOURCE_OR_PURCHASE_STATE_UNCONFIRMED"); return issues; }
            if (!c.PurchaseDoesNotEquip || !c.OwnershipOnlyScore) issues.Add("POST_PURCHASE_EFFECT_NOT_CONNECTED");
            if (s.Gold < 0 || s.Gold > long.MaxValue || decimal.Truncate(s.Gold) != s.Gold || s.BaseScore < 0 || decimal.Truncate(s.BaseScore) != s.BaseScore)
                issues.Add("SOURCE_STATE_UNIT_OR_RANGE");
            if (s.EquippedFurnitureIds == null || s.EquippedKitchenIds == null) issues.Add("REQUIRED_EQUIPMENT_STATE_MISSING");
            else if (s.EquippedFurnitureIds.Count != 0 || s.EquippedKitchenIds.Count != 0) issues.Add("EQUIPMENT_EFFECT_REQUIRES_NEW_SETTLEMENT_CONTRACT");
            try
            {
                if (s.OwnedQuantities == null || checked(s.BaseScore + SumOwned(c, s.OwnedQuantities)) != s.Score)
                    issues.Add("OWNERSHIP_RECOMPUTED_SCORE_MISMATCH");
            }
            catch (Exception e) when (e is InvalidDataException || e is InvalidOperationException || e is OverflowException)
            { issues.Add(e.Message); }
            return issues;
        }

        static void ReadRows(QAEconomySourceReader r, QAEconomyEarlyPurchaseContract c, QAEconomySourceStartState start, string kind, string type)
        {
            string path = "Assets/Resources/" + (kind == "Furniture" ? "FurnitureData" : "KitchenUtensilData") + "/CSVData/" + type + "Data.csv";
            string[] lines = r.Text(path).Split('\n');
            for (int n = 1; n < lines.Length; n++)
            {
                string line = lines[n].TrimEnd('\r'); string[] row = line.Split(',').Select(x => x.Trim()).ToArray();
                if (string.IsNullOrWhiteSpace(row[0])) continue;
                if (row.Length < (type == "Sink" ? 11 : 10)) throw new InvalidDataException("Catalog columns missing: " + path + ":" + (n + 1));
                int unlockColumn = type == "Sink" ? 10 : 9;
                var item = new QAEconomyEarlyProduct { Id = row[0], Name = row[1], Kind = kind, Type = type, CatalogPath = path,
                    OwnedScore = Integer(row[4]), RequiredScore = Integer(row[6]), Price = Integer(row[8]),
                    CurrencyId = row[7] == "코인" || row[7] == "게임 머니" ? "Gold" : "Dia",
                    Floor = Floor(row[9]), UnlockCondition = type == "Cooker" ? "None" : Unlock(row[unlockColumn]),
                    Evidence = new List<QAEconomyProvenance> { r.Evidence(path, line, type + "Data row " + row[0]) } };
                if (type == "Table" || type == "Cooker")
                {
                    var match = Regex.Match(item.Id, @"_(\d+)");
                    if (!match.Success || Integer(match.Groups[1].Value) < 1 || Integer(match.Groups[1].Value) > 5) throw new InvalidDataException("Unconfirmed table/burner type ID: " + item.Id);
                    item.Type = (type == "Table" ? "Table" : "Burner") + Integer(match.Groups[1].Value).ToString(CultureInfo.InvariantCulture);
                }
                InitialReasons(item, c, start); c.Catalog.Add(item);
            }
        }
        static void InitialReasons(QAEconomyEarlyProduct item, QAEconomyEarlyPurchaseContract c, QAEconomySourceStartState start)
        {
            if (item.CurrencyId != "Gold") item.ExclusionReasons.Add("NOT_GOLD");
            if (item.Floor != c.Floor && item.Floor != "None") item.ExclusionReasons.Add("OUTSIDE_SELECTED_GENERAL_FLOOR");
            if (c.InitiallyOwnedIds.Contains(item.Id) || start.Recipes.Any(x => x.Id == item.Id)) item.ExclusionReasons.Add("ALREADY_OWNED_AT_SELECTION");
            if (item.RequiredScore > start.Score) item.ExclusionReasons.Add("INITIAL_SCORE_REQUIREMENT_NOT_MET");
            if (item.UnlockCondition != "None") item.ExclusionReasons.Add("INITIAL_UNLOCK_NOT_CONFIRMED");
            if (item.Price < 0 || item.OwnedScore < 0 || item.RequiredScore < 0) throw new InvalidDataException("Negative catalog value: " + item.Id);
        }
        static void ReadRecipeExclusions(QAEconomySourceReader r, QAEconomyEarlyPurchaseContract c, QAEconomySourceStartState start)
        {
            const string manager = "Assets/Scripts/Manager/FoodDataManager.cs";
            Need(r, manager, "int.TryParse(row[8].Replace(\" \", \"\"), out int buyScore)", "FoodDataParse");
            Need(r, manager, "int.TryParse(row[10].Replace(\" \", \"\"), out int buyPrice)", "FoodDataParse");
            Need(r, manager, "FoodData foodData = new FoodData(", "FoodDataParse");
            Need(r, manager, "MoneyType.Gold, buyScore, buyPrice, needMiniGame, needItem", "FoodDataParse currency and conditions");
            const string path = "Assets/Resources/FoodData/FoodDataList.csv";
            string[] lines = r.Text(path).Split('\n');
            // The source loop uses data.Length-1, including its current trailing-line convention.
            for (int n = 1; n < lines.Length - 1; n++)
            {
                string line = lines[n].TrimEnd('\r'); string[] row = line.Split(','); string id = row[0].Replace(" ", "");
                if (string.IsNullOrWhiteSpace(id)) continue;
                if (row.Length < 13) throw new InvalidDataException("Recipe catalog columns missing.");
                int.TryParse(row[8].Replace(" ", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out int score);
                int.TryParse(row[10].Replace(" ", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out int price);
                var item = new QAEconomyEarlyProduct { Id = id, Name = row[1], Kind = "Recipe", Type = "Recipe", Floor = "None", CurrencyId = "Gold",
                    RequiredScore = score, Price = price, CatalogPath = path, UnlockCondition = string.IsNullOrWhiteSpace(row[7]) ? "None" : "RequiredItem",
                    Evidence = new List<QAEconomyProvenance> { r.Evidence(path, line, "FoodData row " + id) } };
                InitialReasons(item, c, start); c.Catalog.Add(item);
            }
            Add(c, r, "staff-exclusion", "Excluded", "Scope", null, "Assets/Scripts/UI/StaffUI/UIStaffPreview.cs", "DataBind.GetUnityActionValue(\"ShowStaffGachaUI\")?.Invoke();", "OnGachaButtonClicked",
                "직원 구매 버튼은 현행 뽑기 화면으로 이동한다. 직접 Gold 상품 구매 목록에 임의로 넣지 않는다.");
        }
        static void CheckResource(QAEconomySourceReader r, string projectRoot, QAEconomyEarlyProduct item)
        {
            string folder = item.Kind == "Furniture" ? "FurnitureData" : "KitchenUtensilData";
            int maxFolder = item.Kind == "Furniture" ? 68 : 48;
            string prefix = item.Id.Split('_')[0]; var candidates = new List<string>();
            for (int i = 1; i <= maxFolder; i++)
            {
                string relative = "Assets/Resources/" + folder + "/Sprites/" + i.ToString("D2", CultureInfo.InvariantCulture);
                string full = QAEconomyStore.RequireChild(Path.Combine(projectRoot, relative), projectRoot);
                QAEconomyStore.RejectReparse(full, projectRoot);
                if (!Directory.Exists(full)) continue;
                foreach (string file in Directory.GetFiles(full, "*.png", SearchOption.TopDirectoryOnly))
                    if (Path.GetFileNameWithoutExtension(file).StartsWith(prefix + "_", StringComparison.Ordinal))
                        candidates.Add(relative + "/" + Path.GetFileName(file));
            }
            Func<string, bool> chair = p => Path.GetFileNameWithoutExtension(p).Contains("의자") || Path.GetFileNameWithoutExtension(p).Contains("체어");
            var body = candidates.Where(x => !x.Contains("썸네일") && (item.Kind != "Furniture" || !chair(x))).ToArray();
            if (body.Length != 1) throw new InvalidDataException("Unambiguous resource body required: " + item.Id);
            var selected = new List<string> { body[0] };
            if (item.Type.StartsWith("Table", StringComparison.Ordinal))
            {
                var left = candidates.Where(x => chair(x) && !x.Contains("썸네일") && !x.Contains("팔걸이")
                    && (Path.GetFileNameWithoutExtension(x).Substring(prefix.Length + 1).Contains("L") || Path.GetFileNameWithoutExtension(x).Contains("좌"))).ToArray();
                if (left.Length != 1) throw new InvalidDataException("Source table requires exactly one left-chair resource: " + item.Id);
                selected.Add(left[0]);
            }
            foreach (string file in selected)
            {
                r.Text(file); Need(r, file + ".meta", "spriteMode: 1", "TextureImporter"); Need(r, file + ".meta", "textureType: 8", "TextureImporter");
                item.Evidence.Add(r.Evidence(file + ".meta", "spriteMode: 1", "static registration prerequisite"));
            }
        }
        static void ReadRuleGuards(QAEconomySourceReader r, QAEconomyEarlyPurchaseContract c)
        {
            Need(r, Furniture, "LoadFurnitureSprites(\"FurnitureData/Sprites\");", "InitData");
            Need(r, Kitchen, "LoadFurnitureSprites(\"KitchenUtensilData/Sprites\");", "InitData");
            foreach (string catalog in new[] { "TableData", "CounterData", "RackData", "FrameData", "FlowerData", "AccData", "WallpaperData" })
                Need(r, Furniture, "(basePath + \"" + catalog + "\",", "InitData current catalog binding");
            foreach (string catalog in new[] { "CookerData", "FridgeData", "CabinetData", "WindowData", "CooktoolData", "KitchenrackData", "SinkData" })
                Need(r, Kitchen, "(basePath + \"" + catalog + "\",", "InitData current catalog binding");
            Need(r, Furniture, "_furnitureDataDic.Add(id, tableData);", "TableDataParse");
            Need(r, Furniture, "_furnitureDataDic.Add(id, furnitureData);", "FurnitureDataParse");
            Need(r, Kitchen, "_kitchenUtensilDataDic.Add(id, cookerData);", "CookerDataParse");
            Need(r, Kitchen, "_kitchenUtensilDataDic.Add(id, kitchenData);", "KitchenDataParse");
            foreach (string manager in new[] { Furniture, Kitchen })
            {
                Need(r, manager, "data.FloorType == floorType || data.FloorType == ERestaurantFloorType.None", "floor display filter");
                Need(r, manager, "row[7].Trim() == \"게임 머니\" || row[7].Trim() == \"코인\" ? MoneyType.Gold : MoneyType.Dia", "currency column");
                Need(r, manager, "int.Parse(row[8].Trim())", "price column"); Need(r, manager, "int.Parse(row[6].Trim())", "score column");
                Need(r, manager, "int.Parse(row[4].Trim())", "owned score column");
                Need(r, manager, "floorStr.Contains(\"1\") || floorStr.Contains(\"일\")", "floor parser");
            }
            Need(r, Utility, "return UnlockConditionType.None;", "GetUnlockConditionType default");
            Need(r, "Assets/Scripts/Manager/UnlockConditionManager.cs", "case UnlockConditionType.None:", "GetConditionEnabled");
            foreach (string ui in new[] { UI, KitchenUI })
            {
                Need(r, ui, "data.BuyPrice < 0", "purchase rejects negative, permits zero price");
                Need(r, ui, "UnlockConditionManager.GetConditionEnabled(data.UnlockData)", "display unlock");
            }
            QAEconomySourceContracts.RequireFurniturePurchase(r.Text(UI), r.Text(User), r.Text("Assets/Scripts/AutoPlay/AP01PlayerGoldLedger.cs"));
            QAEconomySourceContracts.RequireKitchenPurchase(r.Text(KitchenUI));
            Need(r, UI, "data.BuyPrice <= 0", "free display");
            Need(r, KitchenUI, "if (UserInfo.IsGiveKitchenUtensil(stage, data.Id))", "nonrepurchasable");
            Need(r, Stage, "_giveFurnitureList.Add(data.Id);", "GiveFurniture"); Need(r, Stage, "_giveKitchenUtensilList.Add(data.Id);", "GiveKitchenUtensil");
            Need(r, Game, "furnitureDataList = UserInfo.GetGiveFurnitureDataList(UserInfo.CurrentStage);", "OnGiveFurnitureEffectCheck ordinary inventory assignment; declaration may be separate");
            Need(r, Game, "List<KitchenUtensilData> kitchenUtensilDataList = UserInfo.GetGiveKitchenUtensilDataList(UserInfo.CurrentStage);", "OnGiveKitchenUtensilEffectCheck");
            Need(r, Game, "addScore += data.AddScore;", "ownership full resummation");
            Need(r, User, "Score => GameManager.Instance.AddScore + _score", "Score");
            Need(r, Game, "_addFurnitureScore = 0;", "score reset"); Need(r, Game, "_addKitchenUtensilScore = 0;", "score reset");
            Need(r, Game, "UserInfo.OnGiveFurnitureHandler += OnGiveFurnitureEffectCheck;", "ownership score event binding");
            Need(r, Game, "UserInfo.OnGiveKitchenUtensilHandler += OnGiveKitchenUtensilEffectCheck;", "ownership score event binding");
            Need(r, Game, "FoodType kitchenFoodType = UserInfo.GetEquipKitchenUtensilFoodType(UserInfo.CurrentStage, floor);", "CheckSetDataEffect");
            Need(r, Game, "FoodType furnitureFoodType = UserInfo.GetEquipFurnitureFoodType(UserInfo.CurrentStage, floor);", "CheckSetDataEffect");
            Need(r, Game, "FurnitureData data = UserInfo.GetEquipFurniture(UserInfo.CurrentStage,", "OnEquipFurnitureEffectCheck");
            Need(r, Game, "KitchenUtensilData data = UserInfo.GetEquipKitchenUtensil(UserInfo.CurrentStage,", "OnEquipKitchenUtensilEffectCheck");
            string[] bodies = {
                Between(r.Text(UI), "private void BuyFurniture(FurnitureData data)", "protected virtual void ShowPurchaseRejected"),
                Between(r.Text(KitchenUI), "private void BuyKitchen(ShopData data)", "protected virtual void ShowPurchaseRejected"),
                Between(r.Text(Stage), "public void GiveFurniture(FurnitureData data)", "public void GiveFurniture(string id)"),
                Between(r.Text(Stage), "public void GiveKitchenUtensil(KitchenUtensilData data)", "public void GiveKitchenUtensil(string id)") };
            c.PurchaseDoesNotEquip = bodies.All(x => !Regex.IsMatch(x, @"\bSet(Null)?Equip\w*\s*\("));
            c.OwnershipOnlyScore = c.PurchaseDoesNotEquip;
            Add(c, r, "free-purchase", "SourceFact", "Gold", 0, UI, "data.BuyPrice < 0", "BuyFurniture", "가격0 WALLPAPER01은 무료 표시와 정상 구매 경로를 사용한다. 지급이나 음수 지출로 바꾸지 않는다.");
            Add(c, r, "ownership-score-resummation", "SourceFact", "Score", null, Game, "private void OnGiveFurnitureEffectCheck()", "OnGiveFurnitureEffectCheck/OnGiveKitchenUtensilEffectCheck", "거래 후 각 보유 목록 전체 AddScore를 재합산한다. 중복 상품은 소유 목록에 추가하지 않는다.");
            Add(c, r, "purchase-equipment-boundary", "DerivedValue", "State", null, UI, "private void OnEquipButtonClicked", "OnEquipButtonClicked versus BuyFurniture", "선택 구매는 소유만 추가하고 장착은 별도 액션이다. 장착/정산 변수가 바뀌어 연결할 수 없으면 다음 수입을 차단한다.");
            Add(c, r, "post-purchase-settlement", "DerivedValue", "Condition", null, Game, "private void CheckSetDataEffect", "CheckSetDataEffect", "선택 범위의 소유 점수 증가와 장착 효과를 구분한다. 장착이 비어 있으면 이 구매들 자체가 기존 메뉴/직원/스킨/가챠/가격·팁 계수를 바꾸지 않는다.");
            Add(c, r, "sink-source-column", "SourceFact", "Column", 9, Kitchen, "int maxSinkBowlCount = int.Parse(row[9].Trim());", "SinkDataParse", "Sink floor도 현행 소스는 row[9]를 읽는다. CSV 표제만 보고 row[10]으로 보정하지 않는다. 현재 초기 Gold 자격 대상 Sink는 없다.");
        }
        static string Between(string text, string a, string b)
        { int from = text.IndexOf(a, StringComparison.Ordinal), to = from < 0 ? -1 : text.IndexOf(b, from + a.Length, StringComparison.Ordinal); if (from < 0 || to < 0) throw new InvalidDataException("Source method boundary missing: " + a); return text.Substring(from, to - from); }
        static decimal Integer(string value) => int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);
        static string Floor(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Contains("전체") || value.ToLowerInvariant().Contains("all") || value.ToLowerInvariant().Contains("none")) return "None";
            if (value.Contains("1") || value.Contains("일")) return "Floor1";
            if (value.Contains("2") || value.Contains("이")) return "Floor2";
            if (value.Contains("3") || value.Contains("삼")) return "Floor3";
            return "None";
        }
        static string Unlock(string value) => new[] { "TYPE01", "TYPE02", "TYPE03", "TYPE04", "TYPE05", "TYPE06", "TYPE07" }.Contains(value) ? value : "None";
        static void Need(QAEconomySourceReader r, string path, string needle, string member) => r.RequireContains(path, needle, member);
        static QAEconomyModelProblem Problem(string code, string message) => new QAEconomyModelProblem { Code = code, Field = "EarlyPurchase", Message = message };
        static void Add(QAEconomyEarlyPurchaseContract c, QAEconomySourceReader r, string id, string classification, string unit, decimal? number, string path, string needle, string member, string text)
        { c.Facts.Add(new QAEconomySourceFact { Id = id, Classification = classification, Status = classification == "AnalysisCondition" ? "Selected" : "ConfirmedFromSource", Unit = unit, Number = number, Text = text, Condition = "05D fixed initial eligibility; same normal Floor1; no paid/ads/debug; owned inventory without equip", Evidence = new List<QAEconomyProvenance> { r.Evidence(path, needle, member) } }); }
    }
}
#endif
