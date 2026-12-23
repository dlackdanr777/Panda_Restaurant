#if UNITY_EDITOR
// Explicit diagnostic build entries reuse the same settings/scene/service scope.
internal static class AP01QaDiagnosticBuild
{
    public static void BuildCandidates() => AP01QaWindowsBuild.BuildDiagnostic("PANDA_QA_INTERNAL_CANDIDATE_DIAGNOSTICS");
    public static void BuildPolicyComparison() => AP01QaWindowsBuild.BuildDiagnostic("PANDA_QA_POLICY_COMPARE_DIAGNOSTICS");
    public static void BuildReplayDiagnostic() => AP01QaWindowsBuild.BuildDiagnostic("PANDA_QA_REPLAY_DIAGNOSTICS");
    public static void BuildExperimentalActions() => AP01QaWindowsBuild.BuildDiagnostic("PANDA_QA_EXPERIMENTAL_ACTIONS");
}
#endif