using TMPro;
using UnityEngine;

public class UIManagementEquipSlot : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _nameText;
    [SerializeField] private UIFoodType _foodType;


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
        _nameText.SetText(text);
        _foodType.SetFoodType(foodType);
    }

}
