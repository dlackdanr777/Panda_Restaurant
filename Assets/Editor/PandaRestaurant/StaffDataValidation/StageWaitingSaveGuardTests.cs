#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BackEnd;
using Muks.BackEnd;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using static CustomerTableUseRegressionTests;

public class StageWaitingSaveGuardTests
{
    [TestCase(false)] [TestCase(true)]
    public void ActiveAndUnvisitedStage_SaveSuccessAndReload_PreserveNewOrLegacyOriginal(bool legacy)
    {
        using (var f = new MemorySession())
        {
            var original = legacy ? (JToken)new JArray("A", "A", "B") : new JValue("{\"version\":1,\"teams\":[[\"A\"],[\"B\",\"A\"]]}");
            f.SetQueue(EStage.Stage2, original, legacy); f.LoadAll();
            Assert.That(f.Stages[1].WaitingParties.NeedsValidation, Is.True);
            Assert.That(f.Stages[1].WaitingParties.IsProtected, Is.False);
            int people = Resources.FindObjectsOfTypeAll<NormalCustomer>().Length;
            Set(f.Stages[0], "_tip", 43); Set(f.Stages[1], "_score", 81);
            UserInfo.SetWaitingParties(EStage.Stage1, new[] { new[] { "A", "B" } });
            var active = UserInfo.SaveStageDataAsync(EStage.Stage1);
            var inactive = UserInfo.SaveStageDataAsync(EStage.Stage2);
            Assert.That(active.Status, Is.EqualTo(StageSaveStatus.Pending));
            Assert.That(inactive.WaitingQueuePreserved, Is.True);
            f.Ack(1); f.Ack(0); // Independent Stage replies may arrive in reverse order.
            Assert.That(active.Status, Is.EqualTo(StageSaveStatus.Succeeded));
            Assert.That(inactive.Status, Is.EqualTo(StageSaveStatus.Succeeded));
            Assert.That(JToken.DeepEquals(f.Queue(EStage.Stage2, legacy), original), Is.True);
            Assert.That(legacy ? f.Rows[EStage.Stage2][WaitingPartySaveData.FieldName] == null : true, Is.True);
            var a = f.Reload(EStage.Stage1); var b = f.Reload(EStage.Stage2);
            Assert.That(a.Tip, Is.EqualTo(43)); Assert.That(a.WaitingParties.Teams.Single(), Is.EqualTo(new[] { "A", "B" }));
            Assert.That(b.Score, Is.EqualTo(81)); Assert.That(b.WaitingParties.Teams.SelectMany(t => t), Is.EqualTo(new[] { "A", legacy ? "A" : "B", legacy ? "B" : "A" }));
            Assert.That(Resources.FindObjectsOfTypeAll<NormalCustomer>().Length, Is.EqualTo(people));
            Assert.That(Backend.IsInitialized || Backend.IsLogin, Is.False);
        }
    }

    [Test]
    public void NewEmpty_IsAuthoritativeAfterActualWriteAckAndSdkReload()
    {
        using (var f = new MemorySession())
        {
            f.Rows[EStage.Stage2]["WaitingCustomerIdList"] = new JArray("OLD", "OLD"); f.LoadAll();
            Set(f.Stages[1], "_tip", 71); var request = UserInfo.SaveStageData(EStage.Stage2);
            Assert.That(request.Status, Is.EqualTo(StageSaveStatus.Succeeded));
            var loaded = f.Reload(EStage.Stage2); Assert.That(loaded.Tip, Is.EqualTo(71));
            Assert.That(loaded.WaitingParties.Teams, Is.Empty); Assert.That(loaded.WaitingParties.IsLegacy, Is.False);
        }
    }

    [TestCase("malformed")] [TestCase("future")] [TestCase("object")] [TestCase("array")]
    [TestCase("unknown")] [TestCase("limit")] [TestCase("members")]
    public void ProtectedQueue_SameStageCurrentFieldsAndUntouchedFieldsSurviveAckAndReload(string kind)
    {
        using (var f = new MemorySession())
        {
            JToken original = kind == "malformed" ? (JToken)new JValue("{broken") : kind == "future" ? new JValue(" { \"version\":9, \"teams\":[], \"future\":{\"x\":[1,2]} } ")
                : kind == "object" ? (JToken)new JObject { ["opaque"] = new JArray(1, 2) } : kind == "array" ? new JArray("opaque", 3)
                : new JValue(new JObject { ["version"] = 1, ["teams"] = kind == "unknown" ? new JArray(new JArray("UNKNOWN"))
                    : kind == "members" ? new JArray(new JArray("A", "B", "C")) : new JArray(Enumerable.Range(0, 31).Select(_ => new JArray("A"))) }.ToString(Formatting.None));
            f.SetQueue(EStage.Stage2, original); f.LoadAll();
            var stage = f.Stages[1];
            if (kind == "unknown" || kind == "limit")
            {
                Assert.That(stage.WaitingParties.ValidateForRestore(30, id => id == "A" || id == "B", out string reason), Is.False);
                stage.ProtectWaitingParties(reason);
            }
            Assert.That(stage.WaitingParties.IsProtected, Is.True);
            Assert.That(stage.Tip, Is.EqualTo(17)); Assert.That(stage.Score, Is.EqualTo(23));
            Set(stage, "_tip", 26);
            Get<SaveTableData[,]>(stage, "_saveTableDatas")[0, 0].SetNeedCleaning(false);
            Get<CoinAreaData[,]>(stage, "_coinAreaDatas")[0, 0].SetMoney(67);
            var waiting = stage.WaitingParties;
            var request = UserInfo.SaveStageDataAsync(EStage.Stage2);
            Assert.That(request.Status, Is.EqualTo(StageSaveStatus.Pending));
            Assert.That(JObject.Parse(f.Writes.Single().Json).ContainsKey(WaitingPartySaveData.FieldName), Is.False);
            Assert.That(JObject.Parse(f.Writes.Single().Json).ContainsKey("WaitingCustomerIdList"), Is.False);
            f.Ack(0); Assert.That(request.Status, Is.EqualTo(StageSaveStatus.Succeeded));
            Assert.That(stage.WaitingParties, Is.SameAs(waiting), "ACK cannot validate or replace the protected queue");
            Assert.That(JToken.DeepEquals(f.Queue(EStage.Stage2), original), Is.True);
            var loaded = f.Reload(EStage.Stage2);
            Assert.That(loaded.Tip, Is.EqualTo(26)); Assert.That(loaded.Score, Is.EqualTo(23));
            Assert.That(loaded.SaveData().SaveTableDataList[0][0].NeedCleaning, Is.False);
            Assert.That(loaded.SaveData().CoinAreaDataList[0][0].Money, Is.EqualTo(67));
            Assert.That(loaded.WaitingParties.Teams.Count, Is.EqualTo(waiting.Teams.Count));
        }
    }

    [Test]
    public void CatalogNotReady_IsPendingNotUnknown_AndOtherFieldsCanSaveWithoutCustomers()
    {
        using (var f = new MemorySession())
        {
            f.SetQueue(EStage.Stage3, new JValue("{\"version\":1,\"teams\":[[\"NOT_YET_LOADED\"]]}")); f.LoadAll();
            var waiting = f.Stages[2].WaitingParties;
            Assert.That(waiting.ValidateForRestore(null, null, out string reason), Is.False);
            Assert.That(reason, Is.EqualTo("WaitingValidationNotReady")); Assert.That(waiting.IsProtected, Is.False);
            Set(f.Stages[2], "_score", 99);
            Assert.That(UserInfo.SaveStageData(EStage.Stage3).Status, Is.EqualTo(StageSaveStatus.Succeeded));
            Assert.That(f.Reload(EStage.Stage3).Score, Is.EqualTo(99));
            Assert.That(waiting.NeedsValidation, Is.True);
        }
    }

    [TestCase("missing")] [TestCase("multiple")] [TestCase("wrongOwner")] [TestCase("replaced")]
    public void MissingOrChangedOriginalRow_HoldsUpdateAndNeverInserts(string mode)
    {
        using (var f = new MemorySession())
        {
            f.SetQueue(EStage.Stage2, new JValue("{broken")); f.LoadAll(); f.ReadMode = mode;
            var request = UserInfo.SaveStageData(EStage.Stage2);
            Assert.That(request.Status, Is.EqualTo(StageSaveStatus.Held)); Assert.That(f.Writes, Is.Empty);
            Assert.That(request.Reason, Does.Contain("existing Stage row"));
        }
    }

    [Test]
    public void SameStageOverlaps_AreSerialized_AndOldDuplicateAckCannotClearNewChanges()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); Set(f.Stages[0], "_tip", 31); var a = UserInfo.SaveStageDataAsync(EStage.Stage1);
            Set(f.Stages[0], "_tip", 42); var b = UserInfo.SaveStageDataAsync(EStage.Stage1);
            Assert.That(f.Writes.Count, Is.EqualTo(1)); f.Ack(0);
            Assert.That(f.Writes.Count, Is.EqualTo(2)); Assert.That((int)JObject.Parse(f.Writes[1].Json)["Tip"], Is.EqualTo(42));
            Set(f.Stages[0], "_tip", 53); f.Ack(1); f.Writes[0].Reply(Response("204", ""));
            Assert.That(f.Stages[0].Tip, Is.EqualTo(53)); Assert.That(a.Status, Is.EqualTo(StageSaveStatus.Succeeded));
            Assert.That(b.Status, Is.EqualTo(StageSaveStatus.Succeeded)); Assert.That(f.Reload(EStage.Stage1).Tip, Is.EqualTo(42));
            UserInfo.SaveStageData(EStage.Stage1); Assert.That(f.Reload(EStage.Stage1).Tip, Is.EqualTo(53));
        }
    }

    [Test]
    public void FailureAndRetry_UsesLatestNormalChangesAndKeepsOpaqueQueue()
    {
        using (var f = new MemorySession())
        {
            var original = new JValue("{\"version\":99,\"unknown\":[1,2]}"); f.SetQueue(EStage.Stage2, original); f.LoadAll();
            f.RejectNextWrite = true;
            Set(f.Stages[1], "_tip", 31); var request = UserInfo.SaveStageDataAsync(EStage.Stage2);
            Assert.That(request.Status, Is.EqualTo(StageSaveStatus.Failed));
            Assert.That((int)f.Rows[EStage.Stage2]["Tip"], Is.EqualTo(17));
            Set(f.Stages[1], "_tip", 64); var retry = request.Retry(); f.Ack(0);
            Assert.That(retry.Status, Is.EqualTo(StageSaveStatus.Succeeded)); Assert.That(f.Reload(EStage.Stage2).Tip, Is.EqualTo(64));
            Assert.That(JToken.DeepEquals(f.Queue(EStage.Stage2), original), Is.True);
        }
    }

    [TestCase("408")] [TestCase("500")] [TestCase("ConnectionError")] [TestCase("HttpRequestException")] [TestCase("null")]
    public void UnknownWrite_BlocksRetryAndLaterSave_EvenIfServerAlreadyApplied(string failure)
    {
        using (var f = new MemorySession())
        {
            var original = new JValue("{broken"); f.SetQueue(EStage.Stage2, original); f.LoadAll();
            Set(f.Stages[1], "_tip", 31);
            var states = new List<StageSaveStatus>();
            var first = UserInfo.SaveStageDataAsync(EStage.Stage2, completed: r => states.Add(r.Status));
            f.ApplyWrite(0);
            BackendReturnObject error = failure == "null" ? null : Response(failure.EndsWith("Error") || failure == "HttpRequestException" ? "400" : failure, "");
            if (failure == "ConnectionError" || failure == "HttpRequestException")
            {
                typeof(BackendReturnObject).GetProperty("ErrorCode", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).SetValue(error, failure);
                Assert.That(error.IsClientRequestFailError(), Is.True);
            }
            f.Writes[0].Reply(error);
            f.Writes[0].Reply(error);
            Assert.That(first.Status, Is.EqualTo(StageSaveStatus.Indeterminate));
            Assert.That(states, Is.EqualTo(new[] { StageSaveStatus.Indeterminate }));
            Assert.That(f.Reload(EStage.Stage2).Tip, Is.EqualTo(31));
            Assert.That(first.Retry().Status, Is.EqualTo(StageSaveStatus.Held));
            Set(f.Stages[1], "_tip", 64);
            var second = UserInfo.SaveStageDataAsync(EStage.Stage2);
            Assert.That(second.Status, Is.EqualTo(StageSaveStatus.Pending));
            Assert.That(f.Writes.Count, Is.EqualTo(1));
            f.Writes[0].Reply(Response("204", ""));
            Assert.That(states, Is.EqualTo(new[] { StageSaveStatus.Indeterminate, StageSaveStatus.Succeeded }));
            Assert.That(f.Writes.Count, Is.EqualTo(2));
            f.Writes[0].Reply(Response("204", ""));
            f.Writes[0].Reply(Response("500", ""));
            Assert.That(f.Writes.Count, Is.EqualTo(2));
            f.Ack(1);
            Assert.That(second.Status, Is.EqualTo(StageSaveStatus.Succeeded));
            Assert.That(f.Reload(EStage.Stage2).Tip, Is.EqualTo(64));
            Assert.That(JToken.DeepEquals(f.Queue(EStage.Stage2), original), Is.True);
        }
    }

    [Test]
    public void UnknownNotification_ReentrantOriginalSuccessAndSave_StartsNextOnlyAfterNotification()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll();
            StageSaveRequest second = null;
            bool insideNotification = false;
            var first = UserInfo.SaveStageDataAsync(EStage.Stage1, completed: r =>
            {
                if (r.Status != StageSaveStatus.Indeterminate) return;
                insideNotification = true;
                second = UserInfo.SaveStageDataAsync(EStage.Stage1);
                f.Writes[0].Reply(Response("204", ""));
                Assert.That(f.Writes.Count, Is.EqualTo(1));
                insideNotification = false;
            });
            f.Writes[0].Reply(Response("408", ""));
            Assert.That(insideNotification, Is.False);
            Assert.That(first.Status, Is.EqualTo(StageSaveStatus.Succeeded));
            Assert.That(f.Writes.Count, Is.EqualTo(2));
            f.Ack(1);
            Assert.That(second.Status, Is.EqualTo(StageSaveStatus.Succeeded));
        }
    }

    [Test]
    public void UnknownOldAccountResponse_DoesNotNotifyNewSession_ButReleasesSameRowOnOriginalSuccess()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); int notifications = 0;
            var old = UserInfo.SaveStageDataAsync(EStage.Stage1, completed: _ => notifications++);
            f.Writes[0].Reply(Response("408", ""));
            Assert.That(notifications, Is.EqualTo(1));
            f.Authenticate("B"); f.LoadAll();
            f.Writes[0].Reply(Response("500", ""));
            Assert.That(notifications, Is.EqualTo(1));
            f.Authenticate("A"); f.LoadAll(); Set(f.Stages[0], "_tip", 89);
            var current = UserInfo.SaveStageDataAsync(EStage.Stage1);
            Assert.That(f.Writes.Count, Is.EqualTo(1));
            f.Writes[0].Reply(Response("204", ""));
            Assert.That(old.Status, Is.EqualTo(StageSaveStatus.Superseded));
            Assert.That(notifications, Is.EqualTo(1));
            Assert.That(f.Writes.Count, Is.EqualTo(2));
            f.Ack(1);
            Assert.That(current.Status, Is.EqualTo(StageSaveStatus.Succeeded));
            Assert.That(f.Reload(EStage.Stage1).Tip, Is.EqualTo(89));
        }
    }

    [Test]
    public void MissingRead_TimesOutWithoutResetByQueuedSave_AndLateReadCannotWrite()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); f.DelayReads = true; int notifications = 0;
            var first = UserInfo.SaveStageDataAsync(EStage.Stage2, completed: _ => notifications++);
            var lateRead = f.Reads.Last();
            f.Advance(29, 29);
            var second = UserInfo.SaveStageDataAsync(EStage.Stage2);
            f.DelayReads = false;
            Assert.That(first.Status, Is.EqualTo(StageSaveStatus.Pending));
            f.Advance(1, 1);
            Assert.That(first.Status, Is.EqualTo(StageSaveStatus.Failed));
            Assert.That(first.Reason, Does.Contain("read timed out"));
            Assert.That(notifications, Is.EqualTo(1));
            Assert.That(f.Writes.Count, Is.EqualTo(1));
            lateRead(); lateRead(); f.Advance(30, 30);
            Assert.That(notifications, Is.EqualTo(1));
            // The second request has its own write deadline.
            Assert.That(second.Status, Is.EqualTo(StageSaveStatus.Indeterminate));
            Assert.That(f.Writes.Count, Is.EqualTo(1));
            f.Ack(0);
            Assert.That(second.Status, Is.EqualTo(StageSaveStatus.Succeeded));
        }
    }

    [Test]
    public void MissingWrite_BackgroundDeadlineHoldsRow_UntilOriginalSuccess()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); var states = new List<StageSaveStatus>();
            var first = UserInfo.SaveStageDataAsync(EStage.Stage1, completed: r => states.Add(r.Status));
            f.Advance(0, 29);
            var second = UserInfo.SaveStageDataAsync(EStage.Stage1);
            f.Advance(0, 1);
            Assert.That(first.Status, Is.EqualTo(StageSaveStatus.Indeterminate));
            Assert.That(states, Is.EqualTo(new[] { StageSaveStatus.Indeterminate }));
            Assert.That(first.Retry().Status, Is.EqualTo(StageSaveStatus.Held));
            Assert.That(second.Status, Is.EqualTo(StageSaveStatus.Pending));
            Assert.That(f.Writes.Count, Is.EqualTo(1));
            f.Advance(30, 30); f.Writes[0].Reply(Response("500", ""));
            Assert.That(states, Is.EqualTo(new[] { StageSaveStatus.Indeterminate }));
            Assert.That(f.Writes.Count, Is.EqualTo(1));
            f.Ack(0); f.Writes[0].Reply(Response("204", ""));
            Assert.That(states, Is.EqualTo(new[] { StageSaveStatus.Indeterminate, StageSaveStatus.Succeeded }));
            Assert.That(f.Writes.Count, Is.EqualTo(2));
            f.Ack(1);
            Assert.That(second.Status, Is.EqualTo(StageSaveStatus.Succeeded));
        }
    }

    [Test]
    public void ExpiredReadCallbackBeforePoll_CannotStartWrite()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); f.DelayReads = true;
            var first = UserInfo.SaveStageDataAsync(EStage.Stage2);
            var lateRead = f.Reads.Last();
            f.Monotonic = 30; f.Wall = 30;
            lateRead();
            Assert.That(first.Status, Is.EqualTo(StageSaveStatus.Failed));
            Assert.That(f.Writes, Is.Empty);
        }
    }

    [Test]
    public void ExpiredWriteCallbackBeforePoll_NotifiesUnknownBeforeSuccess()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); var states = new List<StageSaveStatus>();
            var first = UserInfo.SaveStageDataAsync(EStage.Stage1, completed: r => states.Add(r.Status));
            var second = UserInfo.SaveStageDataAsync(EStage.Stage1);
            f.Monotonic = 30; f.Wall = 30;
            f.Ack(0);
            Assert.That(states, Is.EqualTo(new[] { StageSaveStatus.Indeterminate, StageSaveStatus.Succeeded }));
            Assert.That(first.Status, Is.EqualTo(StageSaveStatus.Succeeded));
            Assert.That(f.Writes.Count, Is.EqualTo(2));
            f.Ack(1);
            Assert.That(second.Status, Is.EqualTo(StageSaveStatus.Succeeded));
        }
    }

    [Test]
    public void WriteTimeoutNotification_ReentrantSuccessAndSave_DoesNotStartNextTwice()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); var states = new List<StageSaveStatus>();
            StageSaveRequest second = null;
            var first = UserInfo.SaveStageDataAsync(EStage.Stage1, completed: r =>
            {
                states.Add(r.Status);
                if (r.Status != StageSaveStatus.Indeterminate) return;
                second = UserInfo.SaveStageDataAsync(EStage.Stage1);
                f.Writes[0].Reply(Response("204", ""));
                Assert.That(f.Writes.Count, Is.EqualTo(1));
            });
            f.Advance(30, 30);
            Assert.That(states, Is.EqualTo(new[] { StageSaveStatus.Indeterminate, StageSaveStatus.Succeeded }));
            Assert.That(first.Status, Is.EqualTo(StageSaveStatus.Succeeded));
            Assert.That(f.Writes.Count, Is.EqualTo(2));
            f.Ack(1);
            Assert.That(second.Status, Is.EqualTo(StageSaveStatus.Succeeded));
        }
    }

    [Test]
    public void MissingCallbacks_AfterAccountChange_DoNotNotifyOrWriteIntoNewSession()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); int oldNotifications = 0;
            var oldWrite = UserInfo.SaveStageDataAsync(EStage.Stage1, completed: _ => oldNotifications++);
            f.DelayReads = true;
            var oldRead = UserInfo.SaveStageDataAsync(EStage.Stage2, completed: _ => oldNotifications++);
            var lateRead = f.Reads.Last();
            f.Authenticate("B"); f.DelayReads = false; f.LoadAll();
            Set(f.Stages[0], "_tip", 89);
            var current = UserInfo.SaveStageDataAsync(EStage.Stage1);
            f.Advance(30, 30);
            Assert.That(oldNotifications, Is.Zero);
            Assert.That(oldWrite.Status, Is.EqualTo(StageSaveStatus.Superseded));
            Assert.That(oldRead.Status, Is.EqualTo(StageSaveStatus.Superseded));
            Assert.That(current.Status, Is.EqualTo(StageSaveStatus.Indeterminate));
            lateRead(); f.Writes[0].Reply(Response("204", ""));
            Assert.That(oldNotifications, Is.Zero);
            Assert.That(f.Stages[0].Tip, Is.EqualTo(89));
            Assert.That(f.Writes.Count, Is.EqualTo(2));
            f.Ack(1);
            Assert.That(current.Status, Is.EqualTo(StageSaveStatus.Succeeded));
        }
    }

    [Test]
    public void DestroyedOwner_WriteTimeoutKeepsGateAndSuppressesOldNotifications()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); int notifications = 0;
            var old = UserInfo.SaveStageDataAsync(EStage.Stage1, completed: _ => notifications++);
            f.Owner.DestroyEditorOfflineOwner();
            f.Advance(30, 30);
            Assert.That(old.Status, Is.EqualTo(StageSaveStatus.Superseded));
            Assert.That(f.Owner.EditorHasPendingStageSaves, Is.True);
            Assert.That(notifications, Is.Zero);
            f.Writes[0].Reply(Response("204", ""));
            Assert.That(f.Owner.EditorHasPendingStageSaves, Is.False);
            Assert.That(notifications, Is.Zero);
        }
    }

    [Test]
    public void ReplacementOwner_PollsOldWriteWithoutReleasingItsSharedGate()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); int notifications = 0;
            var old = UserInfo.SaveStageDataAsync(EStage.Stage1, completed: _ => notifications++);
            var replacement = BackendManager.CreateEditorOfflineOwner(f, f, UserInfo.StaffPurchaseWallet,
                _ => throw new Exception("No draws"), _ => { });
            try
            {
                replacement.SetEditorStageSaveClocks(() => f.Monotonic, () => f.Wall);
                var field = typeof(BackendManager).GetField("_offlineStageSaveQueues", BindingFlags.Instance | BindingFlags.NonPublic);
                var oldQueues = (System.Collections.IDictionary)field.GetValue(f.Owner);
                var newQueues = (System.Collections.IDictionary)field.GetValue(replacement);
                foreach (System.Collections.DictionaryEntry entry in oldQueues) newQueues.Add(entry.Key, entry.Value);
                f.Owner.DestroyEditorOfflineOwner();
                Static(typeof(BackendManager), "_instance").SetValue(null, replacement);
                f.Authenticate("A", replacement); replacement.LoadAllStageData(false);
                var current = UserInfo.SaveStageDataAsync(EStage.Stage1);
                f.Monotonic = 30; f.Wall = 30; replacement.PollEditorStageSaveTimeouts();
                Assert.That(old.Status, Is.EqualTo(StageSaveStatus.Superseded));
                Assert.That(current.Status, Is.EqualTo(StageSaveStatus.Pending));
                Assert.That(notifications, Is.Zero);
                Assert.That(f.Writes.Count, Is.EqualTo(1));
                f.Writes[0].Reply(Response("204", ""));
                Assert.That(notifications, Is.Zero);
                Assert.That(f.Writes.Count, Is.EqualTo(2));
                f.Ack(1);
                Assert.That(current.Status, Is.EqualTo(StageSaveStatus.Succeeded));
            }
            finally { replacement.DestroyEditorOfflineOwner(); }
        }
    }

    [Test]
    public void AccountChange_LateGetAndAckAndRetryCannotUseAnotherAccountsStage()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); var sent = UserInfo.SaveStageDataAsync(EStage.Stage1);
            f.DelayReads = true; var read = UserInfo.SaveStageDataAsync(EStage.Stage2); var oldRead = f.Reads.Last();
            f.Authenticate("B"); f.DelayReads = false; f.LoadAll(); Set(f.Stages[1], "_tip", 88);
            oldRead(); f.Writes[0].Reply(Response("204", ""));
            Assert.That(sent.Status, Is.EqualTo(StageSaveStatus.Superseded)); Assert.That(read.Status, Is.EqualTo(StageSaveStatus.Superseded));
            Assert.That(sent.Retry().Status, Is.EqualTo(StageSaveStatus.Held));
            Assert.That(f.Writes.Count, Is.EqualTo(1)); Assert.That(f.Stages[1].Tip, Is.EqualTo(88));
        }
    }

    [Test]
    public void ReverseLoadRoundAndLocalChangeWhileLoading_CannotOverwriteLatestRuntime()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); f.DelayReads = true; f.Owner.LoadStageData(EStage.Stage2, true); var older = f.Reads.Last();
            f.Rows[EStage.Stage2]["Tip"] = 91; f.Owner.LoadStageData(EStage.Stage2, true); f.Reads.Last()(); older();
            Assert.That(f.Stages[1].Tip, Is.EqualTo(91));
            f.Owner.LoadStageData(EStage.Stage2, true); var beforeMutation = f.Reads.Last(); Set(f.Stages[1], "_tip", 106); beforeMutation();
            Assert.That(f.Stages[1].Tip, Is.EqualTo(106));
        }
    }

    [Test]
    public void LaterProductionRestoreAndGuide_SaveNewQueueInsteadOfOldOriginal()
    {
        using (var flow = new Flow())
        {
            ObjectPoolManager.Instance.DespawnNormalCustomer(flow.Customer);
            using (var f = new MemorySession(GetStaticStages()))
            {
                f.SetQueue(EStage.Stage1, new JValue("{\"version\":1,\"teams\":[[\"" + flow.Data.Id + "\",\"" + flow.Data.Id + "\"]]}"));
                f.LoadAll(); Invoke(flow.Controller, "LoadWaitingCustomers");
                Assert.That(flow.Controller.Count, Is.EqualTo(1));
                Assert.That(flow.Manager.OnCustomerGuideEvent(ERestaurantFloorType.Floor1), Is.True);
                Assert.That(flow.Controller.TrySpawnWaitingParty(new[] { flow.Data.Id }, out _), Is.True);
                Assert.That(UserInfo.SaveStageData(EStage.Stage1).Status, Is.EqualTo(StageSaveStatus.Succeeded));
                var loaded = f.Reload(EStage.Stage1); Assert.That(loaded.WaitingParties.Teams.Single().Count, Is.EqualTo(1));
                Assert.That(loaded.WaitingParties.Teams.Single().Single(), Is.EqualTo(flow.Data.Id));
            }
        }
    }

    [Test]
    public void NaturalMixedQueue_ActualSaveAckAndSdkReload_RestoresOrderWithoutReroll()
    {
        using(var s=new Flow())
        {
            ObjectPoolManager.Instance.DespawnNormalCustomer(s.Customer);
            using(var f=new MemorySession(GetStaticStages()))
            {
                try
                {
                    f.LoadAll(); Assert.That(s.Controller.Count,Is.Zero);
                    var config=CustomerNaturalPartyTests.Setup(s);
                    var records=(Dictionary<string,SaveCustomerData>)Static(typeof(UserInfo),"_enabledCustomerDic").GetValue(null);
                    var b=s.Track(UnityEngine.Object.Instantiate(s.Data)); Set(b,"_id","NATURAL-SAVE-B");
                    Set(b,"_visitCountFoodDic",new Dictionary<int,string>());
                    Get<Dictionary<string,CustomerData>>(CustomerDataManager.Instance,"_customerDataDic")[b.Id]=b;
                    Get<List<NormalCustomerData>>(CustomerDataManager.Instance,"_normalCustomerDataList").Add(b);
                    records[b.Id]=new SaveCustomerData(b.Id,"",config.MinimumNormalVisits);
                    var rolls=new Queue<float>(new[]{.8f,.1f,.8f}); int choices=0;
                    s.Controller.NaturalPartyRoll=()=>rolls.Dequeue();
                    s.Controller.NaturalCompanionIndex=count=>{Assert.That(count,Is.EqualTo(2));choices++;return 1;};
                    for(int i=0;i<3;i++){CustomerNaturalPartyTests.RepresentativeSeed(0,2);Assert.That(s.Controller.TryAddCustomer(),Is.True);}
                    string[][] expected={new[]{s.Data.Id},new[]{s.Data.Id,b.Id},new[]{s.Data.Id}};
                    var original=s.Controller.WaitingParties.ToArray();
                    var oldVisits=original.SelectMany(party=>party.Members).Select(m=>m.VisitIdentity).ToArray();
                    Assert.That(original.Select(party=>party.Members.Select(m=>m.Customer.NormalCustomerData.Id).ToArray()).ToArray(),Is.EqualTo(expected));
                    Assert.That(s.Controller.Count,Is.EqualTo(3));Assert.That(s.Controller.WaitingPersonCount,Is.EqualTo(4));
                    Assert.That(rolls.Count,Is.Zero);Assert.That(choices,Is.EqualTo(1));Assert.That(UserInfo.PromotionCount,Is.EqualTo(3));
                    Assert.That(UserInfo.GetVisitedCustomerCount(s.Data.Id),Is.EqualTo(25));Assert.That(UserInfo.GetVisitedCustomerCount(b.Id),Is.EqualTo(config.MinimumNormalVisits));
                    string serialized=s.Stage.WaitingParties.Serialize();var oldStored=f.Queue(EStage.Stage1).DeepClone();int writeIndex=f.Writes.Count;
                    var save=UserInfo.SaveStageDataAsync(EStage.Stage1);
                    Assert.That(save.Status,Is.EqualTo(StageSaveStatus.Pending));Assert.That(f.Writes.Count,Is.EqualTo(writeIndex+1));
                    Assert.That((string)JObject.Parse(f.Writes[writeIndex].Json)[WaitingPartySaveData.FieldName],Is.EqualTo(serialized));
                    Assert.That(JToken.DeepEquals(f.Queue(EStage.Stage1),oldStored),Is.True,"Only ACK commits the fake transport row");
                    f.Ack(writeIndex);Assert.That(save.Status,Is.EqualTo(StageSaveStatus.Succeeded));
                    Assert.That((string)f.Queue(EStage.Stage1),Is.EqualTo(serialized));
                    var beforeReload=s.Stage.WaitingParties;Invoke(s.Controller,"EndVisitParties");
                    Assert.That(s.Controller.Count,Is.Zero);Assert.That(original.All(party=>!party.IsActive),Is.True);
                    config.EnableNaturalParties=false;config.MinimumNormalVisits=999;config.CompanionProbability=0;
                    records[s.Data.Id]=new SaveCustomerData(s.Data.Id,"",0);
                    records[b.Id]=new SaveCustomerData(b.Id,"",0);
                    s.Controller.NaturalPartyRoll=()=>throw new Exception("Restore rerolled party");
                    s.Controller.NaturalCompanionIndex=_=>throw new Exception("Restore rerolled companion");
                    var randomBefore=UnityEngine.Random.state;int writesBeforeReload=f.Writes.Count;
                    // Backend memory envelope -> UserInfo SDK parser -> StageInfo -> controller load event.
                    UserInfo.LoadStageData(EStage.Stage1);
                    var restored=s.Controller.WaitingParties.ToArray();
                    Assert.That(s.Controller.WaitingLoadDiagnostic,Is.EqualTo("Restored"));
                    Assert.That(s.Stage.WaitingParties,Is.Not.SameAs(beforeReload));Assert.That(s.Stage.WaitingParties.IsProtected,Is.False);
                    Assert.That(restored.Select(party=>party.Members.Select(m=>m.Customer.NormalCustomerData.Id).ToArray()).ToArray(),Is.EqualTo(expected));
                    Assert.That(s.Controller.Count,Is.EqualTo(3));Assert.That(s.Controller.WaitCount,Is.EqualTo(3));Assert.That(s.Controller.WaitingPersonCount,Is.EqualTo(4));
                    for(int i=0;i<restored.Length;i++)
                    {Assert.That(restored[i],Is.Not.SameAs(original[i]));Assert.That(restored[i].IsActive,Is.True);foreach(var member in restored[i].Members)Assert.That(oldVisits.Any(v=>ReferenceEquals(v,member.VisitIdentity)),Is.False);}
                    Assert.That(UnityEngine.Random.state,Is.EqualTo(randomBefore));Assert.That(UserInfo.PromotionCount,Is.EqualTo(3));
                    Assert.That(UserInfo.GetVisitedCustomerCount(s.Data.Id),Is.Zero);Assert.That(UserInfo.GetVisitedCustomerCount(b.Id),Is.Zero);
                    Assert.That(f.Writes.Count,Is.EqualTo(writesBeforeReload));Assert.That((string)f.Queue(EStage.Stage1),Is.EqualTo(serialized));
                    Assert.That(Backend.IsInitialized||Backend.IsLogin,Is.False);
                }
                finally{Invoke(s.Controller,"EndVisitParties");}
            }
        }
    }

    [Test]
    public void CompletionMayQueueAnotherSave_WithoutStartingItTwice()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); StageSaveRequest second = null;
            var first = UserInfo.SaveStageDataAsync(EStage.Stage1, completed: _ =>
            { Set(f.Stages[0], "_tip", 82); second = UserInfo.SaveStageDataAsync(EStage.Stage1); });
            f.Ack(0); Assert.That(f.Writes.Count, Is.EqualTo(2)); f.Ack(1);
            Assert.That(first.Status, Is.EqualTo(StageSaveStatus.Succeeded));
            Assert.That(second.Status, Is.EqualTo(StageSaveStatus.Succeeded)); Assert.That(f.Reload(EStage.Stage1).Tip, Is.EqualTo(82));
        }
    }

    [Test]
    public void SameAccountNewSession_WaitsForOldPhysicalWriteBeforeSendingNewValues()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); Set(f.Stages[0], "_tip", 31); var old = UserInfo.SaveStageDataAsync(EStage.Stage1);
            f.Authenticate("A"); f.LoadAll(); Set(f.Stages[0], "_tip", 89);
            var current = UserInfo.SaveStageDataAsync(EStage.Stage1);
            Assert.That(f.Writes.Count, Is.EqualTo(1)); Assert.That(current.Status, Is.EqualTo(StageSaveStatus.Pending));
            f.Ack(0); Assert.That(old.Status, Is.EqualTo(StageSaveStatus.Superseded));
            Assert.That(f.Stages[0].Tip, Is.EqualTo(89)); Assert.That(f.Writes.Count, Is.EqualTo(2)); f.Ack(1);
            Assert.That(current.Status, Is.EqualTo(StageSaveStatus.Succeeded)); Assert.That(f.Reload(EStage.Stage1).Tip, Is.EqualTo(89));
        }
    }

    [Test]
    public void SaveReadFailure_DoesNotReloadOverUnsavedChanges_AndRetryUsesLatest()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); Set(f.Stages[1], "_tip", 56); f.FailSaveRead = true;
            var request = UserInfo.SaveStageDataAsync(EStage.Stage2);
            Assert.That(request.Status, Is.EqualTo(StageSaveStatus.Failed)); Assert.That(f.Stages[1].Tip, Is.EqualTo(56));
            Assert.That(f.Writes, Is.Empty); f.FailSaveRead = false; Set(f.Stages[1], "_tip", 78);
            var retry = request.Retry(); f.Ack(0);
            Assert.That(retry.Status, Is.EqualTo(StageSaveStatus.Succeeded)); Assert.That(f.Reload(EStage.Stage2).Tip, Is.EqualTo(78));
        }
    }

    [TestCase("badNumber")] [TestCase("null")] [TestCase("multipleTypes")]
    public void InvalidWaitingSdkWrapper_DoesNotReachFlatten_AndRemainsByteForByteOnServer(string kind)
    {
        using (var f = new MemorySession())
        {
            var wrapper = kind == "badNumber" ? (JToken)new JObject { ["N"] = "not-a-number" }
                : kind == "null" ? JValue.CreateNull() : new JObject { ["S"] = "{bad", ["N"] = "7" };
            f.RawQueueAttributes[EStage.Stage2] = wrapper; f.LoadAll();
            Assert.That(f.Stages[1].WaitingParties.IsProtected, Is.True);
            Assert.That(f.Stages[1].Tip, Is.EqualTo(17)); string original = wrapper.ToString(Formatting.None);
            Set(f.Stages[1], "_tip", 95); var save = UserInfo.SaveStageDataAsync(EStage.Stage2); f.Ack(0);
            Assert.That(save.Status, Is.EqualTo(StageSaveStatus.Succeeded));
            Assert.That(f.RawQueueAttributes[EStage.Stage2].ToString(Formatting.None), Is.EqualTo(original));
            var reload = f.Reload(EStage.Stage2); Assert.That(reload.Tip, Is.EqualTo(95)); Assert.That(reload.WaitingParties.IsProtected, Is.True);
        }
    }

    [TestCase("Tip")] [TestCase("GiveFurnitureList")] [TestCase("SaveTableDataList")]
    public void InvalidNonWaitingFields_HoldOnlyTheirStage_WithoutSavingDefaults(string field)
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); f.SetQueue(EStage.Stage2, new JValue("{broken")); f.Rows[EStage.Stage2][field] = "bad-type";
            Assert.That(f.Apply(EStage.Stage2, f.Read(EStage.Stage2, f.AccountInDate), () => true, false), Is.False);
            Assert.That(UserInfo.SaveStageData(EStage.Stage2).Status, Is.EqualTo(StageSaveStatus.Held));
            Assert.That(f.Writes, Is.Empty); Set(f.Stages[0], "_tip", 102);
            Assert.That(UserInfo.SaveStageData(EStage.Stage1).Status, Is.EqualTo(StageSaveStatus.Succeeded));
            Assert.That(f.Reload(EStage.Stage1).Tip, Is.EqualTo(102)); Assert.That((string)f.Rows[EStage.Stage2][field], Is.EqualTo("bad-type"));
        }
    }

    [Test]
    public void RuntimeApplyException_RemovesPreviousBindingSoPartialStateCannotSave()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); f.SetQueue(EStage.Stage2, new JValue("{broken"));
            f.Rows[EStage.Stage2]["GiveStaffList"] = new JArray(new JObject { ["Id"] = "STAFF01", ["Level"] = 1 }, new JObject { ["Id"] = "STAFF01", ["Level"] = 1 });
            Assert.Throws<TargetInvocationException>(() => f.Apply(EStage.Stage2, f.Read(EStage.Stage2, f.AccountInDate), () => true, false));
            Assert.That(UserInfo.SaveStageData(EStage.Stage2).Status, Is.EqualTo(StageSaveStatus.Held)); Assert.That(f.Writes, Is.Empty);
        }
    }

    [Test]
    public void ExceptionAfterTransportEntry_HoldsQueuedSaveUntilOriginalSuccess()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); f.ThrowAfterWrite = true;
            var first = UserInfo.SaveStageDataAsync(EStage.Stage1); Set(f.Stages[0], "_tip", 76);
            var second = UserInfo.SaveStageDataAsync(EStage.Stage1);
            Assert.That(first.Status, Is.EqualTo(StageSaveStatus.Indeterminate));
            Assert.That(f.Writes.Count, Is.EqualTo(1));
            f.Ack(0); Assert.That(f.Writes.Count, Is.EqualTo(2)); f.Ack(1);
            Assert.That(second.Status, Is.EqualTo(StageSaveStatus.Succeeded)); Assert.That(f.Reload(EStage.Stage1).Tip, Is.EqualTo(76));
        }
    }

    [Test]
    public void ExpiredReadHead_WithValidQueuedSuccessor_DoesNotStrandFollowingSaves()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); bool firstCurrent = true; f.DelayReads = true;
            var first = UserInfo.SaveStageDataAsync(EStage.Stage1, () => firstCurrent); var oldRead = f.Reads.Last();
            var second = UserInfo.SaveStageDataAsync(EStage.Stage1);
            firstCurrent = false; f.DelayReads = false; Set(f.Stages[0], "_tip", 92);
            var third = UserInfo.SaveStageDataAsync(EStage.Stage1); oldRead();
            Assert.That(first.Status, Is.EqualTo(StageSaveStatus.Superseded)); Assert.That(f.Writes.Count, Is.EqualTo(1));
            f.Ack(0); Assert.That(second.Status, Is.EqualTo(StageSaveStatus.Succeeded)); Assert.That(f.Writes.Count, Is.EqualTo(2)); f.Ack(1);
            Assert.That(third.Status, Is.EqualTo(StageSaveStatus.Succeeded)); Assert.That(f.Reload(EStage.Stage1).Tip, Is.EqualTo(92));
        }
    }

    [Test]
    public void ActualFurnitureLoadEvent_CannotSavePartiallyAppliedStageThroughOldBinding()
    {
        using (var flow = new Flow())
        {
            var furniture = flow.Track(ScriptableObject.CreateInstance<FurnitureData>());
            Set(furniture, "_id", "SAVE-GUARD-FURNITURE"); Set(furniture, "_type", (FurnitureType)0);
            flow.Swap(typeof(FurnitureDataManager), "_instance", flow.Create<FurnitureDataManager>());
            flow.Swap(typeof(FurnitureDataManager), "_furnitureDataDic", new Dictionary<string, FurnitureData> { [furniture.Id] = furniture });
            using (var f = new MemorySession(GetStaticStages()))
            {
                f.LoadAll(); f.SetQueue(EStage.Stage2, new JValue("{broken"));
                f.Rows[EStage.Stage2]["GiveFurnitureList"] = new JArray(furniture.Id);
                f.Rows[EStage.Stage2]["EquipFurnitureList"][0][0] = furniture.Id;
                StageSaveRequest duringLoad = null;
                f.Stages[1].OnChangeFurnitureHandler += (_, __) => duringLoad = UserInfo.SaveStageDataAsync(EStage.Stage2);
                Assert.That(f.Apply(EStage.Stage2, f.Read(EStage.Stage2, f.AccountInDate), () => true, false), Is.True);
                Assert.That(duringLoad, Is.Not.Null); Assert.That(duringLoad.Status, Is.EqualTo(StageSaveStatus.Held)); Assert.That(f.Writes, Is.Empty);
                Set(f.Stages[1], "_tip", 87); Assert.That(UserInfo.SaveStageData(EStage.Stage2).Status, Is.EqualTo(StageSaveStatus.Succeeded));
                var loaded = f.Reload(EStage.Stage2); Assert.That(loaded.Tip, Is.EqualTo(87));
                Assert.That(loaded.SaveData().GiveFurnitureList, Does.Contain(furniture.Id)); Assert.That(loaded.WaitingParties.IsProtected, Is.True);
            }
        }
    }

    [Test]
    public void RawCollectionRejection_CannotKeepAnOldBindingAndOverwriteNewProtectedData()
    {
        using (var f = new MemorySession())
        {
            f.LoadAll(); f.SetQueue(EStage.Stage2, new JValue("{new-opaque"));
            f.Rows[EStage.Stage2]["GiveStaffList"] = "bad-staff-shape";
            f.Owner.LoadStageData(EStage.Stage2, false);
            Assert.That(UserInfo.SaveStageData(EStage.Stage2).Status, Is.EqualTo(StageSaveStatus.Held)); Assert.That(f.Writes, Is.Empty);
            Assert.That((string)f.Queue(EStage.Stage2), Is.EqualTo("{new-opaque"));
            Set(f.Stages[0], "_tip", 104); Assert.That(UserInfo.SaveStageData(EStage.Stage1).Status, Is.EqualTo(StageSaveStatus.Succeeded));
            Assert.That(f.Reload(EStage.Stage1).Tip, Is.EqualTo(104));
        }
    }

    private static StageInfo[] GetStaticStages() => (StageInfo[])Static(typeof(UserInfo), "_stageInfos").GetValue(null);
    private static FieldInfo Static(Type type, string name) => type.GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
    [TestCase(false)] [TestCase(true)]
    public void PartyCleaningMarker_ActualSaveRetryAndReload_PreservesSinkAndProtectedQueue(bool legacy)
    {
        using (var f = new MemorySession())
        {
            var opaque=new JValue("{broken waiting original"); f.SetQueue(EStage.Stage2,opaque);
            var originalLegacy=f.Rows[EStage.Stage2]["WaitingCustomerIdList"].DeepClone();
            if(legacy) ((JObject)f.Rows[EStage.Stage2]["SaveTableDataList"][0][0]).Remove("CleaningBowlProcessed");
            f.LoadAll(); var stage=f.Stages[1]; var floor=ERestaurantFloorType.Floor1;
            var saved=stage.GetTableData(floor,TableType.Table1);
            Assert.That(saved.CleaningBowlProcessed,Is.False);
            Assert.That(stage.TryProcessCleaningBowl(floor,TableType.Table1,saved),Is.True);
            Assert.That(saved.NeedCleaning&&saved.CleaningBowlProcessed,Is.True);
            f.RejectNextWrite=true; var request=UserInfo.SaveStageDataAsync(EStage.Stage2);
            Assert.That(request.Status,Is.EqualTo(StageSaveStatus.Failed));
            Assert.That(stage.GetSinkBowlCount(floor),Is.EqualTo(1)); Assert.That(saved.CleaningBowlProcessed,Is.True);
            Set(stage,"_tip",91); var retry=request.Retry(); f.Ack(0);
            Assert.That(retry.Status,Is.EqualTo(StageSaveStatus.Succeeded));
            var loaded=f.Reload(EStage.Stage2); var table=loaded.GetTableData(floor,TableType.Table1);
            Assert.That(table.CleaningBowlProcessed&&table.NeedCleaning,Is.True);
            Assert.That(loaded.TryProcessCleaningBowl(floor,TableType.Table1,table),Is.True);
            Assert.That(loaded.GetSinkBowlCount(floor),Is.EqualTo(1));
            Assert.That(loaded.Tip,Is.EqualTo(91));
            Assert.That(JToken.DeepEquals(f.Queue(EStage.Stage2),opaque),Is.True);
            Assert.That(JToken.DeepEquals(f.Rows[EStage.Stage2]["WaitingCustomerIdList"],originalLegacy),Is.True);
        }
    }

    [Test]
    public void PartyCleaningBowl_ObserverSnapshotIsConsistent_AndExceptionCannotRepeatCommit()
    {
        using(var f=new MemorySession())
        {
            f.LoadAll(); var stage=f.Stages[0]; var floor=ERestaurantFloorType.Floor1;
            JObject snapshot=null;
            stage.OnChangeSinkBowlHandler+=()=> {snapshot=JObject.Parse(stage.SaveData().GetParam().GetJson()); throw new InvalidOperationException("owned bowl observer");};
            Assert.Throws<InvalidOperationException>(()=>stage.TryProcessCleaningBowl(floor,TableType.Table1));
            Assert.That((bool)snapshot["SaveTableDataList"][0][0]["NeedCleaning"],Is.True);
            Assert.That((bool)snapshot["SaveTableDataList"][0][0]["CleaningBowlProcessed"],Is.True);
            Assert.That((int)snapshot["SaveKitchenDataList"][0]["SinkBowlCount"],Is.EqualTo(1));
            Assert.That(stage.TryProcessCleaningBowl(floor,TableType.Table1),Is.True);
            Assert.That(stage.GetSinkBowlCount(floor),Is.EqualTo(1));
        }
    }

    [TestCase(false)] [TestCase(true)]
    public void MalformedCleaningMarker_HoldsStageWithoutOverwritingOriginal(bool protectedQueue)
    {
        using(var f=new MemorySession())
        {
            if(protectedQueue) f.SetQueue(EStage.Stage2,new JValue("{broken"));
            f.Rows[EStage.Stage2]["SaveTableDataList"][0][0]["CleaningBowlProcessed"]="invalid";
            f.LoadAll();
            Assert.That(UserInfo.SaveStageData(EStage.Stage2).Status,Is.EqualTo(StageSaveStatus.Held));
            Assert.That(f.Writes,Is.Empty);
            Assert.That((string)f.Rows[EStage.Stage2]["SaveTableDataList"][0][0]["CleaningBowlProcessed"],Is.EqualTo("invalid"));
        }
    }
    [Test]
    public void OfflineFullUi_ClockIsExplicitAndGoogleLookupCannotInitializeSdk()
    {
        bool initialized=BackEnd.Backend.IsInitialized;
        using(var f=new MemorySession())
        {
            Assert.Throws<InvalidOperationException>(()=>{var unused=f.Owner.ServerTime;});
            f.Owner.SetEditorOfflineUtcClock(()=>new DateTime(2026,10,15));
            Assert.Throws<InvalidOperationException>(()=>{var unused=f.Owner.ServerTime;});
            var utc=new DateTime(2026,10,15,3,0,0,DateTimeKind.Utc);
            f.Owner.SetEditorOfflineUtcClock(()=>utc);
            Assert.That(f.Owner.ServerTime,Is.EqualTo(utc));
            var go=new GameObject("Owned offline Google lookup probe");go.SetActive(false);
            try
            {
                int replies=0;string value=null;
                go.AddComponent<GoogleLoginManager>().FetchLinkedEmail(text=>{replies++;value=text;});
                Assert.That(replies,Is.EqualTo(1));Assert.That(value,Is.Empty);
                Assert.That(BackEnd.Backend.IsInitialized,Is.EqualTo(initialized));
            }
            finally {UnityEngine.Object.DestroyImmediate(go);}
        }
    }

    private static BackendReturnObject Response(string code, string json) => StaffGachaOfflineSession.Response(code, json);
    private static JObject Attribute(JToken value)
    {
        if (value is JObject obj) return new JObject { ["M"] = new JObject(obj.Properties().Select(p => new JProperty(p.Name, Attribute(p.Value)))) };
        if (value is JArray array) return new JObject { ["L"] = new JArray(array.Select(Attribute)) };
        if (value.Type == JTokenType.String) return new JObject { ["S"] = value };
        if (value.Type == JTokenType.Boolean) return new JObject { ["BOOL"] = value };
        if (value.Type == JTokenType.Null) return new JObject { ["NULL"] = true };
        return new JObject { ["N"] = value.ToString(Formatting.None) };
    }

    private sealed class MemorySession : IStageDataLoadTransport, IStageDataWriteTransport, IGameDataBackendTransport, IDisposable
    {
        internal sealed class Write { internal string Account, Json; internal EStage Stage; internal Action<BackendReturnObject> Reply; }
        internal readonly Dictionary<EStage, JObject> Rows = new Dictionary<EStage, JObject>();
        internal readonly Dictionary<EStage, JToken> RawQueueAttributes = new Dictionary<EStage, JToken>();
        internal readonly List<Write> Writes = new List<Write>();
        internal readonly List<Action> Reads = new List<Action>();
        internal readonly StageInfo[] Stages;
        internal readonly BackendManager Owner;
        private readonly object oldStages, oldOwner;
        internal bool DelayReads;
        internal bool FailSaveRead, RejectNextWrite, ThrowAfterWrite;
        internal double Monotonic, Wall;
        internal string ReadMode;
        public bool LoggedIn { get; private set; }
        public bool NativeLoggedIn => LoggedIn;
        public string AccountInDate { get; private set; }
        public bool GameplaySaveAllowed => true;
        internal MemorySession(StageInfo[] stages = null)
        {
            oldStages = Static(typeof(UserInfo), "_stageInfos").GetValue(null); oldOwner = Static(typeof(BackendManager), "_instance").GetValue(null);
            Stages = stages ?? new[] { new StageInfo(), new StageInfo(), new StageInfo() };
            Static(typeof(UserInfo), "_stageInfos").SetValue(null, Stages);
            for (int i = 0; i < 3; i++)
            {
                var data = new StageInfo().SaveData(); data.Tip = 17; data.Score = 23;
                data.SaveTableDataList[0][0].SetNeedCleaning(true); data.CoinAreaDataList[0][0].SetMoney(41);
                Rows[(EStage)i] = JObject.Parse(data.GetParam().GetJson());
            }
            Owner = BackendManager.CreateEditorOfflineOwner(this, this, UserInfo.StaffPurchaseWallet, _ => throw new Exception("No draws"), _ => { });
            Owner.SetEditorStageSaveClocks(() => Monotonic, () => Wall);
            Static(typeof(BackendManager), "_instance").SetValue(null, Owner);
            Authenticate("A");
        }
        internal void Authenticate(string account, BackendManager owner = null)
        {
            owner = owner ?? Owner;
            LoggedIn = false; var auth = owner.BeginGameDataAuthentication(GameDataAuthenticationKind.Guest);
            // Match real SDK inDate strings; Json.NET must not normalize these as dates.
            AccountInDate = account == "A" ? "2026-10-14T00:00:00.001Z" : "2026-10-14T00:00:00.002Z"; LoggedIn = true;
            Assert.That(owner.NotifyFederationLoginSuccess(auth, Response("200", "")), Is.True);
            owner.GetAndRestoreGameDataAsync((_, result) => Assert.That(result.Status, Is.EqualTo(GameDataRestoreStatus.Ready), result.Reason));
        }
        internal void SetQueue(EStage stage, JToken value, bool legacy = false)
        { if (legacy) Rows[stage].Remove(WaitingPartySaveData.FieldName); Rows[stage][legacy ? "WaitingCustomerIdList" : WaitingPartySaveData.FieldName] = value.DeepClone(); }
        internal JToken Queue(EStage stage, bool legacy = false) => Rows[stage][legacy ? "WaitingCustomerIdList" : WaitingPartySaveData.FieldName];
        internal void LoadAll() => Owner.LoadAllStageData(false);
        internal void Advance(double monotonic, double wall)
        { Monotonic += monotonic; Wall += wall; Owner.PollEditorStageSaveTimeouts(); }
        internal StageInfo Reload(EStage stage)
        { var result = new StageInfo(); Assert.That(UserInfo.TryApplyStageDataResponse(stage, Read(stage, AccountInDate), () => true, result.LoadData, null), Is.True); return result; }
        internal void Ack(int index)
        {
            ApplyWrite(index);
            Writes[index].Reply(Response("204", ""));
        }
        internal void ApplyWrite(int index)
        {
            var write = Writes[index]; Assert.That(write.Account, Is.EqualTo(AccountInDate));
            foreach (var value in JObject.Parse(write.Json).Properties()) Rows[write.Stage][value.Name] = value.Value.DeepClone();
        }
        internal BackendReturnObject Read(EStage stage, string account)
        {
            var row = new JObject { ["owner_inDate"] = Attribute(new JValue(ReadMode == "wrongOwner" ? "other" : account)),
                ["inDate"] = Attribute(new JValue(ReadMode == "replaced" ? "2026-10-14T01:01:00.123Z" : "2026-10-14T01:00:0" + (int)stage + ".123Z")) };
            foreach (var field in Rows[stage].Properties()) row[field.Name] = Attribute(field.Value);
            if (RawQueueAttributes.TryGetValue(stage, out var raw)) row[WaitingPartySaveData.FieldName] = raw.DeepClone();
            var rows = ReadMode == "missing" ? new JArray() : ReadMode == "multiple" ? new JArray(row, row.DeepClone()) : new JArray(row);
            return Response("200", new JObject { ["rows"] = rows, ["firstKey"] = JValue.CreateNull() }.ToString(Formatting.None));
        }
        public void Get(EStage stage, string account, Func<bool> current, Action<BackendReturnObject> reply)
        { var response = Read(stage, account); if (DelayReads) Reads.Add(() => reply(response)); else reply(response); }
        public BackendReturnObject Get(EStage stage, string account, Func<bool> current) => Read(stage, account);
        public bool Apply(EStage stage, BackendReturnObject response, Func<bool> current, bool asynchronous) =>
            (bool)typeof(UserInfo).GetMethod("ApplyLoadedStageData", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { stage, response, current, asynchronous });
        public StaffStageRuntimeSnapshot ReadStaff(EStage stage) => Stages[(int)stage].CaptureStaffRuntimeSnapshot();
        public void ReadForSave(EStage stage, string account, Func<bool> current, bool asynchronous, Action<BackendReturnObject> reply)
        { if (FailSaveRead) reply(Response("500", "")); else if (asynchronous) Get(stage, account, current, reply); else reply(Get(stage, account, current)); }
        public void Update(EStage stage, string account, string row, Func<Param> latest, Func<bool> current, bool asynchronous, Action<BackendReturnObject> reply)
        {
            Assert.That(current(), Is.True);
            if (RejectNextWrite) { RejectNextWrite = false; reply(null); return; }
            Writes.Add(new Write { Account = account, Stage = stage, Json = latest().GetJson(), Reply = reply });
            if (ThrowAfterWrite) { ThrowAfterWrite = false; throw new InvalidOperationException("Transport after send"); }
            if (!asynchronous) Ack(Writes.Count - 1);
        }
        public IReadOnlyList<StaffData> ReadCatalog() => Resources.LoadAll<StaffData>("StaffData");
        public bool Restore(BackendReturnObject response) => true;
        public Param InitialValues() => throw new Exception("No account Insert");
        public Param LatestValues() => new Param();
        public void Insert(Param values, Action<BackendReturnObject> reply) => throw new Exception("No account Insert");
        public void Update(GameDataSaveTarget target, Param values, Action<BackendReturnObject> reply) => throw new Exception("No GameData writes");
        public void Get(string account, Action<BackendReturnObject> reply)
        { reply(Response("200", new JObject { ["rows"] = new JArray(new JObject { ["owner_inDate"] = Attribute(new JValue(account)), ["inDate"] = Attribute(new JValue("game-row-" + account)), ["Dia"] = Attribute(new JValue(110)), ["StaffAccount"] = Attribute(new JValue("{\"Version\":1,\"Staff\":[],\"PandaTokens\":0}")) }), ["firstKey"] = JValue.CreateNull() }.ToString(Formatting.None))); }
        public void Dispose()
        {
            Static(typeof(BackendManager), "_instance").SetValue(null, oldOwner);
            Static(typeof(UserInfo), "_stageInfos").SetValue(null, oldStages);
            Owner?.DestroyEditorOfflineOwner();
        }
    }
}
#endif
