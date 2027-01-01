#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.IO;
using Muks.BackEnd;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PandaRestaurant.Editor.QAMachine.AutoPlay;

// Same-owner, no-yield capture of the actual GameData and three Stage saves.
// It does not claim to preserve scene objects, animations or in-progress meals.
internal static class AP01PlayerSlotCheckpoint
{
    internal static string Save(AP01QaPlayerContract contract, AP01PlayerMemorySession memory,
        AP01PlayerStage1Bridge bridge, AP01PlayerSlotStore store, int slot, Action<JObject> observation = null)
    {
        string phase = "arguments";
        void Observe(string status, JObject facts = null)
        {
            // Diagnostics cannot alter the save result, guard or ordering.
            try { observation?.Invoke(new JObject { ["phase"] = phase, ["status"] = status,
                ["requestSlot"] = slot, ["facts"] = facts ?? new JObject() }); }
            catch (Exception) { }
        }
        try
        {
        if (contract == null || memory == null || bridge == null || store == null)
            throw new ArgumentNullException("slot checkpoint arguments");
        void RequireIdle()
        {
            var backend = memory.Backend;
            if (!memory.IsPreparedFor(contract) || !bridge.IsExactOwnedSession() || backend == null
                || !backend.QaStageSaveQueuesIdle || backend.CurrentGameDataSaveCoordinator == null
                || !backend.CurrentGameDataSaveCoordinator.CanStartPurchase)
                throw new InvalidOperationException("Slot save owner or save queues are not idle.");
        }

        phase = "initial_owner_idle";
        RequireIdle();
        using (memory.BeginSlotCheckpoint())
        {
        phase = "waiting_snapshot_before";
        var waitingBefore = bridge.SlotWaitingSnapshot();
        phase = "game_values_before";
        var gameBefore = UserInfo.PlayerApParamObject(UserInfo.GetSaveUserData());
        var staffBefore = CaptureStaffAccount(memory);
        var commerceBefore = memory.Payments?.CaptureForSlot();
        phase = "stage_values_before";
        var stagesBefore = new[] { UserInfo.QaSlotStageValues(EStage.Stage1),
            UserInfo.QaSlotStageValues(EStage.Stage2), UserInfo.QaSlotStageValues(EStage.Stage3) };
        RequireIdle();

        var backendOwner = memory.Backend;
        // No completion callback here: it runs before SuccessConfirmed and may
        // reenter. These QA memory transports reply synchronously; a pending
        // or indeterminate ticket fails closed instead of waiting or retrying.
        phase = "game_autosave_request_and_receipt";
        var gameTicket = backendOwner.RequestGameDataAutosave(requireGameplay: true);
        Observe("game_receipt", new JObject { ["gameStatus"] = gameTicket?.Status.ToString(),
            ["receiptPresent"] = gameTicket?.Receipt?.Payload != null });
        if (gameTicket == null || gameTicket.Status != GameDataSaveRequestStatus.SuccessConfirmed
            || gameTicket.Receipt?.Payload == null)
            throw new InvalidOperationException("GameData save did not complete synchronously.");
        RequireIdle();
        var stageTickets = new StageSaveRequest[3];
        for (int i = 0; i < stageTickets.Length; ++i)
        {
            phase = "stage_save_request_and_receipt_" + (i + 1);
            stageTickets[i] = UserInfo.SaveStageData((EStage)i, () => memory.IsPreparedFor(contract)
                && bridge.IsExactOwnedSession());
            Observe("stage_receipt", new JObject { ["stageIndex"] = i + 1,
                ["stageStatus"] = stageTickets[i]?.Status.ToString(),
                ["receiptPresent"] = !string.IsNullOrEmpty(stageTickets[i]?.TransmittedJson),
                ["waitingQueuePreserved"] = stageTickets[i] == null ? (JToken)null : new JValue(stageTickets[i].WaitingQueuePreserved) });
            if (stageTickets[i] == null || stageTickets[i].Status != StageSaveStatus.Succeeded
                || stageTickets[i].WaitingQueuePreserved || string.IsNullOrEmpty(stageTickets[i].TransmittedJson))
                throw new InvalidOperationException("Stage save was incomplete or omitted the waiting queue.");
            RequireIdle();
        }

        phase = "memory_rows_snapshot";
        var rows = memory.SnapshotForSlot();
        phase = "game_receipt_matches_memory";
        var confirmedGame = ParseObject(gameTicket.Receipt.Payload.Json);
        RequireSubset(confirmedGame, (JObject)rows["game"]);
        phase = "game_values_match_receipt";
        RequireSubset(gameBefore, confirmedGame);
        for (int i = 0; i < stageTickets.Length; ++i)
        {
            phase = "stage_receipt_matches_memory_" + (i + 1);
            RequireSubset(ParseObject(stageTickets[i].TransmittedJson), (JObject)rows["stage" + (i + 1)]);
        }
        phase = "game_values_unchanged";
        var gameAfter = UserInfo.PlayerApParamObject(UserInfo.GetSaveUserData());
        if (!JToken.DeepEquals(gameBefore, gameAfter)) throw new InvalidOperationException("GameData changed during slot capture.");
        phase = "staff_values_match_receipt_and_unchanged";
        if (!JToken.DeepEquals(staffBefore, CaptureStaffAccount(memory)) || confirmedGame["StaffAccount"]?.Type != JTokenType.String ||
            !JToken.DeepEquals(staffBefore, ParseObject((string)confirmedGame["StaffAccount"])))
            throw new InvalidOperationException("Common staff account changed or differs from its confirmed save.");
        phase = "commerce_values_unchanged";
        if (!JToken.DeepEquals(commerceBefore, rows["qaCommerce"]) || !JToken.DeepEquals(commerceBefore, memory.Payments?.CaptureForSlot()))
            throw new InvalidOperationException("QA commerce changed during slot capture.");
        for (int i = 0; i < stagesBefore.Length; ++i)
        {
            phase = "stage_values_unchanged_" + (i + 1);
            if (!JToken.DeepEquals(stagesBefore[i], UserInfo.QaSlotStageValues((EStage)i)))
                throw new InvalidOperationException("Stage data changed during slot capture.");
        }
        phase = "waiting_snapshot_unchanged";
        if (!JToken.DeepEquals(waitingBefore, bridge.SlotWaitingSnapshot()))
            throw new InvalidOperationException("Waiting queue changed during slot capture.");
        phase = "final_owner_idle";
        RequireIdle();
        phase = "slot_store_validate_and_publish";
        var result = store.Save(slot, rows);
        Observe("published", new JObject { ["slotSaveStatus"] = result, ["rowsValidated"] = true,
            ["pendingFileName"] = result == "AWAITING_USER_CONFIRMATION" ? "slot-" + slot + "-" + contract.Config.RunId + ".json" : null,
            ["artifactExpectedToPersist"] = result == "AWAITING_USER_CONFIRMATION",
            ["artifactFileName"] = result == "PUBLISHED" ? "slot-" + slot + ".json" : null });
        return result;
        }
        }
        catch (Exception error)
        {
            Observe("failed", new JObject { ["checkpointPhase"] = phase, ["errorType"] = error.GetType().Name });
            // Fixed stage/type only: no raw exception text, credentials or save payload.
            UnityEngine.Debug.LogError("AP01_SLOT_CHECKPOINT_FAILED phase=" + phase + " errorType=" + error.GetType().Name);
            throw;
        }
    }

    private static JObject CaptureStaffAccount(AP01PlayerMemorySession memory)
    {
        var runtime = memory.Backend.StaffRuntime;
        var snapshot = runtime.Snapshot;
        if (runtime.Mode != StaffAccountRuntimeMode.Common || snapshot == null ||
            !StaffAccountSaveConverter.TrySerialize(snapshot, out string json, out _) ||
            runtime.Mode != StaffAccountRuntimeMode.Common || !ReferenceEquals(snapshot, runtime.Snapshot))
            throw new InvalidOperationException("Current common staff account required for slot capture.");
        return ParseObject(json);
    }

    private static JObject ParseObject(string json)
    {
        using (var text = new StringReader(json ?? throw new InvalidOperationException("Save payload missing.")))
        using (var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None })
        {
            var obj = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new InvalidOperationException("Unexpected content in save payload.");
            return obj;
        }
    }

    private static void RequireSubset(JObject written, JObject actual)
    {
        if (written == null || actual == null) throw new InvalidOperationException("Missing saved row.");
        foreach (var field in written.Properties())
            if (!actual.TryGetValue(field.Name, out var value) || !JToken.DeepEquals(field.Value, value))
                throw new InvalidOperationException("A confirmed save field differs from its memory row.");
    }
}
#endif
