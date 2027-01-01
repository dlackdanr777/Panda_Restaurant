using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PopupManager : MonoBehaviour
{
    public static PopupManager Instance
    {
        get
        {
            if(_instance == null)
            {
                GameObject obj = new GameObject("PopupManager");
                _instance = obj.AddComponent<PopupManager>();
                DontDestroyOnLoad(obj);
            }

            return _instance;
        }
    }



    private static PopupManager _instance;
    private static Canvas _canvas;
    private static UITimeDisplay _timeDisplay;
    private static UIPopup _uiPopup;
    private static bool _isShowPopup;
    private bool _sessionExpiryPopup;
    public static bool IsShowPopup => _isShowPopup;
    // Keep encounter cards blocked until the existing popup's Hide animation finishes.
    public static bool IsCustomerEncounterPresentationBlocked => _isShowPopup
        || (_uiPopup != null && _uiPopup.gameObject.activeInHierarchy);

#if PANDA_QA_PLAYER && !UNITY_EDITOR
    internal sealed class QaCustomerIntroduction
    {
        internal readonly string CustomerId, Target;
        internal readonly long ContextGeneration;
        internal readonly UIPopup Popup;
        internal readonly UIButtonAndText ConfirmWidget;
        internal readonly Action BoundCallback;
        internal readonly int InvocationSerial;
        internal QaCustomerIntroduction(string id, int kind, int milestone, long context, long serial, UIPopup popup)
        {
            CustomerId = id; ContextGeneration = context; Popup = popup;
            Target = (kind == (int)CustomerEncounterEventKind.FirstAppearance ? "CustomerIntroduction/" + id : "CustomerVisitMilestone/" + id + "/" + milestone.ToString(System.Globalization.CultureInfo.InvariantCulture)) + "/" + context.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/" + serial.ToString(System.Globalization.CultureInfo.InvariantCulture);
            ConfirmWidget = popup.QaConfirmWidget; BoundCallback = popup.QaConfirmCallback;
            InvocationSerial = popup.QaConfirmInvocationSerial;
        }
    }
    private static QaCustomerIntroduction qaIntroduction;
    private static long qaIntroductionSerial;
    private static string qaPresentationSource = "not-observed";
    private static Newtonsoft.Json.Linq.JObject qaEncounterEvidence;
    internal static Newtonsoft.Json.Linq.JObject QaPresentationEvidence()
        => new Newtonsoft.Json.Linq.JObject {
            ["managerInstance"] = _instance == null ? 0 : _instance.GetInstanceID(),
            ["canvasInstance"] = _canvas == null ? 0 : _canvas.GetInstanceID(),
            ["isShowPopup"] = _isShowPopup, ["blocked"] = IsCustomerEncounterPresentationBlocked,
            ["source"] = qaPresentationSource, ["registration"] = qaEncounterEvidence == null ? null : qaEncounterEvidence.DeepClone(),
            ["registeredExact"] = QaSameCustomerIntroduction(qaIntroduction),
            ["popup"] = _uiPopup == null ? null : _uiPopup.QaPresentationEvidence()
        };
    // Called only immediately after the production customer-encounter presenter.
    // No button, Hide, MarkSeen, account mutation or game command is invoked here.
    internal static void QaObserveCustomerIntroduction(string customerId, int kind, int milestone, long context)
    {
        qaIntroduction = null;
        string rejection = null;
        if (_instance == null || !_isShowPopup || _uiPopup == null) rejection = "presentation_not_active";
        else if (!CustomerEncounterCatalog.IsActiveEventKey(customerId, kind, milestone)) rejection = "unsupported_or_inactive_encounter_event";
        else if (context != UserInfo.CustomerEncounterContextGeneration) rejection = "context_mismatch";
        else if (!CustomerEncounterCatalog.IsSupportedCustomer(customerId)) rejection = "unsupported_customer";
        else if (!UserInfo.TryGetPendingCustomerEncounter(customerId, out var pending, out _) || pending == null || pending.EventKind != kind || pending.VisitMilestone != milestone) rejection = "pending_encounter_mismatch";
        else if (_uiPopup.QaConfirmWidget == null || !_uiPopup.QaMatchesCustomerEncounter(_uiPopup.QaConfirmWidget, _uiPopup.QaConfirmCallback)) rejection = "button_callback_mismatch";
        qaEncounterEvidence = new Newtonsoft.Json.Linq.JObject {
            ["customerId"] = customerId, ["kind"] = kind, ["milestone"] = milestone,
            ["context"] = context, ["registration"] = rejection ?? "registered",
            ["presenterPath"] = "CustomerEncounterPresentation.TryPresentPending -> PopupManager.ShowCustomerEncounter",
            ["confirmedGameCallback"] = "UserInfo.MarkCustomerEncounterSeen" };
        if (rejection != null) return;
        qaIntroduction = new QaCustomerIntroduction(customerId, kind, milestone, context, ++qaIntroductionSerial, _uiPopup);
    }
    internal static bool QaSameCustomerIntroduction(QaCustomerIntroduction value)
        => value != null && ReferenceEquals(qaIntroduction, value) && ReferenceEquals(_uiPopup, value.Popup) && value.Popup != null &&
           value.ContextGeneration == UserInfo.CustomerEncounterContextGeneration &&
           value.Popup.QaMatchesCustomerEncounter(value.ConfirmWidget, value.BoundCallback);
    internal static bool QaTryGetCustomerIntroduction(out QaCustomerIntroduction value)
    {
        value = qaIntroduction;
        return _isShowPopup && QaSameCustomerIntroduction(value) && value.Popup.gameObject.activeInHierarchy;
    }
#endif

    public void ShowPopup(string title, string description)
    {
        if (_sessionExpiryPopup) return;
#if PANDA_QA_PLAYER && !UNITY_EDITOR
        qaPresentationSource = "PopupManager.ShowPopup"; qaEncounterEvidence = null;
#endif
        _isShowPopup = true;
        _uiPopup.Show(title, description);
    }

    public void ShowCustomerEncounter(string customerName, string message, Sprite portrait, Action onConfirmed, string customerId = null, string encounterKey = null)
    {
        if (_sessionExpiryPopup) return;
#if PANDA_QA_PLAYER && !UNITY_EDITOR
        qaPresentationSource = "PopupManager.ShowCustomerEncounter"; qaEncounterEvidence = null;
#endif
        _isShowPopup = true;
        _uiPopup.ShowCustomerEncounter(customerName, message, portrait, customerId, encounterKey);
        _uiPopup.SetButton1("\uD655\uC778", () =>
        {
            _isShowPopup = false;
            _uiPopup.Hide();
            onConfirmed?.Invoke();
        });
    }


    public void SetPopupButton1(string buttonText, Action buttonClicked)
    {
        if (_sessionExpiryPopup) return;
        _uiPopup.SetButton1(buttonText, () =>
        {
            _isShowPopup = false;
            _uiPopup.Hide();
            buttonClicked?.Invoke();
        });
    }

    public void SetPopupButton2(string buttonText, Action buttonClicked)
    {
        if (_sessionExpiryPopup) return;
        _uiPopup.SetButton2(buttonText, () =>
        {
            _isShowPopup = false;
            _uiPopup.Hide();
            buttonClicked?.Invoke();
        });
    }


    public void ShowPopup(Func<string> title, Func<string> description)
    {
        if (_sessionExpiryPopup) return;
#if PANDA_QA_PLAYER && !UNITY_EDITOR
        qaPresentationSource = "PopupManager.ShowPopup"; qaEncounterEvidence = null;
#endif
        _isShowPopup = true;
        _uiPopup.Show(title, description);
    }

    public void SetPopupButton1(Func<string> label, Action callback)
    {
        if (_sessionExpiryPopup) return;
        _uiPopup.SetButton1(label, () => { _isShowPopup = false; _uiPopup.Hide(); callback?.Invoke(); });
    }

    public void SetPopupButton2(Func<string> label, Action callback)
    {
        if (_sessionExpiryPopup) return;
        _uiPopup.SetButton2(label, () => { _isShowPopup = false; _uiPopup.Hide(); callback?.Invoke(); });
    }

    public void ShowDisplayText(Func<string> description)
    {
        if (_sessionExpiryPopup) return;
        _timeDisplay.Show(description);
    }

    public void ShowDisplayText(string description)
    {
        if (_sessionExpiryPopup) return;
        _timeDisplay.Show(description);
    }

    public void ShowTextLackMoney()
    {
        if (_sessionExpiryPopup) return;
        _timeDisplay.Show("코인이 부족합니다...");
    }

    public void ShowTextLackDia()
    {
        if (_sessionExpiryPopup) return;
        _timeDisplay.Show("다이아가 부족합니다...");
    }

    public void ShowTextLackScore()
    {
        if (_sessionExpiryPopup) return;
        _timeDisplay.Show("평점이 부족합니다...");
    }

    public void ShowTextError()
    {
        if (_sessionExpiryPopup) return;
        _timeDisplay.Show("다시 시도해 주세요.");
    }


    private void Awake()
    {
        if (_instance != null)
            return;

        _instance = this;
        DontDestroyOnLoad(gameObject);
        Init();
    }


    private static void Init()
    {
        Canvas canvasPrefab = Resources.Load<Canvas>("UI/PopupManager Canvas");
        UITimeDisplay prefab = Resources.Load<UITimeDisplay>("UI/UITimeDisplay");
        UIPopup popupPrefab = Resources.Load<UIPopup>("UI/UIPopup");
        _canvas = Instantiate(canvasPrefab, _instance.transform);
        _timeDisplay = Instantiate(prefab, _canvas.transform);
        _timeDisplay.Init();
        _uiPopup = Instantiate(popupPrefab, _canvas.transform);
        _timeDisplay.transform.SetAsLastSibling();

        LoadingSceneManager.OnLoadSceneHandler += OnChangeSceneEvent;
        _uiPopup.Init();
    }


    private static void OnChangeSceneEvent()
    {
        if (_instance != null && _instance._sessionExpiryPopup) return;
        _uiPopup.gameObject.SetActive(false);
        _timeDisplay.Stop();
        _isShowPopup = false;
    }

    public bool TryShowSessionExpired(Action onExit)
    {
        if (_sessionExpiryPopup) return true;
        if (_uiPopup == null || _canvas == null) return false;
        _sessionExpiryPopup = true;
        _isShowPopup = true;
        _canvas.sortingOrder = short.MaxValue;
        if (Application.isPlaying && UnityEngine.EventSystems.EventSystem.current != null)
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
        _uiPopup.ShowSessionExpired(UIPopup.SessionExpiredTitle, UIPopup.SessionExpiredDescription);
        _uiPopup.SetButton2(UIPopup.SessionExpiredExit, onExit);
        return true;
    }

    public static bool TryGetSessionExpiryPresenter(out PopupManager manager)
    {
        manager = _instance;
        if (manager == null)
        {
            if (Resources.Load<Canvas>("UI/PopupManager Canvas") == null
                || Resources.Load<UITimeDisplay>("UI/UITimeDisplay") == null
                || Resources.Load<UIPopup>("UI/UIPopup") == null) return false;
            manager = Instance;
        }
        return manager != null && _uiPopup != null && _canvas != null;
    }

}
