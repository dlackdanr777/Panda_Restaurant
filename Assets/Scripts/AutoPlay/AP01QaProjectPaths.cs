#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

// The checked-in marker identifies the integrated QA layout. It is an
// accident-detection boundary, not a signature or an authentication service.
internal static class AP01QaProjectPaths
{
    private const string Executable = "PandaRestaurant-Autoplay-QA.exe";
    private const string DataDirectory = "PandaRestaurant-Autoplay-QA_Data";
    private const string ProjectKind = "PANDA_RESTAURANT_QA_INTEGRATED";
    private static string currentRoot;

    internal static string CurrentRoot
    {
        get
        {
            if (currentRoot != null) return currentRoot;
            using (var process = System.Diagnostics.Process.GetCurrentProcess())
                currentRoot = ResolveForPlayer(Application.dataPath, process.MainModule.FileName);
            return currentRoot;
        }
    }

    // Both arguments come from Unity/the current process in production code.
    // The layout, exact executable, build ID and marker must all agree.
    internal static string ResolveForPlayer(string dataPath, string processPath)
    {
        string data = Path.GetFullPath(dataPath);
        if (!string.Equals(Path.GetFileName(data), DataDirectory, StringComparison.Ordinal))
            throw new IOException("Invalid QA Player data directory.");
        var build = Directory.GetParent(data);
        var collection = build?.Parent;
        var project = collection?.Parent;
        if (build == null || collection == null || project == null ||
            !Guid.TryParseExact(build.Name, "N", out var id) || id == Guid.Empty || id.ToString("N") != build.Name ||
            (collection.Name != "QABuilds" && collection.Name != "QADiagnosticBuilds" && collection.Name != "QAFixtureBuilds") ||
            !string.Equals(Path.GetFullPath(processPath), Path.Combine(build.FullName, Executable), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Invalid integrated QA build location.");
        RequirePlainAncestors(data);
        RequirePlainAncestors(processPath);
        foreach (string directory in new[] { "Assets", "ProjectSettings", Path.Combine("Tools", "QA") })
        {
            string candidate = Path.Combine(project.FullName, directory);
            if (!Directory.Exists(candidate)) throw new IOException("Integrated QA project directory is missing.");
            RequirePlainAncestors(candidate);
        }
        string marker = Path.Combine(project.FullName, "Tools", "QA", "qa-project.json");
        RequirePlainAncestors(marker);
        var info = new FileInfo(marker);
        if (!info.Exists || info.Length <= 0 || info.Length > 16384)
            throw new IOException("Invalid integrated QA project marker.");
        JObject identity;
        using (var reader = new JsonTextReader(new StringReader(File.ReadAllText(marker)))
            { DateParseHandling = DateParseHandling.None, MaxDepth = 16 })
        {
            identity = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new IOException("Trailing integrated QA project marker data.");
        }
        if (identity["schemaVersion"]?.Type != JTokenType.Integer || (int?)identity["schemaVersion"] != 1 ||
            identity["projectKind"]?.Type != JTokenType.String || (string)identity["projectKind"] != ProjectKind)
            throw new IOException("Unsupported integrated QA project marker.");
        return project.FullName;
    }

    internal static void RequirePlainAncestors(string path)
    {
        string full = Path.GetFullPath(path);
        if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Reparse point in integrated QA path.");
        for (var directory = new DirectoryInfo(Path.GetDirectoryName(full)); directory != null; directory = directory.Parent)
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Reparse point in integrated QA ancestor.");
    }
}
#endif
