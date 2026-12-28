#if UNITY_EDITOR
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

// No account, scene load, Play transition, save, ad, purchase or SDK.
public sealed class PandaUiR4Tests
{
    private GameObject _root;
    private Button _button;
    private TextMeshProUGUI _label;

    [SetUp]
    public void SetUp()
    {
        _root = new GameObject("PandaUiR4Fixture", typeof(RectTransform));
        _root.hideFlags = HideFlags.HideAndDontSave;
        _root.SetActive(false);
        _root.AddComponent<Image>();
        _button = _root.AddComponent<Button>();
        _button.targetGraphic = _root.GetComponent<Image>();
        var child = new GameObject("Label", typeof(RectTransform));
        child.transform.SetParent(_root.transform, false);
        _label = child.AddComponent<TextMeshProUGUI>();
    }

    [TearDown]
    public void TearDown()
    {
        if (_root) Object.DestroyImmediate(_root);
    }

    [Test]
    public void TintIsIdempotentAndDoesNotChangeInput()
    {
        _button.transition = Selectable.Transition.ColorTint;
        _button.interactable = false;
        var original = _button.colors;
        var rect = ((RectTransform)_button.transform).rect;
        int count = 0;
        _button.onClick.AddListener(() => ++count);
        PandaUiPolish.Press(_button);
        var pressed = _button.colors.pressedColor;
        for (int i = 0; i < 100; ++i) PandaUiPolish.Press(_button);
        Assert.That(_button.colors.pressedColor, Is.EqualTo(pressed));
        Assert.That(pressed.r, Is.LessThan(original.normalColor.r));
        Assert.That(_button.colors.disabledColor, Is.EqualTo(original.disabledColor));
        Assert.That(_button.interactable, Is.False);
        Assert.That(((RectTransform)_button.transform).rect, Is.EqualTo(rect));
        Assert.That(count, Is.Zero);
        _button.onClick.Invoke();
        Assert.That(count, Is.EqualTo(1));
    }

    [TestCase(Selectable.Transition.None)]
    [TestCase(Selectable.Transition.Animation)]
    [TestCase(Selectable.Transition.SpriteSwap)]
    public void ExistingTransitionIsPreserved(Selectable.Transition transition)
    {
        _button.transition = transition;
        var before = _button.colors;
        PandaUiPolish.Press(_button);
        Assert.That(_button.transition, Is.EqualTo(transition));
        Assert.That(_button.colors, Is.EqualTo(before));
    }

    [Test]
    public void PreservesAlphaFontContentAndAutoFit()
    {
        _label.color = new Color(1, 1, 1, .37f);
        _label.enableAutoSizing = true;
        _label.text = "999,999 / 1,000,000";
        var size = _label.fontSize;
        var font = _label.font;
        PandaUiPolish.Label(_label, TextAlignmentOptions.Center, PandaUiPolish.Ink);
        PandaUiPolish.FitCount(_label, size, 2);
        Assert.That(_label.text, Is.EqualTo("999,999 / 1,000,000"));
        Assert.That(_label.font, Is.SameAs(font));
        Assert.That(_label.color.a, Is.EqualTo(.37f).Within(.005f));
        Assert.That(_label.fontSize, Is.EqualTo(size));
        Assert.That(_label.enableAutoSizing, Is.True);
    }

    [Test]
    public void PopupActionDoesNotUnlockOrReparent()
    {
        _button.interactable = false;
        var sprite = _button.image.sprite;
        PandaUiPolish.ActionStyle(_button, Color.red, Color.white);
        Assert.That(_button.image.sprite, Is.SameAs(sprite));
        Assert.That(_button.image.color, Is.EqualTo(Color.red));
        Assert.That(_label.transform.parent, Is.SameAs(_root.transform));
        Assert.That(_button.interactable, Is.False);
    }

    [TestCase(-1f, .78f)]
    [TestCase(.88f, .88f)]
    [TestCase(2f, 1f)]
    public void ScaleBounds(float value, float expected)
    {
        Assert.That(PandaUiPolish.PanelScale(value), Is.EqualTo(expected));
    }
}
#endif
