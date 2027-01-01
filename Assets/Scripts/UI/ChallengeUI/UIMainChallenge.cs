using Muks.Tween;
using Muks.MobileUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Muks.DataBind;
using System.Collections.Generic;

public class UIMainChallenge : MobileUIView
{
    [Header("Panel motion")]
    [SerializeField, Range(.78f, 1f)] private float _entryScale = .88f;
    [SerializeField, Range(.78f, 1f)] private float _exitScale = .93f;
    private int _panelVersion;

    private ChallengeManager _subscribedChallengeManager;

    [Header("Components")]
    [SerializeField] private CanvasGroup _canvasGroup;
    [SerializeField] private RectTransform _dontTouchArea;
    [SerializeField] private TextMeshProUGUI _description;
    [SerializeField] private TextMeshProUGUI _rewardValue;
    [SerializeField] private Image _moneyImage;
    [SerializeField] private Image _diaImage;
    [SerializeField] private Button _shortCutButton;
    [SerializeField] private Button _rewardButton;


    [Space]
    [Header("Animations")]
    [SerializeField] private GameObject _animeUI;
    [SerializeField] private float _showDuration;
    [SerializeField] private Ease _showTweenMode;

    [Space]
    [SerializeField] private float _hideDuration;
    [SerializeField] private Ease _hideTweenMode;

    [Space]
    [Header("Coin Animations")]
    [SerializeField] private UIMoney _uiMoney;
    [SerializeField] private UIDia _uiDia;
    [SerializeField] private int _coinCount;
    [SerializeField] private RectTransform _coinPos;
    [SerializeField] private RectTransform _coinParent;
    [SerializeField] private Transform _coinTargetPos;
    [SerializeField] private Transform _coinTargetDiaPos;
    [SerializeField] private float _coinDuration;
    [SerializeField] private Ease _coinEase;

    [Space]
    [Header("Audios")]
    [SerializeField] private AudioClip _clearGoldSound;
    [SerializeField] private AudioClip _clearDiaSound;

    private ChallengeData _currentData;
    private Dictionary<int, RectTransform> _coinDic = new Dictionary<int, RectTransform>();
    private Dictionary<int, RectTransform> _diaDic = new Dictionary<int, RectTransform>();
#if UNITY_EDITOR
    private readonly Dictionary<int, ObjectPoolManager.ApLeaseToken> _apCoinLeases = new Dictionary<int, ObjectPoolManager.ApLeaseToken>();
    private readonly Dictionary<int, ObjectPoolManager.ApLeaseToken> _apDiaLeases = new Dictionary<int, ObjectPoolManager.ApLeaseToken>();
#endif

    public override void Init()
    {
        PandaUiPolish.Press(_shortCutButton);
        PandaUiPolish.Press(_rewardButton);
        _rewardButton.onClick.RemoveListener(OnRewardButtonClicked);
        _rewardButton.onClick.AddListener(OnRewardButtonClicked);
        _shortCutButton.onClick.RemoveListener(OnShortcutButtonClicked);
        _shortCutButton.onClick.AddListener(OnShortcutButtonClicked);

        Unsubscribe();
        UpdateData();
        _subscribedChallengeManager = ChallengeManager.Instance;
        _subscribedChallengeManager.OnMainChallengeUpdateHandler += UpdateData;
        LoadingSceneManager.OnLoadSceneHandler += OnChangeSceneEvent;

        gameObject.SetActive(false);
    }


    public override void Show()
    {
        int version = ++_panelVersion;
        VisibleState = VisibleState.Appearing;
        gameObject.SetActive(true);
        _dontTouchArea.gameObject.SetActive(false);
        _canvasGroup.blocksRaycasts = false;
        UpdateData();
        _animeUI.transform.localScale = Vector3.one * PandaUiPolish.PanelScale(_entryScale);

        TweenData tween = _animeUI.TweenScale(new Vector3(1, 1, 1), _showDuration, _showTweenMode);
        tween.OnComplete(() =>
        {
            if (!this || version != _panelVersion || !gameObject.activeInHierarchy) return;
            VisibleState = VisibleState.Appeared;
            _canvasGroup.blocksRaycasts = true;
        });

    }

    public override void Hide()
    {
        int version = ++_panelVersion;
        VisibleState = VisibleState.Disappearing;
        _animeUI.SetActive(true);
        _canvasGroup.blocksRaycasts = false;
        _animeUI.transform.localScale = new Vector3(1f, 1f, 1f);

        TweenData tween = _animeUI.TweenScale(Vector3.one * PandaUiPolish.PanelScale(_exitScale), _hideDuration, _hideTweenMode);
        tween.OnComplete(() =>
        {
            if (!this || version != _panelVersion || !gameObject.activeInHierarchy) return;
            VisibleState = VisibleState.Disappeared;
            gameObject.SetActive(false);
        });
    }


    public void SetLocalizedDescription(ChallengeData data, bool publishDataBinding = true)
    {
        PandaEnglish.BindResolver(_description, data == null ? "challenge:none" : "challenge:" + data.Id, () =>
        {
            string value = PandaEnglish.ChallengeText(data);
            if (publishDataBinding) DataBind.SetTextValue("MainChallengeDescription", value);
            return value;
        });
    }

    private void UpdateData()
    {
        if (!gameObject.activeInHierarchy)
            return;

        _currentData = ChallengeManager.Instance.GetCurrentMainChallengeData();

        if (_currentData == null)
        {
            SetLocalizedDescription(null);

            _rewardValue.gameObject.SetActive(false);
            _moneyImage.gameObject.SetActive(false);
            _diaImage.gameObject.SetActive(false);
            _rewardButton.gameObject.SetActive(false);
            _shortCutButton.gameObject.SetActive(false);
            return;
        }

        if (_currentData.MoneyType == MoneyType.Gold)
        {
            _moneyImage.gameObject.SetActive(true);
            _diaImage.gameObject.SetActive(false);
        }
        else
        {
            _diaImage.gameObject.SetActive(true);
            _moneyImage.gameObject.SetActive(false);
        }

        if (UserInfo.GetIsDoneChallenge(_currentData.Id))
        {
            _rewardButton.gameObject.SetActive(true);
            _shortCutButton.gameObject.SetActive(false);
        }
        else
        {
            _shortCutButton.gameObject.SetActive(true);
            _rewardButton.gameObject.SetActive(false);
        }

        _rewardValue.gameObject.SetActive(true);
        SetLocalizedDescription(_currentData);
        _rewardValue.text = Utility.ConvertToMoney(_currentData.RewardMoney);
    }


    private bool _grantingReward;

    private void OnRewardButtonClicked()
    {
        if (_grantingReward) return;
        _grantingReward = true;
        try { GrantReward(); }
        finally { _grantingReward = false; }
    }

    private void GrantReward()
    {
        if (_currentData == null)
        {
            DebugLog.Log("메인 과제 데이터가 슬롯에 없습니다.");
            return;
        }

        if (!UserInfo.GetIsDoneChallenge(_currentData.Id))
        {
            DebugLog.Log("메인 과제가 완료되지 않았습니다: " + _currentData.Id);
            return;
        }


        if(_currentData.MoneyType == MoneyType.Gold)
        {
            if (!UserInfo.TryGrantCurrency(MoneyType.Gold, _currentData.RewardMoney)) return;
            ChallengeClaerMoneyAnime();
        }

        else if(_currentData.MoneyType == MoneyType.Dia)
        {
            if (!UserInfo.TryGrantCurrency(MoneyType.Dia, _currentData.RewardMoney)) return;
            ChallengeClaerDiaAnime();
        }


        UserInfo.ClearChallenge(_currentData.Id);
        UpdateData();
    }


    private void OnShortcutButtonClicked()
    {
        // Never trust a stale panel's quest ID as a grant entitlement. The destination revalidates it.
        _currentData = ChallengeManager.Instance.GetCurrentMainChallengeData();
        if (_currentData != null && QuestStaffTutorialPolicy.TryGetMapping(_currentData.Id, out _, out _))
        {
            DataBind.GetUnityActionBindData("ShowQuestStaffGachaUI").Item?.Invoke();
            return;
        }
        if (_currentData == null)
        {
            DebugLog.Log("메인 과제 데이터가 슬롯에 없습니다.");
            return;
        }

        if (_currentData.ShortcutAction.Item == null)
        {
            DebugLog.Log("바로가기 메서드 정보가 없습니다.");
            return;
        }

        _currentData.ShortcutAction.Item?.Invoke();
    }

    private void ChallengeClaerMoneyAnime()
    {
        bool rang = false;
        ObjectPoolManager.Instance.SpawnUIEffect(UIEffectType.Type1, _coinPos.transform.position, Quaternion.identity);
        for (int i = 0; i < _coinCount; ++i)
        {
            int index = i;
            RectTransform coin = ObjectPoolManager.Instance.SpawnUICoin(_coinPos.transform.position, Quaternion.identity);
#if UNITY_EDITOR
            bool apVisual = CustomerPartyManualPlayBootstrap.ApProtectionRequired;
            ObjectPoolManager.ApLeaseToken apVisualLease = default;
            if (apVisual && !ObjectPoolManager.TryCaptureApVisualCurrencyLease(coin, out apVisualLease))
                throw new System.InvalidOperationException("AP UI currency callback lease is unavailable.");
#endif

            int coinID = coin.GetInstanceID();
            _coinDic.Add(coinID, coin);
#if UNITY_EDITOR
            if (apVisual) _apCoinLeases.Add(coinID, apVisualLease);
#endif
            Vector2 coinPos = UnityEngine.Random.insideUnitCircle * 300;
            coinPos = _coinPos.anchoredPosition + coinPos;
#if UNITY_EDITOR
            if (apVisual && !ObjectPoolManager.TryApproveApVisualParent(_coinParent, apVisualLease)) return;
#endif
            coin.SetParent(_coinParent);
#if UNITY_EDITOR
            if (apVisual && !ObjectPoolManager.TryConfirmApVisualAttachment(coin, _coinParent, apVisualLease)) return;
#endif


            coin.TweenAnchoredPosition(coinPos, 0.19f, Ease.InQuad).OnComplete(() =>
            {
#if UNITY_EDITOR
                if (apVisual && !ObjectPoolManager.IsApLeaseCurrent(coin, apVisualLease)) return;
#endif
                var end = _coinTargetPos.position;
                float arc = CurrencyArrival.Rise(Vector3.Distance(coin.position, end), index, false);
                coin.TweenJump(end, arc, CurrencyArrival.Duration(_coinDuration, index), Ease.OutQuad).OnComplete(() =>
                {
#if UNITY_EDITOR
                    if (apVisual && !ObjectPoolManager.IsApLeaseCurrent(coin, apVisualLease)) return;
                    if (apVisual) _apCoinLeases.Remove(coinID);
#endif
                    if (_coinDic.ContainsKey(coinID))
                        _coinDic.Remove(coinID);

#if UNITY_EDITOR
                    if (apVisual)
                    {
                        if (!ObjectPoolManager.TryReturnApVisualCurrency(coin, apVisualLease)) return;
                    }
                    else
#endif
                    ObjectPoolManager.Instance.DespawnUICoin(coin);
#if UNITY_EDITOR
                    if (apVisual && !ObjectPoolManager.IsApLeaseOwnerActive(apVisualLease)) return;
#endif
                    if (!rang)
                    {
                        rang = true;
                        CurrencyArrival.Ring(false, EffectType.UI, _clearGoldSound);
                    }
                    if (_uiMoney != null) _uiMoney.StartAnime();
                });
            });
        }
    }

    private void ChallengeClaerDiaAnime()
    {
        bool rang = false;
        ObjectPoolManager.Instance.SpawnUIEffect(UIEffectType.Type1, _coinPos.transform.position, Quaternion.identity);
        for (int i = 0; i < _coinCount; ++i)
        {
            int index = i;
            RectTransform dia = ObjectPoolManager.Instance.SpawnUIDia(_coinPos.transform.position, Quaternion.identity);
#if UNITY_EDITOR
            bool apVisual = CustomerPartyManualPlayBootstrap.ApProtectionRequired;
            ObjectPoolManager.ApLeaseToken apVisualLease = default;
            if (apVisual && !ObjectPoolManager.TryCaptureApVisualCurrencyLease(dia, out apVisualLease))
                throw new System.InvalidOperationException("AP UI currency callback lease is unavailable.");
#endif

            int diaID = dia.GetInstanceID();
            _diaDic.Add(diaID, dia);
#if UNITY_EDITOR
            if (apVisual) _apDiaLeases.Add(diaID, apVisualLease);
#endif

            Vector2 coinPos = UnityEngine.Random.insideUnitCircle * 300;
            coinPos = _coinPos.anchoredPosition + coinPos;
#if UNITY_EDITOR
            if (apVisual && !ObjectPoolManager.TryApproveApVisualParent(_coinParent, apVisualLease)) return;
#endif
            dia.SetParent(_coinParent);
#if UNITY_EDITOR
            if (apVisual && !ObjectPoolManager.TryConfirmApVisualAttachment(dia, _coinParent, apVisualLease)) return;
#endif
            dia.TweenAnchoredPosition(coinPos, 0.19f, Ease.InQuad).OnComplete(() =>
            {
#if UNITY_EDITOR
                if (apVisual && !ObjectPoolManager.IsApLeaseCurrent(dia, apVisualLease)) return;
#endif
                var end = _coinTargetDiaPos.position;
                float arc = CurrencyArrival.Rise(Vector3.Distance(dia.position, end), index, true);
                dia.TweenJump(end, arc, CurrencyArrival.Duration(_coinDuration, index), Ease.OutQuad).OnComplete(() =>
                {
#if UNITY_EDITOR
                    if (apVisual && !ObjectPoolManager.IsApLeaseCurrent(dia, apVisualLease)) return;
                    if (apVisual) _apDiaLeases.Remove(diaID);
#endif
                    if (_diaDic.ContainsKey(diaID))
                        _diaDic.Remove(diaID);

#if UNITY_EDITOR
                    if (apVisual)
                    {
                        if (!ObjectPoolManager.TryReturnApVisualCurrency(dia, apVisualLease)) return;
                    }
                    else
#endif
                    ObjectPoolManager.Instance.DespawnUIDia(dia);
#if UNITY_EDITOR
                    if (apVisual && !ObjectPoolManager.IsApLeaseOwnerActive(apVisualLease)) return;
#endif
                    if (!rang)
                    {
                        rang = true;
                        CurrencyArrival.Ring(true, EffectType.UI, _clearDiaSound);
                    }
                    if (_uiDia != null) _uiDia.StartAnime();
                });
            });
        }
    }


    private void OnDestroy()
    {
        Unsubscribe();
        if (_rewardButton)
            _rewardButton.onClick.RemoveListener(OnRewardButtonClicked);
        if (_shortCutButton)
            _shortCutButton.onClick.RemoveListener(OnShortcutButtonClicked);
    }

    private void Unsubscribe()
    {
        if (_subscribedChallengeManager != null)
            _subscribedChallengeManager.OnMainChallengeUpdateHandler -= UpdateData;
        _subscribedChallengeManager = null;
        LoadingSceneManager.OnLoadSceneHandler -= OnChangeSceneEvent;
    }


    private void OnDisable()
    {
        ++_panelVersion;
        DespawnCoin();
        DespawnDia();
    }


    private void OnChangeSceneEvent()
    {
        if (this)
        {
            DespawnCoin();
            DespawnDia();
        }
        Unsubscribe();
    }


    private void DespawnCoin()
    {
        ObjectPoolManager pool = ObjectPoolManager.ExistingInstance;
        foreach (RectTransform coin in _coinDic.Values)
        {
            if (coin == null || pool == null)
                continue;

#if UNITY_EDITOR
            if (_apCoinLeases.TryGetValue(coin.GetInstanceID(), out var apLease))
            {
                ObjectPoolManager.TryReturnApVisualCurrency(coin, apLease);
                continue;
            }
            if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) continue;
#endif
            pool.DespawnUICoin(coin);
        }
        _coinDic.Clear();
#if UNITY_EDITOR
        _apCoinLeases.Clear();
#endif
    }


    private void DespawnDia()
    {
        ObjectPoolManager pool = ObjectPoolManager.ExistingInstance;
        foreach (RectTransform dia in _diaDic.Values)
        {
            if (dia == null || pool == null)
                continue;

#if UNITY_EDITOR
            if (_apDiaLeases.TryGetValue(dia.GetInstanceID(), out var apLease))
            {
                ObjectPoolManager.TryReturnApVisualCurrency(dia, apLease);
                continue;
            }
            if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) continue;
#endif
            pool.DespawnUIDia(dia);
        }
        _diaDic.Clear();
#if UNITY_EDITOR
        _apDiaLeases.Clear();
#endif
    }
}
