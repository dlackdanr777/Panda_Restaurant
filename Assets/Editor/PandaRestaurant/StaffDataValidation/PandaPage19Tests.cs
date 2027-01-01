#if UNITY_EDITOR
using NUnit.Framework;

public class PandaPage19Tests
{
    [TestCase(1280,720)]
    [TestCase(1920,1080)]
    [TestCase(2000,1000)]
    [TestCase(2340,1080)]
    [TestCase(2400,1080)]
    [TestCase(2520,1080)]
    [TestCase(2560,1600)]
    [TestCase(2160,1620)]
    public void Layout(int w,int h)
    {
        foreach(int cut in new[]{0,96})
        foreach(float share in new[]{.416f,.281f})
        {
            Assert.IsTrue(PandaPage19.Plan.Make(w-cut,h,share,26,out var p));
            Assert.GreaterOrEqual(p.left.xMin,26);
            Assert.Greater(p.left.yMin,91);
            Assert.Greater(p.right.xMin-p.left.xMax,27);
            Assert.GreaterOrEqual(p.right.width,550);
            Assert.LessOrEqual(p.right.xMax,p.w-25);
            Assert.LessOrEqual(p.left.yMax,p.h-35);
            Assert.AreEqual(p.right.height,p.left.height);
        }
    }
    [Test] public void InvalidArea()
    {
        Assert.IsFalse(PandaPage19.Plan.Make(0,10,.416f,26,out _));
        Assert.IsFalse(PandaPage19.Plan.Make(123,0,.416f,26,out _));
        Assert.IsFalse(PandaPage19.Plan.Make(float.NaN,100,.416f,26,out _));
    }
}
#endif
