#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using BackEnd;
using Muks.BackEnd;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomyOwnedDisposalRecord
    {
        public string Status = "NOT_REQUESTED";
        public GameDataSaveCoordinator.EditorMemorySnapshot Before, After;
        public JObject TerminalProfile;
        public Dictionary<string, int> TerminalRecipes;
        public int DestroyedAssetCount, RemainingAssetCount;
        public bool BackendReleased, LiveProfileDiscarded;
        public List<string> Errors = new List<string>();
    }
    // Construction is inert. Only CreateOwnedBackend/RestoreOwnedNewState enter production/Unity code.
    // Those methods are compiled in 05F, never called by its external tests or preparation UI.
    public sealed class QAEconomyProductionMemoryBundle : IDisposable
    {
        readonly QAEconomyProductionMemoryKernel kernel;
        readonly OwnedState state;
        readonly OwnedGame game;
        readonly OwnedStages stage;
        readonly OwnedTutorialStages tutorialStage;
        readonly QAEconomyProductionReferenceBinding binding;
        readonly Dictionary<EStage, StageInfo> stages = new Dictionary<EStage, StageInfo>();
        readonly List<StaffData> catalog = new List<StaffData>();
        readonly List<UnityEngine.Object> ownedObjects = new List<UnityEngine.Object>();
        readonly List<string> cleanupErrors = new List<string>();
        readonly QAEconomyOwnedDisposalRecord disposal = new QAEconomyOwnedDisposalRecord();
        FoodData food;
        bool created, restored, disposed, loggedIn;
        public QAEconomyProductionMemoryKernel Kernel => kernel;
        public object OwnerToken => kernel.OwnerToken;
        public bool IsCurrent => !disposed && kernel.IsCurrent;
        public BackendManager Backend { get; private set; }
        public IFirstTutorialState State => state;
        public IGameDataBackendTransport GameTransport => game;
        public IStageDataLoadTransport StageTransport => stage;
        public IFirstTutorialStageTransport TutorialStageTransport => tutorialStage;
        public Dictionary<string, int> Recipes => kernel.OwnedRecipes;
        public IReadOnlyList<string> CleanupErrors => cleanupErrors.ToArray();
        public QAEconomyOwnedDisposalRecord DisposalRecord => QAEconomyObservationMemory.Copy(disposal);
        public event Action<string, FirstTutorialExecution> StateObserved;
        public QAEconomyProductionMemoryBundle(QAEconomyProductionMemoryKernel source)
        {
            kernel = source ?? throw new ArgumentNullException(nameof(source));
            kernel.RequireOwner(kernel.OwnerToken);
            state = new OwnedState(this); game = new OwnedGame(this); stage = new OwnedStages(this); tutorialStage = new OwnedTutorialStages(this);
            binding = new QAEconomyProductionReferenceBinding(OwnerToken, state, game, stage, tutorialStage, () => IsCurrent);
            kernel.DescribeGameWrite = write =>
            {
                string kind = GameRequestKind(out var operation);
                return new QAEconomyProductionMemoryRequest { Kind = kind, Frame = RequestFrame(write.Payload, operation) };
            };
        }
        public bool ValidateReferences(object token, IFirstTutorialState s, IGameDataBackendTransport g, IStageDataLoadTransport st, IFirstTutorialStageTransport ts)
            => binding.Matches(token, s, g, st, ts)
            && state.OwnedBy(this) && game.OwnedBy(this) && stage.OwnedBy(this) && tutorialStage.OwnedBy(this);
        void Guard() { if (!IsCurrent) throw new InvalidOperationException("Ended/different owned memory bundle; no production fallback."); }

        public void CreateOwnedBackend()
        {
            Guard(); if (created || Backend != null) throw new InvalidOperationException("Production objects may be created once per run.");
            created = true;
            try
            {
                foreach (var asset in Resources.LoadAll<StaffData>("StaffData"))
                {
                    if (asset == null) throw new InvalidOperationException("Staff source asset missing.");
                    var copy = UnityEngine.Object.Instantiate(asset); copy.hideFlags = HideFlags.HideAndDontSave;
                    catalog.Add(copy); ownedObjects.Add(copy);
                }
                if (catalog.Count == 0 || catalog.Any(x => string.IsNullOrWhiteSpace(x.Id)) || catalog.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != catalog.Count
                    || catalog.Count(x => x.Id == "STAFF11") != 1) throw new InvalidOperationException("Exact current staff catalog is required.");
                food = CreateFood01(); ownedObjects.Add(food);
                var common = new StaffAccountSaveData(StaffAccountSaveConverter.CurrentVersion, new StaffAccountStaffRecord[0], 0, GachaEconomySaveData.Empty);
                if (!StaffAccountSaveConverter.TrySerialize(common, out string commonJson, out string error)) throw new InvalidOperationException(error);
                kernel.InitializeCommonStaff(OwnerToken, commonJson);
                foreach (EStage id in new[] { EStage.Stage1, EStage.Stage2, EStage.Stage3 })
                {
                    // This constructor creates owned data only; never read UserInfo's Stage array.
                    var value = new StageInfo(() => Backend == null ? null : Backend.StaffRuntime, new NoUpgradeWallet(this));
                    stages.Add(id, value); kernel.InitializeStage(OwnerToken, id.ToString(), Parse(value.SaveData().GetParam().GetJson()));
                }
                var wallet = new StaffPurchaseDiamondWallet(() => 0, _ => { throw new InvalidOperationException("Purchases are outside this observation."); },
                    () => { throw new InvalidOperationException("Purchase notification is outside this observation."); });
                Backend = BackendManager.CreateEditorOfflineOwner(game, stage, wallet,
                    _ => { throw new InvalidOperationException("Gacha is not part of Skip observation."); },
                    _ => { throw new InvalidOperationException("Gacha effects are not part of Skip observation."); });
                Backend.SetEditorOfflineUtcClock(() => DateTime.UtcNow);
                if (!ValidateReferences(OwnerToken, state, game, stage, tutorialStage)) throw new InvalidOperationException("Mixed adapters rejected before bind.");
                Backend.BindEditorFirstTutorialMemory(OwnerToken, state, tutorialStage, game, stage, () => IsCurrent, kernel.Scope);
            }
            catch (Exception primary)
            {
                Dispose();
                if (cleanupErrors.Count != 0) primary.Data["OwnedCleanupErrors"] = cleanupErrors.ToArray();
                throw;
            }
        }
        public void RestoreOwnedNewState()
        {
            Guard(); if (!created || Backend == null || restored) throw new InvalidOperationException("Fresh constructed owner required.");
            if (!Backend.OwnsEditorFirstTutorialMemory(OwnerToken, state, tutorialStage, game, stage)) throw new InvalidOperationException("Owned binding changed.");
            var auth = Backend.BeginGameDataAuthentication(GameDataAuthenticationKind.Guest);
            loggedIn = true;
            if (!Backend.CompleteGameDataAuthentication(auth, Response("200", ""))) throw new InvalidOperationException("Memory authentication was rejected.");
            bool accepted = false;
            Backend.GetAndRestoreGameDataAsync((query, result) => { Guard(); accepted = result.Status == GameDataRestoreStatus.Ready; });
            if (!accepted || Backend.StaffRuntime.Mode != StaffAccountRuntimeMode.Common) throw new InvalidOperationException("Owned new state restore did not complete.");
            Backend.PrepareEditorFirstTutorialMemoryCoordinator(OwnerToken);
            Backend.LoadEditorFirstTutorialStages(OwnerToken);
            var collection = Backend.StageMigrationCollection;
            if (collection == null || collection.Applications.Count != 3 || collection.Applications.Any(x => x.Status != StaffStageApplicationStatus.Succeeded))
                throw new InvalidOperationException("Owned Stage application did not complete.");
            restored = true;
        }
        public bool InventoryReserved() { Guard(); return false; } // This sealed observation exposes no reservation/other economy entry.
        public FoodData FindFood(string id) { Guard(); return id == "FOOD01" && food != null ? food : null; }
        public void RecipeChanged() { Guard(); kernel.NotifyRecipeChanged(OwnerToken); }
        public bool ReplyNext(bool success = true) => kernel.ReplyNext(success);
        public void Invalidate(string reason) { kernel.Invalidate(reason); loggedIn = false; }
        public QAEconomySkipObservationFrame CaptureFrame(string point, bool tutorialStarted, FirstTutorialExecution operation)
        {
            Guard(); if (Backend == null || !stages.TryGetValue(EStage.Stage1, out var first)) throw new InvalidOperationException("Owned production state not constructed.");
            var p = kernel.SnapshotProfile(); var saved = first.SaveData();
            var ownedStaff = Backend.StaffRuntime.Snapshot;
            var staffs = ownedStaff == null ? null : ownedStaff.Staff.Select(x =>
            {
                var placements = saved.EquipStaffDataDic.SelectMany(f => f.Value.Where(v => v.Value == x.Id).Select(v => new { Floor = f.Key, Role = v.Key })).ToArray();
                return new QAEconomySkipObservedStaff { Id = x.Id, Level = x.Level, Floor = placements.Length == 1 ? placements[0].Floor : "Unplaced", Role = placements.Length == 1 ? placements[0].Role : "Unplaced" };
            }).ToList();
            return new QAEconomySkipObservationFrame { CapturedUtc = DateTime.UtcNow.ToString("o"), Point = point,
                // Direct-call target is Stage1 data, not a claim that the original Stage1 scene is loaded.
                ScenePath = "Assets/Scenes/Stage1.unity", Gold = (long)p["Money"], TotalAddMoney = (long)p["TotalAddMoney"], DailyAddMoney = (long)p["DailyAddMoney"], WeeklyAddMoney = (long)p["WeeklyAddMoney"],
                Score = saved.Score, Tip = saved.Tip, SatisfactionRaw = saved.Satisfaction.ToString("R", CultureInfo.InvariantCulture), FeverGaugeRaw = saved.FeverGauge.ToString("R", CultureInfo.InvariantCulture),
                UnlockFloor = saved.UnlockFloor.ToString(), IsFirstTutorialClear = (bool)p["IsFirstTutorialClear"], FirstTutorialStartRewardGranted = (bool?)p["FirstTutorialStartRewardGranted"],
                IsTutorialStart = tutorialStarted, OperationCurrent = operation == null ? (bool?)null : operation.IsCurrent,
                OwnedFurnitureIds = saved.GiveFurnitureList.ToList(), OwnedKitchenIds = saved.GiveKitchenUtensilList.ToList(),
                EquippedFurnitureIds = saved.EquipFurnitureList.SelectMany(x => x).Where(x => !string.IsNullOrEmpty(x)).ToList(),
                EquippedKitchenIds = saved.EquipKitchenUtensilList.SelectMany(x => x).Where(x => !string.IsNullOrEmpty(x)).ToList(),
                Recipes = kernel.SnapshotRecipes().Select(x => new QAEconomySkipObservedLevel { Id = x.Key, Level = x.Value }).ToList(), Staff = staffs };
        }
        public QAEconomySkipObservationFrame FrameFromRequest(QAEconomyProductionMemoryRequest request, string point)
        {
            if (request == null || request.RunId != kernel.RunId || request.ProfileId != kernel.ProfileId || request.Frame == null) throw new InvalidOperationException("A captured owned request frame is required.");
            var frame = QAEconomyObservationMemory.Copy(request.Frame); frame.Point = point; return frame;
        }
        QAEconomySkipObservationFrame RequestFrame(JObject payload, FirstTutorialExecution operation)
        {
            var frame = CaptureFrame("MEMORY_SAVE_REQUEST", operation != null && operation.HasStartedPresentation || Backend.CurrentFirstTutorial?.HasStartedPresentation == true, operation);
            if (payload["Money"] != null) frame.Gold = (long)payload["Money"];
            if (payload["TotalAddMoney"] != null) frame.TotalAddMoney = (long)payload["TotalAddMoney"];
            if (payload["DailyAddMoney"] != null) frame.DailyAddMoney = (long)payload["DailyAddMoney"];
            if (payload["WeeklyAddMoney"] != null) frame.WeeklyAddMoney = (long)payload["WeeklyAddMoney"];
            if (payload["IsFirstTutorialClear"] != null) frame.IsFirstTutorialClear = (bool)payload["IsFirstTutorialClear"];
            if (payload["FirstTutorialStartRewardGranted"] != null) frame.FirstTutorialStartRewardGranted = (bool)payload["FirstTutorialStartRewardGranted"];
            return frame;
        }
        string GameRequestKind(out FirstTutorialExecution operation)
        {
            operation = null; var identity = Backend.CurrentGameDataSaveCoordinator?.CurrentIdentity;
            if (identity != null && Backend.FirstTutorialCompletion?.Identity.Matches(identity) == true) { operation = Backend.FirstTutorialCompletion; return "Completion"; }
            if (identity != null && Backend.CurrentFirstTutorial?.Identity.Matches(identity) == true) { operation = Backend.CurrentFirstTutorial; return "Preparation"; }
            return "Autosave";
        }
        public void Dispose()
        {
            if (disposed) return;
            try { Invalidate("Owned production memory disposed"); }
            catch (Exception e) { cleanupErrors.Add("Close request: " + e.Message); }
            disposal.Before = disposal.Before ?? kernel.Scope.BeforeClose ?? kernel.Scope.Snapshot();
            disposal.TerminalProfile = disposal.TerminalProfile ?? kernel.TerminalProfile;
            disposal.TerminalRecipes = disposal.TerminalRecipes ?? kernel.TerminalRecipes;
            StateObserved = null;
            var pending = kernel.Scope.Snapshot();
            if (pending.EntryDepth != 0 || pending.CallbackDepth != 0)
            {
                // The runner calls Dispose again after its actual entry/MoveNext/response returns.
                // Neither the Backend nor its assets may be destroyed beneath that live stack.
                disposal.After = pending; disposal.Status = "DEFERRED";
                disposal.Errors = cleanupErrors.ToList();
                return;
            }
            disposed = true;
            try
            {
                GameDataSaveCoordinator.EditorMemorySnapshot snapshot;
                bool ended = Backend != null && kernel.Scope.CurrentCoordinator != null
                    ? Backend.EndEditorFirstTutorialMemory(OwnerToken, out snapshot)
                    : kernel.Scope.TryDispose(OwnerToken, null, out snapshot);
                disposal.After = snapshot;
                if (!ended) throw new InvalidOperationException("Owned memory termination was deferred or rejected: " + snapshot?.Error);
                kernel.DiscardProfileAfterScopeClosed();
                disposal.LiveProfileDiscarded = kernel.IsDiscarded;
            }
            catch (Exception e) { cleanupErrors.Add("Owned memory lifetime: " + e.Message); }
            try { if (Backend != null) Backend.DestroyEditorOfflineOwner(); } catch (Exception e) { cleanupErrors.Add("Backend: " + e.Message); }
            disposal.BackendReleased = Backend == null || !Backend;
            Backend = null;
            foreach (var obj in ownedObjects.AsEnumerable().Reverse())
                try { if (obj != null) { UnityEngine.Object.DestroyImmediate(obj); disposal.DestroyedAssetCount++; } } catch (Exception e) { cleanupErrors.Add("Owned asset clone: " + e.Message); }
            disposal.RemainingAssetCount = ownedObjects.Count(obj => obj != null);
            disposal.After = kernel.Scope.Snapshot();
            disposal.Errors = cleanupErrors.ToList();
            disposal.Status = cleanupErrors.Count == 0 && kernel.Scope.IsDisposed && kernel.IsDiscarded
                && disposal.RemainingAssetCount == 0 && disposal.BackendReleased ? "DISPOSED" : "INCOMPLETE";
            if (disposal.Status != "DISPOSED" && cleanupErrors.Count == 0)
            { cleanupErrors.Add("Owned memory/object termination is incomplete."); disposal.Errors = cleanupErrors.ToList(); }
            ownedObjects.Clear(); StateObserved = null;
        }

        abstract class OwnedPart
        {
            protected readonly QAEconomyProductionMemoryBundle b;
            readonly object token;
            protected OwnedPart(QAEconomyProductionMemoryBundle bundle) { b = bundle; token = bundle.OwnerToken; }
            public bool OwnedBy(QAEconomyProductionMemoryBundle bundle) => ReferenceEquals(b, bundle) && ReferenceEquals(token, bundle.OwnerToken);
            protected void Guard() { b.Guard(); b.kernel.RequireOwner(token); }
        }
        sealed class OwnedState : OwnedPart, IFirstTutorialState, IQuestStaffTutorialState
        {
            public OwnedState(QAEconomyProductionMemoryBundle b) : base(b) { }
            public StageInfo Stage1 { get { Guard(); return b.stages.TryGetValue(EStage.Stage1, out var s) ? s : null; } }
            public FirstTutorialMemory Read()
            { Guard(); var p = b.kernel.SnapshotProfile(); return new FirstTutorialMemory((bool)p["IsFirstTutorialClear"], (bool?)p["FirstTutorialStartRewardGranted"], (long)p["Money"], (long)p["TotalAddMoney"], (long)p["DailyAddMoney"], (long)p["WeeklyAddMoney"]); }
            public bool TryCommit(FirstTutorialExecution op, out string error)
            {
                error = "Different or stale production tutorial operation.";
                if (!b.IsCurrent || op == null || b.Backend == null || !op.IsCurrent || op.Identity.Target.AccountInDate != b.kernel.AccountId || op.Identity.Target.RowInDate != b.kernel.GameRowId) return false;
                bool completion = ReferenceEquals(op, b.Backend.FirstTutorialCompletion);
                if (!completion && !ReferenceEquals(op, b.Backend.CurrentFirstTutorial)) return false;
                var old = op.Before;
                var before = new JObject { ["Money"] = old.Money, ["TotalAddMoney"] = old.Total, ["DailyAddMoney"] = old.Daily, ["WeeklyAddMoney"] = old.Weekly,
                    ["IsFirstTutorialClear"] = old.Clear, ["FirstTutorialStartRewardGranted"] = old.RewardGranted.HasValue ? (JToken)new JValue(old.RewardGranted.Value) : JValue.CreateNull() };
                return b.kernel.CommitSuppliedTutorial(b.OwnerToken, before, op.Gold, completion, out error);
            }
            public void NotifyReward(bool staffAdded, long gold) { Guard(); b.StateObserved?.Invoke("PreparationOrCompletionCoreCommitted", b.Backend.FirstTutorialCompletion ?? b.Backend.CurrentFirstTutorial); }
            QuestStaffTutorialMemory IQuestStaffTutorialState.Read() { Guard(); return new QuestStaffTutorialMemory(null, null, EStage.Stage1, Read().Clear, false, false, false, false, 0); }
            bool IQuestStaffTutorialState.TryCommit(QuestStaffTutorialMemory expected, int mask, out string error) { error = "Quest staff grant is outside Skip observation."; return false; }
            void IQuestStaffTutorialState.NotifyStaffAdded() => throw new InvalidOperationException("Quest notification is outside Skip observation.");
        }
        sealed class OwnedGame : OwnedPart, IGameDataBackendTransport
        {
            public OwnedGame(QAEconomyProductionMemoryBundle b) : base(b) { }
            public bool LoggedIn => b.IsCurrent && b.loggedIn;
            public bool NativeLoggedIn => LoggedIn;
            public string AccountInDate => b.kernel.AccountId;
            public bool GameplaySaveAllowed => false;
            public IReadOnlyList<StaffData> ReadCatalog() { Guard(); return b.catalog.AsReadOnly(); }
            public void Get(string account, Action<BackendReturnObject> callback)
            { Guard(); var row = b.kernel.ReadRow(b.OwnerToken, "GameData", account, b.kernel.GameRowId); Guard(); callback(Rows(row, account, b.kernel.GameRowId)); }
            public bool Restore(BackendReturnObject response)
            { Guard(); return response != null && response.IsSuccess() && response.GetReturnValue() == Rows(b.kernel.ReadRow(b.OwnerToken, "GameData", AccountInDate, b.kernel.GameRowId), AccountInDate, b.kernel.GameRowId).GetReturnValue(); }
            public Param InitialValues() => throw new InvalidOperationException("This explicit new memory row is already supplied; no fallback initial insertion.");
            public void Insert(Param values, Action<BackendReturnObject> callback) => throw new InvalidOperationException("Unexpected GameData insert is blocked.");
            public Param LatestValues() { Guard(); return ParamFrom(b.kernel.LatestValues(b.OwnerToken)); }
            public void Update(GameDataSaveTarget target, Param values, Action<BackendReturnObject> callback)
            {
                Guard(); if (target == null) throw new ArgumentNullException(nameof(target));
                string kind = b.GameRequestKind(out var op); var payload = Parse(values.GetJson());
                b.kernel.Queue(b.OwnerToken, kind, "GameData", target.AccountInDate, target.RowInDate, payload,
                    success => { Guard(); callback(Response(success ? "204" : "500", "")); }, b.RequestFrame(payload, op));
            }
        }
        sealed class OwnedStages : OwnedPart, IStageDataLoadTransport
        {
            public OwnedStages(QAEconomyProductionMemoryBundle b) : base(b) { }
            public BackendReturnObject Get(EStage stage, string account, Func<bool> current)
            { Guard(); if (current == null || !current()) throw new InvalidOperationException("Stale Stage read."); return Rows(b.kernel.ReadRow(b.OwnerToken, stage + "Data", account, b.kernel.StageRowId(stage.ToString())), account, b.kernel.StageRowId(stage.ToString())); }
            public void Get(EStage stage, string account, Func<bool> current, Action<BackendReturnObject> callback)
            { var response = Get(stage, account, current); Guard(); if (!current()) throw new InvalidOperationException("Stage owner changed before callback."); callback(response); }
            public bool Apply(EStage stage, BackendReturnObject response, Func<bool> current, bool asynchronous)
            {
                Guard(); if (current == null || !current() || response == null || !response.IsSuccess() || !b.stages.ContainsKey(stage)) return false;
                // Initial rows are captured from these exact newly constructed empty Stage objects. No UserInfo/LoadData call.
                string expected = Rows(b.kernel.ReadRow(b.OwnerToken, stage + "Data", b.kernel.AccountId, b.kernel.StageRowId(stage.ToString())), b.kernel.AccountId, b.kernel.StageRowId(stage.ToString())).GetReturnValue();
                return response.GetReturnValue() == expected && current();
            }
            public StaffStageRuntimeSnapshot ReadStaff(EStage stage) { Guard(); return b.stages[stage].CaptureStaffRuntimeSnapshot(); }
        }
        sealed class OwnedTutorialStages : OwnedPart, IFirstTutorialStageTransport
        {
            public OwnedTutorialStages(QAEconomyProductionMemoryBundle b) : base(b) { }
            public void InsertInitial(EStage stage, Param values, Action<BackendReturnObject> response) => throw new InvalidOperationException("Owned initial Stage rows are explicit; unexpected insert is blocked.");
            public void UpdatePlacement(GameDataSaveTarget target, Param values, Action<BackendReturnObject> response)
            {
                Guard(); if (target == null) throw new ArgumentNullException(nameof(target));
                b.kernel.Queue(b.OwnerToken, "PreparationPlacement", "Stage1Data", target.AccountInDate, target.RowInDate, Parse(values.GetJson()),
                    success => { Guard(); response(Response(success ? "204" : "500", "")); });
            }
        }
        sealed class NoUpgradeWallet : IStaffUpgradeWallet
        {
            readonly QAEconomyProductionMemoryBundle b;
            public NoUpgradeWallet(QAEconomyProductionMemoryBundle b) { this.b = b; }
            public int Score => 0; public long Gold => (long)b.kernel.SnapshotProfile()["Money"]; public int Diamonds => 0;
            public bool TryApplyCost(UpgradeMoneyData cost, long gold, int dia) => false;
            public void NotifyCost(UpgradeMoneyData cost) => throw new InvalidOperationException("Staff upgrades are outside observation.");
        }
        static FoodData CreateFood01()
        {
            var csv = Resources.Load<TextAsset>("FoodData/FoodDataList"); if (csv == null) throw new InvalidOperationException("Source FOOD01 CSV missing.");
            var entries = csv.text.Split('\n').Skip(1).Where(x => x.Split(',')[0].Replace(" ", "") == "FOOD01").ToArray();
            if (entries.Length != 1) throw new InvalidOperationException("Source FOOD01 must be unique.");
            var row = entries[0].Split(','); if (row.Length < 13) throw new InvalidOperationException("Source FOOD01 row incomplete.");
            var scalars = QAEconomyProductionFoodScalars.Parse(row);
            var sprite = Resources.LoadAll<Sprite>("FoodData/Sprites").Single(x => x.name.ToUpperInvariant().Split('_')[0] == "FOOD01");
            var thumbnail = Resources.LoadAll<Sprite>("FoodData/ThumbnailSprites").Single(x => x.name.ToUpperInvariant().Split('_')[0] == "FOOD01");
            var result = new FoodData(sprite, thumbnail, row[1], "FOOD01", row[3], Utility.GetFoodType(row[2].Replace(" ", "")), MoneyType.Gold,
                scalars.BuyScore, scalars.BuyPrice, row[4].Replace(" ", "") == "o", row[7].Replace(" ", ""),
                scalars.SellPrice, scalars.CookSpeed, null);
            result.hideFlags = HideFlags.HideAndDontSave; return result;
        }
        static JObject Parse(string json) { using (var r = new JsonTextReader(new System.IO.StringReader(json)) { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal }) return JObject.Load(r); }
        static Param ParamFrom(JObject values) => QAEconomySdkValues.ToParam(values);
        static BackendReturnObject Rows(JObject values, string account, string row)
            => QAEconomySdkValues.MemoryRows(values, account, row);
        static BackendReturnObject Response(string code, string raw)
        {
            var response = new BackendReturnObject();
            foreach (var pair in new Dictionary<string, string> { ["StatusCode"] = code, ["ReturnValue"] = raw, ["ErrorCode"] = "", ["Message"] = "05F owned memory response" })
            {
                var property = typeof(BackendReturnObject).GetProperty(pair.Key, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (property == null) throw new InvalidOperationException("Installed SDK response boundary unavailable.");
                property.SetValue(response, Convert.ChangeType(pair.Value, property.PropertyType, CultureInfo.InvariantCulture));
            }
            return response;
        }
    }
}
#endif
