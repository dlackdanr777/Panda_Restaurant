#if UNITY_EDITOR
using System;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using BackEnd;
using Muks.BackEnd;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

public partial class StaffStageMigrationCollectionTests
{
    private static void ExpiryInvoke(BackendManager owner, string method, params object[] args)
        => typeof(BackendManager).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(owner, args);

    private static BackendReturnObject ExpiryBro(string status, string error, string message)
    {
        var bro = new BackendReturnObject();
        foreach (var pair in new[] { ("StatusCode", status), ("ErrorCode", error), ("Message", message), ("ReturnValue", "") })
        {
            var property = typeof(BackendReturnObject).GetProperty(pair.Item1, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            property.SetValue(bro, Convert.ChangeType(pair.Item2, property.PropertyType, System.Globalization.CultureInfo.InvariantCulture));
        }
        return bro;
    }

    private static void ConfigureExpiry(BackendManager owner, Func<Action, bool> show, Action pause, Action quit)
    {
        Field(typeof(BackendManager), "_editorExpiryPresenter").SetValue(owner, show);
        Field(typeof(BackendManager), "_editorExpiryPause").SetValue(owner, pause);
        Field(typeof(BackendManager), "_editorExpiryQuit").SetValue(owner, quit);
    }

    private static void ResetExpiry()
        => Field(typeof(BackendManager), "_sessionExpiredForProcess", true).SetValue(null, 0);

    [Test]
    public void SessionExpiry_RepeatedSdkSignalProtectsSentSaveAndDefersUi()
    {
        var fixture = Create();
        var handlers = new ErrorHandlerManager();
        int pauses = 0, presentations = 0, quits = 0, completions = 0;
        int reads = 0, readCallbacks = 0, refreshes = 0;
        bool ready = false;
        Action exit = null;
        Action<BackendReturnObject> readReply = null;
        try
        {
            ConfigureExpiry(fixture.Manager, callback =>
            {
                if (!ready) return false;
                presentations++; exit = callback; return true;
            }, () => pauses++, () => quits++);
            ExpiryInvoke(fixture.Manager, "RegisterSessionExpiryHandler", handlers);
            ExpiryInvoke(fixture.Manager, "RegisterSessionExpiryHandler", handlers);
            Assert.That(handlers.OnOtherDeviceLoginDetectedError.GetInvocationList().Length, Is.EqualTo(1));
            Field(typeof(BackendManager), "_editorRefreshToken").SetValue(fixture.Manager,
                new Func<BackendReturnObject>(() => { refreshes++; return ExpiryBro("201", "", "Success"); }));
            var process = typeof(BackendManager).GetMethod("ProcessBackendAPI", BindingFlags.Instance | BindingFlags.NonPublic);
            Action<Action<BackendReturnObject>> read = callback => { reads++; readReply = callback; };
            process.Invoke(fixture.Manager, new object[] { "TEST_ONLY read", read,
                new Action<BackendReturnObject>(_ => readCallbacks++), new Action<BackendState>(_ => readCallbacks++),
                3, false, null, Type.Missing });
            var save = fixture.Manager.RequestGameDataAutosave(_ => completions++);
            Assert.That(fixture.Game.Writes, Is.EqualTo(1));
            var coordinator = (GameDataSaveCoordinator)Field(typeof(BackendManager), "_gameDataSaveCoordinator").GetValue(fixture.Manager);
            var signal = handlers.OnOtherDeviceLoginDetectedError;
            var worker = new Thread(() => { signal(); signal(); });
            worker.Start(); worker.Join();
            readReply(ExpiryBro("401", "BadUnauthorizedException", "bad accessToken"));
            Assert.That(fixture.Manager.HandleError(ExpiryBro("401", "BadUnauthorizedException", "bad accessToken")),
                Is.EqualTo(BackendState.NotLogin));
            TickSingleWriteOwner(fixture.Manager);
            Assert.That(pauses, Is.EqualTo(1));
            Assert.That(presentations, Is.Zero);
            Assert.That(BackendManager.IsSaveEnabled, Is.False);
            Assert.That(fixture.Manager.IsLogin, Is.False);
            Assert.That(save.Status, Is.EqualTo(GameDataSaveRequestStatus.InvalidatedAfterSend));
            Assert.That(Owners().Contains(coordinator), Is.True);
            ready = true;
            TickSingleWriteOwner(fixture.Manager); TickSingleWriteOwner(fixture.Manager);
            signal();
            TickSingleWriteOwner(fixture.Manager);
            readReply(Bro("200", ""));
            process.Invoke(fixture.Manager, new object[] { "TEST_ONLY read", read,
                new Action<BackendReturnObject>(_ => readCallbacks++), new Action<BackendState>(_ => readCallbacks++),
                3, false, null, Type.Missing });
            Assert.That(presentations, Is.EqualTo(1));
            Assert.That(pauses, Is.EqualTo(1));
            Assert.That(reads, Is.EqualTo(1));
            Assert.That(readCallbacks, Is.Zero);
            Assert.That(refreshes, Is.Zero);
            fixture.Game.WriteReplies[0](Bro("204", ""));
            fixture.Game.WriteReplies[0](Bro("204", ""));
            Assert.That(completions, Is.Zero);
            Assert.That(Owners().Contains(coordinator), Is.True);
            Assert.That(fixture.Game.Writes, Is.EqualTo(1));
            BackendManager.EnableSaving();
            Assert.That(BackendManager.IsSaveEnabled, Is.False);
            Assert.That(fixture.Manager.BeginGameDataAuthentication(GameDataAuthenticationKind.Guest), Is.Null);
            var login = (GoogleLoginManager)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(GoogleLoginManager));
            int loginCallbacks = 0;
            login.TryAutoLogin(() => loginCallbacks++);
            login.TryTokenLogin(() => loginCallbacks++, () => loginCallbacks++);
            var iap = (IAPManager)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(IAPManager));
            iap.BuyProduct("dia_12", _ => loginCallbacks++);
            var ad = (AdManager)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(AdManager));
            int rejectedAd = 0;
            ad.ShowAd("TEST_ONLY", null, () => loginCallbacks++, null, () => rejectedAd++);
            Assert.That(loginCallbacks, Is.Zero);
            Assert.That(rejectedAd, Is.EqualTo(1));
            exit();
            ExpiryInvoke(fixture.Manager, "OnApplicationPause", true);
            ExpiryInvoke(fixture.Manager, "OnApplicationPause", false);
            ExpiryInvoke(fixture.Manager, "OnApplicationQuit");
            Assert.That(quits, Is.EqualTo(1));
            Assert.That(fixture.Game.Writes, Is.EqualTo(1));
            Assert.That(fixture.Manager.IsLogin, Is.False);
        }
        finally { ExpiryInvoke(fixture.Manager, "UnregisterSessionExpiryHandler"); ResetExpiry(); }
    }

    [Test]
    public void SessionExpiry_RefreshOnlyTerminatesOnDocumentedRefreshExpiry()
    {
        var fixture = Create();
        int pauses = 0, presentations = 0;
        BackendReturnObject response = null;
        try
        {
            ConfigureExpiry(fixture.Manager, _ => { presentations++; return true; }, () => pauses++, () => { });
            Field(typeof(BackendManager), "_editorRefreshToken").SetValue(fixture.Manager, new Func<BackendReturnObject>(() => response));
            response = ExpiryBro("201", "", "Success");
            Assert.That(fixture.Manager.RefreshTheBackendToken(1), Is.True);
            response = ExpiryBro("500", "", "server error");
            Assert.That(fixture.Manager.RefreshTheBackendToken(1), Is.False);
            foreach (var retryable in new[]
            {
                ExpiryBro("408", "", "timeout"),
                ExpiryBro("429", "", "rate limited"),
                ExpiryBro("401", "BadUnauthorizedException", "bad accessToken")
            })
            {
                response = retryable;
                LogAssert.Expect(LogType.Error, new Regex("토큰 갱신 실패"));
                Assert.That(fixture.Manager.RefreshTheBackendToken(1), Is.False);
            }
            Assert.That(presentations, Is.Zero);
            Assert.That(pauses, Is.Zero);
            Assert.That(fixture.Manager.IsLogin, Is.True);
            response = ExpiryBro("401", "BadUnauthorizedException", "bad refreshToken, 잘못된 refreshToken 입니다");
            Assert.That(fixture.Manager.RefreshTheBackendToken(1), Is.False);
            TickSingleWriteOwner(fixture.Manager);
            Assert.That(presentations, Is.EqualTo(1));
            Assert.That(pauses, Is.EqualTo(1));
            Assert.That(fixture.Manager.IsLogin, Is.False);
        }
        finally { fixture.Manager.InvalidateGameDataRestore(); ResetExpiry(); }
    }

    [Test]
    public void SessionExpiry_RefreshClassifierRequiresDocumentedStatusAndMessage()
    {
        var method = typeof(BackendManager).GetMethod("IsExpiredRefreshResponse", BindingFlags.Static | BindingFlags.NonPublic);
        bool IsExpired(string status, string error, string message)
            => (bool)method.Invoke(null, new object[] { ExpiryBro(status, error, message) });
        Assert.That(IsExpired("410", "GoneResourceException", "Gone expired refreshToken, 사라진 expired refreshToken 입니다"), Is.True);
        Assert.That(IsExpired("401", "BadUnauthorizedException", "bad refreshToken"), Is.True);
        Assert.That(IsExpired("401", "BadUnauthorizedException", "bad accessToken"), Is.False);
        Assert.That(IsExpired("401", "OtherError", "bad refreshToken"), Is.False);
        Assert.That(IsExpired("500", "BadUnauthorizedException", "bad refreshToken"), Is.False);
        Assert.That(IsExpired("410", "GoneResourceException", "another resource"), Is.False);
    }

    [Test]
    public void SessionExpiry_FreshLaunchRefreshFailureDoesNotLockLogin()
    {
        var fixture = Create();
        int shown = 0;
        try
        {
            fixture.Manager.LogOut();
            ConfigureExpiry(fixture.Manager, _ => { shown++; return true; }, () => { }, () => { });
            Field(typeof(BackendManager), "_editorRefreshToken").SetValue(fixture.Manager,
                new Func<BackendReturnObject>(() => ExpiryBro("401", "BadUnauthorizedException", "bad refreshToken")));
            LogAssert.Expect(LogType.Error, new Regex("토큰 갱신 실패"));
            Assert.That(fixture.Manager.RefreshTheBackendToken(1), Is.False);
            Assert.That(shown, Is.Zero);
            Assert.That(BackendManager.IsSessionExpired, Is.False);
            Assert.That(fixture.Manager.BeginGameDataAuthentication(GameDataAuthenticationKind.Guest), Is.Not.Null);
        }
        finally { fixture.Manager.InvalidateGameDataRestore(); ResetExpiry(); }
    }

    [Test]
    public void SessionExpiry_DestroyedOwnerCannotUnsubscribeOrSignalReplacement()
    {
        var old = Create();
        var replacement = Create();
        var handlers = new ErrorHandlerManager();
        int shown = 0;
        try
        {
            ConfigureExpiry(old.Manager, _ => true, () => { }, () => { });
            ConfigureExpiry(replacement.Manager, _ => { shown++; return true; }, () => { }, () => { });
            ExpiryInvoke(old.Manager, "RegisterSessionExpiryHandler", handlers);
            var staleCallback = handlers.OnOtherDeviceLoginDetectedError;
            ExpiryInvoke(replacement.Manager, "RegisterSessionExpiryHandler", handlers);
            Assert.That(handlers.OnOtherDeviceLoginDetectedError.GetInvocationList().Length, Is.EqualTo(2));
            ExpiryInvoke(old.Manager, "OnDestroy");
            Assert.That(handlers.OnOtherDeviceLoginDetectedError.GetInvocationList().Length, Is.EqualTo(1));
            staleCallback();
            TickSingleWriteOwner(replacement.Manager);
            Assert.That(shown, Is.Zero);
            Assert.That(replacement.Manager.IsLogin, Is.True);
            handlers.OnOtherDeviceLoginDetectedError();
            TickSingleWriteOwner(replacement.Manager);
            Assert.That(shown, Is.EqualTo(1));
            Assert.That(replacement.Manager.IsLogin, Is.False);
        }
        finally { ExpiryInvoke(replacement.Manager, "UnregisterSessionExpiryHandler"); replacement.Manager.InvalidateGameDataRestore(); ResetExpiry(); }
    }

    [Test]
    public void SessionExpiry_RealPopupBlocksImmediatelyAndCannotBeOverwritten()
    {
        var scene = EditorSceneManager.NewPreviewScene();
        var popupField = Field(typeof(PopupManager), "_uiPopup", true);
        var canvasField = Field(typeof(PopupManager), "_canvas", true);
        var shownField = Field(typeof(PopupManager), "_isShowPopup", true);
        object oldPopup = popupField.GetValue(null), oldCanvas = canvasField.GetValue(null), oldShown = shownField.GetValue(null);
        try
        {
            var canvasAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/UI/PopupManager Canvas.prefab");
            var popupAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/UI/UIPopup.prefab");
            var canvasObject = (GameObject)PrefabUtility.InstantiatePrefab(canvasAsset, scene);
            var popupObject = (GameObject)PrefabUtility.InstantiatePrefab(popupAsset, scene);
            popupObject.transform.SetParent(canvasObject.transform, false);
            var popup = popupObject.GetComponent<UIPopup>();
            var canvas = canvasObject.GetComponent<Canvas>();
            popup.Init();
            popupField.SetValue(null, popup); canvasField.SetValue(null, canvas);
            var manager = (PopupManager)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(PopupManager));
            int exits = 0;
            Assert.That(manager.TryShowSessionExpired(() => exits++), Is.True);
            Assert.That(popup.gameObject.activeSelf, Is.True);
            Assert.That(popup.GetComponent<CanvasGroup>().blocksRaycasts, Is.True);
            Assert.That(((Image)Field(typeof(UIPopup), "_backgroundImage").GetValue(popup)).raycastTarget, Is.True);
            Assert.That(canvas.sortingOrder, Is.EqualTo(short.MaxValue));
            manager.ShowPopup("other", "other");
            manager.SetPopupButton2("other", () => Assert.Fail("Terminal button was overwritten"));
            Assert.That(((TMPro.TextMeshProUGUI)Field(typeof(UIPopup), "_titleText").GetValue(popup)).text, Is.EqualTo(UIPopup.SessionExpiredTitle));
            Assert.That(((TMPro.TextMeshProUGUI)Field(typeof(UIPopup), "_descriptionText").GetValue(popup)).text, Is.EqualTo(UIPopup.SessionExpiredDescription));
            var button = (UIButtonAndText)Field(typeof(UIPopup), "_button2").GetValue(popup);
            button.GetComponent<Button>().onClick.Invoke();
            Assert.That(exits, Is.EqualTo(1));
            Assert.That(popup.gameObject.activeSelf, Is.True);
        }
        finally
        {
            popupField.SetValue(null, oldPopup); canvasField.SetValue(null, oldCanvas); shownField.SetValue(null, oldShown);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Test]
    public void SessionExpiry_OfflinePreviewInitializesWithoutSdkOrSession()
    {
        var window = ScriptableObject.CreateInstance<SessionExpiryPreviewWindow>();
        try
        {
            typeof(SessionExpiryPreviewWindow).GetMethod("InitializePreview", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(window, null);
            var camera = (Camera)Field(typeof(SessionExpiryPreviewWindow), "_camera").GetValue(window);
            var target = (RenderTexture)Field(typeof(SessionExpiryPreviewWindow), "_target").GetValue(window);
            Assert.That(camera, Is.Not.Null);
            Assert.That(target, Is.Not.Null);
            Assert.That(target.IsCreated(), Is.True);
            Canvas.ForceUpdateCanvases();
            camera.Render();
            var oldTarget = RenderTexture.active;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                Assert.That(image.GetPixel(target.width / 2, target.height / 2),
                    Is.Not.EqualTo(image.GetPixel(0, 0)), "The preview must render the popup, not only the camera background.");
            }
            finally { RenderTexture.active = oldTarget; UnityEngine.Object.DestroyImmediate(image); }
            Assert.That(BackEnd.Backend.IsInitialized, Is.False);
            Assert.That(BackEnd.Backend.IsLogin, Is.False);
            Assert.That(BackendManager.IsSessionExpired, Is.False);
        }
        finally { UnityEngine.Object.DestroyImmediate(window); }
    }
}
#endif
