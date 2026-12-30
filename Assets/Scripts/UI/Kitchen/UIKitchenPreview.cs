using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UIKitchenPreview : MonoBehaviour
{
    [Header("Components")]
    [SerializeField] private UIImageAndText _selectGroup;
    [SerializeField] private UIImageAndText _scoreGroup;
    [SerializeField] private UIImageAndText _tipPerMinuteGroup;
    [SerializeField] private UIImageAndText _cookSpeedGroup;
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

    private Action<ShopData> _onBuyButtonClicked;
    private Action<ERestaurantFloorType, ShopData> _onEquipButtonClicked;
    private KitchenUtensilData _currentData;
    private ERestaurantFloorType _floorType;

    public KitchenUtensilData SelectedData => _currentData;
    public RectTransform BuyButtonRect => _buyButton != null ? _buyButton.transform as RectTransform : null;


    // Presentation-only: no inventory, purchase, or server access.
    public void SetLocalizedPresentation(KitchenUtensilData data)
    {
        _uiFoodType.SetFoodType(data.FoodType);
        PandaLocalizedImage.SetSprite(_buyImage, data.MoneyType == MoneyType.Gold ? _buyMoneySprite : _buyDiaSprite);
        PandaLocalizedImage.SetSprite(_notEnoughImage, data.MoneyType == MoneyType.Gold ? _notEnoughMoneySprite : _notEnoughDiaSprite);
        PandaEnglish.BindData(_selectGroup.Text, "kitchen", data.Id, "name", data.Name);
        PandaEnglish.BindResolver(_buyButton.Text, "kitchen:" + data.Id, () => data.BuyPrice <= 0 ? PandaEnglish.Text("shop.free", "무료") : Utility.ConvertToMoney(data.BuyPrice));
        PandaEnglish.BindResolver(_notEnoughMoneyButton.Text, "kitchen:" + data.Id, () => data.BuyPrice <= 0 ? PandaEnglish.Text("shop.free", "무료") : Utility.ConvertToMoney(data.BuyPrice));
        PandaEnglish.BindResolver(_scoreButton.Text, "kitchen:" + data.Id, () => data.BuyScore.ToString());
        PandaEnglish.Bind(_scoreGroup.Text, "kitchen:" + data.Id, "shop.ratingBonus", "<color={0}>{1}</color> 점 증가", Utility.ColorToHex(Utility.GetColor(ColorType.Positive)), data.AddScore);

        PandaEnglish.BindResolver(_setGroup.Text1, "kitchen:" + data.Id, () => Utility.FoodTypeStringConverter(data.FoodType));
        PandaEnglish.BindResolver(_setGroup.Text2, "kitchen:" + data.Id, () => Utility.GetKitchenFoodTypeSetEffectDescription(data.FoodType));

        string effectText = Utility.GetEquipEffectDescription(data.EquipEffectType, data.EffectValue);
        if (data.EquipEffectType == EquipEffectType.AddCookSpeed)
        {
            _cookSpeedGroup.gameObject.SetActive(true);
            _tipPerMinuteGroup.gameObject.SetActive(false);
            PandaEnglish.BindResolver(_cookSpeedGroup.Text, "kitchen:" + data.Id, () => Utility.GetEquipEffectDescription(data.EquipEffectType, data.EffectValue));
        }
        else
        {
            _cookSpeedGroup.gameObject.SetActive(false);
            _tipPerMinuteGroup.gameObject.SetActive(true);
            PandaEnglish.BindResolver(_tipPerMinuteGroup.Text, "kitchen:" + data.Id, () => Utility.GetEquipEffectDescription(data.EquipEffectType, data.EffectValue));
        }

    }

    public void Init(Action<ERestaurantFloorType, ShopData> onEquipButtonClicked, Action<ShopData> onBuyButtonClicked)
    {
        _onEquipButtonClicked = onEquipButtonClicked;
        _onBuyButtonClicked = onBuyButtonClicked;

        _buyButton.AddListener(OnBuyButtonClicked);
        _usingButton.AddListener(OnUsingButtonClicked);
        _notEnoughMoneyButton.AddListener(OnBuyButtonClicked);
        _equipButton.AddListener(OnEquipButtonClicked);
    }


    public void SetData(ERestaurantFloorType type, KitchenUtensilData data)
    {
        _currentData = data;
        _floorType = type;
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
            _cookSpeedGroup.gameObject.SetActive(false);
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

        KitchenUtensilData equipData = UserInfo.GetEquipKitchenUtensil(UserInfo.CurrentStage, _floorType, data.Type);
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

        if (UserInfo.IsGiveKitchenUtensil(UserInfo.CurrentStage, data))
        {
            ERestaurantFloorType furnitureFloorType = UserInfo.GetEquipKitchenUtensilFloorType(UserInfo.CurrentStage, data);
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
            if (UnlockConditionManager.GetConditionEnabled(data.UnlockData))
            {
                if (!UserInfo.IsScoreValid(data))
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

                if (moneyType == MoneyType.Gold && !UserInfo.IsMoneyValid(price))
                {
                    _notEnoughMoneyButton.gameObject.SetActive(true);
                    _notEnoughImage.sprite = _notEnoughMoneySprite;
                    PandaEnglish.BindResolver(_notEnoughMoneyButton.Text, "kitchen:" + data.Id, () => data.BuyPrice <= 0 ? PandaEnglish.Text("shop.free", "무료") : Utility.ConvertToMoney(data.BuyPrice));
                    return;
                }

                else if (moneyType == MoneyType.Dia && !UserInfo.IsDiaValid(price))
                {
                    _notEnoughMoneyButton.gameObject.SetActive(true);
                    _notEnoughImage.sprite = _notEnoughDiaSprite;
                    PandaEnglish.BindResolver(_notEnoughMoneyButton.Text, "kitchen:" + data.Id, () => data.BuyPrice <= 0 ? PandaEnglish.Text("shop.free", "무료") : Utility.ConvertToMoney(data.BuyPrice));
                    return;
                }


                _buyButton.gameObject.SetActive(true);
                PandaEnglish.BindResolver(_buyButton.Text, "kitchen:" + data.Id, () => data.BuyPrice <= 0 ? PandaEnglish.Text("shop.free", "무료") : Utility.ConvertToMoney(data.BuyPrice));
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
                PandaEnglish.BindResolver(_unlockGroup.Text, "kitchen:" + data.Id, () => UnlockConditionManager.GetConditionStr(data.UnlockData));
            }
        }
    }
    

    public void UpdateUI()
    {
        SetData(_floorType, _currentData);
    }


    private void OnBuyButtonClicked()
    {
        if(_currentData == null)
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

        _onEquipButtonClicked?.Invoke(_floorType, _currentData);
    }


    private void OnUsingButtonClicked()
    {
        if (_currentData == null)
        {
            DebugLog.Log("현재 데이터가 존재하지 않습니다.");
            return;
        }

        ERestaurantFloorType floorType = UserInfo.GetEquipKitchenUtensilFloorType(UserInfo.CurrentStage, _currentData);
        _onEquipButtonClicked?.Invoke(floorType, null);
    }
}
