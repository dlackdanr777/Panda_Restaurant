#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

// Editor only. Pause runtime scene objects before Awake; never edit/save source assets.
public static class CustomerPartyManualPlayBootstrap
{
    public const string SessionKey = "Panda.PartyManual.ExplicitSession";
    public const string LifecycleKey = "Panda.LifecycleVerification.RunId";
    public const string LoadingPath = "Assets/Scenes/FirstLoadingScene.unity";
    public static bool Lifecycle => Guid.TryParseExact(SessionState.GetString(LifecycleKey, ""), "N", out _);
    public const string PerformanceKey = "Panda.PerformanceVerification.RunId";
    public static bool Performance => Guid.TryParseExact(SessionState.GetString(PerformanceKey, ""), "N", out _);
    public static bool BlockExternalStartup => SessionState.GetBool(SessionKey, false) && (Lifecycle || Performance);
    private const string ApFenceKey = "Panda.AP01.ExternalFenceArmed";
    private const string ApFenceOwnerKey = "Panda.AP01.ExternalFenceOwner";
    private const string ApFenceCountKey = "Panda.AP01.ExternalFenceBlockedCount";
    private const string ApFenceLastKey = "Panda.AP01.ExternalFenceLastOperation";
    private const string ApOwnerKey = "Panda.AP01.OwnedSessionId";
    // SessionState survives a managed Domain Reload. A lost owner does not
    // disable the fence: only the same owner can release it after Play exits.
    public static bool ApExternalFenceArmed => SessionState.GetBool(ApFenceKey, false);
    // The armed bit is not the only evidence of an AP session. If any owner or
    // memory marker survives a lost bit, external access must remain blocked.
    // Keep this separate from ApExternalFenceArmed: release requires the exact
    // original fence, not merely the presence of a marker.
    public static bool ApProtectionRequired => ApExternalFenceArmed
        || !string.IsNullOrEmpty(SessionState.GetString(ApOwnerKey, ""))
        || !string.IsNullOrEmpty(SessionState.GetString(ApFenceOwnerKey, ""))
        || !string.IsNullOrEmpty(SessionState.GetString("Panda.PartyManual.OwnerNonce", ""))
        || !string.IsNullOrEmpty(SessionState.GetString("Panda.AP01.MemoryStateOwner", ""))
        || !string.IsNullOrEmpty(SessionState.GetString("Panda.AP01.MemoryState", ""));
    public static int ApExternalBlockedCount => SessionState.GetInt(ApFenceCountKey, 0);
    public static string ApExternalLastBlockedOperation => SessionState.GetString(ApFenceLastKey, "");
    public static bool HasExactApFenceOwner(string owner) => ApExternalFenceArmed
        && !string.IsNullOrEmpty(owner)
        && string.Equals(owner, SessionState.GetString(ApOwnerKey, ""), StringComparison.Ordinal)
        && string.Equals(owner, SessionState.GetString(ApFenceOwnerKey, ""), StringComparison.Ordinal);
    public static void ArmApExternalFence(string owner)
    {
        if (string.IsNullOrEmpty(owner) || ApExternalFenceArmed
            || !string.Equals(owner, SessionState.GetString(ApOwnerKey, ""), StringComparison.Ordinal))
            throw new InvalidOperationException("AP external fence owner does not match.");
        SessionState.SetString(ApFenceOwnerKey, owner);
        SessionState.SetInt(ApFenceCountKey, 0);
        SessionState.SetString(ApFenceLastKey, "");
        SessionState.SetBool(ApFenceKey, true);
    }
    public static void ReleaseApExternalFence(string owner)
    {
        if (!ApExternalFenceArmed || string.IsNullOrEmpty(owner)
            || !string.Equals(owner, SessionState.GetString(ApOwnerKey, ""), StringComparison.Ordinal)
            || !string.Equals(owner, SessionState.GetString(ApFenceOwnerKey, ""), StringComparison.Ordinal)
            || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("AP external fence cannot be released without its owner after Play.");
        SessionState.EraseBool(ApFenceKey);
        SessionState.EraseString(ApFenceOwnerKey);
    }
    // Call immediately before a real service entry point, using a fixed,
    // non-sensitive operation name. Never synthesize a successful callback.
    public static void RequireApExternalAllowed(string operation)
    {
        if (!ApProtectionRequired) return;
        SessionState.SetInt(ApFenceCountKey, ApExternalBlockedCount + 1);
        SessionState.SetString(ApFenceLastKey, operation ?? "unknown");
        throw new InvalidOperationException("AP external service request blocked: " + operation);
    }
    public static bool Active { get; private set; }
    public static GameObject[] Roots { get; private set; }
    public static HashSet<GameObject> ActiveRoots { get; private set; }
    private static bool userDataReady, memoryReady, preparationStarted;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void FenceBeforeAwake()
    {
        bool manual = SessionState.GetBool(SessionKey, false);
        bool apMarker = ApProtectionRequired;
        if (!manual && !apMarker) return;
        Active = true; var scene = SceneManager.GetActiveScene();
        Roots = scene.GetRootGameObjects(); ActiveRoots = new HashSet<GameObject>(Roots.Where(r => r.activeSelf));
        foreach (var root in Roots) root.SetActive(false);
        // Missing or mismatched AP markers are never treated as an ordinary
        // manual Play; keep roots fenced and request exit.
        if (apMarker && (!manual || !HasExactApFenceOwner(SessionState.GetString("Panda.PartyManual.OwnerNonce", ""))))
        { Fail(new InvalidOperationException("AP owner or external fence was lost before scene Awake.")); return; }
        if (scene.path != (Lifecycle ? LoadingPath : "Assets/Scenes/Stage1.unity") || BackEnd.Backend.IsInitialized || BackEnd.Backend.IsLogin)
        { Fail(new InvalidOperationException("Unexpected manual start scene or live SDK.")); return; }
        PrepareWhenUserDataReady();
    }
    // UserInfo and this fence are both BeforeSceneLoad callbacks; their order is unspecified.
    public static void NotifyUserDataInitialized()
    {
        if (!SessionState.GetBool(SessionKey, false)) return;
        userDataReady = true; PrepareWhenUserDataReady();
    }
    private static void PrepareWhenUserDataReady()
    {
        if (!Active || !userDataReady || preparationStarted) return;
        preparationStarted = true;
        try { InvokeEditor("PrepareMemoryBeforeAwake"); memoryReady = true; }
        catch (Exception error) { Fail(error); }
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InitializeAfterUserData()
    {
        if (!Active || !EditorApplication.isPlaying) return;
        try
        {
            if (!memoryReady) throw new InvalidOperationException("Manual memory owner was not ready before Awake.");
            if (Lifecycle)
            {
                // When the open scene is also the start scene, Unity can materialize its
                // roots after BeforeSceneLoad. External components also fence their own Awake.
                InvokeEditor("FenceLoadingScene");
            }
            else InvokeEditor("InitializeManualSession");
        }
        catch (Exception error) { Fail(error); }
    }
    private static void InvokeEditor(string method) => Type.GetType("CustomerPartyStage1Preview, Assembly-CSharp-Editor", true)
        .GetMethod(method, BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
    private static void Fail(Exception error)
    {
        // No online fallback on failed initialization.
        Debug.LogError("PARTY_MANUAL_START_FAILED: " + error); EditorApplication.isPlaying = false;
    }
    public static void Clear() { Active = false; Roots = null; ActiveRoots = null; userDataReady = memoryReady = preparationStarted = false; }
}
#endif
