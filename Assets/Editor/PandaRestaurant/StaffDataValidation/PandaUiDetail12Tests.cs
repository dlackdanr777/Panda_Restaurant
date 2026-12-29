#if UNITY_EDITOR
using NUnit.Framework;
using UnityEngine;
using TMPro;

public class PandaUiDetail12Tests
{
    [TestCase(null, null, false)]
    [TestCase("", "", false)]
    [TestCase("10_MiniGame", null, false)]
    [TestCase("10_MiniGame", "11_MiniGame", false)]
    [TestCase("10_MiniGame", "10_minigame", false)]
    [TestCase("10_MiniGame", "10_MiniGame", true)]
    public void OnlySelectedClock(string selected, string incoming, bool expected)
    {
        Assert.AreEqual(expected, UIRecipePreview.IsSelectedRecipeClock(selected, incoming));
    }

    [Test]
    public void ValueKeepsAlphaAndTextAfterRebind()
    {
        var go = new GameObject("RecipeTest", typeof(RectTransform));
        try
        {
            go.SetActive(false);
            var first = go.AddComponent<TextMeshProUGUI>();
            var child = new GameObject("Price", typeof(RectTransform));
            child.transform.SetParent(go.transform, false);
            var price = child.AddComponent<TextMeshProUGUI>();
            price.enableAutoSizing = true;
            price.fontSizeMax = 35;
            price.fontSizeMin = 16;
            price.color = Color.red;
            first.color = new Color(0, 0, 0, .25f);
            first.text = "???";
            for (int i = 0; i < 2; i++) UIRecipePreview.MatchValueStyle(first, price);
            Assert.AreEqual("???", first.text);
            Assert.IsTrue(first.enableAutoSizing);
            Assert.AreEqual(35f, first.fontSizeMax);
            Assert.AreEqual(16f, first.fontSizeMin);
            Assert.AreEqual(.25f, first.color.a, .005f);
            Assert.AreEqual(TextAlignmentOptions.Center, first.alignment);
        }
        finally { Object.DestroyImmediate(go); }
    }
}
#endif
