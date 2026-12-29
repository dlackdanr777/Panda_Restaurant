#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using Newtonsoft.Json.Linq;
using PandaRestaurant.Editor.QAMachine.AutoPlay;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Connects the existing synthetic session and real Stage1 bridge in a QA-only
// Player. The protection decision is deliberately checked before a GameObject,
// profile transport, scene transition, or game action is created. Build and
// owned-memory checks establish the local boundary; they do not prove OS isolation.
internal sealed class AP01PlayerBootstrap : MonoBehaviour
{
    private const string StagePath = "Assets/Scenes/Stage1.unity";
    private const double PreparationTimeoutSeconds = 180;
    private static bool attempted;
    private AP01QaPlayerContract contract;
    private AP01PlayerMemorySession memory;
    private APOwnedRunner runner;
    private AP01PlayerGoldLedger ledger;
    private AP01TerminationConditions termination;
    private bool soundEnabled = true;
    private bool? skipIntro;
    private string executionPurpose = "NORMAL_PLAY", stopPhase = "INITIALIZATION";
    private bool uiObservationEnabled = true, uiDiagnostic;
    private JObject stopReceiverDiagnostic;
    private const double StopReceiverDiagnosticMaximumSeconds = 15;
    private AP01PlayerUiObservation uiObservation;
    private JObject inputEvidence;
    private JObject testPurchaseOptions, actualSettings, evaluationRules, finalCommerce;
    private AP01PlayerDecisionEvidence decisionEvidence;
    private string commerceDiagnosticMode = "none";
#if PANDA_QA_EXPERIMENTAL_ACTIONS
    private AP01PlayerCommerceDiagnostic commerceDiagnostic;
#endif
    private IntroScene observedIntro;
    private JObject introObservation;
    private double preparationStarted = -1, cleanupStarted = -1, cleanupEnded = -1, finishStarted = -1;
    private bool growthConditionPhaseRecorded;
    private string randomConfigurationSeed;
    private double nextTerminationProgress;
    private AP01RuntimePsychology psychology;
    private AP01PlayerStage1Bridge ruleBridge;
    private double observedPlaySeconds = -1, observedProcessingSeconds = -1;
    private const string PsychologyConfigSha256 = "7a2fa6dc789cfe98f93431f92d80c6f913949e78c182bb6e134fafa13ed9db63";
#if PANDA_QA_REPLAY_DIAGNOSTICS
    private string replayPlanJson, replaySourceRunId, replaySourcePolicy, replayTutorialMode;
#endif
#if PANDA_QA_POLICY_COMPARE_DIAGNOSTICS
    private int policyComparisonRecords;
    private bool policyComparisonLimitRecorded;
    private readonly AP01PolicyComparisonCoverage policyComparisonCoverage = new AP01PolicyComparisonCoverage();
#endif
    private bool cleaned, quitting;
    private string failureDetail;
    private string stopRequestSource;
#if PANDA_QA_EXPERIMENTAL_ACTIONS
    private string experimentalActionsRunId;
    private string experimentalFurnitureRunId;
#endif
    private AP01DiagnosticSink diagnostic;
    private AP01SimulationLog simulationLog;
    private bool simulationLogWarning;
    private double simulationStarted, nextSimulationSummary;
    private string simulationLastActionKind, simulationLastActionDetail;
    private AP01PhaseTrace phaseTrace;
    private bool phaseTraceWarning;
    private bool backgroundConfigured;
    private int focusChangesRecorded;
    private bool applicationPauseObserved, applicationPaused;
    private string applicationPauseSource;
    private int pauseChangesRecorded;
    private readonly AP01FrameTiming frameTiming = new AP01FrameTiming();
    private double lastDiagnosticWriteMilliseconds;
    private double lastActionTickMilliseconds;
    private double maximumActionTickMilliseconds;
    private int actionTicksInWindow;
    private string lastSampledAction, lastSampledView, peakPriorSampleAction, peakPriorSampleView;
#if PANDA_QA_INTERNAL_CANDIDATE_DIAGNOSTICS
    private string candidateProbeRunId;
#endif
#if PANDA_QA_WATCHDOG_FIXTURE
    private string watchdogFixtureRunId;
#endif
    private APAutomaticStopPlan automaticStop;
#if PANDA_QA_REPLAY_DIAGNOSTICS
    private AP01RuntimeDiagnostic runtimeDiagnostic;
    private AP01QaChipDiagnostic chipDiagnostic;
#endif
    private string policyId;
    private IAPDecisionPolicy policy;
    private bool unityRandomSeedApplied;
    private AP01PlayerSlotStore slotStore;
    private JObject slotInitial;
    private int saveSlot;
    private string slotLoadStatus = "NOT_REQUESTED", slotSaveStatus = "NOT_REQUESTED";
    private AP01TutorialObservation tutorialObservation;
    private readonly List<AP01TutorialObservationEvent> tutorialEvents = new List<AP01TutorialObservationEvent>();
    private double tutorialStarted, tutorialReadySince;
    private bool tutorialCleanComplete, tutorialCallObserved;
    private bool tutorialGuideInput, tutorialGuideAssigned, tutorialGuideArrived, tutorialGuideSeated;
    private CustomerVisitParty tutorialGuidedParty;
    private bool tutorialOrderInput, tutorialOrderBurner, tutorialOrderCompleted;
    private TableData tutorialOrderTable;
    private TableOrderIdentity tutorialOrderIdentity;
    private KitchenSystem tutorialOrderKitchen;
    private bool tutorialServeInput, tutorialEatingComplete, tutorialSettlementObserved, tutorialCoinCountObserved, tutorialCoinMoneyObserved;
    private TableUseIdentity tutorialServingUse;
    private DropCoinArea tutorialCoinArea;
    private long tutorialCoinBeforeMoney;
    private int tutorialCoinBeforeCount;
    private int tutorialCleanupStep;
    private long tutorialCleanupWalletBefore, tutorialCleanupValue;
    private int tutorialCleanupCoinCount;
    private FirstTutorial tutorialCompletionOwner;
    private SinkKitchenUtensil tutorialSink;
    private int tutorialSinkInitial = -1, tutorialSinkLast = -1;
    private bool tutorialSinkWashingObserved, tutorialSinkEmptyObserved, tutorialCompletedNaturally;
    private int tutorialOrderDescriptionBaseline = -1;
    private int tutorialCallRequests, tutorialExpectedCallCount = -1, tutorialCallLimit, tutorialCallTotal;
    private double nextTutorialCall;
    private int tutorialReadyPage = -1, tutorialLastAdvancedPage = -1;
    private int tutorialCleaningRequests, tutorialCleaningInitiallyActive = -1;
    private double nextTutorialCleaning;
    // Resolve only the marker-checked project that owns this exact QA Player.
    // Stop remains a cooperative signal, not a control for other processes.
    private static string QaRoot => AP01QaProjectPaths.CurrentRoot;

    internal static void BeginFromCommandLine()
    {
        Debug.Log("AP01_QA_BOOTSTRAP_ENTRY utc=" + DateTime.UtcNow.ToString("O") + " frame=" + Time.frameCount);
        if (attempted) { Debug.LogError("AP01_BOOT_BLOCKED duplicate startup"); Application.Quit(1); return; }
        attempted = true;
        try
        {
            string[] args = Environment.GetCommandLineArgs();
            ValidateQaArguments(args);
            if (!int.TryParse(Argument(args, "-qaSeed"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int seed)
                || !double.TryParse(Argument(args, "-qaSeconds"), NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds))
                throw new InvalidOperationException("Invalid seed or duration.");
            var config = new AP01QaPlayerContract.Configuration(Argument(args, "-qaRunId"),
                Argument(args, "-qaBuildSha256"), Argument(args, "-qaContentSha256"),
                Argument(args, "-qaGoalId"), seed, seconds);
            var decision = AP01QaPlayerContract.TryCreate(config, out var owner);
            if (decision != AP01QaPlayerContract.Decision.Allowed)
                throw new InvalidOperationException("Configuration rejected: " + decision);
            var stopPlan = APAutomaticStopPlan.Create(config.RunId, OptionalArgument(args, "-qaStopRunId"),
                OptionalArgument(args, "-qaStopAfterSeconds"), config.DurationSeconds);
            var configuredTermination = AP01TerminationConditions.Parse(OptionalArgument(args, "-qaTerminationJson"), config.DurationSeconds);
            string soundArgument = OptionalArgument(args, "-qaSoundEnabled");
            if (soundArgument != null && soundArgument != "true" && soundArgument != "false") throw new ArgumentException("QA sound must be true or false.");
            string introArgument = OptionalArgument(args, "-qaSkipIntro");
            if (introArgument != null && introArgument != "true" && introArgument != "false") throw new ArgumentException("QA intro skip must be true or false.");
            string purposeArgument = OptionalArgument(args, "-qaExecutionPurpose") ?? "NORMAL_PLAY";
            string observationArgument = OptionalArgument(args, "-qaUiObservation") ?? "true";
            string uiDiagnosticArgument = OptionalArgument(args, "-qaUiDiagnostic") ?? "false";
            string purchaseArgument = OptionalArgument(args, "-qaTestPurchaseJson");
            if (purchaseArgument != null && purchaseArgument.Length > 4096) throw new ArgumentException("Test-purchase settings are too large.");
            var purchaseOptions = AP01QaRunSettings.ValidateTestPurchaseOptions(purchaseArgument == null ? null : JObject.Parse(purchaseArgument));
            string commerceMode = OptionalArgument(args, "-qaCommerceDiagnostic") ?? "none";
            string commerceOwner = OptionalArgument(args, "-qaCommerceDiagnosticRunId");
            if ((commerceMode == "none") != (commerceOwner == null) ||
                (commerceMode != "none" && (commerceOwner != config.RunId || (commerceMode != "all-spends" && commerceMode != "restore"))))
                throw new ArgumentException("Invalid owned commerce diagnostic identity.");
            if ((purposeArgument != "NORMAL_PLAY" && purposeArgument != "UI_FOCUS" && purposeArgument != "DIAGNOSTIC") ||
                (observationArgument != "true" && observationArgument != "false") || (uiDiagnosticArgument != "true" && uiDiagnosticArgument != "false")) throw new ArgumentException("Invalid QA observation options.");
            string configurationSeed = OptionalArgument(args, "-qaRandomConfigurationSeed") ?? "";
            if (configurationSeed.Length > 64) throw new ArgumentException("Random configuration seed is too long.");
            string selectedPolicy = OptionalArgument(args, "-qaPolicy") ?? "goal";
            string psychologyMode = OptionalArgument(args, "-qaPsychologyMode") ?? "off";
            string psychologyScenario = OptionalArgument(args, "-qaPsychologyScenario") ?? "base";
            string psychologyRiskMode = OptionalArgument(args, "-qaPsychologyRiskMode") ?? "continue";
            if ((psychologyMode != "off" && psychologyMode != "on") ||
                (psychologyScenario != "base" && psychologyScenario != "conservative" && psychologyScenario != "positive") ||
                (psychologyRiskMode != "continue" && psychologyRiskMode != "stop-at-threshold"))
                throw new ArgumentException("Unsupported explicit psychology setting.");
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            string experimentalRun = OptionalArgument(args, "-qaExperimentalActionsRunId");
            bool experimentalUi = selectedPolicy == "explore-ui-candidate";
            bool experimentalPersona = AP01PlayerPolicies.IsExperimentalPersona(selectedPolicy);
            if ((experimentalRun != null) != (experimentalUi || experimentalPersona) ||
                (experimentalRun != null && experimentalRun != config.RunId))
                throw new InvalidOperationException("Experimental policy requires exact run ID and explicit diagnostic flag.");
            IAPDecisionPolicy selectedDecisionPolicy = experimentalRun == null ? AP01PlayerPolicies.Create(selectedPolicy, config.Seed)
                : AP01PlayerPolicies.CreateUnvalidatedCandidate(selectedPolicy, config.Seed);
#else
            IAPDecisionPolicy selectedDecisionPolicy = AP01PlayerPolicies.Create(selectedPolicy, config.Seed);
#endif
            decision = owner.VerifyBuildPreconditions();
            if (decision != AP01QaPlayerContract.Decision.Allowed)
                throw new InvalidOperationException("Game initialization blocked: " + decision);
            int loadSlot = OptionalSlot(args, "-qaLoadSlot"), saveSlot = OptionalSlot(args, "-qaSaveSlot");
            string verificationSlotScope = null;
#if PANDA_QA_REPLAY_DIAGNOSTICS
            verificationSlotScope = OptionalArgument(args, "-qaVerificationSlotScope");
            if (verificationSlotScope != null && (loadSlot == 0 && saveSlot == 0))
                throw new ArgumentException("Verification slot scope requires an actual save or load request.");
#endif
            string tutorialMode = OptionalArgument(args, "-qaTutorialMode") ?? "skip";
            if (commerceMode != "none" && (purposeArgument != "DIAGNOSTIC" || uiDiagnosticArgument != "false" ||
                verificationSlotScope == null || configuredTermination != null || config.DurationSeconds != 60 ||
                tutorialMode != "skip" || psychologyMode != "off" || psychologyScenario != "base" || psychologyRiskMode != "continue" ||
                (commerceMode == "all-spends" && (!(bool)purchaseOptions["enabled"] || (long)purchaseOptions["budgetKrw"] != 11000)) ||
                (commerceMode == "restore" && ((bool)purchaseOptions["enabled"] || (long)purchaseOptions["budgetKrw"] != 0)) ||
                (commerceMode == "all-spends" && (loadSlot != 0 || saveSlot != 1)) ||
                (commerceMode == "restore" && (loadSlot != 1 || saveSlot != 0))))
                throw new ArgumentException("Commerce diagnostic requires its bounded private slot and declared budget.");
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            if (experimentalRun != null && (loadSlot != 0 || saveSlot != 0) &&
                (!experimentalPersona || tutorialMode != "skip" || (configuredTermination == null && config.DurationSeconds != 60 && config.DurationSeconds != 600) ||
                 !((loadSlot == 0 && saveSlot >= 1 && saveSlot <= 3) ||
                   (loadSlot >= 1 && loadSlot <= 3 && (saveSlot == 0 || saveSlot == loadSlot)))))
                throw new InvalidOperationException("Experimental actions require a fresh profile except for scoped persona slot runs.");
#endif
#if PANDA_QA_WATCHDOG_FIXTURE
            string fixtureRunId = Argument(args, "-qaWatchdogFixtureRunId");
            if (fixtureRunId != config.RunId || loadSlot != 0 || saveSlot != 0)
                throw new InvalidOperationException("Fixture requires its own run ID and a temporary profile.");
#endif
#if PANDA_QA_REPLAY_DIAGNOSTICS
            string replaySource = OptionalArgument(args, "-qaReplaySourceRunId");
            string replayHash = OptionalArgument(args, "-qaReplayPlanSha256");
            if ((replaySource == null) != (replayHash == null) || (replaySource != null && (loadSlot != 0 || saveSlot != 0)))
                throw new InvalidOperationException("Replay requires a pinned source, plan hash and fresh temporary profile without slots.");
            string replayPlan = replaySource == null ? null : AP01ReplayEvidence.ReadOwnedPlan(QaRoot, config.RunId, replaySource, replayHash);
#endif
#if PANDA_QA_INTERNAL_CANDIDATE_DIAGNOSTICS
            string candidateProbeRunId = Argument(args, "-qaCandidateProbeRunId");
            if (candidateProbeRunId != config.RunId || loadSlot != 0 || saveSlot != 0 || tutorialMode != "observe-complete")
                throw new InvalidOperationException("Candidate probe requires exact run ID, temporary profile and natural tutorial.");
#endif
            if (!TutorialModeAllowed(tutorialMode, loadSlot, saveSlot))
                throw new ArgumentException("Unknown tutorial mode or non-temporary tutorial observation profile.");
            AP01PlayerSlotStore store = null;
            JObject initial = null;
            if (loadSlot != 0 || saveSlot != 0)
            {
                string buildId = Path.GetFileName(Path.GetDirectoryName(Application.dataPath));
                store = AP01PlayerSlotStore.OpenForCurrentBuild(owner, buildId, verificationSlotScope);
                if (loadSlot != 0) initial = store.Load(loadSlot);
            }
            var host = new GameObject("QA Player owned run");
            DontDestroyOnLoad(host);
            var bootstrap = host.AddComponent<AP01PlayerBootstrap>();
            bootstrap.contract = owner;
            bootstrap.termination = configuredTermination;
            bootstrap.soundEnabled = soundArgument != "false";
            bootstrap.skipIntro = introArgument == null ? (bool?)null : introArgument == "true";
            bootstrap.executionPurpose = purposeArgument; bootstrap.uiObservationEnabled = observationArgument == "true"; bootstrap.uiDiagnostic = uiDiagnosticArgument == "true";
            bootstrap.testPurchaseOptions = purchaseOptions; bootstrap.commerceDiagnosticMode = commerceMode;
            bootstrap.evaluationRules = AP01PlayerDecisionEvidence.LoadRules(QaRoot);
            bootstrap.actualSettings = AP01QaRunSettings.SettingsSnapshot(new JObject {
                ["policyId"] = selectedPolicy, ["seed"] = seed, ["tutorialMode"] = tutorialMode,
                ["skipIntro"] = bootstrap.skipIntro.HasValue ? (JToken)new JValue(bootstrap.skipIntro.Value) : JValue.CreateNull(),
                ["terminationConditions"] = configuredTermination?.Configuration, ["psychologyMode"] = psychologyMode,
                ["soundEnabled"] = soundArgument == null ? JValue.CreateNull() : new JValue(bootstrap.soundEnabled),
                ["uiObservationEnabled"] = observationArgument == "true", ["executionPurpose"] = purposeArgument,
                ["loadSlot"] = loadSlot, ["saveSlot"] = saveSlot, ["testPurchaseOptions"] = purchaseOptions.DeepClone() });
            bootstrap.actualSettings["uiDiagnostic"] = bootstrap.uiDiagnostic;
            if ((bootstrap.executionPurpose != "NORMAL_PLAY" && (loadSlot != 0 || saveSlot != 0 || psychologyMode != "off") && commerceMode == "none") ||
                bootstrap.uiDiagnostic && (bootstrap.executionPurpose != "DIAGNOSTIC" || !bootstrap.uiObservationEnabled)) throw new ArgumentException("UI diagnostic/focus requires a fresh temporary QA run.");
            bootstrap.stopReceiverDiagnostic = ReadStopReceiverDiagnostic(config.RunId, config.BuildSha256);
            if (bootstrap.stopReceiverDiagnostic != null &&
                (bootstrap.executionPurpose != "DIAGNOSTIC" || bootstrap.uiDiagnostic || loadSlot != 0 || saveSlot != 0 ||
                 psychologyMode != "off" || psychologyScenario != "base" || psychologyRiskMode != "continue" || tutorialMode != "skip"))
                throw new ArgumentException("Pre-receiver Stop diagnostic requires an explicit diagnostic temporary run without other model, slot or UI diagnostics.");
            bootstrap.introObservation = new JObject { ["requested"] = bootstrap.skipIntro.HasValue ? (JToken)new JValue(bootstrap.skipIntro.Value) : JValue.CreateNull(),
                ["status"] = "PENDING", ["introSceneEntered"] = false, ["skipInvocationCount"] = 0, ["transitionObserved"] = false };
            bootstrap.randomConfigurationSeed = configurationSeed;
            // A process-local mixer gain only. No UserInfo/PlayerPrefs setting is written.
            if (soundArgument != null) AudioListener.volume = bootstrap.soundEnabled ? 1f : 0f;
            bootstrap.RefreshObservedPause();
#if PANDA_QA_REPLAY_DIAGNOSTICS
            bootstrap.runtimeDiagnostic = AP01RuntimeDiagnostic.Create(config.RunId,
                OptionalArgument(args, "-qaRuntimeDiagnosticRunId"), OptionalArgument(args, "-qaRuntimeDiagnostic"),
                config.DurationSeconds, tutorialMode, loadSlot, saveSlot, replaySource != null,
                psychologyMode, psychologyRiskMode, bootstrap.RecordPsychologySafely);
            bootstrap.chipDiagnostic = AP01QaChipDiagnostic.Create(config.RunId,
                OptionalArgument(args, "-qaChipDiagnosticRunId"), OptionalArgument(args, "-qaChipDiagnosticInput"),
                OptionalArgument(args, "-qaChipDiagnosticSha256"), QaRoot, config.DurationSeconds,
                tutorialMode, loadSlot, saveSlot, bootstrap.runtimeDiagnostic != null || replaySource != null,
                bootstrap.RecordPsychologySafely);
            if (bootstrap.chipDiagnostic != null && (config.GoalId != "TABLE01_02" || psychologyMode != "off"))
                throw new ArgumentException("Controlled chip compatibility currently uses the TABLE01_02 slice and the unchanged OFF policy.");
            // Existing controlled game-input probes are diagnostics as well;
            // preserve that purpose in the actual loaded-input/UI evidence.
            if (bootstrap.chipDiagnostic != null || bootstrap.runtimeDiagnostic != null || replaySource != null)
                bootstrap.executionPurpose = "DIAGNOSTIC";
            if (bootstrap.stopReceiverDiagnostic != null && (bootstrap.chipDiagnostic != null || bootstrap.runtimeDiagnostic != null || replaySource != null || verificationSlotScope != null))
                throw new ArgumentException("Pre-receiver Stop diagnostic cannot be combined with other controlled inputs.");
            if (configuredTermination != null && (bootstrap.chipDiagnostic != null || bootstrap.runtimeDiagnostic != null || replaySource != null || verificationSlotScope != null))
                throw new ArgumentException("User termination settings cannot be combined with legacy diagnostic execution.");
            if (bootstrap.runtimeDiagnostic?.Purpose == "growth-stall" && AP01PlayerPolicies.FixedTraits(selectedDecisionPolicy) == null)
                throw new ArgumentException("Growth-stall diagnostic requires an actual persona policy that declares its target intent.");
            if (bootstrap.chipDiagnostic?.ChangesCatalog == true && AP01PlayerPolicies.FixedTraits(selectedDecisionPolicy) == null)
                throw new ArgumentException("Data compatibility diagnostic requires the actual persona candidate admission scope.");
#endif
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            // Persona experiments use the standard bridge candidates only.
            // The explicit persona scope offers the bounded recipe transaction;
            // camera actions require their separate experimental arm.
            bootstrap.experimentalActionsRunId = experimentalUi ? experimentalRun : null;
            bootstrap.experimentalFurnitureRunId = experimentalPersona ? experimentalRun : null;
#endif
#if PANDA_QA_INTERNAL_CANDIDATE_DIAGNOSTICS
            bootstrap.candidateProbeRunId = candidateProbeRunId;
#endif
#if PANDA_QA_WATCHDOG_FIXTURE
            bootstrap.watchdogFixtureRunId = fixtureRunId;
#endif
            bootstrap.automaticStop = stopPlan;
            bootstrap.policyId = selectedPolicy;
#if PANDA_QA_REPLAY_DIAGNOSTICS
            bootstrap.replayPlanJson = replayPlan;
            bootstrap.replaySourceRunId = replaySource;
            bootstrap.replaySourcePolicy = selectedPolicy;
            bootstrap.replayTutorialMode = tutorialMode;
            if (replayPlan != null) bootstrap.policyId = "replay";
#endif
            bootstrap.policy = selectedDecisionPolicy;
            bootstrap.slotStore = store;
            bootstrap.slotInitial = initial;
            bootstrap.saveSlot = saveSlot;
            bootstrap.slotLoadStatus = initial == null ? "NOT_REQUESTED" : "LOADED_NOT_RESTORED";
            bootstrap.slotSaveStatus = saveSlot == 0 ? "NOT_REQUESTED" : "NOT_ATTEMPTED";
            // This is created and flushed before scene transitions or game actions.
            // ProfileId is generated for this synthetic run; it is not a real account.
            bootstrap.simulationStarted = Time.realtimeSinceStartupAsDouble;
            bootstrap.nextSimulationSummary = bootstrap.simulationStarted + 60;
            try { bootstrap.simulationLog = AP01SimulationLog.Open(QaRoot, config.RunId); }
            catch (Exception error) { Debug.LogError("AP01_SIMULATION_LOG_ERROR E903 " + error.GetType().Name); throw; }
            var psychologyConfig = Resources.Load<TextAsset>("qa-psychology-default");
            string psychologyConfigSha256 = PsychologyConfigSha256;
#if PANDA_QA_REPLAY_DIAGNOSTICS
            if (bootstrap.runtimeDiagnostic != null && bootstrap.runtimeDiagnostic.ModelEnd)
            {
                psychologyConfig = Resources.Load<TextAsset>("qa-psychology-diagnostic-end");
                psychologyConfigSha256 = AP01RuntimeDiagnostic.ModelEndConfigSha256;
            }
#endif
            if (psychologyConfig == null) throw new InvalidOperationException("Pinned QA psychology configuration is missing.");
            bootstrap.psychology = AP01RuntimePsychology.Create(config.RunId, psychologyConfig.bytes,
                psychologyConfigSha256, psychologyMode, psychologyScenario, psychologyRiskMode,
                AP01PlayerPolicies.FixedTraits(selectedDecisionPolicy), bootstrap.RecordPsychologySafely);
            if (psychologyMode == "on") AP01PlayerPolicies.AttachPsychology(selectedDecisionPolicy, bootstrap.psychology);
            var startRecord = new JObject {
                ["type"] = "START", ["runId"] = config.RunId,
                ["syntheticProfileId"] = owner.Profile.ProfileId, ["buildSha256"] = config.BuildSha256,
                ["contentSha256"] = config.ContentSha256, ["gameVersion"] = Application.version,
                ["simulatorVersion"] = "ap01-stream-v1", ["policyVersion"] = AP01PlayerPolicies.Version,
                ["policy"] = selectedPolicy, ["seed"] = config.Seed,
                ["goalId"] = config.GoalId, ["durationSeconds"] = config.DurationSeconds,
                ["initialState"] = initial == null ? "TEMPORARY_NOT_YET_OBSERVED" : "SLOT_NOT_YET_RESTORED",
                ["tutorialMode"] = tutorialMode,
                ["executionPurpose"] = bootstrap.executionPurpose, ["uiObservationEnabled"] = bootstrap.uiObservationEnabled, ["uiDiagnostic"] = bootstrap.uiDiagnostic,
                ["skipIntro"] = bootstrap.skipIntro.HasValue ? (JToken)new JValue(bootstrap.skipIntro.Value) : JValue.CreateNull(),
                ["actualSettings"] = bootstrap.actualSettings.DeepClone(),
                ["testPurchaseOptions"] = purchaseOptions.DeepClone(),
                ["personaEvaluationRules"] = new JObject { ["version"] = bootstrap.evaluationRules["version"], ["sha256"] = bootstrap.evaluationRules["sha256"],
                    ["definitionLocation"] = "input-evidence.json:personaEvaluationRules" },
                ["appliedTermination"] = configuredTermination?.Configuration,
                ["soundEnabled"] = bootstrap.soundEnabled, ["randomConfigurationSeed"] = configurationSeed,
                ["psychologyMode"] = psychologyMode, ["psychologyScenario"] = psychologyScenario,
                ["psychologyRiskMode"] = psychologyRiskMode, ["psychology"] = bootstrap.psychology.Snapshot(),
                ["qaRuleObservation"] = RuleObservationSupport()
            };
            if (bootstrap.stopReceiverDiagnostic != null)
            {
                startRecord["recordClass"] = "DIAGNOSTIC";
                startRecord["diagnosticPurpose"] = "STOP_BEFORE_RECEIVER_READY";
                startRecord["stopReceiverDiagnostic"] = bootstrap.stopReceiverDiagnostic.DeepClone();
            }
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            if (selectedDecisionPolicy is IAPExperimentalPersona persona)
            {
                var traits = new JObject();
                foreach (var item in persona.Traits) traits[item.Key] = item.Value;
                startRecord["experimentalPersona"] = new JObject {
                    ["experimentalPolicyVersion"] = "2",
                    ["traits0To100"] = traits,
                    ["appliedTraits"] = new JArray("growth", "efficiency", "spending", "saving", "patience", "exploration", "activity", "collection", "repeatTolerance"),
                    ["modelOnlyTraits"] = (bool)purchaseOptions["enabled"] ? new JArray() : new JArray("paymentIntent"),
                    ["virtualPaymentBudget"] = purchaseOptions["budgetKrw"],
                    ["scope"] = "Experimental seeded traits. paymentIntent affects eligible QA-only virtual purchase choices only when independently enabled within the per-run budget; no real payment or human inference."
                };
            }
#endif
#if PANDA_QA_REPLAY_DIAGNOSTICS
            startRecord["executionKind"] = replayPlan == null ? "POLICY" : "REPLAY_ACCEPTED_DISPATCH";
            startRecord["replaySourceRunId"] = replaySource;
            startRecord["profileKind"] = loadSlot == 0 && saveSlot == 0 ? "fresh-temporary-no-slots" : "SLOT_PROFILE";
            startRecord["verificationSlotScope"] = verificationSlotScope;
            if (commerceMode != "none") { startRecord["recordClass"] = "DIAGNOSTIC"; startRecord["diagnosticPurpose"] = "LOCAL_COMMERCE_" + commerceMode; }
            if (bootstrap.runtimeDiagnostic != null)
            {
                startRecord["recordClass"] = "DIAGNOSTIC";
                startRecord["diagnosticPurpose"] = bootstrap.runtimeDiagnostic.Purpose;
                startRecord["runtimeDiagnostic"] = bootstrap.runtimeDiagnostic.Snapshot();
            }
            if (bootstrap.chipDiagnostic != null)
            {
                startRecord["recordClass"] = "DIAGNOSTIC";
                startRecord["diagnosticPurpose"] = "GAME_CHIP_COMPATIBILITY";
                startRecord["gameChipDiagnostic"] = bootstrap.chipDiagnostic.Snapshot();
            }
#endif
            if (!bootstrap.simulationLog.Write(startRecord)) { string failure = bootstrap.simulationLog.Failure; bootstrap.simulationLog.Dispose();
                Debug.LogError("AP01_SIMULATION_LOG_ERROR E903 " + failure);
                throw new IOException("QA simulation start log unavailable: " + failure); }
            AP01PlayerTransactionEvidence.EventObserved = bootstrap.RecordTransactionSafely;
            if (tutorialMode != "skip")
            {
                bootstrap.tutorialStarted = Time.realtimeSinceStartupAsDouble;
                bootstrap.tutorialObservation = new AP01TutorialObservation { mode = tutorialMode, phase = "PREPARING",
                    scope = tutorialMode == "observe-complete" ? "First tutorial and subsequent owned growth. Direct events are not physical touch or human understanding." : "First tutorial observation only; direct button events are not physical touch or human understanding. No growth play." };
                bootstrap.RecordTutorial("PREPARING", "New temporary profile; actual intro and first tutorial.");
            }
            bootstrap.StartCoroutine(bootstrap.Prepare());
        }
        catch (Exception error)
        {
            Debug.LogError("AP01_BOOT_BLOCKED " + error.GetType().Name + ": " + error.Message);
            Application.Quit(1);
        }
    }

    private static string Argument(string[] args, string key)
        => OptionalArgument(args, key) ?? throw new ArgumentException("Missing QA argument: " + key);

    private static JObject RuleObservationSupport()
    {
        var rules = new JArray("E101", "E401", "E501", "E601");
#if PANDA_QA_EXPERIMENTAL_ACTIONS
        rules.Add("E301");
#endif
#if PANDA_QA_REPLAY_DIAGNOSTICS
        rules.Add("E502");
#endif
        return new JObject { ["schemaVersion"] = 1, ["supportedRuleIds"] = rules,
            ["stateIntervalSeconds"] = 1,
            ["scope"] = "Representative owned Stage1 observations only. Support is not an opportunity, evaluation or PASS; unsupported/missing data and insufficient windows remain distinct." };
    }

    private static void ValidateQaArguments(string[] args)
    {
        string[] allowed = { "-qaRunId", "-qaBuildSha256", "-qaContentSha256", "-qaSeed", "-qaSeconds",
            "-qaGoalId", "-qaStopRunId", "-qaStopAfterSeconds", "-qaPolicy", "-qaLoadSlot", "-qaSaveSlot", "-qaTutorialMode",
            "-qaPsychologyMode", "-qaPsychologyScenario", "-qaPsychologyRiskMode",
            "-qaTerminationJson", "-qaSoundEnabled", "-qaRandomConfigurationSeed", "-qaSkipIntro", "-qaExecutionPurpose", "-qaUiObservation", "-qaUiDiagnostic",
            "-qaTestPurchaseJson", "-qaCommerceDiagnostic", "-qaCommerceDiagnosticRunId"
#if PANDA_QA_WATCHDOG_FIXTURE
            , "-qaWatchdogFixtureRunId"
#endif
#if PANDA_QA_INTERNAL_CANDIDATE_DIAGNOSTICS
            , "-qaCandidateProbeRunId"
#endif
#if PANDA_QA_REPLAY_DIAGNOSTICS
            , "-qaReplaySourceRunId", "-qaReplayPlanSha256"
            , "-qaRuntimeDiagnosticRunId", "-qaRuntimeDiagnostic"
            , "-qaVerificationSlotScope"
            , "-qaChipDiagnosticRunId", "-qaChipDiagnosticInput", "-qaChipDiagnosticSha256"
#endif
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            , "-qaExperimentalActionsRunId"
#endif
        };
        foreach (string value in args)
            if (value.StartsWith("-qa", StringComparison.OrdinalIgnoreCase) && !allowed.Contains(value, StringComparer.Ordinal))
                throw new ArgumentException("Unknown QA argument: " + value);
        // The existing Stage runner owns model-driven waits/end requests.
        // Natural tutorial preparation has no such decision loop in this scope.
        if ((OptionalArgument(args, "-qaTutorialMode") ?? "skip") != "skip" &&
            ((OptionalArgument(args, "-qaPsychologyMode") ?? "off") != "off" ||
             (OptionalArgument(args, "-qaPsychologyScenario") ?? "base") != "base" ||
             (OptionalArgument(args, "-qaPsychologyRiskMode") ?? "continue") != "continue"))
            throw new ArgumentException("Non-default psychology requires the supported skip tutorial mode.");
    }

    private static string OptionalArgument(string[] args, string key)
    {
        string value = null;
        for (int i = 0; i < args.Length; ++i)
            if (string.Equals(args[i], key, StringComparison.Ordinal))
            {
                if (value != null || i + 1 >= args.Length || args[i + 1].StartsWith("-", StringComparison.Ordinal))
                    throw new ArgumentException("Missing or duplicate QA argument: " + key);
                value = args[++i];
            }
        return value;
    }

    private static int OptionalSlot(string[] args, string key)
    {
        string value = OptionalArgument(args, key);
        if (value == null) return 0;
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int slot) || slot < 1 || slot > 3)
            throw new ArgumentException("Slot must be 1, 2 or 3: " + key);
        return slot;
    }

    internal static bool TutorialModeAllowed(string mode, int loadSlot, int saveSlot)
        => (mode == "skip" || mode == "observe" || mode == "observe-clean" || mode == "observe-call" || mode == "observe-guide" || mode == "observe-order" || (mode == "observe-serve" || (mode == "observe-cleanup" || mode == "observe-complete"))) &&
           loadSlot >= 0 && loadSlot <= 3 && saveSlot >= 0 && saveSlot <= 3 &&
           (mode == "skip" || (loadSlot == 0 && saveSlot == 0));

    private IEnumerator Prepare()
    {
        preparationStarted = Time.realtimeSinceStartupAsDouble;
        // Include synchronous preparation in the budget. A blocked main thread
        // cannot observe this deadline until control returns to the coroutine.
        double deadline = Time.realtimeSinceStartupAsDouble + (tutorialObservation != null && tutorialObservation.mode == "observe-complete" ? 300 : PreparationTimeoutSeconds);
        phaseTrace = AP01PhaseTrace.Start(QaRoot, contract.Config.RunId);
        if (phaseTrace == null) { phaseTraceWarning = true; Debug.LogWarning("AP01_PHASE_DIAGNOSTIC_UNAVAILABLE"); }
        else TracePhase("trace_started");
        TracePhase(tutorialObservation != null && tutorialObservation.mode == "observe-complete" ? "prepare_deadline_extended" : "prepare_deadline_standard");
        var preparationState = new AP01PreparationStateTrace(TracePhase);
        if (stopReceiverDiagnostic != null)
        {
            double gateStarted = Time.realtimeSinceStartupAsDouble;
            try { WriteStopReceiverDiagnosticState("entered", "WAITING_FOR_OWNED_STOP", false, 0); }
            catch (Exception error) { Fail("STOP_RECEIVER_DIAGNOSTIC_ENTER", error); yield break; }
            bool ownedStopObserved = false;
            // Only an explicitly armed QA run waits here. The original startup
            // budget keeps running; normal runs have no additional wait.
            while (!(ownedStopObserved = PollEditorStop()) && Time.realtimeSinceStartupAsDouble - gateStarted < StopReceiverDiagnosticMaximumSeconds)
                yield return null;
            double gateSeconds = Math.Max(0, Time.realtimeSinceStartupAsDouble - gateStarted);
            try { WriteStopReceiverDiagnosticState("released", ownedStopObserved ? "OWNED_STOP_OBSERVED" : "WAIT_EXPIRED", ownedStopObserved, gateSeconds); }
            catch (Exception error) { Fail("STOP_RECEIVER_DIAGNOSTIC_RELEASE", error); yield break; }
        }
        try { WriteStopReceiverReady(); }
        catch (Exception error) { Fail("STOP_RECEIVER_READY", error); yield break; }
        if (PollEditorStop())
        {
            stopRequestSource = "EDITOR_REQUEST";
            if (saveSlot != 0) slotSaveStatus = "SKIPPED_NON_COMPLETE";
            Finish("USER_STOP_BEFORE_STAGE", 0); yield break;
        }
#if PANDA_QA_REPLAY_DIAGNOSTICS
        // Keep the validated local slot payload only until the two bounded read-only observations.
        JObject restoreExpectedRows = slotInitial;
#endif
        try
        {
            TracePhase("prepare_memory_create_enter");
            AP01PlayerTransactionEvidence.Begin(contract.Config.RunId);
            memory = AP01PlayerMemorySession.Create(contract, slotInitial);
            TracePhase("prepare_memory_create_return");
            TracePhase("prepare_memory_restore_enter");
            memory.RestoreAndLoadStages();
            memory.ConfigurePayments(testPurchaseOptions, policyId, contract.Config.Seed);
            TracePhase("prepare_memory_restore_return");
            if (slotInitial != null) { slotInitial = null; slotLoadStatus = "RESTORED_SYNTHETIC_ROWS"; }
            if (contract.BindReadyMemorySession(memory) != AP01QaPlayerContract.Decision.Allowed ||
                contract.GameInitializationDecision() != AP01QaPlayerContract.Decision.Allowed)
                throw new InvalidOperationException("Synthetic memory session is not ready.");
            var initialObservation = new JObject { ["type"] = "INITIAL_OBSERVATION", ["gold"] = UserInfo.Money,
                ["dia"] = UserInfo.Dia, ["score"] = UserInfo.Score,
                ["scope"] = "After synthetic restore; full runtime state is not collected." };
#if PANDA_QA_REPLAY_DIAGNOSTICS
            // Hash synthetic local rows only; no row contents or user account are written.
            JObject initialRows = memory.SnapshotForSlot();
            string initialRowsHash = AP01ReplayEvidence.Fingerprint(initialRows);
            initialObservation["initialRowsFingerprintSchema"] = AP01ReplayEvidence.FingerprintSchema;
            initialObservation["initialRowsSha256"] = initialRowsHash;
            string initialCommerceHash = AP01ReplayEvidence.CommerceFingerprint(initialRows);
            initialObservation["initialCommerceFingerprintSchema"] = initialCommerceHash == null ? null : AP01ReplayEvidence.CommerceFingerprintSchema;
            initialObservation["initialCommerceSha256"] = initialCommerceHash;
            if (replayPlanJson != null)
            {
                string buildId = Path.GetFileName(Path.GetDirectoryName(Application.dataPath));
                var replay = AP01ReplayEvidence.Create(replayPlanJson, replaySourceRunId, buildId,
                    contract.Config.BuildSha256, contract.Config.ContentSha256, replaySourcePolicy,
                    contract.Config.Seed, contract.Config.GoalId, replayTutorialMode, contract.Config.DurationSeconds, initialRowsHash);
                replay.DivergenceObserved = (index, reason) =>
                {
                    string safeReason = Short(reason, 400);
                    // Record before owned cleanup can replace the runner's terminal detail.
                    Debug.LogWarning("AP01_REPLAY_FIRST_DIVERGENCE index=" + index + " reason=" + safeReason);
                    WriteSimulation(new JObject { ["type"] = "REPLAY_FIRST_DIVERGENCE", ["index"] = index,
                        ["reason"] = safeReason, ["scope"] = "First recorded mismatch; dispatch stopped, cleanup is separate." });
                };
                policy = replay;
                replayPlanJson = null;
            }
#endif
            WriteSimulation(initialObservation);
#if PANDA_QA_REPLAY_DIAGNOSTICS
            RecordSlotRestoreObservation("AFTER_SYNTHETIC_RESTORE", restoreExpectedRows);
#endif
            if (contract.WriteMemory(contract.Owner, contract.Config.RunId, contract.Profile,
                    "stage1_bridge_owner", new byte[] { 1 }) != AP01QaPlayerContract.Decision.Allowed)
                throw new InvalidOperationException("Could not bind the synthetic Stage1 owner.");
            // This is a dedicated QA Player, not the normal game or Editor.
            // Apply only after build and owned-memory protection have passed.
            // Focus independence does not prove the game loop cannot stall.
            bool previousBackground = Application.runInBackground;
            Application.runInBackground = true;
            bool appliedBackground = Application.runInBackground;
            Debug.Log("AP01_QA_BACKGROUND previous=" + previousBackground + " applied=" + appliedBackground +
                " focused=" + Application.isFocused + " frame=" + Time.frameCount +
                " realtime=" + Time.realtimeSinceStartupAsDouble.ToString("F3", CultureInfo.InvariantCulture) +
                " timeScale=" + Time.timeScale.ToString("F3", CultureInfo.InvariantCulture));
            if (!appliedBackground) throw new InvalidOperationException("QA background execution could not be enabled.");
            backgroundConfigured = true;
            TracePhase("prepare_background_enabled");
            // Observe the restored owned profile before intro/tutorial.
            // Initial profile restoration remains outside this observation.
            ledger = new AP01PlayerGoldLedger(() =>
                contract.GameInitializationDecision() == AP01QaPlayerContract.Decision.Allowed &&
                contract.ReadMemory(contract.Owner, contract.Config.RunId, contract.Profile, "stage1_bridge_owner", out var ownerMarker)
                    == AP01QaPlayerContract.Decision.Allowed && ownerMarker.Length == 1 && ownerMarker[0] == 1);
            ledger.EntryObserved = entry => { termination?.ObserveLedger(entry); psychology.ObserveLedger(entry); };
            // Preserve the game's first-intro/tutorial route for a fresh profile.
            // Do not mark tutorials complete or grant items to make the bot run.
            // The isolated Player uses this seed from this point onward only;
            // initialization before here and timing/order are not controlled.
            UnityEngine.Random.InitState(contract.Config.Seed);
            unityRandomSeedApplied = true;
            Debug.Log("AP01_QA_RANDOM_SEED_APPLIED before_intro " + contract.Config.Seed);
            bool loadStageDirectly = UserInfo.IsFirstTutorialClear;
            stopPhase = loadStageDirectly ? "PREPARATION" : "INTRO";
            uiObservation = new AP01PlayerUiObservation(Path.Combine(QaRoot, "QARuns", contract.Config.RunId), contract.Config.RunId, executionPurpose, uiObservationEnabled);
            StartCoroutine(uiObservation.Observe(() => !cleaned && contract.GameInitializationDecision() == AP01QaPlayerContract.Decision.Allowed));
            if (loadStageDirectly) introObservation["status"] = "NOT_APPLICABLE";
            TracePhase(loadStageDirectly ? "prepare_stage_load_enter" : "prepare_intro_load_enter");
            SceneManager.LoadScene(loadStageDirectly ? "Stage1" : "IntroScene");
            TracePhase(loadStageDirectly ? "prepare_stage_load_return" : "prepare_intro_load_return");
        }
        catch (Exception error) { Fail("PREPARE", error); yield break; }

        double nextTutorialObservation = 0;
        bool skipOpened = false, skipConfirmed = false;
        var skipOpenTraceBudget = new AP01PreparationAttemptBudget();
        var skipConfirmTraceBudget = new AP01PreparationAttemptBudget();
        while (true)
        {
            RecordSimulationProgress(false);
            if (PollEditorStop())
            {
                stopRequestSource = "EDITOR_REQUEST";
                if (saveSlot != 0) slotSaveStatus = "SKIPPED_NON_COMPLETE";
                Finish("USER_STOP_BEFORE_STAGE", 0); yield break;
            }
            if (Input.GetKeyDown(KeyCode.Escape)) { Finish("USER_STOP_BEFORE_STAGE", 0); yield break; }
            if (Time.realtimeSinceStartupAsDouble >= deadline)
            {
                TracePhase("prepare_timeout");
                if (tutorialObservation != null)
                {
                    tutorialObservation.phase = "TIMEOUT";
                    tutorialObservation.reason = (tutorialObservation.mode == "observe-call" || tutorialObservation.mode == "observe-guide" || tutorialObservation.mode == "observe-order" || (tutorialObservation.mode == "observe-serve" || (tutorialObservation.mode == "observe-cleanup" || tutorialObservation.mode == "observe-complete"))) && tutorialCleanComplete
                        ? "The requested customer-call or guide observation did not reach its stopping point before the preparation deadline."
                        : tutorialCleaningRequests > 0
                            ? "First cleaning outcome was not confirmed before the preparation deadline."
                            : "First tutorial did not reach the first cleaning prompt before the preparation deadline.";
                    RecordTutorial("TIMEOUT", tutorialObservation.reason);
                }
                Debug.LogError(tutorialObservation == null
                    ? "AP01_BOOT_BLOCKED Stage1 or the real tutorial Skip path did not complete before the preparation deadline."
                    : "AP01_BOOT_BLOCKED First tutorial observation did not reach its stopping point before the preparation deadline.");
                Finish("PREPARATION_TIMEOUT", 1); yield break;
            }
            try { ObserveIntro(); }
            catch (Exception error) { Fail("INTRO_OBSERVATION", error); yield break; }
            var stage = SceneManager.GetSceneByPath(StagePath);
            if (stage.IsValid() && stage.isLoaded) stopPhase = "TUTORIAL";
            preparationState.Observe(stage.IsValid(), stage.IsValid() && stage.isLoaded, UserInfo.IsFirstTutorialClear, UserInfo.IsTutorialStart);
            if (tutorialObservation != null && stage.IsValid() && stage.isLoaded && UserInfo.IsFirstTutorialClear)
            {
                if (tutorialObservation.mode != "observe-complete" || tutorialCleanupStep != 5 || !tutorialSinkEmptyObserved || tutorialCompletionOwner == null)
                {
                    tutorialObservation.phase = "BLOCKED";
                    tutorialObservation.reason = "Unexpected tutorial completion before the required observations.";
                    RecordTutorial("BLOCKED", tutorialObservation.reason);
                    Finish("TUTORIAL_OBSERVATION_BLOCKED", 0); yield break;
                }
                var completion = typeof(FirstTutorial).GetField("_completion", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(tutorialCompletionOwner) as Muks.BackEnd.FirstTutorialExecution;
                if (completion == null || completion.Skipped || completion.IsFailed)
                {
                    tutorialObservation.phase = "BLOCKED_COMPLETION";
                    tutorialObservation.reason = "Natural tutorial completion operation missing, skipped or failed.";
                    RecordTutorial("BLOCKED_COMPLETION", tutorialObservation.reason);
                    Finish("TUTORIAL_OBSERVATION_BLOCKED", 1); yield break;
                }
                if (!completion.IsCompleted || UserInfo.IsTutorialStart)
                {
                    if (Time.realtimeSinceStartupAsDouble >= deadline) { Finish("PREPARATION_TIMEOUT", 1); yield break; }
                    yield return null; continue;
                }
                if (!completion.IsCurrent || !completion.CoreCommitted || completion.CompletionCount != 1)
                {
                    tutorialObservation.phase = "BLOCKED_COMPLETION";
                    tutorialObservation.reason = "Completed tutorial operation has no current single committed owner.";
                    RecordTutorial("BLOCKED_COMPLETION", tutorialObservation.reason);
                    Finish("TUTORIAL_OBSERVATION_BLOCKED", 1); yield break;
                }
                tutorialCompletedNaturally = true;
                tutorialObservation.phase = "NATURAL_TUTORIAL_COMPLETE";
                tutorialObservation.reason = null;
                tutorialObservation.preparationSeconds = Math.Max(0, Time.realtimeSinceStartupAsDouble - tutorialStarted);
                RecordTutorial("NATURAL_TUTORIAL_COMPLETE", "Owned non-skip completion operation succeeded once, tutorial closed; growth binding follows.");
            }
            if (stage.IsValid() && stage.isLoaded && UserInfo.IsFirstTutorialClear && !UserInfo.IsTutorialStart) break;
            if (stage.IsValid() && stage.isLoaded && Time.realtimeSinceStartupAsDouble >= nextTutorialObservation)
            {
                nextTutorialObservation = Time.realtimeSinceStartupAsDouble + 0.25;
                try
                {
                    if (contract.ReadMemory(contract.Owner, contract.Config.RunId, contract.Profile, "stage1_bridge_owner", out var marker)
                            != AP01QaPlayerContract.Decision.Allowed || marker.Length != 1 || marker[0] != 1)
                        throw new InvalidOperationException("Synthetic tutorial owner is no longer current.");
                    var roots = stage.GetRootGameObjects();
                    if (tutorialObservation != null)
                    {
                        if (ObserveFirstTutorial(roots)) { Finish("TUTORIAL_OBSERVATION_BLOCKED", 0); yield break; }
                    }
                    else
                    {
                    if (!skipOpened)
                    {
                        var views = roots.SelectMany(root => root.GetComponentsInChildren<UITutorialDescriptionNPC>(true)).ToArray();
                        if (views.Length != 1) throw new InvalidOperationException("First tutorial description view count=" + views.Length);
                        bool traceAttempt = skipOpenTraceBudget.ShouldTrace(Time.realtimeSinceStartupAsDouble >= deadline - 5);
                        if (traceAttempt) TracePhase("prepare_skip_open_enter");
                        bool opened = views[0].QaTryOpenSkip();
                        if (traceAttempt) TracePhase(opened ? "prepare_skip_open_return_true" : "prepare_skip_open_return_false");
                        if (opened) { TracePhase("prepare_skip_open_success"); skipOpened = true; Debug.Log("AP01_TUTORIAL_SKIP_OPENED"); }
                    }
                    else if (!skipConfirmed)
                    {
                        var views = roots.SelectMany(root => root.GetComponentsInChildren<UITutorialSkip>(true)).ToArray();
                        if (views.Length != 1) throw new InvalidOperationException("First tutorial Skip view count=" + views.Length);
                        bool traceAttempt = skipConfirmTraceBudget.ShouldTrace(Time.realtimeSinceStartupAsDouble >= deadline - 5);
                        if (traceAttempt) TracePhase("prepare_skip_confirm_enter");
                        bool confirmed = views[0].QaTryConfirmSkip();
                        if (traceAttempt) TracePhase(confirmed ? "prepare_skip_confirm_return_true" : "prepare_skip_confirm_return_false");
                        if (confirmed) { TracePhase("prepare_skip_confirm_success"); skipConfirmed = true; Debug.Log("AP01_TUTORIAL_SKIP_CONFIRMED"); }
                    }
                    }
                }
                catch (Exception error) { Fail(tutorialObservation == null ? "TUTORIAL_SKIP" : "TUTORIAL_OBSERVATION", error); yield break; }
            }
            yield return null;
        }

        TracePhase("prepare_ready");

        AP01PlayerStage1Bridge bridge;
        try
        {
#if PANDA_QA_REPLAY_DIAGNOSTICS
            JArray originalDiagnosticCandidates = null;
            if (chipDiagnostic != null)
            {
#if PANDA_QA_EXPERIMENTAL_ACTIONS
                if (chipDiagnostic.ChangesCatalog)
                {
                    // Read the same real candidate admission before changing only
                    // this process's memory catalog. This bridge never dispatches.
                    var reference = new AP01PlayerStage1Bridge(contract, contract.Owner, contract.Profile,
                        contract.Config.RunId, Cleanup, contract.Config.GoalId);
                    originalDiagnosticCandidates = reference.CaptureDiagnosticFurnitureCandidates();
                }
#endif
                chipDiagnostic.Install(() => memory != null && memory.IsPreparedFor(contract));
            }
#endif
            bridge = new AP01PlayerStage1Bridge(contract, contract.Owner, contract.Profile,
                contract.Config.RunId, Cleanup, contract.Config.GoalId);
            bridge.EnablePayments(memory.Payments);
            ruleBridge = bridge;
            if (executionPurpose == "UI_FOCUS")
            {
                bridge.UiFocusObserved = (action, detail) => WriteSimulation(new JObject { ["type"] = "UI_FOCUS_ACTION", ["purpose"] = executionPurpose, ["action"] = action, ["detail"] = detail, ["scope"] = "Screen visit instrumentation, not a spontaneous persona decision." });
                bridge.EnableUiFocus(contract.Config.DurationSeconds);
            }
            stopPhase = "GROWTH";
            string inputDiagnosticLabel = uiDiagnostic ? "CONTROLLED_UI_FIXTURES" : null;
#if PANDA_QA_REPLAY_DIAGNOSTICS
            if (chipDiagnostic != null) inputDiagnosticLabel = "CONTROLLED_GAME_INPUT";
#endif
            if (commerceDiagnosticMode != "none") inputDiagnosticLabel = "CONTROLLED_LOCAL_COMMERCE_NO_START_STATE_OVERRIDE";
            decisionEvidence = new AP01PlayerDecisionEvidence(Path.Combine(QaRoot, "QARuns", contract.Config.RunId),
                contract.Config.RunId, policyId, contract.Config.Seed, executionPurpose != "NORMAL_PLAY" ? "DIAGNOSTIC" : "NORMAL_PLAY", evaluationRules);
            inputEvidence = AP01PlayerInputEvidence.Capture(Path.Combine(QaRoot, "QARuns", contract.Config.RunId), contract.Config.RunId,
                Path.GetFileName(Path.GetDirectoryName(Application.dataPath)), contract.Config.ContentSha256, executionPurpose,
                inputDiagnosticLabel, memory.Payments.Snapshot(), evaluationRules);
            WriteSimulation(new JObject { ["type"] = "INPUT_EVIDENCE", ["inputEvidence"] = inputEvidence.DeepClone() });
            if (uiDiagnostic) uiObservation?.CreateDiagnostic();
            WriteSimulation(new JObject { ["type"] = "GROWTH_STARTED", ["growthGameClockOrigin"] = bridge.GrowthStartedGameClock,
                ["growthRealtimeOrigin"] = bridge.GrowthStartedRealtime, ["preparationSeconds"] = bridge.GrowthStartedRealtime - preparationStarted,
                ["clockBasis"] = "UNITY_TIME_GAME_VS_REALTIME_SAME_STAGE_BRIDGE_ORIGIN" });
            TracePhase("growth_clock_started");
            bridge.RuleObserved = RecordRuntimeRuleSafely;
#if PANDA_QA_REPLAY_DIAGNOSTICS
            bridge.ChipDiagnostic = chipDiagnostic;
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            if (chipDiagnostic != null && chipDiagnostic.ChangesCatalog)
                chipDiagnostic.RecordCandidateComparison(originalDiagnosticCandidates, bridge.CaptureDiagnosticFurnitureCandidates());
#endif
#endif
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            if (experimentalActionsRunId != null || experimentalFurnitureRunId != null)
            {
                bridge.ExperimentalObservation = (action, observation) =>
                {
                    try
                    {
                        if (!WriteSimulation(new JObject { ["type"] = "EXPERIMENTAL_ACTION_OBSERVATION", ["action"] = action,
                            ["observation"] = observation, ["scope"] = "QA_DIAGNOSTIC_UNVALIDATED" }))
                            MarkSimulationFailure("experimental observation unavailable");
                    }
                    catch (Exception error) { MarkSimulationFailure(error.GetType().Name); }
                };
                if (experimentalActionsRunId != null) bridge.EnableExperimentalActions(experimentalActionsRunId);
            }
            if (experimentalFurnitureRunId != null) bridge.EnableExperimentalFurniture(experimentalFurnitureRunId);
#endif

            if (termination != null)
            {
                termination.ProgressObserved = snapshot => {
                    WriteSimulation(new JObject { ["type"] = "TERMINATION_PROGRESS", ["terminationSnapshot"] = snapshot });
                    string outcome = (string)snapshot["outcome"];
                    if (!growthConditionPhaseRecorded && (outcome == "TARGET_REACHED" || outcome == "MAX_OBSERVATION_REACHED"))
                    { growthConditionPhaseRecorded = true; TracePhase("growth_condition_reached"); }
                };
                termination.Begin(bridge);
            }
            IAPOwnedGameBridge runnerBridge = bridge;
            IAPDecisionPolicy runnerPolicy = policy;
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            if (commerceDiagnosticMode != "none") {
                commerceDiagnostic = new AP01PlayerCommerceDiagnostic(commerceDiagnosticMode, contract.Config.RunId, policy, memory.Payments, memory.Backend, RecordPsychologySafely);
                runnerPolicy = commerceDiagnostic;
            }
#endif
#if PANDA_QA_REPLAY_DIAGNOSTICS
            if (chipDiagnostic != null) runnerBridge = chipDiagnostic.Connect(bridge);
            if (runtimeDiagnostic != null) runnerPolicy = runtimeDiagnostic.WrapPolicy(policy);
#endif
            runner = new APOwnedRunner(runnerBridge, contract.Config.DurationSeconds, () =>
            {
                if (saveSlot == 0) return;
                if (runner.End != APRunnerEnd.Complete) { slotSaveStatus = "SKIPPED_NON_COMPLETE"; return; }
                try
                {
                    RecordSaveObservation("request", new JObject { ["requestSlot"] = saveSlot, ["slotSaveStatus"] = "REQUESTED" });
                    slotSaveStatus = AP01PlayerSlotCheckpoint.Save(contract, memory, bridge, slotStore, saveSlot, RecordCheckpointObservation);
                }
                catch (Exception error)
                {
                    slotSaveStatus = "REJECTED_" + error.GetType().Name;
                    RecordSaveObservation("failed", new JObject { ["requestSlot"] = saveSlot,
                        ["slotSaveStatus"] = slotSaveStatus, ["errorType"] = error.GetType().Name });
                    Debug.LogError("AP01_SLOT_SAVE_REJECTED " + error.GetType().Name);
                }
            }, runnerPolicy, TracePhase, termination: termination);
            runner.Session.EventObserved = RecordActionSafely;
            runner.Session.PolicyComparisonObserved = (state, excluded, selected) => {
                decisionEvidence.Observe(state, excluded, selected, AP01PlayerPolicies.ReadDecisionContext(policy));
#if PANDA_QA_POLICY_COMPARE_DIAGNOSTICS
                RecordPolicyComparison(state, excluded, selected);
#endif
            };
#if PANDA_QA_POLICY_COMPARE_DIAGNOSTICS
            policyComparisonCoverage.Register();
#endif
#if PANDA_QA_REPLAY_DIAGNOSTICS
            // Existing Stage readiness has passed; no runner.Tick or bot dispatch has occurred.
            // Natural Stage initialization may already have advanced runtime state.
            RecordSlotRestoreObservation("STAGE_READY_BEFORE_FIRST_BOT_TICK", restoreExpectedRows);
            restoreExpectedRows = null;
#endif
            Debug.Log("AP01_STAGE1_AUTOPLAY_STARTED " + contract.Config.RunId);
        }
        catch (Exception error) { Fail("BIND", error); yield break; }

        double next = 0, runStarted = Time.realtimeSinceStartupAsDouble;
        double nextDiagnostic = 0;
        frameTiming.ResetBaseline();
        diagnostic = AP01DiagnosticSink.TryOpen(QaRoot, contract.Config.RunId);
        if (diagnostic == null) Debug.LogWarning("AP01_DIAGNOSTIC_UNAVAILABLE");
#if PANDA_QA_WATCHDOG_FIXTURE
        try
        {
            if (diagnostic == null) throw new InvalidOperationException("Fixture diagnostic stream unavailable.");
            AP01WatchdogFixture.VerifyAndWait(QaRoot, contract.Config.RunId, watchdogFixtureRunId, bridge.IsExactOwnedSession(),
                () => { RecordDiagnostic(bridge, runStarted, "watchdog_fixture_before_sleep");
                    if (diagnostic == null) throw new IOException("Fixture diagnostic could not be recorded."); });
        }
        catch (Exception error) { Fail("WATCHDOG_FIXTURE", error); yield break; }
#endif
#if PANDA_QA_INTERNAL_CANDIDATE_DIAGNOSTICS
        yield return CandidateProbe(bridge);
        if (runner.End == APRunnerEnd.None)
        {
            if (ProbeTry("terminal_ownership", bridge.IsExactOwnedSession)) runner.Stop();
            else runner.AbortOwnershipLost();
        }
        while (runner.CleanupPending) { runner.ContinueCleanup(); yield return null; }
        diagnostic?.Dispose(); diagnostic = null;
        // A probe is evidence collection, never an ordinary autoplay PASS.
        Finish("INTERNAL_CANDIDATE_PROBE_" + runner.End, 1);
        yield break;
#endif
        double wallLimit = APWallClockLimit.RunSeconds(contract.Config.DurationSeconds);
        Debug.Log("AP01_RUN_WALL_LIMIT seconds=" + wallLimit.ToString("F3", CultureInfo.InvariantCulture));
        while (runner.End == APRunnerEnd.None || runner.CleanupPending)
        {
            if (runner.CleanupPending)
            {
                runner.ContinueCleanup();
                yield return null;
                continue;
            }
            RecordSimulationProgress(false);
            if (termination != null && Time.realtimeSinceStartupAsDouble >= nextTerminationProgress)
            {
                nextTerminationProgress = Time.realtimeSinceStartupAsDouble + 1;
                WriteSimulation(new JObject { ["type"] = "TERMINATION_PROGRESS", ["terminationSnapshot"] = termination.CurrentSnapshot() });
            }
            if (PollEditorStop())
            {
                if (!bridge.IsExactOwnedSession()) runner.AbortOwnershipLost();
                else { stopRequestSource = "EDITOR_REQUEST"; runner.Stop(); }
            }
            else if (Input.GetKeyDown(KeyCode.Escape)) { stopRequestSource = "ESCAPE"; runner.Stop(); }
            else if (automaticStop != null && automaticStop.Due(contract.Config.RunId, Time.realtimeSinceStartupAsDouble - runStarted))
            {
                if (!bridge.IsExactOwnedSession())
                {
                    Debug.LogError("AP01_AUTO_STOP_REJECTED ownership " + contract.Config.RunId);
                    runner.AbortOwnershipLost(); // Never dispatch or issue a Stop to another owner.
                }
                else
                {
                    stopRequestSource = "AUTOMATIC_TEST_TIMER";
                    Debug.Log("AP01_AUTO_STOP_REQUEST " + contract.Config.RunId + " elapsed=" +
                        (Time.realtimeSinceStartupAsDouble - runStarted).ToString("F3", CultureInfo.InvariantCulture));
                    runner.Stop(automaticTest: true);
                }
            }
            else if (psychology != null && psychology.Enabled && psychology.HypotheticalEndRequested)
            {
                if (!bridge.IsExactOwnedSession()) runner.AbortOwnershipLost();
                else
                {
                    observedPlaySeconds = bridge.CurrentPlaySeconds;
                    observedProcessingSeconds = bridge.CurrentProcessingSeconds;
                    psychology.RecordEndApplied(observedPlaySeconds, observedProcessingSeconds);
                    stopRequestSource = "MODEL_HYPOTHESIS";
                    runner.StopForModel(); // Model reason is distinct; the same owned cleanup is reused.
                }
            }
            else if (APWallClockLimit.Reached(Time.realtimeSinceStartupAsDouble - runStarted, wallLimit))
            {
                stopRequestSource = "WALL_CLOCK_LIMIT";
                Debug.LogError("AP01_RUN_WALL_TIMEOUT elapsed=" +
                    (Time.realtimeSinceStartupAsDouble - runStarted).ToString("F3", CultureInfo.InvariantCulture));
                runner.TimeoutWallClock();
            }
            else if (Time.realtimeSinceStartupAsDouble >= next)
            {
                next = Time.realtimeSinceStartupAsDouble + 0.25;
                bool sample = diagnostic != null && Time.realtimeSinceStartupAsDouble >= nextDiagnostic;
                if (sample)
                {
                    nextDiagnostic = Time.realtimeSinceStartupAsDouble + 5;
                    RecordDiagnostic(bridge, runStarted, "tick_enter");
                }
                long tickStamp = System.Diagnostics.Stopwatch.GetTimestamp();
                try { runner.Tick(); }
                finally
                {
                    observedPlaySeconds = bridge.CurrentPlaySeconds;
                    observedProcessingSeconds = bridge.CurrentProcessingSeconds;
                    lastActionTickMilliseconds = AP01FrameTiming.MillisecondsSince(tickStamp);
                    actionTicksInWindow++;
                    maximumActionTickMilliseconds = Math.Max(maximumActionTickMilliseconds, lastActionTickMilliseconds);
                }
                CheckPhaseTrace();
                if (sample) RecordDiagnostic(bridge, runStarted, "tick_return");
            }
            yield return null;
        }
        RecordDiagnostic(bridge, runStarted, "runner_end");
        diagnostic?.Dispose(); diagnostic = null;
        Debug.Log("AP01_STAGE1_AUTOPLAY_END " + runner.End + " events=" + runner.Session.Events.Count);
        bool failedSlot = slotSaveStatus.StartsWith("REJECTED_", StringComparison.Ordinal);
        Finish(runner.End.ToString(), !failedSlot && (runner.End == APRunnerEnd.Complete || runner.End == APRunnerEnd.UserStop) ? 0 : 1);
    }

#if PANDA_QA_INTERNAL_CANDIDATE_DIAGNOSTICS
    // Internal diagnostic build only. Requests and observed outcomes are intentionally separate.
    private bool ProbeTry(string stage, Func<bool> action)
    {
        try { return action(); }
        catch (Exception error)
        {
            WriteSimulation(new JObject { ["type"] = "CANDIDATE_PROBE", ["stage"] = stage,
                ["observation"] = "EXCEPTION_UNCLASSIFIED", ["exceptionType"] = error.GetType().Name });
            return false;
        }
    }

    private bool ProbeMayContinue(AP01PlayerStage1Bridge bridge)
    {
        if (candidateProbeRunId != contract.Config.RunId || PollEditorStop() || Input.GetKeyDown(KeyCode.Escape)) return false;
        return ProbeTry("ownership", bridge.IsExactOwnedSession);
    }

    private IEnumerator CandidateProbe(AP01PlayerStage1Bridge bridge)
    {
        WriteSimulation(new JObject { ["type"] = "CANDIDATE_PROBE", ["stage"] = "start",
            ["scope"] = "internal build; fresh temporary account; no slot; natural tutorial; no visual validation" });
        if (!ProbeMayContinue(bridge)) yield break;
        bool requested = ProbeTry("camera_request", () => bridge.TryBeginCameraCandidate(RestaurantType.Kitchen));
        WriteSimulation(new JObject { ["type"] = "CANDIDATE_PROBE", ["stage"] = "camera_request", ["accepted"] = requested });
        if (!requested) yield break;
        AP01CameraCandidateState.Status? camera = null;
        do
        {
            if (!ProbeMayContinue(bridge))
            {
                if (ProbeTry("cancel_ownership", bridge.IsExactOwnedSession))
                    ProbeTry("cancel_camera_observation", () => { bridge.CancelCameraCandidate(); return true; });
                WriteSimulation(new JObject { ["type"] = "CANDIDATE_PROBE", ["stage"] = "camera",
                    ["observation"] = "CANCELLED_MOVEMENT_COMPLETION_UNKNOWN" });
                yield break;
            }
            bool cameraRead = ProbeTry("camera_observe", () => { camera = bridge.ObserveCameraCandidate(); return true; });
            if (!cameraRead)
            {
                if (ProbeTry("cancel_ownership", bridge.IsExactOwnedSession))
                    ProbeTry("cancel_camera_observation", () => { bridge.CancelCameraCandidate(); return true; });
                yield break;
            }
            if (camera == AP01CameraCandidateState.Status.Pending) yield return null;
        } while (camera == AP01CameraCandidateState.Status.Pending);
        WriteSimulation(new JObject { ["type"] = "CANDIDATE_PROBE", ["stage"] = "camera",
            ["observation"] = camera?.ToString() ?? "UNKNOWN" });
        // Timed out/cancelled does not establish that the game's movement has stopped.
        if (camera != AP01CameraCandidateState.Status.CompletedSignalObserved || !ProbeMayContinue(bridge)) yield break;

        bool opened = ProbeTry("recipe_open", bridge.TryBeginRecipeCandidate);
        WriteSimulation(new JObject { ["type"] = "CANDIDATE_PROBE", ["stage"] = "recipe_open", ["accepted"] = opened });
        AP01RecipeCandidateState state = bridge.RecipeCandidateObservation;
        if (state == null) yield break;
        double deadline = Time.realtimeSinceStartupAsDouble + 15d;
        while (opened && ProbeMayContinue(bridge) && Time.realtimeSinceStartupAsDouble < deadline && !state.OwnedViewReadyObserved)
        {
            yield return null;
        }
        bool selected = opened && state.OwnedViewReadyObserved && ProbeMayContinue(bridge)
            && ProbeTry("recipe_select", bridge.TrySelectRecipeCandidate);
        WriteSimulation(new JObject { ["type"] = "CANDIDATE_PROBE", ["stage"] = "recipe_selected",
            ["selected"] = selected, ["targetId"] = state.TargetId, ["price"] = state.Price,
            ["openRequestObserved"] = state.OpenRequestObserved, ["ownedViewPushObserved"] = state.OwnedViewPushObserved,
            ["ownedViewReadyObserved"] = state.OwnedViewReadyObserved });
        if (selected && ProbeMayContinue(bridge))
        {
            bool invocationReturned = ProbeTry("recipe_purchase", bridge.TryPurchaseRecipeCandidate);
            WriteSimulation(new JObject { ["type"] = "CANDIDATE_PROBE", ["stage"] = "recipe_purchase",
                ["targetId"] = state.TargetId, ["price"] = state.Price, ["purchaseRequested"] = state.PurchaseRequested,
                ["invocationReturned"] = invocationReturned, ["goldBefore"] = state.GoldBefore,
                ["goldAfter"] = state.GoldAfter, ["ownedAfter"] = state.OwnedAfter,
                ["interpretation"] = "separate observations; ledger and delayed effects require independent comparison" });
        }
        // Stop latch and exact-owned cleanup are allowed after Stop; no further purchase is made.
        deadline = Time.realtimeSinceStartupAsDouble + 10d;
        bool cleanup = false;
        while (Time.realtimeSinceStartupAsDouble < deadline && ProbeTry("cleanup_ownership", bridge.IsExactOwnedSession) && !cleanup)
        {
            cleanup = ProbeTry("recipe_cleanup", bridge.TryCloseRecipeCandidate);
            if (!cleanup) yield return null;
        }
        WriteSimulation(new JObject { ["type"] = "CANDIDATE_PROBE", ["stage"] = "recipe_cleanup",
            ["observed"] = cleanup && state.CleanupObserved, ["detail"] = state.CleanupDetail,
            ["shortcutCancelled"] = state.ShortcutCancelled });
    }
#endif

#if PANDA_QA_POLICY_COMPARE_DIAGNOSTICS
    private void RecordPolicyComparison(APObservation snapshot, ISet<string> excluded, APDecision realDecision)
    {
        policyComparisonCoverage.StartCall();
        try
        {
            if (snapshot == null || excluded == null) throw new InvalidOperationException("Snapshot unavailable.");
            var offered = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var action in snapshot.Available)
            {
                if (!snapshot.Targets.TryGetValue(action, out var targets)) offered.Add(action + "|@global");
                else if (targets != null) foreach (string target in targets)
                    if (!string.IsNullOrWhiteSpace(target)) offered.Add(action + "|" + target);
            }
            policyComparisonCoverage.ObserveCount(offered.Count);
            // Record only competing candidates so idle frames do not exhaust the budget.
            if (offered.Count < 2) return;
            if (policyComparisonRecords >= 1024)
            {
                if (!policyComparisonLimitRecorded)
                {
                    policyComparisonLimitRecorded = true;
                    WritePolicyComparisonEvent(new JObject { ["type"] = "POLICY_COUNTERFACTUAL_LIMIT", ["limit"] = 1024,
                        ["scope"] = "subsequent multi-candidate decision snapshots not recorded" });
                }
                return;
            }
            policyComparisonRecords++;
            var pair = AP01PolicyCounterfactual.Evaluate(snapshot, excluded);
            var comparison = new JObject { ["type"] = "POLICY_COUNTERFACTUAL", ["playSeconds"] = snapshot.PlaySeconds,
                ["processingSeconds"] = snapshot.ProcessingSeconds,
                ["offeredKeys"] = new JArray(offered), ["suppressedKeys"] = new JArray(excluded.OrderBy(x => x, StringComparer.Ordinal)),
                ["goalVirtualChoice"] = pair.goal, ["operationsVirtualChoice"] = pair.operations,
                ["actualSelectedKey"] = realDecision?.Key, ["actualPolicy"] = policyId,
                ["scope"] = "multi-candidate pre-choice snapshots only; virtual choices not dispatched; acceptance and effect separate" };
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            var furniture = new JArray();
            foreach (var option in snapshot.FurnitureOptions.OrderBy(x => x.Key, StringComparer.Ordinal))
                if (option.Value != null && offered.Contains(APAction.OpenGoalShop + "|" + option.Key))
                    furniture.Add(new JObject { ["target"] = option.Key, ["id"] = option.Value.Id, ["name"] = option.Value.Name,
                        ["price"] = option.Value.Price, ["score"] = option.Value.AddScore,
                        ["setId"] = option.Value.SetId, ["isNewSet"] = option.Value.IsNewSet.HasValue ? (JToken)new JValue(option.Value.IsNewSet.Value) : JValue.CreateNull() });
            var staff = new JArray();
            foreach (var option in snapshot.StaffOptions.OrderBy(x => x.Key, StringComparer.Ordinal))
                if (option.Value != null && offered.Contains(APAction.StaffUpgrade + "|" + option.Key))
                    staff.Add(new JObject { ["target"] = option.Key, ["id"] = option.Value.Id, ["name"] = option.Value.Name,
                        ["level"] = option.Value.Level, ["price"] = option.Value.Price });
            var staffEquip = new JArray();
            foreach (var option in snapshot.StaffEquipOptions.OrderBy(x => x.Key, StringComparer.Ordinal))
                if (option.Value != null && offered.Contains(APAction.StaffEquip + "|" + option.Key))
                    staffEquip.Add(new JObject { ["target"] = option.Key, ["id"] = option.Value.Id, ["name"] = option.Value.Name,
                        ["role"] = option.Value.Role, ["roleCode"] = option.Value.RoleCode });
            var personas = new JArray();
            foreach (var choice in AP01PolicyCounterfactual.EvaluatePersonas(snapshot, excluded, contract.Config.Seed))
                personas.Add(new JObject { ["policyId"] = choice.PolicyId, ["traits0To100"] = JObject.FromObject(choice.Traits),
                    ["immediateKey"] = choice.ImmediateKey, ["frozenAfter3SecondsKey"] = choice.FrozenAfterDelayKey, ["result"] = choice.Result });
            comparison["seed"] = contract.Config.Seed;
            comparison["gold"] = snapshot.Gold.HasValue ? (JToken)new JValue(snapshot.Gold.Value) : JValue.CreateNull();
            comparison["furnitureOptions"] = furniture;
            comparison["staffUpgradeOptions"] = staff;
            comparison["staffEquipOptions"] = staffEquip;
            comparison["targetId"] = snapshot.TargetId;
            comparison["targetOwned"] = snapshot.TargetOwned.HasValue ? (JToken)new JValue(snapshot.TargetOwned.Value) : JValue.CreateNull();
            comparison["targetEquipped"] = snapshot.TargetEquipped.HasValue ? (JToken)new JValue(snapshot.TargetEquipped.Value) : JValue.CreateNull();
            comparison["recipePrice"] = snapshot.RecipePrice.HasValue ? (JToken)new JValue(snapshot.RecipePrice.Value) : JValue.CreateNull();
            comparison["personaVirtualChoices"] = personas;
            comparison["personaScope"] = "fresh seeded policies per snapshot; prior accepted history and reaction timer unknown; after-3-second choices assume frozen candidates and state; virtual only, not dispatched; not evidence of real human preference";
#endif
            WritePolicyComparisonEvent(comparison);
        }
        catch (Exception error)
        {
            policyComparisonCoverage.ObservationFailed();
            WritePolicyComparisonEvent(new JObject { ["type"] = "POLICY_COUNTERFACTUAL_UNAVAILABLE",
                ["exceptionType"] = error.GetType().Name, ["scope"] = "actual decision unchanged" });
        }
    }

    private void WritePolicyComparisonEvent(JObject record)
    {
        bool wrote = false;
        try
        {
            if ((string)record?["type"] == "POLICY_COUNTERFACTUAL" &&
                System.Text.Encoding.UTF8.GetByteCount(record.ToString(Newtonsoft.Json.Formatting.None)) > 7400)
            {
                // Retain the offered keys, real choice, prices and virtual choices.
                // Repeated display names/virtual trait tables are secondary metadata;
                // their omission is explicit, rather than breaking the bounded stream.
                foreach (string collection in new[] { "furnitureOptions", "staffUpgradeOptions", "staffEquipOptions" })
                    if (record[collection] is JArray rows)
                        foreach (var row in rows.OfType<JObject>()) row.Remove("name");
                if (record["personaVirtualChoices"] is JArray choices)
                    foreach (var choice in choices.OfType<JObject>()) choice.Remove("traits0To100");
                record["secondaryMetadataStatus"] = "PARTIAL_NAMES_AND_VIRTUAL_TRAITS_OMITTED_WITHIN_EXISTING_LINE_BOUND";
                record["secondaryMetadataScope"] = "Candidate identities/prices/choices retained; names are in same-run input catalog. Virtual traits omitted here are not evidence. Actual persona traits and decision evidence are separate.";
            }
            wrote = WriteSimulation(record);
        }
        catch (Exception error) { MarkSimulationFailure(error.GetType().Name); }
        policyComparisonCoverage.EventWriteResult(wrote);
        if (!wrote) MarkSimulationFailure("policy comparison event unavailable");
    }

    private void WritePolicyComparisonSummary()
    {
        var c = policyComparisonCoverage;
        var summary = new JObject { ["type"] = "POLICY_COUNTERFACTUAL_SUMMARY",
            ["callbackRegistered"] = c.Registered, ["callbackCalls"] = c.Calls,
            ["zeroCandidates"] = c.Zero, ["oneCandidate"] = c.One, ["multipleCandidates"] = c.Multiple,
            ["observationErrors"] = c.ObservationErrors, ["eventWriteAttemptsBeforeSummary"] = c.EventWriteAttempts,
            ["eventWriteFailuresBeforeSummary"] = c.EventWriteFailures,
            ["streamFailureBeforeSummary"] = simulationLogWarning,
            ["comparisonDetailLimitReached"] = policyComparisonLimitRecorded,
            ["scope"] = "In-process counts only; a recorded summary proves only its own write, not runtime or game correctness." };
        bool wrote = false;
        try { wrote = WriteSimulation(summary); }
        catch (Exception error) { MarkSimulationFailure(error.GetType().Name); }
        c.EventWriteResult(wrote);
        if (!wrote) MarkSimulationFailure("policy comparison summary unavailable");
        // Independent Player log records whether the summary itself reached the stream.
        summary["summaryRecordWritten"] = wrote;
        summary["eventWriteAttemptsIncludingSummary"] = c.EventWriteAttempts;
        summary["eventWriteFailuresIncludingSummary"] = c.EventWriteFailures;
        Debug.Log("AP01_POLICY_COMPARISON_SUMMARY " + summary.ToString(Newtonsoft.Json.Formatting.None));
    }
#endif

    private int TutorialEventCapacity => tutorialObservation != null &&
        ((tutorialObservation.mode == "observe-serve" || (tutorialObservation.mode == "observe-cleanup" || tutorialObservation.mode == "observe-complete")) || tutorialObservation.mode == "observe-order") ? 256 : 64;

    private void RecordTutorial(string kind, string detail)
    {
        WriteSimulation(new JObject { ["type"] = "TUTORIAL", ["kind"] = Short(kind, 80),
            ["detail"] = Short(detail, 400), ["tutorialSeconds"] = Math.Max(0, Time.realtimeSinceStartupAsDouble - tutorialStarted) });
        if (tutorialEvents.Count >= TutorialEventCapacity) return;
        tutorialEvents.Add(new AP01TutorialObservationEvent { kind = kind, detail = detail,
            seconds = Math.Max(0, Time.realtimeSinceStartupAsDouble - tutorialStarted) });
    }

    // First step only. Uses the owned FirstTutorial's actual views and does not
    // fake its touch event, tutorial state, completion, rewards or game saves.
    private bool ObserveFirstTutorial(GameObject[] roots)
    {
        var tutorials = roots.SelectMany(root => root.GetComponentsInChildren<FirstTutorial>(true))
            .Where(t => t != null && t.isActiveAndEnabled).ToArray();
        if (tutorials.Length == 0) return false;
        if (tutorials.Length != 1) throw new InvalidOperationException("Ambiguous active first tutorial.");
        if (!UserInfo.IsTutorialStart) return false;
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var owner = tutorials[0];
        var view = typeof(FirstTutorial).GetField("_uiDescriptionNPC", flags)?.GetValue(owner) as UITutorialDescriptionNPC;
        var tutorial = typeof(FirstTutorial).GetField("_uiTutorial", flags)?.GetValue(owner) as UITutorial;
        var overlay = typeof(UITutorial).GetField("_screenButton", flags)?.GetValue(tutorial) as Button;
        if (view == null || tutorial == null || overlay == null || view.gameObject.scene != owner.gameObject.scene ||
            tutorial.gameObject.scene != owner.gameObject.scene)
            throw new InvalidOperationException("First tutorial UI bindings unavailable or not owned by this scene.");
        if ((tutorialObservation.mode == "observe-clean" || tutorialObservation.mode == "observe-call" || tutorialObservation.mode == "observe-guide" || tutorialObservation.mode == "observe-order" || (tutorialObservation.mode == "observe-serve" || (tutorialObservation.mode == "observe-cleanup" || tutorialObservation.mode == "observe-complete"))) &&
            !tutorialCleanComplete && tutorialCleaningRequests == 3 && !overlay.gameObject.activeInHierarchy)
        {
            int active = CountFirstCleaningObjects(owner);
            if (active != 0)
            {
                tutorialObservation.phase = "BLOCKED_CLEANING_STATE";
                tutorialObservation.reason = "Cleaning overlay closed but not all first cleaning objects are inactive.";
                RecordTutorial("BLOCKED_CLEANING_STATE", tutorialObservation.reason);
                return true;
            }
            tutorialObservation.phase = "AFTER_FIRST_CLEANING";
            tutorialObservation.reason = tutorialObservation.mode == "observe-clean"
                ? "Three existing button events and inactive cleaning objects observed; later guidance and customer actions are not automated."
                : "Three existing button events and inactive cleaning objects observed; customer-call observation continues.";
            RecordTutorial("FIRST_CLEANING_OBJECTS_INACTIVE", "Initially active=" + tutorialCleaningInitiallyActive + "; now active=0.");
            RecordTutorial("AFTER_FIRST_CLEANING", tutorialObservation.reason);
            tutorialCleanComplete = true;
            if (tutorialObservation.mode == "observe-clean") return true;
            tutorialObservation.reason = null;
            return false;
        }
        if ((tutorialObservation.mode == "observe-call" || tutorialObservation.mode == "observe-guide" || tutorialObservation.mode == "observe-order" || (tutorialObservation.mode == "observe-serve" || (tutorialObservation.mode == "observe-cleanup" || tutorialObservation.mode == "observe-complete"))) && tutorialCleanComplete)
        {
            if (ObserveFirstCustomerCall(owner, tutorial)) return true;
            if (tutorialEvents.Count >= TutorialEventCapacity - ((tutorialObservation.mode == "observe-cleanup" || tutorialObservation.mode == "observe-complete") ? 10 : 4))
            {
                tutorialObservation.phase = "BLOCKED_TUTORIAL_RECORD_CAPACITY";
                tutorialObservation.reason = "Tutorial event record capacity nearly reached; further input is blocked.";
                RecordTutorial("BLOCKED_TUTORIAL_RECORD_CAPACITY", tutorialObservation.reason);
                return true;
            }
        }
        if (tutorial.isActiveAndEnabled && overlay.gameObject.activeInHierarchy)
        {
            tutorialObservation.phase = "WAITING_FIRST_CLEANING_TOUCH";
            if (tutorialObservation.firstCleaningSeconds < 0)
            {
                tutorialObservation.firstCleaningSeconds = Time.realtimeSinceStartupAsDouble - tutorialStarted;
                RecordTutorial("WAITING_FIRST_CLEANING_TOUCH", "Existing first cleaning overlay is active.");
            }
            if (tutorialObservation.mode == "observe-clean" || tutorialObservation.mode == "observe-call" || tutorialObservation.mode == "observe-guide" || tutorialObservation.mode == "observe-order" || (tutorialObservation.mode == "observe-serve" || (tutorialObservation.mode == "observe-cleanup" || tutorialObservation.mode == "observe-complete")))
            {
                if (tutorialCleaningInitiallyActive < 0)
                {
                    tutorialCleaningInitiallyActive = CountFirstCleaningObjects(owner);
                    if (tutorialCleaningInitiallyActive == 0)
                    {
                        tutorialObservation.phase = "BLOCKED_CLEANING_STATE";
                        tutorialObservation.reason = "No active first cleaning object was observed before input.";
                        RecordTutorial("BLOCKED_CLEANING_STATE", tutorialObservation.reason);
                        return true;
                    }
                    RecordTutorial("FIRST_CLEANING_OBJECTS_BEFORE", "Active=" + tutorialCleaningInitiallyActive);
                }
                if (tutorialCleaningRequests >= 3 || Time.realtimeSinceStartupAsDouble < nextTutorialCleaning) return false;
                if (!AP01TutorialCleaningProbe.TryInvokeOne(contract, tutorialObservation, owner, tutorial,
                        tutorialCleaningRequests, out string reason))
                {
                    tutorialObservation.phase = "BLOCKED_CLEANING_INPUT";
                    tutorialObservation.reason = reason;
                    RecordTutorial("BLOCKED_CLEANING_INPUT", reason);
                    return true;
                }
                tutorialCleaningRequests++;
                nextTutorialCleaning = Time.realtimeSinceStartupAsDouble + 0.5;
                RecordTutorial("FIRST_CLEANING_BUTTON_INVOKED", "Existing button event " + tutorialCleaningRequests + "/3; not a physical touch.");
                return false;
            }
            tutorialObservation.reason = "Cleaning touch automation is not implemented; no touch, completion or reward was injected.";
            RecordTutorial("BLOCKED_FIRST_CLEANING", tutorialObservation.reason);
            return true;
        }
        if (!view.QaDescriptionReady(out int page) || page == tutorialLastAdvancedPage) return false;
        if (page != tutorialReadyPage)
        {
            tutorialReadyPage = page;
            tutorialReadySince = Time.realtimeSinceStartupAsDouble;
            tutorialObservation.phase = "DESCRIPTION_READY";
            if (tutorialObservation.firstDescriptionSeconds < 0)
                tutorialObservation.firstDescriptionSeconds = tutorialReadySince - tutorialStarted;
            RecordTutorial("DESCRIPTION_READY", "Existing description finished revealing; page token " + page);
            return false;
        }
        if (Time.realtimeSinceStartupAsDouble - tutorialReadySince < 1) return false;
        if (!view.QaAdvanceDescription(page)) return false;
        tutorialLastAdvancedPage = page;
        tutorialObservation.descriptionAdvances++;
        RecordTutorial("DESCRIPTION_BUTTON_INVOKED", "Existing button event; not a physical touch.");
        return false;
    }

    // Runs only in the explicit call-observation mode; no guide/order input is sent.
    private bool ObserveFirstCustomerCall(FirstTutorial owner, UITutorial tutorial)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var call = typeof(UITutorial).GetField("_addCustomerButton", flags)?.GetValue(tutorial) as UIAddCutomerController;
        var hole = typeof(UITutorial).GetField("_addCustomerHole", flags)?.GetValue(tutorial) as HoleClickHandler;
        var guide = typeof(UITutorial).GetField("_customerGuideButton", flags)?.GetValue(tutorial) as Button;
        var guideHole = typeof(UITutorial).GetField("_customerGuideHole", flags)?.GetValue(tutorial) as HoleClickHandler;
        var customers = call == null ? null : typeof(UIAddCutomerController).GetField("_customerController", flags)?.GetValue(call) as CustomerController;
        if (call == null || hole == null || guide == null || guideHole == null || customers == null ||
            call.gameObject.scene != owner.gameObject.scene || customers.gameObject.scene != owner.gameObject.scene)
            throw new InvalidOperationException("First customer-call bindings unavailable or ambiguous.");
        if (tutorialCallObserved)
        {
            if (tutorialObservation.mode == "observe-guide" || tutorialObservation.mode == "observe-order" || (tutorialObservation.mode == "observe-serve" || (tutorialObservation.mode == "observe-cleanup" || tutorialObservation.mode == "observe-complete")))
                return ObserveFirstCustomerGuide(owner, tutorial, customers, guide, guideHole);
            if (guide.gameObject.activeInHierarchy && guideHole.gameObject.activeInHierarchy && guideHole.Interactable)
            {
                tutorialObservation.phase = "CUSTOMER_GUIDE_UNSUPPORTED";
                tutorialObservation.reason = "Customer-call callback and next guide control observed; guide input is not automated.";
                RecordTutorial("CUSTOMER_GUIDE_UNSUPPORTED", "Waiting teams=" + customers.Count +
                    "; party members=" + customers.WaitingPersonCount + "; ready teams=" + customers.WaitCount +
                    "; no guide input was issued.");
                return true;
            }
            return false;
        }
        if (!call.isActiveAndEnabled || !call.gameObject.activeInHierarchy ||
            !hole.isActiveAndEnabled || !hole.gameObject.activeInHierarchy || !hole.Interactable) return false;
        tutorialObservation.phase = "WAITING_FIRST_CUSTOMER_CALL";
        if (!UserInfo.IsGiveRecipe("FOOD01"))
        {
            tutorialObservation.phase = "BLOCKED_RECIPE";
            tutorialObservation.reason = "The real tutorial's FOOD01 recipe grant was not observed; no recipe was injected.";
            RecordTutorial("BLOCKED_RECIPE", tutorialObservation.reason);
            return true;
        }
        if (tutorialExpectedCallCount < 0)
        {
            if (!GameManager.HasInstance || GameManager.Instance.TotalTabCount < 2 ||
                GameManager.Instance.TotalTabCount > 100 || customers.TabCount < 0 ||
                customers.TabCount >= GameManager.Instance.TotalTabCount)
                throw new InvalidOperationException("First customer call count is invalid.");
            tutorialExpectedCallCount = customers.TabCount;
            tutorialCallTotal = GameManager.Instance.TotalTabCount;
            tutorialCallLimit = tutorialCallTotal - tutorialExpectedCallCount;
            RecordTutorial("CUSTOMER_CALL_READY", "FOOD01 observed; initial counter=" + tutorialExpectedCallCount +
                "; maximum requests=" + tutorialCallLimit + "; no recipe was injected.");
        }
        if (Time.realtimeSinceStartupAsDouble < nextTutorialCall) return false;
        // Leave room for the terminal observation within the bounded event log.
        if (tutorialEvents.Count >= TutorialEventCapacity - ((tutorialObservation.mode == "observe-cleanup" || tutorialObservation.mode == "observe-complete") ? 10 : 4))
        {
            tutorialObservation.phase = "BLOCKED_CUSTOMER_CALL";
            tutorialObservation.reason = "Tutorial event record capacity nearly reached; further call input is blocked.";
            RecordTutorial("BLOCKED_CUSTOMER_CALL", tutorialObservation.reason);
            return true;
        }
        if (tutorialCallRequests >= tutorialCallLimit || !GameManager.HasInstance || GameManager.Instance.TotalTabCount != tutorialCallTotal)
        {
            tutorialObservation.phase = "BLOCKED_CUSTOMER_CALL";
            tutorialObservation.reason = "Customer-call request limit reached or required count changed.";
            RecordTutorial("BLOCKED_CUSTOMER_CALL", tutorialObservation.reason);
            return true;
        }
        int before = tutorialExpectedCallCount;
        if (!AP01TutorialCustomerCallProbe.TryInvokeOne(contract, tutorialObservation, owner, tutorial, before, out string reason))
        {
            tutorialObservation.phase = "BLOCKED_CUSTOMER_CALL";
            tutorialObservation.reason = reason;
            RecordTutorial("BLOCKED_CUSTOMER_CALL", reason + "; no automatic retry.");
            return true;
        }
        tutorialCallRequests++;
        nextTutorialCall = Time.realtimeSinceStartupAsDouble + 0.5;
        if (reason == "CUSTOMER_CALLBACK_OBSERVED")
        {
            tutorialCallObserved = true;
            RecordTutorial("CUSTOMER_CALL_CALLBACK", "Tutorial callback observed; waiting teams=" + customers.Count +
                "; party members=" + customers.WaitingPersonCount + "; ready teams=" + customers.WaitCount +
                "; arrival is a separate observation.");
        }
        else
        {
            tutorialExpectedCallCount++;
            RecordTutorial("CUSTOMER_CALL_COUNTER", "Existing button callback; counter " + before + "→" +
                tutorialExpectedCallCount + "; not a physical touch.");
        }
        return false;
    }

    private bool ObserveFirstCustomerGuide(FirstTutorial owner, UITutorial tutorial, CustomerController customers,
        Button guide, HoleClickHandler guideHole)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        if (!tutorialGuideInput)
        {
            if (!guide.gameObject.activeInHierarchy || !guideHole.gameObject.activeInHierarchy ||
                !guideHole.Interactable || customers.FirstReadyParty == null || customers.WaitCount < 1) return false;
            tutorialObservation.phase = "WAITING_FIRST_CUSTOMER_GUIDE";
            if (!AP01TutorialCustomerGuideProbe.TryInvoke(contract, tutorialObservation, owner, tutorial, customers,
                    out tutorialGuidedParty, out string reason))
            {
                tutorialObservation.phase = "BLOCKED_CUSTOMER_GUIDE";
                tutorialObservation.reason = reason;
                RecordTutorial("BLOCKED_CUSTOMER_GUIDE", reason + "; no automatic retry.");
                return true;
            }
            tutorialGuideInput = true;
            RecordTutorial("CUSTOMER_GUIDE_INPUT_ACCEPTED", "Existing guide button callback accepted; table assignment and seating are separate observations.");
            return false;
        }
        var scene = owner.gameObject.scene;
        var matches = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<TableData>(true))
            .Where(table => table != null && table.CurrentUse != null &&
                ReferenceEquals(table.CurrentUse.Party, tutorialGuidedParty) && table.CurrentUse.IsPartyCurrent(table)).ToArray();
        if (matches.Length > 1) throw new InvalidOperationException("Guided party is bound to multiple tables.");
        if (matches.Length == 1)
        {
            var table = matches[0];
            var use = table.CurrentUse;
            if (!tutorialGuideAssigned)
            {
                tutorialGuideAssigned = true;
                RecordTutorial("CUSTOMER_GUIDE_TABLE_ASSIGNED", "Party bound to " + table.FloorType + "/" + table.TableType + "; state=" + table.TableState + ".");
            }
            bool arrived = use.IsSingle ? use.Arrived : use.Party.Members.All(member => use.HasArrived(member));
            bool seated = use.IsSingle ? use.Seated : use.AllSeated;
            if (arrived && !tutorialGuideArrived)
            {
                tutorialGuideArrived = true;
                RecordTutorial("CUSTOMER_GUIDE_ARRIVAL_OBSERVED", "Existing table-use arrival state observed.");
            }
            if (seated && !tutorialGuideSeated)
            {
                tutorialGuideSeated = true;
                RecordTutorial("CUSTOMER_GUIDE_SEATED_OBSERVED", "Existing table-use seating state observed.");
            }
        }
        var order = typeof(UITutorial).GetField("_orderButton", flags)?.GetValue(tutorial) as TableButton;
        var orderHole = typeof(UITutorial).GetField("_orderHole", flags)?.GetValue(tutorial) as HoleClickHandler;
        if (order == null || orderHole == null || order.gameObject.scene != scene || orderHole.gameObject.scene != scene)
            throw new InvalidOperationException("Next order tutorial controls unavailable.");
        if ((tutorialObservation.mode == "observe-order" || (tutorialObservation.mode == "observe-serve" || (tutorialObservation.mode == "observe-cleanup" || tutorialObservation.mode == "observe-complete"))) && tutorialOrderInput)
            return ObserveFirstOrder(owner, tutorial);
        if (order.gameObject.activeInHierarchy && orderHole.gameObject.activeInHierarchy && orderHole.Interactable)
        {
            if (tutorialObservation.mode == "observe-order" || (tutorialObservation.mode == "observe-serve" || (tutorialObservation.mode == "observe-cleanup" || tutorialObservation.mode == "observe-complete")))
                return ObserveFirstOrder(owner, tutorial);
            tutorialObservation.phase = "CUSTOMER_ORDER_UNSUPPORTED";
            tutorialObservation.reason = "Guide callback accepted; next order input is not automated.";
            RecordTutorial("CUSTOMER_ORDER_UNSUPPORTED", "Table assignment=" + tutorialGuideAssigned +
                "; arrival=" + tutorialGuideArrived + "; seating=" + tutorialGuideSeated + "; no order input was issued.");
            return true;
        }
        return false;
    }

    private bool ObserveFirstOrder(FirstTutorial owner, UITutorial tutorial)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        if ((tutorialObservation.mode == "observe-serve" || (tutorialObservation.mode == "observe-cleanup" || tutorialObservation.mode == "observe-complete")) && tutorialServeInput)
            return ObserveFirstServing(owner, tutorial);
        if (!tutorialOrderInput)
        {
            tutorialObservation.phase = "WAITING_FIRST_ORDER";
            if (!AP01TutorialOrderProbe.TryInvoke(contract, tutorialObservation, owner, tutorial, tutorialGuidedParty,
                    out tutorialOrderTable, out tutorialOrderIdentity, out tutorialOrderKitchen, out string reason))
            {
                tutorialObservation.phase = "BLOCKED_FIRST_ORDER";
                tutorialObservation.reason = reason;
                RecordTutorial("BLOCKED_FIRST_ORDER", reason + "; no automatic retry.");
                return true;
            }
            tutorialOrderInput = true;
            tutorialOrderDescriptionBaseline = tutorialLastAdvancedPage;
            RecordTutorial("FIRST_ORDER_ACCEPTED", "Existing tutorial button; identical game order accepted at Floor1/Table1. Burner and completion are separate observations.");
            return false;
        }
        if (tutorialOrderTable == null || tutorialOrderIdentity == null || tutorialOrderKitchen == null ||
            !tutorialOrderIdentity.IsCurrent(tutorialOrderTable) || !tutorialOrderIdentity.OrderAccepted)
        {
            tutorialObservation.phase = "BLOCKED_FIRST_ORDER_IDENTITY";
            tutorialObservation.reason = "The accepted order or owning table is no longer current.";
            RecordTutorial("BLOCKED_FIRST_ORDER_IDENTITY", tutorialObservation.reason);
            return true;
        }
        if (!tutorialOrderBurner)
        {
            var burners = tutorialOrderKitchen.GetCookingBurnerDataList(tutorialOrderTable.FloorType);
            int matching = burners.Count(burner => burner != null && !burner.CookingData.IsDefault() &&
                ReferenceEquals(burner.CookingData.Identity, tutorialOrderIdentity));
            if (matching > 1) throw new InvalidOperationException("Accepted order appeared in multiple observed burners.");
            if (matching == 1)
            {
                tutorialOrderBurner = true;
                RecordTutorial("FIRST_ORDER_BURNER_OBSERVED", "Same order identity observed on a reported active burner; cooking completion is separate.");
            }
        }
        if (tutorialOrderIdentity.CookingCompleted && !tutorialOrderCompleted)
        {
            tutorialOrderCompleted = true;
            RecordTutorial("FIRST_ORDER_COOKING_COMPLETED", "Same order identity reports cooking complete; table state=" + tutorialOrderTable.TableState + ".");
        }
        var serving = typeof(UITutorial).GetField("_servingButton", flags)?.GetValue(tutorial) as TableButton;
        var hole = typeof(UITutorial).GetField("_servingHole", flags)?.GetValue(tutorial) as HoleClickHandler;
        if (serving == null || hole == null || serving.gameObject.scene != owner.gameObject.scene ||
            hole.gameObject.scene != owner.gameObject.scene)
            throw new InvalidOperationException("Next serving tutorial controls unavailable.");
        if (tutorialOrderCompleted && serving.gameObject.activeInHierarchy && hole.gameObject.activeInHierarchy && hole.Interactable)
        {
            if ((tutorialObservation.mode == "observe-serve" || (tutorialObservation.mode == "observe-cleanup" || tutorialObservation.mode == "observe-complete")))
            {
                var description = typeof(FirstTutorial).GetField("_uiDescriptionNPC", flags)?.GetValue(owner) as UITutorialDescriptionNPC;
                if (description == null) throw new InvalidOperationException("Serving guidance description unavailable.");
                description.QaDescriptionReady(out int page);
                if (page <= tutorialOrderDescriptionBaseline || page != tutorialLastAdvancedPage) return false;
                tutorialObservation.phase = "WAITING_FIRST_SERVING";
                if (!AP01TutorialServingProbe.TryInvoke(contract, tutorialObservation, owner, tutorial, tutorialGuidedParty,
                        tutorialOrderTable, tutorialOrderIdentity, out tutorialServingUse, out tutorialCoinArea,
                        out tutorialCoinBeforeMoney, out tutorialCoinBeforeCount, out string reason))
                {
                    tutorialObservation.phase = "BLOCKED_FIRST_SERVING";
                    tutorialObservation.reason = reason;
                    RecordTutorial("BLOCKED_FIRST_SERVING", reason + "; no automatic retry.");
                    return true;
                }
                tutorialServeInput = true;
                RecordTutorial("FIRST_SERVING_STARTED", "Existing tutorial button accepted same-order serving; meal and settlement are separate observations.");
                return false;
            }
            tutorialObservation.phase = "CUSTOMER_SERVING_UNSUPPORTED";
            tutorialObservation.reason = "Order accepted and cooking complete; serving input is not automated.";
            RecordTutorial("CUSTOMER_SERVING_UNSUPPORTED", "Burner observed=" + tutorialOrderBurner +
                "; cooking complete=" + tutorialOrderCompleted + "; no serving input was issued.");
            return true;
        }
        return false;
    }

    private bool ObserveFirstServing(FirstTutorial owner, UITutorial tutorial)
    {
        if (tutorialOrderIdentity == null || tutorialServingUse == null || tutorialCoinArea == null ||
            tutorialCoinArea.gameObject.scene != owner.gameObject.scene)
            throw new InvalidOperationException("Captured serving observation objects unavailable.");
        if (tutorialOrderIdentity.EatingCompleted && !tutorialEatingComplete)
        {
            tutorialEatingComplete = true;
            RecordTutorial("FIRST_EATING_COMPLETED", "Captured order reports meal completion; no visual rendering claim.");
        }
        if (tutorialServingUse.SettlementCompleted && !tutorialSettlementObserved)
        {
            tutorialSettlementObserved = true;
            RecordTutorial("FIRST_SETTLEMENT_CALLBACK", "Captured table-use settlement callback claimed; payout and resource cleanup remain separate.");
        }
        if (tutorialCoinArea.Count > tutorialCoinBeforeCount && !tutorialCoinCountObserved)
        {
            tutorialCoinCountObserved = true;
            RecordTutorial("FIRST_COIN_AREA_COUNT_INCREASE", "Captured table coin area count " + tutorialCoinBeforeCount +
                "→" + tutorialCoinArea.Count + "; wallet collection is separate.");
        }
        if (tutorialCoinArea.CurrentMoney > tutorialCoinBeforeMoney && !tutorialCoinMoneyObserved)
        {
            tutorialCoinMoneyObserved = true;
            RecordTutorial("FIRST_COIN_AREA_VALUE_INCREASE", "Captured table coin area value " + tutorialCoinBeforeMoney +
                "→" + tutorialCoinArea.CurrentMoney + "; wallet collection is separate.");
        }
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var target = typeof(FirstTutorial).GetField("_table1", flags)?.GetValue(owner) as TableFurniture;
        if (target == null || tutorialOrderTable == null || !ReferenceEquals(target, tutorialOrderTable.TableFurniture) ||
            target.gameObject.scene != owner.gameObject.scene)
            throw new InvalidOperationException("Next cleaning tutorial target is not the observed table.");
        if ((tutorialObservation.mode == "observe-cleanup" || tutorialObservation.mode == "observe-complete"))
            return ObserveFirstCleanup(owner, tutorial, target);
        if (tutorial.GetCustomHoleActive())
        {
            tutorialObservation.phase = "TABLE_CLEANING_UNSUPPORTED";
            tutorialObservation.reason = "First serving observed; table-cleaning input is not automated.";
            RecordTutorial("TABLE_CLEANING_UNSUPPORTED", "Eating complete=" + tutorialEatingComplete +
                "; settlement callback=" + tutorialSettlementObserved + "; coin count increased=" + tutorialCoinCountObserved +
                "; coin-area value increased=" + tutorialCoinMoneyObserved + "; no table-cleaning input was issued.");
            return true;
        }
        return false;
    }

    private bool ObserveFirstCleanup(FirstTutorial owner, UITutorial view, TableFurniture furniture)
    {
        var garbage = tutorialOrderTable.DropGarbageArea;
        if (garbage == null || garbage.gameObject.scene != owner.gameObject.scene)
            return BlockCleanup("Prerequisite same-table settlement and coin-area observations are unavailable.");
        if (tutorialCleanupStep == 0)
        {
            if (!AP01TutorialCleanupProbe.GuideMatches(view, furniture.gameObject.name)) return false;
            if (!tutorialEatingComplete || !tutorialSettlementObserved || !tutorialCoinCountObserved || !tutorialCoinMoneyObserved)
                return BlockCleanup("Table guide appeared without the required settlement and coin-area observations.");
            if (!furniture.CanClean || tutorialOrderTable.TableState != ETableState.NeedCleaning)
                return BlockCleanup("Observed table is not ready for cleaning.");
            RecordTutorial("TABLE_CLEANING_INPUT_ATTEMPT", "One guarded pointer input is being attempted; acceptance is separate.");
            if (!AP01TutorialCleanupProbe.TryTable(contract, owner, view, tutorialOrderTable, out string reason))
                return BlockCleanup(reason);
            tutorialCleanupStep = 1;
            RecordTutorial("TABLE_CLEANING_TOUCH_INVOKED", "Existing same-table pointer event invoked once; no physical touch.");
            RecordTutorial("TABLE_CLEANING_STATE_OBSERVED", "Table state after input=" + tutorialOrderTable.TableState + "; garbage count=" + garbage.Count + ".");
            return false;
        }
        if (tutorialCleanupStep == 1)
        {
            if (!AP01TutorialCleanupProbe.TryReadyArea(view, garbage, true, out var pointer, out string status))
            {
                if (status != null) return BlockCleanup(status);
                return false;
            }
            int before = garbage.Count;
            RecordTutorial("GARBAGE_INPUT_ATTEMPT", "One guarded pointer input is being attempted; acceptance is separate.");
            if (!AP01TutorialCleanupProbe.TryArea(contract, owner, view, pointer, garbage, "CleanGarbage", out string reason))
                return BlockCleanup(reason);
            tutorialCleanupStep = 2;
            RecordTutorial("GARBAGE_TOUCH_INVOKED", "Existing garbage pointer event invoked once; area count before=" + before + ".");
            RecordTutorial("GARBAGE_AREA_AFTER_INPUT", "Area count=" + garbage.Count + "; pool return is asynchronous.");
            return false;
        }
        if (tutorialCleanupStep == 2)
        {
            int remaining = AP01TutorialCleanupProbe.ActiveCount(true);
            if (remaining < 0) return BlockCleanup("Garbage pool instance disappeared.");
            if (remaining != 0) return false;
            if (garbage.Count != 0) return BlockCleanup("Garbage pool and owning area disagree after collection.");
            tutorialCleanupStep = 3;
            RecordTutorial("GARBAGE_POOL_RETURN_OBSERVED", "Owning garbage area and active garbage pool are empty.");
            return false;
        }
        if (tutorialCleanupStep == 3)
        {
            if (!AP01TutorialCleanupProbe.TryReadyArea(view, tutorialCoinArea, false, out var pointer, out string status))
            {
                if (status != null) return BlockCleanup(status);
                return false;
            }
            tutorialCleanupWalletBefore = UserInfo.Money;
            tutorialCleanupValue = tutorialCoinArea.CurrentMoney;
            tutorialCleanupCoinCount = tutorialCoinArea.Count;
            if (tutorialCleanupValue <= 0 || tutorialCleanupCoinCount <= 0) return BlockCleanup("Coin area has no positive settlement to collect.");
            RecordTutorial("COIN_INPUT_ATTEMPT", "One guarded pointer input is being attempted; acceptance is separate.");
            if (!AP01TutorialCleanupProbe.TryArea(contract, owner, view, pointer, tutorialCoinArea, "GiveCoin", out string reason))
                return BlockCleanup(reason);
            tutorialCleanupStep = 4;
            RecordTutorial("COIN_TOUCH_INVOKED", "Existing coin pointer event invoked once; count=" + tutorialCleanupCoinCount + "; area value=" + tutorialCleanupValue + ".");
            RecordTutorial("COIN_AREA_AFTER_INPUT", "Area count=" + tutorialCoinArea.Count + "; value=" + tutorialCoinArea.CurrentMoney + "; wallet credits are asynchronous.");
            return false;
        }
        if (tutorialCleanupStep == 5)
        {
            if (tutorialSink == null || tutorialSink.gameObject.scene != owner.gameObject.scene || !tutorialSink.isActiveAndEnabled)
                return BlockCleanup("Captured tutorial sink disappeared.");
            int bowls = tutorialSink.GetSinkBowlCount();
            if (bowls < 0 || bowls > tutorialSinkLast) return BlockCleanup("Tutorial sink bowl count changed unexpectedly.");
            bool washing = (bool)(typeof(SinkKitchenUtensil).GetField("_isTouchWashing", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(tutorialSink) ?? false);
            if (washing && !tutorialSinkWashingObserved)
            {
                tutorialSinkWashingObserved = true;
                RecordTutorial("SINK_WASHING_OBSERVED", "Original tutorial started sink touch washing; no extra sink input was injected.");
            }
            if (bowls < tutorialSinkLast)
            {
                tutorialSinkLast = bowls;
                RecordTutorial("SINK_BOWL_COUNT_DECREASED", "Sink dirty dishes now=" + bowls + ".");
            }
            if (bowls == 0 && !tutorialSinkEmptyObserved)
            {
                if (!tutorialSinkWashingObserved) return BlockCleanup("Sink emptied without observing the original tutorial washing state.");
                tutorialSinkEmptyObserved = true;
                RecordTutorial("SINK_EMPTY_OBSERVED", "Dirty dishes reached zero during original tutorial washing.");
            }
            return false;
        }
        int coinsRemaining = AP01TutorialCleanupProbe.ActiveCount(false);
        if (coinsRemaining < 0) return BlockCleanup("Coin pool instance disappeared.");
        if (coinsRemaining != 0) return false;
        long after = UserInfo.Money;
        RecordTutorial("COIN_POOL_RETURN_OBSERVED", "Active coin pool=0; area count=" + tutorialCoinArea.Count + "; area value=" + tutorialCoinArea.CurrentMoney + ".");
        RecordTutorial("WALLET_DELTA_OBSERVED", "Wallet " + tutorialCleanupWalletBefore + " to " + after + "; expected collected area=" + tutorialCleanupValue + ".");
        if (tutorialCoinArea.Count != 0 || tutorialCoinArea.CurrentMoney != 0 ||
            after - tutorialCleanupWalletBefore != tutorialCleanupValue)
            return BlockCleanup("Observed area or wallet delta differs from the collected value; attribution and payout remain uncertain.");
        if (tutorialObservation.mode == "observe-complete")
        {
            tutorialCompletionOwner = owner;
            tutorialSink = typeof(FirstTutorial).GetField("_sink", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(owner) as SinkKitchenUtensil;
            if (tutorialSink == null || tutorialSink.gameObject.scene != owner.gameObject.scene || !tutorialSink.isActiveAndEnabled)
                return BlockCleanup("Tutorial sink is not available in the owned Stage1 scene.");
            tutorialSinkInitial = tutorialSink.GetSinkBowlCount();
            if (tutorialSinkInitial <= 0) return BlockCleanup("No dirty dishes observed before the tutorial sink sequence.");
            tutorialSinkLast = tutorialSinkInitial;
            tutorialCleanupStep = 5;
            RecordTutorial("SINK_BOWLS_BEFORE", "Owned tutorial sink has " + tutorialSinkInitial + " dirty dishes; game tutorial performs washing.");
            return false;
        }
        tutorialObservation.phase = "AFTER_COIN_COLLECTION_UNSUPPORTED";
        tutorialObservation.reason = "Coin pool return and wallet delta observed; exact source attribution is not instrumented. Later sink tutorial is not automated.";
        RecordTutorial("AFTER_COIN_COLLECTION_UNSUPPORTED", tutorialObservation.reason);
        return true;
    }

    private bool BlockCleanup(string reason)
    {
        tutorialObservation.phase = "BLOCKED_FIRST_CLEANUP";
        tutorialObservation.reason = reason;
        RecordTutorial("BLOCKED_FIRST_CLEANUP", reason + "; no retry or state injection.");
        return true;
    }

    private static int CountFirstCleaningObjects(FirstTutorial owner)
    {
        int active = 0;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        foreach (string name in new[] { "_garbage1", "_garbage2", "_garbage3", "_garbage4", "_cobWeb1", "_cobWeb2", "_cobWeb3", "_cobWeb4" })
        {
            var target = typeof(FirstTutorial).GetField(name, flags)?.GetValue(owner) as GameObject;
            if (target == null || target.scene != owner.gameObject.scene)
                throw new InvalidOperationException("First cleaning object is missing or belongs to another scene: " + name);
            if (target.activeSelf) active++;
        }
        return active;
    }

#if PANDA_QA_REPLAY_DIAGNOSTICS
    private void RecordSlotRestoreObservation(string phase, JObject expectedRows)
    {
        try
        {
            JObject record = AP01SlotRestoreObservation.Capture(contract, memory, expectedRows);
            record["observationPhase"] = phase;
            WriteSimulation(record);
        }
        catch (Exception error)
        {
            // Optional diagnostics never turn otherwise valid preparation/binding into a game failure.
            try { WriteSimulation(new JObject { ["type"] = "SLOT_RESTORE_OBSERVATION", ["observationPhase"] = phase,
                ["observationStatus"] = "UNKNOWN", ["errorType"] = error.GetType().Name,
                ["scope"] = "Diagnostic unavailable; not evidence of restore equality or failure. Game initialization continues." }); }
            catch { Debug.LogWarning("AP01_SLOT_RESTORE_OBSERVATION_UNKNOWN"); }
        }
    }
#endif

    private bool WriteSimulation(JObject record)
    {
        if (simulationLog == null) return false;
        bool wrote = simulationLog.Write(record);
        if (!wrote && !simulationLogWarning)
        {
            MarkSimulationFailure(simulationLog.Failure);
        }
        return wrote;
    }

    private void MarkSimulationFailure(string reason)
    {
        if (simulationLogWarning) return;
        simulationLogWarning = true;
        // A storage failure cannot be guaranteed to be written to that same storage.
        Debug.LogError("AP01_SIMULATION_LOG_ERROR E903 " + (reason ?? "unknown"));
    }

    private void RecordActionSafely(APEvent e)
    { try { decisionEvidence?.RecordAction(e, ruleBridge?.CurrentProcessingSeconds); RecordAction(e); } catch (Exception error) { MarkSimulationFailure(error.GetType().Name); } }
    private void RecordTransactionSafely(AP01PlayerTransactionEvidence.Event e)
    { try { RecordTransaction(e); } catch (Exception error) { MarkSimulationFailure(error.GetType().Name); } }

    private void RecordPsychologySafely(JObject row)
    {
        try { if (row != null) WriteSimulation(row); }
        catch (Exception error) { MarkSimulationFailure(error.GetType().Name); }
    }

    private void RecordRuntimeRuleSafely(JObject row)
    {
        try
        {
            if (row == null) return;
            RefreshObservedPause();
#if PANDA_QA_REPLAY_DIAGNOSTICS
            if (runtimeDiagnostic != null)
            {
                row["recordClass"] = "DIAGNOSTIC";
                row["diagnosticPurpose"] = runtimeDiagnostic.Purpose;
            }
            if (chipDiagnostic != null)
            {
                row["recordClass"] = "DIAGNOSTIC";
                row["diagnosticPurpose"] = "GAME_CHIP_COMPATIBILITY";
            }
#endif
            var facts = row["facts"] as JObject;
            if (facts != null)
            {
                facts["policyId"] = policyId;
                facts["policyIntent"] = AP01PlayerPolicies.Intent(policy);
                facts["policyIntentSource"] = "LAST_COMPLETED_POLICY_EVALUATION";
                facts["applicationPaused"] = applicationPauseObserved ? new JValue(applicationPaused) : (JToken)null;
                facts["applicationPauseSource"] = applicationPauseObserved ? applicationPauseSource : null;
            }
            row["modelIntent"] = psychology?.ModelIntent ?? "NONE";
            row["modelSource"] = psychology != null && psychology.Enabled && psychology.ModelIntent != "NONE" ? "MODEL_HYPOTHESIS" : null;
            row["modelDecisionId"] = psychology?.CurrentDecisionId;
            WriteSimulation(row);
        }
        catch (Exception error) { MarkSimulationFailure(error.GetType().Name); }
    }

    private void RecordCheckpointObservation(JObject checkpoint)
    {
        try
        {
            var facts = checkpoint?["facts"] as JObject ?? new JObject();
            facts["requestSlot"] = saveSlot;
            facts["checkpointPhase"] = checkpoint?["phase"]?.DeepClone();
            RecordSaveObservation((string)checkpoint?["status"] ?? "unknown", facts);
        }
        catch (Exception error) { MarkSimulationFailure(error.GetType().Name); }
    }

    private void RecordSaveObservation(string phase, JObject facts)
    {
        RecordRuntimeRuleSafely(new JObject { ["type"] = "QA_RULE_OBSERVATION", ["schemaVersion"] = 1,
            ["ruleId"] = "E501", ["runId"] = contract.Config.RunId, ["phase"] = phase,
            ["opportunityId"] = "save-" + contract.Config.RunId,
            ["playSeconds"] = ruleBridge == null ? (JToken)null : new JValue(ruleBridge.CurrentPlaySeconds),
            ["processingSeconds"] = ruleBridge == null ? (JToken)null : new JValue(ruleBridge.CurrentProcessingSeconds),
            ["facts"] = facts });
    }

    private void RecordAction(APEvent e)
    {
        if (e == null) return;
        if (e.Kind == "행동 접수" || e.Kind == "행동 실패")
        { simulationLastActionKind = Short(e.Kind, 80); simulationLastActionDetail = Short(e.Detail, 400); }
        WriteSimulation(new JObject { ["type"] = "ACTION_OBSERVATION", ["kind"] = Short(e.Kind, 80),
            ["detail"] = Short(e.Detail, 400), ["playSeconds"] = e.PlaySeconds,
            ["observedEffect"] = ObservedSynchronousEffect(e.Kind, e.Detail),
            ["processingSeconds"] = e.ProcessingSeconds, ["targetId"] = Short(e.TargetId, 100),
            ["gold"] = e.Gold, ["dia"] = e.Diamonds, ["score"] = e.Score,
            ["targetOwned"] = e.TargetOwned, ["targetEquipped"] = e.TargetEquipped,
            ["scope"] = "Adapter observation/acknowledgement, not proof of physical UI input or completed game effect." });
    }

    // These are narrow synchronous state observations attached to the same
    // accepted dispatch, not proof of meal, revenue, or full-cycle completion.
    private static string ObservedSynchronousEffect(string kind, string detail)
    {
        if (kind != "행동 접수" || detail == null) return null;
        if (detail.StartsWith("Order|", StringComparison.Ordinal) && detail.EndsWith("; qaEffect=ORDER_ACCEPTED", StringComparison.Ordinal)) return "ORDER_ACCEPTED";
        if (detail.StartsWith("Serve|", StringComparison.Ordinal) && detail.EndsWith("; qaEffect=SERVING_STARTED", StringComparison.Ordinal)) return "SERVING_STARTED";
        if (detail.StartsWith("Clean|", StringComparison.Ordinal) && detail.EndsWith("; qaEffect=TABLE_EMPTY_AFTER_CLEAN", StringComparison.Ordinal)) return "TABLE_EMPTY_AFTER_CLEAN";
        return null;
    }

    private void RecordTransaction(AP01PlayerTransactionEvidence.Event e)
    {
        if (e == null) return;
        termination?.ObserveTransaction(e);
        WriteSimulation(new JObject { ["type"] = "TRANSACTION_OBSERVATION", ["transactionSequence"] = e.sequence,
            ["kind"] = Short(e.kind, 80), ["id"] = Short(e.id, 80), ["source"] = Short(e.source, 80),
            ["reference"] = Short(e.reference, 120), ["before"] = e.before, ["after"] = e.after,
            ["amount"] = e.amount, ["condition"] = e.condition, ["afterStop"] = e.afterStop,
            ["realtimeSeconds"] = e.realtime,
            ["scope"] = "Observed hooks only; does not prove all mutations or post-exit callbacks." });
    }

    private void RecordSimulationProgress(bool final)
    {
        if (simulationLog == null) return;
        double now = Time.realtimeSinceStartupAsDouble;
        if (!final && now < nextSimulationSummary) return;
        // Do not invent missed minute samples when the main thread stalls.
        if (!final) nextSimulationSummary = now + 60;
        var state = runner?.Session.LastObservation;
        WriteSimulation(new JObject { ["type"] = final ? "FINAL_PROGRESS" : "PROGRESS",
            ["wallSeconds"] = Math.Max(0, now - simulationStarted), ["gameClockSeconds"] = Time.timeAsDouble,
            ["scene"] = Short(SceneManager.GetActiveScene().name, 80), ["stagePlaySeconds"] = state?.PlaySeconds,
            ["gold"] = state?.Gold, ["dia"] = state?.Diamonds, ["score"] = state?.Score,
            ["lifetimeIncome"] = state?.LifetimeIncome, ["waitingPeople"] = state?.WaitingPeople,
            ["targetId"] = Short(state?.TargetId, 100), ["targetOwned"] = state?.TargetOwned,
            ["targetEquipped"] = state?.TargetEquipped, ["visibleProgress"] = Short(state?.VisibleProgress, 400),
            ["lastActionKind"] = simulationLastActionKind, ["lastActionDetail"] = simulationLastActionDetail,
            ["fpsWindow"] = frameTiming.WallSeconds > 0 ? frameTiming.Frames / frameTiming.WallSeconds : (double?)null,
            ["maxFrameMsWindow"] = frameTiming.Frames > 0 ? frameTiming.MaximumFrameMilliseconds : (double?)null,
            ["scope"] = "Last available adapter sample; absent fields are unobserved. Main-thread stalls delay logging." });
    }

    private bool PollEditorStop() => contract != null && TryReadOwnedEditorStop(QaRoot, contract.Config.RunId);

    private static JObject ReadStopReceiverDiagnostic(string runId, string buildSha256)
    {
        string path = Path.Combine(QaRoot, "QARuns", runId, "stop-before-receiver-diagnostic.json");
        if (Directory.Exists(path)) throw new IOException("Pre-receiver Stop diagnostic input is not a file.");
        if (!File.Exists(path)) return null;
        AP01QaProjectPaths.RequirePlainAncestors(path);
        byte[] bytes;
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (file.Length <= 0 || file.Length > 2048) throw new IOException("Pre-receiver Stop diagnostic input exceeds its bound.");
            bytes = new byte[(int)file.Length];
            int at = 0, count;
            while (at < bytes.Length && (count = file.Read(bytes, at, bytes.Length - at)) > 0) at += count;
            if (at != bytes.Length || file.ReadByte() != -1) throw new IOException("Pre-receiver Stop diagnostic input changed.");
        }
        JObject value;
        using (var stream = new MemoryStream(bytes, false))
        using (var text = new StreamReader(stream, new System.Text.UTF8Encoding(false, true), true))
        using (var reader = new Newtonsoft.Json.JsonTextReader(text) { DateParseHandling = Newtonsoft.Json.DateParseHandling.None, MaxDepth = 8 })
        {
            value = JObject.Load(reader, new Newtonsoft.Json.Linq.JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new IOException("Trailing pre-receiver Stop diagnostic input.");
        }
        if (value.Properties().Count() != 4 || value["schemaVersion"]?.Type != JTokenType.Integer || (int?)value["schemaVersion"] != 1 ||
            value["runId"]?.Type != JTokenType.String || (string)value["runId"] != runId ||
            value["buildSha256"]?.Type != JTokenType.String || (string)value["buildSha256"] != buildSha256 ||
            value["action"]?.Type != JTokenType.String || (string)value["action"] != "WAIT_FOR_OWNED_STOP_BEFORE_READY")
            throw new InvalidOperationException("Pre-receiver Stop diagnostic identity or action differs.");
        using (var hash = System.Security.Cryptography.SHA256.Create())
            value["controlSha256"] = BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        value["recordClass"] = "CONTROLLED_QA";
        value["maximumWaitSeconds"] = StopReceiverDiagnosticMaximumSeconds;
        return value;
    }

    private void WriteStopReceiverDiagnosticState(string suffix, string state, bool ownedStopObserved, double elapsedSeconds)
    {
        string directory = Path.Combine(QaRoot, "QARuns", contract.Config.RunId);
        string ready = Path.Combine(directory, "stop-receiver-ready.json");
        if (File.Exists(ready) || Directory.Exists(ready)) throw new IOException("Pre-receiver diagnostic cannot run after readiness.");
        AP01QaProjectPaths.RequirePlainAncestors(directory);
        var record = new JObject { ["schemaVersion"] = 1, ["runId"] = contract.Config.RunId,
            ["recordClass"] = "CONTROLLED_QA", ["purpose"] = "STOP_BEFORE_RECEIVER_READY", ["state"] = state,
            ["observedUtc"] = DateTime.UtcNow.ToString("O"), ["readyFilePresent"] = false,
            ["ownedStopObserved"] = ownedStopObserved, ["elapsedSeconds"] = elapsedSeconds,
            ["maximumWaitSeconds"] = StopReceiverDiagnosticMaximumSeconds,
            ["controlSha256"] = stopReceiverDiagnostic["controlSha256"]?.DeepClone() };
        using (var self = System.Diagnostics.Process.GetCurrentProcess())
        { record["pid"] = self.Id; record["startUtcTicks"] = self.StartTime.ToUniversalTime().Ticks; }
        if (ownedStopObserved)
        {
            string stop = Path.Combine(directory, "stop-request.json");
            AP01QaProjectPaths.RequirePlainAncestors(stop);
            using (var hash = System.Security.Cryptography.SHA256.Create())
                record["stopRequestSha256"] = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(stop))).Replace("-", "").ToLowerInvariant();
        }
        string path = Path.Combine(directory, "stop-receiver-gate-" + suffix + ".json");
        byte[] bytes = new System.Text.UTF8Encoding(false).GetBytes(record.ToString(Newtonsoft.Json.Formatting.None));
        using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        { file.Write(bytes, 0, bytes.Length); file.Flush(true); }
        TracePhase("stop_receiver_diagnostic_" + suffix);
        record["type"] = "STOP_RECEIVER_DIAGNOSTIC";
        WriteSimulation(record);
    }

    private void WriteStopReceiverReady()
    {
        string file = Path.Combine(QaRoot, "QARuns", contract.Config.RunId, "stop-receiver-ready.json");
        var ready = new JObject { ["schemaVersion"] = 1, ["runId"] = contract.Config.RunId, ["phase"] = "PREPARATION", ["stopPollingReady"] = true, ["observedUtc"] = DateTime.UtcNow.ToString("O") };
        byte[] bytes = new System.Text.UTF8Encoding(false).GetBytes(ready.ToString(Newtonsoft.Json.Formatting.None));
        using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { output.Write(bytes, 0, bytes.Length); output.Flush(true); }
        TracePhase("stop_receiver_ready");
    }

    // Only the current process's valid run marker and exact local run folder
    // are eligible. A missing, partial, malformed or mismatched request is ignored.
    internal static bool TryReadOwnedEditorStop(string qaRoot, string id)
    {
        try
        {
            if (!string.Equals(Path.GetFullPath(qaRoot), Path.GetFullPath(QaRoot), StringComparison.OrdinalIgnoreCase) ||
                !Guid.TryParseExact(id, "N", out var parsed) || parsed == Guid.Empty || parsed.ToString("N") != id) return false;
            string runs = Path.Combine(qaRoot, "QARuns"), run = Path.Combine(runs, id);
            string marker = Path.Combine(runs, "active-run.json"), request = Path.Combine(run, "stop-request.json");
            if (!File.Exists(marker) || !File.Exists(request)) return false;
            for (var part = new DirectoryInfo(qaRoot); part != null; part = part.Parent)
                if ((part.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            foreach (string path in new[] { runs, run, marker, request })
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return false;
            if (new FileInfo(marker).Length > 32768 || new FileInfo(request).Length > 4096) return false;
            var owner = JObject.Parse(File.ReadAllText(marker));
            var stop = JObject.Parse(File.ReadAllText(request));
            using (var self = System.Diagnostics.Process.GetCurrentProcess())
                return (string)owner["runId"] == id && (int?)owner["pid"] == self.Id &&
                    (long?)owner["startUtcTicks"] == self.StartTime.ToUniversalTime().Ticks &&
                    (string)owner["request"]?["runId"] == id &&
                    (int?)stop["schemaVersion"] == 1 && (string)stop["runId"] == id &&
                    (string)stop["action"] == "STOP";
        }
        catch (Exception) { return false; }
    }

    private void RecordDiagnostic(AP01PlayerStage1Bridge bridge, double started, string phase)
    {
        if (diagnostic == null) return;
        try
        {
            RefreshObservedPause();
            bridge.DiagnosticTopView(out int viewCount, out string viewType, out string viewState);
            bridge.DiagnosticTransitions(out int transitionCount, out string transitions);
            var events = runner.Session.Events;
            var last = events.Count == 0 ? null : events[events.Count - 1];
            APEvent action = null;
            for (int i = events.Count - 1; i >= 0 && i >= events.Count - 256; --i)
                if (events[i].Kind == "행동 접수" || events[i].Kind == "행동 실패")
                { action = events[i]; break; }
            var record = new AP01DiagnosticRecord {
                schemaVersion = 1, runId = contract.Config.RunId, phase = phase,
                utc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                wallSeconds = Time.realtimeSinceStartupAsDouble - started,
                gameClockSeconds = Time.timeAsDouble, timeScale = Time.timeScale,
                unscaledClockSeconds = Time.unscaledTimeAsDouble,
                maximumDeltaTime = Time.maximumDeltaTime, deltaTime = Time.deltaTime,
                unscaledDeltaTime = Time.unscaledDeltaTime,
                captureFramerate = Time.captureFramerate, captureDeltaTime = Time.captureDeltaTime,
                targetFrameRate = Application.targetFrameRate, vSyncCount = QualitySettings.vSyncCount,
                gc0Collections = GC.CollectionCount(0), gc1Collections = GC.CollectionCount(1),
                gc2Collections = GC.CollectionCount(2),
                timingFrames = frameTiming.Frames, timingWallSeconds = frameTiming.WallSeconds,
                timingApproxFps = frameTiming.WallSeconds > 0 ? frameTiming.Frames / frameTiming.WallSeconds : 0,
                timingGameSeconds = frameTiming.GameSeconds, timingUnscaledSeconds = frameTiming.UnscaledSeconds,
                timingMaxFrameMilliseconds = frameTiming.MaximumFrameMilliseconds,
                timingMedianUpperMilliseconds = frameTiming.PercentileUpperMilliseconds(0.50),
                timingP95UpperMilliseconds = frameTiming.PercentileUpperMilliseconds(0.95),
                timingP99UpperMilliseconds = frameTiming.PercentileUpperMilliseconds(0.99),
                timingHypotheticalClampSeconds = frameTiming.HypotheticalClampSeconds,
                timingClampEligibleFrames = frameTiming.ClampEligibleFrames,
                timingProbeMaximumMicroseconds = frameTiming.ProbeMaximumMicroseconds,
                timingFramesOver50ms = frameTiming.Over50ms, timingFramesOver100ms = frameTiming.Over100ms,
                timingFramesOver333ms = frameTiming.Over333ms, timingFramesOver1000ms = frameTiming.Over1000ms,
                timingFramesOver5000ms = frameTiming.Over5000ms,
                timingUnfocusedFrames = frameTiming.UnfocusedFrames,
                timingMinimumScale = frameTiming.Frames > 0 ? frameTiming.MinimumScale : Time.timeScale,
                timingMaximumScale = frameTiming.Frames > 0 ? frameTiming.MaximumScale : Time.timeScale,
                lastActionTickMilliseconds = lastActionTickMilliseconds,
                maximumActionTickMilliseconds = maximumActionTickMilliseconds,
                actionTicksInWindow = actionTicksInWindow,
                previousDiagnosticWriteMilliseconds = lastDiagnosticWriteMilliseconds,
                frame = Time.frameCount, focused = Application.isFocused,
                runInBackground = Application.runInBackground,
                applicationPauseKnown = applicationPauseObserved, applicationPaused = applicationPaused,
                applicationPauseSource = applicationPauseSource,
                peakPriorSampleAction = Short(peakPriorSampleAction, 160),
                peakPriorSampleView = Short(peakPriorSampleView, 120),
                topViewCount = viewCount, topViewType = Short(viewType, 80), topViewState = Short(viewState, 120),
                transitionCount = transitionCount, transitions = Short(transitions, 512),
                eventCount = events.Count, lastEventKind = Short(last?.Kind, 80),
                lastEventDetail = Short(last?.Detail, 480), lastEventGold = last?.Gold?.ToString(CultureInfo.InvariantCulture),
                lastEventPlaySeconds = last == null ? -1 : last.PlaySeconds,
                lastActionKind = Short(action?.Kind, 80), lastActionDetail = Short(action?.Detail, 320),
                lastActionPlaySeconds = action == null ? -1 : action.PlaySeconds
            };
            long writeStamp = System.Diagnostics.Stopwatch.GetTimestamp();
            bool written;
            try
            {
                string json = JsonUtility.ToJson(record);
                if (System.Text.Encoding.UTF8.GetByteCount(json) + 1 > AP01DiagnosticSink.MaximumLineBytes)
                {
                    // Preserve timing/identity even when a multilingual detail exceeds the byte limit.
                    record.detailsTruncated = true;
                    record.transitions = null; record.lastEventDetail = null; record.lastActionDetail = null;
                    record.topViewType = null; record.topViewState = null;
                    record.peakPriorSampleAction = null; record.peakPriorSampleView = null;
                    json = JsonUtility.ToJson(record);
                }
                written = diagnostic.Write(json);
            }
            finally { lastDiagnosticWriteMilliseconds = AP01FrameTiming.MillisecondsSince(writeStamp); }
            if (!written)
            { diagnostic.Dispose(); diagnostic = null; Debug.LogWarning("AP01_DIAGNOSTIC_STOPPED"); }
            else if (phase == "tick_return")
            {
                frameTiming.ResetWindow(); actionTicksInWindow = 0; maximumActionTickMilliseconds = 0;
                peakPriorSampleAction = null; peakPriorSampleView = null;
            }
            lastSampledAction = action?.Detail;
            lastSampledView = viewType + ":" + viewState;
        }
        catch (Exception error)
        {
            diagnostic?.Dispose(); diagnostic = null;
            Debug.LogWarning("AP01_DIAGNOSTIC_STOPPED " + error.GetType().Name);
        }
    }

    private static string Short(string value, int max) => value == null || value.Length <= max ? value : value.Substring(0, max);

    private void Update()
    {
        if (!backgroundConfigured) return;
        long stamp = System.Diagnostics.Stopwatch.GetTimestamp();
        if (frameTiming.Observe(stamp, Time.timeAsDouble, Time.unscaledTimeAsDouble,
            Time.timeScale, Application.isFocused, Time.unscaledDeltaTime, Time.maximumDeltaTime, Time.captureDeltaTime))
        {
            // These are the last periodic samples before the peak, not exact pre-stall state.
            peakPriorSampleAction = lastSampledAction;
            peakPriorSampleView = lastSampledView;
        }
        frameTiming.ObserveProbeCost(stamp);
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!backgroundConfigured || contract == null) return;
        // Bound output even if the window manager repeatedly changes focus.
        if (focusChangesRecorded >= 256) return;
        focusChangesRecorded++;
        Debug.Log("AP01_QA_FOCUS utc=" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) +
            " focused=" + focused + " background=" + Application.runInBackground +
            " frame=" + Time.frameCount +
            " realtime=" + Time.realtimeSinceStartupAsDouble.ToString("F3", CultureInfo.InvariantCulture) +
            " gameTime=" + Time.timeAsDouble.ToString("F3", CultureInfo.InvariantCulture) +
            " timeScale=" + Time.timeScale.ToString("F3", CultureInfo.InvariantCulture));
        // Keep focus changes out of the limited lifecycle trace so they cannot
        // displace later cleanup, report, or quit observations.
        if (focusChangesRecorded == 256)
            Debug.LogWarning("AP01_QA_FOCUS_RECORD_LIMIT reached=256; subsequent focus events are not recorded");
    }

    private void OnApplicationPause(bool paused)
    {
        // Unity also sends the initial false notification while this component
        // is initializing, before the owned contract/background setup is bound.
        // Keep that local observation; logging still requires the owned setup.
        AP01QaLaunchScene.RecordObservedPause(paused, "BOOTSTRAP_CALLBACK");
        RefreshObservedPause();
        if (!backgroundConfigured || contract == null) return;
        if (pauseChangesRecorded >= 64) return;
        pauseChangesRecorded++;
        Debug.Log("AP01_QA_PAUSE utc=" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) +
            " paused=" + paused + " frame=" + Time.frameCount +
            " realtime=" + Time.realtimeSinceStartupAsDouble.ToString("F3", CultureInfo.InvariantCulture));
        if (pauseChangesRecorded == 64)
            Debug.LogWarning("AP01_QA_PAUSE_RECORD_LIMIT reached=64; subsequent pause events are not logged");
    }

    private void RefreshObservedPause()
    {
        if (!AP01QaLaunchScene.TryReadObservedPause(out bool paused, out string source)) return;
        applicationPauseObserved = true;
        applicationPaused = paused;
        applicationPauseSource = source;
    }

    private void ObserveIntro()
    {
        if ((string)introObservation["status"] != "PENDING") return;
        var scene = SceneManager.GetSceneByName("IntroScene");
        if (!scene.IsValid() || !scene.isLoaded) return;
        if (observedIntro == null)
        {
            var views = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<IntroScene>(false)).ToArray();
            if (views.Length != 1) throw new InvalidOperationException("Owned intro view count=" + views.Length);
            observedIntro = views[0];
            introObservation["introSceneEntered"] = true;
            introObservation["instanceId"] = observedIntro.GetInstanceID();
            introObservation["sceneHandle"] = scene.handle;
            observedIntro.QaTransitionObserved = source => {
                introObservation["status"] = source == "QA_SKIP" ? "SKIPPED" : source == "NATURAL" ? "NATURAL" : "INPUT_SKIP";
                introObservation["transitionSource"] = source;
                introObservation["transitionObserved"] = true;
                introObservation["skipInvocationCount"] = observedIntro.QaSkipInvocationCount;
                introObservation["requiredInitializationComplete"] = observedIntro.QaInitializationComplete;
                WriteSimulation(new JObject { ["type"] = "INTRO_OBSERVATION", ["introObservation"] = introObservation.DeepClone() });
                TracePhase("intro_transition_" + source.ToLowerInvariant());
            };
        }
        if (skipIntro != true || !observedIntro.QaInitializationComplete) return;
        if (contract.GameInitializationDecision() != AP01QaPlayerContract.Decision.Allowed || memory == null || !memory.IsPreparedFor(contract))
            throw new InvalidOperationException("Owned intro initialization is no longer current.");
        if (!observedIntro.QaTrySkipIntroVideo()) throw new InvalidOperationException("Initialized owned intro did not accept skip.");
    }

    private JObject TimingSnapshot()
    {
        double origin = ruleBridge?.GrowthStartedRealtime ?? -1;
        JObject target = termination?.Snapshot()?["targetSnapshot"] as JObject;
        double? targetRealtime = (double?)target?["growthRealtimeSeconds"];
        return new JObject {
            ["preparationSeconds"] = origin >= 0 && preparationStarted >= 0 ? (JToken)new JValue(origin - preparationStarted) : JValue.CreateNull(),
            ["goalToCleanupSeconds"] = origin >= 0 && targetRealtime.HasValue && cleanupEnded >= origin + targetRealtime.Value
                ? (JToken)new JValue(cleanupEnded - origin - targetRealtime.Value) : JValue.CreateNull(),
            ["cleanupSeconds"] = cleanupStarted >= 0 && cleanupEnded >= cleanupStarted ? (JToken)new JValue(cleanupEnded - cleanupStarted) : JValue.CreateNull(),
            ["finishToReportSeconds"] = finishStarted >= 0 ? (JToken)new JValue(Time.realtimeSinceStartupAsDouble - finishStarted) : JValue.CreateNull(),
            ["growthClockBasis"] = "UNITY_TIME_GAME_VS_REALTIME_SAME_STAGE_BRIDGE_ORIGIN",
            ["preparationBasis"] = "PREPARE_ENTER_TO_STAGE_BRIDGE_CLOCK_ORIGIN",
            ["cleanupBasis"] = "CLEANUP_ENTER_TO_CLEANUP_RETURN",
            ["scope"] = "In-process monotonic boundaries; process start and actual exit require external observation."
        };
    }

    private void Cleanup()
    {
        if (cleaned) return;
        cleanupStarted = Time.realtimeSinceStartupAsDouble;
        memory?.Payments?.Stop();
        if (memory?.Payments != null) finalCommerce = memory.Payments.Snapshot();
        decisionEvidence?.Complete();
        uiObservation?.Stop();
        TracePhase("cleanup_enter");
        termination?.FinishObservation();
        ledger?.Seal();
#if PANDA_QA_REPLAY_DIAGNOSTICS
        chipDiagnostic?.Dispose();
#endif
        memory?.Dispose();
        memory = null;
        if (contract.Stop(contract.Owner, contract.Config.RunId, contract.Profile) != AP01QaPlayerContract.Decision.Allowed)
            throw new InvalidOperationException("Synthetic owner cleanup failed.");
        cleaned = true;
        cleanupEnded = Time.realtimeSinceStartupAsDouble;
        TracePhase("cleanup_return");
    }

    private void TracePhase(string phase)
    {
        try { phaseTrace?.Record(phase); CheckPhaseTrace(); } catch (Exception) { }
    }

    private void CheckPhaseTrace()
    {
        if (!phaseTraceWarning && phaseTrace != null && phaseTrace.Failed)
        { phaseTraceWarning = true; Debug.LogWarning("AP01_PHASE_DIAGNOSTIC_INCOMPLETE"); }
    }

    private void Fail(string stage, Exception error)
    {
        WriteSimulation(new JObject { ["type"] = "ERROR", ["kind"] = "UNKNOWN_EXCEPTION", ["code"] = null, ["category"] = "UNKNOWN",
            ["stage"] = Short(stage, 80), ["exceptionType"] = error.GetType().Name,
            ["scope"] = "Caught by QA bootstrap; game cause not established. Full exception text omitted." });
        failureDetail = error.GetType().Name + ": " + error.Message;
        Debug.LogError("AP01_BOOT_FAILED " + stage + " " + error.GetType().Name + ": " + error.Message);
        Finish(stage, 1);
    }

    private void Finish(string status, int exitCode)
    {
        if (quitting) return;
        quitting = true;
        finishStarted = Time.realtimeSinceStartupAsDouble;
        if (termination != null && termination.Outcome == "RUNNING")
            termination.RecordExternalEnd(status.StartsWith("USER_STOP", StringComparison.Ordinal) ? "USER_STOP" : "EXECUTION_ERROR");
        RecordSimulationProgress(true);
#if PANDA_QA_REPLAY_DIAGNOSTICS
        if (runtimeDiagnostic != null)
        {
            JObject diagnosticFinal = runtimeDiagnostic.Snapshot();
            diagnosticFinal["type"] = "RUNTIME_DIAGNOSTIC";
            diagnosticFinal["phase"] = "FINISH_REQUESTED";
            WriteSimulation(diagnosticFinal);
        }
#endif
        WriteSimulation(new JObject { ["type"] = "FINISH_REQUESTED", ["status"] = Short(status, 80),
            ["stopSource"] = Short(stopRequestSource, 80),
            ["modelHypotheticalEndApplied"] = psychology?.HypotheticalEndApplied ?? false,
            ["modelHypotheticalEndReason"] = psychology?.HypotheticalEndReason,
            ["plannedDurationSeconds"] = contract.Config.DurationSeconds,
            ["observedPlaySeconds"] = observedPlaySeconds, ["observedProcessingSeconds"] = observedProcessingSeconds,
            ["termination"] = termination?.Snapshot() });
        AP01PlayerTransactionEvidence.Stop(status);
        diagnostic?.Dispose(); diagnostic = null;
        try
        {
            // Do not release a session whose owned view/ownership could not be
            // confirmed. The supervisor still observes actual process exit.
            if (!cleaned && runner != null && (runner.End == APRunnerEnd.CleanupFailure || runner.End == APRunnerEnd.OwnershipLost))
                Debug.LogError("AP01_CLEANUP_DEFERRED owned cleanup or ownership unconfirmed");
            else Cleanup();
        }
        catch (Exception error) { Debug.LogError("AP01_CLEANUP_FAILED " + error.GetType().Name); exitCode = 1; }
        Debug.Log("AP01_RUN_FINISH " + status + " cleanup=" + (cleaned ? "complete" : "incomplete"));
        if (tutorialObservation != null)
        {
            if (!tutorialCompletedNaturally) tutorialObservation.preparationSeconds = Math.Max(0, Time.realtimeSinceStartupAsDouble - tutorialStarted);
            if (string.IsNullOrEmpty(tutorialObservation.reason))
            {
                tutorialObservation.reason = status == "USER_STOP_BEFORE_STAGE" ? "Observation stopped before tutorial completion." : status;
                RecordTutorial("END", tutorialObservation.reason);
            }
            tutorialObservation.events = tutorialEvents.ToArray();
        }
        if (cleaned) AP01PlayerTransactionEvidence.Checkpoint("AFTER_CLEANUP", UserInfo.Money);
        AP01PlayerTransactionEvidence.Emit();
#if PANDA_QA_POLICY_COMPARE_DIAGNOSTICS
        WritePolicyComparisonSummary();
#endif
        TracePhase("report_emit_enter");
        bool reportEmitted = false;
        try { AP01PlayerRunReport.Emit(contract, runner, ledger, status, cleaned, failureDetail, stopRequestSource,
            policyId, unityRandomSeedApplied, slotLoadStatus, slotSaveStatus, tutorialObservation, psychology,
            observedPlaySeconds, observedProcessingSeconds, ruleBridge?.RuleObservationFailed ?? false,
            termination, soundEnabled, randomConfigurationSeed, skipIntro, introObservation, TimingSnapshot(),
            new JObject { ["schemaVersion"] = 1, ["runId"] = contract.Config.RunId, ["phase"] = stopPhase, ["growthStarted"] = ruleBridge != null, ["source"] = stopRequestSource },
            executionPurpose, uiObservationEnabled, uiDiagnostic, inputEvidence, uiObservation?.Summary(), actualSettings,
            finalCommerce ?? new JObject { ["available"] = false, ["options"] = testPurchaseOptions?.DeepClone(), ["status"] = "NOT_STARTED" },
            decisionEvidence?.Summary()); reportEmitted = true; TracePhase("report_emit_return"); }
        catch (Exception error) { Debug.LogError("AP01_REPORT_FAILED " + error.GetType().Name); exitCode = 1; }
        if (simulationLogWarning) exitCode = 1;
        WriteSimulation(new JObject { ["type"] = exitCode == 0 && cleaned && reportEmitted ? "END" : "ABNORMAL_FINISH",
            ["status"] = Short(status, 80), ["cleanupComplete"] = cleaned, ["reportEmitted"] = reportEmitted,
            ["processExitObserved"] = false, ["scope"] = "In-process finish record; external process exit is not established." });
        if (simulationLogWarning) exitCode = 1;
        AP01PlayerTransactionEvidence.EventObserved = null;
        simulationLog?.Dispose(); simulationLog = null;
        TracePhase("quit_request_enter");
        CheckPhaseTrace();
        Application.Quit(exitCode);
        TracePhase("quit_request_return");
        TracePhase("trace_complete_requested");
        phaseTrace?.Complete();
    }
}

[Serializable]
internal sealed class AP01DiagnosticRecord
{
    public int schemaVersion, frame, topViewCount, transitionCount, eventCount;
    public int captureFramerate, targetFrameRate, vSyncCount, gc0Collections, gc1Collections, gc2Collections;
    public int timingClampEligibleFrames;
    public int timingFrames, timingFramesOver50ms, timingFramesOver100ms, timingFramesOver333ms, actionTicksInWindow;
    public int timingFramesOver1000ms, timingFramesOver5000ms, timingUnfocusedFrames;
    public string runId, phase, utc, topViewType, topViewState, lastEventKind, lastEventDetail, lastEventGold;
    public string transitions;
    public string lastActionKind, lastActionDetail;
    public string peakPriorSampleAction, peakPriorSampleView;
    public double wallSeconds, gameClockSeconds, lastEventPlaySeconds, lastActionPlaySeconds;
    public double unscaledClockSeconds, timingWallSeconds, timingGameSeconds, timingUnscaledSeconds, timingApproxFps;
    public double timingMaxFrameMilliseconds, lastActionTickMilliseconds, maximumActionTickMilliseconds, previousDiagnosticWriteMilliseconds;
    public double timingMedianUpperMilliseconds, timingP95UpperMilliseconds, timingP99UpperMilliseconds;
    public double timingHypotheticalClampSeconds, timingProbeMaximumMicroseconds;
    public float timeScale, maximumDeltaTime, deltaTime, unscaledDeltaTime, timingMinimumScale, timingMaximumScale, captureDeltaTime;
    public bool focused, runInBackground, detailsTruncated, applicationPauseKnown, applicationPaused;
    public string applicationPauseSource;
}

// Main-thread in-memory counters only: no per-frame file writes or allocations.
// A long blocked frame appears only if the main thread subsequently returns;
// a permanently stalled frame requires the independent external watchdog.
internal sealed class AP01FrameTiming
{
    // 1ms upper-bound bins through 5000ms plus one overflow bin. Percentiles
    // above 5000ms are returned as -1 and maximum is retained separately.
    private readonly int[] histogram = new int[5002];
    private long previousTimestamp;
    private double previousGame, previousUnscaled;
    private bool hasPrevious;
    internal int Frames, Over50ms, Over100ms, Over333ms, Over1000ms, Over5000ms, UnfocusedFrames;
    internal int ClampEligibleFrames;
    internal double WallSeconds, GameSeconds, UnscaledSeconds, MaximumFrameMilliseconds;
    internal double HypotheticalClampSeconds, ProbeMaximumMicroseconds;
    internal float MinimumScale = float.MaxValue, MaximumScale = float.MinValue;

    internal bool Observe(long timestamp, double game, double unscaled, float scale, bool focused,
        float unityUnscaledDelta = 0, float unityMaxDelta = 0, float captureDelta = 0)
    {
        bool peak = false;
        if (hasPrevious && timestamp >= previousTimestamp)
        {
            double seconds = (timestamp - previousTimestamp) / (double)System.Diagnostics.Stopwatch.Frequency;
            double ms = seconds * 1000;
            Frames++; WallSeconds += seconds; GameSeconds += game - previousGame;
            UnscaledSeconds += unscaled - previousUnscaled;
            if (ms > MaximumFrameMilliseconds) { MaximumFrameMilliseconds = ms; peak = true; }
            int bin = ms > 5000 ? 5001 : Math.Max(0, (int)Math.Ceiling(ms));
            histogram[bin]++;
            if (ms >= 50) Over50ms++;
            if (ms >= 100) Over100ms++;
            if (ms >= 333) Over333ms++;
            if (ms >= 1000) Over1000ms++;
            if (ms >= 5000) Over5000ms++;
            // This is a counterfactual estimate, not proof of the cause. Only
            // count sampled frames with normal scale and capture disabled.
            if (Math.Abs(scale - 1) < 0.00001 && captureDelta == 0 && unityMaxDelta > 0 && unityUnscaledDelta >= 0)
            {
                ClampEligibleFrames++;
                HypotheticalClampSeconds += Math.Max(0, unityUnscaledDelta - unityMaxDelta);
            }
            if (!focused) UnfocusedFrames++;
            if (scale < MinimumScale) MinimumScale = scale;
            if (scale > MaximumScale) MaximumScale = scale;
        }
        previousTimestamp = timestamp; previousGame = game; previousUnscaled = unscaled; hasPrevious = true;
        return peak;
    }

    internal double PercentileUpperMilliseconds(double quantile)
    {
        if (Frames == 0) return -1;
        int rank = Math.Max(1, (int)Math.Ceiling(Frames * quantile));
        int count = 0;
        for (int i = 0; i < histogram.Length; i++)
        {
            count += histogram[i];
            if (count >= rank) return i == 5001 ? -1 : i;
        }
        return -1;
    }

    internal void ObserveProbeCost(long stamp)
    {
        double elapsed = (System.Diagnostics.Stopwatch.GetTimestamp() - stamp) * 1000000.0 / System.Diagnostics.Stopwatch.Frequency;
        if (elapsed > ProbeMaximumMicroseconds) ProbeMaximumMicroseconds = elapsed;
    }

    internal void ResetWindow()
    {
        Frames = Over50ms = Over100ms = Over333ms = Over1000ms = Over5000ms = UnfocusedFrames = ClampEligibleFrames = 0;
        WallSeconds = GameSeconds = UnscaledSeconds = MaximumFrameMilliseconds = 0;
        HypotheticalClampSeconds = ProbeMaximumMicroseconds = 0;
        Array.Clear(histogram, 0, histogram.Length);
        MinimumScale = float.MaxValue; MaximumScale = float.MinValue;
    }

    internal void ResetBaseline()
    {
        ResetWindow();
        hasPrevious = false;
    }

    internal static double MillisecondsSince(long stamp)
        => (System.Diagnostics.Stopwatch.GetTimestamp() - stamp) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
}

// Append only to a new file in this run's existing QA directory. An interrupted
// final line may be incomplete, and ticks between sampled pairs remain unknown.
internal sealed class AP01DiagnosticSink : IDisposable
{
    private const int MaximumRecords = 4096;
    internal const int MaximumLineBytes = 4096;
    private FileStream stream;
    private int records;
    private AP01DiagnosticSink(FileStream output) { stream = output; }
    internal static AP01DiagnosticSink TryOpen(string qaRoot, string runId)
    {
        try
        {
            if (!Guid.TryParseExact(runId, "N", out var id) || id == Guid.Empty || id.ToString("N") != runId) return null;
            var root = new DirectoryInfo(Path.GetFullPath(qaRoot));
            var runs = new DirectoryInfo(Path.Combine(root.FullName, "QARuns"));
            var run = new DirectoryInfo(Path.Combine(runs.FullName, runId));
            if (!root.Exists || !runs.Exists || !run.Exists) return null;
            for (var part = run; part != null; part = part.Parent)
                if ((part.Attributes & FileAttributes.ReparsePoint) != 0) return null;
            string path = Path.Combine(run.FullName, "player-diagnostic-v1.jsonl");
            return new AP01DiagnosticSink(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read));
        }
        catch (Exception) { return null; }
    }
    internal bool Write(string line)
    {
        if (stream == null || records >= MaximumRecords || line == null || line.IndexOf('\n') >= 0 || line.IndexOf('\r') >= 0) return false;
        try
        {
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(line + "\n");
            if (bytes.Length > MaximumLineBytes) return false;
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(true);
            records++;
            return true;
        }
        catch (Exception) { return false; }
    }
    public void Dispose() { try { stream?.Dispose(); } catch (Exception) { } stream = null; }
}

// One bounded append-only stream alongside existing run files. A durable write
// happens for lifecycle/transaction records; action records flush to the OS
// cache. It is not a process-exit witness, can affect timing, and the last
// line may be truncated on abrupt termination.
internal sealed class AP01SimulationLog : IDisposable
{
    private const int MaxRecords = 20000, MaxTerminalRecords = 8, MaxLineBytes = 8192;
    private FileStream stream;
    private int sequence, regularRecords, terminalRecords;
    private long omittedRegularRecords, omittedTerminalRecords;
    private bool writeFailed;
    private string firstFailure;
    internal string Failure { get; private set; }
    private AP01SimulationLog(FileStream file) { stream = file; }

    internal static AP01SimulationLog Open(string qaRoot, string runId)
    {
        if (!Guid.TryParseExact(runId, "N", out var id) || id == Guid.Empty || id.ToString("N") != runId)
            throw new ArgumentException("Invalid run identity.");
        var run = new DirectoryInfo(Path.Combine(Path.GetFullPath(qaRoot), "QARuns", runId));
        if (!run.Exists) throw new DirectoryNotFoundException("Owned run folder is missing.");
        for (var part = run; part != null; part = part.Parent)
            if ((part.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Reparse point rejected.");
        string path = Path.Combine(run.FullName, "simulation-events-v1.jsonl");
        return new AP01SimulationLog(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read));
    }

    internal bool Write(JObject record)
    {
        // A cap or oversized record is a reported omission, not a failed file
        // handle. Keep bounded space for lifecycle evidence after that point.
        // A real write/flush failure can leave a partial line: never append or
        // claim successful evidence on that compromised stream afterwards.
        if (writeFailed || stream == null) return false;
        string type = record != null && record["type"]?.Type == JTokenType.String ? (string)record["type"] : null;
        bool terminal = IsTerminal(type);
        if (record == null) return Omit(false, "NULL_RECORD");
        if (terminal ? terminalRecords >= MaxTerminalRecords : regularRecords >= MaxRecords)
            return Omit(terminal, terminal ? "TERMINAL_RECORD_LIMIT_REACHED" : "RECORD_LIMIT_REACHED");
        byte[] data;
        try
        {
            record["schema"] = "ap01-simulation-events-v1";
            record["sequence"] = sequence + 1;
            record["utc"] = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            if (terminal)
                record["logging"] = new JObject {
                    ["regularRecordLimit"] = MaxRecords, ["terminalRecordLimit"] = MaxTerminalRecords,
                    ["regularRecordsWritten"] = regularRecords, ["terminalRecordsWrittenBeforeThis"] = terminalRecords,
                    ["omittedRegularRecords"] = omittedRegularRecords, ["omittedTerminalRecords"] = omittedTerminalRecords,
                    ["recordLimitReached"] = regularRecords >= MaxRecords,
                    ["firstFailure"] = firstFailure, ["previousFailure"] = Failure
                };
            data = System.Text.Encoding.UTF8.GetBytes(record.ToString(Newtonsoft.Json.Formatting.None) + "\n");
            if (data.Length > MaxLineBytes) return Omit(terminal, "RECORD_EXCEEDS_BYTE_LIMIT");
        }
        catch (Exception error) { return Omit(terminal, "RECORD_ENCODING_FAILED:" + error.GetType().Name); }
        try
        {
            stream.Write(data, 0, data.Length);
            stream.Flush(type != "ACTION_OBSERVATION");
            sequence++;
            if (terminal) terminalRecords++; else regularRecords++;
            return true;
        }
        catch (Exception error)
        {
            writeFailed = true;
            return Omit(terminal, "IO_WRITE_FAILED:" + error.GetType().Name);
        }
    }
    private static bool IsTerminal(string type) => type == "FINISH_REQUESTED" || type == "FINAL_PROGRESS" ||
        type == "END" || type == "ABNORMAL_FINISH";
    private bool Omit(bool terminal, string reason)
    {
        if (terminal) { if (omittedTerminalRecords < long.MaxValue) omittedTerminalRecords++; }
        else { if (omittedRegularRecords < long.MaxValue) omittedRegularRecords++; }
        if (firstFailure == null) firstFailure = reason;
        Failure = reason;
        return false;
    }
    public void Dispose() { try { stream?.Dispose(); } catch (Exception) { } stream = null; }
}
#endif
