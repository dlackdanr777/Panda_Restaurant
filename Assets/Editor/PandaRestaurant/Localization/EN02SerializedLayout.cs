#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

// Reads authored UI fields without opening the gameplay Scene or running its controllers.
// Only passive UI and the three presentation-only shop controllers are instantiated.
public sealed class EN02SerializedLayout : IDisposable
{
    Dictionary<long, string> blocks = new Dictionary<long, string>();
    static readonly Dictionary<string, (DateTime time, Dictionary<long, string> blocks)> sourceCache = new Dictionary<string, (DateTime, Dictionary<long, string>)>();
    readonly Dictionary<TMP_FontAsset, TMP_FontAsset> fonts = new Dictionary<TMP_FontAsset, TMP_FontAsset>();
    readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
    readonly HashSet<Type> additionalTypes = new HashSet<Type>();
    Canvas viewportCanvas;
    CanvasScaler viewportScaler;
    int viewportWidth, viewportHeight;
    public readonly Dictionary<long, UnityEngine.Object> Objects = new Dictionary<long, UnityEngine.Object>();
    public GameObject Root { get; private set; }
    public string SourcePath { get; private set; }
    public readonly List<string> Unsupported = new List<string>();
    public T Get<T>(long id) where T : UnityEngine.Object => Objects.TryGetValue(id, out var o) ? o as T : null;

    public static EN02SerializedLayout BuildAtRect(string assetPath, long rootRectId, Transform parent, params Type[] passiveAdditionalTypes)
    {
        var result = new EN02SerializedLayout { SourcePath = assetPath };
        foreach (var type in passiveAdditionalTypes) result.additionalTypes.Add(type);
        result.blocks = ReadBlocks(assetPath);
        result.CreateTree(rootRectId, parent);
        result.Root = result.Get<RectTransform>(rootRectId).gameObject;
        result.CreateComponents();
        result.AssignReferences();
        result.ConfigureNativeViewport(rootRectId, parent);
        return result;
    }

    public static EN02SerializedLayout Build(string scenePath, long controllerId, Transform parent, params Type[] passiveAdditionalTypes)
    {
        var result = new EN02SerializedLayout { SourcePath = scenePath };
        foreach (var type in passiveAdditionalTypes) result.additionalTypes.Add(type);
        result.blocks = ReadBlocks(scenePath);
        long controllerGo = Ref(result.blocks[controllerId], "m_GameObject");
        long rect = result.Components(controllerGo).First(id => result.blocks.TryGetValue(id, out var b) && b.StartsWith("--- !u!224"));
        // Include the authored main panel's siblings, icons, and masks; no gameplay components.
        bool ownCanvas = result.HasCanvas(controllerGo);
        long main = ownCanvas ? rect : Ref(result.blocks[rect], "m_Father");
        if (result.blocks.TryGetValue(main, out var parentBlock)
            && result.Components(Ref(parentBlock, "m_GameObject")).Any(id => result.blocks.TryGetValue(id, out var c) && c.StartsWith("--- !u!223")))
            main = rect;
        long boundary = Ref(result.blocks[main], "m_Father");
        var ancestors = new List<long>();
        long current = ownCanvas ? 0 : boundary;
        while (current != 0 && result.blocks.TryGetValue(current, out var b))
        {
            long go = Ref(b, "m_GameObject");
            if (result.Components(go).Any(id => result.blocks.TryGetValue(id, out var c) && c.StartsWith("--- !u!223"))) break;
            ancestors.Add(current);
            current = Ref(b, "m_Father");
        }
        ancestors.Reverse();
        Transform attach = parent;
        foreach (long ancestor in ancestors)
        {
            var go = result.CreateRect(ancestor, attach);
            // Authored closed UI roots have scale zero; opening animations restore unit scale.
            if (go.transform.localScale == Vector3.zero) go.transform.localScale = Vector3.one;
            go.SetActive(true);
            attach = go.transform;
            if (!result.Root) result.Root = go;
        }
        result.CreateTree(main, attach);
        if (result.Get<RectTransform>(main).localScale == Vector3.zero) result.Get<RectTransform>(main).localScale = Vector3.one;
        if (!result.Root) result.Root = result.Get<RectTransform>(main).gameObject;
        result.CreateComponents();
        result.AssignReferences();
        result.ConfigureNativeViewport(main, parent);
        return result;
    }

    bool HasCanvas(long go) => Components(go).Any(id => blocks.TryGetValue(id, out var b) && b.StartsWith("--- !u!223"));

    void ConfigureNativeViewport(long rect, Transform parent)
    {
        if (!blocks.TryGetValue(rect, out var block) || !HasCanvas(Ref(block, "m_GameObject"))) return;
        var host = parent ? parent.GetComponentInParent<Canvas>() : null;
        if (!host || !host.worldCamera) { Unsupported.Add("Native Canvas viewport requires the supplied preview camera."); return; }
        // A root Canvas has a driven viewport, not its saved zero-size RectTransform.
        // Keep it independent of the temporary host Canvas so Unity supplies that viewport.
        Root.transform.SetParent(null, false);
        if (Root.transform.localScale == Vector3.zero) Root.transform.localScale = Vector3.one;
        viewportCanvas = Root.GetComponent<Canvas>();
        viewportScaler = Root.GetComponent<CanvasScaler>();
        viewportCanvas.renderMode = RenderMode.ScreenSpaceCamera;
        viewportCanvas.worldCamera = host.worldCamera;
        viewportCanvas.planeDistance = host.planeDistance;
        RefreshViewport();
    }

    public void RefreshViewport()
    {
        if (!viewportCanvas || !viewportCanvas.worldCamera) return;
        if (!viewportCanvas.gameObject.activeInHierarchy) { viewportWidth = viewportHeight = 0; return; }
        var camera = viewportCanvas.worldCamera;
        int width = camera.targetTexture ? camera.targetTexture.width : camera.pixelWidth;
        int height = camera.targetTexture ? camera.targetTexture.height : camera.pixelHeight;
        if (viewportWidth == width && viewportHeight == height) return;
        viewportWidth = width; viewportHeight = height;
        Canvas.ForceUpdateCanvases();
        if (viewportScaler) typeof(CanvasScaler).GetMethod("Handle", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(viewportScaler, null);
        Canvas.ForceUpdateCanvases();
    }

    static Dictionary<long, string> ReadBlocks(string path)
    {
        DateTime time = File.GetLastWriteTimeUtc(path);
        if (sourceCache.TryGetValue(path, out var existing) && existing.time == time) return existing.blocks;
        var parsed = new Dictionary<long, string>();
        foreach (string block in Regex.Split(File.ReadAllText(path), @"(?m)(?=^--- !u!)"))
        {
            Match match = Regex.Match(block, @"^--- !u!\d+ &(\d+)");
            if (match.Success) parsed[long.Parse(match.Groups[1].Value)] = block;
        }
        sourceCache[path] = (time, parsed);
        return parsed;
    }

    public static void ClearSourceCache() => sourceCache.Clear();

    IEnumerable<long> Components(long go)
    {
        if (!blocks.TryGetValue(go, out var b)) return Array.Empty<long>();
        return Regex.Matches(b, @"component: \{fileID: (\d+)\}").Cast<Match>().Select(m => long.Parse(m.Groups[1].Value));
    }

    GameObject CreateRect(long id, Transform parent)
    {
        string b = blocks[id];
        long goId = Ref(b, "m_GameObject");
        var go = new GameObject(Scalar(blocks[goId], "m_Name"), typeof(RectTransform));
        go.SetActive(false);
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = V2(b, "m_AnchorMin"); rt.anchorMax = V2(b, "m_AnchorMax");
        rt.pivot = V2(b, "m_Pivot"); rt.sizeDelta = V2(b, "m_SizeDelta");
        rt.anchoredPosition = V2(b, "m_AnchoredPosition");
        rt.localScale = V3(b, "m_LocalScale", Vector3.one);
        rt.localRotation = Quaternion.Euler(V3(b, "m_LocalEulerAnglesHint", Vector3.zero));
        Objects[id] = rt; Objects[goId] = go;
        return go;
    }

    void CreateTree(long rect, Transform parent)
    {
        if (!blocks.TryGetValue(rect, out var b) || !b.StartsWith("--- !u!224")) return;
        if (Ref(b, "m_GameObject") == 0)
        {
            long instance = Ref(b, "m_PrefabInstance");
            bool savedInactive = blocks.TryGetValue(instance, out var instanceBlock)
                && Regex.IsMatch(instanceBlock, @"propertyPath: m_IsActive\r?\n\s+value: 0(?:\r?\n|$)");
            Unsupported.Add((savedInactive ? "Saved inactive nested Prefab template" : "Nested Prefab instance requiring separate source check") + " at RectTransform " + rect + "; no substitute geometry created.");
            return;
        }
        GameObject go = CreateRect(rect, parent);
        string children = Regex.Match(b, @"(?s)m_Children:(.*?)(?:\r?\n  m_Father:)").Groups[1].Value;
        foreach (Match m in Regex.Matches(children, @"fileID: (\d+)")) CreateTree(long.Parse(m.Groups[1].Value), go.transform);
        go.SetActive(Number(blocks[Ref(b, "m_GameObject")], "m_IsActive", 1) != 0);
    }

    static readonly HashSet<Type> Allowed = new HashSet<Type>
    {
        typeof(Image), typeof(TextMeshProUGUI), typeof(TextMeshPro), typeof(Button), typeof(Mask), typeof(RectMask2D),
        typeof(CanvasGroup), typeof(CanvasScaler), typeof(VerticalLayoutGroup), typeof(HorizontalLayoutGroup), typeof(GridLayoutGroup),
        typeof(ContentSizeFitter), typeof(LayoutElement), typeof(UIImageAndText), typeof(UITextAndText),
        typeof(UIImageAndImage), typeof(UIButtonAndText), typeof(UIButtonImageText), typeof(UI3LayerButton),
        typeof(UIFoodType), typeof(UIRecipeSelectSlot), typeof(UIFurniturePreview), typeof(UIKitchenPreview),
        typeof(UIRecipePreview), typeof(PandaLocalizedLabel), typeof(PandaLocalizedImage)
    };

    void CreateComponents()
    {
        foreach (var entry in Objects.ToArray())
        {
            if (!(entry.Value is GameObject go)) continue;
            foreach (long id in Components(entry.Key))
            {
                if (Objects.ContainsKey(id) || !blocks.TryGetValue(id, out var b)) continue;
                if (b.StartsWith("--- !u!223")) { Objects[id] = go.AddComponent<Canvas>(); continue; }
                if (b.StartsWith("--- !u!225")) { Objects[id] = go.AddComponent<CanvasGroup>(); continue; }
                Match guid = Regex.Match(b, @"m_Script: \{fileID: \d+, guid: (\w+)");
                if (!guid.Success) continue;
                string path = AssetDatabase.GUIDToAssetPath(guid.Groups[1].Value);
                var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                Type type = script ? script.GetClass() : null;
                // Existing UI3LayerButton lives in UIFloorEquipButton.cs; retain that authored binding.
                if (type == null && path.EndsWith("/UIFloorEquipButton.cs", StringComparison.Ordinal)) type = typeof(UI3LayerButton);
                if (type == null && path.EndsWith("/UIManagementSetCount.cs", StringComparison.Ordinal)) type = typeof(UIManagementEquipSlot);
                if (type == null || (!Allowed.Contains(type) && !additionalTypes.Contains(type))) continue;
                try { Objects[id] = go.AddComponent(type); }
                catch (Exception e) { Unsupported.Add(type.Name + ": " + e.GetType().Name); }
            }
        }
    }

    void AssignReferences()
    {
        foreach (var entry in Objects.ToArray())
        {
            if (!(entry.Value is Component component) || component is Transform) continue;
            string b = blocks[entry.Key];
            var serialized = new SerializedObject(component);
            var property = serialized.GetIterator();
            bool children = true;
            while (property.NextVisible(children))
            {
                children = false;
                string name = property.name;
                if (name == "m_Script" || name == "m_GameObject" || name == "m_Enabled") continue;
                if (property.isArray && name == "englishHiddenOverlays")
                {
                    var list = Regex.Match(b, @"(?m)^  englishHiddenOverlays:\r?\n((?:  - \{fileID: -?\d+\}\r?\n)*)");
                    if (!list.Success) continue;
                    var references = Regex.Matches(list.Groups[1].Value, @"fileID: (-?\d+)");
                    property.arraySize = references.Count;
                    for (int i = 0; i < references.Count; i++)
                    {
                        Objects.TryGetValue(long.Parse(references[i].Groups[1].Value), out var value);
                        property.GetArrayElementAtIndex(i).objectReferenceValue = value;
                    }
                }
                else if (property.propertyType == SerializedPropertyType.ObjectReference)
                {
                    var match = Regex.Match(b, @"(?m)^  " + Regex.Escape(name) + @": \{fileID: (-?\d+)(?:, guid: (\w+))?");
                    if (!match.Success) continue;
                    long id = long.Parse(match.Groups[1].Value);
                    UnityEngine.Object value = null;
                    if (match.Groups[2].Success)
                    {
                        string path = AssetDatabase.GUIDToAssetPath(match.Groups[2].Value);
                        value = AssetDatabase.LoadAllAssetsAtPath(path).FirstOrDefault(o => AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o, out string _, out long local) && local == id);
                        if (!value) value = AssetDatabase.LoadMainAssetAtPath(path);
                    }
                    else Objects.TryGetValue(id, out value);
                    if (value is TMP_FontAsset font) value = CloneFont(font);
                    if (component is TMP_Text && name == "m_sharedMaterial") continue;
                    property.objectReferenceValue = value;
                }
                else if (property.propertyType == SerializedPropertyType.String)
                {
                    if (Has(b, name)) property.stringValue = Scalar(b, name);
                }
                else if (property.propertyType == SerializedPropertyType.Boolean && Has(b, name)) property.boolValue = Number(b, name, 0) != 0;
                else if ((property.propertyType == SerializedPropertyType.Integer || property.propertyType == SerializedPropertyType.Enum) && Has(b, name)) property.intValue = (int)Number(b, name, 0);
                else if (property.propertyType == SerializedPropertyType.Float && Has(b, name)) property.floatValue = Number(b, name, 0);
                else if (property.propertyType == SerializedPropertyType.Color && Has(b, name)) property.colorValue = ColorValue(b, name);
                else if (property.propertyType == SerializedPropertyType.Vector2 && Has(b, name)) property.vector2Value = V2(b, name);
                else if (property.propertyType == SerializedPropertyType.Vector3 && Has(b, name)) property.vector3Value = V3(b, name, Vector3.zero);
                else if (property.propertyType == SerializedPropertyType.Vector4 && Has(b, name)) property.vector4Value = V4(b, name);
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            if (component is LayoutGroup layout && Has(b, "m_Padding"))
            {
                string padding = Regex.Match(b, @"(?s)\n  m_Padding:(.*?)(?:\n  [^ ]|$)").Groups[1].Value;
                int Side(string side) => int.TryParse(Regex.Match(padding, @"m_" + side + @": (-?\d+)").Groups[1].Value, out int n) ? n : 0;
                layout.padding = new RectOffset(Side("Left"), Side("Right"), Side("Top"), Side("Bottom"));
            }
            if (component is Behaviour behaviour && Has(b, "m_Enabled")) behaviour.enabled = Number(b, "m_Enabled", 1) != 0;
            if (component is TMP_Text text && text.font) text.fontSharedMaterial = text.font.material;
            if (component is Graphic graphic) graphic.raycastTarget = false;
            if (component is CanvasGroup group) group.alpha = 1;
        }
        foreach (var label in Objects.Values.OfType<PandaLocalizedLabel>()) label.Refresh();
        foreach (var image in Objects.Values.OfType<PandaLocalizedImage>()) image.Refresh();
        InvokeDisplayLifecycle(Root, true);
    }

    // These normal MonoBehaviours are intentionally not ExecuteAlways. EditMode
    // does not consistently deliver enable/disable messages for hydrated objects.
    // Invoke their actual presentation lifecycle explicitly, without any game Init.
    public static void SetDisplayActive(GameObject root, bool active)
    {
        if (!active) InvokeDisplayLifecycle(root, false);
        root.SetActive(active);
        if (active) InvokeDisplayLifecycle(root, true);
    }
    static void InvokeDisplayLifecycle(GameObject root, bool enabling)
    {
        if (!root) return;
        foreach (var component in root.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (!(component is PandaLocalizedLabel) && !(component is PandaEnglishResolver) && !(component is PandaLocalizedImage)) continue;
            if (enabling && !component.isActiveAndEnabled) continue;
            component.GetType().GetMethod(enabling ? "OnEnable" : "OnDisable", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(component, null);
        }
    }

    public TMP_FontAsset CloneFont(TMP_FontAsset original)
    {
        if (!original || !original.sourceFontFile) throw new InvalidOperationException("A source font is required for isolated glyph checks.");
        if (fonts.TryGetValue(original, out var existing)) return existing;
        var clone = TMP_FontAsset.CreateFontAsset(original.sourceFontFile, Math.Max(48, Mathf.RoundToInt(original.faceInfo.pointSize)), 6,
            GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
        clone.name = original.name + " EN02 isolated";
        clone.hideFlags = HideFlags.HideAndDontSave;
        fonts[original] = clone; owned.Add(clone);
        return clone;
    }

    // TMP mesh quads include transparent SDF padding. Use the source glyph metrics at
    // the resolved character scale/position for ink bounds, keeping actual layout,
    // kerning, alignment, and auto-size character-width adjustment.
    public static Bounds VisibleGlyphBounds(TMP_Text text)
        => GlyphBounds(text, -1);

    public static Bounds VisibleLineGlyphBounds(TMP_Text text, int line)
        => GlyphBounds(text, line);

    static Bounds GlyphBounds(TMP_Text text, int line)
    {
        var adjustment = typeof(TMP_Text).GetField("m_charWidthAdjDelta", BindingFlags.Instance | BindingFlags.NonPublic);
        float widthScale = 1 - (adjustment != null ? (float)adjustment.GetValue(text) : 0);
        bool any = false;
        Bounds result = default;
        foreach (var character in text.textInfo.characterInfo.Take(text.textInfo.characterCount))
        {
            if (!character.isVisible || character.textElement == null || character.textElement.glyph == null || (line >= 0 && character.lineNumber != line)) continue;
            var metrics = character.textElement.glyph.metrics;
            float scale = character.scale;
            float left = character.origin + metrics.horizontalBearingX * scale * widthScale;
            float right = left + metrics.width * scale * widthScale;
            float top = character.baseLine + metrics.horizontalBearingY * scale;
            float bottom = top - metrics.height * scale;
            var current = new Bounds(new Vector3((left + right) / 2, (top + bottom) / 2, 0), new Vector3(right - left, top - bottom, 0));
            if (!any) { result = current; any = true; } else result.Encapsulate(current);
        }
        return result;
    }

    public void Dispose()
    {
        InvokeDisplayLifecycle(Root, false);
        if (Root) UnityEngine.Object.DestroyImmediate(Root);
        foreach (var o in owned)
        {
            if (o is TMP_FontAsset font)
            {
                if (font.material) UnityEngine.Object.DestroyImmediate(font.material);
                foreach (var atlas in font.atlasTextures) if (atlas) UnityEngine.Object.DestroyImmediate(atlas);
            }
            if (o) UnityEngine.Object.DestroyImmediate(o);
        }
    }

    public static bool Has(string b, string field) => Regex.IsMatch(b, @"(?m)^  " + Regex.Escape(field) + ":");
    public static long Ref(string b, string field) => long.TryParse(Regex.Match(b, @"(?m)^  " + Regex.Escape(field) + @": \{fileID: (-?\d+)").Groups[1].Value, out long n) ? n : 0;
    public static string Scalar(string b, string field)
    {
        string value = Regex.Match(b, @"(?m)^  " + Regex.Escape(field) + @": ([^\r\n]*)").Groups[1].Value;
        if (value.StartsWith("\""))
        {
            try { return Regex.Unescape(value.Trim('"')); } catch { return value.Trim('"'); }
        }
        if (value.Length >= 2 && value[0] == '\'' && value[value.Length - 1] == '\'')
            return value.Substring(1, value.Length - 2).Replace("''", "'");
        return value;
    }
    public static float Number(string b, string field, float fallback) => float.TryParse(Scalar(b, field), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : fallback;
    static float Coordinate(string b, string field, string coordinate, float fallback = 0)
    {
        string row = Scalar(b, field);
        return float.TryParse(Regex.Match(row, @"(?:\{|, )" + coordinate + @": ([^,}]+)").Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : fallback;
    }
    static Vector2 V2(string b, string f) => new Vector2(Coordinate(b, f, "x"), Coordinate(b, f, "y"));
    static Vector3 V3(string b, string f, Vector3 fallback) => new Vector3(Coordinate(b, f, "x", fallback.x), Coordinate(b, f, "y", fallback.y), Coordinate(b, f, "z", fallback.z));
    static Vector4 V4(string b, string f) => new Vector4(Coordinate(b, f, "x"), Coordinate(b, f, "y"), Coordinate(b, f, "z"), Coordinate(b, f, "w"));
    static Color ColorValue(string b, string f) => new Color(Coordinate(b, f, "r", 1), Coordinate(b, f, "g", 1), Coordinate(b, f, "b", 1), Coordinate(b, f, "a", 1));
}
#endif
