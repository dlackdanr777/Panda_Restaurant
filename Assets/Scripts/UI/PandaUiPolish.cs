using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Only explicit references from authored views. Never create controls, materials or input handlers.
public static class PandaUiPolish
{
    public static readonly Color Ink = new Color32(72, 42, 30, 255);

    public static void Label(TMP_Text label, TextAlignmentOptions alignment, Color ink)
    {
        if (!label) return;
        ink.a = label.color.a;
        if (label.color != ink) label.color = ink;
        if (label.alignment != alignment) label.alignment = alignment;
    }

    public static void Press(Button button)
    {
        if (!button || !button.targetGraphic || button.GetComponent<ButtonPressEffect>()) return;
        // Keep custom state machines, sprite transitions and explicitly disabled transitions.
        if (button.transition != Selectable.Transition.ColorTint) return;
        var colors = button.colors;
        Color normal = colors.normalColor;
        colors.pressedColor = new Color(normal.r * .86f, normal.g * .79f, normal.b * .72f, normal.a);
        colors.fadeDuration = .075f;
        button.colors = colors;
    }

    public static void ActionStyle(Button button, Color background, Color ink)
    {
        Press(button);
        if (!button || !button.image || button.image.gameObject != button.gameObject ||
            button.transition == Selectable.Transition.Animation ||
            button.transition == Selectable.Transition.SpriteSwap) return;
        var label = button.GetComponentInChildren<TMP_Text>(true);
        if (!label || label.transform == button.transform || label.GetComponentInParent<Button>(true) != button) return;
        background.a = button.image.color.a;
        button.image.color = background;
        Label(label, TextAlignmentOptions.Center, ink);
    }

    // Keep the designer's font asset and auto-fit range. A gain is allowed only with headroom.
    public static void FitCount(TMP_Text label, float authoredSize, float factor)
    {
        if (!label || label.enableAutoSizing || !label.font || authoredSize <= 0f) return;
        var box = label.rectTransform.rect;
        float size = Mathf.Min(authoredSize * Mathf.Clamp(factor, 1f, 1.22f), box.height * .82f);
        if (size > authoredSize && !string.IsNullOrEmpty(label.text))
        {
            label.fontSize = size;
            var need = label.GetPreferredValues(label.text, Mathf.Infinity, Mathf.Infinity);
            if (need.x <= box.width - 2f && need.y <= box.height && label.margin == Vector4.zero) return;
        }
        label.fontSize = authoredSize;
    }

    public static float PanelScale(float value) => Mathf.Clamp(value, .78f, 1f);

    public static void AbsoluteValue(UIImageAndText group, UIImageAndImage signs)
    {
        if (!group || !group.Text) return;
        if (signs) signs.HideComparisonLeaves(group.Text.transform);
        var label = group.Text;
        label.alignment = TextAlignmentOptions.Center;
        var margin = label.margin;
        float scale = label.canvas ? Mathf.Max(.0001f, label.canvas.scaleFactor) : 1f;
        margin.x = Mathf.Max(margin.x, 6f / scale);
        label.margin = margin;
        var rect = group.transform as RectTransform;
        if (!rect || rect.parent == null || rect.parent.GetComponent<LayoutGroup>()) return;
        if (!Mathf.Approximately(rect.anchorMin.x, rect.anchorMax.x)) return;
        var position = rect.anchoredPosition;
        position.x = 0f;
        rect.anchoredPosition = position;
    }
}
