#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.SceneManagement;

// Accident-detection only: this locally generated manifest is not signed.
// A malicious party able to replace both the build and manifest can forge it.
internal static class AP01QaBuildEvidence
{
    [Serializable] private sealed class Manifest
    {
        public Manifest() { }
        public int schemaVersion;
        public string buildId, companyName, productName, startupScene;
        public string[] paths, sha256;
    }
    private const string Company = "PandaRestaurant_QA_8b3301a4";
    private const string Product = "Autoplay_QA_Player_8b3301a4";
    private const string Executable = "PandaRestaurant-Autoplay-QA.exe";
    private const string Data = "PandaRestaurant-Autoplay-QA_Data";

    internal static bool Verify(AP01QaPlayerContract.Configuration config)
    {
        try
        {
            using (Process process = Process.GetCurrentProcess())
                return VerifyLocated(config, Application.dataPath, process.MainModule.FileName);
        }
        catch (Exception) { return false; }
    }

    // Separated for deterministic non-Unity tests. Runtime obtains both paths
    // from Unity and the current process, never from command-line arguments.
    internal static bool VerifyLocated(AP01QaPlayerContract.Configuration config, string dataPath, string processPath)
    {
        try
        {
            if (config == null || Application.platform != RuntimePlatform.WindowsPlayer ||
                Application.companyName != Company || Application.productName != Product) return false;
            string data = Path.GetFullPath(dataPath);
            if (!string.Equals(Path.GetFileName(data), Data, StringComparison.Ordinal)) return false;
            string root = Directory.GetParent(data).FullName;
            AP01QaProjectPaths.ResolveForPlayer(dataPath, processPath);
            NoReparse(root);
            string id = Path.GetFileName(root);
            if (!Guid.TryParseExact(id, "N", out Guid parsed) || parsed == Guid.Empty || parsed.ToString("N") != id) return false;
            string executablePath = Path.Combine(root, Executable);
            if (!string.Equals(Path.GetFullPath(processPath), executablePath, StringComparison.OrdinalIgnoreCase)) return false;
            string manifestPath = Path.Combine(root, "qa-build-evidence.json");
            NoReparse(manifestPath);
            byte[] bytes = File.ReadAllBytes(manifestPath);
            if (!string.Equals(Hash(bytes), config.ContentSha256, StringComparison.OrdinalIgnoreCase)) return false;
            var manifest = JsonUtility.FromJson<Manifest>(System.Text.Encoding.UTF8.GetString(bytes));
            string scene = "Assets/QAGenerated/" + id + "/AP01Launch.unity";
            if (manifest == null || manifest.schemaVersion != 1 || manifest.buildId != id ||
                manifest.companyName != Company || manifest.productName != Product || manifest.startupScene != scene ||
                SceneManager.GetActiveScene().path != scene || manifest.paths == null || manifest.sha256 == null ||
                manifest.paths.Length == 0 || manifest.paths.Length != manifest.sha256.Length) return false;

            var actual = new List<string>();
            foreach (string path in Directory.GetFiles(root))
            {
                string ext = Path.GetExtension(path);
                if (ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) || ext.Equals(".dll", StringComparison.OrdinalIgnoreCase))
                { NoReparse(path); actual.Add(Path.GetFileName(path)); }
            }
            foreach (string folder in new[] { Data, "MonoBleedingEdge", "D3D12" })
            {
                string full = Path.Combine(root, folder);
                if (!Directory.Exists(full)) return false;
                Collect(root, full, actual);
            }
            actual.Sort(StringComparer.Ordinal);
            if (actual.Count != manifest.paths.Length) return false;
            var insensitive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool hasExe = false, hasUnityPlayer = false, hasManaged = false;
            for (int i = 0; i < actual.Count; ++i)
            {
                string relative = actual[i];
                if (!insensitive.Add(relative) || relative != manifest.paths[i] || !IsHash(manifest.sha256[i])) return false;
                string file = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
                string hash = HashFile(file);
                if (!string.Equals(hash, manifest.sha256[i], StringComparison.OrdinalIgnoreCase)) return false;
                if (relative == Executable) { hasExe = true; if (!string.Equals(hash, config.BuildSha256, StringComparison.OrdinalIgnoreCase)) return false; }
                if (relative == "UnityPlayer.dll") hasUnityPlayer = true;
                if (relative == Data + "/Managed/Assembly-CSharp.dll") hasManaged = true;
            }
            return hasExe && hasUnityPlayer && hasManaged;
        }
        catch (Exception) { return false; }
    }

    private static void Collect(string root, string folder, List<string> files)
    {
        NoReparse(folder);
        foreach (string entry in Directory.GetFileSystemEntries(folder))
        {
            NoReparse(entry);
            if (Directory.Exists(entry)) Collect(root, entry, files);
            else if (File.Exists(entry)) files.Add(entry.Substring(root.Length + 1).Replace('\\', '/'));
            else throw new IOException("Unknown output entry.");
        }
    }
    private static void NoReparse(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("Reparse point in QA output.");
    }
    private static bool IsHash(string value)
    {
        if (value == null || value.Length != 64) return false;
        foreach (char c in value) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
        return true;
    }
    private static string HashFile(string path)
    {
        using (var stream = File.OpenRead(path)) using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(stream));
    }
    private static string Hash(byte[] bytes)
    {
        using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(bytes));
    }
    private static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
}
#endif
