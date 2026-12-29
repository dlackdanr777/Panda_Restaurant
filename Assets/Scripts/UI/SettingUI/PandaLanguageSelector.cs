using UnityEngine;
using UnityEngine.UI;

// An explicit binding on the existing Settings language row. No game initialization.
[DisallowMultipleComponent]
public sealed class PandaLanguageSelector : MonoBehaviour
{
    [SerializeField] Button entryButton;
    [SerializeField] PandaLocalizedLabel currentLanguage;
    [SerializeField] PandaLanguagePicker pickerPrefab;
    [SerializeField] Transform pickerParent;
    PandaLanguagePicker instance;

    public PandaLanguagePicker Instance => instance;
    public bool IsOpen => instance && instance.gameObject.activeSelf;

    void OnEnable() { Refresh(); }
    void OnDisable()
    {
        if (entryButton) entryButton.onClick.RemoveListener(Open);
        Close();
    }

    public void Bind(Button entry, PandaLocalizedLabel current, PandaLanguagePicker prefab, Transform parent)
    {
        if (entryButton) entryButton.onClick.RemoveListener(Open);
        entryButton = entry;
        currentLanguage = current;
        pickerPrefab = prefab;
        pickerParent = parent;
        Refresh();
    }

    public void Refresh()
    {
        if (currentLanguage)
        {
            currentLanguage.DisableCycleBinding();
            currentLanguage.Refresh();
        }
        if (entryButton)
        {
            entryButton.onClick.RemoveListener(Open);
            entryButton.onClick.AddListener(Open);
        }
    }

    public void Open()
    {
        if (!pickerPrefab || !pickerParent)
        {
            Debug.LogError("Settings language picker references are missing.", this);
            return;
        }
        if (!instance) instance = Instantiate(pickerPrefab, pickerParent, false);
        instance.Open();
    }

    public void Close() { if (instance) instance.Close(); }

    void OnDestroy()
    {
        if (!instance) return;
#if UNITY_EDITOR
        if (!Application.isPlaying) DestroyImmediate(instance.gameObject);
        else Destroy(instance.gameObject);
#else
        Destroy(instance.gameObject);
#endif
    }
}
