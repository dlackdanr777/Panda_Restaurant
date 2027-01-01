using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Muks.DataBind;
using Muks.MobileUI;
using Muks.RecyclableScrollView;
using Muks.Tween;
using Muks.UI;
using PandaRestaurant.Editor.QAMachine;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed partial class CustomerPartyStage1Preview
{
    internal static void StartPerformance(bool prepareFairies)
    {
        bool oldStaff = staffAi, oldNatural = naturalAi;
        try
        {
            staffAi = naturalAi = true;
            StartManual(ERestaurantFloorType.Floor1, false, false, null, 0, prepareFairies);
        }
        finally { staffAi = oldStaff; naturalAi = oldNatural; }
    }
}

// request.txt: book-before / book-after for the isolated book run, book-first for a fresh Play probe.
[InitializeOnLoad]
internal static class PerformanceVerification
{
    private const string Root = "Temp/PerformanceVerification/";
    private const string RestaurantRoot = Root + "RestaurantMemory/";
    private const string PopupRoot = Root + "PopupPerformance/";
    private static string AlbumConfigPath => PandaFinish20.Live(_report?.id) ? PandaFinish20.Config(_report.id) : Root + "capture-config.json";
    private const string AlbumDisplayKey = "Panda.Performance.AlbumDisplay";
    private static string AlbumCorrelationId => PandaFinish20.Live(_report?.id) ? _report.id : "d4ea74e2-5c05-4980-8fb8-b50f244de10e";
    private static string AlbumPublishRoot => PandaFinish20.Live(_report?.id) ? "Review/" + _report.id + "/publish/" : "Review/" + AlbumCorrelationId + "/publish/";
    private const long AlbumPublishFileLimit = 100000000;
    private const string Key = CustomerPartyManualPlayBootstrap.PerformanceKey;
    private const string ModeKey = Key + ".Mode";
    private static string Mode => SessionState.GetString(ModeKey, "run");
    private static bool BookMode => Mode.StartsWith("book-", StringComparison.Ordinal);
    private static bool RestaurantMode => Mode.StartsWith("restaurant-", StringComparison.Ordinal);
    private static bool PopupMode => Mode.StartsWith("popup-", StringComparison.Ordinal);
    private static bool RestaurantSmoke => Mode == "restaurant-smoke";
    private static string RestaurantPhase => RestaurantMode ? Mode.Substring("restaurant-".Length) : string.Empty;
    private static string PopupPhase => PopupMode ? Mode.Substring("popup-".Length) : string.Empty;
    private static string Dir => RestaurantMode ? RestaurantRoot : PopupMode ? PopupRoot : Mode == "run" ? Root
        : BookMode ? Root + "PictorialBook/" : Root + Mode + "/";
    private const int Capacity = 32768;
    private const int ProfilerRecorderCapacity = 16384;
    private const int RestaurantFrameCapacity = 120000;
    private const int RestaurantSpikeCapacity = 8000;
    private const int RestaurantFrameMetricCapacity = 64;
    private const int TriggeredTraceFrames = 8;
    private const int TriggeredTraceLimit = 8;
    private static readonly List<Counter> Counters = new List<Counter>();
    private static readonly float[] Frames = new float[Capacity];
    private static readonly float[] RestaurantFrames = new float[RestaurantFrameCapacity];
    private static readonly FrameMetric[] RestaurantFrameMetrics = new FrameMetric[RestaurantFrameMetricCapacity];
    private static readonly string[] Prefixes = { "Restaurant.", "CustomerController.", "StaffGroup.", "CleanerAction.", "EnhancementFairy.",
        "PopupStore.", "Panda.", "TokenExchangeView.", "UIGacha." };
    private static readonly string[] Requested = {
        "Main Thread", "Render Thread", "PlayerLoop", "EditorLoop", "GC Allocated In Frame",
        "GC Used Memory", "Total Used Memory", "Batches Count", "SetPass Calls Count", "Draw Calls Count",
        "Canvas.BuildBatch", "Canvas.SendWillRenderCanvases", "UI.Layout", "UI.Render", "Canvas.UpdateBatches",
        "ParticleSystem.Update", "Render.TransparentGeometry", "UpdateRendererBoundingVolumes",
        "Gfx.WaitForPresentOnGfxThread", "WaitForTargetFPS", "Gfx.WaitForGfxCommandsFromMainThread",
        "BehaviourUpdate", "Update.ScriptRunBehaviourUpdate", "LateBehaviourUpdate", "Physics2D.Simulate",
        "Camera.Render", "RenderPipelineManager.DoRenderLoop_Internal", "GC.Collect"
    };
    private static Report _report;
    private static CustomerPartyOwnedMemory _memory;
    private static CustomerController _customers;
    private static CameraController _camera;
    private static UIMainCanvas _canvas;
    private static MobileUINavigation _nav;
    private static EnhancementFairyHabitat _fairies;
    private static ObjectPoolManager _pool;
    private static PopupStoreAccessReviewOwner _shop;
    private static double _nextPoll;
    private static double _nextRestaurantCall;
    private static bool _running, _stopping, _profiling;
    private static int _created, _guided;
    private static Row _row;
    private static int _frameCount, _gc;
    private static int _restaurantFrameCount;
    private static double _last, _start;
    private static int _lastGc0;
    private static long _lastAllocatedBytes;
    private static int _frameMetricWrite, _frameMetricCount;
    private static int _pendingSpikeIndex = -1;
    private static int _triggeredTraceRemaining, _triggeredTraceCount, _triggeredTraceStart;
    private static int _postTraceFrames;
    private static string _triggeredTracePhase;
    private static int _triggeredTraceFrame;
    private static IDisposable _albumLocaleScope;

    [Serializable]
    private class Progress
    {
        public string id, startedUtc, status, scene, phase, utc;
        public int frame;
    }

    [Serializable]
    private sealed class Report : Progress
    {
        public string mode, scenario, catalogs, requestedLanguage, renderedLanguage, gameViewSize;
        public bool originalBackground, backgroundApplied, restored, displayRestored, sdk, login, offline, ads, iap;
        public int targetFps, vsync, queueLimit, width, height;
        public List<string> errors = new List<string>(), unavailable = new List<string>(), available = new List<string>();
        public List<string> limitations = new List<string>();
        public List<Row> rows = new List<Row>();
        public List<Trace> traces = new List<Trace>();
        public List<BookCost> bookCosts = new List<BookCost>();
        public List<TimelinePoint> timeline = new List<TimelinePoint>();
        public List<FrameSpike> frameSpikes = new List<FrameSpike>();
        public Aggregate aggregate;
    }

    [Serializable]
    private sealed class AlbumCaptureConfig
    {
        public int width, height;
        public string language;
    }

    [Serializable]
    private sealed class AlbumDisplayCheckpoint
    {
        public string group, originalSize, expectedSize, addedSize;
        public string[] originalSizes;
        public int gameViewInstanceId, originalIndex, expectedIndex, originalCount;
        public Vector2 scale, translation;
        public float defaultScale;
    }

    [Serializable]
    private sealed class AlbumInspection
    {
        public string capturedUtc, source, startRefusal, qaRefusal, lastOperation;
        public bool isPlaying, isPlayingOrWillChangePlaymode, isPaused, isCompiling, isUpdating;
        public bool scriptCompilationFailed, sdkInitialized, sdkLoggedIn, backendOwnerPresent;
        public bool backendOfflineOwner, gamerIdPresent, bootstrapActive, bootstrapPerformance, bootstrapLifecycle;
        public bool manualSession, accountSafetyArmed, apProtectionRequired, prefabStageOpen, hasDirtyScene;
        public bool testRunnerActive, popupRequestPending, lifecycleRequestPending;
        public int sceneCount;
    }

    [Serializable]
    private sealed class BookCost
    {
        public string phase, name;
        public int calls;
        public double ms, peak;
        public long bytes;
    }

    [Serializable]
    private sealed class Row
    {
        public string name;
        public int frames, over16, over33, over50, over100, collections, operations, minTeams, maxTeams, minFairies, maxFairies;
        public int recorders, newRecorders;
        public int diagnosticFrames;
        public long instrumentationManagedBytes, instrumentationAllocatedBytes;
        public double seconds, average, p95, p99, max;
        public Snapshot before, after;
        public List<Metric> counters = new List<Metric>();
    }

    [Serializable]
    private sealed class Snapshot
    {
        public int objects, activeObjects, tweens, tweenComponents, ownedTweens, tweenCallbacks, tweenQueuedSequences;
        public int tweenWaitComponents, activeTweenWaits, tweenWaitPool, tweenSequences;
        public int customers, activeCustomers, staff, staffFloor1, staffFloor2, teams, waiting, fairies, fairyPool, births;
        public int customerPool, smokePool, uiPool, coins, garbage, callsCreated, guides, visits;
        public int particleObjects, activeParticleObjects, uiObjects, activeUiObjects;
        public int delegateSubscriptions, duplicateSubscriptions, poolTotal, poolActive, poolWaiting;
        public long managedBytes, managedReservedBytes, totalUsedBytes, totalReservedBytes, totalAllocatedBytes;
        public int gc0, gc1, gc2;
        public double measurementMs;
        public long measurementAllocatedBytes;
        public int gachaSlots, customerSlots, statusSlots, previewSlots, activeSlots;
        public List<TweenTypeStat> tweenTypes = new List<TweenTypeStat>();
        public List<TweenOwnerStat> tweenOwners = new List<TweenOwnerStat>();
        public List<PoolStat> pools = new List<PoolStat>();
    }

    [Serializable]
    private sealed class TweenTypeStat
    {
        public string type;
        public int total, active, owned, callbacks, queuedSequences;
    }

    [Serializable]
    private sealed class TweenOwnerStat
    {
        public string type, owner;
        public int instanceId, total, active;
    }

    [Serializable]
    private sealed class PoolStat
    {
        public string name;
        public int total, active, waiting;
    }

    [Serializable]
    private sealed class TimelinePoint
    {
        public string phase, utc;
        public double elapsedSeconds;
        public Snapshot snapshot;
    }

    [Serializable]
    private sealed class FrameSpike
    {
        public string phase;
        public int frame, gcCollections;
        public double frameMs, elapsedSeconds, gcAllocatedBytes, gcCollectMs, canvasBuildBatchMs, uiLayoutMs,
            behaviourUpdateMs, particleUpdateMs;
        public long allocatedDeltaBytes;
        public bool gcAllocatedValid, gcCollectValid, canvasBuildBatchValid, uiLayoutValid,
            behaviourUpdateValid, particleUpdateValid;
        public FrameMetric previous, trigger, following;
    }

    [Serializable]
    private struct FrameMetric
    {
        public int frame;
        public bool mainThreadValid, playerLoopValid, gcAllocatedValid, gcCollectValid, canvasBuildBatchValid,
            uiLayoutValid, behaviourUpdateValid, particleUpdateValid, mainDispatcherValid, kitchenUpdateValid,
            tweenUpdateValid, customerUpdateValid, cookEventValid, customerEventValid, cleanEventValid,
            moneyEventValid, tableUpdateValid;
        public double frameMs, gcAllocatedBytes, gcCollectMs, canvasBuildBatchMs,
            uiLayoutMs, behaviourUpdateMs, particleUpdateMs, mainThreadMs, playerLoopMs,
            mainDispatcherMs, kitchenUpdateMs, tweenUpdateMs, customerUpdateMs,
            cookEventMs, customerEventMs, cleanEventMs, moneyEventMs, tableUpdateMs;
        public long allocatedDeltaBytes;
    }

    [Serializable]
    private sealed class Aggregate
    {
        public int frames, diagnosticFrames, over16, over33, over50, over100, gcCollections;
        public double seconds, average, p95, p99, max;
        public long managedGrowthBytes, allocatedGrowthBytes;
        public int objectGrowth, tweenComponentGrowth, guidedGrowth, visitGrowth;
    }

    [Serializable]
    private sealed class Metric
    {
        public string name, unit;
        public int samples;
        public double avg, peak;
    }

    private sealed class Counter
    {
        internal string name;
        internal ProfilerRecorder recorder;
        internal int sampleCount;
        internal bool saturated;
    }

    [Serializable]
    private sealed class Trace
    {
        public string phase;
        public int frames;
        public List<Cost> markers = new List<Cost>();
    }

    [Serializable]
    private sealed class Cost
    {
        public string marker;
        public double selfMs;
        public long bytes;
        public int allocations;
    }

    static PerformanceVerification()
    {
        EditorApplication.update += Poll;
        EditorApplication.playModeStateChanged += OnPlay;
        if (CustomerPartyManualPlayBootstrap.Performance && File.Exists(Dir + "result.json"))
        {
            var prior = JsonUtility.FromJson<Report>(File.ReadAllText(Dir + "result.json"));
            if (prior != null && prior.id == SessionState.GetString(Key, ""))
            {
                NormalizeReport(prior);
                _report = prior;
            }
        }
    }

    private static void Poll()
    {
        if (_stopping || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        if (_report != null && EditorApplication.isPlaying && CustomerPartyManualPlayBootstrap.Performance)
        {
            if (Input.GetKeyDown(KeyCode.Escape)) { Stop("INTERRUPTED"); return; }
            if (EditorApplication.timeSinceStartup < _nextPoll) return;
            _nextPoll = EditorApplication.timeSinceStartup + 1;
            if (EditorApplication.isPaused) return;
            try
            {
                CheckFence();
                if (_running) return;
                if (_report.status != "STARTING") { Stop("INTERRUPTED"); return; }
                if (!_report.backgroundApplied || !ObjectPoolManager.ExistingInstance) return;
                if (!QAExecutionSafety.CanRun(true, out string reason)
                    || !QAExecutionSafety.TryGetMemorySession(out _memory, out reason))
                    throw new InvalidOperationException(reason);
                _pool = ObjectPoolManager.ExistingInstance;
                _running = true;
                _report.status = "RUNNING";
                _report.offline = true;
                _pool.StartCoroutine(Drive(Run(), true));
            }
            catch (Exception e) { _report.errors.Add(e.ToString()); Stop("FAIL"); }
            return;
        }
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.timeSinceStartup < _nextPoll) return;
        _nextPoll = EditorApplication.timeSinceStartup + 1;
        string liveRun=null;
        bool existing=File.Exists(Root+"request.txt");
        if(!existing && _report!=null) return;
        string request=existing ? File.ReadAllText(Root+"request.txt").Trim() : PandaFinish20.Poll(out liveRun);
        if (request==null) return;
        if (request == "album-inspect")
        {
            File.Delete(Root + "request.txt");
            InspectAlbumSafety();
            return;
        }
        if (request != "run" && request != "fairies" && request != "empty"
            && request != "album-core-before"
            && request != "album-views-before"
            && request != "album-floor-before"
            && request != "album-static-before"
            && request != "album-core-after"
            && request != "album-views-after"
            && request != "album-floor-after"
            && request != "album-static-after"
            && request != "jane-before" && request != "jane-after"
            && request != "book-before" && request != "book-after" && request != "book-first"
            && request != "popup-trace" && request != "popup-smoke"
            && request != "popup-before" && request != "popup-after"
            && request != "restaurant-smoke" && request != "restaurant-before"
            && request != "restaurant-after") return;
        if(existing) File.Delete(Root + "request.txt");
        SessionState.SetString(ModeKey, request);
        Directory.CreateDirectory(Dir);
        _report = new Report {
            id = liveRun ?? Guid.NewGuid().ToString("N"), startedUtc = DateTime.UtcNow.ToString("O"), status = "STARTING",
            mode = request,
            scenario = RestaurantMode
                ? "Stage1 Floor1/Floor2 restaurant operation; excluded Floor3, fairies and popup store"
                : PopupMode
                    ? "Stage1 popup first entry, ten reentries, operation, result and exit"
                    : string.Empty
        };
        _restaurantFrameCount = 0;
        _created = _guided = 0;
        _pendingSpikeIndex = -1;
        _triggeredTraceRemaining = _triggeredTraceCount = 0;
        _postTraceFrames = 0;
        _triggeredTraceStart = 0;
        _triggeredTracePhase = string.Empty;
        _frameMetricWrite = _frameMetricCount = 0;
        Array.Clear(RestaurantFrameMetrics, 0, RestaurantFrameMetrics.Length);
        _nextRestaurantCall = 0;
        if (RestaurantMode)
            _report.limitations.Add("Unity public APIs do not expose a global active coroutine count; targeted lifecycle regressions cover coroutine cancellation.");
        else if (PopupMode)
            _report.limitations.Add("Popup first entry is measured once per Play session; repeat entry uses ten close/reopen operations in that same session.");
        if (!CustomerPartyStage1Preview.CanStart(out var refusal) || EditorUtility.scriptCompilationFailed
            || EditorAccountSafety.IsArmed || CustomerPartyManualPlayBootstrap.Lifecycle || CustomerPartyManualPlayBootstrap.Performance
            || SessionState.GetBool(CustomerPartyManualPlayBootstrap.SessionKey, false)
            || PrefabStageUtility.GetCurrentPrefabStage() != null || SceneManager.sceneCount != 1
            || SceneManager.GetActiveScene().isDirty || File.Exists("Temp/PopupStoreVerification/request.txt")
            || File.Exists("Temp/LifecycleVerification/request.txt"))
        {
            _report.status = "NOT RUN";
            _report.errors.Add(refusal ?? "Unsafe workspace or active review");
            Save();
            SessionState.EraseString(ModeKey);
            _report = null;
            return;
        }
        if (AlbumMode && !TryPrepareAlbumDisplay(out string displayReason))
        {
            _report.status = "NOT RUN";
            _report.errors.Add(displayReason);
            Save();
            SessionState.EraseString(ModeKey);
            _report = null;
            return;
        }
        _report.displayRestored = string.IsNullOrEmpty(SessionState.GetString(AlbumDisplayKey, ""));
        Save();
        SessionState.SetString(Key, _report.id);
        CustomerPartyStage1Preview.StartPerformance(request != "empty" && !RestaurantMode && !request.StartsWith("jane-", StringComparison.Ordinal) && (!AlbumMode || request.StartsWith("album-floor-", StringComparison.Ordinal)));
    }

    private static void InspectAlbumSafety()
    {
        var inspection = new AlbumInspection
        {
            capturedUtc = DateTime.UtcNow.ToString("O"),
            source = "PerformanceVerification album-inspect; read-only",
            isPlaying = EditorApplication.isPlaying,
            isPlayingOrWillChangePlaymode = EditorApplication.isPlayingOrWillChangePlaymode,
            isPaused = EditorApplication.isPaused,
            isCompiling = EditorApplication.isCompiling,
            isUpdating = EditorApplication.isUpdating,
            scriptCompilationFailed = EditorUtility.scriptCompilationFailed,
            sdkInitialized = BackEnd.Backend.IsInitialized,
            sdkLoggedIn = BackEnd.Backend.IsLogin,
            gamerIdPresent = !string.IsNullOrEmpty(UserInfo.GamerId),
            bootstrapActive = CustomerPartyManualPlayBootstrap.Active,
            bootstrapPerformance = CustomerPartyManualPlayBootstrap.Performance,
            bootstrapLifecycle = CustomerPartyManualPlayBootstrap.Lifecycle,
            manualSession = SessionState.GetBool(CustomerPartyManualPlayBootstrap.SessionKey, false),
            accountSafetyArmed = EditorAccountSafety.IsArmed,
            apProtectionRequired = CustomerPartyManualPlayBootstrap.ApProtectionRequired,
            prefabStageOpen = PrefabStageUtility.GetCurrentPrefabStage() != null,
            sceneCount = SceneManager.sceneCount,
            hasDirtyScene = Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty),
            popupRequestPending = File.Exists("Temp/PopupStoreVerification/request.txt"),
            lifecycleRequestPending = File.Exists("Temp/LifecycleVerification/request.txt"),
            lastOperation = CustomerPartyManualPlayBootstrap.ApExternalLastBlockedOperation
        };
        var owner = Muks.BackEnd.BackendManager.ExistingInstance;
        inspection.backendOwnerPresent = owner != null;
        inspection.backendOfflineOwner = owner != null && owner.IsEditorOfflineOwner;
        CustomerPartyStage1Preview.CanStart(out inspection.startRefusal);
        QAExecutionSafety.CanRun(false, out inspection.qaRefusal);
        var method = typeof(UnityEditor.TestTools.TestRunner.Api.TestRunnerApi).GetMethod(
            "IsRunActive", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        inspection.testRunnerActive = method != null && (bool)method.Invoke(null, null);
        Directory.CreateDirectory(Root);
        File.WriteAllText(Root + "album-inspection.json", JsonUtility.ToJson(inspection, true));
    }

    private static bool TryReadAlbumCaptureConfig(out AlbumCaptureConfig config, out string reason)
    {
        config = null;
        reason = null;
        if (!File.Exists(AlbumConfigPath)) return true;
        try
        {
            config = JsonUtility.FromJson<AlbumCaptureConfig>(File.ReadAllText(AlbumConfigPath));
            string requestedLanguage = config?.language;
            if (config == null || config.width <= 0 || config.height <= 0
                || string.IsNullOrWhiteSpace(requestedLanguage)
                || PandaLocale.Languages.All(language => !string.Equals(
                    language.Code, requestedLanguage, StringComparison.Ordinal)))
                throw new InvalidDataException("Invalid album capture config.");
            return true;
        }
        catch (Exception error)
        {
            config = null;
            reason = "Album capture config failed: " + error.GetType().Name;
            return false;
        }
    }

    private static bool TryPrepareAlbumDisplay(out string reason)
    {
        reason = null;
        if (!TryReadAlbumCaptureConfig(out AlbumCaptureConfig config, out reason) || config == null)
            return reason == null;
        if (!string.IsNullOrEmpty(SessionState.GetString(AlbumDisplayKey, "")))
        {
            reason = "Previous GameView capture checkpoint is unresolved.";
            return false;
        }

        Type gameType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView", true);
        var views = Resources.FindObjectsOfTypeAll(gameType).OfType<EditorWindow>()
            .Where(view => view).ToArray();
        if (views.Length != 1)
        {
            reason = "Exactly one existing GameView is required; no window will be created or focused.";
            return false;
        }

        EditorWindow game = views[0];
        var editorAssembly = typeof(EditorWindow).Assembly;
        Type sizesType = editorAssembly.GetType("UnityEditor.GameViewSizes", true);
        object sizes = typeof(ScriptableSingleton<>).MakeGenericType(sizesType)
            .GetProperty("instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
            .GetValue(null);
        object groupType = sizesType.GetProperty("currentGroupType",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(sizes);
        object group = sizesType.GetMethod("GetGroup",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(sizes, new[] { groupType });
        Type groupClass = group.GetType();
        MethodInfo getSize = NeedAlbumMethod(groupClass, "GetGameViewSize", typeof(int));
        MethodInfo getCount = NeedAlbumMethod(groupClass, "GetTotalCount");
        MethodInfo addSize = NeedAlbumMethod(groupClass, "AddCustomSize",
            editorAssembly.GetType("UnityEditor.GameViewSize", true));
        MethodInfo selectSize = NeedAlbumMethod(gameType, "SizeSelectionCallback", typeof(int), typeof(object));
        PropertyInfo selected = NeedAlbumProperty(gameType, "selectedSizeIndex");
        PropertyInfo targetSize = NeedAlbumProperty(gameType, "targetRenderSize");
        FieldInfo zoomField = gameType.GetField("m_ZoomArea",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        FieldInfo defaultScale = gameType.GetField("m_defaultScale",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (zoomField == null || defaultScale == null)
        {
            reason = "GameView zoom state is unavailable; capture cannot preserve the current view.";
            return false;
        }

        int count = (int)getCount.Invoke(group, null);
        int originalIndex = (int)selected.GetValue(game);
        object original = getSize.Invoke(group, new object[] { originalIndex });
        object zoom = zoomField.GetValue(game);
        var checkpoint = new AlbumDisplayCheckpoint
        {
            group = groupType.ToString(),
            gameViewInstanceId = game.GetInstanceID(),
            originalIndex = originalIndex,
            originalSize = AlbumSizeDescription(original),
            originalCount = count,
            originalSizes = Enumerable.Range(0, count)
                .Select(index => AlbumSizeDescription(getSize.Invoke(group, new object[] { index }))).ToArray(),
            scale = (Vector2)NeedAlbumProperty(zoom.GetType(), "scale").GetValue(zoom),
            translation = (Vector2)NeedAlbumProperty(zoom.GetType(), "translation").GetValue(zoom),
            defaultScale = (float)defaultScale.GetValue(game)
        };

        int expectedIndex = -1;
        for (int index = 0; index < count; index++)
        {
            object size = getSize.Invoke(group, new object[] { index });
            Type sizeType = size.GetType();
            if (Convert.ToInt32(sizeType.GetProperty("sizeType",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(size)) == 1
                && (int)sizeType.GetProperty("width",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(size) == config.width
                && (int)sizeType.GetProperty("height",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(size) == config.height)
            {
                expectedIndex = index;
                break;
            }
        }

        object added = null;
        try
        {
            if (expectedIndex < 0)
            {
                Type sizeType = editorAssembly.GetType("UnityEditor.GameViewSize", true);
                object fixedType = Enum.ToObject(editorAssembly.GetType("UnityEditor.GameViewSizeType", true), 1);
                added = Activator.CreateInstance(sizeType, fixedType, config.width, config.height,
                    "Panda QA " + config.width + "x" + config.height);
                addSize.Invoke(group, new[] { added });
                expectedIndex = (int)getCount.Invoke(group, null) - 1;
                if (!ReferenceEquals(getSize.Invoke(group, new object[] { expectedIndex }), added))
                    throw new InvalidOperationException("Custom GameView size was not appended as expected.");
                checkpoint.addedSize = AlbumSizeDescription(added);
            }

            selectSize.Invoke(game, new object[] { expectedIndex, null });
            checkpoint.expectedIndex = expectedIndex;
            checkpoint.expectedSize = AlbumSizeDescription(getSize.Invoke(group, new object[] { expectedIndex }));
            var target = (Vector2)targetSize.GetValue(game);
            if (Mathf.RoundToInt(target.x) != config.width || Mathf.RoundToInt(target.y) != config.height)
                throw new InvalidOperationException("GameView did not expose the requested fixed dimensions.");
            SessionState.SetString(AlbumDisplayKey, JsonUtility.ToJson(checkpoint));
            game.Repaint();
            _report.gameViewSize = config.width + "x" + config.height;
            return true;
        }
        catch (Exception error)
        {
            try
            {
                selectSize.Invoke(game, new object[] { originalIndex, null });
                if (added != null)
                    NeedAlbumMethod(groupClass, "RemoveCustomSize", typeof(int))
                        .Invoke(group, new object[] { expectedIndex });
            }
            catch (Exception restoreError)
            {
                _report.errors.Add("GameView preparation rollback failed: " + restoreError.Message);
            }
            reason = "GameView preparation failed: " + error.GetType().Name + " / " + error.Message;
            return false;
        }
    }

    private static bool RestoreAlbumDisplay()
    {
        string checkpointJson = SessionState.GetString(AlbumDisplayKey, "");
        if (string.IsNullOrEmpty(checkpointJson)) return true;
        AlbumDisplayCheckpoint checkpoint = JsonUtility.FromJson<AlbumDisplayCheckpoint>(checkpointJson);
        if (checkpoint == null)
        {
            _report.errors.Add("GameView checkpoint could not be read.");
            return false;
        }

        try
        {
            Type gameType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView", true);
            EditorWindow game = Resources.FindObjectsOfTypeAll(gameType).OfType<EditorWindow>()
                .FirstOrDefault(view => view && view.GetInstanceID() == checkpoint.gameViewInstanceId);
            if (game == null) throw new InvalidOperationException("Original GameView no longer exists.");
            var editorAssembly = typeof(EditorWindow).Assembly;
            Type sizesType = editorAssembly.GetType("UnityEditor.GameViewSizes", true);
            object sizes = typeof(ScriptableSingleton<>).MakeGenericType(sizesType)
                .GetProperty("instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
                .GetValue(null);
            object groupType = sizesType.GetProperty("currentGroupType",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(sizes);
            if (!string.Equals(checkpoint.group, groupType.ToString(), StringComparison.Ordinal))
                throw new InvalidOperationException("GameView platform group changed.");
            object group = sizesType.GetMethod("GetGroup",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(sizes, new[] { groupType });
            Type groupClass = group.GetType();
            MethodInfo getSize = NeedAlbumMethod(groupClass, "GetGameViewSize", typeof(int));
            MethodInfo getCount = NeedAlbumMethod(groupClass, "GetTotalCount");
            MethodInfo selectSize = NeedAlbumMethod(gameType, "SizeSelectionCallback", typeof(int), typeof(object));
            PropertyInfo selected = NeedAlbumProperty(gameType, "selectedSizeIndex");
            int currentIndex = (int)selected.GetValue(game);
            string currentSize = AlbumSizeDescription(getSize.Invoke(group, new object[] { currentIndex }));
            if (currentIndex != checkpoint.expectedIndex || currentSize != checkpoint.expectedSize)
                throw new InvalidOperationException("GameView selection changed during capture; the user's new selection was preserved.");

            selectSize.Invoke(game, new object[] { checkpoint.originalIndex, null });
            if (!string.IsNullOrEmpty(checkpoint.addedSize))
            {
                if (AlbumSizeDescription(getSize.Invoke(group, new object[] { checkpoint.expectedIndex }))
                    != checkpoint.addedSize)
                    throw new InvalidOperationException("Owned temporary GameView size changed.");
                NeedAlbumMethod(groupClass, "RemoveCustomSize", typeof(int))
                    .Invoke(group, new object[] { checkpoint.expectedIndex });
            }

            FieldInfo zoomField = gameType.GetField("m_ZoomArea",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo defaultScale = gameType.GetField("m_defaultScale",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            object zoom = zoomField.GetValue(game);
            NeedAlbumMethod(zoom.GetType(), "SetTransform", typeof(Vector2), typeof(Vector2))
                .Invoke(zoom, new object[] { checkpoint.translation, checkpoint.scale });
            defaultScale.SetValue(game, checkpoint.defaultScale);
            game.Repaint();

            int count = (int)getCount.Invoke(group, null);
            string[] sizesAfter = Enumerable.Range(0, count)
                .Select(index => AlbumSizeDescription(getSize.Invoke(group, new object[] { index }))).ToArray();
            bool restored = count == checkpoint.originalCount
                && sizesAfter.SequenceEqual(checkpoint.originalSizes)
                && (int)selected.GetValue(game) == checkpoint.originalIndex
                && AlbumSizeDescription(getSize.Invoke(group, new object[] { checkpoint.originalIndex }))
                    == checkpoint.originalSize;
            if (!restored) throw new InvalidOperationException("Original GameView structure or selection was not restored.");
            SessionState.EraseString(AlbumDisplayKey);
            return true;
        }
        catch (Exception error)
        {
            _report.errors.Add("GameView restore failed: " + error.GetType().Name + " / " + error.Message);
            return false;
        }
    }

    private static string AlbumSizeDescription(object size)
    {
        Type type = size.GetType();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        return type.GetProperty("sizeType", flags).GetValue(size) + "|"
            + type.GetProperty("width", flags).GetValue(size) + "|"
            + type.GetProperty("height", flags).GetValue(size) + "|"
            + type.GetProperty("baseText", flags).GetValue(size);
    }

    private static MethodInfo NeedAlbumMethod(Type type, string name, params Type[] arguments)
        => type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, arguments, null) ?? throw new MissingMethodException(type.FullName, name);

    private static PropertyInfo NeedAlbumProperty(Type type, string name)
        => type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new MissingMemberException(type.FullName, name);

    internal static void BeforeAwake()
    {
        if (_report == null || _report.status != "STARTING" || !CustomerPartyManualPlayBootstrap.BlockExternalStartup)
            throw new InvalidOperationException("Missing performance session.");
        if (TryReadAlbumCaptureConfig(out AlbumCaptureConfig config, out string configReason) && config != null
            && AlbumMode)
        {
            _albumLocaleScope = PandaLocale.BeginPreview(
                config.language, new PandaLocale.MemoryPreferenceStore());
            _report.requestedLanguage = config.language;
            _report.renderedLanguage = PandaLocale.Current;
        }
        else if (configReason != null)
        {
            throw new InvalidDataException(configReason);
        }
        _report.scene = SceneManager.GetActiveScene().path;
        _report.originalBackground = Application.runInBackground;
        Application.runInBackground = true;
        _report.backgroundApplied = true;
        if (BookMode) BookSample.Record = RecordBook;
        Application.logMessageReceived += Log;
        Save();
    }

    private static void CheckFence()
    {
        _report.sdk |= BackEnd.Backend.IsInitialized;
        _report.login |= BackEnd.Backend.IsLogin;
        _report.ads |= LevelPlayBoot.Instance || AdManager.HasInstance;
        _report.iap |= IAPManager.Instance;
        if (_report.sdk || _report.login || _report.ads || _report.iap || !CustomerPartyManualPlayBootstrap.BlockExternalStartup
            || (_running && (!CustomerPartyManualPlayBootstrap.Active || _pool == null || !_memory.LoggedIn
                || !ReferenceEquals(_memory.Owner, Muks.BackEnd.BackendManager.ExistingInstance) || !_memory.Owner.IsEditorOfflineOwner)))
            throw new InvalidOperationException("Offline owner or SDK fence lost.");
    }

    private static void Log(string message, string stack, LogType type)
    {
        if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
        if (_report.errors.Count < 30 && !_report.errors.Contains(message)) _report.errors.Add(message);
    }

    private static void Stop(string status)
    {
        if (_stopping) return;
        if (RestaurantMode && status == "FINISHING")
        {
            if (_triggeredTraceRemaining > 0)
                FinishTriggeredTrace();
            FinalizeRestaurantMetrics();
        }
        _stopping = true;
        _report.status = status;
        if (_report.id == SessionState.GetString(Key, "")) CustomerPartyStage1Preview.StopManual();
    }

    private static void OnPlay(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.ExitingPlayMode || _report == null || SessionState.GetString(Key, "") != _report.id) return;
        if (!_stopping) _report.status = "INTERRUPTED";
        _stopping = true;
        Application.logMessageReceived -= Log;
        if (BookMode)
        {
            BookSample.Record = null;
            Canvas.preWillRenderCanvases -= BeforeCanvas;
            Canvas.willRenderCanvases -= AfterCanvas;
        }
        if (_albumLocaleScope != null)
        {
            try
            {
                _albumLocaleScope.Dispose();
            }
            catch (InvalidOperationException error)
            {
                _report.errors.Add("Locale preview restore failed: " + error.Message);
            }
            _albumLocaleScope = null;
        }
        _report.displayRestored = RestoreAlbumDisplay();
        if (_report.backgroundApplied) Application.runInBackground = _report.originalBackground;
        if (_profiling) ProfilerDriver.enabled = false;
        if (_customers) { _customers.OnAddCustomerHandler -= Created; _customers.OnGuideCustomerHandler -= Guided; }
        foreach (var c in Counters) c.recorder.Dispose();
        Counters.Clear();
        _shop?.Dispose();
        _shop = null;
        Save();
    }

    internal static void Restored(bool matches)
    {
        try
        {
            if (_report == null) return;
            _report.restored = matches && _report.displayRestored && !Muks.BackEnd.BackendManager.ExistingInstance
                && (!_report.backgroundApplied || Application.runInBackground == _report.originalBackground);
            if (_report.status == "FINISHING") _report.status = !_report.restored ? "FAIL"
                : _report.errors.Count > 0 || _report.unavailable.Count > 0 ? "PARTIAL" : "COMPLETE";
            else if (_report.status == "STARTING" || _report.status == "RUNNING") _report.status = "INTERRUPTED";
            if (AlbumMode && _report.restored
                && (_report.status == "COMPLETE" || _report.status == "PARTIAL"))
            {
                try
                {
                    PublishAlbumEvidence();
                }
                catch (Exception error)
                {
                    _report.errors.Add("Album publish staging failed: " + error.Message);
                    _report.status = "FAIL";
                }
            }
            Save();
            if (BookMode && _report.restored && (_report.status == "COMPLETE" || _report.status == "PARTIAL"))
                File.Copy(Dir + "result.json", Dir + (Mode == "book-first" ? _report.id : Mode.Substring(5)) + ".json", true);
            if (RestaurantMode && _report.restored && (_report.status == "COMPLETE" || _report.status == "PARTIAL"))
            {
                File.Copy(Dir + "result.json", Dir + RestaurantPhase + ".json", true);
                WriteRestaurantArtifacts();
                ArchiveRestaurantRun();
            }
            if (PopupMode && _report.restored && (_report.status == "COMPLETE" || _report.status == "PARTIAL"))
            {
                File.Copy(Dir + "result.json", Dir + PopupPhase + ".json", true);
                WritePopupComparison();
                ArchivePopupRun();
            }
        }
        finally
        {
            SessionState.EraseString(Key);
            SessionState.EraseString(ModeKey);
            _report = null;
            _running = _stopping = _profiling = false;
        }
    }

    [Serializable]
    private sealed class PublishedAlbumEvidence
    {
        public string id, path, screen, resolution, requestedLanguage, renderedLanguage, capturedUtc, sha256, status;
        public long bytes;
        public int width, height;
    }

    private static void PublishAlbumEvidence()
    {
        string sourceDirectory = AlbumFolder;
        string capturePath = Path.Combine(sourceDirectory, "capture.csv");
        if (!File.Exists(capturePath))
            throw new FileNotFoundException("Album capture index is missing.", capturePath);

        string phase = Mode.EndsWith("-after", StringComparison.Ordinal) ? "after" : "before";
        string destinationRoot = Path.GetFullPath(Path.Combine(AlbumPublishRoot, phase));
        Directory.CreateDirectory(destinationRoot);
        var published = new List<PublishedAlbumEvidence>();
        var copied = new HashSet<string>(StringComparer.Ordinal);
        foreach (string line in File.ReadAllLines(capturePath).Skip(1))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            string[] fields = line.Split(',');
            if (fields.Length < 7 || fields[1] != "PLAY" && fields[1] != "STATIC_PREVIEW")
                continue;
            if (!int.TryParse(fields[3], out int width) || !int.TryParse(fields[4], out int height))
                throw new InvalidDataException("Invalid album capture dimensions: " + fields[0]);
            string screen = fields[0];
            string requestedLanguage = fields[5];
            string renderedLanguage = fields[6];
            string finalName = screen + "_" + width + "x" + height + "__"
                + requestedLanguage + "_" + phase + ".png";
            var candidates = new List<string> { Path.Combine(sourceDirectory, finalName) };
            if (fields[1] == "PLAY")
            {
                foreach (int sample in new[] { 0, 1, 4, 7, 8 })
                    candidates.Add(Path.Combine(sourceDirectory, screen + "_trace" + sample + ".png"));
            }
            string relativeFolder = Path.Combine(screen, width + "x" + height, requestedLanguage);
            foreach (string source in candidates)
            {
                if (!File.Exists(source)) continue;
                string fileName = Path.GetFileName(source);
                string destination = Path.Combine(destinationRoot, relativeFolder, fileName);
                string relativePath = Path.GetRelativePath(Path.GetFullPath("Review/" + AlbumCorrelationId + "/publish"), destination)
                    .Replace('\\', '/');
                if (!copied.Add(relativePath)) continue;
                byte[] bytes = File.ReadAllBytes(source);
                if (!TryReadPng(bytes, width, height, out int pngWidth, out int pngHeight)
                    || bytes.LongLength > AlbumPublishFileLimit)
                    throw new InvalidDataException("PNG rejected for publish: " + fileName);
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.Copy(source, destination, true);
                string sha256;
                using (var hash = SHA256.Create())
                    sha256 = BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                published.Add(new PublishedAlbumEvidence
                {
                    id = "R16-" + sha256.Substring(0, 16),
                    path = relativePath,
                    screen = screen,
                    resolution = width + "x" + height,
                    requestedLanguage = requestedLanguage,
                    renderedLanguage = renderedLanguage,
                    width = pngWidth,
                    height = pngHeight,
                    bytes = bytes.LongLength,
                    sha256 = sha256,
                    capturedUtc = new FileInfo(source).LastWriteTimeUtc.ToString("O"),
                    status = requestedLanguage == renderedLanguage ? "READY" : "REVIEW"
                });
            }
        }
        if (published.Count == 0)
            throw new InvalidOperationException("No valid album PNG was available for publish staging.");

        string publishRoot = Path.GetFullPath("Review/" + AlbumCorrelationId + "/publish");
        using (var writer = new StreamWriter(Path.Combine(publishRoot, "manifest.csv")))
        {
            writer.WriteLine("evidenceId,path,kind,platform,environment,sourceVersion,featureId,testId,runId,screen,resolution,requestedLanguage,renderedLanguage,width,height,capturedUtc,bytes,sha256,status,notes");
            foreach (PublishedAlbumEvidence item in published)
                writer.WriteLine(string.Join(",", item.id, item.path, "png", "Unity2D",
                    "Original Stage1 memory Play", "current-source", "unity.uiux.panda.067",
                    "album-" + phase, _report.id, item.screen, item.resolution, item.requestedLanguage,
                    item.renderedLanguage, item.width, item.height, item.capturedUtc, item.bytes, item.sha256,
                    item.status, "Git-ready actual capture"));
        }

        var links = published
            .GroupBy(item => item.screen, StringComparer.Ordinal)
            .Select(group => group.OrderBy(item => item.path.EndsWith("_trace8.png",
                StringComparison.Ordinal) ? 0 : 1).ThenBy(item => item.path, StringComparer.Ordinal).First())
            .Take(43);
        var review = new List<string>
        {
            "# Panda Restaurant R16 UI Before evidence",
            "",
            "- correlation_id: `" + AlbumCorrelationId + "`",
            "- source: current Unity source; final HEAD is filled by the publish script",
            "- runId: `" + _report.id + "`",
            "- result: `" + _report.status + "` / restored=`" + _report.restored + "`",
            "- publish files: " + published.Count,
            "",
            "## Representative captures",
            ""
        };
        foreach (PublishedAlbumEvidence item in links)
            review.Add("![" + item.screen + "](" + item.path + ")");
        review.AddRange(new[]
        {
            "",
            "## Index",
            "",
            "- [manifest.csv](manifest.csv)",
            "- All images preserve actual PNG dimensions; manifest contains byte size and SHA-256."
        });
        File.WriteAllLines(Path.Combine(publishRoot, "Review.md"), review);
    }

    private static bool TryReadPng(byte[] bytes, int expectedWidth, int expectedHeight,
        out int width, out int height)
    {
        width = height = 0;
        if (bytes == null || bytes.Length < 24
            || bytes[0] != 137 || bytes[1] != 80 || bytes[2] != 78 || bytes[3] != 71
            || bytes[bytes.Length - 8] != 73 || bytes[bytes.Length - 7] != 69
            || bytes[bytes.Length - 6] != 78 || bytes[bytes.Length - 5] != 68)
            return false;
        width = AlbumBigEndian(bytes, 16);
        height = AlbumBigEndian(bytes, 20);
        return width == expectedWidth && height == expectedHeight;
    }

    private static int AlbumBigEndian(byte[] bytes, int offset)
        => (bytes[offset] << 24) | (bytes[offset + 1] << 16)
            | (bytes[offset + 2] << 8) | bytes[offset + 3];

    private static void Save()
    {
        _report.utc = DateTime.UtcNow.ToString("O");
        if (Application.isPlaying) _report.frame = Time.frameCount;
        File.WriteAllText(Dir + "progress.json", JsonUtility.ToJson(new Progress {
            id = _report.id, status = _report.status, phase = _report.phase, utc = _report.utc, frame = _report.frame,
            scene = _report.scene, startedUtc = _report.startedUtc
        }));
        File.WriteAllText(Dir + "result.json", JsonUtility.ToJson(_report, true));
        using var writer = new StreamWriter(Dir + "summary.csv");
        writer.WriteLine("scenario,frames,diagnosticFrames,seconds,avgMs,p95Ms,p99Ms,maxMs,over16.67,over33.33,over50,over100,collections,recorders,newRecorders,instrumentationManagedBytes,instrumentationAllocatedBytes,customers,staff,fairies,teams,objects,activeObjects,tweens,tweenComponents,managedBytes,managedReservedBytes,totalUsedBytes,totalReservedBytes,totalAllocatedBytes,"
            + string.Join(",", Requested.Select(n => n + " avg," + n + " max")));
        foreach (var row in _report.rows)
        {
            var a = row.after;
            writer.Write(FormattableString.Invariant($"{row.name},{row.frames},{row.diagnosticFrames},{row.seconds:F3},{row.average:F3},{row.p95:F3},{row.p99:F3},{row.max:F3},{row.over16},{row.over33},{row.over50},{row.over100},{row.collections},{row.recorders},{row.newRecorders},{row.instrumentationManagedBytes},{row.instrumentationAllocatedBytes},{a.customers},{a.staff},{a.fairies},{a.teams},{a.objects},{a.activeObjects},{a.tweens},{a.tweenComponents},{a.managedBytes},{a.managedReservedBytes},{a.totalUsedBytes},{a.totalReservedBytes},{a.totalAllocatedBytes}"));
            foreach (string n in Requested)
            {
                var m = row.counters.Find(x => x.name == n);
                writer.Write(m == null ? ",N/A,N/A" : FormattableString.Invariant($",{m.avg:F5},{m.peak:F5}"));
            }
            writer.WriteLine();
        }
        if (RestaurantMode)
            WriteRestaurantArtifacts();
    }

    private static void NormalizeReport(Report report)
    {
        if (report.errors == null) report.errors = new List<string>();
        if (report.unavailable == null) report.unavailable = new List<string>();
        if (report.available == null) report.available = new List<string>();
        if (report.limitations == null) report.limitations = new List<string>();
        if (report.rows == null) report.rows = new List<Row>();
        if (report.traces == null) report.traces = new List<Trace>();
        if (report.bookCosts == null) report.bookCosts = new List<BookCost>();
        if (report.timeline == null) report.timeline = new List<TimelinePoint>();
        if (report.frameSpikes == null) report.frameSpikes = new List<FrameSpike>();
    }

    private static void WriteRestaurantArtifacts()
    {
        if (_report == null || !RestaurantMode)
            return;

        Directory.CreateDirectory(RestaurantRoot);
        using (var writer = new StreamWriter(RestaurantRoot + "memory-timeline.csv"))
        {
            writer.WriteLine("utc,phase,elapsedSeconds,managedBytes,managedReservedBytes,totalUsedBytes,totalReservedBytes,totalAllocatedBytes,gc0,gc1,gc2,objects,activeObjects,customers,activeCustomers,staff,staffFloor1,staffFloor2,teams,waiting,tweenComponents,activeTweens,ownedTweens,tweenCallbacks,tweenQueuedSequences,tweenWaitComponents,activeTweenWaits,tweenWaitPool,tweenSequences,particles,activeParticles,uiObjects,activeUiObjects,poolTotal,poolActive,poolWaiting,subscriptions,duplicateSubscriptions,measurementMs,measurementAllocatedBytes,visits,guides");
            foreach (var point in _report.timeline)
            {
                Snapshot s = point.snapshot;
                writer.WriteLine(FormattableString.Invariant($"{point.utc},{point.phase},{point.elapsedSeconds:F3},{s.managedBytes},{s.managedReservedBytes},{s.totalUsedBytes},{s.totalReservedBytes},{s.totalAllocatedBytes},{s.gc0},{s.gc1},{s.gc2},{s.objects},{s.activeObjects},{s.customers},{s.activeCustomers},{s.staff},{s.staffFloor1},{s.staffFloor2},{s.teams},{s.waiting},{s.tweenComponents},{s.tweens},{s.ownedTweens},{s.tweenCallbacks},{s.tweenQueuedSequences},{s.tweenWaitComponents},{s.activeTweenWaits},{s.tweenWaitPool},{s.tweenSequences},{s.particleObjects},{s.activeParticleObjects},{s.uiObjects},{s.activeUiObjects},{s.poolTotal},{s.poolActive},{s.poolWaiting},{s.delegateSubscriptions},{s.duplicateSubscriptions},{s.measurementMs:F3},{s.measurementAllocatedBytes},{s.visits},{s.guides}"));
            }

        }

        using (var writer = new StreamWriter(RestaurantRoot + "tween-summary.csv"))
        {
            writer.WriteLine("utc,phase,elapsedSeconds,kind,type,owner,instanceId,total,active,owned,callbacks,queuedSequences");
            foreach (var point in _report.timeline)
            {
                foreach (var stat in point.snapshot.tweenTypes)
                    writer.WriteLine(FormattableString.Invariant($"{point.utc},{point.phase},{point.elapsedSeconds:F3},type,{stat.type},,,{stat.total},{stat.active},{stat.owned},{stat.callbacks},{stat.queuedSequences}"));
                foreach (var owner in point.snapshot.tweenOwners)
                    writer.WriteLine(FormattableString.Invariant($"{point.utc},{point.phase},{point.elapsedSeconds:F3},owner,{owner.type},{owner.owner},{owner.instanceId},{owner.total},{owner.active},,,"));
            }
        }

        using (var writer = new StreamWriter(RestaurantRoot + "frame-spikes.csv"))
        {
            writer.WriteLine("phase,frame,elapsedSeconds,frameMs,gcCollections,allocatedDeltaBytes,gcAllocatedBytes,gcCollectMs,canvasBuildBatchMs,uiLayoutMs,behaviourUpdateMs,particleUpdateMs,previousFrameMs,previousBehaviourMs,triggerMainThreadMs,triggerPlayerLoopMs,triggerDispatcherMs,triggerKitchenMs,triggerTweenMs,triggerCustomerMs,triggerTableUpdateMs,triggerCookEventMs,triggerCustomerEventMs,triggerCleanEventMs,triggerMoneyEventMs,followingFrameMs,followingBehaviourMs,metricValidity");
            foreach (var spike in _report.frameSpikes)
                writer.WriteLine(FormattableString.Invariant($"{spike.phase},{spike.frame},{spike.elapsedSeconds:F3},{spike.frameMs:F3},{spike.gcCollections},{spike.allocatedDeltaBytes},{spike.gcAllocatedBytes:F3},{spike.gcCollectMs:F3},{spike.canvasBuildBatchMs:F3},{spike.uiLayoutMs:F3},{spike.behaviourUpdateMs:F3},{spike.particleUpdateMs:F3},{spike.previous.frameMs:F3},{spike.previous.behaviourUpdateMs:F3},{spike.trigger.mainThreadMs:F3},{spike.trigger.playerLoopMs:F3},{spike.trigger.mainDispatcherMs:F3},{spike.trigger.kitchenUpdateMs:F3},{spike.trigger.tweenUpdateMs:F3},{spike.trigger.customerUpdateMs:F3},{spike.trigger.tableUpdateMs:F3},{spike.trigger.cookEventMs:F3},{spike.trigger.customerEventMs:F3},{spike.trigger.cleanEventMs:F3},{spike.trigger.moneyEventMs:F3},{spike.following.frameMs:F3},{spike.following.behaviourUpdateMs:F3},gc:{spike.gcAllocatedValid};collect:{spike.gcCollectValid};batch:{spike.canvasBuildBatchValid};ui:{spike.uiLayoutValid};behaviour:{spike.behaviourUpdateValid};particle:{spike.particleUpdateValid}"));
        }

        string beforePath = RestaurantRoot + "before.json";
        string afterPath = RestaurantRoot + "after.json";
        if (File.Exists(beforePath) && File.Exists(afterPath))
        {
            var before = JsonUtility.FromJson<Report>(File.ReadAllText(beforePath));
            var after = JsonUtility.FromJson<Report>(File.ReadAllText(afterPath));
            if (before.aggregate != null && after.aggregate != null)
            {
                using var writer = new StreamWriter(RestaurantRoot + "comparison.csv");
                writer.WriteLine("metric,before,after,delta");
                WriteComparison(writer, "steady_frames", before.aggregate.frames, after.aggregate.frames);
                WriteComparison(writer, "steady_seconds", before.aggregate.seconds, after.aggregate.seconds);
                WriteComparison(writer, "steady_average_ms", before.aggregate.average, after.aggregate.average);
                WriteComparison(writer, "steady_p95_ms", before.aggregate.p95, after.aggregate.p95);
                WriteComparison(writer, "steady_p99_ms", before.aggregate.p99, after.aggregate.p99);
                WriteComparison(writer, "steady_max_ms", before.aggregate.max, after.aggregate.max);
                WriteComparison(writer, "steady_over_33.33_ms", before.aggregate.over33, after.aggregate.over33);
                WriteComparison(writer, "steady_over_50_ms", before.aggregate.over50, after.aggregate.over50);
                WriteComparison(writer, "steady_over_100_ms", before.aggregate.over100, after.aggregate.over100);
                WriteComparison(writer, "managed_growth_bytes", before.aggregate.managedGrowthBytes, after.aggregate.managedGrowthBytes);
                WriteComparison(writer, "allocated_growth_bytes", before.aggregate.allocatedGrowthBytes, after.aggregate.allocatedGrowthBytes);
                WriteComparison(writer, "object_growth", before.aggregate.objectGrowth, after.aggregate.objectGrowth);
                WriteComparison(writer, "tween_component_growth", before.aggregate.tweenComponentGrowth, after.aggregate.tweenComponentGrowth);
                WriteComparison(writer, "guided_growth", before.aggregate.guidedGrowth, after.aggregate.guidedGrowth);
                WriteComparison(writer, "visit_growth", before.aggregate.visitGrowth, after.aggregate.visitGrowth);
            }
        }
    }

    private static void ArchiveRestaurantRun()
    {
        string directory = Path.Combine(RestaurantRoot, "runs",
            RestaurantPhase + "-" + _report.id);
        Directory.CreateDirectory(directory);
        foreach (string name in new[] {
            "result.json", RestaurantPhase + ".json", "progress.json", "summary.csv",
            "memory-timeline.csv", "tween-summary.csv", "frame-spikes.csv"
        })
        {
            string source = Path.Combine(RestaurantRoot, name);
            if (File.Exists(source))
                File.Copy(source, Path.Combine(directory, name), true);
        }
    }

    private static void WritePopupComparison()
    {
        if (_report == null || !PopupMode)
            return;

        Directory.CreateDirectory(PopupRoot);
        string beforePath = PopupRoot + "before.json";
        string afterPath = PopupRoot + "after.json";
        if (!File.Exists(beforePath) || !File.Exists(afterPath))
            return;

        var before = JsonUtility.FromJson<Report>(File.ReadAllText(beforePath));
        var after = JsonUtility.FromJson<Report>(File.ReadAllText(afterPath));
        NormalizeReport(before);
        NormalizeReport(after);
        using var writer = new StreamWriter(PopupRoot + "comparison.csv");
        writer.WriteLine("row,metric,before,after,delta,deltaPercent");
        foreach (string rowName in new[] {
            "PopupEntryFirst", "PopupRepeatEntry", "PopupStartAndCustomer",
            "PopupPacking", "PopupToResult", "PopupExit"
        })
        {
            Row oldRow = before.rows.Find(x => x.name == rowName);
            Row newRow = after.rows.Find(x => x.name == rowName);
            if (oldRow == null || newRow == null)
                continue;
            WritePopupComparison(writer, rowName, "average_ms", oldRow.average, newRow.average);
            WritePopupComparison(writer, rowName, "p95_ms", oldRow.p95, newRow.p95);
            WritePopupComparison(writer, rowName, "p99_ms", oldRow.p99, newRow.p99);
            WritePopupComparison(writer, rowName, "max_ms", oldRow.max, newRow.max);
            WritePopupComparison(writer, rowName, "over_33.33_ms", oldRow.over33, newRow.over33);
            WritePopupComparison(writer, rowName, "over_50_ms", oldRow.over50, newRow.over50);
            WritePopupCounterComparison(writer, rowName, "GC Allocated In Frame", oldRow, newRow);
        }
    }

    private static void ArchivePopupRun()
    {
        string directory = Path.Combine(PopupRoot, "runs", PopupPhase + "-" + _report.id);
        Directory.CreateDirectory(directory);
        foreach (string name in new[] {
            "result.json", PopupPhase + ".json", "progress.json", "summary.csv"
        })
        {
            string source = Path.Combine(PopupRoot, name);
            if (File.Exists(source))
                File.Copy(source, Path.Combine(directory, name), true);
        }
    }

    private static void WritePopupCounterComparison(StreamWriter writer, string rowName, string counterName,
        Row before, Row after)
    {
        Metric oldMetric = before.counters.Find(x => x.name == counterName);
        Metric newMetric = after.counters.Find(x => x.name == counterName);
        if (oldMetric == null || newMetric == null)
            return;
        WritePopupComparison(writer, rowName, "gc_alloc_average_bytes", oldMetric.avg, newMetric.avg);
        WritePopupComparison(writer, rowName, "gc_alloc_max_bytes", oldMetric.peak, newMetric.peak);
    }

    private static void WritePopupComparison(StreamWriter writer, string rowName, string metric,
        double before, double after)
    {
        double delta = after - before;
        double percent = Math.Abs(before) > double.Epsilon ? delta / before * 100d : 0d;
        writer.WriteLine(FormattableString.Invariant(
            $"{rowName},{metric},{before:F5},{after:F5},{delta:F5},{percent:F5}"));
    }

    private static void WriteComparison(StreamWriter writer, string name, double before, double after)
    {
        writer.WriteLine(FormattableString.Invariant($"{name},{before:F5},{after:F5},{after - before:F5}"));
    }

    private static IEnumerator Drive(IEnumerator steps, bool root = false)
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(steps);
        while (stack.Count > 0 && !_stopping)
        {
            try
            {
                var step = stack.Peek();
                if (!step.MoveNext()) { stack.Pop(); continue; }
                if (step.Current is IEnumerator nested) { stack.Push(nested); continue; }
            }
            catch (Exception e)
            {
                _report.unavailable.Add(_report.phase + ": top=" + (_nav && _nav.FirstView ? _nav.FirstView.name : "none") + "; " + e);
                foreach (var step in stack) (step as IDisposable)?.Dispose();
                foreach (var c in Counters) c.recorder.Stop();
                _row = null;
                if (root) Stop("FAIL");
                else Save();
                yield break;
            }
            yield return null;
        }
        if (root) Stop("FINISHING");
    }

    private static void Created() => _created++;
    private static void Guided() => _guided++;
    private static T Find<T>() where T : Component => Object.FindFirstObjectByType<T>(FindObjectsInactive.Include);
    private static object Field(object owner, string name) => (owner?.GetType() ?? typeof(ObjectPoolManager))
        .GetField(name, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static).GetValue(owner);
    private static int Size(string name) => ((ICollection)Field(null, name)).Count;

    private static Snapshot SnapshotNow()
    {
        bool detailed = RestaurantMode;
        double started = detailed ? Time.realtimeSinceStartupAsDouble : 0;
        long allocatedAtStart = detailed
            ? UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()
            : 0;
        var allObjects = detailed
            ? Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            : Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None);
        var activeObjectCount = allObjects.Count(x => x.activeInHierarchy);
        var tweens = Object.FindObjectsByType<TweenData>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var tweenWaits = detailed
            ? Object.FindObjectsByType<TweenWait>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            : Array.Empty<TweenWait>();
        var customers = detailed
            ? Object.FindObjectsByType<NormalCustomer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            : Object.FindObjectsByType<NormalCustomer>(FindObjectsSortMode.None);
        var staff = detailed
            ? Object.FindObjectsByType<Staff>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            : Object.FindObjectsByType<Staff>(FindObjectsSortMode.None);
        var particles = detailed
            ? Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            : Array.Empty<ParticleSystem>();
        var uiRenderers = detailed
            ? Object.FindObjectsByType<CanvasRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            : Array.Empty<CanvasRenderer>();
        var snapshot = new Snapshot {
            objects = detailed ? allObjects.Length : activeObjectCount, activeObjects = activeObjectCount,
            tweens = tweens.Count(x => x.isActiveAndEnabled), tweenComponents = tweens.Length,
            customers = detailed ? customers.Length : customers.Count(x => x.isActiveAndEnabled),
            activeCustomers = customers.Count(x => x.isActiveAndEnabled),
            staff = staff.Count(x => x.isActiveAndEnabled && x.StaffData != null),
            staffFloor1 = staff.Count(x => x.isActiveAndEnabled && x.StaffData != null && x.EquipFloorType == ERestaurantFloorType.Floor1),
            staffFloor2 = staff.Count(x => x.isActiveAndEnabled && x.StaffData != null && x.EquipFloorType == ERestaurantFloorType.Floor2),
            teams = _customers.Count, waiting = _customers.WaitingPersonCount, callsCreated = _created, guides = _guided,
            visits = UserInfo.TotalCumulativeCustomerCount,
            fairies = _fairies ? _fairies.ActiveCount : 0, fairyPool = _fairies ? _fairies.PooledObjectCount : 0,
            births = _fairies ? _fairies.ActiveBirthCount : 0, customerPool = Size("_normalCustomerPool"),
            coins = Size("_coinPool"), garbage = Size("_garbagePool"),
            smokePool = ((ICollection)Field(_pool, "_smokeParitclePool")).Count,
            uiPool = ((Queue<UIParticleEffect>[])Field(_pool, "_uiEffectPool")).Sum(q => q.Count),
            tweenWaitComponents = tweenWaits.Length,
            activeTweenWaits = tweenWaits.Count(x => x.isActiveAndEnabled),
            particleObjects = particles.Length, activeParticleObjects = particles.Count(x => x.gameObject.activeInHierarchy),
            uiObjects = uiRenderers.Length, activeUiObjects = uiRenderers.Count(x => x.gameObject.activeInHierarchy),
            gc0 = GC.CollectionCount(0), gc1 = GC.CollectionCount(1), gc2 = GC.CollectionCount(2)
        };

        if (RestaurantMode)
        {
            CollectTweenStats(tweens, tweenWaits, snapshot);
            CollectPoolStats(allObjects, staff, customers, snapshot);
            CountDelegateSubscriptions(out snapshot.delegateSubscriptions, out snapshot.duplicateSubscriptions);
        }

        snapshot.managedBytes = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
        if (detailed)
        {
            snapshot.managedReservedBytes = UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong();
            snapshot.totalReservedBytes = UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong();
            snapshot.totalUsedBytes = snapshot.totalReservedBytes
                - UnityEngine.Profiling.Profiler.GetTotalUnusedReservedMemoryLong();
        }
        snapshot.totalAllocatedBytes = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();

        if (BookMode)
        {
            int Count<T>(Component tab) where T : Component
            {
                var slots = ((RectTransform)Field(tab, "_slotParent")).GetComponentsInChildren<T>(true);
                snapshot.activeSlots += slots.Count(x => x.gameObject.activeInHierarchy);
                return slots.Length;
            }
            snapshot.gachaSlots = Count<UIPictorialBookGachaItemSlot>(Find<UIPictorialBookGachaItem>());
            snapshot.customerSlots = Count<UICustomerSlot>(Find<UICustomerPictorialBook>());
            var status = Find<UIStatus>();
            Count<UIStatusSlot>(status);
            var preview = (UIStatusPreview)Field(status, "_statusPreview");
            Count<UIStatusPreviewSlot>(preview);
            snapshot.statusSlots = ((ICollection)Field(status, "_slots")).Count;
            snapshot.previewSlots = ((ICollection)Field(preview, "_slots")).Count;
        }

        if (detailed)
        {
            snapshot.measurementMs = (Time.realtimeSinceStartupAsDouble - started) * 1000;
            snapshot.measurementAllocatedBytes =
                UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() - allocatedAtStart;
        }
        return snapshot;
    }

    private static void CollectTweenStats(TweenData[] tweens, TweenWait[] tweenWaits, Snapshot snapshot)
    {
        FieldInfo dataSequences = typeof(TweenData).GetField("_dataSequences", BindingFlags.NonPublic | BindingFlags.Instance);
        FieldInfo started = typeof(TweenData).GetField("_onStarted", BindingFlags.NonPublic | BindingFlags.Instance);
        FieldInfo completed = typeof(TweenData).GetField("_onCompleted", BindingFlags.NonPublic | BindingFlags.Instance);
        FieldInfo updated = typeof(TweenData).GetField("_onUpdated", BindingFlags.NonPublic | BindingFlags.Instance);
        FieldInfo startedDic = typeof(TweenData).GetField("_onStartedDic", BindingFlags.NonPublic | BindingFlags.Instance);
        FieldInfo completedDic = typeof(TweenData).GetField("_onCompletedDic", BindingFlags.NonPublic | BindingFlags.Instance);
        FieldInfo updatedDic = typeof(TweenData).GetField("_onUpdatedDic", BindingFlags.NonPublic | BindingFlags.Instance);
        PropertyInfo ownedProperty = typeof(TweenData).GetProperty(
            "IsOwned", BindingFlags.NonPublic | BindingFlags.Instance);
        FieldInfo waitCallback = typeof(TweenWait).GetField("_onCompleted",
            BindingFlags.NonPublic | BindingFlags.Instance);
        FieldInfo waitPool = typeof(Tween).GetField("_tweenWaitQueue",
            BindingFlags.NonPublic | BindingFlags.Static);
        FieldInfo sequenceList = typeof(Tween).GetField("_sequenceUpdateList",
            BindingFlags.NonPublic | BindingFlags.Static);
        var types = new Dictionary<string, TweenTypeStat>();
        var owners = new Dictionary<string, TweenOwnerStat>();
        foreach (var tween in tweens)
        {
            string typeName = tween.GetType().Name;
            if (!types.TryGetValue(typeName, out var type))
                types[typeName] = type = new TweenTypeStat { type = typeName };

            bool active = tween.isActiveAndEnabled;
            int callbacks = CallbackCount(started, tween) + CallbackCount(completed, tween) + CallbackCount(updated, tween)
                + ((ICollection)startedDic.GetValue(tween)).Count
                + ((ICollection)completedDic.GetValue(tween)).Count
                + ((ICollection)updatedDic.GetValue(tween)).Count;
            int queued = ((ICollection)dataSequences.GetValue(tween)).Count;
            bool owned = (bool)ownedProperty.GetValue(tween);
            type.total++;
            type.active += active ? 1 : 0;
            type.owned += owned ? 1 : 0;
            type.callbacks += callbacks;
            type.queuedSequences += queued;
            snapshot.ownedTweens += owned ? 1 : 0;
            snapshot.tweenCallbacks += callbacks;
            snapshot.tweenQueuedSequences += queued;

            GameObject owner = tween.gameObject;
            string key = typeName + ":" + owner.GetInstanceID();
            if (!owners.TryGetValue(key, out var ownerStat))
            {
                owners[key] = ownerStat = new TweenOwnerStat {
                    type = typeName, owner = owner.name, instanceId = owner.GetInstanceID()
                };
            }
            ownerStat.total++;
            ownerStat.active += active ? 1 : 0;
        }

        var waitStat = new TweenTypeStat { type = nameof(TweenWait) };
        var waitOwners = new Dictionary<int, TweenOwnerStat>();
        foreach (var wait in tweenWaits)
        {
            bool active = wait.isActiveAndEnabled;
            int callbacks = CallbackCount(waitCallback, wait);
            waitStat.total++;
            waitStat.active += active ? 1 : 0;
            waitStat.callbacks += callbacks;
            if (!waitOwners.TryGetValue(wait.gameObject.GetInstanceID(), out var owner))
            {
                waitOwners[wait.gameObject.GetInstanceID()] = owner = new TweenOwnerStat {
                    type = nameof(TweenWait), owner = wait.gameObject.name,
                    instanceId = wait.gameObject.GetInstanceID()
                };
            }
            owner.total++;
            owner.active += active ? 1 : 0;
            snapshot.tweenCallbacks += callbacks;
        }
        if (waitStat.total > 0)
            types[waitStat.type] = waitStat;

        snapshot.tweenWaitPool = ((ICollection)waitPool.GetValue(null)).Count;
        snapshot.tweenSequences = ((ICollection)sequenceList.GetValue(null)).Count;
        snapshot.tweenTypes.AddRange(types.Values.OrderByDescending(x => x.total).ThenBy(x => x.type, StringComparer.Ordinal));
        foreach (var owner in waitOwners.Values)
            owners[owner.type + ":" + owner.instanceId] = owner;
        snapshot.tweenOwners.AddRange(owners.Values.OrderByDescending(x => x.total).ThenByDescending(x => x.active)
            .ThenBy(x => x.owner, StringComparer.Ordinal).Take(20));
    }

    private static int CallbackCount(FieldInfo field, object tween)
    {
        return field.GetValue(tween) == null ? 0 : 1;
    }

    private static void CollectPoolStats(GameObject[] objects, Staff[] staff, NormalCustomer[] customers, Snapshot snapshot)
    {
        var staffPools = (Queue<Staff>[])Field(null, "_staffPools");
        var specialCustomers = Object.FindObjectsByType<SpecialCustomer>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        var gatecrashers = Object.FindObjectsByType<GatecrasherCustomer>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        AddPool(snapshot, "staff", staff.Length, staffPools.Sum(x => x.Count));
        AddPool(snapshot, "normal-customer", customers.Length, Size("_normalCustomerPool"));
        AddPool(snapshot, "special-customer", specialCustomers.Length, Size("_specialCustomerPool"));
        AddPool(snapshot, "gatecrasher-customer", gatecrashers.Length, Size("_gatecrasherCustomerPool"));
        AddPoolByName(snapshot, objects, "world-coin", "Coin", Size("_coinPool"));
        AddPoolByName(snapshot, objects, "world-garbage", "Garbage", Size("_garbagePool"));
        AddPoolByName(snapshot, objects, "touch-effect", "TouchEffect", Size("_touchEffectPool"));
        AddPoolByName(snapshot, objects, "tmp", "TMP", Size("_tmpPool"));
        AddPoolByName(snapshot, objects, "ui-coin", "UICoin", Size("_uiCoinPool"));
        AddPoolByName(snapshot, objects, "ui-diamond", "UIDia", Size("_uiDiaPool"));
        AddPoolByName(snapshot, objects, "ui-score", "UIScore", Size("_uiScorePool"));

        int smokeTotal = objects.Count(x => x.name.StartsWith("SmokeParticle", StringComparison.Ordinal));
        AddPool(snapshot, "smoke-particle", smokeTotal, ((ICollection)Field(_pool, "_smokeParitclePool")).Count);
        int effectTotal = Object.FindObjectsByType<UIParticleEffect>(
            FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        int effectWaiting = ((Queue<UIParticleEffect>[])Field(_pool, "_uiEffectPool")).Sum(x => x.Count);
        AddPool(snapshot, "ui-effect", effectTotal, effectWaiting);
    }

    private static void AddPoolByName(Snapshot snapshot, GameObject[] objects, string name,
        string prefix, int waiting)
    {
        int total = objects.Count(x =>
            x.name.StartsWith(prefix, StringComparison.Ordinal)
            && !x.name.EndsWith("Parent", StringComparison.Ordinal));
        AddPool(snapshot, name, total, waiting);
    }

    private static void AddPool(Snapshot snapshot, string name, int total, int waiting)
    {
        int active = Math.Max(0, total - waiting);
        snapshot.pools.Add(new PoolStat { name = name, total = total, active = active, waiting = waiting });
        snapshot.poolTotal += total;
        snapshot.poolActive += active;
        snapshot.poolWaiting += waiting;
    }

    private static void CountDelegateSubscriptions(out int total, out int duplicates)
    {
        total = 0;
        duplicates = 0;
        CountDelegateFields(typeof(UserInfo), null, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static,
            ref total, ref duplicates);
        foreach (var owner in new object[] {
            _customers, GameManager.TryGetExistingInstance(out var game) ? game : null,
            _canvas, _nav, Find<UIRestaurantAdmin>()
        })
        {
            if (owner == null)
                continue;
            CountDelegateFields(owner.GetType(), owner,
                BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance, ref total, ref duplicates);
        }
    }

    private static void CountDelegateFields(Type type, object owner, BindingFlags flags, ref int total, ref int duplicates)
    {
        foreach (var field in type.GetFields(flags))
        {
            if (!typeof(Delegate).IsAssignableFrom(field.FieldType))
                continue;
            var handlers = (field.GetValue(owner) as Delegate)?.GetInvocationList() ?? Array.Empty<Delegate>();
            total += handlers.Length;
            duplicates += handlers.Length - handlers.Distinct().Count();
        }
    }

    private static void Discover()
    {
        var handles = new List<ProfilerRecorderHandle>();
        ProfilerRecorderHandle.GetAvailable(handles);
        bool bookMode = BookMode;
        foreach (var handle in handles)
        {
            var d = ProfilerRecorderHandle.GetDescription(handle);
            string n = d.Name;
            bool prefixMatch = Prefixes.Any(prefix => n.StartsWith(prefix, StringComparison.Ordinal))
                && (!RestaurantMode || (!n.StartsWith("EnhancementFairy.", StringComparison.Ordinal)
                    && !n.StartsWith("PopupStore.", StringComparison.Ordinal)));
            if (!Requested.Contains(n) && !(bookMode && (n == "Layout" || n == "UGUI.Rendering.UpdateBatches"
                || n == "CanvasUpdateRegistry.PerformUpdate" || n == "Graphic_Rebuild"))
                && !prefixMatch) continue;
            if (Counters.Any(c => c.name == n)) continue;
            var recorder = new ProfilerRecorder(handle, ProfilerRecorderCapacity,
                ProfilerRecorderOptions.SumAllSamplesInFrame);
            if (!recorder.Valid) { recorder.Dispose(); continue; }
            Counters.Add(new Counter { name = n, recorder = recorder });
            _report.available.Add(n + " (" + d.UnitType + ")");
        }
    }

    private static IEnumerator Begin(string name)
    {
        _pendingSpikeIndex = -1;
        _triggeredTraceRemaining = 0;
        _postTraceFrames = 0;
        _frameMetricWrite = 0;
        _frameMetricCount = 0;
        Array.Clear(RestaurantFrameMetrics, 0, RestaurantFrameMetrics.Length);
        long managedBefore = RestaurantMode
            ? UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong()
            : 0;
        long allocatedBefore = RestaurantMode
            ? UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()
            : 0;
        int recorderCount = Counters.Count;
        _report.phase = name;
        Discover();
        Save();
        long instrumentationManagedBytes = RestaurantMode
            ? UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - managedBefore
            : 0;
        long instrumentationAllocatedBytes = RestaurantMode
            ? UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() - allocatedBefore
            : 0;
        Snapshot before = SnapshotNow();
        _row = new Row {
            name = name,
            before = before,
            minTeams = int.MaxValue,
            minFairies = int.MaxValue,
            recorders = Counters.Count,
            newRecorders = Counters.Count - recorderCount,
            instrumentationManagedBytes = instrumentationManagedBytes,
            instrumentationAllocatedBytes = instrumentationAllocatedBytes
        };
        if (RestaurantMode && _report.timeline.Count == 0)
            RecordTimeline("Prepared", _row.before);
        yield return null;
        yield return null;
        _frameCount = 0;
        _gc = GC.CollectionCount(0);
        _lastGc0 = _gc;
        _lastAllocatedBytes = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
        _row.diagnosticFrames = 0;
        foreach (var c in Counters)
        {
            c.recorder.Reset();
            c.recorder.Start();
            c.sampleCount = 0;
            c.saturated = false;
        }
        _last = _start = Time.realtimeSinceStartupAsDouble;
    }

    private static void Sample()
    {
        if (_row == null)
            throw new InvalidOperationException("Performance frame sample has no active row. Domain Reload state was not restored.");
        double now = Time.realtimeSinceStartupAsDouble;
        float ms = (float)((now - _last) * 1000);
        _last = now;
        bool diagnostic = _triggeredTraceRemaining > 0 || _postTraceFrames > 0;
        FrameMetric metric = RestaurantMode ? CaptureFrameMetric(ms) : default;
        if (RestaurantMode)
            PushFrameMetric(metric);

        if (RestaurantMode && _pendingSpikeIndex >= 0
            && _pendingSpikeIndex < _report.frameSpikes.Count
            && _report.frameSpikes[_pendingSpikeIndex].following.frame == 0)
        {
            var pending = _report.frameSpikes[_pendingSpikeIndex];
            if (metric.frame > pending.frame)
            {
                pending.following = metric;
                _pendingSpikeIndex = -1;
            }
        }

        if (!diagnostic)
        {
            if (_frameCount == Capacity) throw new InvalidOperationException("Frame buffer full");
            Frames[_frameCount++] = ms;
            if (ms > 16.67) _row.over16++;
            if (ms > 33.33) _row.over33++;
            if (ms > 50) _row.over50++;
            if (ms > 100) _row.over100++;
        }
        else
        {
            _row.diagnosticFrames++;
        }
        if (RestaurantMode && _row.name.StartsWith("Minute", StringComparison.Ordinal))
        {
            if (_restaurantFrameCount == RestaurantFrameCapacity)
                throw new InvalidOperationException("Restaurant steady-state frame buffer full");
            if (!diagnostic)
                RestaurantFrames[_restaurantFrameCount++] = ms;
        }
        int gc0 = GC.CollectionCount(0);
        int gcCollections = gc0 - _lastGc0;
        _lastGc0 = gc0;
        if (RestaurantMode && !diagnostic && ms > 33.33)
            RecordFrameSpike(metric, gcCollections);
        if (_triggeredTraceRemaining > 0)
        {
            _triggeredTraceRemaining--;
            if (_triggeredTraceRemaining == 0)
                FinishTriggeredTrace();
        }
        else if (_postTraceFrames > 0)
        {
            _postTraceFrames--;
        }
        _row.minTeams = Math.Min(_row.minTeams, _customers.Count);
        _row.maxTeams = Math.Max(_row.maxTeams, _customers.Count);
        int count = _fairies ? _fairies.ActiveCount : 0;
        _row.minFairies = Math.Min(_row.minFairies, count);
        _row.maxFairies = Math.Max(_row.maxFairies, count);
    }

    private static void End()
    {
        if (_row == null)
            throw new InvalidOperationException("Performance row ended without a matching Begin.");
        if (_triggeredTraceRemaining > 0)
            FinishTriggeredTrace();
        foreach (var c in Counters) c.recorder.Stop();
        _row.collections = GC.CollectionCount(0) - _gc;
        _row.frames = _frameCount;
        _row.after = SnapshotNow();
        double performanceMs = 0;
        for (int i = 0; i < _frameCount; i++)
            performanceMs += Frames[i];
        _row.seconds = performanceMs / 1000;
        if (_frameCount == 0)
        {
            string message = "No measured frames: " + _row.name;
            if (!_report.unavailable.Contains(message)) _report.unavailable.Add(message);
        }
        else
        {
            Array.Sort(Frames, 0, _frameCount);
            _row.average = performanceMs / _frameCount;
            _row.p95 = Frames[(int)Math.Ceiling(_frameCount * .95) - 1];
            _row.p99 = Frames[(int)Math.Ceiling(_frameCount * .99) - 1];
            _row.max = Frames[_frameCount - 1];
        }
        foreach (var c in Counters)
        {
            int count = c.recorder.Count;
            if (count <= 0 || count >= ProfilerRecorderCapacity)
            {
                c.saturated |= count >= ProfilerRecorderCapacity;
                if (c.saturated && !_report.limitations.Contains("ProfilerRecorder capacity reached: " + c.name))
                    _report.limitations.Add("ProfilerRecorder capacity reached: " + c.name);
                continue;
            }
            double total = 0, max = 0;
            bool time = c.recorder.UnitType == ProfilerMarkerDataUnit.TimeNanoseconds;
            for (int i = 0; i < count; i++)
            {
                double value = c.recorder.GetSample(i).Value / (time ? 1e6 : 1);
                total += value;
                max = Math.Max(max, value);
            }
            if (max > 0) _row.counters.Add(new Metric { name = c.name, unit = time ? "ms" : c.recorder.UnitType.ToString(),
                avg = total / count, peak = max, samples = count });
        }
        _report.rows.Add(_row);
        if (RestaurantMode)
            RecordTimeline(_row.name, _row.after);
        _row = null;
        Save();
    }

    private static FrameMetric CaptureFrameMetric(double frameMs)
    {
        long allocated = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
        var metric = new FrameMetric {
            frame = Time.frameCount,
            frameMs = frameMs,
            allocatedDeltaBytes = allocated - _lastAllocatedBytes
        };
        _lastAllocatedBytes = allocated;

        metric.gcAllocatedBytes = ReadCounterDelta("GC Allocated In Frame", out metric.gcAllocatedValid);
        metric.gcCollectMs = ReadCounterDelta("GC.Collect", out metric.gcCollectValid);
        metric.canvasBuildBatchMs = ReadCounterDelta("Canvas.BuildBatch", out metric.canvasBuildBatchValid);
        metric.uiLayoutMs = ReadCounterDelta("UI.Layout", out metric.uiLayoutValid);
        metric.behaviourUpdateMs = ReadCounterDelta("Update.ScriptRunBehaviourUpdate",
            out metric.behaviourUpdateValid);
        metric.particleUpdateMs = ReadCounterDelta("ParticleSystem.Update", out metric.particleUpdateValid);
        metric.mainThreadMs = ReadCounterDelta("Main Thread", out metric.mainThreadValid);
        metric.playerLoopMs = ReadCounterDelta("PlayerLoop", out metric.playerLoopValid);
        metric.mainDispatcherMs = ReadCounterDelta("Restaurant.MainThreadDispatcher.Action",
            out metric.mainDispatcherValid);
        metric.kitchenUpdateMs = ReadCounterDelta("Restaurant.KitchenUtensilGroup.Update",
            out metric.kitchenUpdateValid);
        metric.tweenUpdateMs = ReadCounterDelta("Restaurant.Tween.Update", out metric.tweenUpdateValid);
        metric.customerUpdateMs = ReadCounterDelta("Restaurant.CustomerController.Update",
            out metric.customerUpdateValid);
        metric.cookEventMs = ReadCounterDelta("Restaurant.UserInfo.CookEvent", out metric.cookEventValid);
        metric.customerEventMs = ReadCounterDelta("Restaurant.UserInfo.CustomerEvent",
            out metric.customerEventValid);
        metric.cleanEventMs = ReadCounterDelta("Restaurant.UserInfo.CleanEvent", out metric.cleanEventValid);
        metric.moneyEventMs = ReadCounterDelta("Restaurant.UserInfo.MoneyEvent", out metric.moneyEventValid);
        metric.tableUpdateMs = ReadCounterDelta("Restaurant.TableManager.UpdateTable",
            out metric.tableUpdateValid);
        return metric;
    }

    private static double ReadCounterDelta(string name, out bool valid)
    {
        valid = false;
        for (int i = 0; i < Counters.Count; i++)
        {
            Counter counter = Counters[i];
            if (counter.name != name)
                continue;

            int count = counter.recorder.Count;
            int start = counter.sampleCount;
            if (start > count || count >= ProfilerRecorderCapacity)
            {
                counter.sampleCount = count;
                counter.saturated |= count >= ProfilerRecorderCapacity;
                return 0;
            }
            counter.sampleCount = count;
            if (count <= start)
                return 0;

            double total = 0;
            bool time = counter.recorder.UnitType == ProfilerMarkerDataUnit.TimeNanoseconds;
            for (int sample = start; sample < count; sample++)
                total += counter.recorder.GetSample(sample).Value / (time ? 1e6 : 1);
            valid = true;
            return total;
        }
        return 0;
    }

    private static void PushFrameMetric(FrameMetric metric)
    {
        RestaurantFrameMetrics[_frameMetricWrite] = metric;
        _frameMetricWrite = (_frameMetricWrite + 1) % RestaurantFrameMetricCapacity;
        _frameMetricCount = Math.Min(RestaurantFrameMetricCapacity, _frameMetricCount + 1);
    }

    private static FrameMetric PreviousFrameMetric()
    {
        if (_frameMetricCount < 2)
            return default;
        int index = (_frameMetricWrite - 2 + RestaurantFrameMetricCapacity) % RestaurantFrameMetricCapacity;
        return RestaurantFrameMetrics[index];
    }

    private static void RecordFrameSpike(FrameMetric metric, int gcCollections)
    {
        if (_report.frameSpikes.Count >= RestaurantSpikeCapacity)
        {
            if (!_report.limitations.Contains("Frame spike details were capped at " + RestaurantSpikeCapacity))
                _report.limitations.Add("Frame spike details were capped at " + RestaurantSpikeCapacity);
            return;
        }

        _report.frameSpikes.Add(new FrameSpike {
            phase = _report.phase,
            frame = metric.frame,
            elapsedSeconds = _last - _start,
            frameMs = metric.frameMs,
            gcCollections = gcCollections,
            allocatedDeltaBytes = metric.allocatedDeltaBytes,
            gcAllocatedBytes = metric.gcAllocatedBytes,
            gcCollectMs = metric.gcCollectMs,
            canvasBuildBatchMs = metric.canvasBuildBatchMs,
            uiLayoutMs = metric.uiLayoutMs,
            behaviourUpdateMs = metric.behaviourUpdateMs,
            particleUpdateMs = metric.particleUpdateMs,
            gcAllocatedValid = metric.gcAllocatedValid,
            gcCollectValid = metric.gcCollectValid,
            canvasBuildBatchValid = metric.canvasBuildBatchValid,
            uiLayoutValid = metric.uiLayoutValid,
            behaviourUpdateValid = metric.behaviourUpdateValid,
            particleUpdateValid = metric.particleUpdateValid,
            previous = PreviousFrameMetric(),
            trigger = metric
        });
        _pendingSpikeIndex = _report.frameSpikes.Count - 1;
        StartTriggeredTrace();
    }

    private static void StartTriggeredTrace()
    {
        if (_profiling || _triggeredTraceCount >= TriggeredTraceLimit || !RestaurantMode
            || !_row.name.StartsWith("Minute", StringComparison.Ordinal)
            || ProfilerDriver.enabled || ProfilerDriver.profileEditor)
            return;
        _profiling = true;
        _triggeredTraceCount++;
        _triggeredTraceRemaining = TriggeredTraceFrames;
        _triggeredTraceStart = ProfilerDriver.lastFrameIndex;
        _triggeredTracePhase = _report.phase;
        _triggeredTraceFrame = Time.frameCount;
        foreach (var counter in Counters)
            counter.recorder.Stop();
        ProfilerDriver.enabled = true;
    }

    private static void FinishTriggeredTrace()
    {
        if (!_profiling)
            return;
        int end = ProfilerDriver.lastFrameIndex;
        ProfilerDriver.enabled = false;
        try
        {
            CaptureTrace(_triggeredTracePhase + " #Spike " + _triggeredTraceFrame,
                _triggeredTraceStart + 1, end, false);
        }
        finally
        {
            _profiling = false;
            _postTraceFrames = 1;
            foreach (var counter in Counters)
                counter.recorder.Start();
        }
    }

    private static void RecordTimeline(string phase, Snapshot snapshot = null)
    {
        snapshot = snapshot ?? SnapshotNow();
        double elapsed = DateTime.UtcNow.Subtract(DateTime.Parse(
            _report.startedUtc, null, System.Globalization.DateTimeStyles.RoundtripKind)).TotalSeconds;
        _report.timeline.Add(new TimelinePoint {
            phase = phase, utc = DateTime.UtcNow.ToString("O"), elapsedSeconds = elapsed, snapshot = snapshot
        });
    }

    private static void FinalizeRestaurantMetrics()
    {
        if (_report.aggregate != null && _report.aggregate.frames > 0)
            return;

        if (_restaurantFrameCount == 0)
            throw new InvalidOperationException("No steady-state restaurant frames were measured.");
        List<Row> minuteRows = _report.rows.Where(x => x.name.StartsWith(
            "Minute", StringComparison.Ordinal)).ToList();
        if (minuteRows.Count == 0)
            throw new InvalidOperationException("No completed steady-state restaurant windows were measured.");
        Array.Sort(RestaurantFrames, 0, _restaurantFrameCount);
        Row first = minuteRows[0];
        Row last = minuteRows[minuteRows.Count - 1];
        double sumMs = 0;
        for (int i = 0; i < _restaurantFrameCount; i++)
            sumMs += RestaurantFrames[i];
        _report.aggregate = new Aggregate {
            frames = _restaurantFrameCount,
            diagnosticFrames = _report.rows.Where(x => x.name.StartsWith("Minute", StringComparison.Ordinal))
                .Sum(x => x.diagnosticFrames),
            seconds = sumMs / 1000,
            average = sumMs / _restaurantFrameCount,
            p95 = RestaurantFrames[(int)Math.Ceiling(_restaurantFrameCount * .95) - 1],
            p99 = RestaurantFrames[(int)Math.Ceiling(_restaurantFrameCount * .99) - 1],
            max = RestaurantFrames[_restaurantFrameCount - 1],
            over16 = _report.rows.Where(x => x.name.StartsWith("Minute", StringComparison.Ordinal)).Sum(x => x.over16),
            over33 = _report.rows.Where(x => x.name.StartsWith("Minute", StringComparison.Ordinal)).Sum(x => x.over33),
            over50 = _report.rows.Where(x => x.name.StartsWith("Minute", StringComparison.Ordinal)).Sum(x => x.over50),
            over100 = _report.rows.Where(x => x.name.StartsWith("Minute", StringComparison.Ordinal)).Sum(x => x.over100),
            gcCollections = _report.rows.Where(x => x.name.StartsWith("Minute", StringComparison.Ordinal)).Sum(x => x.collections),
            managedGrowthBytes = last.after.managedBytes - first.before.managedBytes,
            allocatedGrowthBytes = last.after.totalAllocatedBytes - first.before.totalAllocatedBytes,
            objectGrowth = last.after.objects - first.before.objects,
            tweenComponentGrowth = last.after.tweenComponents - first.before.tweenComponents,
            guidedGrowth = last.after.guides - first.before.guides,
            visitGrowth = last.after.visits - first.before.visits
        };
    }

    private static IEnumerator Window(string name, double duration, Action tick = null, int operations = 0)
    {
        yield return Begin(name);
        _row.operations = operations;
        do { tick?.Invoke(); yield return null; Sample(); } while (_last - _start < duration);
        End();
    }

    private static IEnumerator Wait(Func<bool> condition, double limit = 8)
    {
        double deadline = Time.realtimeSinceStartupAsDouble + limit;
        do
        {
            yield return null;
            if (_row != null) Sample();
            if (Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException(_report.phase);
        } while (!condition());
    }

    // Real Stage1 memory-Play UI with fixed tutorial lines. No user input or reward flow.
    private static bool AlbumMode => Mode.StartsWith("album-", StringComparison.Ordinal);
    private static string AlbumFolder => Path.GetFullPath(Dir + _report.id);
    private static void AlbumLog(string id, string status)
    {
        string requested = _report.requestedLanguage ?? PandaLocale.Current;
        string rendered = _report.renderedLanguage ?? PandaLocale.Current;
        File.AppendAllText(Path.Combine(AlbumFolder, "capture.csv"),
            $"{id},{status},{Time.frameCount},{Screen.width},{Screen.height},{requested},{rendered}\n");
    }

    // Diagnostic pass on a stable frame. No label text, player data, paths or object names on disk.
    private static void AuditPandaUi(string id, Component root)
    {
        string path = Path.Combine(AlbumFolder, "layout.csv");
        bool writeHeader = !File.Exists(path);
        using var csv = new StreamWriter(path, true);
        if (writeHeader) csv.WriteLine("screen,index,pxHeight,lines,characters,overflow,truncated,auto,style,color,alignment");
        int index = 0;
        foreach (var text in root.GetComponentsInChildren<TMPro.TextMeshProUGUI>(false))
        {
            if (!text || !text.isActiveAndEnabled || !text.canvas || text.canvasRenderer.cull ||
                text.canvasRenderer.GetInheritedAlpha() <= .01f || text.color.a <= .01f ||
                text.textInfo.characterCount == 0) continue;
            float px = text.fontSize * Mathf.Abs(text.rectTransform.lossyScale.y);
            string size = text.canvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? px.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) : "";
            csv.WriteLine($"{id},{index++},{size},{text.textInfo.lineCount},{text.textInfo.characterCount}," +
                $"{text.isTextOverflowing},{text.isTextTruncated},{text.enableAutoSizing},{(int)text.fontStyle}," +
                $"{ColorUtility.ToHtmlStringRGBA(text.color)},{(int)text.alignment}");
        }
    }

    // Opt-in album instrumentation. No label content, account data or object names.
    private static void R5Observe(string id, Component root, int sample)
    {
        CheckFence();
        if (Screen.width != _report.width || Screen.height != _report.height)
            throw new InvalidOperationException("R5 viewport changed during a run");
        string clock = Path.Combine(AlbumFolder, "play-clock.csv");
        File.AppendAllText(clock, FormattableString.Invariant($"{id},{sample},{Time.frameCount},{Time.realtimeSinceStartupAsDouble:F4}\n"));
        string path = Path.Combine(AlbumFolder, "r5.csv");
        bool header = !File.Exists(path);
        using var csv = new StreamWriter(path, true);
        if (header) csv.WriteLine("screen,sample,frame,w,h,instance,kind,x,y,width,height,ratio,visible,overflow,truncated,scroll");
        if (!root || !root.gameObject.activeInHierarchy)
        {
            csv.WriteLine($"{id},{sample},{Time.frameCount},{Screen.width},{Screen.height},0,ROOT,0,0,0,0,0,0,0,0,0");
            return;
        }
        var corners = new Vector3[4];
        Rect BoundsOf(RectTransform rect, Camera cam)
        {
            rect.GetWorldCorners(corners);
            Vector2 lo = RectTransformUtility.WorldToScreenPoint(cam, corners[0]), hi = lo;
            for (int i = 1; i < 4; ++i)
            {
                Vector2 p = RectTransformUtility.WorldToScreenPoint(cam, corners[i]);
                lo = Vector2.Min(lo, p);
                hi = Vector2.Max(hi, p);
            }
            return Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
        }
        foreach (var graphic in root.GetComponentsInChildren<Graphic>(false))
        {
            if (!graphic || !graphic.canvas || !graphic.isActiveAndEnabled) continue;
            var canvas = graphic.canvas.rootCanvas;
            var cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (canvas.renderMode != RenderMode.ScreenSpaceOverlay && !cam) continue;
            var rect = BoundsOf(graphic.rectTransform, cam);
            float left = Mathf.Max(0, rect.xMin), bottom = Mathf.Max(0, rect.yMin);
            float right = Mathf.Min(Screen.width, rect.xMax), top = Mathf.Min(Screen.height, rect.yMax);
            if (graphic is MaskableGraphic mg && mg.maskable)
            {
                for (var p = graphic.transform.parent; p != null; p = p.parent)
                {
                    var mask = p.GetComponent<RectMask2D>();
                    var stencil = p.GetComponent<Mask>();
                    if ((!mask || !mask.isActiveAndEnabled) && (!stencil || !stencil.isActiveAndEnabled)) continue;
                    if (!(p is RectTransform clip)) continue;
                    var area = BoundsOf(clip, cam);
                    left = Mathf.Max(left, area.xMin); right = Mathf.Min(right, area.xMax);
                    bottom = Mathf.Max(bottom, area.yMin); top = Mathf.Min(top, area.yMax);
                }
            }
            float ratio = Mathf.Max(0, right - left) * Mathf.Max(0, top - bottom) / Mathf.Max(.0001f, rect.width * rect.height);
            var tmp = graphic as TMPro.TextMeshProUGUI;
            int visible = graphic.canvasRenderer.cull || graphic.canvasRenderer.GetInheritedAlpha() <= .01f ||
                graphic.color.a <= .01f || graphic.canvasRenderer.GetAlpha() <= .01f || ratio <= 0 ? 0 : 1;
            int scroll = graphic.GetComponentInParent<ScrollRect>() ? 1 : 0;
            string kind = tmp ? "TMP" : "GFX";
            csv.WriteLine(FormattableString.Invariant($"{id},{sample},{Time.frameCount},{Screen.width},{Screen.height},{graphic.GetInstanceID()},{kind},{rect.center.x:F2},{rect.center.y:F2},{rect.width:F2},{rect.height:F2},{ratio:F4},{visible},{(tmp && tmp.isTextOverflowing ? 1 : 0)},{(tmp && tmp.isTextTruncated ? 1 : 0)},{scroll}"));
        }
        if (sample == 1 || sample == 7 || sample == 8)
        {
            PandaUiClearance13.Scan(root.gameObject, null,
                Path.Combine(AlbumFolder, $"{id}_trace{sample}.tsv"),
                id == "P_PopupBusiness");
            if ((id == "P_UIFurniture" || id == "P_UIKitchen") &&
                !PandaStatEvidence14.Record(id, root, Path.Combine(AlbumFolder, $"{id}_trace{sample}.required.tsv")) &&
                sample >= 7)
                _report.unavailable.Add(id + " required value missing or inconclusive, trace " + sample);
        }
        if (sample == 0 || sample == 1 || sample == 4 || sample == 7 || sample == 8)
        {
            string png = Path.Combine(AlbumFolder, $"{id}_trace{sample}.png");
            if (!File.Exists(png)) ScreenCapture.CaptureScreenshot(png);
        }
    }


    private static IEnumerator SnapUi(string id, Component root, bool live = true)
    {
        CheckFence();
        _report.phase = id;
        bool trace = live && File.Exists(Path.Combine(Root, "r5-play.flag"));
        if (trace && (!Application.isPlaying || !_running || !AlbumMode ||
            Mode.StartsWith("album-static-", StringComparison.Ordinal)))
            throw new InvalidOperationException("R5 live album only");
        if (trace) R5Observe(id, root, 0);
        if (live)
        {
            double until = Time.realtimeSinceStartupAsDouble + .42;
            yield return Wait(() => Time.realtimeSinceStartupAsDouble >= until);
        }
        yield return null;
        yield return null;
        CheckFence();
        if (!root || !root.gameObject.activeInHierarchy || !root.GetComponentsInChildren<Graphic>().Any(g =>
             g && g.isActiveAndEnabled && g.canvas && !g.canvasRenderer.cull && g.canvasRenderer.GetInheritedAlpha() > .01f
             && g.color.a > .01f && g.rectTransform.rect.width > 0 && g.rectTransform.rect.height > 0))
        {
            AlbumLog(id,"NO_VISIBLE_GRAPHIC");
            _report.unavailable.Add(id + " no visible graphic");
            yield break;
        }
        if (Screen.width != _report.width || Screen.height != _report.height) throw new InvalidOperationException("Resolution changed");
        if (trace)
        {
            R5Observe(id, root, 1);
            double start = Time.realtimeSinceStartupAsDouble;
            for (int k = 2; k <= 8; ++k)
            {
                double end = k == 8 ? Time.realtimeSinceStartupAsDouble + 1.0 : start + (k == 7 ? 1.1 : (k - 1) * .09);
                yield return Wait(() => Time.realtimeSinceStartupAsDouble >= end);
                CheckFence();
                R5Observe(id, root, k);
                if (k >= 7)
                {
                    // Allow a render between late observations even under slow IO.
                    yield return null;
                    CheckFence();
                }
            }
        }
        if (trace && (!root || !root.gameObject.activeInHierarchy))
        {
            AlbumLog(id, "ROOT_LOST_AFTER_ENTRY");
            _report.unavailable.Add(id + " closed before final sample");
            yield break;
        }
        if (live && PandaFinish20.Live(_report.id) && !PandaFinish20.Drawn(id))
            _report.unavailable.Add(id+" R20 live surface not visible");
        if (live) AuditPandaUi(id, root);
        if (live && (id == "P_UIFurniture" || id == "P_UIKitchen") &&
            !PandaStatEvidence14.Record(id, root, Path.Combine(AlbumFolder, id + "_final.required.tsv")))
            _report.unavailable.Add(id + " required value missing or inconclusive, final");
        PandaUiClearance13.Scan(root.gameObject, null,
            Path.Combine(AlbumFolder, id + "_final.tsv"),
            id == "P_PopupBusiness");
        string language = string.IsNullOrEmpty(_report.requestedLanguage)
            ? PandaLocale.Current
            : _report.requestedLanguage;
        string path = Path.Combine(AlbumFolder,
            $"{id}_{Screen.width}x{Screen.height}__{language}_{Mode.Split('-').Last()}.png");
        if (File.Exists(path)) throw new IOException("Duplicate capture");
        ScreenCapture.CaptureScreenshot(path);
        yield return Wait(() => File.Exists(path) && new FileInfo(path).Length > 64, 15);
        AlbumLog(id,live ? "PLAY" : "STATIC_PREVIEW");
    }

    private static IEnumerator AlbumView(string key)
    {
        if (!_nav.TryGetRegisteredView(key, out var view) || !view) throw new InvalidOperationException("Unregistered " + key);
        string entry = key == "RestaurantAdminUI" ? key : key == "UIGacha" ? "GachaUI" : key == "UIPictorialBook" ? "PictorialBookUI" : null;
        CheckFence();
        if (entry != null) DataBind.GetUnityActionValue("Show" + entry)();
        else _nav.Push(key);
        if (key == "UIChallenge" || key == "UIMainChallenge" || key == "UIManagement")
        {
            var panel = (GameObject)Field(view, "_animeUI");
            var input = (CanvasGroup)Field(view, "_canvasGroup");
            string file = Path.Combine(AlbumFolder, "motion.csv");
            var samples = new System.Text.StringBuilder(2048);
            if (!File.Exists(file)) samples.AppendLine("screen,frame,ms,scaleX,scaleY,blocksRaycasts,state");
            double begin = Time.realtimeSinceStartupAsDouble;
            void RecordPanel()
            {
                if (!view || !panel || !input) throw new InvalidOperationException("Missing panel " + key);
                var scale = panel.transform.localScale;
                samples.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                    "{0},{1},{2:F2},{3:F4},{4:F4},{5},{6}\n", key, Time.frameCount,
                    (Time.realtimeSinceStartupAsDouble - begin) * 1000, scale.x, scale.y,
                    input.blocksRaycasts, view.VisibleState);
            }
            try
            {
                RecordPanel();
                yield return Wait(() =>
                {
                    RecordPanel();
                    return _nav.FirstView == view && view.VisibleState == VisibleState.Appeared;
                });
                if (!input.blocksRaycasts || Mathf.Abs(panel.transform.localScale.x - 1f) > .002f ||
                    Mathf.Abs(panel.transform.localScale.y - 1f) > .002f)
                    _report.unavailable.Add(key + " final scale or raycast mismatch");
            }
            finally { File.AppendAllText(file, samples.ToString()); }
        }
        else
        {
            yield return Wait(() => _nav.FirstView == view && view.VisibleState == VisibleState.Appeared &&
                (!(view is UIRestaurantAdmin admin) || admin.IsReadyForDetail));
        }
        yield return SnapUi("P_" + key, view);
        if (key == "UIFurniture" || key == "UIKitchen")
        {
            var floor = (ERestaurantFloorType)Field(view, "_currentFloorType");
            var normal = (GameObject)Field(view, "_normalObject");
            var vip = (GameObject)Field(view, "_vipObject");
            bool normalFloor = floor == ERestaurantFloorType.Floor1;
            if (!normal || !vip || normal.activeInHierarchy != normalFloor || vip.activeInHierarchy == normalFloor)
            {
                _report.unavailable.Add(key + " floor panel mismatch " + floor);
                AlbumLog("P_" + key, "FLOOR_PANEL_MISMATCH");
            }
        }
        if (key == "UIGacha") WriteGachaCatalogDiagnostic(view);
        if (view is UIRestaurantAdmin shop)
        {
            var tabs = new Action[] { shop.ShowFurnitureTab, shop.ShowStaffTab, shop.ShowRecipeTab, shop.ShowKitchenTab };
            var names = new[] { "Furniture", "Staff", "Recipe", "Kitchen" };
            var roots = (UIRestaurantAdminTab[])Field(shop, "_tabs");
            for (int i=0;i<tabs.Length;i++)
            {
                CheckFence();
                tabs[i]();
                var tab = roots[i].transform;
                yield return Wait(() => tab.gameObject.activeInHierarchy && tab.GetSiblingIndex() == tab.parent.childCount-1);
                yield return SnapUi("P_Shop_" + names[i], tab);
            }
        }
        if (key == "UIPictorialBook" || key == "UIChallenge")
        {
            bool book = key == "UIPictorialBook";
            foreach (var n in book ? new[] { "Customer", "Status", "GachaItem" } : new[] { "Daily", "Weekly", "AllTime" })
            {
                CheckFence();
                string prefix = book ? "_" + char.ToLowerInvariant(n[0]) + n.Substring(1) : "_ui" + n;
                var button = (Button)Field(view, prefix + "Button");
                var tab = (Component)Field(view, "_ui" + n);
                if (!button.isActiveAndEnabled || !button.IsInteractable()) throw new InvalidOperationException("Inactive tab " + n);
                button.onClick.Invoke();
                yield return Wait(() => tab.gameObject.activeInHierarchy &&
                    (book || ((Transform)Field(tab,"_rectTransform")).GetSiblingIndex() == ((Transform)Field(tab,"_rectTransform")).parent.childCount-1));
                yield return SnapUi("P_" + key + "_" + n, tab);
            }
        }
        CheckFence();
        if (entry != null) DataBind.GetUnityActionValue("Hide" + entry)();
        else _nav.Pop(key);
        yield return Wait(() => _nav.Count == 0 && _nav.ViewsVisibleStateCheck());
    }

    private static void WriteGachaCatalogDiagnostic(Component view)
    {
        var list = (UIGachaSlotList)Field(view, "_gachaItemList");
        var dataField = typeof(RecyclableScrollView<GachaData>)
            .GetField("_dataList", BindingFlags.NonPublic | BindingFlags.Instance);
        var poolField = typeof(RecyclableVerticalScrollView<GachaData>)
            .GetField("_slots", BindingFlags.NonPublic | BindingFlags.Instance);
        var data = dataField?.GetValue(list) as IList<GachaData>;
        var pool = poolField?.GetValue(list) as IList<RecyclableScrollSlot<GachaData>>;
        var rect = list.transform as RectTransform;
        var scroll = (ScrollRect)Field(list, "_scrollRect");
        var content = (RectTransform)Field(list, "_contentRect");
        var rows = new List<string> {
            "kind,index,activeSelf,activeHierarchy,dataId,unityNull,sprite,x,y,width,height,parentGroupAlpha,imageActive,imageAlpha,imageCull,inheritedAlpha,anchorMin,anchorMax,pivot,scale,worldCenterX,worldCenterY,viewportMinX,viewportMinY,viewportMaxX,viewportMaxY",
            $"summary,list,dataCount={data?.Count ?? -1},poolCount={pool?.Count ?? -1}," +
            $"listRect={rect?.rect.width:F2}x{rect?.rect.height:F2},viewport={scroll.viewport.rect.width:F2}x{scroll.viewport.rect.height:F2}," +
            $"content={content.rect.width:F2}x{content.rect.height:F2}," +
            $"contentPos={content.anchoredPosition.x:F2},{content.anchoredPosition.y:F2}," +
            $"contentAnchor={content.anchorMin}/{content.anchorMax},contentPivot={content.pivot}"
        };
        var slots = list.GetComponentsInChildren<UIGachaItemSlot>(true);
        for (int i = 0; i < slots.Length; i++)
        {
            var slot = slots[i];
            var item = (GachaData)Field(slot, "_data");
            var image = (Image)Field(slot, "_itemImage");
            var position = slot.RectTransform.localPosition;
            var group = slot.GetComponentInParent<CanvasGroup>();
            var world = slot.RectTransform.TransformPoint(slot.RectTransform.rect.center);
            Vector3[] viewportCorners = new Vector3[4];
            scroll.viewport.GetWorldCorners(viewportCorners);
            rows.Add($"slot,{i},{slot.gameObject.activeSelf},{slot.gameObject.activeInHierarchy}," +
                $"{item?.Id},{item == null},{image?.sprite?.name},{position.x:F2},{position.y:F2}," +
                $"{slot.RectTransform.rect.width:F2},{slot.RectTransform.rect.height:F2},{group?.alpha:F2}," +
                $"{image.isActiveAndEnabled},{image.color.a:F2},{image.canvasRenderer.cull},{image.canvasRenderer.GetInheritedAlpha():F2}," +
                $"{slot.RectTransform.anchorMin},{slot.RectTransform.anchorMax},{slot.RectTransform.pivot}," +
                $"{slot.RectTransform.localScale},{world.x:F2},{world.y:F2}," +
                $"{viewportCorners[0].x:F2},{viewportCorners[0].y:F2},{viewportCorners[2].x:F2},{viewportCorners[2].y:F2}");
        }
        File.WriteAllLines(Path.Combine(AlbumFolder, "gacha-catalog-diagnostic.csv"), rows);
    }

    private static IEnumerator AlbumRun()
    {
        Directory.CreateDirectory(AlbumFolder);
        File.WriteAllText(Path.Combine(AlbumFolder, "capture.csv"),
            "case,status,frame,width,height,requestedLanguage,renderedLanguage\n");
        CheckFence();
        if (Mode.StartsWith("album-static-",StringComparison.Ordinal))
        {
            yield return AlbumGallery();
            yield break;
        }
        if (Mode.StartsWith("album-floor-",StringComparison.Ordinal))
        {
            _camera.MoveCamera(ERestaurantFloorType.Floor3,RestaurantType.Hall);
            yield return Wait(() => !_camera.IsCameraMoving && _camera.CurrentFloor == ERestaurantFloorType.Floor3);
            yield return SnapUi("P_Floor3HUD",_canvas);
            _canvas.OnShowFloor3UI();
            yield return Wait(() => _nav.FirstView is UIFloor3 map && map.VisibleState == VisibleState.Appeared);
            yield return SnapUi("P_Floor3Map",_nav.FirstView);
            if (!_nav.TryGetRegisteredView(UIPopupStore.ViewName,out var registered) || !(registered is UIPopupStore store))
                throw new InvalidOperationException("No offline store");
            _shop = new PopupStoreAccessReviewOwner("performance");
            _shop.Bind(store);
            CheckFence();
            ((Button)Field(_nav.FirstView,"_popupStoreButton")).onClick.Invoke();
            yield return Wait(() => _nav.FirstView == store && store.VisibleState == VisibleState.Appeared);
            yield return SnapUi("P_PopupEntry",store);
            store.GetComponent<PopupStoreStartController>().RequestStart();
            yield return Wait(() => store.GetComponent<PopupStoreBusinessClock>().State == PopupStoreBusinessState.Running &&
                store.GetComponent<PopupStoreCustomerEntrance>().IsWaiting(0),20);
            yield return SnapUi("P_PopupBusiness",store);
            yield break;
        }
        bool core = Mode.StartsWith("album-core-",StringComparison.Ordinal);
        if (core)
        {
            yield return SnapUi("P_Floor1HUD",_canvas);
            _camera.MoveCamera(ERestaurantFloorType.Floor2,RestaurantType.Hall);
            yield return Wait(() => !_camera.IsCameraMoving && _camera.CurrentFloor == ERestaurantFloorType.Floor2);
            yield return SnapUi("P_Floor2HUD",_canvas);
            _camera.MoveCamera(ERestaurantFloorType.Floor1,RestaurantType.Hall);
            yield return Wait(() => !_camera.IsCameraMoving && _camera.CurrentFloor == ERestaurantFloorType.Floor1);
        }
        foreach (string key in core ? new[] { "RestaurantAdminUI","UIPictorialBook","UIChallenge","UIGacha" }
            : new[] { "UIStaff","UIKitchen","UIFurniture","UIManagement","UIMainChallenge","UITip" })
        {
            CheckFence();
            _report.phase = key;
            yield return Drive(AlbumView(key));
            CheckFence();
            if (_nav.Count != 0 || !_nav.ViewsVisibleStateCheck())
                throw new InvalidOperationException("Unsettled view after " + key);
        }
    }

#pragma warning disable 0649
    [Serializable] private sealed class UiRecipeList { public UiRecipe[] pages; }
    [Serializable] private sealed class UiRecipe { public UiNode[] nodes; public string id; public bool slot; }
    [Serializable] private sealed class UiNode
    {
        public int parent,kind,align,itype;
        public float[] a,b,pivot,pos,size,scale,rot,color;
        public bool active,aspect;
        public string asset,text;
        public float font;
    }
#pragma warning restore 0649
    private static Vector2 UiXY(float[] v) => new Vector2(v[0],v[1]);
    private static T UiAsset<T>(string key) where T : Object
    {
        if (string.IsNullOrEmpty(key)) return null;
        var fields = key.Split(':');
        string path = AssetDatabase.GUIDToAssetPath(fields[0]);
        if (string.IsNullOrEmpty(path)) return null;
        foreach (T item in AssetDatabase.LoadAllAssetsAtPath(path).OfType<T>())
            if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(item,out string _,out long id) && id.ToString() == fields[1]) return item;
        return null;
    }
    // Only plain presentation components, without source prefabs, listeners or game scripts.
    private static IEnumerator AlbumGallery()
    {
        var plan=JsonUtility.FromJson<UiRecipeList>(File.ReadAllText(Dir+"plan.json"));
        if (plan?.pages == null || plan.pages.Length==0) throw new InvalidDataException("Empty UI plan");
        var screen = new GameObject("Local QA | STATIC PREVIEW", typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(Image));
        try
        {
            var canvas=screen.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder=32000;
            var scaler=screen.GetComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);
            scaler.matchWidthOrHeight=.5f;
            var bg=screen.GetComponent<Image>();
            bg.raycastTarget=false;
            bg.color=new Color(.33f,.30f,.27f,1);
            foreach(var page in plan.pages)
            {
                CheckFence();
                _report.phase=page.id;
                var rects=new List<RectTransform>();
                int unresolved=0;
                foreach(var n in page.nodes)
                {
                    var t=(RectTransform)new GameObject("Visual",typeof(RectTransform)).transform;
                    t.gameObject.SetActive(false);
                    t.SetParent(n.parent<0 ? screen.transform : rects[n.parent],false);
                    rects.Add(t);
                    t.anchorMin=UiXY(n.a);t.anchorMax=UiXY(n.b);t.pivot=UiXY(n.pivot);
                    t.sizeDelta=UiXY(n.size);t.anchoredPosition=UiXY(n.pos);
                    t.localScale=new Vector3(n.scale[0],n.scale[1],1);
                    t.localRotation=new Quaternion(n.rot[0],n.rot[1],n.rot[2],n.rot[3]);
                    if(n.parent<0)
                    {
                        t.localScale=Vector3.one;
                        t.anchoredPosition=Vector2.zero;
                        if(t.anchorMin == t.anchorMax) t.anchorMin=t.anchorMax=new Vector2(.5f,.5f);
                    }
                    Graphic graphic=null;
                    if(n.kind==1)
                    {
                        var image=t.gameObject.AddComponent<Image>();
                        image.sprite=UiAsset<Sprite>(n.asset);
                        if(!image.sprite && !string.IsNullOrEmpty(n.asset)) unresolved++;
                        image.type=(Image.Type)n.itype;image.preserveAspect=n.aspect;graphic=image;
                    }
                    if(n.kind==2)
                    {
                        var label=t.gameObject.AddComponent<TMPro.TextMeshProUGUI>();
                        var font=UiAsset<TMPro.TMP_FontAsset>(n.asset);
                        if(font)label.font=font;else unresolved++;
                        label.fontSize=n.font;label.alignment=(TMPro.TextAlignmentOptions)n.align;
                        label.text=n.text;graphic=label;
                    }
                    if(graphic)
                    {
                        graphic.raycastTarget=false;
                        if(n.color?.Length==4)graphic.color=new Color(n.color[0],n.color[1],n.color[2],n.color[3]);
                    }
                    t.gameObject.SetActive(n.active);
                }
                if(unresolved>0)AlbumLog(page.id,"UNRESOLVED_"+unresolved);
                yield return SnapUi(page.id,rects[0],false);
                rects[0].gameObject.SetActive(false);
                Object.Destroy(rects[0].gameObject);
                yield return null;
            }
        }
        finally { if(screen)Object.Destroy(screen); }
    }


    private static IEnumerator JaneFrames()
    {
        CheckFence();
        var views = Object.FindObjectsByType<UITutorialDescriptionNPC>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(v => v.gameObject.scene == SceneManager.GetActiveScene()).ToArray();
        if (views.Length != 1 || views[0].gameObject.activeInHierarchy)
            throw new InvalidOperationException("Jane view is missing, ambiguous or already in use.");
        var view = views[0];
        var cursors = (GameObject[])Field(view, "_cursorObjs");
        var nextIndicators = view.GetComponentsInChildren<Image>(true)
            .Where(image => image && image.sprite && image.sprite.name.StartsWith("JaneNext", StringComparison.Ordinal)).ToArray();
        string[] lines = {
            "레시피, 스킨 그리고 가게 스탯을\n강화하는 아이템을 얻을 수 있어요.",
            "도감을 통해서 새로운 손님의\n등장조건을 확인할 수 있습니다.",
            "음식을 눌러서\n주문을 받아보세요!",
            "피버타임에는 모든 직원이\n두 배로 빨리 움직여요!"
        };
        string phase = Mode.Substring(5);
        string output = Path.GetFullPath(Dir + _report.id);
        Directory.CreateDirectory(output);
        string csv = Path.Combine(output, "metrics.csv");
        File.WriteAllText(csv, "case,frame,width,height,visible,total,fontSize,lines,overflow,truncated\n");
        var paths = new List<string>();
        try
        {
            view.Show();
            if (!view.isActiveAndEnabled) throw new InvalidOperationException("Jane parent inactive.");
            for (int i = 0; i < lines.Length; i++)
            {
                CheckFence();
                string id = "J0" + (i + 1);
                _report.phase = "Jane " + id;
                var card = (UIImageAndText)Field(view, "_descriptionText" + (i + 1));
                var label = card.Text;
                if (i == 0) view.ShowDescription1Text(lines[i]);
                if (i == 1) view.ShowDescription2Text(lines[i]);
                if (i == 2) view.ShowDescription3Text(lines[i]);
                if (i == 3) view.ShowDescription4Text(lines[i]);
                for (int stage = 0; stage < 3; stage++)
                {
                    int n = label.textInfo.characterCount;
                    int target = stage == 0 ? 1 : stage == 1 ? Math.Max(1, n / 2) : n;
                    if (n < 3 || label.text != lines[i]) throw new InvalidOperationException("Unexpected text.");
                    bool hasCardCursor = cursors.Any(c => c && c.transform.IsChildOf(card.transform)) ||
                        nextIndicators.Any(image => image && image.transform.IsChildOf(card.transform));
                    yield return Wait(() => stage == 2
                        ? label.maxVisibleCharacters == int.MaxValue &&
                            (!hasCardCursor || cursors.Any(c => c && c.activeInHierarchy) ||
                                nextIndicators.Any(image => image && image.isActiveAndEnabled))
                        : label.maxVisibleCharacters >= target, 10);
                    CheckFence();
                    if (!label.isActiveAndEnabled || label.text != lines[i] || !label.canvas ||
                        label.canvasRenderer.GetInheritedAlpha() < .9f || label.canvasRenderer.cull ||
                        label.textInfo.characterCount != n || Screen.width != _report.width || Screen.height != _report.height)
                        throw new InvalidOperationException("Hidden/changed label or resolution.");
                    int visible = Math.Min(n, label.maxVisibleCharacters);
                    string moment = stage == 0 ? "first" : stage == 1 ? "half" : "full";
                    string stem = $"{id}_fixture_ko_{Screen.width}x{Screen.height}_{moment}";
                    string png = Path.Combine(output, stem + "__" + phase + ".png");
                    ScreenCapture.CaptureScreenshot(png);
                    paths.Add(png);
                    File.AppendAllText(csv, FormattableString.Invariant($"{stem},{Time.frameCount},{Screen.width},{Screen.height},{visible},{n},{label.fontSize:F2},{label.textInfo.lineCount},{label.isTextOverflowing},{label.isTextTruncated}\n"));
                    if (visible != target || label.isTextOverflowing || label.isTextTruncated)
                        _report.unavailable.Add(stem + " timing or text bounds need review");
                    if (stage == 2 && !cursors.Any(c => c && c.activeInHierarchy) &&
                        !nextIndicators.Any(image => image && image.isActiveAndEnabled))
                        _report.unavailable.Add(stem + " cursor is not authored for this description frame");
                    yield return null;
                }
            }
            yield return Wait(() => paths.All(p => File.Exists(p) && new FileInfo(p).Length > 64), 15);
            CheckFence();
            if (paths.Count != 12) throw new InvalidOperationException("Missing Jane frames");
            _report.phase = "Jane PNG written; visual review required";
        }
        finally { if (view && !_stopping) view.Hide(); }
    }

    private static IEnumerator Run()
    {
        _report.phase = "Warmup";
        yield return Wait(() => Time.timeSinceLevelLoad > 5, 30);
        _customers = Find<CustomerController>();
        _camera = Find<CameraController>();
        _canvas = Find<UIMainCanvas>();
        _nav = _canvas.GetComponent<MobileUINavigation>();
        _fairies = RestaurantMode ? null : Find<EnhancementFairyHabitat>();
        _customers.OnAddCustomerHandler += Created;
        _customers.OnGuideCustomerHandler += Guided;
        _report.targetFps = Application.targetFrameRate;
        _report.vsync = QualitySettings.vSyncCount;
        _report.width = Screen.width;
        _report.height = Screen.height;
        _report.queueLimit = GameManager.Instance.MaxWaitCustomerCount;
        _report.catalogs = $"Furniture={FurnitureDataManager.Instance.GetFurnitureDataList().Count}; Kitchen={KitchenUtensilDataManager.Instance.GetKitchenUtensilDataList().Count}";
        if (AlbumMode)
        {
            yield return AlbumRun();
            yield break;
        }
        if (Mode == "jane-before" || Mode == "jane-after")
        {
            yield return JaneFrames();
            yield break;
        }
        if (BookMode)
        {
            Canvas.preWillRenderCanvases += BeforeCanvas;
            Canvas.willRenderCanvases += AfterCanvas;
            yield return Views("PictorialBookUI");
            if (Mode != "book-first") yield return BookChecks();
            yield break;
        }
        ValidateEffects();
        if (PopupMode)
        {
            yield return Drive(PopupPerformanceRun());
            yield break;
        }
        if (RestaurantMode)
        {
            yield return Drive(RestaurantMemoryRun());
            yield break;
        }
        if (Mode != "run")
        {
            yield return Drive(Fairy());
            _camera.MoveCamera(ERestaurantFloorType.Floor1, RestaurantType.Hall);
            yield return Wait(() => !_camera.IsCameraMoving);
            if (Mode == "fairies")
            {
                var open = DataBind.GetUnityActionValue("ShowPictorialBookUI");
                yield return Drive(TraceCpu("BookOpen", () => open()));
                yield return Wait(() => _nav.FirstView is UIPictorialBook book && book.VisibleState == VisibleState.Appeared);
                DataBind.GetUnityActionValue("HidePictorialBookUI")();
                yield return Wait(() => _nav.Count == 0 && _nav.ViewsVisibleStateCheck());
            }
            yield break;
        }
        yield return Window("Idle", 31);
        yield return Drive(QueueLoad());
        foreach (var pair in CustomerPartyOwnedMemory.StaffAiStaffIds)
            for (int f = 0; f < 2; f++) UserInfo.SetEquipStaff(UserInfo.CurrentStage, (ERestaurantFloorType)f, pair.Key, pair.Value[f]);
        _report.phase = "Staff activation";
        yield return Drive(Wait(() => _guided > 0, 45));
        yield return Window("StaffAI", 31);
        yield return Drive(TraceCpu("StaffAI"));
        yield return Drive(CameraMoves(false));
        yield return Drive(CameraMoves(true));
        yield return Drive(Fairy());
        yield return Drive(Popup());
        if (_nav.FirstView is UIFloor3) _nav.Pop("UIFloor3");
        _camera.MoveCamera(ERestaurantFloorType.Floor1, RestaurantType.Hall);
        yield return Wait(() => !_camera.IsCameraMoving);
        yield return Wait(() => _nav.Count == 0 && _camera.CurrentFloor == ERestaurantFloorType.Floor1);
        yield return Window(_report.rows.Any(r => r.name == "PopupExit") ? "Return" : "Restaurant", 31);
        foreach (string view in new[] { "PictorialBookUI", "GachaUI", "RestaurantAdminUI" })
            yield return Drive(Views(view));
        yield return Wait(() => _nav.Count == 0 && _nav.ViewsVisibleStateCheck());
        for (int i = 1; i <= 10; i++) yield return Window("Minute" + i, 60);
    }

    private static IEnumerator RestaurantMemoryRun()
    {
        double shortWindow = RestaurantSmoke ? 15 : 31;
        foreach (var pair in CustomerPartyOwnedMemory.StaffAiStaffIds)
            for (int floor = 0; floor < 2; floor++)
                UserInfo.SetEquipStaff(UserInfo.CurrentStage, (ERestaurantFloorType)floor,
                    pair.Key, pair.Value[floor]);

        _report.phase = "Restaurant staff activation";
        yield return Wait(() => SnapshotStaffFloor1() == 6 && SnapshotStaffFloor2() == 6, 45);
        yield return Window("RestaurantWarmup", shortWindow);

        var bell = Find<UIAddCutomerController>();
        double nextCall = 0;
        yield return Window("RestaurantTraffic", shortWindow, () =>
        {
            if (_last < nextCall)
                return;
            nextCall = _last + .2;
            bell.OnAddCustomerButtonClicked(true);
            _row.operations++;
        });
        _report.phase = "Restaurant service";
        yield return Wait(() => _guided > 0, 60);
        yield return Window("RestaurantService", shortWindow, () => TickRestaurantCustomerCall(bell, .6));
        yield return Drive(TraceCpu("RestaurantService"));
        yield return Drive(CameraMoves(false));
        yield return Drive(CameraMoves(true));
        yield return Drive(Views("RestaurantAdminUI"));
        yield return Wait(() => _nav.Count == 0 && _nav.ViewsVisibleStateCheck());

        int minutes = RestaurantSmoke ? 1 : 10;
        double minuteDuration = RestaurantSmoke ? 20 : 60;
        for (int minute = 1; minute <= minutes; minute++)
            yield return Window("Minute" + minute, minuteDuration,
                () => TickRestaurantCustomerCall(bell, RestaurantSmoke ? .6 : 1.2));

        yield return Drive(CameraMoves(false));
        yield return Drive(CameraMoves(true));
        _camera.MoveCamera(ERestaurantFloorType.Floor1, RestaurantType.Hall);
        yield return Wait(() => !_camera.IsCameraMoving && _camera.CurrentFloor == ERestaurantFloorType.Floor1
            && _camera.CurrentRestaurant == RestaurantType.Hall);
        yield return Window("ReturnState", shortWindow, () => TickRestaurantCustomerCall(bell, 1.2));

        Snapshot before = _report.timeline[0].snapshot;
        Snapshot after = _report.timeline[_report.timeline.Count - 1].snapshot;
        if (after.staffFloor1 != 6 || after.staffFloor2 != 6)
            throw new InvalidOperationException("Restaurant staff floor assignment changed: "
                + after.staffFloor1 + "/" + after.staffFloor2);
        if (after.guides <= before.guides || after.visits <= before.visits)
            throw new InvalidOperationException("Restaurant service did not complete: guides="
                + (after.guides - before.guides) + ", visits=" + (after.visits - before.visits));
        if (_camera.CurrentFloor == ERestaurantFloorType.Floor3
            || _nav.Count != 0 || !_nav.ViewsVisibleStateCheck())
            throw new InvalidOperationException("Restaurant scenario did not return to the initial state.");
    }

    private static void TickRestaurantCustomerCall(UIAddCutomerController bell, double interval)
    {
        if (_last < _nextRestaurantCall)
            return;
        _nextRestaurantCall = _last + interval;
        bell.OnAddCustomerButtonClicked(true);
        _row.operations++;
    }

    private static int SnapshotStaffFloor1() => Object.FindObjectsByType<Staff>(
        FindObjectsInactive.Include, FindObjectsSortMode.None).Count(x =>
        x.isActiveAndEnabled && x.StaffData != null && x.EquipFloorType == ERestaurantFloorType.Floor1);

    private static int SnapshotStaffFloor2() => Object.FindObjectsByType<Staff>(
        FindObjectsInactive.Include, FindObjectsSortMode.None).Count(x =>
        x.isActiveAndEnabled && x.StaffData != null && x.EquipFloorType == ERestaurantFloorType.Floor2);

    private static IEnumerator QueueLoad()
    {
        var bell = Find<UIAddCutomerController>();
        double next = 0;
        yield return Window("Bell", 31, () =>
        {
            if (_last < next) return;
            next = _last + .2;
            bell.OnAddCustomerButtonClicked(true);
            _row.operations++;
        });
        foreach (int target in new[] { 10, 20, 30 })
        {
            if (target > _report.queueLimit) { _report.unavailable.Add("Queue" + target + ": capacity " + _report.queueLimit); continue; }
            while (_customers.Count < target && _customers.TryAddCustomer()) yield return null;
            if (_customers.Count != target) { _report.unavailable.Add("Queue" + target + ": actual " + _customers.Count); continue; }
            yield return Window("Queue" + target, 31);
        }
    }

    private static IEnumerator CameraMoves(bool floors)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            yield return Begin((floors ? "Floor" : "Camera") + (pass == 0 ? "First" : "Repeat"));
            for (int i = 0; i < (pass == 0 ? 1 : 20); i++)
            {
                if (floors) _camera.MoveCamera(_camera.CurrentFloor == ERestaurantFloorType.Floor1 ? ERestaurantFloorType.Floor2 : ERestaurantFloorType.Floor1);
                else _camera.MoveCamera(_camera.CurrentRestaurant == RestaurantType.Hall ? RestaurantType.Kitchen : RestaurantType.Hall);
                yield return Wait(() => !_camera.IsCameraMoving);
                _row.operations++;
            }
            End();
        }
        _camera.MoveCamera(ERestaurantFloorType.Floor1, RestaurantType.Hall);
        yield return Wait(() => !_camera.IsCameraMoving);
    }

    private static IEnumerator Views(string key)
    {
        string name = key == "RestaurantAdminUI" ? key : key == "GachaUI" ? "UIGacha" : "UIPictorialBook";
        var show = DataBind.GetUnityActionValue("Show" + key);
        var hide = DataBind.GetUnityActionValue("Hide" + key);
        if (!_nav.TryGetRegisteredView(name, out var view) || show == null || hide == null)
            throw new InvalidOperationException("Missing navigation: " + name);
        int passes = Mode == "book-first" || RestaurantSmoke ? 1 : 2;
        for (int pass = 0; pass < passes; pass++)
        {
            yield return Begin(name + (pass == 0 ? "First" : "Repeat"));
            for (int i = 0; i < (pass == 0 ? 1 : 20); i++)
            {
                show();
                yield return Wait(() => _nav.FirstView == view && view.VisibleState == VisibleState.Appeared
                    && (!(view is UIRestaurantAdmin shop) || shop.IsReadyForDetail));
                _row.operations++;
                if (pass == 0) End();
                if (pass == 0 && view is UIRestaurantAdmin admin)
                {
                    Action[] tabs = { admin.ShowStaffTab, admin.ShowFurnitureTab, admin.ShowKitchenTab, admin.ShowRecipeTab };
                    var roots = (UIRestaurantAdminTab[])Field(admin, "_tabs");
                    int[] indices = { 1, 0, 3, 2 };
                    int cycles = RestaurantSmoke ? 1 : 2;
                    for (int cycle = 0; cycle < cycles; cycle++)
                    {
                        yield return Begin(cycle == 0 ? "TabsFirst" : "TabsRepeat");
                        for (int j = 0; j < (cycle == 0 ? 4 : 80); j++)
                        {
                            tabs[j % 4]();
                            double until = _last + .4;
                            yield return Wait(() => _last >= until);
                            var selected = roots[indices[j % 4]].transform;
                            if (!selected.gameObject.activeInHierarchy || selected.GetSiblingIndex() != selected.parent.childCount - 1)
                                throw new InvalidOperationException("Tab not selected: " + selected.name);
                            _row.operations++;
                        }
                        End();
                    }
                    yield return TraceCpu("Admin", () => admin.ShowStaffTab());
                }
                if (view is UIRestaurantAdmin restaurant) restaurant.Hide();
                else hide();
                yield return Wait(() => view.VisibleState == VisibleState.Disappeared && !_nav.CheckActiveView(name));
            }
            if (pass != 0) End();
        }
    }

    private static double _canvasStart;
    private static void BeforeCanvas() => _canvasStart = Time.realtimeSinceStartupAsDouble;
    private static void AfterCanvas()
    {
        if (_row != null && _canvasStart > 0)
            RecordBook("Canvas.PreToWill", (Time.realtimeSinceStartupAsDouble - _canvasStart) * 1000, 0);
        _canvasStart = 0;
    }

    private static void RecordBook(string name, double ms, long bytes)
    {
        string phase = string.IsNullOrEmpty(_report.phase) ? "Startup" : _report.phase;
        var costs = _report.bookCosts;
        for (int i = costs.Count - 1; i >= 0; i--)
        {
            var cost = costs[i];
            if (cost.phase != phase || cost.name != name) continue;
            cost.calls++;
            cost.ms += ms;
            cost.peak = Math.Max(cost.peak, ms);
            cost.bytes += bytes;
            return;
        }
        costs.Add(new BookCost { phase = phase, name = name, calls = 1, ms = ms, peak = ms, bytes = bytes });
    }

    private static IEnumerator BookChecks()
    {
        var book = Find<UIPictorialBook>();
        var gacha = (UIPictorialBookGachaItem)Field(book, "_uiGachaItem");
        var customer = (UICustomerPictorialBook)Field(book, "_uiCustomer");
        var status = (UIStatus)Field(book, "_uiStatus");
        var show = DataBind.GetUnityActionValue("ShowPictorialBookUI");
        var hide = DataBind.GetUnityActionValue("HidePictorialBookUI");
        var tabs = new Component[] { customer, status, gacha };
        var buttons = new[] { "_customerButton", "_statusButton", "_gachaItemButton" }
            .Select(n => (Button)Field(book, n)).ToArray();
        _report.phase = "BookChecks";
        show();
        hide();
        if (book.VisibleState != VisibleState.Appearing) throw new InvalidOperationException("Transition guard");
        yield return Wait(() => book.VisibleState == VisibleState.Appeared);
        for (int i = 0; i < 18; i++)
        {
            int index = i % 3;
            if (i < 3) yield return Begin(tabs[index].GetType().Name + "FirstTab");
            if (i == 3) yield return Begin("BookTabs");
            buttons[index].onClick.Invoke();
            _row.operations++;
            double until = _last + .3;
            yield return Wait(() => _last >= until);
            if (!tabs[index].gameObject.activeInHierarchy) throw new InvalidOperationException("Wrong book tab");
            if (i < 3 || i == 17) End();
        }
        var content = (RectTransform)Field(gacha, "_slotParent");
        var scroll = content.GetComponentInParent<ScrollRect>();
        var detail = Field(gacha, "_view");
        var grid = content.GetComponent<GridLayoutGroup>();
        var items = ItemManager.Instance.GetSortGachaItemDataList();
        float height = grid.padding.vertical + Mathf.CeilToInt((float)items.Count / grid.constraintCount)
            * (grid.cellSize.y + grid.spacing.y) - grid.spacing.y;
        if (Mathf.Abs(content.rect.height - height) > .1f) throw new InvalidOperationException("Wrong content height");
        yield return Begin("BookScroll");
        for (int i = 0; i < 21; i++)
        {
            scroll.verticalNormalizedPosition = i % 2;
            yield return null;
            Sample();
            _row.operations++;
        }
        End();
        _report.phase = "BookSelection";
        if (_report.rows.Last().before.gachaSlots != content.childCount) throw new InvalidOperationException("Pool grew");
        void Select(GachaItemData item)
        {
            var slot = content.GetComponentsInChildren<UIPictorialBookGachaItemSlot>()
                .Single(s => ReferenceEquals(Field(s, "_data"), item));
            if (((Image)Field(slot, "_itemImage")).sprite != item.Sprite
                || !RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport,
                    RectTransformUtility.WorldToScreenPoint(book.GetComponentInParent<Canvas>().worldCamera,
                        ((RectTransform)slot.transform).TransformPoint(((RectTransform)slot.transform).rect.center)),
                    book.GetComponentInParent<Canvas>().worldCamera))
                throw new InvalidOperationException("Stale slot or position: " + item.Id);
            ((Button)Field(slot, "_slotButton")).onClick.Invoke();
            if (!ReferenceEquals(Field(detail, "_data"), item) || UserInfo.IsAddNotification(item.Id))
                throw new InvalidOperationException("Wrong selection or alarm");
        }
        Select(items.Last());
        scroll.verticalNormalizedPosition = 1;
        yield return null;
        var original = UserInfo.GachaItemSortType;
        var changed = original == GradeSortType.NameAscending ? GradeSortType.NameDescending : GradeSortType.NameAscending;
        yield return Begin("BookSort");
        UserInfo.ChangeGachaItemSortType(changed);
        yield return null;
        Sample();
        yield return null;
        Sample();
        End();
        _report.phase = "BookHidden";
        Select(ItemManager.Instance.GetSortGachaItemDataList()[0]);
        hide();
        yield return Wait(() => book.VisibleState == VisibleState.Disappeared);
        CheckFence();
        UserInfo.ChangeGachaItemSortType(original);
        UserInfo.AddNotification(items[0].Id);
        if (!((GameObject)Field(gacha, "_alarm")).activeSelf) throw new InvalidOperationException("Hidden alarm");
        show();
        yield return Wait(() => book.VisibleState == VisibleState.Appeared);
        if (!ReferenceEquals(Field(detail, "_data"), items[0])) throw new InvalidOperationException("Default selection");
        Select(items[0]);
        if (((GameObject)Field(gacha, "_alarm")).activeSelf != items.Any(x => UserInfo.IsAddNotification(x.Id)))
            throw new InvalidOperationException("Alarm not cleared");
        buttons[0].onClick.Invoke();
        var normal = CustomerDataManager.Instance.GetCustomerDataList().OfType<NormalCustomerData>()
            .First(x => UserInfo.GetCustomerEnableState(x));
        customer.ShowSkinView(normal);
        yield return null;
        if (!((Component)Field(customer, "_skinView")).gameObject.activeInHierarchy)
            throw new InvalidOperationException("Customer skin not shown");
        customer.HideSkinView();
        if (!((RectTransform)Field(customer, "_customerScrollView")).gameObject.activeInHierarchy)
            throw new InvalidOperationException("Customer list not restored");
        hide();
        yield return Wait(() => book.VisibleState == VisibleState.Disappeared);
    }

    private static IEnumerator Fairy()
    {
        _report.phase = "Floor3";
        _camera.MoveCamera(ERestaurantFloorType.Floor3, RestaurantType.Kitchen);
        yield return Wait(() => !_camera.IsCameraMoving && _camera.CurrentFloor == ERestaurantFloorType.Floor3);
        _fairies = Find<EnhancementFairyHabitat>();
        if (Mode == "empty")
        {
            yield return Wait(() => _fairies && _fairies.IsVisible && _fairies.OwnedTypeCount == 0);
            yield return Window("FairyEmpty", 31);
            yield break;
        }
        yield return Wait(() => _fairies && _fairies.ActiveCount > 0);
        yield return Window("FairyBase", 31);
        if (Mode == "run") yield return Drive(TraceCpu("FairyBase"));
        var house = Object.FindFirstObjectByType<ThirdFloorFairyHouse>();
        if (!house) throw new InvalidOperationException("No Stage1 house");
        _report.phase = "FairyHouse";
        yield return Wait(() => _fairies.CanUseHouse);
        int accepted = _fairies.RequestHouseEmergence(house, 6);
        if (accepted == 0) throw new InvalidOperationException("House unavailable; owned=" + _fairies.OwnedTypeCount);
        yield return Window("FairyHouse", 31, operations: accepted);
    }

    private static IEnumerator Popup()
    {
        _camera.MoveCamera(ERestaurantFloorType.Floor3, RestaurantType.Hall);
        yield return Wait(() => !_camera.IsCameraMoving);
        yield return Begin("PopupEntry");
        _canvas.OnShowFloor3UI();
        yield return Wait(() => _nav.FirstView is UIFloor3 map && map.VisibleState == VisibleState.Appeared);
        if (!_nav.TryGetRegisteredView(UIPopupStore.ViewName, out var registeredPopup)
            || !(registeredPopup is UIPopupStore))
            throw new InvalidOperationException("Missing registered popup store.");
        _shop = new PopupStoreAccessReviewOwner("performance");
        _shop.Bind((UIPopupStore)registeredPopup);
        ((Button)Field(_nav.FirstView, "_popupStoreButton")).onClick.Invoke();
        yield return Wait(() => _nav.FirstView is UIPopupStore store && store.VisibleState == VisibleState.Appeared);
        var popup = (UIPopupStore)_nav.FirstView;
        var clock = popup.GetComponent<PopupStoreBusinessClock>();
        var start = popup.GetComponent<PopupStoreStartController>();
        var entrance = popup.GetComponent<PopupStoreCustomerEntrance>();
        start.RequestStart();
        yield return Wait(() => clock.State == PopupStoreBusinessState.Running && entrance.IsWaiting(0), 20);
        End();
        var orders = popup.GetComponent<PopupStoreOrderDisplay>();
        var counter = popup.GetComponentInChildren<PopupStoreSalesCounter>(true);
        var packing = popup.GetComponent<PopupStorePacking>();
        var catalog = (PopupStoreMaterialCatalog)Field(orders, "_catalog");
        double next = 0;
        yield return Window("PopupPacking", 31, () =>
        {
            if (_last < next || !clock.CanCommitPacking || counter.Count != 0) return;
            next = _last + .5;
            if (!entrance.IsWaiting(0) || !orders.TryGetEntryBinding(0, out var order, out _)) return;
            if (!order.TryResolve(catalog, out var items, out string reason)) throw new InvalidOperationException(reason);
            foreach (var item in items) if (!counter.TryAdd(item)) throw new InvalidOperationException("Material rejected");
            if (!packing.TryPack().Success) throw new InvalidOperationException("Packing rejected");
            _row.operations++;
        });
        yield return Drive(TraceCpu("Popup"));
        var panel = popup.GetComponent<PopupStoreResultPanel>();
        yield return Begin("PopupToResult");
        yield return Wait(() => panel.IsVisible && !panel.IsAppearing, 105);
        _row.operations = packing.SuccessfulPackCount;
        End();
        yield return Begin("PopupExit");
        if (!panel.TryConfirm()) throw new InvalidOperationException("Result not confirmed");
        yield return Wait(() => _nav.FirstView is UIFloor3 map && map.VisibleState == VisibleState.Appeared && _nav.ViewsVisibleStateCheck());
        _nav.Pop("UIFloor3");
        yield return Wait(() => !(_nav.FirstView is UIFloor3));
        End();
    }

    private static IEnumerator PopupPerformanceRun()
    {
        _report.phase = "Popup first entry";
        _camera.MoveCamera(ERestaurantFloorType.Floor3, RestaurantType.Hall);
        yield return Wait(() => !_camera.IsCameraMoving);
        if (!_nav.TryGetRegisteredView(UIPopupStore.ViewName, out var registeredPopup)
            || !(registeredPopup is UIPopupStore))
            throw new InvalidOperationException("Missing registered popup store.");
        yield return Begin("PopupAccountPrepare");
        _shop = new PopupStoreAccessReviewOwner("performance-" + PopupPhase + "-" + _report.id.Substring(0, 8));
        _shop.Bind((UIPopupStore)registeredPopup);
        yield return null;
        Sample();
        End();
        yield return Begin("PopupEntryFirst");
        _canvas.OnShowFloor3UI();
        yield return Wait(() => _nav.FirstView is UIFloor3 map && map.VisibleState == VisibleState.Appeared);
        ((Button)Field(_nav.FirstView, "_popupStoreButton")).onClick.Invoke();
        yield return Wait(() => _nav.FirstView is UIPopupStore store && store.VisibleState == VisibleState.Appeared);
        var popup = (UIPopupStore)_nav.FirstView;
        End();

        _report.phase = "Popup repeat entry";
        yield return Begin("PopupRepeatEntry");
        for (int i = 0; i < 10; i++)
        {
            if (!popup.TryClose())
                throw new InvalidOperationException("Popup repeat close was rejected at pass " + (i + 1));
            yield return Wait(() => _nav.FirstView is UIFloor3 map && map.VisibleState == VisibleState.Appeared
                && _nav.ViewsVisibleStateCheck());
            ((Button)Field(_nav.FirstView, "_popupStoreButton")).onClick.Invoke();
            yield return Wait(() => ReferenceEquals(_nav.FirstView, popup)
                && popup.VisibleState == VisibleState.Appeared);
            _row.operations++;
        }
        End();

        var clock = popup.GetComponent<PopupStoreBusinessClock>();
        var start = popup.GetComponent<PopupStoreStartController>();
        var entrance = popup.GetComponent<PopupStoreCustomerEntrance>();
        _report.phase = "Popup start and first customer";
        yield return Begin("PopupStartAndCustomer");
        if (!start.RequestStart())
            throw new InvalidOperationException("Popup start approval was rejected.");
        yield return Wait(() => clock.State == PopupStoreBusinessState.Running && entrance.IsWaiting(0), 20);
        End();

        var orders = popup.GetComponent<PopupStoreOrderDisplay>();
        var counter = popup.GetComponentInChildren<PopupStoreSalesCounter>(true);
        var packing = popup.GetComponent<PopupStorePacking>();
        var catalog = (PopupStoreMaterialCatalog)Field(orders, "_catalog");
        double next = 0;
        _report.phase = "Popup operation";
        yield return Window("PopupPacking", PopupPhase == "smoke" ? 15 : 31, () =>
        {
            if (_last < next || !clock.CanCommitPacking || counter.Count != 0) return;
            next = _last + .5;
            if (!entrance.IsWaiting(0) || !orders.TryGetEntryBinding(0, out var order, out _)) return;
            if (!order.TryResolve(catalog, out var items, out string reason))
                throw new InvalidOperationException(reason);
            foreach (var item in items)
                if (!counter.TryAdd(item)) throw new InvalidOperationException("Material rejected");
            if (!packing.TryPack().Success) throw new InvalidOperationException("Packing rejected");
            _row.operations++;
        });
        var panel = popup.GetComponent<PopupStoreResultPanel>();
        _report.phase = "Popup result";
        if (PopupPhase == "trace")
        {
            if (clock.RemainingSeconds > 2d && !clock.AdvanceTime(clock.RemainingSeconds - 2d))
                throw new InvalidOperationException("Popup result trace could not advance to the terminal boundary.");
            yield return Drive(TraceCpu("PopupResult",
                () => clock.AdvanceTime(Math.Max(.001d, clock.RemainingSeconds))));
            yield return Wait(() => panel.IsVisible && !panel.IsAppearing, 20);
        }
        else
        {
            yield return Begin("PopupToResult");
            yield return Wait(() => panel.IsVisible && !panel.IsAppearing, 105);
            _row.operations = packing.SuccessfulPackCount;
            End();
        }
        _report.phase = "Popup exit";
        yield return Begin("PopupExit");
        if (!panel.TryConfirm()) throw new InvalidOperationException("Result not confirmed");
        yield return Wait(() => _nav.FirstView is UIFloor3 map && map.VisibleState == VisibleState.Appeared
            && _nav.ViewsVisibleStateCheck());
        _nav.Pop("UIFloor3");
        yield return Wait(() => !(_nav.FirstView is UIFloor3));
        End();
    }

    internal static void ValidateEffects()
    {
        var registered = new HashSet<UIEffectType>();
        foreach (var effect in Resources.LoadAll<UIParticleEffect>("ObjectPool/Effect/"))
            if ((int)effect.Type < 0 || effect.Type >= UIEffectType.Length || !registered.Add(effect.Type))
                throw new InvalidOperationException($"Duplicate or invalid effect: {effect.name} / {effect.Type}");
        foreach (var type in new[] { UIEffectType.Type1, UIEffectType.Type2, UIEffectType.Type3 })
            if (!registered.Contains(type)) throw new InvalidOperationException("Missing UI effect: " + type);
    }

    // Separate diagnostic frames: enabling the CPU profiler changes timings, so never mix these into a window.
    private static IEnumerator TraceCpu(string phase, Action action = null)
    {
        if (ProfilerDriver.enabled || ProfilerDriver.profileEditor)
        {
            _report.unavailable.Add("Profiler already in use: " + phase);
            yield break;
        }
        int first = ProfilerDriver.lastFrameIndex;
        try
        {
            _profiling = true;
            ProfilerDriver.enabled = true;
            for (int i = 0; i < 36; i++)
            {
                if (i == 5) action?.Invoke();
                yield return null;
            }
        }
        finally { ProfilerDriver.enabled = false; _profiling = false; }
        int last = ProfilerDriver.lastFrameIndex;
        CaptureTrace(phase, Math.Max(first + 1, last - 30), last, true);
        double cooldownUntil = Time.realtimeSinceStartupAsDouble + 1d;
        while (Time.realtimeSinceStartupAsDouble < cooldownUntil)
            yield return null;
    }

    private static void CaptureTrace(string phase, int firstFrame, int lastFrame, bool save)
    {
        if (lastFrame < firstFrame)
            return;
        var trace = new Trace { phase = phase };
        var costs = new Dictionary<string, Cost>();
        for (int frame = firstFrame; frame <= lastFrame; frame++)
        {
            using var data = ProfilerDriver.GetRawFrameDataView(frame, 0);
            if (!data.valid || data.threadName != "Main Thread") continue;
            trace.frames++;
            var parents = new Stack<(int end, Cost cost)>();
            for (int i = 0; i < data.sampleCount; i++)
            {
                while (parents.Count > 0 && parents.Peek().end < i) parents.Pop();
                string name = data.GetSampleName(i);
                if (!costs.TryGetValue(name, out var current)) costs[name] = current = new Cost { marker = name };
                double ms = data.GetSampleTimeMs(i);
                current.selfMs += ms;
                if (parents.Count > 0)
                {
                    var parent = parents.Peek().cost;
                    parent.selfMs -= ms;
                    if (name == "GC.Alloc" && data.GetSampleMetadataCount(i) > 0)
                    {
                        parent.bytes += data.GetSampleMetadataAsLong(i, 0);
                        parent.allocations++;
                    }
                }
                int children = data.GetSampleChildrenCountRecursive(i);
                if (children > 0) parents.Push((i + children, current));
            }
        }
        trace.markers = costs.Values.OrderByDescending(c => c.selfMs).Take(60)
            .Union(costs.Values.Where(c => c.allocations > 0)).ToList();
        _report.traces.Add(trace);
        if (save)
            Save();
    }
}
