#if UNITY_EDITOR
using UnityEngine;
using NUnit.Framework;
using UnityEditor;
using TMPro;

public class PandaUiClearance13Tests
{
    [TestCase(1280, 720)]
    [TestCase(1920, 1080)]
    [TestCase(2000, 1000)]
    [TestCase(2160, 1620)]
    [TestCase(2400, 1080)]
    public void OriginalPrefabSiblingGeometry(int width, int height)
    {
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Resources/UI/PopupStore/UIPopupStore.prefab");
        var hud = root.GetComponent<PopupStoreCurrentGradeHud>();
        var label = (TMP_Text)new SerializedObject(hud).FindProperty("_nextGradeText").objectReferenceValue;
        RectTransform title = label.rectTransform;
        RectTransform track = (RectTransform)title.parent.Find("Grade Progress Track");
        Assert.AreEqual(title.parent, track.parent);
        Assert.AreEqual(title.anchorMin, title.anchorMax);
        Assert.AreEqual(title.anchorMin, track.anchorMin);
        Assert.AreEqual(track.anchorMin, track.anchorMax);
        Assert.AreEqual(new Vector2(.5f, .5f), title.pivot);
        Assert.AreEqual(title.pivot, track.pivot);
        float scale = Mathf.Min(width / 1672f, height / 941f);
        Rect Box(RectTransform transform)
            => new Rect((transform.anchoredPosition - transform.sizeDelta * .5f) * scale,
                transform.sizeDelta * scale);
        Assert.IsTrue(PandaUiClearance13.Accept(Box(title), Box(track), scale, false));
        Assert.IsTrue(label.enableAutoSizing);
        Assert.AreEqual(TextWrappingModes.NoWrap, label.textWrappingMode);
    }

    [Test]
    public void RejectOldOffsetOverlapAndOverflow()
    {
        var track = new Rect(-392.5f, 388, 565, 40);
        var title = new Rect(-118, 413.5f, 160, 35);
        Assert.AreEqual(-14.5f, PandaUiClearance13.Gap(title, track));
        Assert.IsFalse(PandaUiClearance13.Accept(title, track, 1, false));
        Assert.IsFalse(PandaUiClearance13.Accept(new Rect(-145, 432, 160, 32), track, 1, false));
        Assert.IsFalse(PandaUiClearance13.Accept(new Rect(-190, 432, 160, 32), track, 1, true));
    }
}
#endif
