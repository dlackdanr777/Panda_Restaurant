#if PANDA_QA_PLAYER
using BackEnd;
using LitJson;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Data;
using UnityEngine;

namespace Muks.BackEnd
{
    /// <summary>서버와의 연결 상태을 확인 하는 열거형</summary>
    public enum BackendState
    {
        NotSave,
        NotLogin,
        Failure,
        Maintainance,
        Retry,
        Success,
        Indeterminate,
    }

    internal enum BackendRetryPolicy { Default, SingleWrite }

    /// <summary>GameData SDK boundary. Tests inject a memory fake without constructing/initializing a Unity singleton.</summary>
    public interface IGameDataBackendTransport
    {
        bool LoggedIn { get; }
        bool NativeLoggedIn { get; }
        string AccountInDate { get; }
        void Get(string accountInDate, Action<BackendReturnObject> callback);
        void Insert(Param values, Action<BackendReturnObject> callback);
        void Update(GameDataSaveTarget target, Param values, Action<BackendReturnObject> callback);
        Param LatestValues();
        bool GameplaySaveAllowed { get; }
        IReadOnlyList<StaffData> ReadCatalog();
        bool Restore(BackendReturnObject response);
        Param InitialValues();
    }

    /// <summary>Existing Stage reads and legacy application boundary; no migration writes.</summary>
    public interface IStageDataLoadTransport
    {
        void Get(EStage stage, string accountInDate, Func<bool> isCurrent, Action<BackendReturnObject> callback);
        BackendReturnObject Get(EStage stage, string accountInDate, Func<bool> isCurrent);
        bool Apply(EStage stage, BackendReturnObject response, Func<bool> isCurrent, bool asynchronous);
        StaffStageRuntimeSnapshot ReadStaff(EStage stage);
    }

    /// <summary>뒤끝과 연동할 수 있게 해주는 싱글톤 클래스</summary>
    public partial class BackendManager : MonoBehaviour
    {
        public static event Action OnGuestSignupHandler;
        public static event Action OnGuestLoginHandler;
        public static event Action<BackendReturnObject> OnInsertGameDataHandler;

        public static event Action OnPauseHandler;
        public static event Action OnResumeHandler;
        public static event Action OnExitHandler;

        public static BackendManager Instance
        {
            get
            {
#if PANDA_QA_PLAYER
                // The only eligible instance is the explicitly installed QA memory owner.
                if (_instance != null && _instance._qaOfflineOwner && !_instance._destroyCleanupDone
                    && _instance._qaOwnerCurrent != null && _instance._qaOwnerCurrent()) return _instance;
                throw new InvalidOperationException("QA Player backend owner is unavailable.");
#else
                if (_instance == null)
                {
#if UNITY_EDITOR
                    if (CustomerPartyManualPlayBootstrap.Active || CustomerPartyManualPlayBootstrap.ApProtectionRequired)
                        throw new InvalidOperationException("Manual Play has no memory Backend owner; online fallback is blocked.");
#endif
                    GameObject obj = new GameObject("BackendManager");
                    _instance = obj.AddComponent<BackendManager>();
                    if (Application.isPlaying)
                        DontDestroyOnLoad(obj);
                }

                return _instance;
#endif
            }
        }

        private static BackendManager _instance;
        // Runtime callback guards must never create an SDK owner just to check its lifetime.
        internal static BackendManager ExistingInstance => _instance;

#if UNITY_EDITOR
        // Never serialized into a Scene/Prefab or available in a player build. This owner is not Instance.
        [NonSerialized] private bool _editorOfflineOwner;
        private static bool _creatingEditorOfflineOwner;
        private static GameObject _editorOfflineHostBeingCreated;
        public bool IsEditorOfflineOwner => _editorOfflineOwner;
        private Func<DateTime> _editorOfflineUtcClock;
        public void SetEditorOfflineUtcClock(Func<DateTime> clock)
        {
            if (!_editorOfflineOwner || clock == null)
                throw new InvalidOperationException("An owned offline Editor session and explicit clock are required.");
            _editorOfflineUtcClock = clock;
        }

        /// <summary>
        /// A real detached owner, fully injected before activation/Awake. Its synthetic memory-transport
        /// policy is not evidence of actual SDK initialization. Production singleton/settings are untouched.
        /// </summary>
        public static BackendManager CreateEditorOfflineOwner(IGameDataBackendTransport game,
            IStageDataLoadTransport stage, IStaffPurchaseWallet wallet,
            Func<IReadOnlyList<GachaData>, GachaStaffData> draw,
            Action<StaffGachaPurchaseExecution> effects)
        {
#if PANDA_QA_PLAYER
            // The QA Player branch intentionally has no verified owner lifecycle.
            // Reject before creating a host, assigning transports, or touching static state.
            throw new InvalidOperationException("Editor offline owner is unavailable under the QA Player symbol.");
#else
            if (game == null || stage == null || wallet == null || draw == null || effects == null)
                throw new ArgumentNullException("All offline owner dependencies must be provided.");
            if (_creatingEditorOfflineOwner) throw new InvalidOperationException("Offline owner creation is already in progress.");
            var host = new GameObject("StaffGacha Offline Backend") { hideFlags = HideFlags.HideAndDontSave };
            host.SetActive(false);
            _creatingEditorOfflineOwner = true;
            _editorOfflineHostBeingCreated = host;
            try
            {
                var owner = host.AddComponent<BackendManager>();
                owner._editorOfflineOwner = true;
                owner._gameDataTransport = game;
                owner._stageDataTransport = stage;
                owner._staffPurchaseWallet = wallet;
                owner.StaffPurchaseDraw = draw;
                owner.StaffPurchaseCommittedEffects = effects;
                bool memoryTransportInitialized = false;
                var settings = new GameDataSdkRetrySettings(typeof(Backend).Assembly.GetName().Version, false, false, true);
                GameDataSdkInitializationPolicy.ObserveInitialization(() => settings, () => memoryTransportInitialized,
                    () => { memoryTransportInitialized = true; return new GameDataRawResponse(true, "200", null, "Offline memory transport"); },
                    out owner._gameDataInitializationPolicy);
                if (owner._gameDataInitializationPolicy == null || !owner._gameDataInitializationPolicy.IsSupported)
                    throw new InvalidOperationException("The installed SDK version is unsupported by this offline exercise.");
                host.SetActive(true);
                return owner;
            }
            catch
            {
                // This host belongs solely to this factory, never to the production scene or singleton.
                if (Application.isPlaying) Destroy(host); else DestroyImmediate(host);
                throw;
            }
            finally { _editorOfflineHostBeingCreated = null; _creatingEditorOfflineOwner = false; }
#endif
        }

        /// <summary>Owner-lifetime cleanup only. EditMode may not invoke MonoBehaviour.OnDestroy.</summary>
        public void DestroyEditorOfflineOwner()
        {
            if (!_editorOfflineOwner) throw new InvalidOperationException("Only a detached offline Editor owner can be disposed here.");
            if (this == null || _destroyCleanupDone) return;
            GameObject host = gameObject;
            OnDestroy(); // Invalidates evidence and releases owned display data; never clears target locks.
            if (Application.isPlaying) Destroy(host); else DestroyImmediate(host);
        }
#endif

        private bool IsOfflineOwner
        {
            get
            {
#if PANDA_QA_PLAYER && !UNITY_EDITOR
                return _qaOfflineOwner;
#elif UNITY_EDITOR
                return _editorOfflineOwner;
#else
                return false;
#endif
            }
        }
        private bool SavingEnabledForOwner => !IsSessionExpiryBlocked && (IsOfflineOwner || _isSaveEnabled);
        private void RequireLiveBackendOwner()
        {
#if PANDA_QA_PLAYER
            // This isolated QA source cannot create or use an operating-service transport.
            // A separate explicitly owned memory transport must be injected; none is implied here.
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else
#if UNITY_EDITOR
            // This persists for the complete AP-owned lifecycle, including a lost owner.
            // Memory transports do not enter this live SDK path.
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Backend.LiveOwner");
#endif
            if (IsOfflineOwner) throw new InvalidOperationException("This Editor owner permits injected memory transport only.");
#endif
        }

        // 저장 가능 상태를 추적하는 플래그
        private static bool _isSaveEnabled = true;
        public static bool IsSaveEnabled => _isSaveEnabled && !IsSessionExpired;

        /// <summary>이 값이 참일 때만 서버에 정보를 보냅니다.(로그인 실패인데 정보를 보내면 서버 정보가 초기화)</summary> 
        private bool _isLogin = false;
        public bool IsLogin => _isLogin;

        private bool _isLoaded = false;
        public bool IsLoaded => _isLoaded;

        // 실제 초기화 경계에서 얻은 증거만 보관한다. Inspector의 현재 값으로 대체하지 않는다.
        private GameDataSdkInitializationPolicy _gameDataInitializationPolicy;

        // DontDestroyOnLoad 수명: 씬 해제와 계정/조회 세대 무효화는 별개이다.
        private GameDataRestoreContext _gameDataRestoreContext;
        private GameDataAuthenticationAttempt _authenticationInFlight;
        private IGameDataBackendTransport _gameDataTransport;
        private GameDataSaveCoordinator _gameDataSaveCoordinator;
        private GameDataRestoreQuery _gameDataSaveQuery;
        private StaffAccountRuntime _staffAccountRuntime;
        private Func<bool> _gameDataGameplayGate;
        private IStageDataLoadTransport _stageDataTransport;
        private StaffStageMigrationCollection _stageMigrationCollection;
        private long _stageRoundSerial;
        private List<StaffMigrationExecution> _staffMigrationExecutions;
        public StaffMigrationExecution CurrentStaffMigrationExecution { get; private set; }
        public IReadOnlyList<StaffMigrationExecution> StaffMigrationExecutions =>
            (_staffMigrationExecutions ?? (_staffMigrationExecutions = new List<StaffMigrationExecution>())).AsReadOnly();
        public event Action<StaffMigrationExecution> StaffMigrationCompleted;
        public bool IsStaffMigrationProtected =>
            GameDataSaveCoordinator.IsStaffMigrationTargetProtected(GameDataRestore.LegacyTarget);
        public bool IsStaffPurchaseProtected =>
            GameDataSaveCoordinator.IsStaffPurchaseTargetProtected(GameDataRestore.LegacyTarget);
        public bool IsStaffMutationProtected => IsStaffMigrationProtected || IsStaffPurchaseProtected || IsFirstTutorialProtected || IsQuestStaffGrantProtected || IsGachaEconomyProtected;
        private bool _startingStaffPurchase;
        private List<StaffGachaPurchaseExecution> _staffPurchaseExecutions;
        private IStaffPurchaseWallet _staffPurchaseWallet;
        public IStaffPurchaseWallet StaffPurchaseWallet
        {
            get => _staffPurchaseWallet ?? (IsOfflineOwner
                ? throw new InvalidOperationException("Offline purchase wallet is missing.") : UserInfo.StaffPurchaseWallet);
            set => _staffPurchaseWallet = value;
        }
        // Same runtime boundary, deterministic selector injection only for isolated tests. No test UI bypass.
        public Func<IReadOnlyList<GachaData>, GachaStaffData> StaffPurchaseDraw { get; set; }
        public Action<StaffGachaPurchaseExecution> StaffPurchaseCommittedEffects { get; set; }
#if UNITY_EDITOR
        // Optional isolated QA restriction only. True still requires every production check below.
        // Read-only/idempotent: both button readiness and actual acceptance consult this before reserving/drawing.
        public Func<StaffGachaPurchaseType, bool> EditorStaffPurchaseAdmission { get; set; }
#endif
        public StaffGachaPurchaseExecution CurrentStaffPurchaseExecution { get; private set; }
        public StaffGachaPurchaseExecution LastCompletedStaffPurchaseExecution { get; private set; }
        public event Action<StaffGachaPurchaseExecution> StaffPurchaseCompleted;
        public StaffStageMigrationCollection StageMigrationCollection
        {
            get { _stageMigrationCollection?.RefreshValidity(); return _stageMigrationCollection; }
        }
        // Point-in-time validation only. Neither method saves, re-queries nor switches staff ownership.
        public StaffMigrationPreparationResult PrepareStaffMigration() => _stageMigrationCollection == null
            ? new StaffMigrationPreparationResult(StaffMigrationPreparationStatus.NotStarted,
                error: "현재 Stage 수집 회차가 없습니다.")
            : _stageMigrationCollection.PrepareMigration();
        public StaffMigrationPreparationResult RevalidateStaffMigration(StaffMigrationPreparation preparation) =>
            _stageMigrationCollection == null
                ? new StaffMigrationPreparationResult(StaffMigrationPreparationStatus.NotStarted,
                    error: "현재 Stage 수집 회차가 없습니다.")
                : _stageMigrationCollection.RevalidateMigration(preparation);
        private IStageDataLoadTransport StageDataTransport => _stageDataTransport ??
            (IsOfflineOwner ? throw new InvalidOperationException("Offline Stage transport is missing.")
                : (_stageDataTransport = new SdkStageDataLoadTransport(this)));
        public GameDataSaveCoordinator CurrentGameDataSaveCoordinator => _gameDataSaveCoordinator;
        // The runtime rechecks the current restore/query on every access; old account values are not reused.
        public StaffAccountRuntime StaffRuntime => _staffAccountRuntime ??
            (_staffAccountRuntime = new StaffAccountRuntime(() => GameDataRestore.Result,
                () => GameDataRestore.LegacyQuery, CanChangeStaffRuntime, () => GameDataTransport.ReadCatalog(),
                () => IsStaffMutationProtected));
        private IGameDataBackendTransport GameDataTransport => _gameDataTransport ??
            (IsOfflineOwner ? throw new InvalidOperationException("Offline GameData transport is missing.")
                : (_gameDataTransport = new SdkGameDataBackendTransport(this)));

        private sealed class SdkGameDataBackendTransport : IGameDataBackendTransport
        {
            private readonly BackendManager _owner;
            public SdkGameDataBackendTransport(BackendManager owner) {
#if UNITY_EDITOR || PANDA_QA_PLAYER
                owner.RequireLiveBackendOwner();
#endif
                _owner = owner;
            }
            public bool LoggedIn
            {
                get {
#if PANDA_QA_PLAYER
                    _owner.RequireLiveBackendOwner();
#endif
                    return _owner._isLogin && Backend.IsLogin;
                }
            }
            public bool NativeLoggedIn
            {
                get {
#if PANDA_QA_PLAYER
                    _owner.RequireLiveBackendOwner();
#endif
                    return Backend.IsLogin;
                }
            }
            public string AccountInDate
            {
                get
                {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

#if UNITY_EDITOR || PANDA_QA_PLAYER
                    // A cached live transport may outlast the point where the AP fence is armed.
                    _owner.RequireLiveBackendOwner();
#endif
                    return Backend.UserInDate;
                
#endif
        }
            }
            public void Get(string accountInDate, Action<BackendReturnObject> callback)
            {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

#if UNITY_EDITOR || PANDA_QA_PLAYER
                _owner.RequireLiveBackendOwner();
#endif
                var where = new Where();
                where.Equal("owner_inDate", accountInDate);
                Backend.GameData.Get("GameData", where, bro => callback(bro));
            
#endif
        }
            public void Insert(Param values, Action<BackendReturnObject> callback)
            {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

#if UNITY_EDITOR || PANDA_QA_PLAYER
                _owner.RequireLiveBackendOwner();
#endif
                Backend.GameData.Insert("GameData", values, bro => callback(bro));
            
#endif
        }
            public void Update(GameDataSaveTarget target, Param values, Action<BackendReturnObject> callback)
            {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

#if UNITY_EDITOR || PANDA_QA_PLAYER
                _owner.RequireLiveBackendOwner();
#endif
                Backend.GameData.UpdateV2("GameData", target.RowInDate, target.AccountInDate, values, bro => callback(bro));
            
#endif
        }
            public Param LatestValues()
            {
#if PANDA_QA_PLAYER
                _owner.RequireLiveBackendOwner();
#endif
                UserInfo.ApplyDailyWeeklyResetIfNeeded();
                return UserInfo.GetSaveUserData();
            }
            public bool GameplaySaveAllowed { get {
#if PANDA_QA_PLAYER
                _owner.RequireLiveBackendOwner();
#endif
                return UserInfo.IsFirstTutorialClear && !UserInfo.IsTutorialStart;
            } }
            public IReadOnlyList<StaffData> ReadCatalog() {
#if PANDA_QA_PLAYER
                _owner.RequireLiveBackendOwner();
#endif
                return Resources.LoadAll<StaffData>("StaffData");
            }
            public bool Restore(BackendReturnObject response) {
#if PANDA_QA_PLAYER
                _owner.RequireLiveBackendOwner();
#endif
                return UserInfo.TryLoadGameData(response);
            }
            public Param InitialValues() {
#if PANDA_QA_PLAYER
                _owner.RequireLiveBackendOwner();
#endif
                return LoadUserData.CreateInitialGameData(_owner.ServerTime);
            }
        }

        private sealed class SdkStageDataLoadTransport : IStageDataLoadTransport, IStageDataWriteTransport
        {
            private readonly BackendManager _owner;
            public SdkStageDataLoadTransport(BackendManager owner) {
#if UNITY_EDITOR || PANDA_QA_PLAYER
                owner.RequireLiveBackendOwner();
#endif
                _owner = owner;
            }
            public void Get(EStage stage, string accountInDate, Func<bool> isCurrent,
                Action<BackendReturnObject> callback)
            {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

#if PANDA_QA_PLAYER
                _owner.RequireLiveBackendOwner();
#endif
                if (!isCurrent()) return;
                var where = new Where();
                where.Equal("owner_inDate", accountInDate);
                BackendReturnObject lastResponse = null;
                GameDataRestoreQuery query = _owner.GameDataRestore.LegacyQuery;
                long round = _owner._stageRoundSerial;
                _owner.ProcessBackendAPI(stage + "Data 데이터 조회", next =>
                {
                    if (!isCurrent()) return; // Includes delayed popup/automatic read retries.
                    Backend.GameData.Get(stage + "Data", where, bro =>
                    {
                        if (!isCurrent()) return; // Before HandleError/retry/legacy application.
                        lastResponse = bro;
                        next(bro);
                    });
                }, bro => { if (isCurrent()) callback(bro); },
                state =>
                {
                    if (!isCurrent()) return;
                    callback(lastResponse);
                    // A terminal response cannot be replaced in the same collection. An explicit UI retry
                    // starts a fresh all-Stage round, retaining the existing read retry affordance.
                    _owner.SetPopupButton1("재시도", () => _owner.RetryStageCollection(query, round));
                });
            
#endif
        }
            public BackendReturnObject Get(EStage stage, string accountInDate, Func<bool> isCurrent)
            {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

#if PANDA_QA_PLAYER
                _owner.RequireLiveBackendOwner();
#endif
                if (!isCurrent()) return null;
                var where = new Where();
                where.Equal("owner_inDate", accountInDate);
                return _owner.ProcessBackendAPISync(stage + "Data 데이터 조회",
                    () => Backend.GameData.Get(stage + "Data", where), isCurrent: isCurrent);
            
#endif
        }
            public bool Apply(EStage stage, BackendReturnObject response, Func<bool> isCurrent, bool asynchronous) {
#if PANDA_QA_PLAYER
                _owner.RequireLiveBackendOwner();
#endif
                return UserInfo.ApplyLoadedStageData(stage, response, isCurrent, asynchronous);
            }
            public StaffStageRuntimeSnapshot ReadStaff(EStage stage) {
#if PANDA_QA_PLAYER
                _owner.RequireLiveBackendOwner();
#endif
                return UserInfo.CaptureStageStaffRuntimeSnapshot(stage);
            }
            public void ReadForSave(EStage stage, string account, Func<bool> current, bool asynchronous, Action<BackendReturnObject> reply)
            {
#if UNITY_EDITOR || PANDA_QA_PLAYER
                _owner.RequireLiveBackendOwner();
#endif
                _owner.ReadStageForSave(stage, account, current, asynchronous, reply);
            }
            public void Update(EStage stage, string account, string row, Func<Param> latestValues,
                Func<bool> current, bool asynchronous, Action<BackendReturnObject> reply)
            {
#if UNITY_EDITOR || PANDA_QA_PLAYER
                _owner.RequireLiveBackendOwner();
#endif
                _owner.WriteStageValues(stage, account, row, latestValues, current, asynchronous, reply);
            }
        }

        // The existing initialization creates/queries Stage1, Stage2 and Stage3, regardless of unlock state.
        // Single-stage reloads start a separate round; they never borrow the other stages from an older round.
        public void LoadAllStageData(bool asynchronous)
        {
            StaffStageMigrationCollection collection = BeginStageCollection();
            if (collection == null) return;
            foreach (EStage stage in collection.RequiredStages) LoadStageData(collection, stage, asynchronous);
        }
        public void LoadStageData(EStage stage, bool asynchronous)
        {
            if (stage < EStage.Stage1 || stage >= EStage.Length) return;
            StaffStageMigrationCollection collection = BeginStageCollection();
            if (collection != null) LoadStageData(collection, stage, asynchronous);
        }
        internal void RetryStageCollection(GameDataRestoreQuery query, long round)
        {
            if (round != _stageRoundSerial || !GameDataRestore.IsCurrent(query)
                || !ReferenceEquals(GameDataRestore.LegacyQuery, query)) return;
            LoadAllStageData(true);
        }
        private StaffStageMigrationCollection BeginStageCollection()
        {
            long round = _stageRoundSerial = unchecked(_stageRoundSerial + 1);
            _stageMigrationCollection?.RefreshValidity();
            GameDataRestoreQuery query = GameDataRestore.LegacyQuery;
            GameDataSaveTarget target = GameDataRestore.LegacyTarget;
            if (!IsCurrentStageRound(query, target, round)) return null;
            bool migrationRequired = GameDataRestore.Result.Status == GameDataRestoreStatus.MigrationRequired
                && StaffRuntime.Mode != StaffAccountRuntimeMode.Common;
            var collection = new StaffStageMigrationCollection(query, round, migrationRequired,
                () => IsCurrentStageRound(query, target, round), () => GameDataTransport.ReadCatalog());
            if (!IsCurrentStageRound(query, target, round)) return null;
            collection.ConfigureRuntime(target, stage => StageDataTransport.ReadStaff(stage),
                () => GameDataTransport.ReadCatalog());
            _stageMigrationCollection = collection;
            return collection;
        }
        private bool IsCurrentStageRound(GameDataRestoreQuery query, GameDataSaveTarget target, long round) =>
            round == _stageRoundSerial && query != null && target != null && GameDataTransport.LoggedIn
            && GameDataRestore.IsCurrent(query) && ReferenceEquals(GameDataRestore.LegacyQuery, query)
            && ReferenceEquals(GameDataRestore.LegacyTarget, target);

        private void LoadStageData(StaffStageMigrationCollection collection, EStage stage, bool asynchronous)
        {
            bool handled = false;
            bool initializing = false;
            Func<bool> unchangedDestination = UserInfo.CaptureStageLoadGuard(stage);
            Func<bool> current = () => collection.RefreshValidity();
            Func<bool> canReceive = () => !handled && !initializing && current();
            void Receive(BackendReturnObject response)
            {
                if (!canReceive()) return;
                initializing = true;
                if (TryInitializeNewTutorialStage(collection, stage, response, restored => { initializing = false; Receive(restored); })) return;
                initializing = false;
                handled = true;
                // Preserve raw types/values BEFORE FlattenRows, SetData, A2 and StageInfo.LoadData.
                var raw = collection.Capture(stage, response != null && response.IsSuccess(),
                    response == null ? null : response.GetReturnValue());
                if (!current()) return;
                if (raw == null || !raw.CanApplyLegacy)
                {
                    // A rejected raw envelope never authorizes saving through an
                    // older successful load's binding for this Stage.
                    ForgetStageSaveDestination(stage);
                    return;
                }
                if (!collection.BeginApplication(stage)) return;
                _isLoaded = true;
                bool applied = false;
                string applicationError = null;
                try { if (unchangedDestination()) applied = StageDataTransport.Apply(stage, response, current, asynchronous);
                    else applicationError = "Stage changed while its load was in flight"; }
                catch (Exception) { applicationError = "기존 Stage 메모리 적용 중 예외가 발생했습니다."; }
                finally { collection.CompleteApplication(stage, applied, applicationError); }
                if (current() && ReferenceEquals(_stageMigrationCollection, collection)) TryStartStaffMigration();
            }
            if (!canReceive()) return;
            try
            {
                if (asynchronous) StageDataTransport.Get(stage, collection.Query.AccountInDate, canReceive, Receive);
                else Receive(StageDataTransport.Get(stage, collection.Query.AccountInDate, canReceive));
            }
            catch (Exception)
            {
                // A throwing/failed query is not an empty owned-staff list. No additional lookup/write.
                if (canReceive()) Receive(null);
            }
        }
        private GameDataRestoreContext GameDataRestore => _gameDataRestoreContext ??
            (_gameDataRestoreContext = new GameDataRestoreContext(
                () => GameDataTransport.LoggedIn ? GameDataTransport.AccountInDate : null));
        public GameDataRestoreEvidence RestoredGameData => GameDataRestore.Evidence;
        public GameDataRestoreResult GameDataRestoreResult => GameDataRestore.Result;

        /// <summary>
        /// Actual Stage completion invokes this entry. A queued operation stores only intent, not a prepared payload.
        /// The same round is never enqueued again, even after a rejected/unknown transmission.
        /// </summary>
        public bool TryStartStaffMigration()
        {
            StaffStageMigrationCollection collection = StageMigrationCollection;
            if (collection == null || !collection.RefreshValidity()
                || StaffRuntime.Mode != StaffAccountRuntimeMode.Legacy
                || GameDataRestore.Result.Status != GameDataRestoreStatus.MigrationRequired
                || collection.CompletedStageCount != collection.RequiredStages.Count
                || collection.Applications.Any(item => item.Status != StaffStageApplicationStatus.Succeeded)) return false;
            if (_staffMigrationExecutions == null) _staffMigrationExecutions = new List<StaffMigrationExecution>();
            var existing = _staffMigrationExecutions.FirstOrDefault(item => ReferenceEquals(item.Collection, collection));
            if (existing != null) { CurrentStaffMigrationExecution = existing; return existing.Request?.Accepted == true; }
            GameDataSaveCoordinator coordinator = GetGameDataSaveCoordinator();
            if (coordinator == null || !ReferenceEquals(collection, _stageMigrationCollection)
                || !collection.RefreshValidity()) return false;
            var operation = new StaffMigrationExecution(this, collection, coordinator, GameDataRestore.LegacyTarget);
            _staffMigrationExecutions.Add(operation); // fence before synchronous validation/SDK/observers may reenter
            CurrentStaffMigrationExecution = operation;
            operation.Enqueue();
            return operation.Request?.Accepted == true;
        }

        internal bool IsCurrentStaffMigration(StaffMigrationExecution operation) => operation != null
            && ReferenceEquals(operation.Collection, _stageMigrationCollection)
            && ReferenceEquals(operation.Query, _gameDataSaveQuery)
            && IsCurrentGameDataSaveSession(operation.Query, operation.Identity.Target)
            && operation.Collection.RefreshValidity()
            && StaffRuntime.Mode == StaffAccountRuntimeMode.Legacy;

        internal void NotifyStaffMigrationCompleted(StaffMigrationExecution operation)
        {
            if (StaffMigrationCompleted == null) return;
            foreach (Action<StaffMigrationExecution> observer in StaffMigrationCompleted.GetInvocationList())
            {
                if (!operation.IsCompleted || !IsCurrentGameDataSaveSession(operation.Query, operation.Identity.Target)) return;
                try { observer(operation); }
                catch (Exception ex) { Debug.LogWarning("[StaffMigration] Completion observer failed: " + ex.GetType().Name); }
            }
        }

        internal IReadOnlyList<StaffData> ReadStaffPurchaseCatalog() => GameDataTransport.ReadCatalog();

        /// <summary>Button readiness only; no draw, reservation or transmission. Start revalidates this state.</summary>
        public bool CanStartStaffPurchase(StaffGachaPurchaseType type, out string error)
        {
            error = null;
            if (_startingStaffPurchase) { error = "직원 뽑기를 준비하고 있습니다."; return false; }
            try { return TryGetStaffPurchaseState(type, out _, out _, out _, out _, out _, out error); }
            catch (Exception ex) { error = "구매 준비 확인 실패: " + ex.GetType().Name; return false; }
        }

        private bool TryGetStaffPurchaseState(StaffGachaPurchaseType type,
            out GameDataRestoreQuery query, out GameDataSaveTarget target, out StaffAccountSaveData source,
            out IStaffPurchaseWallet wallet, out GameDataSaveCoordinator coordinator, out string error)
        {
            query = null; target = null; source = null; wallet = null; coordinator = null; error = null;
            if (IsOfflineOwner && (StaffPurchaseDraw == null || StaffPurchaseCommittedEffects == null
                || _staffPurchaseWallet == null || _gameDataTransport == null || _stageDataTransport == null))
            { error = "Offline purchase dependencies are incomplete."; return false; }
            if (!StaffGachaPurchasePlanCalculator.TryGetPolicy(type, out int cost, out _))
            { error = "구매 종류가 잘못되었습니다."; return false; }
#if UNITY_EDITOR
            if (EditorStaffPurchaseAdmission != null && !EditorStaffPurchaseAdmission(type))
            { error = "검증 세션에서 아직 허용하지 않은 구매입니다."; return false; }
#endif
            query = GameDataRestore.LegacyQuery;
            target = GameDataRestore.LegacyTarget;
            var runtime = StaffRuntime;
            source = runtime.Snapshot;
            wallet = StaffPurchaseWallet;
            if (source == null || runtime.Mode != StaffAccountRuntimeMode.Common || !runtime.CanMutate
                || !CanSaveLegacyGameData || wallet.Diamonds < cost)
            { error = "현재 직원 뽑기를 진행할 수 없습니다. 상태와 다이아를 확인해 주세요."; return false; }
            coordinator = GetGameDataSaveCoordinator();
            if (coordinator == null || !coordinator.CanStartPurchase || !IsCurrentGameDataSaveSession(query, target))
            { error = "다른 작업이 진행 중입니다. 잠시 후 다시 시도해 주세요."; return false; }
            return true;
        }

        public bool TryStartStaffPurchase(StaffGachaPurchaseType type,
            out StaffGachaPurchaseExecution execution, out string error)
        {
            execution = null;
            error = null;
            if (_startingStaffPurchase) { error = "직원 뽑기를 준비하고 있습니다."; return false; }
            _startingStaffPurchase = true;
            try
            {
                if (!TryGetStaffPurchaseState(type, out var query, out var target, out var source,
                    out var wallet, out var coordinator, out error)) return false;
                var runtime = StaffRuntime;
                if (!StaffGachaPurchaseExecution.TryReadCandidates(ReadStaffPurchaseCatalog(), source, out _, out error)) return false;
                if (!IsCurrentGameDataSaveSession(query, target) || !ReferenceEquals(source, runtime.Snapshot)
                    || !runtime.CanMutate || !coordinator.CanStartPurchase)
                { error = "구매 확인 중 계정 또는 직원 상태가 변경되었습니다."; return false; }
                execution = new StaffGachaPurchaseExecution(this, coordinator, query, target, wallet, type);
                if (_staffPurchaseExecutions == null) _staffPurchaseExecutions = new List<StaffGachaPurchaseExecution>();
                _staffPurchaseExecutions.Add(execution);
                CurrentStaffPurchaseExecution = execution; // Before synchronous fake responses or callbacks.
                execution.Start();
                error = execution.Error;
                return execution.Request != null && execution.Request.Accepted
                    && execution.Request.Status != GameDataSaveRequestStatus.RejectedBeforeSend;
            }
            catch (Exception ex)
            { error = "구매 준비 확인 실패: " + ex.GetType().Name; return false; }
            finally { _startingStaffPurchase = false; }
        }

        internal bool IsCurrentStaffPurchase(StaffGachaPurchaseExecution operation) => operation != null
            && ReferenceEquals(CurrentStaffPurchaseExecution, operation)
            && ReferenceEquals(_gameDataSaveQuery, operation.Query)
            && IsCurrentGameDataSaveSession(operation.Query, operation.Identity.Target)
            && StaffRuntime.Mode == StaffAccountRuntimeMode.Common;

        public bool CanPresentStaffPurchase(StaffGachaPurchaseExecution operation) => operation != null
            && operation.IsCompleted && IsCurrentGameDataSaveSession(operation.Query, operation.Identity.Target)
            && StaffRuntime.Mode == StaffAccountRuntimeMode.Common;

        internal void NotifyStaffPurchaseCompleted(StaffGachaPurchaseExecution operation, IStaffPurchaseWallet wallet)
        {
            LastCompletedStaffPurchaseExecution = operation;
            void Notify(Action action)
            {
                if (!CanPresentStaffPurchase(operation)) return;
                try { action(); }
                catch (Exception ex) { operation.NotificationError = ex.GetType().Name; }
            }
            Notify(wallet.NotifyCommittedCost);
            if (StaffPurchaseCommittedEffects != null) Notify(() => StaffPurchaseCommittedEffects(operation));
            else
            {
                RequireLiveBackendOwner(); // Missing offline effects must never fall back to UserInfo/PaymentInfo.
                if (operation.Plan.AccountResult.Acquisition.NewStaffIds.Count > 0) Notify(UserInfo.OnGiveStaffEvent);
                Notify(() => UserInfo.AddUserGachaMachineCount(operation.Plan.ResultCount));
                Notify(() => PaymentInfo.AddGachaData("Normal Staff Gacha " + operation.Plan.ResultCount));
                Notify(PaymentInfo.SavePaymentData); // Separate record, not part of the GameData transaction.
            }
            // Count/reward deltas received during the request must be saved from current values, never old payloads.
            Notify(() => RequestGameDataAutosave());
            if (StaffPurchaseCompleted != null)
                foreach (Action<StaffGachaPurchaseExecution> observer in StaffPurchaseCompleted.GetInvocationList())
                    Notify(() => observer(operation));
        }

        // 읽기/대기 세션은 무효화하되 이미 보낸 작업의 대상 소유권과 미해결 기록은 유지한다.
        public void InvalidateGameDataRestore()
        {
            InvalidatePopupStoreAccount();
            InvalidateStageCollection();
            InvalidateGameDataSaveSession();
            GameDataRestore.InvalidateAccountSession();
        }
        private void InvalidateStageCollection()
        {
            _stageRoundSerial = unchecked(_stageRoundSerial + 1);
            _stageMigrationCollection?.RefreshValidity();
        }
        private void InvalidateGameDataSaveSession()
        {
            if (_gameDataSaveQuery != null) ClearEconomySession();
            _gameDataSaveCoordinator?.InvalidateSession();
            _gameDataSaveCoordinator = null;
            _gameDataSaveQuery = null;
        }
        private GameDataRestoreQuery BeginGameDataQuery()
        {
            InvalidatePopupStoreAccount();
            InvalidateStageCollection();
            InvalidateGameDataSaveSession();
            return GameDataRestore.BeginQuery();
        }
        public bool IsCurrentGameDataQuery(GameDataRestoreQuery query) => GameDataRestore.IsCurrent(query);

        public GameDataAuthenticationAttempt BeginGameDataAuthentication(GameDataAuthenticationKind kind)
        {
            if (IsSessionExpiryBlocked) return null;
            // SDK updates its shared account before callbacks. Do not overlap real authentication calls.
            if (_authenticationInFlight != null) return null;
            InvalidateStageCollection();
            InvalidateGameDataSaveSession();
            return _authenticationInFlight = GameDataRestore.BeginAuthentication(kind, GameDataTransport.NativeLoggedIn);
        }
        public bool IsCurrentGameDataAuthentication(GameDataAuthenticationAttempt attempt) =>
            GameDataRestore.IsCurrentAuthentication(attempt);
        internal long AuthenticationGeneration => GameDataRestore.AuthenticationGeneration;
        internal string CurrentDisplayAccount
        {
            get
            {
                if (IsSessionExpiryBlocked || !_isLogin || !GameDataTransport.LoggedIn) return null;
                string account = GameDataTransport.AccountInDate;
                return GameDataRestore.IsCurrentNonGuestAuthentication(account) ? account : null;
            }
        }
        internal bool IsCompletedDisplayAuthenticationCurrent(GameDataAuthenticationAttempt attempt, string account)
            => !_destroyCleanupDone && !IsSessionExpiryBlocked && _isLogin
                && GameDataRestore.IsCompletedAuthenticationCurrent(attempt, account);
        public bool ObserveGameDataAuthenticationResponse(GameDataAuthenticationAttempt attempt)
        {
            if (ReferenceEquals(_authenticationInFlight, attempt)) _authenticationInFlight = null;
            if (IsSessionExpiryBlocked) return false;
            return GameDataRestore.IsCurrentAuthentication(attempt);
        }

        // SDK 5.15 인증 후처리는 원본 gamerInDate로 UserInDate를 갱신한 뒤,
        // status/error/message만 복제한 콜백을 준다(ReturnValue는 비어 있음).
        // 콜백 직후의 SDK 계정 값과 현재 인증 시도를 묶고 인증 원문/토큰은 읽거나 보관하지 않는다.
        public bool CompleteGameDataAuthentication(GameDataAuthenticationAttempt attempt, BackendReturnObject bro)
        {
#if PANDA_QA_PLAYER
            if (!_qaOfflineOwner || _qaOwnerCurrent == null || !_qaOwnerCurrent()
                || attempt == null || !ReferenceEquals(attempt, _qaExpectedAuthentication)
                || bro == null || !ReferenceEquals(bro, _qaExpectedAuthenticationResponse)
                || !string.Equals(bro.GetStatusCode(), _qaExpectedAuthenticationStatus, StringComparison.Ordinal)
                || !string.Equals(bro.GetReturnValue(), _qaExpectedAuthenticationRaw, StringComparison.Ordinal)) return false;
            _qaExpectedAuthentication = null; _qaExpectedAuthenticationResponse = null;
            _qaExpectedAuthenticationStatus = null; _qaExpectedAuthenticationRaw = null;
#endif
            if (!ObserveGameDataAuthenticationResponse(attempt)) return false;
            string account = GameDataTransport.AccountInDate;
            _isLogin = true;
            if (!GameDataRestore.CompleteAuthentication(attempt, ToRawResponse(bro), account))
            {
                _isLogin = false;
                return false;
            }
            // A fresh authenticated session still cannot save until its own GameData restoration succeeds.
            if (!IsOfflineOwner) _isSaveEnabled = true;
            return true;
        }

        public DateTime LocalTime = DateTime.Now;

        // ServerTime 캐시 (동기 네트워크 호출 빈도 제한)
        private DateTime _cachedServerTime;
        private float _serverTimeCachedAt = -9999f;
        private const float ServerTimeCacheSeconds = 60f;

        // The QA clock is injected and read directly. There is no SDK query to poll.
        internal void PollServerClock() { }

        public bool TryGetServerUtc(out DateTime utc)
        {
            utc = default;
#if !UNITY_EDITOR
            if (!_qaOfflineOwner || _qaOwnerCurrent == null || !_qaOwnerCurrent() || _qaUtcClock == null)
                return false;
            var sample = _qaUtcClock();
            if (sample.Kind != DateTimeKind.Utc || !_qaOwnerCurrent()) return false;
            utc = sample;
            return true;
#else
            return false;
#endif
        }

        public DateTime ServerTime
        {
            get
            {
#if PANDA_QA_PLAYER && !UNITY_EDITOR
                if (!_qaOfflineOwner || _qaOwnerCurrent == null || !_qaOwnerCurrent() || _qaUtcClock == null)
                    throw new InvalidOperationException("QA Player clock owner is unavailable.");
                DateTime qaUtc = _qaUtcClock();
                if (qaUtc.Kind != DateTimeKind.Utc || !_qaOwnerCurrent()) throw new InvalidOperationException("Invalid QA Player clock.");
                return qaUtc;
#else
#if UNITY_EDITOR
                if (_editorOfflineOwner)
                {
                    if (_editorOfflineUtcClock == null) throw new InvalidOperationException("Offline UTC clock was not injected.");
                    DateTime utc = _editorOfflineUtcClock();
                    if (utc.Kind != DateTimeKind.Utc) throw new InvalidOperationException("Offline clock must return UTC.");
                    return utc;
                }
#endif
                RequireLiveBackendOwner();
                if (Time.realtimeSinceStartup - _serverTimeCachedAt < ServerTimeCacheSeconds)
                    return _cachedServerTime;

                BackendReturnObject bro = Backend.Utils.GetServerTime();

                if (bro != null && bro.IsSuccess())
                {
                    string time = bro.GetReturnValuetoJSON()["utcTime"].ToString();
                    _cachedServerTime = DateTime.Parse(time);
                    _serverTimeCachedAt = Time.realtimeSinceStartup;
                    RecordGachaEconomyServerUtc(DateTime.Parse(time, null,
                        System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal));
                    return _cachedServerTime;
                }
                else
                {
                    // 캐시된 서버 시간이 있으면 사용, 없으면 로컬 시간 반환
                    if (_serverTimeCachedAt > 0)
                    {
                        float elapsed = Time.realtimeSinceStartup - _serverTimeCachedAt;
                        return _cachedServerTime.AddSeconds(elapsed);
                    }
                    return LocalTime;
                }
#endif
            }
        }

        private void Awake()
        {
#if PANDA_QA_PLAYER
            // Do not subscribe global callbacks or publish an unowned scene component.
            if (_qaOfflineOwner && ReferenceEquals(_instance, this)) return;
            enabled = false;
            return;
#else
#if UNITY_EDITOR
            // Inactive AddComponent defers Awake; this fence also fails closed if Unity invokes it early.
            if (_editorOfflineOwner || ReferenceEquals(gameObject, _editorOfflineHostBeingCreated))
            { _editorOfflineOwner = true; return; }
            if (CustomerPartyManualPlayBootstrap.Active || CustomerPartyManualPlayBootstrap.ApProtectionRequired)
            { enabled = false; return; }
#endif
            if (_instance != null)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);
            
            // 전역 오류 처리기 설정
            SetupGlobalErrorHandler();
            
            // 초기화
            Init();
#endif
        }
        
        // 전역 예외 핸들러 설정
        private void SetupGlobalErrorHandler()
        {
            Application.logMessageReceived += HandleLog;
            Debug.Log("[BackendManager] 전역 오류 감지 시스템이 활성화되었습니다.");
        }
        
        private bool _destroyCleanupDone;
        private void OnDestroy()
        {
#if PANDA_QA_PLAYER
            if (_destroyCleanupDone) return;
            _qaOwnerClosing = true;
            if (_qaOfflineOwner)
            {
                _qaOwnerCleanup.Complete(
                    () => _gameDataSaveCoordinator?.InvalidateSession(),
                    () => _gameDataRestoreContext?.InvalidateAccountSession(),
                    () =>
                    {
                        if (_instance != null && !ReferenceEquals(_instance, this))
                            throw new InvalidOperationException("A different BackendManager owns the singleton during QA cleanup.");
                        if (ReferenceEquals(_instance, this)) _instance = null;
                        _qaOwnerCurrent = null; _qaUtcClock = null;
                        _qaExpectedAuthentication = null; _qaExpectedAuthenticationResponse = null;
                        _qaExpectedAuthenticationStatus = null; _qaExpectedAuthenticationRaw = null;
                    });
            }
            _destroyCleanupDone = true;
            return;
#else
            if (_destroyCleanupDone) return;
            _destroyCleanupDone = true;
            UnregisterSessionExpiryHandler();
            if (_expiryDisabledEventSystem != null)
            {
                _expiryDisabledEventSystem.enabled = true;
                _expiryDisabledEventSystem = null;
            }
            // 이벤트 구독 해제
            Application.logMessageReceived -= HandleLog;
            // This owner is DontDestroyOnLoad. Ordinary screen/scene closure never reaches this cleanup.
            // Keep sent financial evidence/target locks, but a destroyed owner cannot apply a late response.
            _gameDataSaveCoordinator?.InvalidateSession();
            _gameDataRestoreContext?.InvalidateAccountSession();
            _singleWriteWatches?.Clear();
            DisposeEconomy();
            if (_staffPurchaseExecutions != null)
                foreach (var purchase in _staffPurchaseExecutions) purchase.ReleaseOwnedDisplayData();
            if (_questStaffGrants != null)
                foreach (var grant in _questStaffGrants) grant.ReleaseDisplayData();
#endif
        }

        private void HandleLog(string logString, string stackTrace, LogType type)
        {
            if (IsSessionExpiryBlocked) return;
            if (type == LogType.Exception || type == LogType.Error)
            {
                bool isFatal = IsFatalError(logString);
                bool isSevere = !isFatal && IsSevereError(logString);

                if (!isFatal && !isSevere)
                    return;

                // 광고 재생 중 발생한 오류는 ad SDK 자체 오류일 수 있으므로 억제
                if (AdManager.HasInstance && AdManager.IsAdPlaying)
                {
                    Debug.LogWarning($"[BackendManager] 광고 재생 중 예외 감지 (억제됨): {logString.Substring(0, Mathf.Min(logString.Length, 120))}");
                    return;
                }

                // 오류 로그 업로드 시도 (무한 루프 방지를 위해 try-catch 사용)
                try
                {
                    LogUpload("CriticalErrorDetails",
                        $"오류: {logString}\n스택 트레이스: {stackTrace}");
                }
                catch { }

                // 게임을 중단시킬 치명적 오류(메모리 부족, 스택 오버플로우 등)만 팝업+저장 비활성화
                if (isFatal)
                {
                    string truncatedMessage = logString.Length > 100 ? logString.Substring(0, 100) + "..." : logString;

#if !UNITY_EDITOR
                    ShowPopup("알 수 없는 오류", "오류가 발생하여 게임을 종료합니다.\n게임을 재시작 해주세요.");
                    ShowPopupExitButton();
#endif

                    DisableSaving($"치명적 오류 감지: {truncatedMessage}");
                }
            }
        }

        // 즉시 게임을 중단시켜야 하는 치명적 오류 (저장 비활성화 + 팝업 표시)
        private bool IsFatalError(string errorMessage)
        {
            string[] fatalPatterns = {
                "OutOfMemoryException",
                "StackOverflowException",
                "AccessViolationException"
            };

            foreach (var pattern in fatalPatterns)
            {
                if (errorMessage.Contains(pattern))
                    return true;
            }

            return false;
        }

        // 로그 업로드는 하지만 게임 진행을 막지 않는 심각한 오류
        private bool IsSevereError(string errorMessage)
        {
            string[] severePatterns = {
                "NullReferenceException",
                "IndexOutOfRangeException",
                "ArgumentNullException",
                "MissingReferenceException",
                "KeyNotFoundException"
            };

            foreach (var pattern in severePatterns)
            {
                if (errorMessage.Contains(pattern))
                    return true;
            }

            return false;
        }
        
        // 전역 오류 플래그 관리 메서드
        public static void DisableSaving(string reason)
        {
            if (_isSaveEnabled)
            {
                _isSaveEnabled = false;
                Debug.LogError($"[BackendManager] 심각한 오류 발생으로 데이터 저장이 비활성화되었습니다! 이유: {reason}");
                
                // 안전하게 로그 업로드 시도
                try
                {
                    if (Instance != null && Instance._isLogin)
                    {
                        Instance.LogUpload("CriticalError", $"저장 기능 비활성화: {reason}");
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[BackendManager] 오류 로그 업로드 중 추가 예외 발생: {ex.Message}");
                }
            }
        }
        
        public static void EnableSaving()
        {
            if (IsSessionExpired) return;
            _isSaveEnabled = true;
            Debug.Log("[BackendManager] 데이터 저장이 다시 활성화되었습니다.");
        }
        
        private void Init()
        {
            if (IsOfflineOwner) return;
            if (IsSessionExpiryBlocked) { PresentSessionExpiry(); return; }
            // 동기식 초기화 호출
            bool isSuccess = InitializeBackend();
            if (!isSuccess)
            {
                Debug.LogError("[BackendManager] 뒤끝 초기화 실패");
            }
        }
        
        /// <summary>
        /// 뒤끝 초기화 (동기식)
        /// </summary>
        private bool InitializeBackend()
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            RequireLiveBackendOwner();
            _gameDataInitializationPolicy = null;
            try
            {
                GameDataRawResponse response = GameDataSdkInitializationPolicy.ObserveInitialization(
                    ReadGameDataSdkRetrySettings, () => Backend.IsInitialized,
                    () =>
                    {
                        // 기본 초기화를 유지해 인증/시간 제한/국가/콜백 등 기존 설정 전체가 적용되게 한다.
                        BackendReturnObject bro = Backend.Initialize();
                        return bro == null ? null : new GameDataRawResponse(
                            bro.IsSuccess(), bro.GetStatusCode(), bro.GetErrorCode(), bro.GetMessage());
                    }, out _gameDataInitializationPolicy);
                if (response != null && response.IsSuccess)
                {
                    RegisterSessionExpiryHandler(Backend.ErrorHandler);
                    Debug.Log("[BackendManager] 뒤끝 초기화 성공");
                    return true;
                }
                else
                {
                    Debug.LogError("[BackendManager] 뒤끝 초기화 실패");
                    return false;
                }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                return false;
            }
        
#endif
        }
        
        private static GameDataSdkRetrySettings ReadGameDataSdkRetrySettings()
        {
            // SDK 5.15.0의 기본 Initialize가 읽는 바로 그 Resource. 민감한 값은 읽거나 출력하지 않는다.
            var settings = Resources.Load<TheBackendSettings>("TheBackendSettings");
            return settings == null ? null : new GameDataSdkRetrySettings(typeof(Backend).Assembly.GetName().Version,
                settings.retryWhenClientRequestFailError, settings.retryWhenServerError, settings.autoRefreshToken);
        }

        #region 비동기/동기 작업 처리를 위한 공통 메서드

        private const double SingleWriteResponseTimeoutSeconds = 30;
        private sealed class SingleWriteWatch
        {
            public double MonotonicStart, WallStart;
            public Func<bool> IsCurrent;
            public Action Timeout;
            public bool Invalidated;
        }
        private List<SingleWriteWatch> _singleWriteWatches;
        private Func<double> _singleWriteMonotonicSeconds;
        private Func<double> _singleWriteWallSeconds;
        private double SingleWriteMonotonicSeconds() => _singleWriteMonotonicSeconds != null
            ? _singleWriteMonotonicSeconds() : (double)System.Diagnostics.Stopwatch.GetTimestamp() / System.Diagnostics.Stopwatch.Frequency;
        private double SingleWriteWallSeconds() => _singleWriteWallSeconds != null
            ? _singleWriteWallSeconds() : DateTime.UtcNow.Ticks / (double)TimeSpan.TicksPerSecond;

        private void PollSingleWriteResponseTimeouts()
        {
            if (_singleWriteWatches == null || _singleWriteWatches.Count == 0) return;
            foreach (var watch in _singleWriteWatches.ToArray()) PollSingleWriteResponseTimeout(watch);
        }

        private void PollSingleWriteResponseTimeout(SingleWriteWatch watch)
        {
            if (watch == null || _singleWriteWatches == null || !_singleWriteWatches.Contains(watch)) return;
            try
            {
                if (!IsSingleWriteWatchCurrent(watch)) return;
                if (SingleWriteMonotonicSeconds() - watch.MonotonicStart < SingleWriteResponseTimeoutSeconds
                    && SingleWriteWallSeconds() - watch.WallStart < SingleWriteResponseTimeoutSeconds) return;
                _singleWriteWatches.Remove(watch);
                watch.Timeout();
            }
            catch (Exception ex) { InvalidateSingleWriteWatch(watch, ex); }
        }

        private bool IsSingleWriteWatchCurrent(SingleWriteWatch watch)
        {
            if (watch == null || watch.Invalidated) return false;
            try
            {
                if (!_destroyCleanupDone && (watch.IsCurrent == null || watch.IsCurrent())) return true;
                watch.Invalidated = true;
                _singleWriteWatches?.Remove(watch);
            }
            catch (Exception ex) { InvalidateSingleWriteWatch(watch, ex); }
            return false;
        }

        private void InvalidateSingleWriteWatch(SingleWriteWatch watch, Exception ex)
        {
            if (watch.Invalidated) return;
            watch.Invalidated = true;
            _singleWriteWatches?.Remove(watch);
            Debug.LogWarning($"[BackendManager] 단발 쓰기 감시 예외: {ex.GetType().Name}");
        }

        /// <summary>
        /// 백엔드 API 호출을 처리하는 중앙 함수 (비동기)
        /// </summary>
        internal void ProcessBackendAPI(
            string operationName,
            Action<Action<BackendReturnObject>> backendFunction, 
            Action<BackendReturnObject> onSuccess = null,
            Action<BackendState> onFail = null, 
            int maxRetries = 3,
            bool usePopup = true,
            Func<bool> isCurrent = null,
            BackendRetryPolicy retryPolicy = BackendRetryPolicy.Default)
        {
            RequireLiveBackendOwner();
            if (IsSessionExpiryBlocked) return;
            if (isCurrent != null && !isCurrent()) return;
            if (!_isSaveEnabled && operationName.Contains("저장"))
            {
                Debug.LogWarning($"[BackendManager] 저장이 비활성화되어 있어 {operationName}이 중단되었습니다.");
                onFail?.Invoke(BackendState.NotSave);
                return;
            }

            // 로그인 검사 (초기화, 로그인 관련 작업은 제외)
            if (!IsLogin && !operationName.Contains("초기화") && !operationName.Contains("로그인") && !operationName.Contains("버전"))
            {
                Debug.LogError($"[BackendManager] 로그인이 필요한 작업({operationName})이 로그인 없이 시도되었습니다.");
                onFail?.Invoke(BackendState.NotLogin);
                return;
            }

            int retryCount = 0;
            bool responseClaimed = false;
            bool timedOut = false;
            SingleWriteWatch watch = null;

            void ReportFailure(BackendState state, string errorMessage, string errorCode)
            {
                if (state == BackendState.Indeterminate)
                    Debug.LogWarning($"[BackendManager] {operationName} 결과 미확정: {errorMessage}");
                else
                    Debug.LogError($"[BackendManager] {operationName} 실패: {errorMessage}");

                bool timeoutNotification = retryPolicy == BackendRetryPolicy.SingleWrite
                    && timedOut && state == BackendState.Indeterminate;
                if (timeoutNotification)
                {
                    try { onFail?.Invoke(state); }
                    catch (Exception ex) { Debug.LogWarning($"[BackendManager] {operationName} 미확정 알림 예외: {ex.GetType().Name}"); }
                }

                void ShowFailurePopup()
                {
                    ShowPopup(() => PandaEnglish.Text("backend.error.network.title", "네트워크 에러"),
                        () => PandaBackendPresentation.Failure(operationName, errorCode, state == BackendState.Indeterminate, retryPolicy == BackendRetryPolicy.Default));
                    if (retryPolicy == BackendRetryPolicy.Default)
                        SetPopupButton1("재시도", () => Send(HandleCallback));
                    else
                        SetPopupButton1("확인", () => { });
                    ShowPopupExitButton();
                }

                if (usePopup)
                {
                    if (timeoutNotification)
                    {
                        if (!IsSingleWriteWatchCurrent(watch)) return;
                        try { ShowFailurePopup(); }
                        catch (Exception ex) { Debug.LogWarning($"[BackendManager] {operationName} 미확정 팝업 예외: {ex.GetType().Name}"); }
                    }
                    else ShowFailurePopup();
                }
                if (!timeoutNotification) onFail?.Invoke(state);
            }

            void Send(Action<BackendReturnObject> callback)
            {
                // A retry or popup callback can outlive the original admission check.
                // Recheck immediately before every actual SDK dispatch.
                RequireLiveBackendOwner();
                if (IsSessionExpiryBlocked) return;
                if (isCurrent != null && !isCurrent()) return;
                if (retryPolicy == BackendRetryPolicy.Default) { backendFunction(callback); return; }
                watch = new SingleWriteWatch
                {
                    MonotonicStart = SingleWriteMonotonicSeconds(),
                    WallStart = SingleWriteWallSeconds(),
                    IsCurrent = isCurrent,
                    Timeout = () =>
                    {
                        timedOut = true;
                        ReportFailure(BackendState.Indeterminate, "응답 시간 초과", "RESPONSE_TIMEOUT");
                    }
                };
                if (_singleWriteWatches == null) _singleWriteWatches = new List<SingleWriteWatch>();
                _singleWriteWatches.Add(watch);
                try { backendFunction(callback); }
                catch (Exception ex)
                {
                    if (responseClaimed) throw;
                    Debug.LogWarning($"[BackendManager] {operationName} 전송 예외: {ex.GetType().Name}");
                    callback(null);
                }
            }

            // 콜백 처리 함수
            void HandleCallback(BackendReturnObject bro)
            {
                if (IsSessionExpiryBlocked) return;
                if (retryPolicy == BackendRetryPolicy.SingleWrite)
                {
                    PollSingleWriteResponseTimeout(watch);
                    if (!IsSingleWriteWatchCurrent(watch)) return;
                    _singleWriteWatches?.Remove(watch);
                }
                else if (isCurrent != null && !isCurrent()) return;
                if (retryPolicy == BackendRetryPolicy.SingleWrite)
                {
                    if (responseClaimed) return;
                    responseClaimed = true;
                    if (timedOut && (bro == null || !bro.IsSuccess()))
                    {
                        Debug.LogWarning($"[BackendManager] {operationName}의 지연된 비성공 응답을 확인했습니다.");
                        return;
                    }
                }
                BackendState state = HandleError(bro);
                if (IsSessionExpiryBlocked) return;
                if (retryPolicy == BackendRetryPolicy.SingleWrite && !IsSingleWriteWatchCurrent(watch)) return;
                if (retryPolicy == BackendRetryPolicy.SingleWrite && state != BackendState.Success)
                    state = ClassifySingleWriteFailure(bro, state);
                
                if (state == BackendState.Success)
                {
                    Debug.Log($"[BackendManager] {operationName} 성공");
                    onSuccess?.Invoke(bro);
                }
                else if (retryPolicy == BackendRetryPolicy.Default && state == BackendState.Retry && retryCount < maxRetries)
                {
                    retryCount++;
                    Debug.Log($"[BackendManager] {operationName} 재시도({retryCount}/{maxRetries})");
                    Send(HandleCallback);
                }
                else
                {
                    if (timedOut) return;
                    string errorMessage = bro != null ? bro.GetMessage() : "BackendReturnObject is null";
                    string errorCode = bro != null ? bro.GetErrorCode() : "NULL_RESPONSE";
                    ReportFailure(state, errorMessage, errorCode);
                }
            }
            
            // API 호출
            Send(HandleCallback);
        }

        private static BackendState ClassifySingleWriteFailure(BackendReturnObject bro, BackendState state)
        {
            if (bro == null || bro.IsClientRequestFailError() || bro.IsServerError())
                return BackendState.Indeterminate;
            string status = bro.GetStatusCode();
            if (status == "408" || status == "429" || status == "500" || status == "502" || status == "503")
                return BackendState.Indeterminate;
            return state == BackendState.Retry ? BackendState.Failure : state;
        }

        internal Func<bool> CaptureWriteSession()
        {
            var query = GameDataRestore.LegacyQuery;
            if (_destroyCleanupDone || query == null || !IsLogin || !GameDataRestore.IsCurrent(query)) return null;
            return () => !_destroyCleanupDone && IsLogin && GameDataRestore.IsCurrent(query);
        }

        private static bool IsStageDataTable(string tableId) =>
            tableId == "Stage1Data" || tableId == "Stage2Data" || tableId == "Stage3Data";

        private HashSet<Tuple<string, string>> _ordinaryUpsertInsertAttempts;
        private bool TryBeginOrdinaryUpsertInsert(string account, string tableId)
        {
            if (_ordinaryUpsertInsertAttempts == null) _ordinaryUpsertInsertAttempts = new HashSet<Tuple<string, string>>();
            return _ordinaryUpsertInsertAttempts.Add(Tuple.Create(account, tableId));
        }

        private static void NotifyOrdinaryInsert(BackendReturnObject response, Func<bool> isCurrent)
        {
            var handlers = OnInsertGameDataHandler;
            if (handlers == null) return;
            foreach (Action<BackendReturnObject> handler in handlers.GetInvocationList())
            {
                if (!isCurrent()) return;
                handler(response);
            }
        }

#if UNITY_EDITOR
        private Action<string, Param, Action<BackendReturnObject>> _editorOrdinaryInsert;
        private Action<string, Where, Action<BackendReturnObject>> _editorOrdinaryGet;
#endif
        private void SendOrdinaryGet(string tableId, Where where, Action<BackendReturnObject> callback)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

#if PANDA_QA_PLAYER
            RequireLiveBackendOwner();
#endif
#if UNITY_EDITOR
            if (_editorOrdinaryGet != null) { _editorOrdinaryGet(tableId, where, callback); return; }
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Backend.Ordinary.Get");
#endif
            Backend.GameData.Get(tableId, where, bro => callback(bro));
        
#endif
        }

        private void SendOrdinaryInsert(string tableId, Param param, Action<BackendReturnObject> callback)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

#if PANDA_QA_PLAYER
            RequireLiveBackendOwner();
#endif
#if UNITY_EDITOR
            if (_editorOrdinaryInsert != null) { _editorOrdinaryInsert(tableId, param, callback); return; }
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Backend.Ordinary.Insert");
#endif
            Backend.GameData.Insert(tableId, param, bro => callback(bro));
        
#endif
        }

        /// <summary>
        /// 백엔드 API 호출을 처리하는 중앙 함수 (동기)
        /// </summary>
        /// <param name="operationName">작업 이름</param>
        /// <param name="backendFunction">동기 백엔드 함수를 호출하는 람다식</param>
        /// <param name="maxRetries">최대 재시도 횟수</param>
        /// <param name="usePopup">실패 시 팝업 표시 여부</param>
        /// <returns>처리 결과 (백엔드 반환 객체)</returns>
        internal BackendReturnObject ProcessBackendAPISync(
            string operationName,
            Func<BackendReturnObject> backendFunction,
            int maxRetries = 3,
            bool usePopup = true,
            Func<bool> isCurrent = null,
            BackendRetryPolicy retryPolicy = BackendRetryPolicy.Default)
        {
            RequireLiveBackendOwner();
            if (IsSessionExpiryBlocked) return null;
            if (isCurrent != null && !isCurrent()) return null;
            if (!_isSaveEnabled && operationName.Contains("저장"))
            {
                Debug.LogWarning($"[BackendManager] 저장이 비활성화되어 있어 {operationName}이 중단되었습니다.");
                return null;
            }

            // 로그인 검사 (초기화, 로그인 관련 작업은 제외)
            if (!IsLogin && !operationName.Contains("초기화") && !operationName.Contains("로그인"))
            {
                Debug.LogError($"[BackendManager] 로그인이 필요한 작업({operationName})이 로그인 없이 시도되었습니다.");
                return null;
            }

            try
            {
                int retryCount = 0;
                BackendReturnObject bro = null;
                BackendState state = BackendState.Failure;
                
                do
                {
                    if (IsSessionExpiryBlocked) return null;
                    if (isCurrent != null && !isCurrent()) return null;
                    // API 호출
                    RequireLiveBackendOwner();
                    bro = backendFunction();
                    if (IsSessionExpiryBlocked) return null;
                    if (isCurrent != null && !isCurrent()) return null;
                    state = HandleError(bro);
                    if (IsSessionExpiryBlocked) return null;
                    if (retryPolicy == BackendRetryPolicy.SingleWrite && isCurrent != null && !isCurrent()) return null;
                    if (retryPolicy == BackendRetryPolicy.SingleWrite && state != BackendState.Success)
                        state = ClassifySingleWriteFailure(bro, state);

                    if (state == BackendState.Success)
                    {
                        Debug.Log($"[BackendManager] {operationName} 성공");
                        return bro;
                    }
                    else if (retryPolicy == BackendRetryPolicy.Default && state == BackendState.Retry && retryCount < maxRetries)
                    {
                        retryCount++;
                        Debug.Log($"[BackendManager] {operationName} 재시도({retryCount}/{maxRetries})");
                        continue;
                    }
                    else
                    {
                        string errorMessage = bro != null ? bro.GetMessage() : "BackendReturnObject is null";
                        string errorCode = bro != null ? bro.GetErrorCode() : "NULL_RESPONSE";
                        if (state == BackendState.Indeterminate)
                            Debug.LogWarning($"[BackendManager] {operationName} 결과 미확정: {errorMessage}");
                        else
                            Debug.LogError($"[BackendManager] {operationName} 실패: {errorMessage}");
                        
                        if (usePopup)
                        {
                            ShowPopup(() => PandaEnglish.Text("backend.error.network.title", "네트워크 에러"),
                        () => PandaBackendPresentation.Failure(operationName, errorCode, state == BackendState.Indeterminate, retryPolicy == BackendRetryPolicy.Default));
                            if (retryPolicy == BackendRetryPolicy.SingleWrite)
                                SetPopupButton1("확인", () => { });
                        }
                        
                        return bro;
                    }
                } while (state == BackendState.Retry && retryCount <= maxRetries);
                
                return bro;
            }
            catch (Exception ex)
            {
                if (IsSessionExpiryBlocked) return null;
                if (isCurrent != null && !isCurrent()) return null;
                Debug.LogException(ex);
                Debug.LogError($"[BackendManager] {operationName} 처리 중 예외 발생: {ex.Message}");
                
                if (usePopup)
                {
                    ShowPopup(() => PandaEnglish.Text("backend.error.title", "오류 발생"),
                        () => PandaBackendPresentation.Exception(operationName, ex.Message, retryPolicy == BackendRetryPolicy.SingleWrite));
                    if (retryPolicy == BackendRetryPolicy.SingleWrite)
                        SetPopupButton1("확인", () => { });
                }
                
                return null;
            }
        }

        #endregion

        #region 사용자 인증 관련 메서드 (비동기)

        /// <summary>
        /// 서버 시간을 SDK 메인 스레드 콜백으로 가져옵니다. 팝업 대기 수명은 호출자가 관리합니다.
        /// </summary>
        public void GetServerTimeAsync(Action<DateTime> onSuccess = null, Action<BackendState> onFail = null)
            => QueryServerTime(onSuccess, onFail, null);

#if UNITY_EDITOR
        private Action<Action<BackendReturnObject>> _editorServerTimeQuery = null;
#endif

        internal void QueryServerTime(Action<DateTime> onSuccess, Action<BackendState> onFail, Func<bool> isCurrent)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            RequireLiveBackendOwner();
            var query = GameDataRestore.LegacyQuery;
            string account = GameDataTransport.AccountInDate;
            bool completed = false;
            bool Current() => !completed && !_destroyCleanupDone && (isCurrent == null || isCurrent())
                && (query == null || IsCurrentGameDataQuery(query))
                && string.Equals(account, GameDataTransport.AccountInDate, StringComparison.Ordinal);
            void Fail(BackendState state)
            {
                if (!Current()) return;
                completed = true;
                onFail?.Invoke(state);
            }

            ProcessBackendAPI(
                "서버 시간 조회",
                cb =>
                {
                    bool responded = false;
                    void Receive(BackendReturnObject response)
                    {
                        if (responded || !Current()) return;
                        responded = true;
                        cb(response);
                    }
                    try
                    {
#if UNITY_EDITOR
                        if (_editorServerTimeQuery != null) _editorServerTimeQuery(Receive);
                        else
#endif
                        // SDK 5.15 queues this overload through CallbackUpdateManager.Update.
                        Backend.Utils.GetServerTime(response => Receive(response));
                    }
                    catch (Exception ex) when (!responded)
                    {
                        Debug.LogException(ex);
                        Fail(BackendState.Failure);
                    }
                },
                bro =>
                {
                    DateTime dt;
                    try
                    {
                        string time = bro.GetReturnValuetoJSON()["utcTime"].ToString();
                        dt = DateTime.Parse(time, null,
                            System.Globalization.DateTimeStyles.AssumeUniversal |
                            System.Globalization.DateTimeStyles.AdjustToUniversal);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogException(ex);
                        Fail(BackendState.Failure);
                        return;
                    }
                    completed = true;
                    RecordGachaEconomyServerUtc(dt);
                    onSuccess?.Invoke(dt);
                },
                Fail,
                1,
                false,
                Current
            );
        
#endif
        }
        
        /// <summary>
        /// 커스텀 로그인을 비동기적으로 수행합니다
        /// </summary>
        public void CustomLoginAsync(string id, string pw, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            if (IsLogin)
            {
                Debug.Log("[BackendManager] 이미 로그인되어 있습니다.");
                return;
            }
            
            GameDataAuthenticationAttempt attempt = null;
            ProcessBackendAPI(
                "커스텀 로그인",
                (callback) => {
                    var started = attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Other);
                    if (started == null) { onFail?.Invoke(BackendState.Failure); return; }
                    Backend.BMember.CustomLogin(id, pw, bro => {
                        if (ObserveGameDataAuthenticationResponse(started)) callback?.Invoke(bro);
                    });
                },
                (bro) => {
                    if (!CompleteGameDataAuthentication(attempt, bro)) return;
                    Debug.Log("[BackendManager] 커스텀 로그인 성공");
                    onSuccess?.Invoke(bro);
                },
                onFail,
                3,
                true
            );
        
#endif
        }
        
        /// <summary>
        /// 게스트 로그인을 비동기적으로 수행합니다
        /// </summary>
        public void GuestLoginAsync(Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            if (IsLogin)
            {
                Debug.Log("[BackendManager] 이미 로그인되어 있습니다.");
                return;
            }

            GameDataAuthenticationAttempt attempt = null;
            void HandleGuestLogin(Action<BackendReturnObject> callback)
            {
                var started = attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Guest);
                if (started == null) { onFail?.Invoke(BackendState.Failure); return; }
                Backend.BMember.GuestLogin((bro) => {
                    if (!ObserveGameDataAuthenticationResponse(started)) return;
                    // 특수 케이스: bro null 또는 실패
                    if (bro == null)
                    {
                        Debug.LogError("[BackendManager] 게스트 로그인 실패: bro == null");
                        onFail?.Invoke(BackendState.Failure);
                        return;
                    }

                    if (!bro.IsSuccess())
                    {
                        Debug.LogError("[BackendManager] 게스트 로그인 실패: " + bro.GetMessage());
                        if (bro.GetStatusCode() == "403")
                        {
                            Debug.LogWarning("[BackendManager] 접근 차단된 계정입니다.");
                            ShowPopup("접근 차단", "이 계정은 접근이 차단되었습니다.\n자세한 문의는 고객센터를 이용해주세요.");
                            ShowPopupExitButton();
                            return; // 재시도 팝업 없이 종료 버튼만 노출
                        }

                        if (bro.GetStatusCode() == "401")
                        {
                            Debug.Log("[BackendManager] 게스트 정보가 없어 삭제 후 재시도합니다.");
                            Backend.BMember.DeleteGuestInfo();
                        }

                        onFail?.Invoke(BackendState.Failure);
                        return;
                    }


                    
                    callback(bro);
                });
            }
            
            ProcessBackendAPI(
                "게스트 로그인",
                HandleGuestLogin,
                (bro) => {
                    if (!CompleteGameDataAuthentication(attempt, bro)) return;
                    
                    // 신규 가입 또는 기존 로그인 처리
                    if (bro.GetStatusCode() == "201")
                    {
                        Debug.Log("[BackendManager] 게스트 신규 가입 성공");
                        OnGuestSignupHandler?.Invoke();
                    }
                    else if (bro.GetStatusCode() == "200")
                    {
                        Debug.Log("[BackendManager] 게스트 로그인 성공");
                        OnGuestLoginHandler?.Invoke();
                    }
                    
                    onSuccess?.Invoke(bro);
                },
                onFail,
                3,
                true
            );
        
#endif
        }

        /// <summary>
        /// 뒤끝 서버에서 유저의 gamerId(UUID)를 조회해 UserInfo.GamerId에 저장합니다.
        /// 로그인 직후 한 번 호출하면 이후 모든 UI에서 재사용할 수 있습니다.
        /// </summary>
        public void FetchGamerIdAsync(Action onSuccess = null, Action onFail = null, Func<bool> canApply = null)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            RequireLiveBackendOwner();
            if (!TryBeginSettingsIdRequest(canApply, out var idRequest, out string idAccount, out long idGeneration))
                return;
            Backend.BMember.GetUserInfo((bro) =>
            {
                if (!TryConsumeSettingsIdRequest(idRequest, idAccount, idGeneration, canApply)) return;
                if (bro.IsSuccess())
                {
                    string gamerId = bro.GetReturnValuetoJSON()["row"]["gamerId"]?.ToString();
                    if (!string.IsNullOrEmpty(gamerId))
                        UserInfo.SetGamerId(gamerId);
                    BindSettingsId(idAccount, idGeneration, gamerId);
                    Debug.Log("[BackendManager] GamerId 조회 완료");
                    onSuccess?.Invoke();
                }
                else
                {
                    Debug.LogWarning("[BackendManager] GamerId 조회 실패");
                    onFail?.Invoke();
                }
            });
        
#endif
        }


        public void LogOut()
        {
            ClearSettingsId();
            InvalidateGameDataRestore();
            if (!IsOfflineOwner) _isSaveEnabled = false;
            _isLogin = false;
        }

        /// <summary>
        /// 페더레이션 로그인 성공을 외부에서 통보받아 로그인 상태를 활성화합니다.
        /// GoogleLoginManager 등 외부에서 Backend.BMember.AuthorizeFederation 직접 호출 후 사용합니다.
        /// </summary>
        public bool NotifyFederationLoginSuccess(GameDataAuthenticationAttempt attempt, BackendReturnObject bro)
        {
            if (!CompleteGameDataAuthentication(attempt, bro)) return false;
            if (!IsOfflineOwner) _isSaveEnabled = true;
            Debug.Log("[BackendManager] 페더레이션 로그인 상태 활성화");
            return true;
        }

        /// <summary>
        /// 이미 획득한 GPGS2 AccessToken으로 뒤끝 연동 로그인을 수행합니다 (계정 전환 시 사용).
        /// LogOut() 호출 후 이 메서드를 사용하여 다른 구글 연동 계정으로 전환합니다.
        /// </summary>
        public void FederationLoginWithAccessTokenAsync(string accessToken, FederationType federationType, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            
            if (IsLogin)
            {
                Debug.LogWarning("[BackendManager] FederationLoginWithAccessToken: 이미 로그인 상태입니다.");
                return;
            }

            GameDataAuthenticationAttempt attempt = null;
            ProcessBackendAPI(
                "구글 연동 계정 전환 로그인",
                (callback) => {
                    var started = attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Other);
                    if (started == null) { onFail?.Invoke(BackendState.Failure); return; }
                    Backend.BMember.AuthorizeFederation(accessToken, federationType, bro => {
                        if (ObserveGameDataAuthenticationResponse(started)) callback?.Invoke(bro);
                    });
                },
                (bro) =>
                {
                    Debug.Log($"[BackendManager] AuthorizeFederation 응답 statusCode: {bro.GetStatusCode()}, message: {bro.GetMessage()}");
                    if (bro.GetStatusCode() == "201")
                    {
                        // 201 = 신규 계정 생성 → 연동된 계정으로 전환 실패 (토큰이 만료되었거나 잘못된 경우)
                        Debug.LogError("[BackendManager] 연동 계정 전환 실패: 201 신규 계정 생성됨. accessToken이 이미 만료되었을 수 있습니다.");
                        _isLogin = false;
                        _isSaveEnabled = false;
                        Backend.BMember.Logout();
                        onFail?.Invoke(BackendState.Failure);
                        return;
                    }
                    if (!CompleteGameDataAuthentication(attempt, bro)) return;
                    _isSaveEnabled = true;
                    Debug.Log($"[BackendManager] 구글 연동 계정 전환 로그인 성공 (statusCode: {bro.GetStatusCode()})");
                    onSuccess?.Invoke(bro);
                },
                onFail,
                0,
                false
            );
        
#endif
        }

        /// <summary>
        /// 서버 인증 코드(또는 IdToken)로 뒤끝 연동 로그인을 비동기적으로 수행합니다
        /// </summary>
        public void GoogleFederationLoginAsync(string authCode, FederationType federationType, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            if (IsLogin)
            {
                Debug.Log("[BackendManager] 이미 로그인되어 있습니다.");
                return;
            }

            GameDataAuthenticationAttempt attempt = null;
            if (federationType == FederationType.GPGS2)
            {
                // GPGS2: authCode → GetGPGS2AccessToken → AuthorizeFederation 2단계
                ProcessBackendAPI(
                    "GPGS2 로그인 액세스 토큰 획득",
                    (callback) => {
                        var started = attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Other);
                        if (started == null) { onFail?.Invoke(BackendState.Failure); return; }
                        Backend.BMember.GetGPGS2AccessToken(authCode, bro => {
                            if (ObserveGameDataAuthenticationResponse(started)) callback?.Invoke(bro);
                        });
                    },
                    (bro) =>
                    {
                        string accessToken = bro.GetReturnValuetoJSON()["access_token"].ToString();
                        Debug.Log("[BackendManager] GetGPGS2AccessToken 성공, 뒤끝 연동 로그인 시도");
                        ProcessBackendAPI(
                            "GPGS2 연동 로그인",
                            (callback2) => {
                                var started = attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Google);
                                if (started == null) { onFail?.Invoke(BackendState.Failure); return; }
                                Backend.BMember.AuthorizeFederation(accessToken, federationType, bro2 => {
                                    if (ObserveGameDataAuthenticationResponse(started)) callback2?.Invoke(bro2);
                                });
                            },
                            (bro2) =>
                            {
                                if (!CompleteGameDataAuthentication(attempt, bro2)) return;
                                if (bro2.GetStatusCode() == "201")
                                    Debug.Log("[BackendManager] GPGS2 연동 신규 가입 성공");
                                else
                                    Debug.Log("[BackendManager] GPGS2 연동 로그인 성공");
                                onSuccess?.Invoke(bro2);
                            },
                            onFail,
                            0,
                            false
                        );
                    },
                    onFail,
                    0,
                    false
                );
            }
            else
            {
                ProcessBackendAPI(
                    "구글 연동 로그인",
                    (callback) => {
                        var started = attempt = BeginGameDataAuthentication(federationType == FederationType.Google
                            ? GameDataAuthenticationKind.Google : GameDataAuthenticationKind.Other);
                        if (started == null) { onFail?.Invoke(BackendState.Failure); return; }
                        Backend.BMember.AuthorizeFederation(authCode, federationType, bro => {
                            if (ObserveGameDataAuthenticationResponse(started)) callback?.Invoke(bro);
                        });
                    },
                    (bro) =>
                    {
                        if (!CompleteGameDataAuthentication(attempt, bro)) return;
                        if (bro.GetStatusCode() == "201")
                            Debug.Log($"[BackendManager] {federationType} 연동 신규 가입 성공");
                        else
                            Debug.Log($"[BackendManager] {federationType} 연동 로그인 성공");
                        onSuccess?.Invoke(bro);
                    },
                    onFail,
                    0,
                    false
                );
            }
        
#endif
        }

        /// <summary>
        /// 뒤끝 토큰으로 자동 로그인을 비동기적으로 시도합니다
        /// </summary>
        public void TokenLoginAsync(Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            if (IsLogin)
            {
                Debug.Log("[BackendManager] 이미 로그인되어 있습니다.");
                return;
            }

            GameDataAuthenticationAttempt attempt = null;
            ProcessBackendAPI(
                "토큰 자동 로그인",
                (callback) => {
                    var started = attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Other);
                    if (started == null) { onFail?.Invoke(BackendState.Failure); return; }
                    Backend.BMember.LoginWithTheBackendToken(bro => {
                        if (ObserveGameDataAuthenticationResponse(started)) callback?.Invoke(bro);
                    });
                },
                (bro) =>
                {
                    if (!CompleteGameDataAuthentication(attempt, bro)) return;
                    _isSaveEnabled = true;
                    Debug.Log("[BackendManager] 토큰 자동 로그인 성공");
                    onSuccess?.Invoke(bro);
                },
                onFail,
                1,
                false
            );
        
#endif
        }
        
        /// <summary>
        /// 회원가입을 비동기적으로 수행합니다
        /// </summary>
        public void CustomSignupAsync(string id, string pw, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            GameDataAuthenticationAttempt attempt = null;
            ProcessBackendAPI(
                "회원가입",
                callback => {
                    var started = attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Other);
                    if (started == null) { onFail?.Invoke(BackendState.Failure); return; }
                    Backend.BMember.CustomSignUp(id, pw, bro => {
                        if (ObserveGameDataAuthenticationResponse(started)) callback?.Invoke(bro);
                    });
                },
                bro => { if (CompleteGameDataAuthentication(attempt, bro)) onSuccess?.Invoke(bro); },
                onFail,
                3,
                true
            );
        
#endif
        }
        
        /// <summary>
        /// 닉네임을 생성합니다
        /// </summary>
        public void CreateNickNameAsync(string nickName, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            // 중복 체크 먼저 수행
            ProcessBackendAPI(
                "닉네임 중복 체크",
                (callback) => Backend.BMember.CheckNicknameDuplication(nickName, (bro) => callback?.Invoke(bro)),
                (checkBro) => {
                    // 닉네임 생성
                    ProcessBackendAPI(
                        "닉네임 생성",
                        (callback) => Backend.BMember.CreateNickname(nickName, (bro) => callback?.Invoke(bro)),
                        onSuccess,
                        onFail,
                        2,
                        true
                    );
                },
                onFail,
                1,
                true
            );
        
#endif
        }
        
        /// <summary>
        /// 닉네임을 업데이트합니다
        /// </summary>
        public void UpdateNickNameAsync(string nickName, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            // 중복 체크 먼저 수행
            ProcessBackendAPI(
                "닉네임 중복 체크",
                (callback) => Backend.BMember.CheckNicknameDuplication(nickName, (bro) => callback?.Invoke(bro)),
                (checkBro) => {
                    // 닉네임 업데이트
                    ProcessBackendAPI(
                        "닉네임 업데이트",
                        (callback) => Backend.BMember.UpdateNickname(nickName, (bro) => callback?.Invoke(bro)),
                        onSuccess,
                        onFail,
                        2,
                        true
                    );
                },
                onFail,
                1,
                true
            );
        
#endif
        }

        #endregion
        
        #region 사용자 인증 관련 메서드 (동기)

        /// <summary>
        /// 커스텀 로그인을 동기적으로 수행합니다
        /// </summary>
        public bool CustomLogin(string id, string pw)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            if (IsLogin)
            {
                Debug.Log("[BackendManager] 이미 로그인되어 있습니다.");
                return true;
            }
            
            GameDataAuthenticationAttempt attempt = null;
            BackendReturnObject bro = ProcessBackendAPISync(
                "커스텀 로그인",
                () => {
                    attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Other);
                    if (attempt == null) return null;
                    var response = Backend.BMember.CustomLogin(id, pw);
                    ObserveGameDataAuthenticationResponse(attempt);
                    return response;
                },
                3,
                true
            );
            
            if (bro != null && bro.IsSuccess())
            {
                if (!CompleteGameDataAuthentication(attempt, bro)) return false;
                Debug.Log("[BackendManager] 커스텀 로그인 성공");
                return true;
            }
            
            return false;
        
#endif
        }
        
        /// <summary>
        /// 게스트 로그인을 동기적으로 수행합니다
        /// </summary>
        public bool GuestLogin()
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            RequireLiveBackendOwner();
            if (IsLogin)
            {
                Debug.Log("[BackendManager] 이미 로그인되어 있습니다.");
                return true;
            }
            
            // 특수 케이스: 게스트 정보가 없는 경우 처리
            var attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Guest);
            if (attempt == null) return false;
            BackendReturnObject bro = Backend.BMember.GuestLogin();
            ObserveGameDataAuthenticationResponse(attempt);
            if (bro.GetStatusCode() == "401")
            {
                Debug.Log("[BackendManager] 게스트 정보가 없어 삭제 후 재시도합니다.");
                Backend.BMember.DeleteGuestInfo();
                
                bro = ProcessBackendAPISync(
                    "게스트 로그인",
                    () => {
                        attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Guest);
                        if (attempt == null) return null;
                        var response = Backend.BMember.GuestLogin();
                        ObserveGameDataAuthenticationResponse(attempt);
                        return response;
                    },
                    3,
                    true
                );
            }
            else
            {
                // 정상적인 처리 과정
                bro = ProcessBackendAPISync(
                    "게스트 로그인",
                    () => bro,  // 이미 호출된 결과 사용
                    3,
                    true
                );
            }
            
            if (bro != null && bro.IsSuccess())
            {
                if (!CompleteGameDataAuthentication(attempt, bro)) return false;
                
                // 신규 가입 또는 기존 로그인 처리
                if (bro.GetStatusCode() == "201")
                {
                    Debug.Log("[BackendManager] 게스트 신규 가입 성공");
                    OnGuestSignupHandler?.Invoke();
                }
                else if (bro.GetStatusCode() == "200")
                {
                    Debug.Log("[BackendManager] 게스트 로그인 성공");
                    OnGuestLoginHandler?.Invoke();
                }
                
                return true;
            }
            
            return false;
        
#endif
        }
        
        /// <summary>
        /// 회원가입을 동기적으로 수행합니다
        /// </summary>
        public bool CustomSignup(string id, string pw)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            GameDataAuthenticationAttempt attempt = null;
            BackendReturnObject bro = ProcessBackendAPISync(
                "회원가입",
                () => {
                    attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Other);
                    if (attempt == null) return null;
                    var response = Backend.BMember.CustomSignUp(id, pw);
                    ObserveGameDataAuthenticationResponse(attempt);
                    return response;
                },
                3,
                true
            );
            
            return bro != null && bro.IsSuccess() && CompleteGameDataAuthentication(attempt, bro);
        
#endif
        }
        
        /// <summary>
        /// 닉네임을 생성합니다 (동기식)
        /// </summary>
        public bool CreateNickName(string nickName)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            // 중복 체크
            BackendReturnObject checkBro = ProcessBackendAPISync(
                "닉네임 중복 체크",
                () => Backend.BMember.CheckNicknameDuplication(nickName),
                1,
                true
            );
            
            if (checkBro == null || !checkBro.IsSuccess())
                return false;
            
            // 닉네임 생성
            BackendReturnObject createBro = ProcessBackendAPISync(
                "닉네임 생성",
                () => Backend.BMember.CreateNickname(nickName),
                2,
                true
            );
            
            return createBro != null && createBro.IsSuccess();
        
#endif
        }
        
        /// <summary>
        /// 닉네임을 업데이트합니다 (동기식)
        /// </summary>
        public bool UpdateNickName(string nickName)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            // 중복 체크
            BackendReturnObject checkBro = ProcessBackendAPISync(
                "닉네임 중복 체크",
                () => Backend.BMember.CheckNicknameDuplication(nickName),
                1,
                true
            );
            
            if (checkBro == null || !checkBro.IsSuccess())
                return false;
            
            // 닉네임 업데이트
            BackendReturnObject updateBro = ProcessBackendAPISync(
                "닉네임 업데이트",
                () => Backend.BMember.UpdateNickname(nickName),
                2,
                true
            );
            
            return updateBro != null && updateBro.IsSuccess();
        
#endif
        }

        #endregion

        #region 데이터 관련 메서드 (비동기)

        /// <summary>
        /// 생성 당시 계정/행/인증·복원 조회 객체에 고정한다. 같은 계정 재로그인도 재사용할 수 없다.
        /// 두 오류 재시도 OFF가 실제 기본 초기화에 적용된 증거가 있어야 전송한다.
        /// 인증 거절 후 자동 토큰 갱신은 허용하지만, 결과 미확정의 재전송은 허용하지 않는다.
        /// </summary>
        public GameDataSingleUpdate CreateGameDataSingleUpdate()
        {
            return CreateBoundGameDataSingleUpdate(GameDataRestore.LegacyQuery, GameDataRestore.LegacyTarget,
                () => null, requireStaffReady: true);
        }

        private GameDataSingleUpdate CreateBoundGameDataSingleUpdate(GameDataRestoreQuery query,
            GameDataSaveTarget target, Func<GameDataSaveCoordinator> readOwner, bool requireStaffReady)
        {
            GameDataSingleUpdate updater = null;
            updater = new GameDataSingleUpdate(() =>
            {
                bool current = IsCurrentGameDataSaveSession(query, target);
                bool staffReady = !requireStaffReady || ReferenceEquals(RestoredGameData?.Query, query);
                var owner = readOwner() ?? updater.Owner;
                string transportBlock = owner?.State == GameDataSaveCoordinatorState.ReservedForMail
                    ? "우편 수령 보호 중에는 GameData를 전송하지 않습니다."
                    : GameDataSaveCoordinator.IsTargetOwnedByOther(target, owner)
                        ? "이 GameData 행은 다른 진행 중/미해결 저장이 소유하고 있습니다." : null;
                return new GameDataSaveReadiness(
                    SavingEnabledForOwner, GameDataTransport.LoggedIn, current && staffReady,
                    !requireStaffReady || GameDataTransport.GameplaySaveAllowed,
                    GameDataTransport.AccountInDate, target,
                    transportBlockReason: transportBlock,
                    initializationPolicy: _gameDataInitializationPolicy);
            }, new BackendGameDataUpdateTransport((identity, values, response) =>
            {
                // Same injected boundary as read/bootstrap. SDK 5.15 default initialization uses
                // UnityWebRequest + CallbackUpdateManager.Update (main thread); fakes may reply inline.
                GameDataTransport.Update(identity.Target, values, bro => response(identity, ToRawResponse(bro)));
            }), isSessionCurrent: () => IsCurrentGameDataSaveSession(query, target),
                validateRequest: (identity, payload) =>
                {
                    var owner = readOwner() ?? updater.Owner;
                    string popupError = ValidatePopupStoreAccountSave(identity, payload, out bool popupOwned);
                    if (popupError != null || popupOwned) return popupError;
                    if (IsGachaEconomyProtected) return _gachaEconomyStore.ValidateTransmission(identity, payload);
                    if (_attendanceClaim != null && !_attendanceClaim.Committed && _attendanceClaim.Identity.Matches(identity))
                        return _attendanceClaim.ValidateTransmission(identity, payload);
                    var migration = owner?.ActiveStaffMigration;
                    if (migration != null) return migration.ValidateTransmission(identity, payload);
                    var purchase = owner?.ActiveStaffPurchase;
                    if (purchase != null) return purchase.ValidateTransmission(identity, payload);
                    var tutorial = owner?.ActiveFirstTutorial;
                    if (tutorial != null) return tutorial.ValidateTransmission(identity, payload);
                    var questGrant = owner?.ActiveQuestStaffGrant;
                    if (questGrant != null) return questGrant.ValidateTransmission(identity, payload);
                    if (!StaffRuntime.ValidateSaveField(payload, out string error))
                        return error ?? "현재 공용 직원 상태와 저장 자료가 일치하지 않습니다.";
                    if (!ValidateFirstTutorialSave(payload, out error)) return error;
                    if (!ValidateQuestStaffGrantSave(payload, out error)) return error;
                    error = ValidateAttendanceSave(payload);
                    if (error != null) return error;
                    error = ValidatePopupStoreOrdinaryBalance(payload);
                    if (error != null) return error;
                    // A previously queued explicit partial balance must not overwrite purchase/reward deltas.
                    if (ReferenceEquals(CurrentStaffPurchaseExecution?.Query, query))
                    {
                        var dia = Newtonsoft.Json.Linq.JObject.Parse(payload.Json)["Dia"];
                        if (dia != null && (dia.Type != Newtonsoft.Json.Linq.JTokenType.Integer
                            || (long)dia != StaffPurchaseWallet.Diamonds))
                            return "명시된 다이아가 현재 확정된 잔액과 다릅니다.";
                    }
                    return IsCurrentGameDataSaveSession(query, target) ? null : "저장 필드 확인 중 세션이 무효화되었습니다.";
                });
            return updater;
        }

        /// <summary>기존 단일 Get을 재사용한다. 공용 필드 부재만 기존 게임 복원을 허용한다.</summary>
        public void GetAndRestoreGameDataAsync(Action<GameDataRestoreQuery, GameDataRestoreResult> onComplete,
            Action<BackendState> onFail = null)
        {
            GameDataRestoreQuery query = BeginGameDataQuery();
            GetMyDataAsyncCore("GameData", bro =>
            {
                if (!GameDataRestore.CanHandle(query)) return;
                GameDataRestoreResult result = GameDataRestore.TryRestore(query, bro != null && bro.IsSuccess(),
                    bro?.GetReturnValue(), GameDataTransport.ReadCatalog, () => GameDataTransport.Restore(bro));
                if (result.Status == GameDataRestoreStatus.RowMissing
                    && TryCreateInitialGameData(query, onComplete, onFail)) return;
                if (GameDataRestore.IsCurrent(query))
                {
                    // Install only this query's validated common data before caller/UI continuation.
                    // MigrationRequired stays legacy; damaged or unfinished data never becomes an empty account.
                    StaffRuntime.Refresh();
                    if (!GameDataRestore.IsCurrent(query)) return;
                    // Compatibility for other tables; GameData writers never use this flag as restore proof.
                    if (result.CanContinueLegacy) _isLoaded = true;
                    onComplete?.Invoke(query, result);
                }
            }, state =>
            {
                if (!GameDataRestore.CanHandle(query)) return;
                GameDataRestore.TryRestore(query, false, null, null, null);
                if (GameDataRestore.IsCurrent(query)) onFail?.Invoke(state);
            }, query);
        }

        private bool TryCreateInitialGameData(GameDataRestoreQuery query,
            Action<GameDataRestoreQuery, GameDataRestoreResult> onComplete, Action<BackendState> onFail)
        {
            if (!SavingEnabledForOwner || !GameDataTransport.LoggedIn
                || !GameDataRestore.TryBeginInitialCreation(query, _gameDataInitializationPolicy, out _)) return false;
            try
            {
                // Detached initial defaults, never the previous account's UserInfo snapshot.
                if (!GameDataSavePayload.TryCapture(GameDataTransport.InitialValues(), out var payload, out _))
                    throw new InvalidOperationException("Initial GameData payload validation failed.");
                Param values = payload.CreateParamCopy();
                if (!GameDataRestore.IsCurrent(query) || !GameDataTransport.LoggedIn || !SavingEnabledForOwner
                    || _gameDataInitializationPolicy == null || !_gameDataInitializationPolicy.IsSupported) return true;
                // Exactly one public SDK invocation. No ProcessBackendAPI/automatic/popup retry.
                GameDataTransport.Insert(values, bro =>
                {
                    GameDataRestoreResult result = GameDataRestore.CompleteInitialCreation(query, ToRawResponse(bro));
                    if (!GameDataRestore.IsCurrent(query)) return;
                    if (result.Status == GameDataRestoreStatus.InitialCreationConfirmedAwaitingRestore)
                        GetAndRestoreGameDataAsync(onComplete, onFail);
                    else if (result.Status == GameDataRestoreStatus.InitialCreationIndeterminate)
                        onComplete?.Invoke(query, result);
                });
            }
            catch
            {
                var result = GameDataRestore.CompleteInitialCreation(query, null);
                if (GameDataRestore.IsCurrent(query)
                    && result.Status == GameDataRestoreStatus.InitialCreationIndeterminate)
                    onComplete?.Invoke(query, result);
            }
            return true;
        }

        private static GameDataRawResponse ToRawResponse(BackendReturnObject bro) => bro == null ? null
            : new GameDataRawResponse(bro.IsSuccess(), bro.GetStatusCode(), bro.GetErrorCode(), bro.GetMessage(), bro);

        /// <summary>우편 목록도 현재 복원이 끝난 같은 조회 세대에 고정한다. 미완료/무효화 때는 null이다.</summary>
        public GameDataRestoreQuery CurrentMailReceiveQuery => GameDataRestore.LegacyQuery;

        /// <summary>
        /// 우편 소비 전에 현재 계정·행·SDK 정책과 저장 유휴 상태를 확인한다.
        /// 보호 중 일반/자동 저장 접수는 허용하되 확정 종료 전에는 SDK로 보내지 않는다.
        /// </summary>
        public bool TryAcquireMailSaveLease(out GameDataMailSaveLease lease, out string error)
        {
            lease = null;
            error = null;
            var query = GameDataRestore.LegacyQuery;
            var target = GameDataRestore.LegacyTarget;
            if (query == null || target == null || !CanSaveLegacyGameData)
            { error = "현재 복원·SDK 정책·저장 상태로 우편 수령을 보호할 수 없습니다."; return false; }
            var coordinator = GetGameDataSaveCoordinator();
            if (coordinator == null || !ReferenceEquals(_gameDataSaveQuery, query)
                || !IsCurrentGameDataSaveSession(query, target))
            { error = "우편 수령 준비 중 인증·복원 세션이 변경되었습니다."; return false; }
            return coordinator.TryReserveForMail(query, () =>
                ReferenceEquals(_gameDataSaveCoordinator, coordinator)
                && ReferenceEquals(_gameDataSaveQuery, query)
                && _gameDataInitializationPolicy != null && _gameDataInitializationPolicy.IsSupported
                && IsCurrentGameDataSaveSession(query, target), out lease, out error);
        }

        public bool CanSaveLegacyGameData
        {
            get
            {
                var query = GameDataRestore.LegacyQuery;
                var target = GameDataRestore.LegacyTarget;
                var owner = ReferenceEquals(_gameDataSaveQuery, query) ? _gameDataSaveCoordinator : null;
                return IsCurrentGameDataSaveSession(query, target)
                    && _gameDataInitializationPolicy != null && _gameDataInitializationPolicy.IsSupported
                    && !GameDataSaveCoordinator.IsTargetOwnedByOther(target, owner)
                    && (owner == null || (owner.State != GameDataSaveCoordinatorState.Indeterminate
                        && owner.State != GameDataSaveCoordinatorState.LocalCompletionFailed
                        && owner.State != GameDataSaveCoordinatorState.InvalidatedAfterSend));
            }
        }

        private bool IsCurrentGameDataSaveSession(GameDataRestoreQuery query, GameDataSaveTarget target)
        {
            return SavingEnabledForOwner && GameDataTransport.LoggedIn && target != null
                && GameDataRestore.IsCurrent(query) && ReferenceEquals(query, GameDataRestore.LegacyQuery)
                && target.Matches(GameDataRestore.LegacyTarget) && !GameDataRestore.IsInitialCreationBlocked;
        }

        private bool CanChangeStaffRuntime()
        {
            var query = GameDataRestore.LegacyQuery;
            var target = GameDataRestore.LegacyTarget;
            var owner = ReferenceEquals(_gameDataSaveQuery, query) ? _gameDataSaveCoordinator : null;
            // Own in-flight saves do not freeze growth: a later autosave must include the latest values.
            // Own ReservedForMail also permits the protected reward; its queued autosave starts after release.
            // Unresolved completion and another writer's ownership still block changes; no tutorial UI gate here.
            return IsCurrentGameDataSaveSession(query, target)
                && !IsStaffMigrationProtected
                && !IsStaffPurchaseProtected
                && !IsFirstTutorialProtected
                && !IsQuestStaffGrantProtected
                && !IsGachaEconomyProtected
                && !GameDataSaveCoordinator.IsTargetOwnedByOther(target, owner)
                && (owner == null || (owner.State != GameDataSaveCoordinatorState.Indeterminate
                    && owner.State != GameDataSaveCoordinatorState.LocalCompletionFailed
                    && owner.State != GameDataSaveCoordinatorState.InvalidatedAfterSend));
        }

        private GameDataSaveCoordinator GetGameDataSaveCoordinator()
        {
            if (!CanSaveLegacyGameData) return null;
            var query = GameDataRestore.LegacyQuery;
            var target = GameDataRestore.LegacyTarget;
            if (ReferenceEquals(_gameDataSaveQuery, query) && _gameDataSaveCoordinator != null)
                return _gameDataSaveCoordinator;

            InvalidateGameDataSaveSession();
            GameDataSaveCoordinator owner = null;
            var updater = CreateBoundGameDataSingleUpdate(query, target, () => owner, requireStaffReady: false);
            owner = new GameDataSaveCoordinator(target, updater, () =>
            {
                if (!IsCurrentGameDataSaveSession(query, target))
                    throw new InvalidOperationException("오래된 세션의 최신 자료를 생성할 수 없습니다.");
                Param values = GameDataTransport.LatestValues();
                AddCurrentPopupStoreSaveField(values);
                if (!IsCurrentGameDataSaveSession(query, target))
                    throw new InvalidOperationException("자료 생성 중 저장 세션이 무효화되었습니다.");
                if (!StaffRuntime.TryAddSaveField(values, out string error))
                    throw new InvalidOperationException(error ?? "현재 공용 직원 저장 자료를 생성할 수 없습니다.");
                if (!TryAddQuestStaffGrantSaveField(values, out error)) throw new InvalidOperationException(error);
                return values;
            }, isSessionCurrent: () => IsCurrentGameDataSaveSession(query, target));
            owner.UseResponseClocks(() => (_gameDataSaveMonotonicSeconds ?? GameDataSaveCoordinator.DefaultMonotonicSeconds)(),
                () => (_gameDataSaveWallSeconds ?? GameDataSaveCoordinator.DefaultWallSeconds)());
            _gameDataSaveQuery = query;
            _gameDataSaveCoordinator = owner;
            return owner;
        }

        // Stage 저장과 같은 SDK 쓰기 응답 기준. 팝업스토어 영업 저장은 기존 10초 감시를 그대로 유지한다.
        private const double GameDataResponseTimeoutSeconds = 30;
        private const double PopupStoreGameDataResponseTimeoutSeconds = 10;
        // Uninitialized test owners skip field initializers, so null means the coordinator default clocks.
        private Func<double> _gameDataSaveMonotonicSeconds, _gameDataSaveWallSeconds;

#if UNITY_EDITOR
        internal void SetEditorGameDataSaveClocks(Func<double> monotonic, Func<double> wall)
        {
            if (monotonic == null || wall == null) throw new ArgumentNullException(nameof(monotonic));
            if (_gameDataSaveCoordinator?.State == GameDataSaveCoordinatorState.Sending)
                throw new InvalidOperationException("GameData 저장 응답을 기다리는 중에는 시계를 바꿀 수 없습니다.");
            _gameDataSaveMonotonicSeconds = monotonic;
            _gameDataSaveWallSeconds = wall;
        }

        internal bool PollEditorGameDataSaveResponseTimeout() => PollGameDataSaveResponseTimeout();
#endif

        /// <summary>
        /// 화면과 무관한 DontDestroyOnLoad 소유자의 Update에서 현재 세션 조정기만 검사한다.
        /// 계정 전환/로그아웃으로 교체된 이전 조정기는 참조하지 않으며, 파괴 후에는 검사하지 않는다.
        /// 앱 일시정지 중에는 Update가 없고, 복귀 후 첫 검사에서 UTC 경과 시간으로 만료를 판단한다.
        /// </summary>
        private bool PollGameDataSaveResponseTimeout()
        {
            if (_destroyCleanupDone) return false;
            var coordinator = _gameDataSaveCoordinator;
            if (coordinator == null || coordinator.State != GameDataSaveCoordinatorState.Sending) return false;
            var popup = _popupAccountState?.Operation;
            bool popupSave = popup != null && !popup.Committed && popup.Identity.Matches(coordinator.CurrentIdentity);
            return popupSave
                ? coordinator.PollResponseTimeout(PopupStoreGameDataResponseTimeoutSeconds, "저장 응답 확인 중입니다. 같은 요청을 다시 보내지 않습니다.")
                : coordinator.PollResponseTimeout(GameDataResponseTimeoutSeconds, "저장 응답이 지연되어 결과를 확인 중입니다. 같은 요청을 다시 보내지 않습니다.");
        }

        /// <summary>접수/전송/성공은 ticket에서 구분한다. 앞선 완료 후 전체 최신 자료를 생성하며 병합 시 Param을 보관하지 않는다.</summary>
        public GameDataSaveRequest RequestGameDataAutosave(Action<BackendReturnObject> onSuccess = null,
            Action<BackendState> onFail = null, bool requireGameplay = false)
        {
            var coordinator = GetGameDataSaveCoordinator();
            if (coordinator == null) return RejectGameDataRequest("현재 복원 세션/정책/대상 소유권으로 저장을 접수할 수 없습니다.", onFail);
            Func<bool> guard = requireGameplay
                ? (_gameDataGameplayGate ?? (_gameDataGameplayGate = () => GameDataTransport.GameplaySaveAllowed)) : null;
            return SubmitGameDataRequest(coordinator, null, true, onSuccess, onFail, guard);
        }

        /// <summary>명시된 변경값은 고정된 별도 FIFO 작업이다. 부분 필드와 성공 통지를 자동 저장으로 대체하지 않는다.</summary>
        public GameDataSaveRequest RequestGameDataSave(Param values, string expectedRow = null,
            Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
            var coordinator = GetGameDataSaveCoordinator();
            var query = _gameDataSaveQuery;
            var target = GameDataRestore.LegacyTarget;
            if (coordinator == null || target == null || (expectedRow != null
                && !string.Equals(expectedRow, target.RowInDate, StringComparison.Ordinal)))
                return RejectGameDataRequest("현재 복원된 저장 대상과 요청이 일치하지 않습니다.", onFail);
            if (!GameDataSavePayload.TryCapture(values, out var payload, out string error))
                return RejectGameDataRequest(error, onFail);
            if (!IsCurrentGameDataSaveSession(query, target))
                return GameDataSaveRequest.Rejected("자료 고정 중 저장 세션이 무효화되었습니다.");
            return SubmitGameDataRequest(coordinator, () => payload.CreateParamCopy(), false, onSuccess, onFail);
        }

        private static GameDataSaveRequest RejectGameDataRequest(string error, Action<BackendState> onFail)
        {
            onFail?.Invoke(BackendState.NotSave);
            return GameDataSaveRequest.Rejected(error);
        }

        private GameDataSaveRequest SubmitGameDataRequest(GameDataSaveCoordinator coordinator, Func<Param> createValues,
            bool autosave, Action<BackendReturnObject> onSuccess, Action<BackendState> onFail,
            Func<bool> canCreateValues = null)
        {
            var query = _gameDataSaveQuery;
            var target = GameDataRestore.LegacyTarget;
            bool failureReported = false;
            Action<GameDataSaveReceipt> confirmed = receipt =>
            {
                if (IsCurrentGameDataSaveSession(query, target)) onSuccess?.Invoke(receipt.RawResponse?.NativeResponse);
            };
            Action<GameDataSaveRequest> changed = request =>
            {
                if (failureReported || !IsCurrentGameDataSaveSession(query, target)) return;
                if (request.Status == GameDataSaveRequestStatus.RejectedBeforeSend
                    || request.Status == GameDataSaveRequestStatus.Indeterminate
                    || request.Status == GameDataSaveRequestStatus.LocalCompletionFailed)
                {
                    failureReported = true;
                    onFail?.Invoke(request.Status == GameDataSaveRequestStatus.RejectedBeforeSend
                        ? BackendState.NotSave : BackendState.Failure);
                }
            };
            return autosave ? coordinator.RequestAutosave(confirmed, changed, canCreateValues)
                : coordinator.EnqueueSave(createValues, confirmed, changed);
        }

        private void SaveLegacyGameDataAsync(Param values, string expectedRow,
            Action<BackendReturnObject> onSuccess, Action<BackendState> onFail) =>
            RequestGameDataSave(values, expectedRow, onSuccess, onFail);

        // Compatibility only: false may mean accepted but still pending, never an assertion of non-application.
        // Runtime callers use RequestGameDataAutosave's success callback. No synchronous SDK call/wait is made.
        private bool SaveLegacyGameData(Param values, string expectedRow)
        {
            return RequestGameDataSave(values, expectedRow).Status == GameDataSaveRequestStatus.SuccessConfirmed;
        }
        
        /// <summary>
        /// 유저 데이터를 조회합니다
        /// </summary>
        public void GetMyDataAsync(string tableId, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
            // 호환 조회도 새 GameData 조회이면 이전 증거를 폐기한다. Stage 조회와는 수명을 공유하지 않는다.
            GameDataRestoreQuery query = tableId == "GameData" ? BeginGameDataQuery() : null;
            GetMyDataAsyncCore(tableId, onSuccess, onFail, query);
        }

        private void GetMyDataAsyncCore(string tableId, Action<BackendReturnObject> onSuccess,
            Action<BackendState> onFail, GameDataRestoreQuery query)
        {
            if (tableId == "GameData")
            {
                if (!GameDataRestore.CanHandle(query) || !GameDataTransport.LoggedIn) return;
                try
                {
                    // Reuse the same Get; never retain a failed query's old popup retry closure.
                    GameDataTransport.Get(query.AccountInDate, bro =>
                    {
                        if (!GameDataRestore.CanHandle(query)) return;
                        if (bro != null && bro.IsSuccess()) onSuccess?.Invoke(bro);
                        else onFail?.Invoke(BackendState.Failure);
                    });
                }
                catch { if (GameDataRestore.CanHandle(query)) onFail?.Invoke(BackendState.Failure); }
                return;
            }
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else
            if (!Backend.IsLogin && !_isLogin)
            {
                Debug.LogError("[BackendManager] 로그인이 되어있지 않아 데이터를 조회할 수 없습니다.");
                onFail?.Invoke(BackendState.NotLogin);
                return;
            }

            // 유저 조건 생성
            Where where = new Where();
            where.Equal("owner_inDate", query != null ? query.AccountInDate : Backend.UserInDate);

            ProcessBackendAPI(
                $"{tableId} 데이터 조회",
                (callback) =>
                {
                    if (query != null && !GameDataRestore.IsCurrent(query)) return;
                    Backend.GameData.Get(tableId, where, bro =>
                    {
                        // 구세대 응답은 오류 재시도 처리기/메모리 적용/후속 초기화보다 먼저 차단한다.
                        if (query == null || GameDataRestore.IsCurrent(query)) callback?.Invoke(bro);
                    });
                },
                (bro) => {
                    if (query != null && !GameDataRestore.IsCurrent(query)) return;
                    Debug.Log($"[BackendManager] {tableId} 데이터 조회 성공");
                    _isLoaded = true;
                    onSuccess?.Invoke(bro);
                },
                state => { if (query == null || GameDataRestore.IsCurrent(query)) onFail?.Invoke(state); },
                3,
                true
            );
        
#endif
        }
        
        /// <summary>
        /// 차트 데이터를 조회합니다
        /// </summary>
        public void GetChartDataAsync(string chartId, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            if (!Backend.IsLogin && !_isLogin)
            {
                Debug.LogError("[BackendManager] 로그인이 되어있지 않아 차트 데이터를 조회할 수 없습니다.");
                onFail?.Invoke(BackendState.NotLogin);
                return;
            }

            ProcessBackendAPI(
                $"{chartId} 차트 조회",
                (callback) => Backend.Chart.GetChartContents(chartId, (bro) => callback?.Invoke(bro)),
                onSuccess,
                onFail,
                3,
                true
            );
        
#endif
        }
        
        /// <summary>
        /// 게임 데이터를 안전하게 저장합니다
        /// </summary>
        public void SaveGameDataAsync(string tableId, Param param, Action<BackendReturnObject> onSuccess = null,
            Action<BackendState> onFail = null, Func<bool> isCurrent = null, bool usePopup = true)
        {
            isCurrent = BindFirstTutorialStageSaveGuard(tableId, param, isCurrent);
            if (isCurrent != null && !isCurrent()) return;
            if (tableId == "GameData") { SaveLegacyGameDataAsync(param, null, onSuccess, onFail); return; }
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else
            if (!_isSaveEnabled)
            {
                Debug.LogWarning("[BackendManager] 저장이 비활성화되어 있어 데이터가 저장되지 않습니다.");
                onFail?.Invoke(BackendState.NotSave);
                return;
            }
            
            if (!IsLogin || !_isLoaded)
            {
                Debug.LogError("[BackendManager] 로그인 또는 데이터 로드가 필요합니다");
                onFail?.Invoke(BackendState.NotLogin);
                return;
            }

            bool singleInsert = !IsStageDataTable(tableId);
            string writeAccount = null;
            if (singleInsert)
            {
                var session = CaptureWriteSession();
                if (session == null) { onFail?.Invoke(BackendState.NotLogin); return; }
                writeAccount = GameDataRestore.LegacyQuery.AccountInDate;
                var callerGuard = isCurrent;
                isCurrent = () => session() && (callerGuard == null || callerGuard());
            }
            
            // 유저 정보 조회를 위한 조건
            Where where = new Where();
            where.Equal("owner_inDate", singleInsert ? writeAccount : Backend.UserInDate);
            
            // 데이터 존재 확인 후 업데이트 또는 삽입
            bool queryCompleted = false;
            ProcessBackendAPI(
                $"{tableId} 데이터 확인",
                (callback) => {
                    bool replied = false;
                    SendOrdinaryGet(tableId, where, bro => {
                        if (singleInsert && replied) return;
                        replied = true;
                        callback?.Invoke(bro);
                    });
                },
                (getBro) => {
                    if (isCurrent != null && !isCurrent()) return;
                    if (singleInsert && queryCompleted) return;
                    queryCompleted = true;
                    var rows = getBro.FlattenRows();
                    
                    // 결과에 따라 삽입 또는 업데이트
                    if (rows != null && rows.Count > 0)
                    {
                        string inDate = getBro.GetInDate();
                        
                        // 업데이트 수행
                        ProcessBackendAPI(
                            $"{tableId} 데이터 업데이트",
                            (callback) => ObserveOrdinaryStageWrite(tableId, reply => Backend.GameData.UpdateV2(tableId, inDate, Backend.UserInDate, param, bro => reply(bro)), callback),
                            onSuccess,
                            onFail,
                            3,
                            true,
                            isCurrent
                        );
                    }
                    else
                    {
                        // 삽입 수행
                        bool insertIndeterminate = false;
                        ProcessBackendAPI(
                            $"{tableId} 데이터 삽입",
                            (callback) => {
                                if (singleInsert && !TryBeginOrdinaryUpsertInsert(writeAccount, tableId))
                                {
                                    Debug.LogWarning($"[BackendManager] {tableId} 이전 삽입 결과 확인 필요; 재전송하지 않습니다.");
                                    callback(null);
                                    return;
                                }
                                ObserveOrdinaryStageWrite(tableId, reply => SendOrdinaryInsert(tableId, param, reply), callback);
                            },
                            (insertBro) => {
                                if (singleInsert)
                                {
                                    NotifyOrdinaryInsert(insertBro, isCurrent);
                                    if (!isCurrent()) return;
                                }
                                else OnInsertGameDataHandler?.Invoke(insertBro);
                                if (!insertIndeterminate) onSuccess?.Invoke(insertBro);
                            },
                            state => {
                                if (state == BackendState.Indeterminate) insertIndeterminate = true;
                                onFail?.Invoke(state);
                            },
                            3,
                            singleInsert ? usePopup : true,
                            isCurrent,
                            singleInsert ? BackendRetryPolicy.SingleWrite : BackendRetryPolicy.Default
                        );
                    }
                },
                onFail,
                2,
                true,
                isCurrent
            );
        
#endif
        }
        
        /// <summary>
        /// 게임 데이터를 삽입합니다
        /// </summary>
        public void InsertGameDataAsync(string tableId, Param param, Action<BackendReturnObject> onSuccess = null,
            Action<BackendState> onFail = null, bool usePopup = true)
        {
            if (tableId == "GameData") { onFail?.Invoke(BackendState.NotSave); return; }
            if (!_isSaveEnabled)
            {
                Debug.LogWarning("[BackendManager] 저장이 비활성화되어 있어 데이터가 저장되지 않습니다.");
                onFail?.Invoke(BackendState.NotSave);
                return;
            }
            
            if (!IsLogin || !_isLoaded)
            {
                Debug.LogError("[BackendManager] 로그인 또는 데이터 로드가 필요합니다");
                onFail?.Invoke(BackendState.NotLogin);
                return;
            }

            bool singleInsert = !IsStageDataTable(tableId);
            var session = singleInsert ? CaptureWriteSession() : null;
            if (singleInsert && session == null) { onFail?.Invoke(BackendState.NotLogin); return; }
            bool insertIndeterminate = false;
            
            ProcessBackendAPI(
                $"{tableId} 데이터 삽입",
                (callback) => SendOrdinaryInsert(tableId, param, callback),
                (insertBro) => {
                    if (singleInsert)
                    {
                        NotifyOrdinaryInsert(insertBro, session);
                        if (!session()) return;
                    }
                    else OnInsertGameDataHandler?.Invoke(insertBro);
                    if (!insertIndeterminate) onSuccess?.Invoke(insertBro);
                },
                state => {
                    if (singleInsert && state == BackendState.Indeterminate) insertIndeterminate = true;
                    onFail?.Invoke(state);
                },
                3,
                usePopup,
                session,
                singleInsert ? BackendRetryPolicy.SingleWrite : BackendRetryPolicy.Default
            );
        }
        
        /// <summary>
        /// 게임 데이터를 업데이트합니다
        /// </summary>
        public void UpdateGameDataAsync(string tableId, string inDate, Param param, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
            if (tableId == "GameData") { SaveLegacyGameDataAsync(param, inDate, onSuccess, onFail); return; }
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else
            if (!_isSaveEnabled)
            {
                Debug.LogWarning("[BackendManager] 저장이 비활성화되어 있어 데이터가 저장되지 않습니다.");
                onFail?.Invoke(BackendState.NotSave);
                return;
            }
            
            if (!IsLogin || !_isLoaded)
            {
                Debug.LogError("[BackendManager] 로그인 또는 데이터 로드가 필요합니다");
                onFail?.Invoke(BackendState.NotLogin);
                return;
            }
            
            ProcessBackendAPI(
                $"{tableId} 데이터 업데이트",
                (callback) => Backend.GameData.UpdateV2(tableId, inDate, Backend.UserInDate, param, (bro) => callback?.Invoke(bro)),
                onSuccess,
                onFail,
                3,
                true
            );
        
#endif
        }

        #endregion
        
        #region 데이터 관련 메서드 (동기)

        /// <summary>
        /// 유저 데이터를 조회합니다 (동기식)
        /// </summary>
        public BackendReturnObject GetMyData(string tableId)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

#if PANDA_QA_PLAYER
            RequireLiveBackendOwner();
#endif
            if (tableId == "GameData") InvalidateGameDataRestore();
            if (!Backend.IsLogin && !_isLogin)
            {
                Debug.LogError("[BackendManager] 로그인이 되어있지 않아 데이터를 조회할 수 없습니다.");
                return null;
            }
            
            // 유저 조건 생성
            Where where = new Where();
            where.Equal("owner_inDate", Backend.UserInDate);
            
            BackendReturnObject bro = ProcessBackendAPISync(
                $"{tableId} 데이터 조회",
                () => Backend.GameData.Get(tableId, where),
                3,
                true
            );
            
            if (bro != null && bro.IsSuccess())
            {
                _isLoaded = true;
            }
            
            return bro;
        
#endif
        }

        /// <summary>
        /// 차트 데이터를 조회합니다 (동기식)
        /// </summary>
        public BackendReturnObject GetChartData(string chartId)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            if (!Backend.IsLogin && !_isLogin)
            {
                Debug.LogError("[BackendManager] 로그인이 되어있지 않아 차트 데이터를 조회할 수 없습니다.");
                return null;
            }
            
            return ProcessBackendAPISync(
                $"{chartId} 차트 조회",
                () => Backend.Chart.GetChartContents(chartId),
                3,
                true
            );
        
#endif
        }

        /// <summary>
        /// 게임 데이터를 안전하게 저장합니다 (동기식)
        /// GameData만 공통 비동기 큐를 사용한다. true는 반환 전에 성공 확정된 경우뿐이며,
        /// false는 대기/미확정일 수도 있다. 완료 확인이 필요하면 RequestGameDataSave를 사용한다.
        /// 다른 테이블의 삽입도 false가 서버 미반영 확정이라는 뜻은 아니다.
        /// </summary>
        public bool SaveGameData(string tableId, Param param, Func<bool> isCurrent = null)
        {
            isCurrent = BindFirstTutorialStageSaveGuard(tableId, param, isCurrent);
            if (isCurrent != null && !isCurrent()) return false;
            if (tableId == "GameData") return SaveLegacyGameData(param, null);
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            if (!_isSaveEnabled)
            {
                Debug.LogWarning("[BackendManager] 저장이 비활성화되어 있어 데이터가 저장되지 않습니다.");
                return false;
            }

            if (!IsLogin || !_isLoaded)
            {
                Debug.LogError("[BackendManager] 로그인 또는 데이터 로드가 필요합니다");
                return false;
            }

            bool singleInsert = !IsStageDataTable(tableId);
            string writeAccount = null;
            if (singleInsert)
            {
                var session = CaptureWriteSession();
                if (session == null) return false;
                writeAccount = GameDataRestore.LegacyQuery.AccountInDate;
                var callerGuard = isCurrent;
                isCurrent = () => session() && (callerGuard == null || callerGuard());
            }

            // 유저 정보 조회를 위한 조건
            Where where = new Where();
            where.Equal("owner_inDate", singleInsert ? writeAccount : Backend.UserInDate);
            
            // 데이터 존재 확인
            BackendReturnObject getBro = ProcessBackendAPISync(
                $"{tableId} 데이터 확인",
                () => Backend.GameData.Get(tableId, where),
                2,
                true,
                isCurrent
            );

            if (isCurrent != null && !isCurrent()) return false;
            
            if (getBro == null || !getBro.IsSuccess())
            {
                Debug.LogError($"[BackendManager] {tableId} 데이터 조회 실패");
                return false;
            }
            
            var rows = getBro.FlattenRows();
            
            // 결과에 따라 삽입 또는 업데이트
            if (rows != null && rows.Count > 0)
            {
                string inDate = getBro.GetInDate();
                
                // 업데이트 수행
                BackendReturnObject updateBro = ProcessBackendAPISync(
                    $"{tableId} 데이터 업데이트",
                    () => ObserveOrdinaryStageWrite(tableId, () => Backend.GameData.UpdateV2(tableId, inDate, Backend.UserInDate, param)),
                    3,
                    true,
                    isCurrent
                );
                
                return updateBro != null && updateBro.IsSuccess();
            }
            else
            {
                // 삽입 수행
                BackendReturnObject insertBro = ProcessBackendAPISync(
                    $"{tableId} 데이터 삽입",
                    () => {
                        if (singleInsert && !TryBeginOrdinaryUpsertInsert(writeAccount, tableId))
                        {
                            Debug.LogWarning($"[BackendManager] {tableId} 이전 삽입 결과 확인 필요; 재전송하지 않습니다.");
                            return null;
                        }
                        return ObserveOrdinaryStageWrite(tableId, () => Backend.GameData.Insert(tableId, param));
                    },
                    3,
                    true,
                    isCurrent,
                    singleInsert ? BackendRetryPolicy.SingleWrite : BackendRetryPolicy.Default
                );
                
                if (insertBro != null && insertBro.IsSuccess())
                {
                    if (singleInsert)
                    {
                        NotifyOrdinaryInsert(insertBro, isCurrent);
                        if (!isCurrent()) return false;
                    }
                    else OnInsertGameDataHandler?.Invoke(insertBro);
                    return true;
                }
                
                return false;
            }
        
#endif
        }

        /// <summary>
        /// 게임 데이터를 삽입합니다 (동기식). false는 서버 처리 여부 미확정일 수도 있습니다.
        /// </summary>
        public bool InsertGameData(string tableId, Param param)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            if (tableId == "GameData") return false;
            if (!_isSaveEnabled)
            {
                Debug.LogWarning("[BackendManager] 저장이 비활성화되어 있어 데이터가 저장되지 않습니다.");
                return false;
            }
            
            if (!IsLogin || !_isLoaded)
            {
                Debug.LogError("[BackendManager] 로그인 또는 데이터 로드가 필요합니다");
                return false;
            }

            bool singleInsert = !IsStageDataTable(tableId);
            var session = singleInsert ? CaptureWriteSession() : null;
            if (singleInsert && session == null) return false;
            
            BackendReturnObject insertBro = ProcessBackendAPISync(
                $"{tableId} 데이터 삽입",
                () => Backend.GameData.Insert(tableId, param),
                3,
                true,
                session,
                singleInsert ? BackendRetryPolicy.SingleWrite : BackendRetryPolicy.Default
            );
            
            if (insertBro != null && insertBro.IsSuccess())
            {
                if (singleInsert)
                {
                    NotifyOrdinaryInsert(insertBro, session);
                    if (!session()) return false;
                }
                else OnInsertGameDataHandler?.Invoke(insertBro);
                return true;
            }
            
            return false;
        
#endif
        }

        /// <summary>
        /// 게임 데이터를 업데이트합니다 (동기식)
        /// GameData는 공통 비동기 큐에 접수하며, 대기 중이면 false다(미반영 확정의 뜻이 아님).
        /// 완료 확인이 필요하면 RequestGameDataSave를 사용한다. 다른 테이블은 기존 동기식이다.
        /// </summary>
        public bool UpdateGameData(string tableId, string inDate, Param param)
        {
            if (tableId == "GameData") return SaveLegacyGameData(param, inDate);
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else
            if (!_isSaveEnabled)
            {
                Debug.LogWarning("[BackendManager] 저장이 비활성화되어 있어 데이터가 저장되지 않습니다.");
                return false;
            }
            
            if (!IsLogin || !_isLoaded)
            {
                Debug.LogError("[BackendManager] 로그인 또는 데이터 로드가 필요합니다");
                return false;
            }
            
            BackendReturnObject updateBro = ProcessBackendAPISync(
                $"{tableId} 데이터 업데이트",
                () => Backend.GameData.UpdateV2(tableId, inDate, Backend.UserInDate, param),
                3,
                true
            );
            
            return updateBro != null && updateBro.IsSuccess();
        
#endif
        }

        #endregion

        #region 로그 및 오류 처리

        /// <summary>
        /// 백엔드 오류를 분류하고 적절한 처리 방향을 결정합니다
        /// </summary>
        public BackendState HandleError(BackendReturnObject bro)
        {
            if (IsSessionExpiryBlocked) return BackendState.NotLogin;
            if (bro == null)
                return BackendState.Failure;
                
            if (bro.IsSuccess())
                return BackendState.Success;
            
            // 오류 유형 분석
            string errorCode = bro.GetErrorCode();
            string statusCode = bro.GetStatusCode();
            
            // GPGS2 인증 코드 관련 에러는 어떤 상태 코드여도 토큰 갱신 불가 → 즉시 실패
            string broMessage = bro.GetMessage() ?? "";
            if (broMessage.Contains("GPGS2"))
            {
                Debug.LogError($"[BackendManager] GPGS2 인증 코드 오류 (서버 설정 확인 필요): {broMessage}");
                return BackendState.Failure;
            }

            // 상태 코드별 처리
            switch (statusCode)
            {
                case "401": // 인증 오류
                    if (errorCode == "BadUnauthorizedException" || 
                        errorCode == "UnauthorizedSessionException")
                    {
                        // 토큰 갱신 시도
                        if (RefreshTheBackendToken(1))
                            return BackendState.Retry;
                        else
                            return BackendState.Failure;
                    }
                    break;
                    
                case "400": // 요청 오류 (일반적으로 재시도해도 동일 결과)
                    return BackendState.Failure;
                    
                case "403": // 권한 오류
                    if (bro.IsTooManyRequestError())
                    {
                        Debug.LogWarning("[BackendManager] 과도한 요청으로 잠시 차단됨. 5분 후 다시 시도해주세요.");
                        return BackendState.Failure;
                    }
                    break;
                    
                case "408": // 타임아웃
                case "500": // 서버 오류
                case "502": // 게이트웨이 오류
                case "503": // 서비스 일시 중지
                    return BackendState.Retry;
                    
                case "429": // 요청 제한 초과
                    Debug.LogWarning("[BackendManager] 요청 제한을 초과했습니다. 잠시 후 다시 시도해주세요.");
                    return BackendState.Retry;
            }
            
            // 뒤끝의 확장된 오류 확인 메서드 사용
            if (bro.IsClientRequestFailError())
            {
                Debug.Log("[BackendManager] 일시적인 네트워크 문제. 재시도합니다.");
                return BackendState.Retry;
            }
            else if (bro.IsServerError())
            {
                Debug.Log("[BackendManager] 서버 오류. 재시도합니다.");
                return BackendState.Retry;
            }
            else if (bro.IsMaintenanceError())
            {
                ShowPopup("서버 점검중", "현재 서버 점검중 입니다. 점검이 끝난 후 접속해 주세요.");
                ShowPopupExitButton();
                return BackendState.Maintainance;
            }
            else if (bro.IsBadAccessTokenError())
            {
                // GPGS2 serverAuthCode 관련 에러는 토큰 갱신 불가 - 즉시 실패 처리
                string msg = bro.GetMessage();
                if (msg != null && msg.Contains("GPGS2"))
                {
                    Debug.LogError($"[BackendManager] GPGS2 인증 코드 오류 (토큰 갱신 불가): {msg}");
                    return BackendState.Failure;
                }
                return IsLogin && RefreshTheBackendToken(3) ? BackendState.Retry : BackendState.Failure;
            }
            
            // 기타 오류
            Debug.LogError($"[BackendManager] 처리되지 않은 오류: {errorCode}, {bro.GetMessage()}");
            return BackendState.Failure;
        }
        
        /// <summary>
        /// 뒤끝 토큰 갱신을 시도합니다
        /// </summary>
        public bool RefreshTheBackendToken(int maxRetries)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            RequireLiveBackendOwner();
            if (IsSessionExpiryBlocked) return false;
            if (maxRetries <= 0)
            {
                Debug.Log("[BackendManager] 토큰 갱신 실패");
                return false;
            }
            
            BackendReturnObject callback;
#if UNITY_EDITOR
            if (_editorRefreshToken != null) callback = _editorRefreshToken();
            else
#endif
                callback = Backend.BMember.RefreshTheBackendToken();

            if (IsSessionExpiryBlocked) return false;
            if (_isLogin && IsExpiredRefreshResponse(callback))
            {
                OnOtherDeviceLoginDetected();
                return false;
            }

            if (callback == null)
            {
                Debug.LogError("[BackendManager] 토큰 갱신 실패: 응답 없음");
                return false;
            }

            if (callback.IsSuccess())
            {
                Debug.Log("[BackendManager] 토큰 갱신 성공");
                return true;
            }
            else
            {
                if (callback.IsClientRequestFailError() || callback.IsServerError())
                {
                    return RefreshTheBackendToken(maxRetries - 1);
                }
                
                Debug.LogError($"[BackendManager] 토큰 갱신 실패: {callback.GetMessage()}");
                return false;
            }
        
#endif
        }
        
        /// <summary>
        /// 오류 로그를 서버에 업로드합니다 (동기)
        /// </summary>
        public bool ErrorLogUpload(BackendReturnObject errorBro)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            if (!Backend.IsLogin || !_isLogin)
                return false;

            try
            {
                Param logParam = new Param();
                logParam.Add("ErrorLog", errorBro.ToString());
                
                // 오류 발생 시간 추가
                logParam.Add("Timestamp", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                
                // 디바이스 정보 추가
                logParam.Add("Device", SystemInfo.deviceModel);
                logParam.Add("OS", SystemInfo.operatingSystem);
                
                BackendReturnObject bro = ProcessBackendAPISync(
                    "오류 로그 업로드",
                    () => Backend.GameLog.InsertLogV2("ErrorLogs", logParam),
                    1,  // 한 번만 시도
                    false // 팝업 표시 안 함
                );
                
                return bro != null && bro.IsSuccess();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[BackendManager] 오류 로그 업로드 중 예외 발생: {ex.Message}");
                return false;
            }
        
#endif
        }
        
        /// <summary>
        /// 일반 로그를 서버에 업로드합니다 (동기)
        /// </summary>
        public bool LogUpload(string logName, string logDescription)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            if (!Backend.IsLogin || !_isLogin)
                return false;

            try
            {
                Param logParam = new Param();
                logParam.Add(logName, logDescription);
                logParam.Add("Timestamp", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                
                BackendReturnObject bro = ProcessBackendAPISync(
                    "일반 로그 업로드",
                    () => Backend.GameLog.InsertLogV2("UserLogs", logParam),
                    1,  // 한 번만 시도
                    false // 팝업 표시 안 함
                );
                
                return bro != null && bro.IsSuccess();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[BackendManager] 로그 업로드 중 예외 발생: {ex.Message}");
                return false;
            }
        
#endif
        }
        
        /// <summary>
        /// 버그 리포트를 서버에 업로드합니다 (비동기)
        /// </summary>
        public void BugReportUploadAsync(string userId, string email, string logDescription, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            if (!Backend.IsLogin || !_isLogin)
            {
                onFail?.Invoke(BackendState.NotLogin);
                return;
            }

            Param logParam = new Param();
            logParam.Add("Description", logDescription);
            logParam.Add("Email", email);
            logParam.Add("UserId", userId);
            logParam.Add("Timestamp", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            
            ProcessBackendAPI(
                "버그 리포트 업로드",
                (callback) => Backend.GameLog.InsertLogV2("BugReport", logParam, (bro) => callback?.Invoke(bro)),
                onSuccess,
                onFail,
                1,
                false
            );
        
#endif
        }
        
        /// <summary>
        /// 버그 리포트를 서버에 업로드합니다 (동기)
        /// </summary>
        public bool BugReportUpload(string userId, string email, string logDescription)
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Live backend is unavailable in the QA Player.");
#else

            if (!Backend.IsLogin || !_isLogin)
            {
                Debug.LogError("[BackendManager] 로그인이 되어있지 않아 버그 리포트를 업로드할 수 없습니다.");
                return false;
            }

            Param logParam = new Param();
            logParam.Add("Description", logDescription);
            logParam.Add("Email", email);
            logParam.Add("UserId", userId);
            logParam.Add("Timestamp", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            
            BackendReturnObject bro = ProcessBackendAPISync(
                "버그 리포트 업로드",
                () => Backend.GameLog.InsertLogV2("BugReport", logParam),
                1,  // 한 번만 시도
                false // 팝업 표시 안 함
            );
            
            return bro != null && bro.IsSuccess();
        
#endif
        }

        #endregion

        #region 애플리케이션 생명주기

        private void OnApplicationPause(bool isPaused)
        {
#if PANDA_QA_PLAYER
            // No external event or token activity without a verified QA owner.
            return;
#else
            if (IsOfflineOwner) return;
            if (IsSessionExpiryBlocked) return;
            if (isPaused)
            {
                // 앱이 백그라운드로 전환될 때
                Debug.Log("[BackendManager] 앱 일시정지, 중요 데이터 저장 시도...");
                
                if (_isLogin && _isSaveEnabled)
                {
                    DebugLog.Log("11");
                    OnPauseHandler?.Invoke();
                }
            }
            else
            {
                // 앱이 포그라운드로 돌아올 때
                Debug.Log("[BackendManager] 앱 재시작");
                OnResumeHandler?.Invoke();
                // 토큰 유효성 검증
                CheckTokenValidity();
            }
#endif
        }
        
        private void OnApplicationQuit()
        {
#if PANDA_QA_PLAYER
            return;
#else
            if (IsOfflineOwner) return;
            if (IsSessionExpiryBlocked) return;
            // 앱 종료 시
            if (_isLogin && _isSaveEnabled)
            {
                Debug.Log("[BackendManager] 앱 종료, 중요 데이터 저장 시도...");
                OnExitHandler?.Invoke();
            }
#endif
        }

        private void CheckTokenValidity()
        {
#if PANDA_QA_PLAYER
            return;
#else
            if (IsOfflineOwner) return;
            if (IsSessionExpiryBlocked) return;
            // 광고 재생 중에는 토큰 검사 생략 (ad 오버레이로 인한 일시적 네트워크 실패 → 오탐 방지)
            if (AdManager.HasInstance && AdManager.IsAdPlaying)
            {
                Debug.Log("[BackendManager] 광고 재생 중 - 토큰 유효성 검사 건너뜀");
                return;
            }

            if (_isLogin)
            {
                // 토큰 유효성 검사를 위한 API 호출
                ProcessBackendAPISync(
                    "토큰 유효성 검사",
                    () => Backend.BMember.GetUserInfo(),
                    1,  // 한 번만 시도
                    false // 팝업 표시 안 함
                );

            }
#endif
        }

        #endregion

        /// <summary>
        /// 팝업을 표시합니다
        /// </summary>
        public void ShowPopup(Func<string> title, Func<string> description)
        {
            if (PopupManager.Instance != null) PopupManager.Instance.ShowPopup(title, description);
        }

        public void SetPopupButton1(Func<string> text, Action clicked)
        {
            if (PopupManager.Instance != null) PopupManager.Instance.SetPopupButton1(text, clicked);
        }

        public void SetPopupButton2(Func<string> text, Action clicked)
        {
            if (PopupManager.Instance != null) PopupManager.Instance.SetPopupButton2(text, clicked);
        }

        public void ShowPopup(string title, string description)
        {
            // 사용자 팝업 매니저 연동
            if (PopupManager.Instance != null)
                PopupManager.Instance.ShowPopup(title, description);
            else
                Debug.LogWarning($"[BackendManager] 팝업 표시: {title} - {description}");
        }

        public void ShowPopupExitButton()
        {
            // 사용자 팝업 매니저 연동
            if (PopupManager.Instance != null)
                PopupManager.Instance.SetPopupButton2("종료", ExitApp);
            else
                Debug.LogWarning("[BackendManager] 팝업 종료 버튼 표시");
        }

        public void SetPopupButton1(string buttonText, Action buttonClicked)
        {
            if (PopupManager.Instance != null)
                PopupManager.Instance.SetPopupButton1(buttonText, buttonClicked);
            else
                Debug.LogWarning($"[BackendManager] 버튼 설정: {buttonText}");
        }

        public void SetPopupButton2(string buttonText, Action buttonClicked)
        {
            if (PopupManager.Instance != null)
                PopupManager.Instance.SetPopupButton2(buttonText, buttonClicked);
            else
                Debug.LogWarning($"[BackendManager] 버튼 설정: {buttonText}");
        }
        
        /// <summary>
        /// 앱을 종료합니다
        /// </summary>
        private void ExitApp()
        {
            Application.Quit();
        }
    }
}


#else
using BackEnd;
using LitJson;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Data;
using UnityEngine;

namespace Muks.BackEnd
{
    /// <summary>서버와의 연결 상태을 확인 하는 열거형</summary>
    public enum BackendState
    {
        NotSave,
        NotLogin,
        Failure,
        Maintainance,
        Retry,
        Success,
        Indeterminate,
    }

    internal enum BackendRetryPolicy { Default, SingleWrite }

    /// <summary>GameData SDK boundary. Tests inject a memory fake without constructing/initializing a Unity singleton.</summary>
    public interface IGameDataBackendTransport
    {
        bool LoggedIn { get; }
        bool NativeLoggedIn { get; }
        string AccountInDate { get; }
        void Get(string accountInDate, Action<BackendReturnObject> callback);
        void Insert(Param values, Action<BackendReturnObject> callback);
        void Update(GameDataSaveTarget target, Param values, Action<BackendReturnObject> callback);
        Param LatestValues();
        bool GameplaySaveAllowed { get; }
        IReadOnlyList<StaffData> ReadCatalog();
        bool Restore(BackendReturnObject response);
        Param InitialValues();
    }

    /// <summary>Existing Stage reads and legacy application boundary; no migration writes.</summary>
    public interface IStageDataLoadTransport
    {
        void Get(EStage stage, string accountInDate, Func<bool> isCurrent, Action<BackendReturnObject> callback);
        BackendReturnObject Get(EStage stage, string accountInDate, Func<bool> isCurrent);
        bool Apply(EStage stage, BackendReturnObject response, Func<bool> isCurrent, bool asynchronous);
        StaffStageRuntimeSnapshot ReadStaff(EStage stage);
    }

    /// <summary>뒤끝과 연동할 수 있게 해주는 싱글톤 클래스</summary>
    public partial class BackendManager : MonoBehaviour
    {
        public static event Action OnGuestSignupHandler;
        public static event Action OnGuestLoginHandler;
        public static event Action<BackendReturnObject> OnInsertGameDataHandler;

        public static event Action OnPauseHandler;
        public static event Action OnResumeHandler;
        public static event Action OnExitHandler;

        public static BackendManager Instance
        {
            get
            {
                if (_instance == null)
                {
#if UNITY_EDITOR
                    if (CustomerPartyManualPlayBootstrap.Active || CustomerPartyManualPlayBootstrap.ApProtectionRequired)
                        throw new InvalidOperationException("Manual Play has no memory Backend owner; online fallback is blocked.");
#endif
                    GameObject obj = new GameObject("BackendManager");
                    _instance = obj.AddComponent<BackendManager>();
                    if (Application.isPlaying)
                        DontDestroyOnLoad(obj);
                }

                return _instance;
            }
        }

        private static BackendManager _instance;
        // Runtime callback guards must never create an SDK owner just to check its lifetime.
        internal static BackendManager ExistingInstance => _instance;

#if UNITY_EDITOR
        // Never serialized into a Scene/Prefab or available in a player build. This owner is not Instance.
        [NonSerialized] private bool _editorOfflineOwner;
        private static bool _creatingEditorOfflineOwner;
        private static GameObject _editorOfflineHostBeingCreated;
        public bool IsEditorOfflineOwner => _editorOfflineOwner;
        private Func<DateTime> _editorOfflineUtcClock;
        public void SetEditorOfflineUtcClock(Func<DateTime> clock)
        {
            if (!_editorOfflineOwner || clock == null)
                throw new InvalidOperationException("An owned offline Editor session and explicit clock are required.");
            _editorOfflineUtcClock = clock;
        }

        /// <summary>
        /// A real detached owner, fully injected before activation/Awake. Its synthetic memory-transport
        /// policy is not evidence of actual SDK initialization. Production singleton/settings are untouched.
        /// </summary>
        public static BackendManager CreateEditorOfflineOwner(IGameDataBackendTransport game,
            IStageDataLoadTransport stage, IStaffPurchaseWallet wallet,
            Func<IReadOnlyList<GachaData>, GachaStaffData> draw,
            Action<StaffGachaPurchaseExecution> effects)
        {
            if (game == null || stage == null || wallet == null || draw == null || effects == null)
                throw new ArgumentNullException("All offline owner dependencies must be provided.");
            if (_creatingEditorOfflineOwner) throw new InvalidOperationException("Offline owner creation is already in progress.");
            var host = new GameObject("StaffGacha Offline Backend") { hideFlags = HideFlags.HideAndDontSave };
            host.SetActive(false);
            _creatingEditorOfflineOwner = true;
            _editorOfflineHostBeingCreated = host;
            try
            {
                var owner = host.AddComponent<BackendManager>();
                owner._editorOfflineOwner = true;
                owner._gameDataTransport = game;
                owner._stageDataTransport = stage;
                owner._staffPurchaseWallet = wallet;
                owner.StaffPurchaseDraw = draw;
                owner.StaffPurchaseCommittedEffects = effects;
                bool memoryTransportInitialized = false;
                var settings = new GameDataSdkRetrySettings(typeof(Backend).Assembly.GetName().Version, false, false, true);
                GameDataSdkInitializationPolicy.ObserveInitialization(() => settings, () => memoryTransportInitialized,
                    () => { memoryTransportInitialized = true; return new GameDataRawResponse(true, "200", null, "Offline memory transport"); },
                    out owner._gameDataInitializationPolicy);
                if (owner._gameDataInitializationPolicy == null || !owner._gameDataInitializationPolicy.IsSupported)
                    throw new InvalidOperationException("The installed SDK version is unsupported by this offline exercise.");
                host.SetActive(true);
                return owner;
            }
            catch
            {
                // This host belongs solely to this factory, never to the production scene or singleton.
                if (Application.isPlaying) Destroy(host); else DestroyImmediate(host);
                throw;
            }
            finally { _editorOfflineHostBeingCreated = null; _creatingEditorOfflineOwner = false; }
        }

        /// <summary>Owner-lifetime cleanup only. EditMode may not invoke MonoBehaviour.OnDestroy.</summary>
        public void DestroyEditorOfflineOwner()
        {
            if (!_editorOfflineOwner) throw new InvalidOperationException("Only a detached offline Editor owner can be disposed here.");
            if (this == null || _destroyCleanupDone) return;
            GameObject host = gameObject;
            OnDestroy(); // Invalidates evidence and releases owned display data; never clears target locks.
            if (Application.isPlaying) Destroy(host); else DestroyImmediate(host);
        }
#endif

        private bool IsOfflineOwner
        {
            get
            {
#if UNITY_EDITOR
                return _editorOfflineOwner;
#else
                return false;
#endif
            }
        }
        private bool SavingEnabledForOwner => !IsSessionExpiryBlocked && (IsOfflineOwner || _isSaveEnabled);
        private void RequireLiveBackendOwner()
        {
#if UNITY_EDITOR
            // This persists for the complete AP-owned lifecycle, including a lost owner.
            // Memory transports do not enter this live SDK path.
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Backend.LiveOwner");
#endif
            if (IsOfflineOwner) throw new InvalidOperationException("This Editor owner permits injected memory transport only.");
        }

        // 저장 가능 상태를 추적하는 플래그
        private static bool _isSaveEnabled = true;
        public static bool IsSaveEnabled => _isSaveEnabled && !IsSessionExpired;

        /// <summary>이 값이 참일 때만 서버에 정보를 보냅니다.(로그인 실패인데 정보를 보내면 서버 정보가 초기화)</summary> 
        private bool _isLogin = false;
        public bool IsLogin => _isLogin;

        private bool _isLoaded = false;
        public bool IsLoaded => _isLoaded;

        // 실제 초기화 경계에서 얻은 증거만 보관한다. Inspector의 현재 값으로 대체하지 않는다.
        private GameDataSdkInitializationPolicy _gameDataInitializationPolicy;

        // DontDestroyOnLoad 수명: 씬 해제와 계정/조회 세대 무효화는 별개이다.
        private GameDataRestoreContext _gameDataRestoreContext;
        private GameDataAuthenticationAttempt _authenticationInFlight;
        private IGameDataBackendTransport _gameDataTransport;
        private GameDataSaveCoordinator _gameDataSaveCoordinator;
        private GameDataRestoreQuery _gameDataSaveQuery;
        private StaffAccountRuntime _staffAccountRuntime;
        private Func<bool> _gameDataGameplayGate;
        private IStageDataLoadTransport _stageDataTransport;
        private StaffStageMigrationCollection _stageMigrationCollection;
        private long _stageRoundSerial;
        private List<StaffMigrationExecution> _staffMigrationExecutions;
        public StaffMigrationExecution CurrentStaffMigrationExecution { get; private set; }
        public IReadOnlyList<StaffMigrationExecution> StaffMigrationExecutions =>
            (_staffMigrationExecutions ?? (_staffMigrationExecutions = new List<StaffMigrationExecution>())).AsReadOnly();
        public event Action<StaffMigrationExecution> StaffMigrationCompleted;
        public bool IsStaffMigrationProtected =>
            GameDataSaveCoordinator.IsStaffMigrationTargetProtected(GameDataRestore.LegacyTarget);
        public bool IsStaffPurchaseProtected =>
            GameDataSaveCoordinator.IsStaffPurchaseTargetProtected(GameDataRestore.LegacyTarget);
        public bool IsStaffMutationProtected => IsStaffMigrationProtected || IsStaffPurchaseProtected || IsFirstTutorialProtected || IsQuestStaffGrantProtected || IsGachaEconomyProtected;
        private bool _startingStaffPurchase;
        private List<StaffGachaPurchaseExecution> _staffPurchaseExecutions;
        private IStaffPurchaseWallet _staffPurchaseWallet;
        public IStaffPurchaseWallet StaffPurchaseWallet
        {
            get => _staffPurchaseWallet ?? (IsOfflineOwner
                ? throw new InvalidOperationException("Offline purchase wallet is missing.") : UserInfo.StaffPurchaseWallet);
            set => _staffPurchaseWallet = value;
        }
        // Same runtime boundary, deterministic selector injection only for isolated tests. No test UI bypass.
        public Func<IReadOnlyList<GachaData>, GachaStaffData> StaffPurchaseDraw { get; set; }
        public Action<StaffGachaPurchaseExecution> StaffPurchaseCommittedEffects { get; set; }
#if UNITY_EDITOR
        // Optional isolated QA restriction only. True still requires every production check below.
        // Read-only/idempotent: both button readiness and actual acceptance consult this before reserving/drawing.
        public Func<StaffGachaPurchaseType, bool> EditorStaffPurchaseAdmission { get; set; }
#endif
        public StaffGachaPurchaseExecution CurrentStaffPurchaseExecution { get; private set; }
        public StaffGachaPurchaseExecution LastCompletedStaffPurchaseExecution { get; private set; }
        public event Action<StaffGachaPurchaseExecution> StaffPurchaseCompleted;
        public StaffStageMigrationCollection StageMigrationCollection
        {
            get { _stageMigrationCollection?.RefreshValidity(); return _stageMigrationCollection; }
        }
        // Point-in-time validation only. Neither method saves, re-queries nor switches staff ownership.
        public StaffMigrationPreparationResult PrepareStaffMigration() => _stageMigrationCollection == null
            ? new StaffMigrationPreparationResult(StaffMigrationPreparationStatus.NotStarted,
                error: "현재 Stage 수집 회차가 없습니다.")
            : _stageMigrationCollection.PrepareMigration();
        public StaffMigrationPreparationResult RevalidateStaffMigration(StaffMigrationPreparation preparation) =>
            _stageMigrationCollection == null
                ? new StaffMigrationPreparationResult(StaffMigrationPreparationStatus.NotStarted,
                    error: "현재 Stage 수집 회차가 없습니다.")
                : _stageMigrationCollection.RevalidateMigration(preparation);
        private IStageDataLoadTransport StageDataTransport => _stageDataTransport ??
            (IsOfflineOwner ? throw new InvalidOperationException("Offline Stage transport is missing.")
                : (_stageDataTransport = new SdkStageDataLoadTransport(this)));
        public GameDataSaveCoordinator CurrentGameDataSaveCoordinator => _gameDataSaveCoordinator;
        // The runtime rechecks the current restore/query on every access; old account values are not reused.
        public StaffAccountRuntime StaffRuntime => _staffAccountRuntime ??
            (_staffAccountRuntime = new StaffAccountRuntime(() => GameDataRestore.Result,
                () => GameDataRestore.LegacyQuery, CanChangeStaffRuntime, () => GameDataTransport.ReadCatalog(),
                () => IsStaffMutationProtected));
        private IGameDataBackendTransport GameDataTransport => _gameDataTransport ??
            (IsOfflineOwner ? throw new InvalidOperationException("Offline GameData transport is missing.")
                : (_gameDataTransport = new SdkGameDataBackendTransport(this)));

        private sealed class SdkGameDataBackendTransport : IGameDataBackendTransport
        {
            private readonly BackendManager _owner;
            public SdkGameDataBackendTransport(BackendManager owner) {
#if UNITY_EDITOR
                owner.RequireLiveBackendOwner();
#endif
                _owner = owner;
            }
            public bool LoggedIn => _owner._isLogin && Backend.IsLogin;
            public bool NativeLoggedIn => Backend.IsLogin;
            public string AccountInDate
            {
                get
                {
#if UNITY_EDITOR
                    // A cached live transport may outlast the point where the AP fence is armed.
                    _owner.RequireLiveBackendOwner();
#endif
                    return Backend.UserInDate;
                }
            }
            public void Get(string accountInDate, Action<BackendReturnObject> callback)
            {
#if UNITY_EDITOR
                _owner.RequireLiveBackendOwner();
#endif
                var where = new Where();
                where.Equal("owner_inDate", accountInDate);
                Backend.GameData.Get("GameData", where, bro => callback(bro));
            }
            public void Insert(Param values, Action<BackendReturnObject> callback)
            {
#if UNITY_EDITOR
                _owner.RequireLiveBackendOwner();
#endif
                Backend.GameData.Insert("GameData", values, bro => callback(bro));
            }
            public void Update(GameDataSaveTarget target, Param values, Action<BackendReturnObject> callback)
            {
#if UNITY_EDITOR
                _owner.RequireLiveBackendOwner();
#endif
                Backend.GameData.UpdateV2("GameData", target.RowInDate, target.AccountInDate, values, bro => callback(bro));
            }
            public Param LatestValues()
            {
                UserInfo.ApplyDailyWeeklyResetIfNeeded();
                return UserInfo.GetSaveUserData();
            }
            public bool GameplaySaveAllowed => UserInfo.IsFirstTutorialClear && !UserInfo.IsTutorialStart;
            public IReadOnlyList<StaffData> ReadCatalog() => Resources.LoadAll<StaffData>("StaffData");
            public bool Restore(BackendReturnObject response) => UserInfo.TryLoadGameData(response);
            public Param InitialValues() => LoadUserData.CreateInitialGameData(ServerUtcClock.KoreaTime(_owner.ServerTime));
        }

        private sealed class SdkStageDataLoadTransport : IStageDataLoadTransport, IStageDataWriteTransport
        {
            private readonly BackendManager _owner;
            public SdkStageDataLoadTransport(BackendManager owner) {
#if UNITY_EDITOR
                owner.RequireLiveBackendOwner();
#endif
                _owner = owner;
            }
            public void Get(EStage stage, string accountInDate, Func<bool> isCurrent,
                Action<BackendReturnObject> callback)
            {
                if (!isCurrent()) return;
                var where = new Where();
                where.Equal("owner_inDate", accountInDate);
                BackendReturnObject lastResponse = null;
                GameDataRestoreQuery query = _owner.GameDataRestore.LegacyQuery;
                long round = _owner._stageRoundSerial;
                _owner.ProcessBackendAPI(stage + "Data 데이터 조회", next =>
                {
                    if (!isCurrent()) return; // Includes delayed popup/automatic read retries.
                    Backend.GameData.Get(stage + "Data", where, bro =>
                    {
                        if (!isCurrent()) return; // Before HandleError/retry/legacy application.
                        lastResponse = bro;
                        next(bro);
                    });
                }, bro => { if (isCurrent()) callback(bro); },
                state =>
                {
                    if (!isCurrent()) return;
                    callback(lastResponse);
                    // A terminal response cannot be replaced in the same collection. An explicit UI retry
                    // starts a fresh all-Stage round, retaining the existing read retry affordance.
                    _owner.SetPopupButton1("재시도", () => _owner.RetryStageCollection(query, round));
                });
            }
            public BackendReturnObject Get(EStage stage, string accountInDate, Func<bool> isCurrent)
            {
                if (!isCurrent()) return null;
                var where = new Where();
                where.Equal("owner_inDate", accountInDate);
                return _owner.ProcessBackendAPISync(stage + "Data 데이터 조회",
                    () => Backend.GameData.Get(stage + "Data", where), isCurrent: isCurrent);
            }
            public bool Apply(EStage stage, BackendReturnObject response, Func<bool> isCurrent, bool asynchronous) =>
                UserInfo.ApplyLoadedStageData(stage, response, isCurrent, asynchronous);
            public StaffStageRuntimeSnapshot ReadStaff(EStage stage) => UserInfo.CaptureStageStaffRuntimeSnapshot(stage);
            public void ReadForSave(EStage stage, string account, Func<bool> current, bool asynchronous, Action<BackendReturnObject> reply)
            {
#if UNITY_EDITOR
                _owner.RequireLiveBackendOwner();
#endif
                _owner.ReadStageForSave(stage, account, current, asynchronous, reply);
            }
            public void Update(EStage stage, string account, string row, Func<Param> latestValues,
                Func<bool> current, bool asynchronous, Action<BackendReturnObject> reply)
            {
#if UNITY_EDITOR
                _owner.RequireLiveBackendOwner();
#endif
                _owner.WriteStageValues(stage, account, row, latestValues, current, asynchronous, reply);
            }
        }

        // The existing initialization creates/queries Stage1, Stage2 and Stage3, regardless of unlock state.
        // Single-stage reloads start a separate round; they never borrow the other stages from an older round.
        public void LoadAllStageData(bool asynchronous)
        {
            StaffStageMigrationCollection collection = BeginStageCollection();
            if (collection == null) return;
            foreach (EStage stage in collection.RequiredStages) LoadStageData(collection, stage, asynchronous);
        }
        public void LoadStageData(EStage stage, bool asynchronous)
        {
            if (stage < EStage.Stage1 || stage >= EStage.Length) return;
            StaffStageMigrationCollection collection = BeginStageCollection();
            if (collection != null) LoadStageData(collection, stage, asynchronous);
        }
        internal void RetryStageCollection(GameDataRestoreQuery query, long round)
        {
            if (round != _stageRoundSerial || !GameDataRestore.IsCurrent(query)
                || !ReferenceEquals(GameDataRestore.LegacyQuery, query)) return;
            LoadAllStageData(true);
        }
        private StaffStageMigrationCollection BeginStageCollection()
        {
            long round = _stageRoundSerial = unchecked(_stageRoundSerial + 1);
            _stageMigrationCollection?.RefreshValidity();
            GameDataRestoreQuery query = GameDataRestore.LegacyQuery;
            GameDataSaveTarget target = GameDataRestore.LegacyTarget;
            if (!IsCurrentStageRound(query, target, round)) return null;
            bool migrationRequired = GameDataRestore.Result.Status == GameDataRestoreStatus.MigrationRequired
                && StaffRuntime.Mode != StaffAccountRuntimeMode.Common;
            var collection = new StaffStageMigrationCollection(query, round, migrationRequired,
                () => IsCurrentStageRound(query, target, round), () => GameDataTransport.ReadCatalog());
            if (!IsCurrentStageRound(query, target, round)) return null;
            collection.ConfigureRuntime(target, stage => StageDataTransport.ReadStaff(stage),
                () => GameDataTransport.ReadCatalog());
            _stageMigrationCollection = collection;
            return collection;
        }
        private bool IsCurrentStageRound(GameDataRestoreQuery query, GameDataSaveTarget target, long round) =>
            round == _stageRoundSerial && query != null && target != null && GameDataTransport.LoggedIn
            && GameDataRestore.IsCurrent(query) && ReferenceEquals(GameDataRestore.LegacyQuery, query)
            && ReferenceEquals(GameDataRestore.LegacyTarget, target);

        private void LoadStageData(StaffStageMigrationCollection collection, EStage stage, bool asynchronous)
        {
            bool handled = false;
            bool initializing = false;
            Func<bool> unchangedDestination = UserInfo.CaptureStageLoadGuard(stage);
            Func<bool> current = () => collection.RefreshValidity();
            Func<bool> canReceive = () => !handled && !initializing && current();
            void Receive(BackendReturnObject response)
            {
                if (!canReceive()) return;
                initializing = true;
                if (TryInitializeNewTutorialStage(collection, stage, response, restored => { initializing = false; Receive(restored); })) return;
                initializing = false;
                handled = true;
                // Preserve raw types/values BEFORE FlattenRows, SetData, A2 and StageInfo.LoadData.
                var raw = collection.Capture(stage, response != null && response.IsSuccess(),
                    response == null ? null : response.GetReturnValue());
                if (!current()) return;
                if (raw == null || !raw.CanApplyLegacy)
                {
                    // A rejected raw envelope never authorizes saving through an
                    // older successful load's binding for this Stage.
                    ForgetStageSaveDestination(stage);
                    return;
                }
                if (!collection.BeginApplication(stage)) return;
                _isLoaded = true;
                bool applied = false;
                string applicationError = null;
                try { if (unchangedDestination()) applied = StageDataTransport.Apply(stage, response, current, asynchronous);
                    else applicationError = "Stage changed while its load was in flight"; }
                catch (Exception) { applicationError = "기존 Stage 메모리 적용 중 예외가 발생했습니다."; }
                finally { collection.CompleteApplication(stage, applied, applicationError); }
                if (current() && ReferenceEquals(_stageMigrationCollection, collection)) TryStartStaffMigration();
            }
            if (!canReceive()) return;
            try
            {
                if (asynchronous) StageDataTransport.Get(stage, collection.Query.AccountInDate, canReceive, Receive);
                else Receive(StageDataTransport.Get(stage, collection.Query.AccountInDate, canReceive));
            }
            catch (Exception)
            {
                // A throwing/failed query is not an empty owned-staff list. No additional lookup/write.
                if (canReceive()) Receive(null);
            }
        }
        private GameDataRestoreContext GameDataRestore => _gameDataRestoreContext ??
            (_gameDataRestoreContext = new GameDataRestoreContext(
                () => GameDataTransport.LoggedIn ? GameDataTransport.AccountInDate : null));
        public GameDataRestoreEvidence RestoredGameData => GameDataRestore.Evidence;
        public GameDataRestoreResult GameDataRestoreResult => GameDataRestore.Result;

        /// <summary>
        /// Actual Stage completion invokes this entry. A queued operation stores only intent, not a prepared payload.
        /// The same round is never enqueued again, even after a rejected/unknown transmission.
        /// </summary>
        public bool TryStartStaffMigration()
        {
            StaffStageMigrationCollection collection = StageMigrationCollection;
            if (collection == null || !collection.RefreshValidity()
                || StaffRuntime.Mode != StaffAccountRuntimeMode.Legacy
                || GameDataRestore.Result.Status != GameDataRestoreStatus.MigrationRequired
                || collection.CompletedStageCount != collection.RequiredStages.Count
                || collection.Applications.Any(item => item.Status != StaffStageApplicationStatus.Succeeded)) return false;
            if (_staffMigrationExecutions == null) _staffMigrationExecutions = new List<StaffMigrationExecution>();
            var existing = _staffMigrationExecutions.FirstOrDefault(item => ReferenceEquals(item.Collection, collection));
            if (existing != null) { CurrentStaffMigrationExecution = existing; return existing.Request?.Accepted == true; }
            GameDataSaveCoordinator coordinator = GetGameDataSaveCoordinator();
            if (coordinator == null || !ReferenceEquals(collection, _stageMigrationCollection)
                || !collection.RefreshValidity()) return false;
            var operation = new StaffMigrationExecution(this, collection, coordinator, GameDataRestore.LegacyTarget);
            _staffMigrationExecutions.Add(operation); // fence before synchronous validation/SDK/observers may reenter
            CurrentStaffMigrationExecution = operation;
            operation.Enqueue();
            return operation.Request?.Accepted == true;
        }

        internal bool IsCurrentStaffMigration(StaffMigrationExecution operation) => operation != null
            && ReferenceEquals(operation.Collection, _stageMigrationCollection)
            && ReferenceEquals(operation.Query, _gameDataSaveQuery)
            && IsCurrentGameDataSaveSession(operation.Query, operation.Identity.Target)
            && operation.Collection.RefreshValidity()
            && StaffRuntime.Mode == StaffAccountRuntimeMode.Legacy;

        internal void NotifyStaffMigrationCompleted(StaffMigrationExecution operation)
        {
            if (StaffMigrationCompleted == null) return;
            foreach (Action<StaffMigrationExecution> observer in StaffMigrationCompleted.GetInvocationList())
            {
                if (!operation.IsCompleted || !IsCurrentGameDataSaveSession(operation.Query, operation.Identity.Target)) return;
                try { observer(operation); }
                catch (Exception ex) { Debug.LogWarning("[StaffMigration] Completion observer failed: " + ex.GetType().Name); }
            }
        }

        internal IReadOnlyList<StaffData> ReadStaffPurchaseCatalog() => GameDataTransport.ReadCatalog();

        /// <summary>Button readiness only; no draw, reservation or transmission. Start revalidates this state.</summary>
        public bool CanStartStaffPurchase(StaffGachaPurchaseType type, out string error)
        {
            error = null;
            if (_startingStaffPurchase) { error = "직원 뽑기를 준비하고 있습니다."; return false; }
            try { return TryGetStaffPurchaseState(type, out _, out _, out _, out _, out _, out error); }
            catch (Exception ex) { error = "구매 준비 확인 실패: " + ex.GetType().Name; return false; }
        }

        private bool TryGetStaffPurchaseState(StaffGachaPurchaseType type,
            out GameDataRestoreQuery query, out GameDataSaveTarget target, out StaffAccountSaveData source,
            out IStaffPurchaseWallet wallet, out GameDataSaveCoordinator coordinator, out string error)
        {
            query = null; target = null; source = null; wallet = null; coordinator = null; error = null;
            if (IsOfflineOwner && (StaffPurchaseDraw == null || StaffPurchaseCommittedEffects == null
                || _staffPurchaseWallet == null || _gameDataTransport == null || _stageDataTransport == null))
            { error = "Offline purchase dependencies are incomplete."; return false; }
            if (!StaffGachaPurchasePlanCalculator.TryGetPolicy(type, out int cost, out _))
            { error = "구매 종류가 잘못되었습니다."; return false; }
#if UNITY_EDITOR
            if (EditorStaffPurchaseAdmission != null && !EditorStaffPurchaseAdmission(type))
            { error = "검증 세션에서 아직 허용하지 않은 구매입니다."; return false; }
#endif
            query = GameDataRestore.LegacyQuery;
            target = GameDataRestore.LegacyTarget;
            var runtime = StaffRuntime;
            source = runtime.Snapshot;
            wallet = StaffPurchaseWallet;
            if (source == null || runtime.Mode != StaffAccountRuntimeMode.Common || !runtime.CanMutate
                || !CanSaveLegacyGameData || wallet.Diamonds < cost)
            { error = "현재 직원 뽑기를 진행할 수 없습니다. 상태와 다이아를 확인해 주세요."; return false; }
            coordinator = GetGameDataSaveCoordinator();
            if (coordinator == null || !coordinator.CanStartPurchase || !IsCurrentGameDataSaveSession(query, target))
            { error = "다른 작업이 진행 중입니다. 잠시 후 다시 시도해 주세요."; return false; }
            return true;
        }

        public bool TryStartStaffPurchase(StaffGachaPurchaseType type,
            out StaffGachaPurchaseExecution execution, out string error)
        {
            execution = null;
            error = null;
            if (_startingStaffPurchase) { error = "직원 뽑기를 준비하고 있습니다."; return false; }
            _startingStaffPurchase = true;
            try
            {
                if (!TryGetStaffPurchaseState(type, out var query, out var target, out var source,
                    out var wallet, out var coordinator, out error)) return false;
                var runtime = StaffRuntime;
                if (!StaffGachaPurchaseExecution.TryReadCandidates(ReadStaffPurchaseCatalog(), source, out _, out error)) return false;
                if (!IsCurrentGameDataSaveSession(query, target) || !ReferenceEquals(source, runtime.Snapshot)
                    || !runtime.CanMutate || !coordinator.CanStartPurchase)
                { error = "구매 확인 중 계정 또는 직원 상태가 변경되었습니다."; return false; }
                execution = new StaffGachaPurchaseExecution(this, coordinator, query, target, wallet, type);
                if (_staffPurchaseExecutions == null) _staffPurchaseExecutions = new List<StaffGachaPurchaseExecution>();
                _staffPurchaseExecutions.Add(execution);
                CurrentStaffPurchaseExecution = execution; // Before synchronous fake responses or callbacks.
                execution.Start();
                error = execution.Error;
                return execution.Request != null && execution.Request.Accepted
                    && execution.Request.Status != GameDataSaveRequestStatus.RejectedBeforeSend;
            }
            catch (Exception ex)
            { error = "구매 준비 확인 실패: " + ex.GetType().Name; return false; }
            finally { _startingStaffPurchase = false; }
        }

        internal bool IsCurrentStaffPurchase(StaffGachaPurchaseExecution operation) => operation != null
            && ReferenceEquals(CurrentStaffPurchaseExecution, operation)
            && ReferenceEquals(_gameDataSaveQuery, operation.Query)
            && IsCurrentGameDataSaveSession(operation.Query, operation.Identity.Target)
            && StaffRuntime.Mode == StaffAccountRuntimeMode.Common;

        public bool CanPresentStaffPurchase(StaffGachaPurchaseExecution operation) => operation != null
            && operation.IsCompleted && IsCurrentGameDataSaveSession(operation.Query, operation.Identity.Target)
            && StaffRuntime.Mode == StaffAccountRuntimeMode.Common;

        internal void NotifyStaffPurchaseCompleted(StaffGachaPurchaseExecution operation, IStaffPurchaseWallet wallet)
        {
            LastCompletedStaffPurchaseExecution = operation;
            void Notify(Action action)
            {
                if (!CanPresentStaffPurchase(operation)) return;
                try { action(); }
                catch (Exception ex) { operation.NotificationError = ex.GetType().Name; }
            }
            Notify(wallet.NotifyCommittedCost);
            if (StaffPurchaseCommittedEffects != null) Notify(() => StaffPurchaseCommittedEffects(operation));
            else
            {
                RequireLiveBackendOwner(); // Missing offline effects must never fall back to UserInfo/PaymentInfo.
                if (operation.Plan.AccountResult.Acquisition.NewStaffIds.Count > 0) Notify(UserInfo.OnGiveStaffEvent);
                Notify(() => UserInfo.AddUserGachaMachineCount(operation.Plan.ResultCount));
                Notify(() => PaymentInfo.AddGachaData("Normal Staff Gacha " + operation.Plan.ResultCount));
                Notify(PaymentInfo.SavePaymentData); // Separate record, not part of the GameData transaction.
            }
            // Count/reward deltas received during the request must be saved from current values, never old payloads.
            Notify(() => RequestGameDataAutosave());
            if (StaffPurchaseCompleted != null)
                foreach (Action<StaffGachaPurchaseExecution> observer in StaffPurchaseCompleted.GetInvocationList())
                    Notify(() => observer(operation));
        }

        // 읽기/대기 세션은 무효화하되 이미 보낸 작업의 대상 소유권과 미해결 기록은 유지한다.
        public void InvalidateGameDataRestore()
        {
            InvalidatePopupStoreAccount();
            InvalidateStageCollection();
            InvalidateGameDataSaveSession();
            GameDataRestore.InvalidateAccountSession();
        }
        private void InvalidateStageCollection()
        {
            _stageRoundSerial = unchecked(_stageRoundSerial + 1);
            _stageMigrationCollection?.RefreshValidity();
        }
        private void InvalidateGameDataSaveSession()
        {
            if (_gameDataSaveQuery != null) ClearEconomySession();
            _gameDataSaveCoordinator?.InvalidateSession();
            _gameDataSaveCoordinator = null;
            _gameDataSaveQuery = null;
        }
        private GameDataRestoreQuery BeginGameDataQuery()
        {
            InvalidatePopupStoreAccount();
            InvalidateStageCollection();
            InvalidateGameDataSaveSession();
            return GameDataRestore.BeginQuery();
        }
        public bool IsCurrentGameDataQuery(GameDataRestoreQuery query) => GameDataRestore.IsCurrent(query);

        public GameDataAuthenticationAttempt BeginGameDataAuthentication(GameDataAuthenticationKind kind)
        {
            if (IsSessionExpiryBlocked) return null;
            // SDK updates its shared account before callbacks. Do not overlap real authentication calls.
            if (_authenticationInFlight != null) return null;
            InvalidateStageCollection();
            InvalidateGameDataSaveSession();
            return _authenticationInFlight = GameDataRestore.BeginAuthentication(kind, GameDataTransport.NativeLoggedIn);
        }
        public bool IsCurrentGameDataAuthentication(GameDataAuthenticationAttempt attempt) =>
            GameDataRestore.IsCurrentAuthentication(attempt);
        internal long AuthenticationGeneration => GameDataRestore.AuthenticationGeneration;
        internal string CurrentDisplayAccount
        {
            get
            {
                if (IsSessionExpiryBlocked || !_isLogin || !GameDataTransport.LoggedIn) return null;
                string account = GameDataTransport.AccountInDate;
                return GameDataRestore.IsCurrentNonGuestAuthentication(account) ? account : null;
            }
        }
        internal bool IsCompletedDisplayAuthenticationCurrent(GameDataAuthenticationAttempt attempt, string account)
            => !_destroyCleanupDone && !IsSessionExpiryBlocked && _isLogin
                && GameDataRestore.IsCompletedAuthenticationCurrent(attempt, account);
        public bool ObserveGameDataAuthenticationResponse(GameDataAuthenticationAttempt attempt)
        {
            if (ReferenceEquals(_authenticationInFlight, attempt)) _authenticationInFlight = null;
            if (IsSessionExpiryBlocked) return false;
            return GameDataRestore.IsCurrentAuthentication(attempt);
        }

        // SDK 5.15 인증 후처리는 원본 gamerInDate로 UserInDate를 갱신한 뒤,
        // status/error/message만 복제한 콜백을 준다(ReturnValue는 비어 있음).
        // 콜백 직후의 SDK 계정 값과 현재 인증 시도를 묶고 인증 원문/토큰은 읽거나 보관하지 않는다.
        public bool CompleteGameDataAuthentication(GameDataAuthenticationAttempt attempt, BackendReturnObject bro)
        {
            if (!ObserveGameDataAuthenticationResponse(attempt)) return false;
            string account = GameDataTransport.AccountInDate;
            _isLogin = true;
            if (!GameDataRestore.CompleteAuthentication(attempt, ToRawResponse(bro), account))
            {
                _isLogin = false;
                return false;
            }
            // A fresh authenticated session still cannot save until its own GameData restoration succeeds.
            if (!IsOfflineOwner) _isSaveEnabled = true;
            return true;
        }

        public DateTime LocalTime = DateTime.Now;

        private ServerUtcClock _serverClock;
        private long _serverClockGeneration;
        private string _serverClockAccount;

        private bool CurrentServerClock(ServerUtcClock clock) => clock != null && clock == _serverClock
            && !_destroyCleanupDone && IsLogin && !IsSessionExpiryBlocked
            && _serverClockGeneration == GameDataRestore.AuthenticationGeneration
            && string.Equals(_serverClockAccount, GameDataTransport.AccountInDate, StringComparison.Ordinal);

        private ServerUtcClock GetServerClock()
        {
            RequireLiveBackendOwner();
#if UNITY_EDITOR
            bool fakeGame = _gameDataTransport != null && !(_gameDataTransport is SdkGameDataBackendTransport);
            if (fakeGame != (_editorServerTimeQuery != null) || (!fakeGame && !ReferenceEquals(_instance, this)))
                throw new InvalidOperationException("An isolated backend requires both game and server time transports.");
#endif
            if (CurrentServerClock(_serverClock)) return _serverClock;
            InvalidateServerClock();
            if (_destroyCleanupDone || !IsLogin || IsSessionExpiryBlocked) return null;
            _serverClockAccount = GameDataTransport.AccountInDate;
            if (string.IsNullOrWhiteSpace(_serverClockAccount)) return null;
            _serverClockGeneration = GameDataRestore.AuthenticationGeneration;
            return _serverClock = new ServerUtcClock(() => Time.realtimeSinceStartupAsDouble,
                SendServerTimeQuery, RecordGachaEconomyServerUtc);
        }

        internal void PollServerClock()
        {
            if (_serverClock?.Pending != true) return;
            if (!CurrentServerClock(_serverClock)) InvalidateServerClock();
            else _serverClock.Poll();
        }

        internal void InvalidateServerClock()
        {
            _serverClock?.Cancel();
            _serverClock = null;
        }

        internal void ResumeServerClock()
        {
            if (_serverClock != null && CurrentServerClock(_serverClock)) _serverClock.TryRead(out _);
        }

        public bool TryGetServerUtc(out DateTime utc)
        {
            utc = default;
#if UNITY_EDITOR
            if (_editorOfflineOwner || _editorOfflineUtcClock != null)
            {
                if (_editorOfflineUtcClock == null) throw new InvalidOperationException("Offline UTC clock was not injected.");
                utc = _editorOfflineUtcClock();
                if (utc.Kind != DateTimeKind.Utc) throw new InvalidOperationException("Offline clock must return UTC.");
                return true;
            }
#endif
            var clock = GetServerClock();
            return clock != null && clock.TryRead(out utc);
        }

        public DateTime ServerTime => TryGetServerUtc(out var utc) ? utc
            : throw new InvalidOperationException("Server UTC is not available yet.");

        private void Awake()
        {
#if UNITY_EDITOR
            // Inactive AddComponent defers Awake; this fence also fails closed if Unity invokes it early.
            if (_editorOfflineOwner || ReferenceEquals(gameObject, _editorOfflineHostBeingCreated))
            { _editorOfflineOwner = true; return; }
            if (CustomerPartyManualPlayBootstrap.Active || CustomerPartyManualPlayBootstrap.ApProtectionRequired)
            { enabled = false; return; }
#endif
            if (_instance != null)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);
            
            // 전역 오류 처리기 설정
            SetupGlobalErrorHandler();
            
            // 초기화
            Init();
        }
        
        // 전역 예외 핸들러 설정
        private void SetupGlobalErrorHandler()
        {
            Application.logMessageReceived += HandleLog;
            Debug.Log("[BackendManager] 전역 오류 감지 시스템이 활성화되었습니다.");
        }
        
        private bool _destroyCleanupDone;
        private void OnDestroy()
        {
            if (_destroyCleanupDone) return;
            _destroyCleanupDone = true;
            CancelResumeTokenCheck();
            InvalidateServerClock();
            UnregisterSessionExpiryHandler();
            if (_expiryDisabledEventSystem != null)
            {
                _expiryDisabledEventSystem.enabled = true;
                _expiryDisabledEventSystem = null;
            }
            // 이벤트 구독 해제
            Application.logMessageReceived -= HandleLog;
            // This owner is DontDestroyOnLoad. Ordinary screen/scene closure never reaches this cleanup.
            // Keep sent financial evidence/target locks, but a destroyed owner cannot apply a late response.
            _gameDataSaveCoordinator?.InvalidateSession();
            _gameDataRestoreContext?.InvalidateAccountSession();
            _singleWriteWatches?.Clear();
            DisposeEconomy();
            if (_staffPurchaseExecutions != null)
                foreach (var purchase in _staffPurchaseExecutions) purchase.ReleaseOwnedDisplayData();
            if (_questStaffGrants != null)
                foreach (var grant in _questStaffGrants) grant.ReleaseDisplayData();
        }

        private void HandleLog(string logString, string stackTrace, LogType type)
        {
            if (IsSessionExpiryBlocked) return;
            if (type == LogType.Exception || type == LogType.Error)
            {
                bool isFatal = IsFatalError(logString);
                bool isSevere = !isFatal && IsSevereError(logString);

                if (!isFatal && !isSevere)
                    return;

                // 광고 재생 중 발생한 오류는 ad SDK 자체 오류일 수 있으므로 억제
                if (AdManager.HasInstance && AdManager.IsAdPlaying)
                {
                    Debug.LogWarning($"[BackendManager] 광고 재생 중 예외 감지 (억제됨): {logString.Substring(0, Mathf.Min(logString.Length, 120))}");
                    return;
                }

                // 오류 로그 업로드 시도 (무한 루프 방지를 위해 try-catch 사용)
                try
                {
                    LogUpload("CriticalErrorDetails",
                        $"오류: {logString}\n스택 트레이스: {stackTrace}");
                }
                catch { }

                // 게임을 중단시킬 치명적 오류(메모리 부족, 스택 오버플로우 등)만 팝업+저장 비활성화
                if (isFatal)
                {
                    string truncatedMessage = logString.Length > 100 ? logString.Substring(0, 100) + "..." : logString;

#if !UNITY_EDITOR
                    ShowPopup("알 수 없는 오류", "오류가 발생하여 게임을 종료합니다.\n게임을 재시작 해주세요.");
                    ShowPopupExitButton();
#endif

                    DisableSaving($"치명적 오류 감지: {truncatedMessage}");
                }
            }
        }

        // 즉시 게임을 중단시켜야 하는 치명적 오류 (저장 비활성화 + 팝업 표시)
        private bool IsFatalError(string errorMessage)
        {
            string[] fatalPatterns = {
                "OutOfMemoryException",
                "StackOverflowException",
                "AccessViolationException"
            };

            foreach (var pattern in fatalPatterns)
            {
                if (errorMessage.Contains(pattern))
                    return true;
            }

            return false;
        }

        // 로그 업로드는 하지만 게임 진행을 막지 않는 심각한 오류
        private bool IsSevereError(string errorMessage)
        {
            string[] severePatterns = {
                "NullReferenceException",
                "IndexOutOfRangeException",
                "ArgumentNullException",
                "MissingReferenceException",
                "KeyNotFoundException"
            };

            foreach (var pattern in severePatterns)
            {
                if (errorMessage.Contains(pattern))
                    return true;
            }

            return false;
        }
        
        // 전역 오류 플래그 관리 메서드
        public static void DisableSaving(string reason)
        {
            if (_isSaveEnabled)
            {
                _isSaveEnabled = false;
                Debug.LogError($"[BackendManager] 심각한 오류 발생으로 데이터 저장이 비활성화되었습니다! 이유: {reason}");
                
                // 안전하게 로그 업로드 시도
                try
                {
                    if (Instance != null && Instance._isLogin)
                    {
                        Instance.LogUpload("CriticalError", $"저장 기능 비활성화: {reason}");
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[BackendManager] 오류 로그 업로드 중 추가 예외 발생: {ex.Message}");
                }
            }
        }
        
        public static void EnableSaving()
        {
            if (IsSessionExpired) return;
            _isSaveEnabled = true;
            Debug.Log("[BackendManager] 데이터 저장이 다시 활성화되었습니다.");
        }
        
        private void Init()
        {
            if (IsOfflineOwner) return;
            if (IsSessionExpiryBlocked) { PresentSessionExpiry(); return; }
            // 동기식 초기화 호출
            bool isSuccess = InitializeBackend();
            if (!isSuccess)
            {
                Debug.LogError("[BackendManager] 뒤끝 초기화 실패");
            }
        }
        
        /// <summary>
        /// 뒤끝 초기화 (동기식)
        /// </summary>
        private bool InitializeBackend()
        {
            RequireLiveBackendOwner();
            _gameDataInitializationPolicy = null;
            try
            {
                GameDataRawResponse response = GameDataSdkInitializationPolicy.ObserveInitialization(
                    ReadGameDataSdkRetrySettings, () => Backend.IsInitialized,
                    () =>
                    {
                        // 기본 초기화를 유지해 인증/시간 제한/국가/콜백 등 기존 설정 전체가 적용되게 한다.
                        BackendReturnObject bro = Backend.Initialize();
                        return bro == null ? null : new GameDataRawResponse(
                            bro.IsSuccess(), bro.GetStatusCode(), bro.GetErrorCode(), bro.GetMessage());
                    }, out _gameDataInitializationPolicy);
                if (response != null && response.IsSuccess)
                {
                    RegisterSessionExpiryHandler(Backend.ErrorHandler);
                    Debug.Log("[BackendManager] 뒤끝 초기화 성공");
                    return true;
                }
                else
                {
                    Debug.LogError("[BackendManager] 뒤끝 초기화 실패");
                    return false;
                }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                return false;
            }
        }
        
        private static GameDataSdkRetrySettings ReadGameDataSdkRetrySettings()
        {
            // SDK 5.15.0의 기본 Initialize가 읽는 바로 그 Resource. 민감한 값은 읽거나 출력하지 않는다.
            var settings = Resources.Load<TheBackendSettings>("TheBackendSettings");
            return settings == null ? null : new GameDataSdkRetrySettings(typeof(Backend).Assembly.GetName().Version,
                settings.retryWhenClientRequestFailError, settings.retryWhenServerError, settings.autoRefreshToken);
        }

        #region 비동기/동기 작업 처리를 위한 공통 메서드

        private const double SingleWriteResponseTimeoutSeconds = 30;
        private sealed class SingleWriteWatch
        {
            public double MonotonicStart, WallStart;
            public Func<bool> IsCurrent;
            public Action Timeout;
            public bool Invalidated;
        }
        private List<SingleWriteWatch> _singleWriteWatches;
        private Func<double> _singleWriteMonotonicSeconds;
        private Func<double> _singleWriteWallSeconds;
        private double SingleWriteMonotonicSeconds() => _singleWriteMonotonicSeconds != null
            ? _singleWriteMonotonicSeconds() : (double)System.Diagnostics.Stopwatch.GetTimestamp() / System.Diagnostics.Stopwatch.Frequency;
        private double SingleWriteWallSeconds() => _singleWriteWallSeconds != null
            ? _singleWriteWallSeconds() : DateTime.UtcNow.Ticks / (double)TimeSpan.TicksPerSecond;

        private void PollSingleWriteResponseTimeouts()
        {
            if (_singleWriteWatches == null || _singleWriteWatches.Count == 0) return;
            foreach (var watch in _singleWriteWatches.ToArray()) PollSingleWriteResponseTimeout(watch);
        }

        private void PollSingleWriteResponseTimeout(SingleWriteWatch watch)
        {
            if (watch == null || _singleWriteWatches == null || !_singleWriteWatches.Contains(watch)) return;
            try
            {
                if (!IsSingleWriteWatchCurrent(watch)) return;
                if (SingleWriteMonotonicSeconds() - watch.MonotonicStart < SingleWriteResponseTimeoutSeconds
                    && SingleWriteWallSeconds() - watch.WallStart < SingleWriteResponseTimeoutSeconds) return;
                _singleWriteWatches.Remove(watch);
                watch.Timeout();
            }
            catch (Exception ex) { InvalidateSingleWriteWatch(watch, ex); }
        }

        private bool IsSingleWriteWatchCurrent(SingleWriteWatch watch)
        {
            if (watch == null || watch.Invalidated) return false;
            try
            {
                if (!_destroyCleanupDone && (watch.IsCurrent == null || watch.IsCurrent())) return true;
                watch.Invalidated = true;
                _singleWriteWatches?.Remove(watch);
            }
            catch (Exception ex) { InvalidateSingleWriteWatch(watch, ex); }
            return false;
        }

        private void InvalidateSingleWriteWatch(SingleWriteWatch watch, Exception ex)
        {
            if (watch.Invalidated) return;
            watch.Invalidated = true;
            _singleWriteWatches?.Remove(watch);
            Debug.LogWarning($"[BackendManager] 단발 쓰기 감시 예외: {ex.GetType().Name}");
        }

        /// <summary>
        /// 백엔드 API 호출을 처리하는 중앙 함수 (비동기)
        /// </summary>
        internal void ProcessBackendAPI(
            string operationName,
            Action<Action<BackendReturnObject>> backendFunction, 
            Action<BackendReturnObject> onSuccess = null,
            Action<BackendState> onFail = null, 
            int maxRetries = 3,
            bool usePopup = true,
            Func<bool> isCurrent = null,
            BackendRetryPolicy retryPolicy = BackendRetryPolicy.Default)
        {
            RequireLiveBackendOwner();
            if (IsSessionExpiryBlocked) return;
            if (isCurrent != null && !isCurrent()) return;
            if (!_isSaveEnabled && operationName.Contains("저장"))
            {
                Debug.LogWarning($"[BackendManager] 저장이 비활성화되어 있어 {operationName}이 중단되었습니다.");
                onFail?.Invoke(BackendState.NotSave);
                return;
            }

            // 로그인 검사 (초기화, 로그인 관련 작업은 제외)
            if (!IsLogin && !operationName.Contains("초기화") && !operationName.Contains("로그인") && !operationName.Contains("버전"))
            {
                Debug.LogError($"[BackendManager] 로그인이 필요한 작업({operationName})이 로그인 없이 시도되었습니다.");
                onFail?.Invoke(BackendState.NotLogin);
                return;
            }

            int retryCount = 0;
            bool responseClaimed = false;
            bool timedOut = false;
            SingleWriteWatch watch = null;

            void ReportFailure(BackendState state, string errorMessage, string errorCode)
            {
                if (state == BackendState.Indeterminate)
                    Debug.LogWarning($"[BackendManager] {operationName} 결과 미확정: {errorMessage}");
                else
                    Debug.LogError($"[BackendManager] {operationName} 실패: {errorMessage}");

                bool timeoutNotification = retryPolicy == BackendRetryPolicy.SingleWrite
                    && timedOut && state == BackendState.Indeterminate;
                if (timeoutNotification)
                {
                    try { onFail?.Invoke(state); }
                    catch (Exception ex) { Debug.LogWarning($"[BackendManager] {operationName} 미확정 알림 예외: {ex.GetType().Name}"); }
                }

                void ShowFailurePopup()
                {
                    ShowPopup(() => PandaEnglish.Text("backend.error.network.title", "네트워크 에러"),
                        () => PandaBackendPresentation.Failure(operationName, errorCode, state == BackendState.Indeterminate, retryPolicy == BackendRetryPolicy.Default));
                    if (retryPolicy == BackendRetryPolicy.Default)
                        SetPopupButton1("재시도", () => Send(HandleCallback));
                    else
                        SetPopupButton1("확인", () => { });
                    ShowPopupExitButton();
                }

                if (usePopup)
                {
                    if (timeoutNotification)
                    {
                        if (!IsSingleWriteWatchCurrent(watch)) return;
                        try { ShowFailurePopup(); }
                        catch (Exception ex) { Debug.LogWarning($"[BackendManager] {operationName} 미확정 팝업 예외: {ex.GetType().Name}"); }
                    }
                    else ShowFailurePopup();
                }
                if (!timeoutNotification) onFail?.Invoke(state);
            }

            void Send(Action<BackendReturnObject> callback)
            {
                // A retry or popup callback can outlive the original admission check.
                // Recheck immediately before every actual SDK dispatch.
                RequireLiveBackendOwner();
                if (IsSessionExpiryBlocked) return;
                if (isCurrent != null && !isCurrent()) return;
                if (retryPolicy == BackendRetryPolicy.Default) { backendFunction(callback); return; }
                watch = new SingleWriteWatch
                {
                    MonotonicStart = SingleWriteMonotonicSeconds(),
                    WallStart = SingleWriteWallSeconds(),
                    IsCurrent = isCurrent,
                    Timeout = () =>
                    {
                        timedOut = true;
                        ReportFailure(BackendState.Indeterminate, "응답 시간 초과", "RESPONSE_TIMEOUT");
                    }
                };
                if (_singleWriteWatches == null) _singleWriteWatches = new List<SingleWriteWatch>();
                _singleWriteWatches.Add(watch);
                try { backendFunction(callback); }
                catch (Exception ex)
                {
                    if (responseClaimed) throw;
#if UNITY_EDITOR
                    if (ex is MissingTransportException) throw;
#endif
                    Debug.LogWarning($"[BackendManager] {operationName} 전송 예외: {ex.GetType().Name}");
                    callback(null);
                }
            }

            // 콜백 처리 함수
            void HandleCallback(BackendReturnObject bro)
            {
                if (IsSessionExpiryBlocked) return;
                if (retryPolicy == BackendRetryPolicy.SingleWrite)
                {
                    PollSingleWriteResponseTimeout(watch);
                    if (!IsSingleWriteWatchCurrent(watch)) return;
                    _singleWriteWatches?.Remove(watch);
                }
                else if (isCurrent != null && !isCurrent()) return;
                if (retryPolicy == BackendRetryPolicy.SingleWrite)
                {
                    if (responseClaimed) return;
                    responseClaimed = true;
                    if (timedOut && (bro == null || !bro.IsSuccess()))
                    {
                        Debug.LogWarning($"[BackendManager] {operationName}의 지연된 비성공 응답을 확인했습니다.");
                        return;
                    }
                }
                BackendState state = HandleError(bro);
                if (IsSessionExpiryBlocked) return;
                if (retryPolicy == BackendRetryPolicy.SingleWrite && !IsSingleWriteWatchCurrent(watch)) return;
                if (retryPolicy == BackendRetryPolicy.SingleWrite && state != BackendState.Success)
                    state = ClassifySingleWriteFailure(bro, state);
                
                if (state == BackendState.Success)
                {
                    Debug.Log($"[BackendManager] {operationName} 성공");
                    onSuccess?.Invoke(bro);
                }
                else if (retryPolicy == BackendRetryPolicy.Default && state == BackendState.Retry && retryCount < maxRetries)
                {
                    retryCount++;
                    Debug.Log($"[BackendManager] {operationName} 재시도({retryCount}/{maxRetries})");
                    Send(HandleCallback);
                }
                else
                {
                    if (timedOut) return;
                    string errorMessage = bro != null ? bro.GetMessage() : "BackendReturnObject is null";
                    string errorCode = bro != null ? bro.GetErrorCode() : "NULL_RESPONSE";
                    ReportFailure(state, errorMessage, errorCode);
                }
            }
            
            // API 호출
            Send(HandleCallback);
        }

        private static BackendState ClassifySingleWriteFailure(BackendReturnObject bro, BackendState state)
        {
            if (bro == null || bro.IsClientRequestFailError() || bro.IsServerError())
                return BackendState.Indeterminate;
            string status = bro.GetStatusCode();
            if (status == "408" || status == "429" || status == "500" || status == "502" || status == "503")
                return BackendState.Indeterminate;
            return state == BackendState.Retry ? BackendState.Failure : state;
        }

        internal Func<bool> CaptureWriteSession()
        {
            var query = GameDataRestore.LegacyQuery;
            if (_destroyCleanupDone || query == null || !IsLogin || !GameDataRestore.IsCurrent(query)) return null;
            return () => !_destroyCleanupDone && IsLogin && GameDataRestore.IsCurrent(query);
        }

        private static bool IsStageDataTable(string tableId) =>
            tableId == "Stage1Data" || tableId == "Stage2Data" || tableId == "Stage3Data";

        // Only singleton upserts. An owner/session ending is not evidence that the server rejected a write.
        private static readonly HashSet<Tuple<string, string>> OrdinaryUpsertInsertAttempts = new HashSet<Tuple<string, string>>();

        private GameDataRestoreQuery _ordinaryObservedQuery;
        private HashSet<string> _ordinaryObservedTables;

        private bool ReadOrdinaryTarget(BackendReturnObject response, string account, string tableId, out string row)
        {
            row = null;
            string raw = response.GetReturnValue();
            if (string.IsNullOrWhiteSpace(raw)) return false;
            Newtonsoft.Json.Linq.JObject root;
            try { root = WaitingPartySaveData.ParseRawObject(raw); }
            catch (Newtonsoft.Json.JsonException) { return false; }
            if (!(root["rows"] is Newtonsoft.Json.Linq.JArray rows) || rows.Count > 1
                || (root["firstKey"] != null && root["firstKey"].Type != Newtonsoft.Json.Linq.JTokenType.Null)) return false;
            var query = GameDataRestore.LegacyQuery;
            if (!ReferenceEquals(query, _ordinaryObservedQuery))
            {
                _ordinaryObservedQuery = query;
                _ordinaryObservedTables = new HashSet<string>(StringComparer.Ordinal);
            }
            // An older empty GET can arrive after another GET proved the row exists.
            if (rows.Count == 0) return !_ordinaryObservedTables.Contains(tableId);
            if (!(rows[0] is Newtonsoft.Json.Linq.JObject item)
                || !(item["inDate"] is Newtonsoft.Json.Linq.JObject id) || id.Count != 1
                || id["S"]?.Type != Newtonsoft.Json.Linq.JTokenType.String || string.IsNullOrWhiteSpace((string)id["S"])
                || !(item["owner_inDate"] is Newtonsoft.Json.Linq.JObject owner) || owner.Count != 1
                || owner["S"]?.Type != Newtonsoft.Json.Linq.JTokenType.String || (string)owner["S"] != account) return false;
            row = (string)id["S"];
            _ordinaryObservedTables.Add(tableId);
            OrdinaryUpsertInsertAttempts.Remove(Tuple.Create(account, tableId));
            return true;
        }

        private static void NotifyOrdinaryInsert(BackendReturnObject response, Func<bool> isCurrent)
        {
            var handlers = OnInsertGameDataHandler;
            if (handlers == null) return;
            foreach (Action<BackendReturnObject> handler in handlers.GetInvocationList())
            {
                if (!isCurrent()) return;
                handler(response);
            }
        }

#if UNITY_EDITOR
        private Action<string, Param, Action<BackendReturnObject>> _editorOrdinaryInsert;
        private Action<string, Where, Action<BackendReturnObject>> _editorOrdinaryGet;
        private Action<string, string, string, Param, Action<BackendReturnObject>> _editorOrdinaryUpdate;
#endif
        private void SendOrdinaryUpdate(string table, string row, string account, Param values, Action<BackendReturnObject> reply)
        {
#if UNITY_EDITOR
            if (_editorOrdinaryUpdate != null) { _editorOrdinaryUpdate(table, row, account, values, reply); return; }
            RequireOrdinaryTransport();
#endif
            Backend.GameData.UpdateV2(table, row, account, values, bro => reply(bro));
        }
        private void SendOrdinaryGet(string tableId, Where where, Action<BackendReturnObject> callback)
        {
#if UNITY_EDITOR
            if (_editorOrdinaryGet != null) { _editorOrdinaryGet(tableId, where, callback); return; }
            RequireOrdinaryTransport();
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Backend.Ordinary.Get");
#endif
            Backend.GameData.Get(tableId, where, bro => callback(bro));
        }

        private void SendOrdinaryInsert(string tableId, Param param, Action<BackendReturnObject> callback)
        {
#if UNITY_EDITOR
            if (_editorOrdinaryInsert != null) { _editorOrdinaryInsert(tableId, param, callback); return; }
            RequireOrdinaryTransport();
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Backend.Ordinary.Insert");
#endif
            Backend.GameData.Insert(tableId, param, bro => callback(bro));
        }

#if UNITY_EDITOR
        internal sealed class MissingTransportException : InvalidOperationException
        {
            internal MissingTransportException(string dependency) : base("Missing isolated dependency: " + dependency) { }
        }

        private void RequireOrdinaryTransport()
        {
            if (!ReferenceEquals(this, _instance) || !(_gameDataTransport is SdkGameDataBackendTransport))
                throw new MissingTransportException("ordinary write transport");
        }
#endif

        /// <summary>
        /// 백엔드 API 호출을 처리하는 중앙 함수 (동기)
        /// </summary>
        /// <param name="operationName">작업 이름</param>
        /// <param name="backendFunction">동기 백엔드 함수를 호출하는 람다식</param>
        /// <param name="maxRetries">최대 재시도 횟수</param>
        /// <param name="usePopup">실패 시 팝업 표시 여부</param>
        /// <returns>처리 결과 (백엔드 반환 객체)</returns>
        internal BackendReturnObject ProcessBackendAPISync(
            string operationName,
            Func<BackendReturnObject> backendFunction,
            int maxRetries = 3,
            bool usePopup = true,
            Func<bool> isCurrent = null,
            BackendRetryPolicy retryPolicy = BackendRetryPolicy.Default)
        {
            RequireLiveBackendOwner();
            if (IsSessionExpiryBlocked) return null;
            if (isCurrent != null && !isCurrent()) return null;
            if (!_isSaveEnabled && operationName.Contains("저장"))
            {
                Debug.LogWarning($"[BackendManager] 저장이 비활성화되어 있어 {operationName}이 중단되었습니다.");
                return null;
            }

            // 로그인 검사 (초기화, 로그인 관련 작업은 제외)
            if (!IsLogin && !operationName.Contains("초기화") && !operationName.Contains("로그인"))
            {
                Debug.LogError($"[BackendManager] 로그인이 필요한 작업({operationName})이 로그인 없이 시도되었습니다.");
                return null;
            }

            try
            {
                int retryCount = 0;
                BackendReturnObject bro = null;
                BackendState state = BackendState.Failure;
                
                do
                {
                    if (IsSessionExpiryBlocked) return null;
                    if (isCurrent != null && !isCurrent()) return null;
                    // API 호출
                    RequireLiveBackendOwner();
                    bro = backendFunction();
                    if (IsSessionExpiryBlocked) return null;
                    if (isCurrent != null && !isCurrent()) return null;
                    state = HandleError(bro);
                    if (IsSessionExpiryBlocked) return null;
                    if (retryPolicy == BackendRetryPolicy.SingleWrite && isCurrent != null && !isCurrent()) return null;
                    if (retryPolicy == BackendRetryPolicy.SingleWrite && state != BackendState.Success)
                        state = ClassifySingleWriteFailure(bro, state);

                    if (state == BackendState.Success)
                    {
                        Debug.Log($"[BackendManager] {operationName} 성공");
                        return bro;
                    }
                    else if (retryPolicy == BackendRetryPolicy.Default && state == BackendState.Retry && retryCount < maxRetries)
                    {
                        retryCount++;
                        Debug.Log($"[BackendManager] {operationName} 재시도({retryCount}/{maxRetries})");
                        continue;
                    }
                    else
                    {
                        string errorMessage = bro != null ? bro.GetMessage() : "BackendReturnObject is null";
                        string errorCode = bro != null ? bro.GetErrorCode() : "NULL_RESPONSE";
                        if (state == BackendState.Indeterminate)
                            Debug.LogWarning($"[BackendManager] {operationName} 결과 미확정: {errorMessage}");
                        else
                            Debug.LogError($"[BackendManager] {operationName} 실패: {errorMessage}");
                        
                        if (usePopup)
                        {
                            ShowPopup(() => PandaEnglish.Text("backend.error.network.title", "네트워크 에러"),
                        () => PandaBackendPresentation.Failure(operationName, errorCode, state == BackendState.Indeterminate, retryPolicy == BackendRetryPolicy.Default));
                            if (retryPolicy == BackendRetryPolicy.SingleWrite)
                                SetPopupButton1("확인", () => { });
                        }
                        
                        return bro;
                    }
                } while (state == BackendState.Retry && retryCount <= maxRetries);
                
                return bro;
            }
            catch (Exception ex)
            {
                if (IsSessionExpiryBlocked) return null;
                if (isCurrent != null && !isCurrent()) return null;
                Debug.LogException(ex);
                Debug.LogError($"[BackendManager] {operationName} 처리 중 예외 발생: {ex.Message}");
                
                if (usePopup)
                {
                    ShowPopup(() => PandaEnglish.Text("backend.error.title", "오류 발생"),
                        () => PandaBackendPresentation.Exception(operationName, ex.Message, retryPolicy == BackendRetryPolicy.SingleWrite));
                    if (retryPolicy == BackendRetryPolicy.SingleWrite)
                        SetPopupButton1("확인", () => { });
                }
                
                return null;
            }
        }

        #endregion

        #region 사용자 인증 관련 메서드 (비동기)

        /// <summary>
        /// 서버 시간을 SDK 메인 스레드 콜백으로 가져옵니다. 팝업 대기 수명은 호출자가 관리합니다.
        /// </summary>
        public void GetServerTimeAsync(Action<DateTime> onSuccess = null, Action<BackendState> onFail = null)
            => QueryServerTime(onSuccess, onFail, null);

#if UNITY_EDITOR
        private Action<Action<BackendReturnObject>> _editorServerTimeQuery = null;
#endif

        internal void QueryServerTime(Action<DateTime> onSuccess, Action<BackendState> onFail, Func<bool> isCurrent)
        {
            if (isCurrent != null && !isCurrent()) return;
            var clock = GetServerClock();
            if (clock == null) { onFail?.Invoke(BackendState.NotLogin); return; }
            var query = GameDataRestore.LegacyQuery;
            clock.Query(onSuccess, onFail, () => CurrentServerClock(clock)
                && (query == null || IsCurrentGameDataQuery(query))
                && (isCurrent == null || isCurrent()));
        }

        private void SendServerTimeQuery(Action<DateTime> onSuccess, Action<BackendState> Fail, Func<bool> active)
        {
            var clock = _serverClock;
            bool Current() => active() && CurrentServerClock(clock);
            ProcessBackendAPI(
                "서버 시간 조회",
                cb =>
                {
                    bool responded = false;
                    void Receive(BackendReturnObject response)
                    {
                        if (responded || !Current()) return;
                        responded = true;
                        // Background refresh (including resume) must not enter HandleError's synchronous token refresh.
                        if (response != null && !response.IsSuccess() &&
                            (response.GetStatusCode() == "401" || response.IsBadAccessTokenError()))
                        {
                            Fail(BackendState.Failure);
                            return;
                        }
                        cb(response);
                    }
                    try
                    {
#if UNITY_EDITOR
                        if (_editorServerTimeQuery != null) _editorServerTimeQuery(Receive);
                        else if (!(_gameDataTransport is SdkGameDataBackendTransport))
                            throw new InvalidOperationException("Server time transport is missing.");
                        else
#endif
                        // SDK 5.15 queues this overload through CallbackUpdateManager.Update.
                        Backend.Utils.GetServerTime(response => Receive(response));
                    }
                    catch (Exception ex) when (!responded)
                    {
                        Debug.LogException(ex);
                        Fail(BackendState.Failure);
                    }
                },
                bro =>
                {
                    DateTime dt;
                    try
                    {
                        string time = bro.GetReturnValuetoJSON()["utcTime"].ToString();
                        dt = DateTime.Parse(time, System.Globalization.CultureInfo.InvariantCulture,
                            System.Globalization.DateTimeStyles.AssumeUniversal |
                            System.Globalization.DateTimeStyles.AdjustToUniversal |
                            System.Globalization.DateTimeStyles.NoCurrentDateDefault);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogException(ex);
                        Fail(BackendState.Failure);
                        return;
                    }
                    onSuccess?.Invoke(dt);
                },
                Fail,
                1,
                false,
                Current
            );
        }
        
        /// <summary>
        /// 커스텀 로그인을 비동기적으로 수행합니다
        /// </summary>
        public void CustomLoginAsync(string id, string pw, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
            if (IsLogin)
            {
                Debug.Log("[BackendManager] 이미 로그인되어 있습니다.");
                return;
            }
            
            GameDataAuthenticationAttempt attempt = null;
            ProcessBackendAPI(
                "커스텀 로그인",
                (callback) => {
                    var started = attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Other);
                    if (started == null) { onFail?.Invoke(BackendState.Failure); return; }
                    Backend.BMember.CustomLogin(id, pw, bro => {
                        if (ObserveGameDataAuthenticationResponse(started)) callback?.Invoke(bro);
                    });
                },
                (bro) => {
                    if (!CompleteGameDataAuthentication(attempt, bro)) return;
                    Debug.Log("[BackendManager] 커스텀 로그인 성공");
                    onSuccess?.Invoke(bro);
                },
                onFail,
                3,
                true
            );
        }
        
        /// <summary>
        /// 게스트 로그인을 비동기적으로 수행합니다
        /// </summary>
        public void GuestLoginAsync(Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
            if (IsLogin)
            {
                Debug.Log("[BackendManager] 이미 로그인되어 있습니다.");
                return;
            }

            GameDataAuthenticationAttempt attempt = null;
            void HandleGuestLogin(Action<BackendReturnObject> callback)
            {
                var started = attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Guest);
                if (started == null) { onFail?.Invoke(BackendState.Failure); return; }
                Backend.BMember.GuestLogin((bro) => {
                    if (!ObserveGameDataAuthenticationResponse(started)) return;
                    // 특수 케이스: bro null 또는 실패
                    if (bro == null)
                    {
                        Debug.LogError("[BackendManager] 게스트 로그인 실패: bro == null");
                        onFail?.Invoke(BackendState.Failure);
                        return;
                    }

                    if (!bro.IsSuccess())
                    {
                        Debug.LogError("[BackendManager] 게스트 로그인 실패: " + bro.GetMessage());
                        if (bro.GetStatusCode() == "403")
                        {
                            Debug.LogWarning("[BackendManager] 접근 차단된 계정입니다.");
                            ShowPopup("접근 차단", "이 계정은 접근이 차단되었습니다.\n자세한 문의는 고객센터를 이용해주세요.");
                            ShowPopupExitButton();
                            return; // 재시도 팝업 없이 종료 버튼만 노출
                        }

                        if (bro.GetStatusCode() == "401")
                        {
                            Debug.Log("[BackendManager] 게스트 정보가 없어 삭제 후 재시도합니다.");
                            Backend.BMember.DeleteGuestInfo();
                        }

                        onFail?.Invoke(BackendState.Failure);
                        return;
                    }


                    
                    callback(bro);
                });
            }
            
            ProcessBackendAPI(
                "게스트 로그인",
                HandleGuestLogin,
                (bro) => {
                    if (!CompleteGameDataAuthentication(attempt, bro)) return;
                    
                    // 신규 가입 또는 기존 로그인 처리
                    if (bro.GetStatusCode() == "201")
                    {
                        Debug.Log("[BackendManager] 게스트 신규 가입 성공");
                        OnGuestSignupHandler?.Invoke();
                    }
                    else if (bro.GetStatusCode() == "200")
                    {
                        Debug.Log("[BackendManager] 게스트 로그인 성공");
                        OnGuestLoginHandler?.Invoke();
                    }
                    
                    onSuccess?.Invoke(bro);
                },
                onFail,
                3,
                true
            );
        }

        /// <summary>
        /// 뒤끝 서버에서 유저의 gamerId(UUID)를 조회해 UserInfo.GamerId에 저장합니다.
        /// 로그인 직후 한 번 호출하면 이후 모든 UI에서 재사용할 수 있습니다.
        /// </summary>
        public void FetchGamerIdAsync(Action onSuccess = null, Action onFail = null, Func<bool> canApply = null)
        {
            RequireLiveBackendOwner();
            if (!TryBeginSettingsIdRequest(canApply, out var idRequest, out string idAccount, out long idGeneration))
                return;
            Backend.BMember.GetUserInfo((bro) =>
            {
                if (!TryConsumeSettingsIdRequest(idRequest, idAccount, idGeneration, canApply)) return;
                if (bro.IsSuccess())
                {
                    string gamerId = bro.GetReturnValuetoJSON()["row"]["gamerId"]?.ToString();
                    if (!string.IsNullOrEmpty(gamerId))
                        UserInfo.SetGamerId(gamerId);
                    BindSettingsId(idAccount, idGeneration, gamerId);
                    Debug.Log("[BackendManager] GamerId 조회 완료");
                    onSuccess?.Invoke();
                }
                else
                {
                    Debug.LogWarning("[BackendManager] GamerId 조회 실패");
                    onFail?.Invoke();
                }
            });
        }


        public void LogOut()
        {
            ClearSettingsId();
            InvalidateGameDataRestore();
            if (!IsOfflineOwner) _isSaveEnabled = false;
            _isLogin = false;
        }

        /// <summary>
        /// 페더레이션 로그인 성공을 외부에서 통보받아 로그인 상태를 활성화합니다.
        /// GoogleLoginManager 등 외부에서 Backend.BMember.AuthorizeFederation 직접 호출 후 사용합니다.
        /// </summary>
        public bool NotifyFederationLoginSuccess(GameDataAuthenticationAttempt attempt, BackendReturnObject bro)
        {
            if (!CompleteGameDataAuthentication(attempt, bro)) return false;
            if (!IsOfflineOwner) _isSaveEnabled = true;
            Debug.Log("[BackendManager] 페더레이션 로그인 상태 활성화");
            return true;
        }

        /// <summary>
        /// 이미 획득한 GPGS2 AccessToken으로 뒤끝 연동 로그인을 수행합니다 (계정 전환 시 사용).
        /// LogOut() 호출 후 이 메서드를 사용하여 다른 구글 연동 계정으로 전환합니다.
        /// </summary>
        public void FederationLoginWithAccessTokenAsync(string accessToken, FederationType federationType, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
            
            if (IsLogin)
            {
                Debug.LogWarning("[BackendManager] FederationLoginWithAccessToken: 이미 로그인 상태입니다.");
                return;
            }

            GameDataAuthenticationAttempt attempt = null;
            ProcessBackendAPI(
                "구글 연동 계정 전환 로그인",
                (callback) => {
                    var started = attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Other);
                    if (started == null) { onFail?.Invoke(BackendState.Failure); return; }
                    Backend.BMember.AuthorizeFederation(accessToken, federationType, bro => {
                        if (ObserveGameDataAuthenticationResponse(started)) callback?.Invoke(bro);
                    });
                },
                (bro) =>
                {
                    Debug.Log($"[BackendManager] AuthorizeFederation 응답 statusCode: {bro.GetStatusCode()}, message: {bro.GetMessage()}");
                    if (bro.GetStatusCode() == "201")
                    {
                        // 201 = 신규 계정 생성 → 연동된 계정으로 전환 실패 (토큰이 만료되었거나 잘못된 경우)
                        Debug.LogError("[BackendManager] 연동 계정 전환 실패: 201 신규 계정 생성됨. accessToken이 이미 만료되었을 수 있습니다.");
                        _isLogin = false;
                        _isSaveEnabled = false;
                        Backend.BMember.Logout();
                        onFail?.Invoke(BackendState.Failure);
                        return;
                    }
                    if (!CompleteGameDataAuthentication(attempt, bro)) return;
                    _isSaveEnabled = true;
                    Debug.Log($"[BackendManager] 구글 연동 계정 전환 로그인 성공 (statusCode: {bro.GetStatusCode()})");
                    onSuccess?.Invoke(bro);
                },
                onFail,
                0,
                false
            );
        }

        /// <summary>
        /// 서버 인증 코드(또는 IdToken)로 뒤끝 연동 로그인을 비동기적으로 수행합니다
        /// </summary>
        public void GoogleFederationLoginAsync(string authCode, FederationType federationType, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
            if (IsLogin)
            {
                Debug.Log("[BackendManager] 이미 로그인되어 있습니다.");
                return;
            }

            GameDataAuthenticationAttempt attempt = null;
            if (federationType == FederationType.GPGS2)
            {
                // GPGS2: authCode → GetGPGS2AccessToken → AuthorizeFederation 2단계
                ProcessBackendAPI(
                    "GPGS2 로그인 액세스 토큰 획득",
                    (callback) => {
                        var started = attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Other);
                        if (started == null) { onFail?.Invoke(BackendState.Failure); return; }
                        Backend.BMember.GetGPGS2AccessToken(authCode, bro => {
                            if (ObserveGameDataAuthenticationResponse(started)) callback?.Invoke(bro);
                        });
                    },
                    (bro) =>
                    {
                        string accessToken = bro.GetReturnValuetoJSON()["access_token"].ToString();
                        Debug.Log("[BackendManager] GetGPGS2AccessToken 성공, 뒤끝 연동 로그인 시도");
                        ProcessBackendAPI(
                            "GPGS2 연동 로그인",
                            (callback2) => {
                                var started = attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Google);
                                if (started == null) { onFail?.Invoke(BackendState.Failure); return; }
                                Backend.BMember.AuthorizeFederation(accessToken, federationType, bro2 => {
                                    if (ObserveGameDataAuthenticationResponse(started)) callback2?.Invoke(bro2);
                                });
                            },
                            (bro2) =>
                            {
                                if (!CompleteGameDataAuthentication(attempt, bro2)) return;
                                if (bro2.GetStatusCode() == "201")
                                    Debug.Log("[BackendManager] GPGS2 연동 신규 가입 성공");
                                else
                                    Debug.Log("[BackendManager] GPGS2 연동 로그인 성공");
                                onSuccess?.Invoke(bro2);
                            },
                            onFail,
                            0,
                            false
                        );
                    },
                    onFail,
                    0,
                    false
                );
            }
            else
            {
                ProcessBackendAPI(
                    "구글 연동 로그인",
                    (callback) => {
                        var started = attempt = BeginGameDataAuthentication(federationType == FederationType.Google
                            ? GameDataAuthenticationKind.Google : GameDataAuthenticationKind.Other);
                        if (started == null) { onFail?.Invoke(BackendState.Failure); return; }
                        Backend.BMember.AuthorizeFederation(authCode, federationType, bro => {
                            if (ObserveGameDataAuthenticationResponse(started)) callback?.Invoke(bro);
                        });
                    },
                    (bro) =>
                    {
                        if (!CompleteGameDataAuthentication(attempt, bro)) return;
                        if (bro.GetStatusCode() == "201")
                            Debug.Log($"[BackendManager] {federationType} 연동 신규 가입 성공");
                        else
                            Debug.Log($"[BackendManager] {federationType} 연동 로그인 성공");
                        onSuccess?.Invoke(bro);
                    },
                    onFail,
                    0,
                    false
                );
            }
        }

        /// <summary>
        /// 뒤끝 토큰으로 자동 로그인을 비동기적으로 시도합니다
        /// </summary>
        public void TokenLoginAsync(Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
            if (IsLogin)
            {
                Debug.Log("[BackendManager] 이미 로그인되어 있습니다.");
                return;
            }

            GameDataAuthenticationAttempt attempt = null;
            ProcessBackendAPI(
                "토큰 자동 로그인",
                (callback) => {
                    var started = attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Other);
                    if (started == null) { onFail?.Invoke(BackendState.Failure); return; }
                    Backend.BMember.LoginWithTheBackendToken(bro => {
                        if (ObserveGameDataAuthenticationResponse(started)) callback?.Invoke(bro);
                    });
                },
                (bro) =>
                {
                    if (!CompleteGameDataAuthentication(attempt, bro)) return;
                    _isSaveEnabled = true;
                    Debug.Log("[BackendManager] 토큰 자동 로그인 성공");
                    onSuccess?.Invoke(bro);
                },
                onFail,
                1,
                false
            );
        }
        
        /// <summary>
        /// 회원가입을 비동기적으로 수행합니다
        /// </summary>
        public void CustomSignupAsync(string id, string pw, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
            GameDataAuthenticationAttempt attempt = null;
            ProcessBackendAPI(
                "회원가입",
                callback => {
                    var started = attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Other);
                    if (started == null) { onFail?.Invoke(BackendState.Failure); return; }
                    Backend.BMember.CustomSignUp(id, pw, bro => {
                        if (ObserveGameDataAuthenticationResponse(started)) callback?.Invoke(bro);
                    });
                },
                bro => { if (CompleteGameDataAuthentication(attempt, bro)) onSuccess?.Invoke(bro); },
                onFail,
                3,
                true
            );
        }
        
        /// <summary>
        /// 닉네임을 생성합니다
        /// </summary>
        public void CreateNickNameAsync(string nickName, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
            // 중복 체크 먼저 수행
            ProcessBackendAPI(
                "닉네임 중복 체크",
                (callback) => Backend.BMember.CheckNicknameDuplication(nickName, (bro) => callback?.Invoke(bro)),
                (checkBro) => {
                    // 닉네임 생성
                    ProcessBackendAPI(
                        "닉네임 생성",
                        (callback) => Backend.BMember.CreateNickname(nickName, (bro) => callback?.Invoke(bro)),
                        onSuccess,
                        onFail,
                        2,
                        true
                    );
                },
                onFail,
                1,
                true
            );
        }
        
        /// <summary>
        /// 닉네임을 업데이트합니다
        /// </summary>
        public void UpdateNickNameAsync(string nickName, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
            // 중복 체크 먼저 수행
            ProcessBackendAPI(
                "닉네임 중복 체크",
                (callback) => Backend.BMember.CheckNicknameDuplication(nickName, (bro) => callback?.Invoke(bro)),
                (checkBro) => {
                    // 닉네임 업데이트
                    ProcessBackendAPI(
                        "닉네임 업데이트",
                        (callback) => Backend.BMember.UpdateNickname(nickName, (bro) => callback?.Invoke(bro)),
                        onSuccess,
                        onFail,
                        2,
                        true
                    );
                },
                onFail,
                1,
                true
            );
        }

        #endregion
        
        #region 사용자 인증 관련 메서드 (동기)

        /// <summary>
        /// 커스텀 로그인을 동기적으로 수행합니다
        /// </summary>
        public bool CustomLogin(string id, string pw)
        {
            if (IsLogin)
            {
                Debug.Log("[BackendManager] 이미 로그인되어 있습니다.");
                return true;
            }
            
            GameDataAuthenticationAttempt attempt = null;
            BackendReturnObject bro = ProcessBackendAPISync(
                "커스텀 로그인",
                () => {
                    attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Other);
                    if (attempt == null) return null;
                    var response = Backend.BMember.CustomLogin(id, pw);
                    ObserveGameDataAuthenticationResponse(attempt);
                    return response;
                },
                3,
                true
            );
            
            if (bro != null && bro.IsSuccess())
            {
                if (!CompleteGameDataAuthentication(attempt, bro)) return false;
                Debug.Log("[BackendManager] 커스텀 로그인 성공");
                return true;
            }
            
            return false;
        }
        
        /// <summary>
        /// 게스트 로그인을 동기적으로 수행합니다
        /// </summary>
        public bool GuestLogin()
        {
            RequireLiveBackendOwner();
            if (IsLogin)
            {
                Debug.Log("[BackendManager] 이미 로그인되어 있습니다.");
                return true;
            }
            
            // 특수 케이스: 게스트 정보가 없는 경우 처리
            var attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Guest);
            if (attempt == null) return false;
            BackendReturnObject bro = Backend.BMember.GuestLogin();
            ObserveGameDataAuthenticationResponse(attempt);
            if (bro.GetStatusCode() == "401")
            {
                Debug.Log("[BackendManager] 게스트 정보가 없어 삭제 후 재시도합니다.");
                Backend.BMember.DeleteGuestInfo();
                
                bro = ProcessBackendAPISync(
                    "게스트 로그인",
                    () => {
                        attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Guest);
                        if (attempt == null) return null;
                        var response = Backend.BMember.GuestLogin();
                        ObserveGameDataAuthenticationResponse(attempt);
                        return response;
                    },
                    3,
                    true
                );
            }
            else
            {
                // 정상적인 처리 과정
                bro = ProcessBackendAPISync(
                    "게스트 로그인",
                    () => bro,  // 이미 호출된 결과 사용
                    3,
                    true
                );
            }
            
            if (bro != null && bro.IsSuccess())
            {
                if (!CompleteGameDataAuthentication(attempt, bro)) return false;
                
                // 신규 가입 또는 기존 로그인 처리
                if (bro.GetStatusCode() == "201")
                {
                    Debug.Log("[BackendManager] 게스트 신규 가입 성공");
                    OnGuestSignupHandler?.Invoke();
                }
                else if (bro.GetStatusCode() == "200")
                {
                    Debug.Log("[BackendManager] 게스트 로그인 성공");
                    OnGuestLoginHandler?.Invoke();
                }
                
                return true;
            }
            
            return false;
        }
        
        /// <summary>
        /// 회원가입을 동기적으로 수행합니다
        /// </summary>
        public bool CustomSignup(string id, string pw)
        {
            GameDataAuthenticationAttempt attempt = null;
            BackendReturnObject bro = ProcessBackendAPISync(
                "회원가입",
                () => {
                    attempt = BeginGameDataAuthentication(GameDataAuthenticationKind.Other);
                    if (attempt == null) return null;
                    var response = Backend.BMember.CustomSignUp(id, pw);
                    ObserveGameDataAuthenticationResponse(attempt);
                    return response;
                },
                3,
                true
            );
            
            return bro != null && bro.IsSuccess() && CompleteGameDataAuthentication(attempt, bro);
        }
        
        /// <summary>
        /// 닉네임을 생성합니다 (동기식)
        /// </summary>
        public bool CreateNickName(string nickName)
        {
            // 중복 체크
            BackendReturnObject checkBro = ProcessBackendAPISync(
                "닉네임 중복 체크",
                () => Backend.BMember.CheckNicknameDuplication(nickName),
                1,
                true
            );
            
            if (checkBro == null || !checkBro.IsSuccess())
                return false;
            
            // 닉네임 생성
            BackendReturnObject createBro = ProcessBackendAPISync(
                "닉네임 생성",
                () => Backend.BMember.CreateNickname(nickName),
                2,
                true
            );
            
            return createBro != null && createBro.IsSuccess();
        }
        
        /// <summary>
        /// 닉네임을 업데이트합니다 (동기식)
        /// </summary>
        public bool UpdateNickName(string nickName)
        {
            // 중복 체크
            BackendReturnObject checkBro = ProcessBackendAPISync(
                "닉네임 중복 체크",
                () => Backend.BMember.CheckNicknameDuplication(nickName),
                1,
                true
            );
            
            if (checkBro == null || !checkBro.IsSuccess())
                return false;
            
            // 닉네임 업데이트
            BackendReturnObject updateBro = ProcessBackendAPISync(
                "닉네임 업데이트",
                () => Backend.BMember.UpdateNickname(nickName),
                2,
                true
            );
            
            return updateBro != null && updateBro.IsSuccess();
        }

        #endregion

        #region 데이터 관련 메서드 (비동기)

        /// <summary>
        /// 생성 당시 계정/행/인증·복원 조회 객체에 고정한다. 같은 계정 재로그인도 재사용할 수 없다.
        /// 두 오류 재시도 OFF가 실제 기본 초기화에 적용된 증거가 있어야 전송한다.
        /// 인증 거절 후 자동 토큰 갱신은 허용하지만, 결과 미확정의 재전송은 허용하지 않는다.
        /// </summary>
        public GameDataSingleUpdate CreateGameDataSingleUpdate()
        {
            return CreateBoundGameDataSingleUpdate(GameDataRestore.LegacyQuery, GameDataRestore.LegacyTarget,
                () => null, requireStaffReady: true);
        }

        private GameDataSingleUpdate CreateBoundGameDataSingleUpdate(GameDataRestoreQuery query,
            GameDataSaveTarget target, Func<GameDataSaveCoordinator> readOwner, bool requireStaffReady)
        {
            GameDataSingleUpdate updater = null;
            updater = new GameDataSingleUpdate(() =>
            {
                bool current = IsCurrentGameDataSaveSession(query, target);
                bool staffReady = !requireStaffReady || ReferenceEquals(RestoredGameData?.Query, query);
                var owner = readOwner() ?? updater.Owner;
                string transportBlock = owner?.State == GameDataSaveCoordinatorState.ReservedForMail
                    ? "우편 수령 보호 중에는 GameData를 전송하지 않습니다."
                    : GameDataSaveCoordinator.IsTargetOwnedByOther(target, owner)
                        ? "이 GameData 행은 다른 진행 중/미해결 저장이 소유하고 있습니다." : null;
                return new GameDataSaveReadiness(
                    SavingEnabledForOwner, GameDataTransport.LoggedIn, current && staffReady,
                    !requireStaffReady || GameDataTransport.GameplaySaveAllowed,
                    GameDataTransport.AccountInDate, target,
                    transportBlockReason: transportBlock,
                    initializationPolicy: _gameDataInitializationPolicy);
            }, new BackendGameDataUpdateTransport((identity, values, response) =>
            {
                // Same injected boundary as read/bootstrap. SDK 5.15 default initialization uses
                // UnityWebRequest + CallbackUpdateManager.Update (main thread); fakes may reply inline.
                GameDataTransport.Update(identity.Target, values, bro => response(identity, ToRawResponse(bro)));
            }), isSessionCurrent: () => IsCurrentGameDataSaveSession(query, target),
                validateRequest: (identity, payload) =>
                {
                    var owner = readOwner() ?? updater.Owner;
                    string popupError = ValidatePopupStoreAccountSave(identity, payload, out bool popupOwned);
                    if (popupError != null || popupOwned) return popupError;
                    if (IsGachaEconomyProtected) return _gachaEconomyStore.ValidateTransmission(identity, payload);
                    if (_attendanceClaim != null && !_attendanceClaim.Committed && _attendanceClaim.Identity.Matches(identity))
                        return _attendanceClaim.ValidateTransmission(identity, payload);
                    var migration = owner?.ActiveStaffMigration;
                    if (migration != null) return migration.ValidateTransmission(identity, payload);
                    var purchase = owner?.ActiveStaffPurchase;
                    if (purchase != null) return purchase.ValidateTransmission(identity, payload);
                    var tutorial = owner?.ActiveFirstTutorial;
                    if (tutorial != null) return tutorial.ValidateTransmission(identity, payload);
                    var questGrant = owner?.ActiveQuestStaffGrant;
                    if (questGrant != null) return questGrant.ValidateTransmission(identity, payload);
                    if (!StaffRuntime.ValidateSaveField(payload, out string error))
                        return error ?? "현재 공용 직원 상태와 저장 자료가 일치하지 않습니다.";
                    if (!ValidateFirstTutorialSave(payload, out error)) return error;
                    if (!ValidateQuestStaffGrantSave(payload, out error)) return error;
                    error = ValidateAttendanceSave(payload);
                    if (error != null) return error;
                    error = ValidatePopupStoreOrdinaryBalance(payload);
                    if (error != null) return error;
                    // A previously queued explicit partial balance must not overwrite purchase/reward deltas.
                    if (ReferenceEquals(CurrentStaffPurchaseExecution?.Query, query))
                    {
                        var dia = Newtonsoft.Json.Linq.JObject.Parse(payload.Json)["Dia"];
                        if (dia != null && (dia.Type != Newtonsoft.Json.Linq.JTokenType.Integer
                            || (long)dia != StaffPurchaseWallet.Diamonds))
                            return "명시된 다이아가 현재 확정된 잔액과 다릅니다.";
                    }
                    return IsCurrentGameDataSaveSession(query, target) ? null : "저장 필드 확인 중 세션이 무효화되었습니다.";
                });
            return updater;
        }

        /// <summary>기존 단일 Get을 재사용한다. 공용 필드 부재만 기존 게임 복원을 허용한다.</summary>
        public void GetAndRestoreGameDataAsync(Action<GameDataRestoreQuery, GameDataRestoreResult> onComplete,
            Action<BackendState> onFail = null)
        {
            GameDataRestoreQuery query = BeginGameDataQuery();
            GetMyDataAsyncCore("GameData", bro =>
            {
                if (!GameDataRestore.CanHandle(query)) return;
                GameDataRestoreResult result = GameDataRestore.TryRestore(query, bro != null && bro.IsSuccess(),
                    bro?.GetReturnValue(), GameDataTransport.ReadCatalog, () => GameDataTransport.Restore(bro));
                if (result.Status == GameDataRestoreStatus.RowMissing
                    && TryCreateInitialGameData(query, onComplete, onFail)) return;
                if (GameDataRestore.IsCurrent(query))
                {
                    // Install only this query's validated common data before caller/UI continuation.
                    // MigrationRequired stays legacy; damaged or unfinished data never becomes an empty account.
                    StaffRuntime.Refresh();
                    if (!GameDataRestore.IsCurrent(query)) return;
                    // Compatibility for other tables; GameData writers never use this flag as restore proof.
                    if (result.CanContinueLegacy) _isLoaded = true;
                    onComplete?.Invoke(query, result);
                }
            }, state =>
            {
                if (!GameDataRestore.CanHandle(query)) return;
                GameDataRestore.TryRestore(query, false, null, null, null);
                if (GameDataRestore.IsCurrent(query)) onFail?.Invoke(state);
            }, query);
        }

        private bool TryCreateInitialGameData(GameDataRestoreQuery query,
            Action<GameDataRestoreQuery, GameDataRestoreResult> onComplete, Action<BackendState> onFail)
        {
            if (!SavingEnabledForOwner || !GameDataTransport.LoggedIn
                || !GameDataRestore.TryBeginInitialCreation(query, _gameDataInitializationPolicy, out _)) return false;
            try
            {
                // Detached initial defaults, never the previous account's UserInfo snapshot.
                if (!GameDataSavePayload.TryCapture(GameDataTransport.InitialValues(), out var payload, out _))
                    throw new InvalidOperationException("Initial GameData payload validation failed.");
                Param values = payload.CreateParamCopy();
                if (!GameDataRestore.IsCurrent(query) || !GameDataTransport.LoggedIn || !SavingEnabledForOwner
                    || _gameDataInitializationPolicy == null || !_gameDataInitializationPolicy.IsSupported) return true;
                // Exactly one public SDK invocation. No ProcessBackendAPI/automatic/popup retry.
                GameDataTransport.Insert(values, bro =>
                {
                    GameDataRestoreResult result = GameDataRestore.CompleteInitialCreation(query, ToRawResponse(bro));
                    if (!GameDataRestore.IsCurrent(query)) return;
                    if (result.Status == GameDataRestoreStatus.InitialCreationConfirmedAwaitingRestore)
                        GetAndRestoreGameDataAsync(onComplete, onFail);
                    else if (result.Status == GameDataRestoreStatus.InitialCreationIndeterminate)
                        onComplete?.Invoke(query, result);
                });
            }
            catch
            {
                var result = GameDataRestore.CompleteInitialCreation(query, null);
                if (GameDataRestore.IsCurrent(query)
                    && result.Status == GameDataRestoreStatus.InitialCreationIndeterminate)
                    onComplete?.Invoke(query, result);
            }
            return true;
        }

        private static GameDataRawResponse ToRawResponse(BackendReturnObject bro) => bro == null ? null
            : new GameDataRawResponse(bro.IsSuccess(), bro.GetStatusCode(), bro.GetErrorCode(), bro.GetMessage(), bro);

        /// <summary>우편 목록도 현재 복원이 끝난 같은 조회 세대에 고정한다. 미완료/무효화 때는 null이다.</summary>
        public GameDataRestoreQuery CurrentMailReceiveQuery => GameDataRestore.LegacyQuery;

        /// <summary>
        /// 우편 소비 전에 현재 계정·행·SDK 정책과 저장 유휴 상태를 확인한다.
        /// 보호 중 일반/자동 저장 접수는 허용하되 확정 종료 전에는 SDK로 보내지 않는다.
        /// </summary>
        public bool TryAcquireMailSaveLease(out GameDataMailSaveLease lease, out string error)
        {
            lease = null;
            error = null;
            var query = GameDataRestore.LegacyQuery;
            var target = GameDataRestore.LegacyTarget;
            if (query == null || target == null || !CanSaveLegacyGameData)
            { error = "현재 복원·SDK 정책·저장 상태로 우편 수령을 보호할 수 없습니다."; return false; }
            var coordinator = GetGameDataSaveCoordinator();
            if (coordinator == null || !ReferenceEquals(_gameDataSaveQuery, query)
                || !IsCurrentGameDataSaveSession(query, target))
            { error = "우편 수령 준비 중 인증·복원 세션이 변경되었습니다."; return false; }
            return coordinator.TryReserveForMail(query, () =>
                ReferenceEquals(_gameDataSaveCoordinator, coordinator)
                && ReferenceEquals(_gameDataSaveQuery, query)
                && _gameDataInitializationPolicy != null && _gameDataInitializationPolicy.IsSupported
                && IsCurrentGameDataSaveSession(query, target), out lease, out error);
        }

        public bool CanSaveLegacyGameData
        {
            get
            {
                var query = GameDataRestore.LegacyQuery;
                var target = GameDataRestore.LegacyTarget;
                var owner = ReferenceEquals(_gameDataSaveQuery, query) ? _gameDataSaveCoordinator : null;
                return IsCurrentGameDataSaveSession(query, target)
                    && _gameDataInitializationPolicy != null && _gameDataInitializationPolicy.IsSupported
                    && !GameDataSaveCoordinator.IsTargetOwnedByOther(target, owner)
                    && (owner == null || (owner.State != GameDataSaveCoordinatorState.Indeterminate
                        && owner.State != GameDataSaveCoordinatorState.LocalCompletionFailed
                        && owner.State != GameDataSaveCoordinatorState.InvalidatedAfterSend));
            }
        }

        private bool IsCurrentGameDataSaveSession(GameDataRestoreQuery query, GameDataSaveTarget target)
        {
            return SavingEnabledForOwner && GameDataTransport.LoggedIn && target != null
                && GameDataRestore.IsCurrent(query) && ReferenceEquals(query, GameDataRestore.LegacyQuery)
                && target.Matches(GameDataRestore.LegacyTarget) && !GameDataRestore.IsInitialCreationBlocked;
        }

        private bool CanChangeStaffRuntime()
        {
            var query = GameDataRestore.LegacyQuery;
            var target = GameDataRestore.LegacyTarget;
            var owner = ReferenceEquals(_gameDataSaveQuery, query) ? _gameDataSaveCoordinator : null;
            // Own in-flight saves do not freeze growth: a later autosave must include the latest values.
            // Own ReservedForMail also permits the protected reward; its queued autosave starts after release.
            // Unresolved completion and another writer's ownership still block changes; no tutorial UI gate here.
            return IsCurrentGameDataSaveSession(query, target)
                && !IsStaffMigrationProtected
                && !IsStaffPurchaseProtected
                && !IsFirstTutorialProtected
                && !IsQuestStaffGrantProtected
                && !IsGachaEconomyProtected
                && !GameDataSaveCoordinator.IsTargetOwnedByOther(target, owner)
                && (owner == null || (owner.State != GameDataSaveCoordinatorState.Indeterminate
                    && owner.State != GameDataSaveCoordinatorState.LocalCompletionFailed
                    && owner.State != GameDataSaveCoordinatorState.InvalidatedAfterSend));
        }

        private GameDataSaveCoordinator GetGameDataSaveCoordinator()
        {
            if (!CanSaveLegacyGameData) return null;
            var query = GameDataRestore.LegacyQuery;
            var target = GameDataRestore.LegacyTarget;
            if (ReferenceEquals(_gameDataSaveQuery, query) && _gameDataSaveCoordinator != null)
                return _gameDataSaveCoordinator;

            InvalidateGameDataSaveSession();
            GameDataSaveCoordinator owner = null;
            var updater = CreateBoundGameDataSingleUpdate(query, target, () => owner, requireStaffReady: false);
            owner = new GameDataSaveCoordinator(target, updater, () =>
            {
                if (!IsCurrentGameDataSaveSession(query, target))
                    throw new InvalidOperationException("오래된 세션의 최신 자료를 생성할 수 없습니다.");
                Param values = GameDataTransport.LatestValues();
                AddCurrentPopupStoreSaveField(values);
                if (!IsCurrentGameDataSaveSession(query, target))
                    throw new InvalidOperationException("자료 생성 중 저장 세션이 무효화되었습니다.");
                if (!StaffRuntime.TryAddSaveField(values, out string error))
                    throw new InvalidOperationException(error ?? "현재 공용 직원 저장 자료를 생성할 수 없습니다.");
                if (!TryAddQuestStaffGrantSaveField(values, out error)) throw new InvalidOperationException(error);
                return values;
            }, isSessionCurrent: () => IsCurrentGameDataSaveSession(query, target));
            owner.UseResponseClocks(() => (_gameDataSaveMonotonicSeconds ?? GameDataSaveCoordinator.DefaultMonotonicSeconds)(),
                () => (_gameDataSaveWallSeconds ?? GameDataSaveCoordinator.DefaultWallSeconds)());
            _gameDataSaveQuery = query;
            _gameDataSaveCoordinator = owner;
            return owner;
        }

        // Stage 저장과 같은 SDK 쓰기 응답 기준. 팝업스토어 영업 저장은 기존 10초 감시를 그대로 유지한다.
        private const double GameDataResponseTimeoutSeconds = 30;
        private const double PopupStoreGameDataResponseTimeoutSeconds = 10;
        // Uninitialized test owners skip field initializers, so null means the coordinator default clocks.
        private Func<double> _gameDataSaveMonotonicSeconds, _gameDataSaveWallSeconds;

#if UNITY_EDITOR
        internal void SetEditorGameDataSaveClocks(Func<double> monotonic, Func<double> wall)
        {
            if (monotonic == null || wall == null) throw new ArgumentNullException(nameof(monotonic));
            if (_gameDataSaveCoordinator?.State == GameDataSaveCoordinatorState.Sending)
                throw new InvalidOperationException("GameData 저장 응답을 기다리는 중에는 시계를 바꿀 수 없습니다.");
            _gameDataSaveMonotonicSeconds = monotonic;
            _gameDataSaveWallSeconds = wall;
        }

        internal bool PollEditorGameDataSaveResponseTimeout() => PollGameDataSaveResponseTimeout();
#endif

        /// <summary>
        /// 화면과 무관한 DontDestroyOnLoad 소유자의 Update에서 현재 세션 조정기만 검사한다.
        /// 계정 전환/로그아웃으로 교체된 이전 조정기는 참조하지 않으며, 파괴 후에는 검사하지 않는다.
        /// 앱 일시정지 중에는 Update가 없고, 복귀 후 첫 검사에서 UTC 경과 시간으로 만료를 판단한다.
        /// </summary>
        private bool PollGameDataSaveResponseTimeout()
        {
            if (_destroyCleanupDone) return false;
            var coordinator = _gameDataSaveCoordinator;
            if (coordinator == null || coordinator.State != GameDataSaveCoordinatorState.Sending) return false;
            var popup = _popupAccountState?.Operation;
            bool popupSave = popup != null && !popup.Committed && popup.Identity.Matches(coordinator.CurrentIdentity);
            return popupSave
                ? coordinator.PollResponseTimeout(PopupStoreGameDataResponseTimeoutSeconds, "저장 응답 확인 중입니다. 같은 요청을 다시 보내지 않습니다.")
                : coordinator.PollResponseTimeout(GameDataResponseTimeoutSeconds, "저장 응답이 지연되어 결과를 확인 중입니다. 같은 요청을 다시 보내지 않습니다.");
        }

        /// <summary>접수/전송/성공은 ticket에서 구분한다. 앞선 완료 후 전체 최신 자료를 생성하며 병합 시 Param을 보관하지 않는다.</summary>
        public GameDataSaveRequest RequestGameDataAutosave(Action<BackendReturnObject> onSuccess = null,
            Action<BackendState> onFail = null, bool requireGameplay = false)
        {
            var coordinator = GetGameDataSaveCoordinator();
            if (coordinator == null) return RejectGameDataRequest("현재 복원 세션/정책/대상 소유권으로 저장을 접수할 수 없습니다.", onFail);
            Func<bool> guard = requireGameplay
                ? (_gameDataGameplayGate ?? (_gameDataGameplayGate = () => GameDataTransport.GameplaySaveAllowed)) : null;
            return SubmitGameDataRequest(coordinator, null, true, onSuccess, onFail, guard);
        }

        /// <summary>명시된 변경값은 고정된 별도 FIFO 작업이다. 부분 필드와 성공 통지를 자동 저장으로 대체하지 않는다.</summary>
        public GameDataSaveRequest RequestGameDataSave(Param values, string expectedRow = null,
            Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
            var coordinator = GetGameDataSaveCoordinator();
            var query = _gameDataSaveQuery;
            var target = GameDataRestore.LegacyTarget;
            if (coordinator == null || target == null || (expectedRow != null
                && !string.Equals(expectedRow, target.RowInDate, StringComparison.Ordinal)))
                return RejectGameDataRequest("현재 복원된 저장 대상과 요청이 일치하지 않습니다.", onFail);
            if (!GameDataSavePayload.TryCapture(values, out var payload, out string error))
                return RejectGameDataRequest(error, onFail);
            if (!IsCurrentGameDataSaveSession(query, target))
                return GameDataSaveRequest.Rejected("자료 고정 중 저장 세션이 무효화되었습니다.");
            return SubmitGameDataRequest(coordinator, () => payload.CreateParamCopy(), false, onSuccess, onFail);
        }

        private static GameDataSaveRequest RejectGameDataRequest(string error, Action<BackendState> onFail)
        {
            onFail?.Invoke(BackendState.NotSave);
            return GameDataSaveRequest.Rejected(error);
        }

        private GameDataSaveRequest SubmitGameDataRequest(GameDataSaveCoordinator coordinator, Func<Param> createValues,
            bool autosave, Action<BackendReturnObject> onSuccess, Action<BackendState> onFail,
            Func<bool> canCreateValues = null)
        {
            var query = _gameDataSaveQuery;
            var target = GameDataRestore.LegacyTarget;
            bool failureReported = false;
            Action<GameDataSaveReceipt> confirmed = receipt =>
            {
                if (IsCurrentGameDataSaveSession(query, target)) onSuccess?.Invoke(receipt.RawResponse?.NativeResponse);
            };
            Action<GameDataSaveRequest> changed = request =>
            {
                if (failureReported || !IsCurrentGameDataSaveSession(query, target)) return;
                if (request.Status == GameDataSaveRequestStatus.RejectedBeforeSend
                    || request.Status == GameDataSaveRequestStatus.Indeterminate
                    || request.Status == GameDataSaveRequestStatus.LocalCompletionFailed)
                {
                    failureReported = true;
                    onFail?.Invoke(request.Status == GameDataSaveRequestStatus.RejectedBeforeSend
                        ? BackendState.NotSave : BackendState.Failure);
                }
            };
            return autosave ? coordinator.RequestAutosave(confirmed, changed, canCreateValues)
                : coordinator.EnqueueSave(createValues, confirmed, changed);
        }

        private void SaveLegacyGameDataAsync(Param values, string expectedRow,
            Action<BackendReturnObject> onSuccess, Action<BackendState> onFail) =>
            RequestGameDataSave(values, expectedRow, onSuccess, onFail);

        // Compatibility only: false may mean accepted but still pending, never an assertion of non-application.
        // Runtime callers use RequestGameDataAutosave's success callback. No synchronous SDK call/wait is made.
        private bool SaveLegacyGameData(Param values, string expectedRow)
        {
            return RequestGameDataSave(values, expectedRow).Status == GameDataSaveRequestStatus.SuccessConfirmed;
        }
        
        /// <summary>
        /// 유저 데이터를 조회합니다
        /// </summary>
        public void GetMyDataAsync(string tableId, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
            // 호환 조회도 새 GameData 조회이면 이전 증거를 폐기한다. Stage 조회와는 수명을 공유하지 않는다.
            GameDataRestoreQuery query = tableId == "GameData" ? BeginGameDataQuery() : null;
            GetMyDataAsyncCore(tableId, onSuccess, onFail, query);
        }

        private void GetMyDataAsyncCore(string tableId, Action<BackendReturnObject> onSuccess,
            Action<BackendState> onFail, GameDataRestoreQuery query)
        {
            if (tableId == "GameData")
            {
                if (!GameDataRestore.CanHandle(query) || !GameDataTransport.LoggedIn) return;
                try
                {
                    // Reuse the same Get; never retain a failed query's old popup retry closure.
                    GameDataTransport.Get(query.AccountInDate, bro =>
                    {
                        if (!GameDataRestore.CanHandle(query)) return;
                        if (bro != null && bro.IsSuccess()) onSuccess?.Invoke(bro);
                        else onFail?.Invoke(BackendState.Failure);
                    });
                }
                catch { if (GameDataRestore.CanHandle(query)) onFail?.Invoke(BackendState.Failure); }
                return;
            }
            if (!Backend.IsLogin && !_isLogin)
            {
                Debug.LogError("[BackendManager] 로그인이 되어있지 않아 데이터를 조회할 수 없습니다.");
                onFail?.Invoke(BackendState.NotLogin);
                return;
            }

            // 유저 조건 생성
            Where where = new Where();
            where.Equal("owner_inDate", query != null ? query.AccountInDate : Backend.UserInDate);

            ProcessBackendAPI(
                $"{tableId} 데이터 조회",
                (callback) =>
                {
                    if (query != null && !GameDataRestore.IsCurrent(query)) return;
                    Backend.GameData.Get(tableId, where, bro =>
                    {
                        // 구세대 응답은 오류 재시도 처리기/메모리 적용/후속 초기화보다 먼저 차단한다.
                        if (query == null || GameDataRestore.IsCurrent(query)) callback?.Invoke(bro);
                    });
                },
                (bro) => {
                    if (query != null && !GameDataRestore.IsCurrent(query)) return;
                    Debug.Log($"[BackendManager] {tableId} 데이터 조회 성공");
                    _isLoaded = true;
                    onSuccess?.Invoke(bro);
                },
                state => { if (query == null || GameDataRestore.IsCurrent(query)) onFail?.Invoke(state); },
                3,
                true
            );
        }
        
        /// <summary>
        /// 차트 데이터를 조회합니다
        /// </summary>
        public void GetChartDataAsync(string chartId, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
            if (!Backend.IsLogin && !_isLogin)
            {
                Debug.LogError("[BackendManager] 로그인이 되어있지 않아 차트 데이터를 조회할 수 없습니다.");
                onFail?.Invoke(BackendState.NotLogin);
                return;
            }

            ProcessBackendAPI(
                $"{chartId} 차트 조회",
                (callback) => Backend.Chart.GetChartContents(chartId, (bro) => callback?.Invoke(bro)),
                onSuccess,
                onFail,
                3,
                true
            );
        }
        
        /// <summary>
        /// 게임 데이터를 안전하게 저장합니다
        /// </summary>
        public void SaveGameDataAsync(string tableId, Param param, Action<BackendReturnObject> onSuccess = null,
            Action<BackendState> onFail = null, Func<bool> isCurrent = null, bool usePopup = true)
        {
            isCurrent = BindFirstTutorialStageSaveGuard(tableId, param, isCurrent);
            if (isCurrent != null && !isCurrent()) return;
            if (tableId == "GameData") { SaveLegacyGameDataAsync(param, null, onSuccess, onFail); return; }
            if (!_isSaveEnabled)
            {
                Debug.LogWarning("[BackendManager] 저장이 비활성화되어 있어 데이터가 저장되지 않습니다.");
                onFail?.Invoke(BackendState.NotSave);
                return;
            }
            
            if (!IsLogin || !_isLoaded)
            {
                Debug.LogError("[BackendManager] 로그인 또는 데이터 로드가 필요합니다");
                onFail?.Invoke(BackendState.NotLogin);
                return;
            }

            bool singleInsert = !IsStageDataTable(tableId);
            string writeAccount = null;
            if (singleInsert)
            {
                var session = CaptureWriteSession();
                if (session == null) { onFail?.Invoke(BackendState.NotLogin); return; }
                writeAccount = GameDataRestore.LegacyQuery.AccountInDate;
                var callerGuard = isCurrent;
                isCurrent = () => session() && (callerGuard == null || callerGuard());
            }
            
            // 유저 정보 조회를 위한 조건
            Where where = new Where();
            where.Equal("owner_inDate", singleInsert ? writeAccount : Backend.UserInDate);
            
            // 데이터 존재 확인 후 업데이트 또는 삽입
            bool queryCompleted = false;
            ProcessBackendAPI(
                $"{tableId} 데이터 확인",
                (callback) => {
                    bool replied = false;
                    SendOrdinaryGet(tableId, where, bro => {
                        if (singleInsert && replied) return;
                        replied = true;
                        callback?.Invoke(bro);
                    });
                },
                (getBro) => {
                    if (isCurrent != null && !isCurrent()) return;
                    if (singleInsert && queryCompleted) return;
                    queryCompleted = true;
                    string inDate = null;
                    if (singleInsert && (!ReadOrdinaryTarget(getBro, writeAccount, tableId, out inDate) || !_isSaveEnabled))
                    {
                        Debug.LogWarning($"[BackendManager] {tableId} 저장 대상 또는 저장 허용 상태를 확인하지 못했습니다.");
                        onFail?.Invoke(_isSaveEnabled ? BackendState.Failure : BackendState.NotSave);
                        return;
                    }
                    var rows = singleInsert ? null : getBro.FlattenRows();
                    
                    // 결과에 따라 삽입 또는 업데이트
                    if (singleInsert ? inDate != null : rows != null && rows.Count > 0)
                    {
                        if (!singleInsert) inDate = getBro.GetInDate();
                        
                        // 업데이트 수행
                        ProcessBackendAPI(
                            $"{tableId} 데이터 업데이트",
                            (callback) => ObserveOrdinaryStageWrite(tableId, reply => SendOrdinaryUpdate(tableId, inDate, writeAccount ?? Backend.UserInDate, param, reply), callback),
                            onSuccess,
                            onFail,
                            3,
                            singleInsert ? usePopup : true,
                            isCurrent
                        );
                    }
                    else
                    {
                        // 삽입 수행
                        bool insertIndeterminate = false;
                        ProcessBackendAPI(
                            $"{tableId} 데이터 삽입",
                            (callback) => {
                                if (singleInsert && !OrdinaryUpsertInsertAttempts.Add(Tuple.Create(writeAccount, tableId)))
                                {
                                    Debug.LogWarning($"[BackendManager] {tableId} 이전 삽입 결과 확인 필요; 재전송하지 않습니다.");
                                    callback(null);
                                    return;
                                }
                                ObserveOrdinaryStageWrite(tableId, reply => SendOrdinaryInsert(tableId, param, reply), callback);
                            },
                            (insertBro) => {
                                if (singleInsert)
                                {
                                    NotifyOrdinaryInsert(insertBro, isCurrent);
                                    if (!isCurrent()) return;
                                }
                                else OnInsertGameDataHandler?.Invoke(insertBro);
                                if (!insertIndeterminate) onSuccess?.Invoke(insertBro);
                            },
                            state => {
                                if (state == BackendState.Indeterminate) insertIndeterminate = true;
                                onFail?.Invoke(state);
                            },
                            3,
                            singleInsert ? usePopup : true,
                            isCurrent,
                            singleInsert ? BackendRetryPolicy.SingleWrite : BackendRetryPolicy.Default
                        );
                    }
                },
                onFail,
                2,
                singleInsert ? usePopup : true,
                isCurrent
            );
        }
        
        /// <summary>
        /// 게임 데이터를 삽입합니다
        /// </summary>
        public void InsertGameDataAsync(string tableId, Param param, Action<BackendReturnObject> onSuccess = null,
            Action<BackendState> onFail = null, bool usePopup = true)
        {
            if (tableId == "GameData") { onFail?.Invoke(BackendState.NotSave); return; }
            if (!_isSaveEnabled)
            {
                Debug.LogWarning("[BackendManager] 저장이 비활성화되어 있어 데이터가 저장되지 않습니다.");
                onFail?.Invoke(BackendState.NotSave);
                return;
            }
            
            if (!IsLogin || !_isLoaded)
            {
                Debug.LogError("[BackendManager] 로그인 또는 데이터 로드가 필요합니다");
                onFail?.Invoke(BackendState.NotLogin);
                return;
            }

            bool singleInsert = !IsStageDataTable(tableId);
            var session = singleInsert ? CaptureWriteSession() : null;
            if (singleInsert && session == null) { onFail?.Invoke(BackendState.NotLogin); return; }
            bool insertIndeterminate = false;
            
            ProcessBackendAPI(
                $"{tableId} 데이터 삽입",
                (callback) => SendOrdinaryInsert(tableId, param, callback),
                (insertBro) => {
                    if (singleInsert)
                    {
                        NotifyOrdinaryInsert(insertBro, session);
                        if (!session()) return;
                    }
                    else OnInsertGameDataHandler?.Invoke(insertBro);
                    if (!insertIndeterminate) onSuccess?.Invoke(insertBro);
                },
                state => {
                    if (singleInsert && state == BackendState.Indeterminate) insertIndeterminate = true;
                    onFail?.Invoke(state);
                },
                3,
                usePopup,
                session,
                singleInsert ? BackendRetryPolicy.SingleWrite : BackendRetryPolicy.Default
            );
        }
        
        /// <summary>
        /// 게임 데이터를 업데이트합니다
        /// </summary>
        public void UpdateGameDataAsync(string tableId, string inDate, Param param, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
            if (tableId == "GameData") { SaveLegacyGameDataAsync(param, inDate, onSuccess, onFail); return; }
            if (!_isSaveEnabled)
            {
                Debug.LogWarning("[BackendManager] 저장이 비활성화되어 있어 데이터가 저장되지 않습니다.");
                onFail?.Invoke(BackendState.NotSave);
                return;
            }
            
            if (!IsLogin || !_isLoaded)
            {
                Debug.LogError("[BackendManager] 로그인 또는 데이터 로드가 필요합니다");
                onFail?.Invoke(BackendState.NotLogin);
                return;
            }
            
            ProcessBackendAPI(
                $"{tableId} 데이터 업데이트",
                (callback) => Backend.GameData.UpdateV2(tableId, inDate, Backend.UserInDate, param, (bro) => callback?.Invoke(bro)),
                onSuccess,
                onFail,
                3,
                true
            );
        }

        #endregion
        
        #region 데이터 관련 메서드 (동기)

        /// <summary>
        /// 유저 데이터를 조회합니다 (동기식)
        /// </summary>
        public BackendReturnObject GetMyData(string tableId)
        {
            if (tableId == "GameData") InvalidateGameDataRestore();
            if (!Backend.IsLogin && !_isLogin)
            {
                Debug.LogError("[BackendManager] 로그인이 되어있지 않아 데이터를 조회할 수 없습니다.");
                return null;
            }
            
            // 유저 조건 생성
            Where where = new Where();
            where.Equal("owner_inDate", Backend.UserInDate);
            
            BackendReturnObject bro = ProcessBackendAPISync(
                $"{tableId} 데이터 조회",
                () => Backend.GameData.Get(tableId, where),
                3,
                true
            );
            
            if (bro != null && bro.IsSuccess())
            {
                _isLoaded = true;
            }
            
            return bro;
        }

        /// <summary>
        /// 차트 데이터를 조회합니다 (동기식)
        /// </summary>
        public BackendReturnObject GetChartData(string chartId)
        {
            if (!Backend.IsLogin && !_isLogin)
            {
                Debug.LogError("[BackendManager] 로그인이 되어있지 않아 차트 데이터를 조회할 수 없습니다.");
                return null;
            }
            
            return ProcessBackendAPISync(
                $"{chartId} 차트 조회",
                () => Backend.Chart.GetChartContents(chartId),
                3,
                true
            );
        }

        /// <summary>
        /// 게임 데이터를 안전하게 저장합니다 (동기식)
        /// GameData만 공통 비동기 큐를 사용한다. true는 반환 전에 성공 확정된 경우뿐이며,
        /// false는 대기/미확정일 수도 있다. 완료 확인이 필요하면 RequestGameDataSave를 사용한다.
        /// 다른 테이블의 삽입도 false가 서버 미반영 확정이라는 뜻은 아니다.
        /// </summary>
        public bool SaveGameData(string tableId, Param param, Func<bool> isCurrent = null)
        {
            isCurrent = BindFirstTutorialStageSaveGuard(tableId, param, isCurrent);
            if (isCurrent != null && !isCurrent()) return false;
            if (tableId == "GameData") return SaveLegacyGameData(param, null);

            if (!_isSaveEnabled)
            {
                Debug.LogWarning("[BackendManager] 저장이 비활성화되어 있어 데이터가 저장되지 않습니다.");
                return false;
            }

            if (!IsLogin || !_isLoaded)
            {
                Debug.LogError("[BackendManager] 로그인 또는 데이터 로드가 필요합니다");
                return false;
            }

            bool singleInsert = !IsStageDataTable(tableId);
            string writeAccount = null;
            if (singleInsert)
            {
                var session = CaptureWriteSession();
                if (session == null) return false;
                writeAccount = GameDataRestore.LegacyQuery.AccountInDate;
                var callerGuard = isCurrent;
                isCurrent = () => session() && (callerGuard == null || callerGuard());
            }

            // 유저 정보 조회를 위한 조건
            Where where = new Where();
            where.Equal("owner_inDate", singleInsert ? writeAccount : Backend.UserInDate);
            
            // 데이터 존재 확인
#if UNITY_EDITOR
            RequireOrdinaryTransport();
#endif
            BackendReturnObject getBro = ProcessBackendAPISync(
                $"{tableId} 데이터 확인",
                () => Backend.GameData.Get(tableId, where),
                2,
                true,
                isCurrent
            );

            if (isCurrent != null && !isCurrent()) return false;
            
            if (getBro == null || !getBro.IsSuccess())
            {
                Debug.LogError($"[BackendManager] {tableId} 데이터 조회 실패");
                return false;
            }
            
            string inDate = null;
            if (singleInsert && (!ReadOrdinaryTarget(getBro, writeAccount, tableId, out inDate) || !_isSaveEnabled))
            {
                Debug.LogWarning($"[BackendManager] {tableId} 저장 대상 또는 저장 허용 상태를 확인하지 못했습니다.");
                return false;
            }
            var rows = singleInsert ? null : getBro.FlattenRows();
            
            // 결과에 따라 삽입 또는 업데이트
            if (singleInsert ? inDate != null : rows != null && rows.Count > 0)
            {
                if (!singleInsert) inDate = getBro.GetInDate();
                
                // 업데이트 수행
                BackendReturnObject updateBro = ProcessBackendAPISync(
                    $"{tableId} 데이터 업데이트",
                    () => ObserveOrdinaryStageWrite(tableId, () => Backend.GameData.UpdateV2(tableId, inDate, writeAccount ?? Backend.UserInDate, param)),
                    3,
                    true,
                    isCurrent
                );
                
                return updateBro != null && updateBro.IsSuccess();
            }
            else
            {
                // 삽입 수행
                BackendReturnObject insertBro = ProcessBackendAPISync(
                    $"{tableId} 데이터 삽입",
                    () => {
                        if (singleInsert && !OrdinaryUpsertInsertAttempts.Add(Tuple.Create(writeAccount, tableId)))
                        {
                            Debug.LogWarning($"[BackendManager] {tableId} 이전 삽입 결과 확인 필요; 재전송하지 않습니다.");
                            return null;
                        }
                        return ObserveOrdinaryStageWrite(tableId, () => Backend.GameData.Insert(tableId, param));
                    },
                    3,
                    true,
                    isCurrent,
                    singleInsert ? BackendRetryPolicy.SingleWrite : BackendRetryPolicy.Default
                );
                
                if (insertBro != null && insertBro.IsSuccess())
                {
                    if (singleInsert)
                    {
                        NotifyOrdinaryInsert(insertBro, isCurrent);
                        if (!isCurrent()) return false;
                    }
                    else OnInsertGameDataHandler?.Invoke(insertBro);
                    return true;
                }
                
                return false;
            }
        }

        /// <summary>
        /// 게임 데이터를 삽입합니다 (동기식). false는 서버 처리 여부 미확정일 수도 있습니다.
        /// </summary>
        public bool InsertGameData(string tableId, Param param)
        {
            if (tableId == "GameData") return false;
            if (!_isSaveEnabled)
            {
                Debug.LogWarning("[BackendManager] 저장이 비활성화되어 있어 데이터가 저장되지 않습니다.");
                return false;
            }
            
            if (!IsLogin || !_isLoaded)
            {
                Debug.LogError("[BackendManager] 로그인 또는 데이터 로드가 필요합니다");
                return false;
            }

            bool singleInsert = !IsStageDataTable(tableId);
            var session = singleInsert ? CaptureWriteSession() : null;
            if (singleInsert && session == null) return false;
            
            BackendReturnObject insertBro = ProcessBackendAPISync(
                $"{tableId} 데이터 삽입",
                () => Backend.GameData.Insert(tableId, param),
                3,
                true,
                session,
                singleInsert ? BackendRetryPolicy.SingleWrite : BackendRetryPolicy.Default
            );
            
            if (insertBro != null && insertBro.IsSuccess())
            {
                if (singleInsert)
                {
                    NotifyOrdinaryInsert(insertBro, session);
                    if (!session()) return false;
                }
                else OnInsertGameDataHandler?.Invoke(insertBro);
                return true;
            }
            
            return false;
        }

        /// <summary>
        /// 게임 데이터를 업데이트합니다 (동기식)
        /// GameData는 공통 비동기 큐에 접수하며, 대기 중이면 false다(미반영 확정의 뜻이 아님).
        /// 완료 확인이 필요하면 RequestGameDataSave를 사용한다. 다른 테이블은 기존 동기식이다.
        /// </summary>
        public bool UpdateGameData(string tableId, string inDate, Param param)
        {
            if (tableId == "GameData") return SaveLegacyGameData(param, inDate);
            if (!_isSaveEnabled)
            {
                Debug.LogWarning("[BackendManager] 저장이 비활성화되어 있어 데이터가 저장되지 않습니다.");
                return false;
            }
            
            if (!IsLogin || !_isLoaded)
            {
                Debug.LogError("[BackendManager] 로그인 또는 데이터 로드가 필요합니다");
                return false;
            }
            
            BackendReturnObject updateBro = ProcessBackendAPISync(
                $"{tableId} 데이터 업데이트",
                () => Backend.GameData.UpdateV2(tableId, inDate, Backend.UserInDate, param),
                3,
                true
            );
            
            return updateBro != null && updateBro.IsSuccess();
        }

        #endregion

        #region 로그 및 오류 처리

        /// <summary>
        /// 백엔드 오류를 분류하고 적절한 처리 방향을 결정합니다
        /// </summary>
        public BackendState HandleError(BackendReturnObject bro)
        {
            if (IsSessionExpiryBlocked) return BackendState.NotLogin;
            if (bro == null)
                return BackendState.Failure;
                
            if (bro.IsSuccess())
                return BackendState.Success;
            
            // 오류 유형 분석
            string errorCode = bro.GetErrorCode();
            string statusCode = bro.GetStatusCode();
            
            // GPGS2 인증 코드 관련 에러는 어떤 상태 코드여도 토큰 갱신 불가 → 즉시 실패
            string broMessage = bro.GetMessage() ?? "";
            if (broMessage.Contains("GPGS2"))
            {
                Debug.LogError($"[BackendManager] GPGS2 인증 코드 오류 (서버 설정 확인 필요): {broMessage}");
                return BackendState.Failure;
            }

            // 상태 코드별 처리
            switch (statusCode)
            {
                case "401": // 인증 오류
                    if (errorCode == "BadUnauthorizedException" || 
                        errorCode == "UnauthorizedSessionException")
                    {
                        // 토큰 갱신 시도
                        if (RefreshTheBackendToken(1))
                            return BackendState.Retry;
                        else
                            return BackendState.Failure;
                    }
                    break;
                    
                case "400": // 요청 오류 (일반적으로 재시도해도 동일 결과)
                    return BackendState.Failure;
                    
                case "403": // 권한 오류
                    if (bro.IsTooManyRequestError())
                    {
                        Debug.LogWarning("[BackendManager] 과도한 요청으로 잠시 차단됨. 5분 후 다시 시도해주세요.");
                        return BackendState.Failure;
                    }
                    break;
                    
                case "408": // 타임아웃
                case "500": // 서버 오류
                case "502": // 게이트웨이 오류
                case "503": // 서비스 일시 중지
                    return BackendState.Retry;
                    
                case "429": // 요청 제한 초과
                    Debug.LogWarning("[BackendManager] 요청 제한을 초과했습니다. 잠시 후 다시 시도해주세요.");
                    return BackendState.Retry;
            }
            
            // 뒤끝의 확장된 오류 확인 메서드 사용
            if (bro.IsClientRequestFailError())
            {
                Debug.Log("[BackendManager] 일시적인 네트워크 문제. 재시도합니다.");
                return BackendState.Retry;
            }
            else if (bro.IsServerError())
            {
                Debug.Log("[BackendManager] 서버 오류. 재시도합니다.");
                return BackendState.Retry;
            }
            else if (bro.IsMaintenanceError())
            {
                ShowPopup("서버 점검중", "현재 서버 점검중 입니다. 점검이 끝난 후 접속해 주세요.");
                ShowPopupExitButton();
                return BackendState.Maintainance;
            }
            else if (bro.IsBadAccessTokenError())
            {
                // GPGS2 serverAuthCode 관련 에러는 토큰 갱신 불가 - 즉시 실패 처리
                string msg = bro.GetMessage();
                if (msg != null && msg.Contains("GPGS2"))
                {
                    Debug.LogError($"[BackendManager] GPGS2 인증 코드 오류 (토큰 갱신 불가): {msg}");
                    return BackendState.Failure;
                }
                return IsLogin && RefreshTheBackendToken(3) ? BackendState.Retry : BackendState.Failure;
            }
            
            // 기타 오류
            Debug.LogError($"[BackendManager] 처리되지 않은 오류: {errorCode}, {bro.GetMessage()}");
            return BackendState.Failure;
        }
        
        /// <summary>
        /// 뒤끝 토큰 갱신을 시도합니다
        /// </summary>
        public bool RefreshTheBackendToken(int maxRetries)
        {
            RequireLiveBackendOwner();
            if (IsSessionExpiryBlocked) return false;
            if (maxRetries <= 0)
            {
                Debug.Log("[BackendManager] 토큰 갱신 실패");
                return false;
            }
            
            BackendReturnObject callback;
#if UNITY_EDITOR
            if (_editorRefreshToken != null) callback = _editorRefreshToken();
            else
#endif
                callback = Backend.BMember.RefreshTheBackendToken();

            if (IsSessionExpiryBlocked) return false;
            if (_isLogin && IsExpiredRefreshResponse(callback))
            {
                OnOtherDeviceLoginDetected();
                return false;
            }

            if (callback == null)
            {
                Debug.LogError("[BackendManager] 토큰 갱신 실패: 응답 없음");
                return false;
            }

            if (callback.IsSuccess())
            {
                Debug.Log("[BackendManager] 토큰 갱신 성공");
                return true;
            }
            else
            {
                if (callback.IsClientRequestFailError() || callback.IsServerError())
                {
                    return RefreshTheBackendToken(maxRetries - 1);
                }
                
                Debug.LogError($"[BackendManager] 토큰 갱신 실패: {callback.GetMessage()}");
                return false;
            }
        }
        
        /// <summary>
        /// 오류 로그를 서버에 업로드합니다 (동기)
        /// </summary>
        public bool ErrorLogUpload(BackendReturnObject errorBro)
        {
            if (!Backend.IsLogin || !_isLogin)
                return false;

            try
            {
                Param logParam = new Param();
                logParam.Add("ErrorLog", errorBro.ToString());
                
                // 오류 발생 시간 추가
                logParam.Add("Timestamp", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                
                // 디바이스 정보 추가
                logParam.Add("Device", SystemInfo.deviceModel);
                logParam.Add("OS", SystemInfo.operatingSystem);
                
                BackendReturnObject bro = ProcessBackendAPISync(
                    "오류 로그 업로드",
                    () => Backend.GameLog.InsertLogV2("ErrorLogs", logParam),
                    1,  // 한 번만 시도
                    false // 팝업 표시 안 함
                );
                
                return bro != null && bro.IsSuccess();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[BackendManager] 오류 로그 업로드 중 예외 발생: {ex.Message}");
                return false;
            }
        }
        
        /// <summary>
        /// 일반 로그를 서버에 업로드합니다 (동기)
        /// </summary>
        public bool LogUpload(string logName, string logDescription)
        {
            if (!Backend.IsLogin || !_isLogin)
                return false;

            try
            {
                Param logParam = new Param();
                logParam.Add(logName, logDescription);
                logParam.Add("Timestamp", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                
                BackendReturnObject bro = ProcessBackendAPISync(
                    "일반 로그 업로드",
                    () => Backend.GameLog.InsertLogV2("UserLogs", logParam),
                    1,  // 한 번만 시도
                    false // 팝업 표시 안 함
                );
                
                return bro != null && bro.IsSuccess();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[BackendManager] 로그 업로드 중 예외 발생: {ex.Message}");
                return false;
            }
        }
        
        /// <summary>
        /// 버그 리포트를 서버에 업로드합니다 (비동기)
        /// </summary>
        public void BugReportUploadAsync(string userId, string email, string logDescription, Action<BackendReturnObject> onSuccess = null, Action<BackendState> onFail = null)
        {
            if (!Backend.IsLogin || !_isLogin)
            {
                onFail?.Invoke(BackendState.NotLogin);
                return;
            }

            Param logParam = new Param();
            logParam.Add("Description", logDescription);
            logParam.Add("Email", email);
            logParam.Add("UserId", userId);
            logParam.Add("Timestamp", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            
            ProcessBackendAPI(
                "버그 리포트 업로드",
                (callback) => Backend.GameLog.InsertLogV2("BugReport", logParam, (bro) => callback?.Invoke(bro)),
                onSuccess,
                onFail,
                1,
                false
            );
        }
        
        /// <summary>
        /// 버그 리포트를 서버에 업로드합니다 (동기)
        /// </summary>
        public bool BugReportUpload(string userId, string email, string logDescription)
        {
            if (!Backend.IsLogin || !_isLogin)
            {
                Debug.LogError("[BackendManager] 로그인이 되어있지 않아 버그 리포트를 업로드할 수 없습니다.");
                return false;
            }

            Param logParam = new Param();
            logParam.Add("Description", logDescription);
            logParam.Add("Email", email);
            logParam.Add("UserId", userId);
            logParam.Add("Timestamp", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            
            BackendReturnObject bro = ProcessBackendAPISync(
                "버그 리포트 업로드",
                () => Backend.GameLog.InsertLogV2("BugReport", logParam),
                1,  // 한 번만 시도
                false // 팝업 표시 안 함
            );
            
            return bro != null && bro.IsSuccess();
        }

        #endregion

        #region 애플리케이션 생명주기

        private void OnApplicationPause(bool isPaused)
        {
            if (IsOfflineOwner) return;
            if (IsSessionExpiryBlocked) return;
            if (isPaused)
            {
                // 앱이 백그라운드로 전환될 때
                Debug.Log("[BackendManager] 앱 일시정지, 중요 데이터 저장 시도...");
                
                if (_isLogin && _isSaveEnabled)
                {
                    DebugLog.Log("11");
                    OnPauseHandler?.Invoke();
                }
            }
            else
            {
                // 앱이 포그라운드로 돌아올 때
                Debug.Log("[BackendManager] 앱 재시작");
                OnResumeHandler?.Invoke();
                // 토큰 유효성 검증
                CheckTokenValidity();
            }
        }
        
        private void OnApplicationQuit()
        {
            if (IsOfflineOwner) return;
            if (IsSessionExpiryBlocked) return;
            // 앱 종료 시
            if (_isLogin && _isSaveEnabled)
            {
                Debug.Log("[BackendManager] 앱 종료, 중요 데이터 저장 시도...");
                OnExitHandler?.Invoke();
            }
        }

        private void CheckTokenValidity()
        {
            if (IsOfflineOwner || !_isLogin || IsSessionExpiryBlocked || _destroyCleanupDone) return;
            _resumeTokenCheck ??= new ResumeTokenCheck(() => Time.realtimeSinceStartupAsDouble,
                ResumeSession, SendResumeRequest, OnOtherDeviceLoginDetected);
            bool adPlaying = AdManager.HasInstance && AdManager.IsAdPlaying;
            _resumeTokenCheck.Start(adPlaying);
            if (!adPlaying) ResumeServerClock();
        }

        #endregion

        /// <summary>
        /// 팝업을 표시합니다
        /// </summary>
        public void ShowPopup(Func<string> title, Func<string> description)
        {
            if (PopupManager.Instance != null) PopupManager.Instance.ShowPopup(title, description);
        }

        public void SetPopupButton1(Func<string> text, Action clicked)
        {
            if (PopupManager.Instance != null) PopupManager.Instance.SetPopupButton1(text, clicked);
        }

        public void SetPopupButton2(Func<string> text, Action clicked)
        {
            if (PopupManager.Instance != null) PopupManager.Instance.SetPopupButton2(text, clicked);
        }

        public void ShowPopup(string title, string description)
        {
            // 사용자 팝업 매니저 연동
            if (PopupManager.Instance != null)
                PopupManager.Instance.ShowPopup(title, description);
            else
                Debug.LogWarning($"[BackendManager] 팝업 표시: {title} - {description}");
        }

        public void ShowPopupExitButton()
        {
            // 사용자 팝업 매니저 연동
            if (PopupManager.Instance != null)
                PopupManager.Instance.SetPopupButton2("종료", ExitApp);
            else
                Debug.LogWarning("[BackendManager] 팝업 종료 버튼 표시");
        }

        public void SetPopupButton1(string buttonText, Action buttonClicked)
        {
            if (PopupManager.Instance != null)
                PopupManager.Instance.SetPopupButton1(buttonText, buttonClicked);
            else
                Debug.LogWarning($"[BackendManager] 버튼 설정: {buttonText}");
        }

        public void SetPopupButton2(string buttonText, Action buttonClicked)
        {
            if (PopupManager.Instance != null)
                PopupManager.Instance.SetPopupButton2(buttonText, buttonClicked);
            else
                Debug.LogWarning($"[BackendManager] 버튼 설정: {buttonText}");
        }
        
        /// <summary>
        /// 앱을 종료합니다
        /// </summary>
        private void ExitApp()
        {
            Application.Quit();
        }
    }
}


#endif
