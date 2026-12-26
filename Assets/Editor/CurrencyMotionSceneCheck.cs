#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class CurrencyMotionSceneCheck
{
    [MenuItem("Tools/Panda Restaurant/QA/Currency Arrival - Edit Mode")]
    static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
            EditorApplication.isUpdating || BuildPipeline.isBuildingPlayer)
            throw new InvalidOperationException("Wait for idle Edit Mode.");
        var prior = SceneManager.GetActiveScene();
        var selection = Selection.objects;
        var selected = Selection.activeObject;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        try
        {
            if (!scene.IsValid() || !scene.isLoaded || !SceneManager.SetActiveScene(scene))
                throw new InvalidOperationException("Missing temporary scene.");
            Type helper = null;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                helper = assembly.GetType("CurrencyArrival");
                if (helper != null) break;
            }
            var method = helper?.GetMethod("Duration", BindingFlags.Static | BindingFlags.NonPublic);
            if (method == null) throw new MissingMethodException("CurrencyArrival.Duration");
            float last = 0;
            for (int i = 0; i < 30; i++)
            {
                float duration = (float)method.Invoke(null, new object[]{.3f, i});
                if (!(duration > last && duration <= .706f)) throw new Exception("Flight " + i);
                last = duration;
            }
            foreach (string name in new[]{"CoinLand","GemLand"})
            {
                string path = "Assets/Resources/Audio/" + name + ".wav";
                var sound = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                var config = AssetImporter.GetAtPath(path) as AudioImporter;
                if (!sound || !config || config.forceToMono || sound.channels != 2 || sound.frequency != 48000
                    || sound.length <= .1f || sound.length > 1f) throw new Exception("Import: " + path);
            }
        }
        finally
        {
            if (prior.IsValid() && prior.isLoaded) SceneManager.SetActiveScene(prior);
            bool removed = !scene.IsValid() || !scene.isLoaded || EditorSceneManager.CloseScene(scene, true);
            if (selected != null) Selection.activeObject = selected;
            Selection.objects = selection;
            if (!removed || SceneManager.GetActiveScene() != prior) throw new Exception("Check temporary scene cleanup");
        }
        Debug.Log("CURRENCY_EDIT_CHECK_PASS durations=30 imports=2; no Play, sound playback or economy checks.");
    }
}
#endif
