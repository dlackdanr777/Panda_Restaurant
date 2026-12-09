#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using BackEnd;
using Muks.BackEnd;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

public partial class StaffStageMigrationCollectionTests
{
    private static string GoogleTestToken(string json)
        => "header." + Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_') + ".signature";

    [Test]
    public void GoogleDisplayCache_LoginUiAndAccountIsolation()
    {
        var fixture = Create();
        var memory = new Dictionary<string, string>();
        var root = new GameObject("offline google display test");
        root.SetActive(false);
        var google = root.AddComponent<GoogleLoginManager>();
        var settings = root.AddComponent<UIsetting>();
        var text = new GameObject("linked text").AddComponent<UITextAndText>();
        text.transform.SetParent(root.transform);
        var label = new GameObject("label").AddComponent<TextMeshProUGUI>();
        label.transform.SetParent(root.transform);
        Action<BackendReturnObject> reply = null;
        int authorizations = 0, events = 0;
        Action success = () =>
        {
            events++;
            Assert.That(GoogleLoginManager.GetLinkedGoogleDisplayName(), Is.EqualTo("a@example.test"));
        };
        try
        {
            Field(typeof(GoogleLoginManager), "_editorReadDisplay", true).SetValue(null,
                new Func<string, string>(key => memory.TryGetValue(key, out var value) ? value : ""));
            Field(typeof(GoogleLoginManager), "_editorWriteDisplay", true).SetValue(null,
                new Action<string, string>((key, value) => memory[key] = value));
            Field(typeof(GoogleLoginManager), "_editorDeleteDisplay", true).SetValue(null,
                new Action<string>(key => memory.Remove(key)));
            Field(typeof(GoogleLoginManager), "_editorDisplayAccount", true).SetValue(null,
                new Func<string>(() => (string)typeof(BackendManager).GetProperty("CurrentDisplayAccount",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fixture.Manager)));
            Field(typeof(GoogleLoginManager), "_editorDisplayOwner", true).SetValue(null, fixture.Manager);
            Field(typeof(GoogleLoginManager), "_editorLoginPreference", true).SetValue(null,
                new Func<GoogleLoginManager.LoginPreference>(() => GoogleLoginManager.LoginPreference.None));
            Field(typeof(GoogleLoginManager), "_editorAuthenticationOwner").SetValue(google, fixture.Manager);
            Field(typeof(GoogleLoginManager), "_editorAuthorizeFederation").SetValue(google,
                new Action<string, Action<BackendReturnObject>>((_, callback) => { authorizations++; reply = callback; }));
            Field(typeof(UITextAndText), "_text2").SetValue(text, label);
            Field(typeof(UIsetting), "_googleLinkText").SetValue(settings, text);
            GoogleLoginManager.OnGoogleLoginSuccessHandler += success;

            var login = typeof(GoogleLoginManager).GetMethod("LoginBackendWithGoogleToken", BindingFlags.Instance | BindingFlags.NonPublic);
            var display = typeof(UIsetting).GetMethod("UpdateGoogleLinkUI", BindingFlags.Instance | BindingFlags.NonPublic);
            fixture.Game.AccountInDate = "account-A";
            login.Invoke(google, new object[] { GoogleTestToken("{\"email\":\"a@example.test\"}"), false, null });
            reply(Bro("200", ""));
            Assert.That(events, Is.EqualTo(1));
            Assert.That(memory.Count, Is.EqualTo(1));
            display.Invoke(settings, null);
            display.Invoke(settings, null);
            Assert.That(label.text, Is.EqualTo("a@example.test"));
            string cached = null;
            google.FetchLinkedEmail(value => cached = value);
            Assert.That(cached, Is.EqualTo("a@example.test"));
            Assert.That(authorizations, Is.EqualTo(1));
            int tokenLogins = 0;
            Field(typeof(GoogleLoginManager), "_editorLoginPreference", true).SetValue(null,
                new Func<GoogleLoginManager.LoginPreference>(() => GoogleLoginManager.LoginPreference.Google));
            Field(typeof(GoogleLoginManager), "_editorTokenLogin").SetValue(google,
                new Action<Action<BackendReturnObject>, Action<BackendState>>((ok, _) =>
                {
                    tokenLogins++;
                    var attempt = fixture.Manager.BeginGameDataAuthentication(GameDataAuthenticationKind.Other);
                    var response = Bro("200", "");
                    Assert.That(fixture.Manager.CompleteGameDataAuthentication(attempt, response), Is.True);
                    ok(response);
                }));
            google.TryAutoLogin();
            display.Invoke(settings, null);
            Assert.That(tokenLogins, Is.EqualTo(1));
            Assert.That(authorizations, Is.EqualTo(1));
            Assert.That(label.text, Is.EqualTo("a@example.test"));

            Field(typeof(GoogleLoginManager), "_editorLoginPreference", true).SetValue(null,
                new Func<GoogleLoginManager.LoginPreference>(() => GoogleLoginManager.LoginPreference.Google));
            fixture.Game.AccountInDate = "account-B";
            var other = fixture.Manager.BeginGameDataAuthentication(GameDataAuthenticationKind.Other);
            Assert.That(fixture.Manager.CompleteGameDataAuthentication(other, Bro("200", "")), Is.True);
            display.Invoke(settings, null);
            Assert.That(label.text, Is.EqualTo("구글 계정 연동됨"));
            Assert.That(GoogleLoginManager.GetLinkedGoogleDisplayName(), Is.Empty);
            Authenticate(fixture, "account-A");
            display.Invoke(settings, null);
            Assert.That(GoogleLoginManager.GetLinkedGoogleDisplayName(), Is.Empty);
            Assert.That(text.gameObject.activeSelf, Is.False);
        }
        finally
        {
            GoogleLoginManager.OnGoogleLoginSuccessHandler -= success;
            foreach (string field in new[] { "_editorReadDisplay", "_editorWriteDisplay", "_editorDeleteDisplay", "_editorDisplayAccount", "_editorDisplayOwner", "_editorLoginPreference", "_googleDisplayOwner", "_googleDisplayAuthentication", "_googleDisplayAccount" })
                Field(typeof(GoogleLoginManager), field, true).SetValue(null, null);
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void GoogleDisplayCache_StaleFailureAndMissingEmailNeverWrite()
    {
        var fixture = Create();
        var memory = new Dictionary<string, string>();
        var root = new GameObject("offline stale google login");
        root.SetActive(false);
        var google = root.AddComponent<GoogleLoginManager>();
        Action<BackendReturnObject> reply = null;
        try
        {
            Field(typeof(GoogleLoginManager), "_editorWriteDisplay", true).SetValue(null,
                new Action<string, string>((key, value) => memory[key] = value));
            Field(typeof(GoogleLoginManager), "_editorDeleteDisplay", true).SetValue(null,
                new Action<string>(key => memory.Remove(key)));
            Field(typeof(GoogleLoginManager), "_editorAuthenticationOwner").SetValue(google, fixture.Manager);
            Field(typeof(GoogleLoginManager), "_editorAuthorizeFederation").SetValue(google,
                new Action<string, Action<BackendReturnObject>>((_, callback) => reply = callback));
            var login = typeof(GoogleLoginManager).GetMethod("LoginBackendWithGoogleToken", BindingFlags.Instance | BindingFlags.NonPublic);
            login.Invoke(google, new object[] { GoogleTestToken("{\"email\":\"old@example.test\"}"), false, new Action(() => { }) });
            fixture.Manager.InvalidateGameDataRestore();
            fixture.Game.AccountInDate = "account-B";
            reply(Bro("200", ""));
            Assert.That(memory, Is.Empty);

            memory["GoogleDisplayName.account-B"] = "previous@example.test";
            login.Invoke(google, new object[] { GoogleTestToken("{}"), false, new Action(() => { }) });
            reply(Bro("200", ""));
            Assert.That(memory, Is.Empty);
            login.Invoke(google, new object[] { GoogleTestToken("{\"email\":\"b@example.test\"}"), false, new Action(() => { }) });
            LogAssert.Expect(LogType.Error, "[GoogleLoginManager] 뒤끝 구글 페더레이션 로그인 실패: ");
            reply(Bro("400", ""));
            Assert.That(memory, Is.Empty);
        }
        finally
        {
            foreach (string field in new[] { "_editorWriteDisplay", "_editorDeleteDisplay", "_googleDisplayOwner", "_googleDisplayAuthentication", "_googleDisplayAccount" })
                Field(typeof(GoogleLoginManager), field, true).SetValue(null, null);
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void GoogleDisplayCache_LinkConfirmationRejectsCancelAndStaleSession()
    {
        var fixture = Create();
        var memory = new Dictionary<string, string>();
        var root = new GameObject("offline link confirmation");
        root.SetActive(false);
        var google = root.AddComponent<GoogleLoginManager>();
        try
        {
            Field(typeof(GoogleLoginManager), "_editorWriteDisplay", true).SetValue(null,
                new Action<string, string>((key, value) => memory[key] = value));
            Field(typeof(GoogleLoginManager), "_editorDeleteDisplay", true).SetValue(null,
                new Action<string>(key => memory.Remove(key)));
            Field(typeof(GoogleLoginManager), "_editorSetLoginPreference", true).SetValue(null,
                new Action<GoogleLoginManager.LoginPreference>(_ => { }));
            Field(typeof(GoogleLoginManager), "_editorRestartAfterAuthentication", true).SetValue(null, new Action(() => { }));
            Field(typeof(GoogleLoginManager), "_editorAuthenticationOwner").SetValue(google, fixture.Manager);
            fixture.Game.AccountInDate = "account-A";
            Action prepare = () =>
            {
                var attempt = fixture.Manager.BeginGameDataAuthentication(GameDataAuthenticationKind.Other);
                Assert.That(fixture.Manager.CompleteGameDataAuthentication(attempt, Bro("200", "")), Is.True);
                Field(typeof(GoogleLoginManager), "_pendingAuthentication").SetValue(google, attempt);
                Field(typeof(GoogleLoginManager), "_pendingAccount").SetValue(google, "account-A");
                Field(typeof(GoogleLoginManager), "_pendingDisplayName").SetValue(google, "a@example.test");
            };
            prepare();
            google.CancelNewLink();
            google.ConfirmNewLink();
            Assert.That(memory, Is.Empty);

            prepare();
            fixture.Manager.InvalidateGameDataRestore();
            fixture.Game.AccountInDate = "account-B";
            google.ConfirmNewLink();
            Assert.That(memory, Is.Empty);

            fixture.Game.AccountInDate = "account-A";
            prepare();
            google.ConfirmNewLink();
            Assert.That(memory.Count, Is.EqualTo(1));
            Assert.That(memory["GoogleDisplayName.account-A"], Is.EqualTo("a@example.test"));
        }
        finally
        {
            foreach (string field in new[] { "_editorWriteDisplay", "_editorDeleteDisplay", "_editorSetLoginPreference", "_editorRestartAfterAuthentication" })
                Field(typeof(GoogleLoginManager), field, true).SetValue(null, null);
            UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
#endif
