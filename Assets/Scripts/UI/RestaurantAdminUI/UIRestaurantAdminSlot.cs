using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class UIRestaurantAdminSlot : MonoBehaviour
{
    [SerializeField] private Image _image;
    [SerializeField] private TextMeshProUGUI _nameText;
    [SerializeField] private Button _button;
    [SerializeField] private GameObject _alarmImage;
    [SerializeField] private GameObject _lockImgae;
    [SerializeField] private UITextAndText _useImage;
    [SerializeField] private Image _useImageSprite;
    [SerializeField] private UIImageAndText _operateImage;
    [SerializeField] private UIImageAndText _priceImage;
    [SerializeField] private UIImageAndText _notEnoughPriceImage;
    [SerializeField] private UIImageAndText _notEnoughDiaPriceImage;
    [SerializeField] private UIImageAndText _needItemImage;
    [SerializeField] private UIImageAndText _scoreImage;
    [SerializeField] private UIImageAndText _unlockImage;
    [SerializeField] private Sprite _questionMarkSprite;

    [Space]
    [Header("Sprites")]
    [SerializeField] private Sprite _moneyPriceSprite;
    [SerializeField] private Sprite _diaPriceSprite;


    private string _nameKind, _nameId, _nameKorean;

    public void BindName(string kind, string id, string korean)
    {
        _nameKind = kind; _nameId = id; _nameKorean = korean;
        // Re-evaluate the current language variant on every locale change and card reuse.
        PandaEnglish.BindResolver(_nameText, kind + ":" + id, () =>
            PandaEnglish.DataText(kind, id, GetDisplayNameField(kind, id), korean));
    }

    public static string GetDisplayNameField(string kind, string id)
    {
        string language = PandaLocale.Current;
        if (language == "ko") return "name";
        if (PandaLocale.HasTranslation(language, PandaEnglish.DataKey(kind, id, "cardName"))) return "cardName";
        // Preserve the approved English recipe-specific priority.
        if (language == "en") return kind == "recipe" && id == "FOOD32" ? "shortName" : "name";
        if (PandaLocale.HasTranslation(language, PandaEnglish.DataKey(kind, id, "shortName"))) return "shortName";
        return "name";
    }

    protected bool ContentRevealed => _lockImgae == null || !_lockImgae.activeSelf;

    protected virtual void OnContentVisibilityChanged(bool revealed) { }

    private void SetPortraitName(string name)
    {
        if (!string.IsNullOrEmpty(_nameKind) && (name == _nameKorean || name == PandaEnglish.DataText(_nameKind, _nameId, "name", _nameKorean)))
            BindName(_nameKind, _nameId, _nameKorean);
        else
            PandaEnglish.Clear(_nameText, name);
        OnContentVisibilityChanged(ContentRevealed);
    }

    private void BindState(TMPro.TMP_Text target, string korean)
    {
        bool staff = this is UIRestaurantAdminStaffSlot;
        string key = korean == "배치중" ? (staff ? "staff.assigned" : "shop.placed") : korean == "배치하기" ? (staff ? "staff.assign" : "shop.place") : korean == "뽑기" ? "gacha.draw" : korean == "무료" ? "shop.free" : korean == "아이템 필요" ? "shop.itemRequired" : korean == "아이템 보유" ? "shop.itemOwned" : string.Empty;
        if (string.IsNullOrEmpty(key)) PandaEnglish.Clear(target, korean);
        else PandaEnglish.Bind(target, "shop.state:" + korean, key, korean);
    }

    public void Init(UnityAction onButtonClicked)
    {
        _button.onClick.AddListener(onButtonClicked);
    }


    public void SetUse(Sprite sprite, string name, string text, ERestaurantFloorType floor)
    {
        SetPlacementState(true);
        SetPortrait(sprite, name, Utility.GetColor(ColorType.Give));
        if (_useImage != null)
        {
            BindState(_useImage.Text1, text);
            Utility.BindFloorDisplay(_useImage.Text2, floor);
        }
        Color color = Utility.GetFloorColor(floor);
        if (_useImageSprite.color != color) _useImageSprite.color = color;
    }


    public void SetOperate(Sprite sprite, string name, string text)
    {
        SetOperate(sprite, name, text, Utility.GetColor(ColorType.Give));
    }

    protected void SetOperate(Sprite sprite, string name, string text, Color portraitColor)
    {
        SetPlacementState(false);
        SetPortrait(sprite, name, portraitColor);
        if (_operateImage != null) BindState(_operateImage.Text, text);
    }

    private void SetPlacementState(bool inUse)
    {
        SetActive(_useImage, inUse);
        SetActive(_operateImage, !inUse);
        SetActive(_priceImage, false);
        SetActive(_scoreImage, false);
        SetActive(_notEnoughPriceImage, false);
        SetActive(_needItemImage, false);
        SetActive(_notEnoughDiaPriceImage, false);
        SetActive(_unlockImage, false);
        if (_alarmImage != null && _alarmImage.activeSelf) _alarmImage.SetActive(false);
        if (_lockImgae != null && _lockImgae.activeSelf) _lockImgae.SetActive(false);
    }

    private static void SetActive(Component component, bool active)
    {
        if (component != null && component.gameObject.activeSelf != active)
            component.gameObject.SetActive(active);
    }

    private void SetPortrait(Sprite sprite, string name, Color color)
    {
        PandaLocalizedImage.SetSprite(_image, sprite);
        if (_image.color != color) _image.color = color;
        SetPortraitName(name);
    }


    public void SetEnoughPrice(Sprite sprite, string name, string text, MoneyType type)
    {
        _priceImage?.gameObject.SetActive(true);
        _useImage?.gameObject.SetActive(false);
        _operateImage?.gameObject.SetActive(false);
        _scoreImage?.gameObject.SetActive(false);
        _notEnoughPriceImage?.gameObject.SetActive(false);
        _needItemImage?.gameObject.SetActive(false);
        _notEnoughDiaPriceImage?.gameObject.SetActive(false);
        _unlockImage.gameObject.SetActive(false);
        _alarmImage?.SetActive(true);
        _lockImgae?.SetActive(false);
        _priceImage.SetSprite(type == MoneyType.Gold ? _moneyPriceSprite : _diaPriceSprite);

        PandaLocalizedImage.SetSprite(_image, sprite);
        _image.color = Utility.GetColor(ColorType.NoGive);
        SetPortraitName(name);
        BindState(_priceImage.Text, text);
    }


    public void SetNotEnoughMoneyPrice(Sprite sprite, string name, string text)
    {
        _notEnoughPriceImage?.gameObject.SetActive(true);
        _notEnoughDiaPriceImage?.gameObject.SetActive(false);
        _priceImage?.gameObject.SetActive(false);
        _useImage?.gameObject.SetActive(false);
        _operateImage?.gameObject.SetActive(false);
        _scoreImage?.gameObject.SetActive(false);
        _needItemImage?.gameObject.SetActive(false);
        _unlockImage.gameObject.SetActive(false);
        _alarmImage?.SetActive(false);
        _lockImgae?.SetActive(false);

        PandaLocalizedImage.SetSprite(_image, sprite);
        _image.color = Utility.GetColor(ColorType.NoGive);
        SetPortraitName(name);
        BindState(_notEnoughPriceImage.Text, text);
    }


    public void SetNotEnoughDiaPrice(Sprite sprite, string name, string text)
    {
        _notEnoughDiaPriceImage?.gameObject.SetActive(true);
        _notEnoughPriceImage?.gameObject.SetActive(false);
        _priceImage?.gameObject.SetActive(false);
        _useImage?.gameObject.SetActive(false);
        _operateImage?.gameObject.SetActive(false);
        _scoreImage?.gameObject.SetActive(false);
        _needItemImage.gameObject.SetActive(false);
        _unlockImage.gameObject.SetActive(false);
        _alarmImage?.SetActive(false);
        _lockImgae?.SetActive(false);

        PandaLocalizedImage.SetSprite(_image, sprite);
        _image.color = Utility.GetColor(ColorType.NoGive);
        SetPortraitName(name);
        BindState(_notEnoughDiaPriceImage.Text, text);
    }


    public void SetLowReputation(Sprite sprite, string name, string text)
    {
        _scoreImage?.gameObject.SetActive(true);
        _priceImage?.gameObject.SetActive(false);
        _useImage?.gameObject.SetActive(false);
        _operateImage?.gameObject.SetActive(false);
        _notEnoughPriceImage?.gameObject.SetActive(false);
        _needItemImage.gameObject.SetActive(false);
        _notEnoughDiaPriceImage?.gameObject.SetActive(false);
        _unlockImage.gameObject.SetActive(false);
        _lockImgae?.SetActive(true);
        _alarmImage?.SetActive(false);

        _image.color = Utility.GetColor(ColorType.None);
        PandaLocalizedImage.SetSprite(_image, _questionMarkSprite);
        SetPortraitName(name);
        if (_scoreImage != null) PandaEnglish.Clear(_scoreImage.Text, text);
    }

    public void SetNeedItem(Sprite sprite, string name, string needItemId)
    {
        _needItemImage.gameObject.SetActive(true);
        _scoreImage?.gameObject.SetActive(false);
        _priceImage?.gameObject.SetActive(false);
        _useImage?.gameObject.SetActive(false);
        _operateImage?.gameObject.SetActive(false);
        _notEnoughPriceImage?.gameObject.SetActive(false);
        _notEnoughDiaPriceImage?.gameObject.SetActive(false);
        _unlockImage.gameObject.SetActive(false);
        _lockImgae?.SetActive(false);
        _alarmImage?.SetActive(false);

        _image.color = Utility.GetColor(ColorType.NoGive);
        PandaLocalizedImage.SetSprite(_image, sprite);
        SetPortraitName(name);

        GachaItemData data = ItemManager.Instance.GetGachaItemData(needItemId);
        if (_needItemImage != null) BindState(_needItemImage.Text, "아이템 필요");
        _needItemImage.SetSprite(data.Sprite);
    }

    public void SetMiniGame(Sprite sprite, string name, string needItemId)
    {
        _needItemImage.gameObject.SetActive(true);
        _scoreImage?.gameObject.SetActive(false);
        _priceImage?.gameObject.SetActive(false);
        _useImage?.gameObject.SetActive(false);
        _operateImage?.gameObject.SetActive(false);
        _notEnoughPriceImage?.gameObject.SetActive(false);
        _notEnoughDiaPriceImage?.gameObject.SetActive(false);
        _unlockImage.gameObject.SetActive(false);
        _lockImgae?.SetActive(false);
        _alarmImage?.SetActive(true);

        _image.color = Utility.GetColor(ColorType.NoGive);
        PandaLocalizedImage.SetSprite(_image, sprite);
        SetPortraitName(name);

        GachaItemData data = ItemManager.Instance.GetGachaItemData(needItemId);
        if (_needItemImage != null) BindState(_needItemImage.Text, "아이템 보유");
        _needItemImage.SetSprite(data.Sprite);
    }


    public void SetLock(Sprite sprite, string name)
    {
        _scoreImage?.gameObject.SetActive(false);
        _priceImage?.gameObject.SetActive(false);
        _useImage?.gameObject.SetActive(false);
        _operateImage?.gameObject.SetActive(false);
        _notEnoughPriceImage?.gameObject.SetActive(false);
        _needItemImage.gameObject.SetActive(false);
        _notEnoughDiaPriceImage?.gameObject.SetActive(false);
        _unlockImage.gameObject.SetActive(true);
        _lockImgae?.SetActive(true);
        _alarmImage?.SetActive(false);

        _image.color = Utility.GetColor(ColorType.None);
        PandaLocalizedImage.SetSprite(_image, _questionMarkSprite);
        SetPortraitName(name);
    }


    public void SetNone(Sprite sprite, string name)
    {
        _scoreImage?.gameObject.SetActive(false);
        _priceImage?.gameObject.SetActive(false);
        _useImage?.gameObject.SetActive(false);
        _operateImage?.gameObject.SetActive(false);
        _notEnoughPriceImage?.gameObject.SetActive(false);
        _needItemImage.gameObject.SetActive(false);
        _notEnoughDiaPriceImage?.gameObject.SetActive(false);
        _unlockImage.gameObject.SetActive(false);
        _lockImgae?.SetActive(false);
        _alarmImage?.SetActive(false);

        _image.color = Utility.GetColor(ColorType.None);
        PandaLocalizedImage.SetSprite(_image, sprite);
        SetPortraitName(name);
    }
}
