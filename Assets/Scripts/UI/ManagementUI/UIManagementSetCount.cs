using TMPro;
using UnityEngine;

public class UIManagementEquipSlot : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _nameText;
    [SerializeField] private UIFoodType _foodType;

    [SerializeField, Range(0f, 10f)] private float _columnInset = 3f;

    public void SetData(string kind, string id, string korean, FoodType foodType)
    {
        PandaEnglish.BindResolver(_nameText, kind + ":" + id, () =>
            PandaEnglish.DataText(kind, id, GetDisplayNameField(kind, id), korean));
        _foodType.SetFoodType(foodType);
    }

    internal static string GetDisplayNameField(string kind, string id)
    {
        return (PandaLocale.Current == "ja" || PandaLocale.Current == "zh-Hans" || PandaLocale.Current == "zh-Hant")
            && PandaLocale.HasTranslation(PandaLocale.Current, PandaEnglish.DataKey(kind, id, "cardName"))
            ? "cardName" : "name";
    }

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
