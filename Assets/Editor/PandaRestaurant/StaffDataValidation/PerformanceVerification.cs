using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Muks.DataBind;
using Muks.MobileUI;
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
    private const string Key = CustomerPartyManualPlayBootstrap.PerformanceKey;
    private const string ModeKey = Key + ".Mode";
    private static string Mode => SessionState.GetString(ModeKey, "run");
    private static bool BookMode => Mode.StartsWith("book-", StringComparison.Ordinal);
    private static string Dir => Mode == "run" ? Root : BookMode ? Root + "PictorialBook/" : Root + Mode + "/";
    private const int Capacity = 32768;
    private static readonly List<Counter> Counters = new List<Counter>();
    private static readonly float[] Frames = new float[Capacity];
    private static readonly string[] Prefixes = { "CustomerController.", "StaffGroup.", "CleanerAction.", "EnhancementFairy.",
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
    private static bool _running, _stopping, _profiling;
    private static int _created, _guided;
    private static Row _row;
    private static int _frameCount, _gc;
    private static double _last, _start;

    [Serializable]
    private class Progress
    {
        public string id, startedUtc, status, scene, phase, utc;
        public int frame;
    }

    [Serializable]
    private sealed class Report : Progress
    {
        public string catalogs;
        public bool originalBackground, backgroundApplied, restored, sdk, login, offline, ads, iap;
        public int targetFps, vsync, queueLimit, width, height;
        public List<string> errors = new List<string>(), unavailable = new List<string>(), available = new List<string>();
        public List<Row> rows = new List<Row>();
        public List<Trace> traces = new List<Trace>();
        public List<BookCost> bookCosts = new List<BookCost>();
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
        public int frames, over16, over33, over50, collections, operations, minTeams, maxTeams, minFairies, maxFairies;
        public double seconds, average, p95, p99, max;
        public Snapshot before, after;
        public List<Metric> counters = new List<Metric>();
    }

    [Serializable]
    private sealed class Snapshot
    {
        public int objects, tweens, tweenComponents, customers, staff, teams, waiting, fairies, fairyPool, births;
        public int customerPool, smokePool, uiPool, coins, garbage, callsCreated, guides;
        public long managedBytes, totalAllocatedBytes;
        public int gachaSlots, customerSlots, statusSlots, previewSlots, activeSlots;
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
            if (prior.id == SessionState.GetString(Key, "")) _report = prior;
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
        if (!File.Exists(Root + "request.txt")) return;
        string request = File.ReadAllText(Root + "request.txt").Trim();
        if (request != "run" && request != "fairies" && request != "empty"
            && request != "book-before" && request != "book-after" && request != "book-first") return;
        File.Delete(Root + "request.txt");
        SessionState.SetString(ModeKey, request);
        Directory.CreateDirectory(Dir);
        _report = new Report { id = Guid.NewGuid().ToString("N"), startedUtc = DateTime.UtcNow.ToString("O"), status = "STARTING" };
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
        Save();
        SessionState.SetString(Key, _report.id);
        CustomerPartyStage1Preview.StartPerformance(request != "empty");
    }

    internal static void BeforeAwake()
    {
        if (_report == null || _report.status != "STARTING" || !CustomerPartyManualPlayBootstrap.BlockExternalStartup)
            throw new InvalidOperationException("Missing performance session.");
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
            _report.restored = matches && !Muks.BackEnd.BackendManager.ExistingInstance
                && (!_report.backgroundApplied || Application.runInBackground == _report.originalBackground);
            if (_report.status == "FINISHING") _report.status = !_report.restored ? "FAIL"
                : _report.errors.Count > 0 || _report.unavailable.Count > 0 ? "PARTIAL" : "COMPLETE";
            else if (_report.status == "STARTING" || _report.status == "RUNNING") _report.status = "INTERRUPTED";
            Save();
            if (BookMode && _report.restored && (_report.status == "COMPLETE" || _report.status == "PARTIAL"))
                File.Copy(Dir + "result.json", Dir + (Mode == "book-first" ? _report.id : Mode.Substring(5)) + ".json", true);
        }
        finally
        {
            SessionState.EraseString(Key);
            SessionState.EraseString(ModeKey);
            _report = null;
            _running = _stopping = _profiling = false;
        }
    }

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
        writer.WriteLine("scenario,frames,seconds,avgMs,p95Ms,p99Ms,maxMs,over16.67,over33.33,over50,collections,customers,staff,fairies,teams,activeObjects,tweens,managedBytes,totalAllocatedBytes,"
            + string.Join(",", Requested.Select(n => n + " avg," + n + " max")));
        foreach (var row in _report.rows)
        {
            var a = row.after;
            writer.Write(FormattableString.Invariant($"{row.name},{row.frames},{row.seconds:F3},{row.average:F3},{row.p95:F3},{row.p99:F3},{row.max:F3},{row.over16},{row.over33},{row.over50},{row.collections},{a.customers},{a.staff},{a.fairies},{a.teams},{a.objects},{a.tweens},{a.managedBytes},{a.totalAllocatedBytes}"));
            foreach (string n in Requested)
            {
                var m = row.counters.Find(x => x.name == n);
                writer.Write(m == null ? ",N/A,N/A" : FormattableString.Invariant($",{m.avg:F5},{m.peak:F5}"));
            }
            writer.WriteLine();
        }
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
        var active = Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None);
        var tweens = Object.FindObjectsByType<TweenData>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var snapshot = new Snapshot {
            objects = active.Length, tweens = tweens.Count(x => x.isActiveAndEnabled), tweenComponents = tweens.Length,
            customers = Object.FindObjectsByType<NormalCustomer>(FindObjectsSortMode.None).Length,
            staff = Object.FindObjectsByType<Staff>(FindObjectsSortMode.None).Count(x => x.isActiveAndEnabled && x.StaffData != null),
            teams = _customers.Count, waiting = _customers.WaitingPersonCount, callsCreated = _created, guides = _guided,
            fairies = _fairies ? _fairies.ActiveCount : 0, fairyPool = _fairies ? _fairies.PooledObjectCount : 0,
            births = _fairies ? _fairies.ActiveBirthCount : 0, customerPool = Size("_normalCustomerPool"),
            coins = Size("_coinPool"), garbage = Size("_garbagePool"),
            smokePool = ((ICollection)Field(_pool, "_smokeParitclePool")).Count,
            uiPool = ((Queue<UIParticleEffect>[])Field(_pool, "_uiEffectPool")).Sum(q => q.Count),
            managedBytes = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong(),
            totalAllocatedBytes = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()
        };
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
        return snapshot;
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
            if (!Requested.Contains(n) && !(bookMode && (n == "Layout" || n == "UGUI.Rendering.UpdateBatches"
                || n == "CanvasUpdateRegistry.PerformUpdate" || n == "Graphic_Rebuild"))
                && !Prefixes.Any(prefix => n.StartsWith(prefix, StringComparison.Ordinal))) continue;
            if (Counters.Any(c => c.name == n)) continue;
            var recorder = new ProfilerRecorder(handle, Capacity, ProfilerRecorderOptions.SumAllSamplesInFrame);
            if (!recorder.Valid) { recorder.Dispose(); continue; }
            Counters.Add(new Counter { name = n, recorder = recorder });
            _report.available.Add(n + " (" + d.UnitType + ")");
        }
    }

    private static IEnumerator Begin(string name)
    {
        _report.phase = name;
        Discover();
        Save();
        _row = new Row { name = name, before = SnapshotNow(), minTeams = int.MaxValue, minFairies = int.MaxValue };
        yield return null;
        yield return null;
        _frameCount = 0;
        _gc = GC.CollectionCount(0);
        foreach (var c in Counters) { c.recorder.Reset(); c.recorder.Start(); }
        _last = _start = Time.realtimeSinceStartupAsDouble;
    }

    private static void Sample()
    {
        double now = Time.realtimeSinceStartupAsDouble;
        float ms = (float)((now - _last) * 1000);
        _last = now;
        if (_frameCount == Capacity) throw new InvalidOperationException("Frame buffer full");
        Frames[_frameCount++] = ms;
        if (ms > 16.67) _row.over16++;
        if (ms > 33.33) _row.over33++;
        if (ms > 50) _row.over50++;
        _row.minTeams = Math.Min(_row.minTeams, _customers.Count);
        _row.maxTeams = Math.Max(_row.maxTeams, _customers.Count);
        int count = _fairies ? _fairies.ActiveCount : 0;
        _row.minFairies = Math.Min(_row.minFairies, count);
        _row.maxFairies = Math.Max(_row.maxFairies, count);
    }

    private static void End()
    {
        foreach (var c in Counters) c.recorder.Stop();
        _row.collections = GC.CollectionCount(0) - _gc;
        _row.seconds = _last - _start;
        _row.frames = _frameCount;
        _row.after = SnapshotNow();
        Array.Sort(Frames, 0, _frameCount);
        _row.average = _row.seconds * 1000 / _frameCount;
        _row.p95 = Frames[(int)Math.Ceiling(_frameCount * .95) - 1];
        _row.p99 = Frames[(int)Math.Ceiling(_frameCount * .99) - 1];
        _row.max = Frames[_frameCount - 1];
        foreach (var c in Counters)
        {
            int count = c.recorder.Count;
            if (count <= 0 || count >= Capacity) continue;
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
        _row = null;
        Save();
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

    private static IEnumerator Run()
    {
        _report.phase = "Warmup";
        yield return Wait(() => Time.timeSinceLevelLoad > 5, 30);
        _customers = Find<CustomerController>();
        _camera = Find<CameraController>();
        _canvas = Find<UIMainCanvas>();
        _nav = _canvas.GetComponent<MobileUINavigation>();
        _fairies = Find<EnhancementFairyHabitat>();
        _customers.OnAddCustomerHandler += Created;
        _customers.OnGuideCustomerHandler += Guided;
        _report.targetFps = Application.targetFrameRate;
        _report.vsync = QualitySettings.vSyncCount;
        _report.width = Screen.width;
        _report.height = Screen.height;
        _report.queueLimit = GameManager.Instance.MaxWaitCustomerCount;
        _report.catalogs = $"Furniture={FurnitureDataManager.Instance.GetFurnitureDataList().Count}; Kitchen={KitchenUtensilDataManager.Instance.GetKitchenUtensilDataList().Count}";
        if (BookMode)
        {
            Canvas.preWillRenderCanvases += BeforeCanvas;
            Canvas.willRenderCanvases += AfterCanvas;
            yield return Views("PictorialBookUI");
            if (Mode != "book-first") yield return BookChecks();
            yield break;
        }
        ValidateEffects();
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
        int passes = Mode == "book-first" ? 1 : 2;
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
                    for (int cycle = 0; cycle < 2; cycle++)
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
        yield return Drive(TraceCpu("FairyBase"));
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
        ((Button)Field(_nav.FirstView, "_popupStoreButton")).onClick.Invoke();
        yield return Wait(() => _nav.FirstView is UIPopupStore store && store.VisibleState == VisibleState.Appeared);
        var popup = (UIPopupStore)_nav.FirstView;
        _shop = new PopupStoreAccessReviewOwner("performance");
        _shop.Bind(popup);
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
        var trace = new Trace { phase = phase };
        var costs = new Dictionary<string, Cost>();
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
        for (int frame = Math.Max(first + 1, last - 30); frame <= last; frame++)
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
        Save();
    }
}
