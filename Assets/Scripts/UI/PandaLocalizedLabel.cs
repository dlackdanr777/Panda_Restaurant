using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// Explicit Inspector bindings only. No scene scans, Update, or generated UI.
[DisallowMultipleComponent]
public sealed class PandaLocalizedLabel : MonoBehaviour
{
    [SerializeField] TMP_Text label;
    [SerializeField] string key;
    [SerializeField] Button cycle;
    string source, rendered, appliedLanguage;
    TMP_FontAsset initialFont, appliedFont;
    Material initialMaterial;
    bool initialized;
    void OnEnable()
    {
        if (!label) return;
        if (!initialized)
        {
            source = label.text;
            initialFont = label.font;
            initialMaterial = label.fontSharedMaterial;
            initialized = true;
        }
        PandaLocale.Changed -= ApplyLanguage;
        PandaLocale.Changed += ApplyLanguage;
        if (cycle)
        {
            cycle.onClick.RemoveListener(Next);
            cycle.onClick.AddListener(Next);
        }
        ApplyLanguage();
    }
    void Next() { PandaLocale.NextLanguage(); }
    void OnDisable()
    {
        PandaLocale.Changed -= ApplyLanguage;
        if (cycle) cycle.onClick.RemoveListener(Next);
    }
    void ApplyLanguage()
    {
        if (!label || (label.text != source && label.text != rendered)) return;
        if (rendered != null && label.text == rendered && appliedLanguage == PandaLocale.Current) return;
        string next = PandaLocale.Text(key,source);
        var font = next == source ? initialFont : PandaLocale.FontForCurrentLanguage() ?? initialFont;
        if (font != null && next != source && !font.HasCharacters(next.Replace("\n", "").Replace("\r", ""), out uint[] missing, true, true))
        {
            next = source;
            font = initialFont;
        }
        if (font != null && (label.font == initialFont || label.font == appliedFont) && label.font != font)
        {
            label.font = font;
            label.fontSharedMaterial = font == initialFont ? initialMaterial : font.material;
            appliedFont = font;
        }
        appliedLanguage = PandaLocale.Current; rendered = next;
        if (label.text != next) label.text = next;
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
    const string Preference = "Panda.UI.Locale.v1";
    static readonly Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
    static readonly List<Language> languages = new List<Language>();
    static int active;
    static TMP_FontAsset font;
    public static event Action Changed;
    public static string Current { get { Ensure(); return languages[active].code; } }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetState()
    {
        languages.Clear(); values.Clear(); active = 0; font = null; Changed = null;
    }
    static void Ensure()
    {
        if (languages.Count > 0) return;
        languages.Add(new Language {code="ko"});
        var raw = Resources.Load<TextAsset>("PandaLocale");
        if (!raw) return;
        try
        {
            var catalog = JsonUtility.FromJson<Catalog>(raw.text);
            if (catalog?.languages == null) return;
            foreach (var l in catalog.languages)
                if (l != null && !string.IsNullOrWhiteSpace(l.code) && l.entries != null && Find(l.code)<0)
                    languages.Add(l);
            int saved = Find(PlayerPrefs.GetString(Preference,"ko"));
            Select(saved < 0 ? 0 : saved);
        }
        catch (Exception ex) { Debug.LogException(ex); Select(0); }
    }
    static int Find(string code)
    {
        for (int i=0;i<languages.Count;i++)
            if (string.Equals(languages[i].code,code,StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }
    static void Select(int index)
    {
        active = index; values.Clear();
        var l = languages[index];
        font = string.IsNullOrWhiteSpace(l.fontResource) ? null : Resources.Load<TMP_FontAsset>(l.fontResource);
        foreach (var e in l.entries)
            if (e != null && !string.IsNullOrWhiteSpace(e.key) && !string.IsNullOrWhiteSpace(e.text))
                values[e.key] = e.text;
    }
    public static bool SetLanguage(string code, bool remember = true)
    {
        Ensure();
        int id = Find(code);
        if (id < 0) return false;
        if (remember) PlayerPrefs.SetString(Preference,languages[id].code);
        if (id == active) return true;
        Select(id);
        Changed?.Invoke();
        return true;
    }
    public static void NextLanguage()
    {
        Ensure();
        SetLanguage(languages[(active+1)%languages.Count].code);
    }
    public static string Text(string key, string korean)
    {
        Ensure();
        return key != null && values.TryGetValue(key, out var v) ? v : korean;
    }
    public static string Format(string key, string korean, params object[] args)
    {
        try { return string.Format(System.Globalization.CultureInfo.GetCultureInfo(Current),Text(key,korean),args); }
        catch (ArgumentException) { return string.Format(System.Globalization.CultureInfo.InvariantCulture,korean,args); }
        catch (FormatException) { return string.Format(System.Globalization.CultureInfo.InvariantCulture,korean,args); }
    }
    internal static TMP_FontAsset FontForCurrentLanguage() { Ensure(); return font; }
}
