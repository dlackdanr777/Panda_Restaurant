#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// One existing tutorial serving callback; no direct payment or state mutation.
internal static class AP01TutorialServingProbe
{
    internal static bool TryInvoke(AP01QaPlayerContract contract, AP01TutorialObservation observation,
        FirstTutorial owner, UITutorial view, CustomerVisitParty party, TableData expectedTable,
        TableOrderIdentity expectedOrder, out TableUseIdentity use, out DropCoinArea coinArea,
        out long beforeMoney, out int beforeCount, out string reason)
    {
        use = null; coinArea = null; beforeMoney = 0; beforeCount = 0; reason = null;
        try
        {
            if (contract == null || observation == null || (observation.mode != "observe-serve" && (observation.mode != "observe-cleanup" && observation.mode != "observe-complete")) ||
                observation.phase != "WAITING_FIRST_SERVING" || party == null || expectedTable == null || expectedOrder == null)
                throw new InvalidOperationException("Serving observation identity or phase is invalid.");
            if (!Owned(contract)) throw new InvalidOperationException("Synthetic session ownership unavailable.");
            var scene = SceneManager.GetSceneByPath("Assets/Scenes/Stage1.unity");
            if (!scene.IsValid() || !scene.isLoaded || owner == null || view == null ||
                !owner.isActiveAndEnabled || !view.isActiveAndEnabled || owner.gameObject.scene != scene ||
                view.gameObject.scene != scene || !UserInfo.IsTutorialStart || view.IsButtonClicked)
                throw new InvalidOperationException("Owned serving tutorial scene or state unavailable.");
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var ownerView = typeof(FirstTutorial).GetField("_uiTutorial", flags);
            var manager = typeof(UITutorial).GetField("_tableManager", flags)?.GetValue(view) as TableManager;
            var control = typeof(UITutorial).GetField("_servingButton", flags)?.GetValue(view) as TableButton;
            var hole = typeof(UITutorial).GetField("_servingHole", flags)?.GetValue(view) as HoleClickHandler;
            var button = control == null ? null : typeof(TableButton).GetField("_button", flags)?.GetValue(control) as Button;
            if (ownerView == null || !ReferenceEquals(ownerView.GetValue(owner), view) || manager == null ||
                manager.gameObject.scene != scene || control == null || hole == null || button == null ||
                control.gameObject.scene != scene || hole.gameObject.scene != scene || button.gameObject.scene != scene ||
                !control.isActiveAndEnabled || !control.gameObject.activeInHierarchy ||
                !hole.isActiveAndEnabled || !hole.gameObject.activeInHierarchy || !hole.Interactable ||
                !button.isActiveAndEnabled || !button.gameObject.activeInHierarchy || !button.interactable ||
                button.onClick.GetPersistentEventCount() != 0)
                throw new InvalidOperationException("Serving control binding or readiness is invalid.");
            var table = manager.GetTableData(ERestaurantFloorType.Floor1, TableType.Table1);
            var currentUse = table == null ? null : table.CurrentUse;
            if (!ReferenceEquals(table, expectedTable) || table == null || table.gameObject.scene != scene ||
                currentUse == null || !currentUse.IsSingle || !currentUse.IsCurrent(table) || !currentUse.Seated ||
                !ReferenceEquals(currentUse.Party, party) || !ReferenceEquals(table.CurrentFood.Identity, expectedOrder) ||
                !expectedOrder.IsCurrent(table) || !expectedOrder.OrderAccepted || !expectedOrder.CookingCompleted ||
                expectedOrder.ServingStarted || !TableManager.IsFoodAtCounter(expectedOrder) ||
                table.CurrentFood.FoodData == null || table.DropCoinAreas == null || table.SitIndex < 0 ||
                table.SitIndex >= table.DropCoinAreas.Length)
                throw new InvalidOperationException("Same guided party, completed order, or serving food is unavailable.");
            var area = table.DropCoinAreas[table.SitIndex];
            if (area == null || area.gameObject.scene != scene)
                throw new InvalidOperationException("Settlement coin area is unavailable.");
            long money = area.CurrentMoney; int count = area.Count;
            if (!Owned(contract) || !expectedOrder.IsCurrent(table))
                throw new InvalidOperationException("Session or serving identity changed.");
            button.onClick.Invoke();
            if (!view.IsButtonClicked || !expectedOrder.IsCurrent(table) || !expectedOrder.ServingStarted)
                throw new InvalidOperationException("Tutorial input did not confirm same-order serving; no automatic retry.");
            use = currentUse; coinArea = area; beforeMoney = money; beforeCount = count;
            reason = "SERVING_STARTED_SAME_IDENTITY";
            return true;
        }
        catch (Exception error) { reason = error.GetType().Name + ": " + error.Message; return false; }
    }
    private static bool Owned(AP01QaPlayerContract contract)
        => contract.ReadMemory(contract.Owner, contract.Config.RunId, contract.Profile, "stage1_bridge_owner", out var marker)
            == AP01QaPlayerContract.Decision.Allowed && marker.Length == 1 && marker[0] == 1;
}
#endif
