#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomySourceFact
    {
        public string Id, Classification, Status, Unit, Text, Condition;
        public decimal? Number;
        public List<QAEconomyProvenance> Evidence = new List<QAEconomyProvenance>();
    }

    // Static text/data inspection only. Never loads a game assembly, singleton, scene or user save.
    public sealed class QAEconomySourceReader
    {
        readonly string root;
        readonly Dictionary<string, string> texts = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly List<QAEconomySource> sources = new List<QAEconomySource>();
        public IList<QAEconomySource> Sources => sources.AsReadOnly();
        public QAEconomySourceReader(string projectRoot) { root = Path.GetFullPath(projectRoot); }
        public string Text(string relative)
        {
            relative = Normalize(relative);
            if (texts.TryGetValue(relative, out string cached)) return cached;
            if (!(relative.StartsWith("Assets/Scripts/", StringComparison.Ordinal) || relative.StartsWith("Assets/Resources/", StringComparison.Ordinal)
                || relative.StartsWith("Assets/Scenes/", StringComparison.Ordinal) || relative.StartsWith("Assets/Prefabs/", StringComparison.Ordinal)))
                throw new InvalidDataException("Source outside selected static project roots: " + relative);
            string full = QAEconomyStore.RequireChild(Path.Combine(root, relative), root);
            QAEconomyStore.RejectReparse(full, root);
            byte[] before = File.ReadAllBytes(full);
            string hash = QAEconomyStore.Hash(before), after = QAEconomyStore.Hash(File.ReadAllBytes(full));
            if (hash != after) throw new InvalidDataException("Source changed while reading: " + relative);
            string text;
            using (var stream = new MemoryStream(before)) using (var reader = new StreamReader(stream, Encoding.UTF8, true)) text = reader.ReadToEnd();
            sources.Add(new QAEconomySource { Path = relative, Sha256 = hash, AfterSha256 = after, Status = "Stable", ReadUtc = DateTime.UtcNow.ToString("o") });
            texts.Add(relative, text); return text;
        }
        public void RequireContains(string path, string needle, string member)
        {
            if (string.IsNullOrEmpty(needle) || Text(path).IndexOf(needle, StringComparison.Ordinal) < 0)
                throw new InvalidDataException("Selected source rule is not confirmed: " + path + " / " + member + " / " + needle);
        }
        public QAEconomyProvenance Evidence(string path, string needle, string member, string kind = "SourceFact")
        {
            path = Normalize(path); string text = Text(path);
            int at = text.IndexOf(needle ?? "", StringComparison.Ordinal);
            if (string.IsNullOrEmpty(needle) || at < 0) throw new InvalidDataException("Evidence location not found: " + path + " / " + member);
            int line = 1; for (int i = 0; i < at; i++) if (text[i] == '\n') line++;
            var source = sources.Single(x => x.Path == path);
            return new QAEconomyProvenance { SourcePath = path, SourceSha256 = source.Sha256, ExtractedUtc = source.ReadUtc,
                Line = line, Member = member, Location = "L" + line + ": " + needle, EvidenceKind = kind };
        }
        static string Normalize(string p) => (p ?? "").Replace('\\', '/');
    }

    // Deliberately narrow source contracts for the existing furniture purchase
    // and one-order settlement adapters. This is not a C# semantic analyser:
    // unsupported control-flow/refactoring remains unconfirmed. Local aliases,
    // whitespace and parameter names are not economic rules.
    internal static class QAEconomySourceContracts
    {
        internal sealed class Member
        {
            internal string Body;
            internal string[] Parameters;
        }

        internal static void RequireFurniturePurchase(string furniture, string user, string ledger)
        {
            var slot = One(furniture, "ComputeSlotState"); string displayed = slot.Parameters.Single();
            Need(slot.Body, @"if\s*\(!UnlockConditionManager\.GetConditionEnabled\(\s*" + displayed + @"\.UnlockData\s*\)\)\s*return\s+new\s+SlotState\(\s*" + displayed + @"\s*,\s*StateLock\s*,", "display unlock state");
            Need(slot.Body, @"if\s*\(!PurchaseScoreValid\(\s*" + displayed + @"\s*\)\)\s*return\s+new\s+SlotState\(\s*" + displayed + @"\s*,\s*StateLowScore\s*,", "display score state");
            Need(slot.Body, @"if\s*\(" + displayed + @"\.MoneyType\s*==\s*MoneyType\.Gold\s*&&\s*!PurchaseGoldValid\(\s*" + displayed + @"\s*\)\)\s*return\s+new\s+SlotState\(\s*" + displayed + @"\s*,\s*StateNoGold\s*,", "display balance state");
            var buy = One(furniture, "BuyFurniture");
            string item = buy.Parameters.Single();
            Need(buy.Body, @"\b" + item + @"\.BuyPrice\s*<\s*0", "negative purchase price guard");
            Need(buy.Body, @"!PurchaseRegistered\(\s*" + item + @"\s*\)", "catalog registration guard");
            Need(buy.Body, @"if\s*\(PurchaseOwned\(\s*(\w+)\s*,\s*" + item + @"\s*\)\)\s*\{[^{}]*\breturn\s*;", "owned purchase rejection");
            Need(buy.Body, @"if\s*\(!PurchaseScoreValid\(\s*" + item + @"\s*\)\)\s*\{[^{}]*\breturn\s*;", "score rejection");
            Need(buy.Body, @"if\s*\(" + item + @"\.MoneyType\s*==\s*MoneyType\.Gold\s*&&\s*!PurchaseGoldValid\(\s*" + item + @"\s*\)\)\s*\{[^{}]*\breturn\s*;", "Gold balance rejection");
            var normal = Calls(buy.Body, "UserInfo.TrySpendGold").SingleOrDefault();
            var qa = Calls(buy.Body, "AP01PlayerGoldLedger.TrySpendObservedGold").SingleOrDefault();
            if (normal == null || qa == null || Expr(buy, normal.Arguments[0]) != item + ".BuyPrice"
                || Expr(buy, qa.Arguments[0]) != item + ".BuyPrice" || qa.Arguments.Length != 4
                || Expr(buy, qa.Arguments[2]) != item + ".Id") Fail("catalog price must feed normal and observed QA debit");
            RequireRejectedDebit(buy.Body, normal); RequireRejectedDebit(buy.Body, qa);
            var owned = Calls(buy.Body, "UserInfo.GiveFurniture").SingleOrDefault();
            if (owned == null || owned.Arguments.Length != 2 || Expr(buy, owned.Arguments[1]) != item
                || owned.At <= normal.At || owned.At <= qa.At) Fail("successful debit must precede ownership");
            Need(One(furniture, "PurchaseRegistered").Body, @"return\s+FurnitureDataManager\.Instance\.GetFurnitureDataList\(\)\.Contains\(\s*\w+\s*\)\s*;", "normal catalog dependency");
            Need(One(furniture, "PurchaseOwned").Body, @"return\s+UserInfo\.IsGiveFurniture\(\s*\w+\s*,\s*\w+\.Id\s*\)\s*;", "normal ownership dependency");
            Need(One(furniture, "PurchaseScoreValid").Body, @"return\s+UserInfo\.IsScoreValid\(\s*\w+\s*\)\s*;", "normal score dependency");
            Need(One(furniture, "PurchaseGoldValid").Body, @"return\s+UserInfo\.IsMoneyValid\(\s*\w+\s*\)\s*;", "normal balance dependency");
            RequireGoldDebit(user);
            var qaDebit = One(ledger, "TrySpendObservedGold");
            string cost = qaDebit.Parameters[0];
            Need(qaDebit.Body, @"\b" + cost + @"\s*>=\s*0\s*&&\s*TryObserveMoney\(\s*-" + cost + @"\s*,", "QA nonnegative price and exact negative delta");
            var observe = One(ledger, "TryObserveMoney");
            Need(observe.Body, @"return\s+UserInfo\.TryAddMoney\(\s*" + observe.Parameters[0] + @"\s*\)\s*;", "QA observed debit uses real wallet");
        }

        internal static void RequireGoldDebit(string user)
        {
            var debits = Members(user, "TrySpendGold");
            if (debits.Count == 0) Fail("normal Gold debit missing");
            foreach (var debit in debits)
            {
                string cost = debit.Parameters.Single();
                Need(debit.Body, @"if\s*\(\s*" + cost + @"\s*>=\s*0\s*&&\s*TryAddMoney\(\s*-" + cost + @"\s*\)\s*\)\s*return\s+true\s*;", "normal nonnegative price and exact negative delta");
                Need(debit.Body, @"return\s+false\s*;", "normal debit failure propagation");
            }
            var balances = Members(user, "IsMoneyValid").Where(x => x.Parameters.Length == 2).ToList();
            if (balances.Count == 0) Fail("explicit wallet balance comparison missing");
            foreach (var balance in balances)
                Need(balance.Body, @"if\s*\(\s*" + balance.Parameters[1] + @"\s*<\s*" + balance.Parameters[0] + @"\.BuyPrice\s*\)\s*return\s+false\s*;", "catalog price vs available balance");
        }

        internal static void RequireKitchenPurchase(string kitchen)
        {
            var buy = One(kitchen, "BuyKitchen"); string item = buy.Parameters.Single();
            Need(buy.Body, @"\b" + item + @"\.BuyPrice\s*<\s*0", "negative kitchen price guard");
            Need(buy.Body, @"if\s*\(UserInfo\.IsGiveKitchenUtensil\(\s*\w+\s*,\s*" + item + @"\.Id\s*\)\)\s*\{[^{}]*\breturn\s*;", "owned kitchen rejection");
            Need(buy.Body, @"if\s*\(!UserInfo\.IsScoreValid\(\s*" + item + @"\s*\)\)\s*\{[^{}]*\breturn\s*;", "kitchen score rejection");
            Need(buy.Body, @"if\s*\(" + item + @"\.MoneyType\s*==\s*MoneyType\.Gold\s*&&\s*!UserInfo\.IsMoneyValid\(\s*" + item + @"\s*\)\)\s*\{[^{}]*\breturn\s*;", "kitchen balance rejection");
            var debit = Calls(buy.Body, "UserInfo.TrySpendGold").SingleOrDefault();
            var own = Calls(buy.Body, "UserInfo.GiveKitchenUtensil").SingleOrDefault();
            if (debit == null || Expr(buy, debit.Arguments[0]) != item + ".BuyPrice" || own == null || own.At <= debit.At)
                Fail("kitchen catalog price debit before ownership");
            RequireRejectedDebit(buy.Body, debit);
        }

        internal static void RequireSingleOrderSettlement(string table)
        {
            var order = One(table, "OnCustomerSeating");
            string seat = order.Parameters.Single();
            var tip = Calls(order.Body, "CalculateSingleOrderTip").SingleOrDefault();
            var price = Calls(order.Body, "CalculateSingleOrderPrice").SingleOrDefault();
            if (tip == null || price == null || tip.Arguments.Length != 3 || price.Arguments.Length != 3) Fail("one production price/tip calculation per order");
            string menu = Expr(order, tip.Arguments[0]);
            var menuSource = Regex.Match(menu, @"^(\w+)\.GetSellPrice\((\w+)\)$");
            if (!menuSource.Success || Expr(order, menuSource.Groups[2].Value) != "UserInfo.GetRecipeLevel(" + menuSource.Groups[1].Value + ")")
                Fail("tip must use selected menu's current recipe-level sell price");
            string food = menuSource.Groups[1].Value;
            if (Expr(order, tip.Arguments[1]) != "GameManager.Instance.TipMul"
                || Compact(tip.Arguments[2]) != "_satisfactionSystem.AddCustomerTipMul(" + seat + ".CurrentCustomer.NormalCustomerData.TendencyType)")
                Fail("tip multiplier and selected customer satisfaction");
            var cooking = Calls(order.Body, "new CookingData").SingleOrDefault();
            if (cooking == null || cooking.Arguments.Length != 5 || Expr(order, cooking.Arguments[0]) != food
                || Expr(order, cooking.Arguments[1]) != seat || Expr(order, cooking.Arguments[3]) != menu)
                Fail("cooking and tip share the same current menu sell price");
            string cookingName = AssignedName(order.Body, cooking.At);
            if (Compact(price.Arguments[0]) != cookingName + ".Price"
                || Compact(price.Arguments[1]) != seat + ".CurrentCustomer.CurrentFoodPriceMul"
                || Compact(price.Arguments[2]) != "GameManager.Instance.GetFoodPriceMul(" + seat + ".FloorType," + food + ".FoodType)")
                Fail("order price inputs from cooking/customer/restaurant");
            Need(order.Body, Regex.Escape(seat + ".TotalTip") + @"\s*\+=\s*" + AssignedName(order.Body, tip.At) + @"\s*;", "tip accumulation");
            Need(order.Body, Regex.Escape(seat + ".TotalPrice") + @"\s*\+=\s*" + AssignedName(order.Body, price.At) + @"\s*;", "order-price accumulation");
            var priceRule = One(table, "CalculateSingleOrderPrice"); var p = priceRule.Parameters;
            if (p.Length != 3 || ReturnExpression(priceRule) != "(int)(" + String.Join("*", p) + ")") Fail("single-order float multiply then integer truncation");
            var tipRule = One(table, "CalculateSingleOrderTip"); var t = tipRule.Parameters;
            if (t.Length != 3 || ReturnExpression(tipRule) != "Mathf.FloorToInt(" + String.Join("*", t) + ")") Fail("single-order tip multiplication then floor");
        }

        internal static void RequireRecipeSellPrice(string food)
        {
            var sell = One(food, "GetSellPrice"); string level = sell.Parameters.Single();
            var value = Regex.Match(ReturnExpression(sell), @"^\(int\)\(_sellPrice\*SELL_PRICE_RATIO\[(\w+)\]\)$");
            if (!value.Success) Fail("recipe base sell price times selected level ratio then truncation");
            string index = value.Groups[1].Value;
            string assignment = @"(?:\b(?:int|var)\s+)?\b" + index + @"\s*=\s*";
            if (Regex.IsMatch(sell.Body, assignment + @"LevelIndex\(\s*" + level + @"\s*,\s*SELL_PRICE_RATIO\.Length\s*\)\s*;"))
            {
                var rule = One(food, "LevelIndex"); var p = rule.Parameters;
                if (p.Length != 2 || ReturnExpression(rule) != p[0] + "<=1?0:Math.Min(" + p[0] + "," + p[1] + ")-1")
                    Fail("recipe level-to-index lower and table-length upper bounds");
            }
            else if (!Regex.IsMatch(sell.Body, assignment + @"Mathf\.Clamp\(\s*" + level + @"\s*-\s*1\s*,\s*0\s*,\s*(?:MAX_LEVEL|SELL_PRICE_RATIO\.Length)\s*-\s*1\s*\)\s*;"))
                Fail("recipe sell-price index must use the bounded selected level");
        }

        internal static void RequireStageTips(string stage, string user)
        {
            var add = One(stage, "AddTip"); string amount = add.Parameters.Single();
            Need(add.Body, @"if\s*\(GameManager\.Instance\.MaxTipVolume\s*<=\s*_tip\)\s*return\s*;", "tip cap before accrual");
            Need(add.Body, @"_tip\s*=\s*\(int\)Math\.Clamp\(\s*\(long\)_tip\s*\+\s*" + amount + @"\s*,\s*0L\s*,\s*GameManager\.Instance\.MaxTipVolume\s*\)\s*;", "wide tip addition then bounded pool");
            var collect = Members(stage, "TipCollection");
            var whole = collect.SingleOrDefault(x => x.Parameters.Length == 1);
            var partial = collect.SingleOrDefault(x => x.Parameters.Length == 2);
            if (whole == null || partial == null) Fail("tip collection overload bridge");
            Need(whole.Body, @"\bTipCollection\(\s*_tip\s*,\s*" + whole.Parameters[0] + @"\s*\)\s*;", "whole-pool collection delegates its current balance");
            string value = partial.Parameters[0], ads = partial.Parameters[1];
            Need(partial.Body, @"if\s*\(\s*" + value + @"\s*<\s*0\s*\|\|\s*_tip\s*<\s*" + value + @"\s*\)\s*\{[^{}]*return\s*;", "tip requested amount is owned and nonnegative");
            int claim = partial.Body.IndexOf("_tip -= " + value, StringComparison.Ordinal);
            var grant = Calls(partial.Body, "UserInfo.TryGrantCurrency").SingleOrDefault();
            if (claim < 0 || grant == null || grant.At <= claim || grant.Arguments.Length != 2 || Compact(grant.Arguments[0]) != "MoneyType.Gold"
                || Compact(grant.Arguments[1]) != value + "*(" + ads + "?2L:1L)") Fail("claimed tip converts to the same Gold amount; optional ad factor is separate");
            RequireRejectedDebit(partial.Body, grant);
            Need(partial.Body.Substring(grant.End), @"^\s*\)\s*\{\s*_tip\s*\+=\s*" + value + @"\s*;\s*return\s*;", "failed Gold grant restores claimed tip");
            var grants = Members(user, "TryGrantCurrency");
            if (grants.Count == 0) Fail("shared currency grant missing");
            foreach (var method in grants)
            {
                string currency = method.Parameters[0], delta = method.Parameters[1];
                Need(method.Body, @"if\s*\(\s*" + delta + @"\s*>=\s*0\s*&&\s*\(\s*" + currency + @"\s*==\s*MoneyType\.Gold\s*\?\s*TryAddMoney\(\s*" + delta + @"\s*\)", "nonnegative Gold grant uses real wallet");
            }
        }

        internal static Member One(string source, string name)
        {
            var methods = Members(source, name);
            if (methods.Count != 1) Fail("expected one selected method: " + name);
            return methods[0];
        }
        static List<Member> Members(string source, string name)
        {
            string text = Code(source); var result = new List<Member>();
            foreach (Match match in Regex.Matches(text, @"\b(?:public|private|internal|protected)\s+(?:(?:static|virtual|override)\s+)*\w+\s+" + Regex.Escape(name) + @"\s*\(([^)]*)\)\s*(\{|=>)"))
            {
                int start = match.Index + match.Length;
                int end = match.Groups[2].Value == "{" ? Close(text, start - 1, '{', '}') : text.IndexOf(';', start);
                if (end < 0) Fail("unterminated selected source method: " + name);
                result.Add(new Member { Body = text.Substring(start, end - start), Parameters = match.Groups[1].Value.Split(',').Where(x => !String.IsNullOrWhiteSpace(x)).Select(x => Regex.Match(x.Split('=')[0].Trim(), @"(\w+)\s*$").Value).ToArray() });
            }
            return result;
        }
        sealed class Call { internal int At, End; internal string[] Arguments; }
        static List<Call> Calls(string body, string callee)
        {
            var result = new List<Call>();
            foreach (Match m in Regex.Matches(body, @"\b" + Regex.Escape(callee) + @"\s*\("))
            {
                int open = m.Index + m.Length - 1, close = Close(body, open, '(', ')');
                if (close < 0) Fail("unterminated source call " + callee);
                string args = body.Substring(open + 1, close - open - 1); var parts = new List<string>(); int start = 0, depth = 0;
                for (int i = 0; i < args.Length; i++) { if (args[i] == '(' || args[i] == '{' || args[i] == '[') depth++; else if (args[i] == ')' || args[i] == '}' || args[i] == ']') depth--; else if (args[i] == ',' && depth == 0) { parts.Add(args.Substring(start, i - start)); start = i + 1; } }
                parts.Add(args.Substring(start)); result.Add(new Call { At = m.Index, End = close + 1, Arguments = parts.ToArray() });
            }
            return result;
        }
        static void RequireRejectedDebit(string body, Call call)
        {
            string before = body.Substring(0, call.At), after = body.Substring(call.End);
            if (!Regex.IsMatch(before, @"if\s*\(\s*!\s*$") || !Regex.IsMatch(after, @"^\s*\)\s*(?:return\s*;|\{[^{}]*\breturn\s*;)"))
                Fail("failed debit must return before ownership");
        }
        static string AssignedName(string body, int at)
        {
            var m = Regex.Match(body.Substring(0, at), @"\b(?:int|long|float|var|CookingData)\s+(\w+)\s*=\s*$");
            if (!m.Success) Fail("selected calculation result assignment missing");
            return m.Groups[1].Value;
        }
        static string ReturnExpression(Member member)
        {
            var m = Regex.Match(member.Body, @"\breturn\s+([^;]+);");
            return Expr(member, m.Success ? m.Groups[1].Value : member.Body);
        }
        static string Expr(Member member, string expression)
        {
            string value = Compact(expression);
            for (int depth = 0; depth < 6 && Regex.IsMatch(value, @"^\w+$"); depth++)
            {
                var assignments = Regex.Matches(member.Body, @"\b(?:int|long|float|var)\s+" + Regex.Escape(value) + @"\s*=\s*([^;]+);");
                if (assignments.Count == 0) break;
                if (assignments.Count != 1) Fail("ambiguous selected local value: " + value);
                value = Compact(assignments[0].Groups[1].Value);
            }
            return value;
        }
        static string Compact(string value) => Regex.Replace(value ?? "", @"\s+", "");
        static int Close(string text, int open, char left, char right)
        { int depth = 0; for (int i = open; i < text.Length; i++) { if (text[i] == left) depth++; else if (text[i] == right && --depth == 0) return i; } return -1; }
        static void Need(string text, string pattern, string rule) { if (!Regex.IsMatch(text, pattern)) Fail(rule); }
        static void Fail(string rule) => throw new InvalidDataException("Selected economic source contract unconfirmed: " + rule);
        static string Code(string source)
        {
            // Keep offsets and line breaks, but do not accept comments or UI
            // message literals as proof that an economic operation exists.
            return Regex.Replace(source ?? "", "@\"(?:\"\"|[^\"])*\"|\"(?:\\\\.|[^\"\\\\])*\"|'(?:\\\\.|[^'\\\\])*'|//[^\\r\\n]*|/\\*[\\s\\S]*?\\*/", m => new string(m.Value.Select(ch => ch == '\r' || ch == '\n' ? ch : ' ').ToArray()));
        }
    }
}
#endif
