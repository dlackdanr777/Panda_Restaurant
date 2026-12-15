using System;

namespace PandaRestaurant.Editor.QAMachine.AutoPlay
{
    // Contract only: the actual Stage1 owner, its offline fence and its cleanup
    // have not yet been implemented or verified. Never adapt an existing user's
    // manual session merely because it happens to be a memory Play session.
    internal interface IAPOwnedGameBridge
    {
        bool IsExactOwnedSession();
        APObservation Observe();
        bool Dispatch(APDecision decision, out string detail);
        void CloseOwnedSession();
    }

    internal enum APRunnerEnd { None, Complete, UserStop, OwnershipLost, ObservationFailure, DispatchException, CleanupFailure }

    internal sealed class APOwnedRunner
    {
        private readonly IAPOwnedGameBridge bridge;
        private readonly APPlaySession session;
        private readonly Action beforeOwnedClose;
        private bool closed;
        internal APRunnerEnd End { get; private set; }
        internal string Detail { get; private set; }
        internal APPlaySession Session => session;

        internal APOwnedRunner(IAPOwnedGameBridge bridge, double playLimitSeconds, Action beforeOwnedClose = null)
        {
            this.bridge = bridge ?? throw new ArgumentNullException(nameof(bridge));
            this.beforeOwnedClose = beforeOwnedClose;
            session = new APPlaySession(playLimitSeconds);
        }

        internal void Tick()
        {
            if (End != APRunnerEnd.None) return;
            try
            {
                if (!bridge.IsExactOwnedSession()) { Finish(APRunnerEnd.OwnershipLost, "세션 소유권 미확인", false); return; }
                var observation = bridge.Observe();
                var decision = session.Observe(observation);
                if (session.End == APEnd.InvalidObservation) { Finish(APRunnerEnd.ObservationFailure, "관측 시간 오류", true); return; }
                if (session.End == APEnd.TimeLimit) { Finish(APRunnerEnd.Complete, "플레이 시간 종료", true); return; }
                if (decision == null) return;
                // Observation and action must target the same owned session.
                if (!bridge.IsExactOwnedSession()) { Finish(APRunnerEnd.OwnershipLost, "행동 직전 소유권 변경", false); return; }
                bool accepted;
                string detail;
                try { accepted = bridge.Dispatch(decision, out detail); }
                catch (Exception error) { Finish(APRunnerEnd.DispatchException, error.GetType().Name, true); return; }
                session.Complete(decision.Sequence, accepted, detail, observation);
            }
            catch (Exception error) { Finish(APRunnerEnd.ObservationFailure, error.GetType().Name, true); }
        }

        internal void Stop()
        {
            if (End != APRunnerEnd.None) return;
            session.Stop(null); // Latch before touching any cleanup callback.
            Finish(APRunnerEnd.UserStop, "사용자 중단", true);
        }

        private void Finish(APRunnerEnd end, string detail, bool closeIfOwned)
        {
            if (End != APRunnerEnd.None) return;
            End = end; Detail = detail;
            if (!closeIfOwned || closed) return;
            try
            {
                if (!bridge.IsExactOwnedSession()) { End = APRunnerEnd.OwnershipLost; Detail = "정리 전 소유권 미확인"; return; }
                beforeOwnedClose?.Invoke();
                closed = true;
                bridge.CloseOwnedSession();
            }
            catch (Exception error) { End = APRunnerEnd.CleanupFailure; Detail = error.GetType().Name; }
        }
    }
}
