#if UNITY_EDITOR
using System;

namespace Muks.Tween
{
    // Dependency points from the reusable Tween assembly to handlers provided
    // by Assembly-CSharp; no reference to game assemblies is required here.
    // Normal games do not install this bridge. AP must install every handler
    // before its owner registry can create a Tween or a wait.
    public static class APTweenEditorBridge
    {
        public delegate bool EnterUpdateHandler(TweenData tween, out int scopeId);
        private static EnterUpdateHandler enterUpdate;
        private static Action<int> exitUpdate, failedUpdate;
        private static Action<TweenWait> stopWait, completeWait;
        public static bool IsInstalled => enterUpdate != null && exitUpdate != null && failedUpdate != null
            && stopWait != null && completeWait != null;

        public static bool TryInstall(EnterUpdateHandler enter, Action<int> exit, Action<int> failed,
            Action<TweenWait> stop, Action<TweenWait> complete)
        {
            if (enter == null || exit == null || failed == null || stop == null || complete == null) return false;
            if (IsInstalled)
                return enterUpdate == enter && exitUpdate == exit && failedUpdate == failed
                    && stopWait == stop && completeWait == complete;
            // A partially installed set is never silently replaced.
            if (enterUpdate != null || exitUpdate != null || failedUpdate != null || stopWait != null || completeWait != null)
                return false;
            enterUpdate = enter; exitUpdate = exit; failedUpdate = failed; stopWait = stop; completeWait = complete;
            return true;
        }

        internal static bool TryEnterUpdate(TweenData tween, out int scopeId)
        {
            scopeId = 0;
            // Called only by a component already marked AP-bound. An absent
            // or partially installed bridge must not run that component.
            if (!IsInstalled) return false;
            return enterUpdate(tween, out scopeId);
        }
        internal static void ExitUpdate(int scopeId)
        {
            if (scopeId == 0) return;
            if (!IsInstalled) throw new InvalidOperationException("AP Tween bridge lost during update.");
            exitUpdate(scopeId);
        }
        internal static void FailUpdate(int scopeId)
        {
            if (scopeId == 0) return;
            if (!IsInstalled) throw new InvalidOperationException("AP Tween bridge lost during update.");
            failedUpdate(scopeId);
        }
        internal static void StopOwnedWait(TweenWait wait)
        {
            if (!IsInstalled) throw new InvalidOperationException("AP wait bridge is not installed.");
            stopWait(wait);
        }
        internal static void CompleteOwnedWait(TweenWait wait)
        {
            if (!IsInstalled) throw new InvalidOperationException("AP wait bridge is not installed.");
            completeWait(wait);
        }
    }
}
#endif
