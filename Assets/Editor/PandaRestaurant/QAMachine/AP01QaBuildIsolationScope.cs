#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Only entered by the explicit independent QA Player builder. Ordinary builds
// retain their packages, service settings and assembly selection unchanged.
public sealed class AP01QaBuildIsolationScope : IDisposable
{
    private static AP01QaBuildIsolationScope current;
    public static string LastEvidencePath { get; private set; }
    public static string LastEvidenceBuildId { get; private set; }
    private readonly List<AssetLocation> moved = new List<AssetLocation>();
    private readonly List<string> excludedAssemblies = new List<string>();
    private readonly List<SerializationLocation> serializationAssets = new List<SerializationLocation>();
    private int checkedPackedFiles, checkedPackedEntries;
    private bool packedServiceSettingsAbsent, generatedServiceConfigAbsent;
    private string removedGeneratedServiceConfigSha256;
    private bool generatedServiceInitializersAbsent;
    private string initializerRegistryBeforeSha256, initializerRegistryAfterSha256;
    private readonly List<string> removedInitializerEntries = new List<string>();
    private readonly string projectRoot, staging, evidencePath;
    private readonly string buildId;
    private bool disposed;

    [Serializable] private sealed class AssetLocation
    {
        public string originalPath, temporaryEditorPath, assetSha256, metaSha256;
        public bool restored;
    }
    [Serializable] private sealed class ScopeEvidence
    {
        public string utc, buildId, scope = "EXPLICIT_QA_PLAYER_BUILD_ONLY", status;
        public List<AssetLocation> settings;
        public List<string> excludedAssemblies;
        public List<SerializationLocation> serializationAssets;
        public int checkedPackedFiles, checkedPackedEntries;
        public bool packedServiceSettingsAbsent, generatedServiceConfigAbsent;
        public string removedGeneratedServiceConfigSha256;
        public bool generatedServiceInitializersAbsent;
        public string initializerRegistryBeforeSha256, initializerRegistryAfterSha256;
        public List<string> removedInitializerEntries;
        public string pluginPolicy = "No PluginImporter or platform settings mutated. Unexpected compatible native SDK plugins block this build.";
    }
    [Serializable] private sealed class SerializationLocation
    {
        public string path, beforeSha256, afterBuildSha256, restoredSha256, metaSha256;
        public bool restored;
        [NonSerialized] public byte[] before;
        [NonSerialized] public UnityEngine.Object asset;
        [NonSerialized] public string beforeMemory;
    }

    public static IDisposable Enter(string buildId)
    {
        if (current != null) throw new InvalidOperationException("A QA build isolation scope is already active.");
        if (!Guid.TryParseExact(buildId, "N", out var parsed) || parsed == Guid.Empty || parsed.ToString("N") != buildId)
            throw new ArgumentException("An exact nonempty QA build identity is required.", nameof(buildId));
        LastEvidencePath = null;
        LastEvidenceBuildId = null;
        var scope = new AP01QaBuildIsolationScope(buildId);
        current = scope;
        try { scope.Prepare(); return scope; }
        catch { scope.Dispose(); throw; }
    }

    private AP01QaBuildIsolationScope(string buildId)
    {
        this.buildId = buildId;
        projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string id = Guid.NewGuid().ToString("N");
        staging = "Assets/Editor/PandaRestaurant/QABuildExclusions/" + id;
        evidencePath = Path.Combine(projectRoot, "Logs/QAMachineDevelopment/QAServiceBuildScopes", id + ".json");
    }

    private void Prepare()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("QA build isolation requires Edit Mode.");
        // These existing URP assets are serialized by Unity during a Windows
        // build. Preserve bytes only when the observed rewrite is line endings
        // or a UTF-8 BOM; any semantic change is retained and blocks acceptance.
        foreach (string path in new[] { "Assets/2D Pipeline.asset", "Assets/UniversalRenderPipelineGlobalSettings.asset",
            "Assets/Settings/URP-Balanced.asset", "Assets/Settings/URP-Performant.asset" })
        {
            string full = Path.Combine(projectRoot, path);
            if (!File.Exists(full)) throw new InvalidOperationException("Required serialization asset missing: " + path);
            RejectReparse(full);
            UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
            if (asset == null || EditorUtility.IsDirty(asset))
                throw new InvalidOperationException("Dirty or unavailable serialization asset: " + path);
            serializationAssets.Add(new SerializationLocation { path = path, asset = asset,
                beforeMemory = JsonUtility.ToJson(asset),
                before = File.ReadAllBytes(full), beforeSha256 = Hash(full), metaSha256 = Hash(full + ".meta") });
        }
        // These settings are loaded by Resources.Load and must never enter the
        // QA payload. Move the existing assets (GUID preserved), do not copy or
        // inspect their contents. Dispose restores exact content and metadata.
        string[] settings = {
            "Assets/TheBackend/Resources/TheBackendSettings.asset",
            "Assets/TheBackend/Resources/TheBackendMultiSetting.asset",
            "Assets/TheBackend/Resources/TheBackendGoogleSettingsForAndroid.asset",
            "Assets/LevelPlay/Resources/LevelPlayMediationSettings.asset",
            "Assets/LevelPlay/Resources/LevelPlayMediatedNetworkSettings.asset",
            "Assets/Resources/IAPProductCatalog.json"
        };
        foreach (PluginImporter importer in PluginImporter.GetAllImporters())
        {
            string path = importer.assetPath.Replace('\\', '/');
            bool service = path.StartsWith("Assets/TheBackend/", StringComparison.Ordinal)
                || path.StartsWith("Assets/LevelPlay/", StringComparison.Ordinal)
                || path.StartsWith("Packages/com.unity.services.levelplay/", StringComparison.Ordinal)
                || path.StartsWith("Packages/com.unity.purchasing/", StringComparison.Ordinal);
            if (service && importer.isNativePlugin && importer.GetCompatibleWithPlatform(BuildTarget.StandaloneWindows64))
                throw new InvalidOperationException("Unreviewed compatible native service plugin: " + path);
        }
        foreach (string path in settings)
        {
            string full = Path.Combine(projectRoot, path);
            if (!File.Exists(full)) continue;
            RejectReparse(full);
            var location = new AssetLocation { originalPath = path,
                temporaryEditorPath = staging + "/" + Path.GetFileName(path),
                assetSha256 = Hash(full), metaSha256 = Hash(full + ".meta") };
            EnsureAssetFolder(staging);
            moved.Add(location); // journal before mutation, including failures
            SaveEvidence("PREPARING");
            string error = AssetDatabase.MoveAsset(path, location.temporaryEditorPath);
            if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException("QA setting exclusion failed: " + path + ": " + error);
        }
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        SaveEvidence("ACTIVE");
    }

    private static void RejectReparse(string full)
    {
        string stop = Path.GetFullPath(Application.dataPath);
        for (string path = full; path != null; path = Path.GetDirectoryName(path))
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Reparse path rejected in QA build scope.");
            if (string.Equals(path, stop, StringComparison.OrdinalIgnoreCase)) return;
        }
        throw new InvalidOperationException("Setting is outside Assets.");
    }
    private static string Hash(string path)
    {
        using (var sha = SHA256.Create()) using (var input = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
    }
    private static void EnsureAssetFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        string parent = folder.Substring(0, folder.LastIndexOf('/'));
        EnsureAssetFolder(parent);
        AssetDatabase.CreateFolder(parent, folder.Substring(folder.LastIndexOf('/') + 1));
    }
    private void SaveEvidence(string status)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(evidencePath));
        File.WriteAllText(evidencePath, JsonUtility.ToJson(new ScopeEvidence {
            utc = DateTime.UtcNow.ToString("o"), buildId = buildId, status = status, settings = moved,
            excludedAssemblies = excludedAssemblies, checkedPackedFiles = checkedPackedFiles,
            checkedPackedEntries = checkedPackedEntries, packedServiceSettingsAbsent = packedServiceSettingsAbsent,
            generatedServiceConfigAbsent = generatedServiceConfigAbsent,
            serializationAssets = serializationAssets,
            generatedServiceInitializersAbsent = generatedServiceInitializersAbsent,
            initializerRegistryBeforeSha256 = initializerRegistryBeforeSha256,
            initializerRegistryAfterSha256 = initializerRegistryAfterSha256,
            removedInitializerEntries = removedInitializerEntries,
            removedGeneratedServiceConfigSha256 = removedGeneratedServiceConfigSha256 }, true));
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        var errors = new List<string>();
        for (int i = moved.Count - 1; i >= 0; --i)
        {
            AssetLocation item = moved[i];
            try
            {
                string original = Path.Combine(projectRoot, item.originalPath);
                string temporary = Path.Combine(projectRoot, item.temporaryEditorPath);
                if (File.Exists(temporary))
                {
                    if (File.Exists(original)) throw new IOException("Original path unexpectedly occupied.");
                    string error = AssetDatabase.MoveAsset(item.temporaryEditorPath, item.originalPath);
                    if (!string.IsNullOrEmpty(error)) throw new IOException(error);
                }
                item.restored = File.Exists(original) && Hash(original) == item.assetSha256 && Hash(original + ".meta") == item.metaSha256;
                if (!item.restored) throw new IOException("Asset or metadata hash mismatch.");
            }
            catch (Exception ex) { errors.Add(item.originalPath + ": " + ex.Message); }
        }
        foreach (SerializationLocation item in serializationAssets)
        {
            try
            {
                string full = Path.Combine(projectRoot, item.path);
                RejectReparse(full);
                item.afterBuildSha256 = Hash(full);
                if (Hash(full + ".meta") != item.metaSha256 ||
                    NormalizeSerialization(File.ReadAllBytes(full)) != NormalizeSerialization(item.before) ||
                    JsonUtility.ToJson(item.asset) != item.beforeMemory)
                    throw new IOException("Unowned semantic or metadata change; retained for review.");
                // The asset was clean on entry and its values are unchanged.
                // Do not save user assets or invoke a global SaveAssets call.
                EditorUtility.ClearDirty(item.asset);
                if (item.afterBuildSha256 != item.beforeSha256) File.WriteAllBytes(full, item.before);
                item.restoredSha256 = Hash(full);
                item.restored = item.restoredSha256 == item.beforeSha256;
                if (!item.restored) throw new IOException("Serialization byte restoration failed.");
            }
            catch (Exception ex) { errors.Add(item.path + ": " + ex.Message); }
        }
        current = null; // ordinary builds must never inherit the filter
        SaveEvidence(errors.Count == 0 ? "RESTORED_EXACT_CONTENT_AND_META" : "RESTORATION_FAILED");
        LastEvidencePath = evidencePath;
        LastEvidenceBuildId = buildId;
        if (AssetDatabase.IsValidFolder(staging) && !Directory.EnumerateFileSystemEntries(Path.Combine(projectRoot, staging)).Any())
            AssetDatabase.DeleteAsset(staging); // only this scope's empty generated folder
        if (errors.Count != 0) throw new InvalidOperationException("QA build settings restoration failed: " + string.Join("; ", errors));
    }
    private static string NormalizeSerialization(byte[] bytes)
    {
        return new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF').Replace("\r\n", "\n");
    }

    public sealed class AssemblyFilter : IFilterBuildAssemblies
    {
        public int callbackOrder { get { return 10000; } }
        public string[] OnFilterAssemblies(BuildOptions options, string[] assemblies)
        {
            if (current == null) return assemblies;
            var result = new List<string>();
            foreach (string path in assemblies)
            {
                string name = Path.GetFileNameWithoutExtension(path);
                bool externalService = name == "Unity.LevelPlay" || name.StartsWith("Unity.Purchasing", StringComparison.Ordinal)
                    || name.StartsWith("Unity.Services.", StringComparison.Ordinal)
                    || name.StartsWith("TheBackend.ToolKit.GoogleLogin", StringComparison.Ordinal);
                if (externalService) current.excludedAssemblies.Add(name);
                else result.Add(path);
            }
            current.SaveEvidence("ASSEMBLIES_FILTERED");
            return result.ToArray();
        }
    }

    // Resources assets can otherwise be packed even when no scene references
    // them. Check the actual build report before any QA Player is authorized.
    public sealed class PackedAssetCheck : IPostprocessBuildWithReport
    {
        public int callbackOrder { get { return 10000; } }
        public void OnPostprocessBuild(BuildReport report)
        {
            if (current == null) return;
            if (report.packedAssets == null || report.packedAssets.Length == 0)
                throw new BuildFailedException("QA packed-asset evidence is unavailable.");
            current.checkedPackedFiles = report.packedAssets.Length;
            foreach (PackedAssets packed in report.packedAssets)
                foreach (PackedAssetInfo item in packed.contents)
                {
                    current.checkedPackedEntries++;
                    string path = (item.sourceAssetPath ?? "").Replace('\\', '/');
                    if (path.StartsWith("Assets/TheBackend/Resources/", StringComparison.Ordinal)
                        || path.StartsWith("Assets/LevelPlay/Resources/", StringComparison.Ordinal)
                        || path == "Assets/Resources/IAPProductCatalog.json"
                        || path.StartsWith(current.staging + "/", StringComparison.Ordinal))
                        throw new BuildFailedException("Service configuration unexpectedly packed in QA Player: " + path);
                }
            if (current.checkedPackedEntries == 0)
                throw new BuildFailedException("QA packed-asset contents were not observed.");
            current.packedServiceSettingsAbsent = true;
            RemoveGeneratedServicesConfiguration(report);
            RemoveExcludedInitializerReferences(report);
            current.SaveEvidence("PACKED_SERVICE_SETTINGS_ABSENT");
        }

        private static void RemoveGeneratedServicesConfiguration(BuildReport report)
        {
            string buildPath = OwnedBuildDirectory(report);
            string path = Path.Combine(buildPath, "PandaRestaurant-Autoplay-QA_Data", "StreamingAssets", "UnityServicesProjectConfiguration.json");
            // The retained official Services package generates this file during
            // any build even when its Player assemblies are filtered. Remove
            // only that generated file in this exact owned QA build output.
            if (File.Exists(path))
            {
                RejectOutputReparse(path);
                current.removedGeneratedServiceConfigSha256 = Hash(path);
                File.Delete(path);
            }
            current.generatedServiceConfigAbsent = !File.Exists(path) && !Directory.Exists(path);
            if (!current.generatedServiceConfigAbsent)
                throw new BuildFailedException("Generated Services configuration remains in QA Player.");
        }

        private static void RemoveExcludedInitializerReferences(BuildReport report)
        {
            string data = Path.Combine(OwnedBuildDirectory(report), "PandaRestaurant-Autoplay-QA_Data");
            string path = Path.Combine(data, "RuntimeInitializeOnLoads.json");
            RejectOutputReparse(path);
            current.initializerRegistryBeforeSha256 = Hash(path);
            var registry = JObject.Parse(File.ReadAllText(path));
            var entries = registry["root"] as JArray;
            if (entries == null) throw new BuildFailedException("Generated initializer registry shape is unavailable.");
            var excluded = new HashSet<string>(current.excludedAssemblies, StringComparer.Ordinal);
            foreach (JObject entry in entries.OfType<JObject>().ToArray())
            {
                string assembly = (string)entry["assemblyName"];
                if (!IsExternalServiceAssembly(assembly)) continue;
                if (!excluded.Contains(assembly) || File.Exists(Path.Combine(data, "Managed", assembly + ".dll")))
                    throw new BuildFailedException("Service initializer is not bound to an excluded, absent QA assembly.");
                current.removedInitializerEntries.Add(assembly + "|" + (string)entry["nameSpace"] + "|" +
                    (string)entry["className"] + "|" + (string)entry["methodName"] + "|" + (string)entry["loadTypes"]);
                entry.Remove();
            }
            // This is a generated file under the exact owned build output;
            // no project registry, package or ordinary build setting changes.
            File.WriteAllText(path, registry.ToString(Newtonsoft.Json.Formatting.None), new UTF8Encoding(false));
            current.initializerRegistryAfterSha256 = Hash(path);
            current.generatedServiceInitializersAbsent = !entries.OfType<JObject>().Any(e => IsExternalServiceAssembly((string)e["assemblyName"]));
            if (!current.generatedServiceInitializersAbsent)
                throw new BuildFailedException("Service initializer remains in QA output registry.");
        }

        private static bool IsExternalServiceAssembly(string name) => name != null &&
            (name == "Unity.LevelPlay" || name.StartsWith("Unity.Purchasing", StringComparison.Ordinal) ||
             name.StartsWith("Unity.Services.", StringComparison.Ordinal) || name.StartsWith("TheBackend.ToolKit.GoogleLogin", StringComparison.Ordinal));

        private static void RejectOutputReparse(string path)
        {
            for (string at = path; !string.Equals(at, current.projectRoot, StringComparison.OrdinalIgnoreCase); at = Path.GetDirectoryName(at))
                if (at == null || (File.GetAttributes(at) & FileAttributes.ReparsePoint) != 0)
                    throw new BuildFailedException("Reparse or external QA generated output.");
        }

        private static string OwnedBuildDirectory(BuildReport report)
        {
            string executable = Path.GetFullPath(report.summary.outputPath);
            var build = Directory.GetParent(executable);
            var collection = build == null ? null : build.Parent;
            if (Path.GetFileName(executable) != "PandaRestaurant-Autoplay-QA.exe" || build == null || collection == null ||
                !Guid.TryParseExact(build.Name, "N", out var id) || id == Guid.Empty || id.ToString("N") != build.Name ||
                build.Name != current.buildId ||
                (collection.Name != "QABuilds" && collection.Name != "QADiagnosticBuilds" && collection.Name != "QAFixtureBuilds") ||
                !string.Equals(collection.Parent.FullName, current.projectRoot, StringComparison.OrdinalIgnoreCase))
                throw new BuildFailedException("Generated QA configuration output boundary is invalid.");
            return build.FullName;
        }
    }
}
#endif
