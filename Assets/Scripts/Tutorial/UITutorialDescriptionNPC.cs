using Muks.MobileUI;
using Muks.Tween;
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class UITutorialDescriptionNPC : MobileUIView
{
    [Header("Components")]
    [SerializeField] private UITutorialSkip _tutorialSkip;
    [SerializeField] private Button _skipButton;
    [SerializeField] private UIImageAndText _descriptionText1;
    [SerializeField] private UIImageAndText _descriptionText2;
    [SerializeField] private UIImageAndText _descriptionText3;
    [SerializeField] private UIImageAndText _descriptionText4;
        
    [SerializeField] private Button _screenButton;
    [SerializeField] private GameObject[] _cursorObjs;

    private Coroutine _textCoroutine;
    private bool _isScreenClicked = false;

    private Action _onSkipOkButtonClicked;
    private CanvasGroup _guidanceCanvasGroup;
    private bool _guidancePassthrough, _previousBlocksRaycasts;
    private int _textLifetime;

    public override void Init()
    {
        _skipButton.onClick.AddListener(OnSkipButtonClicked);
        _descriptionText1.gameObject.SetActive(false);
        _descriptionText2.gameObject.SetActive(false);
        _descriptionText3.gameObject.SetActive(false);
        _descriptionText4.gameObject.SetActive(false);
        _screenButton.gameObject.SetActive(false);
        _isScreenClicked = false;
        _screenButton.onClick.AddListener(() => _isScreenClicked = true);
        gameObject.SetActive(false);
        _skipButton.gameObject.SetActive(false);
    }


    public override void Show()
    {
        ++_textLifetime;
        EndGuidancePassthrough();
        _descriptionText1.gameObject.SetActive(false);
        _descriptionText2.gameObject.SetActive(false);
        _descriptionText3.gameObject.SetActive(false);
        _descriptionText4.gameObject.SetActive(false);
        _screenButton.gameObject.SetActive(false);
        for (int i = 0, cnt = _cursorObjs.Length; i < cnt; ++i)
            _cursorObjs[i].gameObject.SetActive(false);
        _isScreenClicked = false;

        if (_textCoroutine != null)
            StopCoroutine(_textCoroutine);

        VisibleState = VisibleState.Appeared;
        gameObject.SetActive(true);
        _skipButton.gameObject.SetActive(true);
    }

    public void SkipButtonSetActive(bool active)
    {
        _skipButton.gameObject.SetActive(active);
    }   


    public void OnSkipOkButtonClicked(Action action)
    {
        _onSkipOkButtonClicked = action;
    }


    public override void Hide()
    {
        HideGuidanceCard();
        EndGuidancePassthrough();
        ForceCloseSkip();

        VisibleState = VisibleState.Disappeared;
        gameObject.SetActive(false);
        _skipButton.gameObject.SetActive(false);
    }

    public void ForceCloseSkip()
    {
        if (_tutorialSkip != null) _tutorialSkip.CloseImmediately();
        if (_skipButton != null) _skipButton.gameObject.SetActive(false);
    }

    // A quest hint labels the real shop/result controls; it must not consume the
    // user's click or change the global tutorial/save gate.
    public void ShowGuidanceText(string text)
    {
        ++_textLifetime;
        if (_textCoroutine != null) StopCoroutine(_textCoroutine);
        _textCoroutine = null;
        _descriptionText1.gameObject.SetActive(false);
        _descriptionText2.gameObject.SetActive(true);
        _descriptionText3.gameObject.SetActive(false);
        _descriptionText4.gameObject.SetActive(false);
        _descriptionText2.Text.maxVisibleCharacters = int.MaxValue;
        PandaEnglish.Clear(_descriptionText2.Text, text);
        _screenButton.gameObject.SetActive(false);
        _skipButton.gameObject.SetActive(false);
        foreach (var cursor in _cursorObjs) cursor.SetActive(false);
        EnableGuidancePassthrough();
    }

    public void BeginGuidancePassthrough()
    {
        HideGuidanceCard();
        EnableGuidancePassthrough();
    }

    private void EnableGuidancePassthrough()
    {
        if (_guidancePassthrough) return;
        if (_guidanceCanvasGroup == null)
        {
            // Use Unity's overloaded null check so destroyed components from a
            // rebuilt view are replaced before accessing blocksRaycasts.
            var group = GetComponent<CanvasGroup>();
            if (group == null)
                group = gameObject.AddComponent<CanvasGroup>();
            _guidanceCanvasGroup = group;
        }
        _previousBlocksRaycasts = _guidanceCanvasGroup.blocksRaycasts;
        _guidanceCanvasGroup.blocksRaycasts = false;
        _guidancePassthrough = true;
    }

    public void EndGuidancePassthrough()
    {
        if (_guidancePassthrough && _guidanceCanvasGroup != null)
            _guidanceCanvasGroup.blocksRaycasts = _previousBlocksRaycasts;
        _guidancePassthrough = false;
    }

    /// <summary>Hide only the guidance card while leaving the target overlay active.</summary>
    public void HideGuidanceCard()
    {
        ++_textLifetime;
        if (_textCoroutine != null) StopCoroutine(_textCoroutine);
        _textCoroutine = null;
        _isScreenClicked = false;
        _descriptionText1.gameObject.SetActive(false);
        _descriptionText2.gameObject.SetActive(false);
        _descriptionText3.gameObject.SetActive(false);
        _descriptionText4.gameObject.SetActive(false);
        _screenButton.gameObject.SetActive(false);
        _skipButton.gameObject.SetActive(false);
        foreach (var cursor in _cursorObjs) cursor.SetActive(false);
    }

    private void OnDisable()
    {
        ++_textLifetime;
        EndGuidancePassthrough();
    }


    public Coroutine ShowDescription1Text(string str, string localizationKey = null, object[] formatArgs = null)
    {
        _descriptionText1.gameObject.SetActive(true);
        _descriptionText2.gameObject.SetActive(false);
        _descriptionText3.gameObject.SetActive(false);
        _descriptionText4.gameObject.SetActive(false);
        if (_textCoroutine != null)
            StopCoroutine(_textCoroutine);
        _textCoroutine = StartCoroutine(ShowDescriptionTextRoutine(_descriptionText1, str, 0.05f, localizationKey, formatArgs));
        return _textCoroutine;
    }

    public Coroutine ShowDescription2Text(string str, string localizationKey = null, object[] formatArgs = null)
    {
        _descriptionText2.gameObject.SetActive(true);
        _descriptionText1.gameObject.SetActive(false);
        _descriptionText3.gameObject.SetActive(false);
        _descriptionText4.gameObject.SetActive(false);
        if (_textCoroutine != null)
            StopCoroutine(_textCoroutine);
        _textCoroutine = StartCoroutine(ShowDescriptionTextRoutine(_descriptionText2, str, 0.05f, localizationKey, formatArgs));
        return _textCoroutine;
    }

    public Coroutine ShowDescription3Text(string str, string localizationKey = null, object[] formatArgs = null)
    {
        _descriptionText3.gameObject.SetActive(true);
        _descriptionText1.gameObject.SetActive(false);
        _descriptionText2.gameObject.SetActive(false);
        _descriptionText4.gameObject.SetActive(false);
        if (_textCoroutine != null)
            StopCoroutine(_textCoroutine);
        _textCoroutine = StartCoroutine(ShowDescriptionTextRoutine(_descriptionText3, str, 0.05f, localizationKey, formatArgs));
        return _textCoroutine;
    }


        public Coroutine ShowDescription4Text(string str, string localizationKey = null, object[] formatArgs = null)
    {
        _descriptionText4.gameObject.SetActive(true);
        _descriptionText1.gameObject.SetActive(false);
        _descriptionText2.gameObject.SetActive(false);
        _descriptionText3.gameObject.SetActive(false);

        if (_textCoroutine != null)
            StopCoroutine(_textCoroutine);
        _textCoroutine = StartCoroutine(ShowDescriptionTextRoutine(_descriptionText4, str, 0.05f, localizationKey, formatArgs));
        return _textCoroutine;
    }


    private void OnSkipButtonClicked()
    {
        _tutorialSkip.ShowSkipUI(_onSkipOkButtonClicked);
    }

#if PANDA_QA_PLAYER && !UNITY_EDITOR
    // Observe only this existing first-tutorial description view. A cursor is
    // shown by the original routine after the current text finishes revealing.
    internal bool QaDescriptionReady(out int page)
    {
        page = _textLifetime;
        if (!isActiveAndEnabled || VisibleState != VisibleState.Appeared ||
            _screenButton == null || !_screenButton.gameObject.activeInHierarchy || !_screenButton.interactable ||
            _cursorObjs == null) return false;
        foreach (var cursor in _cursorObjs)
            if (cursor != null && cursor.activeInHierarchy) return true;
        return false;
    }
    internal bool QaAdvanceDescription(int expectedPage)
    {
        if (!QaDescriptionReady(out int current) || current != expectedPage) return false;
        _screenButton.onClick.Invoke();
        return true;
    }

    // QA invokes the existing button event only when the real view is ready.
    // This is the player's Skip choice, not completion or reward injection.
    internal bool QaTryOpenSkip()
    {
        if (!isActiveAndEnabled || VisibleState != VisibleState.Appeared || _onSkipOkButtonClicked == null
            || _skipButton == null || !_skipButton.gameObject.activeInHierarchy || !_skipButton.interactable)
            return false;
        _skipButton.onClick.Invoke();
        return true;
    }
#endif


    public static void BindLocalizedText(TMPro.TMP_Text label, string korean, string key, object[] args = null)
    {
        if (string.IsNullOrEmpty(key)) PandaEnglish.Clear(label, korean ?? string.Empty);
        else PandaEnglish.Bind(label, key, key, korean, args ?? Array.Empty<object>());
    }

    private IEnumerator ShowDescriptionTextRoutine(UIImageAndText text, string str, float duration, string localizationKey, object[] formatArgs)
    {
        EndGuidancePassthrough();
        int lifetime = ++_textLifetime;
        text.gameObject.SetActive(true);
        _screenButton.gameObject.SetActive(false);
        for(int i = 0, cnt = _cursorObjs.Length; i < cnt; ++i)
            _cursorObjs[i].gameObject.SetActive(false);

        // Resolve line breaks and auto size for the complete string before revealing it.
        var label = text.Text;
        label.maxVisibleCharacters = int.MaxValue;
        BindLocalizedText(label, str, localizationKey, formatArgs);
        label.ForceMeshUpdate();
        int count = label.textInfo.characterCount;
        string revealLanguage = PandaLocale.Current;
        label.maxVisibleCharacters = 0;
        TweenWait tween = Tween.Wait(0.2f, () =>
        {
            if (this != null && lifetime == _textLifetime && gameObject.activeInHierarchy)
                _screenButton.gameObject.SetActive(true);
        });
        _isScreenClicked = false;

        // TMP character indices exclude markup. Hide the rest without rebuilding substrings.
        for (int shown = 1; shown <= count; ++shown)
        {
            if (revealLanguage != PandaLocale.Current) break;
            label.maxVisibleCharacters = shown;
            yield return YieldCache.WaitForSeconds(duration);
            if (lifetime != _textLifetime || !gameObject.activeInHierarchy) yield break;
            if (_isScreenClicked) break;
        }
        label.maxVisibleCharacters = int.MaxValue;
        _screenButton.gameObject.SetActive(false);
        _isScreenClicked = false;
        yield return YieldCache.WaitForSeconds(0.2f);
        if (lifetime != _textLifetime || !gameObject.activeInHierarchy) yield break;
        _screenButton.gameObject.SetActive(true);
        for (int i = 0, cnt = _cursorObjs.Length; i < cnt; ++i)
            _cursorObjs[i].gameObject.SetActive(true);

        while (!_isScreenClicked)
        {
            yield return YieldCache.WaitForSeconds(0.02f);
            if (lifetime != _textLifetime || !gameObject.activeInHierarchy) yield break;
        }

        text.gameObject.SetActive(false);
        _screenButton.gameObject.SetActive(false);
    }
}
