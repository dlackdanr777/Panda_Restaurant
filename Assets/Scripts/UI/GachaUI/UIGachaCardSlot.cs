using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UIGachaCardSlot : MonoBehaviour
{
    [SerializeField] private Image _star1Frame;
    [SerializeField] private Image _star3Frame;
    [SerializeField] private Image _star4Frame;
    [SerializeField] private Image _star5Frame;
    [SerializeField] private Image _skinImage;
    [SerializeField] private TextMeshProUGUI _nameText;
    [SerializeField] private TextMeshProUGUI _descriptionText;
    [SerializeField] private TextMeshProUGUI _effectText;
    [SerializeField] private TextMeshProUGUI _typeText;

    [SerializeField] private UIItemStar _itemStar;

    public void InitPresentation()
    {
        if (GetComponentInChildren<GachaAcquisitionBadge>(true) == null)
            GachaAcquisitionBadge.BindFromLabel(transform, _nameText, false, _star1Frame.rectTransform);
    }

    // The slot reads only the saved acquisition output, never the current account or item grant path.
    public bool TrySetStaffAcquisitionResult(GachaStaffData data, StaffGachaAcquisitionItem item)
    {
        if (data == null || data.StaffData == null || item == null ||
            !string.Equals(data.Id, item.StaffId, System.StringComparison.Ordinal) ||
            !string.Equals(data.StaffData.Id, item.StaffId, System.StringComparison.Ordinal) ||
            data.Rank != item.Rank || data.StaffData.Rank != item.Rank)
        {
            ClearData();
            return false;
        }
        SetImage(data);
        UpdateFrame(data);
        SetName(data);
        PandaEnglish.Bind(_descriptionText, "gacha.result:" + data.Id, item.IsNew ? "gacha.acquired.new" : "gacha.acquired.duplicate", item.IsNew ? "신규 획득" : "중복 획득\n판다토큰 +{0}", item.PandaTokenReward);
        PandaEnglish.BindResolver(_effectText, "gacha:" + data.Id + ":effect", () => Utility.GetStaffEffectDescription(data.StaffData, 1));
        PandaEnglish.BindResolver(_typeText, "gacha:" + data.Id + ":type", () => GetDisplayRole(StaffDataManager.GetStaffGroupTypeFromData(data.StaffData)));
        _itemStar.SetStar(data.Rank);
        GachaAcquisitionBadge.BindFromLabel(transform, _nameText, item.IsNew, _star1Frame.rectTransform);
        return true;
    }



    public void SetData(GachaData data)
    {
        SetData(data, false);
    }

    public void SetData(GachaData data, bool isNew)
    {
        if (data == null)
        {
            DebugLog.LogError("가챠 결과 카드에 표시할 데이터가 없습니다.");
            ClearData();
            return;
        }
        
        SetImage(data);
        UpdateFrame(data);
        SetName(data);
        SetDescription(data);
        SetEffect(data);
        SetType(data);
        _itemStar.SetStar(data.Rank);
        GachaAcquisitionBadge.BindFromLabel(transform, _nameText, isNew, _star1Frame.rectTransform);
    }
    
    private void SetImage(GachaData data)
    {
        PandaLocalizedImage.SetSprite(_skinImage, data.ThumbnailSprite == null ? data.Sprite : data.ThumbnailSprite);
    }


    private void SetDescription(GachaData data)
    {
        PandaEnglish.BindData(_descriptionText, DataKind(data), data.Id, "description", data.Description ?? string.Empty);
    }


    private void SetName(GachaData data)
    {
        string kind = DataKind(data);
        string source = string.IsNullOrWhiteSpace(data.Name) ? data.Id : data.Name;
        PandaEnglish.BindResolver(_nameText, "gacha:" + kind + ":" + data.Id + ":name", () =>
            PandaEnglish.DataText(kind, data.Id, GetDisplayNameField(kind, data.Id), source));
    }

    private void SetEffect(GachaData data)
    {
        int level = 1;
        bool isMaxLevel = false;
        if (data is GachaItemData item)
        {
            level = UserInfo.GetGachaItemLevel(item);
            if (level <= 0) level = 1;
            isMaxLevel = UserInfo.IsGachaItemMaxLevel(item);
        }
        else if (data is GachaStaffData staff && staff.StaffData != null)
            level = UserInfo.IsGiveStaff(UserInfo.CurrentStage, staff.StaffData) ? UserInfo.GetStaffLevel(UserInfo.CurrentStage, staff.StaffData) : 1;
        SetLocalizedEffect(data, level, isMaxLevel);
    }

    public void SetLocalizedEffect(GachaData data, int level, bool isMaxLevel)
    {
        if (data is SkinData)
        {
            SkinData skinData = (SkinData)data;
            if (data is StaffSkinData staffSkinData)
            {
                PandaEnglish.BindResolver(_effectText, "gacha:" + data.Id + ":effect", () => Utility.GetStaffSkinEffectDescription(staffSkinData));
            }

            else if (data is CustomerSkinData customerSkinData)
            {
                PandaEnglish.BindResolver(_effectText, "gacha:" + data.Id + ":effect", () => Utility.GetCustomerSkinEffectDescription(customerSkinData));
            }

        }
        else if (data is GachaItemData itemData)
        {
            PandaEnglish.BindResolver(_effectText, "gacha:" + data.Id + ":effect", () => Utility.GetGachaItemEffectDescription(itemData, level, isMaxLevel));
        }
        else if (data is GachaStaffData staffGachaData && staffGachaData.StaffData != null)
        {
            PandaEnglish.BindResolver(_effectText, "gacha:" + data.Id + ":effect", () => Utility.GetStaffEffectDescription(staffGachaData.StaffData, level));
        }
        else
        {
            PandaEnglish.Clear(_effectText);
        }

    }


    private void SetType(GachaData data)
    {
        if (data is SkinData)
        {
            SkinData skinData = (SkinData)data;
            if (data is StaffSkinData)
            {

                StaffData staffData = StaffDataManager.Instance.GetStaffData(skinData.EquipId);

                if (staffData == null)
                {
                    DebugLog.LogError("해당 스킨의 스탭 데이터를 찾을 수 없습니다. 스킨ID: " + data.Id);
                    return;
                }

                PandaEnglish.BindResolver(_typeText, "gacha:" + data.Id + ":type", () => GetDisplayRole(StaffDataManager.GetStaffGroupTypeFromData(staffData)));
            }

            else if (data is CustomerSkinData)
            {
                CustomerData customerData = CustomerDataManager.Instance.GetCustomerData(skinData.EquipId);

                if (customerData == null)
                {
                    DebugLog.LogError("해당 스킨의 고객 데이터를 찾을 수 없습니다. 스킨ID: " + data.Id);
                    return;
                }

                SetCustomerTypePresentation();
            }
        }

        else if (data is GachaStaffData staffGachaData)
        {
            StaffData staffData = staffGachaData.StaffData;
            if (staffData == null)
            {
                PandaEnglish.Bind(_typeText, "gacha.type", "gacha.type.staff", "직원");
                return;
            }

            PandaEnglish.BindResolver(_typeText, "gacha:" + data.Id + ":type", () => GetDisplayRole(StaffDataManager.GetStaffGroupTypeFromData(staffData)));
        }
        else
        {
            PandaEnglish.BindResolver(_typeText, "gacha.type", () => GetDisplayCategory("item", "아이템"));
        }

    }


    private void UpdateFrame(GachaData data)
    {
        GachaCardHaloPolicy.Apply(_star4Frame, _star5Frame, data == null ? Rank.Normal1 : data.Rank);
        _star1Frame.gameObject.SetActive(false);
        _star3Frame.gameObject.SetActive(false);
        _star4Frame.gameObject.SetActive(false);
        _star5Frame.gameObject.SetActive(false);

        if (data == null)
        {
            _star1Frame.gameObject.SetActive(true);
        }
        else
        {
            switch (data.Rank)
            {
                case Rank.Normal1:
                case Rank.Normal2:
                    _star1Frame.gameObject.SetActive(true);
                    break;

                case Rank.Rare:
                    _star3Frame.gameObject.SetActive(true);
                    break;
                case Rank.Unique:
                    _star4Frame.gameObject.SetActive(true);
                    break;
                case Rank.Special:
                    _star5Frame.gameObject.SetActive(true);
                    break;
            }
        }
    }
    
    public void ChangeImagePivot()
    {
        Utility.ChangeImagePivot(_skinImage);
    }

    private void ClearData()
    {
        GachaAcquisitionBadge.BindFromLabel(transform, _nameText, false, _star1Frame.rectTransform);
        PandaLocalizedImage.SetSprite(_skinImage, null);
        PandaEnglish.Clear(_nameText);
        PandaEnglish.Clear(_descriptionText);
        PandaEnglish.Clear(_effectText);
        PandaEnglish.Clear(_typeText);
        UpdateFrame(null);
        _itemStar.SetStar(Rank.Normal1);
    }
    public static string GetDisplayNameField(string kind, string id)
    {
        // Keep the existing English canonical name. Compact Japanese is explicit per ID.
        if (PandaLocale.Current == "ja" || PandaLocale.Current == "zh-Hans" || PandaLocale.Current == "zh-Hant")
        {
            if (PandaLocale.HasTranslation(PandaLocale.Current, PandaEnglish.DataKey(kind, id, "cardName"))) return "cardName";
            if (PandaLocale.HasTranslation(PandaLocale.Current, PandaEnglish.DataKey(kind, id, "shortName"))) return "shortName";
        }
        return "name";
    }

    public static string GetDisplayRole(StaffGroupType type)
    {
        string key = "category.staffCard." + type;
        if ((PandaLocale.Current == "ja" || PandaLocale.Current == "zh-Hans" || PandaLocale.Current == "zh-Hant") && PandaLocale.HasTranslation(PandaLocale.Current, key))
            return PandaEnglish.Text(key, string.Empty);
        return Utility.StaffTypeStringConverter(type);
    }

    private static string DataKind(GachaData data)
    {
        if (data is GachaStaffData) return "staff";
        if (data is StaffSkinData) return "staffskin";
        if (data is CustomerSkinData) return "customerskin";
        if (data is GachaRecipeData) return "recipe";
        return "item";
    }

    private static string GetDisplayCategory(string kind, string korean)
    {
        string key = PandaLocale.Current == "ja" || PandaLocale.Current == "zh-Hans" || PandaLocale.Current == "zh-Hant" ? "gacha.type.card." + kind : "gacha.type." + kind;
        return PandaEnglish.Text(key, korean);
    }

    public void SetCustomerTypePresentation()
        => PandaEnglish.BindResolver(_typeText, "gacha.type", () => GetDisplayCategory("customer", "손님"));

}
