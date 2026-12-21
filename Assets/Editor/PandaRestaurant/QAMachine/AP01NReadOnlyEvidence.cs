#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

// Observations only. No Resources.Load, prefab construction, service calls or
// approval values. A prior snapshot cannot survive an editor domain reload.
internal static class AP01NReadOnlyEvidence
{
    private const string DirectoryName = "Logs/QAMachineDevelopment/AutoPlay/AP-01N/20261215-154049-38c55d26/evidence/basis/unity";
    private static readonly string DomainId = Guid.NewGuid().ToString("N");
    private static int importRevision;
    private static Snapshot lastSnapshot;
    static AP01NReadOnlyEvidence()
    {
        // Compilation or a play-mode transition invalidates an observation even
        // if the output bytes later happen to compare equal. Domain reload
        // also clears all static evidence; none of this grants an approval.
        CompilationPipeline.compilationStarted += _ => InvalidateForAssetChange();
        AssemblyReloadEvents.beforeAssemblyReload += InvalidateForAssetChange;
        EditorApplication.playModeStateChanged += _ => InvalidateForAssetChange();
    }
    private static readonly string[] AssetsToObserve = {
        "Assets/Resources/ObjectPool/Staff/Staff.prefab|579b9d86b578a2a49b1c2c8828fddbf3",
        "Assets/Resources/ObjectPool/Staff/Chef.prefab|daaa4d9b5b74eac46871aa9c554ef383",
        "Assets/Resources/ObjectPool/Staff/Waiter.prefab|079ad5e8e5bc44043a5d2095d4ea8362",
        "Assets/Resources/ObjectPool/Staff/Cleaner.prefab|9feb71f694a9cb046a2913e661eb13c7",
        "Assets/Resources/ObjectPool/Staff/Marketer.prefab|c03850457aba96944a7799f2452017e8",
        "Assets/Resources/ObjectPool/Staff/Guard.prefab|21c9316b99f07a144b08309d3b33ad04",
        "Assets/Resources/ObjectPool/NormalCustomer.prefab|6ecbff7b78d95ca4eacca5f99da75325",
        "Assets/Resources/ObjectPool/SpecialCustomer.prefab|c5249805ce8f3a0499cf58182f055b4c",
        "Assets/Resources/ObjectPool/GatecrasherCustomer.prefab|d8a23dd092e035343bf920ee81fd796a",
        "Assets/Resources/ObjectPool/Coin.prefab|c5ec60f07e45f2e40b4d2449645367a6",
        "Assets/Resources/ObjectPool/UICoin.prefab|a94716205209e984aa82687ab96e77be",
        "Assets/Resources/ObjectPool/UIDia.prefab|bda83580428ca6f4eb5e74669679c375",
        "Assets/Resources/ObjectPool/UIScore.prefab|906eada142493964bb29e1c40f1198d4",
        "Assets/Resources/ObjectPool/Garbage/Garbage.prefab|f56b9461315a81e43a796b6b11bd74e8",
        "Assets/Resources/ObjectPool/TMP.prefab|85ee3bcd46d4e4c428a58696921709b9",
        "Assets/Resources/ObjectPool/Effect/UIEffect1.prefab|1b9b9308e7a33ce48aed71ceed578ab2",
        "Assets/Resources/ObjectPool/Effect/UIEffect2.prefab|b9cc1486ef8135b479ee16b57ed5a0f3",
        "Assets/Resources/ObjectPool/Effect/UIEffect3.prefab|39d523225446c5e43b4a75df6f20b2ab",
        "Assets/Resources/ObjectPool/SmokeParticle.prefab|b70aa437db6a71a4996da1ada9c90a60",
        "Assets/Resources/ObjectPool/TouchEffect.prefab|92d8cb818efa90a41805e35504af17c6"
    };
    private static readonly string[] ConfigurationInputs = {
        "Packages/manifest.json", "Packages/packages-lock.json", "ProjectSettings/ProjectVersion.txt",
        "ProjectSettings/ProjectSettings.asset"
    };

    [Serializable] private sealed class FileEntry { public string path, sha256; }
    [Serializable] private sealed class AssemblyEntry
    {
        public string name, outputPath, loadedName, loadedLocation, loadedMvid;
        public string[] defines, assemblyReferences;
        public FileEntry[] sources, compiledReferences;
        public FileEntry output, pdb;
    }
    [Serializable] private sealed class AssetEntry
    {
        public string path, expectedGuid, databaseGuid, state;
        public string[] rootComponents;
        public int rootCount, childCount;
        public FileEntry file, meta;
    }
    [Serializable] private sealed class Snapshot
    {
        public string utc, unityVersion, domainId, state, limitation;
        public int importRevision;
        public AssemblyEntry[] assemblies;
        public AssetEntry[] assets;
        public FileEntry[] configuration;
        public bool noPlay, idle, domainUnchanged, importUnchanged, inputsUnchanged;
        public bool sourceConfigurationApproved, loadedCorrespondenceApproved;
    }
    private static string ProjectRoot { get { return Directory.GetParent(Application.dataPath).FullName; } }
    private static string FullPath(string path) { return Path.IsPathRooted(path) ? path : Path.Combine(ProjectRoot, path); }
    private static FileEntry ReadFile(string path)
    {
        var entry = new FileEntry { path = path };
        try
        {
            using (var stream = File.OpenRead(FullPath(path)))
            using (var sha = SHA256.Create()) entry.sha256 = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }
        catch (Exception ex) { entry.sha256 = "unavailable:" + ex.GetType().Name; }
        return entry;
    }
    private static FileEntry[] ReadFiles(IEnumerable<string> paths, IDictionary<string, FileEntry> cache)
    {
        return paths.Where(p => !string.IsNullOrEmpty(p)).Distinct(StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal)
            .Select(p => { if (!cache.TryGetValue(p, out var value)) cache[p] = value = ReadFile(p); return value; }).ToArray();
    }
    private static IEnumerable<FileEntry> Files(Snapshot s)
    {
        return s.configuration.Concat(s.assets.SelectMany(a => new[] { a.file, a.meta }))
            .Concat(s.assemblies.SelectMany(a => a.sources.Concat(a.compiledReferences).Concat(new[] { a.output, a.pdb })));
    }
    // Compare the manifest as well as file contents: added/removed sources,
    // changed defines/references or a different loaded module invalidate the
    // observation. This remains identity evidence, never a safety approval.
    private static bool ManifestStillMatches(Snapshot snapshot)
    {
        try
        {
            var compiled = CompilationPipeline.GetAssemblies(AssembliesType.Editor);
            var loaded = new[] { typeof(AP01EvidenceBasis).Assembly, typeof(AP01NReadOnlyEvidence).Assembly, typeof(Muks.Tween.TweenData).Assembly };
            if (snapshot.assemblies == null || snapshot.assemblies.Length != loaded.Length) return false;
            foreach (var module in loaded)
            {
                var name = module.GetName().Name;
                var recorded = snapshot.assemblies.SingleOrDefault(a => a.name == name);
                var current = compiled.SingleOrDefault(a => a.name == name);
                if (recorded == null || current == null || recorded.loadedMvid != module.ManifestModule.ModuleVersionId.ToString()
                    || recorded.outputPath != current.outputPath || recorded.loadedLocation != module.Location) return false;
                if (!recorded.defines.SequenceEqual(current.defines.OrderBy(x => x, StringComparer.Ordinal))) return false;
                if (!recorded.assemblyReferences.SequenceEqual(current.assemblyReferences.Select(x => x.name).OrderBy(x => x, StringComparer.Ordinal))) return false;
                var sources = current.sourceFiles.Where(x => !string.IsNullOrEmpty(x)).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal);
                var references = current.compiledAssemblyReferences.Concat(current.assemblyReferences.Select(x => x.outputPath))
                    .Where(x => !string.IsNullOrEmpty(x)).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal);
                if (!recorded.sources.Select(x => x.path).SequenceEqual(sources)
                    || !recorded.compiledReferences.Select(x => x.path).SequenceEqual(references)) return false;
            }
            return true;
        }
        catch (Exception) { return false; }
    }
    // Can be called by future explicit review, never by the approval gate.
    // Reload loses lastSnapshot, import invalidates it, and file unavailability
    // or any changed byte yields false. This is a partial comparison only.
    internal static bool IsLastSnapshotCurrent()
    {
        var s = lastSnapshot;
        if (s == null || s.state != "CURRENT_INPUTS_AND_LOADED_ROOTS_OBSERVED_ONLY" || !s.noPlay || !s.idle
            || !s.domainUnchanged || !s.importUnchanged || !s.inputsUnchanged
            || s.domainId != DomainId || s.importRevision != importRevision ||
            EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating || !ManifestStillMatches(s)) return false;
        foreach (var f in Files(s))
            if (f == null || f.sha256 == null || f.sha256.StartsWith("unavailable:", StringComparison.Ordinal) || ReadFile(f.path).sha256 != f.sha256) return false;
        return true;
    }
    internal static void InvalidateForAssetChange() { importRevision++; }

    // A durable entry trace distinguishes a menu that was never entered from
    // an observation that is still running or failed before its final JSON.
    private static string BeginDiagnosticTrace()
    {
        try
        {
            var dir = Path.Combine(ProjectRoot, "Logs/QAMachineDevelopment/AutoPlay/AP-01O/20261215-162721-456099d4/evidence/unity-observation");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N") + ".trace.txt");
            File.WriteAllText(path, "ENTERED " + DateTime.UtcNow.ToString("o") + Environment.NewLine);
            Debug.Log("AP-01O observation ENTERED; trace: " + path);
            return path;
        }
        catch (Exception ex)
        {
            Debug.LogError("AP-01O observation entry trace could not be saved: " + ex.GetType().Name);
            return null;
        }
    }
    private static void TraceObservation(string path, string stage)
    {
        if (path == null) return;
        try { File.AppendAllText(path, DateTime.UtcNow.ToString("o") + " " + stage + Environment.NewLine); }
        catch (Exception ex) { Debug.LogError("AP-01O observation trace failed: " + ex.GetType().Name); }
    }

    [MenuItem("Tools/QA Simulator/Observe Loaded Pool Assets and Compile Inputs (No Play)")]
    private static void Observe()
    {
        var trace = BeginDiagnosticTrace();
        var startImportRevision = importRevision;
        var snapshot = new Snapshot {
            utc = DateTime.UtcNow.ToString("o"), unityVersion = Application.unityVersion, domainId = DomainId,
            importRevision = startImportRevision, state = "INCONCLUSIVE", assemblies = new AssemblyEntry[0],
            assets = new AssetEntry[0], configuration = new FileEntry[0],
            limitation = "Existing resident roots only; no asset load or object construction. Path/GUID and current disk hashes do not prove loaded asset equals disk. CompilationPipeline describes current inputs, not necessarily historical compile inputs; PDB documents and disk/loaded MVID must be checked separately. Hash match is not safety approval. Generated/virtual documents not represented as files remain unresolved."
        };
        lastSnapshot = null;
        try
        {
            snapshot.noPlay = !EditorApplication.isPlayingOrWillChangePlaymode;
            snapshot.idle = !EditorApplication.isCompiling && !EditorApplication.isUpdating;
            TraceObservation(trace, "PRECONDITIONS noPlay=" + snapshot.noPlay + " idle=" + snapshot.idle);
            if (snapshot.noPlay && snapshot.idle)
            {
                var cache = new Dictionary<string, FileEntry>(StringComparer.Ordinal);
                var runtime = typeof(AP01EvidenceBasis).Assembly;
                var editor = typeof(AP01NReadOnlyEvidence).Assembly;
                var tween = typeof(Muks.Tween.TweenData).Assembly;
                TraceObservation(trace, "READING_COMPILE_INPUTS");
                var compilationAssemblies = CompilationPipeline.GetAssemblies(AssembliesType.Editor);
                var observed = new List<AssemblyEntry>();
                foreach (var loaded in new[] { runtime, editor, tween })
                {
                    var compiled = compilationAssemblies.SingleOrDefault(a => a.name == loaded.GetName().Name);
                    if (compiled == null) continue;
                    observed.Add(new AssemblyEntry {
                        name = compiled.name, outputPath = compiled.outputPath,
                        loadedName = loaded.FullName, loadedLocation = loaded.Location,
                        loadedMvid = loaded.ManifestModule.ModuleVersionId.ToString(),
                        defines = compiled.defines.OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                        assemblyReferences = compiled.assemblyReferences.Select(x => x.name).OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                        sources = ReadFiles(compiled.sourceFiles, cache),
                        compiledReferences = ReadFiles(compiled.compiledAssemblyReferences.Concat(compiled.assemblyReferences.Select(x => x.outputPath)), cache),
                        output = ReadFiles(new[] { compiled.outputPath }, cache).Single(),
                        pdb = ReadFiles(new[] { Path.ChangeExtension(compiled.outputPath, ".pdb") }, cache).Single()
                    });
                }
                snapshot.assemblies = observed.ToArray();
                snapshot.configuration = ReadFiles(ConfigurationInputs, cache);
                TraceObservation(trace, "READING_ALREADY_LOADED_ROOTS");
                // Persistent objects only; GetAssetPath does not request a load.
                var loadedRoots = Resources.FindObjectsOfTypeAll<GameObject>()
                    .Where(x => x != null && EditorUtility.IsPersistent(x) && x.transform.parent == null)
                    .GroupBy(AssetDatabase.GetAssetPath).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
                snapshot.assets = AssetsToObserve.Select(spec => {
                    var parts = spec.Split('|');
                    var a = new AssetEntry { path = parts[0], expectedGuid = parts[1],
                        databaseGuid = AssetDatabase.AssetPathToGUID(parts[0]), file = ReadFile(parts[0]), meta = ReadFile(parts[0] + ".meta"),
                        state = "NOT_ALREADY_LOADED", rootComponents = new string[0] };
                    if (!loadedRoots.TryGetValue(a.path, out var roots)) return a;
                    a.rootCount = roots.Length;
                    if (a.databaseGuid != a.expectedGuid) { a.state = "GUID_MISMATCH"; return a; }
                    if (roots.Length != 1) { a.state = "AMBIGUOUS_LOADED_ROOTS"; return a; }
                    var root = roots[0];
                    a.childCount = root.transform.childCount;
                    a.rootComponents = root.GetComponents<Component>().Select(c => c == null ? "MISSING" : c.GetType().FullName).ToArray();
                    a.state = "OBSERVED_LOADED_ROOT_ONLY";
                    return a;
                }).ToArray();
                snapshot.domainUnchanged = snapshot.domainId == DomainId;
                snapshot.importUnchanged = snapshot.importRevision == importRevision;
                TraceObservation(trace, "RECHECKING_INPUT_HASHES");
                snapshot.inputsUnchanged = Files(snapshot).All(f => f != null && f.sha256 != null &&
                    !f.sha256.StartsWith("unavailable:", StringComparison.Ordinal) && ReadFile(f.path).sha256 == f.sha256);
                snapshot.idle &= !EditorApplication.isCompiling && !EditorApplication.isUpdating;
                if (snapshot.assemblies.Length == 3 && snapshot.domainUnchanged && snapshot.importUnchanged && snapshot.inputsUnchanged && snapshot.idle)
                    snapshot.state = "CURRENT_INPUTS_AND_LOADED_ROOTS_OBSERVED_ONLY";
                lastSnapshot = snapshot;
            }
        }
        catch (Exception ex) { snapshot.state = "INCONCLUSIVE:" + ex.GetType().Name; TraceObservation(trace, snapshot.state); }
        try
        {
            var directory = Path.Combine(ProjectRoot, DirectoryName);
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N") + ".json");
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false))) writer.Write(JsonUtility.ToJson(snapshot, true));
            TraceObservation(trace, "RESULT " + snapshot.state + "; " + path);
            Debug.Log("AP-01N read-only observation: " + snapshot.state + "; " + path);
        }
        catch (Exception ex) { TraceObservation(trace, "SAVE_FAILED " + ex.GetType().Name); Debug.LogWarning("AP-01N observation could not be saved: " + ex.GetType().Name); }
    }
}

// Every asset import/move/deletion invalidates the in-memory observation.
// This does not load an asset, change it, or approve the next session.
internal sealed class AP01NEvidenceImportObserver : AssetPostprocessor
{
    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        if (imported.Length + deleted.Length + moved.Length + movedFrom.Length != 0)
            AP01NReadOnlyEvidence.InvalidateForAssetChange();
    }
}
#endif
