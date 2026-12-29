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

    public enum GlyphCheckStatus { NotChecked, Complete, MissingFont, MissingCharacters, ExternalTextChanged }
    public PandaLocale.LocalizationResult LastResult { get; private set; }
    public GlyphCheckStatus GlyphStatus { get; private set; }
    public uint[] MissingCharacters { get; private set; } = Array.Empty<uint>();
    public bool UsedGlyphFallback { get; private set; }
    public string DataIdentifier { get; private set; }
    public bool DisplayedTranslation => LastResult != null && LastResult.Status == PandaLocale.TranslationStatus.Translated
        && GlyphStatus == GlyphCheckStatus.Complete && !UsedGlyphFallback;

    string source, rendered, appliedLanguage;
    object[] arguments = Array.Empty<object>();
    TMP_FontAsset initialFont, appliedFont;
    Material initialMaterial;
    Button subscribedCycle;
    bool initialized, explicitContent, cycleBindingDisabled;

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
    }

    void Initialize()
    {
        if (initialized || !label) return;
        if (!explicitContent) source = label.text;
        initialFont = label.font;
        initialMaterial = label.fontSharedMaterial;
        initialized = true;
    }

    // For created preview/selector labels; never recapture translated text as Korean.
    public void Bind(TMP_Text target, string translationKey, Button legacyCycle = null)
    {
        RemoveOwnedCycleListener();
        if (label != target)
        {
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
        appliedLanguage = PandaLocale.Current;
        rendered = next;
        if (label.text != next) label.text = next;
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
    public static string Current { get { Ensure(); return supported[state.Active].Code; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetState() { state = new State(new PlayerPreferenceStore()); Changed = null; }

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

    public static LocalizationResult GetText(string key, string korean)
    {
        Ensure();
        bool translated = state.Active != 0 && key != null && state.Values[state.Active].TryGetValue(key, out _);
        return new LocalizationResult
        {
            Text = translated ? state.Values[state.Active][key] : korean ?? string.Empty,
            Language = supported[state.Active].Code,
            Key = key,
            Status = state.Active == 0 ? TranslationStatus.KoreanSource : translated ? TranslationStatus.Translated : TranslationStatus.MissingTranslation
        };
    }

    public static string Text(string key, string korean) => GetText(key, korean).Text;

    public static LocalizationResult FormatResult(string key, string korean, params object[] args)
    {
        var result = GetText(key, korean);
        args = args ?? Array.Empty<object>();
        CultureInfo culture;
        try
        {
            culture = state.CultureResolver(supported[state.Active].CultureName);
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
