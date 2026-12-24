#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;

namespace PandaRestaurant.Editor.QAMachine.AutoPlay
{
    // The Player bridge must prove its own owned session and protection before
    // observation, action and cleanup. A memory session alone is not ownership.
    internal interface IAPOwnedGameBridge
    {
        bool IsExactOwnedSession();
        APObservation Observe();
        bool Dispatch(APDecision decision, out string detail);
        void CloseOwnedSession();
    }
    internal interface IAPOwnedTransientInput
    {
        void ReleaseOwnedInput();
    }
    // The bridge may own an asynchronously closing view. Returning false is
    // only a pending observation; it is never proof that cleanup succeeded.
    internal interface IAPOwnedAsyncCleanup
    {
        bool TryPrepareOwnedClose(out string detail);
    }
    // Active-list removal alone does not mean the hiding animation finished.
    // Missing observations fail closed.
    internal static class APOwnedViewReadiness
    {
        internal static bool IsReady(bool? shortcutOpen, bool? adminDisappeared, bool? navigationSettled)
            => shortcutOpen == false && adminDisappeared == true && navigationSettled == true;
    }
    // Evidence for exactly the two UI pushes issued by one owned shortcut.
    // Unexpected navigation activity revokes permission to pop either view.
    internal sealed class APOwnedFurnitureLease
    {
        private int events;
        private int stage; // 0 shortcut, 1 admin, 2 furniture, 3 furniture popped, 4 admin popped
        private bool invalid;
        internal void OnNavigationChanged() { if (stage == 4) return; if (events == int.MaxValue) invalid = true; else events++; }
        internal bool AdminPushed(bool pushed, bool exactTop, int count)
        {
            if (invalid || stage != 0 || events != 1 || !pushed || !exactTop || count != 1) { invalid = true; return false; }
            stage = 1; return true;
        }
        internal bool CanPushDetail(bool exactTop, int count) => !invalid && stage == 1 && events == 1 && exactTop && count == 1;
        internal bool DetailPushed(bool exactTop, int count)
        {
            if (invalid || stage != 1 || events != 2 || !exactTop || count != 2) { invalid = true; return false; }
            stage = 2; return true;
        }
        internal bool CanPopDetail(bool exactTop, int count) => !invalid && stage == 2 && events == 2 && exactTop && count == 2;
        internal bool DetailPopped(bool exactTop, int count)
        {
            if (invalid || stage != 2 || events != 3 || !exactTop || count != 1) { invalid = true; return false; }
            stage = 3; return true;
        }
        internal bool CanPopAdmin(bool exactTop, int count) => !invalid && exactTop && count == 1 &&
            ((stage == 1 && events == 1) || (stage == 3 && events == 3));
        internal bool AdminPopped(int count)
        {
            if (invalid || count != 0 || !((stage == 1 && events == 2) || (stage == 3 && events == 4)))
            { invalid = true; return false; }
            stage = 4; return true;
        }
        internal bool CanFinalize(int count) => !invalid &&
            ((stage == 0 && count == 0 && events == 0) || (stage == 4 && (events == 2 || events == 4)));
        internal string Describe() => "stage=" + stage + ", events=" + events + ", invalid=" + invalid;
        internal void Revoke() { invalid = true; }
    }

    internal enum APRunnerEnd { None, Complete, UserStop, OwnershipLost, ObservationFailure, DispatchException, CleanupFailure, WallClockTimeout,
        ReplayTraceFinished, ReplayDiverged }

    internal sealed class APOwnedRunner
    {
        private readonly IAPOwnedGameBridge bridge;
        private readonly APPlaySession session;
        private readonly Action beforeOwnedClose;
        private readonly Action<string> phaseTrace;
        private readonly double playLimitSeconds;
        private readonly APReplayPolicy replayPolicy;
        private readonly Func<double> cleanupClock;
        private readonly AP01TerminationConditions termination;
        // The supervisor's cooperative Stop grace is at least 15s. This
        // in-process bound leaves nominal reporting/exit time; delayed Stop
        // delivery or a stalled main thread still need the external watchdog.
        private const double CleanupLimitSeconds = 8;
        private const double CleanupPollSeconds = 0.05;
        private const int CleanupAttemptLimit = 512;
        private bool closed, nearLimitRecorded;
        private double cleanupStart;
        private double lastCleanupAttempt = double.NegativeInfinity;
        private int cleanupAttempts;
        private Exception initialCleanupError;
        internal bool CleanupPending { get; private set; }
        internal APRunnerEnd End { get; private set; }
        internal string Detail { get; private set; }
        internal APPlaySession Session => session;

        internal APOwnedRunner(IAPOwnedGameBridge bridge, double playLimitSeconds, Action beforeOwnedClose = null, IAPDecisionPolicy decisionPolicy = null, Action<string> phaseTrace = null, Func<double> cleanupClock = null, AP01TerminationConditions termination = null)
        {
            this.bridge = bridge ?? throw new ArgumentNullException(nameof(bridge));
            this.beforeOwnedClose = beforeOwnedClose;
            this.phaseTrace = phaseTrace;
            this.cleanupClock = cleanupClock ?? (() => (double)System.Diagnostics.Stopwatch.GetTimestamp() / System.Diagnostics.Stopwatch.Frequency);
            this.playLimitSeconds = playLimitSeconds;
            this.termination = termination;
            replayPolicy = decisionPolicy as APReplayPolicy;
            session = new APPlaySession(playLimitSeconds, decisionPolicy);
        }

        internal void Tick()
        {
            if (CleanupPending) { ContinueCleanup(); return; }
            if (End != APRunnerEnd.None) return;
            try
            {
                if (!bridge.IsExactOwnedSession()) { Finish(APRunnerEnd.OwnershipLost, "세션 소유권 미확인", false); return; }
                var observation = bridge.Observe()?.Snapshot();
                // Goals observe the same owned game state before another policy
                // choice. They never modify a score, candidate or game value.
                if (termination != null && termination.Evaluate(observation))
                {
                    session.CompleteConfiguredGoal(observation, termination.Outcome);
                    Finish(APRunnerEnd.Complete, termination.Outcome == "TARGET_REACHED" ? "설정한 종료 조건 달성" : "최대 관찰 시간 도달 · 목표 미달", true);
                    return;
                }
                if (!nearLimitRecorded && observation != null && !double.IsNaN(observation.PlaySeconds) && !double.IsInfinity(observation.PlaySeconds)
                    && observation.PlaySeconds >= Math.Max(0, playLimitSeconds - 5))
                { nearLimitRecorded = true; Trace("time_limit_near"); }
                var decision = session.Observe(observation);
                if (replayPolicy != null && replayPolicy.Terminal)
                { Finish(replayPolicy.TraceReached ? APRunnerEnd.ReplayTraceFinished : APRunnerEnd.ReplayDiverged, replayPolicy.Detail, true); return; }
                if (session.End == APEnd.InvalidObservation) { Finish(APRunnerEnd.ObservationFailure, "관측 시간 오류", true); return; }
                if (session.End == APEnd.TimeLimit)
                {
                    Trace("time_limit_reached");
                    if (replayPolicy != null) { replayPolicy.StopAtPlayTimeLimit(); Finish(APRunnerEnd.ReplayDiverged, replayPolicy.Detail, true); }
                    else Finish(APRunnerEnd.Complete, "플레이 시간 종료", true);
                    return;
                }
                if (decision == null) return;
                // Observation and action must target the same owned session.
                if (!bridge.IsExactOwnedSession()) { Finish(APRunnerEnd.OwnershipLost, "행동 직전 소유권 변경", false); return; }
                bool accepted;
                string detail;
                try { accepted = bridge.Dispatch(decision, out detail); }
                catch (Exception error) { Finish(APRunnerEnd.DispatchException, error.GetType().Name, true); return; }
                session.Complete(decision.Sequence, accepted, detail, observation);
                if (replayPolicy != null)
                {
                    replayPolicy.ObserveDispatch(decision, accepted);
                    if (replayPolicy.Terminal)
                        Finish(replayPolicy.TraceReached ? APRunnerEnd.ReplayTraceFinished : APRunnerEnd.ReplayDiverged, replayPolicy.Detail, true);
                }
            }
            catch (Exception error) { Finish(APRunnerEnd.ObservationFailure, error.GetType().Name, true); }
        }

        internal void Stop(bool automaticTest = false)
        {
            if (End != APRunnerEnd.None) return;
            session.Stop(null, automaticTest); // Latch before touching any cleanup callback.
            Finish(APRunnerEnd.UserStop, automaticTest ? "자동 시험 중단" : "사용자 중단", true);
        }

        internal void StopForModel()
        {
            if (End != APRunnerEnd.None) return;
            termination?.RecordExternalEnd("MODEL_END");
            session.CompleteConfiguredGoal(null, "MODEL_END");
            Finish(APRunnerEnd.UserStop, "기존 심리 모델상 종료", true);
        }

        internal void AbortOwnershipLost()
            => Finish(APRunnerEnd.OwnershipLost, "자동 중단 요청 전 소유권 미확인", false);

        internal void TimeoutWallClock()
        {
            if (End != APRunnerEnd.None) return;
            session.TimeoutWallClock(); // Latch before inspecting or releasing owned resources.
            Finish(APRunnerEnd.WallClockTimeout, "실제 경과 시간 제한 초과", true);
        }

        private void Finish(APRunnerEnd end, string detail, bool closeIfOwned)
        {
            if (End != APRunnerEnd.None) return;
            End = end; Detail = detail;
            if (end == APRunnerEnd.UserStop) termination?.RecordExternalEnd("USER_STOP");
            else if (end != APRunnerEnd.Complete) termination?.RecordExternalEnd("EXECUTION_ERROR");
            if (!closeIfOwned || closed) return;
            try
            {
                if (!bridge.IsExactOwnedSession()) { End = APRunnerEnd.OwnershipLost; Detail = "정리 전 소유권 미확인"; return; }
                Trace("release_input_enter");
                try { (bridge as IAPOwnedTransientInput)?.ReleaseOwnedInput(); Trace("release_input_return"); }
                catch (Exception error) { initialCleanupError = error; Trace("release_input_failed"); }
                cleanupStart = cleanupClock();
                if (double.IsNaN(cleanupStart) || double.IsInfinity(cleanupStart)) throw new InvalidOperationException("Cleanup clock unavailable.");
                CleanupPending = true;
                ContinueCleanup();
            }
            catch (Exception error) { End = APRunnerEnd.CleanupFailure; Detail = error.GetType().Name; }
        }

        internal void ContinueCleanup()
        {
            if (!CleanupPending) return;
            try
            {
                if (!bridge.IsExactOwnedSession())
                { CleanupPending = false; End = APRunnerEnd.OwnershipLost; Detail = "비동기 정리 중 소유권 미확인"; return; }
                double now = cleanupClock();
                if (double.IsNaN(now) || double.IsInfinity(now) || now < cleanupStart ||
                    now - cleanupStart >= CleanupLimitSeconds)
                    throw new TimeoutException("Owned view cleanup not confirmed within the bounded wait.");
                if (now - lastCleanupAttempt < CleanupPollSeconds) return;
                lastCleanupAttempt = now;
                if (++cleanupAttempts > CleanupAttemptLimit)
                    throw new TimeoutException("Owned view cleanup exceeded its bounded observations.");
                if (bridge is IAPOwnedAsyncCleanup asyncCleanup && !asyncCleanup.TryPrepareOwnedClose(out string pendingDetail))
                { if (cleanupAttempts == 1) { Trace("close_prepare_pending"); if (!string.IsNullOrEmpty(pendingDetail)) Trace("close_prepare_detail:" + pendingDetail.Substring(0, Math.Min(240, pendingDetail.Length))); } return; }
                if (cleanupAttempts > 1) Trace("close_prepare_observed");
                // A save observes the state after all owned UI transitions settle.
                // Never save a slot after input release failed or on timeout.
                if (initialCleanupError == null)
                {
                    Trace("before_close_enter");
                    try { beforeOwnedClose?.Invoke(); Trace("before_close_return"); }
                    catch (Exception error) { initialCleanupError = error; Trace("before_close_failed"); }
                }
                closed = true;
                Trace("close_session_enter");
                try { bridge.CloseOwnedSession(); Trace("close_session_return"); }
                catch (Exception error) { if (initialCleanupError == null) initialCleanupError = error; Trace("close_session_failed"); }
                CleanupPending = false;
                if (initialCleanupError != null) throw initialCleanupError;
            }
            catch (Exception error)
            {
                CleanupPending = false; End = APRunnerEnd.CleanupFailure;
                Detail = error is TimeoutException ? "소유 화면 정리 시간 초과; 완료 미확인" : error.GetType().Name;
                Trace("close_prepare_failed");
            }
        }

        private void Trace(string phase) { try { phaseTrace?.Invoke(phase); } catch (Exception) { } }
    }
}

#endif
