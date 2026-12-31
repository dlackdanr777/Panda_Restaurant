using Muks.Tween;
using NUnit.Framework.Constraints;
using TMPro;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.UI;

public class UIPictorialBookGachaItemView : MonoBehaviour
{
    [Header("Components")]
    [SerializeField] private GameObject _blackImage;
    [SerializeField] private ParticleSystem _flashEffect;
    [SerializeField] private Image _specialFrameImage;
    [SerializeField] private Image _uniqueFrameImage;
    [SerializeField] private Image _rareFrameImage;
    [SerializeField] private Image _normalFrameImage;
    [SerializeField] private Image _itemImage;
    [SerializeField] private UIItemStar _itemStar;
    [SerializeField] private UIImageFillAmount _giveItemFillAmount;
    [SerializeField] private TextMeshProUGUI _itemCountText;
    [SerializeField] private TextMeshProUGUI _itemNameText;
    [SerializeField] private TextMeshProUGUI _descriptionText;
    [SerializeField] private TextMeshProUGUI _effectDescriptionText;
    [SerializeField] private UIImageAndText _addScoreLayout;
    [SerializeField] private UIImageAndText _tipPerMinuteLayout;
    [SerializeField] private UIButtonAndText _upgradeButton;
    [SerializeField] private UITextAndText _giveCountGroup;

    [Space]
    [Header("Audios")]
    [SerializeField] private AudioClip _upgradeSound;


    private GachaItemData _data;


    public void Init()
    {
        _upgradeButton.AddListener(OnUpgradeButtonClicked);
    }


    public void SetData(GachaItemData data)
    {
        _data = data;
        UpdateData();

        _itemImage.TweenStop();
        _itemImage.transform.localScale = new Vector3(1.2f, 1.2f, 1.2f);
        Color itemColor = UserInfo.IsGiveGachaItem(data.Id) ? Utility.GetColor(ColorType.Give) : Utility.GetColor(ColorType.NoGive);
        itemColor.a = 0;
        _itemImage.color = itemColor;
        _itemImage.TweenAlpha(1, 0.25f, Ease.OutQuint);
        _itemImage.TweenScale(Vector3.one, 0.25f, Ease.OutBack);
    }

    public void ChoiceView()
    {
        if (_data == null)
            return;

        UpdateData();

        _itemImage.TweenStop();
        _itemImage.transform.localScale = new Vector3(1.2f, 1.2f, 1.2f);
        Color itemColor = UserInfo.IsGiveGachaItem(_data.Id) ? Utility.GetColor(ColorType.Give) : Utility.GetColor(ColorType.NoGive);
        itemColor.a = 0;
        _itemImage.color = itemColor;
        _itemImage.TweenAlpha(1, 0.25f, Ease.OutQuint);
        _itemImage.TweenScale(Vector3.one, 0.25f, Ease.OutBack);
    }

    private void UpgradeView()
    {
        UpdateData();

        _itemImage.TweenStop();
        _itemImage.transform.localScale = new Vector3(1f, 1f, 1f);
        _itemImage.TweenScale(new Vector3(0.9f, 0.9f, 0.9f), 0.35f, Ease.OutBack);
        _itemImage.TweenScale(Vector3.one, 0.15f, Ease.OutBack);
        PandaEnglish.BindData(_descriptionText, "item", _data.Id, "description", _data.Description);
    }


    private void UpdateData()
    {
        if (_data == null)
        {
            _blackImage.gameObject.SetActive(true);
            _itemImage.gameObject.SetActive(false);
            _addScoreLayout.gameObject.SetActive(false);
            _tipPerMinuteLayout.gameObject.SetActive(false);
            _giveItemFillAmount.SetActive(false);
            _upgradeButton.gameObject.SetActive(false);
            _giveCountGroup.gameObject.SetActive(false);
            SetStar(Rank.Length);
            PandaEnglish.Clear(_itemNameText);
            PandaEnglish.Clear(_descriptionText);
            PandaEnglish.Clear(_effectDescriptionText);
            PandaEnglish.Clear(_itemCountText);
            _data = null;
            return;
        }

        bool shownOwned = UserInfo.IsGiveGachaItem(_data);
        if (shownOwned)
        {
            _blackImage.gameObject.SetActive(false);
            _giveItemFillAmount.SetActive(true);
            _upgradeButton.gameObject.SetActive(true);
            _giveCountGroup.gameObject.SetActive(true);
            int requiredItemCount = UserInfo.GetUpgradeRequiredItemCount(_data);
            int giveItemCount = UserInfo.GetGiveItemCount(_data);
            int level = UserInfo.GetGachaItemLevel(_data);
            _giveCountGroup.SetText1(giveItemCount.ToString());
            SetUpgradeCountPresentation(_data, requiredItemCount, giveItemCount);
            _giveItemFillAmount.SetFillAmount(requiredItemCount == 0 ? 1 : giveItemCount <= 0 ? 0 : (float)giveItemCount / requiredItemCount);
            if (UserInfo.IsGachaItemUpgradeEnabled(_data))
            {
                _upgradeButton.SetText(level <= 0 ? "Lv.Max" : "Lv." + level);
                _upgradeButton.Interactable(UserInfo.IsGachaItemUpgradeRequirementMet(_data));
            }
            else
            {
                _upgradeButton.SetText(level <= 0 ? "Lv.Max" : "Lv." + level);
                _upgradeButton.Interactable(false);
            }

        }
        else
        {
            _blackImage.gameObject.SetActive(true);
            _giveItemFillAmount.SetActive(false);
            _upgradeButton.gameObject.SetActive(false);
            _giveCountGroup.gameObject.SetActive(false);
            PandaEnglish.Clear(_itemNameText, "???");
        }

        _itemImage.gameObject.SetActive(true);
        _addScoreLayout.gameObject.SetActive(true);
        _tipPerMinuteLayout.gameObject.SetActive(true);

        SetLocalizedPresentation(_data, UserInfo.GetGachaItemLevel(_data), UserInfo.IsGachaItemMaxLevel(_data), shownOwned);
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

    private void OnUpgradeButtonClicked()
    {
        if (_data == null)
            throw new System.Exception("아이템이 null인 상태로 강화 버튼을 클릭했습니다.");

        if (UserInfo.UpgradeGachaItem(_data))
        {
            SoundManager.Instance.PlayEffectAudio(EffectType.UI, _upgradeSound);
            _flashEffect.Emit(1);
            UpgradeView();
        }
        else
        {
            PopupManager.Instance.ShowDisplayText(() => PandaEnglish.Text("item.upgrade.error", "알 수 없는 오류 발생"));
        }
    }
    

    public void SetLocalizedPresentation(GachaItemData data, int level, bool isMaxLevel, bool owned)
    {
        if (owned) PandaEnglish.BindData(_itemNameText,"item",data.Id,"name",data.Name);
        else PandaEnglish.Clear(_itemNameText,"???");
        PandaEnglish.BindData(_descriptionText,"item",data.Id,"description",data.Description);
        PandaEnglish.BindResolver(_effectDescriptionText,"item:"+data.Id+":effect",()=>Utility.GetGachaItemEffectDescription(data,level<=0?1:level,isMaxLevel));
    }

    public void SetUpgradeCountPresentation(GachaItemData data,int requiredItemCount,int giveItemCount)
    {
            PandaEnglish.Bind(_itemCountText, "item:" + data.Id + ":upgrade", requiredItemCount == 0 ? "item.upgrade.max" : requiredItemCount <= giveItemCount ? "item.upgrade.available" : "item.upgrade.quantity",
                requiredItemCount == 0 ? "최대 업그레이드" : requiredItemCount <= giveItemCount ? "업그레이드" : "{0}/{1}", giveItemCount, requiredItemCount);
    }
}
