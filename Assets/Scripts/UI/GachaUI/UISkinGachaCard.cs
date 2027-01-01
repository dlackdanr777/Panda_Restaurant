using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UIGachaCard : MonoBehaviour
{
    [SerializeField] private RectTransform _rectTransform;
    [SerializeField] private Image _star1Frame;
    [SerializeField] private Image _star3Frame;
    [SerializeField] private Image _star4Frame;
    [SerializeField] private Image _star5Frame;
    [SerializeField] private Image _skinImage;
    [SerializeField] private TextMeshProUGUI _nameText;
    [SerializeField] private TextMeshProUGUI _descriptionText;
    [SerializeField] private TextMeshProUGUI _effectText;
    [SerializeField] private TextMeshProUGUI _typeText;
    [SerializeField] private Button _closeButton;

    [SerializeField] private UIItemStar _itemStar;

    private Vector3 _tmpScale;


    public void Init()
    {
        _tmpScale = _rectTransform.localScale;
        InitPresentation();
        if (_closeButton != null)
        {
            _closeButton.onClick.AddListener(OnCloseButtonClicked);
        }
    }

    public void InitPresentation()
    {
        if (GetComponentInChildren<GachaAcquisitionBadge>(true) == null)
            GachaAcquisitionBadge.BindFromLabel(transform, _nameText, false);
    }

    public void SetScale(float scale)
    {
        _rectTransform.localScale = Vector3.one * scale;
    }

    public void ResetScale()
    {
        _rectTransform.localScale = _tmpScale;
    }

    public void SetPosition(Vector3 position)
    {
        _rectTransform.anchoredPosition = position;
    }


    public void SetData(GachaData data)
    {
        BindData(data, true);
    }

    public void SetData(GachaData data, bool isNew)
    {
        BindData(data, true);
        GachaAcquisitionBadge.BindFromLabel(transform, _nameText, data != null && isNew);
    }

    private void BindData(GachaData data, bool showOwnedStaffEffect)
    {
        if (data == null)
        {
            DebugLog.LogError("가챠 카드에 표시할 데이터가 없습니다.");
            ClearData();
            return;
        }

        SetImage(data);
        UpdateFrame(data);
        SetName(data);
        SetDescription(data);
        SetEffect(data, showOwnedStaffEffect);
        SetType(data);
        _itemStar.SetStar(data.Rank);
        GachaAcquisitionBadge.BindFromLabel(transform, _nameText, false);
    }

    /// <summary>
    /// 계산이 완료된 직원 한 항목을 표시한다. 추첨, 지급, 재화 변경 및 저장은 수행하지 않는다.
    /// 기존 SetData도 설명 전체를 다시 쓰므로 카드 재사용 시 획득 문구가 남지 않는다.
    /// </summary>
    public bool TrySetStaffAcquisitionResult(
        GachaStaffData data, StaffGachaAcquisitionItem item, bool isTestPreview = false)
    {
        if (data == null || data.StaffData == null || item == null ||
            string.IsNullOrWhiteSpace(item.StaffId) ||
            !string.Equals(data.Id, item.StaffId, System.StringComparison.Ordinal) ||
            !string.Equals(data.StaffData.Id, item.StaffId, System.StringComparison.Ordinal) ||
            data.Rank != item.Rank || data.StaffData.Rank != item.Rank)
        {
            ClearData();
            return false;
        }

        // 획득 결과는 기존 상세 화면의 기본(Lv.1) 능력 문구를 사용한다.
        // 실제 계정의 보유 레벨을 조회하거나 미보유 정보를 가리지 않는다.
        BindData(data, false);
        GachaAcquisitionBadge.BindFromLabel(transform, _nameText, item.IsNew);
        string previewLabel = isTestPreview ? "[테스트 미리보기]\n" : string.Empty;
        PandaEnglish.BindResolver(_descriptionText, "gacha.result:" + data.Id, () => previewLabel +
            PandaEnglish.Format(item.IsNew ? "gacha.acquired.new" : "gacha.acquired.duplicate",
                item.IsNew ? "신규 획득" : "중복 획득\n판다토큰 +{0}", item.PandaTokenReward));
        return true;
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
        // Inspection shares the compact card name; full names remain in the pictorial book.
        // Resolve on every language change so missing variants fall back to the same ID's name.
        PandaEnglish.BindResolver(_nameText, kind + ":" + data.Id + ":cardName", () =>
            PandaEnglish.DataText(kind, data.Id, GetDisplayNameField(data), source));
    }

    private void SetEffect(GachaData data, bool showOwnedStaffEffect)
    {
        int level = 1;
        bool isMaxLevel = false;
        if (data is GachaItemData item)
        {
            level = UserInfo.GetGachaItemLevel(item);
            if (level <= 0) level = 1;
            isMaxLevel = UserInfo.IsGachaItemMaxLevel(item);
        }
        else if (showOwnedStaffEffect && data is GachaStaffData staff && staff.StaffData != null)
            level = UserInfo.IsGiveStaff(UserInfo.CurrentStage, staff.StaffData) ? UserInfo.GetStaffLevel(UserInfo.CurrentStage, staff.StaffData) : 1;
        SetLocalizedEffect(data, level, isMaxLevel);
    }

    public void SetLocalizedEffect(GachaData data, int level, bool isMaxLevel)
    {
        if (data is SkinData)
        {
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

                PandaEnglish.BindResolver(_typeText, "gacha:" + data.Id + ":type", () => Utility.StaffTypeStringConverter(StaffDataManager.GetStaffGroupTypeFromData(staffData)));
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

            PandaEnglish.BindResolver(_typeText, "gacha:" + data.Id + ":type", () => Utility.StaffTypeStringConverter(StaffDataManager.GetStaffGroupTypeFromData(staffData)));
        }
        else
        {
            PandaEnglish.Bind(_typeText, "gacha.type", "gacha.type.item", "아이템");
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
    
    private void OnCloseButtonClicked()
    {
        gameObject.SetActive(false);
    }

    private void ClearData()
    {
        GachaAcquisitionBadge.BindFromLabel(transform, _nameText, false);
        PandaLocalizedImage.SetSprite(_skinImage, null);
        PandaEnglish.Clear(_nameText);
        PandaEnglish.Clear(_descriptionText);
        PandaEnglish.Clear(_effectText);
        PandaEnglish.Clear(_typeText);
        UpdateFrame(null);
        _itemStar.SetStar(Rank.Normal1);
    }
    // Select only the current language's explicit compact form, then its canonical name.
    // The resolver repeats this selection after every language change.
    public static string GetDisplayNameField(GachaData data)
    {
        if (data == null || PandaLocale.Current == "ko") return "name";
        string language = PandaLocale.Current;
        string kind = DataKind(data);
        if (PandaLocale.HasTranslation(language, PandaEnglish.DataKey(kind, data.Id, "cardName"))) return "cardName";
        if (PandaLocale.HasTranslation(language, PandaEnglish.DataKey(kind, data.Id, "shortName"))) return "shortName";
        return "name";
    }

    private static string DataKind(GachaData data)
    {
        if (data is GachaStaffData) return "staff";
        if (data is StaffSkinData) return "staffskin";
        if (data is CustomerSkinData) return "customerskin";
        if (data is GachaRecipeData) return "recipe";
        return "item";
    }

    public void SetCustomerTypePresentation()
        => PandaEnglish.Bind(_typeText, "gacha.type", "gacha.type.customer", "손님");

}
