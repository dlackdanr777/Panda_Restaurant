#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// One real tutorial button callback; not physical touch or human observation.
internal static class AP01TutorialCustomerGuideProbe
{
    internal static bool TryInvoke(AP01QaPlayerContract contract, AP01TutorialObservation observation,
        FirstTutorial owner, UITutorial view, CustomerController customers,
        out CustomerVisitParty capturedParty, out string reason)
    {
        capturedParty = null; reason = null;
        try
        {
            if (contract == null || observation == null || (observation.mode != "observe-guide" && observation.mode != "observe-order" && (observation.mode != "observe-serve" && (observation.mode != "observe-cleanup" && observation.mode != "observe-complete"))) ||
                observation.phase != "WAITING_FIRST_CUSTOMER_GUIDE")
                throw new InvalidOperationException("Guide observation phase is invalid.");
            if (!Owned(contract)) throw new InvalidOperationException("Synthetic session ownership unavailable.");
            var scene = SceneManager.GetSceneByPath("Assets/Scenes/Stage1.unity");
            if (!scene.IsValid() || !scene.isLoaded || owner == null || view == null || customers == null ||
                !owner.isActiveAndEnabled || !view.isActiveAndEnabled || !customers.isActiveAndEnabled ||
                owner.gameObject.scene != scene || view.gameObject.scene != scene || customers.gameObject.scene != scene ||
                !UserInfo.IsTutorialStart || view.IsButtonClicked || customers.VisitExecution == null)
                throw new InvalidOperationException("Owned tutorial scene or guide state unavailable.");
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var ownerView = typeof(FirstTutorial).GetField("_uiTutorial", flags);
            var call = typeof(UITutorial).GetField("_addCustomerButton", flags)?.GetValue(view) as UIAddCutomerController;
            var expectedCustomers = call == null ? null : typeof(UIAddCutomerController).GetField("_customerController", flags)?.GetValue(call) as CustomerController;
            var button = typeof(UITutorial).GetField("_customerGuideButton", flags)?.GetValue(view) as Button;
            var hole = typeof(UITutorial).GetField("_customerGuideHole", flags)?.GetValue(view) as HoleClickHandler;
            if (ownerView == null || !ReferenceEquals(ownerView.GetValue(owner), view) || !ReferenceEquals(customers, expectedCustomers) ||
                button == null || hole == null || button.gameObject.scene != scene || hole.gameObject.scene != scene ||
                !button.isActiveAndEnabled || !button.gameObject.activeInHierarchy || !button.interactable ||
                button.onClick.GetPersistentEventCount() != 0 || !hole.isActiveAndEnabled ||
                !hole.gameObject.activeInHierarchy || !hole.Interactable)
                throw new InvalidOperationException("Guide control binding or readiness is invalid.");
            var party = customers.FirstReadyParty;
            if (party == null || !party.IsActive || customers.WaitCount < 1)
                throw new InvalidOperationException("No active party has reached the waiting location.");
            if (!Owned(contract) || !ReferenceEquals(party, customers.FirstReadyParty))
                throw new InvalidOperationException("Session ownership or first waiting party changed.");
            button.onClick.Invoke();
            if (!view.IsButtonClicked)
                throw new InvalidOperationException("Guide callback did not confirm acceptance; do not retry automatically.");
            capturedParty = party;
            reason = "GUIDE_INPUT_ACCEPTED";
            return true;
        }
        catch (Exception error) { reason = error.GetType().Name + ": " + error.Message; return false; }
    }
    private static bool Owned(AP01QaPlayerContract contract)
        => contract.ReadMemory(contract.Owner, contract.Config.RunId, contract.Profile, "stage1_bridge_owner", out var marker)
            == AP01QaPlayerContract.Decision.Allowed && marker.Length == 1 && marker[0] == 1;
}
#endif
