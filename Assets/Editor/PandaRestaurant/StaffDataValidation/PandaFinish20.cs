#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Manual authoring only. Never opens or closes scenes, never starts Play.
public static class PandaFinish20
{
    const string PathName = "Assets/Scenes/Stage1.unity";
    static void Need(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("R20 STOP: " + message);
    }

    static void CheckScene(Scene s, bool clean)
    {
        Need(!EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling &&
             !EditorApplication.isUpdating && PrefabStageUtility.GetCurrentPrefabStage() == null &&
             s.IsValid() && s.isLoaded && s == SceneManager.GetActiveScene() && s.path == PathName &&
             !EditorSceneManager.IsPreviewScene(s), "Open Stage1 in Edit Mode.");
        Need(!clean || !s.isDirty, "Unresolved scene edits. Inspect them first.");
    }

    static T[] All<T>(Scene s) where T : Component =>
        s.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();

    static void CheckSaved<T>(Scene s, int expected) where T : MonoBehaviour
    {
        var objects = All<T>(s);
        Need(objects.Length == expected, typeof(T).Name + " instance count");
        var script = MonoScript.FromMonoBehaviour(objects[0]);
        string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(script));
        Need(guid.Length == 32, typeof(T).Name + " GUID missing");
        int count = File.ReadLines(PathName).Count(line => line.Contains("m_Script:") && line.Contains(guid));
        Need(count == expected, typeof(T).Name + " on disk " + count + "/" + expected +
            ". Inspect scene serialization or prefab references. Do not edit YAML.");
    }

    static void Bind(Scene s, Action bind, Action validate, string name)
    {
        CheckScene(s, true);
        Debug.Log("R20 Begin " + name);
        validate();
        bind();
        validate();
        CheckScene(s, false);
        if (s.isDirty)
        {
            Need(EditorSceneManager.SaveScene(s), name + " save failed");
            Debug.Log(name + " Stage1 saved");
        }
        CheckScene(s, true);
        validate();
        bind();
        CheckScene(s, true);
    }

    [MenuItem("Tools/Panda Restaurant/R20/Bind and save Stage1")]
    public static void Run()
    {
        var s = SceneManager.GetActiveScene();
        CheckScene(s, true);
        var slot = typeof(PandaFinish20).Assembly.GetType("PandaBookFoilInstaller");
        Need(slot != null && typeof(UIPictorialBookGachaItemSlot).GetField("_bookOneSprite",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance) != null,
            "Install the slot source patch and Book FX Editor tool first.");
        Bind(s, PandaDetailInstaller17.Bind, PandaDetailInstaller17.Validate, "R17");
        Bind(s, PandaShopInstaller18.Bind, PandaShopInstaller18.Validate, "R18");
        CheckScene(s, true);
        Slot("Prepare");
        Slot("Apply");
        Verify();
    }

    static void Slot(string action)
    {
        var type = typeof(PandaFinish20).Assembly.GetType("PandaBookFoilInstaller");
        var m = type?.GetMethod(action, System.Reflection.BindingFlags.Static |
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        Need(m != null && m.GetParameters().Length == 0, "Missing Book FX method: " + action);
        m.Invoke(null, null);
    }

    [MenuItem("Tools/Panda Restaurant/R20/Verify saved Stage1")]
    public static void Verify()
    {
        var s = SceneManager.GetActiveScene();
        CheckScene(s, true);
        PandaDetailInstaller17.Validate();
        PandaShopInstaller18.Validate();
        CheckSaved<PandaDetailLayout17>(s, 3);
        CheckSaved<PandaDetailSurface17>(s, 3);
        CheckSaved<PandaShopLayout18>(s, 1);
        CheckSaved<PandaShopSurface18>(s, 1);
        Need(All<PandaShopLayout18>(s)[0].enabled, "R18 layout disabled");
        Slot("Verify");
        CheckScene(s, true);
        Debug.Log("R20 SAVED_BINDINGS_OK. Play and visual verification still required.");
    }
}
#endif
