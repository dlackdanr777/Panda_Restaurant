#if PANDA_QA_PLAYER
using System;
using System.Collections.Generic;
using BackEnd;
using UnityEngine;

namespace Muks.BackEnd
{
    public partial class BackendManager
    {
        private bool _qaOfflineOwner;
        private bool _qaOwnerClosing;
        // Do not call _qaOwnerCurrent here: the session uses this property to
        // evaluate that very callback, so doing so would recurse.
        internal bool QaOwnerPublished => _qaOfflineOwner && !_qaOwnerClosing
            && !_destroyCleanupDone && ReferenceEquals(_instance, this);
        private Func<bool> _qaOwnerCurrent;
        private Func<DateTime> _qaUtcClock;
        private readonly AP01QaOwnerCleanup _qaOwnerCleanup = new AP01QaOwnerCleanup();
        private bool _qaHostDestroyRequested;
        private GameDataAuthenticationAttempt _qaExpectedAuthentication;
        private BackendReturnObject _qaExpectedAuthenticationResponse;
        private string _qaExpectedAuthenticationStatus, _qaExpectedAuthenticationRaw;

        internal BackendReturnObject CreateQaAuthenticationResponse(GameDataAuthenticationAttempt attempt)
        {
            if (!_qaOfflineOwner || _qaOwnerCurrent == null || !_qaOwnerCurrent()
                || attempt == null || !ReferenceEquals(_authenticationInFlight, attempt)
                || !GameDataRestore.IsCurrentAuthentication(attempt) || _qaExpectedAuthenticationResponse != null)
                throw new InvalidOperationException("Current synthetic authentication attempt is required.");
            var response = AP01PlayerMemoryResponses.CreateAuthenticationSuccess();
            if (!_qaOwnerCurrent()) throw new InvalidOperationException("QA owner changed during authentication response creation.");
            _qaExpectedAuthentication = attempt;
            _qaExpectedAuthenticationResponse = response;
            _qaExpectedAuthenticationStatus = response.GetStatusCode();
            _qaExpectedAuthenticationRaw = response.GetReturnValue();
            return response;
        }

        // Creating the memory owner requires verified build preconditions;
        // gameplay remains blocked until restore and owner binding complete.
        internal static BackendManager CreateQaPlayerOwner(AP01QaPlayerContract contract,
            AP01PlayerGameMemoryTransport game, AP01PlayerStageMemoryRouter stage,
            AP01PlayerMemoryResponses responses, Func<bool> current, Func<DateTime> utcClock,
            IStaffPurchaseWallet wallet, Func<IReadOnlyList<GachaData>, GachaStaffData> draw,
            Action<StaffGachaPurchaseExecution> effects)
        {
            if (contract == null || contract.BuildPreconditionsDecision() != AP01QaPlayerContract.Decision.Allowed)
                throw new InvalidOperationException("QA Player protection is not verified.");
            if (game == null || stage == null || responses == null || current == null || utcClock == null
                || wallet == null || draw == null || effects == null || !current()
                || !ReferenceEquals(contract.Owner, game.OwnerIdentity)
                || !ReferenceEquals(contract.Owner, stage.OwnerIdentity)
                || !ReferenceEquals(contract.Owner, responses.OwnerIdentity)
                || !string.Equals(game.AccountIdentity, stage.AccountIdentity, StringComparison.Ordinal)
                || !ReferenceEquals(responses, AP01PlayerMemoryResponses.Active))
                throw new InvalidOperationException("The complete current QA memory owner is required.");
            if (_instance != null) throw new InvalidOperationException("An existing BackendManager cannot be taken over.");
            var host = new GameObject("QA memory BackendManager");
            host.SetActive(false);
            BackendManager owner = null;
            try
            {
                owner = host.AddComponent<BackendManager>();
                owner._qaOfflineOwner = true;
                owner._qaOwnerCurrent = current;
                owner._qaUtcClock = utcClock;
                owner._gameDataTransport = game;
                owner._stageDataTransport = stage;
                owner._firstTutorialState = new UserFirstTutorialState();
                // Only the current synthetic Player owner may use the game's real
                // quest/ownership state. The normal quest admission and receipt
                // checks remain authoritative; no quest ID or grant bit is supplied.
                owner._questStaffTutorialState = new QaQuestStaffState(current);
                owner._firstTutorialStageTransport = new AP01PlayerTutorialStageTransport(stage, current);
                owner._attendanceState = new AP01PlayerAttendanceState(new UserAttendanceState(), current);
                owner._staffPurchaseWallet = wallet;
                owner.StaffPurchaseDraw = draw;
                owner.StaffPurchaseCommittedEffects = effects;
                bool memoryInitialized = false;
                var settings = new GameDataSdkRetrySettings(typeof(Backend).Assembly.GetName().Version, false, false, true);
                GameDataSdkInitializationPolicy.ObserveInitialization(() => settings, () => memoryInitialized,
                    () => { memoryInitialized = true; return new GameDataRawResponse(true, "200", null, "QA memory transport"); },
                    out owner._gameDataInitializationPolicy);
                if (owner._gameDataInitializationPolicy == null || !owner._gameDataInitializationPolicy.IsSupported || !current())
                    throw new InvalidOperationException("QA memory initialization policy is unsupported or no longer current.");
                _instance = owner;
                host.SetActive(true);
                if (!current() || !ReferenceEquals(_instance, owner)) throw new InvalidOperationException("QA owner changed during creation.");
                // The explicit QA owner must outlive the launch and intro
                // scenes; its existing explicit cleanup still destroys it.
                DontDestroyOnLoad(host);
                return owner;
            }
            catch
            {
                if (ReferenceEquals(_instance, owner)) _instance = null;
                if (host != null) { if (Application.isPlaying) Destroy(host); else DestroyImmediate(host); }
                throw;
            }
        }

        private sealed class QaQuestStaffState : IQuestStaffTutorialState
        {
            private readonly Func<bool> current;
            private readonly UserQuestStaffTutorialState state = new UserQuestStaffTutorialState();
            internal QaQuestStaffState(Func<bool> current)
            { this.current = current ?? throw new ArgumentNullException(nameof(current)); }
            public QuestStaffTutorialMemory Read()
            {
                if (!current()) throw new InvalidOperationException("The QA quest staff owner is no longer current.");
                return state.Read();
            }
            public bool TryCommit(QuestStaffTutorialMemory expected, int grantedMask, out string error)
            {
                if (!current()) { error = "The QA quest staff owner is no longer current."; return false; }
                return state.TryCommit(expected, grantedMask, out error);
            }
            public void NotifyStaffAdded() { if (current()) state.NotifyStaffAdded(); }
        }

        internal void DestroyQaPlayerOwner()
        {
            if (!_qaOfflineOwner) throw new InvalidOperationException("Only the explicitly owned QA BackendManager can be destroyed here.");
            GameObject host = gameObject;
            if (!_destroyCleanupDone) OnDestroy();
            if (!_destroyCleanupDone || !_qaOwnerCleanup.Completed)
                throw new InvalidOperationException("QA BackendManager cleanup is incomplete.");
            if (!_qaHostDestroyRequested)
            {
                if (host != null) { if (Application.isPlaying) Destroy(host); else DestroyImmediate(host); }
                _qaHostDestroyRequested = true;
            }
        }
    }
}
#endif
