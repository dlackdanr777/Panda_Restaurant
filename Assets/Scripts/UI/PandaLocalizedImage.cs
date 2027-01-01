using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

// Keeps the original model sprite separate from the language-specific display.
[DisallowMultipleComponent]
public sealed class PandaLocalizedImage : MonoBehaviour
{
    [SerializeField] Image image;
    [SerializeField] SpriteRenderer spriteRenderer;
    [SerializeField] Sprite koreanSprite;
    [SerializeField] Sprite englishSprite;
    [SerializeField] Sprite japaneseSprite;
    [SerializeField] Sprite simplifiedChineseSprite;
    [SerializeField] Sprite traditionalChineseSprite;
    [SerializeField] GameObject[] englishHiddenOverlays = System.Array.Empty<GameObject>();
    [Tooltip("When empty, Japanese uses the existing legacy-lettering overlay list.")]
    [SerializeField] GameObject[] japaneseHiddenOverlays = System.Array.Empty<GameObject>();
    [Tooltip("When empty, uses the existing legacy-lettering overlay list.")]
    [SerializeField] GameObject[] simplifiedChineseHiddenOverlays = System.Array.Empty<GameObject>();
    [Tooltip("When empty, uses the existing legacy-lettering overlay list.")]
    [SerializeField] GameObject[] traditionalChineseHiddenOverlays = System.Array.Empty<GameObject>();
    readonly Dictionary<GameObject, bool> originalOverlayStates = new Dictionary<GameObject, bool>();
    static PandaLocalizedSpriteCatalog catalog;
    public Sprite SourceSprite => koreanSprite;

    static Sprite FindEnglish(Sprite source)
        => FindVariant(source, "en");

    static Sprite FindJapanese(Sprite source)
        => FindVariant(source, "ja");

    static Sprite FindSimplifiedChinese(Sprite source) => FindVariant(source, "zh-Hans");
    static Sprite FindTraditionalChinese(Sprite source) => FindVariant(source, "zh-Hant");

    static Sprite FindVariant(Sprite source, string language)
    {
        if (!catalog) catalog = Resources.Load<PandaLocalizedSpriteCatalog>("PandaLocalizedSprites");
        return catalog ? catalog.ForLanguage(source, language) : null;
    }

    public static Sprite ForCurrentLanguage(Sprite source)
    {
        Sprite variant = FindVariant(source, PandaLocale.Current);
        return variant ? variant : source;
    }

    public static void SetSprite(Image target, Sprite source)
    {
        if (!target) return;
        var binding = target.GetComponent<PandaLocalizedImage>();
        Sprite english = FindEnglish(source);
        Sprite japanese = FindJapanese(source);
        Sprite simplified = FindSimplifiedChinese(source);
        Sprite traditional = FindTraditionalChinese(source);
        if (!binding && !english && !japanese && !simplified && !traditional) { target.sprite = source; return; }
        if (!binding) binding = target.gameObject.AddComponent<PandaLocalizedImage>();
        binding.Bind(target, source, english, japanese, simplified, traditional);
    }

    public static void SetSprite(SpriteRenderer target, Sprite source)
    {
        if (!target) return;
        var binding = target.GetComponent<PandaLocalizedImage>();
        Sprite english = FindEnglish(source);
        Sprite japanese = FindJapanese(source);
        Sprite simplified = FindSimplifiedChinese(source);
        Sprite traditional = FindTraditionalChinese(source);
        if (!binding && !english && !japanese && !simplified && !traditional) { target.sprite = source; return; }
        if (!binding) binding = target.gameObject.AddComponent<PandaLocalizedImage>();
        binding.image = null; binding.spriteRenderer = target;
        binding.koreanSprite = source; binding.englishSprite = english; binding.japaneseSprite = japanese;
        binding.simplifiedChineseSprite = simplified; binding.traditionalChineseSprite = traditional;
        if (binding.isActiveAndEnabled) binding.Subscribe();
        binding.Refresh();
    }

    public void Bind(Image target, Sprite source, Sprite english, Sprite japanese = null,
        Sprite simplifiedChinese = null, Sprite traditionalChinese = null)
    {
        image = target; spriteRenderer = null; koreanSprite = source; englishSprite = english;
        japaneseSprite = japanese ? japanese : FindJapanese(source);
        simplifiedChineseSprite = simplifiedChinese ? simplifiedChinese : FindSimplifiedChinese(source);
        traditionalChineseSprite = traditionalChinese ? traditionalChinese : FindTraditionalChinese(source);
        if (isActiveAndEnabled) Subscribe();
        Refresh();
    }

    void OnEnable()
    {
        if (!image && !spriteRenderer) { image = GetComponent<Image>(); spriteRenderer = GetComponent<SpriteRenderer>(); }
        if (!koreanSprite) koreanSprite = image ? image.sprite : spriteRenderer ? spriteRenderer.sprite : null;
        if (!englishSprite) englishSprite = FindEnglish(koreanSprite);
        if (!japaneseSprite) japaneseSprite = FindJapanese(koreanSprite);
        if (!simplifiedChineseSprite) simplifiedChineseSprite = FindSimplifiedChinese(koreanSprite);
        if (!traditionalChineseSprite) traditionalChineseSprite = FindTraditionalChinese(koreanSprite);
        Subscribe(); Refresh();
    }
    void Subscribe() { PandaLocale.Changed -= Refresh; PandaLocale.Changed += Refresh; }
    void OnDisable() { PandaLocale.Changed -= Refresh; }
    void OnDestroy() { PandaLocale.Changed -= Refresh; }
    public void Refresh()
    {
        Sprite sprite = PandaLocale.Current == "en" && englishSprite ? englishSprite
            : PandaLocale.Current == "ja" && japaneseSprite ? japaneseSprite
            : PandaLocale.Current == "zh-Hans" && simplifiedChineseSprite ? simplifiedChineseSprite
            : PandaLocale.Current == "zh-Hant" && traditionalChineseSprite ? traditionalChineseSprite : koreanSprite;
        if (image) image.sprite = sprite;
        if (spriteRenderer) spriteRenderer.sprite = sprite;
        Remember(englishHiddenOverlays);
        Remember(japaneseHiddenOverlays);
        Remember(simplifiedChineseHiddenOverlays);
        Remember(traditionalChineseHiddenOverlays);
        var hidden = PandaLocale.Current == "en" && englishSprite ? englishHiddenOverlays
            : PandaLocale.Current == "ja" && japaneseSprite
                ? (japaneseHiddenOverlays.Length > 0 ? japaneseHiddenOverlays : englishHiddenOverlays)
            : PandaLocale.Current == "zh-Hans" && simplifiedChineseSprite
                ? (simplifiedChineseHiddenOverlays.Length > 0 ? simplifiedChineseHiddenOverlays : englishHiddenOverlays)
            : PandaLocale.Current == "zh-Hant" && traditionalChineseSprite
                ? (traditionalChineseHiddenOverlays.Length > 0 ? traditionalChineseHiddenOverlays : englishHiddenOverlays)
                : System.Array.Empty<GameObject>();
        foreach (var original in originalOverlayStates)
            if (original.Key) original.Key.SetActive(original.Value && System.Array.IndexOf(hidden, original.Key) < 0);
    }

    void Remember(GameObject[] overlays)
    {
        foreach (var overlay in overlays)
            if (overlay && !originalOverlayStates.ContainsKey(overlay)) originalOverlayStates.Add(overlay, overlay.activeSelf);
    }
}
