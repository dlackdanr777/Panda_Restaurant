#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

// Repository paths and explicitly selected developer tools. No process starts,
// import-time output creation, PlayerSettings writes or launch approval here.
internal static class AP01QaProjectPaths
{
    internal static string ProjectRoot => AP01QaProjectPath.ExpandExistingPath(Path.Combine(Application.dataPath, ".."));
    internal static string ToolRoot => Path.Combine(ProjectRoot, "Tools", "QA");
    internal static string RuntimeToolRoot => Path.Combine(ToolRoot, "runtime");
    internal static string AnalysisToolRoot => Path.Combine(ToolRoot, "analysis");
    internal static string BuildToolRoot => Path.Combine(ToolRoot, "build");
    internal static string EvidenceRoot => Path.Combine(ProjectRoot, "QARuns", "evidence");
    internal static string PowerShell => ResolveTool("powershell", "PANDA_QA_PWSH", "pwsh.exe");
    internal static string Node => ResolveTool("node", "PANDA_QA_NODE", "node.exe");
    internal static string CecilPath => Path.Combine(EditorApplication.applicationContentsPath,
        "MonoBleedingEdge", "lib", "mono", "gac", "Mono.Cecil", "0.11.1.0__0738eb9f132ed756", "Mono.Cecil.dll");

    internal static bool IsIntegratedProject()
    {
        try { ValidateProject(); return true; } catch { return false; }
    }

    internal static void ValidateProject()
    {
        string root = ProjectRoot, marker = Path.Combine(ToolRoot, "qa-project.json");
        NoReparse(marker);
        var model = JObject.Parse(File.ReadAllText(marker));
        if ((int?)model["schemaVersion"] != 1 || (string)model["projectKind"] != "PANDA_RESTAURANT_QA_INTEGRATED" ||
            !File.Exists(Path.Combine(root, "ProjectSettings", "ProjectVersion.txt")) ||
            !File.Exists(Path.Combine(RuntimeToolRoot, "run-qa-sequential-v2.ps1")))
            throw new IOException("현재 프로젝트의 QA 도구 표식을 확인할 수 없습니다.");
    }

    internal static void PrepareOutputs()
    {
        ValidateProject();
        foreach (string path in new[] { Path.Combine(ProjectRoot, "QARuns"), EvidenceRoot })
        { NoReparse(path); Directory.CreateDirectory(path); NoReparse(path); }
    }

    internal static JObject ToolIdentity(string kind)
    {
        string path = kind == "node" ? Node : kind == "powershell" ? PowerShell :
            kind == "cecil" ? CecilPath : throw new ArgumentException("Unknown QA developer tool.");
        NoReparse(path);
        var trust = JObject.Parse(File.ReadAllText(Path.Combine(ToolRoot, "toolchain-trust.json")));
        string digest = HashFile(path);
        if ((int?)trust["schemaVersion"] != 1 || (string)trust[kind]?["sha256"] != digest)
            throw new IOException("검토한 QA 도구 해시와 다릅니다: " + kind);
        string version = kind == "cecil" ? System.Reflection.AssemblyName.GetAssemblyName(path).Version.ToString() :
            FileVersionInfo.GetVersionInfo(path).ProductVersion;
        return new JObject { ["kind"] = kind, ["path"] = path, ["sha256"] = digest,
            ["version"] = version, ["requiredVersion"] = (string)trust[kind]?["version"] };
    }

    internal static JObject VerifyToolchain(bool analysisOnly = false)
    {
        ValidateProject();
        var identity = new JObject { ["projectRoot"] = ProjectRoot, ["unityVersion"] = Application.unityVersion };
        if (analysisOnly) identity["node"] = ToolIdentity("node");
        else { identity["powershell"] = ToolIdentity("powershell"); identity["cecil"] = ToolIdentity("cecil"); }
        return identity;
    }

    private static string ResolveTool(string key, string environmentName, string executable)
    {
        string selected = Environment.GetEnvironmentVariable(environmentName);
        if (string.IsNullOrWhiteSpace(selected))
        {
            string local = Path.Combine(ProjectRoot, "UserSettings", "PandaRestaurantQATools.json");
            if (File.Exists(local)) { NoReparse(local); selected = (string)JObject.Parse(File.ReadAllText(local))[key]; }
        }
        if (!string.IsNullOrWhiteSpace(selected))
        {
            if (!Path.IsPathRooted(selected)) throw new IOException("QA 도구 설정은 실행 파일의 절대경로여야 합니다: " + key);
            string full = Path.GetFullPath(selected); NoReparse(full);
            if (!File.Exists(full) || !string.Equals(Path.GetFileName(full), executable, StringComparison.OrdinalIgnoreCase))
                throw new IOException("QA 도구 실행 파일을 찾을 수 없습니다: " + key);
            return full;
        }
        foreach (string folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            if (string.IsNullOrWhiteSpace(folder)) continue;
            string path;
            try { path = Path.GetFullPath(Path.Combine(folder.Trim().Trim('"'), executable)); } catch { continue; }
            if (!File.Exists(path)) continue;
            NoReparse(path); return path;
        }
        throw new FileNotFoundException("QA 도구를 PATH 또는 UserSettings/PandaRestaurantQATools.json에 설정하세요: " + executable);
    }

    internal static string HashFile(string path)
    {
        using (var sha = SHA256.Create()) using (var input = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
    }

    internal static void NoReparse(string path)
    {
        string at = Path.GetFullPath(path);
        while (!string.IsNullOrEmpty(at))
        {
            if ((File.Exists(at) || Directory.Exists(at)) && (File.GetAttributes(at) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("QA 경로에 링크 또는 연결 지점을 사용할 수 없습니다.");
            at = Path.GetDirectoryName(at);
        }
    }
}
#endif
