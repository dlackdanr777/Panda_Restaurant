using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UIItemPreview : MonoBehaviour
{
    [Header("Components")]
    [SerializeField] private Button _closeButton;
    [SerializeField] private Image _specialFrameImage;
    [SerializeField] private Image _uniqueFrameImage;
    [SerializeField] private Image _rareFrameImage;
    [SerializeField] private Image _normalFrameImage;
    [SerializeField] private Image _itemImage;
    [SerializeField] private UIItemStar _itemStar;
    [SerializeField] private TextMeshProUGUI _itemNameText;
    [SerializeField] private TextMeshProUGUI _descriptionText;
    [SerializeField] private TextMeshProUGUI _effectDescriptionText;
    [SerializeField] private UIImageAndText _addScoreLayout;
    [SerializeField] private UIImageAndText _tipPerMinuteLayout;




    private GachaItemData _data;


    public void Init()
    {
        _closeButton.onClick.AddListener(Hide);
        gameObject.SetActive(false);
    }


    public void Show(GachaItemData data)
    {
        _data = data;
        UpdateData();
        gameObject.SetActive(true);
    }
    public void Hide()
    {
        gameObject.SetActive(false);
    }




    private void UpdateData()
    {
        SetLocalizedPresentation(_data, UserInfo.GetGachaItemLevel(_data), UserInfo.IsGachaItemMaxLevel(_data));
        _addScoreLayout.SetText(_data.AddScore.ToString());
        _tipPerMinuteLayout.SetText(Utility.ConvertToMoney(_data.TipPerMinute));
        SetStar(_data.Rank);
        PandaLocalizedImage.SetSprite(_itemImage, _data.Sprite);
        Utility.ChangeImagePivot(_itemImage);
    }


    private void SetStar(Rank rank)
    {
        _itemStar.SetStar(rank);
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
    public void SetLocalizedPresentation(GachaItemData data, int level, bool isMaxLevel)
    {
        PandaEnglish.BindData(_itemNameText, "item", data.Id, "name", data.Name);
        PandaEnglish.BindData(_descriptionText, "item", data.Id, "description", data.Description);
        PandaEnglish.BindResolver(_effectDescriptionText, "item:"+data.Id+":effect", () => Utility.GetGachaItemEffectDescription(data,level<=0?1:level,isMaxLevel));
    }
}
