#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// Read authored references, even when the graphic disappeared from the active scan.
// Only the two isolated, first-selection album cases expect unlocked data here.
internal static class PandaStatEvidence14
{
    internal static T Ref<T>(Component owner, string property) where T : UnityEngine.Object
    {
        if (!owner) return null;
        using (var serialized = new SerializedObject(owner))
            return serialized.FindProperty(property)?.objectReferenceValue as T;
    }

    internal static string Inspect(UIImageAndText field, UIImageAndImage signs, string expected)
    {
        if (!field || !field.Text || !signs) return "BINDING";
        var text = field.Text;
        var first = Ref<Image>(signs, "_image1");
        var second = Ref<Image>(signs, "_image2");
        if (!first || !second || first == second) return "SIGN_BINDING";
        if (text.transform.parent != signs.transform || first.transform.parent != text.transform ||
            second.transform.parent != text.transform) return "ROW_BINDING";
        if (first.gameObject.activeSelf || second.gameObject.activeSelf) return "SIGN_VISIBLE";
        if (!text.isActiveAndEnabled || !field.gameObject.activeInHierarchy || !text.canvas ||
            text.canvasRenderer.cull || text.color.a <= .01f || text.canvasRenderer.GetInheritedAlpha() <= .01f ||
            text.canvasRenderer.GetAlpha() <= .01f) return "NOT_DRAWN";
        if (string.IsNullOrWhiteSpace(expected) || string.IsNullOrWhiteSpace(text.text)) return "EMPTY";
        if (text.text == "???" && expected != "???") return "LOCKED_OR_WRONG_SELECTION";
        if (!string.Equals(text.text, expected, StringComparison.Ordinal)) return "VALUE_MISMATCH";
        if (text.alignment != TextAlignmentOptions.Center || text.isTextOverflowing || text.isTextTruncated)
            return "FIT";
        var canvas = text.canvas.rootCanvas;
        var cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (canvas.targetDisplay != 0 || (!cam && canvas.renderMode != RenderMode.ScreenSpaceOverlay))
            return "PROJECTION";
        var info = text.textInfo;
        if (info == null || info.characterCount < 1 || info.characterInfo == null ||
            info.characterCount > info.characterInfo.Length) return "NO_MESH";
        var masks = text.GetComponentsInParent<RectMask2D>();
        bool visible = false;
        for (int i = 0; i < info.characterCount; ++i)
        {
            var c = info.characterInfo[i];
            if (!c.isVisible) continue;
            if (c.color.a == 0) return "GLYPH_ALPHA";
            foreach (var v in new[] { c.bottomLeft, c.topLeft, c.topRight, c.bottomRight })
            {
                var world = text.transform.TransformPoint(v);
                var p = RectTransformUtility.WorldToScreenPoint(cam, world);
                if (!(p.x >= 0 && p.y >= 0 && p.x < Screen.width && p.y < Screen.height))
                    return "OUTSIDE";
                if (text.maskable)
                    foreach (var mask in masks)
                        if (mask.isActiveAndEnabled && !RectTransformUtility.RectangleContainsScreenPoint(
                            (RectTransform)mask.transform, p, cam)) return "MASK_EDGE";
            }
            visible = true;
        }
        return visible ? "DRAW_CANDIDATE" : "NO_GLYPH";
    }

    internal static bool Record(string screen, Component root, string file)
    {
        var lines = new StringBuilder("frame\tfield\tresult\n");
        bool ok = true;
        void Add(string field, string result)
        {
            lines.Append(Time.frameCount).Append('\t').Append(field).Append('\t').AppendLine(result);
            if (result != "DRAW_CANDIDATE") ok = false;
        }
        void Check(Component view, string effect, string scoreValue, string effectValue)
        {
            string score = "<color=" + Utility.ColorToHex(Utility.GetColor(ColorType.Positive)) +
                ">" + scoreValue + "</color> \uC810 \uC99D\uAC00";
            Add("score", Inspect(Ref<UIImageAndText>(view, "_scoreGroup"),
                Ref<UIImageAndImage>(view, "_scoreSignGroup"), score));
            Add("effect", Inspect(Ref<UIImageAndText>(view, effect),
                Ref<UIImageAndImage>(view, "_effectSignGroup"), effectValue));
        }
        if (screen == "P_UIFurniture")
        {
            var views = root.GetComponentsInChildren<UIFurniturePreview>(false);
            if (views.Length != 1 || views[0].SelectedData == null) Add("preview", "SELECTION");
            else
            {
                var data = views[0].SelectedData;
                Check(views[0], "_tipPerMinuteGroup", data.AddScore.ToString(),
                    Utility.GetEquipEffectDescription(data.EquipEffectType, data.EffectValue));
            }
        }
        else if (screen == "P_UIKitchen")
        {
            var views = root.GetComponentsInChildren<UIKitchenPreview>(false);
            if (views.Length != 1 || views[0].SelectedData == null) Add("preview", "SELECTION");
            else
            {
                var data = views[0].SelectedData;
                bool speed = data.EquipEffectType == EquipEffectType.AddCookSpeed;
                Check(views[0], speed ? "_cookSpeedGroup" : "_tipPerMinuteGroup", data.AddScore.ToString(),
                    Utility.GetEquipEffectDescription(data.EquipEffectType, data.EffectValue));
                var other = Ref<UIImageAndText>(views[0], speed ? "_tipPerMinuteGroup" : "_cookSpeedGroup");
                if (!other || other.gameObject.activeInHierarchy) Add("otherEffect", "TITLE_STATE");
            }
        }
        else return true;
        File.WriteAllText(file, lines.ToString());
        return ok;
    }
}
#endif
