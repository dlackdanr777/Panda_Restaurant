using System;
using TMPro;
using UnityEngine;

// A current-model presentation callback, not a screen/game initialization callback.
[DisallowMultipleComponent]
public sealed class PandaEnglishResolver : MonoBehaviour
{
    [SerializeField] TMP_Text target;
    [SerializeField] string dataIdentifier;
    Func<string> display;
    TMP_FontAsset originalFont;
    Material originalMaterial;
    public string DataIdentifier => dataIdentifier;
    public bool IsBound => display != null;
    public string LastText { get; private set; }
    public string RequestedLanguage { get; private set; }
    public string RenderedLanguage { get; private set; }
    public PandaLocale.LocalizationResult[] LastResults { get; private set; } = Array.Empty<PandaLocale.LocalizationResult>();
    public PandaLocalizedLabel.GlyphCheckStatus GlyphStatus { get; private set; }
    public uint[] MissingCharacters { get; private set; } = Array.Empty<uint>();
    public bool UsedGlyphFallback { get; private set; }
    public int MissingTranslationCount { get; private set; }
    public bool TranslationComplete { get; private set; }
    public bool DisplayedTranslation => TranslationComplete && GlyphStatus == PandaLocalizedLabel.GlyphCheckStatus.Complete && !UsedGlyphFallback;

    public void Bind(TMP_Text text, string id, Func<string> render, TMP_FontAsset sourceFont = null, Material sourceMaterial = null)
    {
        if (target != text || !originalFont)
        {
            RestoreTypography();
            target = text;
            originalFont = sourceFont ? sourceFont : (text ? text.font : null);
            originalMaterial = sourceMaterial ? sourceMaterial : (text ? text.fontSharedMaterial : null);
        }
        dataIdentifier = id;
        display = render;
        if (isActiveAndEnabled) Subscribe();
        Refresh();
    }

    void OnEnable() { Subscribe(); Refresh(); }
    void OnDisable() { PandaLocale.Changed -= Refresh; RestoreTypography(); }
    void OnDestroy() { PandaLocale.Changed -= Refresh; }
    void Subscribe() { PandaLocale.Changed -= Refresh; PandaLocale.Changed += Refresh; }
    public void Unbind() { display = null; PandaLocale.Changed -= Refresh; RestoreTypography(); }
    void RestoreTypography() { if (target) target.GetComponent<PandaLocalizedLabel>()?.RestoreResolverTypography(); }
    static bool HasJapaneseDisplayCharacters(string value)
    {
        foreach (char character in value)
            if (character >= '\u3000' && character <= '\u30ff' || character >= '\u3400' && character <= '\u9fff'
                || character >= '\uf900' && character <= '\ufaff') return true;
        return false;
    }
    public void Refresh()
    {
        if (!target || display == null) return;
        RequestedLanguage = PandaLocale.Current;
        string next;
        using (var capture = PandaLocale.CaptureResults())
        {
            next = display() ?? string.Empty;
            LastResults = capture.Results;
        }
        int translated = 0;
        MissingTranslationCount = 0;
        foreach (var result in LastResults)
        {
            if (result.Status == PandaLocale.TranslationStatus.Translated) translated++;
            else if (RequestedLanguage != "ko") MissingTranslationCount++;
        }
        TranslationComplete = LastResults.Length > 0 && translated == LastResults.Length;
        bool usesRequestedLanguage = RequestedLanguage != "ko" && (translated > 0 || LastResults.Length == 0
            && (RequestedLanguage == "en" || RequestedLanguage == "ja" && HasJapaneseDisplayCharacters(next)));
        RenderedLanguage = translated == 0 ? "ko" : translated == LastResults.Length ? RequestedLanguage : "mixed";
        if (LastResults.Length == 0) RenderedLanguage = RequestedLanguage == "ko" ? "ko" : "untracked";
        var typography = target.GetComponent<PandaLocalizedLabel>();
        if (!typography) { typography = target.gameObject.AddComponent<PandaLocalizedLabel>(); typography.Unbind(); }
        LastText = typography.ApplyResolverContent(target, next, usesRequestedLanguage, translated > 0,
            originalFont, originalMaterial, () => PandaLocale.RenderKoreanSource(display));
        GlyphStatus = typography.GlyphStatus;
        MissingCharacters = typography.MissingCharacters;
        UsedGlyphFallback = typography.UsedGlyphFallback;
        if (UsedGlyphFallback) RenderedLanguage = "ko";
        // Keep the resolver as the only language subscriber and current text owner.
    }
}
