using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UIStatusPreview : MonoBehaviour
{
    [SerializeField] private Image _iconImage;
    [SerializeField] private TextMeshProUGUI _nameText;
    [SerializeField] private TextMeshProUGUI _descriptionText;
    [SerializeField] private UIFoodType _uiFoodType;
    [SerializeField] private UIItemPreview _itemPreview;

    [Space]
    [Header("Slots")]
    [SerializeField] private RectTransform _slotParent;
    [SerializeField] private UIStatusPreviewSlot _slotPrefab;

    private List<UIStatusPreviewSlot> _slots = new List<UIStatusPreviewSlot>();

    private UpgradeType _upgradeType;
    public void Init()
    {
        _itemPreview.Init();
    }

    public void UpdateUI()
    {
        UpgradeType shownType = _upgradeType;
        float shownValue = GameManager.Instance.GetGachaItemUpgradeValue(shownType);
        PandaStatusPresentation.BindCategory(_nameText,_descriptionText,shownType,shownValue);
    }

    public void SetData(UpgradeType upgradeType)
    {
        _upgradeType = upgradeType;

        _iconImage.sprite = ItemManager.Instance.GetUpgradeIcon(upgradeType);

        UpgradeType shownType = _upgradeType;
        float shownValue = GameManager.Instance.GetGachaItemUpgradeValue(shownType);
        PandaStatusPresentation.BindCategory(_nameText,_descriptionText,shownType,shownValue);
        UpdateFoodType(upgradeType);
        SlotUpdate();
    }


    private void SlotUpdate()
    {
        foreach (UIStatusPreviewSlot slot in _slots)
        {
            slot.gameObject.SetActive(false);
        }

        List<GachaItemData> gachaItems = UserInfo.GetGiveGachaItemDataList(_upgradeType);
        gachaItems.Sort((a, b) =>
        {
            if (a.Rank != b.Rank)
                return b.Rank.CompareTo(a.Rank); // Rank 높은 순
            return a.Id.CompareTo(b.Id);         // Id 낮은 순
        });
        for (int i = 0, cnt = gachaItems.Count; i < cnt; ++i)
        {
            if (i < _slots.Count)
            {
                _slots[i].SetData(gachaItems[i]);
                _slots[i].gameObject.SetActive(true);
            }
            else
            {
                UIStatusPreviewSlot slot = Instantiate(_slotPrefab, _slotParent);
                slot.Init(OnSlotButtonClicked);
                slot.SetData(gachaItems[i]);
                slot.gameObject.SetActive(true);
                _slots.Add(slot);
            }
        }
    }


    private void UpdateFoodType(UpgradeType type)
    {
        FoodType foodType = FoodType.None;
        switch (type)
        {
            case UpgradeType.UPGRADE03:
                foodType = FoodType.Natural;
                break;

            case UpgradeType.UPGRADE04:
                foodType = FoodType.Modern;
                break;

            case UpgradeType.UPGRADE05:
                foodType = FoodType.Vintage;
                break;

            case UpgradeType.UPGRADE06:
                foodType = FoodType.Traditional;
                break;

            case UpgradeType.UPGRADE07:
                foodType = FoodType.Tropical;
                break;

            case UpgradeType.UPGRADE08:
                foodType = FoodType.Luxury;
                break;

            case UpgradeType.UPGRADE09:
                foodType = FoodType.Cozy;
                break;

            case UpgradeType.UPGRADE11:
                foodType = FoodType.Natural;
                break;

            case UpgradeType.UPGRADE12:
                foodType = FoodType.Modern;
                break;

            case UpgradeType.UPGRADE13:
                foodType = FoodType.Vintage;
                break;

            case UpgradeType.UPGRADE14:
                foodType = FoodType.Traditional;
                break;

            case UpgradeType.UPGRADE15:
                foodType = FoodType.Tropical;
                break;

            case UpgradeType.UPGRADE16:
                foodType = FoodType.Luxury;
                break;

            case UpgradeType.UPGRADE17:
                foodType = FoodType.Cozy;
                break;

            default:
                _uiFoodType.gameObject.SetActive(false);
                return;
        }

        _uiFoodType.gameObject.SetActive(true);
        _uiFoodType.SetFoodType(foodType);
    }

    private void OnSlotButtonClicked(GachaItemData data)
    {
        _itemPreview.Show(data);
    }


    private void OnDisable()
    {
        _itemPreview.Hide();
    }

    private void OnEnable()
    {
        _itemPreview.Hide();
    }

}
