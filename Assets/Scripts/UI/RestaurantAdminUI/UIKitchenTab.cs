using UnityEngine;
using UnityEngine.UI;

public class UIKitchenTab : UIRestaurantAdminTab
{
    [Header("Components")]
    [SerializeField] private UIKitchen _uiKitchen;

    [Space]
    [Header("Slots")]
    [SerializeField] private UITabSlot _slotPrefab;
    [SerializeField] private Transform _slotParent;

    private UITabSlot[] _slots;
    private ERestaurantFloorType _floorType;
    private bool _isInitialized = false;
    private bool _isFloorTypeInitialized = false;

    // 성능 최적화를 위한 캐시 변수들
    private readonly string[] _typeStringCache = new string[(int)KitchenUtensilType.Length];

    public override void Init()
    {
        if (_isInitialized) return;

        int typeCount = (int)KitchenUtensilType.Length;
        _slots = new UITabSlot[typeCount];

        // 문자열 캐싱 - 한 번만 생성
        for (int i = 0; i < typeCount; i++)
        {
            _typeStringCache[i] = Utility.KitchenUtensilTypeStringConverter((KitchenUtensilType)i);
        }

        // 슬롯 초기화
        for (int i = 0; i < typeCount; i++)
        {
            int index = i;
            UITabSlot slot = Instantiate(_slotPrefab, _slotParent);
            _slots[index] = slot;
            slot.Init(() => OnSlotClicked(index));
            slot.name = $"KitchenTabSlot{i + 1}";
        }

        UserInfo.OnChangeKitchenUtensilHandler += UpdateUIOptimized;
        _isInitialized = true;
    }

    public override void SetAttention()
    {
        UpdateUI();
    }

    public override void SetNotAttention()
    {
        // 필요시 구현
    }

    public void ShowUIKitchen(KitchenUtensilType type)
    {
        _uiKitchen.ShowUIKitchen(_floorType, type);
    }

    public override void UpdateUI()
    {
        UpdateUIOptimized(ERestaurantFloorType.Floor1, KitchenUtensilType.Burner1);
    }

    // Normal data events and display-only previews use the same slot refresh path.
    private void UpdateUIOptimized(ERestaurantFloorType floor, KitchenUtensilType type)
    {
        RefreshSlots(currentType => UserInfo.GetEquipKitchenUtensil(UserInfo.CurrentStage, _floorType, currentType));
    }

    public void SetLocalizedPresentation(ERestaurantFloorType floor, System.Func<KitchenUtensilType, BasicData> equippedItem)
    {
        _floorType = floor;
        _isFloorTypeInitialized = true;
        UpdateTabBackground(floor);
        RefreshSlots(equippedItem);
    }

    private void RefreshSlots(System.Func<KitchenUtensilType, BasicData> equippedItem)
    {
        if (!_isInitialized) return;

        int typeCount = (int)KitchenUtensilType.Length;
        for (int i = 0; i < typeCount; i++)
        {
            KitchenUtensilType currentType = (KitchenUtensilType)i;
            BasicData newData = equippedItem(currentType);
            Sprite newSprite = newData?.ThumbnailSprite;
            _slots[i].UpdateUI(newSprite, _typeStringCache[i]);
            PandaEnglish.BindResolver(_slots[i].TypeText, "category.kitchen:" + currentType, () => Utility.KitchenUtensilTypeStringConverter(currentType));
        }
    }

    public override void ChangeFloorType(ERestaurantFloorType floorType)
    {
        if (_isFloorTypeInitialized && _floorType == floorType)
            return;

        _isFloorTypeInitialized = true;
        _floorType = floorType;
        UpdateTabBackground(floorType);
        UpdateUI();
    }


    private void OnSlotClicked(int index)
    {
        _uiKitchen.ShowUIKitchen(_floorType, (KitchenUtensilType)index);
    }

    private void OnDestroy()
    {
        UserInfo.OnChangeKitchenUtensilHandler -= UpdateUIOptimized;
    }
}
