using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

// Inspector-owned substitutions for authored font roles, independent of translated text.
[CreateAssetMenu(menuName = "Panda Restaurant/Localized Font Catalog")]
public sealed class PandaLocalizedFontCatalog : ScriptableObject
{
    [Serializable]
    public sealed class Entry
    {
        public TMP_FontAsset sourceFont;
        public TMP_FontAsset japaneseFont;
        public TMP_FontAsset simplifiedChineseFont;
        public TMP_FontAsset traditionalChineseFont;
    }

    [SerializeField] List<Entry> entries = new List<Entry>();
    public IReadOnlyList<Entry> Entries => entries;

    public static bool IsSameSource(TMP_FontAsset actual, TMP_FontAsset configured)
        => actual && configured && (actual == configured || actual.sourceFontFile
            && configured.sourceFontFile && actual.sourceFontFile == configured.sourceFontFile);

    public TMP_FontAsset SelectJapanese(TMP_FontAsset source)
        => SelectForLanguage(source, "ja");

    public TMP_FontAsset SelectForLanguage(TMP_FontAsset source, string language)
    {
        if (!source || entries == null) return null;
        foreach (var entry in entries)
            if (entry != null && entry.sourceFont == source && ForLanguage(entry, language))
                return ForLanguage(entry, language);
        foreach (var entry in entries)
            if (entry != null && ForLanguage(entry, language) && IsSameSource(source, entry.sourceFont))
                return ForLanguage(entry, language);
        return null;
    }

    static TMP_FontAsset ForLanguage(Entry entry, string language)
        => language == "ja" ? entry.japaneseFont
            : language == "zh-Hans" ? entry.simplifiedChineseFont
            : language == "zh-Hant" ? entry.traditionalChineseFont : null;
}
