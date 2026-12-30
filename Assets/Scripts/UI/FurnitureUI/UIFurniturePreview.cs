using System;
using UnityEngine;
using UnityEngine.UI;

public class UIFurniturePreview : MonoBehaviour
{
    [Header("Components")]
    [SerializeField] private UIImageAndText _selectGroup;
    [SerializeField] private UIImageAndText _scoreGroup;
    [SerializeField] private UIImageAndText _tipPerMinuteGroup;
    [SerializeField] private UIImageAndImage _scoreSignGroup;
    [SerializeField] private UIImageAndImage _effectSignGroup;
    [SerializeField] private UITextAndText _setGroup;
    [SerializeField] private GameObject _effetGroup;
    [SerializeField] private UIImageAndText _unlockGroup;
    [SerializeField] private UIFoodType _uiFoodType;

    [Space]
    [Header("Buttons")]
    [SerializeField] private UI3LayerButton _usingButton;
    [SerializeField] private UIButtonAndText _buyButton;
    [SerializeField] private UIButtonAndText _notEnoughMoneyButton;
    [SerializeField] private UIButtonAndText _scoreButton;
    [SerializeField] private UIButtonAndText _equipButton;

    [Space]
    [Header("Sprites")]
    [SerializeField] private Image _notEnoughImage;
    [SerializeField] private Image _buyImage;
    [SerializeField] private Sprite _notEnoughMoneySprite;
    [SerializeField] private Sprite _notEnoughDiaSprite;
    [SerializeField] private Sprite _buyMoneySprite;
    [SerializeField] private Sprite _buyDiaSprite;
    [SerializeField] private Sprite _questionMarkSprite;

    private Action<FurnitureData> _onBuyButtonClicked;
    private Action<ERestaurantFloorType, FurnitureData> _onEquipButtonClicked;
    private FurnitureData _currentData;
    private ERestaurantFloorType _currentType;

    // Presentation-only: safe for language refresh and isolated layout inspection.
    public void SetLocalizedPresentation(FurnitureData data)
    {
        _uiFoodType.SetFoodType(data.FoodType);
        PandaLocalizedImage.SetSprite(_buyImage, data.MoneyType == MoneyType.Gold ? _buyMoneySprite : _buyDiaSprite);
        PandaLocalizedImage.SetSprite(_notEnoughImage, data.MoneyType == MoneyType.Gold ? _notEnoughMoneySprite : _notEnoughDiaSprite);
        PandaEnglish.BindData(_selectGroup.Text, "furniture", data.Id, "name", data.Name);
        PandaEnglish.BindResolver(_buyButton.Text, "furniture:" + data.Id, () => data.BuyPrice <= 0 ? PandaEnglish.Text("shop.free", "무료") : Utility.ConvertToMoney(data.BuyPrice));
        PandaEnglish.BindResolver(_notEnoughMoneyButton.Text, "furniture:" + data.Id, () => data.BuyPrice <= 0 ? PandaEnglish.Text("shop.free", "무료") : Utility.ConvertToMoney(data.BuyPrice));
        PandaEnglish.BindResolver(_scoreButton.Text, "furniture:" + data.Id, () => data.BuyScore.ToString());
        PandaEnglish.Bind(_scoreGroup.Text, "furniture:" + data.Id, "shop.ratingBonus", "<color={0}>{1}</color> 점 증가", Utility.ColorToHex(Utility.GetColor(ColorType.Positive)), data.AddScore);

        PandaEnglish.BindResolver(_setGroup.Text1, "furniture:" + data.Id, () => Utility.FoodTypeStringConverter(data.FoodType));
        PandaEnglish.BindResolver(_setGroup.Text2, "furniture:" + data.Id, () => Utility.GetFurnitureFoodTypeSetEffectDescription(data.FoodType));

        string effectText = Utility.GetEquipEffectDescription(data.EquipEffectType, data.EffectValue);
        PandaEnglish.BindResolver(_tipPerMinuteGroup.Text, "furniture:" + data.Id, () => Utility.GetEquipEffectDescription(data.EquipEffectType, data.EffectValue));
    }

    public FurnitureData SelectedData => _currentData;
    public RectTransform BuyButtonRect => _buyButton != null ? _buyButton.transform as RectTransform : null;
    public RectTransform EquipButtonRect => _equipButton != null ? _equipButton.transform as RectTransform : null;
    public RectTransform ScoreButtonRect => _scoreButton != null ? _scoreButton.transform as RectTransform : null;


#if UNITY_EDITOR
    private object _editorOwner;
    private Func<bool> _editorCurrent;
    private StageInfo _editorStage;
    private UserInfo.EditorOwnedGoldState _editorGold;
    private Func<int> _editorScore;
    private bool _editorListenersAdded;
    public void BindEditorOwnedShopUi(object owner, Func<bool> current, StageInfo stage,
        UserInfo.EditorOwnedGoldState gold, Func<int> score)
    {
        if (owner == null || current == null || !current() || stage == null || gold == null || score == null
            || _editorOwner != null || gameObject.activeInHierarchy || _currentData != null
            || _onBuyButtonClicked != null || _onEquipButtonClicked != null)
            throw new InvalidOperationException("Fresh inactive owned furniture preview required before first dependency access.");
        _editorOwner = owner; _editorCurrent = current; _editorStage = stage; _editorGold = gold; _editorScore = score;
    }
    private void RequireEditorUi()
    {
        if (_editorCurrent == null || !_editorCurrent())
            throw new InvalidOperationException("Furniture preview owner ended; no global fallback.");
    }
    public void CloseEditorOwnedShopUi(object owner)
    {
        if (!ReferenceEquals(owner, _editorOwner)) throw new InvalidOperationException("Different furniture preview owner.");
        if (_editorListenersAdded)
        {
            _buyButton.RemoveListener(OnBuyButtonClicked);
            _notEnoughMoneyButton.RemoveListener(OnBuyButtonClicked);
            _equipButton.RemoveListener(OnEquipButtonClicked);
            _usingButton.GetComponent<Button>().onClick.RemoveListener(OnUsingButtonClicked);
        }
        _editorListenersAdded = false; _onBuyButtonClicked = null; _onEquipButtonClicked = null;
        _editorCurrent = () => false; _editorStage = null; _editorGold = null; _editorScore = null;
        _currentData = null;
    }
#endif
    private FurnitureData PreviewEquipped(ERestaurantFloorType floor, FurnitureType type)
    {
#if UNITY_EDITOR
        if (_editorOwner != null) { RequireEditorUi(); return _editorStage.GetEquipFurniture(floor, type); }
#endif
        return UserInfo.GetEquipFurniture(UserInfo.CurrentStage, floor, type);
    }
    private bool PreviewOwned(FurnitureData data)
    {
#if UNITY_EDITOR
        if (_editorOwner != null) { RequireEditorUi(); return _editorStage.IsGiveFurniture(data.Id); }
#endif
        return UserInfo.IsGiveFurniture(UserInfo.CurrentStage, data);
    }
    private ERestaurantFloorType PreviewEquippedFloor(FurnitureData data)
    {
#if UNITY_EDITOR
        if (_editorOwner != null) { RequireEditorUi(); return _editorStage.GetEquipFurnitureFloorType(data); }
#endif
        return UserInfo.GetEquipFurnitureFloorType(UserInfo.CurrentStage, data);
    }
    private bool PreviewScoreValid(FurnitureData data)
    {
#if UNITY_EDITOR
        if (_editorOwner != null) { RequireEditorUi(); return UserInfo.IsScoreValid(data, _editorScore()); }
#endif
        return UserInfo.IsScoreValid(data);
    }
    private bool PreviewGoldValid(FurnitureData data)
    {
#if UNITY_EDITOR
        if (_editorOwner != null) { RequireEditorUi(); return UserInfo.IsMoneyValid(data, _editorGold.Money); }
#endif
        return UserInfo.IsMoneyValid(data.BuyPrice);
    }

    public void Init(Action<ERestaurantFloorType, FurnitureData> onEquipButtonClicked, Action<FurnitureData> onBuyButtonClicked)
    {
#if UNITY_EDITOR
        if (_editorOwner != null)
        {
            RequireEditorUi();
            if (_editorListenersAdded) throw new InvalidOperationException("Owned preview listeners already initialized.");
            if (_usingButton.GetComponent<Button>() == null)
                throw new InvalidOperationException("The authored using button must expose its local Button for listener cleanup.");
            _editorListenersAdded = true;
        }
#endif
        _onEquipButtonClicked = onEquipButtonClicked;
        _onBuyButtonClicked = onBuyButtonClicked;

        _buyButton.AddListener(OnBuyButtonClicked);
        _usingButton.AddListener(OnUsingButtonClicked);
        _notEnoughMoneyButton.AddListener(OnBuyButtonClicked);
        _equipButton.AddListener(OnEquipButtonClicked);
    }


    public void SetData(ERestaurantFloorType type, FurnitureData data)
    {
#if UNITY_EDITOR
        if (_editorOwner != null)
        {
            RequireEditorUi();
            if (data != null && (data.Id != "TABLE01_01" || data.MoneyType != MoneyType.Gold
                || data.UnlockData == null || data.UnlockData.UnlockType != UnlockConditionType.None))
                throw new InvalidOperationException("Owned preview is restricted to the selected Gold/None-unlock table.");
        }
#endif
        _currentData = data;
        _currentType = type;
        _usingButton.gameObject.SetActive(false);
        _equipButton.gameObject.SetActive(false);
        _buyButton.gameObject.SetActive(false);
        _notEnoughMoneyButton.gameObject.SetActive(false);
        _scoreButton.gameObject.SetActive(false);
        _unlockGroup.gameObject.SetActive(false);

        if (data == null)
        {
            _scoreGroup.gameObject.SetActive(false);
            _setGroup.gameObject.SetActive(false);
            _effetGroup.gameObject.SetActive(false);
            _tipPerMinuteGroup.gameObject.SetActive(false);
            _uiFoodType.gameObject.SetActive(false);
            _selectGroup.ImageColor = new Color(1, 1, 1, 0);
            PandaEnglish.Bind(_selectGroup.Text, "shop.empty", "", string.Empty);
            return;
        }
        else
        {
            _scoreGroup.gameObject.SetActive(true);
            _setGroup.gameObject.SetActive(true);
            _effetGroup.gameObject.SetActive(true);
            _tipPerMinuteGroup.gameObject.SetActive(true);
            _uiFoodType.gameObject.SetActive(true);

            _selectGroup.ImageColor = Color.white;
        }

        _uiFoodType.SetFoodType(data.FoodType);

        _selectGroup.SetSprite(data.ThumbnailSprite);
        SetLocalizedPresentation(data);

        FurnitureData equipData = PreviewEquipped(type, data.Type);
        if (equipData == null)
        {
            _scoreSignGroup.Image1SetActive(false);
            _scoreSignGroup.Image2SetActive(false);
            _effectSignGroup.Image1SetActive(false);
            _effectSignGroup.Image2SetActive(false);
        }
        else
        {
            if (equipData.AddScore < data.AddScore)
            {
                _scoreSignGroup.Image1SetActive(false);
                _scoreSignGroup.Image2SetActive(true);
            }
            else if (data.AddScore < equipData.AddScore)
            {
                _scoreSignGroup.Image1SetActive(true);
                _scoreSignGroup.Image2SetActive(false);
            }
            else
            {
                _scoreSignGroup.Image1SetActive(false);
                _scoreSignGroup.Image2SetActive(false);
            }

            if (equipData.EffectValue < data.EffectValue)
            {
                _effectSignGroup.Image1SetActive(false);
                _effectSignGroup.Image2SetActive(true);
            }
            else if (data.EffectValue < equipData.EffectValue)
            {
                _effectSignGroup.Image1SetActive(true);
                _effectSignGroup.Image2SetActive(false);
            }
            else
            {
                _effectSignGroup.Image1SetActive(false);
                _effectSignGroup.Image2SetActive(false);
            }
        }



        if (PreviewOwned(data))
        {
            ERestaurantFloorType furnitureFloorType = PreviewEquippedFloor(data);
            switch (furnitureFloorType)
            {
                case ERestaurantFloorType.Floor1:
                    _usingButton.gameObject.SetActive(true);
                    PandaEnglish.Bind(_usingButton.CenterText, "shop.placed", "shop.placed", "배치중");
                    _usingButton.SetLeftText(Utility.GetFloorStrEngByType(ERestaurantFloorType.Floor1));
                    _usingButton.SetBackgroundColor(Utility.GetFloorColor(ERestaurantFloorType.Floor1));
                    _usingButton.SetLeftImageColor(Utility.GetFloorBoldColor(ERestaurantFloorType.Floor1));
                    _selectGroup.ImageColor = Utility.GetColor(ColorType.Give);
                    break;

                case ERestaurantFloorType.Floor2:
                    _usingButton.gameObject.SetActive(true);
                    PandaEnglish.Bind(_usingButton.CenterText, "shop.placed", "shop.placed", "배치중");
                    _usingButton.SetLeftText(Utility.GetFloorStrEngByType(ERestaurantFloorType.Floor2));
                    _usingButton.SetBackgroundColor(Utility.GetFloorColor(ERestaurantFloorType.Floor2));
                    _usingButton.SetLeftImageColor(Utility.GetFloorBoldColor(ERestaurantFloorType.Floor2));
                    _selectGroup.ImageColor = Utility.GetColor(ColorType.Give);

                    break;

                case ERestaurantFloorType.Floor3:
                    _usingButton.gameObject.SetActive(true);
                    PandaEnglish.Bind(_usingButton.CenterText, "shop.placed", "shop.placed", "배치중");
                    _usingButton.SetLeftText(Utility.GetFloorStrEngByType(ERestaurantFloorType.Floor3));
                    _usingButton.SetBackgroundColor(Utility.GetFloorColor(ERestaurantFloorType.Floor3));
                    _usingButton.SetLeftImageColor(Utility.GetFloorBoldColor(ERestaurantFloorType.Floor3));
                    _selectGroup.ImageColor = Utility.GetColor(ColorType.Give);
                    break;

                case ERestaurantFloorType.Length:
                    _equipButton.gameObject.SetActive(true);
                    PandaEnglish.Bind(_equipButton.Text, "shop.place", "shop.place", "배치하기");
                    _selectGroup.ImageColor = Utility.GetColor(ColorType.Give);
                    break;

                case ERestaurantFloorType.Error:
                    _equipButton.gameObject.SetActive(true);
                    PandaEnglish.Bind(_equipButton.Text, "shop.place", "shop.place", "배치하기");
                    _selectGroup.ImageColor = Utility.GetColor(ColorType.Give);
                    break;
            }
        }
        else
        {
            if(UnlockConditionManager.GetConditionEnabled(data.UnlockData))
            {
                if (!PreviewScoreValid(data))
                {
                    _selectGroup.ImageColor = Utility.GetColor(ColorType.None);
                    _scoreButton.gameObject.SetActive(true);
                    _scoreButton.SetText(data.BuyScore.ToString());
                    _selectGroup.SetSprite(_questionMarkSprite);
                    PandaEnglish.Bind(_scoreGroup.Text, "shop.hidden", "", "???");
                    PandaEnglish.Bind(_tipPerMinuteGroup.Text, "shop.hidden", "", "???");
                    PandaEnglish.Bind(_setGroup.Text1, "shop.hidden", "", "???");
                    PandaEnglish.Bind(_setGroup.Text2, "shop.hidden", "", "???");
                    _effectSignGroup.Image1SetActive(false);
                    _effectSignGroup.Image2SetActive(false);
                    _scoreSignGroup.Image1SetActive(false);
                    _scoreSignGroup.Image2SetActive(false);
                    return;
                }

                _selectGroup.ImageColor = Utility.GetColor(ColorType.NoGive);
                MoneyType moneyType = data.MoneyType;
                int price = data.BuyPrice;

                if (moneyType == MoneyType.Gold && !PreviewGoldValid(data))
                {
                    _notEnoughMoneyButton.gameObject.SetActive(true);
                    _notEnoughImage.sprite = _notEnoughMoneySprite;
                    PandaEnglish.BindResolver(_notEnoughMoneyButton.Text, "furniture:" + data.Id, () => data.BuyPrice <= 0 ? PandaEnglish.Text("shop.free", "무료") : Utility.ConvertToMoney(data.BuyPrice));
                    return;
                }

                else if (moneyType == MoneyType.Dia && !UserInfo.IsDiaValid(price))
                {
                    _notEnoughMoneyButton.gameObject.SetActive(true);
                    _notEnoughImage.sprite = _notEnoughDiaSprite;
                    PandaEnglish.BindResolver(_notEnoughMoneyButton.Text, "furniture:" + data.Id, () => data.BuyPrice <= 0 ? PandaEnglish.Text("shop.free", "무료") : Utility.ConvertToMoney(data.BuyPrice));
                    return;
                }


                _buyButton.gameObject.SetActive(true);
                PandaEnglish.BindResolver(_buyButton.Text, "furniture:" + data.Id, () => data.BuyPrice <= 0 ? PandaEnglish.Text("shop.free", "무료") : Utility.ConvertToMoney(data.BuyPrice));
                _buyImage.sprite = moneyType == MoneyType.Gold ? _buyMoneySprite : _buyDiaSprite;
            }

            else
            {
                _unlockGroup.gameObject.SetActive(true);
                _selectGroup.ImageColor = Utility.GetColor(ColorType.None);
                _selectGroup.SetSprite(_questionMarkSprite);
                PandaEnglish.Bind(_scoreGroup.Text, "shop.hidden", "", "???");
                PandaEnglish.Bind(_tipPerMinuteGroup.Text, "shop.hidden", "", "???");
                PandaEnglish.Bind(_setGroup.Text1, "shop.hidden", "", "???");
                PandaEnglish.Bind(_setGroup.Text2, "shop.hidden", "", "???");
                _effectSignGroup.Image1SetActive(false);
                _effectSignGroup.Image2SetActive(false);
                _scoreSignGroup.Image1SetActive(false);
                _scoreSignGroup.Image2SetActive(false);
                PandaEnglish.BindResolver(_unlockGroup.Text, "furniture:" + data.Id, () => UnlockConditionManager.GetConditionStr(data.UnlockData));
            }
        }
    }
    

    public void UpdateUI()
    {
        SetData(_currentType, _currentData);
    }


    private void OnBuyButtonClicked()
    {
#if UNITY_EDITOR
        if (_editorOwner != null) RequireEditorUi();
#endif
        if (_currentData == null)
        {
            DebugLog.Log("현재 데이터가 존재하지 않습니다.");
            return;
        }

        _onBuyButtonClicked?.Invoke(_currentData);
    }

    private void OnEquipButtonClicked()
    {
        if (_currentData == null)
        {
            DebugLog.Log("현재 데이터가 존재하지 않습니다.");
            return;
        }

        _onEquipButtonClicked?.Invoke(_currentType, _currentData);
    }


    private void OnUsingButtonClicked()
    {
        if (_currentData == null)
        {
            DebugLog.Log("현재 데이터가 존재하지 않습니다.");
            return;
        }

        ERestaurantFloorType floorType = PreviewEquippedFloor(_currentData);
        _onEquipButtonClicked?.Invoke(floorType, null);
    }
}
