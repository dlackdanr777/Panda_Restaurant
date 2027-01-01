using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Panda Restaurant/Localized Sprite Catalog")]
public sealed class PandaLocalizedSpriteCatalog : ScriptableObject
{
    [Serializable] public struct Variant
    {
        public Sprite source;
        public Sprite english;
        public Sprite japanese;
        public Sprite simplifiedChinese;
        public Sprite traditionalChinese;
    }
    [SerializeField] Variant[] variants = Array.Empty<Variant>();

    public Sprite EnglishFor(Sprite source)
        => ForLanguage(source, "en");

    public Sprite JapaneseFor(Sprite source)
        => ForLanguage(source, "ja");

    public Sprite ForLanguage(Sprite source, string language)
    {
        if (!source) return null;
        foreach (var variant in variants)
            if (variant.source == source)
                return language == "en" ? variant.english : language == "ja" ? variant.japanese
                    : language == "zh-Hans" ? variant.simplifiedChinese
                    : language == "zh-Hant" ? variant.traditionalChinese : null;
        return null;
    }

    public bool HasVariant(Sprite source)
        => EnglishFor(source) || JapaneseFor(source)
            || ForLanguage(source, "zh-Hans") || ForLanguage(source, "zh-Hant");
}
