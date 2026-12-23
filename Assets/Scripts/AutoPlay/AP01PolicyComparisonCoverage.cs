#if PANDA_QA_PLAYER && !UNITY_EDITOR && PANDA_QA_POLICY_COMPARE_DIAGNOSTICS
// Counts callbacks and observed candidates, not inferred user behavior or game success.
internal sealed class AP01PolicyComparisonCoverage
{
    internal bool Registered { get; private set; }
    internal long Calls { get; private set; }
    internal long Zero { get; private set; }
    internal long One { get; private set; }
    internal long Multiple { get; private set; }
    internal long ObservationErrors { get; private set; }
    internal long EventWriteAttempts { get; private set; }
    internal long EventWriteFailures { get; private set; }
    internal void Register() { Registered = true; }
    internal void StartCall() { Calls++; }
    internal void ObserveCount(int count) { if (count < 0) throw new System.ArgumentOutOfRangeException(nameof(count)); if (count == 0) Zero++; else if (count == 1) One++; else Multiple++; }
    internal void ObservationFailed() { ObservationErrors++; }
    internal void EventWriteResult(bool success) { EventWriteAttempts++; if (!success) EventWriteFailures++; }
}
#endif
