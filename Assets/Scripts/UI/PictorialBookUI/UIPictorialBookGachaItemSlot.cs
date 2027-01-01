using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class UIPictorialBookGachaItemSlot : MonoBehaviour
{
    [SerializeField] private Button _slotButton;
    [SerializeField] private UINotificationMessage _alarm;
    [SerializeField] private Image _itemImage;
    [SerializeField] private Image _normalFrameImage;
    [SerializeField] private Image _rareFrameImage;
    [SerializeField] private Image _uniqueFrameImage;
    [SerializeField] private Image _specialFrameImage;
    [SerializeField] private UIItemStar _itemStar;



    // Normal1 and Normal2 intentionally share a single Image in the book slot.
    [SerializeField] private Sprite _bookOneSprite;
    [SerializeField] private Sprite _bookTwoSprite;
    [SerializeField] private Material _bookOneMaterial;
    [SerializeField] private Material _bookTwoMaterial;

    private GachaItemData _data;

    internal bool IsBoundTo(GachaItemData item) => _data == item;

    public void SetData(GachaItemData data)
    {
        using var sample = new BookSample("Gacha.SetData");
        if(data == null)
        {
            _data = null;
            _itemImage.gameObject.SetActive(false);
            SetStar(Rank.Length);
            _alarm?.ChangeAlarmId(string.Empty);
            return;
        }

        if (!_itemImage.gameObject.activeSelf) _itemImage.gameObject.SetActive(true);
        _itemImage.color = UserInfo.IsGiveGachaItem(data.Id) ? Utility.GetColor(ColorType.Give) : Utility.GetColor(ColorType.NoGive);

        if (_data == data)
            return;

        _data = data;
        PandaLocalizedImage.SetSprite(_itemImage, data.Sprite);
        Utility.ChangeImagePivot(_itemImage);
        SetStar(data.Rank);
        _alarm?.ChangeAlarmId(data.Id);
    }


    public void SetButtonEvent(UnityAction<GachaItemData> action)
    {
        _slotButton.onClick.RemoveAllListeners();
        _slotButton.onClick.AddListener(() =>
        {
            if (_data == null)
                return;

            UserInfo.RemoveNotification(_data.Id);
            action?.Invoke(_data);
        });
    }

    public void UpdateUI()
    {
        using var sample = new BookSample("Gacha.UpdateUI");
        if (_data == null)
            return;

        _itemImage.color = UserInfo.IsGiveGachaItem(_data.Id) ? Utility.GetColor(ColorType.Give) : Utility.GetColor(ColorType.NoGive);
    }


    private void SetStar(Rank rank)
    {
        _itemStar.SetStar(rank);
        // An unconfigured prefab keeps its existing normal frame.
        if (_bookOneSprite && _bookTwoSprite && _bookOneMaterial && _bookTwoMaterial)
        {
            bool two = rank == Rank.Normal2;
            Sprite selected = two ? _bookTwoSprite : _bookOneSprite;
            Material shared = two ? _bookTwoMaterial : _bookOneMaterial;
            if (_normalFrameImage.sprite != selected) _normalFrameImage.sprite = selected;
            if (_normalFrameImage.material != shared) _normalFrameImage.material = shared;
        }
        switch (rank)
        {
            case Rank.Normal1:
                _normalFrameImage.gameObject.SetActive(true);
                _rareFrameImage.gameObject.SetActive(false);
                _uniqueFrameImage.gameObject.SetActive(false);
                _specialFrameImage.gameObject.SetActive(false);
                break;

                case Rank.Normal2:
                _normalFrameImage.gameObject.SetActive(true);
                _rareFrameImage.gameObject.SetActive(false);
                _uniqueFrameImage.gameObject.SetActive(false);
                _specialFrameImage.gameObject.SetActive(false);
                break;

            case Rank.Rare:
                _normalFrameImage.gameObject.SetActive(false);
                _rareFrameImage.gameObject.SetActive(true);
                _uniqueFrameImage.gameObject.SetActive(false);
                _specialFrameImage.gameObject.SetActive(false);
                break;

            case Rank.Unique:
                _normalFrameImage.gameObject.SetActive(false);
                _rareFrameImage.gameObject.SetActive(false);
                _uniqueFrameImage.gameObject.SetActive(true);
                _specialFrameImage.gameObject.SetActive(false);
                break;

            case Rank.Special:
                _normalFrameImage.gameObject.SetActive(false);
                _rareFrameImage.gameObject.SetActive(false);
                _uniqueFrameImage.gameObject.SetActive(false);
                _specialFrameImage.gameObject.SetActive(true);
                break;

            default:
                _normalFrameImage.gameObject.SetActive(true);
                _rareFrameImage.gameObject.SetActive(false);
                _uniqueFrameImage.gameObject.SetActive(false);
                _specialFrameImage.gameObject.SetActive(false);
                break;

        }

    }
}
