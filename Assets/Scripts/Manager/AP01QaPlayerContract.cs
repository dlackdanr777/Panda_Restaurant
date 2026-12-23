#if PANDA_QA_PLAYER
using System;
using System.Collections.Generic;

// A pure, fail-closed design contract only. It does not install an SDK fence,
// intercept file access, initialise the game, or approve a Player for launch.
// The symbol is intentionally not enabled by project settings in AP-01Q.
internal sealed class AP01QaPlayerContract
{
    internal enum Decision
    {
        Allowed, InvalidConfiguration, DuplicateRun, OwnerMismatch,
        RunMismatch, ProfileMismatch, Stopped, InvalidMemoryEntry,
        ServiceForbidden, FallbackForbidden, PlayerProtectionUnverified
    }

    // Created here, not accepted from a live account or an imported save.
    internal sealed class SyntheticProfile
    {
        internal string RunId { get; }
        internal string ProfileId { get; }
        private SyntheticProfile(string runId, string profileId) { RunId = runId; ProfileId = profileId; }
        internal static SyntheticProfile Create(string runId) => new SyntheticProfile(runId, Guid.NewGuid().ToString("N"));
    }

    // Exact object identity matters; an equal run ID is not an ownership token.
    internal sealed class OwnerToken { internal OwnerToken() { } }

    internal sealed class Configuration
    {
        internal string RunId { get; }
        internal string BuildSha256 { get; }
        internal string ContentSha256 { get; }
        internal string GoalId { get; }
        internal int Seed { get; }
        internal double DurationSeconds { get; }

        internal Configuration(string runId, string buildSha256, string contentSha256,
            string goalId, int seed, double durationSeconds)
        {
            RunId = runId; BuildSha256 = buildSha256; ContentSha256 = contentSha256;
            GoalId = goalId; Seed = seed; DurationSeconds = durationSeconds;
        }
    }

    private static readonly object usedIdsLock = new object();
    private static readonly HashSet<string> usedRunIds = new HashSet<string>(StringComparer.Ordinal);
    private readonly object sync = new object();
    private readonly Dictionary<string, byte[]> memory = new Dictionary<string, byte[]>(StringComparer.Ordinal);
    private readonly OwnerToken owner = new OwnerToken();
    private int totalBytes;
    private bool stopped;
    internal Configuration Config { get; }
    internal SyntheticProfile Profile { get; }
    internal OwnerToken Owner => owner;

    private AP01QaPlayerContract(Configuration config)
    {
        Config = config;
        Profile = SyntheticProfile.Create(config.RunId);
    }

    // Allowed means only that the in-memory contract was created. Hash syntax
    // does not establish build identity, and this is never launch approval.
    internal static Decision TryCreate(Configuration config, out AP01QaPlayerContract session)
    {
        session = null;
        if (config == null || !Guid.TryParseExact(config.RunId, "N", out Guid id)
            || id == Guid.Empty || !string.Equals(id.ToString("N"), config.RunId, StringComparison.Ordinal)
            || !IsHash(config.BuildSha256) || !IsHash(config.ContentSha256)
            || !IsSimpleKey(config.GoalId) || double.IsNaN(config.DurationSeconds)
            || double.IsInfinity(config.DurationSeconds) || config.DurationSeconds <= 0 || config.DurationSeconds > 3600)
            return Decision.InvalidConfiguration;
        lock (usedIdsLock)
        {
            if (!usedRunIds.Add(config.RunId)) return Decision.DuplicateRun;
            // Never reuse an ID even if constructing the session fails.
            session = new AP01QaPlayerContract(config);
        }
        return Decision.Allowed;
    }

    private static bool IsHash(string value)
    {
        if (value == null || value.Length != 64) return false;
        foreach (char c in value)
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
        return true;
    }

    private static bool IsSimpleKey(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 96) return false;
        foreach (char c in value)
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_' || c == '-')) return false;
        return true;
    }

    private Decision Check(OwnerToken candidate, string runId, SyntheticProfile profile)
    {
        if (stopped) return Decision.Stopped;
        if (!ReferenceEquals(owner, candidate)) return Decision.OwnerMismatch;
        if (!string.Equals(Config.RunId, runId, StringComparison.Ordinal)) return Decision.RunMismatch;
        if (!ReferenceEquals(Profile, profile) || !string.Equals(Profile.RunId, runId, StringComparison.Ordinal)) return Decision.ProfileMismatch;
        return Decision.Allowed;
    }

    // A liveness query only; it does not approve Player initialization.
    internal bool IsCurrentOwner(OwnerToken candidate, string runId, SyntheticProfile profile)
    {
        lock (sync) return Check(candidate, runId, profile) == Decision.Allowed;
    }

    // This is an isolated byte store, not the game's existing backend adapter.
    // It cannot fall back to PlayerPrefs, disk, SDK, or an account.
    internal Decision WriteMemory(OwnerToken candidate, string runId, SyntheticProfile profile, string key, byte[] value)
    {
        lock (sync)
        {
            Decision decision = Check(candidate, runId, profile);
            if (decision != Decision.Allowed) return decision;
            if (!IsSimpleKey(key) || value == null || value.Length > 65536) return Decision.InvalidMemoryEntry;
            int previous = memory.TryGetValue(key, out byte[] old) ? old.Length : 0;
            if (old == null && memory.Count >= 256) return Decision.InvalidMemoryEntry;
            if ((long)totalBytes - previous + value.Length > 1048576) return Decision.InvalidMemoryEntry;
            byte[] copy = (byte[])value.Clone();
            memory[key] = copy;
            totalBytes = totalBytes - previous + copy.Length;
            return Decision.Allowed;
        }
    }

    internal Decision ReadMemory(OwnerToken candidate, string runId, SyntheticProfile profile, string key, out byte[] value)
    {
        lock (sync)
        {
            value = null;
            Decision decision = Check(candidate, runId, profile);
            if (decision != Decision.Allowed) return decision;
            if (!IsSimpleKey(key) || !memory.TryGetValue(key, out byte[] stored)) return Decision.InvalidMemoryEntry;
            value = (byte[])stored.Clone();
            return Decision.Allowed;
        }
    }

    internal Decision Stop(OwnerToken candidate, string runId, SyntheticProfile profile)
    {
        lock (sync)
        {
            Decision decision = Check(candidate, runId, profile);
            if (decision != Decision.Allowed) return decision;
            stopped = true;
            memory.Clear();
            totalBytes = 0;
            return Decision.Allowed;
        }
    }

    // An adapter may use these decisions to reject requests. These methods do
    // not intercept existing game/SDK APIs or prove those APIs are unreachable.
    internal Decision RequestExternalService() => Decision.ServiceForbidden;
    internal Decision RequestOrdinaryGameFallback() => Decision.FallbackForbidden;

    // The build check detects accidental output/configuration mismatches; its
    // local manifest is not signed and is not a malicious-tampering boundary.
#if !UNITY_EDITOR
    private bool verifiedBuild;
    private AP01PlayerMemorySession readySession;

    // Historical observation only; it does not assert current file integrity or authenticity.
    internal bool BuildEvidenceMatchedAtStartup => verifiedBuild;

    internal Decision VerifyBuildPreconditions()
    {
        if (stopped || verifiedBuild) return Decision.PlayerProtectionUnverified;
        if (!AP01QaBuildEvidence.Verify(Config)) return Decision.PlayerProtectionUnverified;
        verifiedBuild = true;
        return Decision.Allowed;
    }

    internal Decision BuildPreconditionsDecision()
        => !stopped && verifiedBuild ? Decision.Allowed : Decision.PlayerProtectionUnverified;

    internal Decision BindReadyMemorySession(AP01PlayerMemorySession session)
    {
        if (BuildPreconditionsDecision() != Decision.Allowed || readySession != null ||
            session == null || !session.IsPreparedFor(this)) return Decision.PlayerProtectionUnverified;
        readySession = session;
        return Decision.Allowed;
    }

    internal Decision GameInitializationDecision()
        => BuildPreconditionsDecision() == Decision.Allowed && readySession != null && readySession.IsPreparedFor(this)
            ? Decision.Allowed : Decision.PlayerProtectionUnverified;
#else
    internal Decision BuildPreconditionsDecision() => Decision.PlayerProtectionUnverified;
    internal Decision GameInitializationDecision() => Decision.PlayerProtectionUnverified;
#endif
}
#endif
