#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Player;
using UnityEngine;

// Explicit integration check, never an import hook. Compiles ordinary Windows
// scripts without creating/running an ordinary game Player or entering Play.
public static class AP01QaIntegrationVerification
{
    public static void BuildIntegratedDevelopment()
    {
        VerifyNormalWindowsScripts();
        AP01QaWindowsBuild.BuildDevelopment();
    }

    [Serializable] private sealed class AssemblyRecord { public string path, sha256; }
    [Serializable] private sealed class Evidence
    {
        public string utc, unityVersion, target = "StandaloneWindows64", status;
        public string kind = "UNITY_NORMAL_PLAYER_SCRIPT_COMPILATION_ONLY";
        public string limitation = "Unity low-level script compiler; no ordinary Player packaging or execution, no production-service equivalence claim.";
        public string[] extraScriptingDefines = Array.Empty<string>();
        public AssemblyRecord[] assemblies;
    }

    public static void VerifyNormalWindowsScripts()
    {
        AP01QaProjectPaths.ValidateProject();
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Normal compilation verification requires Edit Mode.");
        string global = PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildTargetGroup.Standalone);
        if ((global ?? "").Split(';').Any(symbol => symbol.Trim().StartsWith("PANDA_QA_", StringComparison.Ordinal)))
            throw new InvalidOperationException("QA symbols must not be global ordinary-build settings.");
        string output = Path.Combine(AP01QaProjectPaths.ProjectRoot, "Logs/QAMachineDevelopment/NormalPlayerScriptCompilation", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(output);
        var evidence = new Evidence { utc = DateTime.UtcNow.ToString("o"), unityVersion = Application.unityVersion, status = "STARTED" };
        try
        {
            // Installed Unity API used only for this narrowly scoped compile.
            var result = PlayerBuildInterface.CompilePlayerScripts(new ScriptCompilationSettings {
                group = BuildTargetGroup.Standalone, target = BuildTarget.StandaloneWindows64,
                options = ScriptCompilationOptions.None, extraScriptingDefines = Array.Empty<string>()
            }, output);
            if (result.assemblies == null || result.assemblies.Count == 0)
                throw new InvalidOperationException("Normal Windows script compilation produced no assemblies.");
            evidence.assemblies = result.assemblies.Select(path => {
                string full = Path.IsPathRooted(path) ? path : Path.Combine(output, path);
                if (!File.Exists(full)) throw new FileNotFoundException("Compiled normal assembly missing.", full);
                return new AssemblyRecord { path = full, sha256 = AP01QaProjectPaths.HashFile(full) };
            }).ToArray();
            if (!evidence.assemblies.Any(item => Path.GetFileName(item.path) == "Assembly-CSharp.dll"))
                throw new InvalidOperationException("Normal game assembly missing.");
            result.typeDB.Dispose();
            evidence.status = "COMPILED";
            Debug.Log("AP01_NORMAL_PLAYER_SCRIPTS_COMPILED " + output);
        }
        catch { evidence.status = "FAILED"; throw; }
        finally { File.WriteAllText(Path.Combine(output, "normal-player-script-compile.json"), JsonUtility.ToJson(evidence, true)); }
    }
}
#endif
