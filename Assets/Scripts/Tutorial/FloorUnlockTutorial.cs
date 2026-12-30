using Muks.UI;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class FloorUnlockTutorial : MonoBehaviour
{
    [Header("Components")]
    [SerializeField] private UINavigation _tutorialNav;
    [SerializeField] private UITutorial _uiTutorial;
    [SerializeField] private UITutorialDescriptionNPC _descriptionNPC;
 
    private Coroutine _coroutine;

    public void StartFloor2Tutorial()
    {
        if (UserInfo.IsTutorialStart)
            return;

        gameObject.SetActive(true);
        if (_coroutine != null)
            StopCoroutine(_coroutine);
        _coroutine = StartCoroutine(TutorialFloor2Routine());
    }


    private IEnumerator TutorialFloor2Routine()
    {
        yield return YieldCache.WaitForSeconds(1f);
        _descriptionNPC.OnSkipOkButtonClicked(OnSkipButtonClicked);

        UserInfo.IsTutorialStart = true;
        _tutorialNav.Push("UITutorial");
        _uiTutorial.ScreenButtonSetActive(true);
        _tutorialNav.Push("UITutorialDescription");
        _descriptionNPC.PopEnabled = true;
        _uiTutorial.PopEnabled = true;
        
        yield return YieldCache.WaitForSeconds(1f);
        yield return _descriptionNPC.ShowDescription1Text("\uc774\uc81c 2\uce35\uc744 \uc6b4\uc601\ud560 \uc218 \uc788\uc2b5\ub2c8\ub2e4!", "tutorial.FloorUnlockTutorial.01");
        yield return _descriptionNPC.ShowDescription1Text("\uadf8\ub3d9\uc548 \ubaa8\uc544\ub454 \uac00\uad6c\uc640 \uc2a4\ud15d\uc744\n2\uce35\uc5d0\ub3c4 \uc0c8\ub86d\uac8c \ubc30\uce58\ud560 \uc218 \uc788\uc5b4\uc694.", "tutorial.FloorUnlockTutorial.02");
        yield return _descriptionNPC.ShowDescription1Text("\uc801\uc808\ud788 \uc2a4\ud15d\uc744 \ubc30\uce58\ud574\uc57c\n\uac00\uac8c\uac00 \uc790\ub3d9\uc73c\ub85c \uc6b4\uc601\ub429\ub2c8\ub2e4.", "tutorial.FloorUnlockTutorial.03");
        yield return _descriptionNPC.ShowDescription1Text("\uae30\uc874 \uacf5\uac04\uacfc\ub294 \ub2e4\ub978 \ubd84\uc704\uae30\ub85c\n2\uce35\uc744 \uafb8\uba70\ubcf4\ub294 \uac74 \uc5b4\ub5a8\uae4c\uc694?", "tutorial.FloorUnlockTutorial.04");
        yield return YieldCache.WaitForSeconds(0.02f);
        _tutorialNav.Pop("UITutorialDescription");
        _tutorialNav.Pop("UITutorial");
        _descriptionNPC.PopEnabled = false;
        _uiTutorial.PopEnabled = false;
        UserInfo.IsTutorialStart = false;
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
        gameObject.SetActive(false);
    }
}
