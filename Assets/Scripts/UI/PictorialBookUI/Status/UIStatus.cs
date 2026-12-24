using System.Collections.Generic;
using UnityEngine;

public class UIStatus : MonoBehaviour
{
    [SerializeField] private UIStatusPreview _statusPreview;


    [Space]
    [Header("Slots")]
    [SerializeField] private RectTransform _slotParent;
    [SerializeField] private UIStatusSlot _slotPrefab;

    private List<UIStatusSlot> _slots = new List<UIStatusSlot>();
    private bool _initialized;


    public void Init()
    {
        if (_initialized) return;
        using var sample = new BookSample("Status.Init");
        _statusPreview.Init();
        for (int i = 0; i < (int)UpgradeType.Length; ++i)
        {
            UpgradeType upgradeType = (UpgradeType)i;
            UIStatusSlot slot;
            using (new BookSample("Status.Instantiate")) slot = Instantiate(_slotPrefab, _slotParent);
            slot.Init(OnButtonClicked);
            using (new BookSample("Status.SetData")) slot.SetData(upgradeType);

            _slots.Add(slot);
        }
        _initialized = true;
    }

    internal void PrepareTab()
    {
        if (!_initialized) Init();
        else RefreshSlots();
    }


    public void UpdateUI()
    {
        _statusPreview.UpdateUI();
        RefreshSlots();
    }

    private void RefreshSlots()
    {
        for (int i = 0, cnt = _slots.Count; i < cnt; ++i)
        {
            using (new BookSample("Status.UpdateUI")) _slots[i].UpdateUI();
        }
    }

    public void Show()
    {
        _statusPreview.SetData(UpgradeType.UPGRADE01); // Default to the first upgrade type
    }


    private void OnButtonClicked(UpgradeType upgradeType)
    {
        _statusPreview.SetData(upgradeType);
    }
}
