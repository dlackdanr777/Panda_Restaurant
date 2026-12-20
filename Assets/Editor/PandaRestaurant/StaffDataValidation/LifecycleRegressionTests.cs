using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Muks.Tween;
using NUnit.Framework;
using PandaRestaurant.Editor.QAMachine;
using TMPro;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// FirstLoadingScene의 원본 루트를 깨우지 않고 메모리 Play에서 실제 프리팹과 PlayerLoop를 검사한다.
/// 요청 파일(Temp/LifecycleVerification/request.txt = "run")이 없으면 아무 동작도 하지 않는다.
/// </summary>
[InitializeOnLoad]
internal static class LifecycleRegressionTests
{
    private const int Repetitions = 100;
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string RequestDirectory = "Temp/LifecycleVerification";
    private const string RequestPath = RequestDirectory + "/request.txt";
    private const string ResultPath = RequestDirectory + "/result.json";
    private const string StateKey = "Panda.LifecycleVerification.State";
    private static Result _result;
    private static double _nextPoll;
    private static double _nextHeartbeat;
    private static bool _running;
    private static bool _stopping;
    private static bool _manual;
    private static int _lastObservedFrame = -1;
    private static string RunId => SessionState.GetString(CustomerPartyManualPlayBootstrap.LifecycleKey, "");
    private static readonly string[] Cases = { "Legacy", "Smoke", "UI", "Lifetime", "Canvas", "Floor", "Tween", "Unload" };

    [Serializable]
    private sealed class Result
    {
        public string runId = Guid.NewGuid().ToString("N");
        public string status = "STARTING", error, startedUtc = DateTime.UtcNow.ToString("O"), utc;
        public string startScene, currentScene, stage = "Play", lastPassed, progressUtc, exit, restoration, playerLoop;
        public double seconds;
        public int iteration, target, progressFrame, frame, unfocusedFrames;
        public float timeScale;
        public bool paused, focused, editorFocused, sdkInitialized, loggedIn, offlineOwner, originalBackground, runInBackground, backgroundApplied;
        public bool adManagerCreated, paymentManagerCreated, loadingFenceVerified;
        public int editorUnfocusedFrames;
        public bool timedOut;
        public List<string> metrics = new List<string>(), loggedErrors = new List<string>();
        public List<string> completed = new List<string>(), failed = new List<string>(), notRun = new List<string>(Cases);
    }

    static LifecycleRegressionTests()
    {
        EditorApplication.update += Poll;
        EditorApplication.playModeStateChanged += OnPlayChanged;
        if (RunId.Length > 0)
            _result = JsonUtility.FromJson<Result>(SessionState.GetString(StateKey, ""));
    }

    [MenuItem("Tools/Panda Restaurant/Customer Parties/Verify Effect Lifecycles")]
    private static void RunInMemoryPlay()
    {
        if (_running || RunId.Length != 0)
            return;
        if (!EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Request();
            return;
        }
        if (!QAExecutionSafety.CanRun(true, out string reason))
        {
            Debug.LogWarning("[Lifecycle verification] " + reason);
            return;
        }

        ObjectPoolManager owner = ObjectPoolManager.ExistingInstance;
        if (!owner || !owner.isActiveAndEnabled || Time.timeScale <= 0)
        {
            Debug.LogWarning("[Lifecycle verification] An active pool manager and advancing game time are required.");
            return;
        }
        _manual = true;
        _result = new Result();
        BeforeAwake();
        Begin(owner);
    }

    // 명시적 요청만 처리한다. 시작은 기존 Manual Play (Original) 시작기와 안전 펜스를 그대로 사용하고,
    // 종료도 기존 StopManual 복원 경로만 사용한다. 실패한 요청은 자동 재시도하지 않는다.
    private static void Poll()
    {
        if (_stopping || EditorApplication.isCompiling || EditorApplication.isUpdating)
            return;
        if (EditorApplication.isPlaying && _result != null && (_manual || RunId == _result.runId))
        {
            if (!_manual && Input.GetKeyDown(KeyCode.Escape))
            {
                _result.exit = "Escape";
                CustomerPartyStage1Preview.StopManual();
                return;
            }
            if (EditorApplication.timeSinceStartup >= _nextHeartbeat)
            {
                _nextHeartbeat = EditorApplication.timeSinceStartup + 10;
                _result.playerLoop = EditorApplication.isPaused ? "Editor paused" : Time.timeScale <= 0 ? "Time stopped"
                    : Time.frameCount == _result.frame ? "No frames since checkpoint" : "Advancing";
                Save();
            }
            if (BackEnd.Backend.IsInitialized || BackEnd.Backend.IsLogin
                || (!_manual && (LevelPlayBoot.Instance || AdManager.HasInstance || IAPManager.Instance)))
            {
                Finish(new InvalidOperationException("Live SDK detected."));
                return;
            }
            if (_running || EditorApplication.isPaused || Time.timeScale <= 0 || !_result.backgroundApplied)
                return;
            if (_result.status != "STARTING")
            {
                _result.exit = "Interrupted by assembly reload";
                CustomerPartyStage1Preview.StopManual();
                return;
            }
            if (!QAExecutionSafety.CanRunLifecycle(true, out string reason))
            {
                Finish(new InvalidOperationException(reason));
                return;
            }
            _result.loadingFenceVerified = true;
            try { Begin(ObjectPoolManager.Instance); }
            catch (Exception error) { Finish(error); }
            return;
        }

        if (EditorApplication.timeSinceStartup < _nextPoll) return;
        _nextPoll = EditorApplication.timeSinceStartup + 0.5;
        if (EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(RequestPath))
            return;

        string command;
        try
        {
            command = File.ReadAllText(RequestPath).Trim();
            File.Delete(RequestPath);
        }
        catch (IOException)
        {
            return;
        }
        if (command != "run")
            return;
        Request();
    }

    private static void Request()
    {
        _result = new Result();
        _stopping = false;
        if (!CustomerPartyStage1Preview.CanStart(out string refusal)
            || !QAExecutionSafety.CanRunLifecycle(false, out refusal) || EditorAccountSafety.IsArmed
            || SceneManager.sceneCount != 1 || SceneManager.GetActiveScene().path != CustomerPartyManualPlayBootstrap.LoadingPath)
        {
            _result.status = "NOT RUN";
            _result.error = refusal ?? "Requires only FirstLoadingScene and no armed account review.";
            Save();
            return;
        }
        Save();
        try
        {
            CustomerPartyStage1Preview.StartLifecycle(_result.runId);
        }
        catch (Exception error)
        {
            _result.status = "FAIL";
            _result.error = error.ToString();
            Save();
            throw;
        }
    }

    internal static void BeforeAwake()
    {
        if (!_manual && (_result == null || _result.runId != RunId || _result.status != "STARTING"))
            throw new InvalidOperationException("Missing lifecycle session.");
        _result.startScene = SceneManager.GetActiveScene().path;
        _result.originalBackground = Application.runInBackground;
        Application.runInBackground = true;
        _result.backgroundApplied = true;
        Application.logMessageReceived += CaptureLog;
        if (!Application.runInBackground) throw new InvalidOperationException("Background execution unavailable.");
        Save();
    }

    private static void Begin(ObjectPoolManager owner)
    {
        _running = true;
        _result.status = "RUNNING";
        _result.offlineOwner = Muks.BackEnd.BackendManager.ExistingInstance.IsEditorOfflineOwner;
        Save();
        owner.StartCoroutine(Drive(Run(owner), Finish));
    }

    private static void Finish(Exception error)
    {
        if (_stopping) return;
        _stopping = true;
        _running = false;
        if (error != null) Failure(error);
        _result.exit = "Runner requested stop";
        Save();
        if (_manual)
        {
            RestoreBackground();
            Restored(true);
        }
        else if (RunId == _result.runId)
            CustomerPartyStage1Preview.StopManual();
    }

    private static void OnPlayChanged(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.ExitingPlayMode || _result == null || (!_manual && RunId != _result.runId)) return;
        if (!_stopping)
        {
            _result.status = string.IsNullOrEmpty(_result.error) ? "INTERRUPTED" : "FAIL";
            if (string.IsNullOrEmpty(_result.exit)) _result.exit = "Play ended externally; cause unknown";
        }
        _stopping = true;
        RestoreBackground();
        Save();
        if (_manual) Restored(true);
    }

    private static void RestoreBackground()
    {
        Application.logMessageReceived -= CaptureLog;
        if (_result.backgroundApplied) Application.runInBackground = _result.originalBackground;
    }

    internal static void Restored(bool workspace)
    {
        if (_result == null) return;
        bool restored = workspace && (!_result.backgroundApplied || Application.runInBackground == _result.originalBackground)
            && (_manual || (!CustomerPartyManualPlayBootstrap.Active && !Muks.BackEnd.BackendManager.ExistingInstance));
        _result.restoration = (_manual ? "Attached session background only: " : "Workspace, memory and background: ") + restored;
        if (_result.status != "INTERRUPTED")
            _result.status = _result.timedOut ? "TIMEOUT" : restored && _result.failed.Count == 0
                && string.IsNullOrEmpty(_result.error) && !_result.sdkInitialized && !_result.loggedIn
                && (_manual || (_result.loadingFenceVerified && !_result.adManagerCreated && !_result.paymentManagerCreated))
                && _result.completed.Count == Cases.Length ? "PASS" : "FAIL";
        try { Save(); }
        finally
        {
            SessionState.EraseString(CustomerPartyManualPlayBootstrap.LifecycleKey);
            SessionState.EraseString(StateKey);
            _manual = _running = _stopping = false;
            _result = null;
        }
    }

    // 반복기 예외를 결과로 남긴다. 예외가 나도 Run의 finally가 검사용 Scene을 정리한다.
    private static IEnumerator Drive(IEnumerator inner, Action<Exception> completed)
    {
        while (true)
        {
            object current;
            try
            {
                if (!inner.MoveNext())
                    break;
                current = inner.Current;
            }
            catch (Exception error)
            {
                completed(error);
                yield break;
            }
            if (current is IEnumerator nested)
            {
                Exception failure = null;
                IEnumerator child = Drive(nested, error => failure = error);
                while (child.MoveNext()) yield return child.Current;
                if (failure != null)
                {
                    (inner as IDisposable)?.Dispose();
                    completed(failure);
                    yield break;
                }
            }
            else
            {
                yield return current;
                if (_lastObservedFrame != Time.frameCount)
                {
                    _lastObservedFrame = Time.frameCount;
                    if (!Application.isFocused) _result.unfocusedFrames++;
                    if (!UnityEditorInternal.InternalEditorUtility.isApplicationActive) _result.editorUnfocusedFrames++;
                }
            }
        }
        completed(null);
    }

    private static void CaptureLog(string message, string stackTrace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
        {
            string text = type + ": " + message;
            if (!_result.loggedErrors.Contains(text)) _result.loggedErrors.Add(text);
            // 기존 카탈로그의 빈 행과 미등록 이펙트는 수명주기 오류와 구분하되 원문은 남긴다.
            bool catalog = message.Trim() == "Id값이 이상합니다:"
                && (stackTrace.Contains("FurnitureDataManager") || stackTrace.Contains("KitchenUtensilDataManager"));
            bool missingType = stackTrace.Contains("UIEffectPooling")
                && Enumerable.Range(3, 3).Any(i => message.EndsWith("ObjectPool/Effect/Type" + i, StringComparison.Ordinal));
            if (type != LogType.Error || !(catalog || missingType))
            {
                if (string.IsNullOrEmpty(_result.error)) _result.error = text + "\n" + stackTrace;
                if (!_result.failed.Contains(_result.stage)) _result.failed.Add(_result.stage);
            }
        }
    }

    private static void Record(string message)
    {
        _result.metrics.Add(message);
        Debug.Log("[Lifecycle verification] " + message);
        Save();
    }

    private static void Save()
    {
        _result.utc = DateTime.UtcNow.ToString("O");
        _result.seconds = (DateTime.UtcNow - DateTime.Parse(_result.startedUtc, null, System.Globalization.DateTimeStyles.RoundtripKind)).TotalSeconds;
        _result.currentScene = SceneManager.GetActiveScene().path;
        _result.sdkInitialized |= BackEnd.Backend.IsInitialized;
        _result.loggedIn |= BackEnd.Backend.IsLogin;
        _result.runInBackground = Application.runInBackground;
        if (EditorApplication.isPlaying)
        {
            _result.frame = Time.frameCount;
            _result.focused = Application.isFocused;
            _result.editorFocused = UnityEditorInternal.InternalEditorUtility.isApplicationActive;
            _result.adManagerCreated |= LevelPlayBoot.Instance || AdManager.HasInstance;
            _result.paymentManagerCreated |= IAPManager.Instance;
            _result.paused = EditorApplication.isPaused;
            _result.timeScale = Time.timeScale;
        }
        string json = JsonUtility.ToJson(_result, true);
        if (!_manual && _result.status != "NOT RUN") SessionState.SetString(StateKey, json);
        Directory.CreateDirectory(RequestDirectory);
        string pending = ResultPath + ".tmp";
        File.WriteAllText(pending, json);
        // Windows readers can briefly hold the destination without FileShare.Delete.
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                if (File.Exists(ResultPath)) File.Replace(pending, ResultPath, null);
                else File.Move(pending, ResultPath);
                break;
            }
            catch (IOException error) when (attempt < 3 && File.Exists(pending))
            {
                Debug.LogWarning("[Lifecycle verification] Retrying result publication: " + error.Message);
                System.Threading.Thread.Sleep(10);
            }
        }
    }

    private static void Progress(int iteration, int target = Repetitions)
    {
        _result.iteration = iteration;
        _result.target = target;
        _result.progressUtc = DateTime.UtcNow.ToString("O");
        _result.progressFrame = Time.frameCount;
        if (iteration % 10 == 0 || iteration == target) Save();
    }

    private static void Failure(Exception error)
    {
        _result.failed.Add(_result.stage);
        _result.error += $"{_result.stage}: {error}\n";
        _result.timedOut |= error is TimeoutException;
        Save();
    }

    private static IEnumerator Check(string name, IEnumerable steps)
    {
        _result.stage = name;
        _result.notRun.Remove(name);
        Progress(0, 0);
        Exception failure = null;
        yield return Drive(steps.GetEnumerator(), error => failure = error);
        if (failure != null)
        {
            Failure(failure);
            yield break;
        }
        if (_result.failed.Contains(name)) yield break;
        _result.completed.Add(name);
        _result.lastPassed = name;
        Progress(_result.target, _result.target);
    }

    private static IEnumerable Legacy(ObjectPoolManager gamePool)
    {
        int completions = 0;
        IEnumerator hide = LegacyHide(() => completions++);
        gamePool.StartCoroutine(hide);
        yield return null;
        yield return null;
        gamePool.StartCoroutine(hide);
        yield return null;
        yield return null;
        Assert.That(completions, Is.EqualTo(1));
        Record("Legacy pattern (finished IEnumerator restarted): starts=2, completions=" + completions);
    }

    private static IEnumerator Run(ObjectPoolManager gamePool)
    {
        Scene scene = default;
        bool unloading = false;
        float started = Time.realtimeSinceStartup;
        try
        {
            yield return Check("Legacy", Legacy(gamePool));
            int handlersBefore = FloorSubscriberCount();

            scene = SceneManager.CreateScene("Effect lifecycle verification " + Guid.NewGuid().ToString("N"));
            GameObject canvas = NewObject(scene, "Test Canvas", typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            GameObject poolHost = NewObject(scene, "Test Pool");
            poolHost.SetActive(false);
            ObjectPoolManager pool = poolHost.AddComponent<ObjectPoolManager>();
            Set(pool, "_uiEffectParent", canvas.transform);
            Invoke(pool, "UIEffectPooling");
            Invoke(pool, "SmokeParticlePooling");
            GameObject smokeParent = Get<GameObject>(pool, "_particleParent");
            smokeParent.transform.SetParent(null, false);
            SceneManager.MoveGameObjectToScene(smokeParent, scene);

            var smoke = Get<Queue<SmokeParticle>>(pool, "_smokeParitclePool");
            var allUI = Get<Queue<UIParticleEffect>[]>(pool, "_uiEffectPool");
            var ui = allUI[(int)UIEffectType.Type1];
            Vector3 pos = new Vector3(1000, 1000, 1000);
            Quaternion rot = Quaternion.Euler(0, 37, 0);
            SmokeParticle RentSmoke()
            {
                SmokeParticle particle = pool.SpawnSmokeParticle(pos, rot, 1.5f);
                Assert.That(particle.transform.position, Is.EqualTo(pos));
                Assert.That(Quaternion.Angle(particle.transform.rotation, rot), Is.LessThan(0.05f));
                Assert.That(particle.transform.localScale, Is.EqualTo(Vector3.one * 1.5f));
                particle.Play();
                ParticleSystem system = particle.GetComponent<ParticleSystem>();
                int emitted = system.particleCount;
                particle.Play();
                Assert.That(system.particleCount, Is.EqualTo(emitted));
                return particle;
            }
            UIParticleEffect RentUI() => pool.SpawnUIEffect(UIEffectType.Type1, pos, Quaternion.identity);

            yield return Check("Smoke", VerifyPool("Smoke", smoke, RentSmoke, pool.DespawnSmokeParticle, 11));
            yield return Check("UI", VerifyPool("UI", ui, RentUI, effect => pool.DespawnUIEffect(effect.Type, effect), 21));
            yield return Check("Lifetime", VerifyLifetime());
            yield return Check("Canvas", VerifyCanvas());
            yield return Check("Floor", VerifyFloorEvent(scene));
            yield return Check("Tween", VerifyTweens(scene));
            yield return Check("Unload", VerifyUnload());

            IEnumerable VerifyLifetime()
            {
                ParticleSystem extendedSystem = ui.Peek().GetComponentInChildren<ParticleSystem>(true);
                ParticleSystem.MainModule settings = extendedSystem.main;
                ParticleSystem.MinMaxCurve savedLifetime = settings.startLifetime;
                settings.startLifetime = 1.2f;
                UIParticleEffect extended = RentUI();
                float emissionEnd = Time.time + settings.duration;
                yield return Until(() => Time.time > emissionEnd || !extended.gameObject.activeSelf);
                Assert.That(extended.gameObject.activeSelf && extendedSystem.IsAlive(true) && extendedSystem.particleCount > 0, Is.True,
                    "Particles must still be visible beyond the emission duration.");
                yield return Until(() => ui.Count == 21);
                AssertReturned(ui, 21);
                settings.startLifetime = savedLifetime;

                Record("Extended lifetime: alive beyond emission; all 21 returned.");
                foreach (var type in Resources.LoadAll<UIParticleEffect>("ObjectPool/Effect/")
                    .Select(effect => effect.Type).Distinct().Where(type => type != UIEffectType.Type1))
                {
                    UIParticleEffect effect = pool.SpawnUIEffect(type, pos, Quaternion.identity);
                    yield return Until(() => !effect.gameObject.activeSelf);
                    AssertReturned(allUI[(int)type], 10);
                    Record("Additional registered effect returned: " + type);
                }
            }

            IEnumerable VerifyCanvas()
            {
                int warmUI = ui.Count;
                int uiObjectsBefore = canvas.GetComponentsInChildren<UIParticleEffect>(true).Length;
                UIParticleEffect reopened = RentUI();
                for (int i = 0; i < Repetitions; i++)
                {
                    canvas.SetActive(false);
                    Assert.That(Get<Coroutine>(reopened, "_hideCoroutine"), Is.Null);
                    canvas.SetActive(true);
                    pool.DespawnUIEffect(reopened.Type, reopened);
                    reopened = RentUI();
                    AssertReturned(ui, warmUI - 1);
                    Progress(i + 1);
                }
                reopened.gameObject.SetActive(false);
                AssertReturned(ui, warmUI);
                UIParticleEffect[] uiObjects = canvas.GetComponentsInChildren<UIParticleEffect>(true);
                Assert.That(uiObjects.Length, Is.EqualTo(uiObjectsBefore));
                Assert.That(uiObjects.All(item => !item.gameObject.activeSelf));
                Record($"UI parent close/open x{Repetitions} during playback: objects before={uiObjectsBefore}, after={uiObjects.Length}, " +
                    $"Type1 pooled={ui.Count}, distinct={ui.Distinct().Count()}, active={uiObjects.Count(item => item.gameObject.activeSelf)}");

                reopened = RentUI();
                canvas.SetActive(false);
                Invoke(pool, "FlushDisabledEffects");
                AssertReturned(ui, warmUI);
                canvas.SetActive(true);
                yield return null;
            }

            IEnumerable VerifyUnload()
            {
                UIParticleEffect lastUI = RentUI();
                SmokeParticle lastSmoke = RentSmoke();
                var behaviours = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true)).ToArray();
                int managerCount = Object.FindObjectsByType<ObjectPoolManager>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
                AsyncOperation unload = SceneManager.UnloadSceneAsync(scene);
                Assert.That(unload, Is.Not.Null);
                unloading = true;
                yield return unload;
                Assert.That(scene.isLoaded, Is.False);
                Assert.That(behaviours.All(item => !item), Is.True);
                Assert.That(Get<Coroutine>(lastUI, "_hideCoroutine"), Is.Null);
                Assert.That(Get<Coroutine>(lastSmoke, "_hideCoroutine"), Is.Null);
                Assert.That(FloorSubscriberCount(), Is.EqualTo(handlersBefore));
                Assert.That(ObjectPoolManager.ExistingInstance, Is.SameAs(gamePool));
                Assert.That(Object.FindObjectsByType<ObjectPoolManager>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length,
                    Is.EqualTo(managerCount - 1));
                Record($"Scene unload: pool managers before={managerCount}, after={managerCount - 1}, " +
                    $"game pool unchanged={ReferenceEquals(ObjectPoolManager.ExistingInstance, gamePool)}, " +
                    $"destroyed behaviours={behaviours.Length}, remaining hide handles=0, floor subscribers={handlersBefore}->{FloorSubscriberCount()}, " +
                    $"elapsed={Time.realtimeSinceStartup - started:F1}s");
            }
        }
        finally
        {
            if (!unloading && scene.IsValid() && scene.isLoaded)
                SceneManager.UnloadSceneAsync(scene);
        }
    }

    private static IEnumerable VerifyPool<T>(string name, Queue<T> queue, Func<T> rent, Action<T> despawn, int capacity)
        where T : Component
    {
        AssertReturned(queue, 10);
        var initial = new HashSet<T>(queue);
        int prewarmed = initial.Count;
        var wave = new List<T>(capacity);
        for (int pass = 0; pass < 3; pass++)
        {
            while (wave.Count < capacity)
                wave.Add(rent());
            Record($"{name} wave {pass + 1}: concurrent={capacity}, new Instantiate={wave.Count(item => !initial.Contains(item))}, " +
                $"active={wave.Count(item => item.gameObject.activeInHierarchy)}, " +
                $"running hide coroutines={wave.Count(item => Get<Coroutine>(item, "_hideCoroutine") != null)}, pooled={queue.Count}");
            Assert.That(wave.Distinct().Count(), Is.EqualTo(capacity));
            Assert.That(wave.All(item => item.gameObject.activeInHierarchy && Get<Coroutine>(item, "_hideCoroutine") != null));
            Assert.That(queue, Is.Empty);
            if (pass == 0)
            {
                Assert.That(wave.Count(item => !initial.Contains(item)), Is.EqualTo(capacity - initial.Count));
                initial.UnionWith(wave);
            }
            else
            {
                Assert.That(initial.SetEquals(wave), Is.True, "Unexpected Instantiate after warm-up.");
            }
            yield return Until(() => queue.Count >= capacity);
            Record($"{name} wave {pass + 1} returned: pooled={queue.Count}, distinct={queue.Distinct().Count()}, " +
                $"active={initial.Count(item => item && item.gameObject.activeSelf)}, total objects={initial.Count}");
            AssertReturned(queue, capacity);
            wave.Clear();
            Progress(pass + 1, 3);
        }

        T reused = queue.Dequeue();
        T[] others = queue.ToArray();
        queue.Clear();
        queue.Enqueue(reused);

        T first = rent();
        IEnumerator stale = (IEnumerator)Invoke(first, "StartHide", Get<int>(first, "_playVersion"));
        Assert.That(stale.MoveNext(), Is.True);
        first.gameObject.SetActive(false);
        despawn(first);
        AssertReturned(queue, 1);

        int naturalReturns = 0;
        int ignoredDuplicateReturns = 0;
        Progress(0);
        float loopStarted = Time.realtimeSinceStartup;
        long allocated = 0;
        int samples = 0;
        try
        {
            // PlayerLoop 전체를 기록하면 Editor 자체 할당이 섞이고 원시 샘플 버퍼가 넘친다.
            // 동기 대여(재생 및 대여 검증 포함) 구간만 매번 독립적으로 측정한다.
            for (int i = 0; i < Repetitions; i++)
            {
                T item;
                using (var recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC.Alloc", 65536,
                    ProfilerRecorderOptions.StartImmediately | ProfilerRecorderOptions.CollectOnlyOnCurrentThread))
                {
                    item = rent();
                    recorder.Stop();
                    int count = recorder.Count;
                    if (!recorder.Valid || recorder.WrappedAround || count >= recorder.Capacity)
                        throw new InvalidOperationException($"GC.Alloc invalid or truncated: {count}/{recorder.Capacity}");
                    for (int sample = 0; sample < count; sample++)
                        allocated += recorder.GetSample(sample).Value;
                    samples += count;
                }
                Assert.That(item, Is.SameAs(reused));
                if (i == 0)
                    Assert.That(stale.MoveNext(), Is.False, "A stale completion must not return the new rental.");
                Assert.That(Get<Coroutine>(item, "_hideCoroutine"), Is.Not.Null);
                yield return Until(() => queue.Count > 0);
                Assert.That(queue.Count == 1 && !item.gameObject.activeSelf, Is.True, $"{name} rental {i + 1} was not returned naturally.");
                naturalReturns++;
                despawn(item);
                if (queue.Count == 1)
                    ignoredDuplicateReturns++;
                AssertReturned(queue, 1);
                Progress(i + 1);
            }
            Record($"{name} same object x{Repetitions}: natural returns={naturalReturns}, duplicate return calls ignored={ignoredDuplicateReturns}, " +
                $"pooled={queue.Count}, distinct={queue.Distinct().Count()}, active={(queue.Peek().gameObject.activeSelf ? 1 : 0)}, " +
                $"running hide coroutines={(Get<Coroutine>(queue.Peek(), "_hideCoroutine") != null ? 1 : 0)}, " +
                $"loop={Time.realtimeSinceStartup - loopStarted:F2}s, synchronous rent only, main-thread GC.Alloc incl. rent assertions: samples={samples}, bytes={allocated}");
            Assert.That(samples, Is.GreaterThan(0), "No main-thread allocation samples.");
        }
        finally
        {
            foreach (T item in others)
                queue.Enqueue(item);
        }
        AssertReturned(queue, capacity);
        Record($"{name}: prewarmed={prewarmed}, final pooled={queue.Count}, distinct={queue.Distinct().Count()}, " +
            $"active={queue.Count(item => item.gameObject.activeSelf)}");
    }

    private static IEnumerator LegacyHide(Action completed)
    {
        yield return null;
        completed();
    }

    private static IEnumerable VerifyFloorEvent(Scene scene)
    {
        GameObject node = NewObject(scene, "Floor Group", typeof(RectTransform), typeof(Button));
        TextMeshProUGUI label = NewObject(scene, "Floor Label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        Button button = node.GetComponent<Button>();
        UIFloorButtonGroup group = node.AddComponent<UIFloorButtonGroup>();
        Set(group, "_toggleButton", button);
        Set(group, "_floorText", label);
        int clicks = 0;
        int otherClicks = 0;
        button.onClick.AddListener(() => otherClicks++);
        for (int i = 0; i < Repetitions; i++)
        {
            group.Init(null, () => clicks++, null);
            Progress(i + 1);
        }

        Delegate[] handlers = FloorHandlers(group);
        Assert.That(handlers, Has.Length.EqualTo(1));
        label.text = "stale text";
        handlers[0].DynamicInvoke();
        string currentLabel = label.text;
        Assert.That(currentLabel, Is.EqualTo(Get<bool>(group, "_isVIPUnlocked") ? "VIP\uB8F8" : "1\uCE35"));
        Set(group, "_isVIPUnlocked", true);
        button.onClick.Invoke();
        Assert.That(clicks, Is.EqualTo(1));
        Record($"Floor Init x{Repetitions}: own static handlers={handlers.Length}, VIP toggle callbacks per click={clicks}, " +
            $"other click listeners preserved={otherClicks}");
        int maxDisabledHandlers = 0;
        int minEnabledHandlers = int.MaxValue;
        for (int i = 0; i < Repetitions; i++)
        {
            node.SetActive(false);
            maxDisabledHandlers = Math.Max(maxDisabledHandlers, FloorHandlers(group).Length);
            Assert.That(FloorHandlers(group), Is.Empty);
            node.SetActive(true);
            minEnabledHandlers = Math.Min(minEnabledHandlers, FloorHandlers(group).Length);
            Assert.That(FloorHandlers(group), Has.Length.EqualTo(1));
            Assert.That(label.text, Is.EqualTo(currentLabel));
            Progress(i + 1);
        }
        Record($"Floor disable/enable x{Repetitions}: max handlers while disabled={maxDisabledHandlers}, " +
            $"handlers after each enable={minEnabledHandlers}..{FloorHandlers(group).Length}");
        Object.Destroy(group);
        yield return null;
        Assert.That(FloorHandlers(group), Is.Empty);
        label.text = "destroyed group was not called";
        handlers[0].DynamicInvoke();
        Assert.That(label.text, Is.EqualTo("destroyed group was not called"));

        UIFloorButtonGroup replacement = node.AddComponent<UIFloorButtonGroup>();
        Set(replacement, "_toggleButton", button);
        Set(replacement, "_floorText", label);
        replacement.Init(null, () => clicks++, null);
        label.text = "replacement";
        FloorHandlers(replacement).Single().DynamicInvoke();
        Assert.That(label.text, Is.EqualTo(currentLabel));
        Set(replacement, "_isVIPUnlocked", true);
        Assert.That(FloorHandlers(replacement), Has.Length.EqualTo(1));
        button.onClick.Invoke();
        Assert.That(clicks, Is.EqualTo(2));
        Assert.That(otherClicks, Is.EqualTo(2));
        Record($"Floor destroy/replace: destroyed handlers={FloorHandlers(group).Length}, stale event effects=0, " +
            $"replacement handlers={FloorHandlers(replacement).Length}, toggle callbacks after replacement click={clicks - 1}");
    }

    private static IEnumerable VerifyTweens(Scene scene)
    {
        GameObject target = NewObject(scene, "Tween Target");
        GameObject ui = NewObject(scene, "Tween UI Target", typeof(RectTransform), typeof(Image));
        GameObject node = NewObject(scene, "Tween Owner", typeof(RectTransform));
        node.SetActive(false);
        var scale = node.AddComponent<TweenScaleLoop>();
        var fill = node.AddComponent<TweenImageAmountLoop>();
        var anchor = node.AddComponent<LoopTweenAnchoredPosition>();
        var animation = node.AddComponent<EnabledScaleAnimation>();
        Set(scale, "_target", target);
        Set(scale, "_startDelay", 0.1f);
        Set(scale, "_firstDuration", 0.5f);
        Set(fill, "_target", ui.GetComponent<Image>());
        Set(fill, "_startDelay", 0.1f);
        Set(fill, "_duration", 0.5f);
        Set(anchor, "_target", ui.GetComponent<RectTransform>());
        Set(anchor, "_duration", 0.5f);
        Set(anchor, "_movePos", new Vector2(20, 30));
        Set(animation, "_target", target);
        Set(animation, "_duration", 0.2f);
        int completions = 0;
        animation.SetCallBack(null, null, () =>
        {
            if (++completions != 1)
                return;
            animation.enabled = false;
            animation.enabled = true;
        });

        TweenData shared = target.TweenScale(Vector3.one, 600f);
        for (int i = 0; i < Repetitions; i++)
        {
            node.SetActive(true);
            Assert.That(scale.IsInvoking("TweenStart") && fill.IsInvoking("TweenStart"), Is.True);
            node.SetActive(false);
            Assert.That(scale.IsInvoking() || fill.IsInvoking(), Is.False);
            Assert.That(TweenOf(anchor).enabled || TweenOf(animation).enabled, Is.False);
            Assert.That(shared.enabled, Is.True);
            Progress(i + 1);
        }
        Assert.That(TweenOf(scale), Is.Null);
        Assert.That(TweenOf(fill), Is.Null);
        Record($"Tween enable/disable x{Repetitions} inside start delay: pending Invoke after disable=0, " +
            $"enabled owned tweens after disable=0, loop tweens created=0, shared tween on same target preserved={shared.enabled}");

        node.SetActive(true);
        yield return Until(() => TweenOf(scale) && TweenOf(fill));
        Assert.That(TweenOf(scale).enabled && TweenOf(fill).enabled, Is.True);
        Action staleScale = PendingCompletion(TweenOf(scale));
        Action staleFill = PendingCompletion(TweenOf(fill));
        node.SetActive(false);
        Assert.That(new MonoBehaviour[] { scale, fill, anchor, animation }.All(item => !TweenOf(item).enabled));
        node.SetActive(true);
        staleScale();
        staleFill();
        Assert.That(TweenOf(scale).enabled || TweenOf(fill).enabled, Is.False);
        yield return Until(() => completions >= 2);
        Assert.That(completions, Is.EqualTo(2));
        Assert.That(TweenOf(scale).enabled && TweenOf(fill).enabled, Is.True);
        Assert.That(target.GetComponents<TweenTransformScale>(), Has.Length.EqualTo(3));
        Assert.That(ui.GetComponents<TweenImageFillAmount>(), Has.Length.EqualTo(1));
        Record("Tween stale completion after re-enable: stale callbacks that restarted a loop=0, " +
            $"EnabledScaleAnimation completions={completions} (one per enable), " +
            $"scale tween components on target={target.GetComponents<TweenTransformScale>().Length} (2 owned + 1 shared), " +
            $"fill tween components={ui.GetComponents<TweenImageFillAmount>().Length}");

        node.SetActive(false);
        Object.Destroy(node);
        yield return null;
        yield return null;
        Assert.That(target.GetComponents<TweenTransformScale>(), Has.Length.EqualTo(1));
        Assert.That(ui.GetComponents<TweenData>(), Is.Empty);
        Assert.That(shared.enabled, Is.True);
        Record($"Tween owner destroyed: remaining owned tweens=0, remaining tween components on target=" +
            $"{target.GetComponents<TweenTransformScale>().Length} (shared), on UI target={ui.GetComponents<TweenData>().Length}, " +
            $"shared tween still running={shared.enabled}");
    }

    private static void AssertReturned<T>(Queue<T> queue, int capacity) where T : Component
    {
        Assert.That(queue.Count, Is.EqualTo(capacity));
        Assert.That(queue.Distinct().Count(), Is.EqualTo(capacity));
        Assert.That(queue.All(item => item && !item.gameObject.activeSelf && Get<Coroutine>(item, "_hideCoroutine") == null));
    }

    private static int FloorSubscriberCount() => ((Delegate)typeof(UserInfo)
        .GetField("OnChangeFloorHandler", BindingFlags.Static | BindingFlags.NonPublic)
        .GetValue(null))?.GetInvocationList().Length ?? 0;

    private static Delegate[] FloorHandlers(UIFloorButtonGroup group)
    {
        FieldInfo field = typeof(UserInfo).GetField("OnChangeFloorHandler", BindingFlags.Static | BindingFlags.NonPublic);
        var handler = (Delegate)field.GetValue(null);
        return handler?.GetInvocationList().Where(item => ReferenceEquals(item.Target, group)).ToArray() ?? Array.Empty<Delegate>();
    }

    private static Action PendingCompletion(TweenData tween)
    {
        var pending = (Dictionary<int, Action>)typeof(TweenData).GetField("_onCompletedDic", PrivateInstance).GetValue(tween);
        return pending.Values.Single();
    }

    private static TweenData TweenOf(MonoBehaviour owner) => Get<TweenData>(owner, "_tweenData");
    private static IEnumerator Until(Func<bool> ready)
    {
        float deadline = Time.time + 8f;
        while (!ready())
        {
            if (Time.time >= deadline)
                throw new TimeoutException("Condition unmet after 8 seconds of advancing game time.");
            yield return null;
        }
    }

    private static GameObject NewObject(Scene scene, string name, params Type[] components)
    {
        var gameObject = new GameObject(name, components);
        SceneManager.MoveGameObjectToScene(gameObject, scene);
        return gameObject;
    }

    private static T Get<T>(object target, string name) => (T)target.GetType().GetField(name, PrivateInstance).GetValue(target);
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, PrivateInstance).SetValue(target, value);
    private static object Invoke(object target, string name, params object[] args) =>
        target.GetType().GetMethod(name, PrivateInstance).Invoke(target, args);
}
