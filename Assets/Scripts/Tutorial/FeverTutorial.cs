using Muks.UI;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class FeverTutorial : MonoBehaviour
{
    [Header("Components")]
    [SerializeField] private UINavigation _tutorialNav;
    [SerializeField] private UITutorial _uiTutorial;
    [SerializeField] private UITutorialDescriptionNPC _descriptionNPC;
 
    private Coroutine _coroutine;

    public void StartTutorial()
    {
        if (UserInfo.IsTutorialStart)
            return;

        if(UserInfo.IsFeverTutorialClear)
            return;

        gameObject.SetActive(true);
        if (_coroutine != null)
            StopCoroutine(_coroutine);
        _coroutine = StartCoroutine(TutorialRoutine());
    }


    private IEnumerator TutorialRoutine()
    {
        _descriptionNPC.OnSkipOkButtonClicked(OnSkipButtonClicked);

        UserInfo.IsTutorialStart = true;
        _tutorialNav.Push("UITutorial");
        _uiTutorial.ScreenButtonSetActive(true);
        _tutorialNav.Push("UITutorialDescription");
        _descriptionNPC.PopEnabled = true;
        _uiTutorial.PopEnabled = true;
        
        yield return YieldCache.WaitForSeconds(1f);
        yield return _descriptionNPC.ShowDescription4Text("\ud53c\ubc84 \uac8c\uc774\uc9c0\uac00 \uc804\ubd80 \ucc3c\uc5b4\uc694!", "tutorial.FeverTutorial.01");
        yield return _descriptionNPC.ShowDescription4Text("\ud53c\ubc84\ud0c0\uc784\uc744 \ud65c\uc6a9\ud574\ubcf4\uc138\uc694.", "tutorial.FeverTutorial.02");
        yield return _descriptionNPC.ShowDescription4Text("피버타임에는 모든 직원이\n두 배로 빨리 움직여요!", "tutorial.FeverTutorial.03");

        yield return YieldCache.WaitForSeconds(0.02f);
        _tutorialNav.Pop("UITutorialDescription");
        _tutorialNav.Pop("UITutorial");
        _descriptionNPC.PopEnabled = false;
        _uiTutorial.PopEnabled = false;
        UserInfo.IsTutorialStart = false;
        UserInfo.IsFeverTutorialClear = true;
        gameObject.SetActive(false);
    }

    private void OnSkipButtonClicked()
    {
        _descriptionNPC.PopEnabled = true;
        _uiTutorial.PopEnabled = true;
        _tutorialNav.Pop("UITutorialDescription");
        _tutorialNav.Pop("UITutorial");
        _descriptionNPC.PopEnabled = false;
        _uiTutorial.PopEnabled = false;

        UserInfo.IsTutorialStart = false;
        UserInfo.IsFeverTutorialClear = true;
        gameObject.SetActive(false);
    }
}
