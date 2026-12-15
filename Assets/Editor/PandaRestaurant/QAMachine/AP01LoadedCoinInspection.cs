#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

// Observation only: never loads a prefab or approves its creation.  This menu
// intentionally examines only a Coin prefab Unity has already loaded.
internal static class AP01LoadedCoinInspection
{
    private const string CoinPath = "Assets/Resources/ObjectPool/Coin.prefab";
    private const string ExpectedPrefabHash = "ADC9D358D19DF7ADEE91D1624C3A9CD9BFCE3379139211EDC0D22F06E776A9BD";
    private const string ExpectedMetaHash = "346F9BCBE1B407D1836A679AE88340584F177637DFF9E401CE34FECE9B1DD0BB";
    private static readonly string[] Inputs = {
        CoinPath, CoinPath + ".meta",
        "Assets/Scripts/Restaurant/PointerDownSpriteRenderer.cs",
        "Assets/Scripts/Restaurant/PointerDown.cs",
        "Assets/Sprites/UI/UI공통 이미지/재화.png",
        "Assets/Sprites/UI/UI공통 이미지/재화.png.meta"
    };

    [Serializable] private sealed class Observation
    {
        public string utc, unityVersion, result, limitation;
        public string loadedRuntimeAssembly, loadedRuntimeLocation, loadedRuntimeModuleId;
        public string loadedEditorAssembly, loadedEditorLocation, loadedEditorModuleId;
        public string[] inputPaths, beforeSha256, afterSha256, componentTypes;
        public bool noPlay, compilationOrImport, unchangedInputs, expectedPrefabBytes,
            singleLoadedPrefab, noMissingComponents, requiredComponents, localSpriteReference;
        public int loadedRootCount, childCount;
    }

    private static string Hash(string path)
    {
        try { using (var f = File.OpenRead(Path.Combine(Directory.GetParent(Application.dataPath).FullName, path))) using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(f)).Replace("-", ""); }
        catch (Exception e) { return "unavailable:" + e.GetType().Name; }
    }

    [MenuItem("Tools/QA Simulator/Observe Already Loaded Coin Prefab (No Play)")]
    private static void Observe()
    {
        var record = new Observation {
            utc = DateTime.UtcNow.ToString("o"), unityVersion = Application.unityVersion,
            inputPaths = Inputs.ToArray(), beforeSha256 = Inputs.Select(Hash).ToArray(),
            limitation = "Existing loaded asset observation only; no load, instantiation, pool lifecycle or execution approval. File hashes and MVID do not establish loaded-code/source or loaded-asset/file correspondence.",
            result = "INCONCLUSIVE"
        };
        try
        {
            record.noPlay = !EditorApplication.isPlayingOrWillChangePlaymode;
            record.compilationOrImport = EditorApplication.isCompiling || EditorApplication.isUpdating;
            record.expectedPrefabBytes = record.beforeSha256[0] == ExpectedPrefabHash && record.beforeSha256[1] == ExpectedMetaHash;
            var runtimeAssembly = typeof(PointerDownSpriteRenderer).Assembly;
            var editorAssembly = typeof(AP01LoadedCoinInspection).Assembly;
            record.loadedRuntimeAssembly = runtimeAssembly.FullName;
            record.loadedRuntimeLocation = runtimeAssembly.Location;
            record.loadedRuntimeModuleId = runtimeAssembly.ManifestModule.ModuleVersionId.ToString();
            record.loadedEditorAssembly = editorAssembly.FullName;
            record.loadedEditorLocation = editorAssembly.Location;
            record.loadedEditorModuleId = editorAssembly.ManifestModule.ModuleVersionId.ToString();
            if (record.noPlay && !record.compilationOrImport && record.expectedPrefabBytes)
            {
                // FindObjectsOfTypeAll enumerates resident objects. AssetDatabase.GetAssetPath
                // identifies those objects; neither call requests a new asset load.
                var roots = Resources.FindObjectsOfTypeAll<GameObject>().Where(go => go != null &&
                    EditorUtility.IsPersistent(go) && AssetDatabase.GetAssetPath(go) == CoinPath && go.transform.parent == null).ToArray();
                record.loadedRootCount = roots.Length;
                record.singleLoadedPrefab = roots.Length == 1;
                if (record.singleLoadedPrefab)
                {
                    var root = roots[0];
                    record.childCount = root.transform.childCount;
                    var components = root.GetComponents<Component>();
                    record.componentTypes = components.Select(c => c == null ? "MISSING" : c.GetType().FullName).ToArray();
                    record.noMissingComponents = components.All(c => c != null);
                    var pointer = root.GetComponent<PointerDownSpriteRenderer>();
                    var renderer = root.GetComponent<SpriteRenderer>();
                    record.requiredComponents = pointer != null && renderer != null && root.GetComponent<BoxCollider2D>() != null;
                    if (record.requiredComponents)
                    {
                        // Check the serialized instance ID only; do not resolve an external asset reference.
                        var property = new SerializedObject(pointer).FindProperty("_spriteRenderer");
                        record.localSpriteReference = property != null && property.propertyType == SerializedPropertyType.ObjectReference &&
                            property.objectReferenceInstanceIDValue == renderer.GetInstanceID();
                    }
                }
            }
        }
        catch (Exception e) { record.result = "INCONCLUSIVE:" + e.GetType().Name; }
        finally
        {
            record.afterSha256 = Inputs.Select(Hash).ToArray();
            record.unchangedInputs = record.beforeSha256.SequenceEqual(record.afterSha256) &&
                record.afterSha256.All(h => !h.StartsWith("unavailable:", StringComparison.Ordinal));
            record.compilationOrImport |= EditorApplication.isCompiling || EditorApplication.isUpdating;
            if (record.result == "INCONCLUSIVE" && record.noPlay && !record.compilationOrImport && record.expectedPrefabBytes && record.unchangedInputs &&
                record.singleLoadedPrefab && record.noMissingComponents && record.requiredComponents && record.localSpriteReference && record.childCount == 0)
                record.result = "OBSERVED_BASIC_STRUCTURE_ONLY";
        }
        try
        {
            var directory = Path.Combine(Directory.GetParent(Application.dataPath).FullName,
                "Logs/QAMachineDevelopment/AutoPlay/AP-01M/loaded-coin-inspections");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N") + ".json");
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var writer = new StreamWriter(file, new System.Text.UTF8Encoding(false))) writer.Write(JsonUtility.ToJson(record, true));
            Debug.Log("AP-01M loaded Coin observation: " + record.result + "; " + Path.GetFullPath(path));
        }
        catch (Exception e) { Debug.LogWarning("AP-01M observation could not be saved: " + e.GetType().Name); }
    }
}
#endif
