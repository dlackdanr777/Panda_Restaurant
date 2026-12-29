#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Small direct EditMode checks of the production locale/label classes, not a Play-mode runner.
public static class PandaLocalizationCoreChecks
{
    [Serializable]
    public sealed class CheckResult
    {
        public string name;
        public bool success;
        public string detail;
    }

    // The caller supplies temporary fonts/atlases. Never populate a persistent font during a check.
    public static List<CheckResult> Run(Func<string, TMP_FontAsset> fontResolver)
    {
        if (fontResolver == null) throw new ArgumentNullException(nameof(fontResolver));
        var results = new List<CheckResult>();
        Scene preview = EditorSceneManager.NewPreviewScene();
        GameObject root = null;
        try
        {
            root = new GameObject("L10N-01A core checks (temporary)");
            SceneManager.MoveGameObjectToScene(root, preview);
            Func<string, TMP_FontAsset> temporaryFont = code =>
            {
                TMP_FontAsset font = fontResolver(code);
                if (font && EditorUtility.IsPersistent(font))
                    throw new InvalidOperationException("Core checks require a temporary font clone for " + code);
                return font;
            };

            Check(results, "default_supported_codes_and_invalid_input", () =>
            {
                var store = new PandaLocale.MemoryPreferenceStore();
                using (PandaLocale.BeginPreview(null, store, fontResolver: temporaryFont))
                {
                    Require(PandaLocale.Current == "ko", "Missing preference must default to ko.");
                    string[] codes = { "ko", "en", "ja", "zh-Hans", "zh-Hant" };
                    string[] names = { "한국어", "English", "日本語", "简体中文", "繁體中文" };
                    Require(PandaLocale.Languages.Count == codes.Length, "Exactly five language choices required.");
                    for (int i = 0; i < codes.Length; i++)
                    {
                        Require(PandaLocale.Languages[i].Code == codes[i] && PandaLocale.Languages[i].NativeName == names[i], "Native language descriptor mismatch.");
                        Require(PandaLocale.SetLanguage(codes[i], false) && PandaLocale.Current == codes[i], "Cannot select " + codes[i]);
                        var formatted = PandaLocale.FormatResult("attendance.day", "{0}일", 15);
                        Require(!formatted.CultureUnavailable && !formatted.UsedInvariantCulture && formatted.FormatError == null,
                            "Installed Editor culture resolution failed for " + codes[i] + " / " + PandaLocale.Languages[i].CultureName);
                    }
                    Require(!PandaLocale.SetLanguage("unsupported", false), "Unknown language must be rejected.");
                    Require(PandaLocale.Current == "zh-Hant", "Rejected selection changed the active language.");
                    Require(store.SaveCount == 0, "Nonremembered selections wrote preferences.");
                }
            });

            Check(results, "legacy_ko_en_saved_values_and_unknown_value", () =>
            {
                var store = new PandaLocale.MemoryPreferenceStore();
                store.SetString("unrelated-test-setting", "preserve");
                foreach (string saved in new[] { "ko", "en", "invalid-saved-value" })
                {
                    store.SetString(PandaLocale.PreferenceKey, saved);
                    using (PandaLocale.BeginPreview(null, store, fontResolver: temporaryFont))
                        Require(PandaLocale.Current == (saved == "en" ? "en" : "ko"), "Saved language restore failed for " + saved);
                }
                Require(store.GetString("unrelated-test-setting", "") == "preserve" && store.SaveCount == 0, "Restore modified another setting or saved unnecessarily.");
            });

            Check(results, "changed_event_save_and_nonremembered_restore", () =>
            {
                var store = new PandaLocale.MemoryPreferenceStore();
                store.SetString(PandaLocale.PreferenceKey, "ko");
                using (PandaLocale.BeginPreview(null, store, fontResolver: temporaryFont))
                {
                    int events = 0;
                    PandaLocale.Changed += () => events++;
                    PandaLocale.SetLanguage("ko");
                    Require(events == 0 && store.SaveCount == 0, "Same-language selection emitted or saved twice.");
                    PandaLocale.SetLanguage("en");
                    PandaLocale.SetLanguage("en");
                    Require(events == 1 && store.SaveCount == 1, "Actual selection must emit/save exactly once.");
                    PandaLocale.SetLanguage("ja", false);
                    Require(events == 2 && store.GetString(PandaLocale.PreferenceKey, "") == "en", "Nonremembered preview changed saved selection.");
                    PandaLocale.ReloadPreferences();
                    Require(PandaLocale.Current == "en" && events == 3 && store.SaveCount == 1, "Explicit preference reload did not restore en.");
                }
            });

            Check(results, "preview_state_and_listeners_are_restored", () =>
            {
                using (PandaLocale.BeginPreview("ko", fontResolver: temporaryFont))
                {
                    int outerEvents = 0;
                    PandaLocale.Changed += () => outerEvents++;
                    using (PandaLocale.BeginPreview("ja", fontResolver: temporaryFont))
                        PandaLocale.SetLanguage("zh-Hant");
                    Require(PandaLocale.Current == "ko" && outerEvents == 0, "Inner preview leaked state or events to outer scope.");
                    PandaLocale.SetLanguage("en", false);
                    Require(outerEvents == 1, "Original listener did not return after preview disposal.");
                }
            });

            Check(results, "missing_culture_retains_translated_template", () =>
            {
                using (PandaLocale.BeginPreview("en", cultureResolver: _ => { throw new CultureNotFoundException("isolated check"); }, fontResolver: temporaryFont))
                {
                    var result = PandaLocale.FormatResult("attendance.day", "{0}일", 12345);
                    Require(result.Status == PandaLocale.TranslationStatus.Translated, "Culture lookup failure discarded a valid translation.");
                    Require(result.CultureUnavailable && result.UsedInvariantCulture && result.FormatError == null, "Culture and format diagnostics were not separated.");
                    Require(result.Text == string.Format(CultureInfo.InvariantCulture, PandaLocale.Text("attendance.day", "{0}일"), 12345), "Invariant formatting changed the translated template.");
                }
            });

            Check(results, "format_errors_and_missing_translation_are_distinct", () =>
            {
                using (PandaLocale.BeginPreview("en", fontResolver: temporaryFont))
                {
                    var missing = PandaLocale.GetText("__l10n_01a_missing_key__", "누락 원문");
                    Require(missing.Status == PandaLocale.TranslationStatus.MissingTranslation && missing.Text == "누락 원문", "Korean fallback was counted as a translation.");
                    var invalidTranslation = PandaLocale.FormatResult("attendance.day", "안전한 한국어 대체");
                    Require(invalidTranslation.Status == PandaLocale.TranslationStatus.TranslationFormatError && invalidTranslation.Text == "안전한 한국어 대체", "Invalid translated format was not reported separately.");
                    Require(!invalidTranslation.CultureUnavailable && !string.IsNullOrEmpty(invalidTranslation.FormatError), "Format failure was misreported as culture failure.");
                    var invalidSource = PandaLocale.FormatResult("__l10n_01a_missing_key__", "{0}");
                    Require(invalidSource.Status == PandaLocale.TranslationStatus.KoreanFormatError && invalidSource.Text == "{0}", "Invalid Korean format must remain observable without throwing.");
                }
            });

            Check(results, "visible_characters_exclude_color_sprite_and_newline", () =>
            {
                const string tagged = "<color=#FFCC00>12,345!</color>\n<sprite name=\"Coin\">";
                Require(PandaLocalizedLabel.VisibleCharacters(tagged) == "12,345!", "Markup or layout controls were treated as font glyphs.");
                using (PandaLocale.BeginPreview("en", fontResolver: temporaryFont))
                {
                    var result = PandaLocale.FormatResult("__l10n_01a_markup_probe__",
                        "<color=#FFCC00>{0:N0}!</color>\n<sprite name=\"Coin\">", 12345);
                    Require(result.Text == tagged && result.Status == PandaLocale.TranslationStatus.MissingTranslation,
                        "Formatting changed color/sprite tags, newline, numeric punctuation or missing-translation status.");
                    Require(temporaryFont("en").HasCharacters(PandaLocalizedLabel.VisibleCharacters(result.Text), out uint[] missing, false, true),
                        "Visible digits/punctuation lack glyphs in the isolated font.");
                }
                Require(PandaLocalizedLabel.VisibleCharacters("<noparse><b>A</b></noparse>") == "<b>A</b>", "noparse content lost literal markup glyphs.");
                Require(PandaLocalizedLabel.VisibleCharacters("<unknown>A</unknown>") == "<unknown>A</unknown>", "Unsupported tags must remain visible characters.");
                Require(PandaLocalizedLabel.VisibleCharacters("<b>A</b>", false) == "<b>A</b>", "Disabled rich text must preserve literal tag characters.");
            });

            Check(results, "active_inactive_reuse_and_korean_font_material_restore", () =>
            {
                using (PandaLocale.BeginPreview("ko", fontResolver: temporaryFont))
                {
                    GameObject instance = null;
                    try
                    {
                        PandaLocalizedLabel localized = CreateLabel(root, temporaryFont("ko"), "{0}일", "attendance.day", out TMP_Text text, out instance);
                        TMP_FontAsset originalFont = text.font;
                        Material originalMaterial = text.fontSharedMaterial;
                        localized.Bind("day:A", "attendance.day", "{0}일", 2);
                        Require(text.text == PandaLocale.Format("attendance.day", "{0}일", 2), "Initial dynamic Korean value was not displayed.");
                        PandaLocale.SetLanguage("en", false);
                        Require(text.text == PandaLocale.Format("attendance.day", "{0}일", 2) && localized.DisplayedTranslation, "Active label did not immediately translate A.");
                        string inactiveText = text.text;
                        // EditMode does not run the normal Play lifecycle; send before deactivation.
                        InvokeLifecycle(localized, "OnDisable");
                        instance.SetActive(false);
                        PandaLocale.SetLanguage("ja", false);
                        Require(text.text == inactiveText, "Disabled label retained a locale subscription.");
                        instance.SetActive(true);
                        InvokeLifecycle(localized, "OnEnable");
                        Require(text.text == PandaLocale.Format("attendance.day", "{0}일", 2) && localized.DisplayedTranslation, "Reopened label did not use the current language.");
                        localized.Bind("day:B", "attendance.day", "{0}일", 17);
                        PandaLocale.SetLanguage("zh-Hans", false);
                        Require(text.text == PandaLocale.Format("attendance.day", "{0}일", 17), "Reused B retained A's value.");
                        PandaLocale.SetLanguage("zh-Hant", false);
                        Require(localized.DataIdentifier == "day:B" && text.text == PandaLocale.Format("attendance.day", "{0}일", 17) && localized.DisplayedTranslation, "Traditional Chinese reuse retained stale data or fell back.");
                        PandaLocale.SetLanguage("ko", false);
                        Require(text.text == "17일" && text.font == originalFont && text.fontSharedMaterial == originalMaterial, "Korean return did not restore original text/font/material.");
                    }
                    finally { if (instance) UnityEngine.Object.DestroyImmediate(instance); }
                }
            });

            Check(results, "unmanaged_external_text_write_is_preserved", () =>
            {
                using (PandaLocale.BeginPreview("ko", fontResolver: temporaryFont))
                {
                    GameObject instance = null;
                    try
                    {
                        PandaLocalizedLabel localized = CreateLabel(root, temporaryFont("ko"), "한국어", "language.current", out TMP_Text text, out instance);
                        text.text = "external writer owns this text";
                        PandaLocale.SetLanguage("en", false);
                        Require(text.text == "external writer owns this text" && localized.GlyphStatus == PandaLocalizedLabel.GlyphCheckStatus.ExternalTextChanged, "Legacy label overwrote external text.");
                        localized.Bind("explicit-model", "attendance.day", "{0}일", 9);
                        Require(text.text == PandaLocale.Format("attendance.day", "{0}일", 9), "Explicit model binding did not acquire and update its own text.");
                    }
                    finally { if (instance) UnityEngine.Object.DestroyImmediate(instance); }
                }
            });

            Check(results, "owned_cycle_listener_is_idempotent_and_other_listener_survives", () =>
            {
                using (PandaLocale.BeginPreview("ko", fontResolver: temporaryFont))
                {
                    GameObject instance = null, buttonObject = null;
                    try
                    {
                        PandaLocalizedLabel localized = CreateLabel(root, temporaryFont("ko"), "한국어", "language.current", out TMP_Text text, out instance);
                        buttonObject = new GameObject("isolated cycle button", typeof(RectTransform), typeof(Button));
                        buttonObject.transform.SetParent(root.transform, false);
                        Button button = buttonObject.GetComponent<Button>();
                        int otherClicks = 0;
                        button.onClick.AddListener(() => otherClicks++);
                        localized.Bind(text, "language.current", button);
                        InvokeLifecycle(localized, "OnEnable");
                        InvokeLifecycle(localized, "OnEnable");
                        button.onClick.Invoke();
                        Require(PandaLocale.Current == "en" && otherClicks == 1, "Repeated enable duplicated Next or damaged another listener.");
                        localized.DisableCycleBinding();
                        button.onClick.Invoke();
                        InvokeLifecycle(localized, "OnEnable");
                        button.onClick.Invoke();
                        Require(PandaLocale.Current == "en" && otherClicks == 3, "Disabled cycle returned or another feature's listener was removed.");
                    }
                    finally
                    {
                        if (instance) UnityEngine.Object.DestroyImmediate(instance);
                        if (buttonObject) UnityEngine.Object.DestroyImmediate(buttonObject);
                    }
                }
            });
        }
        finally
        {
            if (root) UnityEngine.Object.DestroyImmediate(root);
            EditorSceneManager.ClosePreviewScene(preview);
        }
        return results;
    }

    static PandaLocalizedLabel CreateLabel(GameObject root, TMP_FontAsset font, string korean, string key, out TMP_Text text, out GameObject instance)
    {
        Require(font != null, "Temporary Korean font was not supplied.");
        instance = new GameObject("isolated localized label", typeof(RectTransform), typeof(TextMeshProUGUI));
        instance.transform.SetParent(root.transform, false);
        text = instance.GetComponent<TMP_Text>();
        text.font = font;
        text.fontSharedMaterial = font.material;
        text.text = korean;
        var localized = instance.AddComponent<PandaLocalizedLabel>();
        localized.Bind(text, key);
        InvokeLifecycle(localized, "OnEnable");
        return localized;
    }

    // Invoke the production method directly: Unity SendMessage asserts for non-ExecuteInEditMode behaviours.
    static void InvokeLifecycle(PandaLocalizedLabel label, string methodName)
    {
        MethodInfo method = typeof(PandaLocalizedLabel).GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        if (method == null) throw new MissingMethodException(typeof(PandaLocalizedLabel).FullName, methodName);
        try { method.Invoke(label, null); }
        catch (TargetInvocationException exception) when (exception.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }
    }

    static void Check(List<CheckResult> results, string name, Action action)
    {
        try
        {
            action();
            results.Add(new CheckResult { name = name, success = true, detail = "Passed using production PandaLocale/PandaLocalizedLabel in an isolated EditMode preview." });
        }
        catch (Exception exception)
        {
            results.Add(new CheckResult { name = name, success = false, detail = exception.GetType().Name + ": " + exception.Message });
        }
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
#endif
