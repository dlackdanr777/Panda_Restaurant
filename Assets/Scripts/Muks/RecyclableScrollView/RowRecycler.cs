using System;

namespace Muks.RecyclableScrollView
{
    internal interface IRowBinder
    {
        void Bind(int poolIndex, int dataIndex);
        void Hide(int poolIndex);
    }

    /// <summary>
    /// Engine independent row window logic of the recyclable vertical scroll view.
    /// An absolute row r always lives in pool row (r % PoolRows), so scrolling by one row only
    /// rebinds the row that enters the window and nothing else.
    /// </summary>
    internal sealed class RowRecycler
    {
        public const int MaxBufferRows = 1;

        private int[] _boundRow = new int[0];
        private int _itemsPerRow = 1;
        private int _poolRows;
        private int _windowStart;
        private int _windowRows;
        private bool _hasWindow;

        public int PoolRows { get { return _poolRows; } }
        public int PoolSlots { get { return _poolRows * _itemsPerRow; } }
        public int ItemsPerRow { get { return _itemsPerRow; } }
        public int BindCount;
        public int HideCount;
        public int RowBindCount;
        public int FullPasses;

        public static int ComputeRows(float viewportHeight, float itemHeight, float spacing, int bufferRows, int totalRows)
        {
            if (totalRows <= 0) return 0;
            float step = Math.Max(itemHeight + spacing, 0.0001f);
            int visible = (int)Math.Ceiling((Math.Max(viewportHeight, 0f) + spacing) / step) + 1;
            int rows = visible + 2 * Math.Max(0, Math.Min(bufferRows, MaxBufferRows));
            return Math.Min(rows, totalRows);
        }

        public static int FirstRow(float contentY, float topOffset, float itemHeight, float spacing, int totalRows)
        {
            if (totalRows <= 0) return 0;
            float step = Math.Max(itemHeight + spacing, 0.0001f);
            int row = (int)Math.Floor(Math.Max(0f, contentY - topOffset) / step);
            return Math.Max(0, Math.Min(row, totalRows - 1));
        }

        public static int TotalRows(int itemCount, int itemsPerRow)
        {
            if (itemCount <= 0) return 0;
            return (itemCount + itemsPerRow - 1) / itemsPerRow;
        }

        /// <summary>Grows the pool. It never shrinks. Returns true when the pool changed (a forced pass is required).</summary>
        public bool Configure(int itemsPerRow, int poolRows)
        {
            itemsPerRow = Math.Max(1, itemsPerRow);
            if (itemsPerRow == _itemsPerRow && poolRows <= _poolRows) return false;
            _itemsPerRow = itemsPerRow;
            _poolRows = Math.Max(_poolRows, poolRows);
            _boundRow = new int[_poolRows];
            for (int i = 0; i < _boundRow.Length; i++) _boundRow[i] = -1;
            _hasWindow = false;
            return true;
        }

        public int CurrentFirstRow { get { return _hasWindow ? _windowStart : -1; } }

        public void Refresh(IRowBinder binder, int itemCount, int firstRow, bool force)
        {
            int totalRows = TotalRows(itemCount, _itemsPerRow);
            int windowRows = Math.Min(_poolRows, totalRows);
            int start = 0;
            if (windowRows > 0)
            {
                int wanted = firstRow - MaxBufferRows;
                start = Math.Max(0, Math.Min(wanted, totalRows - windowRows));
            }

            if (!force && _hasWindow && start == _windowStart && windowRows == _windowRows) return;

            int rowBinds = 0;
            for (int i = 0; i < windowRows; i++)
            {
                int row = start + i;
                int pool = row % _poolRows;
                if (!force && _boundRow[pool] == row) continue;
                BindRow(binder, pool, row, itemCount);
                _boundRow[pool] = row;
                rowBinds++;
            }

            for (int pool = 0; pool < _poolRows; pool++)
            {
                int row = _boundRow[pool];
                if (row < 0) { if (force) HideRow(binder, pool); continue; }
                if (row >= start && row < start + windowRows && row % _poolRows == pool) continue;
                HideRow(binder, pool);
                _boundRow[pool] = -1;
            }

            if (rowBinds > 0 && rowBinds >= _poolRows) FullPasses++;
            RowBindCount += rowBinds;
            _windowStart = start;
            _windowRows = windowRows;
            _hasWindow = true;
        }

        private void BindRow(IRowBinder binder, int pool, int row, int itemCount)
        {
            for (int c = 0; c < _itemsPerRow; c++)
            {
                int index = row * _itemsPerRow + c;
                int slot = pool * _itemsPerRow + c;
                if (index < itemCount) { binder.Bind(slot, index); BindCount++; }
                else { binder.Hide(slot); HideCount++; }
            }
        }

        private void HideRow(IRowBinder binder, int pool)
        {
            for (int c = 0; c < _itemsPerRow; c++)
            {
                binder.Hide(pool * _itemsPerRow + c);
                HideCount++;
            }
        }
    }
}
