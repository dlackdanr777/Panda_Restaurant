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
/// Existing generated assets are inspected without changing their authored contents.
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
        public readonly string Code, FileStem, NativeName;
        public Target(string code, string fileStem, string nativeName)
        { Code = code; FileStem = fileStem; NativeName = nativeName; }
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
        public bool created, reused, includeFontData, multiAtlas, success;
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

    private static void BuildOne(Target target, Language language, FontBuildInfo info)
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

        uint[] scalars = CollectScalars(language, target.NativeName);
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
            Inspect(existing, scalars, info);
            info.status = info.success ? "REUSED AND VALIDATED" : "EXISTING ASSET NEEDS REVIEW";
            return; // Never add characters, alter settings, or save an existing generated asset.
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
            bool populated = asset.TryAddCharacters(scalars, out uint[] missing, false);
            if (!populated || (missing != null && missing.Length != 0))
            {
                info.missingScalars = HexScalars(missing ?? Array.Empty<uint>());
                info.missingCharacters = ToCharacters(missing ?? Array.Empty<uint>());
                throw new InvalidOperationException("TMP could not populate selected glyphs: " + string.Join(", ", info.missingScalars));
            }
            EnsureFolder(OutputFolder);
            AssetDatabase.CreateAsset(asset, info.generatedAssetPath);
            foreach (var texture in asset.atlasTextures)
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

    private static void Inspect(TMP_FontAsset asset, uint[] requested, FontBuildInfo info)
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
        info.atlasCount = asset.atlasTextures?.Length ?? 0;
        info.atlasNames = (asset.atlasTextures ?? Array.Empty<Texture2D>())
            .Select(texture => texture != null ? texture.name + " " + texture.width + "x" + texture.height : "MISSING").ToArray();
        info.generatedAssetBytes = File.Exists(info.generatedAssetPath) ? new FileInfo(info.generatedAssetPath).Length : 0;
        bool settingsMatch = asset.atlasPopulationMode == AtlasPopulationMode.Dynamic
            && asset.atlasRenderMode == GlyphRenderMode.SDFAA && asset.faceInfo.pointSize == SamplingPointSize
            && asset.atlasPadding == Padding && asset.atlasWidth == AtlasSize && asset.atlasHeight == AtlasSize
            && asset.isMultiAtlasTexturesEnabled && asset.material != null && info.atlasCount > 0
            && asset.atlasTextures.All(texture => texture != null && texture.width == AtlasSize && texture.height == AtlasSize)
            && AssetDatabase.GetAssetPath(asset.sourceFontFile) == info.sourceAssetPath;
        info.success = missing.Length == 0 && info.sourceMissingScalars.Length == 0 && settingsMatch && info.generatedAssetBytes > 0;
        if (!settingsMatch) info.error = "Existing/generated TMP settings, source, material or atlas do not match the scoped builder settings; no existing asset was changed.";
    }

    private static uint[] CollectScalars(Language language, string nativeName)
    {
        var visible = new StringBuilder(nativeName);
        for (char character = ' '; character <= '~'; character++)
            if (char.IsDigit(character) || char.IsPunctuation(character) || char.IsSymbol(character) || character == ' ')
                visible.Append(character);
        foreach (var entry in language.entries)
        {
            if (entry == null || string.IsNullOrEmpty(entry.text)) continue;
            // These are presentation markup and string.Format metadata, not displayed glyphs.
            string text = Regex.Replace(entry.text, @"<[^>]*>", string.Empty);
            text = text.Replace("{{", "\uE000").Replace("}}", "\uE001");
            text = Regex.Replace(text, @"\{\d+(?:,[^}:]+)?(?::[^}]+)?\}", string.Empty);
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

    private static string SourcePath(Target target) => SourceFolder + "/" + target.FileStem + ".otf";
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
