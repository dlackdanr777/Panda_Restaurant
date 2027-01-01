using BackEnd;
using Muks.MobileUI;
using Muks.Tween;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UIUserReport : MobileUIView
{
    [Header("Components")]
    [SerializeField] private CanvasGroup _canvasGroup;
    [SerializeField] private TextMeshProUGUI _userIdText;
    // 인스펙터에서 이 필드의 레이블을 "카테고리"로 변경해주세요.
    // 카테고리 예시: bug_report / payment_issue / reward_missing / ad_issue / account_issue / etc
    [SerializeField] private TMP_InputField _emailField;
    [SerializeField] private TMP_InputField _descriptionField;
    [SerializeField] private Button _sendButton;
    [SerializeField] private TextMeshProUGUI _statusText;

    [Space]
    [Header("Animations")]
    [SerializeField] private GameObject _animeUI;
    [SerializeField] private float _showDuration;
    [SerializeField] private Ease _showTweenMode;

    [Space]
    [SerializeField] private float _hideDuration;
    [SerializeField] private Ease _hideTweenMode;

    private InquiryManager _inquiry;
#if UNITY_EDITOR
    private System.Action<bool, string> _editorRender;
    private System.Func<System.Tuple<string, string>> _editorReadInput;
#endif

    public override void Init()
    {
        _sendButton.onClick.RemoveListener(OnSendButtonClicked);
        _sendButton.onClick.AddListener(OnSendButtonClicked);
        gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        StopObserving();
        if (_sendButton != null) _sendButton.onClick.RemoveListener(OnSendButtonClicked);
    }

    private void Update()
    {
        if (_inquiry != null) RefreshStatus();
    }

    private void StartObserving(InquiryManager manager)
    {
        StopObserving();
        _inquiry = manager;
        _inquiry.StateChanged += RefreshStatus;
        RefreshStatus();
    }

    private void StopObserving()
    {
        if (!ReferenceEquals(_inquiry, null)) _inquiry.StateChanged -= RefreshStatus;
        _inquiry = null;
    }

    private void RefreshStatus()
    {
        if (ReferenceEquals(_inquiry, null)) return;
        string status = _inquiry.StatusMessage;
        if (!_inquiry.HasAccount) status = "로그인 후 이용해주세요.";
        else if (_inquiry.IsOnCooldown && _inquiry.State != InquiryRequestState.Indeterminate
            && _inquiry.State != InquiryRequestState.Sending)
            status = $"문의가 접수되었습니다.\n{Mathf.CeilToInt(_inquiry.CooldownRemaining)}초 후 재전송 가능";
#if UNITY_EDITOR
        if (_editorRender != null) { _editorRender(_inquiry.CanSubmit, status); return; }
#endif
#if PANDA_QA_PLAYER
        _userIdText.text = string.IsNullOrEmpty(UserInfo.GamerId) ? "QA" : UserInfo.GamerId;
#else
        _userIdText.text = _inquiry.HasAccount
            ? (string.IsNullOrEmpty(UserInfo.GamerId) ? Backend.UserNickName : UserInfo.GamerId)
            : "로그인안됨";
#endif
        _sendButton.interactable = _inquiry.CanSubmit;
        SetLocalizedStatus(_inquiry.HasAccount,
            _inquiry.IsOnCooldown && _inquiry.State != InquiryRequestState.Indeterminate && _inquiry.State != InquiryRequestState.Sending,
            Mathf.CeilToInt(_inquiry.CooldownRemaining), _inquiry.StatusMessage);
#if !PANDA_QA_PLAYER
        SetUserIdPresentation(_inquiry.HasAccount, _userIdText.text);
#endif
    }


    public void SetUserIdPresentation(bool hasAccount, string userId)
    {
        if (!hasAccount) PandaEnglish.BindSource(_userIdText, "inquiry.user", "로그인안됨");
        else PandaEnglish.Clear(_userIdText, userId);
    }

    public void SetLocalizedStatus(bool hasAccount, bool cooldown, int seconds, string koreanStatus)
    {
        PandaEnglish.BindResolver(_statusText, "inquiry.status", () =>
            !hasAccount ? PandaEnglish.Text("inquiry.login", "로그인 후 이용해주세요.")
            : cooldown ? PandaEnglish.Format("inquiry.cooldown", "문의가 접수되었습니다.\n{0}초 후 재전송 가능", seconds)
            : PandaEnglish.SourceText("inquiry.status", koreanStatus));
    }

    public override void Show()
    {
        VisibleState = VisibleState.Appearing;
        gameObject.SetActive(true);
        _canvasGroup.blocksRaycasts = false;
        _animeUI.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);
        transform.SetAsLastSibling();
        StartObserving(InquiryManager.Instance);
        TweenData tween = _animeUI.TweenScale(new Vector3(1, 1, 1), _showDuration, _showTweenMode);
        tween.OnComplete(() =>
        {
            VisibleState = VisibleState.Appeared;
            _canvasGroup.blocksRaycasts = true;
        });

    }


    public override void Hide()
    {
        StopObserving();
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


    private void OnSendButtonClicked()
    {
#if UNITY_EDITOR
        if (_editorReadInput != null)
        {
            var input = _editorReadInput();
            SendInquiry(input.Item1, input.Item2);
            return;
        }
#endif
        // _emailField.text 는 카테고리 입력으로 용도 변경 (인스펙터 레이블 "카테고리" 로 수정 필요)
        string category = string.IsNullOrWhiteSpace(_emailField.text)
            ? InquiryManager.CATEGORY_ETC
            : _emailField.text.Trim();

        SendInquiry(category, _descriptionField.text);
    }

    private void SendInquiry(string category, string message)
    {
        if (ReferenceEquals(_inquiry, null)) return;
        _inquiry.SubmitInquiryAsync(category, message);
        RefreshStatus();
    }
}
