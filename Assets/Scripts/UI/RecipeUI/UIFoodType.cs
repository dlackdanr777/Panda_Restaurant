using UnityEngine;

public class UIFoodType : MonoBehaviour
{
    public enum DisplayMode
    {
        IconAndName = 0,
        IconOnly = 1,
    }

    [SerializeField] private UIImageAndText _foodTypeImage;
    [SerializeField] private Sprite _cozySprite;
    [SerializeField] private Sprite _vintageSprite;
    [SerializeField] private Sprite _naturalSprite;
    [SerializeField] private Sprite _tropicalSprite;
    [SerializeField] private Sprite _modernSprite;
    [SerializeField] private Sprite _luxurySprite;
    [SerializeField] private Sprite _traditionalSprite;
    [SerializeField] private DisplayMode _displayMode = DisplayMode.IconAndName;

    private FoodType _foodType = FoodType.Length;
    private bool _contentRevealed = true;
    public FoodType FoodType => _foodType;

    public void SetFoodType(FoodType type)
    {
        _foodType = type;
        RefreshDisplay();
    }

    // The owning card retains its existing question-mark/lock disclosure policy.
    public void SetContentRevealed(bool revealed)
    {
        _contentRevealed = revealed;
        RefreshDisplay();
    }

    private void RefreshDisplay()
    {
        Sprite sprite = GetSprite(_foodType);
        bool visible = _contentRevealed && sprite != null;
        if (_foodTypeImage != null)
        {
            _foodTypeImage.SetSprite(visible ? sprite : null);
            var image = _foodTypeImage.Image;
            if (image != null)
            {
                image.preserveAspect = true;
                image.raycastTarget = false;
                image.enabled = visible;
            }

            var text = _foodTypeImage.Text;
            if (text != null)
            {
                text.raycastTarget = false;
                bool showName = visible && _displayMode == DisplayMode.IconAndName;
                if (showName)
                {
                    text.enabled = true;
                    FoodType shownType = _foodType;
                    PandaEnglish.BindResolver(text, "category.food:" + shownType,
                        () => Utility.FoodTypeStringConverter(shownType));
                }
                else
                {
                    PandaEnglish.Clear(text);
                    text.enabled = false;
                }
            }
        }
        if (gameObject.activeSelf != visible)
            gameObject.SetActive(visible);
    }

    private Sprite GetSprite(FoodType type)
    {
        switch (type)
        {
            case FoodType.Cozy: return _cozySprite;
            case FoodType.Vintage: return _vintageSprite;
            case FoodType.Natural: return _naturalSprite;
            case FoodType.Tropical: return _tropicalSprite;
            case FoodType.Modern: return _modernSprite;
            case FoodType.Luxury: return _luxurySprite;
            case FoodType.Traditional: return _traditionalSprite;
            default: return null;
        }
    }
}
