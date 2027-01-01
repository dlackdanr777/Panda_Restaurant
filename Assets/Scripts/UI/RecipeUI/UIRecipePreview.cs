using System;
using UnityEngine;
using UnityEngine.UI;

public class UIRecipePreview : MonoBehaviour
{
    [Header("Components")]
    [SerializeField] private UIMiniGameController _uiMiniGame;
    [SerializeField] private UITimeSkip _uiTimeSkip;
    [SerializeField] private UIRecipeSelectSlot _selectGroup;
    [SerializeField] private UIImageAndText _levelGroup;
    [SerializeField] private UIImageAndText _priceGroup;
    [SerializeField] private UIImageAndText _cookSpeedGroup;
    [SerializeField] private UIImageAndText _totalSellGroup;
    [SerializeField] private TMPro.TMP_Text _sellCountCaption;
    private string _miniGameClockId;

    private void OnEnable()
    {
        PandaLocale.Changed -= RefreshRecipeWords;
        PandaLocale.Changed += RefreshRecipeWords;
        PrepareRecipeLabels();
        RefreshRecipeWords();
    }

    private void OnDisable()
    {
        PandaLocale.Changed -= RefreshRecipeWords;
    }

    private void RefreshRecipeWords()
    {
        if (!_subscribedTimeManager || _currentData == null) return;
        if (_cookSpeedGroup && _cookSpeedGroup.gameObject.activeSelf &&
            (UserInfo.IsGiveRecipe(_currentData) || UserInfo.IsScoreValid(_currentData)))
        {
            int level = UserInfo.IsGiveRecipe(_currentData) ? UserInfo.GetRecipeLevel(_currentData) : 1;
            ShowSeconds(_currentData, level);
        }
        TimeManagerUpdateEvent();
    }

    private void ShowSeconds(FoodData data, int level)
    {
        PandaEnglish.Bind(_cookSpeedGroup.Text, "recipe:" + data.Id, "recipe.cook.seconds", "{0}\uCD08", data.GetCookingTime(level));
    }

    public static void MatchValueStyle(TMPro.TMP_Text value, TMPro.TMP_Text reference)
    {
        if (!value || !reference || value == reference) return;
        float cap = reference.enableAutoSizing ? reference.fontSizeMax : reference.fontSize;
        if (cap <= 0f) return;
        value.fontSizeMax = cap;
        value.fontSizeMin = Mathf.Min(reference.fontSizeMin, cap);
        value.enableAutoSizing = true;
        PandaUiPolish.Label(value, TMPro.TextAlignmentOptions.Center, reference.color);
    }

    private TMPro.TMP_Text ResolveSellCountCaption()
    {
        if (_sellCountCaption) return _sellCountCaption;
        if (!_totalSellGroup) return null;
        TMPro.TMP_Text found = null;
        foreach (var label in _totalSellGroup.GetComponentsInChildren<TMPro.TMP_Text>(true))
        {
            if (label == _totalSellGroup.Text) continue;
            if (!System.String.Equals((label.text ?? string.Empty).Trim(),
                "\uB204\uC801 \uD310\uB9E4\uB7C9", System.StringComparison.Ordinal)) continue;
            if (found) { found = null; break; }
            found = label;
        }
        _sellCountCaption = found;
        return found;
    }

    private void PrepareRecipeLabels()
    {
        if (_cookSpeedGroup && _priceGroup)
            MatchValueStyle(_cookSpeedGroup.Text, _priceGroup.Text);
        var label = ResolveSellCountCaption();
        if (!label || !_totalSellGroup || label == _totalSellGroup.Text) return;
        float baseline = label.enableAutoSizing ? label.fontSizeMax : label.fontSize;
        if (baseline <= 0f) return;
        label.fontSizeMin = Mathf.Min(baseline, label.enableAutoSizing ? label.fontSizeMin : baseline);
        label.fontSizeMax = Mathf.Max(baseline, 19f);
        label.enableAutoSizing = true;
        PandaUiPolish.Label(label, TMPro.TextAlignmentOptions.Center, PandaUiPolish.Ink);
    }

    [SerializeField] private UITextAndText _descriptionGroup;
    [SerializeField] private GameObject _priceTextGroup;
    [SerializeField] private GameObject _cookSpeedTextGroup;
    [SerializeField] private UIFoodType _uiFoodType;

    [Space]
    [Header("Buttons")]
    [SerializeField] private UIButtonAndText _buyButton;
    [SerializeField] private UIButtonAndText _notEnoughMoneyButton;
    [SerializeField] private UIButtonAndText _scoreButton;
    [SerializeField] private UIButtonImageText _minigameButton;
    [SerializeField] private Button _needItemButton;
    [SerializeField] private UIImageAndText _needItemImage;

    [Space]
    [Header("Sprites")]
    [SerializeField] private Image _notEnoughImage;
    [SerializeField] private Image _buyImage;
    [SerializeField] private Sprite _notEnoughMoneySprite;
    [SerializeField] private Sprite _notEnoughDiaSprite;
    [SerializeField] private Sprite _buyMoneySprite;
    [SerializeField] private Sprite _buyDiaSprite;
    [SerializeField] private Sprite _questionMarkSprite;

    private Action<FoodData> _onBuyButtonClicked;
    private FoodData _currentData;
    private TimeManager _subscribedTimeManager;
    private bool _subscribedCookCount;
    public event Action BeforeMiniGameNavigation;

    public FoodData SelectedData => _currentData;
    public RectTransform BuyButtonRect => _buyButton != null ? _buyButton.transform as RectTransform : null;
    public RectTransform MiniGameButtonRect => _minigameButton != null ? _minigameButton.transform as RectTransform : null;

    // Presentation-only: retains the current data ID without initializing gameplay.
    public void SetLocalizedPresentation(FoodData data, int level = 1)
    {
        _uiFoodType.SetFoodType(data.FoodType);
        PandaLocalizedImage.SetSprite(_buyImage, data.MoneyType == MoneyType.Gold ? _buyMoneySprite : _buyDiaSprite);
        PandaLocalizedImage.SetSprite(_notEnoughImage, data.MoneyType == MoneyType.Gold ? _notEnoughMoneySprite : _notEnoughDiaSprite);
        _selectGroup.SetLocalizedName(data);
        PandaEnglish.BindResolver(_priceGroup.Text, "recipe:" + data.Id, () => Utility.ConvertToMoney(data.GetSellPrice(level)));
        ShowSeconds(data, level);
        PandaEnglish.BindResolver(_levelGroup.Text, "recipe:" + data.Id, () => data.UpgradeEnable(level) ? "Lv." + level : "Lv.Max");
        PandaEnglish.BindResolver(_buyButton.Text, "recipe:" + data.Id, () => data.BuyPrice <= 0 ? PandaEnglish.Text("shop.free", "무료") : Utility.ConvertToMoney(data.BuyPrice));
        PandaEnglish.BindResolver(_notEnoughMoneyButton.Text, "recipe:" + data.Id, () => data.BuyPrice <= 0 ? PandaEnglish.Text("shop.free", "무료") : Utility.ConvertToMoney(data.BuyPrice));
        PandaEnglish.BindResolver(_scoreButton.Text, "recipe:" + data.Id, () => data.BuyScore.ToString());
        PandaEnglish.Bind(_descriptionGroup.Text1, "recipe.description", "shop.description", "설명");
        PandaEnglish.BindData(_descriptionGroup.Text2, "recipe", data.Id, "description", data.Description);
    }

    // Display only: availability, timers, ownership and account decisions remain in the callers.
    public static void BindStartCookingPresentation(TMPro.TMP_Text target)
    {
        PandaEnglish.Bind(target, "recipe.cook", "recipe.startCooking", "조리 시작");
    }

    public void SetHiddenStats()
    {
        PandaEnglish.Bind(_priceGroup.Text, "recipe.hidden", "", "???");
        PandaEnglish.Bind(_cookSpeedGroup.Text, "recipe.hidden", "", "???");
    }

    public void Init(Action<FoodData> onBuyButonClicked, Action<FoodData> onUpgradeButtonClicked)
    {
        _selectGroup.Init();
        PrepareRecipeLabels();
        _onBuyButtonClicked = onBuyButonClicked;
        _minigameButton.AddListener(OnMiniGameButtonClicked);
        _buyButton.AddListener(OnBuyEvent);
        _notEnoughMoneyButton.AddListener(OnBuyEvent);
        _needItemButton.onClick.AddListener(OnNeedItemButtonClicked);
        _selectGroup.OnButtonClicked(onUpgradeButtonClicked);

        UserInfo.OnAddCookCountHandler += UpdateUI;
        _subscribedCookCount = true;
        _subscribedTimeManager = TimeManager.Instance;
        _subscribedTimeManager.OnUpdateTimeHandler += TimeManagerUpdateEvent;
        _subscribedTimeManager.OnAddTimeHandler += TimeManagerAddRemoveEvent;
        _subscribedTimeManager.OnRemoveTimeHandler += TimeManagerAddRemoveEvent;
    }


    public void SetData(FoodData data)
    {
        _currentData = data;
        _miniGameClockId = null;
        _selectGroup.SetData(data);
        _buyButton.gameObject.SetActive(false);
        _scoreButton.gameObject.SetActive(false);
        _notEnoughMoneyButton.gameObject.SetActive(false);
        _minigameButton.gameObject.SetActive(false);
        _needItemImage.gameObject.SetActive(false);
        _levelGroup.gameObject.SetActive(false);
        _totalSellGroup.gameObject.SetActive(false);

        if (data == null)
        {
            _priceGroup.gameObject.SetActive(false);
            _cookSpeedGroup.gameObject.SetActive(false);
            _descriptionGroup.gameObject.SetActive(false);
            _priceTextGroup.gameObject.SetActive(false);
            _cookSpeedTextGroup.gameObject.SetActive(false);
            _uiFoodType.gameObject.SetActive(false);
            PandaEnglish.Bind(_descriptionGroup.Text1, "recipe.empty", "", string.Empty);
            PandaEnglish.Bind(_descriptionGroup.Text2, "recipe.empty", "", string.Empty);
            _selectGroup.ImageColor = new Color(1, 1, 1, 0);
            _selectGroup.SetText(string.Empty);
            return;
        }
        else
        {
            _priceGroup.gameObject.SetActive(true);
            _cookSpeedGroup.gameObject.SetActive(true);
            _descriptionGroup.gameObject.SetActive(true);
            _priceTextGroup.gameObject.SetActive(true);
            _cookSpeedTextGroup.gameObject.SetActive(true);
            _uiFoodType.gameObject.SetActive(true);
            _selectGroup.ImageColor = Color.white;
        }
        int level = UserInfo.IsGiveRecipe(data) ? UserInfo.GetRecipeLevel(data) : 1;

        _selectGroup.SetSprite(data.ThumbnailSprite);
        SetLocalizedPresentation(data, level);

        if (UserInfo.IsGiveRecipe(data))
        {
            _levelGroup.gameObject.SetActive(true);
            _totalSellGroup.gameObject.SetActive(true);
            _totalSellGroup.SetText(UserInfo.GetCookCount(data).ToString());
            _selectGroup.ImageColor = Utility.GetColor(ColorType.Give);
            _levelGroup.SetText(data.UpgradeEnable(level) ? "Lv." + level : "Lv.Max");
        }
        else
        {
            if (!UserInfo.IsScoreValid(data))
            {
                _selectGroup.ImageColor = Utility.GetColor(ColorType.None);
                _selectGroup.SetSprite(_questionMarkSprite);
                _scoreButton.gameObject.SetActive(true);
                _scoreButton.SetText(data.BuyScore.ToString());
                SetHiddenStats();
                return;
            }

            _selectGroup.ImageColor = Utility.GetColor(ColorType.NoGive);
            if (!string.IsNullOrWhiteSpace(data.NeedItem))
            {
                GachaItemData gachaItemData = ItemManager.Instance.GetGachaItemData(data.NeedItem);
                if (gachaItemData == null)
                    throw new Exception("필요 아이템이 존재하나 데이터베이스 상에 존재하지 않습니다: " + data.NeedItem);

                if (!UserInfo.IsGiveGachaItem(gachaItemData))
                {
                    _needItemImage.gameObject.SetActive(true);
                    _needItemImage.SetSprite(gachaItemData.Sprite);
                    PandaEnglish.BindData(_needItemImage.Text, "item", gachaItemData.Id, "name", gachaItemData.Name);
                    return;
                }
                _miniGameClockId = data.Id + "_MiniGame";
                _minigameButton.gameObject.SetActive(true);
                _minigameButton.SetImage(gachaItemData.Sprite);
                RenderClock(TimeManager.Instance.GetTime(_miniGameClockId));
                return;
            }

            else
            {
                _selectGroup.ImageColor = Utility.GetColor(ColorType.NoGive);
                MoneyType moneyType = data.MoneyType;
                int price = data.BuyPrice;

                if (moneyType == MoneyType.Gold && !UserInfo.IsMoneyValid(price))
                {
                    _notEnoughMoneyButton.gameObject.SetActive(true);
                    _notEnoughImage.sprite = _notEnoughMoneySprite;
                    PandaEnglish.BindResolver(_notEnoughMoneyButton.Text, "recipe:" + data.Id, () => data.BuyPrice <= 0 ? PandaEnglish.Text("shop.free", "무료") : Utility.ConvertToMoney(data.BuyPrice));
                    return;
                }

                else if (moneyType == MoneyType.Dia && !UserInfo.IsDiaValid(price))
                {
                    _notEnoughMoneyButton.gameObject.SetActive(true);
                    _notEnoughImage.sprite = _notEnoughDiaSprite;
                    PandaEnglish.BindResolver(_notEnoughMoneyButton.Text, "recipe:" + data.Id, () => data.BuyPrice <= 0 ? PandaEnglish.Text("shop.free", "무료") : Utility.ConvertToMoney(data.BuyPrice));
                    return;
                }


                _buyButton.gameObject.SetActive(true);
                PandaEnglish.BindResolver(_buyButton.Text, "recipe:" + data.Id, () => data.BuyPrice <= 0 ? PandaEnglish.Text("shop.free", "무료") : Utility.ConvertToMoney(data.BuyPrice));
                _buyImage.sprite = moneyType == MoneyType.Gold ? _buyMoneySprite : _buyDiaSprite;
            }
        }
    }




    public void UpdateUI()
    {
        SetData(_currentData);
    }

    public void UpdatePurchaseAvailability()
    {
        if (_currentData == null ||
            UserInfo.IsGiveRecipe(_currentData) ||
            !UserInfo.IsScoreValid(_currentData) ||
            !string.IsNullOrWhiteSpace(_currentData.NeedItem))
        {
            return;
        }

        _buyButton.gameObject.SetActive(false);
        _notEnoughMoneyButton.gameObject.SetActive(false);

        string priceText = _currentData.BuyPrice <= 0
            ? "무료"
            : Utility.ConvertToMoney(_currentData.BuyPrice);

        if (_currentData.MoneyType == MoneyType.Gold && !UserInfo.IsMoneyValid(_currentData.BuyPrice))
        {
            _notEnoughMoneyButton.gameObject.SetActive(true);
            _notEnoughImage.sprite = _notEnoughMoneySprite;
            PandaEnglish.BindResolver(_notEnoughMoneyButton.Text, "recipe:" + _currentData.Id, () => _currentData.BuyPrice <= 0 ? PandaEnglish.Text("shop.free", "무료") : Utility.ConvertToMoney(_currentData.BuyPrice));
            return;
        }

        if (_currentData.MoneyType == MoneyType.Dia && !UserInfo.IsDiaValid(_currentData.BuyPrice))
        {
            _notEnoughMoneyButton.gameObject.SetActive(true);
            _notEnoughImage.sprite = _notEnoughDiaSprite;
            PandaEnglish.BindResolver(_notEnoughMoneyButton.Text, "recipe:" + _currentData.Id, () => _currentData.BuyPrice <= 0 ? PandaEnglish.Text("shop.free", "무료") : Utility.ConvertToMoney(_currentData.BuyPrice));
            return;
        }

        _buyButton.gameObject.SetActive(true);
        PandaEnglish.BindResolver(_buyButton.Text, "recipe:" + _currentData.Id, () => _currentData.BuyPrice <= 0 ? PandaEnglish.Text("shop.free", "무료") : Utility.ConvertToMoney(_currentData.BuyPrice));
        _buyImage.sprite = _currentData.MoneyType == MoneyType.Gold
            ? _buyMoneySprite
            : _buyDiaSprite;
    }


    private void OnBuyEvent()
    {
        if (_currentData == null)
        {
            DebugLog.LogError("현재 음식 데이터가 없습니다.");
            return;
        }

        _onBuyButtonClicked?.Invoke(_currentData);
    }


    private void OnMiniGameButtonClicked()
    {
        DebugLog.Log("미니게임 버튼 클릭");
        if(_currentData == null)
        {
            DebugLog.LogError("현재 음식 데이터가 없습니다.");
            return;
        }

        int waitTime = TimeManager.Instance.GetTime(_currentData.Id + "_MiniGame");
        // The mini-game has its own navigation, so the shop can remain visible
        // underneath it. Clear presentation-only hints before either view opens.
        NotifyBeforeMiniGameNavigation();
        if (0 < waitTime)
        {
            _uiTimeSkip.ShowTimeSkipUI(_currentData.Id + "_MiniGame");
        }
        else
        {
            _uiMiniGame.StartMiniGame1(_currentData);
        }
    }

    private void NotifyBeforeMiniGameNavigation()
    {
        var handlers = BeforeMiniGameNavigation;
        if (handlers == null) return;
        foreach (Action handler in handlers.GetInvocationList())
        {
            try { handler(); }
            catch (Exception exception)
            {
                // An optional hint must never prevent the player's native input.
                Debug.LogWarning("[UIRecipePreview] Recipe hint cleanup failed: " + exception.GetType().Name);
            }
        }
    }


    private void OnNeedItemButtonClicked()
    {
        if(_currentData == null)
        {
            DebugLog.LogError("현재 음식 데이터가 없습니다.");
            return;
        }

        GachaItemData itemData = ItemManager.Instance.GetGachaItemData(_currentData.NeedItem);
        if(itemData == null)
        {
            DebugLog.LogError("이 음식은 요구 아이템이 없습니다.");
            return;
        }

        PopupManager.Instance.ShowDisplayText(() => PandaEnglish.Format("recipe.needItem", "캡슐 뽑기를 통해\n<color={0}>{1}</color> 아이템이 필요합니다.", Utility.ColorToHex(Utility.GetColor(ColorType.Positive)), PandaEnglish.DataText("item", itemData.Id, "name", itemData.Name)));
    }

    private void RenderClock(int seconds)
    {
        if (seconds > 0)
            PandaEnglish.Bind(_minigameButton.Text, "recipe.wait", "", Utility.SecondsToTimeString(seconds));
        else
            BindStartCookingPresentation(_minigameButton.Text);
    }

    private void TimeManagerUpdateEvent()
    {
        if (_miniGameClockId == null || !_subscribedTimeManager || !_minigameButton ||
            !_minigameButton.gameObject.activeInHierarchy || _currentData == null) return;
        RenderClock(_subscribedTimeManager.GetTime(_miniGameClockId));
    }

    public static bool IsSelectedRecipeClock(string selected, string incoming)
        => !string.IsNullOrEmpty(selected)
            && string.Equals(selected, incoming, System.StringComparison.Ordinal);

    private void TimeManagerAddRemoveEvent(string id)
    {
        if (IsSelectedRecipeClock(_miniGameClockId, id)) TimeManagerUpdateEvent();
    }

    private void OnDestroy()
    {
        if (_subscribedCookCount) UserInfo.OnAddCookCountHandler -= UpdateUI;
        _subscribedCookCount = false;
        if (_subscribedTimeManager != null)
        {
            _subscribedTimeManager.OnUpdateTimeHandler -= TimeManagerUpdateEvent;
            _subscribedTimeManager.OnAddTimeHandler -= TimeManagerAddRemoveEvent;
            _subscribedTimeManager.OnRemoveTimeHandler -= TimeManagerAddRemoveEvent;
        }
        _subscribedTimeManager = null;
    }
}
