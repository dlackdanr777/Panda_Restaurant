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

    public void Bind(TMP_Text text, string id, Func<string> render, TMP_FontAsset sourceFont = null, Material sourceMaterial = null)
    {
        if (target != text || !originalFont)
        {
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
    public void Refresh()
    {
        if (!target || display == null) return;
        LastText = display() ?? string.Empty;
        target.text = LastText;
        var typography = target.GetComponent<PandaLocalizedLabel>();
        if (!typography) { typography = target.gameObject.AddComponent<PandaLocalizedLabel>(); typography.Unbind(); }
        TMP_FontAsset selectedFont = typography.SelectLanguageFont(originalFont, PandaLocale.Current == "en");
        Material selectedMaterial = selectedFont == originalFont ? originalMaterial : (selectedFont ? selectedFont.material : originalMaterial);
        if (selectedFont && target.font != selectedFont) target.font = selectedFont;
        if (selectedMaterial && target.fontSharedMaterial != selectedMaterial) target.fontSharedMaterial = selectedMaterial;
        // Keep the text resolver as the only language subscriber and text owner.
        typography.ApplyResolverTypography(target, PandaLocale.Current == "en");
    }
}
