using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace UiUxLab.Tests
{
    public sealed class UiHistoryTests
    {
        private UiHistory _state;
        [SetUp] public void Before() { _state = new UiHistory(); }

        private static UiNode Node(int id=1, float x=0, float size=100) =>
            new UiNode {id=id, visible=true, active=true, rect=new[]{x,0f,size,size}};

        private UiFrame Sample(double t,params UiNode[] nodes)
        {
            var f=new UiFrame {t=t,w=1200,h=720};
            f.nodes.AddRange(nodes);
            _state.Inspect(f,false,250,10);
            return f;
        }

        [Test] public void ProjectionOverlapExcludesParentAndScroll()
        {
            var a=Node(); var b=Node(2); var c=Node(3);
            b.parent=a.id;
            c.issues.Add("scroll");
            Sample(0,a,b,c);
            Assert.IsEmpty(a.issues);
            Assert.IsEmpty(b.issues);
            CollectionAssert.DoesNotContain(c.issues,"overlap");
        }

        [Test] public void OverlapUsesSmallerAndBothSides()
        {
            var a=Node(); var b=Node(2,85);
            Sample(0,a,b);
            CollectionAssert.Contains(a.issues,"overlap");
            CollectionAssert.Contains(b.issues,"overlap");
            var c=Node(3,86);
            Sample(.1,Node(),c);
            CollectionAssert.DoesNotContain(c.issues,"overlap");
        }

        [Test] public void VisibilityAndMissingObjectsAreTimeBounded()
        {
            Sample(0,Node()); Sample(.1); Sample(.2,Node()); Sample(.3);
            var last=Node(); Sample(.4,last);
            CollectionAssert.Contains(last.issues,"flicker");
            var later=Node();
            var f=Sample(1.6,later);
            CollectionAssert.DoesNotContain(later.issues,"flicker");
            Assert.IsTrue(f.partial);
            CollectionAssert.Contains(f.issues,"gap");
        }

        [Test] public void ReflowResetsPersistentMovement()
        {
            Sample(0,Node());
            for(int i=1;i<=5;i++) Sample(i*.1,Node(1,i*6));
            var nudged=Node(1,36);
            Sample(.6,nudged);
            CollectionAssert.Contains(nudged.issues,"drift");
            var next=new UiFrame{t=.7,w=700,h=1000};
            next.nodes.Add(Node(1,100));
            _state.Inspect(next,false,200,10);
            CollectionAssert.Contains(next.issues,"resized");
            CollectionAssert.DoesNotContain(next.nodes[0].issues,"drift");
        }

        [Test] public void MobileDpiAndAnglesStaySeparate()
        {
            var small=Node(1,0,40); Sample(0,small);
            CollectionAssert.Contains(small.issues,"small");
            var noDpi=new UiFrame(); noDpi.nodes.Add(Node());
            _state.Inspect(noDpi,false,0,5);
            CollectionAssert.Contains(noDpi.nodes[0].issues,"dpi_unknown");
            var xr=new UiFrame(); xr.nodes.Add(Node()); xr.nodes[0].angle=.85f;
            _state.Inspect(xr,true,900,5);
            CollectionAssert.Contains(xr.nodes[0].issues,"narrow");
            CollectionAssert.DoesNotContain(xr.nodes[0].issues,"small");
        }

        [Test] public void RejectInconsistentShortLastPage()
        {
            var p=new UiPageCheck();
            var findings=new List<string>();
            p.Observe(findings,0,3,4,910,910,400);
            p.Observe(findings,-1,1,4,510,910,400);
            CollectionAssert.Contains(findings,"pageSkip");
            CollectionAssert.Contains(findings,"pageMismatch");
        }

        [Test] public void SnapToExpectedPageAndRebase()
        {
            var p=new UiPageCheck();
            var findings=new List<string>();
            p.Observe(findings,0,3,4,910,910,400);
            p.Observe(findings,-1,2,4,800,910,400);
            p.Observe(findings,0,0,2,0,90,400);
            Assert.IsEmpty(findings);
            p.Observe(findings,1,0,2,0,90,400);
            CollectionAssert.Contains(findings,"pageEdge");
        }

        [Test] public void RejectInvalidRangeAndIndicateMissingDots()
        {
            var p=new UiPageCheck();
            var findings=new List<string>();
            Assert.Throws<ArgumentOutOfRangeException>(()=>p.Observe(findings,0,0,0,0,float.NaN,100));
            p.Observe(findings,0,0,0,0,.75f,100);
            CollectionAssert.Contains(findings,"pageMismatch");
        }
    }
}
