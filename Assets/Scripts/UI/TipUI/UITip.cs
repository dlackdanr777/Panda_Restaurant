using Muks.MobileUI;
using Muks.Tween;
using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UITip : MobileUIView
{

    [Header("Components")]
    [SerializeField] private CanvasGroup _canvasGroup;
    [SerializeField] private Button _collectTipButton;
    [SerializeField] private WatchAdButton _adButton;
    [SerializeField] private TextMeshProUGUI _tipText;
    [SerializeField] private UIMoney _uiMoney;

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
    [SerializeField] private RectTransform _coinPos;
    [SerializeField] private RectTransform _dontTouchArea;
    [SerializeField] private Transform _coinTargetPos;
    [SerializeField] private float _coinDuration;
    [SerializeField] private Ease _coinEase;

    [Space]
    [Header("Audios")]
    [SerializeField] private AudioClip _collectTipSound;


    private Coroutine _moneyAnimeRoutine;
    private int _currentTip;

    public override void Init()
    {
        _dontTouchArea.SetAsLastSibling();

        _collectTipButton.onClick.AddListener(OnCollectTipButtonClicked);
        _adButton.OnAdRewarded += OnAdvertisingButtonClicked;
        UserInfo.OnChangeTipHandler += OnChangeMoneyEvent;

        int tip = UserInfo.GetTip(UserInfo.CurrentStage);
        _tipText.text = Utility.ConvertToMoney(tip);
        _currentTip = tip;

        gameObject.SetActive(false);
    }

    public override void Show()
    {
        VisibleState = VisibleState.Appearing;
        gameObject.SetActive(true);
        _dontTouchArea.gameObject.SetActive(false);
        _canvasGroup.blocksRaycasts = false;

        int tip = UserInfo.GetTip(UserInfo.CurrentStage);
        _tipText.text = Utility.ConvertToMoney(tip);
        _currentTip = tip;

        _animeUI.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);
        if(tip <= 0)
        {
            _adButton.gameObject.SetActive(false);
            _collectTipButton.interactable = false;
        }
        else
        {
            _adButton.gameObject.SetActive(true);
            _collectTipButton.interactable = true;
        }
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
        _canvasGroup.blocksRaycasts = false;
        _animeUI.transform.localScale = new Vector3(1f, 1f, 1f);

        TweenData tween = _animeUI.TweenScale(new Vector3(0.3f, 0.3f, 0.3f), _hideDuration, _hideTweenMode);
        tween.OnComplete(() =>
        {
            VisibleState = VisibleState.Disappeared;
            gameObject.SetActive(false);
        });
    }


    private void OnCollectTipButtonClicked()
    {
        if (UserInfo.GetTip(UserInfo.CurrentStage) <= 0)
        {
            PopupManager.Instance.ShowDisplayText("È¹µæ °¡´ÉÇÑ ÆÁÀÌ ¾ø½À´Ï´Ù.");
            return;
        }

        GiveTipAnime(false);
    }

    private void OnAdvertisingButtonClicked()
    {
        if (UserInfo.GetTip(UserInfo.CurrentStage) <= 0)
        {
            PopupManager.Instance.ShowDisplayText("È¹µæ °¡´ÉÇÑ ÆÁÀÌ ¾ø½À´Ï´Ù.");
            return;
        }

        UserInfo.AddDoubleTipCounterAdCount();
        GiveTipAnime(true);
    }

    private void GiveTipAnime(bool isAds)
    {
        _dontTouchArea.gameObject.SetActive(true);

        _uiNav.Pop("UITip");
        Tween.Wait(_hideDuration, () =>
        {
            bool rang = false;
            int tip = isAds ? UserInfo.GetTip(UserInfo.CurrentStage) * 2 : UserInfo.GetTip(UserInfo.CurrentStage);
            int coinCnt = tip / 500;
            coinCnt = coinCnt <= 10 ? 10 : _coinMaxCount < coinCnt ? _coinMaxCount : coinCnt;
            UserInfo.TipCollection(UserInfo.CurrentStage, isAds);
            ObjectPoolManager.Instance.SpawnUIEffect(UIEffectType.Type1, _coinPos.transform.position, Quaternion.identity);
            for (int i = 0, cnt = coinCnt; i < cnt; ++i)
            {
                int index = i;
                RectTransform coin = ObjectPoolManager.Instance.SpawnUICoin(_coinPos.transform.position, Quaternion.identity);
#if UNITY_EDITOR
                bool apVisual = CustomerPartyManualPlayBootstrap.ApProtectionRequired;
                ObjectPoolManager.ApLeaseToken apVisualLease = default;
                if (apVisual && !ObjectPoolManager.TryCaptureApVisualCurrencyLease(coin, out apVisualLease))
                    throw new System.InvalidOperationException("AP UI currency callback lease is unavailable.");
#endif
                Vector2 coinPos = UnityEngine.Random.insideUnitCircle * 300;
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
                            CurrencyArrival.Ring(false, EffectType.None, _collectTipSound);
                        }
                        if (_uiMoney != null) _uiMoney.StartAnime();
#if UNITY_EDITOR
                        if (apVisual && !ObjectPoolManager.IsApLeaseOwnerActive(apVisualLease)) return;
#endif
                        if (index == cnt - 1)
                        {
                            _dontTouchArea.gameObject.SetActive(false);
                        }
                    });
                });
            }
        });
    }


    private void OnChangeMoneyEvent()
    {
        if (VisibleState == VisibleState.Disappeared || VisibleState == VisibleState.Disappearing)
        {
            _currentTip = UserInfo.GetTip(UserInfo.CurrentStage);
            return;
        }

        int addMoney = UserInfo.GetTip(UserInfo.CurrentStage) - _currentTip;

        if (addMoney == 0)
            return;

        _currentTip = UserInfo.GetTip(UserInfo.CurrentStage);

        if (_currentTip <= 0)
        {
            _adButton.gameObject.SetActive(false);
            _collectTipButton.interactable = false;
        }
        else
        {
            _adButton.gameObject.SetActive(true);
            _collectTipButton.interactable = true;
        }

        if (_moneyAnimeRoutine != null)
            StopCoroutine(_moneyAnimeRoutine);

        _moneyAnimeRoutine = StartCoroutine(AddMoneyAnime(addMoney));
    }

    private IEnumerator AddMoneyAnime(int addMoney)
    {
        int startMoney = UserInfo.GetTip(UserInfo.CurrentStage) - addMoney;
        int targetMoney = UserInfo.GetTip(UserInfo.CurrentStage);
        float time = 0;

        while (time < 1)
        {
            _tipText.SetText(Utility.ConvertToMoney(Mathf.FloorToInt(Mathf.Lerp(startMoney, targetMoney, time))));
            time += 0.02f * 2.5f;
            yield return YieldCache.WaitForSeconds(0.02f);
        }
        _tipText.SetText(Utility.ConvertToMoney(UserInfo.GetTip(UserInfo.CurrentStage)));
    }
}
