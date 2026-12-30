#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// The three saved world labels use world TMP units, so UI rectangle/pixel tests
// cannot validate them. Rebuild only their saved transforms, sprite and text.
public static class EN02WorldSignChecks
{
    [Serializable] public sealed class Report
    {
        public string method = "Isolated locked-display projections. Exact saved ordinary Transform/RectTransform ancestry, SpriteRenderer signs, TMP fields and sorting; saved MainCamera floor2/floor3 targets and CameraController.AdjustCamera aspect formula. No gameplay controller, Init, floor/account/challenge query, interaction or save.";
        public int targets, observations, outsideSign, outsideViewport, missingEnglish, glyphFailures;
        public List<Binding> checkedBindings = new List<Binding>();
        public List<string> captures = new List<string>();
        public List<string> limitations = new List<string>();
    }
    [Serializable] public sealed class Binding
    {
        public string source, key, text, floor;
        public bool measured = true, translated = true, glyphs = true, fitsSprite = true, fitsViewport = true;
        public List<Projection> projections = new List<Projection>();
    }
    [Serializable] public sealed class Projection
    {
        public int width, height;
        public float orthographicSize, projectedGlyphHeight;
        public Vector2 glyphMinimum, glyphMaximum, signMinimum, signMaximum;
        public Vector3 cameraPosition;
    }
    sealed class Target
    {
        public long text, rect, sprite, mesh;
        public string floor;
        public TextMeshPro display;
        public SpriteRenderer sign;
        public Binding binding;
    }
    const string Stage = "Assets/Scenes/Stage1.unity";
    static readonly Vector2Int[] Sizes = { new Vector2Int(1920, 1080), new Vector2Int(1280, 720), new Vector2Int(1024, 768) };

    public static Report Run(string outputDirectory)
    {
        var report = new Report();
        var blocks = Regex.Split(File.ReadAllText(Stage), @"(?m)(?=^--- !u!)")
            .Where(b => Regex.IsMatch(b, @"^--- !u!\d+ &\d+"))
            .ToDictionary(b => long.Parse(Regex.Match(b, @"^--- !u!\d+ &(\d+)").Groups[1].Value), b => b);
        var scene = EditorSceneManager.NewPreviewScene();
        var root = new GameObject("EN02 saved world signs");
        SceneManager.MoveGameObjectToScene(root, scene); root.SetActive(false);
        var transforms = new Dictionary<long, Transform>();
        var targets = new[] {
            new Target { text = 705189909, rect = 705189908, sprite = 1482883571, mesh = 705189910, floor = "floor3" },
            new Target { text = 707600762, rect = 707600761, sprite = 505191173, mesh = 707600763, floor = "floor2" },
            new Target { text = 1788753650, rect = 1788753649, sprite = 1306196245, mesh = 1788753651, floor = "floor2" }
        };
        using (var fonts = new EN02SerializedLayout())
        using (PandaLocale.BeginPreview("en", new PandaLocale.MemoryPreferenceStore(), fontResolver: _ => null))
        try
        {
            Transform BuildTransform(long id)
            {
                if (id == 0) return root.transform;
                if (transforms.TryGetValue(id, out var existing)) return existing;
                string b = blocks[id]; long goId = EN02SerializedLayout.Ref(b, "m_GameObject");
                string goSource = blocks[goId];
                string name = EN02SerializedLayout.Scalar(goSource, "m_Name");
                var go = b.StartsWith("--- !u!224") ? new GameObject(name, typeof(RectTransform)) : new GameObject(name);
                SceneManager.MoveGameObjectToScene(go, scene); go.SetActive(false);
                go.layer = (int)EN02SerializedLayout.Number(goSource, "m_Layer", 0);
                var t = go.transform; transforms[id] = t;
                t.SetParent(BuildTransform(EN02SerializedLayout.Ref(b, "m_Father")), false);
                t.localPosition = V3(b, "m_LocalPosition", Vector3.zero);
                t.localScale = V3(b, "m_LocalScale", Vector3.one);
                var q = V4(b, "m_LocalRotation"); t.localRotation = new Quaternion(q.x, q.y, q.z, q.w);
                if (t is RectTransform rect)
                {
                    rect.anchorMin = V2(b, "m_AnchorMin"); rect.anchorMax = V2(b, "m_AnchorMax");
                    rect.pivot = V2(b, "m_Pivot"); rect.sizeDelta = V2(b, "m_SizeDelta");
                    rect.anchoredPosition = V2(b, "m_AnchoredPosition");
                }
                return t;
            }
            foreach (var target in targets)
            {
                string sb = blocks[target.sprite]; long signGo = EN02SerializedLayout.Ref(sb, "m_GameObject");
                long signTransform = Components(blocks[signGo]).First(id => blocks[id].StartsWith("--- !u!4 "));
                target.sign = BuildTransform(signTransform).gameObject.AddComponent<SpriteRenderer>();
                target.sign.sprite = Asset<Sprite>(sb, "m_Sprite");
                target.sign.color = ColorValue(sb, "m_Color");
                target.sign.sortingLayerID = Integer(sb, "m_SortingLayerID");
                target.sign.sortingOrder = Integer(sb, "m_SortingOrder");
                if (EN02SerializedLayout.Number(sb, "m_DrawMode", 0) != 0) throw new InvalidOperationException("World sign uses unsupported non-simple sprite draw mode.");
                target.display = BuildTransform(target.rect).gameObject.AddComponent<TextMeshPro>();
                string tb = blocks[target.text];
                target.display.font = fonts.CloneFont(Asset<TMP_FontAsset>(tb, "m_fontAsset"));
                CopyTextFields(target.display, tb);
                target.display.fontSharedMaterial = target.display.font.material;
                string mesh = blocks[target.mesh];
                target.display.renderer.sortingLayerID = Integer(mesh, "m_SortingLayerID");
                target.display.renderer.sortingOrder = Integer(mesh, "m_SortingOrder");
                string lb = blocks.Values.First(b => b.Contains("guid: 0c3168ac26a75b49b1c3f3c8dd349ece") && EN02SerializedLayout.Ref(b, "label") == target.text);
                var label = target.display.gameObject.AddComponent<PandaLocalizedLabel>();
                var ls = new SerializedObject(label); ls.FindProperty("label").objectReferenceValue = target.display;
                string key = EN02SerializedLayout.Scalar(lb, "key"); ls.FindProperty("key").stringValue = key; ls.ApplyModifiedPropertiesWithoutUndo();
                label.Refresh();
                target.binding = new Binding { source = Stage + ":" + target.text, key = key, floor = target.floor };
                report.checkedBindings.Add(target.binding);
            }
            foreach (var t in transforms.Values) t.gameObject.SetActive(true);
            EN02SerializedLayout.SetDisplayActive(root, true);
            report.targets = targets.Length;
            var cameraGo = new GameObject("Saved MainCamera world projection", typeof(Camera));
            SceneManager.MoveGameObjectToScene(cameraGo, scene); cameraGo.transform.SetParent(root.transform, false);
            var camera = cameraGo.GetComponent<Camera>(); camera.scene = scene;
            string cb = blocks[330585545], controller = blocks[330585548];
            camera.orthographic = EN02SerializedLayout.Number(cb, "orthographic", 0) != 0;
            camera.nearClipPlane = EN02SerializedLayout.Number(cb, "near clip plane", .3f);
            camera.farClipPlane = EN02SerializedLayout.Number(cb, "far clip plane", 1000);
            camera.clearFlags = (CameraClearFlags)(int)EN02SerializedLayout.Number(cb, "m_ClearFlags", 1);
            camera.backgroundColor = ColorValue(cb, "m_BackGroundColor"); camera.cullingMask = -1;
            var cameraRotation = V4(blocks[330585546], "m_LocalRotation");
            camera.transform.rotation = new Quaternion(cameraRotation.x, cameraRotation.y, cameraRotation.z, cameraRotation.w);
            foreach (var size in Sizes)
            {
                var render = new RenderTexture(size.x, size.y, 24); render.Create(); camera.targetTexture = render;
                try
                {
                    float aspectScale = (size.x / (float)size.y) / 2.3333f;
                    camera.orthographicSize = EN02SerializedLayout.Number(cb, "orthographic size", 9) / Mathf.Min(1, aspectScale);
                    foreach (string floor in new[] { "floor2", "floor3" })
                    {
                        camera.transform.position = new Vector3(EN02SerializedLayout.Number(controller, "_hallPos_X", 0), EN02SerializedLayout.Number(controller, "_" + floor + "Pos_Y", 0), V3(blocks[330585546], "m_LocalPosition", Vector3.zero).z);
                        camera.ResetWorldToCameraMatrix(); camera.ResetCullingMatrix();
                        // Each diagnostic capture shows only that floor's saved displays.
                        // Clear the reused target explicitly: an isolated preview Scene has
                        // no saved skybox even though the gameplay camera requests one.
                        foreach (var target in targets)
                        {
                            target.display.renderer.enabled = target.floor == floor;
                            target.sign.enabled = target.floor == floor;
                        }
                        foreach (var target in targets.Where(t => t.floor == floor))
                        {
                            target.display.ForceMeshUpdate(true, true); report.observations++;
                            var binding = target.binding; binding.text = target.display.text;
                            bool translated = !Regex.IsMatch(binding.text, "[가-힣]") && target.display.GetComponent<PandaLocalizedLabel>().LastResult.Status != PandaLocale.TranslationStatus.MissingTranslation;
                            bool glyphs = target.display.font.HasCharacters(PandaLocalizedLabel.VisibleCharacters(binding.text), out uint[] _, true, true);
                            if (!translated) report.missingEnglish++; if (!glyphs) report.glyphFailures++;
                            binding.translated &= translated; binding.glyphs &= glyphs;
                            Rect glyph = Project(camera, target.display.transform, EN02SerializedLayout.VisibleGlyphBounds(target.display));
                            Rect sign = Project(camera, target.sign.transform, target.sign.sprite.bounds);
                            bool fitsSign = Contains(sign, glyph), fitsViewport = Contains(new Rect(0, 0, size.x, size.y), glyph);
                            if (!fitsSign) report.outsideSign++; if (!fitsViewport) report.outsideViewport++;
                            binding.fitsSprite &= fitsSign; binding.fitsViewport &= fitsViewport;
                            binding.projections.Add(new Projection { width = size.x, height = size.y, cameraPosition = camera.transform.position, orthographicSize = camera.orthographicSize, glyphMinimum = glyph.min, glyphMaximum = glyph.max, signMinimum = sign.min, signMaximum = sign.max, projectedGlyphHeight = glyph.height });
                        }
                        var previousTarget = RenderTexture.active; RenderTexture.active = render;
                        GL.Clear(true, true, camera.backgroundColor); RenderTexture.active = previousTarget;
                        camera.Render();
                        string path = Path.Combine(outputDirectory, "common-world-locked-" + floor + "-" + size.x + "x" + size.y + ".png");
                        Capture(render, path); report.captures.Add(Path.GetFullPath(path));
                    }
                }
                finally { camera.targetTexture = null; render.Release(); UnityEngine.Object.DestroyImmediate(render); }
            }
            report.limitations.Add("Locked-state isolated projection validates the saved sign sprites and glyphs, including both saved floor2 lock branches. It does not execute FloorLocker/FloorLockGroup, prove gameplay unlock transitions, surrounding scenery occlusion or Android readability.");
            report.limitations.Add("Sign containment uses the actual simple Sprite bounds, not an invented text rectangle. Screen glyph height is reported separately; world TMP font units are not treated as UI pixels.");
            report.limitations.Add("Captures clear the preview render target to the saved camera background and enable only the current floor's renderers. Sprite appearance uses the preview pipeline default; the saved lit material/light rig is not an appearance regression test.");
        }
        finally
        {
            if (root) { EN02SerializedLayout.SetDisplayActive(root, false); UnityEngine.Object.DestroyImmediate(root); }
            if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
        }
        File.WriteAllText(Path.Combine(outputDirectory, "common-world-signs.json"), JsonUtility.ToJson(report, true));
        return report;
    }

    static int Integer(string b, string field) => int.TryParse(EN02SerializedLayout.Scalar(b, field), out int value) ? value : 0;
    static IEnumerable<long> Components(string b) => Regex.Matches(b, @"component: \{fileID: (\d+)\}").Cast<Match>().Select(m => long.Parse(m.Groups[1].Value));
    static T Asset<T>(string b, string field) where T : UnityEngine.Object
    {
        var match = Regex.Match(b, @"(?m)^  " + field + @": \{fileID: (-?\d+), guid: ([a-f0-9]+)");
        if (!match.Success) return null;
        string path = AssetDatabase.GUIDToAssetPath(match.Groups[2].Value); long id = long.Parse(match.Groups[1].Value);
        return AssetDatabase.LoadAllAssetsAtPath(path).OfType<T>().FirstOrDefault(o => AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o, out string _, out long local) && local == id);
    }
    static void CopyTextFields(TMP_Text text, string b)
    {
        var so = new SerializedObject(text); var p = so.GetIterator(); bool enter = true;
        while (p.NextVisible(enter))
        {
            enter = false; string name = p.name;
            if (!EN02SerializedLayout.Has(b, name)) continue;
            if (p.propertyType == SerializedPropertyType.String) p.stringValue = EN02SerializedLayout.Scalar(b, name);
            else if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = EN02SerializedLayout.Number(b, name, 0) != 0;
            else if (p.propertyType == SerializedPropertyType.Float) p.floatValue = EN02SerializedLayout.Number(b, name, 0);
            else if (p.propertyType == SerializedPropertyType.Integer || p.propertyType == SerializedPropertyType.Enum) p.intValue = Integer(b, name);
            else if (p.propertyType == SerializedPropertyType.Color && EN02SerializedLayout.Scalar(b, name).StartsWith("{")) p.colorValue = ColorValue(b, name);
            else if (p.propertyType == SerializedPropertyType.Vector4) p.vector4Value = V4(b, name);
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }
    static float Coordinate(string b, string field, string coordinate, float fallback = 0)
    {
        string value = Regex.Match(EN02SerializedLayout.Scalar(b, field), @"(?:\{|, )" + coordinate + @": ([^,}]+)").Groups[1].Value;
        return float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float n) ? n : fallback;
    }
    static Vector2 V2(string b, string f) => new Vector2(Coordinate(b, f, "x"), Coordinate(b, f, "y"));
    static Vector3 V3(string b, string f, Vector3 fallback) => new Vector3(Coordinate(b, f, "x", fallback.x), Coordinate(b, f, "y", fallback.y), Coordinate(b, f, "z", fallback.z));
    static Vector4 V4(string b, string f) => new Vector4(Coordinate(b, f, "x"), Coordinate(b, f, "y"), Coordinate(b, f, "z"), Coordinate(b, f, "w"));
    static Color ColorValue(string b, string f) => new Color(Coordinate(b, f, "r", 1), Coordinate(b, f, "g", 1), Coordinate(b, f, "b", 1), Coordinate(b, f, "a", 1));
    static Rect Project(Camera camera, Transform transform, Bounds bounds)
    {
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
        foreach (float x in new[] { bounds.min.x, bounds.max.x }) foreach (float y in new[] { bounds.min.y, bounds.max.y })
        {
            Vector3 point = camera.WorldToScreenPoint(transform.TransformPoint(new Vector3(x, y, bounds.center.z)));
            min = Vector2.Min(min, point); max = Vector2.Max(max, point);
        }
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }
    static bool Contains(Rect outer, Rect inner) => inner.xMin >= outer.xMin - .01f && inner.xMax <= outer.xMax + .01f && inner.yMin >= outer.yMin - .01f && inner.yMax <= outer.yMax + .01f;
    static void Capture(RenderTexture render, string path)
    {
        var previous = RenderTexture.active; RenderTexture.active = render;
        var image = new Texture2D(render.width, render.height, TextureFormat.RGB24, false);
        try { image.ReadPixels(new Rect(0, 0, render.width, render.height), 0, 0); image.Apply(); File.WriteAllBytes(path, image.EncodeToPNG()); }
        finally { UnityEngine.Object.DestroyImmediate(image); RenderTexture.active = previous; }
    }
}
#endif
