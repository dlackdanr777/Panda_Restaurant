using System;
using UnityEngine;

public class UIRestaurantAdminFoodTypeSlot : UIRestaurantAdminSlot
{
    [Space]
    [Header("Recipe")]
    [SerializeField] private UIFoodType _uiFoodType;

    public void SetFoodType(FoodType foodType)
    {
        _uiFoodType.SetContentRevealed(ContentRevealed);
        _uiFoodType.SetFoodType(foodType);
    }

    protected override void OnContentVisibilityChanged(bool revealed)
    {
        if (_uiFoodType != null)
            _uiFoodType.SetContentRevealed(revealed);
    }
}
