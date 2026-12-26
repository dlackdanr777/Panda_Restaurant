using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;

public sealed class RestaurantEconomyIntegrationTests
{
    private static FoodData Food(string item = "token") =>
        new FoodData(null, null, "test", "dish", "", default, default, 100, 100,
            false, item, 100, 20f, null);

    [Test]
    public void HiddenRecipe_AllNineCostsAndDuplicateCompletions()
    {
        var food = Food();
        var levels = new Dictionary<string, int> { ["dish"] = 1 };
        var items = new Dictionary<string, int> { ["token"] = 39 };
        int[] costs = { 1, 2, 3, 4, 5, 5, 6, 6, 7 };
        int remaining = 39;
        for (int level = 1; level <= 9; level++)
        {
            Assert.IsTrue(RecipeUpgradeTransaction.TryApply(food, level, levels, items, null));
            Assert.IsFalse(RecipeUpgradeTransaction.TryApply(food, level, levels, items, null));
            Assert.AreEqual(level + 1, levels["dish"]);
            remaining -= costs[level - 1];
            Assert.AreEqual(remaining, items["token"]);
        }
        Assert.AreEqual(0, remaining);
        Assert.IsFalse(RecipeUpgradeTransaction.TryApply(food, 10, levels, items, null));
    }

    [Test]
    public void HiddenRecipe_MissingAndInsufficientItemsLeaveStateIntact()
    {
        var levels = new Dictionary<string, int> { ["dish"] = 9 };
        var items = new Dictionary<string, int>();
        Assert.IsFalse(RecipeUpgradeTransaction.TryApply(Food(), 9, levels, items, null));
        items["token"] = 6;
        Assert.IsFalse(RecipeUpgradeTransaction.TryApply(Food(), 9, levels, items, null));
        Assert.AreEqual(9, levels["dish"]);
        Assert.AreEqual(6, items["token"]);
    }

    [Test]
    public void GoldRecipe_RejectionAndReentrantCompletion()
    {
        var food = Food(null);
        var levels = new Dictionary<string, int> { ["dish"] = 1 };
        Assert.IsFalse(RecipeUpgradeTransaction.TryApply(food, 1, levels, null, delta => false));
        Assert.AreEqual(1, levels["dish"]);
        int calls = 0;
        Assert.IsTrue(RecipeUpgradeTransaction.TryApply(food, 1, levels, null, delta =>
        {
            calls++;
            Assert.AreEqual(-160L, delta);
            Assert.AreEqual(2, levels["dish"]);
            Assert.IsFalse(RecipeUpgradeTransaction.TryApply(food, 1, levels, null, d => true));
            return true;
        }));
        Assert.AreEqual(1, calls);
    }

    [Test]
    public void MaxLevel_QueriesAreBoundedWithoutEnablingUpgrade()
    {
        var food = Food();
        foreach (int level in new[] { 10, int.MaxValue })
        {
            Assert.IsFalse(food.UpgradeEnable(level));
            Assert.AreEqual(food.GetUpgradeMinScore(9), food.GetUpgradeMinScore(level));
            Assert.AreEqual(7, food.GetNeedItemCount(level));
            Assert.AreEqual(15f, food.GetCookingTime(level));
            Assert.AreEqual(150, food.GetSellPrice(level));
        }
        Assert.AreEqual(100, food.GetSellPrice(int.MinValue));
        Assert.IsFalse(food.UpgradeEnable(0));
    }

    [Test]
    public void Restore_SaturatesBeforeCastAndSubtraction()
    {
        Assert.AreEqual(int.MaxValue, RestaurantClockMath.ElapsedSeconds(TimeSpan.MaxValue));
        Assert.AreEqual(0, RestaurantClockMath.ElapsedSeconds(TimeSpan.MinValue));
        Assert.AreEqual(9, RestaurantClockMath.ElapsedSeconds(TimeSpan.FromSeconds(10).Subtract(TimeSpan.FromTicks(1))));
        Assert.AreEqual(0, RestaurantClockMath.RemainingSeconds(int.MinValue, 1));
        Assert.AreEqual(0, RestaurantClockMath.RemainingSeconds(10, 10));
        Assert.AreEqual(8, RestaurantClockMath.RemainingSeconds(10, 2));
    }

    [Test]
    public void CookingTime_UsesBothLimits()
    {
        Assert.AreEqual(0.5f, RestaurantClockMath.CookingSeconds(-10f));
        Assert.AreEqual(0.5f, RestaurantClockMath.CookingSeconds(float.NaN));
        Assert.AreEqual(5.75f, RestaurantClockMath.CookingSeconds(5.75f));
        Assert.AreEqual(100000f, RestaurantClockMath.CookingSeconds(100001f));
    }

    [Test]
    public void PopupR1_EnumerateEveryOutcomeFromAuthoredAsset()
    {
        var table = AssetDatabase.LoadAssetAtPath<PopupStoreRewardTable>(
            "Assets/Resources/UI/PopupStore/PopupStoreRewardTable_R1.asset");
        Assert.IsNotNull(table);
        Assert.AreEqual(1000, table.Denominator);
        decimal[] means = { 1.206m, 3.521m, 6.045m, 11.24m, 21.51m, 32.75m };
        for (int i = 0; i < means.Length; i++)
        {
            var grade = (PopupStoreGradeTier)(i + 1);
            Assert.IsTrue(table.TryGetReward(grade, out var row, out var error), error);
            long sum = 0;
            int[] counts = new int[3];
            for (int roll = 0; roll < 1000; roll++)
            {
                Assert.IsTrue(PopupStoreRewardSelector.TrySelect(row, roll, 1000,
                    out var kind, out int amount, out error), error);
                counts[(int)kind]++;
                sum += amount;
            }
            CollectionAssert.AreEqual(new[] { 900, 97, 3 }, counts);
            Assert.AreEqual(means[i], sum / 1000m);
            Assert.IsTrue(PopupStoreRewardCalculator.TryCalculateExpectedDiamonds(row, 1000,
                out decimal expected, out error), error);
            Assert.AreEqual(means[i], expected);
        }
    }

    [Test]
    public void PopupGrades_BothSidesOfAllThresholds()
    {
        int[] thresholds = { 700, 1200, 1700, 2100, 2400 };
        for (int i = 0; i < thresholds.Length; i++)
        {
            int score = thresholds[i];
            int orders = score / 140;
            Assert.IsTrue(PopupStoreGradeCalculator.TryEvaluate(score - 1, orders, out var before, out _));
            Assert.IsTrue(PopupStoreGradeCalculator.TryEvaluate(score, orders, out var after, out _));
            Assert.AreEqual((PopupStoreGradeTier)(i + 1), before.Grade);
            Assert.AreEqual((PopupStoreGradeTier)(i + 2), after.Grade);
        }
        Assert.IsFalse(PopupStoreGradeCalculator.TryEvaluate(int.MaxValue, int.MaxValue, out _, out _));
    }
}
