#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Mono.Cecil;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

// QA-copy-only, independent Player launcher. It never changes Play mode or
// touches AP01RunController's separate Editor ownership/safety gate.
[InitializeOnLoad]
internal static class AP01QaPlayerLaunchController
{
    private static string QaProject => AP01QaProjectPaths.ProjectRoot;
    private const string Exe = "PandaRestaurant-Autoplay-QA.exe";
    private const string Data = "PandaRestaurant-Autoplay-QA_Data";
    private static string Collector => Path.Combine(AP01QaProjectPaths.RuntimeToolRoot, "collect-qa-player-run.ps1");
    private const string CollectorHash = "7b06eb2f730784d2bd26ae1378768e0600f4e3bfcfca34725bfe91a1d3534b3c";
    private static string PowerShell => AP01QaProjectPaths.PowerShell;
    private static string EvidenceRoot => AP01QaProjectPaths.EvidenceRoot;
    private const string RunnerHash = "476cd8239bfe0cd986e4e576ac88b1a621e863ab925dca06386520601366c0ff";
    private const string CoreHash = "520d7d648014db2a69c50e1d66587d82ebb265a964a6623951cc7762570bbdcc";
    // Identity from the observed 600-second goal03 run. This is an accidental
    // mismatch guard, not a signature or a claim that every run will succeed.
    internal const string Goal03ObservedBuild = "91f487582ef84daeabf04636faba7e38";
    internal const string Goal03StopObservedBuild = "9211cc4cb672499ebdb3aff960b3d30c";
    private const string Goal03ObservedExeHash = "02180502294303adc9c67168b143c6a19fb8d02a8f0c7621b91b1a6b305ffce4";
    private const string Goal03ObservedManifestHash = "66d63668d6b3ef005f2b9d54c51a7604a39581a0967c2cd6d2a27f6f3fd09c0b";
    private const string Goal03StopObservedManifestHash = "01c69795ef7860955434d7963f551c83c7a0fd395f490897d12c0b47dc505987";
    internal static bool Goal03ObservedBuildIdAllowed(string buildId)
        => buildId == Goal03ObservedBuild || buildId == Goal03StopObservedBuild;
    internal static bool Goal03ObservedIdentity(string buildId, string exeHash, string manifestHash)
        => exeHash == Goal03ObservedExeHash &&
           ((buildId == Goal03ObservedBuild && manifestHash == Goal03ObservedManifestHash) ||
            (buildId == Goal03StopObservedBuild && manifestHash == Goal03StopObservedManifestHash));
    // These exact combinations record scoped observations, not signatures.
    private static readonly (string mode, string id, string exe, string manifest)[] TutorialValidatedBuilds =
        new[] { (mode: "observe", id: "a937c711f96d4f8780c48945437dfea1",
            exe: "02180502294303adc9c67168b143c6a19fb8d02a8f0c7621b91b1a6b305ffce4",
            manifest: "2c0a46d03e5fdbc88bbbd6f0b62fe6ad67fa8faf0b675dad3f3f53f7352ba6fa"),
            (mode: "observe-clean", id: "ef435ff7d59e40d790f4d6fdb863dde3",
            exe: "02180502294303adc9c67168b143c6a19fb8d02a8f0c7621b91b1a6b305ffce4",
            manifest: "be0f15a7e00d9d8a514aaad5cc3eb0efc98a8ca2ab5ccd27d66f39989e584806"),
            (mode: "observe-call", id: "d3bb882c991043dd85aadc1f37057ce0",
            exe: "02180502294303adc9c67168b143c6a19fb8d02a8f0c7621b91b1a6b305ffce4",
            manifest: "3b2851f82587e3580b87d385b868b7e52baad916364e85894678be15250b0725"),
            (mode: "observe-guide", id: "1d37789fdce64eb29a86453d7be76e3a",
            exe: "02180502294303adc9c67168b143c6a19fb8d02a8f0c7621b91b1a6b305ffce4",
            manifest: "9c676a0f93d1cfccff35e685fdbe1688054e2dd25087d9f265991b2b37768d77"),
            (mode: "observe-serve", id: "67837ec305a2464fb3eec2fe2570980f",
            exe: "02180502294303adc9c67168b143c6a19fb8d02a8f0c7621b91b1a6b305ffce4",
            manifest: "71fb9c2b8735b00391066e7d8914c1c714c0fd0b5000d82ddb6e594845cc150d"),
            (mode: "observe-cleanup", id: "98a0e5242ca3491bbc5f03f3e0f92d30",
            exe: "02180502294303adc9c67168b143c6a19fb8d02a8f0c7621b91b1a6b305ffce4",
            manifest: "45287a83f9f0303d6fa2b0e8aa13a927700210d3f7fef7d57eeebb54ce96aa8e"),
            (mode: "observe-complete", id: "46518383fc524f7f837f00d3d32006ce",
            exe: "02180502294303adc9c67168b143c6a19fb8d02a8f0c7621b91b1a6b305ffce4",
            manifest: "384cab8da4f166f5fe79d33ddd6c0aebf67d9ef0606e471b19e675c104e3a559"),
            (mode: "observe-complete", id: "27ee0fcbe64342fdbc99e14624310817",
            exe: "02180502294303adc9c67168b143c6a19fb8d02a8f0c7621b91b1a6b305ffce4",
            manifest: "f4b1c43db3fb5013e8a8ffcb1037bd790cbbe4f2dfeb1764c479ff434b4cae8e") };
    internal static bool TutorialObservationAvailable => TutorialValidatedBuilds.Length != 0;
    internal static bool TutorialBuildIdAllowed(string mode, string id) => TutorialValidatedBuilds.Any(entry => entry.mode == mode && entry.id == id);
    internal static bool TutorialBuildIdentityAllowed(string mode, string id, string exe, string manifest)
        => TutorialValidatedBuilds.Any(entry => entry.mode == mode && entry.id == id && entry.exe == exe && entry.manifest == manifest);
    private static Process process, collector, batchProcess, singleWorker;
    private static string singleIntent, singleIntentHash;
    private static string batchId, batchFolder, batchMarker;
    private static JObject batchRequest;
    // Display/report binding only. Completion still clears every live execution
    // field below; retaining this immutable snapshot grants no lease or ownership.
    private static string retainedSharedDisplayId, retainedSharedDisplayFolder;
    private static JObject retainedSharedDisplayRequest;
    private static bool batchStopRequested;
    private static double nextBatchPoll;
    // Shared with the external sequential runner. The file is permanent; only
    // the exclusive handle is released. active-run.json remains the owner record.
    private static FileStream launchLease;
    private static string runId, logPath, markerPath;
    private static bool singleStopSupported, singleStopRequested, sharedStopPending;
    private static JObject requested;
    private static JObject reservationSnapshot, completedPlayerReport;
    private static int? completedPlayerExitCode;
    private static string completedReportMismatch;
    private static bool unresolved;
    internal static string Status { get; private set; } = "실행 없음";
    internal static string LastLogPath { get; private set; }
    internal static string CollectionStatus { get; private set; } = "수집 없음";
    internal static string ConfigurationStatus { get; private set; } = "요청 조건 확인 전";
    internal static string SlotStatus { get; private set; } = "슬롯 결과 확인 전";
    internal static string LastCollectionPath { get; private set; }
    internal static string BatchProgress { get; private set; } = "반복 실행 없음";
    internal static string BatchOutcome { get; private set; } = "반복 결과 없음";
    internal static string LastBatchPath { get; private set; }
    internal static string PreviousRequestOutcome { get; private set; }
    internal static string PreviousRequestPath { get; private set; }
    // Display only. The accepted/bound immutable request is cloned without I/O;
    // callers cannot change the controller's request or claim process ownership.
    internal static JObject ActiveSharedRequestForDisplay =>
        (sharedSingleActive || sharedReviewedBatchActive) && batchRequest != null
            ? (JObject)batchRequest.DeepClone() : null;
    internal static bool Busy => process != null || collector != null || batchProcess != null || singleWorker != null || unresolved || BatchRecordExists();
    internal static bool CanRequestSingleStop
    {
        get { try {
            if (SharedSingleCandidateEnabled() && sharedSingleActive)
                return SingleRunExternalWatchdogReady() && !singleStopRequested && !sharedStopPending && SharedRequestCanSignal();
            return SingleRunExternalWatchdogReady() && singleStopSupported && !singleStopRequested && singleWorker != null && !singleWorker.HasExited && requested != null;
        } catch { return false; } }
    }
    internal static string SingleStopStatus { get; private set; } = "단일 실행 중단 확인 전";
    internal static string TutorialStatus { get; private set; } = "첫 튜토리얼 관찰 결과 없음";
    internal static bool CanRequestBatchStop
    {
        get { try { return !sharedSingleActive && (sharedReviewedBatchActive ? SharedRequestCanSignal() : batchProcess != null && !batchProcess.HasExited) && !batchStopRequested &&
            (!sharedReviewedBatchActive || (!singleStopRequested && !sharedStopPending)); } catch { return false; } }
    }

    private static bool BatchRecordExists()
    {
        try { return File.Exists(Path.Combine(QaProject, "QARuns", "active-batch.json")) ||
                     Directory.Exists(Path.Combine(QaProject, "QARuns", "active-batch.json")); }
        catch { return true; }
    }

    static AP01QaPlayerLaunchController()
    {
        // Batch import/build must not inspect or reconnect an existing run.
        if (Application.isBatchMode) return;
        if (!IsQaProject()) return;
        EditorApplication.update += Update;
        // An explicitly isolated QA visual inspection also suppresses legacy
        // auto-recovery; environment read failures fail closed for that hook.
        bool allowRecovery = false, allowSharedRecovery = false;
        try
        {
            allowRecovery = false; // Integrated tooling never enables the old direct-launch recovery route.
            allowSharedRecovery = AP01QaProjectPaths.IsIntegratedProject();
        }
        catch { }
        if (allowSharedRecovery) EditorApplication.delayCall += RecoverSharedUi;
        else if (allowRecovery) EditorApplication.delayCall += Recover;
        AssemblyReloadEvents.beforeAssemblyReload += ReleaseLaunchLease;
        EditorApplication.quitting += ReleaseLaunchLease;
    }

    internal static bool IsQaProject()
    {
        try { return AP01QaProjectPaths.IsIntegratedProject(); }
        catch { return false; }
    }

    internal static string[] AvailableBuildIds()
    {
        if (!IsQaProject()) return Array.Empty<string>();
        string root = Path.Combine(QaProject, "QABuilds");
        if (!Directory.Exists(root)) return Array.Empty<string>();
        NoReparse(root);
        return Directory.GetDirectories(root).OrderByDescending(Directory.GetLastWriteTimeUtc)
            .Where(p => { NoReparse(p); return Guid.TryParseExact(Path.GetFileName(p), "N", out var id) && id != Guid.Empty
                && id.ToString("N") == Path.GetFileName(p)
                && File.Exists(Path.Combine(p, "build-result.json")) && File.Exists(Path.Combine(p, "qa-build-evidence.json")); })
            .Select(Path.GetFileName).ToArray();
    }

    internal static bool Start(string buildId, int seed, double seconds, string goal, string policy, int loadSlot, int saveSlot, out string reason)
        => Start(buildId, seed, seconds, goal, policy, loadSlot, saveSlot, "skip", out reason);

    // The current single-run path launches Player directly from the Editor. It
    // has no independent watchdog if the game or Editor stops responding.
    // The explicit QA-only diagnostic marker merely selects the scoped
    // candidate. It is not safety evidence: all build, plan, owner, lock and
    // tool hashes below are checked independently before launch.
    internal static bool SharedSingleUiDiagnosticReady => IsQaProject();
    internal static bool DevelopmentValidationRequested { get; set; }
    // Explicit verification inputs; copied into the immutable request before launch.
    // Ordinary UI runs retain these defaults. They never modify game content.
    internal static string DevelopmentRuntimeDiagnostic { get; set; } = "none";
    internal static string DevelopmentVerificationSlotScope { get; set; } = "";
    internal static string DevelopmentChipDiagnosticInput { get; set; } = "";
    internal static string DevelopmentChipDiagnosticSha256 { get; set; } = "";
    internal static bool DevelopmentValidationEnvironmentReady => SharedSingleUiDiagnosticReady;
    internal static bool DevelopmentValidationReady => DevelopmentValidationEnvironmentReady && DevelopmentValidationRequested;
    internal static bool ExplicitHeadlessDevelopmentSmokeReady => Application.isBatchMode && IsQaProject() &&
        DevelopmentValidationEnvironmentReady &&
        Environment.GetEnvironmentVariable("PANDA_QA_HEADLESS_DEVELOPMENT_SMOKE") == "1";

    private static string managerDeathSmokeNextBuild;
    private static bool managerDeathSmokeArmUsed;
    private static bool ExactManagerDeathSmokeArgument(string key, string expected)
    {
        string[] args = Environment.GetCommandLineArgs();
        int[] at = Enumerable.Range(0, args.Length).Where(i => args[i] == key).ToArray();
        return at.Length == 1 && at[0] + 1 < args.Length && args[at[0] + 1] == expected;
    }
    private static bool ManagerDeathSmokeCallerReady(string buildId) => ExplicitHeadlessDevelopmentSmokeReady && DevelopmentValidationReady &&
        Environment.GetEnvironmentVariable("PANDA_QA_SUPPRESS_LEGACY_REQUESTS") == "1" &&
        ExactManagerDeathSmokeArgument("-qaSmokeCase", "manager-death-next30") &&
        ExactManagerDeathSmokeArgument("-qaSmokeBuildId", buildId) && ExactManagerDeathSmokeArgument("-qaSmokeSeconds", "60");
    private static bool ManagerDeathSmokePlanWithinScope(int seed, double seconds, string goal, string policy,
        int loadSlot, int saveSlot, string tutorialMode, int count, string seedMode)
        => seed == 20261215 && seconds == 60 && goal == "TABLE01_02" && policy == "goal" &&
           loadSlot == 0 && saveSlot == 0 && tutorialMode == "skip" && count == 1 && seedMode == "fixed";
    internal static bool ArmExplicitManagerDeathNextRequest(string buildId, out string reason)
    {
        reason = null;
        if (!ManagerDeathSmokeCallerReady(buildId) || !DevelopmentValidationBuildAvailable(buildId) || Busy ||
            EditorApplication.isPlayingOrWillChangePlaymode || managerDeathSmokeArmUsed || managerDeathSmokeNextBuild != null)
        { reason = "정확한 개발 전용 manager-death-next30 첫 요청 조건이 아닙니다."; return false; }
        managerDeathSmokeArmUsed = true; managerDeathSmokeNextBuild = buildId;
        return true;
    }

    // Explicit batch harness only: use the same UI state reader without enabling
    // the interactive Editor's legacy Recover hook or registering an auto-start.
    internal static bool PollExplicitHeadlessDevelopmentSmoke(out string requestId, out string reason)
    {
        requestId = null; reason = null;
        if (!ExplicitHeadlessDevelopmentSmokeReady || !DevelopmentValidationReady || EditorApplication.isPlayingOrWillChangePlaymode)
        { reason = "명시적인 QA 개발 검증 batch harness 조건이 아닙니다."; return false; }
        requestId = batchId;
        if (!EditorApplication.isCompiling && !EditorApplication.isUpdating) Update();
        return true;
    }
    // Explicit, exact-request read-only reattachment after an owned Editor
    // domain reload. Never enumerate latest intents, open a PID or start work.
    internal static bool AttachExplicitHeadlessDevelopmentSmoke(string requestId, string intentSha256, out string reason)
    {
        reason = null;
        try
        {
            if (!ExplicitHeadlessDevelopmentSmokeReady || !DevelopmentValidationReady ||
                !Guid.TryParseExact(requestId, "N", out var id) || id == Guid.Empty || id.ToString("N") != requestId ||
                intentSha256 == null || intentSha256.Length != 64 || EditorApplication.isPlayingOrWillChangePlaymode ||
                process != null || collector != null || batchProcess != null || singleWorker != null || launchLease != null || batchRequest != null)
                throw new InvalidOperationException("명시적인 새 도메인의 정확한 요청 연결 조건이 아닙니다.");
            string runs = Path.Combine(QaProject, "QARuns"), intent = Path.Combine(runs, "ui-requests", requestId + ".json");
            NoReparse(runs); NoReparse(Path.GetDirectoryName(intent)); NoReparse(intent);
            if (HashFile(intent) != intentSha256) throw new InvalidDataException("원래 UI 요청 해시 불일치");
            var request = JObject.Parse(File.ReadAllText(intent));
            var plan = ReadSharedUiBinding(request, requestId, out string folder, out string marker, out bool current);
            if (!current || plan == null || !AP01SharedUiReservation.MatchesCurrentRequest(request, requestId) ||
                (string)request["route"] != "SHARED_SINGLE_V2" || (int?)request["runCount"] != 1 ||
                (int?)request["loadSlot"] != 0 || (int?)request["saveSlot"] != 0 ||
                !DevelopmentPlanWithinLimits(1, (double)request["seconds"], 0, 0) || !DevelopmentValidationBuildAvailable((string)request["buildId"]))
                throw new InvalidDataException("원래 요청·진행 중 예약·계획 불일치");
            foreach (string name in new[] { "recovery-in-progress.json", "supervised-recovery-in-progress.json", "release-in-progress.json", "batch-release-in-progress.json" })
                if (File.Exists(Path.Combine(runs, name)) || Directory.Exists(Path.Combine(runs, name)))
                    throw new IOException("복구 또는 해제 진행 중에는 실시간 재접속 검사를 시작하지 않습니다.");
            BindSharedUiRequest(request, requestId, folder, marker);
            Status = "정확한 원래 요청에 재접속 · 새 Player 생성 없음 · " + requestId;
            BatchProgress = "도메인 재로드 후 동일 관리자 기록 관찰"; LastBatchPath = folder;
            return true;
        }
        catch (Exception ex) { reason = ex.GetType().Name + ": " + ex.Message; return false; }
    }
    private static readonly string[] DevelopmentPersonaPolicies = { "persona-efficient", "persona-random-buy", "persona-saver", "persona-spender",
        "persona-collector", "persona-staff", "persona-active", "persona-relaxed", "persona-explorer", "persona-stress" };
    private static bool DevelopmentSlotTrialPlan(int count, double seconds, int loadSlot, int saveSlot)
        => count == 1 && seconds == 60 &&
           ((loadSlot == 0 && saveSlot >= 1 && saveSlot <= 3) || (loadSlot >= 1 && loadSlot <= 3 && saveSlot == 0) || (loadSlot == 3 && saveSlot == 3));
    internal static bool DevelopmentPlanWithinLimits(int count, double seconds, int loadSlot, int saveSlot)
        => DevelopmentSlotTrialPlan(count, seconds, loadSlot, saveSlot) ||
           (loadSlot == 0 && saveSlot == 0 &&
            (count == 1 ? seconds == 30 || seconds == 45 || seconds == 60 || seconds == 600 :
             (count == 3 || count == 10) && seconds == 30));
    internal static bool DevelopmentRequestWithinLimits(int count, double seconds, int loadSlot, int saveSlot, bool persona)
        => persona ?
            ((count == 1 && (seconds == 60 || seconds == 600) &&
              ((loadSlot == 0 && saveSlot >= 0 && saveSlot <= 3) ||
               (loadSlot >= 1 && loadSlot <= 3 && (saveSlot == 0 || saveSlot == loadSlot)))) ||
             (loadSlot == 0 && saveSlot == 0 &&
              ((count == 3 && (seconds == 60 || seconds == 600)) || (count == 10 && seconds == 60))))
           : DevelopmentPlanWithinLimits(count, seconds, loadSlot, saveSlot);
    internal static bool DevelopmentGoal05PreparationPlan(int count, double seconds, int loadSlot, int saveSlot,
        string goal, string policy, int seed, string seedMode, string tutorialMode)
        => count == 1 && seed == 20261215 && seedMode == "fixed" &&
           goal == "TABLE01_05" && policy == "goal" && tutorialMode == "skip" && saveSlot == 3 &&
           ((seconds == 1800 && (loadSlot == 0 || loadSlot == 3)) || (seconds == 600 && loadSlot == 3));
    internal static bool DevelopmentRequestForConditions(int count, double seconds, int loadSlot, int saveSlot,
        bool persona, string goal, string policy, int seed, string seedMode, string tutorialMode)
        => goal == "TABLE01_05"
            ? DevelopmentGoal05PreparationPlan(count, seconds, loadSlot, saveSlot, goal, policy, seed, seedMode, tutorialMode)
            : DevelopmentRequestWithinLimits(count, seconds, loadSlot, saveSlot, persona);
    internal static bool DevelopmentValidationBuildAvailable(string id)
    {
        try
        {
            if (!IsQaProject() || !Guid.TryParseExact(id, "N", out var parsed) || parsed == Guid.Empty || parsed.ToString("N") != id) return false;
            string resultPath = Path.Combine(QaProject, "QABuilds", id, "build-result.json");
            NoReparse(Path.GetDirectoryName(resultPath)); NoReparse(resultPath);
            var result = JObject.Parse(File.ReadAllText(resultPath));
            return (string)result["buildId"] == id && (string)result["status"] == "Succeeded" && (int?)result["errors"] == 0 &&
                result["developmentValidationBuild"]?.Type == JTokenType.Boolean && (bool)result["developmentValidationBuild"] &&
                result["playerExecutionApproved"]?.Type == JTokenType.Boolean && !(bool)result["playerExecutionApproved"] && (bool?)result["originalSettingsRestored"] == true;
        }
        catch { return false; }
    }
    private static bool SingleRunExternalWatchdogReady() => SharedSingleUiDiagnosticReady;
    private static bool SharedSingleCandidateEnabled() => SharedSingleUiDiagnosticReady;
    // The old batch worker does not attach the Player to an owned Job at
    // process creation. Keep the UI batch entry closed until a reviewed owner
    // and its crash-recovery path are connected and validated.
    private static bool BatchOwnedManagerReady() => false;
    private static bool sharedSingleActive, sharedReviewedBatchActive;
    private const string SharedSingleEntryHash = "57ea970468841f619afe5c40e4e6c7712a54d4010043589741406d3b3a44eacb";
    private const string SharedRunnerV2Hash = "078c58d965f9ce29032f301154e9e6b90b1cce0d3e4a41408ee2def8030750fc";
    private const string SharedCoreV2Hash = "a2980406903bfc50f379c033155555f5db5f578a656c8eed9e58c2fc065a3f2a";
    private const string SharedGateHash = "fd73695e225f74e7290ff3fc387f3cd7a6076c4cc8b462a592a54e393810e167";
    private const string SharedOwnerHash = "d63d1c15e0dd44c1bc8af147e1098717641d53558de6ed449dd4744fb75a55b0";
    private const string SharedUiPlanHash = "5b310ac464e0f291f40d7dba69df85e7c31f53131255f55f22212a3653c20bbd";
    private const string SharedMemoryHash = "c289899580a2e9a65ee5922fc79efbd1e83813b6664ba70bed3b95bb1338904f";
    internal static bool SingleWorkerUiReady => SingleRunExternalWatchdogReady();
    internal static bool BatchWorkerUiReady => DevelopmentValidationReady || BatchOwnedManagerReady();
    internal static bool ReviewedBatchActive => sharedReviewedBatchActive;
    // Remains closed until the common owner validates the full UI-created
    // reservation and immediate batch stop end-to-end.
    internal static bool ReviewedBatchUiReady => false;
    private const string SingleWorkerReviewedHash = "UNREVIEWED";

    internal static bool Start(string buildId, int seed, double seconds, string goal, string policy, int loadSlot, int saveSlot,
        string tutorialMode, out string reason)
    {
        reason = null;
        try
        {
            if (!SingleRunExternalWatchdogReady())
                throw new InvalidOperationException("새 공통 실행 관리자의 안전 검증이 끝나지 않아 단일 실행과 반복 실행을 시작할 수 없습니다.");
            if (SharedSingleCandidateEnabled())
                return StartSharedSingleCandidate(buildId, seed, seconds, goal, policy, loadSlot, saveSlot, tutorialMode, out reason);
            if (!IsQaProject() || Busy || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("QA 프로젝트가 아니거나 다른 실행·컴파일이 진행 중입니다.");
            if (tutorialMode != "skip" && tutorialMode != "observe" && tutorialMode != "observe-clean" && tutorialMode != "observe-call" && tutorialMode != "observe-guide" && tutorialMode != "observe-serve" && tutorialMode != "observe-cleanup" && tutorialMode != "observe-complete")
                throw new ArgumentException("지원하지 않는 튜토리얼 실행 방식입니다.");
            if (tutorialMode != "skip" && (loadSlot != 0 || saveSlot != 0))
                throw new ArgumentException("튜토리얼 관찰은 신규 임시 계정만 사용하며 슬롯은 지원하지 않습니다.");
            if (tutorialMode == "observe-complete" && (goal != "TABLE01_02" || policy != "goal" || seconds != 30d))
                throw new ArgumentException("튜토리얼 후 성장 연결은 검증된 테이블02·목표 우선·30초 조건만 지원합니다.");
            if (tutorialMode != "skip" && !TutorialBuildIdAllowed(tutorialMode, buildId))
                throw new InvalidOperationException("첫 튜토리얼 관찰은 실기 미검증 상태입니다. 검증된 빌드가 등록되기 전에는 시작할 수 없습니다.");
            if (seed < 1 || double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0 || seconds > 3600 ||
                !new[] { "TABLE01_01", "TABLE01_02", "TABLE01_03" }.Contains(goal) || !new[] { "goal", "operations", "slow" }.Contains(policy) ||
                loadSlot < 0 || loadSlot > 3 || saveSlot < 0 || saveSlot > 3) throw new ArgumentException("지원하지 않는 실행 조건입니다.");
            string exe, exeHash, manifestHash;
            VerifyBuild(buildId, loadSlot != 0 || saveSlot != 0, out exe, out exeHash, out manifestHash);
            if (tutorialMode != "skip" && !TutorialBuildIdentityAllowed(tutorialMode, buildId, exeHash, manifestHash))
                throw new InvalidOperationException("검증된 튜토리얼 관찰 빌드와 일치하지 않습니다.");
            if (goal == "TABLE01_03" && !Goal03ObservedIdentity(buildId, exeHash, manifestHash))
                throw new InvalidOperationException("테이블03 검증 빌드와 일치하지 않습니다.");
            seconds = Math.Round(seconds, 3, MidpointRounding.AwayFromZero);
            if (seconds <= 0) throw new ArgumentException("실행 시간이 너무 짧습니다.");
            string runs = Path.Combine(QaProject, "QARuns");
            string worker = Path.Combine(EvidenceRoot, "single-watchdog-prep-72a3e1ea0f0941ef8cba46852402057b", "single-owned-worker.ps1");
            foreach (string path in new[] { runs, EvidenceRoot, Path.GetDirectoryName(worker), worker, PowerShell }) NoReparse(path);
            if (HashFile(worker) != SingleWorkerReviewedHash) throw new InvalidOperationException("외부 실행기의 검토된 해시가 없습니다.");
            if (BatchRecordExists()) throw new IOException("다른 반복 실행 예약이 남아 있습니다.");
            string id = Guid.NewGuid().ToString("N"), intentRoot = Path.Combine(runs, "single-intents");
            if (!Directory.Exists(intentRoot)) Directory.CreateDirectory(intentRoot);
            NoReparse(intentRoot);
            string intentDir = Path.Combine(intentRoot, id);
            if (Directory.Exists(intentDir) || File.Exists(intentDir)) throw new IOException("실행 요청 폴더가 이미 있습니다.");
            Directory.CreateDirectory(intentDir); NoReparse(intentDir);
            var request = new JObject { ["runId"] = id, ["buildId"] = buildId, ["goalId"] = goal,
                ["durationSeconds"] = seconds, ["seed"] = seed, ["policyId"] = policy, ["policyVersion"] = SelectedPolicyVersion(buildId),
                ["buildSha256"] = exeHash, ["contentSha256"] = manifestHash,
                ["loadSlot"] = loadSlot, ["saveSlot"] = saveSlot, ["tutorialMode"] = tutorialMode };
            string intent = Path.Combine(intentDir, "request.json");
            using (var f = new FileStream(intent, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(f)) writer.Write(request.ToString());
            runId = id; requested = request; singleIntent = intent; singleIntentHash = HashFile(intent);
            string generation = Guid.NewGuid().ToString("N");
            if (!TryAcquireLaunchLease(runs)) throw new IOException("다른 QA 실행기가 사용 중입니다.");
            foreach (string name in new[] { "active-run.json", "active-batch.json", "recovery-in-progress.json", "release-in-progress.json" })
            {
                string occupied = Path.Combine(runs, name);
                if (File.Exists(occupied) || Directory.Exists(occupied)) throw new IOException("다른 실행 또는 복구 예약이 있습니다.");
            }
            RequireNoExistingQaPlayer();
            string handoff = Path.Combine(runs, "active-run.json");
            var handoffRecord = new JObject { ["runId"] = id, ["pid"] = 0, ["handoffState"] = "HANDOFF",
                ["handoffGeneration"] = generation, ["requestSha256"] = singleIntentHash, ["request"] = request.DeepClone() };
            using (var gate = new FileStream(handoff, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(gate)) { writer.Write(handoffRecord.ToString()); writer.Flush(); gate.Flush(true); }
            ReleaseLaunchLease();
            singleStopSupported = HasSingleStopReceiver(Path.Combine(Path.GetDirectoryName(exe), Data, "Managed", "Assembly-CSharp.dll"));
            singleStopRequested = false; markerPath = Path.Combine(runs, "active-run.json");
            logPath = Path.Combine(runs, id, "player.log"); LastLogPath = logPath;
            var start = new ProcessStartInfo { FileName = PowerShell, UseShellExecute = false, CreateNoWindow = true,
                Arguments = "-NoProfile -File " + Quote(worker) + " -RunId " + id + " -Generation " + generation };
            singleWorker = Process.Start(start) ?? throw new InvalidOperationException("외부 실행기를 시작하지 못했습니다.");
            Status = "외부 실행기 준비 중 · " + id; CollectionStatus = "실행기 수집 대기";
            ConfigurationStatus = "요청 조건 확인 대기"; SingleStopStatus = "Player 준비 후 중단 요청 가능";
            SlotStatus = "슬롯 결과 확인 대기"; TutorialStatus = "튜토리얼 결과 확인 대기";
            return true;
        }
        catch (Exception ex)
        {
            // A reserved or started run is retained for safe diagnosis, never killed.
            if (runId != null) unresolved = true;
            ReleaseLaunchLease();
            reason = ex.GetType().Name + ": " + ex.Message;
            Status = "시작 미완료 · " + reason;
            return false;
        }
    }

    internal static bool SharedSingleReviewedPlan(string buildId, int seed, double seconds, string goal, string policy,
        int loadSlot, int saveSlot, string tutorialMode) =>
        buildId == "27ee0fcbe64342fdbc99e14624310817" && seed == 20261215 && seconds == 600d &&
        goal == "TABLE01_02" && policy == "goal" && tutorialMode == "observe-complete" && loadSlot == 0 && saveSlot == 0;

    private static bool StartSharedSingleCandidate(string buildId, int seed, double seconds, string goal, string policy,
        int loadSlot, int saveSlot, string tutorialMode, out string reason)
        => StartSharedRequest(buildId, seed, seconds, goal, policy, loadSlot, saveSlot, tutorialMode, 1, "fixed", out reason);

    internal static bool PsychologyOptionsValid(string policy, string mode, string scenario, string riskMode)
        => (mode == "off" || mode == "on") && new[] { "base", "conservative", "positive" }.Contains(scenario) &&
           (riskMode == "continue" || riskMode == "stop-at-threshold") &&
           ((mode == "off" && scenario == "base" && riskMode == "continue") || DevelopmentPersonaPolicies.Contains(policy));

    internal static bool RuntimePsychologyAvailable(string buildId)
    {
        try
        {
            if (!Guid.TryParseExact(buildId, "N", out var id) || id == Guid.Empty || id.ToString("N") != buildId) return false;
            string path = Path.Combine(QaProject, "QABuilds", buildId, Data, "Managed", "Assembly-CSharp.dll");
            NoReparse(path);
            using (var assembly = AssemblyDefinition.ReadAssembly(path))
                return assembly.MainModule.Types.Any(t => t.Name == "AP01RuntimePsychology") &&
                    assembly.MainModule.Types.Where(t => t.Name == "AP01PlayerBootstrap").SelectMany(t => t.Methods)
                        .Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
                        .Any(i => i.OpCode.Code == Mono.Cecil.Cil.Code.Ldstr && (string)i.Operand == "-qaPsychologyMode");
        }
        catch (Exception) { return false; }
    }

    // Only adds per-request model settings to the existing shared launch path.
    // No ownership, reservation, deadline or release condition is relaxed.
    internal static bool StartWithPsychology(string buildId, int seed, double seconds, string goal, string policy,
        int loadSlot, int saveSlot, string tutorialMode, int count, string seedMode,
        string mode, string scenario, string riskMode, out string reason)
    {
        if (!PsychologyOptionsValid(policy, mode, scenario, riskMode))
        { reason = "동적 심리 ON은 10개 성향에서만 지원합니다. 모드·가정 시나리오·종료 조건을 확인하세요."; return false; }
        if (mode == "off" && scenario == "base" && riskMode == "continue")
            return count == 1 ? Start(buildId, seed, seconds, goal, policy, loadSlot, saveSlot, tutorialMode, out reason)
                : StartBatch(buildId, seed, seconds, goal, policy, count, loadSlot, saveSlot, seedMode, out reason);
        if (!DevelopmentValidationReady || tutorialMode != "skip" || !RuntimePsychologyAvailable(buildId))
        { reason = "선택한 빌드·실행 방식은 실행 중 심리 모델을 지원하지 않습니다. 기존 경로로 대신 시작하지 않습니다."; return false; }
        return StartSharedRequest(buildId, seed, seconds, goal, policy, loadSlot, saveSlot, tutorialMode, count, seedMode,
            out reason, mode, scenario, riskMode);
    }

    internal static bool ValidateTerminationConditions(JObject value, out string reason)
    {
        reason = null;
        try
        {
            string[] names = { "schemaVersion", "combination", "timeSeconds", "purchaseId", "customerCount", "goldBasis", "goldAmount", "maxObservationSeconds" };
            if (value == null || value.Count != names.Length || !names.All(n => value[n] != null) ||
                value["schemaVersion"].Type != JTokenType.Integer || (int)value["schemaVersion"] != 1 ||
                value["combination"].Type != JTokenType.String || (string)value["combination"] != "OR")
                throw new ArgumentException("종료 조건 형식이 올바르지 않습니다.");
            foreach (string name in new[] { "timeSeconds", "customerCount", "goldAmount", "maxObservationSeconds" })
                if (value[name].Type != JTokenType.Integer) throw new ArgumentException("종료 조건의 숫자는 정수여야 합니다.");
            long time = (long)value["timeSeconds"], customers = (long)value["customerCount"], amount = (long)value["goldAmount"], maximum = (long)value["maxObservationSeconds"];
            if (maximum < 1 || maximum > 3600 || time < 0 || time > maximum || customers < 0 || customers > 10000 || amount < 0 || amount > 1000000000)
                throw new ArgumentException("시간 1~3,600초, 손님 1~10,000명, Gold 1~1,000,000,000 범위를 확인하세요.");
            if (value["purchaseId"].Type != JTokenType.String || value["goldBasis"].Type != JTokenType.String ||
                !new[] { "business-income", "current-balance" }.Contains((string)value["goldBasis"]))
                throw new ArgumentException("구매 대상 또는 금액 기준이 올바르지 않습니다.");
            string purchase = (string)value["purchaseId"];
            if (purchase.Length != 0 && !System.Text.RegularExpressions.Regex.IsMatch(purchase, @"^[A-Z][A-Z0-9_]{0,63}$"))
                throw new ArgumentException("구매 상품 ID 형식이 올바르지 않습니다.");
            if (time == 0 && purchase.Length == 0 && customers == 0 && amount == 0)
                throw new ArgumentException("종료 조건을 하나 이상 선택하세요.");
            return true;
        }
        catch (Exception ex) { reason = ex.Message; return false; }
    }

    internal static bool HasTerminationCapability(string buildId)
    {
        try
        {
            if (!Guid.TryParseExact(buildId, "N", out var id) || id == Guid.Empty || id.ToString("N") != buildId) return false;
            string path = Path.Combine(QaProject, "QABuilds", buildId, Data, "Managed", "Assembly-CSharp.dll");
            NoReparse(path);
            using (var assembly = AssemblyDefinition.ReadAssembly(path))
            {
                var types = assembly.MainModule.Types;
                var boot = types.FirstOrDefault(t => t.Name == "AP01PlayerBootstrap");
                var emit = types.FirstOrDefault(t => t.Name == "AP01PlayerRunReport")?.Methods.FirstOrDefault(m => m.Name == "Emit" && m.HasBody);
                return types.Any(t => t.Name == "AP01TerminationConditions") && boot != null && emit != null &&
                    new[] { "-qaTerminationJson", "-qaSoundEnabled", "-qaRandomConfigurationSeed" }.All(value =>
                        boot.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Any(i => i.OpCode.Code == Mono.Cecil.Cil.Code.Ldstr && (string)i.Operand == value)) &&
                    new[] { "termination", "soundEnabled", "randomConfigurationSeed" }.All(name =>
                        emit.Body.Instructions.Any(i => i.OpCode.Code == Mono.Cecil.Cil.Code.Ldstr && (string)i.Operand == name)) &&
                    emit.Body.Instructions.Any(i => i.Operand is MethodReference method &&
                        method.DeclaringType.Name == "AP01TerminationConditions" && method.Name == "Snapshot");
            }
        }
        catch { return false; }
    }

    internal static bool HasIntroSkipCapability(string buildId)
    {
        if (!HasTerminationCapability(buildId)) return false;
        try
        {
            string path = Path.Combine(QaProject, "QABuilds", buildId, Data, "Managed", "Assembly-CSharp.dll");
            NoReparse(path);
            using (var assembly = AssemblyDefinition.ReadAssembly(path))
            {
                var types = assembly.MainModule.Types;
                var boot = types.FirstOrDefault(t => t.Name == "AP01PlayerBootstrap");
                var emit = types.FirstOrDefault(t => t.Name == "AP01PlayerRunReport")?.Methods.FirstOrDefault(m => m.Name == "Emit" && m.HasBody);
                return boot != null && emit != null &&
                    boot.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Any(i =>
                        i.OpCode.Code == Mono.Cecil.Cil.Code.Ldstr && (string)i.Operand == "-qaSkipIntro") &&
                    new[] { "actualSettings", "skipIntro" }.All(name => emit.Body.Instructions.Any(i =>
                        i.OpCode.Code == Mono.Cecil.Cil.Code.Ldstr && (string)i.Operand == name));
            }
        }
        catch { return false; }
    }

    internal static bool HasTestPurchaseCapability(string buildId)
    {
        try {
            string path = Path.Combine(QaProject, "QABuilds", buildId, Data, "Managed", "Assembly-CSharp.dll");
            NoReparse(path);
            using (var assembly = AssemblyDefinition.ReadAssembly(path)) {
                var types = assembly.MainModule.Types;
                var boot = types.FirstOrDefault(t => t.Name == "AP01PlayerBootstrap");
                var emit = types.FirstOrDefault(t => t.Name == "AP01PlayerRunReport")?.Methods.FirstOrDefault(m => m.Name == "Emit" && m.HasBody);
                return boot != null && emit != null && types.Any(t => t.Name == "AP01PlayerDecisionEvidence") &&
                    types.Any(t => t.Name == "AP01PlayerTestPayments") && boot.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Any(i =>
                        i.OpCode.Code == Mono.Cecil.Cil.Code.Ldstr && (string)i.Operand == "-qaTestPurchaseJson") &&
                    new[] { "actualSettings", "testPurchase" }.All(key => emit.Body.Instructions.Any(i =>
                        i.OpCode.Code == Mono.Cecil.Cil.Code.Ldstr && (string)i.Operand == key));
            }
        } catch { return false; }
    }

    private static string SelectedPolicyVersion(string buildId)
    {
        string path = Path.Combine(QaProject, "QABuilds", buildId, Data, "Managed", "Assembly-CSharp.dll");
        NoReparse(path);
        using (var assembly = AssemblyDefinition.ReadAssembly(path)) {
            var field = assembly.MainModule.Types.Single(t => t.Name == "AP01PlayerPolicies").Fields.Single(f => f.Name == "Version" && f.HasConstant);
            string version = field.Constant as string;
            if (version != "1" && version != "2") throw new InvalidDataException("지원하지 않는 빌드 성향 버전입니다.");
            return version;
        }
    }

    private static bool HasUiObservationCapability(string buildId)
    {
        try
        {
            string path = Path.Combine(QaProject, "QABuilds", buildId, Data, "Managed", "Assembly-CSharp.dll");
            NoReparse(path);
            using (var assembly = AssemblyDefinition.ReadAssembly(path))
            {
                var boot = assembly.MainModule.Types.FirstOrDefault(t => t.Name == "AP01PlayerBootstrap");
                return boot != null && new[] { "-qaExecutionPurpose", "-qaUiObservation", "-qaUiDiagnostic" }.All(value =>
                    boot.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Any(i =>
                        i.OpCode.Code == Mono.Cecil.Cil.Code.Ldstr && (string)i.Operand == value));
            }
        }
        catch { return false; }
    }

    internal static string CurrentSharedRequestId => batchId ?? retainedSharedDisplayId;
    internal static JObject CurrentSharedRequestForDisplay =>
        (batchRequest ?? retainedSharedDisplayRequest)?.DeepClone() as JObject;
    private static void RetainSharedRequestForDisplay(JObject request, string id, string folder)
    {
        retainedSharedDisplayRequest = (JObject)request.DeepClone();
        retainedSharedDisplayId = id; retainedSharedDisplayFolder = folder;
    }
    // Explicit report retry after an Editor reload. This binds only display and
    // analysis state to an exact completed request; it never reconnects a worker.
    internal static bool RebindReleasedSharedReportForDisplay(string id, string boundSettingsJson, out string reason)
    {
        reason = null;
        try
        {
            if (!IsQaProject() || Busy || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || EditorApplication.isUpdating || launchLease != null ||
                batchId != null || batchRequest != null || batchFolder != null || sharedSingleActive || sharedReviewedBatchActive)
                throw new InvalidOperationException("현재 실행·정리·컴파일이 끝난 뒤 저장된 보고서를 다시 만들 수 있습니다.");
            if (!Guid.TryParseExact(id, "N", out var parsed) || parsed == Guid.Empty || parsed.ToString("N") != id ||
                string.IsNullOrEmpty(boundSettingsJson) || boundSettingsJson.Length > 1048576)
                throw new ArgumentException("이 창에 보존된 이번 요청 ID와 설정이 없습니다.");
            if (retainedSharedDisplayId != null && retainedSharedDisplayId != id)
                throw new InvalidOperationException("다른 실행의 결과가 현재 요청으로 연결되어 있습니다. 해당 실행의 결과를 먼저 확인하세요.");
            var request = JObject.Parse(boundSettingsJson);
            if (!AP01SharedUiReservation.MatchesCurrentRequest(request, id) ||
                (retainedSharedDisplayRequest != null && !JToken.DeepEquals(retainedSharedDisplayRequest, request)))
                throw new InvalidDataException("이 창의 요청 ID·설정과 현재 보고서 결합이 일치하지 않습니다.");
            string runs = Path.Combine(QaProject, "QARuns");
            foreach (string name in new[] { "active-run.json", "active-batch.json", "recovery-in-progress.json", "supervised-recovery-in-progress.json", "release-in-progress.json", "batch-release-in-progress.json" })
                if (File.Exists(Path.Combine(runs, name)) || Directory.Exists(Path.Combine(runs, name)))
                    throw new InvalidOperationException("다른 QA 실행 또는 정리가 진행 중입니다. 현재 상태를 보존하고 보고서 재시도를 기다립니다.");
            var plan = ReadSharedUiBinding(request, id, out string folder, out _, out bool current);
            if (current || plan == null) throw new InvalidDataException("이 요청의 종료된 실행 계획을 확인하지 못했습니다.");
            string summaryPath = Path.Combine(folder, "batch-summary.json"), receiptPath = Path.Combine(folder, "batch-release.json");
            NoReparse(summaryPath); NoReparse(receiptPath);
            var summary = JObject.Parse(File.ReadAllText(summaryPath));
            var receipt = JObject.Parse(File.ReadAllText(receiptPath));
            if (!AP01SharedUiReservation.ReleasedReceiptMatches(summary, receipt, id, HashFile(summaryPath)))
                throw new InvalidDataException("이 요청의 결과와 점유 해제 영수증이 일치하지 않습니다.");
            string mismatch = CheckBatchSummary(plan, summary, request);
            if (mismatch.Length != 0) throw new InvalidDataException("종료된 요청·회차 결과 불일치: " + mismatch);
            if (Busy || batchId != null || batchRequest != null ||
                (retainedSharedDisplayId != null && retainedSharedDisplayId != id) ||
                File.Exists(Path.Combine(runs, "active-run.json")) || File.Exists(Path.Combine(runs, "active-batch.json")))
                throw new InvalidOperationException("확인 중 다른 실행 상태가 바뀌었습니다. 보고서 연결은 변경하지 않았습니다.");
            RetainSharedRequestForDisplay(request, id, folder);
            LastBatchPath = folder;
            reason = "저장된 이번 요청의 종료·해제 기록을 확인했습니다. 게임 재실행 없이 보고서를 다시 만듭니다.";
            return true;
        }
        catch (Exception ex) { reason = ex.GetType().Name + ": " + ex.Message; return false; }
    }
    internal static string CurrentSharedRunIdForDisplay
    {
        get
        {
            try
            {
                string folder = batchFolder ?? retainedSharedDisplayFolder;
                JObject boundRequest = batchRequest ?? retainedSharedDisplayRequest;
                if (string.IsNullOrEmpty(folder) || boundRequest == null) return null;
                string path = Path.Combine(folder, "batch-request.json");
                NoReparse(path);
                var plan = JObject.Parse(File.ReadAllText(path));
                if (!AP01SharedUiReservation.MatchesCurrentPlan(plan, boundRequest)) return null;
                var steps = (JArray)plan["steps"];
                string lastObserved = null;
                foreach (JObject step in steps)
                {
                    string id = (string)step["runId"], directory = Path.Combine(QaProject, "QARuns", id);
                    string runRequest = Path.Combine(directory, "request.json");
                    if (!File.Exists(runRequest)) continue;
                    NoReparse(directory); NoReparse(runRequest);
                    var recorded = JObject.Parse(File.ReadAllText(runRequest));
                    var expected = (JObject)step.DeepClone();
                    expected["logPath"] = Path.Combine(directory, "player.log");
                    if (!JToken.DeepEquals(recorded, expected)) return null;
                    lastObserved = id;
                    string terminal = Path.Combine(directory, "run-result.json");
                    if (!File.Exists(terminal)) return id;
                    NoReparse(terminal);
                    if ((string)JObject.Parse(File.ReadAllText(terminal))["runId"] != id) return null;
                }
                return lastObserved;
            }
            catch { return null; }
        }
    }

    internal static bool StartConfigured(string buildId, int seed, string goal, string policy, int loadSlot, int saveSlot,
        string tutorialMode, int count, string seedMode, string psychologyMode, string psychologyScenario, string psychologyRiskMode,
        JObject termination, bool soundEnabled, string randomConfigurationSeed, out string reason)
    {
        if (!ValidateTerminationConditions(termination, out reason)) return false;
        if (!HasTerminationCapability(buildId))
        { reason = "선택한 빌드는 새 종료 조건을 지원하지 않습니다. ‘현재 원본으로 QA Player 준비’로 새 빌드를 준비하세요."; return false; }
        return StartSharedRequest(buildId, seed, (int)termination["maxObservationSeconds"], goal, policy, loadSlot, saveSlot,
            tutorialMode, count, seedMode, out reason, psychologyMode, psychologyScenario, psychologyRiskMode,
            (JObject)termination.DeepClone(), soundEnabled, randomConfigurationSeed ?? "");
    }

    internal static bool StartConfigured(string buildId, int seed, string goal, string policy, int loadSlot, int saveSlot,
        string tutorialMode, int count, string seedMode, string psychologyMode, string psychologyScenario, string psychologyRiskMode,
        JObject termination, bool soundEnabled, string randomConfigurationSeed, out string reason, bool skipIntro,
        string executionPurpose = "NORMAL_PLAY", bool uiObservationEnabled = true, bool uiDiagnostic = false, JObject testPurchaseOptions = null)
    {
        if (!ValidateTerminationConditions(termination, out reason)) return false;
        if (!HasIntroSkipCapability(buildId))
        { reason = "선택한 빌드는 인트로 건너뛰기 설정을 지원하지 않습니다. ‘현재 원본으로 QA Player 준비’로 새 빌드를 준비하세요."; return false; }
        if (!HasUiObservationCapability(buildId))
        { reason = "선택한 빌드는 실행 목적·UI 관측 설정을 지원하지 않습니다. ‘현재 원본으로 QA Player 준비’로 새 빌드를 준비하세요."; return false; }
        try { testPurchaseOptions = AP01QaRunSettings.ValidateTestPurchaseOptions(testPurchaseOptions); }
        catch (Exception error) { reason = "테스트 과금 설정 오류: " + error.Message; return false; }
        if (!HasTestPurchaseCapability(buildId))
        { reason = "선택한 빌드는 테스트 과금 설정·평가 근거 기록을 지원하지 않습니다. 현재 원본으로 QA Player를 준비하세요."; return false; }
        return StartSharedRequest(buildId, seed, (int)termination["maxObservationSeconds"], goal, policy, loadSlot, saveSlot,
            tutorialMode, count, seedMode, out reason, psychologyMode, psychologyScenario, psychologyRiskMode,
            (JObject)termination.DeepClone(), soundEnabled, randomConfigurationSeed ?? "", skipIntro, executionPurpose, uiObservationEnabled, uiDiagnostic, testPurchaseOptions);
    }

    private static bool StartSharedRequest(string buildId, int seed, double seconds, string goal, string policy,
        int loadSlot, int saveSlot, string tutorialMode, int count, string seedMode, out string reason,
        string psychologyMode = "off", string psychologyScenario = "base", string psychologyRiskMode = "continue",
        JObject terminationConditions = null, bool soundEnabled = true, string randomConfigurationSeed = "", bool? skipIntro = null,
        string executionPurpose = null, bool uiObservationEnabled = true, bool uiDiagnostic = false, JObject testPurchaseOptions = null)
    {
        reason = null;
        string managerDeathBuild = managerDeathSmokeNextBuild;
        managerDeathSmokeNextBuild = null; // Consume on this attempt, including rejection; never arm a later request.
        bool requestManagerDeathTest = managerDeathBuild != null;
        try
        {
            bool configured = terminationConditions != null;
            if (testPurchaseOptions != null) {
                testPurchaseOptions = AP01QaRunSettings.ValidateTestPurchaseOptions(testPurchaseOptions);
                if (!configured || !HasTestPurchaseCapability(buildId)) throw new ArgumentException("테스트 과금 설정과 빌드의 지원 범위가 일치하지 않습니다.");
            }
            if (executionPurpose != null && (!new[] { "NORMAL_PLAY", "UI_FOCUS", "DIAGNOSTIC" }.Contains(executionPurpose) ||
                (uiDiagnostic && (executionPurpose != "DIAGNOSTIC" || !uiObservationEnabled || loadSlot != 0 || saveSlot != 0 || psychologyMode != "off"))))
                throw new ArgumentException("UI 관측 목적 또는 통제 진단 조건이 올바르지 않습니다.");
            if (skipIntro.HasValue && (!configured || !HasIntroSkipCapability(buildId)))
                throw new ArgumentException("인트로 설정 또는 선택 빌드의 지원 계약이 일치하지 않습니다.");
            if (configured && (!ValidateTerminationConditions(terminationConditions, out string invalidTermination) ||
                (int)terminationConditions["maxObservationSeconds"] != seconds || !HasTerminationCapability(buildId)))
                throw new ArgumentException("종료 조건 또는 선택 빌드의 지원 계약이 일치하지 않습니다.");
            if (configured && (!DevelopmentValidationReady || randomConfigurationSeed == null ||
                (randomConfigurationSeed.Length != 0 && (!int.TryParse(randomConfigurationSeed, NumberStyles.None, CultureInfo.InvariantCulture, out int configurationSeed) || configurationSeed < 1 || configurationSeed.ToString(CultureInfo.InvariantCulture) != randomConfigurationSeed))))
                throw new ArgumentException("QA 실행 확인 또는 랜덤 설정 생성 시드가 올바르지 않습니다.");
            if (!PsychologyOptionsValid(policy, psychologyMode, psychologyScenario, psychologyRiskMode))
                throw new ArgumentException("지원하지 않는 심리 모델 설정입니다.");
            if (requestManagerDeathTest && (managerDeathBuild != buildId || !ManagerDeathSmokeCallerReady(buildId) ||
                !ManagerDeathSmokePlanWithinScope(seed, seconds, goal, policy, loadSlot, saveSlot, tutorialMode, count, seedMode)))
                throw new InvalidOperationException("소유 관리자 종료 시험은 정확한 첫 단일 60초 개발 요청만 지원합니다.");
            if (!SingleRunExternalWatchdogReady() || !SharedSingleCandidateEnabled())
                throw new InvalidOperationException("공통 단일 실행 후보의 실제 검증이 끝나지 않았습니다.");
            if (!IsQaProject() || Busy || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("QA 프로젝트가 아니거나 다른 실행·컴파일이 진행 중입니다.");
            if (seed < 1 || double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < (configured ? 1 : 30) || seconds > 3600 || seconds != Math.Round(seconds) ||
                loadSlot < 0 || loadSlot > 3 || saveSlot < 0 || saveSlot > 3)
                throw new InvalidOperationException("단일 실행은 양의 시드와 30~3,600초 정수, 슬롯 0~3을 지원합니다.");
            if (count < 1 || count > 10 || (seedMode != "fixed" && seedMode != "increment") ||
                (seedMode == "increment" && (long)seed + count - 1 > int.MaxValue) ||
                (configured && count * seconds > 3600) ||
                (count > 1 && (loadSlot != 0 || saveSlot != 0))) throw new ArgumentException("반복 조건 또는 슬롯 조합 오류");
            // Match the common entry's parameter contract before publishing an
            // intent: PowerShell parameter-binding failures occur before its
            // durable startup error handler can run.
            string runtimeDiagnostic = DevelopmentRuntimeDiagnostic ?? "none";
            string verificationScope = DevelopmentVerificationSlotScope ?? "";
            string chipInput = DevelopmentChipDiagnosticInput ?? "", chipSha = DevelopmentChipDiagnosticSha256 ?? "";
            bool controlled = runtimeDiagnostic != "none" || chipInput.Length != 0;
            if (configured && (controlled || verificationScope.Length != 0 || requestManagerDeathTest))
                throw new ArgumentException("일반 종료 조건과 별도 통제 진단을 함께 실행할 수 없습니다.");
            if (!new[] { "none", "business-stall", "growth-stall", "model-end" }.Contains(runtimeDiagnostic) ||
                (verificationScope.Length != 0 && (!Guid.TryParseExact(verificationScope, "N", out var scopeId) || scopeId == Guid.Empty || scopeId.ToString("N") != verificationScope || count != 1 || (loadSlot == 0 && saveSlot == 0))) ||
                (controlled && (!DevelopmentValidationReady || count != 1 || seedMode != "fixed" || seconds > 240 || goal != "TABLE01_02" || tutorialMode != "skip" || loadSlot != 0 || saveSlot != 0 || verificationScope.Length != 0)) ||
                (runtimeDiagnostic != "none" && chipInput.Length != 0))
                throw new ArgumentException("통제 진단 또는 검증 슬롯의 범위가 올바르지 않습니다.");
            if (runtimeDiagnostic == "model-end" ? psychologyMode != "on" || psychologyScenario != "base" || psychologyRiskMode != "stop-at-threshold" :
                controlled && (psychologyMode != "off" || psychologyScenario != "base" || psychologyRiskMode != "continue"))
                throw new ArgumentException("통제 진단의 심리 입력이 다릅니다.");
            if (chipInput.Length != 0) {
                if (Path.GetFileName(chipInput) != chipInput || !System.Text.RegularExpressions.Regex.IsMatch(chipInput, @"^[A-Za-z0-9_.-]+\.json$") ||
                    !System.Text.RegularExpressions.Regex.IsMatch(chipSha, @"^[a-f0-9]{64}$")) throw new ArgumentException("게임칩 진단 입력 식별자가 잘못됐습니다.");
                string chipPath = Path.Combine(AP01QaProjectPaths.ToolRoot, "Inputs", chipInput);
                AP01QaProjectPaths.NoReparse(chipPath);
                if (HashFile(chipPath) != chipSha) throw new IOException("게임칩 진단 입력 해시 불일치");
            } else if (chipSha.Length != 0) throw new ArgumentException("게임칩 입력 없이 해시가 지정됐습니다.");
            string psychologyConfigHash = runtimeDiagnostic == "model-end" ? "010d818bd21b7388d0ca9ac25f3073e5d2bbc4933f016d619b6fa0af342f6721" : "";
            bool personaPolicy = DevelopmentPersonaPolicies.Contains(policy);
            bool goal05Preparation = DevelopmentGoal05PreparationPlan(count, seconds, loadSlot, saveSlot, goal, policy, seed, seedMode, tutorialMode);
            if (!new[] { "TABLE01_01", "TABLE01_02", "TABLE01_05" }.Contains(goal) || (goal == "TABLE01_05" && !goal05Preparation) ||
                (!new[] { "goal", "operations", "slow" }.Contains(policy) && !personaPolicy) ||
                (tutorialMode != "skip" && tutorialMode != "observe-complete") ||
                (tutorialMode == "observe-complete" && (loadSlot != 0 || saveSlot != 0 ||
                    (configured ? psychologyMode != "off" : count != 1 || goal != "TABLE01_02" || policy != "goal"))))
                throw new ArgumentException("현재 공통 실행 경로에 연결되지 않은 목표·성향·튜토리얼 조합입니다.");
            if (DevelopmentValidationReady && !configured && !controlled && (!DevelopmentRequestForConditions(count, seconds, loadSlot, saveSlot, personaPolicy, goal, policy, seed, seedMode, tutorialMode) ||
                (!new[] { "goal", "operations", "slow" }.Contains(policy) && !personaPolicy)))
                throw new ArgumentException("개발 검증은 선택한 성향에 맞는 시간과 계정 조건만 지원합니다.");
            if (personaPolicy && !configured && !controlled && (!DevelopmentValidationReady || !DevelopmentRequestWithinLimits(count, seconds, loadSlot, saveSlot, true) ||
                goal != "TABLE01_02" || tutorialMode != "skip"))
                throw new ArgumentException("개발 성향은 목표02·skip에서 제한된 횟수와 시간을 지원합니다. 슬롯 사용 시 단일 실행만 가능합니다.");
            bool hasSlot = loadSlot != 0 || saveSlot != 0;
            if (hasSlot && (!DevelopmentValidationReady || !DevelopmentValidationBuildAvailable(buildId) ||
                (!goal05Preparation && (seedMode != "fixed" || goal != "TABLE01_02" || tutorialMode != "skip" ||
                 (configured ? count != 1 || (loadSlot != 0 && saveSlot != 0 && saveSlot != loadSlot) :
                 (personaPolicy ? !DevelopmentRequestWithinLimits(count, seconds, loadSlot, saveSlot, true) :
                  seed != 20261215 || policy != "goal" || !DevelopmentSlotTrialPlan(count, seconds, loadSlot, saveSlot)))))))
                throw new ArgumentException("슬롯 검증은 지정 개발 빌드·skip·단일 실행의 허용된 조합만 지원합니다. 기존 저장은 자동으로 덮어쓰지 않습니다.");
            string runs = Path.Combine(QaProject, "QARuns");
            AP01QaProjectPaths.PrepareOutputs();
            var toolchain = AP01QaProjectPaths.VerifyToolchain();
            string folder = AP01QaProjectPaths.RuntimeToolRoot;
            string runner = Path.Combine(folder, "run-qa-sequential-v2.ps1");
            string core = Path.Combine(folder, "qa-sequential-core-v2.ps1");
            string gate = Path.Combine(folder, "qa-owned-manager-gate.ps1"), ownerSource = Path.Combine(folder, "qa-native-owner-v4.cs");
            string planValidator = Path.Combine(folder, "qa-shared-ui-plan-v1.ps1"), memoryObserver = Path.Combine(folder, "qa-direct-memory-v1.ps1");
            foreach (string path in new[] { runs, EvidenceRoot, folder, runner, core, gate, ownerSource, planValidator, memoryObserver, PowerShell }) NoReparse(path);
            if (HashFile(runner) != SharedRunnerV2Hash || HashFile(core) != SharedCoreV2Hash ||
                HashFile(gate) != SharedGateHash || HashFile(ownerSource) != SharedOwnerHash ||
                HashFile(planValidator) != SharedUiPlanHash || HashFile(memoryObserver) != SharedMemoryHash)
                throw new InvalidOperationException("검토된 공통 실행기 파일과 일치하지 않습니다.");
            if (!TryAcquireLaunchLease(runs)) throw new IOException("다른 QA 실행기가 사용 중입니다.");
            foreach (string name in new[] { "active-run.json", "active-batch.json", "recovery-in-progress.json", "supervised-recovery-in-progress.json", "release-in-progress.json", "batch-release-in-progress.json" })
            {
                string occupied = Path.Combine(runs, name);
                if (File.Exists(occupied) || Directory.Exists(occupied)) throw new IOException("다른 실행 또는 복구 예약이 있습니다.");
            }
            // The shared lease and owned markers cover cooperating launchers;
            // do not enumerate unrelated processes or claim system-wide isolation.
            // The frozen common runner performs the full payload/hash and
            // initializer check before Player creation. Keep the Unity UI
            // responsive by checking only the identity and policy here.
            VerifyBuild(buildId, loadSlot != 0 || saveSlot != 0, out string exe, out string exeHash, out string manifestHash, true);
            // The exact selected manifest remains bound to this request and the SlotStore content identity.
            if (DevelopmentValidationReady && !DevelopmentValidationBuildAvailable(buildId))
                throw new InvalidOperationException("개발 검증용으로 생성한 QA 빌드를 선택하세요. 실제 파일과 전체 안전 조건은 실행기에서 다시 확인합니다.");
            if (!HasSingleStopReceiver(Path.Combine(Path.GetDirectoryName(exe), Data, "Managed", "Assembly-CSharp.dll")))
                throw new InvalidOperationException("선택한 빌드의 중단 수신을 확인할 수 없습니다.");
            string id = Guid.NewGuid().ToString("N");
            var request = new JObject { ["schemaVersion"] = 2, ["requestId"] = id, ["batchId"] = id, ["buildId"] = buildId, ["seed"] = seed,
                ["seconds"] = (int)Math.Round(seconds), ["goalId"] = goal, ["policyId"] = policy,
                ["runCount"] = count, ["seedMode"] = seedMode, ["route"] = count == 1 ? "SHARED_SINGLE_V2" : "SHARED_BATCH_V2",
                ["tutorialMode"] = tutorialMode, ["loadSlot"] = loadSlot, ["saveSlot"] = saveSlot,
                ["psychologyMode"] = psychologyMode, ["psychologyScenario"] = psychologyScenario,
                ["psychologyRiskMode"] = psychologyRiskMode,
                ["buildHash"] = exeHash, ["manifestHash"] = manifestHash, ["toolchain"] = toolchain,
                ["recordKind"] = controlled || verificationScope.Length != 0 ? "CONTROLLED_QA" : "OBSERVED_QA",
                ["runtimeDiagnostic"] = runtimeDiagnostic, ["verificationSlotScope"] = verificationScope,
                ["chipDiagnosticInput"] = chipInput, ["chipDiagnosticSha256"] = chipSha,
                ["psychologyConfigSha256"] = psychologyConfigHash };
            if (configured)
            {
                request["terminationConditions"] = terminationConditions.DeepClone();
                request["soundEnabled"] = soundEnabled;
                request["randomConfigurationSeed"] = randomConfigurationSeed;
                if (skipIntro.HasValue) request["skipIntro"] = skipIntro.Value;
            }
            if (executionPurpose != null)
            {
                request["executionPurpose"] = executionPurpose;
                request["uiObservationEnabled"] = uiObservationEnabled;
                request["uiDiagnostic"] = uiDiagnostic;
            }
            if (testPurchaseOptions != null) {
                request["testPurchaseOptions"] = testPurchaseOptions.DeepClone();
                request["sourceSettings"] = AP01QaRunSettings.SettingsSnapshot(request);
                request["sourceSettingsOrigin"] = "UNITY_BASIC_UI_CONFIRMED";
            }
            if (!AP01SharedUiReservation.MatchesCurrentRequest(request, id)) throw new InvalidOperationException("검토한 예약 계획과 일치하지 않습니다.");
            string marker = Path.Combine(runs, "active-batch.json");
            PublishUiRequest(request);
            // Display only: keep the preceding record separate from this accepted request.
            if (!string.IsNullOrEmpty(LastBatchPath))
            { PreviousRequestOutcome = BatchOutcome; PreviousRequestPath = LastBatchPath; }
            BatchOutcome = "이번 요청 결과 대기 · " + id;
            BatchProgress = (count == 1 ? "단일" : "반복") + " 요청 접수 · 종료 기록 0 / " + count + "회";
            LastLogPath = LastCollectionPath = LastBatchPath = null;
            ConfigurationStatus = "이번 요청·빌드 대조 대기";
            SlotStatus = "이번 요청 슬롯 결과 대기"; TutorialStatus = "이번 요청 튜토리얼 결과 대기";
            SingleStopStatus = count == 1 ? "단일 중단 요청은 실행기에 전달 · 실제 수신·종료는 결과에서 확인" : "이번 요청은 반복 실행 · 단일 중단 대상 없음 · 아래 반복 중단 사용";
            CollectionStatus = "실행기 수집 대기";
            batchId = id; batchFolder = Path.Combine(EvidenceRoot, "sequential-" + id);
            batchMarker = marker; batchRequest = request; batchStopRequested = false; sharedSingleActive = count == 1;
            RetainSharedRequestForDisplay(request, id, batchFolder);
            sharedReviewedBatchActive = count > 1; sharedStopPending = false; unresolved = false;
            ReleaseLaunchLease();
            var start = new ProcessStartInfo { FileName = PowerShell, UseShellExecute = false, CreateNoWindow = true,
                Arguments = "-NoProfile -File " + Quote(runner) + " -BuildId " + buildId + " -BatchId " + id +
                    " -RunCount " + count.ToString(CultureInfo.InvariantCulture) +
                    " -Seed " + seed.ToString(CultureInfo.InvariantCulture) +
                    " -DurationSeconds " + ((int)Math.Round(seconds)).ToString(CultureInfo.InvariantCulture) +
                    " -GoalId " + goal + " -PolicyId " + policy + " -TutorialMode " + tutorialMode +
                    " -LoadSlot " + loadSlot.ToString(CultureInfo.InvariantCulture) + " -SaveSlot " + saveSlot.ToString(CultureInfo.InvariantCulture) +
                    " -SeedMode " + seedMode + " -PsychologyMode " + psychologyMode +
                    " -PsychologyScenario " + psychologyScenario + " -PsychologyRiskMode " + psychologyRiskMode +
                    " -RuntimeDiagnostic " + Quote(runtimeDiagnostic) + " -VerificationSlotScope " + Quote(verificationScope) +
                    " -ChipDiagnosticInput " + Quote(chipInput) + " -ChipDiagnosticSha256 " + Quote(chipSha) +
                    (configured ? " -TerminationJson " + Quote(terminationConditions.ToString(Newtonsoft.Json.Formatting.None)) +
                        " -SoundEnabled " + Quote(soundEnabled ? "true" : "false") + " -RandomConfigurationSeed " + Quote(randomConfigurationSeed) : "") +
                    (skipIntro.HasValue ? " -SkipIntro " + Quote(skipIntro.Value ? "true" : "false") : "") +
                    (executionPurpose != null ? " -ExecutionPurpose " + Quote(executionPurpose) + " -UiObservation " + Quote(uiObservationEnabled ? "true" : "false") + " -UiDiagnostic " + Quote(uiDiagnostic ? "true" : "false") : "") +
                    (testPurchaseOptions != null ? " -TestPurchaseJson " + Quote(testPurchaseOptions.ToString(Newtonsoft.Json.Formatting.None)) : "") +
                    " -ExecutionManager " + (DevelopmentValidationReady ? "development-v4" : "observe-job-v3") };
            start.EnvironmentVariables["PANDA_QA_OBSERVE_ARMED"] = "1";
            start.EnvironmentVariables["PANDA_QA_UI_INTEGRATION"] = "1";
            start.EnvironmentVariables["PANDA_QA_SUPPRESS_LEGACY_REQUESTS"] = "1";
            start.EnvironmentVariables["PANDA_QA_CECIL_PATH"] = AP01QaProjectPaths.CecilPath;
            if (DevelopmentValidationReady) start.EnvironmentVariables["PANDA_QA_DEVELOPMENT_VALIDATION"] = "1";
            start.EnvironmentVariables.Remove("PANDA_QA_CHAOS_SUPERVISED");
            const string deathOptIn = "PANDA_QA_TEST_MANAGER_DEATH_BATCH_ID";
            start.EnvironmentVariables.Remove(deathOptIn); // Clear inherited opt-in on every normal/next request.
            if (requestManagerDeathTest) start.EnvironmentVariables[deathOptIn] = id;
            string boundBatchId = start.EnvironmentVariables.ContainsKey(deathOptIn) ? start.EnvironmentVariables[deathOptIn] : null;
            if (managerDeathSmokeArmUsed && ManagerDeathSmokeCallerReady(buildId))
            {
                var caller = new JObject { ["schemaVersion"] = 1, ["requestId"] = id, ["batchId"] = id, ["buildId"] = buildId,
                    ["case"] = "manager-death-next30", ["seconds"] = (int)seconds, ["phase"] = requestManagerDeathTest ? "FIRST_60" : "NEXT_30",
                    ["boundBatchId"] = boundBatchId,
                    ["optInSet"] = boundBatchId == id,
                    ["globalEnvironmentModified"] = false, ["source"] = "PER_REQUEST_PROCESS_START_INFO" };
                string callerPath = Path.Combine(runs, "ui-requests", id + "-manager-death-test-caller.json");
                using (var file = new FileStream(callerPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(file, new System.Text.UTF8Encoding(false)))
                { writer.Write(caller.ToString(Newtonsoft.Json.Formatting.Indented)); writer.Flush(); file.Flush(true); }
            }
            PublishManagerCreationAttempt(id);
            batchProcess = Process.Start(start) ?? throw new InvalidOperationException("공통 실행기 생성 호출 결과 미확인 · 동일 요청을 다시 시작하지 않습니다.");
            string ownerPath = Path.Combine(runs, "shared-worker-" + id + ".json");
            var owner = new JObject { ["batchId"] = id, ["pid"] = batchProcess.Id,
                ["startUtcTicks"] = batchProcess.StartTime.ToUniversalTime().Ticks, ["exe"] = PowerShell,
                ["route"] = count == 1 ? "SHARED_SINGLE_V2" : "SHARED_BATCH_V2" };
            using (var file = new FileStream(ownerPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(file)) { writer.Write(owner.ToString()); writer.Flush(); file.Flush(true); }
            Status = (count == 1 ? "단일" : "반복") + " 실행 요청 접수 · Player 생성·진행 확인 대기 · " + id;
            return true;
        }
        catch (Exception ex)
        {
            ReleaseLaunchLease();
            if (batchId != null) unresolved = true;
            reason = ex.GetType().Name + ": " + ex.Message;
            Status = (count == 1 ? "단일" : "반복") + " 실행 요청 미완료 · 기존 기록·예약 유지";
            return false;
        }
    }

    internal static bool RequestSingleStop(out string reason)
    {
        if (SharedSingleCandidateEnabled() && sharedSingleActive) return RequestSharedSingleStop(out reason);
        reason = null;
        try
        {
            if (!IsQaProject() || !CanRequestSingleStop || !Guid.TryParseExact(runId, "N", out var id) || id == Guid.Empty || id.ToString("N") != runId)
                throw new InvalidOperationException("현재 소유한 중단 지원 단일 실행이 없습니다.");
            string runs = Path.Combine(QaProject, "QARuns"), run = Path.Combine(runs, runId);
            string requestPath = Path.Combine(run, "request.json"), stopPath = Path.Combine(run, "stop-request.json");
            foreach (string path in new[] { runs, run, markerPath, requestPath, singleIntent }) NoReparse(path);
            var marker = JObject.Parse(File.ReadAllText(markerPath)); var original = JObject.Parse(File.ReadAllText(requestPath));
            if ((string)marker["runId"] != runId || (int?)marker["pid"] <= 0 || !JToken.DeepEquals(marker["request"], requested) ||
                !JToken.DeepEquals(original, requested) || HashFile(singleIntent) != singleIntentHash ||
                !JToken.DeepEquals(JObject.Parse(File.ReadAllText(singleIntent)), requested))
                throw new InvalidOperationException("단일 실행 소유 기록이 일치하지 않습니다.");
            using (var player = Process.GetProcessById((int)marker["pid"]))
                if (player.HasExited || (long?)marker["startUtcTicks"] != player.StartTime.ToUniversalTime().Ticks ||
                    !SameExistingFile((string)marker["exe"], player.MainModule.FileName) ||
                    HashFile(player.MainModule.FileName) != (string)requested["buildSha256"] || singleWorker.HasExited)
                    throw new InvalidOperationException("실행 중인 Player의 소유권을 확인하지 못했습니다.");
            if (Directory.Exists(stopPath)) throw new IOException("중단 요청 경로가 파일이 아닙니다.");
            var expected = new JObject { ["schemaVersion"] = 1, ["runId"] = runId, ["action"] = "STOP" };
            if (File.Exists(stopPath))
            {
                NoReparse(stopPath);
                if (!JToken.DeepEquals(JObject.Parse(File.ReadAllText(stopPath)), expected))
                    throw new IOException("기존 중단 요청이 일치하지 않습니다.");
            }
            else
            {
                // Same-directory publication is atomic. Never overwrite a competing request.
                string temp = Path.Combine(run, ".stop-" + Guid.NewGuid().ToString("N") + ".tmp");
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(file)) { writer.Write(expected.ToString()); writer.Flush(); file.Flush(true); }
                try { File.Move(temp, stopPath); }
                catch (IOException)
                {
                    if (!File.Exists(stopPath)) throw;
                    NoReparse(stopPath);
                    if (!JToken.DeepEquals(JObject.Parse(File.ReadAllText(stopPath)), expected)) throw;
                    // Preserve our temporary file for inspection; do not touch a competing request.
                }
            }
            singleStopRequested = true;
            SingleStopStatus = "중단 요청 전달 · 실제 수신 및 정리는 실행 결과에서 확인합니다.";
            return true;
        }
        catch (Exception ex) { reason = ex.GetType().Name + ": " + ex.Message; return false; }
    }

    private static bool SharedWorkerMatches(Process worker, string id)
    {
        if (worker == null || !Guid.TryParseExact(id, "N", out var parsed) || parsed == Guid.Empty || parsed.ToString("N") != id)
            return false;
        string ownerPath = Path.Combine(QaProject, "QARuns", "shared-worker-" + id + ".json");
        NoReparse(ownerPath);
        var owner = JObject.Parse(File.ReadAllText(ownerPath));
        worker.Refresh();
        return !worker.HasExited && (string)owner["route"] == (sharedReviewedBatchActive ? "SHARED_BATCH_V2" : "SHARED_SINGLE_V2") &&
            (string)owner["batchId"] == id && (int?)owner["pid"] == worker.Id &&
            (long?)owner["startUtcTicks"] == worker.StartTime.ToUniversalTime().Ticks &&
            SameExistingFile((string)owner["exe"], PowerShell) && SameExistingFile(worker.MainModule.FileName, PowerShell);
    }

    private static void PublishUiRequest(JObject request)
    {
        string id = (string)request["batchId"];
        if (!AP01SharedUiReservation.MatchesCurrentRequest(request, id)) throw new InvalidDataException("UI 요청 계약이 유효하지 않습니다.");
        string folder = Path.Combine(QaProject, "QARuns", "ui-requests");
        if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);
        NoReparse(folder);
        WriteNewDurable(Path.Combine(folder, id + ".json"), request);
    }

    private static void PublishManagerCreationAttempt(string id)
        => WriteNewDurable(Path.Combine(QaProject, "QARuns", "ui-requests", id + "-launch-attempt.json"),
            new JObject { ["schemaVersion"] = 1, ["requestId"] = id, ["batchId"] = id,
                ["creationAttempted"] = true, ["phase"] = "MANAGER_CREATION_ATTEMPTED" });

    private static void PublishSharedStopIntent()
    {
        string path = Path.Combine(QaProject, "QARuns", "ui-requests", batchId + "-stop-request.json");
        var value = new JObject { ["schemaVersion"] = 1, ["requestId"] = batchId, ["batchId"] = batchId,
            ["action"] = "STOP_CURRENT_AND_REMAINING" };
        if (File.Exists(path))
        {
            NoReparse(path);
            if (!JToken.DeepEquals(JObject.Parse(File.ReadAllText(path)), value)) throw new IOException("기존 중단 요청 불일치");
        }
        else WriteNewDurable(path, value);
    }

    private static bool ValidSharedStopIntent()
    {
        string path = Path.Combine(QaProject, "QARuns", "ui-requests", batchId + "-stop-request.json");
        if (!File.Exists(path)) return false;
        NoReparse(path);
        var value = JObject.Parse(File.ReadAllText(path));
        return (int?)value["schemaVersion"] == 1 && (string)value["requestId"] == batchId &&
            (string)value["batchId"] == batchId && (string)value["action"] == "STOP_CURRENT_AND_REMAINING";
    }

    private static void WriteNewDurable(string path, JObject value)
    {
        using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        using (var writer = new StreamWriter(file)) { writer.Write(value.ToString()); writer.Flush(); file.Flush(true); }
    }

    // Signals are addressed to an immutable request and accepted manager record.
    // A lost Process object is not a reason to send PID-based control or restart.
    private static bool SharedRequestCanSignal()
    {
        if (batchRequest == null || string.IsNullOrEmpty(batchId) || string.IsNullOrEmpty(batchFolder)) return false;
        string intent = Path.Combine(QaProject, "QARuns", "ui-requests", batchId + ".json");
        if (!File.Exists(intent) || File.Exists(Path.Combine(batchFolder, "batch-release.json")) ||
            File.Exists(Path.Combine(batchFolder, "worker-terminal.json"))) return false;
        NoReparse(intent);
        return JToken.DeepEquals(JObject.Parse(File.ReadAllText(intent)), batchRequest) &&
            AP01SharedUiReservation.MatchesCurrentRequest(batchRequest, batchId);
    }

    private static bool IsConfirmedEditorStop(JObject report, JObject step, bool allowBeforeStage)
    {
        if ((string)report["stopRequestSource"] != "EDITOR_REQUEST" ||
            report["cleanupConfirmed"]?.Type != JTokenType.Boolean || !(bool)report["cleanupConfirmed"])
            return false;
        if ((string)report["end"] == "UserStop" && (string)report["runnerEnd"] == "UserStop") return true;
        var stop = report["stopObservation"] as JObject;
        if (report["stopObservation"] != null && report["stopObservation"].Type != JTokenType.Null && stop == null) return false;
        if (stop != null)
        {
            var snapshots = report["termination"] as JObject;
            bool noGrowth = report["termination"] == null || report["termination"].Type == JTokenType.Null || (snapshots != null && (string)snapshots["outcome"] == "USER_STOP" &&
                new[] { "startSnapshot", "targetSnapshot", "finalSnapshot" }.All(name => snapshots[name]?.Type == JTokenType.Null));
            return allowBeforeStage && stop.Properties().Count() == 5 && (int?)stop["schemaVersion"] == 1 &&
                (string)stop["runId"] == (string)step["runId"] && (string)report["runId"] == (string)step["runId"] &&
                new[] { "INITIALIZATION", "INTRO", "TUTORIAL", "PREPARATION" }.Contains((string)stop["phase"]) &&
                (string)stop["source"] == "EDITOR_REQUEST" && stop["growthStarted"]?.Type == JTokenType.Boolean && !(bool)stop["growthStarted"] &&
                noGrowth && (string)report["end"] == "USER_STOP_BEFORE_STAGE" && (string)report["runnerEnd"] == "NOT_STARTED" &&
                (string)report["status"] == "INCONCLUSIVE";
        }
        var observation = report["tutorialObservation"] as JObject;
        if (allowBeforeStage && (string)step["tutorialMode"] == "observe-complete" &&
            (string)report["end"] == "USER_STOP_BEFORE_STAGE" && (string)report["runnerEnd"] == "NOT_STARTED" &&
            (string)report["status"] == "INCONCLUSIVE" && (string)observation?["mode"] == "observe-complete" &&
            (string)observation?["phase"] == "PREPARING") return true;
        var intro = report["introObservation"] as JObject;
        var termination = report["termination"] as JObject;
        return allowBeforeStage && step["skipIntro"]?.Type == JTokenType.Boolean &&
            report["actualSettings"]?["skipIntro"]?.Type == JTokenType.Boolean &&
            JToken.DeepEquals(report["actualSettings"]["skipIntro"], step["skipIntro"]) &&
            step["loadSlot"]?.Type == JTokenType.Integer && (long)step["loadSlot"] == 0 &&
            step["saveSlot"]?.Type == JTokenType.Integer && (long)step["saveSlot"] == 0 &&
            (string)report["slotLoadStatus"] == "NOT_REQUESTED" && (string)report["slotSaveStatus"] == "NOT_REQUESTED" &&
            (string)report["end"] == "USER_STOP_BEFORE_STAGE" && (string)report["runnerEnd"] == "NOT_STARTED" &&
            (string)report["status"] == "INCONCLUSIVE" && intro?["requested"]?.Type == JTokenType.Boolean &&
            JToken.DeepEquals(intro["requested"], step["skipIntro"]) && intro["introSceneEntered"]?.Type == JTokenType.Boolean &&
            (bool)intro["introSceneEntered"] && (string)intro["status"] == "PENDING" &&
            intro["skipInvocationCount"]?.Type == JTokenType.Integer && (long)intro["skipInvocationCount"] == 0 &&
            intro["transitionObserved"]?.Type == JTokenType.Boolean && !(bool)intro["transitionObserved"] &&
            (string)termination?["outcome"] == "USER_STOP" &&
            new[] { "startSnapshot", "targetSnapshot", "finalSnapshot" }.All(name => termination[name]?.Type == JTokenType.Null);
    }

    // Model intent is metadata attached to the existing UserStop path. It cannot
    // replace an Editor stop signal or a full-duration completion.
    private static bool IsConfirmedModelStop(JObject report, JObject request)
    {
        try
        {
            string mode = (string)request?["psychologyMode"] ?? "off";
            string scenario = (string)request?["psychologyScenario"] ?? "base";
            string risk = (string)request?["psychologyRiskMode"] ?? "continue";
            JToken actual = report?["observedPlaySeconds"], planned = report?["plannedDurationSeconds"];
            JToken expected = request?["seconds"] ?? request?["durationSeconds"];
            if (mode != "on" || risk != "stop-at-threshold" ||
                !PsychologyOptionsValid((string)request?["policyId"], mode, scenario, risk) ||
                (string)report?["psychologyMode"] != mode || (string)report?["psychologyScenario"] != scenario ||
                (string)report?["psychologyRiskMode"] != risk ||
                (string)report?["stopRequestSource"] != "MODEL_HYPOTHESIS" ||
                (string)report?["end"] != "UserStop" || (string)report?["runnerEnd"] != "UserStop" ||
                (bool?)report?["modelHypotheticalEndRequested"] != true || (bool?)report?["modelHypotheticalEndApplied"] != true ||
                string.IsNullOrWhiteSpace((string)report?["modelHypotheticalEndReason"]) ||
                (bool?)report?["cleanupConfirmed"] != true || actual == null || planned == null || expected == null ||
                !(actual.Type == JTokenType.Float || actual.Type == JTokenType.Integer) ||
                !(planned.Type == JTokenType.Float || planned.Type == JTokenType.Integer) ||
                !(expected.Type == JTokenType.Float || expected.Type == JTokenType.Integer)) return false;
            double observed = (double)actual, requested = (double)expected;
            return !double.IsNaN(observed) && !double.IsInfinity(observed) && observed >= 0 &&
                observed <= requested && (double)planned == requested;
        }
        catch (Exception) { return false; }
    }

    private static void PublishOwnedStop(string path, JObject request)
    {
        if (Directory.Exists(path)) throw new IOException("중단 요청 경로가 파일이 아닙니다.");
        if (File.Exists(path))
        {
            NoReparse(path);
            if (!JToken.DeepEquals(JObject.Parse(File.ReadAllText(path)), request))
                throw new IOException("기존 중단 요청이 일치하지 않습니다.");
            return;
        }
        string temporary = Path.Combine(batchFolder, ".stop-" + Guid.NewGuid().ToString("N") + ".tmp");
        using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        using (var writer = new StreamWriter(file)) { writer.Write(request.ToString()); writer.Flush(); file.Flush(true); }
        File.Move(temporary, path);
    }

    private static bool RequestSharedSingleStop(out string reason)
    {
        reason = null;
        try
        {
            if (!IsQaProject() || !CanRequestSingleStop || !SharedRequestCanSignal())
                throw new InvalidOperationException("공통 실행기의 소유 상태를 확인할 수 없습니다.");
            PublishSharedStopIntent();
            sharedStopPending = true;
            SingleStopStatus = "중단 요청 접수 · 실행 기록 준비 후 전달 대기";
            try { TryPublishSharedStop(); }
            catch (IOException ex) when ((ex.HResult & 0xffff) == 32 || (ex.HResult & 0xffff) == 33) { }
            return true;
        }
        catch (Exception ex) { sharedStopPending = false; reason = ex.GetType().Name + ": " + ex.Message; return false; }
    }

    // A UI request made before the worker has prepared its directory stays in
    // this Editor's memory; only publication to the owned batch is durable.
    private static void TryPublishSharedStop()
    {
            if (!sharedStopPending) return;
            if (!SharedRequestCanSignal()) throw new InvalidOperationException("공통 요청 식별 미확인");
            string runs = Path.Combine(QaProject, "QARuns"), planPath = Path.Combine(batchFolder, "batch-request.json");
            string activePath = Path.Combine(runs, "active-run.json"), gatePath = Path.Combine(batchFolder, "control.lock");
            if (!Directory.Exists(batchFolder) || !File.Exists(planPath) || !File.Exists(batchMarker)) return;
            foreach (string path in new[] { runs, batchFolder, batchMarker, planPath }) NoReparse(path);
            if (File.Exists(gatePath)) NoReparse(gatePath);
            using (var gate = new FileStream(gatePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                bool reviewedBatch = sharedReviewedBatchActive;
                if (!SharedRequestCanSignal() ||
                    !(reviewedBatch ? AP01SharedUiReservation.MatchesReviewedBatch(batchRequest, batchId) : AP01SharedUiReservation.Matches(batchRequest, batchId)) ||
                    !JToken.DeepEquals(JObject.Parse(File.ReadAllText(batchMarker)), batchRequest))
                    throw new InvalidOperationException("공통 실행기의 소유 기록이 변경됐습니다.");
                if (File.Exists(Path.Combine(batchFolder, "batch-summary.json")))
                    throw new InvalidOperationException("이미 완료된 실행의 최종 결과를 확인하세요.");
                var plan = JObject.Parse(File.ReadAllText(planPath));
                var steps = plan["steps"] as JArray;
                if (!((int?)batchRequest["schemaVersion"] == 2 ? AP01SharedUiReservation.MatchesCurrentPlan(plan, batchRequest) :
                    reviewedBatch ? AP01SharedUiReservation.MatchesReviewedBatchPlan(plan, batchRequest) : AP01SharedUiReservation.MatchesWorkerPlan(plan, batchId)))
                    throw new InvalidOperationException("공통 실행 계획이 일치하지 않습니다.");
                if (Directory.Exists(activePath)) throw new IOException("실행 소유 기록 경로가 파일이 아닙니다.");
                bool started = File.Exists(activePath);
                string id = null;
                if (started)
                {
                    NoReparse(activePath);
                    var active = JObject.Parse(File.ReadAllText(activePath));
                    id = (string)active["runId"];
                    if (!Guid.TryParseExact(id, "N", out var parsed) || parsed == Guid.Empty || parsed.ToString("N") != id ||
                        steps.Count(s => (string)s?["runId"] == id) != 1 || (string)active["request"]?["runId"] != id ||
                        active["pid"]?.Type != JTokenType.Integer || (int)active["pid"] <= 0 ||
                        active["startUtcTicks"]?.Type != JTokenType.Integer || (long)active["startUtcTicks"] <= 0)
                        throw new InvalidOperationException("진행 중인 회차 소유 기록이 일치하지 않습니다.");
                }
                // Under the same gate, fence the next run first. If current
                // publication fails, the batch fence remains and the UI must
                // report the partial delivery rather than claim a stop.
                if (reviewedBatch || !started)
                    PublishOwnedStop(Path.Combine(batchFolder, "stop-after-current.json"),
                        new JObject { ["schemaVersion"] = 1, ["batchId"] = batchId, ["action"] = "STOP_AFTER_CURRENT" });
                if (started)
                    PublishOwnedStop(Path.Combine(batchFolder, "stop-current.json"),
                        new JObject { ["schemaVersion"] = 1, ["batchId"] = batchId, ["runId"] = id, ["action"] = "STOP_CURRENT" });
            }
            sharedStopPending = false;
            singleStopRequested = true;
            if (sharedReviewedBatchActive) BatchProgress = "반복 중단 요청 기록 · 현재 회차 수신·정리와 미실행 회차는 종료 후 확인";
            else SingleStopStatus = "공통 실행기에 중단 요청 기록 · 실제 반영과 정리는 종료 후 확인";
    }

    private static bool HasSingleStopReceiver(string assemblyPath)
    {
        using (var assembly = AssemblyDefinition.ReadAssembly(assemblyPath))
        {
            var type = assembly.MainModule.Types.FirstOrDefault(t => t.FullName == "AP01PlayerBootstrap");
            var read = type?.Methods.FirstOrDefault(m => m.Name == "TryReadOwnedEditorStop" && m.HasBody);
            var poll = type?.Methods.FirstOrDefault(m => m.Name == "PollEditorStop" && m.HasBody);
            return read != null && poll != null &&
                poll.Body.Instructions.Any(i => i.Operand is MethodReference r && r.FullName == read.FullName) &&
                type.NestedTypes.SelectMany(t => t.Methods).Any(m => m.Name == "MoveNext" && m.HasBody &&
                    m.Body.Instructions.Any(i => i.Operand is MethodReference r && r.FullName == poll.FullName));
        }
    }

    internal static bool StartReviewedBatch(int count, out string reason)
    {
        reason = null;
        if (!ReviewedBatchUiReady) { reason = "통합 반복 실행의 실제 인수 전입니다."; return false; }
        if (count != 3 && count != 10) { reason = "대표 반복 검사는 3회 또는 10회입니다."; return false; }
        string buildId = AvailableBuildIds().FirstOrDefault();
        if (buildId == null) { reason = "검사 가능한 QA 빌드가 없습니다."; return false; }
        return StartSharedRequest(buildId, 20261215, 30, "TABLE01_02", "goal", 0, 0, "skip", count, "fixed", out reason);
    }
    internal static bool StartBatch(string buildId, int seed, double seconds, string goal, string policy,
        int count, int loadSlot, int saveSlot, out string reason)
        => StartBatch(buildId, seed, seconds, goal, policy, count, loadSlot, saveSlot, "fixed", out reason);

    // StartBatch currently dispatches to the legacy sequential runner. Its
    // bounds must be enforced before any reservation is created.
    internal static bool LegacyBatchPlanWithinLimits(int count, double seconds) =>
        count >= 2 && count <= 10 && !double.IsNaN(seconds) && !double.IsInfinity(seconds) &&
        seconds >= 30 && seconds <= 600 && Math.Abs(seconds - Math.Round(seconds)) <= .001 &&
        count * Math.Round(seconds) <= 3600;

    internal static bool StartBatch(string buildId, int seed, double seconds, string goal, string policy,
        int count, int loadSlot, int saveSlot, string seedMode, out string reason)
    {
        reason = null;
        if (SharedSingleCandidateEnabled())
            return StartSharedRequest(buildId, seed, seconds, goal, policy, loadSlot, saveSlot, "skip", count, seedMode, out reason);
        if (!BatchOwnedManagerReady())
        {
            reason = "반복 실행의 프로세스 소유권과 장애 복구가 검증되지 않아 시작할 수 없습니다.";
            BatchProgress = "반복 시작 차단 · " + reason;
            return false;
        }
        try
        {
            if (!IsQaProject() || Busy || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("QA 프로젝트가 아니거나 다른 실행·컴파일이 진행 중입니다.");
            if (goal == "TABLE01_03")
                throw new ArgumentException("테이블03은 현재 단일 실행만 지원합니다. 반복 실행은 아직 검증되지 않았습니다.");
            if (!LegacyBatchPlanWithinLimits(count, seconds) || seed < 1 ||
                (seedMode != "fixed" && seedMode != "increment") ||
                (seedMode == "increment" && (long)seed + count - 1 > int.MaxValue) ||
                loadSlot != 0 || saveSlot != 0 || (goal != "TABLE01_01" && goal != "TABLE01_02") ||
                (policy != "goal" && policy != "operations" && policy != "slow"))
                throw new ArgumentException("현재 반복 실행 경로는 2~10회, 회당 30~600초 정수, 합계 3,600초 이하와 유효한 양의 시드를 지원하며 슬롯은 사용할 수 없습니다.");
            string runs = Path.Combine(QaProject, "QARuns");
            if (!Directory.Exists(runs)) Directory.CreateDirectory(runs);
            NoReparse(runs); NoReparse(EvidenceRoot); NoReparse(PowerShell);
            // Serialize batch reservation with single starts and recovery. The
            // batch marker then fences the interval before the child gets the lease.
            if (!TryAcquireLaunchLease(runs)) throw new IOException("다른 QA 실행기가 사용 중입니다.");
            if (File.Exists(Path.Combine(runs, "active-run.json")) || Directory.Exists(Path.Combine(runs, "active-run.json")) || BatchRecordExists())
                throw new IOException("다른 QA 실행 예약이 남아 있습니다.");
            string runner = Path.Combine(EvidenceRoot, "run-qa-sequential.ps1");
            string core = Path.Combine(EvidenceRoot, "qa-sequential-core.ps1");
            NoReparse(runner); NoReparse(core);
            if (HashFile(runner) != RunnerHash || HashFile(core) != CoreHash)
                throw new InvalidOperationException("검증된 반복 실행기와 현재 파일이 일치하지 않습니다.");
            RequireNoExistingQaPlayer();
            VerifyBuild(buildId, false, out _, out _, out _);
            string id = Guid.NewGuid().ToString("N");
            string folder = Path.Combine(EvidenceRoot, "sequential-" + id);
            if (Directory.Exists(folder) || File.Exists(folder)) throw new IOException("반복 결과 경로가 이미 있습니다.");
            string marker = Path.Combine(runs, "active-batch.json");
            var request = new JObject { ["batchId"] = id, ["buildId"] = buildId, ["seed"] = seed,
                ["seconds"] = (int)Math.Round(seconds), ["goalId"] = goal, ["policyId"] = policy, ["runCount"] = count, ["seedMode"] = seedMode };
            using (var file = new FileStream(marker, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(file)) writer.Write(request.ToString());
            batchId = id; batchFolder = folder; batchMarker = marker; batchRequest = request; batchStopRequested = false;
            ReleaseLaunchLease();
            var start = new ProcessStartInfo { FileName = PowerShell, UseShellExecute = false, CreateNoWindow = true,
                Arguments = "-NoProfile -File " + Quote(runner) + " -BatchId " + id + " -BuildId " + buildId +
                    " -RunCount " + count.ToString(CultureInfo.InvariantCulture) +
                    " -Seed " + seed.ToString(CultureInfo.InvariantCulture) +
                    " -DurationSeconds " + ((int)Math.Round(seconds)).ToString(CultureInfo.InvariantCulture) +
                    " -GoalId " + goal + " -PolicyId " + policy + " -SeedMode " + seedMode };
            batchProcess = Process.Start(start) ?? throw new InvalidOperationException("반복 실행기를 시작하지 못했습니다.");
            BatchProgress = "반복 실행 준비 중 · " + id;
            BatchOutcome = "결과 대기 · 각 회차 판정은 별도";
            LastBatchPath = null; nextBatchPoll = 0;
            return true;
        }
        catch (Exception ex)
        {
            ReleaseLaunchLease();
            if (batchId != null) unresolved = true; // Keep ambiguous ownership; never kill.
            reason = ex.GetType().Name + ": " + ex.Message;
            BatchProgress = "반복 시작 미완료 · " + reason;
            return false;
        }
    }

    // Stop scheduling further runs; never interrupt or send input to the Player.
    internal static bool RequestBatchStop(out string reason)
    {
        reason = null;
        try
        {
            if (sharedReviewedBatchActive)
            {
                if (!IsQaProject() || !CanRequestBatchStop || !SharedRequestCanSignal())
                    throw new InvalidOperationException("공통 반복 실행기의 소유 상태를 확인할 수 없습니다.");
                PublishSharedStopIntent();
                sharedStopPending = true;
                BatchProgress = "반복 중단 요청 접수 · 실행 기록 준비 후 전달 대기";
                try { TryPublishSharedStop(); }
                catch (IOException ex) when ((ex.HResult & 0xffff) == 32 || (ex.HResult & 0xffff) == 33) { }
                return true;
            }
            if (!IsQaProject() || !CanRequestBatchStop || batchRequest == null || string.IsNullOrEmpty(batchId))
                throw new InvalidOperationException("요청할 활성 반복 실행이 없습니다.");
            NoReparse(EvidenceRoot); NoReparse(batchFolder); NoReparse(batchMarker);
            if (!JToken.DeepEquals(JObject.Parse(File.ReadAllText(batchMarker)), batchRequest))
                throw new InvalidOperationException("반복 실행 소유 기록이 일치하지 않습니다.");
            string requestPath = Path.Combine(batchFolder, "batch-request.json");
            NoReparse(requestPath);
            if ((string)JObject.Parse(File.ReadAllText(requestPath))["batchId"] != batchId)
                throw new InvalidOperationException("반복 실행 요청을 확인하지 못했습니다.");
            string gatePath = Path.Combine(batchFolder, "control.lock"), stopPath = Path.Combine(batchFolder, "stop-after-current.json");
            if (File.Exists(gatePath) || Directory.Exists(gatePath)) NoReparse(gatePath);
            using (var gate = new FileStream(gatePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                NoReparse(gatePath);
                if (batchProcess == null || batchProcess.HasExited) throw new InvalidOperationException("반복 실행이 이미 종료되었습니다.");
                if (Directory.Exists(stopPath)) throw new IOException("중단 요청 경로가 파일이 아닙니다.");
                if (File.Exists(stopPath))
                {
                    if (!ValidBatchStopRequest(stopPath, batchId)) throw new IOException("기존 중단 요청이 일치하지 않습니다.");
                }
                else using (var file = new FileStream(stopPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(file))
                    writer.Write(new JObject { ["schemaVersion"] = 1, ["batchId"] = batchId, ["action"] = "STOP_AFTER_CURRENT" }.ToString());
            }
            batchStopRequested = true;
            BatchProgress = "반복 중단 요청 접수 · 진행 중인 회차가 있으면 종료·수집 후 중단, 없으면 다음 회차 시작 전 중단합니다.";
            return true;
        }
        catch (IOException ex) { sharedStopPending = false; reason = "중단 요청 경합 또는 파일 확인 실패 · 잠시 후 다시 요청하세요: " + ex.Message; return false; }
        catch (Exception ex) { sharedStopPending = false; reason = ex.GetType().Name + ": " + ex.Message; return false; }
    }

    private static bool ValidBatchStopRequest(string path, string id)
    {
        NoReparse(path);
        var data = JObject.Parse(File.ReadAllText(path));
        return data["schemaVersion"]?.Type == JTokenType.Integer && (int)data["schemaVersion"] == 1
            && (string)data["batchId"] == id && (string)data["action"] == "STOP_AFTER_CURRENT";
    }

    private static void VerifyBuild(string id, bool requireSlots, out string exe, out string exeHash, out string manifestHash,
        bool deferPayloadValidationToSharedRunner = false)
    {
        if (!IsQaProject() || !Guid.TryParseExact(id, "N", out var parsed) || parsed == Guid.Empty || parsed.ToString("N") != id)
            throw new ArgumentException("QA 빌드 ID가 올바르지 않습니다.");
        for (var part = new DirectoryInfo(QaProject); part != null; part = part.Parent) NoReparse(part.FullName);
        string builds = Path.Combine(QaProject, "QABuilds"), root = Path.Combine(builds, id);
        NoReparse(builds); NoReparse(root);
        exe = Path.Combine(root, Exe);
        string result = Path.Combine(root, "build-result.json"), evidence = Path.Combine(root, "qa-build-evidence.json");
        NoReparse(result); NoReparse(evidence); NoReparse(exe);
        var build = JObject.Parse(File.ReadAllText(result));
        var fixtureFlag = build["watchdogFixtureBuild"];
        if (fixtureFlag != null && (fixtureFlag.Type != JTokenType.Boolean || (bool)fixtureFlag))
            throw new InvalidOperationException("시험 전용 Player는 일반 실행에서 사용할 수 없습니다.");
        string scene = "Assets/QAGenerated/" + id + "/AP01Launch.unity";
        if ((string)build["status"] != "Succeeded" || (int?)build["errors"] != 0 || (string)build["buildId"] != id ||
            (string)build["startupScene"] != scene || !SameExistingFile((string)build["output"], exe))
            throw new InvalidOperationException("성공한 지정 QA 빌드가 아닙니다.");
        byte[] bytes = File.ReadAllBytes(evidence);
        var manifest = JObject.Parse(System.Text.Encoding.UTF8.GetString(bytes));
        if ((int?)manifest["schemaVersion"] != 1 || (string)manifest["buildId"] != id ||
            (string)manifest["companyName"] != AP01QaWindowsBuildPlan.QaCompany ||
            (string)manifest["productName"] != AP01QaWindowsBuildPlan.QaProduct || (string)manifest["startupScene"] != scene)
            throw new InvalidOperationException("QA manifest 식별 정보가 일치하지 않습니다.");
        var paths = manifest["paths"] as JArray; var hashes = manifest["sha256"] as JArray;
        if (paths == null || hashes == null || paths.Count == 0 || paths.Count != hashes.Count)
            throw new InvalidOperationException("QA manifest 파일 목록이 유효하지 않습니다.");
        if (deferPayloadValidationToSharedRunner)
        {
            string managedDir = Path.Combine(root, Data, "Managed");
            string managedAssembly = Path.Combine(managedDir, "Assembly-CSharp.dll");
            NoReparse(Path.Combine(root, Data)); NoReparse(managedDir); NoReparse(managedAssembly);
            var expectedExe = new List<string>();
            for (int i = 0; i < paths.Count; i++)
                if ((string)paths[i] == Exe) expectedExe.Add((string)hashes[i]);
            exeHash = HashFile(exe); manifestHash = Hash(bytes);
            if (expectedExe.Count != 1 || !IsHash(expectedExe[0]) || expectedExe[0] != exeHash)
                throw new InvalidOperationException("QA 실행 파일과 manifest가 일치하지 않습니다.");
            VerifyPolicyContract(managedAssembly, requireSlots);
            return;
        }
        var actual = new List<string>();
        foreach (string f in Directory.GetFiles(root))
            if (Path.GetExtension(f).Equals(".exe", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(f).Equals(".dll", StringComparison.OrdinalIgnoreCase))
            { NoReparse(f); actual.Add(Path.GetFileName(f)); }
        foreach (string name in new[] { Data, "MonoBleedingEdge", "D3D12" }) Collect(root, Path.Combine(root, name), actual);
        actual.Sort(StringComparer.Ordinal);
        if (actual.Count != paths.Count) throw new InvalidOperationException("QA 빌드 파일 목록이 다릅니다.");
        var distinct = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool hasExe = false, hasPlayer = false, hasManaged = false;
        for (int i = 0; i < actual.Count; i++)
        {
            string rel = actual[i], expected = (string)hashes[i];
            if (!distinct.Add(rel) || rel != (string)paths[i] || !IsHash(expected)) throw new InvalidOperationException("manifest 경로 또는 해시가 잘못됐습니다.");
            string hash = HashFile(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)));
            if (!string.Equals(hash, expected, StringComparison.Ordinal)) throw new InvalidOperationException("QA 빌드 파일 해시 불일치: " + rel);
            if (rel == Exe) hasExe = true;
            if (rel == "UnityPlayer.dll") hasPlayer = true;
            if (rel == Data + "/Managed/Assembly-CSharp.dll") hasManaged = true;
        }
        if (!hasExe || !hasPlayer || !hasManaged) throw new InvalidOperationException("필수 QA Player 구성요소가 없습니다.");
        VerifyPolicyContract(Path.Combine(root, Data, "Managed", "Assembly-CSharp.dll"), requireSlots);
        exeHash = HashFile(exe); manifestHash = Hash(bytes);
    }

    // Metadata is an availability check, not proof of correct execution. The
    // independently emitted report is matched against the request afterward.
    private static void VerifyPolicyContract(string assemblyPath, bool requireSlots)
    {
        using (var assembly = AssemblyDefinition.ReadAssembly(assemblyPath))
        {
            var types = assembly.MainModule.Types;
            if (types.Any(t => t.FullName == "AP01WatchdogFixture"))
                throw new InvalidOperationException("시험 전용 Player는 일반 실행에서 사용할 수 없습니다.");
            var boot = types.FirstOrDefault(t => t.FullName == "AP01PlayerBootstrap");
            var policy = types.FirstOrDefault(t => t.FullName == "PandaRestaurant.Editor.QAMachine.AutoPlay.AP01PlayerPolicies");
            var writer = types.FirstOrDefault(t => t.FullName == "AP01PlayerRunReport");
            var report = writer?.NestedTypes.FirstOrDefault(t => t.Name == "Report");
            var args = boot?.Methods.FirstOrDefault(m => m.Name == "BeginFromCommandLine");
            var create = policy?.Methods.FirstOrDefault(m => m.Name == "Create");
            string[] fields = { "runId", "goalId", "durationSeconds", "seed", "policyId", "policyVersion", "policySeed",
                "buildHashSupplied", "contentHashSupplied", "buildManifestMatchedAtStartup", "unityRandomSeedApplied" };
            if (args == null || !args.HasBody || !args.Body.Instructions.Any(i => i.OpCode.Code == Mono.Cecil.Cil.Code.Ldstr && (string)i.Operand == "-qaPolicy") ||
                !boot.Methods.Any(m => m.Name == "ValidateQaArguments") ||
                policy == null || !policy.Fields.Any(f => f.Name == "Version" && f.HasConstant &&
                    ((string)f.Constant == "1" || (string)f.Constant == "2")) ||
                create == null || !create.HasBody || !new[] { "goal", "operations", "slow" }.All(s =>
                    create.Body.Instructions.Any(i => i.OpCode.Code == Mono.Cecil.Cil.Code.Ldstr && (string)i.Operand == s)) ||
                report == null || !fields.All(name => report.Fields.Any(f => f.Name == name)))
                throw new InvalidOperationException("성향·시드 보고 계약이 없는 구버전 또는 미지원 빌드입니다.");
            if (requireSlots)
            {
                bool HasSlotArgument(string value) => boot.Methods.Where(m => m.HasBody)
                    .SelectMany(m => m.Body.Instructions).Any(i => i.OpCode.Code == Mono.Cecil.Cil.Code.Ldstr && (string)i.Operand == value);
                if (!HasSlotArgument("-qaLoadSlot") || !HasSlotArgument("-qaSaveSlot") ||
                    !new[] { "slotLoadStatus", "slotSaveStatus" }.All(name => report.Fields.Any(f => f.Name == name)))
                    throw new InvalidOperationException("슬롯 불러오기·저장 보고 계약이 없는 빌드입니다.");
            }
        }
    }

    private static void Collect(string root, string folder, List<string> files)
    {
        NoReparse(folder);
        foreach (string entry in Directory.GetFileSystemEntries(folder))
        {
            NoReparse(entry);
            if (Directory.Exists(entry)) Collect(root, entry, files);
            else if (File.Exists(entry)) files.Add(entry.Substring(root.Length + 1).Replace('\\', '/'));
            else throw new IOException("알 수 없는 QA 빌드 항목입니다.");
        }
    }
    private static void NoReparse(string path) { if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("QA 경로에 reparse point가 있습니다."); }
    private static bool TryAcquireLaunchLease(string runs)
    {
        if (launchLease != null) throw new InvalidOperationException("QA 실행 잠금을 이미 보유 중입니다.");
        string path = Path.Combine(runs, "launch.lock");
        if (File.Exists(path)) NoReparse(path);
        try { launchLease = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { return false; }
        try
        {
            NoReparse(path);
            string recovery = Path.Combine(runs, "recovery-in-progress.json");
            if (File.Exists(recovery) || Directory.Exists(recovery)) throw new IOException("복구 진행 기록이 남아 있습니다.");
            string release = Path.Combine(runs, "release-in-progress.json");
            if (File.Exists(release) || Directory.Exists(release)) throw new IOException("예약 해제 중단 기록이 남아 있습니다.");
            return true;
        }
        catch { ReleaseLaunchLease(); throw; }
    }

    private static void ReleaseLaunchLease()
    {
        launchLease?.Dispose();
        launchLease = null;
    }
    private static bool SameExistingFile(string a, string b)
        => !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && File.Exists(a) && File.Exists(b)
            && string.Equals(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase)
            && AP01QaProjectPath.Matches(Path.GetDirectoryName(a), Path.GetDirectoryName(b));
    private static void RequireNoExistingQaPlayer()
    {
        // Also reject a manually launched instance of this QA executable name.
        // The owned marker serializes launcher instances, but cannot atomically
        // prevent an unrelated external launcher racing this check.
        Process[] existing = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Exe));
        try { if (existing.Length != 0) throw new InvalidOperationException("동일 이름의 QA Player가 이미 실행 중입니다."); }
        finally { foreach (var item in existing) item.Dispose(); }
    }
    private static bool IsHash(string s) => s != null && s.Length == 64 && s.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');
    private static string HashFile(string path) { using (var s = File.OpenRead(path)) using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(s)); }
    private static string Hash(byte[] bytes) { using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(bytes)); }
    private static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
    private static string Quote(string path) => "\"" + path.Replace("\"", "\\\"") + "\"";

    // Compare the exact complete Player report line, not only parsed JSON.
    // Recheck both source files so a changed collection cannot release ownership.
    internal static bool CollectedMatchesUniqueLogReport(string log, string reportPath, string expectedLogHash, JObject parsedReport)
    {
        try
        {
            if (parsedReport == null || string.IsNullOrEmpty(expectedLogHash)) return false;
            NoReparse(log); NoReparse(reportPath);
            var utf8 = new System.Text.UTF8Encoding(false, true);
            byte[] logBytes = File.ReadAllBytes(log), reportBytes = File.ReadAllBytes(reportPath);
            if (Hash(logBytes) != expectedLogHash) return false;
            string text = utf8.GetString(logBytes), collected = utf8.GetString(reportBytes);
            const string prefix = "AP01_PLAYER_RUN_REPORT ";
            string[] lines = System.Text.RegularExpressions.Regex.Split(text, "\\r?\\n");
            string[] matching = lines.Where(line => line.Contains(prefix)).ToArray();
            if (matching.Length != 1 || !matching[0].StartsWith(prefix, StringComparison.Ordinal) ||
                (!text.EndsWith("\n", StringComparison.Ordinal) && lines[lines.Length - 1] == matching[0]) ||
                !string.Equals(matching[0].Substring(prefix.Length), collected, StringComparison.Ordinal) ||
                !JToken.DeepEquals(parsedReport, JObject.Parse(collected))) return false;
            NoReparse(log); NoReparse(reportPath);
            return HashFile(log) == expectedLogHash && HashFile(reportPath) == Hash(reportBytes);
        }
        catch (Exception) { return false; }
    }

    // Empty means every required requested value was observed and matched;
    // this is neither an acceptance result nor a signed-build assertion.
    private static bool EmptySkipObservation(JToken token)
    {
        if (token == null || token.Type == JTokenType.Null) return true;
        if (!(token is JObject observation)) return false;
        string[] strings = { "mode", "phase", "reason", "scope" };
        string[] numbers = { "preparationSeconds", "firstDescriptionSeconds", "firstCleaningSeconds", "descriptionAdvances" };
        if (observation.Count != strings.Length + numbers.Length + 1 ||
            strings.Any(name => observation[name] == null) || numbers.Any(name => observation[name] == null) || observation["events"] == null) return false;
        foreach (var p in observation.Properties())
        {
            if (strings.Contains(p.Name))
            {
                if (p.Value.Type != JTokenType.String || (string)p.Value != "") return false;
            }
            else if (numbers.Contains(p.Name))
            {
                if (p.Value.Type != JTokenType.Integer && p.Value.Type != JTokenType.Float) return false;
                double expected = p.Name == "firstDescriptionSeconds" || p.Name == "firstCleaningSeconds" ? -1d : 0d;
                if ((double)p.Value != expected) return false;
            }
            else if (p.Name == "events")
            {
                if (!(p.Value is JArray events) || events.Count != 0) return false;
            }
            else return false;
        }
        return true;
    }

    private static string ReportMismatch(JObject report, JObject request)
    {
        try
        {
        if (report == null || request == null) return "보고서 또는 요청 기록 없음";
        if (request["testPurchaseOptions"] != null) {
            if (!JToken.DeepEquals(report["testPurchase"]?["options"], request["testPurchaseOptions"])) return "테스트 과금의 요청·실제 적용 결과 불일치";
            foreach (var field in AP01QaRunSettings.SettingsSnapshot(request).Properties())
                if (!JToken.DeepEquals(report["actualSettings"]?[field.Name], field.Value)) return "확정 설정의 요청·실제 적용 결과 불일치: " + field.Name;
        }
        foreach (string field in new[] { "executionPurpose", "uiObservationEnabled", "uiDiagnostic" })
            if (request[field] != null && !JToken.DeepEquals(report["actualSettings"]?[field], request[field]))
                return "실행 목적·UI 관측의 요청·실제 적용 결과 불일치";
        if (request["skipIntro"] != null && (request["skipIntro"].Type != JTokenType.Boolean ||
            !JToken.DeepEquals(report["actualSettings"]?["skipIntro"], request["skipIntro"])))
            return "인트로 건너뛰기의 요청·실제 적용 결과 불일치";
        if (request["terminationConditions"] != null &&
            (!JToken.DeepEquals(report["termination"]?["conditions"], request["terminationConditions"]) ||
             !JToken.DeepEquals(report["soundEnabled"], request["soundEnabled"]) ||
             !JToken.DeepEquals(report["randomConfigurationSeed"], request["randomConfigurationSeed"])))
            return "종료 조건·실행별 사운드·랜덤 설정 시드의 요청·결과 불일치";
        if (request["tutorialMode"]?.Type != JTokenType.String) return "튜토리얼 요청 모드 누락";
        string tutorialMode = (string)request["tutorialMode"];
        var observation = report["tutorialObservation"] as JObject;
        string observedMode = (string)observation?["mode"];
        if (tutorialMode != "skip" && tutorialMode != "observe" && tutorialMode != "observe-clean" && tutorialMode != "observe-call" && tutorialMode != "observe-guide" && tutorialMode != "observe-serve" && tutorialMode != "observe-cleanup" && tutorialMode != "observe-complete") return "튜토리얼 요청 모드 오류";
        if ((tutorialMode != "skip" && observedMode != tutorialMode) ||
            (tutorialMode == "skip" && !EmptySkipObservation(report["tutorialObservation"]))) return "튜토리얼 요청·결과 모드 불일치";
        foreach (var pair in new[] { ("runId", "runId"), ("goalId", "goalId"), ("policyId", "policyId"),
            ("policyVersion", "policyVersion"), ("buildHashSupplied", "buildSha256"), ("contentHashSupplied", "contentSha256") })
        {
            var actual = report[pair.Item1]; var expected = request[pair.Item2];
            if (actual == null || expected == null || actual.Type != JTokenType.String || expected.Type != JTokenType.String ||
                !string.Equals((string)actual, (string)expected, StringComparison.Ordinal)) return pair.Item1 + " 누락 또는 불일치";
        }
        if (report["seed"]?.Type != JTokenType.Integer || report["policySeed"]?.Type != JTokenType.Integer ||
            request["seed"]?.Type != JTokenType.Integer || (long)report["seed"] != (long)request["seed"] ||
            (long)report["policySeed"] != (long)request["seed"]) return "시드 누락 또는 불일치";
        var duration = report["durationSeconds"]; var expectedDuration = request["durationSeconds"];
        if (duration == null || expectedDuration == null ||
            !(duration.Type == JTokenType.Float || duration.Type == JTokenType.Integer) ||
            !(expectedDuration.Type == JTokenType.Float || expectedDuration.Type == JTokenType.Integer) ||
            (double)duration != (double)expectedDuration) return "실행 시간 누락 또는 불일치";
        if (report["buildManifestMatchedAtStartup"]?.Type != JTokenType.Boolean || (bool)report["buildManifestMatchedAtStartup"] != true)
            return "시작 시 빌드 일치 확인 없음";
        string psychologyMode = (string)request["psychologyMode"] ?? "off";
        string psychologyScenario = (string)request["psychologyScenario"] ?? "base";
        string psychologyRiskMode = (string)request["psychologyRiskMode"] ?? "continue";
        if (!PsychologyOptionsValid((string)request["policyId"], psychologyMode, psychologyScenario, psychologyRiskMode))
            return "심리 설정 요청 값 오류";
        bool modelFieldsPresent = report["psychologyMode"] != null || report["psychologyScenario"] != null || report["psychologyRiskMode"] != null;
        if (modelFieldsPresent || psychologyMode != "off" || psychologyScenario != "base" || psychologyRiskMode != "continue")
        {
            if ((string)report["psychologyMode"] != psychologyMode || (string)report["psychologyScenario"] != psychologyScenario ||
                (string)report["psychologyRiskMode"] != psychologyRiskMode) return "심리 설정 요청·결과 불일치";
        }
        bool modelStopped = IsConfirmedModelStop(report, request);
        if ((string)report["stopRequestSource"] == "MODEL_HYPOTHESIS" && !modelStopped)
            return "가정상 종료의 요청·실제 적용 근거 불일치";
        if ((report["unityRandomSeedApplied"]?.Type != JTokenType.Boolean || (bool)report["unityRandomSeedApplied"] != true) &&
            !AP01SharedUiReservation.BeforeStageStopWithoutSeed(report, request))
            return "게임 난수 시드 적용 확인 없음";
        foreach (var slot in new[] { ("loadSlot", "slotLoadStatus", "RESTORED_SYNTHETIC_ROWS"),
                                     ("saveSlot", "slotSaveStatus", "PUBLISHED") })
        {
            JToken number = request[slot.Item1];
            if (number == null) continue; // Older saved requests have no slot contract.
            if (number.Type != JTokenType.Integer || (int)number < 0 || (int)number > 3) return "슬롯 요청 값 오류";
            if (slot.Item1 == "saveSlot" && (int)number != 0 && modelStopped && (string)report[slot.Item2] != "SKIPPED_NON_COMPLETE")
                return "가정상 종료 회차의 저장 생략 근거 불일치";
            bool pendingSave = slot.Item1 == "saveSlot" && report[slot.Item2]?.Type == JTokenType.String &&
                (string)report[slot.Item2] == "AWAITING_USER_CONFIRMATION";
            bool modelSkippedSave = slot.Item1 == "saveSlot" && modelStopped && (string)report[slot.Item2] == "SKIPPED_NON_COMPLETE";
            if ((int)number != 0 && (report[slot.Item2]?.Type != JTokenType.String ||
                                      ((string)report[slot.Item2] != slot.Item3 && !pendingSave && !modelSkippedSave))) return slot.Item1 + " 결과 미확인 또는 미완료";
            if ((int)number == 0 && report[slot.Item2] != null &&
                (report[slot.Item2].Type != JTokenType.String || (string)report[slot.Item2] != "NOT_REQUESTED"))
                return slot.Item1 + " 요청하지 않은 슬롯 결과";
        }
        return "";
        }
        catch (Exception) { return "요청 또는 보고서 값 형식 오류"; }
    }

    // Display only: callers already validated this immutable request and its
    // terminal record. This never changes a result or grants execution rights.
    internal static string DescribeSharedTutorialTerminalStatus(JObject request, string id, string terminalStatus)
    {
        if (!Guid.TryParseExact(id, "N", out var parsed) || parsed == Guid.Empty || parsed.ToString("N") != id ||
            request == null || (string)request["batchId"] != id)
            return "튜토리얼 상태 미확인 · 현재 요청 ID 대조 필요";
        string prefix = "요청 " + id + " · ";
        if (string.IsNullOrEmpty(terminalStatus)) return prefix + "튜토리얼 결과 미확인 · 종료 증거 미확보";
        string mode = (string)request["tutorialMode"];
        if (mode == "skip") return prefix + "첫 튜토리얼 관찰 요청 없음 · 실행 관리 " + terminalStatus;
        if (!new[] { "observe", "observe-clean", "observe-call", "observe-guide", "observe-serve", "observe-cleanup", "observe-complete" }.Contains(mode))
            return prefix + "튜토리얼 요청 종류 미확인 · 실행 관리 " + terminalStatus;
        return prefix + "튜토리얼 요청 종료 · 실행 관리 " + terminalStatus +
            " · 실제 관찰·단계 완료와 게임 판정은 해당 회차 기록에서 확인하세요.";
    }

    private static string DescribeTutorialObservation(JObject report, JObject request, int exitCode, string mismatch)
    {
        string mode = (string)request?["tutorialMode"];
        if (mode == "observe-complete") return DescribeCompleteObservation(report, request, exitCode, mismatch);
        if (mode != "observe" && mode != "observe-clean" && mode != "observe-call" && mode != "observe-guide" && mode != "observe-serve" && mode != "observe-cleanup") return "첫 튜토리얼 관찰 요청 없음";
        bool earlySeedUnconfirmed = (string)report?["end"] == "USER_STOP_BEFORE_STAGE" &&
            mismatch == "게임 난수 시드 적용 확인 없음";
        if (report == null || (!string.IsNullOrEmpty(mismatch) && !earlySeedUnconfirmed) ||
            request["loadSlot"]?.Type != JTokenType.Integer || (int)request["loadSlot"] != 0 ||
            request["saveSlot"]?.Type != JTokenType.Integer || (int)request["saveSlot"] != 0)
            return "첫 튜토리얼 관찰 결과 미확인 · 요청·보고서 대조 필요";
        var observation = report["tutorialObservation"] as JObject;
        if (observation == null || (string)observation["mode"] != mode || (string)report["status"] != "INCONCLUSIVE" ||
            (string)report["runnerEnd"] != "NOT_STARTED") return "첫 튜토리얼 관찰 결과 미확인 · 형식 또는 원본 판정 확인 필요";
        string end = (string)report["end"], phase = (string)observation["phase"], result;
        var events = observation["events"] as JArray;
        var eventObjects = events == null ? new JObject[0] : events.OfType<JObject>().ToArray();
        bool cleaningEvidence = events != null && eventObjects.Length == events.Count &&
            eventObjects.Count(e => (string)e["kind"] == "FIRST_CLEANING_BUTTON_INVOKED") == 3 &&
            eventObjects.Count(e => (string)e["kind"] == "FIRST_CLEANING_OBJECTS_BEFORE") == 1 &&
            eventObjects.Count(e => (string)e["kind"] == "FIRST_CLEANING_OBJECTS_INACTIVE" &&
                ((string)e["detail"] ?? "").EndsWith("; now active=0.", StringComparison.Ordinal)) == 1;
        var callbackRows = eventObjects.Where(e => (string)e["kind"] == "CUSTOMER_CALL_CALLBACK").ToArray();
        var guideRows = eventObjects.Where(e => (string)e["kind"] == "CUSTOMER_GUIDE_UNSUPPORTED").ToArray();
        var readyRows = eventObjects.Where(e => (string)e["kind"] == "CUSTOMER_CALL_READY").ToArray();
        var callback = callbackRows.Length == 1 ? System.Text.RegularExpressions.Regex.Match((string)callbackRows[0]["detail"] ?? "", @"waiting teams=(\d+); party members=(\d+); ready teams=(\d+);") : null;
        var guide = guideRows.Length == 1 ? System.Text.RegularExpressions.Regex.Match((string)guideRows[0]["detail"] ?? "", @"Waiting teams=(\d+); party members=(\d+); ready teams=(\d+);") : null;
        bool callEvidence = cleaningEvidence && readyRows.Length == 1 && ((string)readyRows[0]["detail"] ?? "").StartsWith("FOOD01 observed;", StringComparison.Ordinal) &&
            callback != null && callback.Success && guide != null && guide.Success &&
            int.TryParse(callback.Groups[1].Value, out int calledTeams) && calledTeams > 0 &&
            int.TryParse(callback.Groups[2].Value, out int calledMembers) && calledMembers > 0 &&
            Array.IndexOf(eventObjects, callbackRows[0]) < Array.IndexOf(eventObjects, guideRows[0]);
        bool arrived = callEvidence && int.TryParse(guide.Groups[1].Value, out int waitingTeams) && waitingTeams > 0 &&
            int.TryParse(guide.Groups[2].Value, out int waitingMembers) && waitingMembers > 0 &&
            int.TryParse(guide.Groups[3].Value, out int readyTeams) && readyTeams > 0;
        string[] guideKinds = { "CUSTOMER_CALL_READY", "CUSTOMER_CALL_CALLBACK", "CUSTOMER_GUIDE_INPUT_ACCEPTED",
            "CUSTOMER_GUIDE_TABLE_ASSIGNED", "CUSTOMER_GUIDE_ARRIVAL_OBSERVED", "CUSTOMER_GUIDE_SEATED_OBSERVED", "CUSTOMER_ORDER_UNSUPPORTED" };
        var indices = guideKinds.Select(k => Array.FindIndex(eventObjects, e => (string)e["kind"] == k)).ToArray();
        bool orderedGuide = guideKinds.All(k => eventObjects.Count(e => (string)e["kind"] == k) == 1) &&
            indices.All(i => i >= 0) && indices.Zip(indices.Skip(1), (a, b) => a < b).All(x => x);
        bool guideEvidence = cleaningEvidence && orderedGuide && callback != null && callback.Success &&
            ((string)eventObjects[indices[0]]["detail"] ?? "").StartsWith("FOOD01 observed;", StringComparison.Ordinal) &&
            int.TryParse(callback.Groups[1].Value, out int guideCalledTeams) && guideCalledTeams > 0 &&
            int.TryParse(callback.Groups[2].Value, out int guideCalledMembers) && guideCalledMembers > 0 &&
            ((string)eventObjects[indices[3]]["detail"] ?? "").StartsWith("Party bound to Floor1/Table1;", StringComparison.Ordinal) &&
            (string)eventObjects[indices[4]]["detail"] == "Existing table-use arrival state observed." &&
            (string)eventObjects[indices[5]]["detail"] == "Existing table-use seating state observed." &&
            (string)eventObjects[indices[6]]["detail"] == "Table assignment=True; arrival=True; seating=True; no order input was issued.";
        string[] servingKinds = { "FIRST_ORDER_ACCEPTED", "FIRST_ORDER_BURNER_OBSERVED", "FIRST_ORDER_COOKING_COMPLETED", "FIRST_SERVING_STARTED", "FIRST_EATING_COMPLETED", "FIRST_SETTLEMENT_CALLBACK", "FIRST_COIN_AREA_COUNT_INCREASE", "FIRST_COIN_AREA_VALUE_INCREASE", "TABLE_CLEANING_UNSUPPORTED" };
        int[] servingIndices = servingKinds.Select(k => Array.FindIndex(eventObjects, e => (string)e["kind"] == k)).ToArray();
        bool uniqueServing = servingKinds.All(k => eventObjects.Count(e => (string)e["kind"] == k) == 1) && servingIndices.All(i => i >= 0);
        var countMatch = uniqueServing ? System.Text.RegularExpressions.Regex.Match((string)eventObjects[servingIndices[6]]["detail"] ?? "", @"^Captured table coin area count (\d+)→(\d+); wallet collection is separate\.$") : null;
        var valueMatch = uniqueServing ? System.Text.RegularExpressions.Regex.Match((string)eventObjects[servingIndices[7]]["detail"] ?? "", @"^Captured table coin area value (\d+)→(\d+); wallet collection is separate\.$") : null;
        bool servingEvidence = uniqueServing && cleaningEvidence && callback != null && callback.Success &&
            servingIndices[0] < servingIndices[1] && servingIndices[1] < servingIndices[2] && servingIndices[2] < servingIndices[3] &&
            servingIndices.Skip(4).Take(4).All(i => i > servingIndices[3] && i < servingIndices[8]) &&
            (string)eventObjects[servingIndices[0]]["detail"] == "Existing tutorial button; identical game order accepted at Floor1/Table1. Burner and completion are separate observations." &&
            (string)eventObjects[servingIndices[1]]["detail"] == "Same order identity observed on a reported active burner; cooking completion is separate." &&
            ((string)eventObjects[servingIndices[2]]["detail"] ?? "").StartsWith("Same order identity reports cooking complete;", StringComparison.Ordinal) &&
            (string)eventObjects[servingIndices[3]]["detail"] == "Existing tutorial button accepted same-order serving; meal and settlement are separate observations." &&
            (string)eventObjects[servingIndices[4]]["detail"] == "Captured order reports meal completion; no visual rendering claim." &&
            (string)eventObjects[servingIndices[5]]["detail"] == "Captured table-use settlement callback claimed; payout and resource cleanup remain separate." &&
            countMatch != null && countMatch.Success && valueMatch != null && valueMatch.Success &&
            long.TryParse(countMatch.Groups[1].Value, out long coinCountBefore) && long.TryParse(countMatch.Groups[2].Value, out long coinCountAfter) && coinCountAfter > coinCountBefore &&
            long.TryParse(valueMatch.Groups[1].Value, out long coinValueBefore) && long.TryParse(valueMatch.Groups[2].Value, out long coinValueAfter) && coinValueAfter > coinValueBefore &&
            (string)eventObjects[servingIndices[8]]["detail"] == "Eating complete=True; settlement callback=True; coin count increased=True; coin-area value increased=True; no table-cleaning input was issued.";
        string[] cleanupKinds = { "TABLE_CLEANING_TOUCH_INVOKED", "TABLE_CLEANING_STATE_OBSERVED", "GARBAGE_TOUCH_INVOKED", "GARBAGE_POOL_RETURN_OBSERVED", "COIN_TOUCH_INVOKED", "COIN_POOL_RETURN_OBSERVED", "WALLET_DELTA_OBSERVED", "AFTER_COIN_COLLECTION_UNSUPPORTED" };
        int[] cleanupIndices = cleanupKinds.Select(k => Array.FindIndex(eventObjects, e => (string)e["kind"] == k)).ToArray();
        bool cleanupUnique = cleanupKinds.All(k => eventObjects.Count(e => (string)e["kind"] == k) == 1) && cleanupIndices.All(i => i >= 0);
        var wallet = cleanupUnique ? System.Text.RegularExpressions.Regex.Match((string)eventObjects[cleanupIndices[6]]["detail"] ?? "", @"^Wallet (\d+) to (\d+); expected collected area=(\d+)\.$") : null;
        var collected = cleanupUnique ? System.Text.RegularExpressions.Regex.Match((string)eventObjects[cleanupIndices[4]]["detail"] ?? "", @"^Existing coin pointer event invoked once; count=(\d+); area value=(\d+)\.$") : null;
        bool servingPrefix = servingKinds.Take(8).All(k => eventObjects.Count(e => (string)e["kind"] == k) == 1) && servingIndices.Take(8).All(i => i >= 0);
        bool cleanupEvidence = cleanupUnique && servingPrefix && cleaningEvidence &&
            cleanupIndices.Zip(cleanupIndices.Skip(1), (a, b) => a < b).All(x => x) && servingIndices[3] < cleanupIndices[0] &&
            ((string)eventObjects[cleanupIndices[1]]["detail"] ?? "").StartsWith("Table state after input=Empty;", StringComparison.Ordinal) &&
            (string)eventObjects[cleanupIndices[3]]["detail"] == "Owning garbage area and active garbage pool are empty." &&
            (string)eventObjects[cleanupIndices[5]]["detail"] == "Active coin pool=0; area count=0; area value=0." &&
            (string)eventObjects[cleanupIndices[7]]["detail"] == "Coin pool return and wallet delta observed; exact source attribution is not instrumented. Later sink tutorial is not automated." &&
            wallet != null && wallet.Success && collected != null && collected.Success &&
            long.TryParse(collected.Groups[1].Value, out long collectedCount) && collectedCount > 0 &&
            long.TryParse(collected.Groups[2].Value, out long collectedValue) &&
            long.TryParse(wallet.Groups[1].Value, out long walletBefore) &&
            long.TryParse(wallet.Groups[2].Value, out long walletAfter) && long.TryParse(wallet.Groups[3].Value, out long expectedArea) &&
            expectedArea > 0 && collectedValue == expectedArea && walletAfter >= walletBefore && walletAfter - walletBefore == expectedArea;
        if (mode == "observe-cleanup" && end == "TUTORIAL_OBSERVATION_BLOCKED" && phase == "AFTER_COIN_COLLECTION_UNSUPPORTED" && cleanupEvidence)
            result = "테이블 청소·쓰레기/코인 반환 확인 · 지갑 " + wallet.Groups[1].Value + "→" + wallet.Groups[2].Value + " · 코인 구역 값과 지갑 증가 일치, 정확한 지급 출처 미확인 · 싱크대 입력 미지원";
        else if (mode == "observe-cleanup" && phase == "AFTER_COIN_COLLECTION_UNSUPPORTED")
            result = "청소·반환 또는 지갑 증가 근거 미확인 · 원본 기록 확인 필요";
        else if (mode == "observe-serve" && end == "TUTORIAL_OBSERVATION_BLOCKED" && phase == "TABLE_CLEANING_UNSUPPORTED" && servingEvidence)
            result = "서빙 시작·식사 완료·정산 콜백 확인 · 테이블 코인 표시 " + countMatch.Groups[1].Value + "→" + countMatch.Groups[2].Value + "개 / " + valueMatch.Groups[1].Value + "→" + valueMatch.Groups[2].Value + "코인 · 지갑 수거 미확인 · 테이블 청소 입력 미지원";
        else if (mode == "observe-serve" && phase == "TABLE_CLEANING_UNSUPPORTED")
            result = "서빙·식사·정산 또는 코인 표시 근거 미확인 · 지갑 수거 미확인";
        else if (mode == "observe-guide" && end == "TUTORIAL_OBSERVATION_BLOCKED" && phase == "CUSTOMER_ORDER_UNSUPPORTED" && guideEvidence)
            result = "손님 안내 입력·테이블 배정·도착·착석 확인 · 주문 입력 미지원";
        else if (mode == "observe-guide" && phase == "CUSTOMER_ORDER_UNSUPPORTED")
            result = "손님 안내·착석 근거 미확인 · 원본 기록 확인 필요";
        else if (mode == "observe-call" && end == "TUTORIAL_OBSERVATION_BLOCKED" && phase == "CUSTOMER_GUIDE_UNSUPPORTED" && callEvidence)
            result = "손님 호출 콜백 확인 · " + (arrived ? "안내 시 도착 팀 확인" : "안내 시 도착 미확인") + " · 손님 안내 입력 미지원";
        else if (mode == "observe-call" && phase == "CUSTOMER_GUIDE_UNSUPPORTED")
            result = "손님 호출 근거 미확인 · 원본 기록 확인 필요";
        else if (mode == "observe-clean" && end == "TUTORIAL_OBSERVATION_BLOCKED" && phase == "AFTER_FIRST_CLEANING" && cleaningEvidence)
            result = "첫 청소 버튼 이벤트 3회·대상 비활성 보고 확인 · 다음 단계 미지원";
        else if (mode == "observe-clean" && phase == "AFTER_FIRST_CLEANING")
            result = "청소 관찰 근거 미확인 · 원본 기록 확인 필요";
        else if (mode == "observe" && end == "TUTORIAL_OBSERVATION_BLOCKED" && phase == "WAITING_FIRST_CLEANING_TOUCH")
            result = "첫 청소 입력 대기 도달 · 이후 입력 미구현";
        else if (end == "USER_STOP_BEFORE_STAGE") result = "사용자 중단 · 튜토리얼 미완료";
        else if (end == "PREPARATION_TIMEOUT" && phase == "TIMEOUT") result = "준비 제한 시간 초과 · 튜토리얼 미완료";
        else result = "관찰 중단 또는 차단 · 원본 종료 " + (end ?? "미확인") + " / 단계 " + (phase ?? "미확인");
        string cleanup = report["cleanupConfirmed"]?.Type == JTokenType.Boolean
            ? ((bool)report["cleanupConfirmed"] ? "소유 정리 확인" : "소유 정리 미완료") : "소유 정리 미확인";
        string elapsed = observation["preparationSeconds"]?.Type == JTokenType.Float || observation["preparationSeconds"]?.Type == JTokenType.Integer
            ? Convert.ToDouble(((JValue)observation["preparationSeconds"]).Value, CultureInfo.InvariantCulture).ToString("0.0", CultureInfo.InvariantCulture) + "초"
            : "시간 미확인";
        return result + " · " + elapsed + " · " + cleanup + (earlySeedUnconfirmed ? " · 게임 난수 적용 미확인" : "") + " · 종료 코드 " + exitCode +
            " · 원본 INCONCLUSIVE · 성장 미실행";
    }

    private static string DescribeCompleteObservation(JObject report, JObject request, int exitCode, string mismatch)
    {
        try
        {
            bool earlyStop = (string)report?["end"] == "USER_STOP_BEFORE_STAGE" && mismatch == "게임 난수 시드 적용 확인 없음";
            if (report == null || request == null || (!string.IsNullOrEmpty(mismatch) && !earlyStop) ||
                request["loadSlot"]?.Type != JTokenType.Integer || (int)request["loadSlot"] != 0 ||
                request["saveSlot"]?.Type != JTokenType.Integer || (int)request["saveSlot"] != 0 ||
                (string)report["status"] != "INCONCLUSIVE") return "자연 튜토리얼·성장 결과 미확인 · 요청·보고서 대조 필요";
            var observation = report["tutorialObservation"] as JObject;
            if (observation == null || (string)observation["mode"] != "observe-complete")
                return "자연 튜토리얼·성장 결과 미확인 · 모드 누락 또는 불일치";
            var events = observation["events"] as JArray;
            var rows = events == null ? new JObject[0] : events.OfType<JObject>().ToArray();
            string[] kinds = { "SINK_BOWLS_BEFORE", "SINK_WASHING_OBSERVED", "SINK_EMPTY_OBSERVED", "NATURAL_TUTORIAL_COMPLETE" };
            int[] index = kinds.Select(k => Array.FindIndex(rows, e => (string)e["kind"] == k)).ToArray();
            bool complete = events != null && rows.Length == events.Count &&
                kinds.All(k => rows.Count(e => (string)e["kind"] == k) == 1) && index.All(i => i >= 0) &&
                index.Zip(index.Skip(1), (a, b) => a < b).All(x => x) &&
                System.Text.RegularExpressions.Regex.IsMatch((string)rows[index[0]]["detail"] ?? "", @"^Owned tutorial sink has [1-9]\d* dirty dishes; game tutorial performs washing\.$") &&
                (string)rows[index[1]]["detail"] == "Original tutorial started sink touch washing; no extra sink input was injected." &&
                (string)rows[index[2]]["detail"] == "Dirty dishes reached zero during original tutorial washing." &&
                (string)rows[index[3]]["detail"] == "Owned non-skip completion operation succeeded once, tutorial closed; growth binding follows." &&
                (string)observation["phase"] == "NATURAL_TUTORIAL_COMPLETE";
            string end = (string)report["end"] ?? "미확인", runner = (string)report["runnerEnd"] ?? "미확인";
            string stage;
            if (complete) stage = "자연 튜토리얼 완료 확인";
            else if (end == "USER_STOP_BEFORE_STAGE") stage = "튜토리얼 중 사용자 중단 · 완료 미확인";
            else if (end == "PREPARATION_TIMEOUT") stage = "튜토리얼 준비 시간 초과 · 완료 미확인";
            else stage = "자연 튜토리얼 완료 미확인 · 단계 " + ((string)observation["phase"] ?? "미확인");
            string growth = runner == "NOT_STARTED" ? "성장 실행 미시작" :
                complete && end == "Complete" && runner == "Complete" ? "성장 실행 정상 종료" :
                complete && runner == "UserStop" ? "성장 실행 중 사용자 중단" :
                "성장 결과 확인 필요 · 원본 runner " + runner + " / 종료 " + end;
            string elapsed = observation["preparationSeconds"]?.Type == JTokenType.Float || observation["preparationSeconds"]?.Type == JTokenType.Integer
                ? ((double)observation["preparationSeconds"]).ToString("0.0", CultureInfo.InvariantCulture) + "초" : "미확인";
            string ledgerText = "거래 관찰 미확인";
            var ledger = report["ledger"] as JObject;
            if (ledger != null && (string)ledger["status"] == "OBSERVED_BALANCED" &&
                (bool?)ledger["closingObserved"] == true && (bool?)ledger["netObserved"] == true &&
                (bool?)ledger["eventLimitReached"] == false && (bool?)ledger["discontinuity"] == false &&
                ledger["opening"]?.Type == JTokenType.Integer && ledger["closing"]?.Type == JTokenType.Integer &&
                ledger["observedNet"]?.Type == JTokenType.Integer)
            {
                long opening = (long)ledger["opening"], closing = (long)ledger["closing"], net = (long)ledger["observedNet"];
                if ((decimal)opening + net == closing) ledgerText = "관찰 거래 잔액 " + opening + "→" + closing + " (순변화 " + net + ")";
            }
            string cleanup = report["cleanupConfirmed"]?.Type == JTokenType.Boolean
                ? ((bool)report["cleanupConfirmed"] ? "소유 세션 정리 확인" : "소유 세션 정리 미완료") : "소유 세션 정리 미확인";
            return stage + " · 튜토리얼 준비 " + elapsed + " · " + growth + " · " + ledgerText + " · " + cleanup +
                (earlyStop ? " · 게임 난수 적용 미확인" : "") + " · 종료 코드 " + exitCode + " · 원본 INCONCLUSIVE";
        }
        catch (Exception) { return "자연 튜토리얼·성장 결과 미확인 · 기록 형식 오류"; }
    }

    private static string DescribeSlots(JObject report, JObject request)
    {
        if (request == null || request["loadSlot"]?.Type != JTokenType.Integer || request["saveSlot"]?.Type != JTokenType.Integer)
            return "미확인 · 이전 요청에 슬롯 번호 기록 없음";
        int load = (int)request["loadSlot"], save = (int)request["saveSlot"];
        if (load < 0 || load > 3 || save < 0 || save > 3) return "미확인 · 잘못된 슬롯 요청";
        string Describe(int number, string field, string completed)
        {
            string prefix = number == 0 ? "요청 없음" : "슬롯 " + number + " 요청";
            var status = report?[field];
            if (status?.Type != JTokenType.String) return prefix + " · 결과 미기록";
            string value = (string)status;
            if (value == "NOT_REQUESTED" && number == 0) return prefix + " · 요청 없음 보고";
            if (value == completed && number != 0) return prefix + " · 완료 보고";
            if (field == "slotSaveStatus" && number != 0 && value == "AWAITING_USER_CONFIRMATION")
                return prefix + " · 기존 슬롯 보존 · 사용자 확인 대기";
            if (value == "NOT_ATTEMPTED" || value == "LOADED_NOT_RESTORED" || value == "SKIPPED_NON_COMPLETE")
                return prefix + " · 미완료 보고 (" + value + ")";
            if (value != null && value.StartsWith("REJECTED_", StringComparison.Ordinal))
                return prefix + " · 실패 보고";
            return prefix + " · 불일치 또는 알 수 없는 상태";
        }
        return "불러오기: " + Describe(load, "slotLoadStatus", "RESTORED_SYNTHETIC_ROWS") +
               " / 저장: " + Describe(save, "slotSaveStatus", "PUBLISHED") +
               " · 슬롯 번호는 요청 기록 기준";
    }

    // Payload validation shared by ordinary GUI recovery and exact smoke attach.
    // Existing plans are checked in full; a current GUI request may precede its plan.
    // This grants no native ownership and never opens a PID, starts or writes work.
    private static JObject ReadSharedUiBinding(JObject request, string id, out string folder, out string marker, out bool current)
    {
        if (!AP01SharedUiReservation.Matches(request, id) && !AP01SharedUiReservation.MatchesReviewedBatch(request, id))
            throw new InvalidDataException("공통 UI 요청 계약 불일치");
        string runs = Path.Combine(QaProject, "QARuns"), intents = Path.Combine(runs, "ui-requests"), intent = Path.Combine(intents, id + ".json");
        folder = Path.Combine(EvidenceRoot, "sequential-" + id); marker = Path.Combine(runs, "active-batch.json");
        foreach (string path in new[] { runs, intents, intent }) NoReparse(path);
        if (!JToken.DeepEquals(JObject.Parse(File.ReadAllText(intent)), request))
            throw new InvalidDataException("불변 UI 요청과 복구 후보 불일치");
        current = File.Exists(marker);
        if (Directory.Exists(marker)) throw new InvalidDataException("현재 예약 경로 형식 불일치");
        if (current)
        {
            NoReparse(marker);
            if (!JToken.DeepEquals(JObject.Parse(File.ReadAllText(marker)), request))
                throw new InvalidDataException("현재 예약과 불변 UI 요청 불일치");
        }
        string planPath = Path.Combine(folder, "batch-request.json");
        if (Directory.Exists(planPath)) throw new InvalidDataException("실행 계획 경로 형식 불일치");
        if (!File.Exists(planPath)) return null;
        NoReparse(EvidenceRoot); NoReparse(folder); NoReparse(planPath);
        var plan = JObject.Parse(File.ReadAllText(planPath));
        bool matches = (int?)request["schemaVersion"] == 2 ? AP01SharedUiReservation.MatchesCurrentPlan(plan, request) :
            (string)request["route"] == "SHARED_BATCH_V2" ? AP01SharedUiReservation.MatchesReviewedBatchPlan(plan, request) :
            AP01SharedUiReservation.MatchesWorkerPlan(plan, id);
        if (!matches) throw new InvalidDataException("불변 UI 요청과 전체 실행 계획 불일치");
        return plan;
    }

    private static void BindSharedUiRequest(JObject request, string id, string folder, string marker)
    {
        batchRequest = request; batchId = id; batchFolder = folder; batchMarker = marker;
        RetainSharedRequestForDisplay(request, id, folder);
        sharedSingleActive = (string)request["route"] == "SHARED_SINGLE_V2";
        sharedReviewedBatchActive = !sharedSingleActive;
        sharedStopPending = File.Exists(Path.Combine(QaProject, "QARuns", "ui-requests", id + "-stop-request.json"));
        unresolved = true;
        Status = "동일 요청의 관리자 기록 확인 중 · " + id;
        BatchProgress = "재접속 · 새 Player를 시작하지 않고 기존 결과 확인";
        LastBatchPath = Directory.Exists(folder) ? folder : null;
    }

    private static void DisplaySharedUiHistory(JObject request, string id, string folder, JObject plan)
    {
        LastBatchPath = plan == null ? null : folder;
        BatchProgress = "과거 UI 요청 기록 · 현재 실행에 연결하지 않음 · " + id;
        BatchOutcome = plan == null ? "요청 보존 · 실행 계획 미확인 · 현재 점유 별도" : "요청·계획 기록 확인 · 종료 증거 미확인 · 현재 점유 별도";
        TutorialStatus = DescribeSharedTutorialTerminalStatus(request, id, null);
        if (plan == null) return;
        string summaryPath = Path.Combine(folder, "batch-summary.json"), receiptPath = Path.Combine(folder, "batch-release.json");
        if (!File.Exists(summaryPath) || !File.Exists(receiptPath)) return;
        NoReparse(summaryPath); NoReparse(receiptPath);
        var summary = JObject.Parse(File.ReadAllText(summaryPath));
        var receipt = JObject.Parse(File.ReadAllText(receiptPath));
        if (!AP01SharedUiReservation.ReleasedReceiptMatches(summary, receipt, id, HashFile(summaryPath)) ||
            CheckBatchSummary(plan, summary, request).Length != 0)
            throw new InvalidDataException("과거 실행 결과·계획·해제 영수증 출처 불일치");
        BatchOutcome = "과거 실행 결과 " + (string)summary["status"] + " · 기록된 점유 해제 · 현재 점유와 게임 판정 별도";
        TutorialStatus = DescribeSharedTutorialTerminalStatus(request, id, (string)summary["status"]);
        foreach (var row in (JArray)summary["runs"])
            BatchOutcome += "\n실행기 " + (string)row["status"] + " · 원본 " + ((string)row["sourceStatus"] ?? "미수집") +
                " · 종료 코드 " + (row["exitCode"]?.ToString() ?? "미수집") + " · 내부 정리 " + ((string)row["internalCleanup"] ?? "UNKNOWN");
    }
    private static bool TryRecoverSharedSingleCandidate(bool canonicalOnly = false)
    {
        string runs = Path.Combine(QaProject, "QARuns");
        string marker = Path.Combine(runs, "active-batch.json");
        JObject request = null;
        bool selectedCurrent = File.Exists(marker);
        if (selectedCurrent)
        {
            NoReparse(marker);
            request = JObject.Parse(File.ReadAllText(marker));
            string id = (string)request["batchId"];
            if (canonicalOnly ? !AP01SharedUiReservation.MatchesCurrentRequest(request, id) :
                !AP01SharedUiReservation.Matches(request, id) && !AP01SharedUiReservation.MatchesReviewedBatch(request, id)) return false;
        }
        else
        {
            string intents = Path.Combine(runs, "ui-requests");
            if (!Directory.Exists(intents)) return false;
            NoReparse(intents);
            // Request snapshots have canonical IDs. Attempt/diagnostic files
            // cannot become a new request, and no process is opened by PID.
            var files = Directory.EnumerateFiles(intents, "*.json").Where(p =>
                Guid.TryParseExact(Path.GetFileNameWithoutExtension(p), "N", out var parsed) && parsed != Guid.Empty &&
                parsed.ToString("N") == Path.GetFileNameWithoutExtension(p)).Take(129)
                .OrderByDescending(File.GetLastWriteTimeUtc).ToArray();
            if (files.Length > 128) throw new InvalidDataException("UI 요청 조회 상한 초과 · 현재 요청을 임의 선택하지 않았습니다.");
            foreach (string file in files)
            {
                NoReparse(file);
                var candidate = JObject.Parse(File.ReadAllText(file));
                if (!AP01SharedUiReservation.MatchesCurrentRequest(candidate, Path.GetFileNameWithoutExtension(file))) continue;
                request = candidate;
                break;
            }
        }
        if (request == null) return false;
        string requestId = (string)request["batchId"];
        try
        {
            var plan = ReadSharedUiBinding(request, requestId, out string folder, out string currentMarker, out bool current);
            if (!current)
            {
                DisplaySharedUiHistory(request, requestId, folder, plan);
                return false; // Recover checks current occupancy separately under its existing lease.
            }
            BindSharedUiRequest(request, requestId, folder, currentMarker);
            return true;
        }
        catch (Exception ex)
        {
            if (selectedCurrent || File.Exists(marker) || Directory.Exists(marker)) throw;
            BatchProgress = "과거 UI 요청 기록 · 활성 연결 없음 · " + requestId;
            BatchOutcome = "과거 자료 대조 미완료 · " + ex.GetType().Name + " · 현재 점유 별도";
            return false;
        }
    }

    private static bool SharedResourcesFreeUnderLease()
    {
        string runs = Path.Combine(QaProject, "QARuns");
        foreach (string name in new[] { "active-run.json", "active-batch.json", "recovery-in-progress.json",
            "supervised-recovery-in-progress.json", "release-in-progress.json", "batch-release-in-progress.json" })
            if (File.Exists(Path.Combine(runs, name)) || Directory.Exists(Path.Combine(runs, name))) return false;
        return true;
    }

    private static bool TryFinishSharedUiState(string qualityProblem)
    {
        if (batchRequest == null || string.IsNullOrEmpty(batchId) || string.IsNullOrEmpty(batchFolder)) return false;
        string runs = Path.Combine(QaProject, "QARuns");
        if (!TryAcquireLaunchLease(runs)) return false;
        try
        {
            if (!SharedResourcesFreeUnderLease()) return false;
            string summaryPath = Path.Combine(batchFolder, "batch-summary.json"), receiptPath = Path.Combine(batchFolder, "batch-release.json");
            string resultStatus = null;
            if (File.Exists(summaryPath) && File.Exists(receiptPath))
            {
                foreach (string p in new[] { batchFolder, summaryPath, receiptPath }) NoReparse(p);
                var summary = JObject.Parse(File.ReadAllText(summaryPath));
                var receipt = JObject.Parse(File.ReadAllText(receiptPath));
                if (!AP01SharedUiReservation.ReleasedReceiptMatches(summary, receipt, batchId, HashFile(summaryPath))) return false;
                resultStatus = (string)summary["status"];
                if (qualityProblem == null && File.Exists(Path.Combine(batchFolder, "batch-request.json")))
                {
                    string planPath = Path.Combine(batchFolder, "batch-request.json"); NoReparse(planPath);
                    string mismatch = CheckBatchSummary(JObject.Parse(File.ReadAllText(planPath)), summary, batchRequest);
                    if (mismatch.Length > 0) qualityProblem = mismatch;
                }
            }
            else
            {
                if (!AP01SharedUiReservation.MatchesCurrentRequest(batchRequest, batchId)) return false;
                string intentPath = Path.Combine(runs, "ui-requests", batchId + ".json");
                if (!File.Exists(intentPath)) return false;
                NoReparse(intentPath);
                if (!JToken.DeepEquals(JObject.Parse(File.ReadAllText(intentPath)), batchRequest)) return false;
                string terminalPath = Path.Combine(batchFolder, "worker-terminal.json");
                string attemptPath = Path.Combine(runs, "ui-requests", batchId + "-launch-attempt.json");
                if (File.Exists(terminalPath))
                {
                    NoReparse(batchFolder); NoReparse(terminalPath);
                    var terminal = JObject.Parse(File.ReadAllText(terminalPath));
                    if ((int?)terminal["schemaVersion"] != 1 || (string)terminal["batchId"] != batchId ||
                        (string)terminal["requestId"] != batchId || terminal["playerCreationAttempted"]?.Type != JTokenType.Boolean ||
                        (bool)terminal["playerCreationAttempted"] || (string)terminal["occupancyState"] != "NOT_STARTED") return false;
                    resultStatus = "NOT_STARTED · " + (string)terminal["reason"];
                }
                else if (!File.Exists(attemptPath) && !Directory.Exists(attemptPath))
                    resultStatus = "NOT_STARTED · 관리자 생성 호출 전 요청 보존";
                else return false; // Start exception/null or absent acknowledgement is ambiguous.
            }
            LastBatchPath = Directory.Exists(batchFolder) ? batchFolder : null;
            TutorialStatus = DescribeSharedTutorialTerminalStatus(batchRequest, batchId, resultStatus);
            BatchOutcome = "실행 결과 " + resultStatus + " · 현재 점유 해제 확인" +
                (string.IsNullOrEmpty(qualityProblem) ? " · 게임 판정·내부 정리는 별도" : " · 자료 대조 미완료: " + qualityProblem);
            Status = BatchOutcome;
            BatchProgress = "관리자 종료 기록 확인 · " + batchId;
            if (CollectionStatus == "실행기 수집 대기")
                CollectionStatus = "수집 자료 미확인 · 현재 점유 해제 확인 · 실행 결과 " + resultStatus;
            if (sharedSingleActive) SingleStopStatus = resultStatus == "STOPPED" ? "중단 기록 확인 · 게임 판정 별도" : "중단 결과는 해당 회차 기록 참조";
            batchProcess?.Dispose(); batchProcess = null;
            sharedSingleActive = sharedReviewedBatchActive = sharedStopPending = singleStopRequested = batchStopRequested = false;
            batchId = batchFolder = batchMarker = null; batchRequest = null;
            unresolved = false;
            return true;
        }
        catch (Exception ex)
        {
            unresolved = true;
            Status = "관리자 해제 증거 읽기 실패 · " + ex.GetType().Name;
            return false;
        }
        finally { ReleaseLaunchLease(); }
    }

    private static void RecoverSharedUi() => RecoverSharedUiState(true);
    private static void Recover() => RecoverSharedUiState(false);
    internal static bool RefreshSharedExecutionState(out string reason)
    {
        // An Editor opened during an external run may retain the initial busy
        // display. Reuse the existing canonical reader and exclusive lease;
        // never clear reservations or infer ownership from a historical PID.
        if (!IsQaProject() || process != null || collector != null || batchProcess != null ||
            singleWorker != null || launchLease != null || EditorApplication.isPlayingOrWillChangePlaymode ||
            EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            reason = "현재 작업 중에는 상태를 다시 확인할 수 없습니다.";
            return false;
        }
        RecoverSharedUiState(true);
        reason = Status;
        return !Busy;
    }
    private static void RecoverSharedUiState(bool canonicalOnly)
    {
        if (!IsQaProject() || process != null || collector != null || batchProcess != null || singleWorker != null || launchLease != null) return;
        try
        {
            string runs = Path.Combine(QaProject, "QARuns");
            if (!Directory.Exists(runs)) { unresolved = false; return; }
            NoReparse(runs);
            if (TryRecoverSharedSingleCandidate(canonicalOnly)) return;
            if (!TryAcquireLaunchLease(runs))
            {
                unresolved = true; Status = "QA 실행 관리자가 공통 잠금 사용 중 · 새 실행 차단"; return;
            }
            try
            {
                unresolved = !SharedResourcesFreeUnderLease();
                if (unresolved)
                {
                    Status = "기존 실행 점유 확인 불가 · 기록 보존 · 새 실행 차단";
                    SingleStopStatus = "과거 PID를 열거나 새로운 소유권을 주장하지 않았습니다.";
                }
                else Status = "현재 공유 자원 점유 없음 · 이전 게임 판정 별도";
            }
            finally { ReleaseLaunchLease(); }
        }
        catch (Exception ex) { unresolved = true; Status = "실행 기록 확인 실패 · " + ex.GetType().Name; }
    }
    private static void Update()
    {
        if (batchProcess != null || ((sharedSingleActive || sharedReviewedBatchActive) && batchRequest != null)) { UpdateBatch(); return; }
        if (singleWorker != null) { UpdateSingleWorker(); return; }
        if (process == null && collector == null) return;
        try
        {
            if (collector != null)
            {
                if (!collector.HasExited) return;
                int collectorExit = collector.ExitCode;
                string output = collector.StandardOutput.ReadToEnd(), error = collector.StandardError.ReadToEnd();
                collector.Dispose(); collector = null;
                string folder = Path.Combine(QaProject, "QARuns", runId, "collected");
                if (collectorExit != 0 || !output.StartsWith("COLLECTED ", StringComparison.Ordinal) || !Directory.Exists(folder))
                {
                    PreserveUnresolved("수집 실패 · 종료 코드 " + collectorExit + " · " + error.Trim());
                    return;
                }
                else
                {
                    NoReparse(folder);
                    foreach (string name in new[] { "player-report.json", "events.csv", "ledger.csv", "collection.json" }) NoReparse(Path.Combine(folder, name));
                    var metadata = JObject.Parse(File.ReadAllText(Path.Combine(folder, "collection.json")));
                    if ((string)metadata["runId"] != runId || !SameExistingFile((string)metadata["sourceLog"], logPath) ||
                        (string)metadata["sourceLogSha256"] != HashFile(logPath))
                        throw new InvalidOperationException("수집 결과와 실행 로그가 일치하지 않습니다.");
                    var collectedReport = JObject.Parse(File.ReadAllText(Path.Combine(folder, "player-report.json")));
                    if (!CollectedMatchesUniqueLogReport(logPath, Path.Combine(folder, "player-report.json"),
                            (string)metadata["sourceLogSha256"], collectedReport) ||
                        !CanReleaseCompletedRun(completedPlayerExitCode, completedPlayerReport, collectedReport,
                        completedReportMismatch, (string)metadata["sourceStatus"]))
                    {
                        PreserveUnresolved("수집 결과 또는 소유 정리 미확인 · 예약 보존");
                        return;
                    }
                    LastCollectionPath = folder;
                    CollectionStatus = "수집 완료 · 원본 실행 판정은 그대로 유지";
                }
                ReleaseReservation();
                return;
            }
            if (!process.HasExited) return;
            int exit = process.ExitCode;
            bool found = false; string result = ""; JObject finalReport = null;
            if (File.Exists(logPath))
            {
                NoReparse(logPath);
                foreach (string line in File.ReadLines(logPath))
                {
                    const string prefix = "AP01_PLAYER_RUN_REPORT ";
                    if (!line.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    var report = JObject.Parse(line.Substring(prefix.Length));
                    if (found) throw new InvalidOperationException("실행 보고서가 둘 이상입니다.");
                    found = true; finalReport = report; result = (string)report["end"] + " / " + (string)report["status"];
                }
            }
            string mismatch = ReportMismatch(finalReport, requested);
            completedPlayerExitCode = exit; completedPlayerReport = finalReport == null ? null : (JObject)finalReport.DeepClone();
            completedReportMismatch = mismatch;
            TutorialStatus = DescribeTutorialObservation(finalReport, requested, exit, mismatch);
            if (singleStopRequested)
                SingleStopStatus = (string)finalReport?["stopRequestSource"] == "EDITOR_REQUEST"
                    ? "중단 수신 기록 확인 · 정리는 실행 결과에서 확인하세요."
                    : "중단 수신 미확인 · 정상 종료와 경합했을 수 있습니다.";
            SlotStatus = DescribeSlots(finalReport, requested);
            ConfigurationStatus = mismatch.Length == 0 ? "요청 조건 일치 · 실행 판정과 별개" : "요청 조건 미확인 · " + mismatch;
            Status = exit == 0 && found ? (mismatch.Length == 0 ? "실행 종료 · " + result : "실행 종료 · 결과 미확인 · " + mismatch + " · 원본 " + result)
                : "실행 미완료 · 종료 코드 " + exit + " · 보고서 " + (found ? result : "없음");
            process.Dispose(); process = null;
            if (!found) { PreserveUnresolved("수집 미실행 · 최종 보고서 없음 · 예약 보존"); return; }
            try
            {
                NoReparse(Collector); NoReparse(PowerShell);
                if (HashFile(Collector) != CollectorHash) throw new InvalidOperationException("승인된 수집기 해시가 다릅니다.");
                var start = new ProcessStartInfo { FileName = PowerShell, UseShellExecute = false,
                    RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
                    Arguments = "-NoProfile -File " + Quote(Collector) + " -LogPath " + Quote(logPath) + " -RunId " + runId + " -RunLocalOutput" };
                collector = Process.Start(start) ?? throw new InvalidOperationException("수집기를 시작하지 못했습니다.");
                CollectionStatus = "수집 중";
            }
            catch (Exception error) { PreserveUnresolved("수집 실패 · " + error.GetType().Name + ": " + error.Message); }
        }
        catch (Exception ex) { unresolved = true; SlotStatus = "미확인 · 결과 확인 실패"; CollectionStatus = "결과 확인 실패 · " + ex.GetType().Name; process?.Dispose(); process = null; collector?.Dispose(); collector = null; ReleaseLaunchLease(); }
    }

    private static void UpdateSingleWorker()
    {
        try
        {
            string runs = Path.Combine(QaProject, "QARuns"), run = Path.Combine(runs, runId);
            if (!singleWorker.HasExited)
            {
                if (File.Exists(markerPath))
                {
                    NoReparse(markerPath);
                    var active = JObject.Parse(File.ReadAllText(markerPath));
                    Status = (string)active["runId"] == runId ? "외부 실행기 실행 중 · " + runId : "다른 실행 예약 대기 · " + runId;
                }
                else Status = "외부 실행기 준비·정리 중 · " + runId;
                return;
            }
            int exit = singleWorker.ExitCode; singleWorker.Dispose(); singleWorker = null;
            string terminal = Path.Combine(Path.GetDirectoryName(singleIntent), "worker-terminal.json"), receipt = Path.Combine(run, "reservation-release.json");
            string runResult = Path.Combine(run, "run-result.json");
            foreach (string path in new[] { singleIntent, terminal, run, receipt, runResult }) NoReparse(path);
            if (HashFile(singleIntent) != singleIntentHash || !JToken.DeepEquals(JObject.Parse(File.ReadAllText(singleIntent)), requested))
                throw new InvalidOperationException("실행 요청 기록이 변경됐습니다.");
            var record = JObject.Parse(File.ReadAllText(terminal)); var result = record["workerResult"] as JObject; var released = JObject.Parse(File.ReadAllText(receipt));
            var durableResult = JObject.Parse(File.ReadAllText(runResult));
            if ((string)record["runId"] != runId || (string)record["requestSha256"] != singleIntentHash || (string)record["releaseState"] != "PENDING_RECEIPT" ||
                result == null || (string)result["runId"] != runId || (string)released["runId"] != runId || (string)released["status"] != "RELEASED" || !JToken.DeepEquals(result, durableResult) ||
                (int?)released["pid"] != (int?)result["pid"] || (int?)result["pid"] <= 0 ||
                result["sourceStatus"]?.Type != JTokenType.String || string.IsNullOrEmpty((string)result["sourceStatus"]) ||
                (bool?)result["cleanupConfirmed"] != true || (int?)result["exitCode"] != 0 ||
                File.Exists(markerPath) || Directory.Exists(markerPath) || File.Exists(Path.Combine(runs, "release-in-progress.json")) ||
                Directory.Exists(Path.Combine(runs, "release-in-progress.json")) || exit != 0 ||
                !new[] { "COMPLETED", "STOPPED" }.Contains((string)result["status"]))
                throw new InvalidOperationException("실행 결과 또는 예약 해제 확인이 불완전합니다.");
            Status = "실행·정리 기록 확인 · " + (string)result["status"] + " · 원본 " + (string)result["sourceStatus"];
            CollectionStatus = "수집 기록 확인 · 원본 판정 유지"; ConfigurationStatus = "실행기 대조 완료 · 상세 결과 확인 필요";
            SingleStopStatus = singleStopRequested ? "중단 요청 후 결과 확인 · 실제 수신은 보고서 참조" : "중단 요청 없음";
            requested = null; runId = null; singleIntent = null; singleIntentHash = null;
        }
        catch (Exception ex) { singleWorker?.Dispose(); singleWorker = null; unresolved = true;
            Status = "외부 실행 결과 미확인 · 예약과 기록 보존 · " + ex.GetType().Name; CollectionStatus = "미확인 · " + ex.Message; }
    }

    private static string CheckBatchSummary(JObject request, JObject summary, JObject expected)
    {
        try
        {
            bool sharedSingle = (string)expected?["route"] == "SHARED_SINGLE_V2";
            bool reviewedBatch = (string)expected?["route"] == "SHARED_BATCH_V2";
            if ((int?)expected?["schemaVersion"] == 2 && !AP01SharedUiReservation.MatchesCurrentPlan(request, expected))
                return "공통 UI 요청과 실행 계획 불일치";
            if (reviewedBatch && (!AP01SharedUiReservation.MatchesReviewedBatch(expected, (string)expected["batchId"]) ||
                                  !AP01SharedUiReservation.MatchesReviewedBatchPlan(request, expected))) return "검증된 반복 계획 불일치";
            if (request == null || summary == null || expected == null ||
                (string)request["batchId"] != (string)expected["batchId"] ||
                !(request["steps"] is JArray steps) || !(summary["runs"] is JArray results) ||
                expected["runCount"]?.Type != JTokenType.Integer ||
                (sharedSingle ? (int)expected["runCount"] != 1 : (int)expected["runCount"] < 2 || (int)expected["runCount"] > 100) ||
                expected["seed"]?.Type != JTokenType.Integer || (long)expected["seed"] < 1 || (long)expected["seed"] > int.MaxValue ||
                expected["seconds"]?.Type != JTokenType.Integer || (long)expected["seconds"] < (expected["terminationConditions"] == null ? 30 : 1) || (long)expected["seconds"] > 3600 ||
                steps.Count != (int)expected["runCount"] || summary["requestedRuns"]?.Type != JTokenType.Integer ||
                (int)summary["requestedRuns"] != steps.Count || summary["recordedRuns"]?.Type != JTokenType.Integer ||
                (int)summary["recordedRuns"] != results.Count || results.Count > steps.Count)
                return "배치 요청·결과 개수 또는 식별자 불일치";
            string mode = (string)expected["seedMode"] ?? "fixed";
            if ((mode != "fixed" && mode != "increment") ||
                (mode == "increment" && (long)expected["seed"] + steps.Count - 1 > int.MaxValue) ||
                (expected["seedMode"] != null && (request["seedMode"] == null || request["baseSeed"] == null)) ||
                (request["seedMode"] != null && (string)request["seedMode"] != mode) ||
                (mode == "increment" && request["seedMode"] == null) ||
                (request["baseSeed"] != null && (long?)request["baseSeed"] != (long?)expected["seed"]))
                return "반복 시드 방식 불일치";
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < steps.Count; ++i)
            {
                var step = steps[i] as JObject;
                string id = (string)step?["runId"];
                if (!Guid.TryParseExact(id, "N", out var parsed) || parsed == Guid.Empty || parsed.ToString("N") != id ||
                    !seen.Add(id) || (string)step["buildId"] != (string)expected["buildId"] ||
                    (long?)step["seed"] != (long?)expected["seed"] + (mode == "increment" ? i : 0) || (int?)step["seconds"] != (int?)expected["seconds"] ||
                    (string)step["goalId"] != (string)expected["goalId"] || (string)step["policyId"] != (string)expected["policyId"])
                    return "반복 회차 요청 불일치";
                if (i >= results.Count) continue;
                var row = results[i] as JObject;
                if (row == null || (string)row["runId"] != id ||
                    !(sharedSingle || reviewedBatch ? new[] { "COMPLETE", "INCOMPLETE", "TIMED_OUT", "STOPPED", "STOP_UNCONFIRMED", "NOT_STARTED" }
                                   : new[] { "COMPLETE", "INCOMPLETE", "TIMED_OUT" }).Contains((string)row["status"]))
                    return "반복 회차 결과 불일치";
                if ((string)row["status"] == "NOT_STARTED" && ((int?)expected["schemaVersion"] != 2 ||
                    row["creationAttempted"]?.Type != JTokenType.Boolean || (bool)row["creationAttempted"] ||
                    (string)row["creationState"] != "NOT_STARTED" || (string)row["occupancyState"] != "RELEASE_CONFIRMED" ||
                    row["exitCode"]?.Type != JTokenType.Null || (int?)row["pid"] != 0))
                    return "미시작 회차의 생성 전 거절 근거 불일치";
                if (new[] { "COMPLETE", "STOPPED" }.Contains((string)row["status"]) &&
                    (row["exitCode"]?.Type != JTokenType.Integer || (int)row["exitCode"] != 0 ||
                     row["sourceStatus"]?.Type != JTokenType.String || string.IsNullOrEmpty((string)row["sourceStatus"])))
                    return "완료 회차의 종료 코드 또는 원본 판정 누락";
            }
            string status = (string)summary["status"];
            if (status != "COMPLETE" && status != "INCOMPLETE" && status != "STOPPED_AFTER_CURRENT" &&
                !((sharedSingle || reviewedBatch) && status == "STOPPED")) return "배치 상태 누락";
            if (status == "STOPPED" && (results.Count < 1 || (sharedSingle && results.Count != 1) ||
                (string)results[results.Count - 1]["status"] != "STOPPED" ||
                results.Take(results.Count - 1).Any(r => (string)r["status"] != "COMPLETE")))
                return "중단 상태와 회차 결과 불일치";
            if (status == "COMPLETE" && (results.Count != steps.Count ||
                results.Any(r => (string)r["status"] != "COMPLETE"))) return "완료 상태와 회차 결과 불일치";
            if (status == "INCOMPLETE" && results.Count == steps.Count &&
                results.All(r => (string)r["status"] == "COMPLETE")) return "미완료 상태와 회차 결과 불일치";
            if (status == "STOPPED_AFTER_CURRENT" && (results.Count >= steps.Count ||
                results.Any(r => (string)r["status"] != "COMPLETE" &&
                    !((string)r["status"] == "TIMED_OUT" && r["collectionPath"]?.Type == JTokenType.String))))
                return "중단 상태와 회차 결과 불일치";
            return "";
        }
        catch (Exception) { return "배치 요청 또는 결과 형식 오류"; }
    }

    private static void UpdateBatch()
    {
        try
        {
            if (batchProcess == null ? !File.Exists(Path.Combine(batchFolder, "batch-summary.json")) : !batchProcess.HasExited)
            {
                if (EditorApplication.timeSinceStartup < nextBatchPoll) return;
                nextBatchPoll = EditorApplication.timeSinceStartup + 2;
                if ((sharedSingleActive || sharedReviewedBatchActive) && !File.Exists(Path.Combine(batchFolder, "batch-summary.json")) &&
                    TryFinishSharedUiState(null)) return;
                if ((sharedSingleActive || sharedReviewedBatchActive) && sharedStopPending)
                {
                    try { TryPublishSharedStop(); }
                    catch (IOException ex) when ((ex.HResult & 0xffff) == 32 || (ex.HResult & 0xffff) == 33) { }
                    catch (Exception ex) { sharedStopPending = false; if (sharedReviewedBatchActive) BatchOutcome = "중단 전달 미확인 · " + ex.Message; else SingleStopStatus = "중단 전달 미확인 · " + ex.Message; }
                }
                if (Directory.Exists(batchFolder)) { NoReparse(batchFolder); LastBatchPath = batchFolder; }
                string requestPath = Path.Combine(batchFolder, "batch-request.json");
                if (!File.Exists(requestPath)) { BatchProgress = (sharedSingleActive ? "단일" : "반복") + " 요청 처리 중 · Player 생성 확인 대기 · " + batchId; return; }
                NoReparse(batchFolder); NoReparse(requestPath);
                var request = JObject.Parse(File.ReadAllText(requestPath));
                var steps = request["steps"] as JArray;
                if ((string)request["batchId"] != batchId || steps == null) { BatchProgress = "요청 기록 확인 중"; return; }
                int finished = 0;
                foreach (var step in steps)
                {
                    string id = (string)step["runId"];
                    if (!Guid.TryParseExact(id, "N", out var parsed) || parsed == Guid.Empty || parsed.ToString("N") != id) break;
                    string run = Path.Combine(QaProject, "QARuns", id), result = Path.Combine(run, "run-result.json");
                    if (!File.Exists(result)) break;
                    NoReparse(run); NoReparse(result);
                    var row = JObject.Parse(File.ReadAllText(result));
                    if ((string)row["runId"] != id) break;
                    ++finished;
                }
                BatchProgress = sharedReviewedBatchActive && (sharedStopPending || singleStopRequested) ? "반복 중단 요청 접수 · 실제 수신과 정리는 종료 후 확인 · " + finished + " / " + steps.Count + "회"
                    : batchStopRequested ? "반복 중단 요청 접수 · 진행 중인 회차가 있으면 종료·수집 후 중단, 없으면 다음 회차 시작 전 중단 · " + finished + " / " + steps.Count + "회"
                    : (sharedSingleActive ? "단일" : "반복") + " 관리자 처리 중 · 종료 기록 " + finished + " / " + steps.Count + "회";
                if (sharedSingleActive || sharedReviewedBatchActive)
                    Status = (sharedSingleActive ? "단일" : "반복") + " 관리자 처리 중 · 종료 기록 " + finished + " / " + steps.Count + "회 · Player 현재 상태는 별도 확인";
                return;
            }
            int exit = batchProcess == null ? -1 : batchProcess.ExitCode;
            batchProcess?.Dispose(); batchProcess = null;
            NoReparse(batchFolder);
            LastBatchPath = batchFolder;
            string requestPathFinal = Path.Combine(batchFolder, "batch-request.json");
            string summaryPath = Path.Combine(batchFolder, "batch-summary.json");
            NoReparse(requestPathFinal); NoReparse(summaryPath);
            var requestFinal = JObject.Parse(File.ReadAllText(requestPathFinal));
            var summary = JObject.Parse(File.ReadAllText(summaryPath));
            string mismatch = CheckBatchSummary(requestFinal, summary, batchRequest);
            if (mismatch.Length != 0) throw new InvalidOperationException(mismatch);
            if ((string)summary["status"] == "STOPPED_AFTER_CURRENT" && !ValidSharedStopIntent() &&
                !ValidBatchStopRequest(Path.Combine(batchFolder, "stop-after-current.json"), batchId))
                throw new InvalidOperationException("중단 요청 기록이 확인되지 않습니다.");
            var rows = (JArray)summary["runs"];
            var stepsFinal = (JArray)requestFinal["steps"];
            for (int i = 0; i < rows.Count; ++i)
            {
                var row = (JObject)rows[i];
                bool timeoutCleaned = (string)row["status"] == "TIMED_OUT" && row["collectionPath"]?.Type == JTokenType.String;
                bool userStopped = (sharedSingleActive || sharedReviewedBatchActive) && (string)row["status"] == "STOPPED";
                bool failedReportObserved = (string)row["status"] == "INCOMPLETE" &&
                    row["exitCode"]?.Type == JTokenType.Integer && (int)row["exitCode"] != 0 &&
                    (string)row["collectionOutcome"] == "FAILED_REPORT_OBSERVATION_ONLY" && row["collectionPath"]?.Type == JTokenType.String;
                if ((string)row["status"] != "COMPLETE" && !timeoutCleaned && !userStopped && !failedReportObserved) continue;
                var step = (JObject)stepsFinal[i];
                string id = (string)step["runId"];
                string run = Path.Combine(QaProject, "QARuns", id), log = Path.Combine(run, "player.log");
                string collected = Path.Combine(run, "collected");
                string metadataPath = Path.Combine(collected, "collection.json"), reportPath = Path.Combine(collected, "player-report.json");
                NoReparse(run); NoReparse(log); NoReparse(collected); NoReparse(metadataPath); NoReparse(reportPath);
                var metadata = JObject.Parse(File.ReadAllText(metadataPath));
                var report = JObject.Parse(File.ReadAllText(reportPath));
                var expected = new JObject { ["runId"] = id, ["goalId"] = step["goalId"], ["policyId"] = step["policyId"],
                    ["policyVersion"] = step["policyVersion"] ?? new JValue(SelectedPolicyVersion((string)step["buildId"])), ["buildSha256"] = step["buildHash"], ["contentSha256"] = step["manifestHash"],
                    ["seed"] = step["seed"], ["durationSeconds"] = step["seconds"], ["tutorialMode"] = step["tutorialMode"],
                    ["loadSlot"] = step["loadSlot"], ["saveSlot"] = step["saveSlot"],
                    ["psychologyMode"] = step["psychologyMode"], ["psychologyScenario"] = step["psychologyScenario"],
                    ["psychologyRiskMode"] = step["psychologyRiskMode"] };
                if (step["terminationConditions"] != null)
                {
                    expected["terminationConditions"] = step["terminationConditions"].DeepClone();
                    expected["soundEnabled"] = step["soundEnabled"]?.DeepClone();
                    expected["randomConfigurationSeed"] = step["randomConfigurationSeed"]?.DeepClone();
                    if (step["skipIntro"] != null) expected["skipIntro"] = step["skipIntro"].DeepClone();
                    foreach (string field in new[] { "executionPurpose", "uiObservationEnabled", "uiDiagnostic" })
                        if (step[field] != null) expected[field] = step[field].DeepClone();
                }
                if (step["testPurchaseOptions"] != null) expected["testPurchaseOptions"] = step["testPurchaseOptions"].DeepClone();
                bool modelStopped = userStopped && IsConfirmedModelStop(report, expected);
                if ((string)metadata["runId"] != id || !SameExistingFile((string)metadata["sourceLog"], log) ||
                    (string)metadata["sourceLogSha256"] != HashFile(log) ||
                    !CollectedMatchesUniqueLogReport(log, reportPath, (string)metadata["sourceLogSha256"], report) ||
                    (string)metadata["sourceStatus"] != (string)row["sourceStatus"] ||
                    (string)report["status"] != (string)row["sourceStatus"] || ReportMismatch(report, expected).Length != 0 ||
                    (failedReportObserved ?
                        (!SameExistingFile((string)row["collectionPath"], reportPath) ||
                         !new[] { "OwnershipLost", "ObservationFailure", "DispatchException", "CleanupFailure", "WallClockTimeout", "ReplayDiverged" }.Contains((string)report["end"]) ||
                         (string)report["runnerEnd"] != (string)report["end"] || (string)row["sourceEnd"] != (string)report["end"] ||
                         report["cleanupConfirmed"]?.Type != JTokenType.Boolean || row["sourceCleanupConfirmed"]?.Type != JTokenType.Boolean ||
                         (bool)row["sourceCleanupConfirmed"] != (bool)report["cleanupConfirmed"]) :
                        ((timeoutCleaned || userStopped ? !(modelStopped || IsConfirmedEditorStop(report, step, userStopped)) :
                            ((string)report["end"] != "Complete" || (string)report["runnerEnd"] != "Complete")) ||
                         report["cleanupConfirmed"]?.Type != JTokenType.Boolean || !(bool)report["cleanupConfirmed"])))
                    throw new InvalidOperationException("회차 수집 기록이 요청 또는 원본 로그와 일치하지 않습니다.");
                SlotStatus = DescribeSlots(report, expected);
                if (failedReportObserved)
                {
                    LastLogPath = log; LastCollectionPath = collected;
                    ConfigurationStatus = "요청·원본 보고서 일치 · 실행 실패 유지";
                    CollectionStatus = "실패 관찰자료 수집 · 원본 " + (string)report["status"] + " · 종료 " + (string)report["end"] +
                        " · 내부 정리 보고 " + ((bool)report["cleanupConfirmed"] ? "확인" : "미확인");
                }
                else
                {
                    LastLogPath = log; LastCollectionPath = collected;
                    ConfigurationStatus = "요청·빌드·원본 보고서 일치";
                    CollectionStatus = (userStopped ? "중단 회차 관찰자료 수집 완료" : timeoutCleaned ? "시간 초과 회차 관찰자료 수집 완료" : "관찰자료 수집 완료") +
                        " · 원본 " + (string)report["status"] + " · 내부 정리 보고 확인";
                }
                if (userStopped)
                {
                    if (modelStopped) continue; // No fabricated Editor button request for a model decision.
                    if ((int?)batchRequest["schemaVersion"] == 2 && ValidSharedStopIntent()) continue;
                    string stopPath = Path.Combine(batchFolder, "stop-current.json");
                    NoReparse(stopPath);
                    var stop = JObject.Parse(File.ReadAllText(stopPath));
                    if ((int?)stop["schemaVersion"] != 1 || (string)stop["batchId"] != batchId ||
                        (string)stop["runId"] != id || (string)stop["action"] != "STOP_CURRENT")
                        throw new InvalidOperationException("단일 중단 요청 기록이 일치하지 않습니다.");
                }
            }
            string sources = string.Join(" / ", rows.Select((r, i) => (i + 1) + "회: " +
                ((string)r["status"] == "COMPLETE" ? "수집 완료 · 원본 " + (string)r["sourceStatus"] :
                 (string)r["status"] == "STOPPED" ? "중단 · 원본 " + (string)r["sourceStatus"] :
                 (string)r["collectionOutcome"] == "FAILED_REPORT_OBSERVATION_ONLY" ? "실행 실패 · 관찰자료 원본 " + (string)r["sourceStatus"] + " · " + (string)r["sourceEnd"] : (string)r["status"])));
            BatchProgress = (sharedSingleActive ? "단일" : "반복") + " 종료 기록 확인 · " + rows.Count + " / " + (int)summary["requestedRuns"] + "회 기록";
            BatchOutcome = (exit == 0 && (string)summary["status"] == "COMPLETE" ? (batchStopRequested ? "요청 반영 전 모든 회차 완료" : "실행·수집 완료")
                           : exit == 0 && (string)summary["status"] == "STOPPED" ? "현재 회차 중단 수신·정리 확인" 
                           : exit == 0 && (string)summary["status"] == "STOPPED_AFTER_CURRENT" ? "요청에 따라 남은 회차 미실행" : "부분 실패 또는 미완료") +
                           " · " + (sources.Length == 0 ? "회차 결과 없음" : sources);
            LastBatchPath = batchFolder;
            if (sharedSingleActive || sharedReviewedBatchActive)
            {
                if (!TryFinishSharedUiState(null)) throw new InvalidOperationException("공통 관리자 해제 영수증 또는 현재 공유 자원 확인 대기");
                BatchOutcome += " · " + (sources.Length == 0 ? "회차 결과 없음" : sources); Status = BatchOutcome;
                return;
            }
            // Legacy finalization is separate; the common manager releases its own marker.
            // A surviving run marker may represent a timed-out, still-live Player.
            if (File.Exists(Path.Combine(QaProject, "QARuns", "active-run.json")) ||
                Directory.Exists(Path.Combine(QaProject, "QARuns", "active-run.json")))
                throw new InvalidOperationException("미해결 Player 소유 기록이 남아 있습니다.");
            if ((sharedSingleActive || sharedReviewedBatchActive) && !new[] { "COMPLETE", "STOPPED", "STOPPED_AFTER_CURRENT" }.Contains((string)summary["status"]))
                throw new InvalidOperationException("공통 실행 종료 또는 정리 상태 미확인 · 예약 보존");
            NoReparse(batchMarker);
            if (!JToken.DeepEquals(JObject.Parse(File.ReadAllText(batchMarker)), batchRequest))
                throw new InvalidOperationException("반복 소유 기록이 변경됐습니다.");
            File.Delete(batchMarker);
            if (sharedSingleActive)
            {
                Status = "공통 단일 실행 종료 · " + BatchOutcome;
                SingleStopStatus = (string)summary["status"] == "STOPPED" ? "중단 수신·정리 확인 · 원본 판정 별도" :
                    (string)summary["status"] == "STOPPED_AFTER_CURRENT" ? "Player 시작 전 중단 확인 · 게임 검사는 실행되지 않음" :
                    singleStopRequested || sharedStopPending ? "중단 수신 미확인 · 자연 종료 기록" : "중단 요청 없음 또는 재로드 전 요청";
                sharedSingleActive = false; singleStopRequested = false; sharedStopPending = false;
            }
            if (sharedReviewedBatchActive)
            {
                if ((string)summary["status"] == "STOPPED_AFTER_CURRENT" && rows.Count == 0)
                    BatchOutcome = "Player 시작 전 중단 · 게임 검사 미실행";
                else if ((string)summary["status"] == "STOPPED")
                    BatchOutcome += " · 나머지 " + (stepsFinal.Count - rows.Count) + "회 미실행";
                sharedReviewedBatchActive = false; singleStopRequested = false; sharedStopPending = false;
            }
            batchId = batchFolder = batchMarker = null; batchRequest = null; batchStopRequested = false;
        }
        catch (Exception ex)
        {
            // Partial output or a timeout is never upgraded or auto-cleared.
            if (batchProcess != null && !batchProcess.HasExited)
            {
                BatchProgress = "관리자 상태 확인 대기 (" + ex.GetType().Name + ") · Player 현재 상태 미확인";
                return;
            }
            batchProcess?.Dispose(); batchProcess = null;
            if ((sharedSingleActive || sharedReviewedBatchActive) && TryFinishSharedUiState(ex.GetType().Name + ": " + ex.Message)) return;
            unresolved = true;
            BatchOutcome = "현재 점유 확인 불가 · 결과 보존 · " + ex.GetType().Name + ": " + ex.Message;
        }
    }

    private static void ReleaseReservation()
    {
        if (launchLease == null) throw new InvalidOperationException("QA 실행 잠금이 없습니다.");
        NoReparse(markerPath);
        var marker = JObject.Parse(File.ReadAllText(markerPath));
        string requestPath = Path.Combine(QaProject, "QARuns", runId, "request.json");
        NoReparse(requestPath);
        var originalRequest = JObject.Parse(File.ReadAllText(requestPath));
        if (reservationSnapshot == null || requested == null || !JToken.DeepEquals(marker, reservationSnapshot) ||
            (string)marker["runId"] != runId || !JToken.DeepEquals(marker["request"], requested) ||
            !JToken.DeepEquals(originalRequest, requested)) throw new InvalidOperationException("소유 기록이 변경됐습니다.");
        File.Delete(markerPath); // Only this controller's uniquely identified reservation.
        runId = null; markerPath = null; requested = null;
        reservationSnapshot = null; completedPlayerReport = null; completedPlayerExitCode = null; completedReportMismatch = null;
        ReleaseLaunchLease();
    }

    private static bool CanReleaseCompletedRun(int? exitCode, JObject original, JObject collected, string mismatch, string sourceStatus)
    {
        return exitCode == 0 && original != null && collected != null && mismatch == "" &&
            original["cleanupConfirmed"]?.Type == JTokenType.Boolean && (bool)original["cleanupConfirmed"] &&
            original["status"]?.Type == JTokenType.String && (string)original["status"] == sourceStatus &&
            JToken.DeepEquals(original, collected);
    }

    private static void PreserveUnresolved(string message)
    {
        unresolved = true;
        CollectionStatus = message;
        SlotStatus = "미확인 · 이전 실행 결과 확인 필요";
        ReleaseLaunchLease();
    }
}
#endif
