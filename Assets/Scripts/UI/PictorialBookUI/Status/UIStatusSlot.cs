using System;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UIStatusSlot : MonoBehaviour
{
    [SerializeField] private Button _button;
    [SerializeField] private Image _iconImage;
    [SerializeField] private TextMeshProUGUI _nameText;
    [SerializeField] private TextMeshProUGUI _descriptionText;
    [SerializeField] private UIFoodType _uiFoodType;

    private UpgradeType _upgradeType;
    private Action<UpgradeType> _onClickCallback;

    public void Init(Action<UpgradeType> onClickCallback)
    {
        _onClickCallback = onClickCallback;
        _button.onClick.AddListener(OnButtonClicked);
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
    }


    private void OnButtonClicked()
    {
        _onClickCallback?.Invoke(_upgradeType);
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
}
