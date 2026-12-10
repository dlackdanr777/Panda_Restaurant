#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using BackEnd;
using Muks.BackEnd;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public partial class StaffStageMigrationCollectionTests
{
    [Test]
    public void Inquiry_ContinuousUiAndDirectCalls_SendOnce()
    {
        var scope = new InquiryScope();
        int rejected = 0;
        scope.Manager.StateChanged += () =>
        {
            if (scope.Manager.State == InquiryRequestState.Sending)
                scope.Manager.SubmitUserReportAsync("report", "target", "name", onFail: () => rejected++);
        };
        scope.Open();
        scope.Send(); scope.Send();
        scope.Manager.SubmitInquiryAsync("etc", "direct", onFail: () => rejected++);
        Assert.That(scope.Sends, Is.EqualTo(1));
        Assert.That(rejected, Is.EqualTo(2));
        Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Sending));
        Assert.That(scope.Enabled, Is.False);
        Assert.That(scope.Status, Does.Contain("문의 전송 중"));
        scope.Close();
    }

    [Test]
    public void Inquiry_CloseReopenAndTimeout_KeepUncertainAndNeverResend()
    {
        var fixture = Create();
        var scope = new InquiryScope();
        double clock = 0;
        var replies = new List<Action<BackendReturnObject>>();
        try
        {
            Field(typeof(BackendManager), "_singleWriteMonotonicSeconds").SetValue(fixture.Manager, new Func<double>(() => clock));
            Field(typeof(BackendManager), "_singleWriteWallSeconds").SetValue(fixture.Manager, new Func<double>(() => clock));
            Field(typeof(BackendManager), "_editorOrdinaryInsert").SetValue(fixture.Manager,
                new Action<string, Param, Action<BackendReturnObject>>((_, __, reply) => replies.Add(reply)));
            scope.Insert = (table, param, success, failure) =>
                fixture.Manager.InsertGameDataAsync(table, param, success, failure, false);
            scope.Open(); scope.Send(); scope.Close(); scope.Open(); scope.Send();
            Assert.That(scope.Sends, Is.EqualTo(1));
            Assert.That(replies.Count, Is.EqualTo(1));
            Assert.That(scope.Status, Does.Contain("문의 전송 중"));
            clock = 30;
            TickSingleWriteOwner(fixture.Manager);
            Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Indeterminate));
            Assert.That(scope.Enabled, Is.False);
            Assert.That(scope.Status, Does.Contain("접수 여부 확인 필요").And.Contain("다시 보내지 마세요"));
            scope.Close(); scope.Time = 1000; scope.Open(); scope.Send();
            scope.Manager.SubmitUserReportAsync("report", "target", "name");
            replies[0](Bro("200", "")); replies[0](Bro("200", ""));
            Assert.That(scope.Sends, Is.EqualTo(1));
            Assert.That(replies.Count, Is.EqualTo(1));
            Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Indeterminate));
        }
        finally { scope.Close(); fixture.Manager.InvalidateGameDataRestore(); }
    }

    [Test]
    public void Inquiry_ConfirmedSuccess_AnnouncesOnceAndKeepsCooldown()
    {
        var scope = new InquiryScope();
        int successes = 0, successTransitions = 0;
        scope.Manager.StateChanged += () =>
        {
            if (scope.Manager.State == InquiryRequestState.Succeeded) successTransitions++;
        };
        scope.Open();
        scope.Manager.SubmitInquiryAsync("etc", "message", onSuccess: () => successes++);
        scope.Success[0](null); scope.Success[0](null);
        Assert.That(scope.Sends, Is.EqualTo(1));
        Assert.That(successes, Is.EqualTo(1));
        Assert.That(successTransitions, Is.EqualTo(1));
        Assert.That(scope.Status, Does.Contain("접수"));
        Assert.That(scope.Enabled, Is.False);
        scope.Time = 9; scope.Send(); Assert.That(scope.Sends, Is.EqualTo(1));
        scope.Time = 10; scope.Refresh(); Assert.That(scope.Enabled, Is.True);
        scope.Send(); Assert.That(scope.Sends, Is.EqualTo(2));
        scope.Close();
    }

    [Test]
    public void Inquiry_RejectionsAndConfirmedFailure_AllowRetry()
    {
        var scope = new InquiryScope();
        int rejected = 0;
        scope.Account = null;
        scope.Manager.SubmitInquiryAsync("etc", "message", onFail: () => rejected++);
        Assert.That(rejected, Is.EqualTo(1));
        Assert.That(scope.Sends, Is.Zero);
        scope.Account = "account-a";
        scope.Open();
        scope.Send(" ");
        Assert.That(scope.Sends, Is.Zero);
        Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Failed));
        Assert.That(scope.Enabled, Is.True);
        scope.Insert = (_, __, ___, fail) =>
        {
            LogAssert.Expect(LogType.Error, new Regex("\\[InquiryManager\\].*NotSave"));
            fail(BackendState.NotSave);
        };
        scope.Send(); Assert.That(scope.Sends, Is.EqualTo(1));
        Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Failed));
        Assert.That(scope.Enabled, Is.True);
        scope.Insert = null; scope.Send();
        LogAssert.Expect(LogType.Error, new Regex("\\[InquiryManager\\].*Failure"));
        scope.Failure[0](BackendState.Failure);
        scope.Send();
        Assert.That(scope.Sends, Is.EqualTo(3));
        Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Sending));
        scope.Close();
    }

    [Test]
    public void Inquiry_RealInsertRejectsBeforeSendAndRetriesConfirmedFailure()
    {
        var fixture = Create();
        var scope = new InquiryScope();
        var replies = new List<Action<BackendReturnObject>>();
        try
        {
            Assert.That(BackendManager.IsSaveEnabled, Is.True);
            Field(typeof(BackendManager), "_editorOrdinaryInsert").SetValue(fixture.Manager,
                new Action<string, Param, Action<BackendReturnObject>>((_, __, reply) => replies.Add(reply)));
            scope.Insert = (table, param, success, failure) =>
                fixture.Manager.InsertGameDataAsync(table, param, success, failure, false);
            Field(typeof(BackendManager), "_isLoaded").SetValue(fixture.Manager, false);
            scope.Open();
            LogAssert.Expect(LogType.Error, new Regex("\\[BackendManager\\].*"));
            LogAssert.Expect(LogType.Error, new Regex("\\[InquiryManager\\].*NotLogin"));
            scope.Send();
            Assert.That(replies.Count, Is.Zero);
            Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Failed));
            Assert.That(scope.Enabled, Is.True);
            Field(typeof(BackendManager), "_isLoaded").SetValue(fixture.Manager, true);
            scope.Send();
            Assert.That(replies.Count, Is.EqualTo(1));
            LogAssert.Expect(LogType.Error, new Regex("\\[BackendManager\\].*"));
            LogAssert.Expect(LogType.Error, new Regex("\\[InquiryManager\\].*Failure"));
            replies[0](Bro("400", ""));
            Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Failed));
            scope.Send();
            Assert.That(replies.Count, Is.EqualTo(2));
            Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Sending));
        }
        finally { scope.Close(); fixture.Manager.InvalidateGameDataRestore(); }
    }

    [Test]
    public void Inquiry_LateDuplicateResponses_CannotChangeNewRequest()
    {
        var scope = new InquiryScope();
        scope.Open(); scope.Send();
        LogAssert.Expect(LogType.Error, new Regex("\\[InquiryManager\\].*Failure"));
        scope.Failure[0](BackendState.Failure);
        scope.Send();
        scope.Success[0](null); scope.Failure[0](BackendState.Indeterminate);
        Assert.That(scope.Sends, Is.EqualTo(2));
        Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Sending));
        scope.Success[1](null); scope.Success[1](null);
        Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Succeeded));
        scope.Close();
    }

    [Test]
    public void Inquiry_DestroyedViewAndAccountChange_DoNotAffectReplacement()
    {
        var scope = new InquiryScope();
        int oldSuccess = 0;
        scope.Open();
        scope.Manager.SubmitInquiryAsync("etc", "message", onSuccess: () => oldSuccess++);
        scope.DestroyView();
        scope.Account = "account-b"; scope.Generation++;
        scope.NewView(); scope.Open(); scope.Send();
        scope.Input = "new draft";
        scope.Success[0](null);
        scope.Failure[0](BackendState.Failure);
        Assert.That(scope.Sends, Is.EqualTo(2));
        Assert.That(oldSuccess, Is.Zero);
        Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Sending));
        Assert.That(scope.Status, Does.Contain("문의 전송 중"));
        Assert.That(scope.Input, Is.EqualTo("new draft"));
        scope.Success[1](null);
        Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Succeeded));
        scope.Account = "account-a"; scope.Generation++;
        scope.Refresh();
        Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Indeterminate));
        Assert.That(scope.Status, Does.Contain("접수 여부 확인 필요").And.Contain("다시 보내지 마세요"));
        Assert.That(scope.Enabled, Is.False);
        scope.Send();
        Assert.That(scope.Sends, Is.EqualTo(2));
        scope.Close();
    }

    [Test]
    public void Inquiry_ThrowingSendingObserver_DoesNotBlockTransportOrOtherObservers()
    {
        var fixture = Create();
        var scope = new InquiryScope();
        var replies = new List<Action<BackendReturnObject>>();
        int observed = 0;
        var logs = new List<string>();
        Application.LogCallback capture = (message, _, type) =>
        {
            if (type == LogType.Warning && message.Contains("[InquiryManager] 상태 변경 알림")) logs.Add(message);
        };
        scope.Manager.StateChanged += () => throw new InvalidOperationException("private-test-input");
        scope.Manager.StateChanged += () => observed++;
        Application.logMessageReceived += capture;
        try
        {
            scope.CaptureSession = () => (Func<bool>)typeof(BackendManager)
                .GetMethod("CaptureWriteSession", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(fixture.Manager, null);
            Field(typeof(BackendManager), "_editorOrdinaryInsert").SetValue(fixture.Manager,
                new Action<string, Param, Action<BackendReturnObject>>((_, __, reply) => replies.Add(reply)));
            scope.Insert = (table, param, success, failure) =>
                fixture.Manager.InsertGameDataAsync(table, param, success, failure, false);
            LogAssert.Expect(LogType.Warning, new Regex("\\[InquiryManager\\].*InvalidOperationException"));
            scope.Manager.SubmitInquiryAsync("etc", "message");
            Assert.That(scope.Sends, Is.EqualTo(1));
            Assert.That(replies.Count, Is.EqualTo(1));
            Assert.That(SingleWriteWatchCount(fixture.Manager), Is.EqualTo(1));
            Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Sending));
            Assert.That(observed, Is.EqualTo(1));
            Assert.That(logs.Count, Is.EqualTo(1));
            Assert.That(logs[0], Does.Not.Contain("private-test-input"));
        }
        finally
        {
            Application.logMessageReceived -= capture;
            fixture.Manager.InvalidateGameDataRestore();
        }
    }

    [Test]
    public void Inquiry_ThrowingOutcomeObservers_KeepTerminalStateAndSingleCallback()
    {
        foreach (var state in new[] { InquiryRequestState.Succeeded, InquiryRequestState.Failed, InquiryRequestState.Indeterminate })
        {
            var scope = new InquiryScope();
            int callbacks = 0, observed = 0;
            scope.Manager.SubmitInquiryAsync("etc", "message", () => callbacks++, () => callbacks++, () => callbacks++);
            scope.Manager.StateChanged += () => throw new InvalidOperationException("private-test-input");
            scope.Manager.StateChanged += () => observed++;
            if (state == InquiryRequestState.Failed)
                LogAssert.Expect(LogType.Error, new Regex("\\[InquiryManager\\].*Failure"));
            LogAssert.Expect(LogType.Warning, new Regex("\\[InquiryManager\\].*InvalidOperationException"));
            if (state == InquiryRequestState.Succeeded) scope.Success[0](null);
            else scope.Failure[0](state == InquiryRequestState.Failed ? BackendState.Failure : BackendState.Indeterminate);
            scope.Success[0](null); scope.Failure[0](BackendState.Failure);
            Assert.That(scope.Sends, Is.EqualTo(1), state.ToString());
            Assert.That(scope.Manager.State, Is.EqualTo(state));
            Assert.That(callbacks, Is.EqualTo(1));
            Assert.That(observed, Is.EqualTo(1));
        }
    }

    [Test]
    public void Inquiry_OutcomeObserverChangingAccount_SuppressesStaleCompletion()
    {
        var scope = new InquiryScope();
        int callbacks = 0;
        scope.Manager.SubmitInquiryAsync("etc", "message", onSuccess: () => callbacks++);
        scope.Manager.StateChanged += () =>
        {
            scope.Account = "account-b";
            scope.Generation++;
        };
        scope.Success[0](null);
        Assert.That(scope.Sends, Is.EqualTo(1));
        Assert.That(callbacks, Is.Zero);
        Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Ready));
    }

    [Test]
    public void Inquiry_OutcomeObserverStartingNewValidation_SuppressesOldCompletion()
    {
        var scope = new InquiryScope();
        int callbacks = 0;
        scope.Manager.SubmitInquiryAsync("etc", "message", onSuccess: () => callbacks++);
        scope.Manager.StateChanged += () =>
        {
            if (scope.Manager.State != InquiryRequestState.Succeeded) return;
            scope.Time = 10;
            scope.Manager.SubmitInquiryAsync("etc", " ");
        };
        scope.Success[0](null);
        Assert.That(scope.Sends, Is.EqualTo(1));
        Assert.That(callbacks, Is.Zero);
        Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Failed));
    }

    [Test]
    public void Inquiry_BackendWatchInvalidation_AccountSwitchKeepsOldRequestIndeterminate()
    {
        var fixture = Create();
        var scope = new InquiryScope();
        var replies = new List<Action<BackendReturnObject>>();
        try
        {
            scope.CaptureSession = () => (Func<bool>)typeof(BackendManager)
                .GetMethod("CaptureWriteSession", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(fixture.Manager, null);
            Field(typeof(BackendManager), "_editorOrdinaryInsert").SetValue(fixture.Manager,
                new Action<string, Param, Action<BackendReturnObject>>((_, __, reply) => replies.Add(reply)));
            scope.Insert = (table, param, success, failure) =>
                fixture.Manager.InsertGameDataAsync(table, param, success, failure, false);
            scope.Open(); scope.Send();
            Assert.That(replies.Count, Is.EqualTo(1));
            Assert.That(SingleWriteWatchCount(fixture.Manager), Is.EqualTo(1));
            Authenticate(fixture, Unique("other-inquiry-account"));
            RestoreGameData(fixture, false);
            scope.Account = "account-b"; scope.Generation++;
            TickSingleWriteOwner(fixture.Manager);
            Assert.That(SingleWriteWatchCount(fixture.Manager), Is.Zero);
            scope.Refresh(); scope.Send();
            Assert.That(replies.Count, Is.EqualTo(2));
            replies[0](Bro("200", ""));
            Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Sending));
            Assert.That(scope.Status, Does.Contain("문의 전송 중"));
            scope.Account = "account-a"; scope.Generation++;
            scope.Refresh(); scope.Send();
            Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Indeterminate));
            Assert.That(scope.Status, Does.Contain("접수 여부 확인 필요").And.Contain("다시 보내지 마세요"));
            Assert.That(scope.Enabled, Is.False);
            Assert.That(replies.Count, Is.EqualTo(2));
            Assert.That(scope.Sends, Is.EqualTo(2));
        }
        finally { scope.Close(); fixture.Manager.InvalidateGameDataRestore(); }
    }

    [Test]
    public void Inquiry_BackendWatchInvalidation_SameAccountReauthenticationRemainsBlocked()
    {
        var fixture = Create();
        var scope = new InquiryScope();
        var replies = new List<Action<BackendReturnObject>>();
        try
        {
            scope.CaptureSession = () => (Func<bool>)typeof(BackendManager)
                .GetMethod("CaptureWriteSession", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(fixture.Manager, null);
            Field(typeof(BackendManager), "_editorOrdinaryInsert").SetValue(fixture.Manager,
                new Action<string, Param, Action<BackendReturnObject>>((_, __, reply) => replies.Add(reply)));
            scope.Insert = (table, param, success, failure) =>
                fixture.Manager.InsertGameDataAsync(table, param, success, failure, false);
            scope.Open(); scope.Send();
            string account = fixture.Account;
            Authenticate(fixture, account);
            RestoreGameData(fixture, false);
            scope.Generation++;
            TickSingleWriteOwner(fixture.Manager);
            Assert.That(SingleWriteWatchCount(fixture.Manager), Is.Zero);
            scope.Refresh(); scope.Send();
            replies[0](Bro("200", ""));
            Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Indeterminate));
            Assert.That(scope.Status, Does.Contain("접수 여부 확인 필요"));
            Assert.That(scope.Enabled, Is.False);
            Assert.That(replies.Count, Is.EqualTo(1));
            Assert.That(scope.Sends, Is.EqualTo(1));
        }
        finally { scope.Close(); fixture.Manager.InvalidateGameDataRestore(); }
    }

    [Test]
    public void Inquiry_BackendWriteSessionInvalidation_WithoutAccountChangeRemainsBlocked()
    {
        var fixture = Create();
        var scope = new InquiryScope();
        var replies = new List<Action<BackendReturnObject>>();
        try
        {
            scope.CaptureSession = () => (Func<bool>)typeof(BackendManager)
                .GetMethod("CaptureWriteSession", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(fixture.Manager, null);
            Field(typeof(BackendManager), "_editorOrdinaryInsert").SetValue(fixture.Manager,
                new Action<string, Param, Action<BackendReturnObject>>((_, __, reply) => replies.Add(reply)));
            scope.Insert = (table, param, success, failure) =>
                fixture.Manager.InsertGameDataAsync(table, param, success, failure, false);
            scope.Open(); scope.Send();
            fixture.Manager.InvalidateGameDataRestore();
            TickSingleWriteOwner(fixture.Manager);
            Assert.That(SingleWriteWatchCount(fixture.Manager), Is.Zero);
            scope.Refresh(); scope.Send();
            Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Indeterminate));
            Assert.That(scope.Status, Does.Contain("접수 여부 확인 필요"));
            Assert.That(scope.Enabled, Is.False);
            Assert.That(replies.Count, Is.EqualTo(1));
            Assert.That(scope.Sends, Is.EqualTo(1));
        }
        finally { scope.Close(); fixture.Manager.InvalidateGameDataRestore(); }
    }

    [Test]
    public void Inquiry_BackendSessionEndsDuringSendingNotice_DoesNotStartTransport()
    {
        var fixture = Create();
        var scope = new InquiryScope();
        var replies = new List<Action<BackendReturnObject>>();
        try
        {
            scope.CaptureSession = () => (Func<bool>)typeof(BackendManager)
                .GetMethod("CaptureWriteSession", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(fixture.Manager, null);
            Field(typeof(BackendManager), "_editorOrdinaryInsert").SetValue(fixture.Manager,
                new Action<string, Param, Action<BackendReturnObject>>((_, __, reply) => replies.Add(reply)));
            scope.Insert = (table, param, success, failure) =>
                fixture.Manager.InsertGameDataAsync(table, param, success, failure, false);
            scope.Open();
            scope.Manager.StateChanged += () =>
            {
                if (scope.Manager.State == InquiryRequestState.Sending) fixture.Manager.InvalidateGameDataRestore();
            };
            scope.Send();
            Assert.That(scope.Sends, Is.Zero);
            Assert.That(replies.Count, Is.Zero);
            Assert.That(SingleWriteWatchCount(fixture.Manager), Is.Zero);
            Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Failed));
            Assert.That(scope.Enabled, Is.True);
        }
        finally { scope.Close(); fixture.Manager.InvalidateGameDataRestore(); }
    }

    [Test]
    public void Inquiry_AccountChangeBeforeSend_DoesNotLeaveFalsePending()
    {
        var scope = new InquiryScope();
        Action change = () =>
        {
            if (scope.Account == "account-a" && scope.Manager.State == InquiryRequestState.Sending)
            {
                scope.Account = "account-b";
                scope.Generation++;
            }
        };
        scope.Manager.StateChanged += change;
        scope.Open(); scope.Send();
        Assert.That(scope.Sends, Is.Zero);
        scope.Manager.StateChanged -= change;
        scope.Account = "account-a"; scope.Generation++;
        scope.Refresh();
        Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Failed));
        Assert.That(scope.Enabled, Is.True);
        scope.Send();
        Assert.That(scope.Sends, Is.EqualTo(1));
        scope.Close();
    }

    [Test]
    public void Inquiry_DestroyedViewThenSuccess_IsVisibleOnReentryWithoutDuplicateNotice()
    {
        var scope = new InquiryScope();
        int successes = 0;
        scope.Open();
        scope.Manager.SubmitInquiryAsync("etc", "message", onSuccess: () => successes++);
        scope.DestroyView();
        scope.Success[0](null); scope.Success[0](null);
        scope.NewView(); scope.Open();
        Assert.That(scope.Sends, Is.EqualTo(1));
        Assert.That(successes, Is.EqualTo(1));
        Assert.That(scope.Status, Does.Contain("접수"));
        Assert.That(scope.Enabled, Is.False);
        scope.Close();
    }

    [Test]
    public void Inquiry_IndeterminateCallback_DoesNotReopenEitherApi()
    {
        var scope = new InquiryScope();
        int indeterminate = 0;
        scope.Manager.SubmitUserReportAsync("message", "target", "name",
            onIndeterminate: () => indeterminate++);
        scope.Failure[0](BackendState.Indeterminate);
        scope.Failure[0](BackendState.Indeterminate);
        scope.Time = 100;
        scope.Manager.SubmitInquiryAsync("etc", "message");
        scope.Manager.SubmitUserReportAsync("message", "target", "name");
        Assert.That(scope.Sends, Is.EqualTo(1));
        Assert.That(indeterminate, Is.EqualTo(1));
        Assert.That(scope.Manager.State, Is.EqualTo(InquiryRequestState.Indeterminate));
    }

    [Test]
    public void Inquiry_RepeatedViewEntry_DoesNotAccumulateListeners()
    {
        var scope = new InquiryScope();
        for (int i = 0; i < 5; i++) { scope.Open(); scope.Open(); scope.Close(); }
        scope.Open();
        var observers = (Action)Field(typeof(InquiryManager), "StateChanged").GetValue(scope.Manager);
        Assert.That(observers.GetInvocationList().Length, Is.EqualTo(1));
        scope.Send(); scope.Close();
        Assert.That(Field(typeof(InquiryManager), "StateChanged").GetValue(scope.Manager), Is.Null);
        Assert.That(scope.Sends, Is.EqualTo(1));
    }

    [Test]
    public void Inquiry_PrefabHasInspectorAssignedStatusLabel()
    {
        string path = AssetDatabase.GUIDToAssetPath("8ecf5fef270b63346a38d693a6ff3b53");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        Assert.That(prefab, Is.Not.Null);
        var view = prefab.GetComponent<UIUserReport>();
        Assert.That(view, Is.Not.Null);
        var serialized = new SerializedObject(view);
        var label = serialized.FindProperty("_statusText").objectReferenceValue as TextMeshProUGUI;
        Assert.That(label, Is.Not.Null);
        Assert.That(label.transform.IsChildOf(prefab.transform), Is.True);
        Assert.That(label.font, Is.Not.Null);
        Assert.That(label.raycastTarget, Is.False);
        Assert.That(label.rectTransform.rect.width, Is.GreaterThan(0));
    }

    private sealed class InquiryScope
    {
        internal readonly InquiryManager Manager;
        internal UIUserReport View;
        internal string Account = "account-a", Status, Input;
        internal long Generation = 1;
        internal float Time;
        internal bool Enabled;
        internal int Sends;
        internal readonly List<Action<BackendReturnObject>> Success = new List<Action<BackendReturnObject>>();
        internal readonly List<Action<BackendState>> Failure = new List<Action<BackendState>>();
        internal Action<string, Param, Action<BackendReturnObject>, Action<BackendState>> Insert;
        internal Func<Func<bool>> CaptureSession;

        internal InquiryScope()
        {
            Manager = (InquiryManager)FormatterServices.GetUninitializedObject(typeof(InquiryManager));
            var requests = Field(typeof(InquiryManager), "_requests");
            requests.SetValue(Manager, Activator.CreateInstance(requests.FieldType));
            Field(typeof(InquiryManager), "_editorAccount").SetValue(Manager, new Func<string>(() => Account));
            Field(typeof(InquiryManager), "_editorAuthenticationGeneration").SetValue(Manager, new Func<long>(() => Generation));
            Field(typeof(InquiryManager), "_editorClock").SetValue(Manager, new Func<float>(() => Time));
            Field(typeof(InquiryManager), "_editorCaptureWriteSession").SetValue(Manager,
                new Func<Func<bool>>(() => CaptureSession?.Invoke()));
            Field(typeof(InquiryManager), "_editorInsert").SetValue(Manager,
                new Action<string, Param, Action<BackendReturnObject>, Action<BackendState>>((table, param, success, failure) =>
                {
                    Sends++;
                    if (Insert != null) Insert(table, param, success, failure);
                    else { Success.Add(success); Failure.Add(failure); }
                }));
            NewView();
        }

        internal void NewView()
        {
            View = (UIUserReport)FormatterServices.GetUninitializedObject(typeof(UIUserReport));
            Field(typeof(UIUserReport), "_editorRender").SetValue(View,
                new Action<bool, string>((enabled, status) => { Enabled = enabled; Status = status; }));
            Field(typeof(UIUserReport), "_editorReadInput").SetValue(View,
                new Func<Tuple<string, string>>(() => Tuple.Create("etc", Input)));
        }
        internal void Open() => Invoke("StartObserving", Manager);
        internal void Close() => Invoke("StopObserving");
        internal void DestroyView() => Invoke("OnDestroy");
        internal void Refresh() => Invoke("RefreshStatus");
        internal void Send(string message = "message")
        {
            Input = message;
            Invoke("OnSendButtonClicked");
        }
        private void Invoke(string method, params object[] args)
            => typeof(UIUserReport).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(View, args);
    }
}
#endif
