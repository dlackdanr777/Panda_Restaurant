#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using BackEnd;
using Muks.BackEnd;
using UnityEngine;
using Newtonsoft.Json.Linq;

// Owns one synthetic run and installs only its GameData and Stage memory
// transports. The SDK object/value boundary and all Player protections still
// require independent validation before GameInitializationDecision can allow it.
internal sealed class AP01PlayerMemorySession : IDisposable
{
    private readonly AP01QaPlayerContract contract;
    private readonly AP01QaSessionLiveness liveness;
    private readonly string account;
    private readonly int thread = System.Threading.Thread.CurrentThread.ManagedThreadId;
    private AP01PlayerMemoryResponses responses;
    private AP01PlayerGameMemoryTransport game;
    private AP01PlayerStageMemoryRouter stages;
    private readonly List<AP01PlayerStageMemoryTransport> createdStages = new List<AP01PlayerStageMemoryTransport>();
    private JObject savedCommerce;
    private bool loadedLegacyCommerce;
    private bool closing, disposed, responsesBound, cleanupAttempted, restored;
    private DateTime? checkpointUtc;
    internal BackendManager Backend { get; private set; }
    internal string SyntheticAccount => account;
    internal AP01PlayerTestPayments Payments { get; private set; }

    internal void ConfigurePayments(JObject options, string policyId, int seed)
    {
        if (!restored || !Current() || Payments != null) throw new InvalidOperationException("Restored current QA session required once for commerce.");
        Payments = new AP01PlayerTestPayments(Current, Backend, contract.Config.RunId, account, options, policyId, seed, savedCommerce, loadedLegacyCommerce, contract.Config.ContentSha256);
    }

    private AP01PlayerMemorySession(AP01QaPlayerContract contract)
    {
        this.contract = contract;
        liveness = new AP01QaSessionLiveness(contract,
            () => Backend != null && Backend.QaOwnerPublished);
        account = "qa-" + contract.Profile.ProfileId;
    }
    private bool Current() => !closing && !disposed
        && thread == System.Threading.Thread.CurrentThread.ManagedThreadId && liveness.IsCurrent();

    internal static AP01PlayerMemorySession Create(AP01QaPlayerContract contract, JObject slot = null)
    {
        if (contract == null || contract.BuildPreconditionsDecision() != AP01QaPlayerContract.Decision.Allowed)
            throw new InvalidOperationException("QA Player protection is not verified; no synthetic session was created.");
        var session = new AP01PlayerMemorySession(contract);
        try { session.Install(slot); return session; }
        catch (Exception original)
        {
            try { session.Dispose(); }
            catch (Exception cleanup) { throw new AggregateException("QA session creation and cleanup both failed.", original, cleanup); }
            throw;
        }
    }

    internal bool IsPreparedFor(AP01QaPlayerContract expected)
        => ReferenceEquals(contract, expected) && restored && Current() && Backend != null;

    // One no-yield serialization boundary uses one timestamp. This does not
    // stop Unity time, change gameplay timers, or extend beyond this checkpoint.
    internal IDisposable BeginSlotCheckpoint()
    {
        if (!restored || !Current() || checkpointUtc.HasValue)
            throw new InvalidOperationException("Current idle checkpoint clock scope required.");
        checkpointUtc = DateTime.UtcNow;
        return new CheckpointClockScope(this);
    }
    private DateTime ReadUtc() => checkpointUtc ?? DateTime.UtcNow;
    private sealed class CheckpointClockScope : IDisposable
    {
        private AP01PlayerMemorySession session;
        internal CheckpointClockScope(AP01PlayerMemorySession session) { this.session = session; }
        public void Dispose()
        {
            if (session == null) return;
            if (session.thread != System.Threading.Thread.CurrentThread.ManagedThreadId)
                throw new InvalidOperationException("Checkpoint clock release requires its owner thread.");
            session.checkpointUtc = null;
            session = null;
        }
    }

    private void Install(JObject slot)
    {
        savedCommerce = slot?["qaCommerce"] as JObject;
        loadedLegacyCommerce = slot != null && savedCommerce == null;
        if (slot?["qaCommerce"] != null && savedCommerce == null) throw new ArgumentException("Invalid QA commerce slot.");
        savedCommerce = savedCommerce == null ? null : (JObject)savedCommerce.DeepClone();
        responses = new AP01PlayerMemoryResponses(contract.Owner, Current);
        responses.Bind();
        responsesBound = true;
        var initial = slot == null ? UserInfo.PlayerApParamObject(LoadUserData.CreateInitialGameData(DateTime.UtcNow))
            : (JObject)((JObject)slot["game"]).DeepClone();
        game = new AP01PlayerGameMemoryTransport(contract.Owner, account, "game-" + Guid.NewGuid().ToString("N"), initial,
            Current, UserInfo.PlayerApParamObject, AP01PlayerMemoryResponses.CreateRow,
            AP01PlayerMemoryResponses.CreateWriteSuccess,
            (r, row, a, id) => responses.Register(r, row, a, id, false), responses.Revoke,
            UserInfo.TryLoadGameData,
            () => { UserInfo.ApplyDailyWeeklyResetIfNeeded(); return UserInfo.GetSaveUserData(); },
            () => Resources.LoadAll<StaffData>("StaffData"),
            () => UserInfo.IsFirstTutorialClear && !UserInfo.IsTutorialStart);
        foreach (EStage stage in new[] { EStage.Stage1, EStage.Stage2, EStage.Stage3 })
        {
            // StageInfo is the game's own fresh initial state, not a copied user save.
            var initialStage = slot == null ? UserInfo.PlayerApParamObject(new StageInfo().SaveData().GetParam())
                : (JObject)((JObject)slot["stage" + ((int)stage + 1)]).DeepClone();
            var transport = new AP01PlayerStageMemoryTransport(contract.Owner, stage, account,
                "stage-" + Guid.NewGuid().ToString("N"), initialStage, Current,
                UserInfo.PlayerApParamObject, AP01PlayerMemoryResponses.CreateRow,
                AP01PlayerMemoryResponses.CreateWriteSuccess,
                (r, row, a, id) => responses.Register(r, row, a, id, true), responses.Revoke,
                UserInfo.ApplyLoadedStageData, UserInfo.CaptureStageStaffRuntimeSnapshot);
            createdStages.Add(transport);
        }
        stages = new AP01PlayerStageMemoryRouter(createdStages[0], createdStages[1], createdStages[2], Current);
        Backend = BackendManager.CreateQaPlayerOwner(contract, game, stages, responses, Current,
            ReadUtc, UserInfo.StaffPurchaseWallet,
            candidates => Payments != null ? Payments.DrawStaff(candidates) : throw new InvalidOperationException("QA commerce is not prepared."),
            execution => { if (Payments == null) throw new InvalidOperationException("QA commerce is not prepared."); Payments.OnStaffCommitted(execution); });
        liveness.EstablishOwner();
    }

    // Four rows are copied under the same still-current synthetic owner. The
    // caller must independently establish save completion and consistency.
    internal JObject SnapshotForSlot()
    {
        if (!restored || !Current() || game == null || createdStages.Count != 3)
            throw new InvalidOperationException("The synthetic session is not available for slot capture.");
        var result = new JObject { ["game"] = game.SnapshotForSlot(),
            ["stage1"] = createdStages[0].SnapshotForSlot(), ["stage2"] = createdStages[1].SnapshotForSlot(),
            ["stage3"] = createdStages[2].SnapshotForSlot() };
        if (Payments != null) result["qaCommerce"] = Payments.CaptureForSlot();
        else if (savedCommerce != null) result["qaCommerce"] = savedCommerce.DeepClone();
        if (!Current()) throw new InvalidOperationException("The synthetic session changed during slot capture.");
        return result;
    }

    // This runs the existing authentication-generation and restore flow with a
    // local synthetic response only. It must be called after Player protections.
    internal void RestoreAndLoadStages()
    {
        if (!Current() || Backend == null) throw new InvalidOperationException("QA memory session is not current.");
        var attempt = Backend.BeginGameDataAuthentication(GameDataAuthenticationKind.Guest);
        var authentication = Backend.CreateQaAuthenticationResponse(attempt);
        if (!Backend.CompleteGameDataAuthentication(attempt, authentication))
            throw new InvalidOperationException("Synthetic authentication generation was rejected.");
        bool completed = false, ready = false;
        Backend.GetAndRestoreGameDataAsync((query, result) =>
        {
            if (!Current()) return;
            // A newly created game row may require the game's existing staff
            // migration from its three Stage rows before it becomes fully ready.
            completed = true; ready = result != null && result.CanContinueLegacy;
        }, state => { if (Current()) completed = true; });
        if (!completed || !ready) throw new InvalidOperationException("Synthetic GameData restore did not complete as ready.");
        Backend.LoadAllStageData(false);
        var collection = Backend.StageMigrationCollection;
        if (collection == null || collection.Applications.Count != 3)
            throw new InvalidOperationException("All three synthetic Stage rows were not applied.");
        foreach (var application in collection.Applications)
            if (application.Status != StaffStageApplicationStatus.Succeeded)
                throw new InvalidOperationException("A synthetic Stage row failed to apply.");
        if (Backend.StaffRuntime.Mode != StaffAccountRuntimeMode.Common)
            throw new InvalidOperationException("Synthetic staff migration has not completed.");
        restored = true;
    }

    public void Dispose()
    {
        if (thread != System.Threading.Thread.CurrentThread.ManagedThreadId) throw new InvalidOperationException("QA session cleanup requires its owner thread.");
        if (disposed) return;
        Payments?.Dispose();
        closing = true;
        var errors = new List<Exception>();
        try { game?.Dispose(); } catch (Exception e) { errors.Add(e); }
        foreach (var stage in createdStages)
        {
            try
            {
                if (cleanupAttempted && stage.UnrevokedResponseCount != 0) stage.RetryPendingRevocations();
                else stage.Dispose();
            }
            catch (Exception e) { errors.Add(e); }
        }
        cleanupAttempted = true;
        // Keep the registry bound and the manager retained if any revocation is
        // incomplete: a stale response must never reach a fallback reader.
        if (errors.Count != 0) throw new AggregateException("QA memory response cleanup is incomplete.", errors);
        if (Backend != null) { Backend.DestroyQaPlayerOwner(); Backend = null; }
        if (responsesBound) { responses.Unbind(); responsesBound = false; }
        responses = null;
        disposed = true;
    }
}
#endif
