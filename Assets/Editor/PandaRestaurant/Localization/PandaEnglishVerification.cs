#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Explicit, bounded EN-02 authoring checks. No normal Scene load, Play, global save or game action.
[InitializeOnLoad]
public static class PandaEnglishVerification
{
    const string RequestPath = "Temp/L10NEN02/request.txt";
    const string OutputPath = "Logs/Localization/L10N_EN_02";
    static double nextPoll;
    static PandaEnglishVerification() { EditorApplication.update += Poll; }
    static void Poll()
    {
        if (EditorApplication.timeSinceStartup < nextPoll) return;
        nextPoll = EditorApplication.timeSinceStartup + .5;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || !File.Exists(RequestPath)) return;
        var command = File.ReadAllText(RequestPath).Trim();
        File.Delete(RequestPath);
        Run(command);
    }
    [MenuItem("Tools/Panda Restaurant/Localization/EN-02 Verify")]
    public static void Verify() { Run("all"); }
    public static void BatchShop() { Run("shop"); }
    public static void BatchStaff() { Run("staff"); }
    public static void BatchDialogue() { Run("dialogue"); }
    public static void BatchCommon() { Run("common"); }
    public static void BatchBaseline() { Run("baseline"); }
    public static void BatchImages() { Run("images"); }
    public static void BatchScreenshot() { Run("screenshot"); }
    public static void BatchFinish()
    {
        Run("all");
        if (!LastCommandSucceeded("all")) return;
        Run("images");
        if (!LastCommandSucceeded("images")) return;
        Run("screenshot");
        if (!LastCommandSucceeded("screenshot")) return;
        Run("baseline");
    }

    public static void BatchClosure()
    {
        foreach (string command in new[] { "shop", "dialogue", "common", "screenshot", "baseline" })
        {
            Run(command);
            if (!LastCommandSucceeded(command)) return;
        }
    }

    public static void BatchFinalFormats()
    {
        foreach (string command in new[] { "staff", "dialogue", "common", "images", "baseline" })
        {
            Run(command);
            if (!LastCommandSucceeded(command)) return;
        }
    }

    static bool LastCommandSucceeded(string command)
        => (bool?)JObject.Parse(File.ReadAllText(Path.Combine(OutputPath, command + "-result.json")))["commandSucceeded"] == true;

    public static void Run(string command)
    {
        Directory.CreateDirectory(OutputPath);
        var before = Snapshot();
        var result = new JObject { ["command"] = command, ["utc"] = DateTime.UtcNow.ToString("O"), ["before"] = before };
        var errors = new List<string>();
        Application.LogCallback capture = (message, stack, type) => {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                errors.Add(type + ": " + message + "\n" + stack);
        };
        Application.logMessageReceived += capture;
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Use Edit Mode outside Prefab Mode. No scene was changed.");
            string[] domains = command == "all" ? new[] { "shop", "staff", "dialogue", "common" } : new[] { command };
            foreach (string domain in domains)
            {
                if (domain == "status") continue;
                if (domain == "baseline")
                {
                    result[domain] = JToken.FromObject(PandaLocalizationPreviewWindow.RunCoreChecks());
                    result["fiveLanguageUi"] = EN02Json.Token(PandaLocalizationPreviewWindow.RunVerification(Path.Combine(OutputPath, "FiveLanguageRegression")));
                    continue;
                }
                if (domain == "screenshot")
                {
                    result[domain] = EN02DialogueChecks.CaptureEnglishPopupStoreGameplay(Path.GetFullPath(OutputPath));
                    continue;
                }
                string className = domain == "shop" ? "EN02ShopChecks" : domain == "staff" ? "EN02StaffChecks"
                    : domain == "dialogue" ? "EN02DialogueChecks" : domain == "common" ? "EN02CommonChecks"
                    : domain == "images" ? "EN02ImageChecks" : null;
                if (className == null) throw new ArgumentException("Unknown EN-02 domain.");
                var type = typeof(PandaEnglishVerification).Assembly.GetType(className, true);
                var method = type.GetMethod("Run", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
                if (method == null) throw new MissingMethodException(className, "Run(string)");
                var report = method.Invoke(null, new object[] { Path.GetFullPath(OutputPath) });
                result[domain] = report == null ? JValue.CreateNull() : EN02Json.Token(report);
                var domainFonts = Snapshot()["protectedFontMemory"];
                result["protectedFontMemoryAfter_" + domain] = domainFonts;
                if (!JToken.DeepEquals(before["protectedFontMemory"], domainFonts))
                    throw new InvalidOperationException("Authored protected font memory changed in " + domain + "; inspect per-domain snapshots before further verification.");
                File.WriteAllText(Path.Combine(OutputPath, command + "-result.json"), result.ToString());
            }
            result["completed"] = true;
        }
        catch (Exception exception)
        {
            if (exception is TargetInvocationException && exception.InnerException != null) exception = exception.InnerException;
            result["error"] = exception.ToString();
            Debug.LogException(exception);
        }
        finally
        {
            Application.logMessageReceived -= capture;
            result["errorLogs"] = new JArray(errors);
            var after = Snapshot(); result["after"] = after;
            result["protectedFontsPreserved"] = JToken.DeepEquals(before["protectedFonts"], after["protectedFonts"]);
            result["protectedFontMemoryPreserved"] = JToken.DeepEquals(before["protectedFontMemory"], after["protectedFontMemory"]);
            result["userScenePreserved"] = JToken.DeepEquals(before, after);
            result["commandSucceeded"] = (bool?)result["completed"] == true && errors.Count == 0 && JToken.DeepEquals(before, after);
            File.WriteAllText(Path.Combine(OutputPath, command + "-result.json"), result.ToString());
            Debug.Log("L10N EN-02 " + command + ": " + ((bool)result["commandSucceeded"] ? "completed; inspect domain findings" : "REVIEW"));
        }
    }
    static JObject Snapshot()
    {
        var scenes = new JArray();
        for (int index = 0; index < SceneManager.sceneCount; index++)
        {
            var scene = SceneManager.GetSceneAt(index);
            scenes.Add(new JObject { ["handle"] = scene.handle, ["path"] = scene.path, ["dirty"] = scene.isDirty,
                ["roots"] = new JArray(scene.GetRootGameObjects().Select(root => root.GetInstanceID())) });
        }
        var protectedFonts = new JObject();
        var protectedFontMemory = new JObject();
        foreach (string name in new[] { "Dovemayo_gothic SDF.asset", "영덕대게체(상점 타이틀).asset", "영덕대게체.asset" })
        {
            using (var sha = SHA256.Create())
                protectedFonts[name] = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Path.Combine(Application.dataPath, "TextMesh Pro/Fonts", name)))).Replace("-", "").ToLowerInvariant();
            var font = UnityEditor.AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>("Assets/TextMesh Pro/Fonts/" + name);
            if (!font) throw new InvalidOperationException("Missing protected authored font: " + name);
            string characters = string.Join(",", font.characterTable.Select(character => character.unicode));
            using (var sha = SHA256.Create())
                protectedFontMemory[name] = new JObject { ["dirty"] = EditorUtility.IsDirty(font), ["glyphs"] = font.glyphTable.Count,
                    ["characters"] = font.characterTable.Count, ["atlasPages"] = font.atlasTextures.Length,
                    ["characterHash"] = BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(characters))).Replace("-", "").ToLowerInvariant() };
        }
        return new JObject { ["scenes"] = scenes, ["active"] = SceneManager.GetActiveScene().handle, ["protectedFonts"] = protectedFonts, ["protectedFontMemory"] = protectedFontMemory,
            ["selection"] = Selection.activeInstanceID, ["playing"] = EditorApplication.isPlayingOrWillChangePlaymode,
            ["playModeStartScene"] = EditorSceneManager.playModeStartScene ? AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) : "" };
    }
}
#endif
