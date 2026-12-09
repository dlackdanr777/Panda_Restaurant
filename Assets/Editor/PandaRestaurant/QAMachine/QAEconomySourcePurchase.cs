#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomySourcePurchaseContract
    {
        public string ItemId, Name, CurrencyId, Floor, UnlockCondition, FurnitureType;
        public decimal Price, RequiredScore, AddScore;
        public bool StaticRegistrationConfirmed, Repurchasable;
        public List<QAEconomySourceFact> Facts = new List<QAEconomySourceFact>();
        public List<QAEconomySource> Sources = new List<QAEconomySource>();
        public List<QAEconomyModelProblem> Issues = new List<QAEconomyModelProblem>();
    }
    [Serializable] public sealed class QAEconomySourcePurchaseAssessment
    {
        public string ItemId, Status;
        public bool CanPurchase, AlreadyOwned, AlreadyAffordable;
        public decimal MissingGold;
        public decimal? GoldAfterPurchase, ScoreAfterPurchase;
        public int? AdditionalPayoutCount;
        public List<string> Reasons = new List<string>();
        public List<QAEconomySourceFact> Facts = new List<QAEconomySourceFact>();
    }

    // Static purchase eligibility for the selected source table family, with no inventory mutation.
    public static class QAEconomySourcePurchase
    {
        const string Csv = "Assets/Resources/FurnitureData/CSVData/TableData.csv";
        const string Manager = "Assets/Scripts/Manager/FurnitureDataManager.cs";
        const string UI = "Assets/Scripts/UI/FurnitureUI/UIFurniture.cs";

        public static QAEconomySourcePurchaseContract ReadContract(string projectRoot, string id = "TABLE01_01")
        {
            var c = new QAEconomySourcePurchaseContract { ItemId = id };
            var r = new QAEconomySourceReader(projectRoot);
            try
            {
                // The current adapter intentionally fails closed for other families instead of inventing resource mappings.
                if (id != "TABLE01_01" && id != "TABLE01_02") throw new InvalidDataException("Selected purchase adapter supports TABLE01_01 and optional same-family TABLE01_02 only.");
                var rows = r.Text(Csv).Split('\n').Select(x => x.TrimEnd('\r')).Where(x => x.Split(',')[0].Trim() == id).ToArray();
                if (rows.Length != 1) throw new InvalidDataException("Expected exactly one table catalog row: " + id);
                string rowText = rows[0]; string[] row = rowText.Split(',').Select(x => x.Trim()).ToArray();
                if (row.Length != 10) throw new InvalidDataException("Selected table row schema changed: " + id);
                c.Name = row[1]; c.AddScore = Int(row[4]); c.RequiredScore = Int(row[6]); c.Price = Int(row[8]);
                c.CurrencyId = row[7] == "게임 머니" || row[7] == "코인" ? "Gold" : "Dia";
                if (c.CurrencyId != "Gold" || c.Price < 0 || c.RequiredScore < 0 || c.AddScore < 0)
                    throw new InvalidDataException("Selected Gold price/score contract invalid: " + id);
                c.Floor = row[9] == "1층" ? "Floor1" : null;
                if (c.Floor == null || row[9].StartsWith("TYPE", StringComparison.Ordinal))
                    throw new InvalidDataException("Selected table floor/unlock condition is outside adapter scope.");
                c.UnlockCondition = "None";
                int slot = int.Parse(id.Substring(id.IndexOf('_') + 1), CultureInfo.InvariantCulture);
                if (slot < 1 || slot > 5) throw new InvalidDataException("Table slot index outside source range.");
                c.FurnitureType = "Table" + slot;
                Need(r, Manager, "TableDataParse(basePath + \"TableData\", EquipEffectType.AddTipPerMinute);", "InitData");
                Need(r, Manager, "row[7].Trim() == \"게임 머니\" || row[7].Trim() == \"코인\" ? MoneyType.Gold : MoneyType.Dia", "TableDataParse");
                Need(r, Manager, "int tableBuyScore = int.Parse(row[6].Trim());", "TableDataParse");
                Need(r, Manager, "int tableBuyPrice = int.Parse(row[8].Trim());", "TableDataParse");
                Need(r, Manager, "Utility.GetUnlockConditionType(row[9].Trim())", "TableDataParse");
                Need(r, Manager, "int typeIndex = tableNumber - 1;", "GetTableTypeFromId");
                Need(r, Manager, "floorStr.Contains(\"1\") || floorStr.Contains(\"일\")", "ParseFloorType");
                Need(r, Manager, "_furnitureDataDic.Add(id, tableData);", "TableDataParse");
                const string utility = "Assets/Scripts/Utility/Utility.cs";
                Need(r, utility, "return UnlockConditionType.None;", "GetUnlockConditionType default");
                string utilityText = r.Text(utility);
                int unlockStart = utilityText.IndexOf("public static UnlockConditionType GetUnlockConditionType", StringComparison.Ordinal);
                int unlockEnd = unlockStart < 0 ? -1 : utilityText.IndexOf("return UnlockConditionType.None;", unlockStart, StringComparison.Ordinal);
                if (unlockStart < 0 || unlockEnd < 0 || utilityText.Substring(unlockStart, unlockEnd - unlockStart).Contains("case \"" + row[9] + "\""))
                    throw new InvalidDataException("Selected floor text is not the default None unlock branch.");
                Need(r, "Assets/Scripts/Manager/UnlockConditionManager.cs", "case UnlockConditionType.None:", "GetConditionEnabled");
                string unlock = r.Text("Assets/Scripts/Manager/UnlockConditionManager.cs");
                if (!Regex.IsMatch(unlock, @"case UnlockConditionType\.None:\s*return true;"))
                    throw new InvalidDataException("None unlock condition no longer unconditionally enabled.");

                // Static import/registration prerequisites. This does not claim that Resources.Load ran in an Editor.
                Need(r, Manager, "LoadFurnitureSprites(\"FurnitureData/Sprites\");", "InitData");
                Need(r, Manager, "var spritesById = _spriteDic;", "TableDataParse ordinary sprites");
                Need(r, Manager, "spritesById.TryGetValue(keyId, out Sprite sprite)", "TableDataParse shared sprites");
                Need(r, Manager, "var leftById = _leftChairSpriteDic;", "TableDataParse ordinary chair sprites");
                Need(r, Manager, "leftById.TryGetValue(keyId, out Sprite leftChairSprite)", "TableDataParse shared chair lookup");
                string table = "Assets/Resources/FurnitureData/Sprites/01/TABLE01_우든 클래식 테이블.png";
                string chair = "Assets/Resources/FurnitureData/Sprites/01/TABLE01_우든 클래식 체어L.png";
                foreach (string file in new[] { table, chair })
                {
                    // SourceReader hashes bytes before interpreting text; binary image content is not evaluated as code.
                    r.Text(file);
                    Need(r, file + ".meta", "spriteMode: 1", "TextureImporter single Sprite");
                    Need(r, file + ".meta", "textureType: 8", "TextureImporter Sprite");
                }
                Need(r, UI, "if (!UnlockConditionManager.GetConditionEnabled(data.UnlockData))", "ComputeSlotState");
                Need(r, UI, "if (!UserInfo.IsScoreValid(data))", "ComputeSlotState/BuyFurniture");
                Need(r, UI, "return FurnitureDataManager.Instance.GetFurnitureDataList().Contains(data);", "PurchaseRegistered ordinary dependency");
                Need(r, UI, "|| !PurchaseRegistered(data)) return;", "BuyFurniture registered guard");
                Need(r, UI, "return UserInfo.IsGiveFurniture(stage, data.Id);", "PurchaseOwned ordinary dependency");
                Need(r, UI, "if (PurchaseOwned(stage, data))", "BuyFurniture owned guard");
                Need(r, UI, "if (!PurchaseScoreValid(data))", "BuyFurniture score guard");
                Need(r, UI, "return UserInfo.IsScoreValid(data);", "PurchaseScoreValid ordinary dependency");
                Need(r, UI, "data.MoneyType == MoneyType.Gold && !PurchaseGoldValid(data)", "BuyFurniture Gold guard");
                Need(r, UI, "return UserInfo.IsMoneyValid(data);", "PurchaseGoldValid ordinary dependency");
                Need(r, UI, "UserInfo.AddMoney(-data.BuyPrice);", "BuyFurniture");
                Need(r, UI, "UserInfo.GiveFurniture(stage, data);", "BuyFurniture");
                Need(r, "Assets/Scripts/UserData/StageInfo.cs", "if (_giveFurnitureList.Contains(data.Id))", "GiveFurniture");
                Need(r, "Assets/Scripts/UserData/UserInfo.cs", "return IsScoreValid(data, Score);", "IsScoreValid ordinary wrapper");
                Need(r, "Assets/Scripts/UserData/UserInfo.cs", "if (currentScore < data.BuyScore)", "IsScoreValid shared explicit-state comparison");
                c.StaticRegistrationConfirmed = true; c.Repurchasable = false;
                c.Facts.Add(Fact("target-catalog-row", "SourceFact", "Gold", c.Price,
                    c.ItemId + " / " + c.Name + ": " + c.CurrencyId + " 가격=" + c.Price + ", 평점 요구=" + c.RequiredScore + ", 소유 추가 평점=" + c.AddScore + ", " + c.Floor + "/" + c.FurnitureType + ".",
                    "현행 CSV와 실제 parser 매핑", r.Evidence(Csv, rowText, "TableData row " + id),
                    r.Evidence(Manager, "int tableBuyPrice = int.Parse(row[8].Trim());", "TableDataParse")));
                c.Facts.Add(Fact("target-static-registration", "Derived", "ItemId", null,
                    "TableData parser의 테이블/좌측 의자 Sprite 선행 조건과 파일·단일 Sprite import 설정을 정적으로 확인했다. 실행 시 Resources 등록 성공은 미검수.",
                    "리소스 import 정상·정상 singleton 초기화 조건", r.Evidence(Manager, "_furnitureDataDic.Add(id, tableData);", "TableDataParse"),
                    r.Evidence(table + ".meta", "spriteMode: 1", "TextureImporter"), r.Evidence(chair + ".meta", "spriteMode: 1", "TextureImporter")));
                c.Facts.Add(Fact("target-buy-conditions", "SourceFact", "Condition", null,
                    "표시: 미보유, None 해금, 평점, 잔액. 구매: catalog 등록, 미보유, 평점, 잔액 검증 후 Gold 차감과 소유 추가. 재구매 불가. 별도 추가 해금 종류는 없음.",
                    "선택 Stage1 정상 상점; 실제 UI/결제 호출 안 함", r.Evidence(UI, "private SlotState ComputeSlotState(FurnitureData data)", "ComputeSlotState"),
                    r.Evidence(UI, "private void BuyFurniture(FurnitureData data)", "BuyFurniture"),
                    r.Evidence("Assets/Scripts/UserData/UserInfo.cs", "if (currentScore < data.BuyScore)", "IsScoreValid shared explicit-state comparison")));
                c.Facts.Add(Fact("target-default-slot-distinction", "SourceFact", "ItemId", null,
                    "기본 Table1 표시/영업 슬롯은 TABLE01_01 제품 소유를 의미하지 않는다. 현재 후보의 빈 소유 목록을 구매 전 조건에 사용한다.",
                    "기본 슬롯과 인벤토리 product ID를 분리", r.Evidence("Assets/Scripts/Table/TableManager.cs", "if (data.TableType == TableType.Table1)", "NotFurnitureTable"),
                    r.Evidence("Assets/Scripts/Furniture/TableFurniture.cs", "_tableFurnitureData == null && _type != FurnitureType.Table1", "InitFurniture")));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException || e is OverflowException || e is ArgumentException || e is InvalidOperationException)
            { c.Issues.Add(new QAEconomyModelProblem { Code = "PURCHASE_SOURCE_UNCONFIRMED", Field = "SourcePurchase", Message = e.Message }); }
            c.Sources = r.Sources.ToList(); return c;
        }

        public static QAEconomySourcePurchaseAssessment Assess(QAEconomySourceStartState state, QAEconomySourcePurchaseContract c)
        {
            var a = new QAEconomySourcePurchaseAssessment { ItemId = c?.ItemId, Status = "INPUT_BLOCKED" };
            if (state == null || c == null) { a.Reasons.Add("시작 상태 또는 구매 계약 없음"); return a; }
            a.Facts.AddRange(c.Facts);
            if (!state.CanUse || state.Issues.Count != 0 || c.Issues.Count != 0 || !c.StaticRegistrationConfirmed)
            { a.Reasons.Add("원천 시작 상태/상품 계약 미확정"); return a; }
            if (c.CurrencyId != "Gold" || c.Price < 0 || state.Gold < 0 || c.RequiredScore < 0)
            { a.Reasons.Add("선택 Gold/가격/평점 범위 미지원"); return a; }
            a.AlreadyOwned = state.OwnedFurnitureIds.Contains(c.ItemId);
            a.MissingGold = Math.Max(0, c.Price - state.Gold);
            a.AlreadyAffordable = a.MissingGold == 0;
            if (a.AlreadyOwned && !c.Repurchasable) a.Reasons.Add("이미 소유한 상품이며 현행 구매 경로는 재구매를 거부함");
            if (state.Score < c.RequiredScore) a.Reasons.Add("평점 부족: " + Format(state.Score) + " < " + Format(c.RequiredScore));
            if (c.UnlockCondition != "None") a.Reasons.Add("추가 해금 조건은 이 adapter에서 검증되지 않음");
            if (c.Floor != "Floor1" || !new[] { "Floor1", "Floor2", "Floor3" }.Contains(state.UnlockedFloor)) a.Reasons.Add("목표 층 접근 조건 미확정");
            if (a.MissingGold > 0) a.Reasons.Add("Gold 부족: " + Format(a.MissingGold));
            a.CanPurchase = a.Reasons.Count == 0;
            a.Status = a.CanPurchase ? "SOURCE_ELIGIBLE" : a.AlreadyOwned ? "ALREADY_OWNED" : "CONDITION_NOT_MET";
            // A deficit alone cannot determine payouts without a selected settlement contract.
            if (a.CanPurchase)
            {
                a.AdditionalPayoutCount = 0;
                a.GoldAfterPurchase = state.Gold - c.Price;
                a.ScoreAfterPurchase = checked(state.Score + c.AddScore);
            }
            a.Facts.Add(Fact("purchase-start-assessment", "Derived", "Gold", a.MissingGold,
                "시작 Gold=" + Format(state.Gold) + ", 가격=" + Format(c.Price) + ", 평점=" + Format(state.Score) + ", 미보유=" + !a.AlreadyOwned + ", 결과=" + a.Status + ".",
                state.BranchId + "; 가구 실제 구매 실행 아님", c.Facts.SelectMany(x => x.Evidence).ToArray()));
            return a;
        }
        static decimal Int(string value) => int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);
        // JSON decimal round trips may change scale (500 -> 500.0), never the amount.
        // Diagnostic text is compared with captured facts, so format equal amounts canonically.
        static string Format(decimal value) => value.ToString("G29", CultureInfo.InvariantCulture);
        static void Need(QAEconomySourceReader r, string path, string text, string member) => r.RequireContains(path, text, member);
        static QAEconomySourceFact Fact(string id, string classification, string unit, decimal? number, string text, string condition, params QAEconomyProvenance[] evidence)
        { return new QAEconomySourceFact { Id = id, Classification = classification, Status = "ConfirmedFromSource", Unit = unit, Number = number, Text = text, Condition = condition, Evidence = evidence.ToList() }; }
    }
}
#endif
