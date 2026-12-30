using Muks.Tween;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UIPopup : MonoBehaviour
{
    public const string SessionExpiredTitle = "로그인 정보 만료";
    public const string SessionExpiredDescription = "로그인 정보가 만료되어 접속이 종료되었습니다.\n게임을 종료한 후 다시 실행해 주세요.";
    public const string SessionExpiredExit = "종료";
    [Header("Components")]
    [SerializeField] private CanvasGroup _canvasGroup;
    [SerializeField] private Image _backgroundImage;
    [SerializeField] private Image _cardBackgroundImage;
    [SerializeField] private Image _encounterPortrait;
    [SerializeField] private TextMeshProUGUI _titleText;
    [SerializeField] private TextMeshProUGUI _descriptionText;
    [SerializeField] private UIButtonAndText _button1;
    [SerializeField] private UIButtonAndText _button2;

    [Space]
    [Header("Animations")]
    [SerializeField] private GameObject _animeUI;
    [SerializeField] private float _showDuration;
    [SerializeField] private Ease _showTweenMode;

    [Space]
    [SerializeField] private float _hideDuration;
    [SerializeField] private Ease _hideTweenMode;


    private Action _onButton1Clicked;
    private Action _onButton2Clicked;
    private Vector2 _defaultTitlePosition;
    private Vector2 _defaultTitleSize;
    private Vector2 _defaultDescriptionPosition;
    private Vector2 _defaultDescriptionSize;
    private Vector3 _shownScale = Vector3.one;


#if PANDA_QA_PLAYER && !UNITY_EDITOR
    // Read-only identity of this exact presentation and actual button callback.
    private bool qaCustomerEncounter;
    private int qaButton1InvocationSerial;
    internal UIButtonAndText QaConfirmWidget => _button1;
    internal Action QaConfirmCallback => _onButton1Clicked;
    internal int QaConfirmInvocationSerial => qaButton1InvocationSerial;
    internal bool QaConfirmReady => gameObject.activeInHierarchy && isActiveAndEnabled && _canvasGroup != null &&
        _canvasGroup.blocksRaycasts && _button1 != null && _button1.isActiveAndEnabled && _button1.gameObject.activeInHierarchy;
    internal bool QaMatchesCustomerEncounter(UIButtonAndText widget, Action callback)
        => qaCustomerEncounter && callback != null && ReferenceEquals(_button1, widget) && ReferenceEquals(_onButton1Clicked, callback);
    // Read-only presentation evidence; no UI or callback is invoked.
    internal Newtonsoft.Json.Linq.JObject QaPresentationEvidence()
    {
        return new Newtonsoft.Json.Linq.JObject {
            ["type"] = GetType().FullName, ["instance"] = GetInstanceID(),
            ["activeSelf"] = gameObject.activeSelf, ["activeHierarchy"] = gameObject.activeInHierarchy,
            ["enabled"] = isActiveAndEnabled, ["encounter"] = qaCustomerEncounter,
            ["blocksRaycasts"] = _canvasGroup != null && _canvasGroup.blocksRaycasts,
            ["backgroundRaycast"] = _backgroundImage != null && _backgroundImage.isActiveAndEnabled && _backgroundImage.raycastTarget,
            ["cardRaycast"] = _cardBackgroundImage != null && _cardBackgroundImage.isActiveAndEnabled && _cardBackgroundImage.raycastTarget,
            ["title"] = QaBounded(_titleText == null ? null : _titleText.text, 160),
            ["message"] = QaBounded(_descriptionText == null ? null : _descriptionText.text, 600),
            ["confirmSerial"] = qaButton1InvocationSerial,
            ["button1"] = QaButtonEvidence(_button1, _onButton1Clicked),
            ["button2"] = QaButtonEvidence(_button2, _onButton2Clicked)
        };
    }
    private static string QaBounded(string value, int max)
        => value == null ? "" : value.Length <= max ? value : value.Substring(0, max);
    private static Newtonsoft.Json.Linq.JObject QaButtonEvidence(UIButtonAndText widget, Action callback)
    {
        if (widget == null) return new Newtonsoft.Json.Linq.JObject { ["present"] = false };
        var field = typeof(UIButtonAndText).GetField("_button", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var button = field == null ? null : field.GetValue(widget) as Button;
        var label = widget.GetComponentInChildren<TMP_Text>(true);
        var calls = new Newtonsoft.Json.Linq.JArray();
        if (button != null) for (int i = 0; i < Math.Min(4, button.onClick.GetPersistentEventCount()); i++)
            calls.Add(new Newtonsoft.Json.Linq.JObject {
                ["targetType"] = button.onClick.GetPersistentTarget(i) == null ? "null" : button.onClick.GetPersistentTarget(i).GetType().FullName,
                ["method"] = button.onClick.GetPersistentMethodName(i) });
        return new Newtonsoft.Json.Linq.JObject {
            ["present"] = true, ["instance"] = widget.GetInstanceID(), ["active"] = widget.gameObject.activeInHierarchy,
            ["enabled"] = widget.isActiveAndEnabled, ["label"] = QaBounded(label == null ? null : label.text, 100),
            ["interactable"] = button != null && button.IsActive() && button.IsInteractable(),
            ["persistentCalls"] = calls,
            ["boundCallback"] = callback == null ? "none" : callback.Method.DeclaringType.FullName + "." + callback.Method.Name
        };
    }
#endif
    public void Init()
    {
        _defaultTitlePosition = _titleText.rectTransform.anchoredPosition;
        _defaultTitleSize = _titleText.rectTransform.sizeDelta;
        _defaultDescriptionPosition = _descriptionText.rectTransform.anchoredPosition;
        _defaultDescriptionSize = _descriptionText.rectTransform.sizeDelta;
        if (_encounterPortrait != null) _encounterPortrait.gameObject.SetActive(false);
        _button1.AddListener(OnButton1ClickEvent);
        _button2.AddListener(OnButton2ClickEvent);
        gameObject.SetActive(false);
    }


    public void Show(string title, string description)
    {
        ShowInternal(title, description, null, false);
    }

    public void Show(Func<string> title, Func<string> description)
    {
        ShowInternal(null, null, null, false, skipLocalizedText: true);
        SetLocalizedText(title, description);
    }

    public void ShowSessionExpired(string title, string description)
    {
        if (_animeUI.TryGetComponent(out Muks.Tween.TweenTransformScale tween)) tween.Clear();
        ShowInternal(title, description, null, false, true);
    }

    public void ShowCustomerEncounter(string customerName, string message, Sprite portrait, string customerId = null, string encounterKey = null)
    {
        ShowInternal(customerName, message, portrait, true);
        SetEncounterLocalizedText(customerName, message, customerId, encounterKey);
    }

    public void SetEncounterLocalizedText(string customerName, string message, string customerId, string encounterKey)
    {
        if (!string.IsNullOrEmpty(customerId))
            PandaEnglish.BindData(_titleText, "customer", customerId, "name", customerName);
        if (!string.IsNullOrEmpty(encounterKey))
            PandaEnglish.Bind(_descriptionText, customerId + ":" + encounterKey, encounterKey, message);
    }

    public void SetLocalizedText(string title, string description)
    {
        PandaEnglish.BindSource(_titleText, "popup.title", title);
        PandaEnglish.BindSource(_descriptionText, "popup.body", description);
    }

    public void SetLocalizedText(Func<string> title, Func<string> description)
    {
        PandaEnglish.BindResolver(_titleText, "popup:title", title);
        PandaEnglish.BindResolver(_descriptionText, "popup:body", description);
    }

    private void ShowInternal(string title, string description, Sprite portrait, bool isEncounter, bool immediate = false, bool skipLocalizedText = false)
    {
#if PANDA_QA_PLAYER && !UNITY_EDITOR
        qaCustomerEncounter = isEncounter;
#endif
        gameObject.SetActive(true);
        _button1.gameObject.SetActive(false);
        _button2.gameObject.SetActive(false);
        if (!skipLocalizedText) SetLocalizedText(title, description);

        _shownScale = isEncounter ? Vector3.one * 0.82f : Vector3.one;
        if (_backgroundImage != null) _backgroundImage.enabled = !isEncounter;
        if (_cardBackgroundImage != null) _cardBackgroundImage.raycastTarget = isEncounter;
        if (_encounterPortrait != null)
        {
            _encounterPortrait.sprite = portrait;
            _encounterPortrait.gameObject.SetActive(isEncounter && portrait != null);
        }
        if (isEncounter)
        {
            _titleText.rectTransform.anchoredPosition = new Vector2(70f, _defaultTitlePosition.y);
            _titleText.rectTransform.sizeDelta = new Vector2(475f, _defaultTitleSize.y);
            _descriptionText.rectTransform.anchoredPosition = new Vector2(90f, -20f);
            _descriptionText.rectTransform.sizeDelta = new Vector2(465f, _defaultDescriptionSize.y);
        }
        else
        {
            _titleText.rectTransform.anchoredPosition = _defaultTitlePosition;
            _titleText.rectTransform.sizeDelta = _defaultTitleSize;
            _descriptionText.rectTransform.anchoredPosition = _defaultDescriptionPosition;
            _descriptionText.rectTransform.sizeDelta = _defaultDescriptionSize;
        }

        _canvasGroup.blocksRaycasts = immediate;
        _animeUI.SetActive(true);
        _animeUI.transform.localScale = immediate ? _shownScale : _shownScale * 0.3f;
        transform.SetAsLastSibling();

        if (immediate) return;
        TweenData tween = _animeUI.TweenScale(_shownScale, _showDuration, _showTweenMode);
        tween.OnComplete(() =>
        {
            _canvasGroup.blocksRaycasts = true;
        });
    }

    public void SetButton1(string buttonText, Action buttonClicked)
    {
        _button1.gameObject.SetActive(true);
        PandaEnglish.BindSource(_button1.Text, "popup.button", buttonText);
        _onButton1Clicked = buttonClicked;
    }

    public void SetButton2(string buttonText, Action buttonClicked)
    {
        _button2.gameObject.SetActive(true);
        PandaEnglish.BindSource(_button2.Text, "popup.button", buttonText);
        _onButton2Clicked = buttonClicked;
    }


    public void SetButton1(Func<string> label, Action callback)
    {
        _button1.gameObject.SetActive(true);
        PandaEnglish.BindResolver(_button1.Text, "popup:button1", label);
        _onButton1Clicked = callback;
    }

    public void SetButton2(Func<string> label, Action callback)
    {
        _button2.gameObject.SetActive(true);
        PandaEnglish.BindResolver(_button2.Text, "popup:button2", label);
        _onButton2Clicked = callback;
    }

    public void Hide()
    {
        _animeUI.SetActive(true);
        transform.SetAsLastSibling();
        _canvasGroup.blocksRaycasts = false;
        _animeUI.transform.localScale = _shownScale;

        TweenData tween = _animeUI.TweenScale(_shownScale * 0.3f, _hideDuration, _hideTweenMode);
        tween.OnComplete(() =>
        {
            gameObject.SetActive(false);
        });
    }

    private void OnButton1ClickEvent()
    {
#if PANDA_QA_PLAYER && !UNITY_EDITOR
        var callback = _onButton1Clicked;
        callback?.Invoke(); // Existing bound callback: Hide and semantic confirmation remain here.
        if (callback != null && ReferenceEquals(callback, _onButton1Clicked)) qaButton1InvocationSerial++;
#else
        _onButton1Clicked?.Invoke();
#endif
    }

    private void OnButton2ClickEvent()
    {
        _onButton2Clicked?.Invoke();
    }
}
