using UnityEngine;
using Muks.RecyclableScrollView;
using TMPro;
using UnityEngine.UI;
using UnityEngine.Events;
using System;

public class UIChallengeTabSlot : RecyclableScrollSlot<ChallengeData>
{
    [Header("Progress")]
    [SerializeField, Range(1f, 1.22f)] private float _readabilityGain = 1.14f;
    [SerializeField] private Color _countInk = new Color32(62, 37, 20, 255);
    private Vector2 _lastCountBox;
    private TMP_FontAsset _lastCountFont;
    private float _countBase;
    private bool _highlighted;
    [SerializeField, Range(1f, 1.30f)] private float _barHeightGain = 1.16f;
    [SerializeField] private RectTransform _progressTrack;
    private bool _trackPrepared;

    private void PrepareTrack()
    {
        if (_trackPrepared || !_percentBar || !_countText) return;
        _trackPrepared = true;
        if (_countText.enableAutoSizing)
        {
            float originalCountMax = _countText.fontSizeMax;
            _countText.fontSizeMax = originalCountMax * Mathf.Clamp(_readabilityGain, 1, 1.22f);
        }
        var track = _progressTrack ? _progressTrack : _percentBar.rectTransform.parent as RectTransform;
        if (!track || track == transform || !track.IsChildOf(transform) ||
            !_countText.transform.IsChildOf(track) || !_percentBar.transform.IsChildOf(track) ||
            _descriptionText.transform.IsChildOf(track) || _rewardText.transform.IsChildOf(track) ||
            track.anchorMin.y != track.anchorMax.y || track.GetComponent<ContentSizeFitter>() ||
            track.GetComponent<LayoutGroup>() || track.rect.height <= 0 ||
            track.rect.height > ((RectTransform)transform).rect.height * .32f) return;
        track.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, track.rect.height * _barHeightGain);
    }


    [Header("Components")]
    [SerializeField] private Button _shortCutButton;
    [SerializeField] private Button _doneButton;
    [SerializeField] private Button _clearButton;
    [SerializeField] private TextMeshProUGUI _descriptionText;
    [SerializeField] private Image _layoutImage;
    [SerializeField] private Image _percentBar;
    [SerializeField] private Image _moneyImage;
    [SerializeField] private Image _diaImage;
    [SerializeField] private Image _scoreImage;
    [SerializeField] private TextMeshProUGUI _rewardText;
    [SerializeField] private TextMeshProUGUI _countText;
    [SerializeField] private GameObject _andImage;
    [SerializeField] private UITextAndText _scoreTextGroup;

    [Space]
    [Header("Option")]
    [SerializeField] private Color _progressColor;
    [SerializeField] private Color _doneColor;

    private ChallengeData _data;
    private ChallengeData _fixedData;
    private string _fixedDescription;
    private long _fixedRewardMoney;
    private long _fixedRewardScore;
    private MoneyType _fixedMoneyType;
    public ChallengeData Data => _data;


    private UIChallenge _uiChallenge;

    public override void Init()
    {
        PandaUiPolish.Press(_shortCutButton);
        PandaUiPolish.Press(_doneButton);
        _shortCutButton.onClick.RemoveListener(OnShortcutButtonClicked);
        _doneButton.onClick.RemoveListener(OnDoneButtonClicked);
        _shortCutButton.onClick.AddListener(OnShortcutButtonClicked);
        _doneButton.onClick.AddListener(OnDoneButtonClicked);

    }

    public void SetUIChellenge(UIChallenge uiChallenge)
    {
        _uiChallenge = uiChallenge;
    }

    public override void UpdateSlot(ChallengeData data)
    {
        ClearHighlight();
        if (data == null)
        {
            _data = null;
            gameObject.SetActive(false);
            return;
        }

        _data = data;
        gameObject.SetActive(true);
        if (!IsFixedDisplayCurrent(data))
            BindFixedDisplay(data);

        _percentBar.fillAmount = ChallengeManager.Instance.GetChallengePercent(data);
        ShowCount(data);
        if (UserInfo.GetIsClearChallenge(_data.Id))
            {
                _clearButton.gameObject.SetActive(true);
                _doneButton.gameObject.SetActive(false);
                _shortCutButton.gameObject.SetActive(false);
                _layoutImage.color = new Color(0.8f, 0.8f, 0.8f, 1);
                _percentBar.fillAmount = 1;
                _percentBar.color = _doneColor;
                return;
            }
            else if (UserInfo.GetIsDoneChallenge(_data.Id))
            {
                _doneButton.gameObject.SetActive(true);
                _shortCutButton.gameObject.SetActive(false);
                _clearButton.gameObject.SetActive(false);
                _layoutImage.color = Color.white;
                _percentBar.fillAmount = 1;
                _percentBar.color = _doneColor;
                return;
            }
            else
            {
                _shortCutButton.gameObject.SetActive(true);
                _doneButton.gameObject.SetActive(false);
                _clearButton.gameObject.SetActive(false);
                _layoutImage.color = Color.white;
                _percentBar.color = _progressColor;
                return;
            }
    }


    // Id, description, reward and score never change for a data object, so they are rebuilt only when the slot
    // is bound to a different challenge (or its fixed values differ); progress and state are refreshed every time.
    private bool IsFixedDisplayCurrent(ChallengeData data)
    {
        return ReferenceEquals(_fixedData, data)
            && _fixedMoneyType == data.MoneyType
            && _fixedRewardMoney == data.RewardMoney
            && _fixedRewardScore == data.RewardScore
            && string.Equals(_fixedDescription, data.Description, StringComparison.Ordinal)
            && string.Equals(_descriptionText.text, _fixedDescription, StringComparison.Ordinal);
    }

    private void BindFixedDisplay(ChallengeData data)
    {
        _fixedData = data;
        _fixedMoneyType = data.MoneyType;
        _fixedRewardMoney = data.RewardMoney;
        _fixedRewardScore = data.RewardScore;
        _fixedDescription = data.Description;

        if (data.MoneyType == MoneyType.Gold)
        {
            _moneyImage.gameObject.SetActive(true);
            _diaImage.gameObject.SetActive(false);
        }
        else if (data.MoneyType == MoneyType.Dia)
        {
            _diaImage.gameObject.SetActive(true);
            _moneyImage.gameObject.SetActive(false);
        }

        SetLocalizedDescription(data);
        _rewardText.text = Utility.ConvertToMoney(data.RewardMoney);

        if (data.RewardScore <= 0)
        {
            _scoreTextGroup.gameObject.SetActive(false);
            _andImage.SetActive(false);
        }
        else
        {
            _scoreTextGroup.gameObject.SetActive(true);
            _andImage.SetActive(true);
            _scoreTextGroup.SetText1(Utility.ConvertToMoney(data.RewardScore));
        }
    }

    public void SetLocalizedDescription(ChallengeData data)
    {
        if (data == null) { PandaEnglish.Clear(_descriptionText); return; }
        PandaEnglish.BindResolver(_descriptionText, "challenge:" + data.Id, () => PandaEnglish.ChallengeText(data));
    }

    public void UpdatePercent(ChallengeType type)
    {
        if (_data == null)
            return;

        if (type != _data.Type)
            return;

        if (_clearButton.gameObject.activeSelf || _doneButton.gameObject.activeSelf)
            return;

        float before = _percentBar.fillAmount;
        _percentBar.fillAmount = ChallengeManager.Instance.GetChallengePercent(_data);
        ShowCount(_data);
        if (_percentBar.fillAmount > before && isActiveAndEnabled && _percentBar.isActiveAndEnabled)
        {
            _highlighted = true;
            _percentBar.CrossFadeColor(new Color(1f, .82f, .48f), 0f, true, false);
            _percentBar.CrossFadeColor(Color.white, .21f, true, false);
        }
    }

    private void ClearHighlight()
    {
        if (!_highlighted || !_percentBar) return;
        _highlighted = false;
        _percentBar.CrossFadeColor(Color.white, 0f, true, false);
    }

    private void ShowCount(ChallengeData data)
    {
        PrepareTrack();
        if (_countBase <= 0f) _countBase = _countText.fontSize;
        PandaUiPolish.Label(_countText, TextAlignmentOptions.Center, _countInk);
        string next = ChallengeManager.Instance.GetChallengeCountStr(data);
        if (string.Equals(_countText.text, next, StringComparison.Ordinal) &&
            _lastCountBox == _countText.rectTransform.rect.size && _lastCountFont == _countText.font) return;
        _countText.SetText(next);
        _lastCountBox = _countText.rectTransform.rect.size;
        _lastCountFont = _countText.font;
        PandaUiPolish.FitCount(_countText, _countBase, _readabilityGain);
    }


    private bool _grantingReward;

    private void OnDoneButtonClicked()
    {
        if (_grantingReward) return;
        _grantingReward = true;
        try { GrantReward(); }
        finally { _grantingReward = false; }
    }

    private void GrantReward()
    {
        if (_data == null)
        {
            DebugLog.Log("도전과제 데이터가 슬롯에 없습니다.");
            return;
        }

        if (_uiChallenge == null)
        {
            DebugLog.LogError("UIChallenge 참조가 없습니다. SetUIChellenge()를 확인해주세요.");
            return;
        }

        if (_data.RewardScore != 0 && !UserInfo.CanAddScore(_data.RewardScore))
        {
            Debug.LogError("도전과제 평점 보상이 허용 범위를 벗어났습니다.");
            return;
        }
        if(_data.MoneyType == MoneyType.Gold)
        {
            if (!UserInfo.TryGrantCurrency(MoneyType.Gold, _data.RewardMoney)) return;
            _uiChallenge.StartCoinAnime(_data.RewardMoney, _moneyImage.transform.position);
        }

        else if(_data.MoneyType == MoneyType.Dia)
        {
            if (!UserInfo.TryGrantCurrency(MoneyType.Dia, _data.RewardMoney)) return;
            _uiChallenge.StartDiaAnime(_data.RewardMoney, _diaImage.transform.position);
        }

        if (0 < _data.RewardScore)
        {
            UserInfo.AddScore((int)_data.RewardScore);
            _uiChallenge.StartScoreAnime(_scoreImage.transform.position);
        }
        UserInfo.ClearChallenge(_data);
    }


    private void OnShortcutButtonClicked()
    {
        if (_data == null)
        {
            DebugLog.Log("도전과제 데이터가 슬롯에 없습니다.");
            return;
        }

        if (_data.ShortcutAction.Item == null)
        {
            DebugLog.Log("바로가기 메서드 정보가 없습니다.");
            return;
        }

        _data.ShortcutAction.Item?.Invoke();
    }
}
