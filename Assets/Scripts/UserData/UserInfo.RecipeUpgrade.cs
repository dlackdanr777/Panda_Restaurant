using System;
using System.Collections.Generic;
using Muks.BackEnd;

public static partial class UserInfo
{
    internal static Func<bool> CaptureRecipeUpgradeContext()
    {
        var levels = _giveRecipeLevelDic;
        var items = _giveGachaItemCountDic;
        var owner = BackendManager.ExistingInstance;
        bool loggedIn = owner != null && owner.IsLogin;
        var session = loggedIn ? owner.CaptureWriteSession() : null;
        return () => ReferenceEquals(levels, _giveRecipeLevelDic)
            && ReferenceEquals(items, _giveGachaItemCountDic)
            && ReferenceEquals(owner, BackendManager.ExistingInstance)
            && (loggedIn ? owner != null && session != null && session() : owner == null || !owner.IsLogin);
    }

    internal static bool TryCommitRecipeUpgrade(FoodData recipe, int expectedLevel)
    {
        if (recipe == null || !recipe.UpgradeEnable(expectedLevel)) return false;
        if (!FoodDataManager.Instance.TryGetFoodData(recipe.Id, out var current)
            || !ReferenceEquals(recipe, current)) return false;
        if (recipe.IsNeedItem())
        {
            if (!ItemManager.Instance.IsGachaItem(recipe.NeedItem)) return false;
        }
        else if (!IsScoreValid(recipe.GetUpgradeMinScore(expectedLevel))) return false;

        if (EconomyInventoryReservation != null ||
            !RecipeUpgradeTransaction.TryApply(recipe, expectedLevel, _giveRecipeLevelDic,
                _giveGachaItemCountDic, TryAddMoney)) return false;
        OnUpgradeRecipeHandler?.Invoke();
        return true;
    }
}

// Synchronous main-thread commit. Only the existing wallet publishes gold mutations.
public static class RecipeUpgradeTransaction
{
    public static bool TryApply(FoodData recipe, int expectedLevel, Dictionary<string, int> levels,
        Dictionary<string, int> items, Func<long, bool> tryAddMoney)
    {
        if (recipe == null || string.IsNullOrEmpty(recipe.Id) || levels == null ||
            !recipe.UpgradeEnable(expectedLevel) || !levels.TryGetValue(recipe.Id, out int level)
            || level != expectedLevel) return false;

        if (recipe.IsNeedItem())
        {
            int cost = recipe.GetNeedItemCount(level);
            if (cost <= 0 || items == null || !items.TryGetValue(recipe.NeedItem, out int owned)
                || owned < cost) return false;
            items[recipe.NeedItem] = owned - cost;
            levels[recipe.Id] = level + 1;
            return true;
        }

        if (tryAddMoney == null || !recipe.TryGetUpgradePrice(level, out int price)) return false;
        // TryAddMoney returns false before publishing. Successful observers must see the new level.
        levels[recipe.Id] = level + 1;
        if (tryAddMoney(-price)) return true;
        levels[recipe.Id] = level;
        return false;
    }
}
