#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

/// <summary>
/// Read-only evidence of the user's scene workspace. This never saves a scene, changes selection,
/// records Undo, applies a SerializedObject, or changes which scene is active.
/// Demo preview scenes created after Capture are deliberately excluded.
/// </summary>
public sealed class GachaCollectionPreviewSceneWitness
{
    private readonly SortedDictionary<string, string> _state;
    private readonly Scene[] _additionalScenes;
    public string Fingerprint { get; }
    public int DirtySceneCount { get; }
    public int UserSceneCount { get; }
    public bool HasUndoHistoryEvidence { get; }
    public string CaptureStartedUtc { get; }
    public string CaptureFinishedUtc { get; }

    private GachaCollectionPreviewSceneWitness(Scene[] additionalScenes)
    {
        CaptureStartedUtc = DateTime.UtcNow.ToString("o");
        _additionalScenes = additionalScenes ?? new Scene[0];
        _state = ReadState(_additionalScenes, out int dirty, out int sceneCount, out bool undoHistory);
        CaptureFinishedUtc = DateTime.UtcNow.ToString("o");
        DirtySceneCount = dirty;
        UserSceneCount = sceneCount;
        HasUndoHistoryEvidence = undoHistory;
        using (var sha = SHA256.Create())
            Fingerprint = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(
                string.Join("\n", _state.Select(x => x.Key + "=" + x.Value))))).Replace("-", "");
    }

    public static GachaCollectionPreviewSceneWitness Capture(params Scene[] additionalScenes)
        => new GachaCollectionPreviewSceneWitness(additionalScenes);

    // Diagnostics use only the two already captured maps. They never serialize a live
    // Scene again, invoke user serialization callbacks, or expose user JSON/Undo labels.
    public object CapturedDiagnostics() => new
    {
        schema = "workspace-components-v1", CaptureStartedUtc, CaptureFinishedUtc,
        Fingerprint, UserSceneCount, DirtySceneCount, HasUndoHistoryEvidence,
        components = ComponentNames.Select(name => ComponentDigest(_state, name)).ToArray(),
        fields = _state.Keys.Select(key => new { key, component = ComponentName(key), value = FieldDigest(_state, key) }).ToArray()
    };

    public object CompareCaptured(GachaCollectionPreviewSceneWitness after)
    {
        if (after == null) return new { available = false, reason = "정리 후 저장된 Scene 증거가 없습니다." };
        var keys = _state.Keys.Union(after._state.Keys).OrderBy(key => key, StringComparer.Ordinal);
        return new
        {
            available = true, beforeFingerprint = Fingerprint, afterFingerprint = after.Fingerprint,
            equal = Fingerprint == after.Fingerprint,
            components = ComponentNames.Select(name => new
            {
                name, before = ComponentDigest(_state, name), after = ComponentDigest(after._state, name),
                equal = ComponentText(_state, name) == ComponentText(after._state, name)
            }).ToArray(),
            changedFields = keys.Where(key => !_state.TryGetValue(key, out string previous)
                || !after._state.TryGetValue(key, out string current) || previous != current)
                .Select(key => new { key, component = ComponentName(key),
                    before = FieldDigest(_state, key), after = FieldDigest(after._state, key) }).ToArray()
        };
    }

    // Export only the already captured values for the opt-in shop protection contract.
    // This does not recapture Unity state or change Fingerprint/Differences/CompareCaptured.
    // Unknown fields are retained; arbitrary user text stays hashed.
    public Dictionary<string, string> CapturedProtectionFields()
        => _state.ToDictionary(pair => pair.Key,
            pair => pair.Key == "undo.group" ? pair.Value : Digest(pair.Value), StringComparer.Ordinal);

    // Small input-time markers deliberately avoid ReadState/ToJson/GetRecords.
    // Full scene captures remain the existing before/after pair only.
    public static object ReadInteractionDiagnostics()
    {
        string selection = string.Join(",", Selection.instanceIDs);
        return new { utc = DateTime.UtcNow.ToString("o"), undoGroup = Undo.GetCurrentGroup(),
            undoNameHash = Digest(Undo.GetCurrentGroupName() ?? ""), selectionHash = Digest(selection),
            selectionActive = Selection.activeInstanceID, selectionContext = Id(Selection.activeContext) };
    }

    private static readonly string[] ComponentNames =
        { "A.SceneContent", "B.SceneState", "C.Selection", "D.Undo", "E.EditorContext" };

    private static string ComponentName(string key)
    {
        if (key.StartsWith("selection.", StringComparison.Ordinal)) return "C.Selection";
        if (key.StartsWith("undo.", StringComparison.Ordinal)) return "D.Undo";
        if (key.Contains(".object[") || key.EndsWith(".roots", StringComparison.Ordinal)) return "A.SceneContent";
        if (key.StartsWith("scene[", StringComparison.Ordinal) || key == "workspace.sceneOrder"
            || key == "workspace.activeScene" || key == "workspace.setup") return "B.SceneState";
        return "E.EditorContext";
    }

    private static string ComponentText(SortedDictionary<string, string> values, string name)
        => string.Join("\n", values.Where(pair => ComponentName(pair.Key) == name).Select(pair => pair.Key + "=" + pair.Value));

    private static object ComponentDigest(SortedDictionary<string, string> values, string name)
    {
        string text = ComponentText(values, name);
        int count = values.Count(pair => ComponentName(pair.Key) == name);
        return new { name, present = count != 0, keyCount = count, characterLength = text.Length,
            utf8Length = Encoding.UTF8.GetByteCount(text), sha256 = Digest(text) };
    }

    private static object FieldDigest(SortedDictionary<string, string> values, string key)
    {
        bool present = values.TryGetValue(key, out string value);
        // Only the numeric Undo group index is emitted as a value; all arbitrary text is hashed.
        int group;
        return new { present, characterLength = present ? value.Length : (int?)null,
            utf8Length = present ? Encoding.UTF8.GetByteCount(value) : (int?)null,
            sha256 = present ? Digest(value) : null,
            undoGroup = present && key == "undo.group" && int.TryParse(value, out group) ? group : (int?)null };
    }

    private static string Digest(string value)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "");
    }

    public string[] Differences()
    {
        var current = ReadState(_additionalScenes, out _, out _, out _);
        return _state.Keys.Union(current.Keys).OrderBy(x => x, StringComparer.Ordinal)
            .Where(key => !_state.TryGetValue(key, out string before) ||
                          !current.TryGetValue(key, out string after) || before != after)
            .Select(key => key + ": " + Describe(_state, key) + " -> " + Describe(current, key)).ToArray();
    }

    public void AssertUnchanged(string phase = "offline preview")
    {
        string[] differences = Differences();
        if (differences.Length != 0)
            throw new InvalidOperationException("Scene workspace changed during " + phase + ":\n" +
                string.Join("\n", differences.Take(20)));
    }

    public string Summary => "scenes=" + UserSceneCount + "; dirty=" + DirtySceneCount +
        "; sha256=" + Fingerprint + "; undoHistory=" + HasUndoHistoryEvidence;

    private static string Describe(IDictionary<string, string> values, string key)
    {
        if (!values.TryGetValue(key, out string value)) return "<missing>";
        return value.Length <= 200 ? value : value.Substring(0, 200) + "...";
    }

    private static SortedDictionary<string, string> ReadState(Scene[] additionalScenes,
        out int dirtySceneCount, out int userSceneCount, out bool hasUndoHistory)
    {
        var values = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var scenes = new List<Scene>();
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (!EditorSceneManager.IsPreviewScene(scene)) scenes.Add(scene);
        }
        userSceneCount = scenes.Count;
        values["workspace.sceneOrder"] = string.Join(",", scenes.Select(x => x.handle));
        values["workspace.activeScene"] = SceneManager.GetActiveScene().handle.ToString();
        values["workspace.setup"] = string.Join("\n", EditorSceneManager.GetSceneManagerSetup()
            .Select(x => x.path + "|" + x.isLoaded + "|" + x.isActive));
        var prefabStage = PrefabStageUtility.GetCurrentPrefabStage();
        values["workspace.prefabStage"] = prefabStage == null ? "" :
            prefabStage.assetPath + "|" + prefabStage.scene.handle;
        if (prefabStage != null && !scenes.Any(x => x.handle == prefabStage.scene.handle))
            scenes.Add(prefabStage.scene);
        foreach (Scene extra in additionalScenes)
            if (!scenes.Any(x => x.handle == extra.handle)) scenes.Add(extra);

        values["selection.objects"] = string.Join(",", Selection.instanceIDs);
        values["selection.active"] = Selection.activeInstanceID.ToString();
        values["selection.context"] = Id(Selection.activeContext).ToString();
        values["undo.group"] = Undo.GetCurrentGroup().ToString();
        values["undo.name"] = Undo.GetCurrentGroupName() ?? "";
        hasUndoHistory = TryReadUndoHistory(out string undoHistory);
        values["undo.history"] = undoHistory;
        values["editor.playing"] = EditorApplication.isPlaying.ToString();
        values["editor.playTransition"] = EditorApplication.isPlayingOrWillChangePlaymode.ToString();
        values["editor.playStartScene"] = Id(EditorSceneManager.playModeStartScene).ToString();
        dirtySceneCount = 0;
        foreach (Scene scene in scenes)
        {
            string key = "scene[" + scene.handle + "]";
            values[key + ".valid"] = scene.IsValid().ToString();
            if (!scene.IsValid()) continue;
            if (scene.isDirty) dirtySceneCount++;
            values[key + ".path"] = scene.path ?? "";
            values[key + ".name"] = scene.name ?? "";
            values[key + ".loaded"] = scene.isLoaded.ToString();
            values[key + ".dirty"] = scene.isDirty.ToString();
            if (!scene.isLoaded) continue;
            GameObject[] roots = scene.GetRootGameObjects();
            values[key + ".roots"] = string.Join(",", roots.Select(Id));
            foreach (GameObject root in roots) ReadObject(values, key, root);
        }
        return values;
    }

    private static void ReadObject(IDictionary<string, string> values, string sceneKey, GameObject gameObject)
    {
        string key = sceneKey + ".object[" + gameObject.GetInstanceID() + "]";
        values[key + ".json"] = EditorJsonUtility.ToJson(gameObject);
        values[key + ".dirty"] = EditorUtility.IsDirty(gameObject).ToString();
        values[key + ".parent"] = Id(gameObject.transform.parent).ToString();
        values[key + ".order"] = gameObject.transform.GetSiblingIndex().ToString();
        Component[] components = gameObject.GetComponents<Component>();
        values[key + ".components"] = string.Join(",", components.Select(Id));
        foreach (Component component in components)
        {
            if (component == null) continue;
            string componentKey = key + ".component[" + component.GetInstanceID() + "]";
            values[componentKey + ".type"] = component.GetType().AssemblyQualifiedName;
            values[componentKey + ".json"] = EditorJsonUtility.ToJson(component);
            values[componentKey + ".dirty"] = EditorUtility.IsDirty(component).ToString();
        }
        foreach (Transform child in gameObject.transform) ReadObject(values, sceneKey, child.gameObject);
    }

    private static int Id(Object value) => value == null ? 0 : value.GetInstanceID();

    // Unity exposes group/name publicly. When this editor provides its read-only history accessor,
    // record the full undo/redo labels and cursor as additional evidence without flushing Undo.
    private static bool TryReadUndoHistory(out string result)
    {
        MethodInfo method = typeof(Undo).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(x => x.Name == "GetRecords" && x.GetParameters().Length == 2 &&
                x.GetParameters()[0].ParameterType == typeof(List<string>) &&
                x.GetParameters()[1].ParameterType == typeof(int).MakeByRefType());
        if (method == null) { result = "unavailable"; return false; }
        try
        {
            var records = new List<string>();
            var arguments = new object[] { records, 0 };
            method.Invoke(null, arguments);
            result = arguments[1] + "|" + string.Join("\n", records);
            return true;
        }
        catch (Exception exception)
        {
            result = "unavailable:" + exception.GetType().Name;
            return false;
        }
    }
}

public sealed class GachaCollectionPreviewSafetyTests
{
    [Test]
    public void WorkspaceWitnessIsReadOnlyAndStable()
    {
        var before = GachaCollectionPreviewSceneWitness.Capture();
        var repeated = GachaCollectionPreviewSceneWitness.Capture();
        Assert.That(repeated.Fingerprint, Is.EqualTo(before.Fingerprint));
        before.AssertUnchanged("repeated read-only capture");
    }

    [Test]
    public void EmptyPreviewSceneLifecyclePreservesLoadedUserScenes()
    {
        var before = GachaCollectionPreviewSceneWitness.Capture();
        Scene preview = EditorSceneManager.NewPreviewScene();
        try { before.AssertUnchanged("preview scene open"); }
        finally { EditorSceneManager.ClosePreviewScene(preview); }
        before.AssertUnchanged("preview scene closed");
    }

    [UnityTest]
    public IEnumerator IntegratedPreviewOpenClosePreservesCurrentSceneWorkspace()
    {
        Type type = typeof(GachaCollectionOfflineDemo).Assembly.GetType("GachaCollectionPreviewWindow", true);
        PropertyInfo active = type.GetProperty("ActiveWindow", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.That(active, Is.Not.Null);
        Assert.That(active.GetValue(null), Is.Null, "Close a prior demo preview before running this isolated test.");
        var before = GachaCollectionPreviewSceneWitness.Capture();
        EditorWindow window = null;
        try
        {
            type.GetMethod("Open", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Invoke(null, null);
            window = active.GetValue(null) as EditorWindow;
            Assert.That(window, Is.Not.Null);
            PropertyInfo ready = type.GetProperty("IsReady", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.That(ready, Is.Not.Null);
            double deadline = EditorApplication.timeSinceStartup + 30;
            while (!(bool)ready.GetValue(window) && EditorApplication.timeSinceStartup < deadline) yield return null;
            Assert.That((bool)ready.GetValue(window), Is.True, "Integrated preview failed to become ready.");
            before.AssertUnchanged("integrated preview ready");
            yield return null;
            before.AssertUnchanged("integrated preview running");
        }
        finally
        {
            if (window != null)
            {
                // Headless Open creates a detached EditorWindow with no native container.
                // Destroy invokes the same OnDisable/preview cleanup; Close needs a container.
                if (Application.isBatchMode) Object.DestroyImmediate(window);
                else window.Close();
            }
        }
        before.AssertUnchanged("integrated preview closed");
        Assert.That(active.GetValue(null), Is.Null);
    }
}
#endif
