#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomySettlementContract
    {
        public int SchemaVersion = 1;
        public string Status = "BLOCKED", RuleId = "05C-SINGLE-FOOD01-CUSTOMER01-V1", FoodId = "FOOD01", CustomerId = "CUSTOMER01";
        public string SourceFingerprint, ContentHash;
        public int BaseSellPrice, MaxRecipeLevel, TipCap, MinimumSatisfaction, MaximumSatisfaction;
        public float BaseTipMultiplier, NormalTipThreshold1, NormalTipThreshold2, NormalTipMultiplier1, NormalTipMultiplier2,
            TipDisabledAtOrBelow, FeverInactiveMultiplier, FeverActiveMultiplier;
        public float[] LevelPriceRatios;
        public List<QAEconomySourceFact> Facts = new List<QAEconomySourceFact>();
        public List<QAEconomySource> Sources = new List<QAEconomySource>();
        public List<string> Issues = new List<string>();
    }
    [Serializable] public sealed class QAEconomySettlementInput
    {
        public string FoodId, CustomerId, Floor, AnalysisConditionEvidence;
        public int? RecipeLevel, OrderCount, VisitCount, InitialTip;
        public decimal? Satisfaction;
        public bool? HasRecipe, DefaultTableUsable, DefaultBurnerUsable, NoSkin, NoSets, NoGacha,
            NoPriceSkills, NoTipSkills, NoEquippedFurnitureOrKitchen, FeverActive, ManualOrderServing;
    }
    [Serializable] public sealed class QAEconomySettlementResult
    {
        public string Status = "BLOCKED", RuleId, SourceFingerprint, ContractHash, InputHash;
        public int? MenuSellPrice, OrderPrice, ExpectedCoinGold, BaseTip, TipPayout, PendingTipAfter;
        public decimal ConfirmedGold;
        public List<string> Issues = new List<string>(), Trace = new List<string>();
        public List<QAEconomySourceFact> Facts = new List<QAEconomySourceFact>();
    }
    [Serializable] public sealed class QAEconomySettlementTransition
    {
        public string Phase, Outcome, Reason, ReceiptId, CollectionId;
        public decimal GoldDelta, TotalConfirmedGold, CoinAreaGold, PendingCollectionGold;
        public int TipPool, PendingTipAmount;
    }
    [Serializable] public sealed class QAEconomySettlementIncome
    {
        public QAEconomyInput Input;
        public QAEconomyModelEvent Event;
    }

    // A source interpretation adapter for one supported early condition, not a production API wrapper.
    public static class QAEconomySourceSettlement
    {
        const string Food = "Assets/Scripts/Food/FoodData.cs", Game = "Assets/Scripts/Manager/GameManager.cs",
            Customer = "Assets/Scripts/NPC/NormalCustomer.cs", Table = "Assets/Scripts/Table/TableManager.cs",
            Sat = "Assets/Scripts/Satisfaction/SatisfactionSystem.cs", Drop = "Assets/Scripts/Restaurant/DropCoinArea.cs",
            Stage = "Assets/Scripts/UserData/StageInfo.cs", Tip = "Assets/Scripts/Staff/StaffPaymentTipCalculator.cs",
            Fever = "Assets/Scripts/FeverSystem/FeverRuntimeContext.cs";

        public static QAEconomySettlementContract ReadContract(string root)
        {
            var reader = new QAEconomySourceReader(root);
            var c = new QAEconomySettlementContract();
            try
            {
                const string foodCsv = "Assets/Resources/FoodData/FoodDataList.csv";
                const string customerCsv = "Assets/Resources/CustomerData/CSVData/NormalCustomerData.csv";
                string foodRow = LineStarting(reader.Text(foodCsv), "FOOD01,");
                string customerRow = LineStarting(reader.Text(customerCsv), "CUSTOMER01,");
                var foodFields = Csv(foodRow); var customerFields = Csv(customerRow);
                if (foodFields.Count < 12 || customerFields.Count < 9) throw new InvalidDataException("Selected source CSV row has missing columns.");
                c.BaseSellPrice = Int32.Parse(foodFields[11], CultureInfo.InvariantCulture);
                if (foodFields[0] != c.FoodId || customerFields[0] != c.CustomerId || customerFields[8] != c.FoodId
                    || customerFields[7] != "무난한 손님") throw new InvalidDataException("Selected menu/customer source condition changed.");
                Add(c, reader, "food.base-price", "Gold", c.BaseSellPrice, foodCsv, foodRow, "FOOD01: 판매 가격 column 12");
                Add(c, reader, "customer.required-menu", "ID", null, customerCsv, customerRow, "CUSTOMER01: 무난한 손님 / FOOD01");
                const string foodLoader = "Assets/Scripts/Manager/FoodDataManager.cs", customerLoader = "Assets/Scripts/Manager/CustomerDataManager.cs";
                reader.RequireContains(foodLoader, "Resources.Load<TextAsset>(\"FoodData/FoodDataList\")", "live CSV resource path");
                Add(c, reader, "food.csv-binding", "Rule", null, foodLoader, "int.TryParse(row[11]", "FoodDataManager sale-price column binding");
                reader.RequireContains(customerLoader, "CustomerTendencyType tendencyType = GetTendencyType(row[7].Trim());", "customer tendency column binding");
                reader.RequireContains(customerLoader, "string requiredFood = row[8].Trim();", "customer required-food column binding");
                Add(c, reader, "customer.csv-binding", "Rule", null, customerLoader, "int visitMinScore = 0;", "Normal customer min score 0 / required-food unlock prerequisite");
                string foodText = reader.Text(Food);
                c.MaxRecipeLevel = Int32.Parse(Capture(foodText, @"MAX_LEVEL\s*=\s*(\d+)", "recipe max"), CultureInfo.InvariantCulture);
                string ratios = Capture(foodText, @"SELL_PRICE_RATIO\s*=\s*\{([^}]+)\}", "level price ratios");
                c.LevelPriceRatios = ratios.Split(',').Select(ParseFloat).ToArray();
                if (c.LevelPriceRatios.Length != c.MaxRecipeLevel || c.MaxRecipeLevel != 10)
                    throw new InvalidDataException("Unsupported recipe level table shape.");
                reader.RequireContains(Food, "level = Mathf.Clamp(level - 1, 0, MAX_LEVEL - 1)", "GetSellPrice level clamp");
                Add(c, reader, "food.level-rule", "Rule", null, Food, "return (int)(_sellPrice * SELL_PRICE_RATIO[level]);", "GetSellPrice");
                c.BaseTipMultiplier = ParseFloat(Capture(reader.Text(Game), @"BaseFoodTipMultiplier\s*=\s*([\d.]+f)", "base tip multiplier"));
                c.TipCap = Int32.Parse(Capture(reader.Text(Game), @"MaxTipVolume\s*=>\s*Math.Max\((\d+),", "minimum tip cap"), CultureInfo.InvariantCulture);
                Add(c, reader, "tip.base-multiplier", "Ratio", (decimal)c.BaseTipMultiplier, Game, "private const float BaseFoodTipMultiplier", "BaseFoodTipMultiplier");
                Add(c, reader, "tip.empty-equipment-cap", "Tip", c.TipCap, Game, "public int MaxTipVolume", "MaxTipVolume; no equipped furniture/kitchen bonuses");
                reader.RequireContains(Game, "float foodPriceMul = 1 + _foodPriceMul + (_addSetFoodPriceMul[(int)floor, (int)type] * 0.01f);", "GetFoodPriceMul");
                reader.RequireContains(Game, "foodPriceMul += (_addGachaItemAllFoodPriceMul * 0.01f) + _addGachaItemFoodPriceMulDic[type] * 0.01f;", "GetFoodPriceMul");
                reader.RequireContains(Game, "foodPriceMul += _foodTypePriceMul[(int)type] * 0.01f;", "GetFoodPriceMul");
                reader.RequireContains(Game, "return foodPriceMul * staffSkillMultiplier;", "GetFoodPriceMul");
                Add(c, reader, "price.zero-effects", "Rule", null, Game, "public float GetFoodPriceMul", "GetFoodPriceMul: all selected additions zero, skill multiplier one");
                Add(c, reader, "price.set-effects", "Rule", null, Game, "private void CheckSetDataEffect", "CheckSetDataEffect: enabled set types only");
                reader.RequireContains(Game, "_foodPriceMul = 0;", "ChanceScene reset");
                reader.RequireContains(Customer, "_currentFoodPriceMul = 1;", "SetData no-skin initial multiplier");
                reader.RequireContains(Customer, "_orderCount = 1;", "SetData initial order count");
                Add(c, reader, "customer.initial-price-and-orders", "Rule", null, Customer, "_currentFoodPriceMul = 1;", "SetData / ApplySkinEffect; selected no skin");
                const string normalData = "Assets/Scripts/NPC/NormalCustomerData.cs";
                reader.RequireContains(normalData, "AddFood(_requiredDish);", "GetRandomOrderFood");
                reader.RequireContains(normalData, "if(food.Key <= visitCount)", "GetRandomOrderFood visit menu threshold");
                Add(c, reader, "customer.menu-list", "Rule", null, normalData, "public FoodData GetRandomOrderFood()", "Required menu FOOD01; visit count below first 25-menu threshold");
                string satText = reader.Text(Sat);
                const string constants = "Assets/Scripts/Utility/ConstValue.cs";
                c.MinimumSatisfaction = Int32.Parse(Capture(reader.Text(constants), @"MIN_SATISFACTION\s*=\s*(-?\d+)", "minimum satisfaction"), CultureInfo.InvariantCulture);
                c.MaximumSatisfaction = Int32.Parse(Capture(reader.Text(constants), @"MAX_SATISFACTION\s*=\s*(-?\d+)", "maximum satisfaction"), CultureInfo.InvariantCulture);
                Add(c, reader, "satisfaction.range", "Satisfaction", null, constants, "public const int MIN_SATISFACTION", "Source satisfaction clamp limits");
                c.TipDisabledAtOrBelow = ParseFloat(Capture(satText, @"if \(_satisfaction <= (-?\d+)\)\s*return 0", "tip zero boundary"));
                c.NormalTipThreshold1 = ParseFloat(Capture(satText, @"Normal && (\d+) <= _satisfaction", "normal lower threshold"));
                c.NormalTipThreshold2 = ParseFloat(Capture(satText, @"Normal && (\d+) <= _satisfaction\)\s*return 1\.05f", "normal upper threshold"));
                c.NormalTipMultiplier1 = ParseFloat(Capture(satText, @"_satisfaction < 30\)\s*return ([\d.]+f)", "normal lower multiplier"));
                c.NormalTipMultiplier2 = ParseFloat(Capture(satText, @"Normal && 30 <= _satisfaction\)\s*return ([\d.]+f)", "normal upper multiplier"));
                Add(c, reader, "tip.satisfaction", "Rule", null, Sat, "public float AddCustomerTipMul", "Normal tendency boundaries and float multipliers");
                reader.RequireContains(Sat, "if (tendencyType != CustomerTendencyType.Normal && _satisfaction <= -26)", "Normal tendency accepts the selected state");
                reader.RequireContains(Table, "int totalPrice = CalculateSingleOrderPrice(cookingData.Price, data.CurrentCustomer.CurrentFoodPriceMul, GameManager.Instance.GetFoodPriceMul(data.FloorType, foodData.FoodType));", "single order price call");
                reader.RequireContains(Table, "=> (int)(cookingPrice * customerMultiplier * restaurantMultiplier);", "shared production single-order float arithmetic");
                reader.RequireContains(Table, "int tip = CalculateSingleOrderTip(foodData.GetSellPrice(foodLevel), GameManager.Instance.TipMul, _satisfactionSystem.AddCustomerTipMul(data.CurrentCustomer.NormalCustomerData.TendencyType));", "single order tip call");
                reader.RequireContains(Table, "=> Mathf.FloorToInt(menuPrice * baseTipMultiplier * satisfactionMultiplier);", "shared production single-order tip floor");
                reader.RequireContains(Table, "int foodPrice = (int)(data.TotalPrice * feverFoodPriceMultiplier);", "StartCoinAnime");
                Add(c, reader, "settlement.float-truncation", "Rule", null, Table, "private static int CalculateSingleOrderPrice", "OnCustomerSeating invokes shared production Single intermediates then truncation; per order");
                Add(c, reader, "settlement.drop-not-wallet", "Rule", null, Table, "private void StartCoinAnime", "Fever multiplication then int truncation; DropCoin is still pending");
                reader.RequireContains(Table, "if (!use.IsCurrent(data) || use.SettlementCompleted) return;", "tip completion current-use guard");
                Add(c, reader, "tip.completion-boundary", "Rule", null, Table, "UserInfo.AddTip(paymentStage, finalPaymentTip);", "EndEat separate delayed current-use callback; not coin callback");
                c.FeverActiveMultiplier = ParseFloat(Capture(reader.Text(Fever), @"ActiveMultiplier\s*=\s*([\d.]+f)", "fever active"));
                c.FeverInactiveMultiplier = ParseFloat(Capture(reader.Text(Fever), @"return IsActive \? ActiveMultiplier : ([\d.]+f)", "fever inactive"));
                Add(c, reader, "fever.inactive", "Ratio", (decimal)c.FeverInactiveMultiplier, Fever, "return IsActive ? ActiveMultiplier :", "GetActiveMultiplier; selected inactive");
                reader.RequireContains(Tip, "double multiplier = 1d + (double)safePercent * 0.01d;", "tip payout bonus");
                reader.RequireContains(Tip, "double calculated = Math.Floor((double)baseTip * multiplier);", "tip payout floor");
                Add(c, reader, "tip.payout-separate", "Rule", null, Tip, "internal static int CalculateFoodPaymentTipPayout", "No tip payout skill selected, baseTip retained");
                Add(c, reader, "tip.pool-not-wallet", "Rule", null, Stage, "_tip = Mathf.Clamp(_tip + value, 0, GameManager.Instance.MaxTipVolume);", "AddTip / separate manual TipCollection excluded");
                reader.RequireContains(Stage, "UserInfo.AddMoney(addMoneyValue);", "TipCollection distinct wallet path");
                reader.RequireContains(Drop, "if (_coinList.Count <= 0)", "GiveCoin requires represented coins");
                reader.RequireContains(Drop, "if (collected) return;", "closure-local duplicate guard");
                reader.RequireContains(Drop, "collected = true;", "claim before account check");
                reader.RequireContains(Drop, "backend.IsCurrentGameDataQuery(account)", "account identity condition");
                reader.RequireContains(Drop, "long collectedAmount = currentMoney / currentCoinCount", "coin callback quotient/remainder amount");
                reader.RequireContains(Drop, "UserInfo.AddMoney(collectedAmount);", "ordinary coin callback credit");
                Add(c, reader, "collection.commit", "Rule", null, Drop, "public void GiveCoin()", "request clears area; current account + completed individual callback credits its share");
                Add(c, reader, "wallet.credit", "Rule", null, "Assets/Scripts/UserData/UserInfo.cs", "public static void AddMoney(long value)", "Gold and positive-income counters; no durable save claim");
                const string tablePolicy = "Assets/Scripts/Table/TablePartyFurniture.cs";
                reader.RequireContains(tablePolicy, "table.TableType == TableType.Table1", "default Table1 usable");
                Add(c, reader, "default.table1", "Condition", null, tablePolicy, "internal static bool HasUsableFurniture", "Table1 does not require owned TABLE01_01");
                const string kitchen = "Assets/Scripts/Kitchen/KitchenUtensilGroup.cs";
                reader.RequireContains(kitchen, "_burnerDatas[0].IsUsable = true;", "default Burner1 usable");
                reader.RequireContains(kitchen, "assignedStaff != null", "cooking permits absent chef");
                Add(c, reader, "default.burner1", "Condition", null, kitchen, "_burnerDatas[0].IsUsable = true;", "Burner1 usable; assigned staff bonus conditional, manual order/serving selected");
                const string staffAsset = "Assets/Resources/StaffData/STAFF11.asset";
                const string skillAsset = "Assets/Scripts/Datas/Staff/Skill/Staff11Skill.asset";
                reader.RequireContains(staffAsset, "guid: 1d8e75a245d829746a56f25dd94ba341", "STAFF11 skill binding");
                reader.RequireContains(skillAsset, "guid: bf5d980aca037364c901cd340ed824c5", "STAFF11 customer-call skill class binding");
                Add(c, reader, "staff11.skill-guid", "ID", null, skillAsset + ".meta", "guid: 1d8e75a245d829746a56f25dd94ba341", "Skill asset reference identity");
                Add(c, reader, "staff11.skill-class-guid", "ID", null, "Assets/Scripts/Staff/StaffSkill/TouchAddCustomerButtonSkill.cs.meta", "guid: bf5d980aca037364c901cd340ed824c5", "Referenced class identity");
                Add(c, reader, "staff11.skill-binding", "Condition", null, staffAsset, "_skill:", "STAFF11 references customer call skill");
                Add(c, reader, "staff11.skill-class", "Condition", null, skillAsset, "m_Script:", "TouchAddCustomerButtonSkill");
                Add(c, reader, "staff11.no-price-effect", "Rule", null, "Assets/Scripts/Staff/StaffSkill/TouchAddCustomerButtonSkill.cs", "customerController.AddTabCount();", "Customer call effect, no food price/tip multiplier");
                const string registry = "Assets/Scripts/Staff/StaffSkill/StaffSkillEffectRegistry.cs";
                reader.RequireContains(registry, "return 1f + GetHighestPercent(effectType) * 0.01f;", "empty price skill registry multiplier");
                Add(c, reader, "staff.empty-price-registry", "Rule", null, registry, "public float GetMultiplier", "No price skill effect -> multiplier one");
                c.Status = "READY";
            }
            catch (Exception error) when (error is IOException || error is FormatException || error is ArgumentException || error is OverflowException)
            { c.Issues.Add(error.GetType().Name + ": " + error.Message); }
            c.Sources = reader.Sources.ToList();
            c.SourceFingerprint = QAEconomyStore.Hash(Encoding.UTF8.GetBytes(String.Join("\n", c.Sources.OrderBy(x => x.Path, StringComparer.Ordinal).Select(x => x.Path + "|" + x.Sha256))));
            c.ContentHash = ContractHash(c);
            return c;
        }

        public static QAEconomySettlementInput CreateEarlyCondition(QAEconomySettlementContract c)
            => new QAEconomySettlementInput { FoodId = c.FoodId, CustomerId = c.CustomerId, Floor = "Floor1", RecipeLevel = 1,
                OrderCount = 1, VisitCount = 0, InitialTip = 0, Satisfaction = 0, HasRecipe = true, DefaultTableUsable = true,
                DefaultBurnerUsable = true, NoSkin = true, NoSets = true, NoGacha = true, NoPriceSkills = true, NoTipSkills = true,
                NoEquippedFurnitureOrKitchen = true, FeverActive = false, ManualOrderServing = true,
                AnalysisConditionEvidence = "05C selected first post-skip meal: owned FOOD01 level 1, CUSTOMER01 first visit, default Table1/Burner1, STAFF11 call skill only; no skin/set/gacha/price/tip skill; normal tendency satisfaction 0; fever inactive; manual order and serving complete before timeout. This is a fixed analysis condition, not observed play or an average." };

        public static QAEconomySettlementResult Evaluate(QAEconomySettlementContract c, QAEconomySettlementInput input)
        {
            var r = new QAEconomySettlementResult { RuleId = c?.RuleId, SourceFingerprint = c?.SourceFingerprint, ContractHash = c?.ContentHash,
                InputHash = QAEconomyStore.Hash(Encoding.UTF8.GetBytes(QAEconomyStore.ToJson(input))) };
            if (c == null || c.Status != "READY" || c.ContentHash != ContractHash(c)) r.Issues.Add("RULE_SOURCE_NOT_READY_OR_CHANGED");
            if (input == null) r.Issues.Add("CONDITION_REQUIRED");
            if (r.Issues.Count != 0) return r;
            if (input.FoodId != c.FoodId || input.CustomerId != c.CustomerId || input.Floor != "Floor1") r.Issues.Add("UNSUPPORTED_MENU_CUSTOMER_FLOOR");
            if (input.RecipeLevel != 1 || input.OrderCount != 1 || input.VisitCount < 0 || input.VisitCount >= 25 || !input.VisitCount.HasValue)
                r.Issues.Add("EARLY_MENU_LEVEL_ORDER_OR_VISIT_CONDITION");
            if (!input.Satisfaction.HasValue || input.Satisfaction < c.MinimumSatisfaction || input.Satisfaction > c.MaximumSatisfaction) r.Issues.Add("SATISFACTION_REQUIRED_SOURCE_RANGE");
            if (!input.InitialTip.HasValue || input.InitialTip < 0 || input.InitialTip > c.TipCap) r.Issues.Add("TIP_POOL_REQUIRED_RANGE");
            if (input.HasRecipe != true || input.DefaultTableUsable != true || input.DefaultBurnerUsable != true || input.ManualOrderServing != true)
                r.Issues.Add("MEAL_RECIPE_TABLE_BURNER_OR_MANUAL_SERVICE_UNCONFIRMED");
            if (input.NoSkin != true || input.NoSets != true || input.NoGacha != true || input.NoPriceSkills != true || input.NoTipSkills != true
                || input.NoEquippedFurnitureOrKitchen != true || input.FeverActive != false)
                r.Issues.Add("SELECTED_ZERO_EFFECT_OR_INACTIVE_FEVER_CONDITION_REQUIRED");
            if (String.IsNullOrWhiteSpace(input.AnalysisConditionEvidence)) r.Issues.Add("ANALYSIS_CONDITION_EVIDENCE_REQUIRED");
            if (r.Issues.Count != 0) return r;
            try
            {
                int menu = MenuSellPriceForLevel(c, input.RecipeLevel.Value);
                // Preserve the original float storage and left-associated operations before conversion.
                float cookingPrice = menu;
                float customerMultiplier = 1f, restaurantMultiplier = 1f;
                float priceValue = cookingPrice * customerMultiplier;
                priceValue *= restaurantMultiplier;
                int orderPrice = SafeTruncate(priceValue);
                float coinValue = orderPrice * c.FeverInactiveMultiplier;
                int coin = SafeTruncate(coinValue);
                float tipValue = menu * c.BaseTipMultiplier;
                tipValue *= NormalTipMultiplier(c, (float)input.Satisfaction.Value);
                int baseTip = SafeFloor(tipValue);
                // StaffPaymentTipCalculator with source-confirmed zero bonus: double floor, then Int32 bound.
                double payout = Math.Floor((double)baseTip * (1d + 0d * .01d));
                int tip = payout <= 0 ? 0 : payout >= Int32.MaxValue ? Int32.MaxValue : (int)payout;
                int pool = input.InitialTip.Value >= c.TipCap ? input.InitialTip.Value : Math.Min(c.TipCap, checked(input.InitialTip.Value + tip));
                r.MenuSellPrice = menu; r.OrderPrice = orderPrice; r.ExpectedCoinGold = coin;
                r.BaseTip = baseTip; r.TipPayout = tip; r.PendingTipAfter = pool; r.Status = "READY";
                r.Trace.Add("GetSellPrice: clamp(level-1,0," + (c.MaxRecipeLevel - 1) + "), Single base*ratio -> truncation = " + menu);
                r.Trace.Add("CookingData.Price Single; price * customer 1 * restaurant 1 -> Int32 truncation = " + orderPrice);
                r.Trace.Add("StartCoinAnime: TotalPrice * inactive fever " + c.FeverInactiveMultiplier.ToString("R", CultureInfo.InvariantCulture) + " -> Int32 truncation = " + coin + " pending Gold; wallet unchanged");
                r.Trace.Add("Tip: Single menu*baseTipMultiplier*satisfactionMultiplier -> floor; separate payout floor -> " + tip + "; capped pending tip pool " + pool + "; manual tip collection excluded");
                r.Trace.Add("Collection policy: one initially empty coin area, exactly one represented coin, current account and completed callback; no automatic wallet credit during pricing or drop.");
                r.Facts.Add(new QAEconomySourceFact { Id = "settlement.expected-coin", Classification = "DerivedValue", Status = "Known", Unit = "Gold", Number = coin,
                    Text = "Pending drop amount; not yet wallet income", Condition = input.AnalysisConditionEvidence, Evidence = c.Facts.SelectMany(x => x.Evidence).ToList() });
            }
            catch (Exception error) when (error is OverflowException || error is ArgumentException)
            { r.Issues.Add("SOURCE_NUMERIC_RANGE: " + error.Message); }
            return r;
        }

        public static int MenuSellPriceForLevel(QAEconomySettlementContract c, int level)
        {
            if (c == null || c.Status != "READY" || c.ContentHash != ContractHash(c)) throw new InvalidDataException("Source contract unavailable or changed.");
            int index = level <= 1 ? 0 : level >= c.MaxRecipeLevel ? c.MaxRecipeLevel - 1 : level - 1;
            return SafeTruncate(c.BaseSellPrice * c.LevelPriceRatios[index]);
        }
        public static float NormalTipMultiplier(QAEconomySettlementContract c, float satisfaction)
        {
            if (Single.IsNaN(satisfaction) || Single.IsInfinity(satisfaction)) throw new ArgumentOutOfRangeException(nameof(satisfaction));
            if (satisfaction <= c.TipDisabledAtOrBelow) return 0f;
            if (satisfaction >= c.NormalTipThreshold2) return c.NormalTipMultiplier2;
            if (satisfaction >= c.NormalTipThreshold1) return c.NormalTipMultiplier1;
            return 1f;
        }
        public static string ContractHash(QAEconomySettlementContract c)
        {
            if (c == null) return null;
            var data = JObject.Parse(QAEconomyStore.ToJson(c)); data.Remove("contentHash");
            return QAEconomyStore.Hash(Encoding.UTF8.GetBytes(data.ToString(Newtonsoft.Json.Formatting.None)));
        }
        static int SafeTruncate(float value)
        {
            if (Single.IsNaN(value) || Single.IsInfinity(value) || value < 0 || (double)value > Int32.MaxValue)
                throw new OverflowException("Selected source Single result is outside supported nonnegative Int32 range; no repair or rounding is substituted.");
            return checked((int)value);
        }
        static int SafeFloor(float value) => SafeTruncate((float)Math.Floor((double)value));
        static float ParseFloat(string text) => Single.Parse(text.Trim().TrimEnd('f', 'F'), CultureInfo.InvariantCulture);
        static string Capture(string text, string pattern, string field)
        { var m = Regex.Match(text, pattern); if (!m.Success) throw new InvalidDataException("Required source expression missing: " + field); return m.Groups[1].Value; }
        static string LineStarting(string text, string prefix)
        { var lines = text.Split('\n').Select(x => x.TrimEnd('\r')).Where(x => x.StartsWith(prefix, StringComparison.Ordinal)).ToList(); if (lines.Count != 1) throw new InvalidDataException("Expected one source row: " + prefix); return lines[0]; }
        static List<string> Csv(string text)
        {
            var fields = new List<string>(); var part = new StringBuilder(); bool quoted = false;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch == '"') { if (quoted && i + 1 < text.Length && text[i + 1] == '"') { part.Append(ch); i++; } else quoted = !quoted; }
                else if (ch == ',' && !quoted) { fields.Add(part.ToString()); part.Clear(); }
                else part.Append(ch);
            }
            if (quoted) throw new InvalidDataException("Unterminated selected CSV row."); fields.Add(part.ToString()); return fields;
        }
        static void Add(QAEconomySettlementContract c, QAEconomySourceReader reader, string id, string unit, decimal? value, string path, string needle, string member)
            => c.Facts.Add(new QAEconomySourceFact { Id = id, Classification = "SourceFact", Status = "Known", Unit = unit, Number = value,
                Text = member, Condition = "Selected early single-customer condition only", Evidence = new List<QAEconomyProvenance> { reader.Evidence(path, needle, member) } });
    }

    // One selected single-customer payment / one coin image. No production object or wallet exists here.
    public sealed class QAEconomySettlementReceipt
    {
        readonly QAEconomySettlementResult calculation;
        readonly string receiptId;
        string phase = "PLANNED", collectionId;
        bool claimed, issued, tipClaimed;
        decimal area, pending, confirmed;
        int tipPool, pendingTip;
        public QAEconomySettlementReceipt(QAEconomySettlementContract contract, QAEconomySettlementInput input, string receiptId)
        {
            if (String.IsNullOrWhiteSpace(receiptId)) throw new ArgumentException("Model receipt identity required.", nameof(receiptId));
            this.receiptId = receiptId; calculation = QAEconomySourceSettlement.Evaluate(contract, input);
            tipPool = input?.InitialTip ?? 0;
            if (calculation.Status != "READY") phase = "BLOCKED";
        }
        public QAEconomySettlementTransition CompleteMeal(bool currentUse, bool eatingCompleted)
        {
            if (phase == "BLOCKED") return View("BLOCKED", "Required rule or selected condition is incomplete.");
            if (!currentUse || !eatingCompleted) return View("PENDING", "Current use and completed meal are required before drop.");
            if (phase != "PLANNED") return View("DUPLICATE", "The same model meal is already completed.");
            area = calculation.ExpectedCoinGold.Value; pendingTip = calculation.TipPayout.Value; phase = "DROPPED_PENDING_COLLECTION";
            return View("PENDING", "Coin drop and a separate pending tip payout are modeled; Gold wallet delta is still zero.");
        }
        public QAEconomySettlementTransition ConfirmTip(bool currentUse, bool callbackCompleted)
        {
            if (phase == "BLOCKED") return View("BLOCKED", "Required rule or selected condition is incomplete.");
            if (phase == "PLANNED" || !callbackCompleted || !currentUse) return View("PENDING", "The separate delayed tip callback and current use are required; it does not credit Gold.");
            if (tipClaimed) return View("DUPLICATE", "Same modeled tip completion was already applied.");
            tipClaimed = true; tipPool = calculation.PendingTipAfter.Value; pendingTip = 0;
            return View("TIP_POOL_COMMITTED", "Only the capped tip pool changes. Manual tip collection is excluded from this model.");
        }
        public QAEconomySettlementTransition RequestCollection(string id, int representedCoinCount, bool accountCurrent)
        {
            if (phase == "BLOCKED") return View("BLOCKED", "Required rule or selected condition is incomplete.");
            if (representedCoinCount <= 0) return View("PENDING", "GiveCoin returns when no represented coin exists; wallet unchanged.");
            if (representedCoinCount != 1) return View("BLOCKED", "This adapter supports one represented coin only; partial/multi-coin shares require a separate contract.");
            if (String.IsNullOrWhiteSpace(id)) return View("BLOCKED", "A stable model collection identity is required.");
            if (phase != "DROPPED_PENDING_COLLECTION") return View("PENDING", "No unrequested completed drop exists.");
            if (!accountCurrent) return View("BLOCKED", "The selected current account capture condition is unconfirmed.");
            collectionId = id; pending = area; area = 0; phase = "COLLECTION_REQUESTED";
            return View("PENDING", "Area clears at request; the captured callback has not credited Gold.");
        }
        public QAEconomySettlementTransition Confirm(string id, bool callbackCompleted, bool accountCurrent)
        {
            if (phase == "BLOCKED") return View("BLOCKED", "Required rule or selected condition is incomplete.");
            if (collectionId == null) return View("PENDING", "A collection request is required before confirmation.");
            if (!String.Equals(id, collectionId, StringComparison.Ordinal)) return View("CONFLICT", "Different model collection identity; this is not the same captured completion.");
            if (claimed) return View("DUPLICATE", "Same completion was already claimed; zero additional Gold.");
            if (!callbackCompleted) return View("PENDING", "Collection callback has not completed; pending amount is not income.");
            claimed = true;
            if (!accountCurrent) { pending = 0; phase = "ACCOUNT_REJECTED"; return View("REJECTED", "Source callback claims once before current-account check; rejected completion cannot pay on replay."); }
            decimal delta = pending; confirmed = delta; pending = 0; phase = "CONFIRMED";
            return View("COMMITTED", "Single represented coin callback confirmed. Model receipt identity is not a production durable transaction ID.", delta);
        }
        public QAEconomySettlementIncome TakeConfirmedIncome(decimal time, int order)
        {
            if (phase != "CONFIRMED" || !claimed || issued) return null;
            if (time < 0) throw new ArgumentOutOfRangeException(nameof(time));
            string eventId = "01source-payment-" + receiptId;
            string inputId = eventId + "-amount";
            var evidence = calculation.Facts.SelectMany(x => x.Evidence).Select(x => new QAEconomyProvenance
            {
                SourcePath = x.SourcePath, SourceSha256 = x.SourceSha256, ExtractedUtc = x.ExtractedUtc,
                Location = x.Location, Line = x.Line, Column = x.Column, RecordId = x.RecordId,
                Member = x.Member, EvidenceKind = "SourceDerived"
            }).ToList();
            var result = new QAEconomySettlementIncome
            {
                Input = new QAEconomyInput { Id = inputId, Category = "SourceDerived", Name = "원천 정산 수거 확정 Gold",
                    Unit = "Gold", CurrencyId = "Gold", TimeBasis = "ModelSecond", Required = true,
                    Approval = "Pending", ApprovalEvidence = "Source review analysis only; no release approval or live game verification.",
                    Value = QAEconomyValue.Known(confirmed, confirmed.ToString(CultureInfo.InvariantCulture), 0),
                    Condition = "One completed meal, one represented coin, current captured account, completed collection callback; " + calculation.InputHash,
                    CommitPoint = "MODELED_COLLECTION_CALLBACK_CONFIRMED", Recurrence = "OneShot", EventScope = receiptId + "/" + collectionId,
                    Provenance = evidence },
                Event = new QAEconomyModelEvent { Id = eventId, Scope = "source-payment/" + receiptId + "/" + collectionId,
                    Kind = "Income", CurrencyId = "Gold", AmountInputId = inputId, Time = time, Order = order, RepeatCount = 1 }
            };
            issued = true;
            return result;
        }
        QAEconomySettlementTransition View(string outcome, string reason, decimal delta = 0)
            => new QAEconomySettlementTransition { Phase = phase, Outcome = outcome, Reason = reason, ReceiptId = receiptId,
                CollectionId = collectionId, GoldDelta = delta, TotalConfirmedGold = confirmed, CoinAreaGold = area,
                PendingCollectionGold = pending, TipPool = tipPool, PendingTipAmount = pendingTip };
    }
}
#endif
