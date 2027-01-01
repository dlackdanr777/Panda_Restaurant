#if UNITY_EDITOR
using NUnit.Framework;
using UnityEngine;

public sealed class PandaDetailPlan17Tests
{
    [TestCase(1280,720,5,3)]
    [TestCase(1920,1080,5,3)]
    [TestCase(2000,1000,5,3)]
    [TestCase(2340,1080,5,3)]
    [TestCase(2400,1080,6,3)]
    [TestCase(2520,1080,6,3)]
    [TestCase(2560,1600,4,3)]
    [TestCase(2160,1620,4,2)]
    [TestCase(1024,768,4,2)]
    [TestCase(2280,1032,6,3)]
    public void Limits(int width, int height, int equipment, int staff)
    {
        for (int tab = 0; tab < 3; tab++)
        {
            bool roster = tab == 2;
            Assert.IsTrue(PandaDetailPlan17.TryPlan(width, height, roster, out var p));
            Assert.AreEqual(roster ? staff : equipment, p.columns);
            Assert.AreEqual(roster ? 6 : equipment, p.rows * p.columns);
            Assert.LessOrEqual(Mathf.Abs(p.width / p.height - (float)width / height), .001f);
            Assert.False(p.stage.Overlaps(p.card));
            Assert.False(p.selector.Overlaps(p.list));
            Assert.False(p.list.Overlaps(p.stage));
            Assert.LessOrEqual(p.wallet.xMax, p.width - 105f);
            foreach (var r in new[] {p.stage, p.card, p.selector, p.list, p.wallet})
            {
                Assert.GreaterOrEqual(r.xMin,0f);
                Assert.GreaterOrEqual(r.yMin,0f);
                Assert.LessOrEqual(r.xMax,p.width);
                Assert.LessOrEqual(r.yMax,p.height);
                Assert.Greater(r.width,0);
                Assert.Greater(r.height,0);
            }
            float cell = roster ? PandaDetailPlan17.CellHeight : PandaDetailPlan17.CellWidth;
            float visible = ((roster ? p.rows : p.columns) - 1) * p.stride + 2 * p.inset + cell;
            Assert.LessOrEqual(visible, p.viewport + .01f);
            Assert.GreaterOrEqual(p.stride, cell);
            for (int count = 1; count <= 50; count++)
            {
                int rows = roster ? (count + p.columns - 1) / p.columns : count;
                float extent = (rows - 1) * p.stride + 2 * p.inset + cell;
                float last = p.Reveal(count - 1, 0, extent, roster);
                Assert.AreEqual(Mathf.Max(extent - p.viewport, 0f), last, .01f);
                Assert.AreEqual(0f, p.Reveal(0, last, extent, roster), .01f);
                Assert.AreEqual(last, p.Reveal(-1, last, extent, roster), .01f);
                Assert.AreEqual(last, p.Reveal(count - 1, last, extent, roster), .01f);
            }
        }
    }

    [Test]
    public void BadDimensions()
    {
        Assert.IsFalse(PandaDetailPlan17.TryPlan(float.NaN, 720, false, out _));
        Assert.IsFalse(PandaDetailPlan17.TryPlan(1280, 0, true, out _));
        Assert.IsFalse(PandaDetailPlan17.TryPlan(float.PositiveInfinity, 720, false, out _));
        Assert.IsFalse(PandaDetailPlan17.TryPlan(0, 1000, false, out _));
    }
}
#endif
