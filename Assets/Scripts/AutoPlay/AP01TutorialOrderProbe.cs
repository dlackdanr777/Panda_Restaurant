#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// One existing tutorial order callback. Input acceptance is checked against
// the same game-owned order identity; it is not a physical click.
internal static class AP01TutorialOrderProbe
{
    internal static bool TryInvoke(AP01QaPlayerContract contract, AP01TutorialObservation observation,
        FirstTutorial owner, UITutorial view, CustomerVisitParty party, out TableData table,
        out TableOrderIdentity order, out KitchenSystem kitchen, out string reason)
    {
        table = null; order = null; kitchen = null; reason = null;
        try
        {
            if (contract == null || observation == null || (observation.mode != "observe-order" && (observation.mode != "observe-serve" && (observation.mode != "observe-cleanup" && observation.mode != "observe-complete"))) ||
                observation.phase != "WAITING_FIRST_ORDER" || party == null)
                throw new InvalidOperationException("Order observation phase or party is invalid.");
            if (!Owned(contract)) throw new InvalidOperationException("Synthetic session ownership unavailable.");
            var scene = SceneManager.GetSceneByPath("Assets/Scenes/Stage1.unity");
            if (!scene.IsValid() || !scene.isLoaded || owner == null || view == null ||
                !owner.isActiveAndEnabled || !view.isActiveAndEnabled || owner.gameObject.scene != scene ||
                view.gameObject.scene != scene || !UserInfo.IsTutorialStart || view.IsButtonClicked)
                throw new InvalidOperationException("Owned order tutorial scene or state unavailable.");
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var ownerView = typeof(FirstTutorial).GetField("_uiTutorial", flags);
            var manager = typeof(UITutorial).GetField("_tableManager", flags)?.GetValue(view) as TableManager;
            var control = typeof(UITutorial).GetField("_orderButton", flags)?.GetValue(view) as TableButton;
            var hole = typeof(UITutorial).GetField("_orderHole", flags)?.GetValue(view) as HoleClickHandler;
            var button = control == null ? null : typeof(TableButton).GetField("_button", flags)?.GetValue(control) as Button;
            if (ownerView == null || !ReferenceEquals(ownerView.GetValue(owner), view) ||
                manager == null || manager.gameObject.scene != scene || control == null || hole == null || button == null ||
                control.gameObject.scene != scene || hole.gameObject.scene != scene || button.gameObject.scene != scene ||
                !control.isActiveAndEnabled || !control.gameObject.activeInHierarchy ||
                !hole.isActiveAndEnabled || !hole.gameObject.activeInHierarchy || !hole.Interactable ||
                !button.isActiveAndEnabled || !button.gameObject.activeInHierarchy || !button.interactable ||
                button.onClick.GetPersistentEventCount() != 0)
                throw new InvalidOperationException("Order control binding or readiness is invalid.");
            var data = manager.GetTableData(ERestaurantFloorType.Floor1, TableType.Table1);
            var use = data == null ? null : data.CurrentUse;
            var identity = data == null ? null : data.CurrentFood.Identity;
            var cook = typeof(TableManager).GetField("_kitchenSystem", flags)?.GetValue(manager) as KitchenSystem;
            if (data == null || data.gameObject.scene != scene || use == null || !use.IsSingle ||
                !use.IsCurrent(data) || !use.Seated || !ReferenceEquals(use.Party, party) ||
                identity == null || !identity.IsCurrent(data) || identity.OrderAccepted || identity.CookingTerminal ||
                data.TableState != ETableState.Seating || data.CurrentFood.FoodData == null ||
                !UserInfo.IsGiveRecipe(data.CurrentFood.FoodData.Id) || cook == null || cook.gameObject.scene != scene)
                throw new InvalidOperationException("The exact guided single-person table and prepared order are not ready.");
            if (!Owned(contract) || !identity.IsCurrent(data))
                throw new InvalidOperationException("Session or order ownership changed.");
            button.onClick.Invoke();
            if (!view.IsButtonClicked || !identity.IsCurrent(data) || !identity.OrderAccepted)
                throw new InvalidOperationException("Tutorial input did not confirm actual order acceptance; no automatic retry.");
            table = data; order = identity; kitchen = cook;
            reason = "ORDER_ACCEPTED_SAME_IDENTITY";
            return true;
        }
        catch (Exception error) { reason = error.GetType().Name + ": " + error.Message; return false; }
    }
    private static bool Owned(AP01QaPlayerContract contract)
        => contract.ReadMemory(contract.Owner, contract.Config.RunId, contract.Profile, "stage1_bridge_owner", out var marker)
            == AP01QaPlayerContract.Decision.Allowed && marker.Length == 1 && marker[0] == 1;
}
#endif
