#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class EN02ImageChecks
{
    [Serializable] public sealed class Report
    {
        public int variants, staticBindings;
        public JObject tutorialScreenshot;
        public bool openLocaleChange, inactiveRefresh, reuse, koreanRestore, missingForeignReturnsSource, originalSpriteReferencesPreserved, staticLocaleBindings = true;
        public readonly List<string> pairs = new List<string>();
        public readonly List<string> problems = new List<string>();
        public string limitation = "Original image pixels and current-reference graph were reviewed separately. These checks cover source/variant identity, actual serialized image bindings, and pure Image/SpriteRenderer reuse; final UI captures provide layout evidence.";
    }
    public static Report Run(string outputDirectory)
    {
        var report = new Report();
        string input = "Assets/Editor/PandaRestaurant/Localization/EN02VerificationInputs.json";
        var inputs = JObject.Parse(File.ReadAllText(input));
        var pairs = (JArray)inputs["imagePairs"];
        foreach (var pair in pairs)
        {
            string source = (string)pair["source"], english = (string)pair["english"];
            AssetDatabase.ImportAsset(english, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(english);
            var original = (TextureImporter)AssetImporter.GetAtPath(source);
            bool changed = importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single || !importer.alphaIsTransparency;
            importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.spritePixelsPerUnit = original.spritePixelsPerUnit;
            importer.textureCompression = original.textureCompression;
            importer.filterMode = original.filterMode;
            if (changed) importer.SaveAndReimport();
        }
        const string catalogPath = "Assets/Resources/PandaLocalizedSprites.asset";
        var catalog = AssetDatabase.LoadAssetAtPath<PandaLocalizedSpriteCatalog>(catalogPath);
        if (!catalog) { catalog = ScriptableObject.CreateInstance<PandaLocalizedSpriteCatalog>(); AssetDatabase.CreateAsset(catalog, catalogPath); }
        var serialized = new SerializedObject(catalog);
        var variants = serialized.FindProperty("variants"); variants.arraySize = pairs.Count;
        for (int i = 0; i < pairs.Count; i++)
        {
            string sourcePath = (string)pairs[i]["source"], englishPath = (string)pairs[i]["english"];
            var source = AssetDatabase.LoadAssetAtPath<Sprite>(sourcePath); var english = AssetDatabase.LoadAssetAtPath<Sprite>(englishPath);
            if (!source || !english) throw new InvalidOperationException("Missing source or English sprite: " + sourcePath);
            variants.GetArrayElementAtIndex(i).FindPropertyRelative("source").objectReferenceValue = source;
            variants.GetArrayElementAtIndex(i).FindPropertyRelative("english").objectReferenceValue = english;
            report.pairs.Add(sourcePath + " -> " + englishPath);
        }
        serialized.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(catalog); AssetDatabase.SaveAssetIfDirty(catalog);
        report.variants = pairs.Count;
        var previewScene = EditorSceneManager.NewPreviewScene();
        var owner = new GameObject("EN02 localized sprite identity", typeof(RectTransform), typeof(Image));
        var rendererOwner = new GameObject("EN02 localized food renderer", typeof(SpriteRenderer));
        SceneManager.MoveGameObjectToScene(owner, previewScene);
        SceneManager.MoveGameObjectToScene(rendererOwner, previewScene);
        try
        {
            using (PandaLocale.BeginPreview("ko", new PandaLocale.MemoryPreferenceStore(), fontResolver: _ => null))
            {
                var source = AssetDatabase.LoadAssetAtPath<Sprite>((string)pairs[0]["source"]);
                var english = AssetDatabase.LoadAssetAtPath<Sprite>((string)pairs[0]["english"]);
                var image = owner.GetComponent<Image>();
                PandaLocalizedImage.SetSprite(image, source);
                PandaLocale.SetLanguage("en", false); report.openLocaleChange = image.sprite == english;
                owner.SetActive(false); PandaLocale.SetLanguage("ko", false); owner.SetActive(true);
                owner.GetComponent<PandaLocalizedImage>().Refresh(); report.inactiveRefresh = image.sprite == source;
                PandaLocale.SetLanguage("en", false); PandaLocalizedImage.SetSprite(image, null);
                PandaLocale.SetLanguage("ko", false); PandaLocale.SetLanguage("en", false); report.reuse = image.sprite == null;
                PandaLocalizedImage.SetSprite(image, source); PandaLocale.SetLanguage("ja", false);
                report.missingForeignReturnsSource = image.sprite == source;
                PandaLocale.SetLanguage("ko", false); report.koreanRestore = image.sprite == source;
                report.originalSpriteReferencesPreserved = owner.GetComponent<PandaLocalizedImage>().SourceSprite == source;
                var renderer = rendererOwner.GetComponent<SpriteRenderer>();
                var foodSource = AssetDatabase.LoadAssetAtPath<Sprite>((string)pairs[1]["source"]);
                var foodEnglish = AssetDatabase.LoadAssetAtPath<Sprite>((string)pairs[1]["english"]);
                PandaLocalizedImage.SetSprite(renderer, foodSource); PandaLocale.SetLanguage("en", false);
                report.openLocaleChange &= renderer.sprite == foodEnglish;
                PandaLocale.SetLanguage("ko", false); report.koreanRestore &= renderer.sprite == foodSource;
                foreach (var row in (JArray)inputs["imageTargets"])
                {
                    using (var layout = EN02SerializedLayout.BuildAtRect((string)row["source"], long.Parse((string)row["rect"]), owner.transform))
                    {
                        var actual = layout.Get<Image>(long.Parse((string)row["target"]));
                        var original = AssetDatabase.LoadAssetAtPath<Sprite>((string)row["original"]);
                        var variant = AssetDatabase.LoadAssetAtPath<Sprite>((string)row["english"]);
                        PandaLocale.SetLanguage("ko", false);
                        EN02SerializedLayout.SetDisplayActive(layout.Root, true);
                        report.staticLocaleBindings &= actual && actual.sprite == original;
                        PandaLocale.SetLanguage("en", false);
                        report.staticLocaleBindings &= actual && actual.sprite == variant;
                        if (!actual || actual.sprite != variant) report.problems.Add((string)row["source"] + ":" + (string)row["target"] + " English sprite did not refresh.");
                        foreach (var overlay in (JArray)row["overlays"])
                        {
                            report.staticLocaleBindings &= !layout.Get<GameObject>(long.Parse((string)overlay)).activeSelf;
                            if (layout.Get<GameObject>(long.Parse((string)overlay)).activeSelf) report.problems.Add((string)row["source"] + ":" + (string)overlay + " Legacy lettering ground remained active over the text-free English sign.");
                        }
                        EN02SerializedLayout.SetDisplayActive(layout.Root, false);
                        PandaLocale.SetLanguage("ko", false);
                        EN02SerializedLayout.SetDisplayActive(layout.Root, true);
                        report.staticLocaleBindings &= actual && actual.sprite == original;
                        foreach (var overlay in (JArray)row["overlays"])
                            report.staticLocaleBindings &= layout.Get<GameObject>(long.Parse((string)overlay)).activeSelf;
                        report.staticBindings++;
                    }
                }
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); UnityEngine.Object.DestroyImmediate(rendererOwner); EditorSceneManager.ClosePreviewScene(previewScene); }
        if (pairs.Any(pair => (string)pair["source"] == "Assets/Resources/UI/PopupStore/Account/PopupStoreTutorialGameplayV4.png"))
        {
            report.tutorialScreenshot = (JObject)EN02Json.Token(EN02DialogueChecks.CheckTutorialScreenshotLocalization(outputDirectory));
            if ((bool?)report.tutorialScreenshot["success"] != true) report.problems.Add("Actual tutorial RawImage crop/locale/reentry regression failed.");
        }
        File.WriteAllText(Path.Combine(outputDirectory, "image-checks.json"), EN02Json.Token(report).ToString());
        if (!report.openLocaleChange || !report.inactiveRefresh || !report.reuse || !report.koreanRestore || !report.missingForeignReturnsSource || !report.originalSpriteReferencesPreserved || !report.staticLocaleBindings || report.tutorialScreenshot != null && (bool?)report.tutorialScreenshot["success"] != true)
            throw new InvalidOperationException("Localized sprite identity regression; inspect image-checks.json.");
        return report;
    }
}
#endif
