#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public class PandaIdentityGuard132Tests
{
    [Serializable]
    private sealed class State
    {
        public string capturedUtc, reason;
        public bool gamerIdPresent, sdkInitialized, isLogin, backendOwnerPresent, canStart;
        public bool workspaceComparable, workspaceUnchanged;
    }

    [TestCase(true, true, null, "ORIGINAL-MANUAL-MEMORY", true)]
    [TestCase(true, true, "", "ORIGINAL-MANUAL-MEMORY", true)]
    [TestCase(false, true, null, "ORIGINAL-MANUAL-MEMORY", false)]
    [TestCase(true, false, null, "ORIGINAL-MANUAL-MEMORY", false)]
    [TestCase(true, true, "existing", "ORIGINAL-MANUAL-MEMORY", false)]
    [TestCase(true, true, null, "different", false)]
    [TestCase(true, true, null, null, false)]
    [TestCase(true, true, null, "original-manual-memory", false)]
    public void IdentityPolicy(bool owned, bool offline, string prior, string current, bool expected)
    {
        Assert.AreEqual(expected,
            CustomerPartyStage1Preview.CanReturnPreviewIdentity(owned, offline, prior, current));
    }

    public static void InspectState()
    {
        bool canStart = CustomerPartyStage1Preview.CanStart(out string reason);
        string beforeWorkspace = UnityEditor.SessionState.GetString("Panda.PartyManual.Workspace", "");
        string afterWorkspace = null;
        var readWorkspace = typeof(CustomerPartyStage1Preview).GetMethod(
            "ReadWorkspace", BindingFlags.Static | BindingFlags.NonPublic);
        if (readWorkspace != null)
            afterWorkspace = JsonUtility.ToJson(readWorkspace.Invoke(null, null));
        var state = new State
        {
            capturedUtc = DateTime.UtcNow.ToString("O"),
            reason = reason,
            gamerIdPresent = !string.IsNullOrEmpty(UserInfo.GamerId),
            sdkInitialized = BackEnd.Backend.IsInitialized,
            isLogin = BackEnd.Backend.IsLogin,
            backendOwnerPresent = Muks.BackEnd.BackendManager.ExistingInstance != null,
            canStart = canStart,
            workspaceComparable = !string.IsNullOrEmpty(beforeWorkspace) && !string.IsNullOrEmpty(afterWorkspace),
            workspaceUnchanged = !string.IsNullOrEmpty(beforeWorkspace)
                && string.Equals(beforeWorkspace, afterWorkspace, StringComparison.Ordinal)
        };
        const string folder = "Temp/PopupStoreVerification/R132";
        Directory.CreateDirectory(folder);
        File.WriteAllText(folder + "/identity-state.json", JsonUtility.ToJson(state, true));
    }

}
#endif
