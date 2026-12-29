#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// This small bridge only responds to an explicit L10N request. It never starts Play or saves user scenes.
[InitializeOnLoad]
public static class PandaLocalizationEditor
{
    const string Request = "Temp/PandaLocalization01A/request.txt";
    const string Output = "Logs/Localization/L10N_01A";
    static double nextPoll;
    static PandaLocalizationEditor() { EditorApplication.update += Poll; }

    [Serializable] public sealed class Snapshot
    {
        public int activeScene, selection;
        public string[] scenes;
        public bool playing;
        public string playModeStartScene;
    }
    [Serializable] public sealed class Result
    {
        public string action, utc, error;
        public string[] errorLogs;
        public bool success, userScenePreserved;
        public Snapshot before, after;
        public PandaLocalizationFontBuilder.FontBuildInfo[] fonts;
        public PandaLocalizationPickerBuilder.BuildReport picker;
        public PandaLocalizationCoreChecks.CheckResult[] coreChecks;
        public PandaLocalizationPreviewWindow.VerificationReport preview;
    }

    static void Poll()
    {
        if (EditorApplication.timeSinceStartup < nextPoll) return;
        nextPoll = EditorApplication.timeSinceStartup + .5;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || !File.Exists(Request)) return;
        string action = File.ReadAllText(Request).Trim();
        File.Delete(Request);
        Run(action);
    }

    [MenuItem("Tools/Panda Restaurant/Localization/01A Build assets")]
    public static void Build() { Run("build"); }
    [MenuItem("Tools/Panda Restaurant/Localization/01A Verify")]
    public static void Verify() { Run("verify"); }

    public static void Run(string action)
    {
        Directory.CreateDirectory(Output);
        var result = new Result { action = action, utc = DateTime.UtcNow.ToString("O"), before = Capture() };
        var errors = new List<string>();
        Application.LogCallback captureError = (message, stack, type) => {
            if (type == LogType.Error || type == LogType.Assert || type == LogType.Exception)
                errors.Add(type + ": " + message + "\n" + stack);
        };
        Application.logMessageReceived += captureError;
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode required; no Play request was made.");
            if (PrefabStageUtility.GetCurrentPrefabStage() != null) throw new InvalidOperationException("Close Prefab Mode before this explicit authoring/check command.");
            switch (action)
            {
                case "status": break;
                case "build":
                    result.fonts = PandaLocalizationFontBuilder.Build();
                    result.picker = PandaLocalizationPickerBuilder.Build();
                    if (result.fonts.Any(font => !font.success)) throw new InvalidOperationException("Font validation failed.");
                    break;
                case "verify":
                    result.coreChecks = PandaLocalizationPreviewWindow.RunCoreChecks().ToArray();
                    result.preview = PandaLocalizationPreviewWindow.RunVerification(Path.GetFullPath(Output));
                    if (result.coreChecks.Any(check => !check.success) || result.preview.checks.Any(check => !check.success))
                        throw new InvalidOperationException("One or more scoped checks failed; inspect the recorded details.");
                    break;
                case "preview": PandaLocalizationPreviewWindow.Open(); break;
                case "preview-cycle":
                    PandaLocalizationPreviewWindow.Open().Close();
                    break;
                default: throw new InvalidOperationException("Unknown L10N command: " + action);
            }
            result.success = true;
        }
        catch (Exception exception) { result.error = exception.ToString(); Debug.LogException(exception); }
        finally
        {
            Application.logMessageReceived -= captureError;
            result.errorLogs = errors.ToArray();
            if (errors.Count > 0) { result.success = false; result.error += "\nUnity logged an error/assert/exception during this command."; }
            result.after = Capture();
            result.userScenePreserved = JsonUtility.ToJson(result.before) == JsonUtility.ToJson(result.after);
            if (!result.userScenePreserved) { result.success = false; result.error += "\nUser scene/selection snapshot changed."; }
            File.WriteAllText(Path.Combine(Output, action + "-result.json"), JsonUtility.ToJson(result, true));
            Debug.Log("L10N-01A " + action + ": " + (result.success ? "PASS" : "REVIEW") + "; " + Output);
        }
    }

    static Snapshot Capture()
    {
        var scenes = Enumerable.Range(0, SceneManager.sceneCount).Select(index => SceneManager.GetSceneAt(index))
            .Select(scene => scene.handle + "|" + scene.path + "|" + scene.isDirty + "|" +
                string.Join(",", scene.GetRootGameObjects().Select(root => root.GetInstanceID()))).ToArray();
        return new Snapshot { activeScene = SceneManager.GetActiveScene().handle, scenes = scenes,
            selection = Selection.activeInstanceID, playing = EditorApplication.isPlayingOrWillChangePlaymode,
            playModeStartScene = EditorSceneManager.playModeStartScene ? AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) : "" };
    }
}
#endif
