#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEditor;

// Game inputs are separate from the launcher/analyzer integrity manifest.
// No source contents, credentials, slots, logs or generated outputs are copied.
[InitializeOnLoad]
internal static class AP01QaGameInputs
{
    internal const string Scope = "game-inputs-v1: Assets runtime C#/asmdef, CSV/JSON, Scene/Prefab, serialized assets/materials/shaders/fonts and adjacent meta; LocalPackages runtime/package definitions; ProjectSettings and package manifests. Excludes Editor, QAGenerated, Unity PerformanceTesting generated run info/settings, logs, builds, user data, texture/audio/video binaries and external packages.";
    private static readonly HashSet<string> Extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
        ".cs", ".asmdef", ".asmref", ".csv", ".json", ".unity", ".prefab", ".asset", ".mat",
        ".anim", ".controller", ".overrideController", ".shader", ".shadergraph", ".shadersubgraph",
        ".hlsl", ".cginc", ".compute", ".ttf", ".otf"
    };
    private static readonly List<FileSystemWatcher> Watchers = new List<FileSystemWatcher>();
    private static long generation;
    private static long checkedGeneration = -1;
    private static string selectedBuild, message = "일치 여부 확인 불가 · 입력 확인 중", state = "UNKNOWN";
    private static Task<JObject> pending;
    private static double nextRefresh;
    static AP01QaGameInputs()
    {
        EditorApplication.projectChanged += Invalidate;
        AssemblyReloadEvents.beforeAssemblyReload += () => { foreach (var watcher in Watchers) watcher.Dispose(); Watchers.Clear(); };
    }
    internal static void Invalidate() => Interlocked.Increment(ref generation);
    private static void Watch(string project)
    {
        if (Watchers.Count > 0) return;
        foreach (string folder in new[] { "Assets", "LocalPackages", "Packages", "ProjectSettings" })
        {
            var watcher = new FileSystemWatcher(Path.Combine(project, folder)) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.DirectoryName };
            FileSystemEventHandler changed = (_, __) => Invalidate();
            watcher.Changed += changed; watcher.Created += changed; watcher.Deleted += changed;
            watcher.Renamed += (_, __) => Invalidate(); watcher.Error += (_, __) => Invalidate();
            watcher.EnableRaisingEvents = true; Watchers.Add(watcher);
        }
    }
    internal static JObject Capture(string project)
    {
        project = Path.GetFullPath(project);
        var paths = new SortedSet<string>(StringComparer.Ordinal);
        Action<string> add = path => { paths.Add(path); if (File.Exists(Path.Combine(project, path + ".meta"))) paths.Add(path + ".meta"); };
        foreach (string folder in new[] { "Assets", "LocalPackages" })
        {
            foreach (string full in EnumerateSafe(Path.Combine(project, folder)))
            {
                string relative = full.Substring(project.Length + 1).Replace('\\', '/');
                // Unity's PerformanceTesting package creates these per-test
                // receipts and removes them in its build postprocessor.
                // They are not game input, and must not make every build stale.
                if (relative == "Assets/Resources/PerformanceTestRunInfo.json" || relative == "Assets/Resources/PerformanceTestRunSettings.json") continue;
                if (relative.StartsWith("Assets/Editor/", StringComparison.Ordinal) || relative.StartsWith("Assets/QAGenerated/", StringComparison.Ordinal) ||
                    relative.Contains("/Editor/") || relative.Contains("/Tests/") || relative.Contains("/Examples & Extras/")) continue;
                if (Extensions.Contains(Path.GetExtension(relative))) add(relative);
            }
        }
        foreach (string full in EnumerateSafe(Path.Combine(project, "ProjectSettings"))) add(full.Substring(project.Length + 1).Replace('\\', '/'));
        add("Packages/manifest.json"); add("Packages/packages-lock.json");
        var records = new JArray();
        foreach (string relative in paths)
        {
            string full = Path.Combine(project, relative);
            AP01QaProjectPaths.NoReparse(full);
            records.Add(new JObject { ["path"] = relative, ["sha256"] = Hash(File.ReadAllBytes(full)) });
        }
        string fingerprint = Hash(Encoding.UTF8.GetBytes(string.Join("\n", records.Select(row => (string)row["path"] + "|" + (string)row["sha256"])) + "\n"));
        return new JObject { ["schemaVersion"] = 1, ["scope"] = Scope, ["fingerprint"] = fingerprint, ["files"] = records,
            ["featureScopeValidation"] = AP01QaFeatureInventoryValidation.Capture(project),
            ["qaPaymentCatalog"] = AP01QaPaymentCatalogValidation.Capture(project) };
    }
    private static IEnumerable<string> EnumerateSafe(string directory)
    {
        if (!Directory.Exists(directory)) yield break;
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) throw new IOException("Game input reparse directory rejected: " + directory);
        foreach (string file in Directory.EnumerateFiles(directory))
        { if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) throw new IOException("Game input reparse file rejected."); yield return file; }
        foreach (string child in Directory.EnumerateDirectories(directory))
        { if (Path.GetFileName(child) == "QAGenerated") continue; foreach (string file in EnumerateSafe(child)) yield return file; }
    }
    internal static string Hash(byte[] bytes) { using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
    private static JObject ReadBuilt(string project, string buildId)
    {
        string folder = Path.Combine(project, "QABuilds", buildId ?? "missing");
        string file = Path.Combine(folder, "game-inputs.json"), proof = Path.Combine(folder, "qa-build-evidence.json");
        if (!File.Exists(file) || !File.Exists(proof)) return null;
        AP01QaProjectPaths.NoReparse(file); AP01QaProjectPaths.NoReparse(proof);
        byte[] bytes = File.ReadAllBytes(file);
        var manifest = JObject.Parse(File.ReadAllText(proof, Encoding.UTF8));
        if ((string)manifest["buildId"] != buildId || (string)manifest["gameInputsSha256"] != Hash(bytes)) throw new IOException("선택한 빌드의 게임 입력 근거 해시가 다릅니다.");
        return JObject.Parse(Encoding.UTF8.GetString(bytes));
    }
    internal static JObject Compare(JObject built, JObject current)
    {
        if (!Valid(built) || !Valid(current))
            return new JObject { ["state"] = "UNKNOWN", ["message"] = "일치 여부 확인 불가 · 이 빌드의 게임 입력 근거 없음" };
        var old = ((JArray)built["files"]).ToDictionary(r => (string)r["path"], r => (string)r["sha256"], StringComparer.Ordinal);
        var now = ((JArray)current["files"]).ToDictionary(r => (string)r["path"], r => (string)r["sha256"], StringComparer.Ordinal);
        var added = now.Keys.Except(old.Keys).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        var deleted = old.Keys.Except(now.Keys).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        var changed = now.Keys.Intersect(old.Keys).Where(p => old[p] != now[p]).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        bool same = added.Length + deleted.Length + changed.Length == 0;
        return new JObject { ["state"] = same ? "CURRENT" : "STALE", ["message"] = same ? "현재 게임 반영" : "게임 변경됨 · QA Player 갱신 필요",
            ["added"] = new JArray(added), ["deleted"] = new JArray(deleted), ["changed"] = new JArray(changed), ["builtFingerprint"] = built["fingerprint"], ["currentFingerprint"] = current["fingerprint"] };
    }
    private static bool Valid(JObject record)
    {
        if ((int?)record?["schemaVersion"] != 1 || (string)record?["scope"] != Scope || !(record?["files"] is JArray files) || files.Count == 0) return false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in files)
        {
            string path = (string)row["path"], hash = (string)row["sha256"];
            if (string.IsNullOrEmpty(path) || Path.IsPathRooted(path) || path.Contains("\\") || path.Split('/').Any(p => p == "." || p == "..") || !seen.Add(path) ||
                hash == null || !System.Text.RegularExpressions.Regex.IsMatch(hash, "^[0-9a-f]{64}$")) return false;
        }
        string fingerprint = Hash(Encoding.UTF8.GetBytes(string.Join("\n", files.OrderBy(row => (string)row["path"], StringComparer.Ordinal).Select(row => (string)row["path"] + "|" + (string)row["sha256"])) + "\n"));
        return (string)record["fingerprint"] == fingerprint;
    }
    internal static string Status(string project, string buildId, out string label)
    {
        Watch(project);
        // A completion can add/remove the toolbar's warning HelpBox. Publish
        // only at the next layout boundary so Repaint consumes the same control
        // sequence, rather than changing it halfway through an IMGUI pass.
        bool layoutBoundary = UnityEngine.Event.current == null || UnityEngine.Event.current.type == UnityEngine.EventType.Layout;
        if (layoutBoundary && pending != null && pending.IsCompleted)
        {
            if (pending.IsFaulted) { state = "UNKNOWN"; message = "일치 여부 확인 불가 · " + pending.Exception.GetBaseException().Message; }
            else { var result = pending.Result; state = (string)result["state"]; message = (string)result["message"]; }
            pending = null;
        }
        bool identityChanged = selectedBuild != buildId || checkedGeneration != Interlocked.Read(ref generation);
        if (layoutBoundary && (identityChanged || EditorApplication.timeSinceStartup >= nextRefresh) && pending == null)
        {
            selectedBuild = buildId; checkedGeneration = Interlocked.Read(ref generation); nextRefresh = EditorApplication.timeSinceStartup + 30;
            // A routine refresh keeps the last result while work runs in the
            // background. A changed identity is unknown immediately; starting
            // still performs the independent synchronous ValidateCurrent check.
            if (identityChanged || state == "UNKNOWN") { state = "UNKNOWN"; message = "일치 여부 확인 불가 · 관련 게임 입력 확인 중"; }
            pending = Task.Run(() => {
                var built = ReadBuilt(project, buildId);
                if (built == null) return Compare(null, null);
                var result = Compare(built, Capture(project));
                return result;
            });
        }
        label = message; return state;
    }
    internal static string ValidateCurrent(string project, string buildId)
    {
        var built = ReadBuilt(project, buildId);
        if (built == null) return "일치 여부 확인 불가 · 현재 원본으로 QA Player를 준비하세요.";
        var compared = Compare(built, Capture(project));
        return (string)compared["state"] == "CURRENT" ? null : (string)compared["message"];
    }
}
#endif
