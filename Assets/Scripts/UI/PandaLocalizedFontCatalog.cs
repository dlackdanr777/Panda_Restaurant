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
    }

    [SerializeField] List<Entry> entries = new List<Entry>();
    public IReadOnlyList<Entry> Entries => entries;

    public static bool IsSameSource(TMP_FontAsset actual, TMP_FontAsset configured)
        => actual && configured && (actual == configured || actual.sourceFontFile
            && configured.sourceFontFile && actual.sourceFontFile == configured.sourceFontFile);

    public TMP_FontAsset SelectJapanese(TMP_FontAsset source)
    {
        if (!source || entries == null) return null;
        foreach (var entry in entries)
            if (entry != null && entry.sourceFont == source && entry.japaneseFont)
                return entry.japaneseFont;
        foreach (var entry in entries)
            if (entry != null && entry.japaneseFont && IsSameSource(source, entry.sourceFont))
                return entry.japaneseFont;
        return null;
    }
}
