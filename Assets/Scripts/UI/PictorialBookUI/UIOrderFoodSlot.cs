using UnityEngine;
using UnityEngine.UI;

public class UIOrderFoodSlot : MonoBehaviour
{
    [SerializeField] private Image _image;
    [SerializeField] private UIImageAndText _lockGroup;

    public void SetSprite(Sprite sprite)
    {
        PandaLocalizedImage.SetSprite(_image, sprite);
        Utility.ChangeImagePivot(_image);
    }

    public void SetMaterial(Material material)
    {
        _image.material = material;
    }

    public void SetColor(Color color)
    {
        _image.color = color;
    }

    public void EnableLockGroup(string text, int requiredVisits = 0)
    {
        _lockGroup.gameObject.SetActive(true);
        if (requiredVisits > 0)
            PandaEnglish.Bind(_lockGroup.Text, "customer.visits:" + requiredVisits, "customer.visits", "\ubc29\ubb38 {0}\ud68c", Utility.SetStringColor(requiredVisits.ToString(), ColorType.Negative));
        else PandaEnglish.Clear(_lockGroup.Text, text);
    }

    public void DisableLockGroup()
    {
        _lockGroup.gameObject.SetActive(false);
    }
}
