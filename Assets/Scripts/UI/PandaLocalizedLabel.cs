using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// Explicit Inspector/model bindings only. This component never searches a scene.
[DisallowMultipleComponent]
public sealed class PandaLocalizedLabel : MonoBehaviour
{
    // Keep these serialized names so existing scene/prefab bindings survive.
    [SerializeField] TMP_Text label;
    [SerializeField] string key;
    [SerializeField] Button cycle;
    [SerializeField] bool applyLanguageFont = true;
    [SerializeField] bool fallbackToKoreanOnMissingGlyphs = true;

    [Header("English typography (this label only)")]
    [SerializeField] TMP_FontAsset englishFontOverride;
    [SerializeField] bool englishAutoSizeOverride;
    [SerializeField, Min(1)] float englishMinimumSize = 18;
    [SerializeField, Min(1)] float englishMaximumSize = 36;
    [SerializeField] bool englishMarginOverride;
    [SerializeField] Vector4 englishMargin;
    [SerializeField] bool englishAnchoredPositionOverride;
    [SerializeField] Vector2 englishAnchoredPosition;
    [SerializeField] bool englishVerticalAlignmentOverride;
    [SerializeField] VerticalAlignmentOptions englishVerticalAlignment = VerticalAlignmentOptions.Geometry;
    [SerializeField] bool englishWrappingOverride;
    [SerializeField] TextWrappingModes englishWrappingMode = TextWrappingModes.Normal;
    [SerializeField] bool englishLineSpacingOverride;
    [SerializeField] float englishLineSpacing;
    [SerializeField] bool englishOverflowOverride;
    [SerializeField] TextOverflowModes englishOverflowMode = TextOverflowModes.Overflow;

    [Header("Japanese typography (this label only)")]
    [SerializeField] TMP_FontAsset japaneseFontOverride;
    [SerializeField] bool japaneseAutoSizeOverride;
    [SerializeField, Min(1)] float japaneseMinimumSize = 18;
    [SerializeField, Min(1)] float japaneseMaximumSize = 36;
    [SerializeField] bool japaneseMarginOverride;
    [SerializeField] Vector4 japaneseMargin;
    [SerializeField] bool japaneseAnchoredPositionOverride;
    [SerializeField] Vector2 japaneseAnchoredPosition;
    [SerializeField] bool japaneseSizeDeltaOverride;
    [SerializeField] Vector2 japaneseSizeDelta;
    [SerializeField] bool japaneseVerticalAlignmentOverride;
    [SerializeField] VerticalAlignmentOptions japaneseVerticalAlignment = VerticalAlignmentOptions.Geometry;
    [SerializeField] bool japaneseWrappingOverride;
    [SerializeField] TextWrappingModes japaneseWrappingMode = TextWrappingModes.Normal;
    [SerializeField] bool japaneseLineSpacingOverride;
    [SerializeField] float japaneseLineSpacing;
    [SerializeField] bool japaneseOverflowOverride;
    [SerializeField] TextOverflowModes japaneseOverflowMode = TextOverflowModes.Overflow;

    [Header("Simplified Chinese typography (this label only)")]
    [SerializeField] TMP_FontAsset simplifiedChineseFontOverride;
    [SerializeField] bool simplifiedChineseAutoSizeOverride;
    [SerializeField, Min(1)] float simplifiedChineseMinimumSize = 18;
    [SerializeField, Min(1)] float simplifiedChineseMaximumSize = 36;
    [SerializeField] bool simplifiedChineseMarginOverride;
    [SerializeField] Vector4 simplifiedChineseMargin;
    [SerializeField] bool simplifiedChineseAnchoredPositionOverride;
    [SerializeField] Vector2 simplifiedChineseAnchoredPosition;
    [SerializeField] bool simplifiedChineseSizeDeltaOverride;
    [SerializeField] Vector2 simplifiedChineseSizeDelta;
    [SerializeField] bool simplifiedChineseVerticalAlignmentOverride;
    [SerializeField] VerticalAlignmentOptions simplifiedChineseVerticalAlignment = VerticalAlignmentOptions.Geometry;
    [SerializeField] bool simplifiedChineseWrappingOverride;
    [SerializeField] TextWrappingModes simplifiedChineseWrappingMode = TextWrappingModes.Normal;
    [SerializeField] bool simplifiedChineseLineSpacingOverride;
    [SerializeField] float simplifiedChineseLineSpacing;
    [SerializeField] bool simplifiedChineseOverflowOverride;
    [SerializeField] TextOverflowModes simplifiedChineseOverflowMode = TextOverflowModes.Overflow;

    [Header("Traditional Chinese typography (Taiwan) (this label only)")]
    [SerializeField] TMP_FontAsset traditionalChineseFontOverride;
    [SerializeField] bool traditionalChineseAutoSizeOverride;
    [SerializeField, Min(1)] float traditionalChineseMinimumSize = 18;
    [SerializeField, Min(1)] float traditionalChineseMaximumSize = 36;
    [SerializeField] bool traditionalChineseMarginOverride;
    [SerializeField] Vector4 traditionalChineseMargin;
    [SerializeField] bool traditionalChineseAnchoredPositionOverride;
    [SerializeField] Vector2 traditionalChineseAnchoredPosition;
    [SerializeField] bool traditionalChineseSizeDeltaOverride;
    [SerializeField] Vector2 traditionalChineseSizeDelta;
    [SerializeField] bool traditionalChineseVerticalAlignmentOverride;
    [SerializeField] VerticalAlignmentOptions traditionalChineseVerticalAlignment = VerticalAlignmentOptions.Geometry;
    [SerializeField] bool traditionalChineseWrappingOverride;
    [SerializeField] TextWrappingModes traditionalChineseWrappingMode = TextWrappingModes.Normal;
    [SerializeField] bool traditionalChineseLineSpacingOverride;
    [SerializeField] float traditionalChineseLineSpacing;
    [SerializeField] bool traditionalChineseOverflowOverride;
    [SerializeField] TextOverflowModes traditionalChineseOverflowMode = TextOverflowModes.Overflow;

    public enum GlyphCheckStatus { NotChecked, Complete, MissingFont, MissingCharacters, ExternalTextChanged }
    public PandaLocale.LocalizationResult LastResult { get; private set; }
    public GlyphCheckStatus GlyphStatus { get; private set; }
    public uint[] MissingCharacters { get; private set; } = Array.Empty<uint>();
    public bool UsedGlyphFallback { get; private set; }
    public string DataIdentifier { get; private set; }
    public TMP_FontAsset OriginalFont => initialFont ? initialFont : (label ? label.font : null);
    public Material OriginalMaterial => initialMaterial ? initialMaterial : (label ? label.fontSharedMaterial : null);

    // Generated labels inherit faces, not the currently localized TMP font or the owner's geometry.
    public void InheritFontFaceOverridesFrom(PandaLocalizedLabel owner)
    {
        if (!owner || owner == this) return;
        englishFontOverride = owner.englishFontOverride;
        japaneseFontOverride = owner.japaneseFontOverride;
        simplifiedChineseFontOverride = owner.simplifiedChineseFontOverride;
        traditionalChineseFontOverride = owner.traditionalChineseFontOverride;
        Refresh();
    }

    public bool DisplayedTranslation => LastResult != null && LastResult.Status == PandaLocale.TranslationStatus.Translated
        && GlyphStatus == GlyphCheckStatus.Complete && !UsedGlyphFallback;

    string source, rendered, appliedLanguage;
    object[] arguments = Array.Empty<object>();
    TMP_FontAsset initialFont, appliedFont;
    Material initialMaterial;
    Button subscribedCycle;
    bool initialized, explicitContent, cycleBindingDisabled;
    int typographyProperties;
    string typographyLanguage;
    bool initialAutoSize;
    float initialSize, initialMinimumSize, initialMaximumSize;
    Vector4 initialMargin;
    Vector2 initialAnchoredPosition, initialSizeDelta;
    VerticalAlignmentOptions initialVerticalAlignment;
    TextWrappingModes initialWrappingMode;
    TextOverflowModes initialOverflowMode;
    float initialLineSpacing;

    void OnEnable()
    {
        Initialize();
        PandaLocale.Changed -= ApplyLanguage;
        PandaLocale.Changed += ApplyLanguage;
        UpdateCycleBinding();
        ApplyLanguage();
    }

    void OnDisable()
    {
        PandaLocale.Changed -= ApplyLanguage;
        RemoveOwnedCycleListener();
        RestoreTypography();
        RestoreFont();
        appliedLanguage = null;
    }

    void Initialize()
    {
        if (initialized || !label) return;
        if (!explicitContent) source = label.text;
        initialFont = label.font;
        initialMaterial = label.fontSharedMaterial;
        initialSize = label.fontSize;
        initialAutoSize = label.enableAutoSizing;
        initialMinimumSize = label.fontSizeMin;
        initialMaximumSize = label.fontSizeMax;
        initialMargin = label.margin;
        initialVerticalAlignment = label.verticalAlignment;
        initialWrappingMode = label.textWrappingMode;
        initialOverflowMode = label.overflowMode;
        initialLineSpacing = label.lineSpacing;
        initialized = true;
    }

    // For created preview/selector labels; never recapture translated text as Korean.
    public void Bind(TMP_Text target, string translationKey, Button legacyCycle = null)
    {
        RemoveOwnedCycleListener();
        if (label != target)
        {
            RestoreTypography();
            RestoreFont();
            label = target;
            initialized = false;
            explicitContent = false;
            source = rendered = appliedLanguage = null;
            arguments = Array.Empty<object>();
        }
        key = translationKey;
        cycle = legacyCycle;
        Initialize();
        if (isActiveAndEnabled)
        {
            PandaLocale.Changed -= ApplyLanguage;
            PandaLocale.Changed += ApplyLanguage;
            UpdateCycleBinding();
        }
        Refresh();
    }

    // Generated labels use their existing Inspector-editable theme without recapturing a translated source.
    public void ConfigureChineseLayout(string language, float size, Vector2 position, Vector2 area)
    {
        if (language == "zh-Hans")
        {
            simplifiedChineseAutoSizeOverride = true;
            simplifiedChineseMinimumSize = simplifiedChineseMaximumSize = size;
            simplifiedChineseAnchoredPositionOverride = true;
            simplifiedChineseAnchoredPosition = position;
            simplifiedChineseSizeDeltaOverride = true;
            simplifiedChineseSizeDelta = area;
        }
        else if (language == "zh-Hant")
        {
            traditionalChineseAutoSizeOverride = true;
            traditionalChineseMinimumSize = traditionalChineseMaximumSize = size;
            traditionalChineseAnchoredPositionOverride = true;
            traditionalChineseAnchoredPosition = position;
            traditionalChineseSizeDeltaOverride = true;
            traditionalChineseSizeDelta = area;
        }
        else return;
        Refresh();
    }

    // Reusable UI supplies the current model, Korean source and values together.
    public void SetContent(string dataIdentifier, string translationKey, string korean, params object[] args)
    {
        Initialize();
        DataIdentifier = dataIdentifier;
        key = translationKey;
        source = korean ?? string.Empty;
        arguments = args == null || args.Length == 0 ? Array.Empty<object>() : (object[])args.Clone();
        explicitContent = true;
        Refresh();
    }

    public void Bind(string dataIdentifier, string translationKey, string korean, params object[] args)
    {
        SetContent(dataIdentifier, translationKey, korean, args);
    }

    // Disable precisely the legacy Next handler owned by this component.
    public void DisableCycleBinding()
    {
        cycleBindingDisabled = true;
        RemoveOwnedCycleListener();
    }

    public void Unbind()
    {
        PandaLocale.Changed -= ApplyLanguage;
        RemoveOwnedCycleListener();
        RestoreTypography();
        RestoreFont();
        appliedLanguage = null;
        enabled = false;
    }

    void UpdateCycleBinding()
    {
        RemoveOwnedCycleListener();
        if (cycleBindingDisabled || !cycle) return;
        subscribedCycle = cycle;
        subscribedCycle.onClick.AddListener(Next);
    }

    void RemoveOwnedCycleListener()
    {
        if (subscribedCycle) subscribedCycle.onClick.RemoveListener(Next);
        subscribedCycle = null;
    }

    void Next() { PandaLocale.NextLanguage(); }
    public void Refresh() { appliedLanguage = null; ApplyLanguage(); }

    void ApplyLanguage()
    {
        Initialize();
        if (!label || !initialized) return;
        // Legacy labels retain protection for text changed by unrelated code.
        if (!explicitContent && label.text != source && label.text != rendered)
        {
            GlyphStatus = GlyphCheckStatus.ExternalTextChanged;
            return;
        }
        if (rendered != null && label.text == rendered && appliedLanguage == PandaLocale.Current) return;

        LastResult = arguments.Length == 0 ? PandaLocale.GetText(key, source) : PandaLocale.FormatResult(key, source, arguments);
        string next = LastResult.Text;
        bool translated = LastResult.Status == PandaLocale.TranslationStatus.Translated;
        TMP_FontAsset selectedFont = applyLanguageFont && translated ? PandaLocale.FontForCurrentLanguage() ?? initialFont : initialFont;
        selectedFont = SelectLanguageFont(selectedFont, translated ? PandaLocale.Current : "ko");
        MissingCharacters = Array.Empty<uint>();
        UsedGlyphFallback = false;
        if (!selectedFont) GlyphStatus = GlyphCheckStatus.MissingFont;
        else if (!HasVisibleCharacters(selectedFont, VisibleCharacters(next, label.richText), out uint[] missing))
        {
            MissingCharacters = missing ?? Array.Empty<uint>();
            GlyphStatus = GlyphCheckStatus.MissingCharacters;
            if (translated && fallbackToKoreanOnMissingGlyphs)
            {
                next = PandaLocale.RenderKoreanSource(source, arguments);
                selectedFont = initialFont;
                UsedGlyphFallback = true;
            }
        }
        else GlyphStatus = GlyphCheckStatus.Complete;

        // Preserve a font assigned by an unrelated owner, as in the original component.
        if (selectedFont && (label.font == initialFont || label.font == appliedFont))
        {
            if (label.font != selectedFont) label.font = selectedFont;
            Material material = selectedFont == initialFont ? initialMaterial : selectedFont.material;
            if (label.fontSharedMaterial != material) label.fontSharedMaterial = material;
            appliedFont = selectedFont;
        }
        ApplyTypography(translated && !UsedGlyphFallback ? PandaLocale.Current : "ko");
        appliedLanguage = PandaLocale.Current;
        rendered = next;
        if (label.text != next) label.text = next;
    }

    public TMP_FontAsset SelectLanguageFont(TMP_FontAsset fallback, bool english)
        => SelectLanguageFont(fallback, english ? "en" : "ko");

    public TMP_FontAsset SelectLanguageFont(TMP_FontAsset fallback, string language)
        => SelectLanguageFont(fallback, language, initialFont);

    TMP_FontAsset SelectLanguageFont(TMP_FontAsset fallback, string language, TMP_FontAsset sourceFont)
    {
        if (language == "en" && englishFontOverride) return englishFontOverride;
        if (language == "ja" && japaneseFontOverride) return japaneseFontOverride;
        if (language == "zh-Hans" && simplifiedChineseFontOverride) return simplifiedChineseFontOverride;
        if (language == "zh-Hant" && traditionalChineseFontOverride) return traditionalChineseFontOverride;
        if (applyLanguageFont && (language == "ja" || language == "zh-Hans" || language == "zh-Hant"))
            return PandaLocale.FontForSourceLanguage(language, sourceFont) ?? fallback;
        return fallback;
    }

    // A resolver owns its model and current text; both paths share glyph and Inspector typography rules.
    public string ApplyResolverContent(TMP_Text target, string value, bool usesRequestedLanguage,
        bool translated, TMP_FontAsset sourceFont, Material sourceMaterial, Func<string> koreanSource)
    {
        if (label != target)
        {
            RestoreTypography(); RestoreFont(); label = target; initialized = false;
        }
        Initialize();
        string language = usesRequestedLanguage ? PandaLocale.Current : "ko";
        TMP_FontAsset selectedFont = applyLanguageFont && usesRequestedLanguage
            ? PandaLocale.FontForCurrentLanguage() ?? sourceFont : sourceFont;
        selectedFont = SelectLanguageFont(selectedFont, language, sourceFont);
        string next = value ?? string.Empty;
        MissingCharacters = Array.Empty<uint>();
        UsedGlyphFallback = false;
        if (!selectedFont) GlyphStatus = GlyphCheckStatus.MissingFont;
        else if (!HasVisibleCharacters(selectedFont, VisibleCharacters(next, label.richText), out uint[] missing))
        {
            MissingCharacters = missing ?? Array.Empty<uint>();
            GlyphStatus = GlyphCheckStatus.MissingCharacters;
            if (translated && fallbackToKoreanOnMissingGlyphs && koreanSource != null)
            {
                next = koreanSource() ?? string.Empty;
                selectedFont = sourceFont;
                language = "ko";
                UsedGlyphFallback = true;
            }
        }
        else GlyphStatus = GlyphCheckStatus.Complete;
        Material selectedMaterial = selectedFont == sourceFont ? sourceMaterial
            : selectedFont ? selectedFont.material : sourceMaterial;
        if (selectedFont && label.font != selectedFont) label.font = selectedFont;
        if (selectedMaterial && label.fontSharedMaterial != selectedMaterial) label.fontSharedMaterial = selectedMaterial;
        appliedFont = selectedFont;
        ApplyTypography(language);
        if (label.text != next) label.text = next;
        return next;
    }

    public void ApplyResolverTypography(TMP_Text target, bool english)
    {
        if (label != target) { RestoreTypography(); RestoreFont(); label = target; initialized = false; }
        Initialize();
        ApplyTypography(english ? "en" : "ko");
    }

    public void RestoreResolverTypography() { RestoreTypography(); RestoreFont(); }

    // Instantiate copies the currently rendered TMP font/text, not this component's
    // original presentation cache. Prepare an inactive clone before its first bind.
    public void RestoreSourcePresentationOnClone(PandaLocalizedLabel clone)
    {
        Initialize();
        if (!initialized || !clone || !clone.label) return;
        clone.RestoreTypography(); clone.RestoreFont();
        var text = clone.label;
        text.font = initialFont; text.fontSharedMaterial = initialMaterial;
        text.enableAutoSizing = initialAutoSize; text.fontSize = initialSize;
        text.fontSizeMin = initialMinimumSize; text.fontSizeMax = initialMaximumSize;
        text.margin = initialMargin; text.verticalAlignment = initialVerticalAlignment;
        text.textWrappingMode = initialWrappingMode; text.overflowMode = initialOverflowMode;
        text.lineSpacing = initialLineSpacing;
        if ((typographyProperties & 64) != 0) text.rectTransform.anchoredPosition = initialAnchoredPosition;
        if ((typographyProperties & 128) != 0) text.rectTransform.sizeDelta = initialSizeDelta;
        text.text = source ?? string.Empty;
        clone.initialized = false; clone.explicitContent = explicitContent;
        clone.source = source; clone.arguments = (object[])arguments.Clone();
        clone.rendered = clone.appliedLanguage = null;
        clone.DataIdentifier = DataIdentifier;
        clone.Initialize();
    }

    void RestoreFont()
    {
        if (!label || !initialFont || label.font != appliedFont) return;
        label.font = initialFont;
        if (initialMaterial) label.fontSharedMaterial = initialMaterial;
        appliedFont = null;
    }

    void ApplyTypography(string language)
    {
        if (language != "en" && language != "ja" && language != "zh-Hans" && language != "zh-Hant") { RestoreTypography(); return; }
        if (typographyLanguage != language) RestoreTypography();
        bool autoSizeOverride = LanguageSetting(language, englishAutoSizeOverride, japaneseAutoSizeOverride, simplifiedChineseAutoSizeOverride, traditionalChineseAutoSizeOverride);
        bool marginOverride = LanguageSetting(language, englishMarginOverride, japaneseMarginOverride, simplifiedChineseMarginOverride, traditionalChineseMarginOverride);
        bool verticalAlignmentOverride = LanguageSetting(language, englishVerticalAlignmentOverride, japaneseVerticalAlignmentOverride, simplifiedChineseVerticalAlignmentOverride, traditionalChineseVerticalAlignmentOverride);
        bool wrappingOverride = LanguageSetting(language, englishWrappingOverride, japaneseWrappingOverride, simplifiedChineseWrappingOverride, traditionalChineseWrappingOverride);
        bool lineSpacingOverride = LanguageSetting(language, englishLineSpacingOverride, japaneseLineSpacingOverride, simplifiedChineseLineSpacingOverride, traditionalChineseLineSpacingOverride);
        bool overflowOverride = LanguageSetting(language, englishOverflowOverride, japaneseOverflowOverride, simplifiedChineseOverflowOverride, traditionalChineseOverflowOverride);
        bool anchoredPositionOverride = LanguageSetting(language, englishAnchoredPositionOverride, japaneseAnchoredPositionOverride, simplifiedChineseAnchoredPositionOverride, traditionalChineseAnchoredPositionOverride);
        bool sizeDeltaOverride = LanguageSetting(language, false, japaneseSizeDeltaOverride, simplifiedChineseSizeDeltaOverride, traditionalChineseSizeDeltaOverride);
        if (!autoSizeOverride && !marginOverride && !verticalAlignmentOverride && !wrappingOverride
            && !lineSpacingOverride && !overflowOverride && !anchoredPositionOverride && !sizeDeltaOverride) return;
        typographyLanguage = language;
        if (autoSizeOverride)
        {
            if ((typographyProperties & 1) == 0)
            {
                initialAutoSize = label.enableAutoSizing; initialSize = label.fontSize;
                initialMinimumSize = label.fontSizeMin; initialMaximumSize = label.fontSizeMax;
            }
            typographyProperties |= 1;
            label.enableAutoSizing = true;
            label.fontSizeMin = Mathf.Max(1, LanguageSetting(language, englishMinimumSize, japaneseMinimumSize, simplifiedChineseMinimumSize, traditionalChineseMinimumSize));
            label.fontSizeMax = Mathf.Max(label.fontSizeMin, LanguageSetting(language, englishMaximumSize, japaneseMaximumSize, simplifiedChineseMaximumSize, traditionalChineseMaximumSize));
        }
        if (marginOverride)
        { if ((typographyProperties & 2) == 0) initialMargin = label.margin; typographyProperties |= 2; label.margin = LanguageSetting(language, englishMargin, japaneseMargin, simplifiedChineseMargin, traditionalChineseMargin); }
        if (verticalAlignmentOverride)
        { if ((typographyProperties & 4) == 0) initialVerticalAlignment = label.verticalAlignment; typographyProperties |= 4; label.verticalAlignment = LanguageSetting(language, englishVerticalAlignment, japaneseVerticalAlignment, simplifiedChineseVerticalAlignment, traditionalChineseVerticalAlignment); }
        if (wrappingOverride)
        { if ((typographyProperties & 8) == 0) initialWrappingMode = label.textWrappingMode; typographyProperties |= 8; label.textWrappingMode = LanguageSetting(language, englishWrappingMode, japaneseWrappingMode, simplifiedChineseWrappingMode, traditionalChineseWrappingMode); }
        if (lineSpacingOverride)
        { if ((typographyProperties & 16) == 0) initialLineSpacing = label.lineSpacing; typographyProperties |= 16; label.lineSpacing = LanguageSetting(language, englishLineSpacing, japaneseLineSpacing, simplifiedChineseLineSpacing, traditionalChineseLineSpacing); }
        if (overflowOverride)
        { if ((typographyProperties & 32) == 0) initialOverflowMode = label.overflowMode; typographyProperties |= 32; label.overflowMode = LanguageSetting(language, englishOverflowMode, japaneseOverflowMode, simplifiedChineseOverflowMode, traditionalChineseOverflowMode); }
        if (anchoredPositionOverride)
        {
            if ((typographyProperties & 64) == 0) initialAnchoredPosition = label.rectTransform.anchoredPosition;
            typographyProperties |= 64; label.rectTransform.anchoredPosition = LanguageSetting(language, englishAnchoredPosition, japaneseAnchoredPosition, simplifiedChineseAnchoredPosition, traditionalChineseAnchoredPosition);
        }
        if (sizeDeltaOverride)
        {
            if ((typographyProperties & 128) == 0) initialSizeDelta = label.rectTransform.sizeDelta;
            typographyProperties |= 128; label.rectTransform.sizeDelta = LanguageSetting(language, initialSizeDelta, japaneseSizeDelta, simplifiedChineseSizeDelta, traditionalChineseSizeDelta);
        }
    }

    static T LanguageSetting<T>(string language, T english, T japanese, T simplified, T traditional)
        => language == "ja" ? japanese : language == "zh-Hans" ? simplified
            : language == "zh-Hant" ? traditional : english;

    void RestoreTypography()
    {
        if (!label || typographyProperties == 0) return;
        if ((typographyProperties & 1) != 0)
        {
            label.enableAutoSizing = initialAutoSize; label.fontSize = initialSize;
            label.fontSizeMin = initialMinimumSize; label.fontSizeMax = initialMaximumSize;
        }
        if ((typographyProperties & 2) != 0) label.margin = initialMargin;
        if ((typographyProperties & 4) != 0) label.verticalAlignment = initialVerticalAlignment;
        if ((typographyProperties & 8) != 0) label.textWrappingMode = initialWrappingMode;
        if ((typographyProperties & 16) != 0) label.lineSpacing = initialLineSpacing;
        if ((typographyProperties & 32) != 0) label.overflowMode = initialOverflowMode;
        if ((typographyProperties & 64) != 0) label.rectTransform.anchoredPosition = initialAnchoredPosition;
        if ((typographyProperties & 128) != 0) label.rectTransform.sizeDelta = initialSizeDelta;
        typographyProperties = 0;
        typographyLanguage = null;
    }

    static bool HasVisibleCharacters(TMP_FontAsset font, string visible, out uint[] missing)
    {
        // Populate only the selected font. Global/default fallbacks are checked without mutation.
        if (font.HasCharacters(visible, out missing, false, true)) return true;
        return font.HasCharacters(visible, out missing, true, false);
    }

    static readonly HashSet<string> MarkupTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "align", "allcaps", "alpha", "b", "br", "color", "cspace", "font", "font-weight", "gradient", "i", "indent",
        "line-height", "line-indent", "link", "lowercase", "margin", "margin-left", "margin-right", "mark", "mspace",
        "nobr", "noparse", "page", "pos", "rotate", "s", "size", "smallcaps", "space", "sprite", "strikethrough",
        "style", "sub", "sup", "u", "uppercase", "voffset", "width"
    };

    // Exclude supported TMP markup. Unknown tags and noparse contents remain visible.
    public static string VisibleCharacters(string text, bool richText = true)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var visible = new StringBuilder(text.Length);
        bool noParse = false;
        for (int i = 0; i < text.Length; i++)
        {
            if (richText && text[i] == '<')
            {
                int end = text.IndexOf('>', i + 1);
                if (end > i)
                {
                    string content = text.Substring(i + 1, end - i - 1);
                    bool closing = content.StartsWith("/", StringComparison.Ordinal);
                    string tag = closing ? content.Substring(1) : content;
                    int nameEnd = tag.IndexOfAny(new[] { '=', ' ', '\t', '/' });
                    if (nameEnd >= 0) tag = tag.Substring(0, nameEnd);
                    bool shortColor = tag.Length == 7 || tag.Length == 9;
                    if (shortColor)
                    {
                        shortColor = tag[0] == '#';
                        for (int h = 1; shortColor && h < tag.Length; h++) shortColor = Uri.IsHexDigit(tag[h]);
                    }
                    bool noParseTag = string.Equals(tag, "noparse", StringComparison.OrdinalIgnoreCase);
                    if ((!noParse && (MarkupTags.Contains(tag) || shortColor)) || (noParse && closing && noParseTag))
                    {
                        if (noParseTag) noParse = !closing;
                        i = end;
                        continue;
                    }
                }
            }
            if (!char.IsControl(text[i])) visible.Append(text[i]);
        }
        return visible.ToString();
    }
}

public static class PandaLocale
{
    [Serializable] sealed class Translation { public string key = "", text = ""; }
    [Serializable] sealed class Language
    {
        public string code = "", fontResource = "";
        public Translation[] entries = Array.Empty<Translation>();
    }
    [Serializable] sealed class Catalog { public Language[] languages = Array.Empty<Language>(); }

    public sealed class LanguageInfo
    {
        public string Code { get; }
        public string NativeName { get; }
        public string CultureName { get; }
        internal LanguageInfo(string code, string name, string culture) { Code = code; NativeName = name; CultureName = culture; }
    }

    public enum TranslationStatus { KoreanSource, Translated, MissingTranslation, TranslationFormatError, KoreanFormatError }
    public sealed class LocalizationResult
    {
        public string Text { get; internal set; }
        public string Language { get; internal set; }
        public string Key { get; internal set; }
        public TranslationStatus Status { get; internal set; }
        public bool CultureUnavailable { get; internal set; }
        public bool UsedInvariantCulture { get; internal set; }
        public string FormatError { get; internal set; }
        public string RenderedLanguage => Status == TranslationStatus.Translated ? Language : "ko";
    }

    // Observe the real Text/Format lookups made by a pure current-model display callback.
    // A FormatResult is captured by reference so its final format/fallback status remains observable.
    public sealed class TranslationCapture : IDisposable
    {
        readonly TranslationCapture previous;
        readonly List<LocalizationResult> results = new List<LocalizationResult>();
        bool disposed;
        internal TranslationCapture(TranslationCapture previous) { this.previous = previous; }
        public LocalizationResult[] Results => results.ToArray();
        internal void Record(LocalizationResult result)
        {
            results.Add(result);
            previous?.Record(result);
        }
        public void Dispose()
        {
            if (disposed) return;
            if (!ReferenceEquals(activeCapture, this))
                throw new InvalidOperationException("PandaLocale translation captures must be disposed in reverse order.");
            activeCapture = previous;
            disposed = true;
        }
    }
    static TranslationCapture activeCapture;
    static int koreanSourceRenderDepth;
    static int DisplayLanguageIndex => koreanSourceRenderDepth == 0 ? state.Active : 0;
    public static TranslationCapture CaptureResults()
    {
        var capture = new TranslationCapture(activeCapture);
        activeCapture = capture;
        return capture;
    }

    // No preference change, locale notification or translated model mutation occurs in this scope.
    internal static string RenderKoreanSource(Func<string> display)
    {
        koreanSourceRenderDepth++;
        try { return display?.Invoke() ?? string.Empty; }
        finally { koreanSourceRenderDepth--; }
    }

    public interface IPreferenceStore
    {
        string GetString(string key, string defaultValue);
        void SetString(string key, string value);
        void Save();
    }
    sealed class PlayerPreferenceStore : IPreferenceStore
    {
        public string GetString(string key, string defaultValue) => PlayerPrefs.GetString(key, defaultValue);
        public void SetString(string key, string value) { PlayerPrefs.SetString(key, value); }
        public void Save() { PlayerPrefs.Save(); }
    }
    public sealed class MemoryPreferenceStore : IPreferenceStore
    {
        readonly Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
        public int SaveCount { get; private set; }
        public string GetString(string key, string defaultValue) => values.TryGetValue(key, out string value) ? value : defaultValue;
        public void SetString(string key, string value) { values[key] = value; }
        public void Save() { SaveCount++; }
    }

    public const string PreferenceKey = "Panda.UI.Locale.v1";
    static readonly LanguageInfo[] supported =
    {
        new LanguageInfo("ko", "한국어", "ko-KR"), new LanguageInfo("en", "English", "en-US"),
        new LanguageInfo("ja", "日本語", "ja-JP"), new LanguageInfo("zh-Hans", "简体中文", "zh-CN"),
        new LanguageInfo("zh-Hant", "繁體中文", "zh-TW")
    };
    public static IReadOnlyList<LanguageInfo> Languages { get; } = Array.AsReadOnly(supported);

    sealed class State
    {
        internal readonly IPreferenceStore Preferences;
        internal readonly Func<string, CultureInfo> CultureResolver;
        internal readonly Func<string, TMP_FontAsset> FontResolver;
        internal readonly Dictionary<string, string>[] Values = new Dictionary<string, string>[supported.Length];
        internal readonly string[] FontResources = new string[supported.Length];
        internal readonly TMP_FontAsset[] Fonts = new TMP_FontAsset[supported.Length];
        internal readonly bool[] FontLoaded = new bool[supported.Length];
        internal PandaLocalizedFontCatalog FontCatalog;
        internal bool FontCatalogLoaded;
        internal bool Loaded;
        internal int Active;
        internal State(IPreferenceStore preferences, Func<string, CultureInfo> cultureResolver = null, Func<string, TMP_FontAsset> fontResolver = null)
        {
            Preferences = preferences;
            CultureResolver = cultureResolver ?? new Func<string, CultureInfo>(CultureInfo.GetCultureInfo);
            FontResolver = fontResolver;
            for (int i = 0; i < Values.Length; i++) Values[i] = new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }
    static State state = new State(new PlayerPreferenceStore());
    public static event Action Changed;
    public static string Current { get { Ensure(); return supported[DisplayLanguageIndex].Code; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetState() { state = new State(new PlayerPreferenceStore()); Changed = null; activeCapture = null; koreanSourceRenderDepth = 0; }

    static int Find(string code)
    {
        for (int i = 0; i < supported.Length; i++)
            if (string.Equals(supported[i].Code, code, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    static void Ensure()
    {
        if (state.Loaded) return;
        state.Loaded = true;
        var raw = Resources.Load<TextAsset>("PandaLocale");
        if (raw)
        {
            try
            {
                var catalog = JsonUtility.FromJson<Catalog>(raw.text);
                if (catalog?.languages != null)
                    foreach (var language in catalog.languages)
                    {
                        if (language == null) continue;
                        int index = Find(language.code);
                        if (index < 0) continue;
                        state.FontResources[index] = language.fontResource;
                        if (language.entries == null) continue;
                        foreach (var entry in language.entries)
                            if (entry != null && !string.IsNullOrWhiteSpace(entry.key) && !string.IsNullOrWhiteSpace(entry.text))
                                state.Values[index][entry.key] = entry.text;
                    }
            }
            catch (ArgumentException ex) { Debug.LogWarning("PandaLocale catalog could not be read: " + ex.Message); }
        }
        int saved = Find(state.Preferences.GetString(PreferenceKey, "ko"));
        state.Active = saved < 0 ? 0 : saved;
    }

    public static bool SetLanguage(string code, bool remember = true)
    {
        Ensure();
        int index = Find(code);
        if (index < 0) return false;
        string canonical = supported[index].Code;
        if (remember && !string.Equals(state.Preferences.GetString(PreferenceKey, string.Empty), canonical, StringComparison.Ordinal))
        {
            state.Preferences.SetString(PreferenceKey, canonical);
            state.Preferences.Save();
        }
        if (state.Active == index) return true;
        state.Active = index;
        Changed?.Invoke();
        return true;
    }

    public static void ReloadPreferences()
    {
        Ensure();
        int saved = Find(state.Preferences.GetString(PreferenceKey, "ko"));
        SetLanguage(supported[saved < 0 ? 0 : saved].Code, false);
    }

    public static void NextLanguage() { Ensure(); SetLanguage(supported[(state.Active + 1) % supported.Length].Code); }

    // Pure catalog availability for an explicit display variant; does not change selection.
    public static bool HasTranslation(string languageCode, string key)
    {
        Ensure();
        int index = Find(languageCode);
        return index >= 0 && !string.IsNullOrEmpty(key) && state.Values[index].ContainsKey(key);
    }

    public static LocalizationResult GetText(string key, string korean)
    {
        Ensure();
        int language = DisplayLanguageIndex;
        bool translated = language != 0 && key != null && state.Values[language].TryGetValue(key, out _);
        var result = new LocalizationResult
        {
            Text = translated ? state.Values[language][key] : korean ?? string.Empty,
            Language = supported[language].Code,
            Key = key,
            Status = language == 0 ? TranslationStatus.KoreanSource : translated ? TranslationStatus.Translated : TranslationStatus.MissingTranslation
        };
        activeCapture?.Record(result);
        return result;
    }

    public static string Text(string key, string korean) => GetText(key, korean).Text;

    public static LocalizationResult FormatResult(string key, string korean, params object[] args)
    {
        var result = GetText(key, korean);
        args = args ?? Array.Empty<object>();
        CultureInfo culture;
        try
        {
            culture = state.CultureResolver(supported[DisplayLanguageIndex].CultureName);
            if (culture == null) throw new CultureNotFoundException();
        }
        catch (ArgumentException)
        {
            culture = CultureInfo.InvariantCulture;
            result.CultureUnavailable = result.UsedInvariantCulture = true;
        }
        try { result.Text = string.Format(culture, result.Text, args); }
        catch (FormatException ex)
        {
            result.Status = result.Status == TranslationStatus.Translated ? TranslationStatus.TranslationFormatError : TranslationStatus.KoreanFormatError;
            result.FormatError = ex.Message;
            result.UsedInvariantCulture = true;
            try { result.Text = string.Format(CultureInfo.InvariantCulture, korean ?? string.Empty, args); }
            catch (FormatException fallback)
            {
                result.Text = korean ?? string.Empty;
                result.Status = TranslationStatus.KoreanFormatError;
                result.FormatError += " / Korean source: " + fallback.Message;
            }
        }
        return result;
    }

    public static string Format(string key, string korean, params object[] args) => FormatResult(key, korean, args).Text;

    internal static string RenderKoreanSource(string korean, object[] args)
    {
        if (args == null || args.Length == 0) return korean ?? string.Empty;
        try { return string.Format(CultureInfo.InvariantCulture, korean ?? string.Empty, args); }
        catch (FormatException) { return korean ?? string.Empty; }
    }

    public static TMP_FontAsset FontForLanguage(string code)
    {
        Ensure();
        int index = Find(code);
        if (index < 0) return null;
        if (!state.FontLoaded[index])
        {
            string resource = state.FontResources[index];
            state.Fonts[index] = state.FontResolver != null ? state.FontResolver(supported[index].Code)
                : string.IsNullOrWhiteSpace(resource) ? null : Resources.Load<TMP_FontAsset>(resource);
            state.FontLoaded[index] = true;
        }
        return state.Fonts[index];
    }
    public static TMP_FontAsset FontForCurrentLanguage() => FontForLanguage(Current);

    // A label's authored Korean role selects the Japanese display face; language
    // previews resolve the same role to disposable fonts rather than asset mutation.
    public static TMP_FontAsset FontForSourceLanguage(string code, TMP_FontAsset sourceFont)
    {
        if ((code != "ja" && code != "zh-Hans" && code != "zh-Hant") || !sourceFont) return null;
        Ensure();
        if (!state.FontCatalogLoaded)
        {
            state.FontCatalog = Resources.Load<PandaLocalizedFontCatalog>("PandaLocalizedFonts");
            state.FontCatalogLoaded = true;
        }
        var mapped = state.FontCatalog ? state.FontCatalog.SelectForLanguage(sourceFont, code) : null;
        if (!mapped) return null;
        return state.FontResolver != null ? state.FontResolver(code + "-display") : mapped;
    }

    // Preview state, listeners and preferences are isolated from the production selection.
    public static IDisposable BeginPreview(string language = "ko", IPreferenceStore preferences = null,
        Func<string, CultureInfo> cultureResolver = null, Func<string, TMP_FontAsset> fontResolver = null)
    {
        var scope = new PreviewScope(state, Changed);
        state = new State(preferences ?? new MemoryPreferenceStore(), cultureResolver, fontResolver);
        scope.OwnedState = state;
        Changed = null;
        try
        {
            Ensure();
            if (language != null) SetLanguage(language, false);
            return scope;
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }

    sealed class PreviewScope : IDisposable
    {
        readonly State previous;
        readonly Action previousChanged;
        internal State OwnedState;
        bool disposed;
        internal PreviewScope(State previous, Action previousChanged) { this.previous = previous; this.previousChanged = previousChanged; }
        public void Dispose()
        {
            if (disposed) return;
            if (!ReferenceEquals(state, OwnedState)) throw new InvalidOperationException("PandaLocale previews must be disposed in reverse order.");
            state = previous;
            Changed = previousChanged;
            disposed = true;
        }
    }
}
