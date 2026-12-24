#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

// Per-build QA options only. No global define, scene save or launch approval.
internal static class AP01QaWindowsBuildPlan
{
    internal const string QaSymbol = "PANDA_QA_PLAYER";
    internal const string QaCompany = "PandaRestaurant_QA_8b3301a4";
    internal const string QaProduct = "Autoplay_QA_Player_8b3301a4";
    private static readonly string[] ProposedScenes = {
        "Assets/Scenes/FirstLoadingScene.unity", "Assets/Scenes/Stage1.unity",
        "Assets/Scenes/LoadingScene.unity", "Assets/Scenes/IntroScene.unity"
    };
    internal static BuildPlayerOptions DescribeOptions(string buildId)
    {
        if (!Guid.TryParseExact(buildId, "N", out var parsed) || parsed == Guid.Empty || parsed.ToString("N") != buildId)
            throw new ArgumentException("Build ID must be a nonempty lowercase N-format GUID.");
        AP01QaProjectPaths.ValidateProject();
        ValidateExistingQaIdentityForDevelopmentBuild();
        return new BuildPlayerOptions {
            scenes = (string[])ProposedScenes.Clone(),
            locationPathName = Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), "QABuilds", buildId, "PandaRestaurant-Autoplay-QA.exe"),
            target = BuildTarget.StandaloneWindows64, targetGroup = BuildTargetGroup.Standalone,
            options = BuildOptions.None, extraScriptingDefines = new[] { QaSymbol }
        };
    }
    // Kept as a narrow validation entry for existing explicit build callers.
    // The builder owns scoped company/product changes and restores them.
    internal static void ApplyQaIdentityAfterImportSafetyVerification() => AP01QaProjectPaths.ValidateProject();
    internal static void ValidateExistingQaIdentityForDevelopmentBuild()
    {
        AP01QaProjectPaths.ValidateProject();
        if (AP01QaPlayerLaunchController.Busy || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            throw new InvalidOperationException("QA build requires a non-playing, idle Editor.");
        string global = PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildTargetGroup.Standalone);
        foreach (string symbol in (global ?? "").Split(';'))
            if (symbol.Trim().StartsWith("PANDA_QA_", StringComparison.Ordinal))
                throw new InvalidOperationException("QA symbols must be supplied by build options, not global settings.");
    }
}
#endif