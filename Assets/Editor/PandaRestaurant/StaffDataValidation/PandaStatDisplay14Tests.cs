#if UNITY_EDITOR
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class PandaStatDisplay14Tests
{
    private static void Wire(Component c, string key, UnityEngine.Object value)
    {
        var field = c.GetType().GetField(key, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(field, key);
        field.SetValue(c, value);
    }

    private static GameObject Child(GameObject parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent.transform, false);
        return go;
    }

    [TestCase("10 \uC810 \uC99D\uAC00", false)]
    [TestCase("???", false)]
    [TestCase("\uC694\uB9AC \uD6A8\uC728 10% \uC99D\uAC00", true)]
    [TestCase("\uBD84\uB2F9 \uD68D\uB4DD \uD301 2 \uC99D\uAC00", true)]
    public void SharedPreviewRootKeepsValueAndHidesOnlyLeaves(string value, bool priorHidden)
    {
        var root = new GameObject("UI14", typeof(RectTransform));
        root.SetActive(false);
        try
        {
            var title = Child(root, "Title").AddComponent<UIImageAndText>();
            var row = Child(root, "Row").AddComponent<UIImageAndImage>();
            var rect = (RectTransform)row.transform;
            rect.anchoredPosition = new Vector2(7.786f, 16.1f);
            var before = rect.anchoredPosition;
            var label = Child(row.gameObject, "Value").AddComponent<TextMeshProUGUI>();
            var left = Child(label.gameObject, "Minus").AddComponent<Image>();
            var right = Child(label.gameObject, "Plus").AddComponent<Image>();
            var sibling = Child(label.gameObject, "DoNotHide");
            Wire(row, "_image1", left); Wire(row, "_image2", right);
            Wire(title, "_text", label);
            row.gameObject.SetActive(!priorHidden);
            title.SetText(value);
            var original = label.font;
            for (int n = 0; n != 2; ++n)
            {
                left.gameObject.SetActive(true);
                right.gameObject.SetActive(true);
                PandaUiPolish.AbsoluteValue(title, row);
                Assert.IsTrue(row.gameObject.activeSelf);
                Assert.IsTrue(label.gameObject.activeSelf);
                Assert.IsFalse(left.gameObject.activeSelf);
                Assert.IsFalse(right.gameObject.activeSelf);
                Assert.IsTrue(sibling.activeSelf);
                Assert.IsFalse(root.activeSelf);
                Assert.AreEqual(before, rect.anchoredPosition);
                Assert.AreSame(original, label.font);
                Assert.AreEqual(TextAlignmentOptions.Center, label.alignment);
                Assert.AreEqual(value, label.text);
            }
            Assert.AreEqual("NOT_DRAWN", PandaStatEvidence14.Inspect(title, row, value));
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    [Test]
    public void AnAbsentFieldCannotBeCountedAsDrawn()
    {
        Assert.AreEqual("BINDING", PandaStatEvidence14.Inspect(null, null, "10"));
    }

    [Test]
    public void IncompleteWiringCannotDisableAnUnrelatedPanel()
    {
        var root = new GameObject("UI14", typeof(RectTransform));
        root.SetActive(false);
        try
        {
            var row = Child(root, "Row").AddComponent<UIImageAndImage>();
            PandaUiPolish.AbsoluteValue(null, row);
            Assert.IsTrue(row.gameObject.activeSelf);
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }
}
#endif
