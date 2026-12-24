#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.U2D;
using Object = UnityEngine.Object;
using static CustomerTableUseRegressionTests;

public static class UiSpriteOptimizationAudit
{
    private const string Output = "Logs/UiSpriteOptimization/atlas-audit.json";

    private sealed class ReviewedTexture
    {
        public readonly string path, guid, imageHash, importerHash, prefab;
        public ReviewedTexture(string path, string guid, string imageHash, string importerHash, string prefab)
        {
            this.path = path;
            this.guid = guid;
            this.imageHash = imageHash;
            this.importerHash = importerHash;
            this.prefab = prefab;
        }
    }

    private static readonly ReviewedTexture[] ReviewedTextures = {
        new ReviewedTexture("Assets/Sprites/3층/PlayArea/3F_Left_Fairy_Playroom_TouchProps.png",
            "2f9364cd57ea4964932d0ee3fdcff778", "8cf39849aecfbe776b3277f86e1b3ba985519097c89eb48119b65004d27e1cf3",
            "77eb76fc81931b932c34b9b0797aeaa2fc2d6581e6e3b2d1552cb9f7d7ebcbe9", "Assets/Prefabs/Floor3/ThirdFloorApprovedArt.prefab"),
        new ReviewedTexture("Assets/Sprites/3층/Approved/3F_Right_Map_Room_WithoutFrame.png",
            "953fe5979f2941bbb6042933594fe7a8", "aa1b915db596a18cb810cbe248b87e99bb5fa0183b19a34b218aeb8bce13ef32",
            "9cee60ad567e50006328cda57842041d024aba28b076952d4b50db476470339d", "Assets/Prefabs/Floor3/ThirdFloorApprovedArt.prefab"),
        new ReviewedTexture("Assets/Sprites/PopupStore/CleanPartsV4/팝업스토어_배경비율수정_4대3_귀여운버전.png",
            "dc77a716ad970fd45803f658f0e8f933", "7a47a0ad687a0e3647532d62787048afe59c2479573649a2c2728565ab4bfb50",
            "d3df7961c296d47f20775e533287e4c8ad4432ccf77df0c47ab3a7b9b5829b3a", "Assets/Resources/UI/PopupStore/UIPopupStore.prefab")
    };

    [MenuItem("Tools/Panda Restaurant/UI Optimization/Apply Reviewed Android Backgrounds")]
    public static void ApplyReviewedAndroidBackgrounds()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling
            || BackEnd.Backend.IsInitialized || BackEnd.Backend.IsLogin || GachaReviewTestRunner.IsRunning)
            throw new InvalidOperationException("Texture apply requires idle, SDK-free Edit Mode.");
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            throw new InvalidOperationException("Select Android manually before applying reviewed textures.");
        var witness = GachaCollectionPreviewSceneWitness.Capture();
        ValidateReviewedAndroidBackgrounds(false);
        foreach (var item in ReviewedTextures)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(item.path);
            var android = importer.GetPlatformTextureSettings("Android");
            if (android.overridden) continue;
            android.overridden = true;
            android.maxTextureSize = importer.GetDefaultPlatformTextureSettings().maxTextureSize;
            android.format = TextureImporterFormat.ASTC_6x6;
            android.textureCompression = TextureImporterCompression.Compressed;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();
        }
        ValidateReviewedAndroidBackgrounds(true);
        witness.AssertUnchanged("reviewed Android background import");
        Debug.Log("REVIEWED_ANDROID_BACKGROUNDS_APPLIED: " + ReviewedTextures.Length);
    }

    internal static void ValidateReviewedAndroidBackgrounds(bool requireApplied)
    {
        foreach (var item in ReviewedTextures)
        {
            if (AssetDatabase.AssetPathToGUID(item.path) != item.guid || HashBytes(File.ReadAllBytes(item.path)) != item.imageHash)
                throw new InvalidOperationException("Reviewed image or GUID changed: " + item.path);
            string meta = File.ReadAllText(item.path + ".meta").Replace("\r\n", "\n").TrimStart('\uFEFF');
            var pattern = new Regex(@"(?ms)^  - serializedVersion: [^\n]*\n    buildTarget: Android\n.*?(?=^  - serializedVersion:|^  spriteSheet:)");
            var matches = pattern.Matches(meta);
            if (matches.Count != 1 || HashBytes(Encoding.UTF8.GetBytes(pattern.Replace(meta, ""))) != item.importerHash)
                throw new InvalidOperationException("Reviewed non-Android importer settings changed: " + item.path);
            string unchangedAndroidSettings = Regex.Replace(matches[0].Value,
                @"(?m)^    (textureFormat|textureCompression|overridden): .*$", "    $1: *");
            if (HashBytes(Encoding.UTF8.GetBytes(unchangedAndroidSettings))
                != "96553a3754bed84ff68bb777fe5c496c120b3696bf266ab456a23c54ee1b5972")
                throw new InvalidOperationException("Other Android importer settings changed: " + item.path);
            string expectedReference = "fileID: 21300000, guid: " + item.guid;
            if (!File.ReadAllText(item.prefab).Contains(expectedReference))
                throw new InvalidOperationException("Reviewed prefab sprite reference changed: " + item.prefab);
            var importer = AssetImporter.GetAtPath(item.path) as TextureImporter;
            if (importer == null || importer.textureCompression != TextureImporterCompression.Uncompressed)
                throw new InvalidOperationException("Reviewed default importer is not uncompressed: " + item.path);
            var android = importer.GetPlatformTextureSettings("Android");
            if ((requireApplied && !android.overridden) || (android.overridden
                && (android.format != TextureImporterFormat.ASTC_6x6
                    || android.maxTextureSize != importer.GetDefaultPlatformTextureSettings().maxTextureSize
                    || android.textureCompression != TextureImporterCompression.Compressed))
                || (!android.overridden && (android.format != TextureImporterFormat.Automatic
                    || android.textureCompression != TextureImporterCompression.Uncompressed)))
                throw new InvalidOperationException("Unexpected Android override: " + item.path);
        }
    }

    private static string HashBytes(byte[] bytes)
    {
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    private sealed class FinalTexture
    {
        public readonly string path, guid, sourceHash, importerHash, androidHash, prefab;
        public readonly int maxSize;
        public readonly TextureImporterFormat format;
        public FinalTexture(string path, string guid, string sourceHash, string importerHash, string androidHash,
            string prefab, int maxSize, TextureImporterFormat format)
        {
            this.path = path; this.guid = guid; this.sourceHash = sourceHash; this.importerHash = importerHash;
            this.androidHash = androidHash; this.prefab = prefab; this.maxSize = maxSize; this.format = format;
        }
    }

    private sealed class FinalAudio
    {
        public readonly string path, guid, sourceHash, importerHash;
        public readonly float originalQuality, targetQuality;
        public readonly int samples;
        public FinalAudio(string path, string guid, string sourceHash, string importerHash, float originalQuality, float targetQuality, int samples)
        {
            this.path = path; this.guid = guid; this.sourceHash = sourceHash; this.importerHash = importerHash;
            this.originalQuality = originalQuality; this.targetQuality = targetQuality;
            this.samples = samples;
        }
    }

    private static readonly FinalTexture[] FinalTextures = {
        new FinalTexture("Assets/Resources/UI/PopupStore/Account/PopupStoreTutorialGameplayV4.png",
            "2795940da5f54df2b7ada5724ef8c925", "c4f8ec300027a484c7446a940609415c0f142b13e5b11adbcc78463aa60a973a",
            "d0e08bfd47bea4c166654cebe417e32bfd5e32a1f4b32c5ddafa1b16884f92db",
            "96553a3754bed84ff68bb777fe5c496c120b3696bf266ab456a23c54ee1b5972",
            "Assets/Resources/UI/PopupStore/Account/PopupStorePhasePreviewView.prefab", 2048, TextureImporterFormat.ASTC_4x4),
        new FinalTexture("Assets/Sprites/PopupStore/Tickets/PopupStore_MiniGameTicket.png",
            "83b9fda091ad4a7b901868ae52928f29", "d211dcad474696f91efaca5ad4cbf3e14f77fa94f9d62523b54798ba02e02bf3",
            "da7f9cab1ef118bc16db655df5716600b1e8e4476d79337db930c9834dd06258",
            "b4cec463f3f812a0afc21557221c20dd36e5620b6f47b79c99512c054fb8ab68",
            "Assets/Resources/UI/PopupStore/Account/PopupStorePhasePreviewView.prefab", 1024, TextureImporterFormat.ASTC_6x6),
        new FinalTexture("Assets/Sprites/3층/FairyHouse/3F_FairyHouse_Standalone_Transparent.png",
            "f1840f21777246c69712c0da3f1a3420", "d3a92c27a8b5aa35ae09f25c9753c5bead86cd4eef60d94463d66f6a6a6a4a9e",
            "2a092e0c821259ccf78fa8e9292893c708c0f29ca916328509b5723a1cb08df3",
            "b4cec463f3f812a0afc21557221c20dd36e5620b6f47b79c99512c054fb8ab68",
            "Assets/Prefabs/Floor3/ThirdFloorFairyHouse.prefab", 1024, TextureImporterFormat.ASTC_6x6)
    };

    private static readonly FinalAudio[] FinalAudioClips = {
        new FinalAudio("Assets/Sound/Stage1/배경음/배경음_01_일반 낮,해질녘,.mp3", "1cbc4157d9944454990c073b7ba01970", "3ea9bb77b77d3dfb9a7f6ed724f3d57264ee0b2ea1a52a7f4a49077512f01209", "859862c179609fd95458359df5c2d53c8897db31bbe12055d0df0c469f81f9a5", .7f, .65f, 7411968),
        new FinalAudio("Assets/Sound/Stage1/배경음/배경음_02_비온 저녁,한밤 중.mp3", "5e906ec76c927b149b20aee29a477fbb", "e0f00b7d1b7a0aa4f5034fa9377b5416d853d9052820f7dad8b67ae21ddd9ce8", "3014733cfb9b30da840aebd4e3ad508f651059674520523faccb50712ce9963b", .7f, .65f, 5616000),
        new FinalAudio("Assets/Sound/Stage1/배경음/배경음_03_숲 속 밤.mp3", "6cbc6f22faa617041991c6bb587cda99", "6cb877aaf664e78840c4388981c9e0ef79f5791e8ba8416623e1913fed70fcb4", "f4e4ba8a2b3d7eb9603e2327bb0a1f8eb2c4eb1e1e39465751132420e1fbdaad", .7f, .65f, 6132096),
        new FinalAudio("Assets/Sound/Stage1/배경음/배경음_04_비오는날.mp3", "3eae3e2c82af4f542b2b1e2788dafa89", "ecf2d1068ead2189b7d6107e78799de87b369602eaf631f072784972bd1a5712", "f1bcaa1c5a1c9943b9a1eca958d158e2a430fb22b0bcda99fa98556c43f0e2a2", .7f, .65f, 9851904),
        new FinalAudio("Assets/Sound/Stage1/배경음/배경음_05_눈오는 날.mp3", "a0bdce3ec07d9164880973c862009c71", "36dc3eb98adab7fe47b025c5b682fdc92d356997d6e4ccc276841d9819e45aa3", "91f8898b88241256def93b403baea200631243dc8edf402ee9d997e20a827962", .7f, .65f, 5692032),
        new FinalAudio("Assets/Sound/상점/상점_BGM.mp3", "0fdc2ffc19d87d04f9fca58cc9949c20", "35c5fbdd32fdbca3e47e1466dead0f0e4285a91bc9ad3f6f873a330c87f050b9", "49e4a1972570b137d0dd19fc4fd211612d5e1348b9e2182a976ed73b63ecafa2", .7f, .65f, 7961472),
        new FinalAudio("Assets/Sound/캡슐머신/캡슐 머신_BGM.mp3", "488c4161db2eedd4cb1cca8f5a57ade9", "6d3a8d339296f95c344f56f0e059e22dca6b8e3686e286bdd52a8b6aaacbcde9", "c476cd1bf3b0ea04d685e0b1ca046276a60aa51259f4f980b86e4ef663bc3bc9", .7f, .65f, 4999680),
        new FinalAudio("Assets/Sound/미니게임/미니게임_BGM.mp3", "fbc95f0d7d782464ab51023ca2e421c2", "078babb2c19cbfaca9f2b123791130a82958f1d206f770368023f3026924b78a", "59b9819ec9dc8d13eebeff3cd7f65abd664d778f13ed138ee14feb147376531d", .9f, .8f, 2852352)
    };

    private static readonly Regex AndroidTextureBlock = new Regex(
        @"(?ms)^  - serializedVersion: [^\n]*\n    buildTarget: Android\n.*?(?=^  - serializedVersion:|^  spriteSheet:)");
    private static readonly Regex AudioOverridesBlock = new Regex(
        @"(?ms)^  platformSettingOverrides:.*?\n(?=  forceToMono:)");

    private static string NormalizedMeta(string path)
        => File.ReadAllText(path + ".meta").Replace("\r\n", "\n").TrimStart('\uFEFF');

    internal static string NormalizeFinalTextureMeta(string meta)
    {
        meta = Regex.Replace(meta, @"(?ms)(^  spriteSheet:\n)(.*?)(?=^  mipmapLimitGroupName:)",
            match => match.Groups[1].Value + Regex.Replace(match.Groups[2].Value,
                @"(?m)^(    (?:customData|indices)): *$", "$1:"));
        return Regex.Replace(meta, @"(?m)^(  (?:mipmapLimitGroupName|assetBundleName|assetBundleVariant)): *$", "$1:");
    }

    internal static bool ValidFinalAudioOverrides(string block, bool requireApplied)
    {
        if (block == "  platformSettingOverrides: {}\n") return !requireApplied;
        return Regex.IsMatch(block, @"\A  platformSettingOverrides:\n    Android:\n"
            + @"      serializedVersion: 2\n      loadType: \d+\n      sampleRateSetting: \d+\n"
            + @"      sampleRateOverride: \d+\n      compressionFormat: \d+\n"
            + @"      quality: (?:0(?:\.\d+)?|1(?:\.0+)?)\n      conversionMode: \d+\n"
            + @"      preloadAudioData: [01]\n\z");
    }

    private static void ValidateSource(string path, string guid, string sourceHash)
    {
        if (AssetDatabase.AssetPathToGUID(path) != guid || HashBytes(File.ReadAllBytes(path)) != sourceHash)
            throw new InvalidOperationException("Source or GUID changed: " + path);
    }

    internal static bool SameAudioSettingsExceptQuality(AudioImporterSampleSettings a, AudioImporterSampleSettings b)
        => a.loadType == b.loadType && a.sampleRateSetting == b.sampleRateSetting
            && a.sampleRateOverride == b.sampleRateOverride && a.compressionFormat == b.compressionFormat
            && a.conversionMode == b.conversionMode && a.preloadAudioData == b.preloadAudioData;

    internal static void ValidateFinalAndroidAssets(bool requireApplied)
    {
        foreach (var item in FinalTextures)
        {
            ValidateSource(item.path, item.guid, item.sourceHash);
            string meta = NormalizeFinalTextureMeta(NormalizedMeta(item.path));
            var matches = AndroidTextureBlock.Matches(meta);
            if (matches.Count != 1 || HashBytes(Encoding.UTF8.GetBytes(AndroidTextureBlock.Replace(meta, ""))) != item.importerHash
                || HashBytes(Encoding.UTF8.GetBytes(Regex.Replace(matches[0].Value,
                    @"(?m)^    (textureFormat|textureCompression|overridden): .*$", "    $1: *"))) != item.androidHash)
                throw new InvalidOperationException("Unexpected non-target texture settings: " + item.path);
            if (!File.ReadAllText(item.prefab).Contains("fileID: 21300000, guid: " + item.guid))
                throw new InvalidOperationException("Prefab sprite reference changed: " + item.prefab);
            if (item.guid == "83b9fda091ad4a7b901868ae52928f29"
                && !File.ReadAllText("Assets/Editor/PandaRestaurant/StaffDataValidation/UI/PopupStorePhasePreviewView.prefab")
                    .Contains("fileID: 21300000, guid: " + item.guid))
                throw new InvalidOperationException("Editor preview ticket reference changed: " + item.path);
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(item.path);
            if (sprite == null || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite, out string guid, out long fileId)
                || guid != item.guid || fileId != 21300000)
                throw new InvalidOperationException("Sprite identity changed: " + item.path);
            var importer = AssetImporter.GetAtPath(item.path) as TextureImporter;
            if (importer == null || importer.GetDefaultPlatformTextureSettings().maxTextureSize != item.maxSize)
                throw new InvalidOperationException("Unexpected default texture settings: " + item.path);
            var android = importer.GetPlatformTextureSettings("Android");
            if (android.maxTextureSize != item.maxSize || (requireApplied && !android.overridden)
                || (android.overridden && (android.format != item.format || android.textureCompression != TextureImporterCompression.Compressed))
                || (!android.overridden && (android.format != TextureImporterFormat.Automatic
                    || android.textureCompression != (item.format == TextureImporterFormat.ASTC_4x4
                        ? TextureImporterCompression.Compressed : TextureImporterCompression.Uncompressed))))
                throw new InvalidOperationException("Unexpected Android texture settings: " + item.path);
            if (android.overridden && EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android)
            {
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(item.path);
                var expected = item.format == TextureImporterFormat.ASTC_4x4 ? TextureFormat.ASTC_4x4 : TextureFormat.ASTC_6x6;
                if (texture == null || texture.format != expected)
                    throw new InvalidOperationException("Unexpected imported Android texture format: " + item.path);
            }
        }
        foreach (var item in FinalAudioClips)
        {
            ValidateSource(item.path, item.guid, item.sourceHash);
            string meta = NormalizedMeta(item.path);
            var overrides = AudioOverridesBlock.Matches(meta);
            if (overrides.Count != 1
                || HashBytes(Encoding.UTF8.GetBytes(AudioOverridesBlock.Replace(meta, "  platformSettingOverrides: {}\n"))) != item.importerHash)
                throw new InvalidOperationException("Unexpected non-Android audio settings: " + item.path);
            string overrideBlock = overrides[0].Value;
            if (!ValidFinalAudioOverrides(overrideBlock, requireApplied))
                throw new InvalidOperationException("Unexpected audio platform override: " + item.path);
            var importer = AssetImporter.GetAtPath(item.path) as AudioImporter;
            if (importer == null) throw new InvalidOperationException("Missing audio importer: " + item.path);
            var defaults = importer.defaultSampleSettings;
            if (defaults.compressionFormat != AudioCompressionFormat.Vorbis || defaults.loadType != AudioClipLoadType.CompressedInMemory
                || !Mathf.Approximately(defaults.quality, item.originalQuality) || importer.forceToMono)
                throw new InvalidOperationException("Unexpected default audio settings: " + item.path);
            bool overridden = importer.ContainsSampleSettingsOverride("Android");
            if (overridden != (overrideBlock != "  platformSettingOverrides: {}\n"))
                throw new InvalidOperationException("Audio importer and metadata disagree about Android override: " + item.path);
            if (requireApplied && !overridden) throw new InvalidOperationException("Missing Android override: " + item.path);
            if (overridden)
            {
                var android = importer.GetOverrideSampleSettings("Android");
                if (!SameAudioSettingsExceptQuality(defaults, android) || float.IsNaN(android.quality)
                    || android.quality < 0 || android.quality > item.targetQuality + .0001f
                    || (requireApplied && !Mathf.Approximately(android.quality, item.targetQuality)))
                    throw new InvalidOperationException("Unexpected Android audio override: " + item.path);
            }
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(item.path);
            if (clip == null || clip.channels != 2 || clip.frequency != 44100 || clip.samples != item.samples
                || Mathf.Abs(clip.length - item.samples / 44100f) > .001f)
                throw new InvalidOperationException("Unexpected audio channels, sample rate or duration: " + item.path);
        }
    }

    [MenuItem("Tools/Panda Restaurant/UI Optimization/Verify Final Android Size Optimizations (Read Only)")]
    public static void VerifyFinalAndroidSizeOptimizations()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating
            || BackEnd.Backend.IsInitialized || BackEnd.Backend.IsLogin || GachaReviewTestRunner.IsRunning
            || GachaCollectionFairyReviewCapture.IsRunning)
            throw new InvalidOperationException("Android optimization verification requires idle, SDK-free Edit Mode.");
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            throw new InvalidOperationException("Select Android manually before Android optimization verification.");
        var witness = GachaCollectionPreviewSceneWitness.Capture();
        ValidateFinalAndroidAssets(true);
        witness.AssertUnchanged("final Android optimization verification");
        Debug.Log("FINAL_ANDROID_SIZE_OPTIMIZATION_VERIFIED");
    }

    [MenuItem("Tools/Panda Restaurant/UI Optimization/Apply Final Android Size Optimizations")]
    public static void ApplyFinalAndroidSizeOptimizations()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating
            || BackEnd.Backend.IsInitialized || BackEnd.Backend.IsLogin || GachaReviewTestRunner.IsRunning
            || GachaCollectionFairyReviewCapture.IsRunning)
            throw new InvalidOperationException("Android optimization requires idle, SDK-free Edit Mode.");
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            throw new InvalidOperationException("Select Android manually before applying Android optimization.");
        var witness = GachaCollectionPreviewSceneWitness.Capture();
        ValidateFinalAndroidAssets(false);
        var compressedSize = typeof(AudioImporter).GetProperty("compSize", BindingFlags.Instance | BindingFlags.NonPublic);
        if (compressedSize == null) throw new MissingMemberException("Unity AudioImporter Inspector compressed size is unavailable.");
        var spriteIdentities = FinalTextures.Select(item => {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(item.path);
            return (sprite.rect, sprite.pivot, sprite.border, sprite.pixelsPerUnit);
        }).ToArray();
        int changed = 0;
        foreach (var item in FinalTextures)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(item.path);
            var android = importer.GetPlatformTextureSettings("Android");
            if (android.overridden) continue;
            android.overridden = true;
            android.format = item.format;
            android.textureCompression = TextureImporterCompression.Compressed;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();
            changed++;
        }
        Directory.CreateDirectory("Logs/UiSpriteOptimization");
        foreach (var item in FinalAudioClips)
        {
            var importer = (AudioImporter)AssetImporter.GetAtPath(item.path);
            if (importer.ContainsSampleSettingsOverride("Android")) continue;
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(item.path);
            int channels = clip.channels, frequency = clip.frequency, samples = clip.samples;
            int before = (int)compressedSize.GetValue(importer);
            var settings = importer.defaultSampleSettings;
            settings.quality = item.targetQuality;
            if (!importer.SetOverrideSampleSettings("Android", settings))
                throw new InvalidOperationException("Could not set Android audio override: " + item.path);
            importer.SaveAndReimport();
            changed++;
            importer = (AudioImporter)AssetImporter.GetAtPath(item.path);
            clip = AssetDatabase.LoadAssetAtPath<AudioClip>(item.path);
            if (clip == null || clip.channels != channels || clip.frequency != frequency || clip.samples != samples)
                throw new InvalidOperationException("Audio channel, sample rate or duration changed: " + item.path);
            int after = (int)compressedSize.GetValue(importer);
            string line = DateTime.UtcNow.ToString("O") + "\t" + item.path + "\t" + before + "\t" + after
                + "\t" + channels + "\t" + frequency + "\t" + samples;
            File.AppendAllText("Logs/UiSpriteOptimization/final-android-audio-sizes.tsv", line + Environment.NewLine);
            Debug.Log("ANDROID_AUDIO_INSPECTOR_COMPRESSED_BYTES: " + line);
            if (before <= 0 || after <= 0 || after >= before)
                Debug.LogWarning("Audio Inspector compressed size is unavailable or did not decrease: " + item.path);
        }
        ValidateFinalAndroidAssets(true);
        for (int i = 0; i < FinalTextures.Length; i++)
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(FinalTextures[i].path);
            var before = spriteIdentities[i];
            if (sprite.rect != before.rect || sprite.pivot != before.pivot || sprite.border != before.border
                || sprite.pixelsPerUnit != before.pixelsPerUnit)
                throw new InvalidOperationException("Imported sprite geometry changed: " + FinalTextures[i].path);
        }
        witness.AssertUnchanged("final Android optimization imports");
        Debug.Log("FINAL_ANDROID_SIZE_OPTIMIZATION_CHANGED: " + changed);
    }

    [MenuItem("Tools/Panda Restaurant/UI Optimization/Audit Project Textures (No Settings Changes)")]
    public static void CaptureTextureInventory()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling
            || BackEnd.Backend.IsInitialized || BackEnd.Backend.IsLogin || GachaReviewTestRunner.IsRunning)
            throw new InvalidOperationException("Texture audit requires idle, SDK-free Edit Mode.");
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            throw new InvalidOperationException("Select Android manually before this audit; the audit does not switch build targets.");

        var witness = GachaCollectionPreviewSceneWitness.Capture();
        var atlasMembership = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (string guid in AssetDatabase.FindAssets("t:SpriteAtlas", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
            if (atlas == null) throw new InvalidOperationException("Cannot load atlas: " + path);
            foreach (string source in Sources(atlas))
            {
                if (!atlasMembership.TryGetValue(source, out var list))
                    atlasMembership.Add(source, list = new List<string>());
                list.Add(path);
            }
        }

        var references = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (string path in AssetDatabase.GetAllAssetPaths().Where(path => path.StartsWith("Assets/", StringComparison.Ordinal)
            && new[] { ".unity", ".prefab", ".asset" }.Contains(Path.GetExtension(path))))
        {
            foreach (string dependency in AssetDatabase.GetDependencies(path, false))
            {
                if (dependency == path) continue;
                if (!references.TryGetValue(dependency, out var list))
                    references.Add(dependency, list = new List<string>());
                list.Add(path);
            }
        }

        var packedBytes = new Dictionary<string, ulong>(StringComparer.Ordinal);
        var build = BuildReport.GetLatestReport();
        if (build != null)
            foreach (var packed in build.packedAssets)
                foreach (var item in packed.contents)
                    if (!string.IsNullOrEmpty(item.sourceAssetPath))
                    {
                        packedBytes.TryGetValue(item.sourceAssetPath, out ulong previous);
                        packedBytes[item.sourceAssetPath] = checked(previous + item.packedSize);
                    }

        var rows = new List<TextureInventoryItem>();
        var unsupported = new List<string>();
        string[] textureGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets" }).Distinct().ToArray();
        int textureObjectCount = 0;
        int spriteObjectCount = AssetDatabase.FindAssets("t:Sprite", new[] { "Assets" }).Distinct()
            .Select(AssetDatabase.GUIDToAssetPath)
            .Sum(path => AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().Count());
        using (var hash = SHA256.Create())
        {
            foreach (string guid in textureGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                var assets = AssetDatabase.LoadAllAssetsAtPath(path);
                textureObjectCount += assets.OfType<Texture2D>().Count();
                if (importer == null || texture == null || !File.Exists(path))
                {
                    unsupported.Add(path);
                    continue;
                }
                importer.GetSourceTextureWidthAndHeight(out int sourceWidth, out int sourceHeight);
                long memory = EstimateGpuBytes(texture);
                string sha;
                using (var stream = File.OpenRead(path))
                    sha = BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
                atlasMembership.TryGetValue(path, out var atlases);
                references.TryGetValue(path, out var referrers);
                packedBytes.TryGetValue(path, out ulong size);
                var sprites = assets.OfType<Sprite>().Select(sprite => {
                    if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite, out string spriteGuid, out long fileId))
                        throw new InvalidOperationException("Cannot resolve sprite identity: " + path + " / " + sprite.name);
                    return new SpriteIdentity {
                        name = sprite.name, guid = spriteGuid, fileId = fileId,
                        rect = sprite.rect, pivot = sprite.pivot, border = sprite.border,
                        pixelsPerUnit = sprite.pixelsPerUnit
                    };
                }).ToArray();
                var spriteSettings = new TextureImporterSettings();
                importer.ReadTextureSettings(spriteSettings);
                rows.Add(new TextureInventoryItem {
                    path = path, guid = guid, sha256 = sha, sourceBytes = new FileInfo(path).Length,
                    sourceWidth = sourceWidth, sourceHeight = sourceHeight,
                    importedWidth = texture.width, importedHeight = texture.height,
                    spriteCount = sprites.Length, sprites = sprites,
                    defaultMaxSize = importer.GetDefaultPlatformTextureSettings().maxTextureSize,
                    defaultSettings = JsonUtility.ToJson(importer.GetDefaultPlatformTextureSettings()),
                    androidSettings = JsonUtility.ToJson(importer.GetPlatformTextureSettings("Android")),
                    actualFormat = texture.format.ToString(), graphicsFormat = texture.graphicsFormat.ToString(),
                    readable = importer.isReadable, mipmaps = importer.mipmapEnabled,
                    alphaSource = importer.alphaSource.ToString(), alphaIsTransparency = importer.alphaIsTransparency,
                    textureType = importer.textureType.ToString(), spriteMode = importer.spriteImportMode.ToString(),
                    spriteMeshType = spriteSettings.spriteMeshType.ToString(),
                    resources = path.IndexOf("/Resources/", StringComparison.OrdinalIgnoreCase) >= 0,
                    atlases = (atlases ?? new List<string>()).OrderBy(value => value).ToArray(),
                    references = (referrers ?? new List<string>()).OrderBy(value => value).ToArray(),
                    estimatedGpuBytes = memory, packedBuildBytes = size,
                    presentInBuildReport = packedBytes.ContainsKey(path)
                });
            }
        }
        witness.AssertUnchanged("Android texture inventory");
        var report = new TextureInventory {
            unity = Application.unityVersion, target = EditorUserBuildSettings.activeBuildTarget.ToString(),
            buildTarget = build == null ? "No previous BuildReport" : build.summary.platform.ToString(),
            buildEndedUtc = build == null ? "" : build.summary.buildEndedAt.ToUniversalTime().ToString("O"),
            buildTotalBytes = build == null ? 0 : build.summary.totalSize,
            note = "Imported format and GPU estimate describe the active Android import, not device memory or a readable CPU copy. BuildReport sizes are historical packed asset sizes, not APK compressed sizes. Missing report entries do not prove exclusion.",
            textureAssetPaths = textureGuids.Length, textureObjects = textureObjectCount, spriteObjects = spriteObjectCount,
            atlasCount = AssetDatabase.FindAssets("t:SpriteAtlas", new[] { "Assets" }).Distinct().Count(),
            duplicateImages = rows.GroupBy(item => item.sha256).Where(group => group.Count() > 1)
                .Select(group => new DuplicateImages {
                    sha256 = group.Key, sourceBytesPerFile = group.First().sourceBytes,
                    paths = group.Select(item => item.path).OrderBy(path => path).ToArray()
                }).OrderByDescending(group => group.sourceBytesPerFile * (group.paths.Length - 1)).ToArray(),
            skippedNonTextureImporterAssets = unsupported.OrderBy(value => value).ToArray(),
            textures = rows.OrderBy(item => item.path).ToArray()
        };
        Directory.CreateDirectory("Logs/UiSpriteOptimization");
        File.WriteAllText("Logs/UiSpriteOptimization/texture-inventory.json", JsonUtility.ToJson(report, true));
        var csv = new StringBuilder();
        csv.AppendLine("path,guid,sha256,sourceBytes,sourceWidth,sourceHeight,importedWidth,importedHeight,spriteCount,defaultMaxSize,defaultSettings,androidSettings,actualFormat,graphicsFormat,readable,mipmaps,alphaSource,alphaIsTransparency,textureType,spriteMode,spriteMeshType,resources,atlases,references,estimatedGpuBytes,presentInBuildReport,packedBuildBytes");
        foreach (var row in report.textures)
            csv.AppendLine(string.Join(",", new[] {
                Csv(row.path), Csv(row.guid), Csv(row.sha256), row.sourceBytes.ToString(),
                row.sourceWidth.ToString(), row.sourceHeight.ToString(), row.importedWidth.ToString(),
                row.importedHeight.ToString(), row.spriteCount.ToString(), row.defaultMaxSize.ToString(),
                Csv(row.defaultSettings), Csv(row.androidSettings), Csv(row.actualFormat), Csv(row.graphicsFormat),
                row.readable.ToString(), row.mipmaps.ToString(), Csv(row.alphaSource), row.alphaIsTransparency.ToString(),
                Csv(row.textureType), Csv(row.spriteMode), Csv(row.spriteMeshType), row.resources.ToString(), Csv(string.Join("|", row.atlases)),
                Csv(string.Join("|", row.references)), row.estimatedGpuBytes.ToString(),
                row.presentInBuildReport.ToString(), row.packedBuildBytes.ToString() }));
        File.WriteAllText("Logs/UiSpriteOptimization/texture-inventory.csv", csv.ToString(), new UTF8Encoding(true));
        Debug.Log("TEXTURE_INVENTORY_COMPLETED: " + rows.Count + " textures; skipped " + unsupported.Count + " non-importer assets.");
    }

    private static string Csv(string value) => "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";

    private static long EstimateGpuBytes(Texture2D texture)
    {
        long bytes = 0;
        int width = texture.width, height = texture.height;
        for (int level = 0; level < texture.mipmapCount; level++)
        {
            bytes += GraphicsFormatUtility.ComputeMipmapSize(width, height, texture.graphicsFormat);
            width = Math.Max(1, width / 2);
            height = Math.Max(1, height / 2);
        }
        return bytes;
    }

    [MenuItem("Tools/Panda Restaurant/UI Optimization/Audit Android Atlases (No Settings Changes)")]
    public static void Capture()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling
            || BackEnd.Backend.IsInitialized || BackEnd.Backend.IsLogin || GachaReviewTestRunner.IsRunning)
            throw new InvalidOperationException("Atlas audit requires idle, SDK-free Edit Mode.");
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            throw new InvalidOperationException("Select Android manually before this audit; the audit does not switch build targets.");

        var witness = GachaCollectionPreviewSceneWitness.Capture();
        var all = AssetDatabase.FindAssets("t:SpriteAtlas", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath)
            .Select(path => new { Path = path, Atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path) })
            .Where(item => item.Atlas != null).ToArray();
        var paths = all.Select(item => item.Path).OrderBy(path => path).ToArray();
        var memberships = all.ToDictionary(item => item.Path, item => Sources(item.Atlas));
        var reports = new List<AtlasReport>();
        foreach (var path in paths)
        {
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
            if (atlas.GetPackables().Length > 0)
                SpriteAtlasUtility.PackAtlases(new[] { atlas }, BuildTarget.Android, false);
            var android = atlas.GetPlatformSettings("Android");
            var previewMethod = typeof(SpriteAtlasExtensions).GetMethod("GetPreviewTextures",
                BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(SpriteAtlas) }, null)
                ?? throw new NotSupportedException("This Unity editor does not expose atlas preview textures.");
            var textures = atlas.GetPackables().Length == 0 ? Array.Empty<Texture2D>()
                : (Texture2D[])previewMethod.Invoke(null, new object[] { atlas });
            if (textures == null) textures = Array.Empty<Texture2D>();
            reports.Add(new AtlasReport {
                path = path, spriteCount = atlas.spriteCount,
                packableCount = atlas.GetPackables().Length,
                pageNote = textures.Length == 0 ? "No preview pages available." : "Unused packing area is not available from this preview API.",
                textureSettings = new AtlasTextureSettings {
                    readable = atlas.GetTextureSettings().readable,
                    generateMipMaps = atlas.GetTextureSettings().generateMipMaps,
                    filterMode = atlas.GetTextureSettings().filterMode.ToString()
                },
                androidSettings = JsonUtility.ToJson(android),
                pages = textures.Select(texture => new Page {
                    width = texture.width, height = texture.height, format = texture.format.ToString(),
                    graphicsFormat = texture.graphicsFormat.ToString(), estimatedGpuBytes = EstimateGpuBytes(texture) }).ToArray(),
                sources = memberships[path].OrderBy(value => value).ToArray(),
                overlaps = memberships.Where(item => item.Key != path)
                    .Select(item => new Overlap {
                        atlas = item.Key, sources = memberships[path].Intersect(item.Value).OrderBy(value => value).ToArray() })
                    .Where(item => item.sources.Length > 0).ToArray()
            });
        }
        witness.AssertUnchanged("Android atlas packing audit");
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        File.WriteAllText(Output, JsonUtility.ToJson(new Report {
            unity = Application.unityVersion, target = EditorUserBuildSettings.activeBuildTarget.ToString(),
            spritePackerMode = EditorSettings.spritePackerMode.ToString(),
            androidBuildSubtarget = EditorUserBuildSettings.androidBuildSubtarget.ToString(),
            graphicsApis = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android).Select(api => api.ToString()).ToArray(),
            androidMinSdk = PlayerSettings.Android.minSdkVersion.ToString(),
            androidArchitectures = PlayerSettings.Android.targetArchitectures.ToString(),
            sceneBefore = witness.Summary, sceneAfter = GachaCollectionPreviewSceneWitness.Capture().Summary,
            atlases = reports.ToArray()
        }, true));
        var csv = new StringBuilder("path,packableCount,spriteCount,page,width,height,format,graphicsFormat,estimatedGpuBytes\n");
        foreach (var report in reports)
        {
            if (report.pages.Length == 0)
                csv.AppendLine(string.Join(",", new[] { Csv(report.path), report.packableCount.ToString(), report.spriteCount.ToString(), "", "", "", "", "", "" }));
            for (int i = 0; i < report.pages.Length; i++)
            {
                var page = report.pages[i];
                csv.AppendLine(string.Join(",", new[] { Csv(report.path), report.packableCount.ToString(), report.spriteCount.ToString(),
                    i.ToString(), page.width.ToString(), page.height.ToString(), Csv(page.format), Csv(page.graphicsFormat),
                    page.estimatedGpuBytes.ToString() }));
            }
        }
        File.WriteAllText("Logs/UiSpriteOptimization/atlas-audit.csv", csv.ToString(), new UTF8Encoding(true));
        Debug.Log("UI_SPRITE_ATLAS_AUDIT_COMPLETED: " + Path.GetFullPath(Output));
    }

    private static HashSet<string> Sources(SpriteAtlas atlas)
    {
        var sources = new HashSet<string>(StringComparer.Ordinal);
        foreach (Object packable in atlas.GetPackables())
        {
            string path = AssetDatabase.GetAssetPath(packable);
            if (AssetDatabase.IsValidFolder(path))
            {
                foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { path }))
                    sources.Add(AssetDatabase.GUIDToAssetPath(guid));
            }
            else sources.Add(path);
        }
        return sources;
    }

    public static void CaptureSlotInventory(Action<Component> verify = null)
    {
        using (var scope = new Flow())
        {
            foreach (Type type in new[] { typeof(FurnitureDataManager), typeof(KitchenUtensilDataManager) })
            {
                foreach (var field in type.GetFields(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static))
                {
                    if (field.Name == "_instance") continue;
                    object empty = field.FieldType.IsArray
                        ? Array.CreateInstance(field.FieldType.GetElementType(), ((Array)field.GetValue(null)).Length)
                        : Activator.CreateInstance(field.FieldType);
                    scope.Swap(type, field.Name, empty);
                }
                type.GetMethod("InitData", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                    .Invoke(null, null);
            }
            scope.Swap(typeof(FurnitureDataManager), "_instance", scope.Create<FurnitureDataManager>());
            scope.Swap(typeof(KitchenUtensilDataManager), "_instance", scope.Create<KitchenUtensilDataManager>());
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene("Assets/Scenes/Stage1.unity");
            try
            {
                var furniture = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<UIFurniture>(true)).Single();
                var kitchen = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<UIKitchen>(true)).Single();
                furniture.gameObject.SetActive(false);
                kitchen.gameObject.SetActive(false);
                var reports = new List<SlotInventory>();
                foreach (Component view in new Component[] { furniture, kitchen })
                {
                    int categoryCount = view is UIFurniture ? (int)FurnitureType.Length : (int)KitchenUtensilType.Length;
                    var capacities = new int[categoryCount];
                    for (int type = 0; type < categoryCount; type++)
                        for (int floor = 0; floor < (int)ERestaurantFloorType.Length; floor++)
                            capacities[type] = Mathf.Max(capacities[type], view is UIFurniture
                                ? FurnitureDataManager.Instance.GetFurnitureDataList((FurnitureType)type, (ERestaurantFloorType)floor).Count
                                : KitchenUtensilDataManager.Instance.GetKitchenUtensilDataList((KitchenUtensilType)type, (ERestaurantFloorType)floor).Count);
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    Invoke(view, "InitializeSlots");
                    watch.Stop();
                    var slots = Get<List<UIRestaurantAdminFoodTypeSlot>>(view, "_slots");
                    if (slots.Count != capacities.Max())
                        throw new InvalidOperationException("Shared slot pool does not cover every category and floor.");
                    reports.Add(new SlotInventory {
                        view = view.GetType().Name, counts = capacities,
                        total = slots.Count, maxCategory = capacities.Max(),
                        editModeInitializeMilliseconds = watch.Elapsed.TotalMilliseconds
                    });
                    verify?.Invoke(view);
                }
                Directory.CreateDirectory("Logs/UiSpriteOptimization");
                File.WriteAllText("Logs/UiSpriteOptimization/slot-inventory.json",
                    JsonUtility.ToJson(new SlotInventories { views = reports.ToArray() }, true));
            }
            finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
        }
    }

    public static void ConsolidateVerifiedWallpapers()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling
            || BackEnd.Backend.IsInitialized || BackEnd.Backend.IsLogin || GachaReviewTestRunner.IsRunning)
            throw new InvalidOperationException("Consolidation requires idle, SDK-free Edit Mode.");
        var witness = GachaCollectionPreviewSceneWitness.Capture();
        var candidates = new List<Wallpaper>();
        var atlasSources = AssetDatabase.FindAssets("t:SpriteAtlas").Select(AssetDatabase.GUIDToAssetPath)
            .Select(AssetDatabase.LoadAssetAtPath<SpriteAtlas>).Where(atlas => atlas != null)
            .SelectMany(Sources).ToHashSet(StringComparer.Ordinal);
        var dependencyPaths = AssetDatabase.GetAllAssetPaths().Where(path => path.StartsWith("Assets/", StringComparison.Ordinal)
            && new[] { ".unity", ".prefab", ".asset", ".anim", ".controller", ".overrideController", ".mat", ".playable",
                ".spriteatlas", ".spriteatlasv2" }.Contains(Path.GetExtension(path))).ToArray();
        var dependencies = new HashSet<string>(StringComparer.Ordinal);
        foreach (string path in dependencyPaths)
            foreach (string dependency in AssetDatabase.GetDependencies(path, false))
                if (dependency != path) dependencies.Add(dependency);
        var loadedRoots = Resources.FindObjectsOfTypeAll<GameObject>()
            .Where(item => item.scene.IsValid() && item.transform.parent == null).Cast<Object>().ToArray();
        foreach (Object dependency in EditorUtility.CollectDependencies(loadedRoots))
            dependencies.Add(AssetDatabase.GetAssetPath(dependency));
        foreach (int id in Enumerable.Range(19, 17))
        {
            string duplicateFolder = "Assets/Resources/FurnitureData/Sprites/벽지";
            string[] matches = Directory.GetFiles(duplicateFolder, "WALLPAPER" + id + "_*.png");
            if (matches.Length != 1) throw new InvalidOperationException("Wallpaper candidate is ambiguous: " + id);
            string duplicate = matches[0].Replace('\\', '/');
            string canonical = "Assets/Resources/FurnitureData/Sprites/" + id + "/" + Path.GetFileName(duplicate);
            if (!File.Exists(canonical)) throw new FileNotFoundException("Canonical wallpaper missing.", canonical);
            using (var hash = SHA256.Create())
                if (!hash.ComputeHash(File.ReadAllBytes(canonical)).SequenceEqual(hash.ComputeHash(File.ReadAllBytes(duplicate))))
                    throw new InvalidOperationException("Wallpaper PNG differs: " + duplicate);
            Func<string, string> importer = path => Regex.Replace(File.ReadAllText(path + ".meta"), @"(?m)^guid: \w+\r?\n", "");
            if (importer(canonical) != importer(duplicate))
                throw new InvalidOperationException("Wallpaper importer differs: " + duplicate);
            if (dependencies.Contains(duplicate) || atlasSources.Contains(duplicate))
                throw new InvalidOperationException("Wallpaper has serialized/atlas dependencies: " + duplicate);
            var canonicalSprites = AssetDatabase.LoadAllAssetsAtPath(canonical).OfType<Sprite>().ToArray();
            var duplicateSprites = AssetDatabase.LoadAllAssetsAtPath(duplicate).OfType<Sprite>().ToArray();
            if (canonicalSprites.Length != 1 || duplicateSprites.Length != 1)
                throw new InvalidOperationException("Only single-sprite wallpapers were reviewed: " + duplicate);
            Sprite a = canonicalSprites[0], b = duplicateSprites[0];
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(a, out string canonicalGuid, out long canonicalId)
                || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(b, out string duplicateGuid, out long duplicateId))
                throw new InvalidOperationException("Cannot resolve wallpaper sprite IDs: " + duplicate);
            if (canonicalId != duplicateId || a.name != b.name || a.rect != b.rect || a.pivot != b.pivot
                || a.pixelsPerUnit != b.pixelsPerUnit || a.border != b.border)
                throw new InvalidOperationException("Wallpaper sprite identity/geometry differs: " + duplicate);
            candidates.Add(new Wallpaper { canonical = canonical, duplicate = duplicate, canonicalGuid = canonicalGuid,
                duplicateGuid = duplicateGuid, fileId = canonicalId, sourceBytes = new FileInfo(duplicate).Length });
        }
        // The production loader enumerates numeric sets 01..68; it never loads the category folder.
        // Identical wallpaper names and single-sprite IDs are retained at those existing resource paths.
        foreach (var item in candidates)
        {
            if (!AssetDatabase.DeleteAsset(item.duplicate))
                throw new IOException("Could not remove reviewed duplicate: " + item.duplicate);
            item.removed = true;
            Directory.CreateDirectory("Logs/UiSpriteOptimization");
            File.WriteAllText("Logs/UiSpriteOptimization/wallpaper-consolidation.json",
                JsonUtility.ToJson(new Wallpapers { items = candidates.ToArray() }, true));
            if (AssetDatabase.AssetPathToGUID(item.canonical) != item.canonicalGuid
                || AssetDatabase.LoadAssetAtPath<Sprite>(item.canonical) == null)
                throw new InvalidOperationException("Canonical wallpaper changed: " + item.canonical);
        }
        witness.AssertUnchanged("reviewed wallpaper consolidation");
        Debug.Log("UI_SPRITE_WALLPAPERS_CONSOLIDATED: " + candidates.Count);
    }

    [Serializable] private sealed class Wallpapers { public Wallpaper[] items; }
    [Serializable] private sealed class Wallpaper
    {
        public string canonical, duplicate, canonicalGuid, duplicateGuid;
        public long fileId, sourceBytes;
        public bool removed;
    }

    [Serializable] private sealed class SlotInventories
    {
        public string scope = "Actual InitializeSlots in an inactive disposable EditMode PreviewScene; not gameplay first-open CPU or GC Alloc.";
        public SlotInventory[] views;
    }
    [Serializable] private sealed class SlotInventory
    {
        public string view;
        public int[] counts;
        public int total, maxCategory;
        public double editModeInitializeMilliseconds;
    }

    [Serializable] private sealed class Report
    {
        public string unity, target, spritePackerMode, androidBuildSubtarget, sceneBefore, sceneAfter, androidMinSdk, androidArchitectures;
        public string[] graphicsApis;
        public AtlasReport[] atlases;
    }
    [Serializable] private sealed class AtlasReport
    {
        public string path, androidSettings, pageNote;
        public AtlasTextureSettings textureSettings;
        public int spriteCount, packableCount;
        public Page[] pages;
        public string[] sources;
        public Overlap[] overlaps;
    }
    [Serializable] private sealed class Page { public int width, height; public string format, graphicsFormat; public long estimatedGpuBytes; }
    [Serializable] private sealed class Overlap { public string atlas; public string[] sources; }
    [Serializable] private sealed class AtlasTextureSettings { public bool readable, generateMipMaps; public string filterMode; }
    [Serializable] private sealed class TextureInventory
    {
        public string unity, target, buildTarget, buildEndedUtc, note;
        public ulong buildTotalBytes;
        public int textureAssetPaths, textureObjects, spriteObjects, atlasCount;
        public string[] skippedNonTextureImporterAssets;
        public TextureInventoryItem[] textures;
        public DuplicateImages[] duplicateImages;
    }
    [Serializable] private sealed class DuplicateImages { public string sha256; public long sourceBytesPerFile; public string[] paths; }
    [Serializable] private sealed class TextureInventoryItem
    {
        public string path, guid, sha256, defaultSettings, androidSettings, actualFormat, graphicsFormat, alphaSource, textureType, spriteMode, spriteMeshType;
        public long sourceBytes, estimatedGpuBytes;
        public ulong packedBuildBytes;
        public int sourceWidth, sourceHeight, importedWidth, importedHeight, spriteCount, defaultMaxSize;
        public bool readable, mipmaps, alphaIsTransparency, resources, presentInBuildReport;
        public string[] atlases, references;
        public SpriteIdentity[] sprites;
    }
    [Serializable] private sealed class SpriteIdentity
    {
        public string name, guid;
        public long fileId;
        public Rect rect;
        public Vector2 pivot;
        public Vector4 border;
        public float pixelsPerUnit;
    }
}
#endif
