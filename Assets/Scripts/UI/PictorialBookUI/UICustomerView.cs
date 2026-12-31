using JetBrains.Annotations;
using Muks.Tween;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UICustomerView : MonoBehaviour
{
    private enum CustomerEffectType
    {
        OrderFood1,
        OrderFood2,
        OrderFood3,
        Effect,
        Length,
    }

    [Header("Components")]
    [SerializeField] private UICustomerBlackImage _blackImage;
    [SerializeField] private Image _specialFrameImage;
    [SerializeField] private Image _gatecrasherFrameImage;
    [SerializeField] private Image _normalSkinFrameImage;
    [SerializeField] private Image _rareSkinFrameImage;
    [SerializeField] private Image _uniqueSkinFrameImage;
    [SerializeField] private Image _specialSkinFrameImage;


    [SerializeField] private Image _npcImage;
    [SerializeField] private UITextAndText _visitCountGroup;
    [SerializeField] private TextMeshProUGUI _npcNameText;
    [SerializeField] private TextMeshProUGUI _tendencyTypeText;
    [SerializeField] private TextMeshProUGUI _descriptionText;
    [SerializeField] private TextMeshProUGUI _effectTitle;
    [SerializeField] private TextMeshProUGUI _effectDescription;
    [SerializeField] private ButtonPressEffect _effectLeftArrowButton;
    [SerializeField] private ButtonPressEffect _effectRightArrowButton;
    [SerializeField] private ButtonPressEffect _skinButton;
    [SerializeField] private Material _grayMat;

    [Space]
    [Header("OrderFood Slot Options")]
    [SerializeField] private RectTransform _orderFoodParent1;
    [SerializeField] private RectTransform _orderFoodParent2;
    [SerializeField] private RectTransform _orderFoodParent3;
    [SerializeField] private UIOrderFoodSlot _orderFoodSlotPrefab;


    [Space]
    [Header("Test Options")]
    [SerializeField] private Button _testButton;

    private CustomerData _data;
    private CustomerEffectType _effectType;
    private List<UIOrderFoodSlot> _orderFoodSlotList = new List<UIOrderFoodSlot>();

    private Vector2 _originalSize;
    private Vector3 _originalPosition;

    private UICustomerPictorialBook _uiCustomerPictorialBook;
    private bool _initialized;

    public void Init(UICustomerPictorialBook uiCustomerPictorialBook)
    {
        if (_initialized) return;
        _initialized = true;
        _uiCustomerPictorialBook = uiCustomerPictorialBook;
        _originalSize = _npcImage.rectTransform.sizeDelta;
        _originalPosition = _npcImage.rectTransform.anchoredPosition;

        _blackImage.Init();
        _blackImage.gameObject.SetActive(false);
        CreateFoodSlot(3, _orderFoodParent1);
        CreateFoodSlot(3, _orderFoodParent2);
        CreateFoodSlot(3, _orderFoodParent3);

        _effectLeftArrowButton.AddListener(() => OnArrowButtonClicked(-1));
        _effectRightArrowButton.AddListener(() => OnArrowButtonClicked(1));
        void CreateFoodSlot(int count, Transform parent)
        {
            for (int i = 0; i < count; ++i)
            {
                UIOrderFoodSlot slot = Instantiate(_orderFoodSlotPrefab, parent);
                slot.gameObject.SetActive(false);
                _orderFoodSlotList.Add(slot);
            }
        }

        _skinButton.AddListener(ShowSkinView);
        _testButton.onClick.AddListener(AddVisitCount);

    }

    public void UpdateUI()
    {
        SetData(_data);
    }


    // Presentation only; ownership/account lookup remains in SetData.
    public void SetUnknownPresentation()
    {
        PandaEnglish.Bind(_npcNameText, "customer.unknown", "customer.unknown", "???");
        PandaEnglish.Bind(_tendencyTypeText, "customer.unknown", "customer.unknown", "???");
        PandaEnglish.Bind(_descriptionText, "customer.unknown", "customer.unknown", "???");
        PandaEnglish.Bind(_effectDescription, "customer.unknown", "customer.unknown", "???");
    }

    public void SetData(CustomerData data)
    {
        _blackImage.gameObject.SetActive(false);
        if (data == null)
        {
            _npcImage.gameObject.SetActive(false);
            _effectTitle.gameObject.SetActive(false);
            _visitCountGroup.gameObject.SetActive(false);
            _tendencyTypeText.gameObject.SetActive(false);
            _normalSkinFrameImage.gameObject.SetActive(true);
            _effectLeftArrowButton.gameObject.SetActive(false);
            _effectRightArrowButton.gameObject.SetActive(false);
            PandaEnglish.Clear(_npcNameText);
            PandaEnglish.Clear(_tendencyTypeText);
            PandaEnglish.Clear(_descriptionText);
            PandaEnglish.Clear(_effectDescription);
            SetScaleImage(1);
            _data = null;
            return;
        }
        _data = data;

        _npcImage.gameObject.SetActive(true);
        _effectTitle.gameObject.SetActive(true);
        _tendencyTypeText.gameObject.SetActive(!(data is GatecrasherCustomerData));

        CustomerSkinData skinData = UserInfo.GetEquipCustomerSkin(data.Id);
        Sprite customerSprite = null;
        string nameText = string.Empty;
        string description = string.Empty;
        if (skinData == null)
        {
            customerSprite = data.ThumbnailSprite;
            nameText = data.Name;
            description = data.Description;
        }
        else
        {
            customerSprite = skinData.Sprite;
            nameText = skinData.Name;
            description = skinData.Description;
        }
        _npcImage.sprite = customerSprite;

        UpdateFrame(_data, skinData);

        Color imageColor = Color.white;
        if (!UserInfo.GetCustomerEnableState(data))
        {
            _visitCountGroup.gameObject.SetActive(false);
            _blackImage.gameObject.SetActive(true);
            _blackImage.SetData(data);
            HideOrderFoodSlots();
            SetUnknownPresentation();

            imageColor = Utility.GetColor(ColorType.NoGive);

        }
        else
        {
            int visitCount = UserInfo.GetVisitedCustomerCount(data);

            if (visitCount <= 0)
            {
                _visitCountGroup.gameObject.SetActive(true);
                _visitCountGroup.SetText1(visitCount.ToString());

                imageColor = Utility.GetColor(ColorType.NoGive);
                SetOrderFood(data);
                PandaEnglish.Bind(_npcNameText, "customer.unknown", "customer.unknown", "???");
                PandaEnglish.Bind(_tendencyTypeText, "customer.unknown", "customer.unknown", "???");
                PandaEnglish.BindData(_descriptionText, skinData == null ? "customer" : "customerskin", skinData == null ? data.Id : skinData.Id, "description", description);
            }

            else
            {
                _visitCountGroup.gameObject.SetActive(true);
                _visitCountGroup.SetText1(visitCount.ToString());
                SetOrderFood(data);

                imageColor = Utility.GetColor(ColorType.Give);
                PandaEnglish.BindData(_npcNameText, skinData == null ? "customer" : "customerskin", skinData == null ? data.Id : skinData.Id, "name", nameText);
                PandaEnglish.BindData(_descriptionText, skinData == null ? "customer" : "customerskin", skinData == null ? data.Id : skinData.Id, "description", description);

                if (data is NormalCustomerData)
                {
                    NormalCustomerData normalData = (NormalCustomerData)data;
                    PandaEnglish.BindResolver(_tendencyTypeText, "customer.tendency:" + data.Id, () => Utility.GetTendencyTypeToStr(normalData.TendencyType));
                }
                else
                {
                    PandaEnglish.Clear(_tendencyTypeText);
                }

                PandaEnglish.BindResolver(_effectDescription, "customer.effect:" + data.Id, () => Utility.GetCustomerEffectDescription(data));

            }
        }


        _npcImage.TweenStop();
        imageColor.a = 0;
        _npcImage.color = imageColor;
        _npcImage.transform.localScale = new Vector3(1.2f, 1.2f, 1.2f);
        _npcImage.TweenAlpha(1, 0.25f, Ease.OutQuint);
        _npcImage.TweenScale(Vector3.one, 0.25f, Ease.OutBack);

        SetEffectGroup(data);
    }


    public void ChoiceView()
    {
        // if (_data == null)
        //     return;

        // _npcImage.TweenStop();
        // Color npcColor = UserInfo.GetCustomerEnableState(_data) ? Utility.GetColor(ColorType.Give) : Utility.GetColor(ColorType.NoGive);
        // npcColor.a = 0;
        // _npcImage.color = npcColor;
        // _npcImage.transform.localScale = new Vector3(1.2f, 1.2f, 1.2f);
        // _npcImage.TweenAlpha(1, 0.25f, Ease.OutQuint);
        // _npcImage.TweenScale(Vector3.one, 0.25f, Ease.OutBack);
    }

    public void SetScaleImage(float scale, float offset = 0)
    {
        Vector2 newSize = _originalSize * scale;
        float heightDifference = (newSize.y - _originalSize.y) / 2;

        Vector3 newPosition = new Vector3(
            _originalPosition.x,
            _originalPosition.y + heightDifference - offset,
            _originalPosition.z
        );

        _npcImage.rectTransform.sizeDelta = newSize;
        _npcImage.rectTransform.anchoredPosition = newPosition;
    }


    private void ShowSkinView()
    {
        if (_data == null)
        {
            DebugLog.LogError("스킨 뷰를 열 수 없습니다. 고객 데이터가 없습니다.");
            PopupManager.Instance.ShowPopup(() => PandaEnglish.Text("customer.error.title", "\uc624\ub958 \ubc1c\uc0dd"), () => PandaEnglish.Text("customer.error.noData", "\uc2a4\ud0a8 \ubdf0\ub97c \uc5f4 \uc218 \uc5c6\uc2b5\ub2c8\ub2e4. \uace0\uac1d \ub370\uc774\ud130\uac00 \uc5c6\uc2b5\ub2c8\ub2e4."));
            return;
        }

        if (_data is NormalCustomerData normalData)
        {
            _uiCustomerPictorialBook.ShowSkinView(normalData);
        }
    }


    private void HideOrderFoodSlots()
    {
        for (int i = 0, cnt = _orderFoodSlotList.Count; i < cnt; ++i)
        {
            _orderFoodSlotList[i].gameObject.SetActive(false);
        }
    }


    private void SetOrderFood(CustomerData data)
    {
        HideOrderFoodSlots();
        if (!(data is NormalCustomerData))
            return;

        NormalCustomerData normalData = (NormalCustomerData)data;
        if (!UserInfo.GetCustomerEnableState(data))
        {
            DebugLog.Log(data.Id);
            return;
        }

        int visitCount = UserInfo.GetVisitedCustomerCount(data);

        SetOrderFoodSlot(normalData.RequiredDish, true, string.Empty);
        Dictionary<int, string> visitCountFoodDic = normalData.GetVisitCountFoodDic();
        foreach (var food in visitCountFoodDic)
        {
            SetOrderFoodSlot(food.Value, food.Key <= visitCount, string.Empty, food.Key);
        }
    }


    private void SetOrderFoodSlot(string foodId, bool isUnlock, string lockText, int requiredVisits = 0)
    {
        if (string.IsNullOrWhiteSpace(foodId))
        {
            DebugLog.LogError("해당 음식의 id값이 없습니다: " + foodId);
            return;
        }

        FoodData foodData = FoodDataManager.Instance.GetFoodData(foodId);

        if (foodData == null)
        {
            throw new System.Exception("해당 음식의 데이터가 없습니다: " + foodId);
        }

        foreach (UIOrderFoodSlot slot in _orderFoodSlotList)
        {
            if (slot.gameObject.activeSelf)
                continue;

            slot.gameObject.SetActive(true);
            slot.SetSprite(foodData.Sprite);
            slot.SetMaterial(UserInfo.IsGiveRecipe(foodData) ? null : _grayMat);
            slot.SetColor(UserInfo.IsGiveRecipe(foodData) ? Utility.GetColor(ColorType.Give) : Utility.GetColor(ColorType.NoGive));

            if (isUnlock)
            {
                slot.DisableLockGroup();

            }
            else
            {
                slot.EnableLockGroup(lockText, requiredVisits);
            }

            return;
        }

        throw new System.Exception("주문 슬롯이 부족합니다.");
    }

    private void SetEffectGroup(CustomerData data)
    {
        if (!UserInfo.GetCustomerEnableState(data))
        {
            _effectTitle.gameObject.SetActive(false);
            _effectDescription.gameObject.SetActive(false);
            _orderFoodParent1.gameObject.SetActive(false);
            _orderFoodParent2.gameObject.SetActive(false);
            _orderFoodParent3.gameObject.SetActive(false);
            _effectLeftArrowButton.gameObject.SetActive(false);
            _effectRightArrowButton.gameObject.SetActive(false);
            return;
        }

        // int visitCount = UserInfo.GetVisitedCustomerCount(data);

        // if(visitCount <= 0)
        // {
        //     _effectTitle.gameObject.SetActive(true);
        //     _effectDescription.gameObject.SetActive(false);
        //     _effectLeftArrowButton.gameObject.SetActive(false);
        //     _effectRightArrowButton.gameObject.SetActive(false);

        //     _effectTitle.SetText("???");
        //     return;
        // }

        _effectTitle.gameObject.SetActive(true);
        if (data is GatecrasherCustomerData)
        {
            _effectDescription.gameObject.SetActive(false);
            _orderFoodParent1.gameObject.SetActive(false);
            _orderFoodParent2.gameObject.SetActive(false);
            _orderFoodParent3.gameObject.SetActive(false);
            _effectLeftArrowButton.gameObject.SetActive(false);
            _effectRightArrowButton.gameObject.SetActive(false);
            ChangeEffectGroup(CustomerEffectType.Effect);
            return;
        }

        else if (data is SpecialCustomerData)
        {
            _effectLeftArrowButton.gameObject.SetActive(false);
            _effectRightArrowButton.gameObject.SetActive(false);
            ChangeEffectGroup(CustomerEffectType.Effect);
            return;
        }

        else if (data is NormalCustomerData)
        {
            _effectLeftArrowButton.gameObject.SetActive(true);
            _effectRightArrowButton.gameObject.SetActive(true);
            ChangeEffectGroup(CustomerEffectType.OrderFood1);
            return;
        }
    }

    private void OnArrowButtonClicked(int dir)
    {
        if (dir == 0)
            return;

        int typeIndex = (int)_effectType + dir;
        typeIndex %= (int)CustomerEffectType.Effect;
        if (typeIndex < 0)
            typeIndex = (int)CustomerEffectType.Effect - 1;

        if ((int)CustomerEffectType.OrderFood2 == typeIndex)
        {
            int childActiveCount = 0;
            foreach (Transform child in _orderFoodParent2)
            {
                if (child.gameObject.activeSelf)
                    childActiveCount++;
            }
            if (dir <= -1 && childActiveCount == 0)
            {
                typeIndex = (int)CustomerEffectType.OrderFood1;
            }
            else if (1 <= dir && childActiveCount == 0)
            {
                typeIndex = (int)CustomerEffectType.OrderFood3;
                //typeIndex = (int)CustomerEffectType.Effect; 스킬 효과 삭제
            }
        }

        ChangeEffectGroup((CustomerEffectType)typeIndex);
    }

    private void ChangeEffectGroup(CustomerEffectType type)
    {
        _effectType = type;
        switch (type)
        {
            case CustomerEffectType.OrderFood1:
                _orderFoodParent1.gameObject.SetActive(true);
                _orderFoodParent2.gameObject.SetActive(false);
                _orderFoodParent3.gameObject.SetActive(false);
                _effectDescription.gameObject.SetActive(false);
                PandaEnglish.Bind(_effectTitle, "customer.orderDish.1", "customer.orderDish.1", "\uc8fc\ubb38 \uc694\ub9ac1");
                break;
            case CustomerEffectType.OrderFood2:
                _orderFoodParent2.gameObject.SetActive(true);
                _orderFoodParent1.gameObject.SetActive(false);
                _orderFoodParent3.gameObject.SetActive(false);
                _effectDescription.gameObject.SetActive(false);
                PandaEnglish.Bind(_effectTitle, "customer.orderDish.2", "customer.orderDish.2", "\uc8fc\ubb38 \uc694\ub9ac2");
                break;

            case CustomerEffectType.OrderFood3:
                _orderFoodParent3.gameObject.SetActive(true);
                _orderFoodParent1.gameObject.SetActive(false);
                _orderFoodParent2.gameObject.SetActive(false);
                _effectDescription.gameObject.SetActive(false);
                PandaEnglish.Bind(_effectTitle, "customer.orderDish.3", "customer.orderDish.3", "\uc8fc\ubb38 \uc694\ub9ac3");
                break;

            case CustomerEffectType.Effect:
                _effectDescription.gameObject.SetActive(true);
                _orderFoodParent1.gameObject.SetActive(false);
                _orderFoodParent2.gameObject.SetActive(false);
                _orderFoodParent3.gameObject.SetActive(false);
                PandaEnglish.Bind(_effectTitle, "customer.specialEffect", "customer.specialEffect", "\ud2b9\uc218 \ud6a8\uacfc");
                PandaEnglish.BindResolver(_effectDescription, "customer.effect:" + _data.Id, () => Utility.GetCustomerEffectDescription(_data));
                break;
        }
    }

    private void OnAddVisitEvent()
    {
        if (!gameObject.activeInHierarchy)
            return;

        if (_data == null)
        {
            DebugLog.LogError("고객 데이터가 없습니다.");
            return;
        }

        int visitCount = UserInfo.GetVisitedCustomerCount(_data);
        _visitCountGroup.SetText1(visitCount.ToString());
        SetOrderFood(_data);
    }


    //Test 관련 코드
    private void AddVisitCount()
    {
        if (_data == null)
        {
            DebugLog.LogError("고객 데이터가 없습니다.");
            return;
        }

        UserInfo.CustomerVisits(_data, 10);
        UserInfo.AddCustomerCount(10);
    }


     private void UpdateFrame(CustomerData data, SkinData skinData)
    {
        _normalSkinFrameImage.gameObject.SetActive(false);
        _rareSkinFrameImage.gameObject.SetActive(false);
        _uniqueSkinFrameImage.gameObject.SetActive(false);
        _specialSkinFrameImage.gameObject.SetActive(false);
        _specialFrameImage.gameObject.SetActive(false);
        _gatecrasherFrameImage.gameObject.SetActive(false);


        if (data is SpecialCustomerData)
        {
            _specialFrameImage.gameObject.SetActive(true);
            SetScaleImage(1);
        }

        else if (data is GatecrasherCustomerData)
        {
            _gatecrasherFrameImage.gameObject.SetActive(true);
            SetScaleImage(1);
        }

        else
        {
            if (skinData == null)
            {
                _normalSkinFrameImage.gameObject.SetActive(true);
            }
            else
            {
                switch (skinData.Rank)
                {
                    case Rank.Normal1:
                    case Rank.Normal2:
                        _normalSkinFrameImage.gameObject.SetActive(true);
                        break;

                    case Rank.Rare:
                        _rareSkinFrameImage.gameObject.SetActive(true);
                        break;
                    case Rank.Unique:
                        _uniqueSkinFrameImage.gameObject.SetActive(true);
                        break;
                    case Rank.Special:
                        _specialSkinFrameImage.gameObject.SetActive(true);
                        break;
                }
            }
            SetScaleImage(1.3f, 12);
        }
    }

    private void OnDestroy()
    {
        UserInfo.OnVisitedCustomerHandler -= OnAddVisitEvent;
        UserInfo.OnChangeCustomerSkinHandler -= UpdateUI;
    }
}
