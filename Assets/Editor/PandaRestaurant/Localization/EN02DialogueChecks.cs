#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Saved authored rectangles and real source records, with the production locale/label binder.
// This check never opens a gameplay Scene, prepares an encounter, claims a reward or accesses an account.
public static class EN02DialogueChecks
{
    [Serializable] public sealed class Report
    {
        public string method = "Passive hydration of actual Stage1/customer/popup Prefab geometry; every loaded customer/skin row, every historical encounter line, and registered tutorial/status templates. Production locale bindings; no gameplay trigger, account, SDK, Play, or save.";
        public int customerRows, customerSkinRows, recipeResultRows, historicalEncounterLines, tutorialTemplates, popupTemplates;
        public int measuredLabels, missingEnglish, koreanFallback, missingGlyph, overflow, clipping, belowMinimum, typographicOverflowOnly;
        public int actualConnections, actualTargetLabels;
        public bool cardReuse, inactiveRefresh, koreanRestore, pendingStateUnchanged, rawModelsUnchanged;
        public float smallestObservedFont = float.MaxValue;
        public List<Problem> problems = new List<Problem>();
        public List<string> captures = new List<string>();
        public List<string> limitations = new List<string>();
        public List<Binding> bindings = new List<Binding>();
    }
    [Serializable] public sealed class Binding
    {
        public string target, modelId, key, coverageType, layoutStatus;
        public bool actualProductionConnection;
        public float smallestFont;
        public List<string> measuredAt = new List<string>();
    }
    [Serializable] public sealed class Problem
    {
        public string key, location, reason, text;
        public int width, height, lines;
        public float fontSize, minimum, maximum;
        public Vector2 area, preferred;
    }
    sealed class Row { public string kind, id, name, description, equipId; public CustomerTendencyType? tendency; public CustomerSkinData skin; public CustomerData effectModel; }
    sealed class Entry { public string key, korean; public object[] args = Array.Empty<object>(); }
    static readonly Dictionary<int, string> TargetLocations = new Dictionary<int, string>();
    static readonly Dictionary<string, long> TutorialRegions = new Dictionary<string, long>();

    const string Stage = "Assets/Scenes/Stage1.unity";
    const string Popup = "Assets/Resources/UI/UIPopup.prefab";
    const string PopupTutorial = "Assets/Resources/UI/PopupStore/Account/PopupStorePhasePreviewView.prefab";
    const string PopupStore = "Assets/Resources/UI/PopupStore/UIPopupStore.prefab";
    const string PopupReward = "Assets/Resources/UI/PopupStore/Account/PopupStorePhaseRewardView.prefab";
    const string VisitSlot = "Assets/Prefabs/UI/UIPictorialBook/UI Order Food Slot.prefab";
    const string Toast = "Assets/Resources/UI/UITimeDisplay.prefab";

    // Reuses the project's pre-existing isolated real-gameplay evidence host. It
    // renders the original Prefab and runtime engine; it does not enter Play.
    public static string CaptureEnglishPopupStoreGameplay(string outputDirectory)
        => CaptureLocalizedPopupStoreGameplay(outputDirectory, "en");

    public static string CaptureLocalizedPopupStoreGameplay(string outputDirectory, string language)
    {
        Directory.CreateDirectory(outputDirectory);
        var sourceFonts = new SourceFontMemoryGuard();
        const string temporaryReport = "Temp/PopupStoreVerification/UIEvidence/after/report.json";
        string retainedReport = Path.Combine(outputDirectory, "popupstore-gameplay-evidence.json");
        var sourceLabelIds = GameplaySourceLabels();
        var renderedLabels = new JArray();
        try
        {
            using (var expectedTestLogs = new EvidenceLogScope())
            using (var fonts = new FreshCaptureFonts(sourceFonts.Observe))
            using (PandaLocale.BeginPreview(language, new PandaLocale.MemoryPreferenceStore(), fontResolver: fonts.ForLanguage))
            {
                sourceFonts.AssertUnchanged("preview-entered");
                PopupStoreApprovedUiEvidence.Run("after",
                    root => fonts.PrepareBeforeActivation(root, sourceFonts.AssertUnchanged),
                    root => { sourceFonts.AssertUnchanged("before-localizers"); fonts.AssertIsolated(root); EN02SerializedLayout.SetDisplayActive(root, true); fonts.AssertIsolated(root); sourceFonts.AssertUnchanged("after-localizers"); RecordGameplayLabels(root, language, sourceLabelIds, renderedLabels); },
                    sourceFonts.AssertUnchanged, sourceFonts.AssertUnchanged, language == "ja" || language == "zh-Hans" || language == "zh-Hant" ? new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720), new Vector2Int(1024, 768) } : null);
                sourceFonts.AssertUnchanged("evidence-returned");
            }
            sourceFonts.AssertUnchanged("preview-and-fonts-disposed");
        }
        finally
        {
            // Retain the first failure before the Temp directory disappears at Editor exit.
            if (File.Exists(temporaryReport))
            {
                File.Copy(temporaryReport, retainedReport, true);
                // Failed evidence can already contain useful full frames. Retain
                // them before Editor exit removes Temp, without changing the raw
                // success/error fields or replacing the original test failure.
                try
                {
                    var partialEvidence = JObject.Parse(File.ReadAllText(retainedReport));
                    string partialFrames = Path.Combine(outputDirectory, "gameplay-" + language);
                    Directory.CreateDirectory(partialFrames);
                    foreach (JObject frame in (partialEvidence["frames"] as JArray) ?? new JArray())
                    {
                        string file = (string)frame["file"];
                        if (string.IsNullOrEmpty(file) || !File.Exists(file)) continue;
                        string retained = Path.Combine(partialFrames, Path.GetFileName(file));
                        File.Copy(file, retained, true);frame["retainedFile"] = Path.GetFullPath(retained);
                    }
                    File.WriteAllText(retainedReport, partialEvidence.ToString());
                }
                catch (Exception retentionError) { Debug.LogWarning("Gameplay failure-frame retention: " + retentionError.Message); }
            }
            File.WriteAllText(Path.Combine(outputDirectory, "gameplay-rendered-labels-" + language + ".json"), renderedLabels.ToString());
        }
        var evidence = JObject.Parse(File.ReadAllText(retainedReport));
        if (!(bool)evidence["success"]) throw new InvalidOperationException("Existing isolated gameplay evidence failed: " + (string)evidence["error"]);
        string retainedFrames = Path.Combine(outputDirectory, "gameplay-" + language);
        Directory.CreateDirectory(retainedFrames);
        foreach (JObject frame in evidence["frames"])
        {
            string file = (string)frame["file"];
            if (!File.Exists(file)) throw new InvalidOperationException("Missing real gameplay frame: " + file);
            string retained = Path.Combine(retainedFrames, Path.GetFileName(file));
            File.Copy(file, retained, true);
            frame["retainedFile"] = Path.GetFullPath(retained);
        }
        File.WriteAllText(retainedReport, evidence.ToString());
        const string source = "Temp/PopupStoreVerification/UIEvidence/after/1920x1080-play-packed-counter.png";
        if (!File.Exists(source)) throw new InvalidOperationException("The existing isolated gameplay evidence did not produce its expected capture. Inspect the retained popupstore-gameplay-evidence.json.");
        string destination = Path.Combine(outputDirectory, "popupstore-gameplay-" + language + "-1920x1080.png");
        File.Copy(source, destination, true);
        return Path.GetFullPath(destination);
    }

    static string GameplayIndex(Transform item, Transform root)
    {
        var parts = new List<int>();
        for (var current = item; current && current != root; current = current.parent) parts.Insert(0, current.GetSiblingIndex());
        return string.Join("/", parts);
    }
    static Dictionary<string, string> GameplaySourceLabels()
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(PopupStore);
        return source.GetComponentsInChildren<TMP_Text>(true).Where(text => AssetDatabase.TryGetGUIDAndLocalFileIdentifier(text, out string _, out long _))
            .ToDictionary(text => GameplayIndex(text.transform, source.transform), text => {
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(text, out string _, out long id); return id.ToString(CultureInfo.InvariantCulture);
            });
    }
    static void RecordGameplayLabels(GameObject root, string language, Dictionary<string, string> ids, JArray records)
    {
        Canvas.ForceUpdateCanvases(); var canvas = root.GetComponent<Canvas>(); var camera = canvas.worldCamera;
        var clock = root.GetComponent<PopupStoreBusinessClock>(); var score = root.GetComponent<PopupStoreScore>();
        string state = clock.State + ":" + score.TotalScore;
        foreach (var text in root.GetComponentsInChildren<TMP_Text>(false))
        {
            if (!text.isActiveAndEnabled || string.IsNullOrWhiteSpace(text.text)) continue;
            text.ForceMeshUpdate(true, true); var label = text.GetComponent<PandaLocalizedLabel>(); var resolver = text.GetComponent<PandaEnglishResolver>();
            var results = resolver && resolver.IsBound ? resolver.LastResults : label && label.enabled && label.LastResult != null
                ? new[] { label.LastResult } : Array.Empty<PandaLocale.LocalizationResult>();
            if (results.Length == 0) continue;
            var ink = EN02SerializedLayout.VisibleGlyphBounds(text); var area = text.rectTransform.rect;
            bool outside = ink.size.sqrMagnitude > 0 && (ink.min.x < area.xMin + text.margin.x - 1 || ink.max.x > area.xMax - text.margin.z + 1
                || ink.min.y < area.yMin + text.margin.w - 1 || ink.max.y > area.yMax - text.margin.y + 1);
            bool glyphs = text.font && text.font.HasCharacters(PandaLocalizedLabel.VisibleCharacters(text.text), out uint[] _, true, false);
            bool atlasMatches = text.font && text.fontSharedMaterial && text.fontSharedMaterial.HasProperty(ShaderUtilities.ID_MainTex)
                && text.fontSharedMaterial.GetTexture(ShaderUtilities.ID_MainTex) == text.font.atlasTexture;
            if (!atlasMatches) throw new InvalidOperationException("Gameplay label font atlas mismatch: " + language + " " + text.name);
            string index = GameplayIndex(text.transform, root.transform), id;
            if (!ids.TryGetValue(index, out id)) id = "generated:" + index + ":" + text.name;
            foreach (var result in results) records.Add(new JObject {
                ["source"] = PopupStore, ["target"] = id, ["key"] = result.Key, ["state"] = state, ["text"] = text.text,
                ["width"] = camera.targetTexture.width, ["height"] = camera.targetTexture.height, ["fontSize"] = text.fontSize,
                ["font"] = text.font ? text.font.name : "", ["fontSource"] = text.font ? AssetDatabase.GetAssetPath(text.font.sourceFontFile) : "",
                ["actualMaterialName"] = text.fontSharedMaterial ? text.fontSharedMaterial.name : "", ["materialAtlasMatchesFont"] = atlasMatches,
                ["autoSizeRatio"] = text.enableAutoSizing ? text.fontSize / Mathf.Max(.001f, text.fontSizeMax) : 1,
                ["requestedLanguage"] = language, ["renderedLanguage"] = result.RenderedLanguage, ["status"] = result.Status.ToString(),
                ["actualProductionConnection"] = true, ["glyphs"] = glyphs, ["outsideArea"] = outside,
                ["clipped"] = text.isTextOverflowing && text.overflowMode != TextOverflowModes.Overflow,
                ["method"] = "Existing original-prefab isolated gameplay engine and actual live localization label/resolver; not template stress"
            });
        }
    }

    // The existing result-test host records expected teardown warnings through LogAssert.
    // Batch authoring has no NUnit runner scope, so create only that scoped log recorder.
    sealed class EvidenceLogScope : IDisposable
    {
        readonly IDisposable owned;
        public EvidenceLogScope()
        {
            var type = typeof(UnityEngine.TestTools.LogAssert).Assembly.GetType("UnityEngine.TestTools.Logging.LogScope", true);
            bool active = (bool)type.GetMethod("HasCurrentLogScope", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static).Invoke(null, null);
            if (!active) owned = (IDisposable)Activator.CreateInstance(type, true);
        }
        public void Dispose() { owned?.Dispose(); }
    }
    internal static IDisposable BeginExpectedEvidenceLogs() => new EvidenceLogScope();

    sealed class SourceFontMemoryGuard
    {
        readonly Dictionary<TMP_FontAsset, string> states = new Dictionary<TMP_FontAsset, string>();
        public SourceFontMemoryGuard()
        {
            foreach (string path in new[] {
                "Assets/TextMesh Pro/Fonts/Dovemayo_gothic SDF.asset",
                "Assets/TextMesh Pro/Fonts/\uC601\uB355\uB300\uAC8C\uCCB4(\uC0C1\uC810 \uD0C0\uC774\uD2C0).asset",
                "Assets/TextMesh Pro/Fonts/\uC601\uB355\uB300\uAC8C\uCCB4.asset" })
                Observe(AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path));
        }
        static string State(TMP_FontAsset font) => font.glyphTable.Count + ":" + font.characterTable.Count + ":"
            + string.Join(",", font.characterTable.Select(c => c.unicode).OrderBy(c => c));
        public void Observe(TMP_FontAsset font)
        {
            if (!font || !EditorUtility.IsPersistent(font) || states.ContainsKey(font)) return;
            if (EditorUtility.IsDirty(font)) throw new InvalidOperationException("Persistent font is already dirty before capture: " + AssetDatabase.GetAssetPath(font));
            states.Add(font, State(font));
        }
        public void AssertUnchanged() => AssertUnchanged("capture-render");
        public void AssertUnchanged(string stage)
        {
            foreach (var state in states)
                if (!state.Key || EditorUtility.IsDirty(state.Key) || State(state.Key) != state.Value)
                    throw new InvalidOperationException("Persistent font dirty/glyph mutation during offline capture at " + stage + ": " + AssetDatabase.GetAssetPath(state.Key));
        }
    }

    // Fresh glyph tables, atlases and materials only. Instantiate(TMP_FontAsset) can
    // retain tables/caches, and a post-activation swap leaves locale originalFont caches stale.
    sealed class FreshCaptureFonts : IDisposable
    {
        readonly Dictionary<TMP_FontAsset, TMP_FontAsset> fonts = new Dictionary<TMP_FontAsset, TMP_FontAsset>();
        readonly Dictionary<Material, Material> materials = new Dictionary<Material, Material>();
        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        readonly JObject catalog = JObject.Parse(Resources.Load<TextAsset>("PandaLocale").text);
        readonly Action<TMP_FontAsset> observe;
        public FreshCaptureFonts(Action<TMP_FontAsset> observe) { this.observe = observe; }

        public TMP_FontAsset ForLanguage(string language)
        {
            if (language == "ja-display" || language == "zh-Hans-display" || language == "zh-Hant-display")
            {
                var mapping = Resources.Load<PandaLocalizedFontCatalog>("PandaLocalizedFonts");
                var display = mapping ? mapping.Entries.Where(entry => entry != null)
                    .Select(entry => language=="zh-Hans-display"?entry.simplifiedChineseFont:language=="zh-Hant-display"?entry.traditionalChineseFont:entry.japaneseFont)
                    .Where(font=>font).Distinct().ToArray() : Array.Empty<TMP_FontAsset>();
                if (display.Length != 1) throw new InvalidOperationException(language+" capture requires one configured font role.");
                return CloneFont(display[0]);
            }
            string resource = (string)catalog["languages"].FirstOrDefault(l => (string)l["code"] == language)?["fontResource"];
            return string.IsNullOrWhiteSpace(resource) ? null : CloneFont(Resources.Load<TMP_FontAsset>(resource));
        }

        TMP_FontAsset CloneFont(TMP_FontAsset source)
        {
            if (!source) return null;
            if (fonts.Values.Contains(source)) return source;
            observe(source);
            if (fonts.TryGetValue(source, out var existing)) return existing;
            Font sourceFile = source.sourceFontFile;
            if (!sourceFile)
            {
                using (var data = new SerializedObject(source))
                    sourceFile = data.FindProperty("m_SourceFontFile_EditorRef")?.objectReferenceValue as Font;
            }
            if (!sourceFile) throw new InvalidOperationException("Cannot isolate font without its source file: " + source.name);
            var clone = TMP_FontAsset.CreateFontAsset(sourceFile, Math.Max(48, Mathf.RoundToInt(source.faceInfo.pointSize)), source.atlasPadding,
                source.atlasRenderMode, 2048, 2048, AtlasPopulationMode.Dynamic, true);
            clone.name = source.name + " EN02 fresh capture";
            clone.hideFlags = HideFlags.HideAndDontSave;
            fonts.Add(source, clone);
            owned.Add(clone);
            clone.fallbackFontAssetTable = (source.fallbackFontAssetTable ?? new List<TMP_FontAsset>()).Select(CloneFont).ToList();
            foreach (var fallback in TMP_Settings.fallbackFontAssets ?? new List<TMP_FontAsset>()) AddFallback(clone, CloneFont(fallback));
            if (source != TMP_Settings.defaultFontAsset) AddFallback(clone, CloneFont(TMP_Settings.defaultFontAsset));
            var weights = clone.fontWeightTable;
            var originals = source.fontWeightTable;
            for (int i = 0; weights != null && originals != null && i < Math.Min(weights.Length, originals.Length); i++)
            {
                weights[i].regularTypeface = CloneFont(originals[i].regularTypeface);
                weights[i].italicTypeface = CloneFont(originals[i].italicTypeface);
            }
            return clone;
        }

        static void AddFallback(TMP_FontAsset font, TMP_FontAsset fallback)
        {
            if (fallback && fallback != font && !font.fallbackFontAssetTable.Contains(fallback)) font.fallbackFontAssetTable.Add(fallback);
        }

        Material CloneMaterial(Material source, TMP_FontAsset font)
        {
            if (!source) return font ? font.material : null;
            if (!materials.TryGetValue(source, out var clone))
            {
                clone = new Material(source) { name = source.name + " EN02 fresh capture", hideFlags = HideFlags.HideAndDontSave };
                materials.Add(source, clone); owned.Add(clone);
            }
            if (font) clone.mainTexture = font.atlasTexture;
            return clone;
        }

        public void PrepareBeforeActivation(GameObject root, Action<string> validate)
        {
            if (!root || root.activeInHierarchy) throw new InvalidOperationException("Tutorial preparation requires the original inactive host.");
            validate("inactive-root-before-lazy-tutorial");
            var controller = root.GetComponent<PopupStoreStartController>();
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var field = typeof(PopupStoreStartController).GetField("_unavailableTutorial", flags);
            var existing = (PopupStorePhasePreviewView)field.GetValue(controller);
            PopupStorePhasePreviewView created = null;
            if (!existing)
            {
                var prefab = (GameObject)typeof(PopupStoreStartController).GetField("_unavailableTutorialPrefab", flags).GetValue(controller);
                if (prefab)
                {
                    // The exact ordinary child is created under the inactive original
                    // parent before any localization glyph check can use its fonts.
                    created = UnityEngine.Object.Instantiate(prefab, controller.transform, false).GetComponent<PopupStorePhasePreviewView>();
                    validate("inactive-lazy-tutorial-instantiated");
                }
            }
            BindBeforeActivation(root);
            validate("all-inactive-fonts-isolated");
            if (created)
            {
                var reject = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), controller,
                    typeof(PopupStoreStartController).GetMethod("RejectUnavailableStart", flags));
                var close = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), controller,
                    typeof(PopupStoreStartController).GetMethod("CloseUnavailablePresentation", flags));
                created.Bind(reject, close);
                field.SetValue(controller, created);
            }
            AssertIsolated(root);
            validate("inactive-lazy-tutorial-bound");
        }

        public void BindBeforeActivation(GameObject root)
        {
            if (!root || root.activeInHierarchy) throw new InvalidOperationException("Fresh fonts must precede all prefab activation.");
            foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
            {
                var source = text.font ? text.font : TMP_Settings.defaultFontAsset;
                var material = text.fontSharedMaterial;
                var font = CloneFont(source);
                text.font = font;
                text.fontSharedMaterial = CloneMaterial(material, font);
                RebindReferences(text, font);
            }
            foreach (var label in root.GetComponentsInChildren<PandaLocalizedLabel>(true))
                RebindReferences(label,label.GetComponent<TMP_Text>()?.font);
            foreach (var mesh in root.GetComponentsInChildren<TMP_SubMeshUI>(true)) RebindReferences(mesh, CloneFont(mesh.fontAsset));
        }

        void RebindReferences(Component component, TMP_FontAsset font)
        {
            using (var data = new SerializedObject(component))
            {
                var property = data.GetIterator();
                while (property.Next(true))
                {
                    if (property.propertyType != SerializedPropertyType.ObjectReference) continue;
                    var value = property.objectReferenceValue;
                    if (value is TMP_FontAsset source) property.objectReferenceValue = CloneFont(source);
                    else if (value is Material material && !materials.Values.Contains(material) && !owned.Contains(material))
                        property.objectReferenceValue = CloneMaterial(material, font);
                }
                data.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        public void AssertIsolated(GameObject root)
        {
            foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
            {
                if (!text.font || EditorUtility.IsPersistent(text.font) ||
                    (text.fontSharedMaterial && EditorUtility.IsPersistent(text.fontSharedMaterial)))
                    throw new InvalidOperationException("Persistent font/material reached offline capture: " + text.name);
            }
            foreach (var label in root.GetComponentsInChildren<PandaLocalizedLabel>(true))
                if (label.OriginalFont && EditorUtility.IsPersistent(label.OriginalFont))
                    throw new InvalidOperationException("Persistent locale originalFont reached offline capture: " + label.name);
            var field = typeof(PandaEnglishResolver).GetField("originalFont", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            foreach (var resolver in root.GetComponentsInChildren<PandaEnglishResolver>(true))
                if (field.GetValue(resolver) is TMP_FontAsset cached && EditorUtility.IsPersistent(cached))
                    throw new InvalidOperationException("Persistent resolver originalFont reached offline capture: " + resolver.name);
        }

        public void Dispose()
        {
            foreach (var font in fonts.Values)
            {
                if (!font) continue;
                if (font.material) UnityEngine.Object.DestroyImmediate(font.material);
                foreach (var atlas in font.atlasTextures) if (atlas) UnityEngine.Object.DestroyImmediate(atlas);
                UnityEngine.Object.DestroyImmediate(font);
            }
            foreach (var item in owned) if (item) UnityEngine.Object.DestroyImmediate(item);
            fonts.Clear(); materials.Clear(); owned.Clear();
        }
    }

    [Serializable] public sealed class TutorialImageReport
    {
        public string language="en";
        public string sourcePrefab = PopupTutorial;
        public string scope = "Actual authored page0/2 Sprite/Crop and RawImage/AspectRatioFitter; production private screenshot and locale callbacks only. No Show, Bind, Init, SDK, account, navigation or gameplay progression.";
        public bool success, directApply = true, localeRefresh = true, koreanRestore = true,
            inactiveRefresh = true, pagePreserved = true, cropPreserved = true, noRequests = true;
        public List<TutorialImagePage> pages = new List<TutorialImagePage>();
        public List<string> errors = new List<string>();
    }
    [Serializable] public sealed class TutorialImagePage
    {
        public int page;
        public string sourceSprite, englishSprite, localizedSprite;
        public Rect crop, originalUv, englishUv, localizedUv;
        public bool activeFiveLanguageCycle=true;
        public bool directApply, localeRefresh, koreanRestore, inactiveRefresh, pagePreserved, noRequests;
    }

    // Run after the accepted actual gameplay PNG is paired in the central Sprite
    // catalog. This exercises the existing RawImage consumer, not a lookalike Image.
    public static TutorialImageReport CheckTutorialScreenshotLocalization(string outputDirectory,string language="en")
    {
        var report = new TutorialImageReport{language=language};
        var scene = EditorSceneManager.NewPreviewScene();
        GameObject host = null;
        EN02SerializedLayout layout = null;
        PopupStorePhasePreviewView view = null;
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        Action<string> callback = name => typeof(PopupStorePhasePreviewView).GetMethod(name, flags).Invoke(view, null);
        try
        {
            using (PandaLocale.BeginPreview("ko", new PandaLocale.MemoryPreferenceStore(), fontResolver: _ => null))
            {
                host = new GameObject("EN02 tutorial screenshot isolated UI", typeof(RectTransform), typeof(Canvas));
                SceneManager.MoveGameObjectToScene(host, scene);
                layout = EN02SerializedLayout.BuildAtRect(PopupTutorial, RootRect(PopupTutorial), host.transform,
                    typeof(PopupStorePhasePreviewView), typeof(RawImage), typeof(AspectRatioFitter));
                view = layout.Objects.Values.OfType<PopupStorePhasePreviewView>().Single();
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(PopupTutorial).GetComponent<PopupStorePhasePreviewView>();
                // The shared passive hydrator intentionally does not deserialize arbitrary
                // controller arrays. Copy this one authored data array into the isolated instance.
                using (var original = new SerializedObject(source))
                using (var isolated = new SerializedObject(view))
                {
                    isolated.CopyFromSerializedProperty(original.FindProperty("_pages"));
                    isolated.ApplyModifiedPropertiesWithoutUndo();
                }
                var data = new SerializedObject(view);
                var pages = data.FindProperty("_pages");
                var image = (RawImage)data.FindProperty("_screenshot").objectReferenceValue;
                var aspect = (AspectRatioFitter)data.FindProperty("_screenshotAspect").objectReferenceValue;
                var group = (GameObject)data.FindProperty("_tutorialGroup").objectReferenceValue;
                if (!image || !aspect || !group)
                    throw new InvalidOperationException("The actual screenshot RawImage, AspectRatioFitter and tutorial group must all be hydrated.");
                var apply = typeof(PopupStorePhasePreviewView).GetMethod("ApplyScreenshot", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                var currentPage = typeof(PopupStorePhasePreviewView).GetField("_currentPage", flags);
                foreach (int index in new[] { 0, 2 })
                {
                    PandaLocale.SetLanguage("ko", false);
                    var page = pages.GetArrayElementAtIndex(index);
                    var sprite = (Sprite)page.FindPropertyRelative("Screenshot").objectReferenceValue;
                    var crop = page.FindPropertyRelative("Crop").rectValue;
                    if (!sprite || !page.FindPropertyRelative("ShowScreenshot").boolValue)
                        throw new InvalidOperationException("Authored screenshot page is missing: " + index);
                    currentPage.SetValue(view, index);
                    apply.Invoke(null, new object[] { image, aspect, sprite, crop });
                    Rect originalUv = image.uvRect;
                    PandaLocale.SetLanguage(language, false);
                    var english = PandaLocalizedImage.ForCurrentLanguage(sprite);
                    if (!english || english == sprite)
                        throw new InvalidOperationException("Accepted "+language+" gameplay Sprite pair is not installed for page " + index);
                    apply.Invoke(null, new object[] { image, aspect, sprite, crop });
                    var result = new TutorialImagePage { page = index, sourceSprite = AssetDatabase.GetAssetPath(sprite),
                        englishSprite = language=="en"?AssetDatabase.GetAssetPath(english):null,localizedSprite=AssetDatabase.GetAssetPath(english),crop=crop,originalUv=originalUv,englishUv=image.uvRect,localizedUv=image.uvRect };
                    result.directApply = image.texture == english.texture && SameRect(image.uvRect, originalUv);
                    EN02SerializedLayout.SetDisplayActive(layout.Root, true);
                    group.SetActive(true);
                    callback("OnEnable");
                    callback("RefreshLocalizedScreenshot");
                    result.localeRefresh = image.texture == english.texture && SameRect(image.uvRect, originalUv);
                    if(language=="zh-Hans"||language=="zh-Hant")
                    {
                        foreach(string selected in new[]{"ko","zh-Hans","zh-Hant","zh-Hans","zh-Hant","ja","en","ko",language})
                        {
                            PandaLocale.SetLanguage(selected,false);var expected=PandaLocalizedImage.ForCurrentLanguage(sprite);
                            result.activeFiveLanguageCycle&=image.texture==expected.texture&&SameRect(image.uvRect,originalUv)&&view.CurrentPage==index;
                        }
                        result.localeRefresh&=result.activeFiveLanguageCycle;
                    }
                    PandaLocale.SetLanguage("ko", false);
                    result.koreanRestore = image.texture == sprite.texture && SameRect(image.uvRect, originalUv);
                    callback("OnDisable");
                    EN02SerializedLayout.SetDisplayActive(layout.Root, false);
                    PandaLocale.SetLanguage(language, false);
                    bool stayedKoreanWhileInactive = image.texture == sprite.texture;
                    EN02SerializedLayout.SetDisplayActive(layout.Root, true);
                    group.SetActive(true);
                    callback("OnEnable");
                    result.inactiveRefresh = stayedKoreanWhileInactive && image.texture == english.texture && SameRect(image.uvRect, originalUv);
                    result.pagePreserved = view.CurrentPage == index;
                    result.noRequests = view.PlayRequestCount == 0 && view.CloseRequestCount == 0 && view.CueShowCount == 0 && view.CurrentStage == 0;
                    report.directApply &= result.directApply; report.localeRefresh &= result.localeRefresh;
                    report.koreanRestore &= result.koreanRestore; report.inactiveRefresh &= result.inactiveRefresh;
                    report.pagePreserved &= result.pagePreserved; report.cropPreserved &= SameRect(image.uvRect, originalUv);
                    report.noRequests &= result.noRequests; report.pages.Add(result);
                    callback("OnDisable");
                }
                data.Dispose();
                report.success = report.pages.Count == 2 && report.directApply && report.localeRefresh && report.koreanRestore
                    && report.inactiveRefresh && report.pagePreserved && report.cropPreserved && report.noRequests;
            }
        }
        catch (Exception error) { report.errors.Add(error.ToString()); }
        finally
        {
            if (view) callback("OnDisable");
            layout?.Dispose();
            if (host) UnityEngine.Object.DestroyImmediate(host);
            if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
        }
        Directory.CreateDirectory(outputDirectory);
        File.WriteAllText(Path.Combine(outputDirectory, "tutorial-screenshot-checks.json"), JsonUtility.ToJson(report, true));
        return report;
    }
    static bool SameRect(Rect a, Rect b) => Mathf.Abs(a.x - b.x) < .00001f && Mathf.Abs(a.y - b.y) < .00001f
        && Mathf.Abs(a.width - b.width) < .00001f && Mathf.Abs(a.height - b.height) < .00001f;


    [Serializable] public sealed class ConciseReport
    {
        public string method = "EN03 focused passive hydration of the actual PopupStore Clear button and authored tutorial page 2. Production PandaEnglish/PandaLocalizedLabel binding plus actual tutorial RenderPage(2); prior English is reproduced only in temporary label text for before captures. No button callback, counter operation, account, reward, ad, Play or save.";
        public Report after = new Report();
        public bool localeRefresh = true, koreanRestore = true, inactiveReentry = true, typographyRestore = true;
        public bool callbacksInvoked = false, tutorialPage2State = true, allPassed;
        public int buttonBoundaryFailures, iconOverlaps, maskClips;
        public List<ConciseObservation> observations = new List<ConciseObservation>();
    }
    [Serializable] public sealed class ConciseObservation
    {
        public string stage, source, key, resolution, text;
        public float fontSize, pixelsPerUnit, nominalFontPixels;
        public int lines;
        public Vector2 textArea, inkMinimum, inkMaximum;
        public bool fitsVisibleButton = true, iconOverlap, maskClip;
    }

    public static ConciseReport RunConciseChecks(string outputDirectory)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("EditMode only.");
        Directory.CreateDirectory(outputDirectory);
        var result = new ConciseReport();
        result.after.method = result.method;
        TargetLocations.Clear();
        var scene = EditorSceneManager.NewPreviewScene();
        var layouts = new List<EN02SerializedLayout>();
        GameObject host = null;
        PopupStorePhasePreviewView tutorialView = null;
        System.Reflection.MethodInfo tutorialDisable = null;
        try
        {
            host = new GameObject("EN03 concise passive UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            SceneManager.MoveGameObjectToScene(host, scene);
            var cameraObject = new GameObject("EN03 concise camera", typeof(Camera));
            SceneManager.MoveGameObjectToScene(cameraObject, scene);
            var camera = cameraObject.GetComponent<Camera>();
            camera.scene = scene; camera.orthographic = true; camera.transform.position = new Vector3(0, 0, -100);
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.2f, .17f, .14f);
            camera.nearClipPlane = .1f; camera.farClipPlane = 2000;
            var canvas = host.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera; canvas.planeDistance = 1;
            var scaler = host.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .2f;
            using (PandaLocale.BeginPreview("ko", new PandaLocale.MemoryPreferenceStore(), fontResolver: _ => null))
            {
                // Retain the authored 319x127 button, icon and 180x37 label; no larger substitute rectangle.
                var buttonLayout = EN02SerializedLayout.BuildAtRect(PopupStore, 200081, host.transform); layouts.Add(buttonLayout);
                var tutorialLayout = EN02SerializedLayout.BuildAtRect(PopupTutorial, RootRect(PopupTutorial), host.transform,
                    typeof(PopupStorePhasePreviewView), typeof(RawImage), typeof(AspectRatioFitter)); layouts.Add(tutorialLayout);
                RegisterTargets(buttonLayout, PopupStore); RegisterTargets(tutorialLayout, PopupTutorial);
                var controller = FindScriptBlock(PopupTutorial, "Assets/Scripts/UI/Floor3UI/PopupStorePhasePreviewView.cs");
                var clear = buttonLayout.Get<TMP_Text>(200088);
                var body = tutorialLayout.Get<TMP_Text>(EN02SerializedLayout.Ref(controller, "_bodyText"));
                var title = tutorialLayout.Get<TMP_Text>(EN02SerializedLayout.Ref(controller, "_titleText"));
                var sourceView = AssetDatabase.LoadAssetAtPath<GameObject>(PopupTutorial).GetComponent<PopupStorePhasePreviewView>();
                string koreanBody, koreanTitle;
                tutorialView = tutorialLayout.Objects.Values.OfType<PopupStorePhasePreviewView>().Single();
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var renderPage = typeof(PopupStorePhasePreviewView).GetMethod("RenderPage", flags);
                var tutorialEnable = typeof(PopupStorePhasePreviewView).GetMethod("OnEnable", flags);
                tutorialDisable = typeof(PopupStorePhasePreviewView).GetMethod("OnDisable", flags);
                using (var original = new SerializedObject(sourceView))
                using (var isolated = new SerializedObject(tutorialView))
                {
                    isolated.CopyFromSerializedProperty(original.FindProperty("_pages"));
                    var pages = isolated.FindProperty("_pages");
                    for (int pageIndex = 0; pageIndex < pages.arraySize; pageIndex++)
                    {
                        var illustration = pages.GetArrayElementAtIndex(pageIndex).FindPropertyRelative("Illustration");
                        if (!illustration.objectReferenceValue) continue;
                        if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(illustration.objectReferenceValue, out string _, out long localId)
                            || !tutorialLayout.Get<GameObject>(localId))
                            throw new InvalidOperationException("Tutorial illustration was not hydrated: page " + pageIndex);
                        illustration.objectReferenceValue = tutorialLayout.Get<GameObject>(localId);
                    }
                    isolated.ApplyModifiedPropertiesWithoutUndo();
                }
                typeof(PopupStorePhasePreviewView).GetField("_currentPage", flags).SetValue(tutorialView, 2);
                var tutorialGroup = tutorialLayout.Get<GameObject>(EN02SerializedLayout.Ref(controller, "_tutorialGroup"));
                var presentationGroup = tutorialLayout.Get<GameObject>(EN02SerializedLayout.Ref(controller, "_presentationGroup"));
                Action renderTutorialPage = () =>
                {
                    tutorialGroup.SetActive(true); presentationGroup.SetActive(false);
                    renderPage.Invoke(tutorialView, null);
                    tutorialEnable.Invoke(tutorialView, null);
                    bool Hidden(string field) => !tutorialLayout.Get<Component>(EN02SerializedLayout.Ref(controller, field)).gameObject.activeSelf;
                    result.tutorialPage2State &= tutorialView.CurrentPage == 2 && Hidden("_playButton")
                        && Hidden("_ticketImage") && Hidden("_ticketStatusText")
                        && tutorialLayout.Get<RectTransform>(EN02SerializedLayout.Ref(controller, "_screenshotRegion")).gameObject.activeSelf
                        && tutorialView.PlayRequestCount == 0 && tutorialView.CloseRequestCount == 0 && tutorialView.CueShowCount == 0;
                };
                using (var data = new SerializedObject(sourceView))
                {
                    var page = data.FindProperty("_pages").GetArrayElementAtIndex(2);
                    koreanBody = page.FindPropertyRelative("Body").stringValue;
                    koreanTitle = page.FindPropertyRelative("Title").stringValue;
                    body.rectTransform.anchoredPosition = page.FindPropertyRelative("BodyPosition").vector2Value;
                    body.fontSize = page.FindPropertyRelative("BodyFontSize").floatValue;
                }
                var labels = new[] { clear, body };
                var active = new[] { buttonLayout, tutorialLayout };
                var keys = new[] { "clearCounter", "popupstore.tutorial.2.body" };
                var koreans = new[] { "\uD310\uB9E4\uB300 \uBE44\uC6B0\uAE30", koreanBody };
                var previous = new[] { "Clear Counter", "Tap Pack to deliver!\nTap Clear Counter to start over if needed." };
                for (int index = 0; index < labels.Length; index++)
                {
                    var label = labels[index]; var layout = active[index];
                    Activate(layouts, layout); Show(label, layout.Root);
                    PandaLocale.SetLanguage("ko", false);
                    PandaEnglish.Bind(label, keys[index], keys[index], koreans[index]);
                    if (index == 1) renderTutorialPage();
                    var originalFont = label.font; var originalMaterial = label.fontSharedMaterial;
                    var position = label.rectTransform.anchoredPosition; var area = label.rectTransform.sizeDelta;
                    var margin = label.margin; var alignment = label.alignment;
                    bool autoSize = label.enableAutoSizing; float minimum = label.fontSizeMin, maximum = label.fontSizeMax;
                    if (index == 1) { Show(title, layout.Root); PandaEnglish.Bind(title, "popupstore.tutorial:2", "popupstore.tutorial.2.title", koreanTitle); }
                    foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720), new Vector2Int(1024, 768) })
                    {
                        var target = new RenderTexture(size.x, size.y, 24); target.Create(); camera.targetTexture = target;
                        try
                        {
                            camera.orthographicSize = size.y / 2f;
                            typeof(CanvasScaler).GetMethod("Handle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(scaler, null);
                            layout.RefreshViewport();
                            PandaLocale.SetLanguage("en", false);
                            // Only this in-memory label carries the previous English; authored assets/catalog stay current.
                            label.text = previous[index];
                            ObserveConcise(label, "before", keys[index], size, camera, result);
                            Capture(camera, target, Path.Combine(outputDirectory, "concise-before-" + index + "-" + size.x + "x" + size.y + ".png"), result.after);
                            PandaEnglish.Bind(label, keys[index], keys[index], koreans[index]);
                            Measure(label, keys[index], size, result.after);
                            ObserveConcise(label, "after", keys[index], size, camera, result);
                            Capture(camera, target, Path.Combine(outputDirectory, "concise-after-" + index + "-" + size.x + "x" + size.y + ".png"), result.after);
                            string english = label.text;
                            PandaLocale.SetLanguage("ko", false);
                            result.koreanRestore &= label.text == koreans[index];
                            result.typographyRestore &= label.font == originalFont && label.fontSharedMaterial == originalMaterial
                                && label.rectTransform.anchoredPosition == position && label.rectTransform.sizeDelta == area
                                && label.margin == margin && label.alignment == alignment && label.enableAutoSizing == autoSize
                                && Mathf.Abs(label.fontSizeMin - minimum) < .01f && Mathf.Abs(label.fontSizeMax - maximum) < .01f;
                            PandaLocale.SetLanguage("en", false); result.localeRefresh &= label.text == english;
                            if (index == 1) tutorialDisable.Invoke(tutorialView, null);
                            EN02SerializedLayout.SetDisplayActive(layout.Root, false);
                            PandaLocale.SetLanguage("ko", false);
                            EN02SerializedLayout.SetDisplayActive(layout.Root, true);
                            if (index == 1) renderTutorialPage();
                            bool reopenedKorean = label.text == koreans[index];
                            PandaLocale.SetLanguage("en", false);
                            result.inactiveReentry &= reopenedKorean && label.text == english;
                        }
                        finally { camera.targetTexture = null; target.Release(); UnityEngine.Object.DestroyImmediate(target); }
                    }
                }
            }
            result.allPassed = result.after.measuredLabels == 6 && result.after.overflow == 0 && result.after.clipping == 0
                && result.after.missingEnglish == 0 && result.after.koreanFallback == 0 && result.after.missingGlyph == 0
                && result.after.belowMinimum == 0 && result.buttonBoundaryFailures == 0 && result.iconOverlaps == 0 && result.maskClips == 0
                && result.localeRefresh && result.koreanRestore && result.inactiveReentry && result.typographyRestore && result.tutorialPage2State;
            result.after.limitations.Add("Focused authored-label/button and actual tutorial page2 RenderPage branch. The exact serialized page array is copied into a detached view and illustration GameObjects are remapped to hydrated localIDs before rendering. Page2 screenshot/style and non-last-page Play/ticket visibility are production code; display-only OnEnable/OnDisable refreshes are invoked. No Bind/RenderTutorial sound, run/start/navigation/counter/account callback was invoked. Before captures reproduce prior English only. This does not establish all-page navigation or normal gameplay.");
        }
        finally
        {
            if (tutorialView && tutorialDisable != null) tutorialDisable.Invoke(tutorialView, null);
            foreach (var layout in layouts) layout.Dispose();
            if (host) UnityEngine.Object.DestroyImmediate(host);
            if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
            EN02SerializedLayout.ClearSourceCache();
        }
        File.WriteAllText(Path.Combine(outputDirectory, "concise-common-checks.json"), JsonUtility.ToJson(result, true));
        return result;
    }

    static void ObserveConcise(TMP_Text label, string stage, string key, Vector2Int size, Camera camera, ConciseReport result)
    {
        Canvas.ForceUpdateCanvases(); camera.Render(); label.ForceMeshUpdate(true, true);
        Bounds ink = EN02SerializedLayout.VisibleGlyphBounds(label);
        var observation = new ConciseObservation { stage = stage, key = key, resolution = size.x + "x" + size.y, text = label.text,
            source = TargetLocations[label.GetInstanceID()], fontSize = label.fontSize, lines = label.textInfo.lineCount,
            textArea = label.rectTransform.rect.size, inkMinimum = ink.min, inkMaximum = ink.max };
        Vector3 origin = camera.WorldToScreenPoint(label.transform.TransformPoint(Vector3.zero));
        observation.pixelsPerUnit = Vector3.Distance(origin, camera.WorldToScreenPoint(label.transform.TransformPoint(Vector3.up)));
        observation.nominalFontPixels = label.fontSize * observation.pixelsPerUnit;
        var points = new[] { ink.min, ink.max, new Vector3(ink.min.x, ink.max.y), new Vector3(ink.max.x, ink.min.y) };
        var button = label.GetComponentInParent<Button>();
        if (button && button.transform is RectTransform boundary)
        {
            var local = points.Select(p => boundary.InverseTransformPoint(label.transform.TransformPoint(p))).ToArray();
            observation.fitsVisibleButton = local.All(p => p.x >= boundary.rect.xMin && p.x <= boundary.rect.xMax && p.y >= boundary.rect.yMin && p.y <= boundary.rect.yMax);
            foreach (var image in button.GetComponentsInChildren<Image>())
            {
                if (image.transform == boundary || !image.sprite || !image.gameObject.activeInHierarchy) continue;
                var inImage = points.Select(p => image.transform.InverseTransformPoint(label.transform.TransformPoint(p))).ToArray();
                Rect bounds = Rect.MinMaxRect(inImage.Min(p => p.x), inImage.Min(p => p.y), inImage.Max(p => p.x), inImage.Max(p => p.y));
                observation.iconOverlap |= image.rectTransform.rect.Overlaps(bounds);
            }
        }
        foreach (var parent in label.GetComponentsInParent<RectTransform>())
        {
            if (parent == label.rectTransform) continue;
            var mask = parent.GetComponent<Mask>(); var rectMask = parent.GetComponent<RectMask2D>();
            if (!(mask && mask.enabled) && !(rectMask && rectMask.enabled)) continue;
            observation.maskClip |= points.Any(p => { var local = parent.InverseTransformPoint(label.transform.TransformPoint(p)); return !parent.rect.Contains(local); });
        }
        if (stage == "after")
        {
            if (!observation.fitsVisibleButton) result.buttonBoundaryFailures++;
            if (observation.iconOverlap) result.iconOverlaps++;
            if (observation.maskClip) result.maskClips++;
        }
        result.observations.Add(observation);
    }

    public static Report Run(string outputDirectory)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("EditMode only.");
        Directory.CreateDirectory(outputDirectory);
        var report = new Report();
        TargetLocations.Clear(); TutorialRegions.Clear();
        foreach (string file in Directory.GetFiles("Assets/Scripts/Tutorial", "*.cs"))
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"ShowDescription([1-4])Text\([^\r\n]*?""(tutorial\.[^""]+)"""))
                TutorialRegions[m.Groups[2].Value] = new long[] { 291909575, 322177070, 253422323, 763475292 }[int.Parse(m.Groups[1].Value) - 1];
        var rows = ReadRows();
        var recipes = File.ReadAllLines("Assets/Resources/FoodData/FoodDataList.csv").Skip(1).Select(line => line.Split(','))
            .Where(c => c.Length >= 13 && !string.IsNullOrWhiteSpace(c[0])).Select(c => new Row { kind = "recipe", id = c[0].Replace(" ", ""), name = c[1] }).ToList();
        report.recipeResultRows = recipes.Count;
        report.customerRows = rows.Count(r => r.kind == "customer");
        report.customerSkinRows = rows.Count(r => r.kind == "customerskin");
        string rawFingerprint = string.Join("|", rows.Select(r => r.kind + r.id + r.name + r.description));
        var entries = ReadEntries();
        var encounterEntries = entries.Where(e => e.key.StartsWith("customer.encounter.", StringComparison.Ordinal)).ToList();
        var tutorialEntries = entries.Where(e => e.key.StartsWith("tutorial.", StringComparison.Ordinal)).ToList();
        var popupEntries = entries.Where(e => e.key.StartsWith("popupstore.", StringComparison.Ordinal) || e.key.StartsWith("source.popupstore.", StringComparison.Ordinal)).ToList();
        report.historicalEncounterLines = encounterEntries.Count;
        report.tutorialTemplates = tutorialEntries.Count;
        report.popupTemplates = popupEntries.Count;
        var pending = CustomerEncounterProgressData.CreateEmpty();
        pending.RecordValidAppearance("CUSTOMER01", 0);
        pending.RecordCompletedVisit("CUSTOMER01", 0, 500);
        string beforeState = JsonUtility.ToJson(new Records { records = pending.ToSaveRecords() });
        var scene = EditorSceneManager.NewPreviewScene();
        var layouts = new List<EN02SerializedLayout>();
        GameObject host = null;
        try
        {
            host = new GameObject("EN02 dialogue isolated UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            SceneManager.MoveGameObjectToScene(host, scene);
            var cameraGo = new GameObject("EN02 dialogue camera", typeof(Camera));
            SceneManager.MoveGameObjectToScene(cameraGo, scene);
            var camera = cameraGo.GetComponent<Camera>();
            camera.scene = scene; camera.orthographic = true; camera.transform.position = new Vector3(0, 0, -100);
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.2f, .17f, .14f);
            camera.nearClipPlane = .1f; camera.farClipPlane = 2000;
            var canvas = host.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            var scaler = host.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .2f;
            using (PandaLocale.BeginPreview("en", new PandaLocale.MemoryPreferenceStore(), fontResolver: _ => null))
            {
                var customer = EN02SerializedLayout.Build(Stage, 374513488, host.transform); layouts.Add(customer);
                var skin = EN02SerializedLayout.Build(Stage, 1165284624, host.transform); layouts.Add(skin);
                var tutorial = EN02SerializedLayout.Build(Stage, 888678792, host.transform); layouts.Add(tutorial);
                var popup = EN02SerializedLayout.BuildAtRect(Popup, RootRect(Popup), host.transform, typeof(UIPopup)); layouts.Add(popup);
                var popupView = popup.Objects.Values.OfType<UIPopup>().Single();
                var popupTutorial = EN02SerializedLayout.BuildAtRect(PopupTutorial, RootRect(PopupTutorial), host.transform); layouts.Add(popupTutorial);
                var popupStore = EN02SerializedLayout.BuildAtRect(PopupStore, RootRect(PopupStore), host.transform); layouts.Add(popupStore);
                var popupReward = EN02SerializedLayout.BuildAtRect(PopupReward, RootRect(PopupReward), host.transform); layouts.Add(popupReward);
                var feverTutorial = EN02SerializedLayout.BuildAtRect(Stage, 25363750, host.transform, typeof(PandaLocalizedLabel)); layouts.Add(feverTutorial);
                var recipeResult = EN02SerializedLayout.Build(Stage, 1085114709, host.transform); layouts.Add(recipeResult);
                var stirResult = EN02SerializedLayout.Build(Stage, 147302539, host.transform); layouts.Add(stirResult);
                var visitSlot = EN02SerializedLayout.BuildAtRect(VisitSlot, RootRect(VisitSlot), host.transform, typeof(UIOrderFoodSlot)); layouts.Add(visitSlot);
                var errorPopup = EN02SerializedLayout.BuildAtRect(Popup, RootRect(Popup), host.transform, typeof(UIPopup)); layouts.Add(errorPopup);
                var toast = EN02SerializedLayout.BuildAtRect(Toast, RootRect(Toast), host.transform, typeof(UITimeDisplay)); layouts.Add(toast);
                RegisterTargets(customer, Stage); RegisterTargets(skin, Stage); RegisterTargets(tutorial, Stage);
                RegisterTargets(popup, Popup); RegisterTargets(popupTutorial, PopupTutorial); RegisterTargets(popupStore, PopupStore); RegisterTargets(popupReward, PopupReward);
                RegisterTargets(recipeResult, Stage); RegisterTargets(stirResult, Stage);
                RegisterTargets(visitSlot, VisitSlot); RegisterTargets(errorPopup, Popup); RegisterTargets(toast, Toast);
                var popupController = FindScriptBlock(Popup, "Assets/Scripts/UI/PopupUI/UIPopup.cs");
                TMP_Text encounterTitle = popup.Get<TMP_Text>(EN02SerializedLayout.Ref(popupController, "_titleText"));
                TMP_Text encounterBody = popup.Get<TMP_Text>(EN02SerializedLayout.Ref(popupController, "_descriptionText"));
                // The existing production encounter presentation uses these rectangles and scale.
                encounterTitle.rectTransform.anchoredPosition = new Vector2(70, encounterTitle.rectTransform.anchoredPosition.y);
                encounterTitle.rectTransform.sizeDelta = new Vector2(475, encounterTitle.rectTransform.sizeDelta.y);
                encounterBody.rectTransform.anchoredPosition = new Vector2(90, -20);
                encounterBody.rectTransform.sizeDelta = new Vector2(465, encounterBody.rectTransform.sizeDelta.y);
                var anime = popup.Get<GameObject>(EN02SerializedLayout.Ref(popupController, "_animeUI"));
                if (anime) anime.transform.localScale = Vector3.one * .82f;
                var encounterBackground = popup.Get<Image>(EN02SerializedLayout.Ref(popupController, "_backgroundImage"));
                if (encounterBackground) encounterBackground.enabled = false;
                var secondButton = popup.Get<Component>(EN02SerializedLayout.Ref(popupController, "_button2"));
                if (secondButton) secondButton.gameObject.SetActive(false);
                popupView.SetButton1("\uD655\uC778", null);
                var pageController = FindScriptBlock(PopupTutorial, "Assets/Scripts/UI/Floor3UI/PopupStorePhasePreviewView.cs");
                TMP_Text pageTitle = popupTutorial.Get<TMP_Text>(EN02SerializedLayout.Ref(pageController, "_titleText"));
                TMP_Text pageBody = popupTutorial.Get<TMP_Text>(EN02SerializedLayout.Ref(pageController, "_bodyText"));
                var resultController = FindScriptBlock(PopupStore, "Assets/Scripts/UI/Floor3UI/PopupStoreResultPanel.cs");
                TMP_Text claimStatus = popupStore.Get<TMP_Text>(EN02SerializedLayout.Ref(resultController, "_confirmText"));
                TMP_Text ticketStatus = popupTutorial.Get<TMP_Text>(EN02SerializedLayout.Ref(pageController, "_ticketStatusText"));
                var rewardController = FindScriptBlock(PopupReward, "Assets/Scripts/UI/Floor3UI/PopupStorePhaseRewardPresentation.cs");
                TMP_Text rewardStatus = popupReward.Get<TMP_Text>(EN02SerializedLayout.Ref(rewardController, "_disclaimerText"));
                var gradeController = FindScriptBlock(PopupStore, "Assets/Scripts/UI/Floor3UI/PopupStoreCurrentGradeHud.cs");
                TMP_Text nextGrade = popupStore.Get<TMP_Text>(EN02SerializedLayout.Ref(gradeController, "_nextGradeText"));
                foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720), new Vector2Int(1024, 768) })
                {
                    var target = new RenderTexture(size.x, size.y, 24); target.Create(); camera.targetTexture = target;
                    try
                    {
                        camera.orthographicSize = size.y / 2f;
                        typeof(CanvasScaler).GetMethod("Handle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(scaler, null);
                        foreach (var layout in layouts) layout.RefreshViewport();
                        foreach (var row in rows)
                        {
                            EN02SerializedLayout active = row.kind == "customer" ? customer : skin;
                            Activate(layouts, active);
                            SelectCustomerPanel(active, row.kind == "customerskin");
                            TMP_Text name = active.Get<TMP_Text>(row.kind == "customer" ? 1796706734 : 479566167);
                            TMP_Text description = active.Get<TMP_Text>(row.kind == "customer" ? 676675745 : 1504961070);
                            PandaEnglish.BindData(name, row.kind, row.id, "name", row.name);
                            Show(name, active.Root);
                            Measure(name, PandaEnglish.DataKey(row.kind, row.id, "name"), size, report);
                            if (!string.IsNullOrEmpty(row.description))
                            {
                                PandaEnglish.BindData(description, row.kind, row.id, "description", row.description);
                                Show(description, active.Root);
                                Measure(description, PandaEnglish.DataKey(row.kind, row.id, "description"), size, report);
                            }
                            else PandaEnglish.Clear(description);
                            BindCustomerDetails(active, row, size, report);
                        }
                        foreach (var recipe in recipes)
                        {
                            Activate(layouts, recipeResult);
                            var name = recipeResult.Get<TMP_Text>(711773853); Show(name, recipeResult.Root);
                            UIMiniGameResultGroup.BindRecipeName(name, recipe.id, recipe.name);
                            Measure(name, PandaEnglish.DataKey("recipe", recipe.id, "name"), size, report);
                            Activate(layouts, stirResult);
                            var crafted = stirResult.Get<TMP_Text>(197107810); Show(crafted, stirResult.Root);
                            PandaEnglish.BindResolver(crafted, "minigame.result:" + recipe.id, () => PandaEnglish.Format("minigame.stir.crafted", "{0} 제작 완료", PandaEnglish.DataText("recipe", recipe.id, "name", recipe.name)));
                            Measure(crafted, "minigame.stir.crafted", size, report);
                        }
                        Activate(layouts, tutorial);
                        foreach (var entry in tutorialEntries)
                        {
                            foreach (long id in new long[] { 291909575, 322177070, 253422323, 763475292 })
                            {
                                var label = tutorial.Get<TMP_Text>(id);
                                Show(label, tutorial.Root);
                                UITutorialDescriptionNPC.BindLocalizedText(label, entry.korean, entry.key, entry.args);
                                bool actualRegion = entry.key.StartsWith("tutorial.guidance.", StringComparison.Ordinal) ? id == 322177070
                                    : TutorialRegions.TryGetValue(entry.key, out long authoredRegion) && id == authoredRegion;
                                Measure(label, entry.key, size, report, actualRegion);
                            }
                        }
                        Activate(layouts, popup);
                        foreach (var entry in encounterEntries)
                        {
                            string customerId = entry.key.Split('.')[2];
                            var row = rows.First(r => r.kind == "customer" && r.id == customerId);
                            popupView.SetEncounterLocalizedText(row.name, entry.korean, row.id, entry.key);
                            Show(encounterTitle, popup.Root); Show(encounterBody, popup.Root);
                            Measure(encounterTitle, "data.customer." + row.id + ".name", size, report);
                            Measure(encounterBody, entry.key, size, report);
                        }
                        Activate(layouts, popupTutorial);
                        foreach (var entry in popupEntries.Where(e => e.key.StartsWith("popupstore.tutorial.", StringComparison.Ordinal)))
                        {
                            var label = entry.key.EndsWith(".title", StringComparison.Ordinal) ? pageTitle : pageBody;
                            if (label == pageBody)
                            {
                                int pageIndex = int.Parse(entry.key.Split('.')[2], CultureInfo.InvariantCulture);
                                var sourceView = AssetDatabase.LoadAssetAtPath<GameObject>(PopupTutorial).GetComponent<PopupStorePhasePreviewView>();
                                var page = new SerializedObject(sourceView).FindProperty("_pages").GetArrayElementAtIndex(pageIndex);
                                label.rectTransform.anchoredPosition = page.FindPropertyRelative("BodyPosition").vector2Value;
                                label.fontSize = page.FindPropertyRelative("BodyFontSize").floatValue;
                            }
                            Show(label, popupTutorial.Root);
                            PandaEnglish.Bind(label, entry.key, entry.key, entry.korean, entry.args);
                            Measure(label, entry.key, size, report);
                        }
                        Activate(layouts, popupStore);
                        MeasureGradeSnapshots(nextGrade, gradeController, popupStore.Root, size, report);
                        foreach (var entry in popupEntries.Where(e => e.key.StartsWith("source.popupstore.", StringComparison.Ordinal)))
                        {
                            TMP_Text label;
                            EN02SerializedLayout actual;
                            switch (entry.key)
                            {
                                case "source.popupstore.status.2932c6d0":
                                case "source.popupstore.status.09bfc9ca":
                                case "source.popupstore.status.ed3ec570": label = claimStatus; actual = popupStore; break;
                                case "source.popupstore.status.775f90b4":
                                case "source.popupstore.status.320f9b12":
                                case "source.popupstore.status.eaf58e4d": label = ticketStatus; actual = popupTutorial; break;
                                case "source.popupstore.status.ee7f8517": label = rewardStatus; actual = popupReward; break;
                                default: throw new InvalidOperationException("Unscoped ordinary PopupStore template: " + entry.key);
                            }
                            Activate(layouts, actual); Show(label, actual.Root);
                            PopupStoreEnglishPresentation.Bind(label, entry.korean);
                            Measure(label, entry.key, size, report);
                        }
                        MeasureRemainingFormats(layouts, customer, stirResult, popupStore, popupTutorial, visitSlot, errorPopup, toast,
                            entries, size, report, camera, target, outputDirectory);
                        foreach (string kind in new[] { "customer", "customerskin" })
                        {
                            var longest = rows.Where(r => r.kind == kind && !string.IsNullOrEmpty(r.description)).OrderByDescending(r => PandaEnglish.DataText(r.kind, r.id, "description", r.description).Length).First();
                            var active = kind == "customer" ? customer : skin; Activate(layouts, active);
                            SelectCustomerPanel(active, kind == "customerskin");
                            var name = active.Get<TMP_Text>(kind == "customer" ? 1796706734 : 479566167);
                            var description = active.Get<TMP_Text>(kind == "customer" ? 676675745 : 1504961070);
                            PandaEnglish.BindData(name, kind, longest.id, "name", longest.name);
                            PandaEnglish.BindData(description, kind, longest.id, "description", longest.description);
                            Show(name, active.Root); Show(description, active.Root);
                            BindCustomerDetails(active, longest, size, report, false);
                            Capture(camera, target, Path.Combine(outputDirectory, kind + "-longest-" + size.x + "x" + size.y + ".png"), report);
                        }
                        Activate(layouts, popup);
                        var longestEncounter = encounterEntries.OrderByDescending(e => PandaEnglish.Text(e.key, e.korean).Length).First();
                        var longestCustomer = rows.First(r => r.kind == "customer" && r.id == longestEncounter.key.Split('.')[2]);
                        popupView.SetEncounterLocalizedText(longestCustomer.name, longestEncounter.korean, longestCustomer.id, longestEncounter.key);
                        Show(encounterBody, popup.Root);
                        Capture(camera, target, Path.Combine(outputDirectory, "encounter-longest-" + size.x + "x" + size.y + ".png"), report);
                        Activate(layouts, feverTutorial);
                        feverTutorial.Root.SetActive(true);
                        foreach (long page in new long[] { 832584138, 2134322530, 1479226432 })
                        {
                            var rect = feverTutorial.Get<RectTransform>(page);
                            if (rect) rect.gameObject.SetActive(page == 2134322530);
                        }
                        foreach (var label in feverTutorial.Root.GetComponentsInChildren<PandaLocalizedLabel>(true)) label.Refresh();
                        Capture(camera, target, Path.Combine(outputDirectory, "fever-tutorial-art-" + size.x + "x" + size.y + ".png"), report);
                    }
                    finally { camera.targetTexture = null; target.Release(); UnityEngine.Object.DestroyImmediate(target); }
                }
                var a = rows.First(r => r.kind == "customer");
                var b = rows.Last(r => r.kind == "customer");
                EN02SerializedLayout.SetDisplayActive(customer.Root, true);
                SelectCustomerPanel(customer, false);
                var current = customer.Get<TMP_Text>(1796706734);
                PandaEnglish.BindData(current, a.kind, a.id, "name", a.name);
                PandaEnglish.BindData(current, b.kind, b.id, "name", b.name);
                report.cardReuse = current.text == PandaEnglish.DataText(b.kind, b.id, "name", b.name);
                PandaLocale.SetLanguage("ko", false); report.koreanRestore = current.text == b.name;
                PandaLocale.SetLanguage("en", false);
                EN02SerializedLayout.SetDisplayActive(customer.Root, false);
                PandaLocale.SetLanguage("ko", false);
                EN02SerializedLayout.SetDisplayActive(customer.Root, true);
                report.inactiveRefresh = current.text == b.name;
                PandaLocale.SetLanguage("en", false);
                report.pendingStateUnchanged = beforeState == JsonUtility.ToJson(new Records { records = pending.ToSaveRecords() });
                report.rawModelsUnchanged = rawFingerprint == string.Join("|", rows.Select(r => r.kind + r.id + r.name + r.description));
            }
            foreach (var layout in layouts) report.limitations.AddRange(layout.Unsupported);
            report.actualConnections = report.bindings.Count(b => b.actualProductionConnection);
            report.actualTargetLabels = report.bindings.Where(b => b.actualProductionConnection).Select(b => b.target).Distinct().Count();
            report.limitations.Add("Passive hydrated geometry does not execute customer ownership gates, tutorial coroutines, encounter arrival/Seen callbacks, server admission or reward actions. These are not gameplay integration results.");
            report.limitations.Add("Inactive reentry explicitly dispatches only production localization OnEnable/OnDisable callbacks through SetDisplayActive because plain EditMode does not reliably deliver MonoBehaviour lifecycle events; it is not an automatic Play-mode reopen test.");
            report.limitations.Add("Tutorial templates were measured in all four authored NPC text regions; the manifest marks only each actual caller region as a production connection. Popup tutorial body positions/font sizes are read from each actual serialized page. Seven ordinary PopupStore statuses, including the unavailable-service entry, are bound through the production presenter on their actual ticket, claim-button or confirmed-reward targets.135 internal/unexposed or Editor-only diagnostics are explicitly excluded in popupstore-status-scope.json and have no English catalog entries.");
            report.limitations.Add("Popup tutorial screenshot localization/crop evidence belongs to the separate real-gameplay capture and image review. These text geometry checks do not certify screenshot language variants.");
            File.WriteAllText(Path.Combine(outputDirectory, "dialogue-checks.json"), JsonUtility.ToJson(report, true));
            File.WriteAllText(Path.Combine(outputDirectory, "dialogue-bindings.csv"), "target,modelId,key,coverageType,actualProductionConnection,layoutStatus,smallestFont,measuredAt\n" +
                string.Join("\n", report.bindings.Select(b => string.Join(",", new[] { b.target, b.modelId, b.key, b.coverageType,
                    b.actualProductionConnection.ToString(), b.layoutStatus, b.smallestFont.ToString(CultureInfo.InvariantCulture), string.Join(";", b.measuredAt) }.Select(Csv)))));
            return report;
        }
        finally
        {
            foreach (var layout in layouts) layout.Dispose();
            foreach (var row in rows) if (row.skin) UnityEngine.Object.DestroyImmediate(row.skin);
            if (host) UnityEngine.Object.DestroyImmediate(host);
            if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Serializable] sealed class Records { public List<CustomerEncounterSaveData> records; }
    static void Activate(IEnumerable<EN02SerializedLayout> layouts, EN02SerializedLayout active)
    { foreach (var layout in layouts) layout.Root.SetActive(layout == active); }
    static void SelectCustomerPanel(EN02SerializedLayout layout, bool skin)
    {
        var ordinary = layout.Get<GameObject>(374513484);
        var skinPanel = layout.Get<GameObject>(1165284622);
        if (ordinary) ordinary.SetActive(!skin);
        if (skinPanel) skinPanel.SetActive(skin);
    }
    static void BindCustomerDetails(EN02SerializedLayout layout, Row row, Vector2Int size, Report report, bool measure = true)
    {
        TMP_Text tendency = layout.Get<TMP_Text>(row.kind == "customer" ? 1013217008 : 439761332);
        if (row.tendency.HasValue)
        {
            PandaEnglish.BindResolver(tendency, "customer.tendency:" + (row.equipId ?? row.id), () => Utility.GetTendencyTypeToStr(row.tendency.Value));
            Show(tendency, layout.Root);
            if (measure) Measure(tendency, "customer.tendency." + row.tendency.Value, size, report);
        }
        else { PandaEnglish.Clear(tendency); tendency.gameObject.SetActive(false); }
        if (row.kind == "customerskin")
        {
            var effect = layout.Get<TMP_Text>(2007894268);
            PandaEnglish.BindResolver(effect, "customerskin.effect:" + row.id, () => Utility.GetCustomerSkinEffectDescription(row.skin));
            Show(effect, layout.Root);
            string key = row.skin.UpgradeType == SkinCustomerUpgradeType.None ? "effect.none" : row.skin.UpgradeType switch
            {
                SkinCustomerUpgradeType.Type1 => "effect.skin.speed", SkinCustomerUpgradeType.Type2 => "effect.customerSkin.payment",
                SkinCustomerUpgradeType.Type3 => "effect.customerSkin.orders", SkinCustomerUpgradeType.Type4 => "effect.customerSkin.satisfaction",
                SkinCustomerUpgradeType.Type5 => "effect.customerSkin.fever", _ => "effect.unknown"
            };
            if (measure) Measure(effect, key, size, report);
        }
        else
        {
            var heading = layout.Get<TMP_Text>(1279634145);
            var effect = layout.Get<TMP_Text>(1193768009);
            if (row.tendency.HasValue)
            {
                for (int page = 1; page <= (measure ? 3 : 1); page++)
                {
                    string key = "customer.orderDish." + page;
                    PandaEnglish.Bind(heading, key, key, "\uC8FC\uBB38 \uC694\uB9AC" + page);
                    Show(heading, layout.Root);
                    if (measure) Measure(heading, key, size, report);
                }
                PandaEnglish.Clear(effect); effect.gameObject.SetActive(false);
            }
            else if (row.effectModel != null)
            {
                PandaEnglish.Bind(heading, "customer.specialEffect", "customer.specialEffect", "\uD2B9\uC218 \uD6A8\uACFC");
                PandaEnglish.BindResolver(effect, "customer.effect:" + row.id, () => Utility.GetCustomerEffectDescription(row.effectModel));
                Show(heading, layout.Root); Show(effect, layout.Root);
                if (measure)
                {
                    Measure(heading, "customer.specialEffect", size, report);
                    Measure(effect, row.effectModel is SpecialCustomerData ? "effect.customer.special"
                        : row.effectModel is GatecrasherCustomer1Data ? "effect.customer.thief" : "effect.customer.noisy", size, report);
                }
            }
        }
    }
    static void MeasureGradeSnapshots(TMP_Text label, string controller, GameObject root, Vector2Int size, Report report)
    {
        Show(label, root);
        // Real pure calculator, with valid sale bounds. Only the actual display
        // expression is bound; no clock, grade session, reward or admission is run.
        foreach (var sale in new[] { new[] { 0, 0 }, new[] { 100, 1 }, new[] { 700, 5 }, new[] { 1200, 8 },
            new[] { 1700, 11 }, new[] { 2100, 14 }, new[] { 2400, 16 } })
        {
            if (!PopupStoreGradeCalculator.TryEvaluate(sale[0], sale[1], out var snapshot, out string error))
                throw new InvalidOperationException(error);
            string key = snapshot.Grade == PopupStoreGradeTier.None ? "popupstore.reward.none"
                : snapshot.Grade == PopupStoreGradeTier.SSS ? "popupstore.grade.highest" : "popupstore.grade.next";
            string korean = EN02SerializedLayout.Scalar(controller, snapshot.Grade == PopupStoreGradeTier.None ? "_noneText"
                : snapshot.Grade == PopupStoreGradeTier.SSS ? "_highestGradeText" : "_nextGradeFormat");
            PandaEnglish.BindResolver(label, "popupstore.nextGrade:" + snapshot.Grade, () =>
                snapshot.Grade == PopupStoreGradeTier.None || snapshot.Grade == PopupStoreGradeTier.SSS ? PandaEnglish.Text(key, korean)
                    : PandaEnglish.Format(key, korean, (PopupStoreGradeTier)((int)snapshot.Grade + 1),
                        Math.Max(0, snapshot.NextTargetScore - snapshot.Score)));
            Measure(label, key, size, report);
        }
        foreach (PopupStoreGradeTier grade in Enum.GetValues(typeof(PopupStoreGradeTier)))
        {
            string key = grade == PopupStoreGradeTier.None ? "popupstore.grade.securedNone" : "popupstore.grade.secured";
            PandaEnglish.BindResolver(label, "popupstore.secured:" + grade, () => grade == PopupStoreGradeTier.None
                ? PandaEnglish.Text(key, "\uD655\uBCF4 \uC5C6\uC74C")
                : PandaEnglish.Format(key, "\uD655\uBCF4 {0}\uC0C1\uC790", grade));
            Measure(label, key, size, report);
        }
    }

    static void MeasureRemainingFormats(List<EN02SerializedLayout> layouts, EN02SerializedLayout customer,
        EN02SerializedLayout stir, EN02SerializedLayout store, EN02SerializedLayout tutorial, EN02SerializedLayout visit,
        EN02SerializedLayout errorPopup, EN02SerializedLayout toast, List<Entry> entries, Vector2Int size, Report report,
        Camera camera, RenderTexture renderTarget, string outputDirectory)
    {
        Entry Source(string key) => entries.FirstOrDefault(e => e.key == key)
            ?? throw new InvalidOperationException("Missing canonical verification template: " + key);
        void Display(EN02SerializedLayout layout, long target, string key, params object[] args)
        {
            Activate(layouts, layout);
            var text = layout.Get<TMP_Text>(target); Show(text, layout.Root);
            PandaEnglish.Bind(text, "format:" + key, key, Source(key).korean, args);
            Measure(text, key, size, report);
        }

        // The real locked/undiscovered branch binds these exact four fields. No
        // ownership lookup or discovery callback is run by this presentation check.
        SelectCustomerPanel(customer, false);
        foreach (long target in new long[] { 1796706734, 1013217008, 676675745, 1193768009 })
            Display(customer, target, "customer.unknown");
        Activate(layouts, visit);
        var slot = visit.Get<UIOrderFoodSlot>(3514122908235697226);
        foreach (int required in new[] { 25, 50, 100, 200, 300, 400, 500 })
        {
            slot.EnableLockGroup(string.Empty, required);
            var label = visit.Get<TMP_Text>(3680160553339699251); Show(label, visit.Root);
            Measure(label, "customer.visits", size, report);
        }

        // Same display binding as DescriptionRoutine; never advance its coroutine,
        // tutorial, sound, success counter or recipe ownership state.
        Display(stir, 606604441, "minigame.stir.time", Utility.SetStringColor(ConstValue.DEFAULT_MINIGAME_FEVER_TIME.ToString(), ColorType.Negative));
        Display(stir, 606604441, "minigame.stir.instruction");
        foreach (int target in File.ReadAllLines("Assets/Resources/FoodData/FoodMiniGameDataList.csv").Skip(1)
            .Select(l => l.Split(',')).Where(c => c.Length > 2 && c[0].StartsWith("FOOD", StringComparison.Ordinal))
            .Select(c => Utility.StrToInt(c[2])).Distinct())
            Display(stir, 606604441, "minigame.stir.target", Utility.SetStringColor(target.ToString(), ColorType.Negative));

        Activate(layouts, errorPopup);
        var errorView = errorPopup.Objects.Values.OfType<UIPopup>().Single();
        errorView.SetLocalizedText(() => PandaEnglish.Text("customer.error.title", Source("customer.error.title").korean),
            () => PandaEnglish.Text("customer.error.noData", Source("customer.error.noData").korean));
        string errorController = FindScriptBlock(Popup, "Assets/Scripts/UI/PopupUI/UIPopup.cs");
        foreach (var field in new[] { new[] { "_titleText", "customer.error.title" }, new[] { "_descriptionText", "customer.error.noData" } })
        {
            var label = errorPopup.Get<TMP_Text>(EN02SerializedLayout.Ref(errorController, field[0]));
            Show(label, errorPopup.Root); Measure(label, field[1], size, report);
        }
        Activate(layouts, toast);
        var toastView = toast.Objects.Values.OfType<UITimeDisplay>().Single();
        toastView.SetLocalizedText(() => PandaEnglish.Text("floor3.comingSoon", Source("floor3.comingSoon").korean));
        var toastLabel = toast.Get<TMP_Text>(EN02SerializedLayout.Ref(FindScriptBlock(Toast, "Assets/Scripts/UI/UITimeDisplay.cs"), "_text"));
        Show(toastLabel, toast.Root); Measure(toastLabel, "floor3.comingSoon", size, report);

        Display(store, 200025, "popupstore.clock.ready");
        foreach (var time in new[] { new[] { 0, 0 }, new[] { 0, 42 }, new[] { 1, 30 } })
            Display(store, 200025, "popupstore.clock.time", time[0], time[1]);
        foreach (int score in new[] { 0, 140, 3900, 16940, 18260 }) Display(store, 200021, "popupstore.score", score);
        foreach (var count in new[] { new[] { 0, 200 }, new[] { 200, 200 } })
        {
            Display(store, 2200143, "popupstore.tickets", count[0], count[1]);
            Display(tutorial, 7439708505041253535, "popupstore.preview.tickets", count[0], count[1]);
        }
        Display(tutorial, 7439708505041253535, "popupstore.preview.tickets", "—", "—");
        if (size.x == 1024 && size.y == 768)
        {
            // Conservative current-configuration cadence envelope, not an exact achievable maximum or account-state transition.
            // Use only the real saved HUD and the production template bindings.
            Display(store, 200021, "popupstore.score", 18260);
            Display(store, 2200143, "popupstore.tickets", 200, 200);
            Display(store, 200025, "popupstore.clock.time", 0, 42);
            Display(store, 2300513, "popupstore.goal.score", PopupStoreGradeTier.SSS, 3900);
            var overlays = new[] { store.Get<GameObject>(1500010), store.Get<GameObject>(2200010), store.Get<GameObject>(2000010) };
            var active = overlays.Select(o => o.activeSelf).ToArray();
            var next = store.Get<TMP_Text>(5866809772339796279); bool nextEnabled = next.enabled;
            try
            {
                foreach (var overlay in overlays) overlay.SetActive(false);
                next.enabled = false; // Current account mode uses the authored phase-goal label.
                Capture(camera, renderTarget, Path.Combine(outputDirectory, "popupstore-hud-format-fixture-1024x768.png"), report);
            }
            finally
            {
                for (int i = 0; i < overlays.Length; i++) overlays[i].SetActive(active[i]);
                next.enabled = nextEnabled;
            }
        }
        foreach (var entry in new[] { new { id = 2000033L, key = "popupstore.exit.title" }, new { id = 2000043L, key = "popupstore.exit.body" },
            new { id = 2000063L, key = "popupstore.exit.continue" }, new { id = 2000083L, key = "popupstore.exit.abandon" } })
            Display(store, entry.id, entry.key);
        var grades = new[] { PopupStoreGradeTier.C, PopupStoreGradeTier.B, PopupStoreGradeTier.A, PopupStoreGradeTier.S, PopupStoreGradeTier.SS, PopupStoreGradeTier.SSS };
        int stage = 0;
        foreach (Match match in Regex.Matches(File.ReadAllText("Assets/Resources/UI/PopupStore/Account/PopupStoreAccountPhaseConfiguration.asset"), @"TargetScore: (\d+)"))
            Display(store, 2300513, "popupstore.goal.score", grades[stage++], int.Parse(match.Groups[1].Value));
        foreach (string key in new[] { "popupstore.phase.ready", "popupstore.phase.check", "popupstore.phase.clearing", "popupstore.result.gameOver" })
            Display(store, 2300513, key);
        foreach (var grade in grades) Display(store, 2300513, "popupstore.phase.passed", grade);
        foreach (int countdown in new[] { 3, 2, 1 }) Display(store, 2300513, "popupstore.phase.nextCountdown", countdown);

        Display(store, 1500033, "popupstore.result.gameOver");
        Display(store, 1500083, "popupstore.result.claim");
        // Replay only the serialized text-geometry assignments made by the actual
        // account summary/abandoned presenters, without invoking result/reward logic.
        var sourceResult = AssetDatabase.LoadAssetAtPath<GameObject>(PopupStore).GetComponent<PopupStoreResultPanel>();
        using (var data = new SerializedObject(sourceResult))
        {
            var score = store.Get<TMP_Text>(1500043);
            var title = store.Get<TMP_Text>(1500033);
            var scoreSize = score.rectTransform.sizeDelta; var scorePosition = score.rectTransform.anchoredPosition;
            var titleSize = title.rectTransform.sizeDelta; var titlePosition = title.rectTransform.anchoredPosition;
            var scoreStyle = new PopupStorePreviewTextStyle(score); var titleStyle = new PopupStorePreviewTextStyle(title);
            try
            {
            score.rectTransform.sizeDelta = data.FindProperty("_phaseSummaryScoreSize").vector2Value;
            score.rectTransform.anchoredPosition = data.FindProperty("_phaseSummaryScorePosition").vector2Value;
            PopupStorePreviewTextStyle.Apply(score, data.FindProperty("_phaseSummaryScoreFontSize").floatValue,
                data.FindProperty("_phaseSummaryMinimumScoreFontSize").floatValue);
            foreach (int value in new[] { 0, 140, 3900, 16940, 18260 }) Display(store, 1500043, "popupstore.result.recordScore", value);
            title.rectTransform.sizeDelta = data.FindProperty("_abandonedTitleSize").vector2Value;
            title.rectTransform.anchoredPosition = data.FindProperty("_abandonedTitlePosition").vector2Value;
            float font = data.FindProperty("_abandonedTitleFontSize").floatValue;
            PopupStorePreviewTextStyle.Apply(title, font, font);
            Display(store, 1500033, "popupstore.result.abandoned");
            Display(store, 1500083, "popupstore.result.leave");
            }
            finally
            {
                score.rectTransform.sizeDelta = scoreSize; score.rectTransform.anchoredPosition = scorePosition;
                title.rectTransform.sizeDelta = titleSize; title.rectTransform.anchoredPosition = titlePosition;
                scoreStyle.Restore(); titleStyle.Restore();
            }
        }
    }

    static void Show(TMP_Text label, GameObject boundary)
    {
        if (!label) throw new InvalidOperationException("An authored target TMP was not hydrated.");
        for (Transform t = label.transform; t != null && t.IsChildOf(boundary.transform); t = t.parent)
        { t.gameObject.SetActive(true); if (t.localScale == Vector3.zero) t.localScale = Vector3.one; }
        label.maxVisibleCharacters = int.MaxValue;
        Canvas.ForceUpdateCanvases();
    }
    static void RegisterTargets(EN02SerializedLayout layout, string asset)
    {
        foreach (var pair in layout.Objects) if (pair.Value is TMP_Text text) TargetLocations[text.GetInstanceID()] = asset + "#" + pair.Key;
    }
    static string Csv(string value) => "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";
    static void Measure(TMP_Text label, string key, Vector2Int size, Report report, bool actualProductionConnection = true)
    {
        Canvas.ForceUpdateCanvases(); label.ForceMeshUpdate(true, true); report.measuredLabels++;
        report.smallestObservedFont = Mathf.Min(report.smallestObservedFont, label.fontSize);
        string reason = "";
        var binding = label.GetComponent<PandaLocalizedLabel>();
        var resolver = label.GetComponent<PandaEnglishResolver>();
        bool resolverOwns = resolver && resolver.IsBound;
        if (PandaLocale.GetText(key, string.Empty).Status == PandaLocale.TranslationStatus.MissingTranslation)
        { report.missingEnglish++; reason += "Missing translation; "; }
        string visible = PandaLocalizedLabel.VisibleCharacters(label.text);
        if (Regex.IsMatch(visible, "[가-힣]")) { report.koreanFallback++; reason += "Korean fallback; "; }
        if (label.font && !label.font.HasCharacters(visible, out uint[] _, true, true))
        { report.missingGlyph++; reason += "Missing glyph; "; }
        float width = label.rectTransform.rect.width - label.margin.x - label.margin.z;
        float height = label.rectTransform.rect.height - label.margin.y - label.margin.w;
        Bounds ink = EN02SerializedLayout.VisibleGlyphBounds(label);
        Rect area = label.rectTransform.rect;
        Vector2 preferred = new Vector2(ink.size.x, ink.size.y);
        bool outsideInk = ink.min.x < area.xMin + label.margin.x - 1 || ink.max.x > area.xMax - label.margin.z + 1
            || ink.min.y < area.yMin + label.margin.w - 1 || ink.max.y > area.yMax - label.margin.y + 1;
        if (label.isTextOverflowing && !outsideInk && label.overflowMode == TextOverflowModes.Overflow) report.typographicOverflowOnly++;
        if (outsideInk || (label.isTextOverflowing && label.overflowMode != TextOverflowModes.Overflow))
        { report.overflow++; reason += "Outside authored text area; "; }
        if (label.overflowMode == TextOverflowModes.Truncate || label.overflowMode == TextOverflowModes.Ellipsis)
        { report.clipping++; reason += "Truncate/ellipsis; "; }
        if (label.enableAutoSizing && label.fontSize < label.fontSizeMin - .1f)
        { report.belowMinimum++; reason += "Below authored minimum; "; }
        string target = TargetLocations.TryGetValue(label.GetInstanceID(), out string authoredTarget) ? authoredTarget : "unresolved:" + label.name;
        string modelId = resolverOwns ? resolver.DataIdentifier : binding && binding.enabled ? binding.DataIdentifier : key;
        var connection = report.bindings.FirstOrDefault(b => b.target == target && b.key == key && b.modelId == modelId);
        if (connection == null)
        {
            connection = new Binding { target = target, modelId = modelId, key = key, actualProductionConnection = actualProductionConnection,
                coverageType = actualProductionConnection ? "production target/model/key" : "additional layout stress measurement",
                smallestFont = label.fontSize, layoutStatus = reason.Length == 0 ? "pass" : reason };
            report.bindings.Add(connection);
        }
        else
        {
            connection.smallestFont = Mathf.Min(connection.smallestFont, label.fontSize);
            if (reason.Length > 0) connection.layoutStatus = reason;
        }
        string resolution = size.x + "x" + size.y;
        if (!connection.measuredAt.Contains(resolution)) connection.measuredAt.Add(resolution);
        if (reason.Length > 0) report.problems.Add(new Problem { key = key, location = label.name, text = label.text, reason = reason,
            width = size.x, height = size.y, fontSize = label.fontSize, minimum = label.fontSizeMin, maximum = label.fontSizeMax,
            lines = label.textInfo.lineCount, area = label.rectTransform.rect.size, preferred = preferred });
    }
    static List<Row> ReadRows()
    {
        var result = new List<Row>();
        foreach (string name in new[] { "NormalCustomerData", "SpecialCustomerData", "GatecrasherCustomerData" })
            foreach (string line in File.ReadAllLines("Assets/Resources/CustomerData/CSVData/" + name + ".csv").Skip(1))
            {
                string[] c = Utility.SplitCsvLine(line);
                if (c.Length < 4 || !Regex.IsMatch(c[0].Trim(), @"^CUSTOMER\d+$")) continue;
                CustomerTendencyType? tendency = name == "NormalCustomerData" ? (CustomerTendencyType?)typeof(CustomerDataManager)
                    .GetMethod("GetTendencyType", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(null, new object[] { c[7].Trim() }) : null;
                CustomerData effectModel = null;
                if (name == "SpecialCustomerData")
                    effectModel = new SpecialCustomerData(null, null, null, c[0].Trim(), c[1].Trim(), c[3].Trim(), Utility.StrToFloat(c[4].Trim()), Utility.StrToInt(c[6].Trim()), c[5].Trim(), c[8].Trim(), Utility.StrToInt(c[10].Trim()), Utility.StrToInt(c[11].Trim()), Utility.StrToInt(c[12].Trim()), Utility.StrToFloat(c[9].Trim()));
                else if (name == "GatecrasherCustomerData")
                    effectModel = c[2].Trim() == "\uC9C4\uC0C11"
                        ? new GatecrasherCustomer1Data(null, null, c[0].Trim(), c[1].Trim(), c[3].Trim(), Utility.StrToFloat(c[4].Trim()), Utility.StrToInt(c[6].Trim()), c[5].Trim(), c[8].Trim(), Utility.StrToInt(c[10].Trim()), Utility.StrToInt(c[11].Trim()), Utility.StrToFloat(c[9].Trim()), null, null)
                        : new GatecrasherCustomer2Data(null, null, c[0].Trim(), c[1].Trim(), c[3].Trim(), Utility.StrToFloat(c[4].Trim()), Utility.StrToInt(c[6].Trim()), c[5].Trim(), c[8].Trim(), Utility.StrToInt(c[10].Trim()), Utility.StrToInt(c[11].Trim()), Utility.StrToFloat(c[9].Trim()), null);
                result.Add(new Row { kind = "customer", id = c[0].Trim(), name = c[1].Trim(), description = c[3].Trim().Replace("\\n", "\n"), tendency = tendency, effectModel = effectModel });
            }
        var skinSprites = new HashSet<string>(Resources.LoadAll<Sprite>("CustomerData/Sprites/NormalCustomer/Skin").Select(s => s.name.Trim()));
        foreach (string line in File.ReadAllLines("Assets/Resources/CustomerData/CSVData/Skin/CustomerSkinDataList.csv").Skip(1))
        {
            string[] c = line.Split(',');
            if (Utility.IsCsvDataEndRow(c)) break;
            if (c.Length < 13 || !Regex.IsMatch(c[0].Trim(), @"^SKIN_CUSTOMER\d+$")) continue;
            string id = c[0].Trim();
            // Use the production loader's actual sprite eligibility, including any historical rows with a sprite.
            if (!skinSprites.Contains(id)) continue;
            // The production map is an instance field. Read its literal map rather
            // than create a live manager with Awake/UserInfo subscriptions.
            var mapSource = File.ReadAllText("Assets/Scripts/Manager/SkinDataManager.cs");
            Match mappedUpgrade = Regex.Matches(mapSource, @"\{\s*""([^""]+)"",\s*SkinCustomerUpgradeType\.(\w+)\s*\}")
                .Cast<Match>().FirstOrDefault(m => m.Groups[1].Value == c[10].Trim());
            var upgradeType = mappedUpgrade == null ? SkinCustomerUpgradeType.None : (SkinCustomerUpgradeType)Enum.Parse(typeof(SkinCustomerUpgradeType), mappedUpgrade.Groups[2].Value);
            var model = ScriptableObject.CreateInstance<CustomerSkinData>();
            model.hideFlags = HideFlags.HideAndDontSave;
            SetFixtureField(model, "_id", id); SetFixtureField(model, "_name", c[1].Trim()); SetFixtureField(model, "_description", c[2].Trim());
            SetFixtureField(model, "_addScore", Utility.StrToInt(c[4].Trim())); SetFixtureField(model, "_addTipPerMinute", Utility.StrToInt(c[5].Trim()));
            SetFixtureField(model, "_buyPrice", Utility.StrToInt(c[9].Trim())); SetFixtureField(model, "_upgradeType", upgradeType);
            SetFixtureField(model, "_upgradeValue", Utility.StrToFloat(c[11].Trim())); SetFixtureField(model, "_equipId", c[12].Trim());
            result.Add(new Row { kind = "customerskin", id = id, name = c[1].Trim(), description = c[2].Trim().Replace("\\n", "\n"),
                equipId = c[12].Trim(), tendency = result.FirstOrDefault(r => r.kind == "customer" && r.id == c[12].Trim())?.tendency, skin = model });
        }
        return result;
    }
    static void SetFixtureField(object target, string name, object value)
    {
        for (var type = target.GetType(); type != null; type = type.BaseType)
        {
            var field = type.GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly);
            if (field == null) continue;
            field.SetValue(target, value);
            return;
        }
        throw new InvalidOperationException("Missing fixture field: " + name);
    }

    static List<Entry> ReadEntries()
    {
        var entries = new List<Entry>();
        // Persisted verification provenance contains canonical Korean and IDs only.
        // English is always resolved from the production runtime catalog.
        const string input = "Assets/Editor/PandaRestaurant/Localization/EN02VerificationInputs.json";
        JToken source = JObject.Parse(File.ReadAllText(input))["templates"];
        foreach (var item in source)
        {
            string key = (string)item["key"], korean = (string)item["korean"];
            if (!(key.StartsWith("customer.", StringComparison.Ordinal) || key.StartsWith("tutorial.", StringComparison.Ordinal)
                || key.StartsWith("minigame.", StringComparison.Ordinal) || key == "floor3.comingSoon"
                || key.StartsWith("popupstore.", StringComparison.Ordinal) || key.StartsWith("source.popupstore.", StringComparison.Ordinal))) continue;
            object[] args = Array.Empty<object>();
            int count = Regex.Matches(korean, @"(?<!\{)\{(\d+)(?:[^}]*)\}").Cast<Match>().Select(m => int.Parse(m.Groups[1].Value) + 1).DefaultIfEmpty(0).Max();
            if (count > 0)
            {
                args = Enumerable.Range(0, count).Select(i => (object)999999).ToArray();
                if (key.StartsWith("tutorial.", StringComparison.Ordinal)) args[0] = Utility.ColorToHex(Utility.GetColor(ColorType.Positive));
                if (key.StartsWith("popupstore.error.", StringComparison.Ordinal)) args[0] = "InvalidOperationException";
            }
            entries.Add(new Entry { key = key, korean = korean, args = args });
        }
        return entries;
    }
    static Dictionary<long, string> Blocks(string path)
        => Regex.Split(File.ReadAllText(path), @"(?m)(?=^--- !u!)").Where(b => Regex.IsMatch(b, @"^--- !u!\d+ &\d+"))
            .ToDictionary(b => long.Parse(Regex.Match(b, @"^--- !u!\d+ &(\d+)").Groups[1].Value), b => b);
    static long RootRect(string path) => Blocks(path).First(p => p.Value.StartsWith("--- !u!224") && EN02SerializedLayout.Ref(p.Value, "m_Father") == 0).Key;
    static string FindScriptBlock(string path, string script)
    {
        string guid = AssetDatabase.AssetPathToGUID(script);
        return Blocks(path).Values.First(b => b.Contains("m_Script: {fileID: 11500000, guid: " + guid));
    }
    static void Capture(Camera camera, RenderTexture target, string path, Report report)
    {
        Canvas.ForceUpdateCanvases(); camera.Render(); var previous = RenderTexture.active; RenderTexture.active = target;
        var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        try { image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); image.Apply(); File.WriteAllBytes(path, image.EncodeToPNG()); report.captures.Add(Path.GetFullPath(path)); }
        finally { RenderTexture.active = previous; UnityEngine.Object.DestroyImmediate(image); }
    }
}
#endif
