#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomyObservationMemoryContract
    {
        public string SourceFingerprint, ContentHash;
        public bool CanCreate;
        public string Scope = "DETACHED_NEW_SAVE_DATA_ONLY";
        public QAEconomySkipObservationFrame NewSaveState;
        public List<QAEconomySource> Sources = new List<QAEconomySource>();
        public List<QAEconomySourceFact> Facts = new List<QAEconomySourceFact>();
        public List<QAEconomyModelProblem> Issues = new List<QAEconomyModelProblem>();
    }

    // IDs are data, not camel-cased JSON property names. Counts describe source unique-ID ownership lists.
    [Serializable, JsonDictionary(NamingStrategyType = typeof(DefaultNamingStrategy))]
    public sealed class QAEconomyObservationQuantities : Dictionary<string, int>
    { public QAEconomyObservationQuantities() : base(StringComparer.Ordinal) { } }

    [Serializable] public sealed class QAEconomyObservationMemoryProfile
    {
        public string RunId, ProfileId, SourceFingerprint;
        public long Revision;
        public QAEconomySkipObservationFrame State;
        public QAEconomyObservationQuantities FurnitureQuantities, KitchenQuantities;
    }
    [Serializable] public sealed class QAEconomyObservationSaveRequest
    {
        public string RequestId, RunId, ProfileId, SourceFingerprint, Purpose, RequestedUtc;
        public long Sequence;
        public QAEconomyObservationMemoryProfile Snapshot;
        public string Status = "Pending", ResponseReason, CallbackError, LastDeliveryDisposition, LastDeliveryReason, LastDeliveryUtc;
        public long? ResponseSequence;
        public int DeliveryAttempts, LateCallbacksRejected;
        public bool CallbackRunning, CallbackCompleted;
    }
    [Serializable] public sealed class QAEconomyObservationSaveResponse
    {
        public string RequestId, RunId, ProfileId, SourceFingerprint, Disposition, Reason;
        public long Sequence, ResponseSequence;
    }

    // Source reading is opt-in; profile construction and cloning never construct production objects.
    public static class QAEconomyObservationMemory
    {
        const string Initial = "Assets/Scripts/Save/LoadUserData.cs";
        const string Stage = "Assets/Scripts/UserData/StageInfo.cs";
        const string User = "Assets/Scripts/UserData/UserInfo.cs";
        const string Execution = "Assets/Scripts/Server/FirstTutorialExecution.cs";
        const string Tutorial = "Assets/Scripts/Tutorial/FirstTutorial.cs";
        const string Commit = "Assets/Scripts/UserData/UserFirstTutorialState.cs";

        public static QAEconomyObservationMemoryContract ReadContract(string projectRoot)
        {
            var c = new QAEconomyObservationMemoryContract();
            var r = new QAEconomySourceReader(projectRoot);
            try
            {
                string initial = r.Text(Initial), stage = r.Text(Stage);
                var money = Match(initial, @"foreach\s*\(string field in new\[\]\s*\{\s*""Money"",\s*""TotalAddMoney"",\s*""DailyAddMoney"",\s*""WeeklyAddMoney""\s*\}\s*\)\s*param\.Add\(field,\s*(?<value>\d+)L\)", "new-save money counters");
                decimal gold = decimal.Parse(money.Groups["value"].Value, CultureInfo.InvariantCulture);
                var score = Match(initial, @"foreach\s*\(string field in new\[\]\s*\{\s*""UnlockStage"",\s*""Dia"",\s*""Score""[\s\S]*?\}\s*\)\s*param\.Add\(field,\s*(?<value>\d+)\)", "new-save Score");
                var completed = Match(initial, @"foreach\s*\(string field in new\[\]\s*\{\s*""IsFirstTutorialClear""[\s\S]*?\}\s*\)\s*param\.Add\(field,\s*(?<value>true|false)\)", "new-save clear flag");
                var marker = Match(initial, @"param\.Add\(GameDataRestoreContext\.FirstTutorialStartRewardGrantedFieldName,\s*(?<value>true|false)\)", "new-save reward marker");
                var started = Match(r.Text(User), @"public static bool IsTutorialStart\s*=\s*(?<value>true|false)\s*;", "tutorial-start declaration");
                string floor = Match(stage, @"_unlockFloor\s*=\s*ERestaurantFloorType\.(?<value>\w+)\s*;", "new Stage unlock floor").Groups["value"].Value;
                r.RequireContains(Initial, "\"GiveRecipeList\", \"RecipeCookCountList\", \"GiveGachaItemCountList\", \"GiveGachaItemLevelList\"", "CreateInitialGameData");
                r.RequireContains(Initial, "param.Add(field, new object[0]);", "CreateInitialGameData");
                foreach (string needle in new[] { "private int _score;", "private int _tip;", "private float _satisfaction;", "private float _feverGauge;",
                    "private List<string> _giveFurnitureList = new List<string>();", "private List<string> _giveKitchenUtensilList = new List<string>();",
                    "private Dictionary<string, SaveStaffData> _giveStaffDic = new Dictionary<string, SaveStaffData>();",
                    "private FurnitureData[,] _equipFurnitureDatas = new FurnitureData[", "private KitchenUtensilData[,] _equipKitchenUtensilDatas = new KitchenUtensilData[" })
                    r.RequireContains(Stage, needle, "new Stage field initialization");
                r.RequireContains(Stage, "if (_giveFurnitureList.Contains(data.Id))", "GiveFurniture unique ownership");
                r.RequireContains(Stage, "if (_giveKitchenUtensilList.Contains(data.Id))", "GiveKitchenUtensil unique ownership");
                var grant = Match(r.Text(Execution), @"Gold\s*=\s*!completion\s*&&\s*Before\.RewardGranted\s*==\s*false\s*\?\s*(?<value>\d+)L\s*:\s*0L;", "preparation reward, before Skip");
                r.RequireContains(Tutorial, "operation.IsPrepared && operation.IsCurrent && operation.TryClaimPresentation(this)", "WaitForPreparationRoutine");
                r.RequireContains(Tutorial, "UserInfo.IsTutorialStart = true;", "WaitForPreparationRoutine");
                r.RequireContains(Tutorial, "_uiDescriptionNPC.OnSkipOkButtonClicked(OnSkipButtonClicked);", "StartTutorialRoutine");
                r.RequireContains(Commit, "if (operation.Gold != 0) AddMoney(operation.Gold);", "CommitFirstTutorialMemory");
                r.RequireContains(Commit, "else FirstTutorialStartRewardGranted = true;", "CommitFirstTutorialMemory");
                c.NewSaveState = new QAEconomySkipObservationFrame
                {
                    Point = "NEW_SAVE_DEFAULTS_BEFORE_PREPARATION", ScenePath = null,
                    Gold = gold, TotalAddMoney = gold, DailyAddMoney = gold, WeeklyAddMoney = gold,
                    Score = decimal.Parse(score.Groups["value"].Value, CultureInfo.InvariantCulture), Tip = 0,
                    SatisfactionRaw = "0", FeverGaugeRaw = "0", UnlockFloor = floor,
                    IsFirstTutorialClear = bool.Parse(completed.Groups["value"].Value),
                    FirstTutorialStartRewardGranted = bool.Parse(marker.Groups["value"].Value),
                    IsTutorialStart = null,
                    // No operation or observation exists at static seed creation: these remain uncollected.
                    OperationCurrent = null, CapturedUtc = null,
                    OwnedFurnitureIds = new List<string>(), OwnedKitchenIds = new List<string>(),
                    EquippedFurnitureIds = new List<string>(), EquippedKitchenIds = new List<string>(),
                    Staff = new List<QAEconomySkipObservedStaff>(), Recipes = new List<QAEconomySkipObservedLevel>()
                };
                Fact(c, r, "new-save-wallet", "SourceFact", "Gold", gold, "신규 생성 Money 및 누적 counters. Skip 직전 잔액이 아니다.", "신규 생성 자료만; 사용자 저장/복구 자료 대체 금지", Initial, money.Value, "CreateInitialGameData");
                Fact(c, r, "new-save-flags", "SourceFact", "Boolean", null, "최초 완료=" + completed.Groups["value"].Value + ", reward marker=" + marker.Groups["value"].Value + ".", "명시 신규 생성", Initial, marker.Value, "CreateInitialGameData");
                Fact(c, r, "empty-new-profile", "AnalysisCondition", "Collections", null, "신규 GameData 레시피와 빈 신규 Stage의 가구·주방·직원·장착 자료를 분리 복사한다. 공유 직원 이력 없는 신규 분기를 선택하며 실제 계정 응답을 확인한 것이 아니다.", "정상 신규·이전 직원 없음이라는 입력 조건", Stage, "private Dictionary<string, SaveStaffData> _giveStaffDic", "Stage fields");
                Fact(c, r, "initial-primitives", "Derived", "SourceDefault", null, "Stage 무초기화 값형 tip/satisfaction/feverGauge=0; 원천 UnlockFloor=" + floor + ".", "생산 생성자 미호출; C# 기본값을 QA 자료로 표현", Stage, "private int _tip;", "Stage fields");
                Fact(c, r, "tutorial-start-seed", "SourceFact", "Boolean", null, "IsTutorialStart 선언 기본값=" + started.Groups["value"].Value + ". 저장 필드가 아닌 런타임 상태이므로 신규 저장 프레임은 null(미수집)을 유지한다. ScenePath/OperationCurrent/CapturedUtc도 실제 관찰 전 null이다.", "실제 전역 상태 읽기/초기화 없음", User, started.Value, "IsTutorialStart");
                Fact(c, r, "pre-skip-is-later", "SourceFact", "Gold", decimal.Parse(grant.Groups["value"].Value, CultureInfo.InvariantCulture), "첫 설명은 preparation 보상 및 배치 저장 확인 후 시작한다. 신규 0과 첫 설명 직전 잔액을 동일하게 취급하지 않는다. 이 QA 세션은 보상/준비 완료를 합성하지 않는다.", "향후 공급된 준비 완료 프레임과 저장 신호로 확인", Execution, grant.Value, "FirstTutorialExecution");
                Fact(c, r, "preparation-gate", "SourceFact", "Gate", null, "IsPrepared·IsCurrent·presentation claim 후 IsTutorialStart=true, 설명 UI 진입.", "원본 연결 적용; 실제 Unity 생산 경로 미검증", Tutorial, "operation.IsPrepared && operation.IsCurrent && operation.TryClaimPresentation(this)", "WaitForPreparationRoutine");
                if (gold != 0 || c.NewSaveState.IsFirstTutorialClear != false || c.NewSaveState.FirstTutorialStartRewardGranted != false)
                    throw new InvalidDataException("Current source no longer defines the selected unprepared new-save state.");
                c.CanCreate = true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException || e is OverflowException || e is InvalidOperationException || e is ArgumentException)
            { c.Issues.Add(new QAEconomyModelProblem { Code = "OBS_MEMORY_SOURCE_BLOCKED", Field = "Source", Message = e.Message }); }
            c.Sources = r.Sources.ToList();
            c.SourceFingerprint = QAEconomyStore.Hash(Encoding.UTF8.GetBytes(string.Join("\n", c.Sources.OrderBy(x => x.Path, StringComparer.Ordinal).Select(x => x.Path + "=" + x.Sha256))));
            c.ContentHash = ContractHash(c); return c;
        }
        public static string ContractHash(QAEconomyObservationMemoryContract c)
        {
            if (c == null) return null;
            var obj = JObject.FromObject(c, JsonSerializer.Create(QAEconomyStore.JsonSettings));
            obj.Remove("contentHash"); obj.Remove("ContentHash");
            return QAEconomyStore.Hash(Encoding.UTF8.GetBytes(obj.ToString(Formatting.None)));
        }
        public static T Copy<T>(T value) where T : class
            => QAEconomySdkValues.Clone(value);
        internal static QAEconomyObservationQuantities Quantities(List<string> ids)
        {
            if (ids == null) return null;
            var result = new QAEconomyObservationQuantities();
            foreach (string id in ids)
            {
                if (string.IsNullOrWhiteSpace(id) || result.ContainsKey(id)) throw new InvalidDataException("Owned IDs must be explicit and unique.");
                result.Add(id, 1);
            }
            return result;
        }
        static Match Match(string text, string expression, string field)
        { var match = Regex.Match(text, expression); if (!match.Success) throw new InvalidDataException("Source rule missing: " + field); return match; }
        static void Fact(QAEconomyObservationMemoryContract c, QAEconomySourceReader r, string id, string kind, string unit, decimal? number, string text, string condition, string path, string needle, string member)
        { c.Facts.Add(new QAEconomySourceFact { Id = id, Classification = kind, Status = "CONFIRMED_STATIC_OR_EXPLICIT_CONDITION", Unit = unit, Number = number, Text = text, Condition = condition, Evidence = new List<QAEconomyProvenance> { r.Evidence(path, needle, member, kind) } }); }
    }

    // A single caller thread owns this session and its transport, as in 04A0's cooperative scope.
    // No global replacement/restore and no production readiness or permission inference is provided.
    public sealed class QAEconomyObservationMemorySession : IDisposable
    {
        sealed class Owned { public QAUiOwnershipRecord Record; public Action Release; }
        readonly List<Owned> owned = new List<Owned>();
        readonly List<string> blockers = new List<string>();
        QAEconomyObservationMemoryProfile profile;
        bool active, cleanupAttempted, cleanupFailed;
        public string RunId { get; } = "obs-run-" + Guid.NewGuid().ToString("N");
        public string ProfileId { get; } = "obs-profile-" + Guid.NewGuid().ToString("N");
        public string SourceFingerprint { get; }
        public bool IsCurrent => active && blockers.Count == 0;
        public string StopReason { get; private set; }
        public bool CleanupConfirmed => cleanupAttempted && !cleanupFailed && owned.All(x => x.Record.Released);
        public bool CleanupAttempted => cleanupAttempted;
        public bool CleanupFailed => cleanupFailed;
        public IReadOnlyList<string> CleanupErrors => owned.Where(x => !string.IsNullOrEmpty(x.Record.Error)).Select(x => x.Record.Error).ToArray();
        public QAEconomyObservationMemoryStore Store { get; }
        public IReadOnlyList<string> Blockers => blockers.ToArray();
        public QAEconomyObservationMemorySession(QAEconomyObservationMemoryContract contract, QAEconomyObservationMemoryStore transport)
        {
            Store = transport;
            var c = QAEconomyObservationMemory.Copy(contract);
            SourceFingerprint = c?.SourceFingerprint;
            if (c == null || !c.CanCreate || c.Issues == null || c.Issues.Count != 0 || c.NewSaveState == null
                || string.IsNullOrWhiteSpace(c.SourceFingerprint) || c.ContentHash != QAEconomyObservationMemory.ContractHash(c))
                blockers.Add("SOURCE_CONTRACT_MISSING_OR_CHANGED");
            if (transport == null) blockers.Add("MEMORY_TRANSPORT_REQUIRED_NO_FALLBACK");
            if (blockers.Count != 0) return;
            profile = MakeProfile(c.NewSaveState, 0);
            if (!transport.Bind(this)) { blockers.Add("MEMORY_TRANSPORT_ALREADY_OWNED"); profile = null; return; }
            active = true;
            Own(QAUiOwnedKind.Resource, "memory-save-transport", () => transport.Close(this));
        }
        public QAEconomyObservationMemoryProfile CaptureProfile() => QAEconomyObservationMemory.Copy(profile);
        public List<QAUiOwnershipRecord> Ownership() => owned.Select(x => QAEconomyObservationMemory.Copy(x.Record)).ToList();
        public bool ApplyRuntimeSnapshot(string runId, string profileId, QAEconomySkipObservationFrame supplied)
        {
            if (!Matches(runId, profileId) || supplied == null) return false;
            var replacement = MakeProfile(supplied, checked(profile.Revision + 1));
            profile = replacement; return true;
        }
        internal QAEconomyObservationMemoryProfile Snapshot(QAEconomySkipObservationFrame supplied)
        { if (!IsCurrent || supplied == null) throw new InvalidOperationException("Active owner and supplied snapshot required; no production fallback."); return MakeProfile(supplied, profile.Revision); }
        QAEconomyObservationMemoryProfile MakeProfile(QAEconomySkipObservationFrame supplied, long revision)
        {
            var frame = QAEconomyObservationMemory.Copy(supplied);
            return new QAEconomyObservationMemoryProfile { RunId = RunId, ProfileId = ProfileId, SourceFingerprint = SourceFingerprint,
                Revision = revision, State = frame, FurnitureQuantities = QAEconomyObservationMemory.Quantities(frame.OwnedFurnitureIds),
                KitchenQuantities = QAEconomyObservationMemory.Quantities(frame.OwnedKitchenIds) };
        }
        public bool Matches(string runId, string profileId) => IsCurrent && RunId == runId && ProfileId == profileId;
        public void Own(QAUiOwnedKind kind, string label, Action release)
        {
            if (!IsCurrent || release == null || string.IsNullOrWhiteSpace(label)) throw new InvalidOperationException("Only a current owner may register an owned release.");
            owned.Add(new Owned { Record = new QAUiOwnershipRecord { Kind = kind.ToString(), DependencyId = "skip-observation", Label = label }, Release = release });
        }
        public void Stop(string reason)
        {
            if (cleanupAttempted) return;
            active = false; StopReason = reason ?? "Owner stopped"; cleanupAttempted = true;
            for (int i = owned.Count - 1; i >= 0; i--)
            {
                var item = owned[i]; item.Record.ReleaseAttempts++;
                try { item.Release(); item.Record.Released = true; }
                catch (Exception e) { cleanupFailed = true; item.Record.Error = e.GetType().Name + ": " + e.Message; }
                finally { item.Release = null; }
            }
        }
        public void Dispose() => Stop("Owner disposed");
    }

    // In-memory responses only. This class has no file, SDK, PlayerPrefs or production-save dependency.
    public sealed class QAEconomyObservationMemoryStore
    {
        sealed class Pending { public QAEconomyObservationSaveRequest Request; public Action<QAEconomyObservationSaveResponse> Callback; }
        readonly List<Pending> requests = new List<Pending>();
        QAEconomyObservationMemorySession owner;
        bool closed;
        long responseSequence;
        internal bool Bind(QAEconomyObservationMemorySession session)
        { if (owner != null || closed || session == null) return false; owner = session; return true; }
        public List<QAEconomyObservationSaveRequest> Requests() => requests.Select(x => QAEconomyObservationMemory.Copy(x.Request)).ToList();
        public string Request(QAEconomyObservationMemorySession session, QAEconomySkipObservationFrame snapshot, string purpose, Action<QAEconomyObservationSaveResponse> callback)
        {
            if (closed || !ReferenceEquals(owner, session) || session == null || !session.IsCurrent || snapshot == null || callback == null || string.IsNullOrWhiteSpace(purpose))
                throw new InvalidOperationException("Owned memory save transport, explicit snapshot and callback required; no fallback.");
            var request = new QAEconomyObservationSaveRequest { RequestId = "obs-save-" + Guid.NewGuid().ToString("N"),
                Sequence = checked((long)requests.Count + 1), RunId = session.RunId, ProfileId = session.ProfileId,
                SourceFingerprint = session.SourceFingerprint, Purpose = purpose, RequestedUtc = DateTime.UtcNow.ToString("o"), Snapshot = session.Snapshot(snapshot) };
            requests.Add(new Pending { Request = request, Callback = callback }); return request.RequestId;
        }
        public bool Complete(string requestId, bool success, string reason = null)
        {
            var pending = requests.SingleOrDefault(x => x.Request.RequestId == requestId);
            if (pending == null) return false;
            var request = pending.Request; request.DeliveryAttempts++;
            request.LastDeliveryDisposition = success ? "Success" : "Failure";
            request.LastDeliveryReason = reason; request.LastDeliveryUtc = DateTime.UtcNow.ToString("o");
            if (closed || owner == null || !owner.Matches(request.RunId, request.ProfileId))
            { request.LateCallbacksRejected++; pending.Callback = null; return false; }
            if (request.Status != "Pending") return false;
            request.Status = success ? "Success" : "Failure"; request.ResponseReason = reason;
            request.ResponseSequence = checked(++responseSequence);
            var callback = pending.Callback; pending.Callback = null;
            var response = new QAEconomyObservationSaveResponse { RequestId = request.RequestId, Sequence = request.Sequence,
                RunId = request.RunId, ProfileId = request.ProfileId, SourceFingerprint = request.SourceFingerprint,
                Disposition = request.Status, Reason = reason, ResponseSequence = request.ResponseSequence.Value };
            request.CallbackRunning = true;
            try
            {
                if (callback == null) throw new InvalidOperationException("Owned response callback is missing.");
                callback(response); request.CallbackCompleted = true;
            }
            catch (Exception e) { request.CallbackError = e.GetType().Name + ": " + e.Message; }
            finally { request.CallbackRunning = false; }
            // The controlled save response can succeed while its local consumer fails.
            // Callers must not treat Success or an in-progress callback as completed observation.
            return request.CallbackCompleted;
        }
        internal void Close(QAEconomyObservationMemorySession session)
        {
            if (!ReferenceEquals(owner, session)) throw new InvalidOperationException("Cannot close another run's memory transport.");
            closed = true;
            foreach (var pending in requests)
            {
                if (pending.Request.Status == "Pending") { pending.Request.Status = "Cancelled"; pending.Request.ResponseReason = session.StopReason; }
                pending.Callback = null;
            }
        }
    }
}
#endif
