#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using Object = UnityEngine.Object;

/// <summary>
/// Explicit authoring of the three L10N-01A font assets through the installed TMP API.
/// No import callback, Play transition, Scene operation, or global TMP fallback change.
/// Existing generated assets are inspection-only unless ExtendJapanese is explicitly called for JP.
/// </summary>
public static class PandaLocalizationFontBuilder
{
    private const string CatalogPath = "Assets/Resources/PandaLocale.json";
    private const string SourceFolder = "Assets/Fonts/Localization/NotoSansCJK";
    private const string OutputFolder = "Assets/Resources/Localization/Fonts";
    private const int SamplingPointSize = 48;
    private const int Padding = 6;
    private const int AtlasSize = 1024;

    [Serializable] private sealed class Entry { public string key, text; }
    [Serializable] private sealed class Language { public string code; public Entry[] entries; }
    [Serializable] private sealed class Catalog { public Language[] languages; }

    private sealed class Target
    {
        public readonly string Code, FileStem, NativeName, SourceOverride;
        public Target(string code, string fileStem, string nativeName, string sourceOverride = null)
        { Code = code; FileStem = fileStem; NativeName = nativeName; SourceOverride = sourceOverride; }
    }

    [Serializable]
    public sealed class FontBuildInfo
    {
        public string languageCode, sourceAssetPath, sourceSha256, generatedAssetPath;
        public string status, error, populationMode, renderMode, sourceCmapStatus;
        public string requestedCharacters, missingCharacters;
        public string[] missingScalars = Array.Empty<string>();
        public string[] sourceMissingScalars = Array.Empty<string>();
        public string[] atlasNames = Array.Empty<string>();
        public int selectedEntryCount, requestedScalarCount, characterCount, glyphCount;
        public int samplingPointSize, atlasPadding, atlasWidth, atlasHeight, atlasCount;
        public long sourceBytes, generatedAssetBytes;
        public bool created, reused, extended, acceptedEmptyDynamicAtlas, includeFontData, multiAtlas, success;
        public bool preserveAuthoredJapaneseCharacters, preserveAuthoredCharacters;
        public int characterCountBefore, glyphCountBefore, atlasCountBefore, addedCharacterCount;
        public string scope = "Selected catalog entries for this language, its native language name, ASCII digits and punctuation. Rich-text tags, format placeholders and control characters are excluded from glyph requests. This is not complete CJK coverage or application installation size.";
    }

    public static FontBuildInfo[] LastReport { get; private set; } = Array.Empty<FontBuildInfo>();

    /// <summary>Call explicitly after the new source fonts and catalog have been imported.</summary>
    public static FontBuildInfo[] Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Localization font authoring requires Edit Mode.");
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            throw new InvalidOperationException("Wait for the current script compilation/import to finish.");

        var catalog = JsonUtility.FromJson<Catalog>(File.ReadAllText(CatalogPath, Encoding.UTF8));
        if (catalog?.languages == null)
            throw new InvalidOperationException("The localization catalog does not contain languages.");

        var targets = new[] {
            new Target("ja", "NotoSansJP-Regular", "日本語"),
            new Target("zh-Hans", "NotoSansSC-Regular", "简体中文"),
            new Target("zh-Hant", "NotoSansTC-Regular", "繁體中文")
        };

        // Validate all inputs before creating any output asset.
        foreach (var target in targets)
        {
            RequireLanguage(catalog, target.Code);
            if (!File.Exists(SourcePath(target)))
                throw new FileNotFoundException("The approved source font is missing.", SourcePath(target));
        }

        var reports = new List<FontBuildInfo>();
        LastReport = Array.Empty<FontBuildInfo>();
        foreach (var target in targets)
        {
            var language = RequireLanguage(catalog, target.Code);
            var info = new FontBuildInfo {
                languageCode = target.Code,
                sourceAssetPath = SourcePath(target),
                generatedAssetPath = OutputFolder + "/" + target.FileStem + " SDF.asset",
                selectedEntryCount = language.entries.Count(entry => entry != null && !string.IsNullOrEmpty(entry.text)),
                status = "NOT RUN"
            };
            reports.Add(info);
            try { BuildOne(target, language, info); }
            catch (Exception exception)
            {
                info.success = false;
                info.status = "FAILED";
                info.error = exception.Message;
                LastReport = reports.ToArray();
                throw new InvalidOperationException("Localization font authoring failed for " + target.Code + ": " + exception.Message, exception);
            }
            LastReport = reports.ToArray();
        }
        return LastReport;
    }

    /// <summary>
    /// Explicitly extend only the approved Japanese TMP asset after catalog integration.
    /// Existing glyphs, atlases and material references are retained; other language fonts are not loaded or saved.
    /// </summary>
    public static FontBuildInfo ExtendJapanese(string additionalVisibleCharacters = "")
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            throw new InvalidOperationException("Japanese font authoring requires idle Edit Mode.");
        var catalog = JsonUtility.FromJson<Catalog>(File.ReadAllText(CatalogPath, Encoding.UTF8));
        if (catalog?.languages == null) throw new InvalidOperationException("The localization catalog does not contain languages.");
        var target = new Target("ja", "NotoSansJP-Regular", "日本語");
        var language = RequireLanguage(catalog, target.Code);
        var info = new FontBuildInfo {
            languageCode = target.Code, sourceAssetPath = SourcePath(target),
            generatedAssetPath = OutputFolder + "/" + target.FileStem + " SDF.asset",
            selectedEntryCount = language.entries.Count(entry => entry != null && !string.IsNullOrEmpty(entry.text)),
            scope = "All integrated Japanese catalog entries, Japanese native language name, ASCII digits/punctuation and explicitly supplied dynamic display characters. Only the approved JP TMP asset may be extended. Asset bytes are not installation size.",
            status = "NOT RUN"
        };
        LastReport = new[] { info };
        try { BuildOne(target, language, info, true, additionalVisibleCharacters); }
        catch (Exception exception)
        {
            info.success = false; info.status = "FAILED"; info.error = exception.Message;
            throw new InvalidOperationException("Japanese font extension failed: " + exception.Message, exception);
        }
        return info;
    }

    public static FontBuildInfo BuildJapaneseDisplay()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            throw new InvalidOperationException("Japanese display-font authoring requires idle Edit Mode.");
        var catalog = JsonUtility.FromJson<Catalog>(File.ReadAllText(CatalogPath, Encoding.UTF8));
        var language = RequireLanguage(catalog, "ja");
        var target = new Target("ja", "MPLUSRounded1c-ExtraBold", "日本語",
            "Assets/Fonts/Localization/MPlusRounded/MPLUSRounded1c-ExtraBold.ttf");
        var info = new FontBuildInfo {
            languageCode = "ja-display", sourceAssetPath = SourcePath(target),
            generatedAssetPath = OutputFolder + "/" + target.FileStem + " SDF.asset",
            selectedEntryCount = language.entries.Count(entry => entry != null && !string.IsNullOrEmpty(entry.text)),
            scope = "Japanese display face for original Yeongdeok source fonts only. All Japanese catalog glyphs are prepopulated; Regular body and KO/EN/CN assets are preserved."
        };
        BuildOne(target, language, info, true, "0123456789+-×%/.,:()[]{}!?…—・\u00a0");
        if (!info.success) throw new InvalidOperationException(info.error ?? "Japanese display font validation failed.");
        const string mappingPath = "Assets/Resources/PandaLocalizedFonts.asset";
        var mapping = AssetDatabase.LoadAssetAtPath<PandaLocalizedFontCatalog>(mappingPath);
        if (!mapping)
        {
            if (File.Exists(mappingPath)) throw new InvalidOperationException("Existing font mapping could not be loaded.");
            mapping = ScriptableObject.CreateInstance<PandaLocalizedFontCatalog>();
            AssetDatabase.CreateAsset(mapping, mappingPath);
        }
        var settings = new SerializedObject(mapping);
        var entries = settings.FindProperty("entries"); entries.arraySize = 3;
        var display = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(info.generatedAssetPath);
        var originals = new[] { "영덕대게체", "영덕대게체(상점 타이틀)", "영덕대게체(손님 소개)" };
        for (int i = 0; i < originals.Length; i++)
        {
            var source = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Fonts/" + originals[i] + ".asset");
            if (!source) throw new InvalidOperationException("Missing authored source font: " + originals[i]);
            var entry = entries.GetArrayElementAtIndex(i);
            entry.FindPropertyRelative("sourceFont").objectReferenceValue = source;
            // A later Inspector selection (FINAL-01 Black, for example) is not a missing default.
            var selected = entry.FindPropertyRelative("japaneseFont");
            if (!selected.objectReferenceValue) selected.objectReferenceValue = display;
        }
        settings.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(mapping);
        AssetDatabase.SaveAssetIfDirty(mapping);
        return info;
    }

    // Explicitly scoped authoring: only SC/TC body and display assets may change.
    public static FontBuildInfo[] BuildChinese()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            throw new InvalidOperationException("Chinese font authoring requires idle Edit Mode.");
        var catalog = JsonUtility.FromJson<Catalog>(File.ReadAllText(CatalogPath, Encoding.UTF8));
        var reports = new List<FontBuildInfo>();
        foreach (var pair in new[] { new[] { "zh-Hans", "SC", "简体中文" }, new[] { "zh-Hant", "TC", "繁體中文" } })
        {
            var language = RequireLanguage(catalog, pair[0]);
            foreach (string weight in new[] { "Regular", "Bold" })
            {
                var target = new Target(pair[0], "NotoSans" + pair[1] + "-" + weight, pair[2]);
                var info = new FontBuildInfo {
                    languageCode = pair[0] + (weight == "Bold" ? "-display" : ""),
                    sourceAssetPath = SourcePath(target), generatedAssetPath = OutputFolder + "/" + target.FileStem + " SDF.asset",
                    selectedEntryCount = language.entries.Count(entry => entry != null && !string.IsNullOrEmpty(entry.text)),
                    scope = "Explicit SC/TC selected catalog and dynamic glyphs only. Original title roles use regional Bold; other roles retain regional Regular."
                };
                reports.Add(info); LastReport = reports.ToArray();
                BuildOne(target, language, info, true, "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz+-×%/.,:()[]{}!?…—·・\u00a0");
                if (!info.success) throw new InvalidOperationException(info.error ?? "Chinese font validation failed.");
            }
        }
        var mapping = AssetDatabase.LoadAssetAtPath<PandaLocalizedFontCatalog>("Assets/Resources/PandaLocalizedFonts.asset");
        if (!mapping) throw new InvalidOperationException("Original role mapping must already exist.");
        var settings = new SerializedObject(mapping); var entries = settings.FindProperty("entries");
        var simplified = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(OutputFolder + "/NotoSansSC-Bold SDF.asset");
        var traditional = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(OutputFolder + "/NotoSansTC-Bold SDF.asset");
        for (int i = 0; i < entries.arraySize; i++)
        {
            var entry = entries.GetArrayElementAtIndex(i);
            var selectedSimplified = entry.FindPropertyRelative("simplifiedChineseFont");
            var selectedTraditional = entry.FindPropertyRelative("traditionalChineseFont");
            if (!selectedSimplified.objectReferenceValue) selectedSimplified.objectReferenceValue = simplified;
            if (!selectedTraditional.objectReferenceValue) selectedTraditional.objectReferenceValue = traditional;
        }
        settings.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(mapping); AssetDatabase.SaveAssetIfDirty(mapping);
        return LastReport;
    }

    static bool CanExtend(string code) => code == "ja" || code == "zh-Hans" || code == "zh-Hant";

    [Serializable] sealed class BrandTarget
    {
        public string language, stem, sourceAssetPath, generatedAssetPath;
    }
    [Serializable] sealed class BrandTargets { public BrandTarget[] targets; }

    // Explicit FINAL-01 requests only. Comparison faces stay in the ignored Editor
    // authoring folder; only selected faces are authored into Resources.
    public static FontBuildInfo[] BuildBrandFonts()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            throw new InvalidOperationException("Brand typography authoring requires idle Edit Mode.");
        var request = JsonUtility.FromJson<BrandTargets>(File.ReadAllText("Logs/Localization/L10N_FINAL_01/font-build-request.json"));
        var catalog = JsonUtility.FromJson<Catalog>(File.ReadAllText(CatalogPath, Encoding.UTF8));
        var reports = new List<FontBuildInfo>();
        foreach (var item in request?.targets ?? Array.Empty<BrandTarget>())
        {
            if (item == null || !CanExtend(item.language) || string.IsNullOrWhiteSpace(item.stem)
                || item.stem.IndexOfAny(new[] { '/', '\\' }) >= 0
                || !item.sourceAssetPath.StartsWith("Assets/", StringComparison.Ordinal)
                || !(item.generatedAssetPath.StartsWith("Assets/Editor/PandaRestaurant/QABuildExclusions/BrandFonts/", StringComparison.Ordinal)
                    || item.generatedAssetPath == OutputFolder + "/" + item.stem + " SDF.asset"))
                throw new InvalidOperationException("Invalid explicitly selected brand-font request.");
            var language = RequireLanguage(catalog, item.language);
            var target = new Target(item.language, item.stem,
                item.language == "ja" ? "日本語" : item.language == "zh-Hans" ? "简体中文" : "繁體中文", item.sourceAssetPath);
            var info = new FontBuildInfo {
                languageCode = item.language + "-display", sourceAssetPath = item.sourceAssetPath,
                generatedAssetPath = item.generatedAssetPath,
                selectedEntryCount = language.entries.Count(entry => entry != null && !string.IsNullOrEmpty(entry.text)),
                scope = "FINAL-01 explicitly selected original-title-role face. Body fonts and existing KO/EN/JA/SC/TC assets are inspection-only. Comparison assets are Editor-only."
            };
            reports.Add(info); LastReport = reports.ToArray();
            BuildOne(target, language, info, true, "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz+-×%/.,:()[]{}!?…—·・\u00a0");
            if (!info.success) throw new InvalidOperationException(info.error ?? "Brand typography glyph validation failed.");
        }
        if (reports.Count == 0) throw new InvalidOperationException("No selected brand-font targets.");
        return LastReport;
    }

    private static void BuildOne(Target target, Language language, FontBuildInfo info, bool extendExisting = false, string additionalVisibleCharacters = "")
    {
        info.sourceBytes = new FileInfo(info.sourceAssetPath).Length;
        using (var hash = SHA256.Create())
            info.sourceSha256 = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(info.sourceAssetPath)))
                .Replace("-", string.Empty).ToLowerInvariant();

        var font = AssetDatabase.LoadAssetAtPath<Font>(info.sourceAssetPath);
        if (font == null)
            throw new InvalidOperationException("Import the new source font before building its TMP asset: " + info.sourceAssetPath);
        var importer = AssetImporter.GetAtPath(info.sourceAssetPath) as TrueTypeFontImporter;
        if (importer == null)
            throw new InvalidOperationException("The approved source file was not imported as a Unity Font.");

        // These paths contain only the three new L10N source fonts. Existing Korean font importers are never touched.
        if (!importer.includeFontData)
        {
            importer.includeFontData = true;
            importer.SaveAndReimport();
            font = AssetDatabase.LoadAssetAtPath<Font>(info.sourceAssetPath);
            importer = AssetImporter.GetAtPath(info.sourceAssetPath) as TrueTypeFontImporter;
        }
        info.includeFontData = importer != null && importer.includeFontData;
        if (font == null || !info.includeFontData)
            throw new InvalidOperationException("Include Font Data could not be enabled for the new source font.");

        uint[] scalars = CollectScalars(language, target.NativeName, additionalVisibleCharacters);
        info.requestedScalarCount = scalars.Length;
        info.requestedCharacters = ToCharacters(scalars);
        FontEngine.InitializeFontEngine();
        var faceResult = FontEngine.LoadFontFace(font, SamplingPointSize);
        if (faceResult != FontEngineError.Success)
            throw new InvalidOperationException("Unity FontEngine could not load the source face: " + faceResult);
        uint[] sourceMissing = scalars.Where(value => !FontEngine.TryGetGlyphIndex(value, out uint glyphIndex) || glyphIndex == 0).ToArray();
        info.sourceMissingScalars = HexScalars(sourceMissing);
        info.sourceCmapStatus = sourceMissing.Length == 0 ? "PASS: selected visible scalars have source glyph mappings" : "MISSING SOURCE GLYPHS";

        var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(info.generatedAssetPath);
        if (existing != null)
        {
            info.reused = true;
            Inspect(existing, scalars, info, extendExisting && CanExtend(target.Code));
            info.characterCountBefore = info.characterCount;
            info.glyphCountBefore = info.glyphCount;
            info.atlasCountBefore = info.atlasCount;
            if (extendExisting)
            {
                if (!CanExtend(target.Code)) throw new InvalidOperationException("Existing-asset extension is restricted to explicitly selected CJK languages.");
                if (sourceMissing.Length != 0) throw new InvalidOperationException("Selected source font lacks requested glyphs: " + string.Join(", ", info.sourceMissingScalars));
                if (!string.IsNullOrEmpty(info.error)) throw new InvalidOperationException(info.error);
                // TMP clears dynamic tables on Editor exit when this asset flag is true.
                // Keep the explicitly authored Japanese coverage across Editor restart and build.
                var japaneseSettings = new SerializedObject(existing);
                var clearOnBuild = japaneseSettings.FindProperty("m_ClearDynamicDataOnBuild");
                if (clearOnBuild == null) throw new InvalidOperationException("Selected dynamic-table retention flag is missing.");
                clearOnBuild.boolValue = false; japaneseSettings.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(existing); AssetDatabase.SaveAssetIfDirty(existing);
                info.preserveAuthoredJapaneseCharacters = target.Code == "ja"; info.preserveAuthoredCharacters = true;
                uint[] missing = scalars.Where(value => !existing.characterLookupTable.ContainsKey(value)).ToArray();
                if (missing.Length > 0)
                {
                    if (!existing.TryAddCharacters(missing, out uint[] remaining, false) || (remaining != null && remaining.Length > 0))
                        throw new InvalidOperationException(target.Code + " atlas extension could not add: " + string.Join(", ", HexScalars(remaining ?? missing)));
                    for (int index = 0; index < existing.atlasTextureCount; index++)
                    {
                        var texture = existing.atlasTextures[index];
                        if (texture == null) throw new InvalidOperationException(target.Code + " extension returned a missing atlas.");
                        if (!EditorUtility.IsPersistent(texture))
                        {
                            texture.name = existing.name + " Atlas " + index;
                            AssetDatabase.AddObjectToAsset(texture, existing);
                        }
                        EditorUtility.SetDirty(texture);
                    }
                    EditorUtility.SetDirty(existing);
                    AssetDatabase.SaveAssetIfDirty(existing);
                    info.extended = true;
                }
                Inspect(existing, scalars, info);
                info.addedCharacterCount = info.characterCount - info.characterCountBefore;
                info.status = info.success ? info.extended ? target.Code + " EXTENDED AND VALIDATED" : target.Code + " ALREADY COMPLETE AND VALIDATED" : target.Code + " EXTENSION VALIDATION FAILED";
            }
            else info.status = info.success ? "REUSED AND VALIDATED" : "EXISTING ASSET NEEDS REVIEW";
            return; // Other existing generated assets are inspection-only.
        }
        if (File.Exists(info.generatedAssetPath))
            throw new InvalidOperationException("An existing output file could not be loaded; it was left untouched.");
        if (sourceMissing.Length != 0)
            throw new InvalidOperationException("Source font lacks requested glyphs: " + string.Join(", ", info.sourceMissingScalars));

        TMP_FontAsset asset = null;
        try
        {
            // TMP builds real glyph, atlas and material data. Nothing is synthesized in serialized YAML.
            asset = TMP_FontAsset.CreateFontAsset(font, SamplingPointSize, Padding, GlyphRenderMode.SDFAA,
                AtlasSize, AtlasSize, AtlasPopulationMode.Dynamic, true);
            if (asset == null) throw new InvalidOperationException("TMP_FontAsset.CreateFontAsset returned no asset.");
            asset.name = target.FileStem + " SDF";
            if (CanExtend(target.Code))
            {
                var settings = new SerializedObject(asset);
                settings.FindProperty("m_ClearDynamicDataOnBuild").boolValue = false;
                settings.ApplyModifiedPropertiesWithoutUndo();
                info.preserveAuthoredJapaneseCharacters = target.Code == "ja"; info.preserveAuthoredCharacters = true;
            }
            bool populated = asset.TryAddCharacters(scalars, out uint[] missing, false);
            if (!populated || (missing != null && missing.Length != 0))
            {
                info.missingScalars = HexScalars(missing ?? Array.Empty<uint>());
                info.missingCharacters = ToCharacters(missing ?? Array.Empty<uint>());
                throw new InvalidOperationException("TMP could not populate selected glyphs: " + string.Join(", ", info.missingScalars));
            }
            EnsureFolder(Path.GetDirectoryName(info.generatedAssetPath).Replace('\\', '/'));
            AssetDatabase.CreateAsset(asset, info.generatedAssetPath);
            foreach (var texture in asset.atlasTextures.Take(asset.atlasTextureCount))
            {
                if (texture == null) throw new InvalidOperationException("TMP returned a missing atlas texture.");
                texture.name = asset.name + " Atlas " + Array.IndexOf(asset.atlasTextures, texture);
                AssetDatabase.AddObjectToAsset(texture, asset);
                EditorUtility.SetDirty(texture);
            }
            asset.material.name = asset.name + " Material";
            AssetDatabase.AddObjectToAsset(asset.material, asset);
            EditorUtility.SetDirty(asset.material);
            EditorUtility.SetDirty(asset);
            // Scope persistence to this newly authored asset; do not save other dirty user assets.
            AssetDatabase.SaveAssetIfDirty(asset);
            info.created = true;
            Inspect(asset, scalars, info);
            info.status = info.success ? "CREATED AND VALIDATED" : "CREATED; VALIDATION FAILED";
        }
        finally
        {
            // Only unpublished in-memory objects are cleaned up; a created asset is never overwritten or deleted.
            if (asset != null && !EditorUtility.IsPersistent(asset))
            {
                foreach (var texture in asset.atlasTextures ?? Array.Empty<Texture2D>())
                    if (texture != null && !EditorUtility.IsPersistent(texture)) Object.DestroyImmediate(texture);
                if (asset.material != null && !EditorUtility.IsPersistent(asset.material)) Object.DestroyImmediate(asset.material);
                Object.DestroyImmediate(asset);
            }
        }
    }

    private static void Inspect(TMP_FontAsset asset, uint[] requested, FontBuildInfo info, bool allowEmptyDynamicAtlas = false)
    {
        // ReadFontAssetDefinition builds in-memory lookup tables; it does not populate dynamic glyphs or save the asset.
        asset.ReadFontAssetDefinition();
        uint[] missing = requested.Where(value => !asset.characterLookupTable.ContainsKey(value)).ToArray();
        info.missingScalars = HexScalars(missing);
        info.missingCharacters = ToCharacters(missing);
        info.characterCount = asset.characterTable?.Count ?? 0;
        info.glyphCount = asset.glyphTable?.Count ?? 0;
        info.populationMode = asset.atlasPopulationMode.ToString();
        info.renderMode = asset.atlasRenderMode.ToString();
        info.samplingPointSize = Mathf.RoundToInt(asset.faceInfo.pointSize);
        info.atlasPadding = asset.atlasPadding;
        info.atlasWidth = asset.atlasWidth;
        info.atlasHeight = asset.atlasHeight;
        info.multiAtlas = asset.isMultiAtlasTexturesEnabled;
        // TMP doubles backing-array capacity; only atlasTextureCount slots contain live pages.
        info.atlasCount = asset.atlasTextureCount;
        info.atlasNames = (asset.atlasTextures ?? Array.Empty<Texture2D>()).Take(info.atlasCount)
            .Select(texture => texture != null ? texture.name + " " + texture.width + "x" + texture.height : "MISSING").ToArray();
        info.generatedAssetBytes = File.Exists(info.generatedAssetPath) ? new FileInfo(info.generatedAssetPath).Length : 0;
        // A committed empty dynamic TMP asset legitimately has its single original 1x1 atlas.
        // TryAddCharacters initializes that same texture to the authored atlas dimensions on first population.
        bool emptyDynamicAtlas = allowEmptyDynamicAtlas && CanExtend(info.languageCode.Replace("-display", string.Empty))
            && info.characterCount == 0 && info.glyphCount == 0 && info.atlasCount == 1
            && asset.atlasTextures[0] != null && asset.atlasTextures[0].width == 1 && asset.atlasTextures[0].height == 1;
        info.acceptedEmptyDynamicAtlas |= emptyDynamicAtlas;
        bool atlasDimensionsMatch = emptyDynamicAtlas || asset.atlasTextures.Take(info.atlasCount).All(texture => texture != null
            && texture.width == asset.atlasWidth && texture.height == asset.atlasHeight);
        bool settingsMatch = asset.atlasPopulationMode == AtlasPopulationMode.Dynamic
            && asset.atlasRenderMode == GlyphRenderMode.SDFAA && asset.faceInfo.pointSize == SamplingPointSize
            && asset.atlasPadding == Padding && asset.atlasWidth == AtlasSize && asset.atlasHeight == AtlasSize
            && asset.isMultiAtlasTexturesEnabled && asset.material != null && info.atlasCount > 0
            && atlasDimensionsMatch
            && AssetDatabase.GetAssetPath(asset.sourceFontFile) == info.sourceAssetPath;
        info.success = missing.Length == 0 && info.sourceMissingScalars.Length == 0 && settingsMatch && info.generatedAssetBytes > 0;
        if (!settingsMatch) info.error = "Existing/generated TMP settings, source, material or atlas do not match the scoped builder settings; no existing asset was changed.";
    }

    private static uint[] CollectScalars(Language language, string nativeName, string additionalVisibleCharacters = "")
    {
        var visible = new StringBuilder(nativeName);
        visible.Append(additionalVisibleCharacters ?? string.Empty);
        for (char character = ' '; character <= '~'; character++)
            if (char.IsDigit(character) || char.IsPunctuation(character) || char.IsSymbol(character) || character == ' ')
                visible.Append(character);
        foreach (var entry in language.entries)
        {
            if (entry == null || string.IsNullOrEmpty(entry.text)) continue;
            // These are presentation markup and string.Format metadata, not displayed glyphs.
            string text = Regex.Replace(entry.text, @"<[^>]*>", string.Empty);
            text = text.Replace("{{", "\uE000").Replace("}}", "\uE001");
            text = Regex.Replace(text, @"\{(?:\d+|[A-Za-z_]\w*)(?:,[^}:]+)?(?::[^}]+)?\}", string.Empty);
            visible.Append(text.Replace('\uE000', '{').Replace('\uE001', '}'));
        }
        var values = new SortedSet<uint>();
        string characters = visible.ToString();
        for (int index = 0; index < characters.Length; index++)
        {
            char character = characters[index];
            if (char.IsControl(character)) continue; // Includes line breaks; layout tests cover their preservation.
            if (char.IsHighSurrogate(character) && index + 1 < characters.Length && char.IsLowSurrogate(characters[index + 1]))
                values.Add((uint)char.ConvertToUtf32(character, characters[++index]));
            else if (!char.IsSurrogate(character)) values.Add(character);
            else throw new InvalidOperationException("A selected translation contains an unpaired UTF-16 surrogate.");
        }
        return values.ToArray();
    }

    private static Language RequireLanguage(Catalog catalog, string code)
    {
        var matches = catalog.languages.Where(language => language != null && language.code == code).ToArray();
        if (matches.Length != 1 || matches[0].entries == null || matches[0].entries.Length == 0)
            throw new InvalidOperationException("Expected one populated selected translation set for " + code + ".");
        return matches[0];
    }

    private static string SourcePath(Target target) => target.SourceOverride ?? SourceFolder + "/" + target.FileStem + ".otf";
    private static string[] HexScalars(IEnumerable<uint> values) => values.Select(value => "U+" + value.ToString("X4")).ToArray();
    private static string ToCharacters(IEnumerable<uint> values) => string.Concat(values.Select(value => char.ConvertFromUtf32((int)value)));

    private static void EnsureFolder(string path)
    {
        string[] parts = path.Split('/');
        string parent = parts[0];
        for (int index = 1; index < parts.Length; index++)
        {
            string next = parent + "/" + parts[index];
            if (!AssetDatabase.IsValidFolder(next))
            {
                if (Directory.Exists(next))
                    throw new InvalidOperationException("An unimported existing directory must be imported before authoring: " + next);
                AssetDatabase.CreateFolder(parent, parts[index]);
            }
            parent = next;
        }
    }
}
#endif
