#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Deliberately not invoked by the current observation mode. A future,
// separately selected and validated mode can request exactly one existing
// first-cleaning button event; this is not a physical touch or user study.
internal static class AP01TutorialCleaningProbe
{
    internal static bool TryInvokeOne(AP01QaPlayerContract contract, AP01TutorialObservation observation,
        FirstTutorial owner, UITutorial view, int expectedBefore, out string reason)
    {
        reason = null;
        try
        {
            if (contract == null || observation == null || (observation.mode != "observe-clean" && observation.mode != "observe-call" && observation.mode != "observe-guide" && observation.mode != "observe-order" && (observation.mode != "observe-serve" && (observation.mode != "observe-cleanup" && observation.mode != "observe-complete"))) ||
                observation.phase != "WAITING_FIRST_CLEANING_TOUCH" || expectedBefore < 0 || expectedBefore > 2)
                throw new InvalidOperationException("First cleaning observation mode or count is invalid.");
            if (!Owned(contract)) throw new InvalidOperationException("Synthetic session ownership unavailable.");
            var scene = SceneManager.GetSceneByPath("Assets/Scenes/Stage1.unity");
            if (!scene.IsValid() || !scene.isLoaded || owner == null || view == null ||
                !owner.isActiveAndEnabled || !view.isActiveAndEnabled || !UserInfo.IsTutorialStart ||
                owner.gameObject.scene != scene || view.gameObject.scene != scene)
                throw new InvalidOperationException("First tutorial scene or view unavailable.");
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var ownerView = typeof(FirstTutorial).GetField("_uiTutorial", flags);
            var countField = typeof(FirstTutorial).GetField("_touchCount", flags);
            var buttonField = typeof(UITutorial).GetField("_screenButton", flags);
            if (ownerView == null || countField == null || buttonField == null ||
                !ReferenceEquals(ownerView.GetValue(owner), view) || countField.FieldType != typeof(int))
                throw new InvalidOperationException("First tutorial bindings are ambiguous.");
            var button = buttonField.GetValue(view) as Button;
            if (button == null || !button.isActiveAndEnabled || !button.gameObject.activeInHierarchy ||
                !button.interactable || button.onClick.GetPersistentEventCount() != 0 ||
                (int)countField.GetValue(owner) != expectedBefore)
                throw new InvalidOperationException("First cleaning input is not ready or does not match the expected count.");
            if (!Owned(contract)) throw new InvalidOperationException("Synthetic session ownership changed before input.");
            button.onClick.Invoke();
            if ((int)countField.GetValue(owner) != expectedBefore + 1)
                throw new InvalidOperationException("First cleaning event did not advance exactly one touch.");
            return true;
        }
        catch (Exception error) { reason = error.GetType().Name + ": " + error.Message; return false; }
    }

    private static bool Owned(AP01QaPlayerContract contract)
        => contract.ReadMemory(contract.Owner, contract.Config.RunId, contract.Profile, "stage1_bridge_owner", out var marker)
            == AP01QaPlayerContract.Decision.Allowed && marker.Length == 1 && marker[0] == 1;
}
#endif
