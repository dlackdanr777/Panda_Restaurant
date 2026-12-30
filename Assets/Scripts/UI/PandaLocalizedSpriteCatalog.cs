using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Panda Restaurant/Localized Sprite Catalog")]
public sealed class PandaLocalizedSpriteCatalog : ScriptableObject
{
    [Serializable] public struct Variant
    {
        public Sprite source;
        public Sprite english;
    }
    [SerializeField] Variant[] variants = Array.Empty<Variant>();

    public Sprite EnglishFor(Sprite source)
    {
        if (!source) return null;
        foreach (var variant in variants)
            if (variant.source == source) return variant.english;
        return null;
    }
}
