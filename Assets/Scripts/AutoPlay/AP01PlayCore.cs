#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;

namespace PandaRestaurant.Editor.QAMachine.AutoPlay
{
    // Optional in-process test stimulus, bound to one immutable owned run.
    internal sealed class APAutomaticStopPlan
    {
        private readonly string runId;
        private readonly double afterSeconds;
        private APAutomaticStopPlan(string runId, double afterSeconds) { this.runId = runId; this.afterSeconds = afterSeconds; }
        internal static APAutomaticStopPlan Create(string runId, string requestedRunId, string requestedAfter, double runLimit)
        {
            if (requestedRunId == null && requestedAfter == null) return null;
            if (string.IsNullOrEmpty(runId) || !string.Equals(runId, requestedRunId, StringComparison.Ordinal)
                || !double.TryParse(requestedAfter, NumberStyles.Float, CultureInfo.InvariantCulture, out double after)
                || double.IsNaN(after) || double.IsInfinity(after) || after < 0.5 || after >= runLimit)
                throw new ArgumentException("Invalid automatic Stop run ID or delay.");
            return new APAutomaticStopPlan(runId, after);
        }
        internal bool Due(string currentRunId, double elapsed)
        {
            if (!string.Equals(runId, currentRunId, StringComparison.Ordinal)
                || double.IsNaN(elapsed) || double.IsInfinity(elapsed) || elapsed < 0)
                throw new InvalidOperationException("Automatic Stop run or clock mismatch.");
            return elapsed >= afterSeconds;
        }
    }
    // This is a decision and recording core only. It cannot start Unity, acquire a
    // profile, read game state or dispatch an action. A future owned-session
    // adapter must establish those guarantees before connecting it to gameplay.
    internal enum APAction { Collect, EquipGoal, BuyGoal, Guide, Order, Serve, Call, Clean, OpenGoalShop, SelectGoal, CloseGoalShop, Wash, CloseStartupNotice, ConfirmCustomerIntroduction
#if PANDA_QA_EXPERIMENTAL_ACTIONS
        , CameraKitchen, CameraHall, RecipeOpen, RecipeSelect, RecipeBuy, RecipeClose, StaffUpgrade, StaffEquip, QuestStaffGrant, TestPurchase, ExchangeGold, StaffDraw
#endif
    }
    internal enum APEnd { None, TimeLimit, UserStop, InvalidObservation, WallClockTimeout, ConfiguredGoal }

    // A cooperative limit: it runs only when the Player main loop advances.
    // This cannot interrupt a blocked engine call or enforce process termination.
    internal static class APWallClockLimit
    {
        internal static double RunSeconds(double playSeconds)
        {
            if (double.IsNaN(playSeconds) || double.IsInfinity(playSeconds) || playSeconds <= 0 || playSeconds > 3600)
                throw new ArgumentOutOfRangeException(nameof(playSeconds));
            return Math.Max(120, playSeconds * 2 + 60);
        }

        internal static bool Reached(double elapsed, double limit)
            => !double.IsNaN(elapsed) && !double.IsInfinity(elapsed) && elapsed >= 0 &&
               !double.IsNaN(limit) && !double.IsInfinity(limit) && limit > 0 && elapsed >= limit;
    }

    internal sealed class APObservation
    {
        // Both clocks are supplied by the adapter and have different meanings.
        internal double PlaySeconds;
        internal double ProcessingSeconds;
        internal long? Gold;
        internal long? Diamonds;
        internal long? LifetimeIncome;
        internal int? Score;
        internal int? WaitingPeople;
        internal string VisibleProgress;
        internal bool? GoalOwned;
        internal bool? GoalEquipped;
        // Null TargetId means a legacy adapter reporting the final goal only.
        // For an explicit target, null ownership/equipment means unobserved.
        internal string TargetId;
        internal bool? TargetOwned;
        internal bool? TargetEquipped;
        internal string TargetName;
        // Only actions currently admitted by the real-game adapter belong here.
        internal readonly List<APAction> Available = new List<APAction>();
        // Each ID belongs to this action only (for example Floor1/Table1).
        internal readonly Dictionary<APAction, List<string>> Targets = new Dictionary<APAction, List<string>>();
#if PANDA_QA_EXPERIMENTAL_ACTIONS
        // Optional read-only metadata for actual shop candidates. Absence is unknown,
        // not a fabricated price, score, theme, or permission to purchase.
        internal readonly Dictionary<string, APFurnitureOption> FurnitureOptions = new Dictionary<string, APFurnitureOption>(StringComparer.Ordinal);
        // Actual catalog price for the offered recipe, or unknown when absent.
        internal long? RecipePrice;
        internal readonly Dictionary<string, APStaffOption> StaffOptions = new Dictionary<string, APStaffOption>(StringComparer.Ordinal);
        internal readonly Dictionary<string, APStaffEquipOption> StaffEquipOptions = new Dictionary<string, APStaffEquipOption>(StringComparer.Ordinal);
        internal readonly Dictionary<string, APTestSpendOption> PaymentOptions = new Dictionary<string, APTestSpendOption>(StringComparer.Ordinal);
        internal long? MinimumGoldReserve;
        internal int? DiamondReserve;
#endif
        // The bridge may mutate the object during Dispatch. Snapshot every
        // value used by the session before making a production call.
        internal APObservation Snapshot()
        {
            var copy = new APObservation { PlaySeconds = PlaySeconds, ProcessingSeconds = ProcessingSeconds,
                Gold = Gold, Diamonds = Diamonds, LifetimeIncome = LifetimeIncome, Score = Score,
                WaitingPeople = WaitingPeople, VisibleProgress = VisibleProgress, GoalOwned = GoalOwned,
                GoalEquipped = GoalEquipped, TargetId = TargetId, TargetOwned = TargetOwned,
                TargetEquipped = TargetEquipped, TargetName = TargetName };
            copy.Available.AddRange(Available);
            foreach (var pair in Targets)
                copy.Targets.Add(pair.Key, pair.Value == null ? null : new List<string>(pair.Value));
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            foreach (var pair in FurnitureOptions) copy.FurnitureOptions.Add(pair.Key, pair.Value);
            copy.RecipePrice = RecipePrice;
            foreach (var pair in StaffOptions) copy.StaffOptions.Add(pair.Key, pair.Value);
            foreach (var pair in StaffEquipOptions) copy.StaffEquipOptions.Add(pair.Key, pair.Value);
            foreach (var pair in PaymentOptions) copy.PaymentOptions.Add(pair.Key, pair.Value);
            copy.MinimumGoldReserve = MinimumGoldReserve; copy.DiamondReserve = DiamondReserve;
#endif
            return copy;
        }
    }

#if PANDA_QA_EXPERIMENTAL_ACTIONS
    internal sealed class APFurnitureOption
    {
        internal readonly string Id, Name, SetId, Currency, Floor;
        internal readonly int Price, AddScore;
        internal readonly bool? IsNewSet;
        internal APFurnitureOption(string id, string name, string setId, int price, int addScore, bool? isNewSet, string currency = "Gold", string floor = "Floor1")
        { Id = id; Name = name; SetId = setId; Price = price; AddScore = addScore; IsNewSet = isNewSet; Currency = currency; Floor = floor; }
    }
    internal sealed class APTestSpendOption
    {
        internal readonly string Id, Kind, Currency, Reason;
        internal readonly long Price, Grant;
        internal readonly bool Controlled;
        internal APTestSpendOption(string id, string kind, string currency, long price, long grant, string reason, bool controlled = false)
        { Id = id; Kind = kind; Currency = currency; Price = price; Grant = grant; Reason = reason; Controlled = controlled; }
    }
    internal sealed class APStaffOption
    {
        internal readonly string Id, Name;
        internal readonly int Level, Price;
        internal APStaffOption(string id, string name, int level, int price)
        { Id = id; Name = name; Level = level; Price = price; }
    }
    internal sealed class APStaffEquipOption
    {
        internal readonly string Target, Id, Name, Role;
        internal readonly int RoleCode;
        internal APStaffEquipOption(string target, string id, string name, string role, int roleCode)
        { Target = target; Id = id; Name = name; Role = role; RoleCode = roleCode; }
    }
    // Non-authoritative snapshot guard: absent or malformed raw slots are not
    // interpreted as empty, and the same employee must not occupy any floor.
    internal static class APStaffRawSlots
    {
        internal static bool CanAssign(IReadOnlyDictionary<int, IReadOnlyDictionary<int, string>> floors,
            int floorCount, int roleCount, int targetFloor, int targetRole, string staffId)
        {
            if (floors == null || floorCount <= 0 || roleCount <= 0 || floors.Count != floorCount ||
                targetFloor < 0 || targetFloor >= floorCount || targetRole < 0 || targetRole >= roleCount ||
                string.IsNullOrWhiteSpace(staffId)) return false;
            for (int f = 0; f < floorCount; f++)
            {
                if (!floors.TryGetValue(f, out var roles) || roles == null || roles.Count != roleCount) return false;
                for (int r = 0; r < roleCount; r++)
                {
                    if (!roles.TryGetValue(r, out string existing)) return false;
                    if (existing != null && (string.IsNullOrWhiteSpace(existing) || string.Equals(existing, staffId, StringComparison.Ordinal))) return false;
                    if (f == targetFloor && r == targetRole && existing != null) return false;
                }
            }
            return true;
        }
    }
#endif

    internal sealed class APDecision
    {
        internal long Sequence;
        internal APAction Action;
        internal string TargetId;
        internal string Reason;
        internal string Key => Action + "|" + TargetId;
    }

    internal sealed class APEvent
    {
        internal double PlaySeconds;
        internal double ProcessingSeconds;
        internal string Kind;
        internal string Detail;
        internal long? Gold;
        internal long? Diamonds;
        internal long? LifetimeIncome;
        internal int? Score;
        internal int? WaitingPeople;
        internal bool? GoalOwned;
        internal bool? GoalEquipped;
        internal string TargetId;
        internal bool? TargetOwned;
        internal bool? TargetEquipped;
    }

    /// <summary>State-dependent goal-purchase policy. No action is fabricated as available.</summary>
    internal interface IAPDecisionPolicy { APDecision Choose(APObservation state, ISet<string> rejected = null); }

    internal sealed class APGoalPolicy : IAPDecisionPolicy
    {
        public APDecision Choose(APObservation state, ISet<string> rejected = null)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            APDecision Pick(APAction action, string reason, string requiredTarget = null)
            {
                if (!state.Available.Contains(action)) return null;
                // The original core tests and global actions have no target map.
                // Real adapters must provide explicit IDs for targeted actions.
                if (!state.Targets.TryGetValue(action, out var targets)) targets = new List<string> { "@global" };
                foreach (string target in targets)
                {
                    if (string.IsNullOrWhiteSpace(target)) continue;
                    if (requiredTarget != null && !string.Equals(target, requiredTarget, StringComparison.Ordinal)) continue;
                    var result = new APDecision { Action = action, TargetId = target, Reason = reason };
                    if (rejected == null || !rejected.Contains(result.Key)) return result;
                }
                return null;
            }
            // Goal purchase/equipment are only considered with an explicit known
            // state; null means unobserved, not false.
            bool? targetOwned = state.TargetId == null ? state.GoalOwned : state.TargetOwned;
            bool? targetEquipped = state.TargetId == null ? state.GoalEquipped : state.TargetEquipped;
            return Pick(APAction.Collect, "수거 가능한 수입이 있음")
                ?? (targetOwned == true && targetEquipped == false ? Pick(APAction.EquipGoal, "선택한 작업 가구를 보유했고 배치할 수 있음", state.TargetId) : null)
                ?? (targetOwned == false ? Pick(APAction.BuyGoal, "선택한 작업 가구의 구매 조건이 충족됨", state.TargetId) : null)
                ?? Pick(APAction.SelectGoal, "상점에서 작업 가구를 선택할 수 있음", state.TargetId)
                ?? Pick(APAction.OpenGoalShop, "작업 가구를 확인하기 위해 상점을 열 수 있음", state.TargetId)
                ?? Pick(APAction.CloseGoalShop, "가구 확인을 마치고 영업으로 돌아감")
                ?? Pick(APAction.Serve, "준비된 음식을 서빙할 수 있음")
                ?? Pick(APAction.Order, "손님의 주문을 받을 수 있음")
                ?? Pick(APAction.Clean, "손님을 다시 받을 수 있도록 테이블을 정리할 수 있음")
                ?? Pick(APAction.Wash, "가득 찬 싱크대의 그릇을 실제 설거지 입력으로 씻음")
                ?? Pick(APAction.Guide, "대기 손님을 안내할 수 있음")
                ?? Pick(APAction.Call, "손님 호출 조건이 충족됨");
        }
    }

    /// <summary>
    /// Produces at most one decision at a time, records observations and refuses
    /// further decisions after Stop. No timers, lifecycle or cleanup are implied.
    /// </summary>
    internal sealed class APPlaySession
    {
        private readonly IAPDecisionPolicy policy;
        private readonly double limit;
        private readonly List<APEvent> events = new List<APEvent>();
        private readonly HashSet<string> rejected = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> failures = new Dictionary<string, int>(StringComparer.Ordinal);
        private HashSet<string> lastAvailable;
        private long? lastGold, lastIncome;
        private bool? lastOwned, lastEquipped;
        private bool? lastTargetOwned, lastTargetEquipped;
        private string lastTargetId;
        private string lastProgress;
        private APObservation lastState;
        private APDecision pending;
#if PANDA_QA_POLICY_COMPARE_DIAGNOSTICS
        // Diagnostic callback gets copies only, after the real policy has chosen.
        internal Action<APObservation, ISet<string>, APDecision> PolicyComparisonObserved;
#endif
        private long nextSequence;
#if PANDA_QA_EXPERIMENTAL_ACTIONS
        private double lastPersonaWaitRecorded = -10;
#endif
        private double lastPlay, lastProcessing;
        private bool hasObservation, fiveRecorded, tenRecorded;
        private const int EventLimit = 10000;

        internal APPlaySession(double limitSeconds, IAPDecisionPolicy decisionPolicy = null)
        {
            if (double.IsNaN(limitSeconds) || double.IsInfinity(limitSeconds) || limitSeconds <= 0 || limitSeconds > 3600)
                throw new ArgumentOutOfRangeException(nameof(limitSeconds));
            limit = limitSeconds;
            policy = decisionPolicy ?? new APGoalPolicy();
        }
        internal APEnd End { get; private set; }
        internal bool EventLimitReached { get; private set; }
        internal IReadOnlyList<APEvent> Events => events;
        // Optional bounded, append-only observation. Failure must never alter
        // gameplay or be interpreted as action success.
        internal Action<APEvent> EventObserved;
        internal bool HasPendingAction => pending != null;
        internal APObservation LastObservation => lastState;
        internal int ObservationCount { get; private set; }
        internal int NoAvailableObservations { get; private set; }
        internal int NoPolicyDecisionObservations { get; private set; }
        internal int DecisionsSelected { get; private set; }
        internal int ActionsAccepted { get; private set; }
        internal int ActionsRejected { get; private set; }
        internal string[] LastAvailableKeys()
        {
            var result = lastAvailable == null ? new List<string>() : new List<string>(lastAvailable);
            result.Sort(StringComparer.Ordinal);
            return result.ToArray();
        }
        internal string[] SuppressedKeys()
        {
            var result = new HashSet<string>(rejected, StringComparer.Ordinal);
            foreach (var failure in failures) if (failure.Value >= 3) result.Add(failure.Key);
            var sorted = new List<string>(result);
            sorted.Sort(StringComparer.Ordinal);
            return sorted.ToArray();
        }

        internal APDecision Observe(APObservation state)
        {
            if (End != APEnd.None) return null;
            if (state == null || !ValidClock(state.PlaySeconds) || !ValidClock(state.ProcessingSeconds)
                || (hasObservation && (state.PlaySeconds < lastPlay || state.ProcessingSeconds < lastProcessing)))
            {
                End = APEnd.InvalidObservation;
                Add(state, "관측 실패", "시간이 없거나 역행함");
                return null;
            }
            foreach (var action in state.Available)
                if (state.Targets.TryGetValue(action, out var providedTargets) && providedTargets == null)
                {
                    End = APEnd.InvalidObservation;
                    Add(state, "관측 실패", "행동 대상 목록이 null입니다.");
                    return null;
                }
            if (hasObservation && (lastGold != state.Gold || lastIncome != state.LifetimeIncome
                || lastOwned != state.GoalOwned || lastEquipped != state.GoalEquipped
                || lastTargetId != state.TargetId || lastTargetOwned != state.TargetOwned || lastTargetEquipped != state.TargetEquipped
                || !lastAvailable.SetEquals(AvailableKeys(state)))) rejected.Clear();
            lastGold = state.Gold; lastIncome = state.LifetimeIncome;
            lastOwned = state.GoalOwned; lastEquipped = state.GoalEquipped;
            lastTargetId = state.TargetId; lastTargetOwned = state.TargetOwned; lastTargetEquipped = state.TargetEquipped;
            lastAvailable = AvailableKeys(state);
            ObservationCount++;
            if (lastAvailable.Count == 0) NoAvailableObservations++;
            lastPlay = state.PlaySeconds; lastProcessing = state.ProcessingSeconds;
            if (!hasObservation) Add(state, "시작 상태", "첫 관측; 실제 신규 상태 여부는 실행 어댑터에서 명시");
            else if (lastProgress != state.VisibleProgress) Add(state, "영업 상태", state.VisibleProgress ?? "미수집");
            lastProgress = state.VisibleProgress; lastState = state;
            hasObservation = true;
            if (!fiveRecorded && state.PlaySeconds >= 300) { fiveRecorded = true; Add(state, "5분 관측", "첫 5분 이후 실제 표본"); }
            if (!tenRecorded && state.PlaySeconds >= 600) { tenRecorded = true; Add(state, "10분 관측", "첫 10분 이후 실제 표본"); }
            if (state.PlaySeconds >= limit)
            {
                End = APEnd.TimeLimit;
                Add(state, "종료", "플레이 시간 한도 도달; 자원 정리는 별도 확인 필요");
                return null;
            }
            if (pending != null) return null;
            var excluded = new HashSet<string>(rejected, StringComparer.Ordinal);
            foreach (var failure in failures) if (failure.Value >= 3) excluded.Add(failure.Key);
#if PANDA_QA_POLICY_COMPARE_DIAGNOSTICS
            APObservation comparisonInput = null;
            ISet<string> comparisonExcluded = null;
            if (PolicyComparisonObserved != null)
            {
                try { comparisonInput = state.Snapshot(); comparisonExcluded = new HashSet<string>(excluded, StringComparer.Ordinal); }
                catch (Exception) { comparisonInput = null; comparisonExcluded = null; }
            }
#endif
            // A narrowly admitted startup notice is a navigation prerequisite,
            // not a player personality or proof of its eventual disappearance.
            pending = null;
            if (state.Available.Contains(APAction.ConfirmCustomerIntroduction) &&
                state.Targets.TryGetValue(APAction.ConfirmCustomerIntroduction, out var introductionTargets) && introductionTargets != null &&
                introductionTargets.Count == 1 && introductionTargets[0] != null &&
                (introductionTargets[0].StartsWith("CustomerIntroduction/", StringComparison.Ordinal) ||
                 introductionTargets[0].StartsWith("CustomerVisitMilestone/", StringComparison.Ordinal)))
            {
                var introduction = new APDecision { Action = APAction.ConfirmCustomerIntroduction, TargetId = introductionTargets[0],
                    Reason = "어댑터가 정확히 식별한 손님 카드 확인 버튼 · 다른 팝업 승인 없음 · 닫힘 별도 관측" };
                if (!excluded.Contains(introduction.Key)) pending = introduction;
            }
            if (pending == null && state.Available.Contains(APAction.CloseStartupNotice) &&
                state.Targets.TryGetValue(APAction.CloseStartupNotice, out var noticeTargets) && noticeTargets != null &&
                noticeTargets.Count == 1 && noticeTargets[0] == "UIAttendance")
            {
                var notice = new APDecision { Action = APAction.CloseStartupNotice, TargetId = "UIAttendance",
                    Reason = "실제 출석 창의 확인된 닫기 버튼 입력; 완료 별도 관찰" };
                if (!excluded.Contains(notice.Key)) pending = notice;
            }
            if (pending == null) pending = policy.Choose(state, excluded);
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            if (pending == null && policy is IAPExperimentalPersona persona && persona.WaitingReason != null &&
                state.ProcessingSeconds >= lastPersonaWaitRecorded + 10)
            {
                lastPersonaWaitRecorded = state.ProcessingSeconds;
                Add(state, "성향 대기", persona.WaitingReason);
            }
#endif
#if PANDA_QA_POLICY_COMPARE_DIAGNOSTICS
            try
            {
                PolicyComparisonObserved?.Invoke(comparisonInput, comparisonExcluded,
                    pending == null ? null : new APDecision { Action = pending.Action, TargetId = pending.TargetId, Reason = pending.Reason });
            }
            catch (Exception) { /* Diagnostics never change the decision or dispatch. */ }
#endif
            if (pending == null) { NoPolicyDecisionObservations++; return null; }
            DecisionsSelected++;
            pending.Sequence = ++nextSequence;
            Add(state, "행동 선택", pending.Key + ": " + pending.Reason);
            return pending;
        }

        // A dispatched action is not considered successful without explicit
        // acknowledgement from the adapter. Late replies after Stop are ignored.
        internal bool Complete(long sequence, bool success, string reason, APObservation state)
        {
            if (End != APEnd.None || pending == null || pending.Sequence != sequence) return false;
            Add(state, success ? "행동 접수" : "행동 실패", pending.Key + ": " + (reason ?? "사유 미수집"));
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            if (policy is IAPExperimentalPersona persona) persona.ObserveDispatch(pending, success);
#endif
            if (success) ActionsAccepted++; else ActionsRejected++;
            if (success) rejected.Clear();
            else { rejected.Add(pending.Key); failures.TryGetValue(pending.Key, out int count); failures[pending.Key] = count + 1; }
            pending = null;
            return true;
        }

        internal void Stop(APObservation state, bool automaticTest = false)
        {
            if (End != APEnd.None) return;
            End = APEnd.UserStop;
            pending = null;
            Add(state ?? lastState, automaticTest ? "자동 시험 중단" : "사용자 중단", "신규 행동 차단; 자원 정리는 별도 확인 필요");
        }

        internal void CompleteConfiguredGoal(APObservation state, string outcome)
        {
            if (End != APEnd.None) return;
            End = APEnd.ConfiguredGoal;
            pending = null;
            Add(state ?? lastState, "설정 종료", outcome + "; 신규 행동 차단; 기존 정상 정리 진행");
        }

        internal void TimeoutWallClock()
        {
            if (End != APEnd.None) return;
            End = APEnd.WallClockTimeout;
            pending = null;
            Add(lastState, "실제 경과 시간 초과", "신규 행동 차단; 소유 자원 정리는 별도 확인 필요");
        }

        private static bool ValidClock(double value) => !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0;
        private static HashSet<string> AvailableKeys(APObservation state)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (APAction action in state.Available)
            {
                if (state.Targets.TryGetValue(action, out var targets))
                { foreach (string target in targets) if (!string.IsNullOrWhiteSpace(target)) keys.Add(action + "|" + target); }
                else keys.Add(action + "|@global");
            }
            return keys;
        }
        private void Add(APObservation state, string kind, string detail)
        {
            var item = new APEvent { PlaySeconds = state != null && ValidClock(state.PlaySeconds) && (!hasObservation || state.PlaySeconds >= lastPlay) ? state.PlaySeconds : lastPlay,
                ProcessingSeconds = state != null && ValidClock(state.ProcessingSeconds) && (!hasObservation || state.ProcessingSeconds >= lastProcessing) ? state.ProcessingSeconds : lastProcessing,
                Kind = kind, Detail = detail, Gold = state?.Gold, Diamonds = state?.Diamonds,
                LifetimeIncome = state?.LifetimeIncome, Score = state?.Score, WaitingPeople = state?.WaitingPeople,
                GoalOwned = state?.GoalOwned, GoalEquipped = state?.GoalEquipped, TargetId = state?.TargetId,
                TargetOwned = state?.TargetOwned, TargetEquipped = state?.TargetEquipped };
            try { EventObserved?.Invoke(item); } catch (Exception) { /* observer is non-authoritative */ }
            if (events.Count >= EventLimit) { EventLimitReached = true; return; }
            events.Add(item);
        }
    }
}

#endif
