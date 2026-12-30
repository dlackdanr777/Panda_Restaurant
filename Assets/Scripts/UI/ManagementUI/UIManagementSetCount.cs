using TMPro;
using UnityEngine;

public class UIManagementEquipSlot : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _nameText;
    [SerializeField] private UIFoodType _foodType;


    public void SetData(string kind, string id, string korean, FoodType foodType)
    {
        PandaEnglish.BindData(_nameText, kind, id, "name", korean);
        _foodType.SetFoodType(foodType);
    }

    public void SetData(string text, FoodType foodType)
    {
        _nameText.SetText(text);
        _foodType.SetFoodType(foodType);
    }

}
