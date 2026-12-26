#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UiUxLab.Tests
{
    // 편집 중인 씬에 캔버스나 이벤트 시스템을 연결하지 않는다.
    public sealed class UiSamplerTests
    {
        private readonly List<GameObject> _owned = new List<GameObject>();
        private readonly Dictionary<Transform, int> _ids = new Dictionary<Transform, int>();
        private UiSampler _sampler;
        private Scene _preview;

        [SetUp]
        public void Open()
        {
            _sampler = new UiSampler();
            _preview = EditorSceneManager.NewPreviewScene();
        }

        [TearDown]
        public void Close()
        {
            try
            {
                for (int i = _owned.Count - 1; i >= 0; i--)
                    if (_owned[i]) Object.DestroyImmediate(_owned[i]);
            }
            finally
            {
                _owned.Clear();
                _ids.Clear();
                if (_preview.IsValid()) EditorSceneManager.ClosePreviewScene(_preview);
            }
        }

        private GameObject Host(bool rectangle = true)
        {
            var host = rectangle
                ? EditorUtility.CreateGameObjectWithHideFlags("anonymous", HideFlags.HideAndDontSave, typeof(RectTransform))
                : EditorUtility.CreateGameObjectWithHideFlags("anonymous", HideFlags.HideAndDontSave);
            _owned.Add(host);
            SceneManager.MoveGameObjectToScene(host, _preview);
            return host;
        }

        private RectTransform Root()
        {
            var host = Host();
            var canvas = host.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            return (RectTransform)host.transform;
        }

        private RectTransform Child(RectTransform parent, bool button = false)
        {
            var rt = (RectTransform)Host().transform;
            rt.SetParent(parent, false);
            rt.sizeDelta = new Vector2(40, 30);
            if (button) rt.gameObject.AddComponent<UnityEngine.UI.Button>();
            return rt;
        }

        private int Id(Transform item)
        {
            if (!_ids.TryGetValue(item, out int n)) _ids.Add(item, n = _ids.Count + 1);
            return n;
        }

        private UiFrame Read(RectTransform rt, int max = 16, Camera view = null, bool xr = false)
        {
            var f = new UiFrame { w = 640, h = 480, safe = new[] { 10f, 0f, 620f, 480f } };
            _sampler.Sample(rt, view, xr, max, 0, Id, f);
            return f;
        }

        [Test]
        public void EmptyCanvasAndMissingOrInactiveRootStayDistinct()
        {
            var root = Root();
            var empty = Read(root);
            Assert.AreEqual(1, empty.nodes.Count);
            CollectionAssert.Contains(empty.issues, "no_targets");
            root.gameObject.SetActive(false);
            var inactive = Read(root);
            Assert.AreEqual(0, inactive.nodes.Count);
            CollectionAssert.Contains(inactive.issues, "no_controls");
            var missing = Read(null);
            Assert.IsTrue(missing.partial);
            CollectionAssert.Contains(missing.issues, "missing_root");
        }

        [Test]
        public void PlainPoolRowOnlyWhenRequestedAndNearestParentIsStable()
        {
            var root = Root();
            var row = Child(root);
            var button = Child(row, true);
            button.position = new Vector3(100, 100, 0);
            var a = Read(root);
            Assert.AreEqual(2, a.nodes.Count);
            Assert.AreEqual(Id(root), a.nodes[1].parent);
            _sampler.Include = t => t == row;
            var b = Read(root);
            Assert.AreEqual(3, b.nodes.Count);
            Assert.AreEqual(Id(row), b.nodes[2].parent);
            Assert.AreEqual(a.nodes[1].id, b.nodes[2].id);
            CollectionAssert.Contains(b.nodes[2].issues, "ray_skipped");
            Assert.AreEqual(1, row.childCount);
        }

        [Test]
        public void LimitIsPartialAndNextReadStartsCleanly()
        {
            var root = Root();
            Child(root, true);
            var a = Read(root, 1);
            Assert.IsTrue(a.partial);
            CollectionAssert.Contains(a.issues, "truncated");
            Assert.AreEqual(1, a.nodes.Count);
            var b = Read(root);
            Assert.AreEqual(2, b.nodes.Count);
            Assert.IsFalse(b.partial);
        }

        [Test]
        public void SafeAreaUsesScreenPixelsAndIgnoresDisabledControls()
        {
            var root = Root();
            var b = Child(root, true);
            b.position = new Vector3(22, 40, 0);
            var node = Read(root).nodes[1];
            Assert.IsTrue(node.active);
            CollectionAssert.Contains(node.issues, "safe");
            Assert.That(node.rect[0], Is.EqualTo(2).Within(.1f));
            b.GetComponent<UnityEngine.UI.Button>().interactable = false;
            var inactive = Read(root).nodes[1];
            Assert.IsFalse(inactive.active);
            CollectionAssert.DoesNotContain(inactive.issues, "safe");
        }

        [Test]
        public void InvisibleGroupIsNotCreditedWithVisibleControl()
        {
            var root = Root();
            var holder = Child(root);
            var group = holder.gameObject.AddComponent<CanvasGroup>();
            var button = Child(holder, true);
            button.position = new Vector3(150, 150, 0);
            var initial = Read(root).nodes[1];
            Assert.IsTrue(initial.visible);
            group.alpha = 0;
            var hidden = Read(root).nodes[1];
            Assert.IsFalse(hidden.visible);
            Assert.AreEqual(initial.id, hidden.id);
        }

        [Test]
        public void FullyMaskedTargetIsClipped()
        {
            var root = Root();
            var holder = Child(root);
            holder.position = new Vector3(100, 100, 0);
            holder.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            var b = Child(holder, true);
            b.position = new Vector3(300, 100, 0);
            var node = Read(root).nodes[1];
            CollectionAssert.Contains(node.issues, "clipped");
            Assert.IsFalse(node.visible);
        }

        [Test]
        public void MissingXrViewCannotBecomeAValidStereoMeasurement()
        {
            var frame = Read(Root(), xr: true);
            Assert.IsTrue(frame.partial);
            CollectionAssert.Contains(frame.issues, "missing_view");
        }

        [Test]
        public void XrCentreAngleHasNoControllerOrBinocularClaim()
        {
            var view = Host(false).AddComponent<Camera>();
            view.stereoTargetEye = StereoTargetEyeMask.None;
            view.nearClipPlane = .05f;
            var root = Root();
            root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            root.localScale = Vector3.one;
            root.sizeDelta = Vector2.one;
            root.position = new Vector3(0, 0, 2);
            var b = Child(root, true);
            b.sizeDelta = new Vector2(.2f, .1f);
            b.position = new Vector3(0, 0, 2);
            var frame = Read(root, view: view, xr: true);
            var sample = frame.nodes[1];
            Assert.That(sample.angle, Is.EqualTo(2 * Mathf.Atan(.05f / 2) * Mathf.Rad2Deg).Within(.01f));
            CollectionAssert.Contains(sample.issues, "eye_unknown");
            CollectionAssert.Contains(sample.issues, "ray_unknown");
            b.position = new Vector3(0, 0, -1);
            var behind = Read(root, view: view, xr: true).nodes[1];
            CollectionAssert.Contains(behind.issues, "behind");
            Assert.IsFalse(behind.visible);
        }
    }
}
#endif
