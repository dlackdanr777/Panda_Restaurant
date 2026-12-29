using TMPro;
using UnityEngine;

public class UIManagementEquipSlot : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _nameText;
    [SerializeField] private UIFoodType _foodType;

    [SerializeField, Range(0f, 10f)] private float _columnInset = 3f;

    public void SetData(string text, FoodType foodType)
    {
        PandaUiPolish.Label(_nameText, TextAlignmentOptions.MidlineLeft, PandaUiPolish.Ink);
        var margin = _nameText.margin;
        margin.z = Mathf.Max(_columnInset, margin.z);
        if (_nameText.margin != margin) _nameText.margin = margin;
        _nameText.textWrappingMode = TextWrappingModes.NoWrap;
        _nameText.SetText(text);
        _foodType.SetFoodType(foodType);
    }

}
