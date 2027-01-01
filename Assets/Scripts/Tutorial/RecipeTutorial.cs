using UnityEngine;
using Muks.MobileUI;
using Muks.Tween;
using System.Collections;

public class RecipeTutorial : MonoBehaviour
{
    [SerializeField] private UIRecipeTab _uiRecipeTab;
    [SerializeField] private string _targetChallengeId;

    [Space]
    [SerializeField] private MobileUINavigation _uiNav;
    [SerializeField] private UITutorial _uiTutorial;
    [SerializeField] private UITutorialDescriptionNPC _uiDescriptionNPC;
    private ChallengeManager _subscribedChallengeManager;

    private void Start()
    {
        _subscribedChallengeManager = ChallengeManager.Instance;
        _subscribedChallengeManager.OnMainChallengeUpdateHandler += RefreshRecipeBuyEventBinding;
        UserInfo.OnClearChallengeHandler += RefreshRecipeBuyEventBinding;
        RefreshRecipeBuyEventBinding();
    }

    private void OnDestroy()
    {
        if (_subscribedChallengeManager != null)
            _subscribedChallengeManager.OnMainChallengeUpdateHandler -= RefreshRecipeBuyEventBinding;
        _subscribedChallengeManager = null;
        UserInfo.OnClearChallengeHandler -= RefreshRecipeBuyEventBinding;
        StopAllCoroutines();
        if (_uiRecipeTab != null)
            _uiRecipeTab.OnBuyEvent -= OnRecipeBought;
    }

    private void RefreshRecipeBuyEventBinding()
    {
        if (_uiRecipeTab == null) return;

        _uiRecipeTab.OnBuyEvent -= OnRecipeBought;
        StopAllCoroutines();
        ChallengeData current = ChallengeManager.Instance.GetCurrentMainChallengeData();
        if (current != null && current.Id == _targetChallengeId)
            _uiRecipeTab.OnBuyEvent += OnRecipeBought;
    }

    private void OnRecipeBought()
    {
        // Main03 now explains the real Learn button before the purchase. Keep
        // the later Main13/minigame tutorial on its existing completion path.
        if (_targetChallengeId == "MainReward03" && QuestProgressGuidance.IsInstalledIn(gameObject.scene)) return;
        StopAllCoroutines();
        StartCoroutine(StartTutorial());
    }

    private IEnumerator StartTutorial()
    {
        if (UserInfo.IsTutorialStart || UserInfo.IsRecipeTutorialClear) yield break;

        UserInfo.IsTutorialStart = true;
        _uiNav.Push("UITutorial");
        _uiNav.Push("UITutorialDescription");
        _uiDescriptionNPC.SkipButtonSetActive(false);
        _uiTutorial.ScreenButtonSetActive(true);
        yield return YieldCache.WaitForSeconds(2);
        yield return _uiDescriptionNPC.ShowDescription2Text("\uc0c8\ub85c\uc6b4 \ub808\uc2dc\ud53c\ub97c \ubc30\uc6b0\uc168\uad70\uc694!", "tutorial.RecipeTutorial.01");
        yield return _uiDescriptionNPC.ShowDescription2Text("\uc0c8\ub85c\uc6b4 \ub808\uc2dc\ud53c\ub97c \ubc30\uc6b0\uba74\n<color={0}>\uc0c8\ub85c\uc6b4 \uc190\ub2d8</color>\uc774 \ub4f1\uc7a5\ud569\ub2c8\ub2e4!", "tutorial.RecipeTutorial.02", new object[] { Utility.ColorToHex(Utility.GetColor(ColorType.Positive)) });
        yield return _uiDescriptionNPC.ShowDescription2Text("\ub3c4\uac10\uc744 \ud1b5\ud574\uc11c \uc0c8\ub85c\uc6b4 \uc190\ub2d8\uc758\n\ub4f1\uc7a5\uc870\uac74\uc744 \ud655\uc778\ud560 \uc218 \uc788\uc2b5\ub2c8\ub2e4.", "tutorial.RecipeTutorial.03");

        _uiTutorial.PunchHoleSetActive(false);
        _uiTutorial.PopEnabled = true;
        _uiDescriptionNPC.PopEnabled = true;
        yield return YieldCache.WaitForSeconds(0.02f);
        _uiNav.Pop("UITutorial");
        _uiNav.Pop("UITutorialDescription");
        _uiTutorial.PopEnabled = false;
        _uiDescriptionNPC.PopEnabled = false;
        UserInfo.IsTutorialStart = false;
        UserInfo.IsRecipeTutorialClear = true;
    }
}
