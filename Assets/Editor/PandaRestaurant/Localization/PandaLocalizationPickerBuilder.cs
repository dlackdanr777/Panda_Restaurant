#if UNITY_EDITOR
using System;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Explicit authoring of one new, Inspector-editable UI prefab. Existing assets are never resaved.
public static class PandaLocalizationPickerBuilder
{
    public const string PrefabPath = "Assets/Resources/UI/Localization/PandaLanguagePicker.prefab";
    const string KoreanFontPath = "Assets/TextMesh Pro/Fonts/Dovemayo_gothic SDF.asset";
    static readonly Color Ink = new Color(.329f, .216f, .165f);

    [Serializable] public sealed class BuildReport
    {
        public string path, guid;
        public long componentFileId;
        public bool created;
    }

    public static BuildReport Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode required.");
        var existing = AssetDatabase.LoadAssetAtPath<PandaLanguagePicker>(PrefabPath);
        if (existing) return Describe(existing, false);
        if (File.Exists(PrefabPath)) throw new InvalidOperationException("An existing unrecognized prefab was left untouched.");
        var korean = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(KoreanFontPath);
        if (!korean) throw new InvalidOperationException("The existing Settings Korean font is missing.");
        var scene = EditorSceneManager.NewPreviewScene();
        GameObject root = null;
        try
        {
            root = new GameObject("PandaLanguagePicker", typeof(RectTransform));
            root.SetActive(false);
            SceneManager.MoveGameObjectToScene(root, scene);
            Stretch((RectTransform)root.transform);
            var picker = root.AddComponent<PandaLanguagePicker>();
            var shade = Rect("Backdrop", root.transform, Vector2.zero, Vector2.zero);
            Stretch(shade);
            var shadeImage = shade.gameObject.AddComponent<Image>();
            shadeImage.color = new Color(0, 0, 0, .48f);
            var backdrop = shade.gameObject.AddComponent<Button>();
            backdrop.targetGraphic = shadeImage;
            var card = Rect("LanguageCard", root.transform, new Vector2(540, 640), Vector2.zero);
            Panel(card, new Color(1, .95f, .85f));
            var title = Label("Title", card, "언어 선택", korean, new Vector2(440, 62), new Vector2(0, 263), 38);
            var titleBinding = Localize(title, "languagePicker.title");
            var options = new PandaLanguagePicker.Option[PandaLocale.Languages.Count];
            for (int i = 0; i < options.Length; i++)
            {
                var language = PandaLocale.Languages[i];
                var row = Rect("Option_" + language.Code, card, new Vector2(430, 68), new Vector2(0, 174 - 78 * i));
                var image = Panel(row, new Color(.93f, .85f, .70f));
                var button = row.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                var font = language.Code == "ko" || language.Code == "en" ? korean : PandaLocale.FontForLanguage(language.Code);
                if (!font) throw new InvalidOperationException("Build the target font first: " + language.Code);
                var name = Label("NativeName", row, language.NativeName, font, new Vector2(338, 58), Vector2.zero, 32);
                var selected = Rect("Selected", row, new Vector2(14, 42), new Vector2(-194, 0));
                var mark = selected.gameObject.AddComponent<Image>();
                mark.color = new Color(.34f, .49f, .27f);
                selected.gameObject.SetActive(language.Code == "ko");
                options[i] = new PandaLanguagePicker.Option { code = language.Code, button = button, nativeName = name,
                    selected = selected.gameObject, fontOverride = font };
            }
            var closeRect = Rect("Close", card, new Vector2(260, 62), new Vector2(0, -255));
            var closeImage = Panel(closeRect, new Color(.74f, .54f, .37f));
            var closeButton = closeRect.gameObject.AddComponent<Button>();
            closeButton.targetGraphic = closeImage;
            var closeText = Label("Text", closeRect, "닫기", korean, new Vector2(240, 54), Vector2.zero, 30);
            closeText.color = Color.white;
            var closeBinding = Localize(closeText, "close");
            var serialized = new SerializedObject(picker);
            serialized.FindProperty("title").objectReferenceValue = titleBinding;
            serialized.FindProperty("closeLabel").objectReferenceValue = closeBinding;
            serialized.FindProperty("closeButton").objectReferenceValue = closeButton;
            serialized.FindProperty("backdrop").objectReferenceValue = backdrop;
            var array = serialized.FindProperty("options");
            array.arraySize = options.Length;
            for (int i = 0; i < options.Length; i++)
            {
                var item = array.GetArrayElementAtIndex(i);
                item.FindPropertyRelative("code").stringValue = options[i].code;
                item.FindPropertyRelative("button").objectReferenceValue = options[i].button;
                item.FindPropertyRelative("nativeName").objectReferenceValue = options[i].nativeName;
                item.FindPropertyRelative("selected").objectReferenceValue = options[i].selected;
                item.FindPropertyRelative("fontOverride").objectReferenceValue = options[i].fontOverride;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EnsureFolder("Assets/Resources/UI/Localization");
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool success);
            if (!success || !prefab) throw new InvalidOperationException("Prefab creation failed.");
            return Describe(prefab.GetComponent<PandaLanguagePicker>(), true);
        }
        finally
        {
            if (root) UnityEngine.Object.DestroyImmediate(root);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    static BuildReport Describe(PandaLanguagePicker picker, bool created)
    {
        if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(picker, out string guid, out long fileId))
            throw new InvalidOperationException("Cannot identify the picker component.");
        return new BuildReport { path = PrefabPath, guid = guid, componentFileId = fileId, created = created };
    }
    static RectTransform Rect(string name, Transform parent, Vector2 size, Vector2 position)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false); rect.sizeDelta = size; rect.anchoredPosition = position;
        rect.gameObject.layer = LayerMask.NameToLayer("UI");
        return rect;
    }
    static void Stretch(RectTransform rect)
    { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
    static Image Panel(RectTransform rect, Color color)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        image.type = Image.Type.Sliced; image.color = color; return image;
    }
    static TextMeshProUGUI Label(string name, Transform parent, string text, TMP_FontAsset font, Vector2 size, Vector2 position, int fontSize)
    {
        var rect = Rect(name, parent, size, position);
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font; label.fontSharedMaterial = font.material; label.text = text;
        label.fontSize = fontSize; label.enableAutoSizing = true; label.fontSizeMin = 22; label.fontSizeMax = fontSize;
        label.textWrappingMode = TextWrappingModes.Normal; label.alignment = TextAlignmentOptions.Center;
        label.color = Ink; label.raycastTarget = false; return label;
    }
    static PandaLocalizedLabel Localize(TMP_Text target, string key)
    {
        var binding = target.gameObject.AddComponent<PandaLocalizedLabel>();
        var serialized = new SerializedObject(binding);
        serialized.FindProperty("label").objectReferenceValue = target;
        serialized.FindProperty("key").stringValue = key;
        serialized.FindProperty("cycle").objectReferenceValue = null;
        serialized.ApplyModifiedPropertiesWithoutUndo(); return binding;
    }
    static void EnsureFolder(string path)
    {
        var parts = path.Split('/'); string parent = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = parent + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(parent, parts[i]);
            parent = next;
        }
    }
}
#endif
