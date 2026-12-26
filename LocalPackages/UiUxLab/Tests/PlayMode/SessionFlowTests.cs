#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace UiUxLab.Tests
{
    public sealed class SessionFlowTests
    {
        private GameObject _root;
        private UiSession _session;
        private RectTransform _box;
        private RectTransform Row(RectTransform parent, int width)
        {
            var r=(RectTransform)new GameObject("excluded-private-name",typeof(RectTransform)).transform;
            r.SetParent(parent,false);
            r.sizeDelta=new Vector2(width,100);
            return r;
        }

        [SetUp] public void Fixture()
        {
            _root=new GameObject("local-fixture",typeof(RectTransform),typeof(Canvas));
            _root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            _box=Row((RectTransform)_root.transform,300);
            _session=new UiSession(_box,rays:0);
        }

        [UnityTearDown] public IEnumerator Clean()
        {
            if (_session!=null)
            {
                _session.Dispose();
                if (File.Exists(_session.FileName)) File.Delete(_session.FileName);
            }
            if (_root) UnityEngine.Object.Destroy(_root);
            yield return null;
        }

        [UnityTest] public IEnumerator PopupFitAndRebinding()
        {
            var a=Row(_box,400);
            var b=Row(_box,40);
            a.gameObject.SetActive(false);
            _session.WatchFit(a,_box);
            _session.ExpectActive(a,true,5000);
            _session.Bind(a,0,1);
            _session.Bind(b,1,1);
            a.gameObject.SetActive(true);
            yield return null;
            _session.Tick(true);
            var f=_session.Last;
            CollectionAssert.Contains(f.issues,"staleBind");
            Assert.IsTrue(f.nodes.Exists(n=>n.issues.Contains("outsideParent")));
            Assert.AreEqual(2,f.nodes.FindAll(n=>n.issues.Contains("duplicateBind")).Count);
            _session.Unbind(b);
            _session.Bind(a,0,0);
            a.sizeDelta=new Vector2(160,100);
            yield return null;
            _session.Tick(true);
            Assert.IsFalse(_session.Last.nodes.Exists(n=>n.issues.Contains("outsideParent")||n.issues.Contains("duplicateBind")));
            _session.Stop();
            string text=File.ReadAllText(_session.FileName);
            StringAssert.Contains("\"code\":\"reached\"",text);
            StringAssert.DoesNotContain("excluded-private-name",text);
        }

        [UnityTest] public IEnumerator ChangedOwnerCannotMeetExpectation()
        {
            var a=Row(_box,20);
            _session.ExpectActive(a,true);
            a.SetParent(_root.transform,false);
            yield return null;
            _session.Tick(true);
            Assert.IsTrue(_session.Partial);
            CollectionAssert.Contains(_session.Last.issues,"unmatched");
            _session.Stop();
            StringAssert.DoesNotContain("\"code\":\"reached\"",File.ReadAllText(_session.FileName));
        }

        [UnityTest] public IEnumerator SessionEndsExactlyOnceAndRetainsAbort()
        {
            Assert.Throws<ArgumentException>(()=>_session.BeginTask("=invalid"));
            _session.BeginTask("open",8000,3);
            _session.Action(true); _session.Help();
            yield return null;
            _session.Tick(true); _session.Tick(true);
            Assert.AreEqual(1,_session.Count);
            _session.Stop(); _session.Stop();
            Assert.IsTrue(_session.Closed && _session.Partial);
            string s=File.ReadAllText(_session.FileName);
            StringAssert.Contains("\"result\":\"abort\"",s);
            Assert.AreEqual(s.IndexOf("\"kind\":\"end\"",StringComparison.Ordinal),s.LastIndexOf("\"kind\":\"end\"",StringComparison.Ordinal));
            StringAssert.Contains("\"kind\":\"end\"",s);
        }
    }
}
#endif
