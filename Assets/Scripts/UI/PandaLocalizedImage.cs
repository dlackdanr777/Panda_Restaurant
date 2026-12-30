using UnityEngine;
using UnityEngine.UI;

// Keeps the original model sprite separate from the language-specific display.
[DisallowMultipleComponent]
public sealed class PandaLocalizedImage : MonoBehaviour
{
    [SerializeField] Image image;
    [SerializeField] SpriteRenderer spriteRenderer;
    [SerializeField] Sprite koreanSprite;
    [SerializeField] Sprite englishSprite;
    [SerializeField] GameObject[] englishHiddenOverlays = System.Array.Empty<GameObject>();
    bool[] originalOverlayStates;
    static PandaLocalizedSpriteCatalog catalog;
    public Sprite SourceSprite => koreanSprite;

    static Sprite FindEnglish(Sprite source)
    {
        if (!catalog) catalog = Resources.Load<PandaLocalizedSpriteCatalog>("PandaLocalizedSprites");
        return catalog ? catalog.EnglishFor(source) : null;
    }

    public static Sprite ForCurrentLanguage(Sprite source)
    {
        Sprite english = PandaLocale.Current == "en" ? FindEnglish(source) : null;
        return english ? english : source;
    }

    public static void SetSprite(Image target, Sprite source)
    {
        if (!target) return;
        var binding = target.GetComponent<PandaLocalizedImage>();
        Sprite english = FindEnglish(source);
        if (!binding && !english) { target.sprite = source; return; }
        if (!binding) binding = target.gameObject.AddComponent<PandaLocalizedImage>();
        binding.Bind(target, source, english);
    }

    public static void SetSprite(SpriteRenderer target, Sprite source)
    {
        if (!target) return;
        var binding = target.GetComponent<PandaLocalizedImage>();
        Sprite english = FindEnglish(source);
        if (!binding && !english) { target.sprite = source; return; }
        if (!binding) binding = target.gameObject.AddComponent<PandaLocalizedImage>();
        binding.image = null; binding.spriteRenderer = target;
        binding.koreanSprite = source; binding.englishSprite = english;
        if (binding.isActiveAndEnabled) binding.Subscribe();
        binding.Refresh();
    }

    public void Bind(Image target, Sprite source, Sprite english)
    {
        image = target; spriteRenderer = null; koreanSprite = source; englishSprite = english;
        if (isActiveAndEnabled) Subscribe();
        Refresh();
    }

    void OnEnable()
    {
        if (!image && !spriteRenderer) { image = GetComponent<Image>(); spriteRenderer = GetComponent<SpriteRenderer>(); }
        if (!koreanSprite) koreanSprite = image ? image.sprite : spriteRenderer ? spriteRenderer.sprite : null;
        if (!englishSprite) englishSprite = FindEnglish(koreanSprite);
        Subscribe(); Refresh();
    }
    void Subscribe() { PandaLocale.Changed -= Refresh; PandaLocale.Changed += Refresh; }
    void OnDisable() { PandaLocale.Changed -= Refresh; }
    void OnDestroy() { PandaLocale.Changed -= Refresh; }
    public void Refresh()
    {
        Sprite sprite = PandaLocale.Current == "en" && englishSprite ? englishSprite : koreanSprite;
        if (image) image.sprite = sprite;
        if (spriteRenderer) spriteRenderer.sprite = sprite;
        if (originalOverlayStates == null || originalOverlayStates.Length != englishHiddenOverlays.Length)
        {
            originalOverlayStates = new bool[englishHiddenOverlays.Length];
            for (int i = 0; i < englishHiddenOverlays.Length; i++)
                originalOverlayStates[i] = englishHiddenOverlays[i] && englishHiddenOverlays[i].activeSelf;
        }
        for (int i = 0; i < englishHiddenOverlays.Length; i++)
            if (englishHiddenOverlays[i]) englishHiddenOverlays[i].SetActive(PandaLocale.Current != "en" && originalOverlayStates[i]);
    }
}
