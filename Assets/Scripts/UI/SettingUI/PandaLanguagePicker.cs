using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

// The list is a normal editable prefab. Each native name uses its own language font.
[DisallowMultipleComponent]
public sealed class PandaLanguagePicker : MonoBehaviour
{
    [Serializable]
    public sealed class Option
    {
        public string code;
        public Button button;
        public TMP_Text nativeName;
        public GameObject selected;
        public TMP_FontAsset fontOverride;
        [NonSerialized] internal UnityAction callback;
    }

    [SerializeField] PandaLocalizedLabel title;
    [SerializeField] PandaLocalizedLabel closeLabel;
    [SerializeField] Button closeButton;
    [SerializeField] Button backdrop;
    [SerializeField] Option[] options = Array.Empty<Option>();

    public Option[] Options => options;
    public Button CloseButton => closeButton;

    void OnEnable() { Refresh(); }
    void OnDisable() { Unsubscribe(); }

    public void Refresh()
    {
        Unsubscribe();
        if (title) title.Refresh();
        if (closeLabel) closeLabel.Refresh();
        if (closeButton) closeButton.onClick.AddListener(Close);
        if (backdrop) backdrop.onClick.AddListener(Close);
        PandaLocale.Changed += RefreshSelection;
        foreach (var option in options)
        {
            if (option == null) continue;
            string code = option.code;
            option.callback = () => SelectLanguage(code);
            if (option.button) option.button.onClick.AddListener(option.callback);
            foreach (var language in PandaLocale.Languages)
            {
                if (!string.Equals(language.Code, code, StringComparison.Ordinal)) continue;
                if (option.nativeName)
                {
                    option.nativeName.text = language.NativeName;
                    var font = option.fontOverride ? option.fontOverride : PandaLocale.FontForLanguage(code);
                    if (font)
                    {
                        option.nativeName.font = font;
                        option.nativeName.fontSharedMaterial = font.material;
                    }
                }
                break;
            }
        }
        RefreshSelection();
    }

    void Unsubscribe()
    {
        PandaLocale.Changed -= RefreshSelection;
        if (closeButton) closeButton.onClick.RemoveListener(Close);
        if (backdrop) backdrop.onClick.RemoveListener(Close);
        foreach (var option in options)
            if (option != null && option.button && option.callback != null)
                option.button.onClick.RemoveListener(option.callback);
    }

    void RefreshSelection()
    {
        if (title) title.Refresh();
        if (closeLabel) closeLabel.Refresh();
        foreach (var option in options)
            if (option != null && option.selected)
                option.selected.SetActive(string.Equals(option.code, PandaLocale.Current, StringComparison.Ordinal));
    }

    public bool SelectLanguage(string code)
    {
        if (!PandaLocale.SetLanguage(code)) return false;
        Close();
        return true;
    }

    public void Open()
    {
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        Refresh();
    }

    public void Close() { gameObject.SetActive(false); Unsubscribe(); }
}
