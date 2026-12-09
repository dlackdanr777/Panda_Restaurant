#if UNITY_EDITOR
using System;

namespace PandaRestaurant.Editor.QAMachine
{
    // Pure per-run ownership gate. No process, singleton, profile, transport or Unity mutation.
    public sealed class QAEconomyCenterRunContext
    {
        public sealed class Admission
        {
            public readonly bool ProjectMatches, NormalEditor, NonPlay, CompilationReady, OtherQaIdle, MemoryOnly, ContentReady, WorkspaceSafe;
            public Admission(bool projectMatches, bool normalEditor, bool nonPlay, bool compilationReady,
                bool otherQaIdle, bool memoryOnly, bool contentReady, bool workspaceSafe)
            {
                ProjectMatches = projectMatches; NormalEditor = normalEditor; NonPlay = nonPlay;
                CompilationReady = compilationReady; OtherQaIdle = otherQaIdle; MemoryOnly = memoryOnly;
                ContentReady = contentReady; WorkspaceSafe = workspaceSafe;
            }
        }
        readonly object owner;
        public string RunId { get; }
        public string RequestSource { get; }
        public string Phase { get; private set; } = "CREATED";
        public bool EntryClosed { get; private set; }
        public int ProfileAttempts { get; private set; }
        public int CleanupAttempts { get; private set; }
        public bool Ended => Phase == "FINISHED";
        public string StopReason { get; private set; }

        public QAEconomyCenterRunContext(object owner, string runId, string requestSource)
        {
            this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
            if (string.IsNullOrWhiteSpace(runId)) throw new ArgumentException("Explicit run ID is required.", nameof(runId));
            if (requestSource != "UserButton" && requestSource != "DevelopmentInvocation")
                throw new ArgumentException("An explicit button/development request is required.", nameof(requestSource));
            RunId = runId; RequestSource = requestSource;
        }
        public bool Owns(object candidate) => ReferenceEquals(candidate, owner);
        public bool TryClaim(object candidate, Admission admission, out string reason)
        {
            reason = null;
            if (!Owns(candidate)) reason = "Owner mismatch.";
            else if (Phase != "CREATED" || EntryClosed) reason = "This run was already claimed or closed.";
            else if (admission == null) reason = "Admission snapshot is missing.";
            else if (!admission.ProjectMatches) reason = "Current project differs.";
            else if (!admission.NormalEditor) reason = "Normal Editor is required; batch ownership is a separate path.";
            else if (!admission.NonPlay) reason = "Play or Play transition is active.";
            else if (!admission.CompilationReady) reason = "Compilation/import is not ready.";
            else if (!admission.OtherQaIdle) reason = "Another QA execution is active.";
            else if (!admission.MemoryOnly) reason = "Owned memory destination is not confirmed.";
            else if (!admission.ContentReady) reason = "Current SDK/content check evidence is not ready.";
            else if (!admission.WorkspaceSafe) reason = "Workspace/session safety gate is not ready.";
            if (reason != null) return false;
            Phase = "WORKSPACE_BEFORE"; return true;
        }
        public bool TryEnterProfile(object candidate)
        {
            if (!Owns(candidate) || EntryClosed || Phase != "WORKSPACE_BEFORE" || ProfileAttempts != 0) return false;
            ProfileAttempts++; Phase = "OBSERVATION"; return true;
        }
        public bool BeginCleanup(object candidate, string reason)
        {
            if (!Owns(candidate) || Ended || Phase == "CLEANUP") return false;
            EntryClosed = true; StopReason = reason; CleanupAttempts++; Phase = "CLEANUP"; return true;
        }
        public bool CompleteCleanup(object candidate)
        {
            if (!Owns(candidate) || Phase != "CLEANUP") return false;
            Phase = "FINISHED"; return true;
        }
    }
}
#endif
