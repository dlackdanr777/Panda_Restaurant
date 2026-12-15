using System;
using System.Collections.Generic;

namespace PandaRestaurant.Editor.QAMachine.AutoPlay
{
    // This is a decision and recording core only. It cannot start Unity, acquire a
    // profile, read game state or dispatch an action. A future owned-session
    // adapter must establish those guarantees before connecting it to gameplay.
    internal enum APAction { Collect, EquipGoal, BuyGoal, Guide, Order, Serve, Call, Clean, OpenGoalShop, SelectGoal, CloseGoalShop }
    internal enum APEnd { None, TimeLimit, UserStop, InvalidObservation }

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
        internal string TargetName;
        // Only actions currently admitted by the real-game adapter belong here.
        internal readonly List<APAction> Available = new List<APAction>();
        // Each ID belongs to this action only (for example Floor1/Table1).
        internal readonly Dictionary<APAction, List<string>> Targets = new Dictionary<APAction, List<string>>();
    }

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
    }

    /// <summary>State-dependent goal-purchase policy. No action is fabricated as available.</summary>
    internal sealed class APGoalPolicy
    {
        internal APDecision Choose(APObservation state, ISet<string> rejected = null)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            APDecision Pick(APAction action, string reason)
            {
                if (!state.Available.Contains(action)) return null;
                // The original core tests and global actions have no target map.
                // Real adapters must provide explicit IDs for targeted actions.
                if (!state.Targets.TryGetValue(action, out var targets)) targets = new List<string> { "@global" };
                foreach (string target in targets)
                {
                    if (string.IsNullOrWhiteSpace(target)) continue;
                    var result = new APDecision { Action = action, TargetId = target, Reason = reason };
                    if (rejected == null || !rejected.Contains(result.Key)) return result;
                }
                return null;
            }
            // Goal purchase/equipment are only considered with an explicit known
            // state; null means unobserved, not false.
            return Pick(APAction.Collect, "수거 가능한 수입이 있음")
                ?? (state.GoalOwned == true && state.GoalEquipped == false ? Pick(APAction.EquipGoal, "목표 가구를 보유했고 배치할 수 있음") : null)
                ?? (state.GoalOwned == false ? Pick(APAction.BuyGoal, "목표 가구의 구매 조건이 충족됨") : null)
                ?? Pick(APAction.SelectGoal, "상점에서 목표 가구를 선택할 수 있음")
                ?? Pick(APAction.OpenGoalShop, "목표 가구를 확인하기 위해 상점을 열 수 있음")
                ?? Pick(APAction.CloseGoalShop, "가구 확인을 마치고 영업으로 돌아감")
                ?? Pick(APAction.Serve, "준비된 음식을 서빙할 수 있음")
                ?? Pick(APAction.Order, "손님의 주문을 받을 수 있음")
                ?? Pick(APAction.Clean, "손님을 다시 받을 수 있도록 테이블을 정리할 수 있음")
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
        private readonly APGoalPolicy policy = new APGoalPolicy();
        private readonly double limit;
        private readonly List<APEvent> events = new List<APEvent>();
        private readonly HashSet<string> rejected = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> failures = new Dictionary<string, int>(StringComparer.Ordinal);
        private HashSet<string> lastAvailable;
        private long? lastGold, lastIncome;
        private bool? lastOwned, lastEquipped;
        private string lastProgress;
        private APObservation lastState;
        private APDecision pending;
        private long nextSequence;
        private double lastPlay, lastProcessing;
        private bool hasObservation, fiveRecorded, tenRecorded;
        private const int EventLimit = 10000;

        internal APPlaySession(double limitSeconds)
        {
            if (double.IsNaN(limitSeconds) || double.IsInfinity(limitSeconds) || limitSeconds <= 0 || limitSeconds > 1800)
                throw new ArgumentOutOfRangeException(nameof(limitSeconds));
            limit = limitSeconds;
        }
        internal APEnd End { get; private set; }
        internal bool EventLimitReached { get; private set; }
        internal IReadOnlyList<APEvent> Events => events;
        internal bool HasPendingAction => pending != null;
        internal APObservation LastObservation => lastState;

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
            if (hasObservation && (lastGold != state.Gold || lastIncome != state.LifetimeIncome
                || lastOwned != state.GoalOwned || lastEquipped != state.GoalEquipped
                || !lastAvailable.SetEquals(AvailableKeys(state)))) rejected.Clear();
            lastGold = state.Gold; lastIncome = state.LifetimeIncome;
            lastOwned = state.GoalOwned; lastEquipped = state.GoalEquipped;
            lastAvailable = AvailableKeys(state);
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
            pending = policy.Choose(state, excluded);
            if (pending == null) return null;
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
            if (success) rejected.Clear();
            else { rejected.Add(pending.Key); failures.TryGetValue(pending.Key, out int count); failures[pending.Key] = count + 1; }
            pending = null;
            return true;
        }

        internal void Stop(APObservation state)
        {
            if (End != APEnd.None) return;
            End = APEnd.UserStop;
            pending = null;
            Add(state ?? lastState, "사용자 중단", "신규 행동 차단; 자원 정리는 별도 확인 필요");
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
            if (events.Count >= EventLimit) { EventLimitReached = true; return; }
            events.Add(new APEvent { PlaySeconds = state != null ? state.PlaySeconds : lastPlay,
                ProcessingSeconds = state != null ? state.ProcessingSeconds : lastProcessing,
                Kind = kind, Detail = detail, Gold = state?.Gold, Diamonds = state?.Diamonds,
                LifetimeIncome = state?.LifetimeIncome, Score = state?.Score, WaitingPeople = state?.WaitingPeople,
                GoalOwned = state?.GoalOwned, GoalEquipped = state?.GoalEquipped });
        }
    }
}
