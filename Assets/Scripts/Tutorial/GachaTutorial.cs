using Muks.DataBind;
using Muks.UI;
using Muks.BackEnd;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class GachaTutorial : MonoBehaviour
{
    [Header("Components")]
    [SerializeField] private UINavigationCoordinator _coordinator;
    [SerializeField] private UINavigation _mainNav;
    [SerializeField] private UINavigation _tutorialNav;
    [SerializeField] private UITutorial _uiTutorial;
    [SerializeField] private UITutorialDescriptionNPC _descriptionNPC;
    [SerializeField] private UIGacha _uiGacha;
    [SerializeField] private UIItemGacha _itemGacha;
    [SerializeField] private Button _shopButton;
    [SerializeField] private Button _recipeButton;
    [SerializeField] private Button _gachaButton;
 
    private Coroutine _coroutine;
    private bool _gachaCompleted;
    private FoodData _foodData;
    private bool _tutorialRunActive;
    private bool _itemInputAccepted;
    private bool _saveErrorShown;
    private BackendManager _saveOwner;
    private GameDataRestoreQuery _saveQuery;
    private GameDataSaveRequest _itemSave;
    private GameDataSaveRequest _completionSave;
    private UIRecipeTab _guidedRecipe;
    private bool _recipeGuidanceActive;

    // MainReward12 is the item-machine tutorial, not an employment/paid-machine
    // unlock. Check the actual current CSV quest and predecessor claims.
    public static bool IsCurrentItemTutorialQuest()
    {
        if (UserInfo.CurrentStage != EStage.Stage1 || !UserInfo.IsFirstTutorialClear
            || UserInfo.IsMiniGameTutorialClear || UserInfo.GetIsClearChallenge("MainReward12")) return false;
        var current = ChallengeManager.Instance.GetCurrentMainChallengeData();
        if (current == null || current.Id != "MainReward12" || current.Type != ChallengeType.TYPE25) return false;
        for (int i = 1; i < 12; i++)
            if (!UserInfo.GetIsClearChallenge("MainReward" + i.ToString("D2"))) return false;
        return true;
    }

    protected virtual bool CaptureSaveSession()
    {
        _saveOwner = BackendManager.Instance;
        _saveQuery = _saveOwner.CurrentMailReceiveQuery;
        return IsCapturedSessionCurrent() && CanBeginItemMutation();
    }

    protected virtual bool IsCapturedSessionCurrent() => _saveOwner != null && _saveQuery != null
        && _saveOwner.IsCurrentGameDataQuery(_saveQuery);

    protected virtual bool CanBeginItemMutation() => IsCapturedSessionCurrent()
        && _saveOwner.StaffRuntime.CanMutate
        && _saveOwner.CanSaveLegacyGameData
        && (_saveOwner.CurrentGameDataSaveCoordinator == null
            || _saveOwner.CurrentGameDataSaveCoordinator.CanStartPurchase);

    protected virtual GameDataSaveRequest SaveTutorialProgress() =>
        _saveOwner.RequestGameDataAutosave(requireGameplay: false);

    protected virtual void ReportProgressError(string message) => PopupManager.Instance.ShowDisplayText(message);

    private bool TryAcceptTutorialItem()
    {
        if (!_tutorialRunActive || _itemInputAccepted || !IsCurrentItemTutorialQuest()
            || !IsCapturedSessionCurrent() || !CanBeginItemMutation()) return false;
        _itemInputAccepted = true; // HoleClickHandler can dispatch the same pointer-up twice.
        bool saveRequested = false;
        bool applyAttempted = false;
        try
        {
            GachaItemData item = ItemManager.Instance.GetGachaItemData("GOTCHA91");
            applyAttempted = true;
            if (!_itemGacha.StartAddItem(item))
            {
                ReportProgressError("아이템 안내를 진행할 수 없습니다. 현재 상태를 확인해 주세요.");
                return false;
            }
            saveRequested = true;
            _itemSave = SaveTutorialProgress();
            return true;
        }
        catch (System.Exception exception)
        {
            DebugLog.LogError("아이템 안내 처리 확인 필요: " + exception.Message);
            // Never replay a partially applied result. Preserve it through the normal
            // guarded path if possible; neither this catch nor its view is a receipt.
            if (applyAttempted && UserInfo.IsGiveGachaItem("GOTCHA91")
                && !saveRequested && IsCapturedSessionCurrent())
            {
                try { _itemSave = SaveTutorialProgress(); }
                catch (System.Exception saveException) { DebugLog.LogError(saveException.Message); }
            }
            ReportProgressError("처리 상태를 확인할 수 없습니다. 추가 조작을 멈춰 주세요.");
            _saveErrorShown = true;
            return false;
        }
    }

    private bool IsSaveConfirmed(GameDataSaveRequest request) => !_saveErrorShown
        && IsCapturedSessionCurrent() && request != null
        && request.Status == GameDataSaveRequestStatus.SuccessConfirmed && request.Receipt != null;

    private GameDataSaveRequest BeginCompletionSave()
    {
        if (_completionSave != null) return _completionSave;
        if (!_tutorialRunActive || !_itemInputAccepted || !IsSaveConfirmed(_itemSave)) return null;
        UserInfo.IsMiniGameTutorialClear = true; // serialized intent; UI waits for the receipt below
        _completionSave = SaveTutorialProgress();
        return _completionSave;
    }

    private IEnumerator WaitForSave(GameDataSaveRequest request)
    {
        while (!IsSaveConfirmed(request))
        {
            bool failed = !IsCapturedSessionCurrent() || request == null
                || (request.Status != GameDataSaveRequestStatus.Accepted
                    && request.Status != GameDataSaveRequestStatus.Sending);
            if (failed && !_saveErrorShown)
            {
                _saveErrorShown = true;
                ReportProgressError("저장 상태를 확인할 수 없습니다. 추가 조작을 멈춰 주세요.");
            }
            yield return null; // Unknown/failed requests are not reset or retransmitted.
        }
    }

    private void Awake()
    {
        DataBind.SetUnityActionValue("ShortCut10", OnShortCut10ButtonClicked);
    }

    public void StartTutorial()
    {
        if (_tutorialRunActive || UserInfo.IsTutorialStart || !IsCurrentItemTutorialQuest()
            || !CaptureSaveSession())
            return;

        _tutorialRunActive = true;
        _itemInputAccepted = false;
        _saveErrorShown = false;
        _gachaCompleted = false;
        gameObject.SetActive(true);
        if (_coroutine != null)
            StopCoroutine(_coroutine);
        _coroutine = StartCoroutine(TutorialRoutine());
    }

    private IEnumerator TutorialRoutine()
    {


        UserInfo.IsTutorialStart = true;
        _tutorialNav.Push("UITutorial");
        _uiTutorial.ScreenButtonSetActive(true);
        _tutorialNav.Push("UITutorialDescription");
        _descriptionNPC.SkipButtonSetActive(false);
        yield return YieldCache.WaitForSeconds(1f);

        // A persisted tutorial item resumes guidance without another item/count grant.
        if (UserInfo.IsGiveGachaItem("GOTCHA91") && UserInfo.TotalUseGachaMachineCount > 0)
        {
            _itemInputAccepted = true;
            _gachaCompleted = true;
            _itemSave = SaveTutorialProgress();
        }
        else
        {

        yield return _descriptionNPC.ShowDescription1Text("\uac00\ucc60\uc0f5\uc5d0 \uc624\uc2e0 \uac78 \ud658\uc601\ud569\ub2c8\ub2e4!", "tutorial.GachaTutorial.01");
        yield return _descriptionNPC.ShowDescription1Text("\ub2e4\uc774\uc544\ub97c \uc0ac\uc6a9\ud574\uc11c \ud3c9\uc18c\uc5d0 \uc5bb\uae30 \ud798\ub4e0\n\uc544\uc774\ud15c\uc744 \ud68d\ub4dd\ud560 \uc218 \uc788\uc5b4\uc694.", "tutorial.GachaTutorial.02");
        yield return _descriptionNPC.ShowDescription1Text("\ub808\uc2dc\ud53c, \uc2a4\ud0a8 \uadf8\ub9ac\uace0 \uac00\uac8c \uc2a4\ud0ef\uc744\n\uac15\ud654\ud558\ub294 \uc544\uc774\ud15c\uc744 \uc5bb\uc744 \uc218 \uc788\uc5b4\uc694.", "tutorial.GachaTutorial.03");
        yield return _descriptionNPC.ShowDescription1Text("\uac00\ucc60\ub97c \ud55c\ubc88 \ubf51\uc544\ubcfc\uae4c\uc694?", "tutorial.GachaTutorial.04");
        yield return YieldCache.WaitForSeconds(1f);
        _uiTutorial.PunchHoleSetActive(true);
        _uiTutorial.Gacha1ButtonSetActive(true, _itemGacha.SingleButton.transform as RectTransform);
        _uiTutorial.CustomHoleSetActive(true, 350, "Tutorial Gacha1 Button", _uiTutorial.Gacha1Button.transform);
        _uiGacha.GachaStepHandler += OnGachaCompletedEvent;
        _uiTutorial.Gacha1Button.AddListener(() => TryAcceptTutorialItem());
        _itemGacha.SingleButton.gameObject.SetActive(false);
        _tutorialNav.Push("UITutorial");
        while (!_itemInputAccepted)
            yield return YieldCache.WaitForSeconds(0.01f);

        _uiTutorial.Gacha1ButtonSetActive(false);
        }
        yield return WaitForSave(_itemSave);
        _descriptionNPC.PopEnabled = true;
        _uiTutorial.PopEnabled = true;
        yield return YieldCache.WaitForSeconds(0.02f);
        _tutorialNav.Pop("UITutorialDescription");
        _tutorialNav.Pop("UITutorial");
        _mainNav.Push("UIGacha");
        while (!_gachaCompleted)
            yield return YieldCache.WaitForSeconds(0.01f);

        _uiGacha.GachaStepHandler -= OnGachaCompletedEvent;
        _gachaCompleted = false;
        _descriptionNPC.PopEnabled = false;
        _uiTutorial.PopEnabled = false;
        _tutorialNav.Push("UITutorial");
        _tutorialNav.Push("UITutorialDescription");
        _descriptionNPC.SkipButtonSetActive(false);
        _uiTutorial.ScreenButtonSetActive(true);
        yield return YieldCache.WaitForSeconds(1);
        yield return _descriptionNPC.ShowDescription1Text("\uc774\uc81c \ub808\uc2dc\ud53c\ub97c \ud1b5\ud574\uc11c \uc0c8\ub85c\uc6b4 \uba54\ub274\ub97c \uc81c\uc791\ud560 \uc218 \uc788\uc5b4\uc694.", "tutorial.GachaTutorial.05");
        yield return _descriptionNPC.ShowDescription1Text("\uc0c8 \uc190\ub2d8\uc744 \uc704\ud574 \ubc14\ub85c \uc74c\uc2dd\uc744 \ub9cc\ub4e4\ub7ec \uac00\ubd10\uc694!", "tutorial.GachaTutorial.06");
        _mainNav.AllPop();
        yield return YieldCache.WaitForSeconds(1f);
        _uiTutorial.PunchHoleSetActive(true);
        _uiTutorial.CustomHoleSetActive(true, 200, _shopButton.name, _shopButton.transform, false);
        while (!_uiTutorial.IsButtonClicked)
            yield return YieldCache.WaitForSeconds(0.01f);


        yield return YieldCache.WaitForSeconds(1f);
        _uiTutorial.CustomHoleSetActive(true, 250, _recipeButton.name, _recipeButton.transform);
        while (!_uiTutorial.IsButtonClicked)
            yield return YieldCache.WaitForSeconds(0.01f);
            
        yield return YieldCache.WaitForSeconds(1f);
        yield return _descriptionNPC.ShowDescription1Text("\uac00\ucc60\ub85c \uc5bb\uc740 \ub808\uc2dc\ud53c\ub294\n\ubbf8\ub2c8\uac8c\uc784\uc744 \ud1b5\ud574\uc11c \uc5bb\uc744 \uc218 \uc788\uc2b5\ub2c8\ub2e4.", "tutorial.GachaTutorial.07");
        yield return _descriptionNPC.ShowDescription1Text("\ud55c\ubc88 \uae40\uce58\ucc0c\uac1c\ub97c \ub9cc\ub4e4\uc5b4 \ubcfc\uae4c\uc694?", "tutorial.GachaTutorial.08");

        yield return WaitForSave(BeginCompletionSave());
        // The saved tutorial is complete. Leave the real recipe control to the
        // player; the guide must neither cover it nor start the mini-game itself.
        UserInfo.IsTutorialStart = false;
        _descriptionNPC.BeginGuidancePassthrough();
        yield return GuideKimchiRecipeInput();
        _descriptionNPC.PopEnabled = true;
        _uiTutorial.PopEnabled = true;
        yield return YieldCache.WaitForSeconds(0.02f);
        _tutorialNav.Pop("UITutorialDescription");
        _tutorialNav.Pop("UITutorial");
        _descriptionNPC.PopEnabled = false;
        _uiTutorial.PopEnabled = false;
        UserInfo.IsTutorialStart = false;
        _tutorialRunActive = false;
        _coroutine = null;
        gameObject.SetActive(false);

    }

    private IEnumerator GuideKimchiRecipeInput()
    {
        var shop = _mainNav.FirstView as UIRestaurantAdmin;
        var recipe = shop != null ? shop.RecipeView : null;
        if (recipe == null || !recipe.gameObject.activeInHierarchy || !recipe.FocusRecipe("FOOD04"))
            yield break;

        var target = recipe.MiniGameButtonRect;
        if (target == null || !target.gameObject.activeInHierarchy)
            yield break;

        ClearRecipeGuidance();
        _guidedRecipe = recipe;
        _recipeGuidanceActive = true;
        recipe.BeforeMiniGameNavigation += ClearRecipeGuidance;
        try
        {
            _uiTutorial.BeginGuidancePassthrough(target);
            // The mini-game uses a separate navigator: the underlying shop does
            // not leave MainNav. Its native button therefore closes this hint
            // synchronously before opening the mini-game or cooldown popup.
            while (_recipeGuidanceActive && IsCapturedSessionCurrent() && _mainNav.FirstView == shop && shop.IsReadyForDetail
                && recipe.gameObject.activeInHierarchy && recipe.SelectedData != null
                && recipe.SelectedData.Id == "FOOD04" && target.gameObject.activeInHierarchy)
                yield return null;
        }
        finally { ClearRecipeGuidance(); }
    }

    private void ClearRecipeGuidance()
    {
        if (_guidedRecipe != null)
            _guidedRecipe.BeforeMiniGameNavigation -= ClearRecipeGuidance;
        _guidedRecipe = null;
        if (!_recipeGuidanceActive) return;
        _recipeGuidanceActive = false;
        if (_uiTutorial == null) return;
        _uiTutorial.EndGuidancePassthrough();
        _uiTutorial.PunchHoleSetActive(false);
    }

    private void OnDisable()
    {
        // Unity can stop a coroutine when its host is deactivated without
        // advancing its final yield. Remove the subscription and pointer here.
        ClearRecipeGuidance();
    }


    private void OnGachaCompletedEvent(int step)
    {
        if (!_tutorialRunActive || !_itemInputAccepted || _saveErrorShown || step < 4)
            return;

        _gachaCompleted = true;
    }


    private void OnSkipButtonClicked()
    {
        _descriptionNPC.PopEnabled = true;
        _uiTutorial.PopEnabled = true;
        _tutorialNav.Pop("UITutorialDescription");
        _tutorialNav.Pop("UITutorial");
        _descriptionNPC.PopEnabled = false;
        _uiTutorial.PopEnabled = false;

        GachaItemData needItemData = ItemManager.Instance.GetGachaItemData(_foodData.NeedItem);
        if (!UserInfo.IsGiveGachaItem(needItemData))
            UserInfo.GiveGachaItem(needItemData);

        UserInfo.IsTutorialStart = false;
        UserInfo.IsMiniGameTutorialClear = true;
        gameObject.SetActive(false);
    }


    private void OnShortCut10ButtonClicked()
    {
        if (_tutorialRunActive || UserInfo.IsTutorialStart || !UIGacha.IsProgressionEntryUnlocked()) return;
        if (_coroutine != null)
            StopCoroutine(_coroutine);

        gameObject.SetActive(true);
        _coroutine = StartCoroutine(ShortCut10Func());
    }

    private void OnDestroy()
    {
        ClearRecipeGuidance();
        if (_uiGacha != null) _uiGacha.GachaStepHandler -= OnGachaCompletedEvent;
        if (_tutorialRunActive && IsCapturedSessionCurrent()) UserInfo.IsTutorialStart = false;
    }


    private IEnumerator ShortCut10Func()
    {
        gameObject.SetActive(true);
        _mainNav.AllPop();
        _tutorialNav.Push("UITutorial");
        _uiTutorial.ScreenButtonSetActive(true);
        _tutorialNav.Push("UITutorialDescription");
        _descriptionNPC.SkipButtonSetActive(false);
        while (0 < _mainNav.Count)
        {
            yield return YieldCache.WaitForSeconds(0.1f);
            _mainNav.AllPop();
        }
        yield return YieldCache.WaitForSeconds(1f);

        _uiTutorial.PunchHoleSetActive(true);
        _uiTutorial.CustomHoleSetActive(true, 200, _gachaButton.name, _gachaButton.transform, false);
        while (!_uiTutorial.IsButtonClicked)
            yield return YieldCache.WaitForSeconds(0.01f);


        _descriptionNPC.PopEnabled = true;
        _uiTutorial.PopEnabled = true;
        _tutorialNav.Pop("UITutorialDescription");
        _tutorialNav.Pop("UITutorial");
        _descriptionNPC.PopEnabled = false;
        _uiTutorial.PopEnabled = false;
        gameObject.SetActive(false);
    }
}
