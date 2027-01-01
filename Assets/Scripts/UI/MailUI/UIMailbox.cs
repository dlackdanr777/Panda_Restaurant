using Muks.MobileUI;
using Muks.Tween;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>메일함 UI 패널 - 관리자·쿠폰 우편을 한 목록에 표시합니다</summary>
public class UIMailbox : MobileUIView
{
    [Header("Components")]
    [SerializeField] private GameObject _dontTouchArea;
    [SerializeField] private Button _receiveAllButton;
    [SerializeField] private Button _deleteReadButton;
    [SerializeField] private Transform _slotParent;
    [SerializeField] private UIMailSlot _slotPrefab;
    [SerializeField] private GameObject _loadingIndicator;

    [Space]
    [Header("Sort & Detail")]
    [SerializeField] private UIButtonAndText _sortButton;
    [SerializeField] private TextMeshProUGUI _mailCountText;
    [SerializeField] private UIMailDetailPopup _detailPopup;

    [Space]
    [Header("Animations")]
    [SerializeField] private GameObject _animeUI;
    [SerializeField] private float _showDuration = 0.25f;
    [SerializeField] private Ease _showTweenMode = Ease.OutBack;
    [SerializeField] private float _hideDuration = 0.2f;
    [SerializeField] private Ease _hideTweenMode = Ease.InBack;

    private List<UIMailSlot> _slotPool = new List<UIMailSlot>();
    private bool _sortNewest = true;
    private bool _isLoading;
    private bool _isShown;
    private bool _isDirty = true;
    private int _loadVersion;
    private MailManager _subscribedMailManager;

    public override void Init()
    {
        _receiveAllButton.onClick.AddListener(OnReceiveAllClicked);
        if (_deleteReadButton != null) _deleteReadButton.onClick.AddListener(OnDeleteReadClicked);
        if (_sortButton != null) _sortButton.AddListener(OnSortToggled);

        _subscribedMailManager = MailManager.Instance;
        _subscribedMailManager.OnMailListRefreshed += RefreshUI;
        _subscribedMailManager.OnMailListLoadCompleted += OnMailListLoadCompleted;

        gameObject.SetActive(false);
        _detailPopup.Init();
    }

    public override void Show()
    {
        StopAllCoroutines();
        _detailPopup.gameObject.SetActive(false);
        _animeUI.TweenStop();
        VisibleState = VisibleState.Appearing;
        _isShown = true;
        gameObject.SetActive(true);
        _animeUI.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);
        transform.SetAsLastSibling();

        if (_dontTouchArea != null) _dontTouchArea.SetActive(true);
        TweenData showTween = _animeUI.TweenScale(new Vector3(0.95f, 0.95f, 0.95f), _showDuration, _showTweenMode);

        showTween.OnComplete(() =>
        {

            VisibleState = VisibleState.Appeared;
            if (_dontTouchArea != null) _dontTouchArea.SetActive(false);
        });

        LoadMailList();
    }

    public override void Hide()
    {
        _isShown = false;
        _detailPopup.gameObject.SetActive(false);
        _animeUI.TweenStop();
        VisibleState = VisibleState.Disappearing;
        if (_dontTouchArea != null) _dontTouchArea.SetActive(true);
        _animeUI.transform.localScale = new Vector3(0.95f, 0.95f, 0.95f);
        TweenData tween = _animeUI.TweenScale(new Vector3(0.3f, 0.3f, 0.3f), _hideDuration, _hideTweenMode);
        tween.OnComplete(() =>
        {
            VisibleState = VisibleState.Disappeared;
            gameObject.SetActive(false);
        });
    }

    // ─────────────────────────────────────────────────────
    #region 메일 로드 및 UI 갱신

    private void LoadMailList()
    {
        int version = ++_loadVersion;
        SetLoading(true);
        MailManager.Instance.LoadMailListAsync(
            onSuccess: () => CompleteMailLoad(version),
            onFail: () => CompleteMailLoad(version)
        );
    }

    private void CompleteMailLoad(int version)
    {
        if (version != _loadVersion) return;
        SetLoading(false);
    }

    private void OnMailListLoadCompleted()
    {
        SetLoading(false);
    }

    private void RefreshUI()
    {
        _isDirty = true;
    }

    private void LateUpdate()
    {
        if (!_isDirty || !_isShown || MailManager.Instance.IsMailListLoading || !isActiveAndEnabled) return;
        _isDirty = false;
        BindMailList();
    }

    private void BindMailList()
    {
        var mailList = MailManager.Instance.MailList;

        // 정렬: 최신순 = InDate 내림차순, 오래된순 = 오름차순
        IEnumerable<MailData> sorted = _sortNewest
            ? mailList.OrderByDescending(m => m.InDate)
            : mailList.OrderBy(m => m.InDate);

        int shown = 0;
        bool hasRead = false;
        bool hasUnreceived = false;
        foreach (var mail in sorted)
        {
            UIMailSlot slot = GetOrCreateSlot(shown);
            slot.SetData(mail);
            slot.gameObject.SetActive(true);
            hasRead |= mail.IsReceived;
            hasUnreceived |= MailManager.Instance.CanReceive(mail);
            shown++;
        }

        for (int i = shown; i < _slotPool.Count; i++)
            _slotPool[i].gameObject.SetActive(false);

        if (_mailCountText != null)
            _mailCountText.text = $"{shown}/100";

        _receiveAllButton.interactable = !_isLoading && hasUnreceived;

        // 읽은 편지가 있을 때만 삭제 버튼 표시
        if (_deleteReadButton != null)
        {
            _deleteReadButton.gameObject.SetActive(hasRead);
        }
    }

    private void SetLoading(bool isLoading)
    {
        _isLoading = isLoading || MailManager.Instance.IsMailListLoading;
        if (_loadingIndicator != null)
            _loadingIndicator.SetActive(_isLoading);

        if (_isLoading) _receiveAllButton.interactable = false;
        RefreshUI();
    }

    #endregion

    // ─────────────────────────────────────────────────────
    #region 버튼 이벤트

    private void OnReceiveAllClicked()
    {
        _receiveAllButton.interactable = false;
        SetLoading(true);

        MailManager.Instance.ReceiveAllAvailableMailAsync(
            () =>
            {
                SetLoading(false);
                RefreshUI();
                PopupManager.Instance?.ShowDisplayText(() => PandaMailPresentation.Error("보상 메모리 반영 완료 · 저장 확인은 별도입니다."));
            },
            () =>
            {
                SetLoading(false);
                RefreshUI();
                string sourceError = MailManager.Instance.LastReceiveError ?? "우편 수령 상태를 확인해 주세요.";
                PopupManager.Instance?.ShowDisplayText(() => PandaMailPresentation.Error(sourceError));
            });
    }

    private void OnSortToggled()
    {
        _sortNewest = !_sortNewest;
        if (_sortButton != null)
            SetSortPresentation(_sortNewest);
        RefreshUI();
    }

    private void OnDeleteReadClicked()
    {
        if (_deleteReadButton != null) _deleteReadButton.interactable = false;
        SetLoading(true);
        MailManager.Instance.DeleteAllReadMailAsync(onSuccess: () =>
        {
            SetLoading(false);
            PopupManager.Instance?.ShowDisplayText(() => PandaMailPresentation.Error("읽은 편지를 삭제했습니다."));
        });
    }

    private void OnSlotClicked(MailData mail)
    {
        DebugLog.Log($"[UIMailbox] OnSlotClicked - mail={mail?.Title}, detailPopup null={_detailPopup == null}");
        if (_detailPopup == null) return;

        // 팝업을 먼저 열고 → 아이템 없는 미수령 편지는 자동 수령 처리
        _detailPopup.ShowDetail(mail, OnDetailReceive);
        DebugLog.Log("[UIMailbox] ShowDetail 호출 완료");

        if ((mail.Items == null || mail.Items.Count == 0) && MailManager.Instance.CanReceive(mail))
        {
            MailManager.Instance.ReceiveMailAsync(
                mail,
                onSuccess: _ => RefreshUI(),
                onFail: () => RefreshUI()
            );
        }
    }

    private void OnDetailReceive(MailData mail)
    {
        _detailPopup?.Hide();
        MailManager.Instance.ReceiveMailAsync(
            mail,
            onSuccess: received =>
            {
                RefreshUI();
                PopupManager.Instance?.ShowDisplayText(() => PandaMailPresentation.Error("보상 메모리 반영 완료 · 저장 확인은 별도입니다."));
            },
            onFail: ShowReceiveFailure
        );
    }

    private void OnSlotReceive(MailData mail)
    {
        MailManager.Instance.ReceiveMailAsync(
            mail,
            onSuccess: received =>
            {
                RefreshUI();
                PopupManager.Instance?.ShowDisplayText(() => PandaMailPresentation.Error("보상 메모리 반영 완료 · 저장 확인은 별도입니다."));
            },
            onFail: ShowReceiveFailure
        );
    }

    private void ShowReceiveFailure()
    {
        RefreshUI();
        string sourceError = MailManager.Instance.LastReceiveError ?? "우편 수령 상태를 확인해 주세요.";
                PopupManager.Instance?.ShowDisplayText(() => PandaMailPresentation.Error(sourceError));
    }

    #endregion

    // ─────────────────────────────────────────────────────
    #region 슬롯 풀링

    private UIMailSlot GetOrCreateSlot(int index)
    {
        if (index < _slotPool.Count) return _slotPool[index];

        UIMailSlot newSlot = Instantiate(_slotPrefab, _slotParent);
        newSlot.Init(OnSlotReceive, OnSlotClicked);
        _slotPool.Add(newSlot);
        return newSlot;
    }

    private void OnDisable()
    {
        _isShown = false;
        _isDirty = true;
    }

    #endregion

    // ─────────────────────────────────────────────────────
    #region 유틸

    private string BuildRewardSummary(MailData mail)
    {
        if (mail.Items.Count == 0) return PandaEnglish.Text("mail.rewards.claimed", "보상 수령 완료");

        System.Text.StringBuilder sb = new System.Text.StringBuilder(PandaEnglish.Text("mail.rewards.prefix", "보상: "));
        foreach (var item in mail.Items)
            sb.Append($"{item.ItemName} x{item.ItemCount}  ");
        return sb.ToString().TrimEnd();
    }

    #endregion

    private void OnDestroy()
    {
        if (_subscribedMailManager != null)
        {
            _subscribedMailManager.OnMailListRefreshed -= RefreshUI;
            _subscribedMailManager.OnMailListLoadCompleted -= OnMailListLoadCompleted;
        }
        _subscribedMailManager = null;
    }
    private void OnEnable()
    {
        if (_sortButton != null) SetSortPresentation(_sortNewest);
    }


    public void SetSortPresentation(bool newest)
        => PandaEnglish.BindResolver(_sortButton.Text,"mail.sort",()=>PandaEnglish.Text(newest?"mail.sort.newest":"mail.sort.oldest",newest?"최신순":"오래된순"));

}
