#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Small Edit Mode host for the production localization components and attendance prefab.
/// All mutable fonts, preferences, objects and render targets belong to this disposable host.
/// It never initializes the settings/attendance screen or changes the user's scene setup.
/// </summary>
public sealed class PandaLocalizationPreviewWindow : EditorWindow
{
    [Serializable] public sealed class Check
    {
        public string name, detail;
        public bool success;
    }

    [Serializable] public sealed class OverflowObservation
    {
        public string language, label, text, font, glyphStatus, translationStatus;
        public int width, height, missingGlyphCount;
        public float fontSize;
        public bool overflow, usedGlyphFallback, localizedLabel;
    }

    [Serializable] public sealed class VerificationReport
    {
        public Check[] checks = Array.Empty<Check>();
        public string[] capturePaths = Array.Empty<string>();
        public OverflowObservation[] overflowObservations = Array.Empty<OverflowObservation>();
        public bool success;
        public string limitation = "Edit Mode: isolated feature presentation and actual attendance slot prefab. Normal day/reward values come from AttendanceREWARD.csv. The separately named large-values capture is synthetic stress data. Captures and TMP measurements require visual review. Actual game navigation, app restart, Android, account/SDK/ads/purchases/rewards were not run.";
    }

    PreviewSession preview;
    string message = "Memory-only language selection. Close this window or press Escape to stop.";
    double nextRepaint;

    [MenuItem("Tools/Panda Restaurant/Localization/01A Preview")]
    public static PandaLocalizationPreviewWindow Open()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("The localization preview requires Edit Mode.");
        var window = GetWindow<PandaLocalizationPreviewWindow>("L10N-01A Preview");
        window.minSize = new Vector2(880, 560);
        try
        {
            if (window.preview == null) window.preview = new PreviewSession();
            window.Show();
            return window;
        }
        catch { window.Close(); throw; }
    }

    void OnEnable()
    {
        EditorApplication.update += Tick;
        AssemblyReloadEvents.beforeAssemblyReload += DisposePreview;
        EditorApplication.playModeStateChanged += OnPlayState;
    }

    void OnDisable()
    {
        EditorApplication.update -= Tick;
        AssemblyReloadEvents.beforeAssemblyReload -= DisposePreview;
        EditorApplication.playModeStateChanged -= OnPlayState;
        DisposePreview();
    }

    void OnPlayState(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode) Close();
    }

    void Tick()
    {
        if (EditorApplication.timeSinceStartup < nextRepaint) return;
        nextRepaint = EditorApplication.timeSinceStartup + .1;
        Repaint();
    }

    void DisposePreview() { preview?.Dispose(); preview = null; }

    void OnGUI()
    {
        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
        { Event.current.Use(); Close(); return; }
        if (preview == null)
        {
            EditorGUILayout.HelpBox("Open Tools > Panda Restaurant > Localization > 01A Preview after the feature assets have been authored.", MessageType.Info);
            return;
        }
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            if (GUILayout.Button("Language list", EditorStyles.toolbarButton)) preview.OpenPickerByButton();
            if (GUILayout.Button("Day 1", EditorStyles.toolbarButton)) preview.SetDay(1);
            if (GUILayout.Button("Day 15", EditorStyles.toolbarButton)) preview.SetDay(15);
            if (GUILayout.Button("Perfect", EditorStyles.toolbarButton)) preview.SetPerfect();
            if (GUILayout.Button("1920 x 1080", EditorStyles.toolbarButton)) preview.SetResolution(1920, 1080);
            if (GUILayout.Button("1280 x 720", EditorStyles.toolbarButton)) preview.SetResolution(1280, 720);
            GUILayout.FlexibleSpace();
            GUILayout.Label("Preview: " + PandaLocale.Current, EditorStyles.miniLabel);
        }
        EditorGUILayout.HelpBox(message, MessageType.Info);
        Rect imageRect = GUILayoutUtility.GetAspectRect(16f / 9f, GUILayout.ExpandWidth(true));
        if (Event.current.type == EventType.Repaint)
        {
            preview.Render();
            GUI.DrawTexture(imageRect, preview.Target, ScaleMode.StretchToFill, false);
        }
        preview.RouteClick(imageRect, Event.current);
    }

    /// <summary>Runs the same production display paths without a Test Runner or Play transition.</summary>
    public static VerificationReport RunVerification(string outputDirectory)
    {
        var checks = new List<Check>();
        var captures = new List<string>();
        var observations = new List<OverflowObservation>();
        var before = CaptureSceneSetup();
        var report = new VerificationReport();
        PreviewSession session = null;
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Verification requires Edit Mode.");
            if (HasOpenPreviewWindow())
                throw new InvalidOperationException("Close the existing L10N-01A preview before running isolated verification.");
            Directory.CreateDirectory(Path.GetFullPath(outputDirectory));
            session = new PreviewSession();
            var view = session;
            Add(checks, "Actual attendance prefab has an explicit localized-label reference",
                view.AttendanceLabel != null && view.AttendanceLabel.GetComponent<TMP_Text>() == view.DayText,
                "Loaded the original UIAttendance Slot prefab; no screen Init/Show or reward method was called.");

            string initialLanguage = PandaLocale.Current;
            int eventBefore = view.LocaleNotifications;
            view.OpenPickerByButton();
            Add(checks, "Language entry opens the picker without legacy NextLanguage",
                view.Selector.IsOpen && PandaLocale.Current == initialLanguage && view.LocaleNotifications == eventBefore,
                "Invoked the production entry Button with the legacy cycle binding attached, then disabled by PandaLanguageSelector.Bind.");
            VerifyNativeOptions(view, checks);

            int otherBefore = view.OtherEntryClicks;
            int changedBefore = view.LocaleNotifications;
            view.SelectByButton("ja");
            Add(checks, "Direct selection updates and closes the actual picker",
                PandaLocale.Current == "ja" && !view.Selector.IsOpen && view.LocaleNotifications == changedBefore + 1,
                "Invoked the Japanese option Button in the production picker.");
            Add(checks, "Active fixed labels update immediately",
                view.TitleText.text == PandaLocale.Text("settings.title", "설정") &&
                view.LanguageText.text == PandaLocale.Text("settings.language", "언어") &&
                view.CurrentText.text == PandaLocale.Text("language.current", "한국어"),
                view.TitleText.text + " / " + view.LanguageText.text + " / " + view.CurrentText.text);

            for (int index = 0; index < 3; index++)
            {
                view.Selector.Refresh();
                view.OpenPickerByButton();
                view.Picker.Refresh();
                view.ClosePickerByButton();
            }
            Add(checks, "Repeated open/close preserves unrelated entry listeners",
                view.OtherEntryClicks == otherBefore + 3 && !view.Selector.IsOpen,
                "Only owned callbacks are managed; an independent entry Button listener remained active.");
            view.OpenPickerByButton();
            changedBefore = view.LocaleNotifications;
            int savesBefore = view.Preferences.SaveCount;
            view.SelectByButton("ja");
            Add(checks, "Reselecting the current language has no duplicate event or save",
                view.LocaleNotifications == changedBefore && view.Preferences.SaveCount == savesBefore,
                "Same-language selection closed the picker without emitting Changed or rewriting the memory preference.");

            string hiddenBefore = view.TitleText.text;
            SetLabelEnabled(view.TitleLabel, false);
            PandaLocale.SetLanguage("en", false);
            bool didNotChangeWhileHidden = view.TitleText.text == hiddenBefore;
            SetLabelEnabled(view.TitleLabel, true);
            Add(checks, "Inactive label reapplies the current language on re-entry",
                didNotChangeWhileHidden && view.TitleText.text == PandaLocale.Text("settings.title", "설정"),
                "Invoked only the feature label's actual OnDisable/OnEnable methods in Edit Mode; no screen initialization.");

            PandaLocale.SetLanguage("ko", false);
            view.SetDay(1);
            view.SetDay(15);
            var expectedData = view.CurrentAttendanceData;
            TMP_FontAsset koreanFont = view.DayText.font;
            Material koreanMaterial = view.DayText.fontSharedMaterial;
            bool sequencePassed = true;
            foreach (string language in new[] { "ko", "en", "ja", "zh-Hans", "zh-Hant", "ko" })
            {
                view.OpenPickerByButton();
                view.SelectByButton(language);
                bool dataIntact = ReferenceEquals(expectedData, ReadField<AttendanceData>(view.Attendance, "_data"));
                bool expectedText = view.DayText.text == PandaLocale.Format("attendance.day", "{0}일", 15);
                bool currentBinding = view.AttendanceLabel != null && view.AttendanceLabel.DataIdentifier == "attendance.day:15";
                bool glyphs = view.AttendanceLabel != null && view.AttendanceLabel.GlyphStatus == PandaLocalizedLabel.GlyphCheckStatus.Complete
                    && !view.AttendanceLabel.UsedGlyphFallback;
                sequencePassed &= dataIntact && expectedText && currentBinding && glyphs && PandaLocale.Current == language;
            }
            Add(checks, "Actual reused slot A day 1 to B day 15 survives all five languages and Korean return",
                sequencePassed, "SetData was called with two different AttendanceData references; locale changes preserved B's data reference, day identity, argument and complete glyph status.");
            Add(checks, "Korean return restores the original preview font and material",
                view.DayText.font == koreanFont && view.DayText.fontSharedMaterial == koreanMaterial,
                "Compared object identity with the Korean font/material captured before the full language sequence.");

            view.SetPerfect();
            PandaLocale.SetLanguage("en", false);
            bool perfect = view.DayText.text == PandaLocale.Text("attendance.perfect", "개근상") &&
                view.AttendanceLabel.DataIdentifier == "attendance.perfect";
            view.SetDay(15);
            PandaLocale.SetLanguage("zh-Hant", false);
            Add(checks, "Special reward label to normal day replaces previous binding and arguments",
                perfect && view.DayText.text == PandaLocale.Format("attendance.day", "{0}일", 15)
                    && view.AttendanceLabel.DataIdentifier == "attendance.day:15",
                "Used the actual SetDataToSpecial and SetData display methods; ReceiveItem was never invoked.");
            Add(checks, "Preview preference writes stay in the memory store",
                view.Preferences.SaveCount > 0 && view.Preferences.GetString(PandaLocale.PreferenceKey, "") != "",
                "BeginPreview received MemoryPreferenceStore; no PlayerPrefs mutation or account save was used.");

            foreach (string language in new[] { "ko", "en", "ja", "zh-Hans", "zh-Hant" })
            {
                view.SetDay(15);
                view.OpenPickerByButton();
                view.SelectByButton(language);
                view.OpenPickerByButton();
                Add(checks, "Reopened picker marks the current language: " + language,
                    view.Picker.Options.All(option => option.selected == null || option.selected.activeSelf == (option.code == language)),
                    "The same picker instance is reopened; selection indicator is read from current locale.");
                foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720) })
                {
                    view.SetResolution(size.x, size.y);
                    string path = Path.Combine(outputDirectory, "01A-" + language + "-" + size.x + "x" + size.y + "-picker.png");
                    view.Capture(path);
                    captures.Add(Path.GetFullPath(path));
                    observations.AddRange(view.Observe(language));
                }
                view.ClosePickerByButton();
            }
            int configuredDays = Resources.Load<TextAsset>("Attendance/AttendanceREWARD").text.Split('\n').Skip(1).Count(row => !string.IsNullOrWhiteSpace(row));
            bool configuredAttendancePassed = true;
            foreach (string language in new[] { "ko", "en" })
            {
                PandaLocale.SetLanguage(language, false);
                foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720), new Vector2Int(1024, 768) })
                {
                    view.SetResolution(size.x, size.y);
                    for (int day = 1; day <= configuredDays; day++)
                    {
                        view.SetDay(day);
                        configuredAttendancePassed &= view.AttendanceLabel.DataIdentifier == "attendance.day:" + day
                            && ReferenceEquals(view.CurrentAttendanceData, ReadField<AttendanceData>(view.Attendance, "_data"));
                        observations.AddRange(view.Observe(language));
                    }
                }
            }
            Add(checks, "All configured attendance days use the actual reward data and three supported viewports",
                configuredAttendancePassed && configuredDays > 0, configuredDays + " configured reward rows; ko/en; 1920x1080, 1280x720, 1024x768. SetData only; no reward or save action.");
            PandaLocale.SetLanguage("en", false);
            view.SetPerfect();
            view.SetResolution(1280, 720);
            string perfectPath = Path.Combine(outputDirectory, "01A-en-1280x720-perfect.png");
            view.Capture(perfectPath); captures.Add(Path.GetFullPath(perfectPath));
            observations.AddRange(view.Observe("en"));
            view.SetSyntheticDay(123456789, int.MaxValue);
            string largePath = Path.Combine(outputDirectory, "01A-en-1280x720-large-values.png");
            view.Capture(largePath); captures.Add(Path.GetFullPath(largePath));
            observations.AddRange(view.Observe("en"));

            Add(checks, "Rendered selected normal/native labels have complete glyphs",
                observations.All(item => item.missingGlyphCount == 0 && !item.usedGlyphFallback),
                "Measurements include visible characters only; rich-text markup is excluded by the production helper. Capture existence is not visual approval.");
            Add(checks, "Rendered production labels distinguish registered translations from Korean fallback",
                observations.All(item => !item.localizedLabel || item.translationStatus == (item.language == "ko" ? "KoreanSource" : "Translated")),
                "Every visible PandaLocalizedLabel must report KoreanSource in ko and Translated in the other four languages; native option names and numeric rewards have separate direct display status.");
            Add(checks, "Rendered normal and extreme selected labels stay within their TMP bounds",
                observations.All(item => !item.overflow),
                "TMP isTextOverflowing at both requested resolutions, including the English perfect label and separately captured synthetic extreme day/count. See per-label observations for any failure.");
        }
        catch (Exception exception)
        {
            Add(checks, "Preview verification completed without exception", false, exception.ToString());
        }
        finally
        {
            try { session?.Dispose(); }
            catch (Exception exception) { Add(checks, "Disposable preview cleanup", false, exception.ToString()); }
            Add(checks, "User scene setup and dirty flags are unchanged", before == CaptureSceneSetup(),
                "Compared normal scene handles, paths, active scene and dirty flags before/after; no scene was saved, discarded or replaced.");
        }
        report.checks = checks.ToArray();
        report.capturePaths = captures.ToArray();
        report.overflowObservations = observations.ToArray();
        report.success = checks.Count > 0 && checks.All(item => item.success);
        return report;
    }

    /// <summary>Supplies only disposable font assets to the production core checks.</summary>
    public static List<PandaLocalizationCoreChecks.CheckResult> RunCoreChecks()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Core verification requires Edit Mode.");
        if (HasOpenPreviewWindow())
            throw new InvalidOperationException("Close the existing L10N-01A preview before running isolated verification.");
        string before = CaptureSceneSetup();
        List<PandaLocalizationCoreChecks.CheckResult> checks;
        using (var session = new PreviewSession())
            checks = PandaLocalizationCoreChecks.Run(session.FontForCore);
        checks.Add(new PandaLocalizationCoreChecks.CheckResult {
            name = "core_check_host_preserved_user_scene_setup_and_dirty_flags",
            success = before == CaptureSceneSetup(),
            detail = "Core tests received temporary source-derived fonts; the host closed its PreviewScene without saving, replacing or discarding user scenes."
        });
        return checks;
    }

    static bool HasOpenPreviewWindow() => Resources.FindObjectsOfTypeAll<PandaLocalizationPreviewWindow>().Any(window => window.preview != null);
    static void Add(List<Check> checks, string name, bool success, string detail) => checks.Add(new Check { name = name, success = success, detail = detail });
    static string CaptureSceneSetup()
    {
        var result = new List<string> { "active:" + SceneManager.GetActiveScene().handle };
        for (int index = 0; index < SceneManager.sceneCount; index++)
        {
            Scene scene = SceneManager.GetSceneAt(index);
            result.Add(scene.handle + ":" + scene.path + ":" + scene.isLoaded + ":" + scene.isDirty);
        }
        return string.Join("|", result);
    }

    static T ReadField<T>(object owner, string name)
    {
        var field = owner.GetType().GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (field == null) throw new MissingFieldException(owner.GetType().FullName, name);
        return (T)field.GetValue(owner);
    }

    static void SetLabelEnabled(PandaLocalizedLabel label, bool enabled)
    {
        if (!enabled) InvokeFeatureLifecycle(label, "OnDisable");
        label.gameObject.SetActive(enabled);
        if (enabled) InvokeFeatureLifecycle(label, "OnEnable");
    }

    // Non-ExecuteInEditMode production components need explicit lifecycle invocation here.
    // Reflection calls the actual method without Unity's Play-only SendMessage gateway.
    static void InvokeFeatureLifecycle(Component target, string methodName)
    {
        if (!target) return;
        var method = target.GetType().GetMethod(methodName,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (method == null) throw new MissingMethodException(target.GetType().FullName, methodName);
        method.Invoke(target, null);
    }

    static void VerifyNativeOptions(PreviewSession view, List<Check> checks)
    {
        bool complete = view.Picker.Options.Length == PandaLocale.Languages.Count;
        foreach (var language in PandaLocale.Languages)
        {
            var option = view.Picker.Options.SingleOrDefault(item => item.code == language.Code);
            complete &= option != null && option.button != null && option.nativeName != null
                && option.nativeName.text == language.NativeName && option.nativeName.font != null
                && option.nativeName.font.HasCharacters(language.NativeName, out uint[] missing, true, false);
        }
        Add(checks, "All five native names use fonts with their actual visible glyphs in Korean mode", complete,
            "한국어 / English / 日本語 / 简体中文 / 繁體中文; each option keeps its own language font.");
    }

    sealed class PreviewSession : IDisposable
    {
        const string PickerPath = "Assets/Resources/UI/Localization/PandaLanguagePicker.prefab";
        const string AttendancePath = "Assets/Prefabs/UI/UIAttendance/UIAttendance Slot.prefab";
        readonly Dictionary<TMP_FontAsset, TMP_FontAsset> fontClones = new Dictionary<TMP_FontAsset, TMP_FontAsset>();
        readonly Dictionary<string, TMP_FontAsset> languageFonts = new Dictionary<string, TMP_FontAsset>(StringComparer.Ordinal);
        readonly List<TMP_FontAsset> ownedFonts = new List<TMP_FontAsset>();
        readonly IDisposable localeScope;
        readonly Scene scene;
        readonly GameObject root, staging;
        readonly Camera camera;
        readonly Canvas canvas;
        readonly Button entry;
        bool disposed;
        public readonly PandaLocale.MemoryPreferenceStore Preferences = new PandaLocale.MemoryPreferenceStore();
        public PandaLanguageSelector Selector { get; private set; }
        public PandaLanguagePicker Picker => Selector.Instance;
        public UIAttendanceSlot Attendance { get; private set; }
        public PandaLocalizedLabel AttendanceLabel { get; private set; }
        public TMP_Text DayText { get; private set; }
        public AttendanceData CurrentAttendanceData { get; private set; }
        public TMP_Text TitleText { get; private set; }
        public TMP_Text LanguageText { get; private set; }
        public TMP_Text CurrentText { get; private set; }
        public PandaLocalizedLabel TitleLabel { get; private set; }
        public RenderTexture Target { get; private set; }
        public int OtherEntryClicks { get; private set; }
        public int LocaleNotifications { get; private set; }

        public PreviewSession()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
            var pickerAsset = AssetDatabase.LoadAssetAtPath<PandaLanguagePicker>(PickerPath);
            var attendanceAsset = AssetDatabase.LoadAssetAtPath<UIAttendanceSlot>(AttendancePath);
            if (!pickerAsset || !attendanceAsset) throw new InvalidOperationException("Author/import the picker and attendance bindings before opening the preview.");
            scene = EditorSceneManager.NewPreviewScene();
            try
            {
                staging = NewObject("Inactive localization templates", null);
                staging.SetActive(false);
                TMP_FontAsset koreanSource = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Fonts/Dovemayo_gothic SDF.asset");
                languageFonts["ko"] = CloneFont(koreanSource, "한국어설정언어선택닫기개근상일0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz ,.:+-");
                languageFonts["en"] = languageFonts["ko"];
                LoadLanguageFont("ja", "NotoSansJP-Regular");
                LoadLanguageFont("zh-Hans", "NotoSansSC-Regular");
                LoadLanguageFont("zh-Hant", "NotoSansTC-Regular");
                localeScope = PandaLocale.BeginPreview("ko", Preferences, fontResolver: code => code == "en" ? null : languageFonts[code]);
                PandaLocale.Changed += CountNotification;

                root = NewObject("L10N-01A isolated feature presentation", null, typeof(RectTransform));
                root.SetActive(false);
                canvas = root.AddComponent<Canvas>();
                root.AddComponent<GraphicRaycaster>();
                var scaler = root.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = .5f;
                camera = NewObject("Preview camera", null, typeof(Camera)).GetComponent<Camera>();
                camera.enabled = false;
                camera.scene = scene;
                camera.orthographic = true;
                camera.orthographicSize = 540;
                camera.transform.position = new Vector3(0, 0, -100);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color32(72, 45, 35, 255);
                camera.cullingMask = 1 << 31;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 10;
                SetResolution(1920, 1080);

                var panel = NewRect("Settings feature panel", root.transform, new Vector2(-590, 140), new Vector2(520, 430));
                var panelImage = panel.gameObject.AddComponent<Image>(); panelImage.color = new Color32(246, 222, 180, 255);
                TitleText = NewText("Settings title", panel, "설정", new Vector2(0, 125), new Vector2(208.7509f, 59.9023f), 50);
                TitleLabel = BindLabel(TitleText, "settings.title");
                LanguageText = NewText("Language label", panel, "언어", new Vector2(0, 32), new Vector2(300, 50), 32);
                BindLabel(LanguageText, "settings.language");
                var buttonRect = NewRect("Language entry", panel, new Vector2(0, -67), new Vector2(154.435f, 54.75949f));
                buttonRect.gameObject.AddComponent<Image>().color = new Color32(255, 244, 220, 255);
                entry = buttonRect.gameObject.AddComponent<Button>();
                CurrentText = NewText("Current language", buttonRect, "한국어", Vector2.zero, new Vector2(154.435f, 54.75949f), 25);
                CurrentText.textWrappingMode = TextWrappingModes.NoWrap;
                var current = CurrentText.gameObject.AddComponent<PandaLocalizedLabel>();
                current.Bind(CurrentText, "language.current", entry);
                entry.onClick.AddListener(CountOtherEntry);

                var pickerTemplate = Object.Instantiate(pickerAsset, staging.transform, false);
                RewriteFonts(pickerTemplate.gameObject);
                foreach (var option in pickerTemplate.Options)
                    if (option != null && languageFonts.TryGetValue(option.code, out var optionFont)) option.fontOverride = optionFont;
                Selector = buttonRect.gameObject.AddComponent<PandaLanguageSelector>();
                Selector.Bind(entry, current, pickerTemplate, root.transform);

                Attendance = Object.Instantiate(attendanceAsset, staging.transform, false);
                RewriteFonts(Attendance.gameObject);
                Attendance.transform.SetParent(root.transform, false);
                var attendanceRect = (RectTransform)Attendance.transform;
                attendanceRect.anchorMin = attendanceRect.anchorMax = new Vector2(.5f, .5f);
                attendanceRect.anchoredPosition = new Vector2(670, 10);
                DayText = ReadField<TMP_Text>(Attendance, "_dayText");
                AttendanceLabel = ReadField<PandaLocalizedLabel>(Attendance, "_dayLocalizedLabel");
                if (!AttendanceLabel) throw new InvalidOperationException("Attendance prefab's _dayLocalizedLabel reference is missing.");
                root.SetActive(true);
                EnableLabels(root);
                SetDay(15);
                Render();
            }
            catch { Dispose(); throw; }
        }

        void CountNotification() { LocaleNotifications++; }
        void CountOtherEntry() { OtherEntryClicks++; }

        void LoadLanguageFont(string code, string stem)
        {
            var original = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Resources/Localization/Fonts/" + stem + " SDF.asset");
            if (!original) throw new InvalidOperationException("Generated TMP font is missing: " + stem);
            languageFonts[code] = CloneFont(original, CatalogCharacters(code));
        }

        TMP_FontAsset CloneFont(TMP_FontAsset original, string requested = null)
        {
            if (!original || !original.sourceFontFile) throw new InvalidOperationException("A scoped source font is unavailable for in-memory preview cloning.");
            if (fontClones.TryGetValue(original, out var existing)) return existing;
            var clone = TMP_FontAsset.CreateFontAsset(original.sourceFontFile, Mathf.Max(48, Mathf.RoundToInt(original.faceInfo.pointSize)), 6,
                GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            if (!clone) throw new InvalidOperationException("TMP could not create an in-memory font from " + original.name);
            clone.name = original.name + " [L10N preview memory]";
            clone.hideFlags = HideFlags.HideAndDontSave;
            clone.fallbackFontAssetTable = new List<TMP_FontAsset>();
            clone.material.hideFlags = HideFlags.HideAndDontSave;
            ownedFonts.Add(clone);
            fontClones.Add(original, clone);
            string characters = PandaLocalizedLabel.VisibleCharacters(requested ?? CatalogCharacters("ko"));
            clone.TryAddCharacters(characters, out string missing, false);
            if (!string.IsNullOrEmpty(missing)) throw new InvalidOperationException("In-memory preview font lacks requested source characters: " + original.name + " / " + missing);
            foreach (var atlas in clone.atlasTextures) if (atlas) atlas.hideFlags = HideFlags.HideAndDontSave;
            return clone;
        }

        [Serializable] sealed class Catalog { public Language[] languages; }
        [Serializable] sealed class Language { public string code; public Entry[] entries; }
        [Serializable] sealed class Entry { public string key, text; }
        static string CatalogCharacters(string code)
        {
            var raw = Resources.Load<TextAsset>("PandaLocale");
            var catalog = raw ? JsonUtility.FromJson<Catalog>(raw.text) : null;
            var language = catalog?.languages?.FirstOrDefault(item => item.code == code);
            string text = language?.entries == null ? "" : string.Concat(language.entries.Select(item => item?.text ?? ""));
            var info = PandaLocale.Languages.First(item => item.Code == code);
            string source = code == "ko" ? "한국어설정언어선택닫기개근상일" : "";
            return text + info.NativeName + source + "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz ,.:+-";
        }

        void RewriteFonts(GameObject owner)
        {
            foreach (var text in owner.GetComponentsInChildren<TMP_Text>(true))
            {
                TMP_FontAsset clone = ownedFonts.Contains(text.font) ? text.font : CloneFont(text.font);
                text.font = clone;
                text.fontSharedMaterial = clone.material;
            }
        }

        PandaLocalizedLabel BindLabel(TMP_Text target, string key)
        {
            var label = target.gameObject.AddComponent<PandaLocalizedLabel>();
            label.Bind(target, key);
            return label;
        }

        TMP_Text NewText(string name, Transform parent, string text, Vector2 position, Vector2 size, float fontSize)
        {
            var target = NewRect(name, parent, position, size).gameObject.AddComponent<TextMeshProUGUI>();
            target.font = languageFonts["ko"];
            target.fontSharedMaterial = target.font.material;
            target.text = text;
            target.fontSize = fontSize;
            target.enableAutoSizing = true;
            target.fontSizeMin = fontSize * .72f;
            target.fontSizeMax = fontSize;
            target.alignment = TextAlignmentOptions.Center;
            target.color = new Color32(84, 47, 29, 255);
            target.raycastTarget = false;
            return target;
        }

        GameObject NewObject(string name, Transform parent, params Type[] components)
        {
            var result = new GameObject(name, components) { hideFlags = HideFlags.HideAndDontSave, layer = 31 };
            SceneManager.MoveGameObjectToScene(result, scene);
            if (parent) result.transform.SetParent(parent, false);
            return result;
        }

        RectTransform NewRect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)NewObject(name, parent, typeof(RectTransform)).transform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        static void EnableLabels(GameObject owner)
        {
            foreach (var label in owner.GetComponentsInChildren<PandaLocalizedLabel>(true))
                if (label.gameObject.activeInHierarchy) InvokeFeatureLifecycle(label, "OnEnable");
        }

        static void DisableLabels(GameObject owner)
        {
            if (!owner) return;
            foreach (var label in owner.GetComponentsInChildren<PandaLocalizedLabel>(true))
                InvokeFeatureLifecycle(label, "OnDisable");
        }

        public void OpenPickerByButton()
        {
            entry.onClick.Invoke();
            if (!Picker) throw new InvalidOperationException("Production entry Button did not instantiate its picker.");
            EnableLabels(Picker.gameObject);
            Picker.Refresh();
        }

        public void SelectByButton(string code)
        {
            if (!Selector.IsOpen) OpenPickerByButton();
            var option = Picker.Options.Single(item => item.code == code);
            option.button.onClick.Invoke();
            if (!Selector.IsOpen) DisableLabels(Picker.gameObject);
        }

        public void ClosePickerByButton()
        {
            if (!Picker) return;
            Picker.CloseButton.onClick.Invoke();
            if (!Selector.IsOpen) DisableLabels(Picker.gameObject);
        }

        public void SetDay(int day)
        {
            CurrentAttendanceData = ReadConfiguredReward(day);
            Attendance.SetData(day, CurrentAttendanceData);
        }

        public void SetSyntheticDay(int day, int count)
        {
            CurrentAttendanceData = new AttendanceData(MoneyType.Gold, count);
            Attendance.SetData(day, CurrentAttendanceData);
        }

        public void SetPerfect()
        {
            CurrentAttendanceData = ReadConfiguredReward(7);
            Attendance.SetDataToSpecial(CurrentAttendanceData);
        }

        static AttendanceData ReadConfiguredReward(int day)
        {
            var raw = Resources.Load<TextAsset>("Attendance/AttendanceREWARD");
            if (!raw) throw new InvalidOperationException("The actual attendance reward CSV is missing.");
            string[] rows = raw.text.Split('\n').Skip(1).Where(row => !string.IsNullOrWhiteSpace(row)).ToArray();
            if (day < 1 || day > rows.Length) throw new ArgumentOutOfRangeException(nameof(day));
            string[] fields = rows[day - 1].Trim().Split(',');
            if (fields.Length < 3) throw new InvalidOperationException("Invalid configured attendance reward row: " + day);
            string type = fields[1].Trim();
            MoneyType money = type == "코인" || type == "Gold" ? MoneyType.Gold
                : type == "다이아" || type == "Dia" ? MoneyType.Dia
                : throw new InvalidOperationException("Unknown configured attendance money type: " + type);
            return new AttendanceData(money, int.Parse(fields[2].Trim(), System.Globalization.CultureInfo.InvariantCulture));
        }

        public TMP_FontAsset FontForCore(string code) => languageFonts.TryGetValue(code, out var font) ? font : null;

        public void SetResolution(int width, int height)
        {
            if (!Target)
            {
                Target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { hideFlags = HideFlags.HideAndDontSave };
                Target.Create();
            }
            else if (Target.width != width || Target.height != height)
            { Target.Release(); Target.width = width; Target.height = height; Target.Create(); }
            if (camera) camera.targetTexture = Target;
        }

        public void Render()
        {
            foreach (var node in root.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 31;
            Canvas.ForceUpdateCanvases();
            foreach (var text in root.GetComponentsInChildren<TMP_Text>()) text.ForceMeshUpdate();
            Canvas.ForceUpdateCanvases();
            camera.Render();
        }

        public void Capture(string path)
        {
            Render();
            var image = new Texture2D(Target.width, Target.height, TextureFormat.RGB24, false) { hideFlags = HideFlags.HideAndDontSave };
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = Target;
                image.ReadPixels(new Rect(0, 0, Target.width, Target.height), 0, 0); image.Apply();
                File.WriteAllBytes(Path.GetFullPath(path), image.EncodeToPNG());
            }
            finally { RenderTexture.active = previous; Object.DestroyImmediate(image); }
        }

        public IEnumerable<OverflowObservation> Observe(string language)
        {
            Render();
            foreach (var text in root.GetComponentsInChildren<TMP_Text>())
            {
                var label = text.GetComponent<PandaLocalizedLabel>();
                uint[] missing = Array.Empty<uint>();
                if (text.font) text.font.HasCharacters(PandaLocalizedLabel.VisibleCharacters(text.text, text.richText), out missing, true, false);
                yield return new OverflowObservation {
                    language = language, width = Target.width, height = Target.height, label = text.transform.name,
                    text = text.text, font = text.font ? text.font.name : "MISSING", fontSize = text.fontSize,
                    overflow = text.isTextOverflowing, missingGlyphCount = text.font ? missing?.Length ?? 0 : -1,
                    glyphStatus = label ? label.GlyphStatus.ToString() : "Native name or numeric value",
                    translationStatus = label && label.LastResult != null ? label.LastResult.Status.ToString() : "Direct production native/numeric display",
                    usedGlyphFallback = label && label.UsedGlyphFallback, localizedLabel = label
                };
            }
        }

        public void RouteClick(Rect imageRect, Event evt)
        {
            if (evt.type != EventType.MouseUp || evt.button != 0 || !imageRect.Contains(evt.mousePosition)) return;
            var point = new Vector2((evt.mousePosition.x - imageRect.x) / imageRect.width * Target.width,
                (1 - (evt.mousePosition.y - imageRect.y) / imageRect.height) * Target.height);
            foreach (var button in root.GetComponentsInChildren<Button>().Reverse())
            {
                if (!button.interactable || !RectTransformUtility.RectangleContainsScreenPoint((RectTransform)button.transform, point, camera)) continue;
                button.onClick.Invoke();
                if (Selector.IsOpen) EnableLabels(Picker.gameObject);
                else if (Picker) DisableLabels(Picker.gameObject);
                evt.Use();
                break;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try
            {
                PandaLocale.Changed -= CountNotification;
                if (Selector && Selector.Instance)
                {
                    DisableLabels(Selector.Instance.gameObject);
                    Selector.Instance.Close();
                    Object.DestroyImmediate(Selector.Instance.gameObject);
                }
                DisableLabels(root);
                DisableLabels(staging);
                if (Selector) InvokeFeatureLifecycle(Selector, "OnDisable");
                if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
                if (Target) { Target.Release(); Object.DestroyImmediate(Target); }
                foreach (var font in ownedFonts)
                {
                    if (!font) continue;
                    foreach (var atlas in font.atlasTextures ?? Array.Empty<Texture2D>()) if (atlas) Object.DestroyImmediate(atlas);
                    if (font.material) Object.DestroyImmediate(font.material);
                    Object.DestroyImmediate(font);
                }
            }
            finally { localeScope?.Dispose(); }
        }
    }
}
#endif
