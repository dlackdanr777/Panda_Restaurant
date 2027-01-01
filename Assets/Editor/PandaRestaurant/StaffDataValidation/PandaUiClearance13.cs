#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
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
        // A preview component may be present but unbound. Match the HUD's actual source.
        var binding = typeof(PopupStoreCurrentGradeHud).GetField("_boundPreview",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var phase = hud ? binding?.GetValue(hud) as PopupStorePhasePreview : null;
        bool usePhase = phase && phase.isActiveAndEnabled;
        if (hud && binding == null) Row("PHASE_SOURCE_UNKNOWN", string.Empty, string.Empty, default);
        bool gradeExpected = true;
        if (usePhase)
        {
            using (var config = new SerializedObject(hud))
                gradeExpected = config.FindProperty("_showSecuredGradeLabel")?.boolValue ?? true;
            InspectPhase(phase, hud, track, forced, root.transform, Row);
        }
        if (requireGrade && !tested && gradeExpected) Row("GRADE_MISSING", string.Empty, string.Empty, default);
        File.WriteAllText(file, log.ToString());
        PandaUiReview13.Snapshot(root, forced, Path.ChangeExtension(file, "details.tsv"));
        if (Application.isPlaying && !forced)
            ObserveContext(root.transform, items, Path.ChangeExtension(file, "context.tsv"));
    }

    // R14 samples geometry and hit candidates only. Neither handler dispatch nor forced layout.
    static void InspectPhase(PopupStorePhasePreview phase, PopupStoreCurrentGradeHud hud,
        RectTransform track, Camera forced, Transform scope, Action<string, string, string, Rect> row)
    {
        string mode = phase.IsAccountMode ? "ACCOUNT" : "PREVIEW";
        var session = phase.Session;
        string state = session == null ? "NO_SESSION" : session.State.ToString();
        row("PHASE_MODE", mode, state, default);
        var label = hud ? new SerializedObject(hud).FindProperty("_phaseProgressText")?.objectReferenceValue as TMP_Text : null;
        if (!label && track)
            label = track.Find("Editor Phase Progress Label")?.GetComponent<TMP_Text>();
        if (!label || !track || !track.TryGetComponent<Image>(out var background) || !label.canvas)
        {
            row("PHASE_BINDING_MISSING", mode, state, default);
            return;
        }
        string key = Key(label.transform, scope);
        var canvas = label.canvas.rootCanvas;
        var camera = forced ? forced : canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (!camera && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
        {
            row("PHASE_NO_CAMERA", key, state, default);
            return;
        }
        var bar = Bounds(background, camera);
        row("PHASE_TRACK", key, state, bar);
        if (!Drawn(background) || !Drawn(label) || !MeshBounds(label, camera, out var ink))
        {
            row("PHASE_HIDDEN_OR_PENDING", key, state, bar);
            return;
        }
        bool inside = ink.xMin >= bar.xMin && ink.yMin >= bar.yMin && ink.xMax <= bar.xMax &&
            ink.yMax <= bar.yMax && bar.width > 0 && bar.height > 0 && ink.width > 0 && ink.height > 0;
        bool fits = inside && !label.isTextOverflowing && !label.isTextTruncated && label.textInfo.lineCount == 1;
        row(fits ? "PHASE_IN_TRACK_REVIEW" : "PHASE_FIT_REVIEW", key, state, ink);
        if (session == null) return;
        string expected = session.State == PopupStorePhaseState.Playing ? phase.GoalText
            : session.State == PopupStorePhaseState.Countdown ? "\uB2E4\uC74C \uB2E8\uACC4 \u00B7 " + session.CountdownValue : phase.TransitionText;
        if (expected != null && !string.Equals(label.text, expected, StringComparison.Ordinal))
            row("PHASE_CONTENT_MISMATCH", key, state, ink);
    }

    static bool Drawn(Graphic g) => g && g.isActiveAndEnabled && g.canvas && !g.canvasRenderer.cull
        && g.color.a > .001f && g.canvasRenderer.GetInheritedAlpha() > .001f && g.canvasRenderer.GetAlpha() > .001f;

    static void ObserveContext(Transform scope, List<Entry> local, string file)
    {
        var csv = new StringBuilder("kind\tpath\tpeer\tx\ty\tw\th\tframe\n");
        void Write(string kind, string path, string peer, Rect rect)
        {
            csv.AppendLine(string.Join("\t", kind, path, peer, F(rect.x), F(rect.y), F(rect.width),
                F(rect.height), Time.frameCount.ToString(CultureInfo.InvariantCulture)));
        }
        var parent = scope.GetComponentInParent<Canvas>();
        if (!parent) parent = scope.GetComponentInChildren<Canvas>();
        var canvas = parent ? parent.rootCanvas : null;
        if (!canvas)
        {
            Write("CANVAS_UNAVAILABLE", "", "", default);
            File.WriteAllText(file, csv.ToString());
            return;
        }
        var context = canvas.transform;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if ((!camera && canvas.renderMode != RenderMode.ScreenSpaceOverlay) || canvas.targetDisplay != 0)
        {
            Write("CANVAS_PROJECTION_UNSUPPORTED", "", "", default);
            File.WriteAllText(file, csv.ToString());
            return;
        }
        Write("CANVAS_SCOPE", Key(scope, null), Key(context, null), default);
        if (context != scope && scope.IsChildOf(context))
        {
            foreach (var g in context.GetComponentsInChildren<Graphic>(false))
            {
                if (!Drawn(g) || g.transform.IsChildOf(scope) || g.canvas.rootCanvas != canvas ||
                    g.GetComponentInParent<TMP_InputField>() || g.GetComponentInParent<InputField>()) continue;
                bool isText = g is TMP_Text || g is Text;
                var foreign = Bounds(g, camera);
                if (g is TMP_Text tmp && !MeshBounds(tmp, camera, out foreign)) continue;
                foreach (var e in local)
                {
                    if ((!isText && !e.text) || !e.graphic || !e.graphic.canvas ||
                        e.graphic.canvas.rootCanvas != canvas || !e.box.Overlaps(foreign)) continue;
                    var intersection = Rect.MinMaxRect(Mathf.Max(e.box.xMin, foreign.xMin),
                        Mathf.Max(e.box.yMin, foreign.yMin), Mathf.Min(e.box.xMax, foreign.xMax), Mathf.Min(e.box.yMax, foreign.yMax));
                    if (intersection.width <= .5f || intersection.height <= .5f) continue;
                    string kind = isText && e.text ? "CANVAS_TEXT_REVIEW" : "CANVAS_EDGE_REVIEW";
                    if (Masked(g) || Masked(e.graphic)) kind += "_MASK";
                    Write(kind, Key(e.graphic.transform, null), Key(g.transform, null), intersection);
                }
            }
        }
        var system = EventSystem.current;
        if (!system || !system.isActiveAndEnabled)
        {
            Write("BTN_NO_EVENT_SYSTEM", "", "", default);
            File.WriteAllText(file, csv.ToString());
            return;
        }
        var hits = new List<RaycastResult>();
        var samples = new[] { Vector2.zero, Vector2.left, Vector2.right, Vector2.up, Vector2.down };
        foreach (var button in context.GetComponentsInChildren<Button>(false))
        {
            if (!button.isActiveAndEnabled || !button.IsInteractable() ||
                !(button.transform is RectTransform rect)) continue;
            string id = Key(rect, null);
            if (rect.rect.width <= 0 || rect.rect.height <= 0)
            {
                Write("BTN_VISIBILITY_REVIEW", id, "", default);
                continue;
            }
            if (!Drawn(button.targetGraphic))
                Write("BTN_VISIBILITY_REVIEW", id, "", default);
            foreach (var offset in samples)
            {
                var position = Project(camera, rect.TransformPoint(rect.rect.center +
                    Vector2.Scale(rect.rect.size, offset) * .40f));
                var pt = new Rect(position, Vector2.zero);
                if (position.x < 0 || position.x >= Screen.width || position.y < 0 || position.y >= Screen.height)
                {
                    Write("BTN_OUTSIDE", id, "", pt);
                    continue;
                }
                var pointer = new PointerEventData(system) { position = position, pointerId = -1 };
                system.RaycastAll(pointer, hits);
                var hit = hits.Count == 0 ? null : hits[0].gameObject;
                if (!hit) { Write("BTN_NO_HIT", id, "", pt); continue; }
                var receiver = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit);
                Write(receiver == button.gameObject ? "BTN_HIT_CANDIDATE" : "BTN_INTERCEPT_REVIEW",
                    id, Key(hit.transform, null), pt);
            }
        }
        File.WriteAllText(file, csv.ToString());
    }
}
#endif
