#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class PandaUiClearance13
{
    struct Entry
    {
        public Graphic graphic;
        public Rect box;
        public string key;
        public bool text;
    }

    static Vector2 Project(Camera camera, Vector3 point)
        => RectTransformUtility.WorldToScreenPoint(camera, point);

    static Rect Bounds(Graphic graphic, Camera camera)
    {
        var corners = new Vector3[4];
        graphic.rectTransform.GetWorldCorners(corners);
        Vector2 low = Project(camera, corners[0]), high = low;
        for (int index = 1; index < 4; index++)
        {
            var point = Project(camera, corners[index]);
            low = Vector2.Min(low, point);
            high = Vector2.Max(high, point);
        }
        return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
    }

    static bool MeshBounds(TMP_Text text, Camera camera, out Rect rect)
    {
        rect = default;
        var info = text.textInfo;
        if (info == null || info.characterCount < 1) return false;
        var low = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        var high = -low;
        bool found = false;
        for (int index = 0; index < info.characterCount; index++)
        {
            var character = info.characterInfo[index];
            if (!character.isVisible) continue;
            foreach (var vertex in new[]
                { character.bottomLeft, character.topLeft, character.topRight, character.bottomRight })
            {
                var point = Project(camera, text.transform.TransformPoint(vertex));
                low = Vector2.Min(low, point);
                high = Vector2.Max(high, point);
                found = true;
            }
        }
        if (found) rect = Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        return found;
    }

    static string Key(Transform transform, Transform root)
    {
        string key = transform.GetSiblingIndex().ToString();
        while (transform != root && transform.parent)
        {
            transform = transform.parent;
            key = transform.GetSiblingIndex() + "/" + key;
        }
        return key;
    }

    static bool Masked(Graphic graphic)
        => graphic.GetComponentInParent<RectMask2D>() || graphic.GetComponentInParent<Mask>();

    static string F(float value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    public static float Gap(Rect title, Rect bar) => title.yMin - bar.yMax;

    public static bool Accept(Rect title, Rect bar, float scale, bool overflow)
    {
        return scale > 0 && !overflow && title.width > 0 && title.height > 0 && bar.height > 0
            && Gap(title, bar) >= scale * 1.5f
            && Mathf.Abs(title.center.x - bar.center.x) <= scale
            && title.xMin >= bar.xMin && title.xMax <= bar.xMax;
    }

    [MenuItem("Tools/Panda Restaurant/UI Detail R13/Scan selected live UI")]
    static void Selected()
    {
        var root = Selection.activeGameObject;
        if (!EditorApplication.isPlaying || !root || !root.activeInHierarchy || !root.scene.IsValid())
            throw new InvalidOperationException("Select one live offline UI root.");
        const string folder = "Logs/PandaUI13";
        Directory.CreateDirectory(folder);
        string file = folder + "/" + Guid.NewGuid().ToString("N") + ".tsv";
        Scan(root, null, file, false);
        Debug.Log("UI13 snapshot " + file);
    }

    public static void Scan(GameObject root, Camera forced, string file, bool requireGrade)
    {
        var items = new List<Entry>();
        var log = new StringBuilder("kind\tleft\tright\tX\tY\tW\tH\tframe\n");
        void Row(string kind, string left, string right, Rect bounds)
        {
            log.AppendLine(string.Join("\t", kind, left, right, F(bounds.x), F(bounds.y),
                F(bounds.width), F(bounds.height), Time.frameCount.ToString()));
        }

        var hud = root.GetComponentInChildren<PopupStoreCurrentGradeHud>(true);
        var grade = hud
            ? new SerializedObject(hud).FindProperty("_nextGradeText")?.objectReferenceValue as TMP_Text
            : null;
        var track = grade && grade.transform.parent
            ? grade.transform.parent.Find("Grade Progress Track") as RectTransform
            : null;
        bool tested = false;
        foreach (var graphic in root.GetComponentsInChildren<Graphic>(false))
        {
            if (!graphic.isActiveAndEnabled || !graphic.canvas
                || !(graphic is TMP_Text || graphic is Image || graphic is RawImage)) continue;
            var canvas = graphic.canvas.rootCanvas;
            var camera = forced ? forced
                : canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            string key = Key(graphic.transform, root.transform);
            if (!camera && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                Row("NO_CAMERA", key, string.Empty, default);
                continue;
            }
            var rect = Bounds(graphic, camera);
            if (graphic.color.a <= .001f || graphic.canvasRenderer.cull
                || graphic.canvasRenderer.GetInheritedAlpha() <= .001f)
            {
                Row("HIDDEN", key, string.Empty, rect);
                continue;
            }
            Rect box = rect;
            if (graphic is TMP_Text text)
            {
                if (!MeshBounds(text, camera, out box))
                {
                    Row("EMPTY_OR_PENDING", key, string.Empty, rect);
                    continue;
                }
                bool overflow = text.isTextOverflowing || text.isTextTruncated;
                Row(overflow ? "OVERFLOW" : "TEXT", key, Masked(graphic) ? "mask" : string.Empty, box);
                if (text == grade && track && track.gameObject.activeInHierarchy
                    && track.TryGetComponent<Image>(out var background) && background.enabled)
                {
                    var bar = Bounds(background, camera);
                    float scale = bar.width / 565f;
                    tested = true;
                    bool pass = Accept(rect, bar, scale, overflow)
                        && text.textInfo.lineCount == 1 && rect.height > 0 && bar.width > 0;
                    Row(pass ? "GRADE_RECT_OK" : "GRADE_RECT_FAIL", key,
                        Key(track, root.transform), rect);
                    Row("BAR", Key(track, root.transform), string.Empty, bar);
                    Row("RECT_GAP_QUAD_GAP_CENTER_OFFSET_SCALE", key, string.Empty,
                        new Rect(Gap(rect, bar), Gap(box, bar),
                            rect.center.x - bar.center.x, scale));
                }
            }
            items.Add(new Entry { graphic = graphic, box = box, key = key, text = graphic is TMP_Text });
        }

        for (int left = 0; left < items.Count; left++)
        {
            var a = items[left];
            if (!a.text) continue;
            for (int right = 0; right < items.Count; right++)
            {
                var b = items[right];
                if (left == right || (b.text && right < left)) continue;
                float x = Mathf.Max(a.box.xMin, b.box.xMin);
                float y = Mathf.Max(a.box.yMin, b.box.yMin);
                float width = Mathf.Min(a.box.xMax, b.box.xMax) - x;
                float height = Mathf.Min(a.box.yMax, b.box.yMax) - y;
                if (width <= .5f || height <= .5f) continue;
                bool inside = !b.text && width >= a.box.width - .5f && height >= a.box.height - .5f;
                string kind = b.text ? "TEXT_PAIR" : inside ? "CONTAINED_REVIEW" : "IMAGE_EDGE";
                if (Masked(a.graphic) || Masked(b.graphic)) kind += "_MASK";
                Row(kind, a.key, b.key, new Rect(x, y, width, height));
            }
        }
        if (requireGrade && !tested) Row("GRADE_MISSING", string.Empty, string.Empty, default);
        File.WriteAllText(file, log.ToString());
        PandaUiReview13.Snapshot(root, forced, Path.ChangeExtension(file, "details.tsv"));
    }
}
#endif
