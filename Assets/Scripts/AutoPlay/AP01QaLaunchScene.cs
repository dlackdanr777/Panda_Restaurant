#if UNITY_EDITOR || PANDA_QA_PLAYER
using UnityEngine;

// The QA build creates a fresh empty launch scene containing only this object.
// Unity runtime initializers and native plugins still run before Scene Start;
// the blank scene is not a substitute for verifying those boundaries.
public sealed class AP01QaLaunchScene : MonoBehaviour
{
#if PANDA_QA_PLAYER && !UNITY_EDITOR
    private static bool pauseObserved, paused;
    private static string pauseSource;

    private void Awake()
    {
        pauseObserved = false;
        pauseSource = null;
    }

    private void OnApplicationPause(bool value)
        => RecordObservedPause(value, "LAUNCH_SCENE_CALLBACK");

    internal static void RecordObservedPause(bool value, string source)
    {
        paused = value;
        pauseSource = source;
        pauseObserved = true;
    }

    internal static bool TryReadObservedPause(out bool value, out string source)
    {
        value = paused;
        source = pauseSource;
        return pauseObserved;
    }

    private void Start()
    {
        Debug.Log("AP01_QA_LAUNCH_START utc=" + System.DateTime.UtcNow.ToString("O") + " frame=" + Time.frameCount);
        AP01PlayerBootstrap.BeginFromCommandLine();
    }
#endif
}
#endif
