using UnityEngine;
using Muks.MobileUI;
using Muks.Tween;
using System.Collections;

public class FurnitureTutorial : MonoBehaviour
{
    [SerializeField] private UIFurniture _uiFurniture;
    [SerializeField] private string _targetChallengeId;

    [Space]
    [SerializeField] private Transform _punchHoleTarget;
    [SerializeField] private MobileUINavigation _uiNav;
    [SerializeField] private UITutorial _uiTutorial;
    [SerializeField] private UITutorialDescriptionNPC _uiDescriptionNPC;
    private ChallengeManager _subscribedChallengeManager;

    private void Start()
    {
        _subscribedChallengeManager = ChallengeManager.Instance;
        _subscribedChallengeManager.OnMainChallengeUpdateHandler += RefreshFurnitureBuyEventBinding;
        UserInfo.OnClearChallengeHandler += RefreshFurnitureBuyEventBinding;
        RefreshFurnitureBuyEventBinding();
    }

    private void OnDestroy()
    {
        if (_subscribedChallengeManager != null)
            _subscribedChallengeManager.OnMainChallengeUpdateHandler -= RefreshFurnitureBuyEventBinding;
        _subscribedChallengeManager = null;
        UserInfo.OnClearChallengeHandler -= RefreshFurnitureBuyEventBinding;
        StopAllCoroutines();
        if (_uiFurniture != null)
            _uiFurniture.OnBuyEvent -= OnFurnitureBought;
    }

    private void RefreshFurnitureBuyEventBinding()
    {
        if (_uiFurniture == null) return;

        _uiFurniture.OnBuyEvent -= OnFurnitureBought;
        StopAllCoroutines();
        ChallengeData current = ChallengeManager.Instance.GetCurrentMainChallengeData();
        if (current != null && current.Id == _targetChallengeId)
        {
            _uiFurniture.OnBuyEvent += OnFurnitureBought;
            //DebugLog.Log("가구 튜토리얼 이벤트 바인딩");
        }

    }

    private void OnFurnitureBought()
    {
        StopAllCoroutines();
        StartCoroutine(StartTutorial());
    }


    private IEnumerator StartTutorial()
    {
        if(UserInfo.IsTutorialStart || UserInfo.IsFurnitureTutorialClear) yield break;

        UserInfo.IsTutorialStart = true;
        _uiNav.Push("UITutorial");
        _uiNav.Push("UITutorialDescription");
        _uiDescriptionNPC.SkipButtonSetActive(false);
        _uiTutorial.ScreenButtonSetActive(true);
        yield return YieldCache.WaitForSeconds(1);
        _uiTutorial.PunchHoleSetActive(true);
        _uiTutorial.CustomHoleSetActive(true, 400f, "",_punchHoleTarget, false);
        yield return YieldCache.WaitForSeconds(2);
        yield return _uiDescriptionNPC.ShowDescription2Text("\uac00\uad6c\ub97c \uad6c\ub9e4\ud558\uba74 \ud3c9\uc810\uc774 \uc624\ub985\ub2c8\ub2e4.", "tutorial.FurnitureTutorial.01");
        yield return _uiDescriptionNPC.ShowDescription2Text("\ud3c9\uc810\uc774 \uc624\ub974\uba74 \uc0c8\ub85c\uc6b4 \uac00\uad6c\ub098\n\ub808\uc2dc\ud53c\ub97c \ubc30\uc6b8 \uc218 \uc788\uac8c \ub429\ub2c8\ub2e4.", "tutorial.FurnitureTutorial.02");
        yield return _uiDescriptionNPC.ShowDescription2Text("\ud3c9\uc810\uc744 \uc62c\ub9ac\uace0 \ub2e4\uc591\ud55c \uc544\uc774\ud15c\uc744\n\uad6c\ub9e4\ud574\ubcf4\uc138\uc694!", "tutorial.FurnitureTutorial.03");

        _uiTutorial.PunchHoleSetActive(false);
        _uiTutorial.PopEnabled = true;
        _uiDescriptionNPC.PopEnabled = true;
        yield return YieldCache.WaitForSeconds(0.02f);
        _uiNav.Pop("UITutorial");
        _uiNav.Pop("UITutorialDescription");
        _uiTutorial.PopEnabled = false;
        _uiDescriptionNPC.PopEnabled = false;
        UserInfo.IsTutorialStart = false;
        UserInfo.IsFurnitureTutorialClear = true;
        gameObject.SetActive(false);
    }
}
