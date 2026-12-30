#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public static class PandaUiReview13
{
    public static string Flags(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "EMPTY";
        string text = raw.Replace("\r\n", "\n");
        var flags = new StringBuilder();
        if (text.Contains("\uFFFD") || text.Contains("\u25A1")) flags.Append("GLYPH ");
        if (Regex.IsMatch(text, @"\{(?:\d+|[a-zA-Z_]\w*)(?:[,:][^{}]*)?\}|%[dsf]|\$\{"))
            flags.Append("TOKEN ");
        if (Regex.IsMatch(text, @"(?<![A-Za-z])(?:NaN|Infinity|null|undefined)(?![A-Za-z])|∞",
            RegexOptions.IgnoreCase)) flags.Append("VALUE ");
        if (Regex.IsMatch(text, @"[ \t]{2,}|[ \t]+[,.!?%]|\n\n\n|\\n")) flags.Append("SPACE ");
        if (Regex.IsMatch(text,
            @"(?:됬|됐읍|할수있|할 수있|할수 있|갯수|몇일|되었읍|지급됌|보상받기|Per minutes)"))
            flags.Append("COPY ");
        if (Regex.IsMatch(text, @"(?:\d\s*%%|[+−-]{2}\d|\d[,.]\s+\d)")) flags.Append("UNIT ");
        if (Regex.IsMatch(text, @"^[a-zA-Z][\w-]*(?:\.[\w-]+){2,}$")) flags.Append("KEY ");
        return flags.ToString().Trim();
    }

    static string Index(Transform transform, Transform root)
    {
        string key = transform.GetSiblingIndex().ToString();
        while (transform != root && transform.parent)
        {
            transform = transform.parent;
            key = transform.GetSiblingIndex() + "/" + key;
        }
        return key;
    }

    static string F(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    public static void Snapshot(GameObject root, Camera forced, string path)
    {
        using (var writer = new StreamWriter(path, false, new UTF8Encoding(false)))
        {
            writer.WriteLine("index\tkind\tframe\tx\ty\tw\th\tactive\talpha\tfont\tpoint\tlines\tchars\talign\tcolor\tflags\tinput\tinstance");
            foreach (var graphic in root.GetComponentsInChildren<Graphic>(true))
            {
                if (!(graphic is TMP_Text || graphic is Text || graphic is Image || graphic is RawImage)) continue;
                if (graphic.GetComponentInParent<TMP_InputField>(true)
                    || graphic.GetComponentInParent<InputField>(true)) continue;
                var canvas = graphic.GetComponentInParent<Canvas>(true);
                if (!canvas) continue;
                canvas = canvas.rootCanvas;
                Camera camera = forced
                    ? forced
                    : canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                var corners = new Vector3[4];
                graphic.rectTransform.GetWorldCorners(corners);
                Vector2 low = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
                Vector2 high = -low;
                foreach (var point in corners)
                {
                    var screenPoint = RectTransformUtility.WorldToScreenPoint(camera, point);
                    low = Vector2.Min(low, screenPoint);
                    high = Vector2.Max(high, screenPoint);
                }
                string font = string.Empty, alignment = string.Empty, flags = string.Empty;
                string kind = graphic.GetType().Name;
                float size = 0;
                int lines = 0, characters = 0;
                bool visible = graphic.isActiveAndEnabled && !graphic.canvasRenderer.cull;
                if (graphic is TMP_Text tmp)
                {
                    font = tmp.font ? tmp.font.GetInstanceID().ToString() : "missing";
                    size = tmp.fontSize;
                    alignment = tmp.alignment.ToString();
                    lines = visible && tmp.textInfo != null ? tmp.textInfo.lineCount : 0;
                    characters = tmp.text?.Length ?? 0;
                    flags = Flags(tmp.text);
                    if (visible && (tmp.isTextOverflowing || tmp.isTextTruncated)) flags += " FIT";
                    if (visible && tmp.enableAutoSizing && size <= tmp.fontSizeMin + .05f) flags += " MIN";
                    if (visible && tmp.textInfo != null && tmp.textInfo.lineInfo != null
                        && lines > 1 && lines <= tmp.textInfo.lineInfo.Length
                        && tmp.textInfo.lineInfo[lines - 1].visibleCharacterCount == 1)
                        flags += " ORPHAN";
                }
                else if (graphic is Text text)
                {
                    font = text.font ? text.font.GetInstanceID().ToString() : "missing";
                    size = text.fontSize;
                    alignment = text.alignment.ToString();
                    characters = text.text?.Length ?? 0;
                    flags = Flags(text.text);
                }
                if (!camera && canvas.renderMode != RenderMode.ScreenSpaceOverlay) flags += " NO_CAMERA";
                float alpha = graphic.color.a * graphic.canvasRenderer.GetInheritedAlpha();
                if (visible && alpha <= .001f && graphic.raycastTarget) flags += " TRANSPARENT_RAYCAST";
                if (visible && (high.x <= low.x || high.y <= low.y)) flags += " ZERO";
                writer.WriteLine(string.Join("\t", Index(graphic.transform, root.transform),
                    kind, Time.frameCount.ToString(), F(low.x), F(low.y), F(high.x - low.x),
                    F(high.y - low.y), visible ? "1" : "0", F(alpha), font, F(size),
                    lines.ToString(), characters.ToString(), alignment,
                    ColorUtility.ToHtmlStringRGBA(graphic.color), flags.Trim(),
                    graphic.raycastTarget ? "1" : "0", graphic.GetInstanceID().ToString()));
            }
        }
    }
}
#endif
