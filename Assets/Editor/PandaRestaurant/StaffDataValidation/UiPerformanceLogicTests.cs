#if UNITY_EDITOR
using System.Collections.Generic;
using Muks.RecyclableScrollView;
using NUnit.Framework;

// Pure in-memory tests of the real scroll window, HUD number and fill helpers used by the UI.
public sealed class UiPerformanceLogicTests
{
    private sealed class Binder : IRowBinder
    {
        public readonly Dictionary<int, int> Bound = new Dictionary<int, int>();
        public int Binds;
        public int Hides;

        public void Bind(int poolIndex, int dataIndex) { Bound[poolIndex] = dataIndex; Binds++; }
        public void Hide(int poolIndex) { Bound.Remove(poolIndex); Hides++; }
    }

    private static RowRecycler Make(int perRow, int poolRows)
    {
        var recycler = new RowRecycler();
        recycler.Configure(perRow, poolRows);
        return recycler;
    }

    private static HashSet<int> Visible(Binder binder)
    {
        return new HashSet<int>(binder.Bound.Values);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(10)]
    [TestCase(100)]
    [TestCase(1000)]
    public void Pool_NeverExceedsDataAndBindsEveryItemOnceAtTop(int count)
    {
        int totalRows = RowRecycler.TotalRows(count, 2);
        int poolRows = RowRecycler.ComputeRows(800f, 200f, 10f, 5, totalRows);
        var recycler = Make(2, poolRows);
        var binder = new Binder();
        recycler.Refresh(binder, count, 0, true);

        Assert.LessOrEqual(poolRows, totalRows);
        Assert.LessOrEqual(binder.Binds, count);
        Assert.LessOrEqual(binder.Bound.Count, System.Math.Max(count, 0));
        for (int i = 0; i < System.Math.Min(count, poolRows * 2 - 2); i++) Assert.IsTrue(Visible(binder).Contains(i), "item " + i);
    }

    [Test]
    public void Pool_IsFarSmallerThanLegacyFixedBuffer()
    {
        int rows = RowRecycler.ComputeRows(800f, 200f, 10f, 5, 500);
        Assert.LessOrEqual(rows * 2, 16);
    }

    [Test]
    public void SameRow_RebindsNothing()
    {
        var recycler = Make(2, 7);
        var binder = new Binder();
        recycler.Refresh(binder, 200, 3, false);
        int before = binder.Binds + binder.Hides;
        recycler.Refresh(binder, 200, 3, false);
        Assert.AreEqual(before, binder.Binds + binder.Hides);
    }

    [Test]
    public void OneRowStep_RebindsAtMostOneRow()
    {
        var recycler = Make(2, 7);
        var binder = new Binder();
        recycler.Refresh(binder, 200, 10, false);
        for (int row = 11; row < 40; row++)
        {
            int before = binder.Binds;
            recycler.Refresh(binder, 200, row, false);
            Assert.LessOrEqual(binder.Binds - before, 2, "row " + row);
            Assert.IsTrue(Visible(binder).Contains(row * 2), "first item of row " + row);
        }
    }

    [Test]
    public void FastBackAndForth_ShowsCorrectItemsEveryTime()
    {
        var recycler = Make(2, 7);
        var binder = new Binder();
        int[] rows = { 0, 40, 3, 90, 91, 90, 0, 99 };
        foreach (int row in rows)
        {
            recycler.Refresh(binder, 200, row, false);
            var seen = Visible(binder);
            Assert.IsTrue(seen.Contains(row * 2) && seen.Contains(row * 2 + 1), "row " + row);
            foreach (int slot in binder.Bound.Keys) Assert.Less(slot, recycler.PoolSlots);
        }
    }

    [Test]
    public void Jump_RebindsAtMostOnePoolPass()
    {
        var recycler = Make(2, 7);
        var binder = new Binder();
        recycler.Refresh(binder, 1000, 0, false);
        int before = binder.Binds;
        recycler.Refresh(binder, 1000, 400, false);
        Assert.LessOrEqual(binder.Binds - before, 7 * 2);
    }

    [Test]
    public void OddCount_LastRowHidesMissingSlot()
    {
        var recycler = Make(2, 7);
        var binder = new Binder();
        recycler.Refresh(binder, 9, 4, false);
        var seen = Visible(binder);
        Assert.IsTrue(seen.Contains(8));
        Assert.IsFalse(seen.Contains(9));
        Assert.AreEqual(9, seen.Count);
    }

    [Test]
    public void DataShrinkAndGrow_StaysConsistent()
    {
        var recycler = Make(2, 7);
        var binder = new Binder();
        recycler.Refresh(binder, 100, 20, false);
        recycler.Refresh(binder, 3, 0, false);
        Assert.AreEqual(3, Visible(binder).Count);
        recycler.Refresh(binder, 100, 0, false);
        Assert.IsTrue(Visible(binder).Contains(0));
        Assert.LessOrEqual(binder.Bound.Count, recycler.PoolSlots);
    }

    [Test]
    public void EmptyList_HidesEverything()
    {
        var recycler = Make(2, 7);
        var binder = new Binder();
        recycler.Refresh(binder, 50, 0, false);
        recycler.Refresh(binder, 0, 0, false);
        Assert.AreEqual(0, binder.Bound.Count);
    }

    [Test]
    public void ViewportResize_GrowsPoolWithoutLosingData()
    {
        var recycler = Make(2, 5);
        var binder = new Binder();
        recycler.Refresh(binder, 200, 8, false);
        Assert.IsTrue(recycler.Configure(2, 9));
        recycler.Refresh(binder, 200, 8, true);
        Assert.IsTrue(Visible(binder).Contains(16));
        Assert.IsFalse(recycler.Configure(2, 4));
    }

    [Test]
    public void ForceRefresh_RebindsWholeWindowOnce()
    {
        var recycler = Make(2, 7);
        var binder = new Binder();
        recycler.Refresh(binder, 200, 5, false);
        int before = binder.Binds;
        recycler.Refresh(binder, 200, 5, true);
        Assert.AreEqual(14, binder.Binds - before);
    }

    [TestCase(0L, 3000000000L, 0.5f, 1500000000L)]
    [TestCase(2100000000L, 5000000000L, 1f, 5000000000L)]
    [TestCase(5000000000L, 100L, 0f, 5000000000L)]
    [TestCase(0L, 9000000000000000000L, 0.5f, 4500000000000000000L)]
    public void HudLerp_StaysExactBeyondIntRange(long start, long target, float t, long expected)
    {
        Assert.AreEqual(expected, HudNumberDisplay.Lerp(start, target, t));
    }

    [Test]
    public void HudLerp_StaysBetweenEndpoints()
    {
        for (int i = 0; i <= 100; i++)
        {
            long value = HudNumberDisplay.Lerp(3000000000L, 100L, i / 100f);
            Assert.GreaterOrEqual(value, 100L);
            Assert.LessOrEqual(value, 3000000000L);
        }
    }

    [Test]
    public void HudDisplay_SkipsSameTextAndContinuesFromShown()
    {
        var display = new HudNumberDisplay();
        Assert.IsTrue(display.Show(2500000000L));
        Assert.IsFalse(display.Show(2500000000L));
        Assert.AreEqual(1, display.AppliedCount);
        Assert.AreEqual(1, display.SkippedCount);
        Assert.AreEqual(2500000000L, display.StartFor(7L));
        display.Forget();
        Assert.AreEqual(7L, display.StartFor(7L));
        Assert.IsTrue(display.Show(2500000000L));
    }

    [TestCase(0, 0)]
    [TestCase(1, 0)]
    [TestCase(0, 1)]
    [TestCase(1, 1)]
    [TestCase(5, 0)]
    [TestCase(-3, 4)]
    [TestCase(4, 4)]
    [TestCase(9, 4)]
    public void CustomerFill_IsAlwaysFiniteAndClamped(int tab, int total)
    {
        float fill = CustomerCallFill.Compute(tab, total);
        Assert.IsFalse(float.IsNaN(fill) || float.IsInfinity(fill));
        Assert.GreaterOrEqual(fill, 0f);
        Assert.LessOrEqual(fill, 1f);
    }

    [Test]
    public void CustomerFill_KeepsLegacyCurve()
    {
        Assert.AreEqual(0.275f + (2f / 3f) * 0.725f, CustomerCallFill.Compute(2, 4), 0.0001f);
    }
}
#endif
