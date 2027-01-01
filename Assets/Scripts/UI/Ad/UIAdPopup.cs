using UnityEngine;
using Muks.MobileUI;
using Muks.Tween;
using UnityEngine.UI;
using TMPro;
using System;
using Unity.VisualScripting.Antlr3.Runtime.Tree;

public class UIAdPopup : MobileUIView
{
    private const int _customerDia = 5;
    private const int _feverDia = 3;

    private enum AdType
    {
        None,
        Dia,
        Coin,
        Fever,
        Customer,
        Tip,
    }

    [Header("Components")]
    [SerializeField] private GameObject _dontTouchArea;
    [SerializeField] private UIButtonAndText _adButton;
    [SerializeField] private UIButtonAndText _diaButton;
    [SerializeField] private TextMeshProUGUI _text;
    [SerializeField] private GameObject _defaultLayout;
    [SerializeField] private GameObject _diaLayout;
    [SerializeField] private GameObject _coinLayout;
    [SerializeField] private GameObject _feverLayout;
    [SerializeField] private GameObject _customerLayout;

    [SerializeField] private Sprite _enabledDiaSprite;
    [SerializeField] private Sprite _disabledDiaSprite;
    [SerializeField] private Image _diaButtonImage;
    [SerializeField] private TextMeshProUGUI _adCountText;
    [SerializeField] private TextMeshProUGUI _diaCountText;



    [Space]
    [Header("Animations")]
    [SerializeField] private GameObject _animeUI;
    [SerializeField] private float _showDuration;
    [SerializeField] private Ease _showTweenMode;

    [Space]
    [SerializeField] private float _hideDuration;
    [SerializeField] private Ease _hideTweenMode;


    private WatchAdButton _currentWatchAdButton;
    private AdType _currentAdType = AdType.None;



    public override void Init()
    {
        _adButton.AddListener(AdButtonClicked);
        _diaButton.AddListener(OnDiaButtonClicked);
        gameObject.SetActive(false);
    }


    public override void Show()
    {
        VisibleState = VisibleState.Appearing;
        gameObject.SetActive(true);
        _dontTouchArea.SetActive(true);
        _animeUI.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);
        TweenData tween = _animeUI.TweenScale(new Vector3(1, 1, 1), _showDuration, _showTweenMode);
        tween.OnComplete(() =>
        {
            VisibleState = VisibleState.Appeared;
            _dontTouchArea.SetActive(false);
        });
    }

    public override void Hide()
    {
        VisibleState = VisibleState.Disappearing;
        _animeUI.SetActive(true);
        _dontTouchArea.SetActive(true);
        _animeUI.transform.localScale = new Vector3(1f, 1f, 1f);
        TweenData tween = _animeUI.TweenScale(new Vector3(0.3f, 0.3f, 0.3f), _hideDuration, _hideTweenMode);
        tween.OnComplete(() =>
        {
            VisibleState = VisibleState.Disappeared;
            gameObject.SetActive(false);
        });
    }

    public void SetAdButtonText(string text)
    {
        if (text == "광고 요청") PandaEnglish.BindSource(_adButton.Text, "ad.action", text);
        else PandaEnglish.Clear(_adButton.Text, text);
    }

    public void SetAdButtonInteractable(bool interactable)
    {
        _adButton.Interactable(interactable);
    }

    public void SetDiaButtonText(string text)
    {
        PandaEnglish.Clear(_diaButton.Text, text);
    }

    public void SetDiaButtonInteractable(bool interactable)
    {
        _diaButton.Interactable(interactable);
    }


    public void ShowPopup(WatchAdButton watchAdButton)
    {
        // 이미 팝업이 열려있으므로 중복 Push 방지
        if (VisibleState == VisibleState.Appearing || VisibleState == VisibleState.Appeared)
        {
            return;
        }
        _currentAdType = AdType.None;
        OnAddEvent(watchAdButton);
        SetLocalizedPresentation("source.ad.body.e0919441", "광고를 요청하시겠습니까?");
        SetAdButtonText("광고 요청");
        _currentWatchAdButton = watchAdButton;
        PushUIAd();
        _defaultLayout.SetActive(true);
        _customerLayout.SetActive(false);
        _diaLayout.SetActive(false);
        _coinLayout.SetActive(false);
        _feverLayout.SetActive(false);
        _diaButton.gameObject.SetActive(false);
        _adCountText.gameObject.SetActive(false);
    }

    public void ShowDiaPopup(WatchAdButton watchAdButton)
    {
        // 이미 팝업이 열려있으므로 중복 Push 방지
        if (VisibleState == VisibleState.Appearing || VisibleState == VisibleState.Appeared)
        {
            return;
        }

        _currentAdType = AdType.Dia;

        OnAddEvent(watchAdButton);
        SetAdButtonText("광고 요청");
        _currentWatchAdButton = watchAdButton;
        PushUIAd();
        _defaultLayout.SetActive(false);
        _customerLayout.SetActive(false);
        _diaLayout.SetActive(true);
        _coinLayout.SetActive(false);
        _feverLayout.SetActive(false);
        _diaButton.gameObject.SetActive(false);
        _adCountText.gameObject.SetActive(true);
        _adCountText.SetText((ConstValue.DAILY_AD_DIA_REWARD_COUNT - UserInfo.DailyAdDiaRewardCount) + "/" + ConstValue.DAILY_AD_DIA_REWARD_COUNT.ToString());
        if (UserInfo.DailyAdDiaRewardCount < ConstValue.DAILY_AD_DIA_REWARD_COUNT)
        {
            SetLocalizedPresentation("ad.body.diamonds", "광고를 시청하고\n<color={1}>다이아 {0}개</color>를 받으시겠습니까?", UIPaymentAdSlot.DiamondRewardAmount, Utility.ColorToHex(Utility.GetColor(ColorType.Positive)));
            _adButton.gameObject.SetActive(true);
        }
        else
        {
            SetLocalizedPresentation("source.ad.body.4cc1fc62", "오늘 보상을 모두 획득했어요");
            _adButton.gameObject.SetActive(false);
        }
    }


     public void ShowTipPopup(WatchAdButton watchAdButton)
    {
        // 이미 팝업이 열려있으므로 중복 Push 방지
        if (VisibleState == VisibleState.Appearing || VisibleState == VisibleState.Appeared)
        {
            return;
        }

        _currentAdType = AdType.Tip;

        OnAddEvent(watchAdButton);
        SetAdButtonText("광고 요청");
        _currentWatchAdButton = watchAdButton;
        PushUIAd();
        _defaultLayout.SetActive(false);
        _customerLayout.SetActive(false);
        _diaLayout.SetActive(false);
        _coinLayout.SetActive(true);
        _feverLayout.SetActive(false);
        _diaButton.gameObject.SetActive(false);
        _adCountText.gameObject.SetActive(false);
        SetLocalizedPresentation("ad.body.tip", "광고를 요청하시면\n<color={0}>팁</color>을 2배로 받으시겠습니까?", Utility.ColorToHex(Utility.GetColor(ColorType.Positive)));
        _adButton.gameObject.SetActive(true);
    }

    public void ShowCoinPopup(WatchAdButton watchAdButton)
    {
        // 이미 팝업이 열려있으므로 중복 Push 방지
        if (VisibleState == VisibleState.Appearing || VisibleState == VisibleState.Appeared)
        {
            return;
        }

        _currentAdType = AdType.Coin;

        OnAddEvent(watchAdButton);
        SetAdButtonText("광고 요청");
        _currentWatchAdButton = watchAdButton;
        PushUIAd();
        _defaultLayout.SetActive(false);
        _customerLayout.SetActive(false);
        _diaLayout.SetActive(false);
        _coinLayout.SetActive(true);
        _feverLayout.SetActive(false);
        _diaButton.gameObject.SetActive(false);
        _adCountText.gameObject.SetActive(true);
        _adCountText.SetText((ConstValue.DAILY_AD_GOLD_REWARD_COUNT - UserInfo.DailyAdGoldRewardCount) + "/" + ConstValue.DAILY_AD_GOLD_REWARD_COUNT.ToString());
        if(UserInfo.DailyAdGoldRewardCount < ConstValue.DAILY_AD_GOLD_REWARD_COUNT)
        {
            SetLocalizedPresentation("ad.body.reward", "광고를 요청하시면\n<color={0}>보상</color>을 받으시겠습니까?", Utility.ColorToHex(Utility.GetColor(ColorType.Positive)));
            _adButton.gameObject.SetActive(true);
        }
        else
        {
            SetLocalizedPresentation("source.ad.body.4cc1fc62", "오늘 보상을 모두 획득했어요");
            _adButton.gameObject.SetActive(false);
        }
    }

    public void ShowFeverPopup(WatchAdButton watchAdButton)
    {
        if (IsFeverRuntimeActive())
        {
            PopupManager.Instance.ShowDisplayText("피버 타임 중에는 게이지를 충전할 수 없습니다.");
            return;
        }

        // 이미 팝업이 열려있으므로 중복 Push 방지
        if (VisibleState == VisibleState.Appearing || VisibleState == VisibleState.Appeared)
        {
            return;
        }

        _currentAdType = AdType.Fever;

        OnAddEvent(watchAdButton);
        SetLocalizedPresentation("ad.body.fever", "<color={0}>피버 게이지</color>를\n가득 충전하시겠습니까?", Utility.ColorToHex(Utility.GetColor(ColorType.Positive)));
        SetAdButtonText("광고 요청");
        SetDiaButtonText(_feverDia.ToString());
        _currentWatchAdButton = watchAdButton;
        PushUIAd();
        _defaultLayout.SetActive(false);
        _customerLayout.SetActive(false);
        _diaLayout.SetActive(false);
        _coinLayout.SetActive(false);
        _feverLayout.SetActive(true);
        _diaButton.gameObject.SetActive(true);
        _adCountText.gameObject.SetActive(true);
        _diaCountText.gameObject.SetActive(true);
        _adCountText.SetText((ConstValue.AD_FEVER_COUNT - UserInfo.FeverAdCount) + "/" + ConstValue.AD_FEVER_COUNT.ToString());
        _diaCountText.SetText((ConstValue.AD_FEVER_COUNT - UserInfo.FeverDiaCount) + "/" + ConstValue.AD_FEVER_COUNT.ToString());


        if (ConstValue.AD_FEVER_COUNT <= UserInfo.FeverDiaCount && ConstValue.AD_FEVER_COUNT <= UserInfo.FeverAdCount)
        {
            SetLocalizedPresentation("source.ad.body.4cc1fc62", "오늘 보상을 모두 획득했어요");
            _adButton.gameObject.SetActive(false);
            _diaButton.gameObject.SetActive(false);
        }
        else
        {
            SetLocalizedPresentation("ad.body.fever", "<color={0}>피버 게이지</color>를\n가득 충전하시겠습니까?", Utility.ColorToHex(Utility.GetColor(ColorType.Positive)));
            _adButton.gameObject.SetActive(true);
            _diaButton.gameObject.SetActive(true);
        }

        if (UserInfo.IsDiaValid(_feverDia))
        {
            _diaButtonImage.sprite = _enabledDiaSprite;
            _diaButton.Interactable(true);
        }
        else
        {
            _diaButtonImage.sprite = _disabledDiaSprite;
            _diaButton.Interactable(false);
        }
    }

    public void ShowCustomerPopup(WatchAdButton watchAdButton)
    {
        // 이미 팝업이 열려있으므로 중복 Push 방지
        if (VisibleState == VisibleState.Appearing || VisibleState == VisibleState.Appeared)
        {
            return;
        }

        _currentAdType = AdType.Customer;

        OnAddEvent(watchAdButton);
        SetLocalizedPresentation("ad.body.customer", "<color={0}>손님</color>을 한꺼번에\n호출 하시겠습니까?", Utility.ColorToHex(Utility.GetColor(ColorType.Positive)));
        SetAdButtonText("광고 요청");
        SetDiaButtonText(_customerDia.ToString());
        _currentWatchAdButton = watchAdButton;
        PushUIAd();
        _defaultLayout.SetActive(false);
        _customerLayout.SetActive(true);
        _diaLayout.SetActive(false);
        _coinLayout.SetActive(false);
        _feverLayout.SetActive(false);
        _diaButton.gameObject.SetActive(true);
        _adCountText.gameObject.SetActive(true);
        _diaCountText.gameObject.SetActive(true);
        _adCountText.SetText((ConstValue.AD_CUSTOMER_COUNT - UserInfo.AddCustomerAdCount) + "/" + ConstValue.AD_CUSTOMER_COUNT.ToString());
        _diaCountText.SetText((ConstValue.AD_CUSTOMER_COUNT - UserInfo.AddCustomerDiaCount) + "/" + ConstValue.AD_CUSTOMER_COUNT.ToString());

        if (ConstValue.AD_CUSTOMER_COUNT <= UserInfo.AddCustomerAdCount && ConstValue.AD_CUSTOMER_COUNT <= UserInfo.AddCustomerDiaCount)
        {
            SetLocalizedPresentation("source.ad.body.4cc1fc62", "오늘 보상을 모두 획득했어요");
            _adButton.gameObject.SetActive(false);
            _diaButton.gameObject.SetActive(false);
        }
        else
        {
            SetLocalizedPresentation("ad.body.customer", "<color={0}>손님</color>을 한꺼번에\n호출 하시겠습니까?", Utility.ColorToHex(Utility.GetColor(ColorType.Positive)));
            _adButton.gameObject.SetActive(true);
            _diaButton.gameObject.SetActive(true);
        }
            

        if(UserInfo.IsDiaValid(_customerDia))
        {
            _diaButtonImage.sprite = _enabledDiaSprite;
            _diaButton.Interactable(true);
        }
        else
        {
            _diaButtonImage.sprite = _disabledDiaSprite;
            _diaButton.Interactable(false);
        }
    }

    public void SetLocalizedPresentation(string key, string korean, params object[] args)
    {
        PandaEnglish.Bind(_text, "ad:" + key, key, korean, args);
    }

    private static bool IsFeverRuntimeActive()
    {
        GameManager existingGameManager;
        return
            GameManager.TryGetExistingInstance(out existingGameManager)
            && existingGameManager.FeverRuntimeContext.IsActive;
    }

    private void FixedUpdate()
    {
        if (_currentAdType == AdType.Fever && IsFeverRuntimeActive())
        {
            SetAdButtonInteractable(false);
            SetDiaButtonInteractable(false);
            return;
        }

        if (_currentAdType == AdType.Fever)
        {
            if (!TimeManager.Instance.IsAddTime(ConstValue.AD_TIME_FEVER))
            {
                SetAdButtonInteractable(false);
                SetDiaButtonInteractable(false);
                int seconds = TimeManager.Instance.GetTime(ConstValue.AD_TIME_FEVER);
                int minutes = seconds / 60;
                int remainingSeconds = seconds % 60;
                SetAdButtonText(string.Format("{0:D2}:{1:D2}", minutes, remainingSeconds));
                SetDiaButtonText(string.Format("{0:D2}:{1:D2}", minutes, remainingSeconds));
            }
            else
            {
                _diaButton.Interactable(true);
                _adButton.Interactable(true);
                SetAdButtonText("광고 요청");
                SetDiaButtonText(_feverDia.ToString());
            }
        }

        else if (_currentAdType == AdType.Customer)
        {
            if (!TimeManager.Instance.IsAddTime(ConstValue.AD_TIME_CUSTOMER))
            {
                SetDiaButtonInteractable(false);
                SetAdButtonInteractable(false);
                int seconds = TimeManager.Instance.GetTime(ConstValue.AD_TIME_CUSTOMER);
                int minutes = seconds / 60;
                int remainingSeconds = seconds % 60;
                SetAdButtonText(string.Format("{0:D2}:{1:D2}", minutes, remainingSeconds));
                SetDiaButtonText(string.Format("{0:D2}:{1:D2}", minutes, remainingSeconds));
            }
            else
            {
                _adButton.Interactable(true);
                SetAdButtonText("광고 요청");

                _diaButton.Interactable(true);
                SetDiaButtonText(_customerDia.ToString());
            }
        }

        else
        {
            _adButton.Interactable(true);
            SetAdButtonText("광고 요청");
        }
    }

    private void PushUIAd()
    {
        if (_uiNav != null)
        {
            _uiNav.Push("UIAd");
        }
        else
        {
            DebugLog.LogWarning("[UIAdPopup] _uiNav가 null입니다. MobileUINavigation에 UIAd가 등록되지 않았습니다. Show()를 직접 호출합니다.");
            Show();
        }
    }

    private void PopUIAd()
    {
        if (_uiNav != null)
            _uiNav.PopNoAnime("UIAd");
        else
            Hide();
    }

    private void OnAddEvent(WatchAdButton watchAdButton)
    {
        OnRemoveEvent();
        watchAdButton.OnAdRewarded += OnAdRewarded;
        watchAdButton.OnAdDisplayFailed += OnAdFailed;
        watchAdButton.OnAdClosed += OnAdClosed;
    }
    
    private void OnRemoveEvent()
    {
        if(_currentWatchAdButton == null)
            return;

        _currentWatchAdButton.OnAdRewarded -= OnAdRewarded;
        _currentWatchAdButton.OnAdDisplayFailed -= OnAdFailed;
        _currentWatchAdButton.OnAdClosed -= OnAdClosed;
    }


    private void AdButtonClicked()
    {
        if (_currentAdType == AdType.Fever && IsFeverRuntimeActive())
        {
            PopupManager.Instance.ShowDisplayText("피버 타임 중에는 게이지를 충전할 수 없습니다.");
            return;
        }

        if (_currentAdType == AdType.Fever && ConstValue.AD_FEVER_COUNT <= UserInfo.FeverAdCount)
        {
            PopupManager.Instance.ShowDisplayText("오늘 시청 가능한 횟수를 모두 사용했습니다.");
            return;
        }
        else if (_currentAdType == AdType.Customer && ConstValue.AD_CUSTOMER_COUNT <= UserInfo.AddCustomerAdCount)
        {
            PopupManager.Instance.ShowDisplayText("오늘 시청 가능한 횟수를 모두 사용했습니다.");
            return;
        }
        else if (_currentAdType == AdType.Dia && ConstValue.DAILY_AD_DIA_REWARD_COUNT <= UserInfo.DailyAdDiaRewardCount)
        {
            PopupManager.Instance.ShowDisplayText("오늘 시청 가능한 횟수를 모두 사용했습니다.");
            return;
        }
        else if (_currentAdType == AdType.Coin && ConstValue.DAILY_AD_GOLD_REWARD_COUNT <= UserInfo.DailyAdGoldRewardCount)
        {
            PopupManager.Instance.ShowDisplayText("오늘 시청 가능한 횟수를 모두 사용했습니다.");
            return;
        }

        if (_currentAdType == AdType.Fever && FeverSystem.CurrentMaxFeverGauge <= FeverSystem.FeverGauge)
        {
            PopupManager.Instance.ShowDisplayText("피버게이지가 가득 찼습니다.");
            return;
        }

        else if(_currentAdType == AdType.Customer && CustomerController.IsMaxCount)
        {
            PopupManager.Instance.ShowDisplayText("손님이 가득 찼습니다.");
            return;
        }

        if (_currentWatchAdButton == null)
        {
            Debug.LogError("[UIAdPopup] _currentWatchAdButton가 null입니다.");
            return;
        }

        PopEnabled = false;
        _dontTouchArea.SetActive(true); // OnClickAd 이전에 블로킹 활성화(콜백에서 해제)
        _currentWatchAdButton.OnClickAd();
    }

    private void OnAdRewarded()
    {
        PopEnabled = true;
        _dontTouchArea.SetActive(false);
        OnRemoveEvent();
        PopUIAd();
    }

    private void OnAdFailed()
    {
        PopEnabled = true;
        _dontTouchArea.SetActive(false);
        OnRemoveEvent();
        PopUIAd();
        
        // 광고 로드 실패 메시지 표시
        PopupManager.Instance?.ShowDisplayText("광고를 불러오지 못했습니다.\n잠시 후 다시 시도해주세요.");
    }

    private void OnAdClosed()
    {
        PopEnabled = true;
        _dontTouchArea.SetActive(false);
        OnRemoveEvent();
        PopUIAd();
    }

    private bool _diaPurchaseInProgress;

    private void OnDiaButtonClicked()
    {
        if (_diaPurchaseInProgress) return;
        _diaPurchaseInProgress = true;
        try { BuyAdReplacement(); }
        finally { _diaPurchaseInProgress = false; }
    }

    private void BuyAdReplacement()
    {
        if (_currentWatchAdButton == null || _diaButton == null
            || (_currentAdType != AdType.Fever && _currentAdType != AdType.Customer)) return;
        WatchAdButton rewardButton = _currentWatchAdButton;
        if (_currentAdType == AdType.Fever && IsFeverRuntimeActive())
        {
            ShowDiaPurchaseRejected("피버 타임 중에는 게이지를 충전할 수 없습니다.");
            return;
        }

        DebugLog.Log(UserInfo.FeverDiaCount);
        if (_currentAdType == AdType.Fever && ConstValue.AD_FEVER_COUNT <= UserInfo.FeverDiaCount)
        {
            ShowDiaPurchaseRejected("오늘 사용할 수 있는\n다이아 사용 횟수를 모두 사용했어요");
            return;
        }
        else if (_currentAdType == AdType.Customer && ConstValue.AD_CUSTOMER_COUNT <= UserInfo.AddCustomerDiaCount)
        {
            ShowDiaPurchaseRejected("오늘 사용할 수 있는\n다이아 사용 횟수를 모두 사용했어요");
            return;
        }
              
        if (_currentAdType == AdType.Fever && FeverSystem.CurrentMaxFeverGauge <= FeverSystem.FeverGauge)
        {
            ShowDiaPurchaseRejected("피버게이지가 가득 찼습니다.");
            return;
        }
        else if(_currentAdType == AdType.Customer && CustomerController.IsMaxCount)
        {
            ShowDiaPurchaseRejected("손님이 가득 찼습니다.");
            return;
        }

        int needDia = _currentAdType == AdType.Fever ? _feverDia : _customerDia;
        if (!UserInfo.IsDiaValid(needDia))
        {
            ShowDiaPurchaseRejected("다이아가 부족합니다...");
            return;
        }
        if (!UserInfo.TrySpendDia(needDia, out string error))
        {
            ShowDiaPurchaseRejected(error);
            return;
        }
        PopEnabled = true;
        rewardButton.DiaRewarded();
        CompleteDiaPurchasePresentation();
    }

    protected virtual void ShowDiaPurchaseRejected(string error) => PopupManager.Instance.ShowDisplayText(error);

    protected virtual void CompleteDiaPurchasePresentation() => PopUIAd();

    private void OnDestroy()
    {
        OnRemoveEvent();
    }
}
