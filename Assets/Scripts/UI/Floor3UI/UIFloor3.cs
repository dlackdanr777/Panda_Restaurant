using Muks.MobileUI;
using Muks.Tween;
using UnityEngine;
using UnityEngine.UI;

public class UIFloor3 : MobileUIView
{
    [Header("Components")]
    [SerializeField] private GameObject _dontTouchArea;
    [SerializeField] private Button[] _buttons;

    [Header("Popup store")]
    [SerializeField] private Button _popupStoreButton;
    [SerializeField] private UIPopupStore _popupStoreView;
    private bool _openingPopupStore;
    public string LastPopupStoreEntryError { get; private set; }

    [Space]
    [Header("Animations")]
    [SerializeField] private GameObject _animeUI;
    [SerializeField] private float _showDuration;
    [SerializeField] private Ease _showTweenMode;

    [Space]
    [SerializeField] private float _hideDuration;
    [SerializeField] private Ease _hideTweenMode;

    public override void Init()
    {
        gameObject.SetActive(false);

        for(int i = 0; _buttons != null && i < _buttons.Length; i++)
        {
            var button = _buttons[i];
            if (button == null) continue;
            button.onClick.RemoveListener(OnButtonClicked);
            button.onClick.RemoveListener(OnPopupStoreClicked);
            // Content identity does not change when its runtime View is being replaced.
            if (button == _popupStoreButton)
                button.onClick.AddListener(OnPopupStoreClicked);
            else
                button.onClick.AddListener(OnButtonClicked);
        }
        // The authored dedicated button need not also appear in the generic-content array.
        if (_popupStoreButton != null)
        {
            _popupStoreButton.onClick.RemoveListener(OnButtonClicked);
            _popupStoreButton.onClick.RemoveListener(OnPopupStoreClicked);
            _popupStoreButton.onClick.AddListener(OnPopupStoreClicked);
        }
    }

    private void OnPopupStoreClicked()
    {
        if (_openingPopupStore || _popupStoreButton == null || _uiNav == null) return;
        if (!(_uiNav is MobileUINavigation navigation)
            || !navigation.TryGetRegisteredView(UIPopupStore.ViewName, out var registered)
            || !(registered is UIPopupStore current))
        {
            LastPopupStoreEntryError = "Popup store view is not registered in this navigation.";
            return;
        }
        _popupStoreView = current;
        if (_popupStoreView == null
            || !_popupStoreView.IsBoundTo(_uiNav) || _uiNav.IsViewsInactive
            || _uiNav.FirstView != this || VisibleState != VisibleState.Appeared
            || !_uiNav.ViewsVisibleStateCheck() || PopupManager.IsCustomerEncounterPresentationBlocked
            || _uiNav.CheckActiveView(UIPopupStore.ViewName)) return;

        _openingPopupStore = true;
        LastPopupStoreEntryError = null;
        try
        {
            var ready = _popupStoreView;
            var lifetime = ready.GetComponent<PopupStoreSessionLifetime>();
            if (lifetime != null && !lifetime.TryPrepareForEntry(out ready))
            {
                LastPopupStoreEntryError = lifetime.LastError ?? "Popup session is not ready for entry.";
#if UNITY_EDITOR
                Debug.LogWarning("POPUP_STORE_ENTRY_BLOCKED: " + LastPopupStoreEntryError, this);
#endif
                return;
            }
            // Keep the map's runtime reference paired with the replacement registration.
            _popupStoreView = ready;
            if (_popupStoreView == null || !_popupStoreView.IsBoundTo(_uiNav)) return;
            _uiNav.Push(UIPopupStore.ViewName);
        }
        finally { _openingPopupStore = false; }
    }

    public override void Show()
    {
        VisibleState = VisibleState.Appearing;

        gameObject.SetActive(true);
        _animeUI.SetActive(true);
        _dontTouchArea.gameObject.SetActive(true);
        _animeUI.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);
        TweenData tween2 = _animeUI.TweenScale(new Vector3(1, 1, 1), _showDuration, _showTweenMode);
        tween2.OnComplete(() =>
        {
            VisibleState = VisibleState.Appeared;
            gameObject.SetActive(true);
            _dontTouchArea.gameObject.SetActive(false);
        });
        
    }

    public override void Hide()
    {
        VisibleState = VisibleState.Disappearing;

        gameObject.SetActive(true);
        _animeUI.SetActive(true);
        _dontTouchArea.gameObject.SetActive(true);
        _animeUI.transform.localScale = new Vector3(1f, 1f, 1f);
        TweenData tween2 = _animeUI.TweenScale(new Vector3(0.3f, 0.3f, 0.3f), _hideDuration, _hideTweenMode);
        tween2.OnComplete(() =>
        {
            VisibleState = VisibleState.Disappeared;
            gameObject.SetActive(false);
            _dontTouchArea.gameObject.SetActive(false);
        });
    }

    private void OnButtonClicked()
    {
        PopupManager.Instance.ShowDisplayText(() => PandaEnglish.Text("floor3.comingSoon", "업데이트 예정"));
    }
}
