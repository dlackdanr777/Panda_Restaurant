#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using Muks.BackEnd;

namespace PandaRestaurant.Editor.QAMachine
{
    // Source-compatible scalar parsing only; not a recipe grant or economy simulation.
    public sealed class QAEconomyProductionFoodScalars
    {
        public int BuyScore, BuyPrice, SellPrice;
        public float CookSpeed;
        public static QAEconomyProductionFoodScalars Parse(string[] row)
        {
            if (row == null || row.Length < 13) throw new ArgumentException("Complete source food row required.");
            var result = new QAEconomyProductionFoodScalars();
            if (!int.TryParse(row[8].Replace(" ", ""), out result.BuyScore)) result.BuyScore = 0;
            if (!int.TryParse(row[10].Replace(" ", ""), out result.BuyPrice)) result.BuyPrice = 0;
            if (!int.TryParse(row[11].Replace(" ", ""), out result.SellPrice)) result.SellPrice = 0;
            if (!float.TryParse(row[12].Replace(" ", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out result.CookSpeed)) result.CookSpeed = 1f;
            return result;
        }
    }

    // Shared by the concrete bundle and external checks. Reference identity is the authority;
    // matching run labels or structurally equal adapters never grants ownership.
    public sealed class QAEconomyProductionReferenceBinding
    {
        readonly object owner, state, game, stage, tutorialStage;
        readonly Func<bool> current;
        public QAEconomyProductionReferenceBinding(object owner, object state, object game, object stage, object tutorialStage, Func<bool> current)
        {
            if (owner == null || state == null || game == null || stage == null || tutorialStage == null || current == null)
                throw new ArgumentException("All five explicit references and current-owner check are required.");
            this.owner = owner; this.state = state; this.game = game; this.stage = stage; this.tutorialStage = tutorialStage; this.current = current;
        }
        public bool Matches(object owner, object state, object game, object stage, object tutorialStage)
            => current() && ReferenceEquals(this.owner, owner) && ReferenceEquals(this.state, state)
            && ReferenceEquals(this.game, game) && ReferenceEquals(this.stage, stage) && ReferenceEquals(this.tutorialStage, tutorialStage);
    }

    [Serializable] public sealed class QAEconomyProductionMemoryRequest
    {
        public string RequestId, RunId, ProfileId, Kind, Table, Account, Row, Status = "Pending", Error, LateRejectionReason;
        public long Sequence;
        public JObject Payload;
        public QAEconomySkipObservationFrame Frame;
        public QAEconomySaveContentInput Content;
        public bool CallbackRunning, CallbackCompleted;
        public int LateRejected;
    }

    // Pure per-run storage and wallet arithmetic; no production object, SDK, file or Unity access.
    public sealed class QAEconomyProductionMemoryKernel
    {
        readonly object token = new object();
        readonly Dictionary<string, QAEconomyProductionMemoryRequest> observedWrites = new Dictionary<string, QAEconomyProductionMemoryRequest>();
        readonly Dictionary<string, int> recipes = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly QAEconomyObservationMemorySession observationOwner;
        JObject profile;
        bool active = true, commonInstalled, discarded;
        JObject terminalProfile;
        Dictionary<string, int> terminalRecipes;
        QAEconomySkipObservationFrame suppliedFrame;
        public GameDataSaveCoordinator.EditorMemoryScope Scope { get; }
        public Func<GameDataSaveCoordinator.EditorMemoryWrite, QAEconomyProductionMemoryRequest> DescribeGameWrite;
        public Func<QAEconomyProductionMemoryRequest, QAEconomySaveContentInput> DescribeExpectedContent;
        public bool IsDiscarded => discarded;
        public JObject TerminalProfile => terminalProfile == null ? null : (JObject)terminalProfile.DeepClone();
        public Dictionary<string, int> TerminalRecipes => terminalRecipes == null ? null : new Dictionary<string, int>(terminalRecipes, StringComparer.Ordinal);
        public object OwnerToken => token;
        public string RunId { get; }
        public string ProfileId { get; }
        public string AccountId { get; } = "qa-memory-account-" + Guid.NewGuid().ToString("N");
        public string GameRowId { get; } = "qa-memory-game-" + Guid.NewGuid().ToString("N");
        readonly string stageRowPrefix = "qa-memory-stage-" + Guid.NewGuid().ToString("N");
        public string SourceFingerprint { get; }
        public bool IsCurrent => active && Scope.IsOpen && (observationOwner == null || observationOwner.IsCurrent);
        public string StopReason { get; private set; }
        public int RecipeNotifications { get; private set; }
        public event Action<QAEconomyProductionMemoryRequest> RequestQueued;
        public event Action<QAEconomyProductionMemoryRequest> ResponseDelivered;
        // Exposed only inside this Editor assembly to the concrete owned bridge; callers get copies via SnapshotRecipes.
        internal Dictionary<string, int> OwnedRecipes => recipes;
        public QAEconomyProductionMemoryKernel(QAEconomyObservationMemoryContract contract, QAEconomyObservationMemorySession observationSession = null)
        {
            if (contract == null || !contract.CanCreate || contract.Issues == null || contract.Issues.Count != 0
                || contract.ContentHash != QAEconomyObservationMemory.ContractHash(contract)) throw new ArgumentException("An unchanged source new-save contract is required.");
            var s = contract.NewSaveState;
            if (s == null || s.Gold != 0 || s.TotalAddMoney != 0 || s.DailyAddMoney != 0 || s.WeeklyAddMoney != 0
                || s.IsFirstTutorialClear != false || s.FirstTutorialStartRewardGranted != false || s.Recipes == null || s.Recipes.Count != 0
                || s.Staff == null || s.Staff.Count != 0) throw new ArgumentException("Only the unprepared source new-save state is supported.");
            SourceFingerprint = contract.SourceFingerprint;
            observationOwner = observationSession;
            if (observationOwner != null && (!observationOwner.IsCurrent || observationOwner.SourceFingerprint != SourceFingerprint))
                throw new ArgumentException("The exact current observation owner/source is required.");
            RunId = observationOwner?.RunId ?? "05f-run-" + Guid.NewGuid().ToString("N");
            ProfileId = observationOwner?.ProfileId ?? "05f-profile-" + Guid.NewGuid().ToString("N");
            profile = new JObject { ["Money"] = 0L, ["TotalAddMoney"] = 0L, ["DailyAddMoney"] = 0L, ["WeeklyAddMoney"] = 0L,
                ["IsFirstTutorialClear"] = false, ["FirstTutorialStartRewardGranted"] = false, ["Dia"] = 0, ["Score"] = 0,
                ["GiveRecipeList"] = new JArray() };
            Scope = GameDataSaveCoordinator.EditorMemoryScope.Create(token, AccountId, GameRowId);
            Scope.InitializeRow(token, "GameData", GameRowId, profile);
            Scope.RequestQueued += OnScopeQueued;
            Scope.ResponseDelivered += OnScopeResponse;
        }
        public bool Owns(object owner) => IsCurrent && ReferenceEquals(token, owner);
        public string StageRowId(string stage)
        { if (stage != "Stage1" && stage != "Stage2" && stage != "Stage3") throw new ArgumentException("Only the three owned Stage rows exist."); return stageRowPrefix + "-" + stage; }
        public void RequireOwner(object owner)
        { if (!Owns(owner)) throw new InvalidOperationException("Different or ended memory owner; no fallback."); }
        public JObject SnapshotProfile()
        { if (discarded) throw new InvalidOperationException("DISCARDED: live profile is unavailable; use the immutable terminal evidence copy."); return (JObject)profile.DeepClone(); }
        public Dictionary<string, int> SnapshotRecipes()
        { if (discarded) throw new InvalidOperationException("DISCARDED: live recipes are unavailable; use the immutable terminal evidence copy."); return new Dictionary<string, int>(recipes, StringComparer.Ordinal); }
        public void InitializeCommonStaff(object owner, string serialized)
        {
            RequireOwner(owner);
            if (commonInstalled || Scope.Writes().Count != 0 || string.IsNullOrWhiteSpace(serialized)) throw new InvalidOperationException("Fresh explicit common staff seed required.");
            profile["StaffAccount"] = serialized;
            Scope.ReplaceInitialRow(token, "GameData", GameRowId, profile);
            commonInstalled = true;
        }
        public void InitializeStage(object owner, string stage, JObject values)
        {
            RequireOwner(owner); StageRowId(stage);
            if (values == null || Scope.Writes().Count != 0) throw new InvalidOperationException("Fresh isolated Stage snapshot required.");
            Scope.InitializeRow(token, stage + "Data", StageRowId(stage), values);
        }
        public JObject ReadRow(object owner, string table, string account, string row)
        { RequireTarget(owner, table, account, row); return Scope.ReadRow(owner, table, account, row); }
        void RequireTarget(object owner, string table, string account, string row)
        {
            RequireOwner(owner);
            string expected = table == "GameData" ? GameRowId : table == "Stage1Data" ? StageRowId("Stage1")
                : table == "Stage2Data" ? StageRowId("Stage2") : table == "Stage3Data" ? StageRowId("Stage3") : null;
            if (account != AccountId || row != expected || expected == null)
                throw new InvalidOperationException("Save target does not belong to this run.");
        }
        public string Queue(object owner, string kind, string table, string account, string row, JObject payload, Action<bool> callback, QAEconomySkipObservationFrame frame = null)
        {
            RequireTarget(owner, table, account, row);
            if (payload == null || callback == null || string.IsNullOrWhiteSpace(kind)) throw new ArgumentException("Explicit snapshot/callback required.");
            var previous = suppliedFrame; suppliedFrame = frame;
            try { return Scope.Queue(owner, kind, table, account, row, payload, callback); }
            finally { suppliedFrame = previous; }
        }
        public List<QAEconomyProductionMemoryRequest> Requests() => Scope.Writes().Select(FromScope).ToList();
        public bool ReplyNext(bool success = true)
        { var next = Scope.Writes().FirstOrDefault(x => x.Status == "Pending"); return next != null && Reply(next.RequestId, success); }
        public bool Reply(string requestId, bool success)
        {
            if (!IsCurrent && Scope.IsOpen) Invalidate(EndedReason());
            return Scope.Reply(token, requestId, success);
        }
        void OnScopeQueued(GameDataSaveCoordinator.EditorMemoryWrite write)
        {
            var metadata = write.Kind == "GameData" ? DescribeGameWrite?.Invoke(write) : null;
            if (metadata == null) metadata = new QAEconomyProductionMemoryRequest { Kind = write.Kind, Frame = QAEconomyObservationMemory.Copy(suppliedFrame) };
            observedWrites.Add(write.RequestId, metadata);
            // Freeze independent expected phase and the exact accepted SDK payload now.
            // Returned request records are detached copies, so subscribers cannot replace these values.
            var observed = FromScope(write);
            metadata.Content = QAEconomyObservationMemory.Copy(DescribeExpectedContent?.Invoke(observed))
                ?? new QAEconomySaveContentInput { CaptureError = "Independent request expectation was not supplied." };
            metadata.Content.RequestId = write.RequestId; metadata.Content.Sequence = write.Sequence;
            metadata.Content.Kind = metadata.Kind; metadata.Content.Table = write.Table;
            metadata.Content.PayloadJson = write.Payload?.ToString(Newtonsoft.Json.Formatting.None);
            metadata.Content.ResponseStatus = write.Status;
            RequestQueued?.Invoke(FromScope(write));
        }
        void OnScopeResponse(GameDataSaveCoordinator.EditorMemoryWrite write)
        {
            if (observedWrites.TryGetValue(write.RequestId, out var metadata) && metadata.Content != null)
            {
                metadata.Content.ResponseStatus = write.Status;
                if (write.Status == "Success")
                {
                    try
                    {
                        // Scope applies this request before raising this event. Capture before listeners
                        // or the production callback can enqueue/reply to another write or close the scope.
                        var committed = Scope.ReadRow(token, write.Table, write.Account, write.Row);
                        metadata.Content.CommittedRowJson = committed.ToString(Newtonsoft.Json.Formatting.None);
                        metadata.Content.ReadbackJson = QAEconomySdkValues.ReadMemoryRow(committed, write.Account, write.Row)
                            .ToString(Newtonsoft.Json.Formatting.None);
                    }
                    catch (Exception e)
                    {
                        metadata.Content.CaptureError = (metadata.Content.CaptureError == null ? "" : metadata.Content.CaptureError + "; ")
                            + e.GetType().Name + ": " + e.Message;
                    }
                }
            }
            ResponseDelivered?.Invoke(FromScope(write));
        }
        QAEconomyProductionMemoryRequest FromScope(GameDataSaveCoordinator.EditorMemoryWrite write)
        {
            observedWrites.TryGetValue(write.RequestId, out var metadata);
            return new QAEconomyProductionMemoryRequest { RequestId=write.RequestId, RunId=RunId, ProfileId=ProfileId,
                Kind=metadata?.Kind ?? write.Kind, Table=write.Table, Account=write.Account, Row=write.Row,
                Status=write.Status, Error=write.Error, LateRejectionReason=write.LateRejectionReason, Sequence=write.Sequence,
                Payload=write.Payload == null ? null : (JObject)write.Payload.DeepClone(), Frame=QAEconomyObservationMemory.Copy(metadata?.Frame),
                Content=QAEconomyObservationMemory.Copy(metadata?.Content),
                CallbackRunning=write.CallbackRunning, CallbackCompleted=write.CallbackCompleted, LateRejected=write.LateRejected };
        }
        public bool CommitSuppliedTutorial(object owner, JObject expectedBefore, long actualOperationGold, bool completion, out string error)
        {
            error = null;
            if (!Owns(owner)) { error = "Owner ended or differs."; return false; }
            if (expectedBefore == null || actualOperationGold < 0) { error = "Operation values are missing or invalid."; return false; }
            foreach (string field in new[] { "Money", "TotalAddMoney", "DailyAddMoney", "WeeklyAddMoney", "IsFirstTutorialClear", "FirstTutorialStartRewardGranted" })
                if (!JToken.DeepEquals(expectedBefore[field], profile[field])) { error = "Source state changed: " + field; return false; }
            try
            {
                var next = (JObject)profile.DeepClone();
                foreach (string field in new[] { "Money", "TotalAddMoney", "DailyAddMoney", "WeeklyAddMoney" }) next[field] = checked((long)profile[field] + actualOperationGold);
                if (completion) next["IsFirstTutorialClear"] = true; else next["FirstTutorialStartRewardGranted"] = true;
                profile = next; return true;
            }
            catch (OverflowException) { error = "Currency overflow; no partial state was committed."; return false; }
        }
        public JObject LatestValues(object owner)
        {
            RequireOwner(owner);
            var values = SnapshotProfile();
            // StaffRuntime owns the current staff payload and supplies it in both production
            // save factories. The fresh restore seed must never overwrite a later grant.
            values.Remove("StaffAccount");
            values["GiveRecipeList"] = new JArray(recipes.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => new JObject { ["Id"] = x.Key, ["Level"] = x.Value }));
            return values;
        }
        public void NotifyRecipeChanged(object owner) { RequireOwner(owner); RecipeNotifications++; }
        public void Invalidate(string reason)
        {
            if (!active) return; active = false; StopReason = reason ?? "Owner ended";
            terminalProfile = (JObject)profile.DeepClone(); terminalRecipes = new Dictionary<string, int>(recipes, StringComparer.Ordinal);
            Scope.RequestClose(token, StopReason);
            RequestQueued = null; ResponseDelivered = null;
        }
        public void DiscardProfileAfterScopeClosed()
        {
            if (discarded) return;
            if (active || !Scope.IsDisposed) throw new InvalidOperationException("Scope must permanently close after every owned stack returns before discarding the profile.");
            profile = null; recipes.Clear(); DescribeGameWrite = null; DescribeExpectedContent = null;
            Scope.RequestQueued -= OnScopeQueued; Scope.ResponseDelivered -= OnScopeResponse;
            discarded = true;
        }
        string EndedReason() => StopReason ?? observationOwner?.StopReason ?? "Observation owner ended before callback delivery.";
        static QAEconomyProductionMemoryRequest Copy(QAEconomyProductionMemoryRequest r) => QAEconomyObservationMemory.Copy(r);
    }
}
#endif
