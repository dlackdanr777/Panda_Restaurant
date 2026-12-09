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

    public void ShowPopup(string title, string description)
    {
        if (_sessionExpiryPopup) return;
        _isShowPopup = true;
        _uiPopup.Show(title, description);
    }

    public void ShowCustomerEncounter(string customerName, string message, Sprite portrait, Action onConfirmed)
    {
        if (_sessionExpiryPopup) return;
        _isShowPopup = true;
        _uiPopup.ShowCustomerEncounter(customerName, message, portrait);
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
