#if UNITY_EDITOR
using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PandaRestaurant.Editor.QAMachine;
using UnityEngine;

// In-memory source mutations only. These tests never edit production sources,
// instantiate a game profile, change prices or enter Play mode.
public sealed class QAEconomySourceContractTests
{
    static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
    static string Read(string path) => File.ReadAllText(Path.Combine(Root, path));
    static string Furniture => Read("Assets/Scripts/UI/FurnitureUI/UIFurniture.cs");
    static string User => Read("Assets/Scripts/UserData/UserInfo.cs");
    static string Ledger => Read("Assets/Scripts/AutoPlay/AP01PlayerGoldLedger.cs");
    static string Table => Read("Assets/Scripts/Table/TableManager.cs");

    [Test]
    public void CurrentPurchaseAndSettlementContracts_AreConfirmed()
    {
        var purchase = QAEconomySourcePurchase.ReadContract(Root);
        Assert.That(purchase.Issues, Is.Empty);
        Assert.That(purchase.StaticRegistrationConfirmed, Is.True);
        var settlement = QAEconomySourceSettlement.ReadContract(Root);
        Assert.That(settlement.Issues, Is.Empty);
        Assert.That(settlement.Status, Is.EqualTo("READY"));
        var calculation = QAEconomySourceSettlement.Evaluate(settlement, QAEconomySourceSettlement.CreateEarlyCondition(settlement));
        Assert.That(calculation.Status, Is.EqualTo("READY"));
        Assert.That(calculation.ExpectedCoinGold, Is.GreaterThan(0));
        var source = QAEconomySourceReview.CreateCandidate(Root);
        Assert.That(source.Context.Issues, Is.Empty);
        Assert.That(QAEconomySourceReview.Validate(source.Snapshot, source.Plan), Is.Empty);
        var early = QAEconomyEarlyFlow.CreateCandidate(Root);
        Assert.That(early.Context.PurchaseContract.Issues, Is.Empty);
        Assert.That(early.Context.Projection.Blocks, Is.Empty);
    }

    [Test]
    public void ParameterNamesAndMenuIntermediate_DoNotChangeEconomicContract()
    {
        string renamedFurniture = Regex.Replace(Furniture, @"\bdata\b", "selectedProduct");
        QAEconomySourceContracts.RequireFurniturePurchase(renamedFurniture, User, Ledger);
        string renamed = Regex.Replace(Table, @"\bmenuPrice\b", "currentMenuValue");
        renamed = Regex.Replace(renamed, @"\bfoodLevel\b", "selectedRecipeLevel");
        QAEconomySourceContracts.RequireSingleOrderSettlement(renamed);
        string direct = Table.Replace("CalculateSingleOrderTip(menuPrice, GameManager.Instance.TipMul", "CalculateSingleOrderTip(foodData.GetSellPrice(foodLevel), GameManager.Instance.TipMul");
        QAEconomySourceContracts.RequireSingleOrderSettlement(direct);
        string food = Read("Assets/Scripts/Food/FoodData.cs");
        QAEconomySourceContracts.RequireRecipeSellPrice(Regex.Replace(Regex.Replace(food, @"\blevel\b", "recipeLevel"), @"\blength\b", "ratioCount"));
        Assert.Throws<InvalidDataException>(() => QAEconomySourceContracts.RequireRecipeSellPrice(food.Replace("Math.Min(level, length) - 1", "Math.Min(level, length) + 1")), "Wrong ratio index must not pass as a harmless intermediate.");
    }

    [TestCase("normal-price")]
    [TestCase("qa-price")]
    [TestCase("balance")]
    [TestCase("ownership")]
    [TestCase("debit-sign")]
    public void BrokenPurchaseContracts_AreRejected(string defect)
    {
        string furniture = Furniture, user = User, ledger = Ledger;
        if (defect == "normal-price") furniture = furniture.Replace("UserInfo.TrySpendGold(data.BuyPrice)", "UserInfo.TrySpendGold(0)");
        if (defect == "qa-price") furniture = furniture.Replace("AP01PlayerGoldLedger.TrySpendObservedGold(data.BuyPrice,", "AP01PlayerGoldLedger.TrySpendObservedGold(0,");
        if (defect == "balance") furniture = furniture.Replace("&& !PurchaseGoldValid(data)", "&& false");
        if (defect == "ownership") furniture = furniture.Replace("UserInfo.GiveFurniture(stage, data);", "MissingOwnership(stage, data);");
        if (defect == "debit-sign") user = user.Replace("TryAddMoney(-cost)", "TryAddMoney(cost)");
        Assert.Throws<InvalidDataException>(() => QAEconomySourceContracts.RequireFurniturePurchase(furniture, user, ledger), defect);
    }

    [TestCase("tip-price")]
    [TestCase("rounding")]
    [TestCase("accumulation")]
    [TestCase("cooking-price")]
    public void BrokenSettlementContracts_AreRejected(string defect)
    {
        string table = Table;
        if (defect == "tip-price") table = table.Replace("CalculateSingleOrderTip(menuPrice, GameManager.Instance.TipMul", "CalculateSingleOrderTip(1, GameManager.Instance.TipMul");
        if (defect == "rounding") table = table.Replace("Mathf.FloorToInt(menuPrice * baseTipMultiplier * satisfactionMultiplier)", "Mathf.CeilToInt(menuPrice * baseTipMultiplier * satisfactionMultiplier)");
        if (defect == "accumulation") table = table.Replace("data.TotalPrice += totalPrice;", "data.TotalPrice += 1;");
        if (defect == "cooking-price") table = table.Replace("new CookingData(foodData, data, cookingSeconds, menuPrice,", "new CookingData(foodData, data, cookingSeconds, 1,");
        Assert.Throws<InvalidDataException>(() => QAEconomySourceContracts.RequireSingleOrderSettlement(table), defect);
    }
}
#endif
