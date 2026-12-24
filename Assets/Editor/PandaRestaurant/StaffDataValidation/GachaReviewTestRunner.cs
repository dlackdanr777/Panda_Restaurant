#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using NUnit.Framework.Api;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Execution;
using NUnit.Framework.Internal.Filters;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Explicit local request bridge for only the collection review tests. Unity's usual EditMode
/// launcher saves/reloads user scenes, so it is intentionally not used here. NUnit executes
/// synchronous cases on the editor thread; the one audited null-yield UnityTest is advanced
/// on editor updates. New test GameObjects are redirected to an owned PreviewScene only
/// while test code is executing, then the previous creation target is restored immediately.
/// </summary>
[InitializeOnLoad]
public static class GachaReviewTestRunner
{
    private static string OutputDirectory => _group == "gacha-errors" ? "Logs/GachaRuntimeErrors" : _group == "kitchen-apk" ? "Logs/KitchenApkOptimization" : _group.StartsWith("ui-sprite", StringComparison.Ordinal) ? "Logs/UiSpriteOptimization" : _customerUse ? CustomerUseOutputDirectory : _fairyBirthInput ? FairyBirthInputOutputDirectory : _exchangeInspector ? ExchangeInspectorOutputDirectory : _phase5 ? "Logs/Phase5Sound_20261002" : _fireworks ? "Logs/Phase4Fireworks_20261002" : _phase4 ? "Logs/Phase4_20261002" : _textStamp ? "Logs/GachaUiTextStamp20261002" : _exchangeFinal ? "Logs/GachaExchangeFinal20261002" : _polish ? "Logs/GachaUiPolish20261002" : _phase3 ? "Logs/GachaUiPhase3" : _phase2 ? "Logs/FairyStage1Phase2" : _batch || _group == "phase1" ? "Logs/FairyStage1Phase1" : "Logs/GachaReview20260917-2213";
    [MenuItem("Tools/Panda Restaurant/Kitchen Assets/Run Sprite Regression Checks")]
    public static void RunKitchenSpriteChecks()
    {
        if (_running) return;
        string previousStarted = _started;
        _batch = false;
        try { Begin("kitchen-apk"); }
        catch (Exception error)
        {
            if (_running || _started != previousStarted) Fail(error);
            else Debug.LogException(error);
        }
    }
    private static bool _customerUse;
    private static bool _manualPartyChecks;
    private static bool _staffAiChecks;
    [MenuItem("Tools/Panda Restaurant/Customer Parties/Run Manual Play Safety Checks")]
    public static void RunManualPartyChecks()
    {
        if (_running) return;
        _batch = false; _customerUse = true; _manualPartyChecks = true;
        try { Begin("customer-use"); }
        finally { _manualPartyChecks = false; }
    }
    [MenuItem("Tools/Panda Restaurant/Customer Parties/Run Staff AI Checks")]
    public static void RunStaffAiChecks()
    {
        if (_running) return;
        string previousStarted = _started;
        _batch = false; _customerUse = true; _staffAiChecks = true;
        try { Begin("staff-ai"); }
        catch (Exception error)
        {
            if (_running || _started != previousStarted) Fail(error);
            else Debug.LogException(error);
        }
        finally { _staffAiChecks = false; }
    }

    [MenuItem("Tools/Panda Restaurant/Customer Parties/Check Known Fever Assertion")]
    public static void CheckKnownFeverAssertion()
    {
        if (_running || EditorApplication.isPlayingOrWillChangePlaymode || BackEnd.Backend.IsInitialized || BackEnd.Backend.IsLogin)
            throw new InvalidOperationException("The known Fever check requires an idle, SDK-free Edit Mode.");
        var validator = typeof(GachaReviewTestRunner).Assembly.GetType(
            "PandaRestaurant.Editor.StaffDataValidation.StaffSkillRuntimeFoundationValidator", true);
        var method = validator.GetMethod("ValidateFeverPurchaseLock", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new MissingMethodException(validator.FullName, "ValidateFeverPurchaseLock");
        try
        {
            method.Invoke(null, null);
            Debug.Log("KNOWN_FEVER_ASSERTION_52: no failure reproduced. This separate source assertion is not included in Staff AI test totals.");
        }
        catch (TargetInvocationException error) when (error.InnerException is InvalidOperationException
            && (error.InnerException.Message == "Fever active guard must run before dia validation."
                || error.InnerException.Message == "Fever active guard must run before dia deduction."))
        {
            Debug.LogWarning("KNOWN_FEVER_ASSERTION_52_FAILED: existing payment-source string expectation remains failed; not counted as a Staff AI pass.\n" + error.InnerException);
        }
    }
    private static string CustomerUseOutputDirectory => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PANDA_CUSTOMER_USE_EVIDENCE_DIR"))
        ? Path.Combine(Path.GetTempPath(), "CustomerTableUseReview") : Environment.GetEnvironmentVariable("PANDA_CUSTOMER_USE_EVIDENCE_DIR");
    public static void RunCustomerUseBatch()
    {
        _customerUse = true;
        RunPhase1Batch();
    }
    private static string FairyBirthInputOutputDirectory => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PANDA_FAIRY_INPUT_EVIDENCE_DIR"))
        ? Path.Combine(Path.GetTempPath(), "FairyBirthInputReview") : Environment.GetEnvironmentVariable("PANDA_FAIRY_INPUT_EVIDENCE_DIR");
    private static string ExchangeInspectorOutputDirectory => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PANDA_EXCHANGE_EVIDENCE_DIR"))
        ? Path.Combine(Path.GetTempPath(), "TokenExchangeInspectorReview") : Environment.GetEnvironmentVariable("PANDA_EXCHANGE_EVIDENCE_DIR");
    private static bool _exchangeInspector;
    private static bool _fairyBirthInput;
    private static bool _phase5;
    private static bool _fireworks;
    private static bool _phase4;
    private static bool _textStamp;
    private static bool _exchangeFinal;
    private static bool _polish;
    private static bool _phase3;
    private static bool _phase2;
    private const string RequestPath = "Temp/GachaReview20260917-2213/tests-request.txt";
    private static readonly string[] FixtureNames =
    {
        "GachaEconomyTests", "EnhancementFairyTests", "EnhancementFairyStage1Tests", "GachaCollectionUiTests",
        "GachaCollectionPreviewSafetyTests", "GachaExchangeCatalogTests", "StaffStageMigrationCollectionTests", "StaffGachaOfflineSessionTests"
    };
    private static readonly List<CaseResult> Cases = new List<CaseResult>();
    private static GachaCollectionPreviewSceneWitness _witness;
    private static Scene _testScene;
    private static IEnumerator _coroutine;
    private static string _started, _error, _group = "all";
    private static double _nextPoll, _coroutineStarted;
    private static bool _running;
    private static bool _batch;
    private static NUnitTestAssemblyRunner _runner;
    private static int _coroutineSteps;
    private static TestExecutionContext _coroutineContext;
    private static IDisposable _coroutineLogScope;
    private static int _editorThread;
    public static bool IsRunning => _running;
    internal static void ReleaseCreationTargetBeforeManualPlay()
    {
        if (_running) throw new InvalidOperationException("Wait for the active regression run.");
        CreationTarget.ReleaseDefaultRouting();
    }
    public static void RunFairyBirthInputBatch()
    {
        _fairyBirthInput = true;
        Environment.SetEnvironmentVariable("PANDA_FAIRY_INPUT_EVIDENCE_DIR", Path.GetFullPath(FairyBirthInputOutputDirectory));
        EnhancementFairyStage1Host.EvidenceDirectory = OutputDirectory;
        RunPhase1Batch();
    }
    public static void RunExchangeInspectorBatch()
    {
        _exchangeInspector = true;
        Environment.SetEnvironmentVariable("PANDA_EXCHANGE_EVIDENCE_DIR", Path.GetFullPath(ExchangeInspectorOutputDirectory));
        RunPhase1Batch();
    }
    public static void RunPhase5SoundBatch()
    {
        _phase5 = true;
        RunPhase4Batch();
    }
    public static void RunFireworksBatch()
    {
        _fireworks = true;
        RunPhase4Batch();
    }
    public static void RunPhase4Batch()
    {
        _phase4 = _phase3 = true;
        EnhancementFairyStage1Host.EvidenceDirectory = OutputDirectory;
        RunPhase1Batch();
    }
    public static void RunTextStampBatch()
    {
        _textStamp = _phase3 = true;
        EnhancementFairyStage1Host.EvidenceDirectory = OutputDirectory;
        RunPhase1Batch();
    }
    public static void RunExchangeFinalBatch()
    {
        _exchangeFinal = _phase3 = true;
        EnhancementFairyStage1Host.EvidenceDirectory = OutputDirectory;
        RunPhase1Batch();
    }
    public static void RunPolishBatch()
    {
        _polish = _phase3 = true;
        EnhancementFairyStage1Host.EvidenceDirectory = OutputDirectory;
        RunPhase1Batch();
    }
    public static void RunPhase3Batch()
    {
        _phase3 = true;
        EnhancementFairyStage1Host.EvidenceDirectory = "Logs/GachaUiPhase3";
        RunPhase1Batch();
    }
    public static void RunPhase2Batch()
    {
        _phase2 = true;
        EnhancementFairyStage1Host.EvidenceDirectory = "Logs/FairyStage1Phase2";
        RunPhase1Batch();
    }

    // Explicit CLI entry point; never launched automatically by an editor reload.
    public static void RunPhase1Batch()
    {
        _batch = true;
        // executeMethod runs before startup's first editor update/Undo group boundary.
        // Capture the workspace only after that initial editor lifecycle has settled.
        double readyAt = EditorApplication.timeSinceStartup + 3;
        void StartWhenReady()
        {
            if (EditorApplication.timeSinceStartup < readyAt || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            EditorApplication.update -= StartWhenReady;
            try { Begin(_customerUse ? "customer-use" : _fairyBirthInput ? "fairy-input" : _exchangeInspector ? "exchange-inspector" : _phase4 ? "phase4" : _textStamp ? "text-stamp" : Environment.GetCommandLineArgs().Contains("-phase3Only") ? "phase3"
                : Environment.GetCommandLineArgs().Contains("-fairyEvidenceOnly") ? "fairy-evidence"
                : Environment.GetCommandLineArgs().Contains("-fairyUiOnly") ? "ui"
                : Environment.GetCommandLineArgs().Contains("-fairyOnly") ? "fairy" : "phase1"); }
            catch (Exception error) { Fail(error); }
        }
        EditorApplication.update += StartWhenReady;
    }

    [Serializable] public sealed class CaseResult
    {
        public string name, status, message, stackTrace, source;
        public double seconds;
    }
    [Serializable] private sealed class Report
    {
        public bool success;
        public string group, startedUtc, finishedUtc, witnessBefore, witnessAfter, error;
        public int passed, failed, skipped, inconclusive, total;
        public string scope = "Selected review NUnit tests on main editor thread, NumberOfTestWorkers=0. New test GameObjects target a disposable PreviewScene. The audited PreviewSafety UnityTest runs its actual IEnumerator on editor updates; only null yields are permitted. No scene save, scene replacement, Play transition or production backend call.";
        public CaseResult[] tests;
    }

    static GachaReviewTestRunner()
    {
        EditorApplication.update += Tick;
        AssemblyReloadEvents.beforeAssemblyReload += AbortForReload;
    }

    private static void Tick()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        if (_running)
        {
            if (_coroutine != null) AdvanceCoroutine();
            return;
        }
        double now = EditorApplication.timeSinceStartup;
        if (now < _nextPoll) return;
        _nextPoll = now + .25;
        if (!File.Exists(RequestPath)) return;
        string command = File.ReadAllText(RequestPath).Trim(); File.Delete(RequestPath);
        try
        {
            if (command == "inspect") InspectCreationTarget();
            else if (command == "payment-layout")
            {
                _textStamp = _phase3 = true;
                EnhancementFairyStage1Host.EvidenceDirectory = OutputDirectory;
                Begin("text-stamp");
            }
            else if (command == "staff-ai") RunStaffAiChecks();
            else if (command == "kitchen-apk") RunKitchenSpriteChecks();
            else if (command == "party-movement" || command == "customer-unlock")
            {
                _customerUse = true;
                Begin(command);
            }
            else if (command == "gacha-errors") Begin(command);
            else if (command == "ui-sprite-audit") UiSpriteOptimizationAudit.Capture();
            else if (command == "ui-sprite-inventory") UiSpriteOptimizationAudit.CaptureTextureInventory();
            else if (command == "ui-sprite-regression") Begin(command);
            else if (command == "staff-full92")
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || BackEnd.Backend.IsInitialized || BackEnd.Backend.IsLogin)
                    throw new InvalidOperationException("Staff validation requires SDK-free Edit Mode.");
                var witness = GachaCollectionPreviewSceneWitness.Capture();
                PandaRestaurant.Editor.StaffDataValidation.StaffDataAssetInventoryValidator.ValidateFull92();
                witness.AssertUnchanged("Full92 staff inventory validation");
                Debug.Log("STAFF_FULL92_INVENTORY_COMPLETED");
            }
            else if (command == "ui-sprite-consolidate") UiSpriteOptimizationAudit.ConsolidateVerifiedWallpapers();
            else if (command == "ui-book" || command == "ui-refresh" || command == "ui-deferred-refresh"
                || command == "ui-sprite-baseline" || command == "ui-sprite")
            {
                _customerUse = true;
                Begin(command);
            }
            else if (command == "known-fever") CheckKnownFeverAssertion();
            else if (command == "run") Begin("all");
            else if (command == "economy" || command == "fairy" || command == "ui" || command == "tokens") Begin(command);
            else throw new InvalidOperationException("Use inspect, economy, fairy, ui, tokens, gacha-errors, run, staff-ai, party-movement, customer-unlock, ui-book, ui-refresh, ui-deferred-refresh, kitchen-apk, or known-fever for the related review tests.");
        }
        catch (Exception error)
        {
            if (command == "known-fever") Debug.LogException(error);
            else Fail(error);
        }
    }

    private static void InspectCreationTarget()
    {
        Scene target = CreationTarget.Get();
        Directory.CreateDirectory(OutputDirectory);
        File.WriteAllText(Path.Combine(OutputDirectory, "tests-creation-target.txt"),
            "targetHandle=" + target.handle + "; valid=" + target.IsValid() + "; activeHandle=" +
            SceneManager.GetActiveScene().handle + "; " + GachaCollectionPreviewSceneWitness.Capture().Summary);
    }

    private static void Begin(string group)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || BackEnd.Backend.IsInitialized || BackEnd.Backend.IsLogin)
            throw new InvalidOperationException("The related test bridge requires SDK-free Edit Mode.");
        if (GachaCollectionFairyReviewCapture.IsRunning)
            throw new InvalidOperationException("Finish fairy measurement before running tests.");
        var preview = GachaCollectionPreviewWindow.ActiveWindow;
        if (preview != null)
        {
            if (preview.IsRecordingVideo) throw new InvalidOperationException("Finish the preview recording before running tests.");
            if (Application.isBatchMode) Object.DestroyImmediate(preview);
            else preview.Close();
        }
        _running = true; _group = group; _started = DateTime.UtcNow.ToString("O"); _error = null; Cases.Clear();
        _editorThread = Thread.CurrentThread.ManagedThreadId;
        _witness = GachaCollectionPreviewSceneWitness.Capture();
        _testScene = EditorSceneManager.NewPreviewScene();
        Directory.CreateDirectory(OutputDirectory);
        using (new CreationTarget(_testScene))
        {
            var probe = new GameObject("Owned test scene routing probe");
            try
            {
                if (probe.scene.handle != _testScene.handle)
                    throw new InvalidOperationException("Unity did not redirect new test objects to the owned PreviewScene.");
            }
            finally { Object.DestroyImmediate(probe); }
            _witness.AssertUnchanged("owned test scene routing probe");
            RunSynchronousTests();
        }
        _witness.AssertUnchanged("synchronous related tests completed");
        if (_group != "all" && _group != "ui" && _group != "phase1" && _group != "exchange-inspector") { Complete(); return; }
        var fixture = new GachaCollectionPreviewSafetyTests();
        var method = new TestMethod(new MethodWrapper(typeof(GachaCollectionPreviewSafetyTests),
            nameof(GachaCollectionPreviewSafetyTests.IntegratedPreviewOpenClosePreservesCurrentSceneWorkspace)));
        _coroutineContext = new TestExecutionContext
        { CurrentTest = method, CurrentResult = method.MakeTestResult(), TestObject = fixture };
        _coroutine = fixture.IntegratedPreviewOpenClosePreservesCurrentSceneWorkspace();
        if (_exchangeInspector) _coroutineLogScope = CreateLogScope();
        _coroutineStarted = EditorApplication.timeSinceStartup; _coroutineSteps = 0;
    }

    private static void RunSynchronousTests()
    {
        Assembly assembly = typeof(GachaReviewTestRunner).Assembly;
        var names = new List<string>();
        const string fixtureArgument = "-reviewFixture=";
        string selectedFixture = Environment.GetCommandLineArgs().FirstOrDefault(value => value.StartsWith(fixtureArgument, StringComparison.Ordinal));
        if (selectedFixture != null) selectedFixture = selectedFixture.Substring(fixtureArgument.Length);
        const string methodArgument = "-reviewMethod=";
        string selectedMethod = (_customerUse || _fairyBirthInput) ? Environment.GetCommandLineArgs().FirstOrDefault(value => value.StartsWith(methodArgument, StringComparison.Ordinal)) : null;
        if (selectedMethod != null) selectedMethod = selectedMethod.Substring(methodArgument.Length);
        IEnumerable<string> fixtures = _phase3 ? FixtureNames.Concat(new[] { "GachaPhase3Tests", "Stage1Phase3StressTests", "ItemGachaCapsulePresentationTests" }) : FixtureNames;
        if (_phase4) fixtures = fixtures.Concat(new[] { "ManagerFloorGuideTests", "FirstTutorialCustomerFloorTests", "StaffGroundContactTests", "StaffGachaEntryTests", "Phase4AdUiEvidenceTests", "AdvertisementDiamondRewardTests" });
        if (_phase4 && !Environment.GetCommandLineArgs().Contains("-phase4CoreOnly")) fixtures = fixtures.Concat(new[] { "FairyBirthSequenceTests" });
        if (_phase5) fixtures = fixtures.Concat(new[] { "PresentationSoundTests", "FairyBirthSoundTests", "Phase5UiSoundTests", "FairySoundStage1EvidenceTests", "Phase5UiSoundEvidenceTests" });
        if (_exchangeInspector) fixtures = new[] { "TokenExchangeInspectorTests", "GachaCollectionUiTests", "GachaExchangeCatalogTests",
            "Phase5UiSoundTests", "PresentationSoundTests", "GachaCollectionPreviewSafetyTests" };
        if (_fairyBirthInput) fixtures = new[] { "FairyBirthInputTests", "EnhancementFairyTests", "EnhancementFairyStage1Tests",
            "FairyBirthSequenceTests", "FairyBirthSoundTests", "PresentationSoundTests" };
        if (_customerUse) fixtures = new[] { "CustomerPartyFurnitureTests", "CustomerPartyIntegrationTests", "CustomerNaturalPartyTests", "CustomerPartyInterruptionTests", "CustomerPartyFailureBoundaryTests", "CustomerPartyServingTests", "CustomerPartyCompletionTests", "CustomerPartyOrderTests", "CustomerTableUseRegressionTests", "CustomerVisitPartyTests", "CustomerPartyQueueTests", "StageWaitingSaveGuardTests", "ManagerFloorGuideTests", "FirstTutorialCustomerFloorTests", "StaffStageMigrationCollectionTests" };
        if (_manualPartyChecks) fixtures = new[] { "CustomerPartyManualPlayTests", "CustomerPartyFurnitureTests", "CustomerPartyIntegrationTests", "CustomerPartyFailureBoundaryTests", "CustomerPartyOrderTests", "CustomerTableUseRegressionTests", "StageWaitingSaveGuardTests" };
        if (_staffAiChecks) fixtures = new[] { "StaffAiLifecycleTests", "StaffAiGuardLifecycleTests", "StaffAiSinkLifecycleTests", "StaffAiShutdownTests", "CustomerPartyManualPlayTests", "CustomerPartyOrderTests",
            "CustomerPartyServingTests", "CustomerPartyCompletionTests", "ManagerFloorGuideTests", "CustomerNaturalPartyTests",
            "StageWaitingSaveGuardTests", "CustomerPartyFurnitureTests" };
        if (_group == "party-movement") fixtures = new[] { "CustomerPartyQueueTests", "CustomerPartyOrderTests",
            "CustomerPartyFailureBoundaryTests", "CustomerPartyInterruptionTests", "CustomerPartyCompletionTests",
            "CustomerPartyServingTests", "CustomerTableUseRegressionTests", "CustomerVisitPartyTests",
            "ManagerFloorGuideTests", "FirstTutorialCustomerFloorTests", "StaffAiLifecycleTests" };
        if (_group == "ui-refresh") fixtures = new[] { "UIRefreshRegressionTests", "StaffStageMigrationCollectionTests", "StaffAiShutdownTests" };
        if (_group == "ui-book") fixtures = new[] { "UIRefreshRegressionTests" };
        if (_group == "ui-sprite-baseline") fixtures = new[] { "UIRefreshRegressionTests", "QuestShortcutRoutingTests", "DiamondConsumerRegressionTests" };
        if (_group == "ui-sprite") fixtures = new[] { "FurnitureKitchenRefreshTests", "UIRefreshRegressionTests", "QuestShortcutRoutingTests", "DiamondConsumerRegressionTests" };
        if (_group == "ui-sprite-regression") fixtures = new[] { "PopupStoreApprovedUiTests", "DefaultTableRenderingTests", "UiPerformanceLogicTests" };
        if (_group == "kitchen-apk") fixtures = new[] { "KitchenSpriteAssetTests" };
        if (_group == "gacha-errors") fixtures = new[] {
            "ItemGachaCapsulePresentationTests", "ItemGachaTutorialConnectionTests",
            "StaffGachaAcquisitionCardTests",
            "StaffGachaPaidActivationTests", "StaffGachaOfflineSessionTests",
            "CustomerUnlockRegressionTests"
        };
        if (_group == "tokens") fixtures = new[] { "StaffStageMigrationCollectionTests", "GachaCollectionUiTests",
            "DiamondConsumerRegressionTests", "UserGachaCountRestoreTests", "GameDataEntrySafetyTests" };
        if (_group == "ui-deferred-refresh") fixtures = new[] { "UIDeferredRefreshRegressionTests", "StaffStageMigrationCollectionTests" };
        if (_group == "customer-unlock") fixtures = new[] { "CustomerUnlockRegressionTests", "CustomerNaturalPartyTests",
            "CustomerTableUseRegressionTests", "CustomerEncounterTests", "UIRefreshRegressionTests" };
        foreach (string name in fixtures)
        {
            if (selectedFixture != null && name != selectedFixture) continue;
            if (_phase4 && Environment.GetCommandLineArgs().Contains("-phase4CoreOnly") && name != "ManagerFloorGuideTests" && name != "FirstTutorialCustomerFloorTests" && name != "StaffGroundContactTests" && name != "StaffGachaEntryTests" && name != "AdvertisementDiamondRewardTests" && name != "StaffGachaOfflineSessionTests" && name != "StaffStageMigrationCollectionTests") continue;
            if (_textStamp && name != "GachaPhase3Tests" && name != "GachaCollectionUiTests" && name != "Stage1Phase3StressTests") continue;
            if (_group == "phase3" && name != "GachaPhase3Tests" && name != "Stage1Phase3StressTests" &&
                name != "StaffStageMigrationCollectionTests" && name != "ItemGachaCapsulePresentationTests") continue;
            if (_group == "fairy" && name != "EnhancementFairyTests" && name != "EnhancementFairyStage1Tests") continue;
            if (_group == "economy" && name != "GachaEconomyTests" && name != "GachaExchangeCatalogTests" && name != "StaffStageMigrationCollectionTests") continue;
            if (_group == "ui" && name != "GachaCollectionUiTests" && name != "GachaCollectionPreviewSafetyTests") continue;
            Type fixture = assembly.GetType(name, true);
            foreach (MethodInfo method in fixture.GetMethods(BindingFlags.Instance | BindingFlags.Public))
            {
                if (_group == "tokens" && name == "StaffStageMigrationCollectionTests"
                    && !new[] { "AccountRuntime_PandaToken", "AccountRuntime_LegacyAccountHasNoFallbackTokenWallet",
                        "EconomyBackend_StaffSkinPurchaseAndDuplicateRewardUseOnlyPandaTokens",
                        "EconomyBackend_OneAtomicPayload", "EconomyBackend_UnknownResponse" }
                    .Any(prefix => method.Name.StartsWith(prefix, StringComparison.Ordinal))) continue;
                if (_group == "tokens" && name == "GachaCollectionUiTests"
                    && !method.Name.StartsWith("TokenBalance_", StringComparison.Ordinal)) continue;
                if (_group == "tokens" && name == "DiamondConsumerRegressionTests"
                    && method.Name != "OtherGachaConsumers_ValidateBeforeChargeAndDoNotRepeatEffectsOnReentry") continue;
                if (_group == "tokens" && name == "GameDataEntrySafetyTests"
                    && method.Name != "ConfirmedGuestAndGoogleSignup_InitializesOnceThenEntersOnlyAfterRequeryAndRestore") continue;
                // This review permits memory instances only: the user forbids saved
                // verification Scene/Prefab copies and disk copies of test settings.
                // Exclude these asset-roundtrip cases from Staff AI and movement checks;
                // their assertions and the existing Manual Play filter stay intact.
                if ((_staffAiChecks || _group == "party-movement" || _group == "customer-unlock") && ((name == "CustomerPartyServingTests" && method.Name == "CounterInspectorSpacing_SurvivesSavedReloadAndFoodRefresh")
                    || (name == "CustomerPartyOrderTests" && method.Name == "AuthoredBubbleSizeAndOffsets_PersistThroughTemporaryPrefabReloadAndFurnitureRefresh")
                    || (name == "CustomerNaturalPartyTests" && method.Name == "TempSettingsAsset_ReloadAffectsNewSpawnOnly_AndNeverChangesDelivery"))) continue;
                if (selectedMethod != null && method.Name != selectedMethod) continue;
                if (_group == "ui-book" && !method.Name.StartsWith("Customer", StringComparison.Ordinal)
                    && !method.Name.StartsWith("Book", StringComparison.Ordinal)
                    && !method.Name.StartsWith("Subscriptions_", StringComparison.Ordinal)) continue;
                if (_group == "customer-unlock" && name == "UIRefreshRegressionTests"
                    && !method.Name.StartsWith("Customer", StringComparison.Ordinal)
                    && !method.Name.StartsWith("BookReopen_", StringComparison.Ordinal)) continue;
                if (_fairyBirthInput && (method.Name == "Stage1_ElevenConfirmedBirthsProduceTheFireworksEvidence"
                    || method.Name == "Stage1_ProductionBirthUsesVisibleWallPuffJumpAndThenFreeBehaviour"
                    || method.Name == "Stage1_ProductionRestoreHallKitchenFloorReturnAndReentryPreserveObjects")) continue;
                if (_fairyBirthInput && method.Name == "Stage1_FiftyTapNormalSpeedVideoAndOriginalAudioEvidence"
                    && selectedMethod != method.Name && !Environment.GetCommandLineArgs().Contains("-fairyInputVideo")) continue;
                if (_textStamp && name == "GachaCollectionUiTests" && !method.Name.Contains("Exchange") && !method.Name.StartsWith("Theme_")) continue;
                if (_textStamp && name == "Stage1Phase3StressTests" && method.Name != "Stage1_PaymentLayoutAndNativeSingleItemCapsuleEvidence") continue;
                if (_group == "fairy-evidence" && method.Name != "Stage1_FairyTapReusesReadOnlyCardBlocksDragAndClosesWithoutChangingOwnership"
                    && method.Name != "EconomyBackend_Stage1FairyAppearsOnlyAfterProductionCommitAndNeverDuplicates") continue;
                if (_phase4 && Environment.GetCommandLineArgs().Contains("-phase4CoreOnly") && (name == "StaffGachaOfflineSessionTests" || name == "StaffStageMigrationCollectionTests") && !method.Name.StartsWith("Phase4Gacha_", StringComparison.Ordinal)) continue;
                if (name == "StaffGachaOfflineSessionTests" && !method.Name.StartsWith("ResultPopup_", StringComparison.Ordinal) && !(_phase4 && method.Name.StartsWith("Phase4Gacha_", StringComparison.Ordinal))) continue;
                if (_group == "ui-refresh" && name == "StaffStageMigrationCollectionTests"
                    && !method.Name.StartsWith("IntegrationNavigation_", StringComparison.Ordinal)
                    && !method.Name.StartsWith("QuestStaffShell_", StringComparison.Ordinal)) continue;
                if (_group == "ui-deferred-refresh" && name == "StaffStageMigrationCollectionTests"
                    && !method.Name.StartsWith("MailReceive_", StringComparison.Ordinal)
                    && !method.Name.StartsWith("Attendance_", StringComparison.Ordinal)) continue;
                if (_customerUse && _group != "ui-refresh" && _group != "ui-deferred-refresh" && name == "StaffStageMigrationCollectionTests" && !new[] { "AllStages_", "RawEnvelope", "CatalogAndRaw", "RawLevelSix", "ExistingCommonStaff_", "NewCollectionRounds_", "GameDataRequery", "Legacy",
                    "FirstTutorial_ConfirmedSignup", "FirstTutorial_StageBootstrap", "FirstTutorial_UnknownInitial", "FirstTutorial_OrdinaryStageWrite" }.Any(prefix => method.Name.StartsWith(prefix, StringComparison.Ordinal))) continue;
                if (!_customerUse && _group != "tokens" && name == "StaffStageMigrationCollectionTests" && !method.Name.StartsWith("EconomyBackend_", StringComparison.Ordinal)
                    && !(_phase3 && method.Name.StartsWith("Attendance_", StringComparison.Ordinal)) && !(_phase4 && method.Name.StartsWith("Phase4Gacha_", StringComparison.Ordinal))) continue;
                if (method.GetCustomAttributes(false).Any(attribute => attribute.GetType().Name == "UnityTestAttribute")) continue;
                if (method.GetCustomAttributes(false).Any(attribute => attribute.GetType().Name == "TestAttribute" ||
                    attribute.GetType().Name == "TestCaseAttribute" || attribute.GetType().Name == "TestCaseSourceAttribute"))
                    names.Add(fixture.FullName + "." + method.Name);
            }
        }
        if (names.Count == 0) throw new InvalidOperationException("The selected review fixtures contain no tests.");
        _runner = new NUnitTestAssemblyRunner(new DefaultTestAssemblyBuilder());
        ITest tree = _runner.Load(assembly, new Dictionary<string, object>
        {
            { "NumberOfTestWorkers", 0 }, { "TestNames", names }, { "RunOnMainThread", true }
        });
        var methods = new HashSet<string>(names, StringComparer.Ordinal);
        string[] leaves = Flatten(tree).Where(test => !test.IsSuite &&
            methods.Contains(test.ClassName + "." + test.MethodName)).Select(test => test.FullName).ToArray();
        if (leaves.Length == 0) throw new InvalidOperationException("NUnit did not discover the selected review test cases.");
        var filter = new OrFilter(leaves.Select(name => (ITestFilter)new FullNameFilter(name)).ToArray());
        // In Unity's bundled NUnit, even zero workers dispatches NUnitTestAssemblyRunner.Run
        // through SimpleWorkItemDispatcher.RunnerThreadProc. Never call Run/RunAsync/Wait here.
        // Build the real NUnit work tree and execute it with an explicitly inline dispatcher.
        MethodInfo createContext = typeof(NUnitTestAssemblyRunner).GetMethod("CreateTestExecutionContext",
            BindingFlags.Instance | BindingFlags.NonPublic);
        PropertyInfo contextProperty = typeof(NUnitTestAssemblyRunner).GetProperty("Context",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (createContext == null || contextProperty == null)
            throw new NotSupportedException("The bundled NUnit execution context API was not found.");
        createContext.Invoke(_runner, new object[] { new Listener() });
        var context = (TestExecutionContext)contextProperty.GetValue(_runner);
        context.Dispatcher = new EditorThreadDispatcher();
        context.IsSingleThreaded = true;
        context.ParallelScope = NUnit.Framework.ParallelScope.None;
        context.TestCaseTimeout = 0;
        WorkItem work = WorkItem.CreateWorkItem(tree, filter);
        work.InitializeContext(context);
        TestExecutionContext previousContext = TestExecutionContext.CurrentContext;
        try { RequireEditorThread(); work.Execute(); }
        finally { SetExecutionContext(previousContext); }
        if (work.State.ToString() != "Complete")
            throw new InvalidOperationException("The inline NUnit work tree did not finish synchronously; no blocking wait will be used.");
        ITestResult result = work.Result;
        File.WriteAllText(Path.Combine(OutputDirectory, OutputPrefix + "-nunit.xml"), result.ToXml(true).OuterXml);
        _runner = null;
    }

    private static IEnumerable<ITest> Flatten(ITest test)
    {
        yield return test;
        foreach (ITest child in test.Tests ?? new List<ITest>())
            foreach (ITest descendant in Flatten(child)) yield return descendant;
    }

    private sealed class Listener : ITestListener
    {
        private IDisposable _logScope;
        public void TestStarted(ITest test)
        {
            RequireEditorThread();
            if ((_customerUse || _exchangeInspector || _fairyBirthInput || _group == "kitchen-apk") && !test.IsSuite) _logScope = CreateLogScope();
        }
        public void TestOutput(TestOutput output) { }
        public void TestFinished(ITestResult result)
        {
            RequireEditorThread();
            if (result.Test.IsSuite) return;
            if (_logScope != null)
            {
                try { EvaluateLogScope(_logScope); }
                catch (Exception error)
                {
                    var actual = error is TargetInvocationException invocation ? invocation.InnerException : error;
                    if (result is TestResult mutable) mutable.SetResult(ResultState.Failure,
                        (result.Message ?? "") + "\nUnexpected or missing Unity diagnostic: " + actual.Message, actual.StackTrace);
                }
                finally { _logScope.Dispose(); _logScope = null; }
            }
            Cases.Add(new CaseResult { name = result.FullName, status = result.ResultState.Status.ToString(),
                message = result.Message, stackTrace = result.StackTrace, seconds = result.Duration, source = "NUnit" });
            _witness.AssertUnchanged(result.FullName);
        }
    }

    // The inline NUnit bridge does not create Unity's log scopes. Explicit Inspector/input modes do,
    // so LogAssert.Expect is checked and unanticipated errors cannot silently pass.
    private static IDisposable CreateLogScope()
    {
        Type type = typeof(UnityEngine.TestTools.LogAssert).Assembly.GetType("UnityEngine.TestTools.Logging.LogScope", true);
        return (IDisposable)Activator.CreateInstance(type, true);
    }

    private static void EvaluateLogScope(IDisposable scope) => scope.GetType()
        .GetMethod("EvaluateLogScope", BindingFlags.Instance | BindingFlags.Public).Invoke(scope, new object[] { true });

    private sealed class EditorThreadDispatcher : IWorkItemDispatcher
    {
        private bool _cancelled;
        public void Dispatch(WorkItem work)
        {
            RequireEditorThread();
            if (_cancelled) { work.Cancel(false); return; }
            work.Execute();
        }
        public void CancelRun(bool force) { RequireEditorThread(); _cancelled = true; }
    }

    private static void RequireEditorThread()
    {
        if (Thread.CurrentThread.ManagedThreadId != _editorThread)
            throw new InvalidOperationException("Review tests must execute on the original Unity editor thread.");
    }

    private static void AdvanceCoroutine()
    {
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("An unexpected Play transition occurred during an Edit-mode-only test.");
            bool next;
            TestExecutionContext previousContext = TestExecutionContext.CurrentContext;
            try
            {
                SetExecutionContext(_coroutineContext);
                using (new CreationTarget(_testScene)) next = _coroutine.MoveNext();
            }
            finally { SetExecutionContext(previousContext); }
            _coroutineSteps++;
            _witness.AssertUnchanged("preview UnityTest step " + _coroutineSteps);
            if (next)
            {
                if (_coroutine.Current != null)
                    throw new InvalidOperationException("The audited preview test yielded an unsupported instruction. No Play or scene instruction will be executed.");
                if (EditorApplication.timeSinceStartup - _coroutineStarted > 40)
                    throw new TimeoutException("The preview preservation UnityTest timed out.");
                return;
            }
            if (_coroutineLogScope != null) EvaluateLogScope(_coroutineLogScope);
            Cases.Add(new CaseResult
            {
                name = "GachaCollectionPreviewSafetyTests.IntegratedPreviewOpenClosePreservesCurrentSceneWorkspace",
                status = "Passed", seconds = EditorApplication.timeSinceStartup - _coroutineStarted,
                source = "Actual UnityTest IEnumerator, null yields on EditorApplication.update"
            });
            (_coroutine as IDisposable)?.Dispose(); _coroutine = null;
            Complete();
        }
        catch (Exception error)
        {
            Cases.Add(new CaseResult
            {
                name = "GachaCollectionPreviewSafetyTests.IntegratedPreviewOpenClosePreservesCurrentSceneWorkspace",
                status = "Failed", message = error.Message, stackTrace = error.ToString(),
                seconds = EditorApplication.timeSinceStartup - _coroutineStarted, source = "Actual UnityTest IEnumerator"
            });
            Fail(error);
        }
    }

    private static void Complete()
    {
        Cleanup(); _witness.AssertUnchanged("all related tests and test preview scene closed");
        WriteReport();
        Debug.Log("GACHA_REVIEW_TESTS_COMPLETED: " + Cases.Count + " cases; failed=" + Cases.Count(test => test.status == "Failed"));
        if (_batch) ExitBatchAfterEditorCleanup(Cases.Any(test => test.status != "Passed") ? 1 : 0);
    }

    private static void Fail(Exception error)
    {
        _error = error.ToString();
        try { Cleanup(); _witness?.AssertUnchanged("related test failure cleanup"); }
        catch (Exception cleanupError) { _error += "\nCleanup: " + cleanupError; }
        WriteReport(); Debug.LogError("GACHA_REVIEW_TESTS_FAILED: " + _error);
        if (_batch) ExitBatchAfterEditorCleanup(1);
    }

    private static void ExitBatchAfterEditorCleanup(int code)
    {
        // Let PreviewScene destruction and ExecuteAlways package helpers settle before
        // ending the owned batch process; never shut down inside its scene-close stack.
        double readyAt = EditorApplication.timeSinceStartup + 1;
        void ExitWhenReady()
        {
            if (EditorApplication.timeSinceStartup < readyAt) return;
            EditorApplication.update -= ExitWhenReady;
            EditorApplication.Exit(code);
        }
        EditorApplication.update += ExitWhenReady;
    }

    private static void Cleanup()
    {
        _running = false; _runner = null;
        try
        {
            if (_coroutine != null)
                using (new CreationTarget(_testScene)) (_coroutine as IDisposable)?.Dispose();
        }
        finally
        {
            _coroutine = null; _coroutineContext = null;
            _coroutineLogScope?.Dispose(); _coroutineLogScope = null;
            if (_testScene.IsValid()) EditorSceneManager.ClosePreviewScene(_testScene);
            _testScene = default;
        }
    }

    private static void WriteReport()
    {
        Directory.CreateDirectory(OutputDirectory);
        var report = new Report
        {
            group = _group, startedUtc = _started, finishedUtc = DateTime.UtcNow.ToString("O"), error = _error,
            witnessBefore = _witness?.Summary, witnessAfter = GachaCollectionPreviewSceneWitness.Capture().Summary,
            tests = Cases.ToArray(), total = Cases.Count, passed = Cases.Count(test => test.status == "Passed"),
            failed = Cases.Count(test => test.status == "Failed"), skipped = Cases.Count(test => test.status == "Skipped"),
            inconclusive = Cases.Count(test => test.status == "Inconclusive")
        };
        if (_fairyBirthInput) report.scope = "Selected fairy input/birth/audio NUnit tests on the main Editor thread. Actual Stage1 is read in a disposable PreviewScene. Production pointer frame processors use a temporary owned collider in the already loaded default-physics scene; the collider is deleted before scene/dirty/Selection/Undo witness comparison. No existing scene object is edited or saved, no scene replacement, Play transition, SDK/login or production backend call. Evidence is written under PANDA_FAIRY_INPUT_EVIDENCE_DIR. Optional video uses deterministic 1:1 simulation-frame timing, not device or real-time performance capture.";
        if (_group == "staff-ai") report.scope = "Selected Staff AI lifecycle and directly related customer NUnit regressions on the main Editor thread, NumberOfTestWorkers=0, using the existing disposable in-memory PreviewScene and scene/dirty/Selection/Undo witness. No scene save, scene replacement, Play transition, SDK/login or production backend call. The saved-asset roundtrip methods CounterInspectorSpacing_SurvivesSavedReloadAndFoodRefresh, AuthoredBubbleSizeAndOffsets_PersistThroughTemporaryPrefabReloadAndFurnitureRefresh and TempSettingsAsset_ReloadAffectsNewSpawnOnly_AndNeverChangesDelivery are excluded because this review permits memory instances only. Direct decision and callback tests do not establish real PlayerLoop or OS input behavior. Known Fever assertion #52 is checked separately and is not included in these totals.";
        if (_group == "party-movement") report.scope = "Party movement failure regressions and existing party, single-customer and staff guide tests on the main Editor thread in a disposable in-memory PreviewScene. Actual AStar jobs, game commands and captured movement callbacks are advanced explicitly. No user scene save/replacement, saved verification Scene/Prefab copies, Play transition, SDK/login or production backend calls. Asset-roundtrip tests are excluded. This does not verify real-time PlayerLoop movement or device input.";
        if (_group == "ui-refresh") report.scope = "Staff and pictorial book UI commands, selection, dirty-state coalescing, activation and subscription lifetime regressions plus existing staff shop/quest navigation and teardown tests. Original Stage1 UI is read in disposable in-memory PreviewScenes; isolated event/data fixtures restore their original state. No user scene save/replacement, saved verification Scene/Prefab copies, real SDK/login, production backend, ads or payments. These are functional regressions, not CPU/GC or device benchmarks.";
        if (_group == "ui-book") report.scope = "Pictorial book slots, customer tabs, notifications and subscription lifetime in isolated memory.";
        if (_group == "customer-unlock") report.scope = "Customer unlock initialization, coin/score/recipe/item events and actual UserInfo restoration from a memory SDK envelope, plus existing single/natural-pair, encounter, visit-count and customer book regressions. SDK-free Edit Mode with isolated data/events and the existing in-memory PreviewScene witness. Asset-roundtrip tests are excluded. No user scene save/replacement, saved Scene/Prefab copies, real login, server save, ads or payments. Event subscription counts are not Main Thread/GC or Android profiling.";
        if (_group == "kitchen-apk") report.scope = "Kitchen Resources Sprite identity, production CSV catalog, shop portrait/preview binding and shelf SetData on all three original Stage1 floor placements. Static catalog and ownership/equipment fixtures are memory-only and restored. User Scene/dirty/Selection/Undo witnesses must match. No Scene save/replacement, Play Mode, account load/save, SDK/login, ads or payments. This does not verify device image quality or animated floor transitions.";
        report.success = string.IsNullOrEmpty(_error) && report.total > 0 && report.failed == 0 && report.skipped == 0 && report.inconclusive == 0;
        File.WriteAllText(Path.Combine(OutputDirectory, OutputPrefix + "-tests.json"), JsonUtility.ToJson(report, true));
    }

    private static string OutputPrefix => _group == "all" ? "related" : "related-" + _group;

    private static void SetExecutionContext(TestExecutionContext context)
    {
        // Unity's bundled NUnit exposes a public getter and an internal setter; preserve
        // its exact prior thread context instead of leaving a global fake context behind.
        MethodInfo setter = typeof(TestExecutionContext).GetProperty("CurrentContext",
            BindingFlags.Public | BindingFlags.Static)?.GetSetMethod(true);
        if (setter == null) throw new NotSupportedException("The bundled NUnit context setter is unavailable.");
        setter.Invoke(null, new object[] { context });
    }

    private static void AbortForReload()
    { if (_running) Fail(new InvalidOperationException("Compilation interrupted the explicit related test run.")); }

    private sealed class CreationTarget : IDisposable
    {
        private static readonly BindingFlags Flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly MethodInfo Getter = typeof(EditorSceneManager).GetMethod("GetTargetSceneForNewGameObjects", Flags, null, Type.EmptyTypes, null);
        private static readonly MethodInfo Setter = typeof(EditorSceneManager).GetMethod("SetTargetSceneForNewGameObjects", Flags, null, new[] { typeof(Scene) }, null);
        private static readonly MethodInfo Clear = typeof(EditorSceneManager).GetMethod("ClearTargetSceneForNewGameObjects", Flags, null, Type.EmptyTypes, null);
        private readonly Scene _previous;
        private readonly bool _previousWasActive;
        public static void ReleaseDefaultRouting()
        {
            Scene target = Get();
            if (target.IsValid() && target != SceneManager.GetActiveScene())
                throw new InvalidOperationException("Another tool owns the new-object scene target.");
            Clear.Invoke(null, null);
            Debug.Log("PARTY_MANUAL_ROUTING_RELEASED: before=" + target.handle + "; after=" + Get().handle + "; active=" + SceneManager.GetActiveScene().handle);
        }
        public static Scene Get()
        {
            if (Getter == null || Setter == null || Clear == null)
                throw new NotSupportedException("This Unity version does not expose the safe new-object scene routing API.");
            return (Scene)Getter.Invoke(null, null);
        }
        public CreationTarget(Scene target)
        {
            _previous = Get();
            _previousWasActive = _previous == SceneManager.GetActiveScene();
            if (!target.IsValid() || !EditorSceneManager.IsPreviewScene(target))
                throw new InvalidOperationException("Only an owned PreviewScene may receive temporary test objects.");
            Setter.Invoke(null, new object[] { target });
        }
        public void Dispose()
        {
            // The getter resolves default routing to the active edit scene. Restoring
            // that as an explicit handle would outlive this scene at the next Play.
            if (_previous.IsValid() && !_previousWasActive) Setter.Invoke(null, new object[] { _previous });
            else Clear.Invoke(null, null);
        }
    }
}
#endif
