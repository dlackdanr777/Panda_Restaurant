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
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// 원본 Stage1 메모리 Play에서 실제 프리팹과 PlayerLoop로 효과·이벤트·Tween 수명주기를 검사한다.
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
    private const string PendingKey = "Panda.LifecycleVerification.Pending";
    private const string StartedKey = "Panda.LifecycleVerification.Started";
    private const double ReadyTimeoutSeconds = 180;
    private static readonly List<string> _metrics = new List<string>();
    private static readonly List<string> _loggedErrors = new List<string>();
    private static bool _running;
    private static bool _finished;
    private static double _nextPoll;
    private static double _readySince;

    [Serializable]
    private sealed class Result
    {
        public string status, error, utc;
        public float seconds;
        public string[] metrics, loggedErrors;
    }

    static LifecycleRegressionTests()
    {
        EditorApplication.update += Poll;
    }

    [MenuItem("Tools/Panda Restaurant/Customer Parties/Verify Effect Lifecycles")]
    private static void RunInMemoryPlay()
    {
        if (_running)
            return;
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
        Begin(owner, false);
    }

    // 명시적 요청만 처리한다. 시작은 기존 Manual Play (Original) 시작기와 안전 펜스를 그대로 사용하고,
    // 종료도 기존 StopManual 복원 경로만 사용한다. 실패한 요청은 자동 재시도하지 않는다.
    private static void Poll()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.timeSinceStartup < _nextPoll)
            return;
        _nextPoll = EditorApplication.timeSinceStartup + 0.5;

        if (SessionState.GetBool(PendingKey, false))
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
            {
                SessionState.EraseBool(PendingKey);
                if (!File.Exists(ResultPath))
                    WriteResult("NOT RUN", "Play ended before the lifecycle verification started.", 0);
                return;
            }
            if (!EditorApplication.isPlaying || _running || _finished)
                return;

            double.TryParse(SessionState.GetString(StartedKey, "0"), out double started);
            string reason = null;
            ObjectPoolManager owner = ObjectPoolManager.ExistingInstance;
            bool ready = QAExecutionSafety.CanRun(true, out reason) && owner && owner.isActiveAndEnabled && Time.timeScale > 0;
            if (!ready)
            {
                _readySince = 0;
                if (EditorApplication.timeSinceStartup - started > ReadyTimeoutSeconds)
                {
                    _finished = true;
                    SessionState.EraseBool(PendingKey);
                    WriteResult("NOT RUN", "Memory Play was not ready: " + (reason ?? "no active pool manager or paused time"), 0);
                    CustomerPartyStage1Preview.StopManual();
                }
                return;
            }
            // 초기 화면 구성이 끝난 뒤 시작하도록 준비 상태가 2초 유지되기를 기다린다.
            if (_readySince <= 0)
                _readySince = EditorApplication.timeSinceStartup;
            if (EditorApplication.timeSinceStartup - _readySince >= 2)
                Begin(owner, true);
            return;
        }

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
        if (File.Exists(ResultPath))
            File.Delete(ResultPath);

        if (!CustomerPartyStage1Preview.CanStart(out string refusal) || EditorUtility.scriptCompilationFailed
            || PrefabStageUtility.GetCurrentPrefabStage() != null
            || Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
        {
            WriteResult("NOT RUN", "Refused before Play: " + (refusal ?? "compile error, prefab stage or unsaved scene"), 0);
            return;
        }

        FieldInfo staff = typeof(CustomerPartyStage1Preview).GetField("staffAi", BindingFlags.Static | BindingFlags.NonPublic);
        FieldInfo natural = typeof(CustomerPartyStage1Preview).GetField("naturalAi", BindingFlags.Static | BindingFlags.NonPublic);
        object previousStaff = staff?.GetValue(null);
        object previousNatural = natural?.GetValue(null);
        try
        {
            staff?.SetValue(null, false);
            natural?.SetValue(null, false);
            SessionState.SetBool(PendingKey, true);
            SessionState.SetString(StartedKey, EditorApplication.timeSinceStartup.ToString("R"));
            CustomerPartyStage1Preview.StartManual(ERestaurantFloorType.Floor1, false, false, null, 0);
        }
        catch (Exception error)
        {
            SessionState.EraseBool(PendingKey);
            WriteResult("NOT RUN", "Start failed: " + error.Message, 0);
        }
        finally
        {
            staff?.SetValue(null, previousStaff);
            natural?.SetValue(null, previousNatural);
        }
    }

    private static void Begin(ObjectPoolManager owner, bool stopAfterRun)
    {
        _metrics.Clear();
        _loggedErrors.Clear();
        float started = Time.realtimeSinceStartup;
        Application.logMessageReceived += CaptureLog;
        owner.StartCoroutine(Drive(Run(owner), error =>
        {
            Application.logMessageReceived -= CaptureLog;
            _finished = true;
            SessionState.EraseBool(PendingKey);
            string status = error == null ? "PASS" : "FAIL";
            WriteResult(status, error?.ToString(), Time.realtimeSinceStartup - started);
            Debug.Log("[Lifecycle verification] RESULT " + status + " " + Path.GetFullPath(ResultPath));
            if (stopAfterRun)
                EditorApplication.delayCall += CustomerPartyStage1Preview.StopManual;
        }));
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
            yield return current;
        }
        completed(null);
    }

    private static void CaptureLog(string message, string stackTrace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            _loggedErrors.Add(type + ": " + message);
    }

    private static void Record(string message)
    {
        _metrics.Add(message);
        Debug.Log("[Lifecycle verification] " + message);
    }

    private static void WriteResult(string status, string error, float seconds)
    {
        Directory.CreateDirectory(RequestDirectory);
        File.WriteAllText(ResultPath, JsonUtility.ToJson(new Result
        {
            status = status,
            error = error,
            utc = DateTime.UtcNow.ToString("O"),
            seconds = seconds,
            metrics = _metrics.ToArray(),
            loggedErrors = _loggedErrors.ToArray()
        }, true));
    }

    private static IEnumerator Run(ObjectPoolManager gamePool)
    {
        _running = true;
        Scene scene = default;
        bool unloading = false;
        float started = Time.realtimeSinceStartup;
        try
        {
            // 수정 전 방식 재현: 완료된 IEnumerator를 다시 StartCoroutine하면 본문이 실행되지 않는다.
            int legacyCompletions = 0;
            IEnumerator legacyHide = LegacyHide(() => legacyCompletions++);
            gamePool.StartCoroutine(legacyHide);
            yield return null;
            yield return null;
            gamePool.StartCoroutine(legacyHide);
            yield return null;
            yield return null;
            Assert.That(legacyCompletions, Is.EqualTo(1));
            Record("Legacy pattern (finished IEnumerator restarted): starts=2, completions=" + legacyCompletions);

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

            Assert.That(smoke.Count, Is.EqualTo(10));
            Assert.That(ui.Count, Is.EqualTo(10));
            foreach (object step in VerifyPool("Smoke", smoke, RentSmoke, pool.DespawnSmokeParticle, 11))
                yield return step;
            foreach (object step in VerifyPool("UI", ui, RentUI, effect => pool.DespawnUIEffect(effect.Type, effect), 21))
                yield return step;

            ParticleSystem extendedSystem = ui.Peek().GetComponentInChildren<ParticleSystem>(true);
            ParticleSystem.MainModule settings = extendedSystem.main;
            ParticleSystem.MinMaxCurve savedLifetime = settings.startLifetime;
            settings.startLifetime = 1.2f;
            UIParticleEffect extended = RentUI();
            yield return Until(() => extendedSystem.time >= settings.duration - 0.01f || !extended.gameObject.activeSelf);
            Assert.That(extended.gameObject.activeSelf && extendedSystem.IsAlive(true), Is.True,
                "Particles must still be visible beyond the emission duration.");
            yield return Until(() => ui.Count == 21);
            AssertReturned(ui, 21);
            settings.startLifetime = savedLifetime;

            foreach (UIEffectType type in new[] { UIEffectType.Type2, UIEffectType.Type3 })
            {
                UIParticleEffect effect = pool.SpawnUIEffect(type, pos, Quaternion.identity);
                yield return Until(() => !effect.gameObject.activeSelf);
                AssertReturned(allUI[(int)type], 10);
            }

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
            }
            reopened.gameObject.SetActive(false);
            AssertReturned(ui, warmUI);
            UIParticleEffect[] uiObjects = canvas.GetComponentsInChildren<UIParticleEffect>(true);
            Record($"UI parent close/open x{Repetitions} during playback: objects before={uiObjectsBefore}, after={uiObjects.Length}, " +
                $"Type1 pooled={ui.Count}, distinct={ui.Distinct().Count()}, active={uiObjects.Count(item => item.gameObject.activeSelf)}");

            reopened = RentUI();
            canvas.SetActive(false);
            Invoke(pool, "FlushDisabledEffects");
            AssertReturned(ui, warmUI);
            canvas.SetActive(true);

            foreach (object step in VerifyFloorEvent(scene))
                yield return step;
            foreach (object step in VerifyTweens(scene))
                yield return step;

            RentUI();
            RentSmoke();
            int managerCount = Object.FindObjectsByType<ObjectPoolManager>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            AsyncOperation unload = SceneManager.UnloadSceneAsync(scene);
            Assert.That(unload, Is.Not.Null);
            unloading = true;
            yield return unload;
            Assert.That(ObjectPoolManager.ExistingInstance, Is.SameAs(gamePool));
            Assert.That(Object.FindObjectsByType<ObjectPoolManager>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length,
                Is.EqualTo(managerCount - 1));
            Record($"Scene unload: pool managers before={managerCount}, after={managerCount - 1}, " +
                $"game pool unchanged={ReferenceEquals(ObjectPoolManager.ExistingInstance, gamePool)}, " +
                $"elapsed={Time.realtimeSinceStartup - started:F1}s");
        }
        finally
        {
            if (!unloading && scene.IsValid() && scene.isLoaded)
                SceneManager.UnloadSceneAsync(scene);
            _running = false;
        }
    }

    private static IEnumerable VerifyPool<T>(string name, Queue<T> queue, Func<T> rent, Action<T> despawn, int capacity)
        where T : Component
    {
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
        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        float loopStarted = Time.realtimeSinceStartup;
        for (int i = 0; i < Repetitions; i++)
        {
            T item = rent();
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
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        Record($"{name} same object x{Repetitions}: natural returns={naturalReturns}, duplicate return calls ignored={ignoredDuplicateReturns}, " +
            $"pooled={queue.Count}, distinct={queue.Distinct().Count()}, active={(queue.Peek().gameObject.activeSelf ? 1 : 0)}, " +
            $"running hide coroutines={(Get<Coroutine>(queue.Peek(), "_hideCoroutine") != null ? 1 : 0)}, " +
            $"loop={Time.realtimeSinceStartup - loopStarted:F2}s, managed allocations on main thread incl. test harness={allocated} bytes");

        foreach (T item in others)
            queue.Enqueue(item);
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
            group.Init(null, () => clicks++, null);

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
        replacement.Init(null, () => clicks++, null);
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
    private static WaitUntil Until(Func<bool> ready)
    {
        float deadline = Time.realtimeSinceStartup + 8f;
        return new WaitUntil(() => ready() || Time.realtimeSinceStartup >= deadline);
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
