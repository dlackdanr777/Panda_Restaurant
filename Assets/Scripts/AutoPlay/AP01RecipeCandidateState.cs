#if PANDA_QA_PLAYER && !UNITY_EDITOR
namespace PandaRestaurant.Editor.QAMachine.AutoPlay
{
    // Dispatch and observations remain distinct; no retry after an uncertain invocation.
    internal sealed class AP01RecipeCandidateState
    {
        internal readonly string TargetId;
        internal readonly int Price;
        internal bool OpenRequestObserved { get; private set; }
        internal bool OwnedViewPushObserved { get; private set; }
        internal bool OwnedViewReadyObserved { get; private set; }
        internal bool StopLatched { get; private set; }
        internal bool PurchaseRequested { get; private set; }
        internal long? GoldBefore { get; private set; }
        internal long? GoldAfter { get; private set; }
        internal bool? OwnedAfter { get; private set; }
        internal bool InvocationReturned { get; private set; }
        internal bool CleanupRequested { get; set; }
        internal bool CleanupObserved { get; set; }
        internal bool ShortcutCancelled { get; private set; }
        internal string CleanupDetail { get; private set; }
        internal AP01RecipeCandidateState(string targetId, int price) { TargetId=targetId; Price=price; }
        internal void ObserveOpenRequest() { OpenRequestObserved = true; }
        internal void ObserveOwnedViewPush() { if (OpenRequestObserved) OwnedViewPushObserved = true; }
        internal void ObserveOwnedViewReady() { if (OpenRequestObserved && OwnedViewPushObserved) OwnedViewReadyObserved = true; }
        internal void ObserveShortcutCancelled() { ShortcutCancelled = true; }
        internal void NoteCleanup(string detail) { CleanupDetail = detail; }
        internal void BeginStop() { StopLatched = true; }
        internal bool TryClaim(bool ownedSession, bool selectedTarget, bool alreadyOwned, bool eligible, int currentPrice, long currentGold)
        {
            if (StopLatched || !OpenRequestObserved || !OwnedViewPushObserved || !OwnedViewReadyObserved || PurchaseRequested || !ownedSession || !selectedTarget || alreadyOwned || !eligible || Price < 0 || currentPrice != Price || currentGold < Price) return false;
            PurchaseRequested = true; GoldBefore = currentGold; return true;
        }
        internal void RecordAfter(bool ownerStillValid, bool invocationReturned, long currentGold, bool ownedAfter)
        {
            if (!PurchaseRequested) return;
            InvocationReturned = invocationReturned;
            if (!ownerStillValid) return;
            GoldAfter = currentGold; OwnedAfter = ownedAfter;
        }
    }
}
#endif
