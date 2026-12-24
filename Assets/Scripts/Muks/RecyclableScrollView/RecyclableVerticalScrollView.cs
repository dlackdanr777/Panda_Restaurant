using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Muks.RecyclableScrollView
{
    public abstract class RecyclableVerticalScrollView<T> : RecyclableScrollView<T>, IRowBinder
    {
        [Space]
        [Header("VerticalScrollView Option")]
        [SerializeField] protected int _itemsPerRow = 1;
        [SerializeField] protected float _topOffset;
        [SerializeField] protected float _bottomOffset;
        [SerializeField] protected float _horizontalOffset;

        private static readonly List<T> EmptyData = new List<T>();

        private readonly RowRecycler _recycler = new RowRecycler();
        private readonly List<RecyclableScrollSlot<T>> _slots = new List<RecyclableScrollSlot<T>>();
        private UnityAction<Vector2> _onScrollAction;
        private ScrollRect _registeredScrollRect;
        private RectTransform _viewportRect;
        private bool _initialized;
        private bool _layoutDirty;
        private float _layoutViewportHeight = -1f;
        private float _layoutContentWidth = -1f;
        private float _offsetX;

        internal RowRecycler Recycler { get { return _recycler; } }
        internal int SlotCount { get { return _slots.Count; } }


        public override void Init(List<T> dataList)
        {
            _dataList = dataList ?? EmptyData;

            if (_initialized)
            {
                // A repeated Init must not create a second pool or a second scroll listener.
                RegisterScrollListener();
                ApplyLayout(true);
                ResetToTop();
                return;
            }

            _viewportRect = _scrollRect.viewport != null ? _scrollRect.viewport : _scrollRect.GetComponent<RectTransform>();
            _itemHeight = _slotPrefab.Height;
            _itemWidth = _slotPrefab.Width;

            _contentRect.anchorMax = new Vector2(1f, 1f);
            _contentRect.anchorMin = new Vector2(0f, 1f);

            _initialized = true;
            RegisterScrollListener();
            ApplyLayout(true);
            ResetToTop();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_contentRect);
            AddInit();
        }

        public virtual void AddInit()
        {

        }

        /// <summary>Called for every pool slot right after it is created and initialized.</summary>
        protected virtual void OnSlotCreated(RecyclableScrollSlot<T> slot)
        {

        }

        public override void UpdateData(List<T> dataList)
        {
            _dataList = dataList ?? EmptyData;
            ApplyLayout(true);
        }

        /// <summary>Keeps the data and layout as they are and only moves the row window to the current scroll position.</summary>
        protected void SyncWindow()
        {
            if (!_initialized) return;
            RefreshWindow(false);
        }

        protected virtual void OnEnable()
        {
            _layoutDirty = true;
        }

        protected virtual void OnDestroy()
        {
            if (_registeredScrollRect != null && _onScrollAction != null)
                _registeredScrollRect.onValueChanged.RemoveListener(_onScrollAction);
            _registeredScrollRect = null;
        }

        protected virtual void OnRectTransformDimensionsChange()
        {
            _layoutDirty = true;
        }

        private void LateUpdate()
        {
            if (!_layoutDirty || !_initialized) return;
            _layoutDirty = false;
            if (!HasLayoutChanged()) return;
            ApplyLayout(true);
        }

        protected override void OnScroll(Vector2 scrollPosition)
        {
            if (!_initialized) return;
            RefreshWindow(false);
        }

        private void RegisterScrollListener()
        {
            if (_onScrollAction == null) _onScrollAction = OnScroll;
            if (_registeredScrollRect != null) _registeredScrollRect.onValueChanged.RemoveListener(_onScrollAction);
            _registeredScrollRect = _scrollRect;
            _registeredScrollRect.onValueChanged.AddListener(_onScrollAction);
        }

        private void ResetToTop()
        {
            _scrollRect.normalizedPosition = new Vector2(0, 1);
        }

        private bool HasLayoutChanged()
        {
            return !Mathf.Approximately(_layoutViewportHeight, _viewportRect.rect.height)
                || !Mathf.Approximately(_layoutContentWidth, _contentRect.rect.width);
        }

        // Applies content size, pool capacity and the row window. Every bind is forced because data or layout changed.
        private void ApplyLayout(bool force)
        {
            int totalRows = RowRecycler.TotalRows(_dataList.Count, _itemsPerRow);
            float contentHeight = totalRows > 0
                ? _itemHeight * totalRows + ((totalRows - 1) * _spacing) + _topOffset + _bottomOffset
                : _topOffset + _bottomOffset;
            _contentRect.sizeDelta = new Vector2(_contentRect.sizeDelta.x, contentHeight);

            _layoutViewportHeight = _viewportRect.rect.height;
            _layoutContentWidth = _contentRect.rect.width;
            float totalWidth = (_itemsPerRow * (_itemWidth + _spacing)) - _spacing;
            _offsetX = (_layoutContentWidth - totalWidth) / 2f;

            _contentVisibleSlotCount = RowRecycler.ComputeRows(_layoutViewportHeight, _itemHeight, _spacing, _bufferCount, totalRows) * _itemsPerRow;
            EnsurePool(RowRecycler.ComputeRows(_layoutViewportHeight, _itemHeight, _spacing, _bufferCount, totalRows));
            RefreshWindow(force);
        }

        private void EnsurePool(int neededRows)
        {
            _recycler.Configure(_itemsPerRow, neededRows);
            while (_slots.Count < _recycler.PoolSlots)
            {
                RecyclableScrollSlot<T> item = Instantiate(_slotPrefab, _contentRect);
                item.gameObject.SetActive(false);
                _slotList.AddLast(item);
                _slots.Add(item);
                item.Init();
                OnSlotCreated(item);
            }
            _poolSize = _slots.Count;
        }

        private void RefreshWindow(bool force)
        {
            int totalRows = RowRecycler.TotalRows(_dataList.Count, _itemsPerRow);
            int firstRow = RowRecycler.FirstRow(_contentRect.anchoredPosition.y, _topOffset, _itemHeight, _spacing, totalRows);
            _tmpfirstVisibleIndex = firstRow * _itemsPerRow;
            _recycler.Refresh(this, _dataList.Count, firstRow, force);
        }

        void IRowBinder.Bind(int poolIndex, int dataIndex)
        {
            if (poolIndex >= _slots.Count) return;
            UpdateSlot(_slots[poolIndex], dataIndex);
        }

        void IRowBinder.Hide(int poolIndex)
        {
            if (poolIndex >= _slots.Count) return;
            GameObject slotObject = _slots[poolIndex].gameObject;
            if (slotObject.activeSelf) slotObject.SetActive(false);
        }

        protected override void UpdateSlot(RecyclableScrollSlot<T> item, int index)
        {
            if (index < 0 || index >= _dataList.Count || _dataList[index] == null)
            {
                if (item.gameObject.activeSelf) item.gameObject.SetActive(false);
                return;
            }

            int row = index / _itemsPerRow;
            int column = index % _itemsPerRow;

            Vector2 pivot = item.RectTransform.pivot;
            float posX = _offsetX + (column * (_itemWidth + _spacing)) + (_itemWidth * pivot.x) + _horizontalOffset;
            float posY = -((row * (_itemHeight + _spacing)) + (_itemHeight * (1 - pivot.y)) + _topOffset);

            Vector3 position = item.RectTransform.localPosition;
            if (position.x != posX || position.y != posY || position.z != 0f)
                item.RectTransform.localPosition = new Vector3(posX, posY, 0);

            item.UpdateSlot(_dataList[index]);
            if (!item.gameObject.activeSelf) item.gameObject.SetActive(true);
        }
    }
}
