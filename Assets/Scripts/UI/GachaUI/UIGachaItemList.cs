using System.Collections.Generic;
using UnityEngine;
using Muks.RecyclableScrollView;

public class UIGachaSlotList : RecyclableVerticalScrollView<GachaData>
{
    [SerializeField] private UIGachaCard _card;

    internal float FourRowFrameHeight(RectTransform frame)
    {
        var viewport = _scrollRect.viewport != null ? _scrollRect.viewport : (RectTransform)_scrollRect.transform;
        return 4 * _slotPrefab.Height + 3 * _spacing + _topOffset + _bottomOffset +
            Mathf.Max(0, frame.rect.height - viewport.rect.height);
    }

    // Copy of the last bound items. Even with the same List reference the contents may change, so compare element by element.
    private readonly List<GachaData> _boundItems = new List<GachaData>();
    private bool _hasBoundItems;
    private float _boundContentWidth;
    private float _boundViewportHeight;
    private static readonly List<GachaData> EmptyItems = new List<GachaData>();

    public void UpdateMachineData(List<GachaData> dataList)
    {
        dataList = dataList ?? EmptyItems;
        // Positions are computed from the first visible row, so the skip is only safe if the list was already at the top.
        ResetScrollPosition();
        if (IsBoundTo(dataList))
        {
            // Same items and layout: only the row window may need to move back to the top.
            _dataList = dataList;
            SyncWindow();
        }
        else UpdateData(dataList);
    }

    private void ResetScrollPosition()
    {
        _scrollRect.StopMovement();
        Vector2 contentPosition = _contentRect.anchoredPosition;
        contentPosition.x = 0f;
        contentPosition.y = 0f;
        _contentRect.anchoredPosition = contentPosition;
    }

    private bool IsBoundTo(List<GachaData> dataList)
    {
        float viewportHeight = _scrollRect.viewport != null
            ? _scrollRect.viewport.rect.height
            : ((RectTransform)_scrollRect.transform).rect.height;
        if (!_hasBoundItems || _boundItems.Count != dataList.Count || _boundContentWidth != _contentRect.rect.width
            || !Mathf.Approximately(_boundViewportHeight, viewportHeight))
            return false;
        for (int i = 0; i < dataList.Count; i++)
            if (!ReferenceEquals(_boundItems[i], dataList[i])) return false;
        return true;
    }

    public override void Init(List<GachaData> dataList)
    {
        _hasBoundItems = false;
        base.Init(dataList);
        RecordBoundItems(dataList);
    }

    public override void UpdateData(List<GachaData> dataList)
    {
        base.UpdateData(dataList);
        RecordBoundItems(dataList);
    }

    private void RecordBoundItems(List<GachaData> dataList)
    {
        _boundItems.Clear();
        if (dataList != null) _boundItems.AddRange(dataList);
        _boundContentWidth = _contentRect.rect.width;
        _boundViewportHeight = _scrollRect.viewport != null
            ? _scrollRect.viewport.rect.height
            : ((RectTransform)_scrollRect.transform).rect.height;
        _hasBoundItems = true;
    }

    public override void AddInit()
    {
        HidePreviewCard();
        _card.Init();
    }

    protected override void OnSlotCreated(RecyclableScrollSlot<GachaData> slot)
    {
        if (slot is UIGachaItemSlot itemSlot) itemSlot.SetCard(_card);
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        HidePreviewCard();
        if (_hasBoundItems)
        {
            // Opening a machine binds while UI Components is hidden. Place its pooled
            // slots again in the active viewport, even if the catalog itself is unchanged.
            ResetScrollPosition();
            UpdateData(_dataList);
        }
    }

    private void OnDisable() => HidePreviewCard();

    // The catalog's detail card is a sibling, not a child of this list. Hiding
    // the list while its parent is inactive does not run OnEnable/OnDisable,
    // so entry owners must also close the preview explicitly.
    public void HidePreviewCard()
    {
        if (_card != null) _card.gameObject.SetActive(false);
    }
}
