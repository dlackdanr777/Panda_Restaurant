using Muks.MobileUI;
using Muks.Tween;
using UnityEngine;
using UnityEngine.UI;

public class UIChallenge : MobileUIView
{
    [Header("Panel motion")]
    [SerializeField, Range(.78f, 1f)] private float _entryScale = .88f;
    [SerializeField, Range(.78f, 1f)] private float _exitScale = .93f;
    private int _panelVersion;

    private ChallengeManager _subscribedChallengeManager;

    [Header("Components")]
    [SerializeField] private UIMoney _uiMoney;
    [SerializeField] private UIDia _uiDia;
    [SerializeField] private UIScore _uiScore;
    [SerializeField] private Image _scoreImage;
    [SerializeField] private CanvasGroup _canvasGroup;
    [SerializeField] private RectTransform _dontTouchArea;
    [SerializeField] private UIChallengeTab _uiDaily;
    [SerializeField] private UIChallengeTab _uiWeekly;
    [SerializeField] private UIChallengeTab _uiAllTime;
    [SerializeField] private Button _uiDailyButton;
    [SerializeField] private Button _uiWeeklyButton;
    [SerializeField] private Button _uiAllTimeButton;
    [SerializeField] private GameObject _uiDailyAlarm;
    [SerializeField] private GameObject _uiWeeklyAlarm;
    [SerializeField] private GameObject _uiAllTimeAlarm;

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
    [SerializeField] private int _coinMaxCount;
    [SerializeField] private float _coinDuration;
    [SerializeField] private Ease _coinEase;

    public override void Init()
    {
        PandaUiPolish.Press(_uiDailyButton);
        PandaUiPolish.Press(_uiWeeklyButton);
        PandaUiPolish.Press(_uiAllTimeButton);
        // UIChallenge 참조를 먼저 설정한 뒤 슬롯 생성
        _uiDaily.Init(this, ChallengeManager.Instance.GetDailyChallenge);
        _uiAllTime.Init(this, ChallengeManager.Instance.GetAllTimeChallenge);
        _uiWeekly.Init(this, ChallengeManager.Instance.GetWeeklyChallenge);

        _uiDaily.Init(ChallengeManager.Instance.GetDailyChallenge());
        _uiAllTime.Init(ChallengeManager.Instance.GetAllTimeChallenge());
        _uiWeekly.Init(ChallengeManager.Instance.GetWeeklyChallenge());

        _uiDailyButton.onClick.AddListener(OnDailyButtonClicked);
        _uiWeeklyButton.onClick.AddListener(OnWeeklyButtonClicked);
        _uiAllTimeButton.onClick.AddListener(OnAllTimeButtonClicked);

        _subscribedChallengeManager = ChallengeManager.Instance;
        _subscribedChallengeManager.OnDailyChallengeUpdateHandler += OnDailyUpdateUI;
        _subscribedChallengeManager.OnAllTimeChallengeUpdateHandler += OnAllTimeUpdateUI;
        _subscribedChallengeManager.OnWeeklyChallengeUpdateHandler += OnWeeklyUpdateUI;
        _subscribedChallengeManager.OnAddChallengeHandler += OnChallengesAdded;

        gameObject.SetActive(false);
    }


    public override void Show()
    {
        int version = ++_panelVersion;
        VisibleState = VisibleState.Appearing;
        gameObject.SetActive(true);
        _dontTouchArea.gameObject.SetActive(false);
        _uiDailyAlarm.SetActive(_uiDaily.UpdateUI());
        _uiAllTimeAlarm.SetActive(_uiAllTime.UpdateUI());
        _uiWeeklyAlarm.SetActive(_uiWeekly.UpdateUI());
        _uiDaily.ResetScrollviewY();
        _uiAllTime.ResetScrollviewY();
        _uiWeekly.ResetScrollviewY();
        OnDailyButtonClicked();
        _canvasGroup.blocksRaycasts = false;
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


    private void OnDailyButtonClicked()
    {
        _uiAllTime.SetAsFirstSibling();
        _uiWeekly.SetAsFirstSibling();
        _uiDaily.SetAsLastSibling();
    }


    private void OnAllTimeButtonClicked()
    {
        _uiDaily.SetAsFirstSibling();
        _uiWeekly.SetAsFirstSibling();
        _uiAllTime.SetAsLastSibling();
    }

    private void OnWeeklyButtonClicked()
    {
        _uiDaily.SetAsFirstSibling();
        _uiAllTime.SetAsFirstSibling();
        _uiWeekly.SetAsLastSibling();
    }


    private void OnDailyUpdateUI()
    {
        _uiDailyAlarm.SetActive(_uiDaily.UpdateUI());
    }


    private void OnAllTimeUpdateUI()
    {
        _uiAllTimeAlarm.SetActive(_uiAllTime.UpdateUI());
    }

    private void OnWeeklyUpdateUI()
    {
        _uiWeeklyAlarm.SetActive(_uiWeekly.UpdateUI());
    }

    private void OnChallengesAdded()
    {
        OnDailyUpdateUI();
        OnAllTimeUpdateUI();
        OnWeeklyUpdateUI();
    }

    public void StartCoinAnime(long money, Vector3 coinPos)
    {
        bool rang = false;
        int coinCnt = 5;
        //int coinCnt = money / 1000;
        //coinCnt = coinCnt <= 5 ? 5 : _coinMaxCount < coinCnt ? _coinMaxCount : coinCnt;
        ObjectPoolManager.Instance.SpawnUIEffect(UIEffectType.Type1, coinPos, Quaternion.identity);
        for (int i = 0, cnt = coinCnt; i < cnt; ++i)
        {
            int index = i;
            RectTransform coin = ObjectPoolManager.Instance.SpawnUICoin(coinPos, Quaternion.identity);
#if UNITY_EDITOR
            bool apVisual = CustomerPartyManualPlayBootstrap.ApProtectionRequired;
            ObjectPoolManager.ApLeaseToken apVisualLease = default;
            if (apVisual && !ObjectPoolManager.TryCaptureApVisualCurrencyLease(coin, out apVisualLease))
                throw new System.InvalidOperationException("AP UI currency callback lease is unavailable.");
#endif
            Vector2 targetCoinPos = UnityEngine.Random.insideUnitCircle * 100;
            coin.TweenAnchoredPosition(coin.anchoredPosition + targetCoinPos, 0.19f, Ease.InQuad).OnComplete(() =>
            {
#if UNITY_EDITOR
                if (apVisual && !ObjectPoolManager.IsApLeaseCurrent(coin, apVisualLease)) return;
#endif
                var end = _uiMoney.EffectSpawnPos.position;
                float arc = CurrencyArrival.Rise(Vector3.Distance(coin.position, end), index, false);
                coin.TweenJump(end, arc, CurrencyArrival.Duration(_coinDuration, index), Ease.OutQuad).OnComplete(() =>
                {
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
                        CurrencyArrival.Ring(false, EffectType.None);
                    }
                    if (_uiMoney != null) _uiMoney.StartAnime();
                });
            });
        }
    }

    public void StartDiaAnime(long money, Vector3 coinPos)
    {
        bool rang = false;
        int coinCnt = 5;
        //int coinCnt = money / 1000;
        //coinCnt = coinCnt <= 5 ? 5 : _coinMaxCount < coinCnt ? _coinMaxCount : coinCnt;
        ObjectPoolManager.Instance.SpawnUIEffect(UIEffectType.Type1, coinPos, Quaternion.identity);
        for (int i = 0, cnt = coinCnt; i < cnt; ++i)
        {
            int index = i;
            RectTransform dia = ObjectPoolManager.Instance.SpawnUIDia(coinPos, Quaternion.identity);
#if UNITY_EDITOR
            bool apVisual = CustomerPartyManualPlayBootstrap.ApProtectionRequired;
            ObjectPoolManager.ApLeaseToken apVisualLease = default;
            if (apVisual && !ObjectPoolManager.TryCaptureApVisualCurrencyLease(dia, out apVisualLease))
                throw new System.InvalidOperationException("AP UI currency callback lease is unavailable.");
#endif
            Vector2 targetCoinPos = UnityEngine.Random.insideUnitCircle * 100;
            dia.TweenAnchoredPosition(dia.anchoredPosition + targetCoinPos, 0.19f, Ease.InQuad).OnComplete(() =>
            {
#if UNITY_EDITOR
                if (apVisual && !ObjectPoolManager.IsApLeaseCurrent(dia, apVisualLease)) return;
#endif
                var end = _uiDia.EffectSpawnPos.position;
                float arc = CurrencyArrival.Rise(Vector3.Distance(dia.position, end), index, true);
                dia.TweenJump(end, arc, CurrencyArrival.Duration(_coinDuration, index), Ease.OutQuad).OnComplete(() =>
                {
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
                        CurrencyArrival.Ring(true, EffectType.None);
                    }
                    if (_uiDia != null) _uiDia.StartAnime();
                });
            });
        }
    }


    public void StartScoreAnime(Vector3 endPos)
    {
        float time = 0;
        int coinCnt = 5;
        //int coinCnt = money / 1000;
        //coinCnt = coinCnt <= 5 ? 5 : _coinMaxCount < coinCnt ? _coinMaxCount : coinCnt;
        ObjectPoolManager.Instance.SpawnUIEffect(UIEffectType.Type1, endPos, Quaternion.identity);
        for (int i = 0, cnt = coinCnt; i < cnt; ++i)
        {
            int index = i;
            RectTransform score = ObjectPoolManager.Instance.SpawnUIScore(endPos, Quaternion.identity);
#if UNITY_EDITOR
            bool apVisual = CustomerPartyManualPlayBootstrap.ApProtectionRequired;
            ObjectPoolManager.ApLeaseToken apVisualLease = default;
            if (apVisual && !ObjectPoolManager.TryCaptureApVisualCurrencyLease(score, out apVisualLease))
                throw new System.InvalidOperationException("AP UI currency callback lease is unavailable.");
#endif
            Vector2 targetPos = UnityEngine.Random.insideUnitCircle * 100;
            score.TweenAnchoredPosition(score.anchoredPosition + targetPos, 0.3f, Ease.InQuad).OnComplete(() =>
            {
#if UNITY_EDITOR
                if (apVisual && !ObjectPoolManager.IsApLeaseCurrent(score, apVisualLease)) return;
#endif
                float height = 100;
                if (score.anchoredPosition.y < 0)
                    height *= -1;

                score.TweenJump(_scoreImage.transform.position, height, _coinDuration + time, _coinEase).OnComplete(() =>
                {
#if UNITY_EDITOR
                    if (apVisual)
                    {
                        if (!ObjectPoolManager.TryReturnApVisualCurrency(score, apVisualLease)) return;
                    }
                    else
#endif
                    ObjectPoolManager.Instance.DespawnUIScore(score);
#if UNITY_EDITOR
                    if (apVisual && !ObjectPoolManager.IsApLeaseOwnerActive(apVisualLease)) return;
#endif
                    _uiScore.StartAnime();
                });
                time += 0.03f;
            });
        }
    }

    private void OnDestroy()
    {
        if (_subscribedChallengeManager != null)
        {
            _subscribedChallengeManager.OnDailyChallengeUpdateHandler -= OnDailyUpdateUI;
            _subscribedChallengeManager.OnAllTimeChallengeUpdateHandler -= OnAllTimeUpdateUI;
            _subscribedChallengeManager.OnWeeklyChallengeUpdateHandler -= OnWeeklyUpdateUI;
            _subscribedChallengeManager.OnAddChallengeHandler -= OnChallengesAdded;
        }
        _subscribedChallengeManager = null;
    }



    private void OnDisable()
    {
        ++_panelVersion;
    }
}
