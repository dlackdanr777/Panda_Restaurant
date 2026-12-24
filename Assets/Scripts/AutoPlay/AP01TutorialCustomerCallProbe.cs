#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// One existing tutorial call-button event per request. Not currently wired.
// This is synthetic UI callback invocation, not a physical touch or user study.
internal static class AP01TutorialCustomerCallProbe
{
    internal static bool TryInvokeOne(AP01QaPlayerContract contract, AP01TutorialObservation observation,
        FirstTutorial owner, UITutorial view, int expectedBefore, out string reason)
    {
        reason = null;
        try
        {
            if (contract == null || observation == null || (observation.mode != "observe-call" && observation.mode != "observe-guide" && observation.mode != "observe-order" && (observation.mode != "observe-serve" && (observation.mode != "observe-cleanup" && observation.mode != "observe-complete"))) ||
                observation.phase != "WAITING_FIRST_CUSTOMER_CALL" || expectedBefore < 0)
                throw new InvalidOperationException("Customer-call observation phase or counter is invalid.");
            if (!Owned(contract)) throw new InvalidOperationException("Synthetic session ownership unavailable.");
            var scene = SceneManager.GetSceneByPath("Assets/Scenes/Stage1.unity");
            if (!scene.IsValid() || !scene.isLoaded || owner == null || view == null ||
                !owner.isActiveAndEnabled || !view.isActiveAndEnabled || !UserInfo.IsTutorialStart ||
                owner.gameObject.scene != scene || view.gameObject.scene != scene || view.IsButtonClicked)
                throw new InvalidOperationException("Tutorial scene, view, or call step unavailable.");
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var ownerView = typeof(FirstTutorial).GetField("_uiTutorial", flags);
            var callField = typeof(UITutorial).GetField("_addCustomerButton", flags);
            var holeField = typeof(UITutorial).GetField("_addCustomerHole", flags);
            if (ownerView == null || callField == null || holeField == null ||
                !ReferenceEquals(ownerView.GetValue(owner), view))
                throw new InvalidOperationException("Tutorial bindings are ambiguous.");
            var call = callField.GetValue(view) as UIAddCutomerController;
            var hole = holeField.GetValue(view) as HoleClickHandler;
            if (call == null || hole == null || !call.isActiveAndEnabled ||
                !call.gameObject.activeInHierarchy || call.gameObject.scene != scene ||
                !hole.isActiveAndEnabled || !hole.gameObject.activeInHierarchy || hole.gameObject.scene != scene || !hole.Interactable)
                throw new InvalidOperationException("Tutorial call controls are not ready.");
            var customerField = typeof(UIAddCutomerController).GetField("_customerController", flags);
            var fillField = typeof(UIAddCutomerController).GetField("_addCustomerButton", flags);
            var innerButtonField = typeof(FillAmountButton).GetField("_button", flags);
            var customers = customerField?.GetValue(call) as CustomerController;
            var fill = fillField?.GetValue(call) as FillAmountButton;
            var button = fill == null ? null : innerButtonField?.GetValue(fill) as Button;
            if (customers == null || !customers.isActiveAndEnabled || customers.gameObject.scene != scene ||
                customers.VisitExecution == null || !GameManager.HasInstance || CustomerController.IsMaxCount ||
                GameManager.Instance.TotalTabCount < 2 || GameManager.Instance.TotalTabCount > 100 ||
                expectedBefore >= GameManager.Instance.TotalTabCount || customers.TabCount != expectedBefore ||
                button == null || !button.isActiveAndEnabled || !button.gameObject.activeInHierarchy ||
                !button.interactable || button.onClick.GetPersistentEventCount() != 0)
                throw new InvalidOperationException("Customer call counter, visit execution, or button is not ready.");
            if (!Owned(contract)) throw new InvalidOperationException("Synthetic session ownership changed before input.");
            button.onClick.Invoke();
            bool callbackObserved = view.IsButtonClicked;
            bool countAdvanced = customers.TabCount == expectedBefore + 1;
            if (!callbackObserved && !countAdvanced)
                throw new InvalidOperationException("Call input had no observed progress; do not retry automatically.");
            reason = callbackObserved ? "CUSTOMER_CALLBACK_OBSERVED" : "CALL_COUNTER_ADVANCED";
            return true;
        }
        catch (Exception error) { reason = error.GetType().Name + ": " + error.Message; return false; }
    }

    private static bool Owned(AP01QaPlayerContract contract)
        => contract.ReadMemory(contract.Owner, contract.Config.RunId, contract.Profile, "stage1_bridge_owner", out var marker)
            == AP01QaPlayerContract.Decision.Allowed && marker.Length == 1 && marker[0] == 1;
}
#endif
