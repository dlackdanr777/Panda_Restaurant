#if UNITY_EDITOR
using NUnit.Framework;

public class PandaShopPlan18Tests
{
    [TestCase(1280,720)]
    [TestCase(1920,1080)]
    [TestCase(2000,1000)]
    [TestCase(2340,1080)]
    [TestCase(2400,1080)]
    [TestCase(2520,1080)]
    [TestCase(2560,1600)]
    [TestCase(2160,1620)]
    public void Fits(int w,int h)
    {
        foreach(int inset in new[]{0,80})
        for(int i=0;i<4;i++)
        {
            Assert.IsTrue(PandaShopLayout18.TryPlan(w-inset,h,1800f*(w-inset)/w,i,out var p));
            Assert.GreaterOrEqual(p.buttonWidth,120);
            Assert.LessOrEqual(p.barStart+p.cell*4,p.w-15);
            Assert.Greater(p.panel.y,p.barY);
            Assert.GreaterOrEqual(p.panel.x,24);
            Assert.LessOrEqual(p.panel.xMax,p.w-23);
            Assert.LessOrEqual(p.panel.yMax,p.h-27);
            if(i==2)Assert.GreaterOrEqual(p.panel.x-p.left.xMax,21);
        }
    }
    [Test] public void RejectsBadMetrics()
    {
        Assert.IsFalse(PandaShopLayout18.TryPlan(0,800,1800,0,out _));
        Assert.IsFalse(PandaShopLayout18.TryPlan(1280,720,0,0,out _));
        Assert.IsFalse(PandaShopLayout18.TryPlan(1280,720,1800,4,out _));
    }
}
#endif
