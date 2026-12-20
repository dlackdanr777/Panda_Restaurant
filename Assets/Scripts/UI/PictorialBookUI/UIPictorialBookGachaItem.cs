using System.Collections.Generic;
using Muks.RecyclableScrollView;
using UnityEngine;
using UnityEngine.UI;

public class UIPictorialBookGachaItem : MonoBehaviour, IRowBinder
{
    [Header("Components")]
    [SerializeField] private UIPictorialBookGachaItemView _view;
    [SerializeField] private GameObject _alarm;

    [Space]
    [Header("Slot Options")]
    [SerializeField] private RectTransform _slotParent;
    [SerializeField] private UIPictorialBookGachaItemSlot _slotPrefab;


    private List<GachaItemData> _gachaItemDataList;
    private readonly List<UIPictorialBookGachaItemSlot> _slotList = new List<UIPictorialBookGachaItemSlot>();
    private RowRecycler _rows = new RowRecycler();
    private GridLayoutGroup _grid;
    private ScrollRect _scroll;
    private float _viewportHeight;
    private int _itemCount = -1;
    private int _totalRows;
    private bool _initialized;
    private bool _tabVisible;
    private bool _dirty = true;
    private bool _sortDirty;
    private bool _ownershipDirty;

    public void Init()
    {
        if (_initialized) return;
        using var sample = new BookSample("Gacha.Init");
        _initialized = true;
        _view.Init();
        _grid = _slotParent.GetComponent<GridLayoutGroup>();
        _scroll = _slotParent.GetComponentInParent<ScrollRect>(true);
        if (_scroll.content != _slotParent || !_scroll.viewport || _grid.constraint != GridLayoutGroup.Constraint.FixedColumnCount
            || _grid.startCorner != GridLayoutGroup.Corner.UpperLeft || _grid.startAxis != GridLayoutGroup.Axis.Horizontal
            || _grid.childAlignment != TextAnchor.UpperLeft)
            throw new System.InvalidOperationException("Pictorial book requires a top-left fixed-column grid.");

        // Keep the Inspector's grid metrics, but size the content for all rows, not just the pool.
        _grid.enabled = false;
        _slotParent.GetComponent<ContentSizeFitter>().enabled = false;
        BindSortedItems();
        _scroll.onValueChanged.AddListener(OnScroll);
        UserInfo.OnChangeGachaItemSortTypeHandler += OnChangeGachaItemSortTypeEvent;
        UserInfo.OnAddNotificationHandler += CheckItemNotification;
        UserInfo.OnRemoveNotificationHandler += CheckItemNotification;
    }
    

    public void ResetData()
    {
        _dirty = true;
    }


    public void ChoiceView()
    {
        _view.ChoiceView();
    }


    public void UpdateUI()
    {
        _ownershipDirty = _dirty = true;
    }

    internal void SetTabVisible(bool visible)
    {
        _tabVisible = visible;
        if (visible) RefreshVisible();
    }

    private void LateUpdate() => RefreshVisible();

    private void RefreshVisible()
    {
        if (!_initialized || !_tabVisible || !gameObject.activeInHierarchy) return;
        if (_itemCount != ItemManager.Instance.GetGachaItemDataList().Count) _sortDirty = _dirty = true;
        if (_sortDirty) BindSortedItems();
        else if (_viewportHeight != _scroll.viewport.rect.height) Resize();
        if (!_dirty) return;
        _dirty = false;
        if (_gachaItemDataList.Count > 0) _view.SetData(_gachaItemDataList[0]);
        if (!_ownershipDirty) return;
        _ownershipDirty = false;
        foreach (var slot in _slotList)
            if (slot.gameObject.activeSelf) slot.UpdateUI();
    }


    private void OnChangeGachaItemSortTypeEvent()
    {
        _sortDirty = _dirty = true;
    }

    private void BindSortedItems()
    {
        using (new BookSample("Gacha.Sort"))
            _gachaItemDataList = ItemManager.Instance.GetSortGachaItemDataList();
        _sortDirty = false;
        if (_itemCount != _gachaItemDataList.Count) CheckItemNotification(string.Empty);
        Resize();
    }

    private void Resize()
    {
        _viewportHeight = _scroll.viewport.rect.height;
        _itemCount = _gachaItemDataList.Count;
        int columns = _grid.constraintCount;
        _totalRows = RowRecycler.TotalRows(_itemCount, columns);
        float height = _grid.padding.vertical + _totalRows * _grid.cellSize.y
            + Mathf.Max(0, _totalRows - 1) * _grid.spacing.y;
        _slotParent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        int poolRows = RowRecycler.ComputeRows(_viewportHeight, _grid.cellSize.y, _grid.spacing.y, 1, _totalRows);
        if (poolRows < _rows.PoolRows) _rows = new RowRecycler();
        _rows.Configure(columns, poolRows);
        int needed = Mathf.Min(_itemCount, _rows.PoolSlots);
        while (_slotList.Count < needed)
        {
            UIPictorialBookGachaItemSlot slot;
            using (new BookSample("Gacha.Instantiate")) slot = Instantiate(_slotPrefab, _slotParent);
            var rect = (RectTransform)slot.transform;
            rect.anchorMin = rect.anchorMax = Vector2.up;
            rect.sizeDelta = _grid.cellSize;
            slot.SetButtonEvent(OnSlotClicked);
            _slotList.Add(slot);
        }
        if (_view.gameObject.activeSelf != (_itemCount > 0)) _view.gameObject.SetActive(_itemCount > 0);
        for (int i = needed; i < _slotList.Count; i++) _slotList[i].gameObject.SetActive(false);
        SyncRows(true);
    }

    private void OnScroll(Vector2 position) => SyncRows(false);

    private void SyncRows(bool force)
    {
        int first = RowRecycler.FirstRow(_slotParent.anchoredPosition.y, _grid.padding.top,
            _grid.cellSize.y, _grid.spacing.y, _totalRows);
        _rows.Refresh(this, _itemCount, first, force);
    }

    void IRowBinder.Bind(int poolIndex, int dataIndex)
    {
        var slot = _slotList[poolIndex];
        var rect = (RectTransform)slot.transform;
        Vector2 step = _grid.cellSize + _grid.spacing;
        rect.anchoredPosition = new Vector2(_grid.padding.left + dataIndex % _rows.ItemsPerRow * step.x,
            -_grid.padding.top - dataIndex / _rows.ItemsPerRow * step.y)
            + Vector2.Scale(rect.pivot - Vector2.up, _grid.cellSize);
        var item = _gachaItemDataList[dataIndex];
        if (!slot.IsBoundTo(item) || !slot.gameObject.activeSelf) slot.SetData(item);
        if (!slot.gameObject.activeSelf) slot.gameObject.SetActive(true);
    }

    void IRowBinder.Hide(int poolIndex)
    {
        if (poolIndex < _slotList.Count) _slotList[poolIndex].gameObject.SetActive(false);
    }

    private void OnSlotClicked(GachaItemData data)
    {
        _view.SetData(data);
    }


    private void CheckItemNotification(string id)
    {
        using var sample = new BookSample("Gacha.Notification");
        var catalog = ItemManager.Instance.GetGachaItemDataList();
        for (int i = 0; i < catalog.Count; ++i)
        {
            if (!UserInfo.IsAddNotification(catalog[i].Id))
                continue;

            _alarm.SetActive(true);
            return;
        }

        _alarm.SetActive(false);
    }


    private void OnDestroy()
    {
        if (_scroll) _scroll.onValueChanged.RemoveListener(OnScroll);
        UserInfo.OnChangeGachaItemSortTypeHandler -= OnChangeGachaItemSortTypeEvent;
        UserInfo.OnAddNotificationHandler -= CheckItemNotification;
        UserInfo.OnRemoveNotificationHandler -= CheckItemNotification;
    }
}
