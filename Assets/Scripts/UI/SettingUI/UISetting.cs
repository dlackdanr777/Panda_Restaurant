using BackEnd;
using Muks.BackEnd;
using Muks.MobileUI;
using Muks.Tween;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UIsetting : MobileUIView
{

    [Header("Components")]
    [SerializeField] private CanvasGroup _canvasGroup;

    [SerializeField] private UISettingButton _alramButton;
    [SerializeField] private UISettingButton _musicButton;
    [SerializeField] private UISettingButton _soundEffectButton;
    [SerializeField] private UISettingUserId _userId;
    [SerializeField] private Button _homePageButton;
    [SerializeField] private Button _privacyButton;
    [SerializeField] private TextMeshProUGUI _versionText;
    [SerializeField] private UIButtonAndText _googleLinkButton;
    [SerializeField] private UITextAndText _googleLinkText;
    [SerializeField] private GoogleLoginManager _googleLoginManager;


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
        _alramButton.Init(() => OnVibrationButtonClicked(false), () => OnVibrationButtonClicked(true), SoundManager.Instance.IsVibration);
        _musicButton.Init(() => SoundManager.Instance.SetVolume(0, AudioType.BackgroundAudio), () => SoundManager.Instance.SetVolume(1, AudioType.BackgroundAudio), 0 < SoundManager.Instance.GetVolume(AudioType.BackgroundAudio));
        _soundEffectButton.Init(() => SoundManager.Instance.SetVolume(0, AudioType.EffectAudio), () => SoundManager.Instance.SetVolume(1, AudioType.EffectAudio), 0 < SoundManager.Instance.GetVolume(AudioType.EffectAudio));
#if PANDA_QA_PLAYER
        _userId.Init(string.IsNullOrEmpty(UserInfo.GamerId) ? "QA" : UserInfo.GamerId);
#else
        _userId.Init(BackendManager.Instance.IsLogin
            ? (string.IsNullOrEmpty(UserInfo.GamerId) ? Backend.UserNickName : UserInfo.GamerId)
            : "로그인안됨", !BackendManager.Instance.IsLogin);
#endif
        _homePageButton.onClick.AddListener(OnHomepageButtonClicked);
        _privacyButton.onClick.AddListener(() => PopupManager.Instance.ShowDisplayText(() => PandaEnglish.SourceText("settings.message", "현재 지원하지 않는 버튼입니다.")));
        if (_googleLinkButton != null)
            _googleLinkButton.AddListener(OnGoogleLinkButtonClicked);
        UpdateGoogleLinkUI();
        gameObject.SetActive(false);
    }


    public override void Show()
    {
        VisibleState = VisibleState.Appearing;
        gameObject.SetActive(true);
        _canvasGroup.blocksRaycasts = false;
        _animeUI.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);
        transform.SetAsLastSibling();
        _alramButton.IsOn(SoundManager.Instance.IsVibration);
        _musicButton.IsOn(0 < SoundManager.Instance.GetVolume(AudioType.BackgroundAudio));
        _soundEffectButton.IsOn(0 < SoundManager.Instance.GetVolume(AudioType.EffectAudio));
        SetVersionPresentation(Application.version);
        UpdateGoogleLinkUI();
        TweenData tween = _animeUI.TweenScale(new Vector3(1, 1, 1), _showDuration, _showTweenMode);
        tween.OnComplete(() =>
        {
            VisibleState = VisibleState.Appeared;
            _canvasGroup.blocksRaycasts = true;
        });

    }


    public override void Hide()
    {
        VisibleState = VisibleState.Disappearing;
        _animeUI.SetActive(true);
        transform.SetAsLastSibling();
        _canvasGroup.blocksRaycasts = false;
        _animeUI.transform.localScale = new Vector3(1f, 1f, 1f);

        TweenData tween = _animeUI.TweenScale(new Vector3(0.3f, 0.3f, 0.3f), _hideDuration, _hideTweenMode);
        tween.OnComplete(() =>
        {
            VisibleState = VisibleState.Disappeared;
            gameObject.SetActive(false);
        });
    }


    private void OnVibrationButtonClicked(bool value)
    {
        SoundManager.Instance.SetVibration(value);

        if(value)
            Vibration.Vibrate(500);
    }

    private void UpdateGoogleLinkUI()
    {
#if PANDA_QA_PLAYER
        if (_googleLinkButton != null) _googleLinkButton.gameObject.SetActive(false);
        if (_googleLinkText != null) _googleLinkText.gameObject.SetActive(false);
        if (_userId != null) _userId.gameObject.SetActive(true);
        return;
#endif
        bool isLinked = GoogleLoginManager.IsGoogleLinkedForDisplay();
        string cached = isLinked && _googleLinkText != null ? GoogleLoginManager.GetLinkedGoogleDisplayName() : null;
        SetLinkedAccountPresentation(isLinked,cached);
    }


    private void OnHomepageButtonClicked()
    {
#if !PANDA_QA_PLAYER
        Application.OpenURL("https://cafe.naver.com/everyonesrestaurant");
#else
        Debug.LogWarning("External URL opening is disabled in the QA Player.");
#endif
    }

#if UNITY_ANDROID
    private void OnGoogleLinkButtonClicked()
    {
        if (_googleLoginManager == null)
        {
            PopupManager.Instance.ShowDisplayText(() => PandaEnglish.SourceText("settings.message", "GoogleLoginManager가 연결되지 않았습니다."));
            return;
        }

        _googleLoginManager.LinkGoogleAccount(
            onNewLink: () =>
            {
                // 이 구글 계정에 연동된 뒤끝 ID 없음 → 현재 계정과 연동 여부 확인
                BackendManager.Instance.ShowPopup(() => PandaEnglish.SourceText("settings.message", "구글 연동"), () => PandaEnglish.SourceText("settings.message", "연동하시겠습니까?"));
                BackendManager.Instance.SetPopupButton1(() => PandaEnglish.SourceText("settings.message", "예"), () =>
                {
                    _googleLoginManager.ConfirmNewLink();
                    UpdateGoogleLinkUI();
                    UserInfo.AddDia(100);
                    PopupManager.Instance.ShowDisplayText(() => PandaEnglish.SourceText("settings.message", "구글 연동이 완료되었습니다.\n다이아 100개를 지급했습니다."));
                });
                BackendManager.Instance.SetPopupButton2(() => PandaEnglish.SourceText("settings.message", "아니오"), () =>
                {
                    _googleLoginManager.CancelNewLink();
                });
            },
            onExistingOtherAccount: () =>
            {
                // 이 구글 계정에 연동된 다른 뒤끝 ID 있음 → 해당 계정으로 전환 여부 확인
                BackendManager.Instance.ShowPopup(() => PandaEnglish.SourceText("settings.message", "구글 연동"), () => PandaEnglish.SourceText("settings.message", "연동된 계정이 있습니다.\n해당 계정으로 로그인하시겠습니까?"));
                BackendManager.Instance.SetPopupButton1(() => PandaEnglish.SourceText("settings.message", "예"), () =>
                {
                    _googleLoginManager.SwitchToLinkedAccount(
                        onSuccess: () =>
                        {
                            Application.Quit();
                        },
                        onFail: () =>
                        {
                            PopupManager.Instance.ShowDisplayText(() => PandaEnglish.SourceText("settings.message", "계정 전환에 실패했습니다.\n다시 시도해주세요."));
                        }
                    );
                });
                BackendManager.Instance.SetPopupButton2(() => PandaEnglish.SourceText("settings.message", "아니오"), () =>
                {
                    _googleLoginManager.CancelExistingAccountSwitch(
                        onFail: () => PopupManager.Instance.ShowDisplayText(() => PandaEnglish.SourceText("settings.message", "원래 계정 복구에 실패했습니다.\n앱을 재시작해 주세요."))
                    );
                });
            },
            onAlreadyLinked: () =>
            {
                // 이미 현재 계정과 이 구글 계정이 연동되어 있음
                PopupManager.Instance.ShowDisplayText(() => PandaEnglish.SourceText("settings.message", "이미 현재 계정과 연동된 구글 계정입니다."));
            },
            onFail: () =>
            {
                PopupManager.Instance.ShowDisplayText(() => PandaEnglish.SourceText("settings.message", "구글 연동에 실패했습니다.\n다시 시도해주세요."));
            }
        );
    }
#else
    private void OnGoogleLinkButtonClicked()
    {
        PopupManager.Instance.ShowDisplayText(() => PandaEnglish.SourceText("settings.message", "구글 연동은 Android 기기에서만 지원됩니다."));
    }
#endif
    public void SetVersionPresentation(string version)
        => PandaEnglish.Bind(_versionText, "settings.version", "settings.version", "Ver: {0}", version);

    public void SetLinkedAccountPresentation(bool isLinked,string cached)
    {
        if (_googleLinkButton != null)
            _googleLinkButton.gameObject.SetActive(!isLinked);
        if (_googleLinkText != null)
        {
            _googleLinkText.gameObject.SetActive(isLinked);
            if (isLinked)
            {
                if (!string.IsNullOrEmpty(cached) && cached.Contains("@")) PandaEnglish.Clear(_googleLinkText.Text2, cached);
                else PandaEnglish.Bind(_googleLinkText.Text2, "settings.google", "settings.google.linked", "구글 계정 연동됨");
            }
        }

        if(_userId != null)
            _userId.gameObject.SetActive(!isLinked);
    }

}
