#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Explicit offline microbenchmark. It does not run until requested by the demo/test host.
/// Measures real managed behaviour and SpriteRenderer property work, excluding GPU and scene rendering.
/// </summary>
public static class EnhancementFairyBenchmarks
{
    [Serializable]
    public sealed class Sample
    {
        public string name;
        public int ownedTypes;
        public int activeFairies;
        public int minimumActiveFairies = -1, maximumActiveFairies = -1;
        public int minimumPhysicalFairies = -1, maximumPhysicalFairies = -1;
        public int pooledObjects;
        public int steps;
        public double simulatedSeconds;
        public double elapsedMilliseconds;
        public double millisecondsPerStep;
        public double p95Milliseconds = -1, p99Milliseconds = -1, maximumMilliseconds = -1;
        public long managedBytes;
        public double managedBytesPerStep;
        public bool hiddenSimulationSuspended;
        public bool available = true;
        public bool completed = true;
        public string unavailableReason;
        public int physicsSyncs, pairChecks, furnitureConversions, floorMinYRecalculations;
        public int reconciliations, viewsCreated, viewsReused, spriteMeshReads, spriteMeshReuses;
        public int houseRequests = -1, houseRequestsAccepted = -1;
    }

    [Serializable]
    public sealed class Report
    {
        public string measuredUtc;
        public string unityVersion;
        public string platform;
        public bool editor;
        public bool playing;
        public int catalogEnhancementCount;
        public int warmupSteps;
        public bool managedAllocationCounterAvailable;
        public long allocationProbeBytes;
        public string scope = "Synchronous main-thread microbenchmark: real habitat logic and SpriteRenderer property updates, not GPU/render thread/actual frame rate/native allocations. Per-step Stopwatch calls and counter reads add measurement overhead; arrays and sorting are outside measured allocation/time windows. Managed bytes are GC.GetAllocatedBytesForCurrentThread; no forced GC. Birth samples include one acquisition and subsequent frames, exclude setup, and run silently in Edit Mode only. Visibility cycles call the habitat directly, not the camera. Physics samples initiate bodies through the solver, not screen picking or pointer input. House requests call the habitat directly, not the house touch handler, using default house settings and three synthetic furniture anchor sets.";
        public bool unityRandomStateUnchanged;
        public Sample[] samples;
    }

    /// <summary>Use the already detached demo catalogue; this never resolves ItemManager, UserInfo or the SDK.</summary>
    public static Report Run(IEnumerable<GachaItemData> catalog, int measuredSteps = 1200)
    {
        if (catalog == null) throw new ArgumentNullException(nameof(catalog));
        if (measuredSteps < 1 || measuredSteps > 12000) throw new ArgumentOutOfRangeException(nameof(measuredSteps));
        var items = catalog.Where(item => EnhancementFairyCatalog.IsEligible(item) && item.Sprite != null)
            .GroupBy(item => item.Id, StringComparer.Ordinal).Select(group => group.First())
            .OrderBy(item => item.Id, StringComparer.Ordinal).ToList();
        if (items.Count < 12) throw new InvalidOperationException("Supply at least 12 real enhancement items with sprites.");
        var sourceSettings = Resources.Load<EnhancementFairySettings>(EnhancementFairySettings.ResourcePath);
        if (sourceSettings == null) throw new InvalidOperationException("The checked-in fairy settings asset is required.");
        var settings = Object.Instantiate(sourceSettings);
        settings.hideFlags = HideFlags.HideAndDontSave;
        settings.MaxActive = 12;
        const int warmup = 120;
        const float dt = 1f / 60f;
        var randomBefore = UnityEngine.Random.state;
        bool allocationAvailable = ProbeAllocationCounter(out long probeBytes);
        try
        {
            var report = new Report
            {
                measuredUtc = DateTime.UtcNow.ToString("O"),
                unityVersion = Application.unityVersion,
                platform = Application.platform.ToString(),
                editor = Application.isEditor,
                playing = Application.isPlaying,
                catalogEnhancementCount = items.Count,
                warmupSteps = warmup,
                managedAllocationCounterAvailable = allocationAvailable,
                allocationProbeBytes = probeBytes,
                samples = new[]
                {
                    MeasureBrains(items, settings, warmup, measuredSteps, dt, allocationAvailable),
                    MeasureHabitat(items, settings, 0, 0, false, warmup, measuredSteps, dt, allocationAvailable),
                    MeasureHabitat(items, settings, 12, 0, false, warmup, measuredSteps, dt, allocationAvailable),
                    MeasureHabitat(items, settings, Mathf.Min(90, items.Count), 6, false, warmup, measuredSteps, dt, allocationAvailable),
                    MeasureHabitat(items, settings, Mathf.Min(90, items.Count), 12, false, warmup, measuredSteps, dt, allocationAvailable),
                    MeasureHabitat(items, settings, Mathf.Min(90, items.Count), 0, false, warmup, measuredSteps, dt, allocationAvailable),
                    MeasureHabitat(items, settings, Mathf.Min(90, items.Count), 0, true, warmup, measuredSteps, dt, allocationAvailable),
                    MeasureBirth(items, settings, false, measuredSteps, dt, allocationAvailable),
                    MeasureBirth(items, settings, true, measuredSteps, dt, allocationAvailable),
                    MeasureVisibilityCycles(items, settings, dt, allocationAvailable),
                    MeasurePhysics(items, settings, true, warmup, measuredSteps, dt, allocationAvailable),
                    MeasurePhysics(items, settings, false, warmup, measuredSteps, dt, allocationAvailable),
                    MeasureHouseRequests(items, settings, warmup, measuredSteps, dt, allocationAvailable)
                },
                unityRandomStateUnchanged = randomBefore.Equals(UnityEngine.Random.state)
            };
            if (!report.unityRandomStateUnchanged)
                throw new InvalidOperationException("Fairy benchmark unexpectedly modified the Unity/gacha random state.");
            if (!allocationAvailable)
                report.scope += " This runtime did not count a retained 8 KiB allocation; managedBytes=-1 means unavailable, not zero allocation.";
            return report;
        }
        finally { Object.DestroyImmediate(settings); }
    }

    public static Report WriteReport(string outputPath, IEnumerable<GachaItemData> catalog, int measuredSteps = 1200)
    {
        var report = Run(catalog, measuredSteps);
        string path = Path.GetFullPath(outputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, JsonUtility.ToJson(report, true));
        return report;
    }

    private static Sample MeasureBrains(List<GachaItemData> items, EnhancementFairySettings settings,
        int warmup, int measuredSteps, float dt, bool allocationAvailable)
    {
        var brains = new EnhancementFairyBrain[12];
        for (int i = 0; i < brains.Length; i++) brains[i] = new EnhancementFairyBrain(items[i].Id, settings);
        for (int i = 0; i < warmup; i++) StepBrains(brains, dt);
        var timer = new Stopwatch();
        long startBytes = allocationAvailable ? GC.GetAllocatedBytesForCurrentThread() : 0;
        timer.Start();
        for (int i = 0; i < measuredSteps; i++) StepBrains(brains, dt);
        timer.Stop();
        long allocated = allocationAvailable ? GC.GetAllocatedBytesForCurrentThread() - startBytes : -1;
        return SampleFor("12 independent brains", 12, 12, 0, measuredSteps, dt, timer, allocated, false);
    }

    private static void StepBrains(EnhancementFairyBrain[] brains, float dt)
    {
        for (int i = 0; i < brains.Length; i++)
            brains[i].Step(dt, brains[(i + 1) % brains.Length].GroundPosition, true);
    }

    private static Sample MeasureBirth(List<GachaItemData> items, EnhancementFairySettings settings,
        bool extraWaiting, int measuredSteps, float dt, bool allocationAvailable)
    {
        string name = extraWaiting ? "Five active births and one waiting birth" : "One confirmed birth";
        if (Application.isPlaying || SoundManager.TryGetExistingInstance() != null)
            return new Sample { name = name, available = false,
                unavailableReason = "Birth measurements require Edit Mode without an existing sound manager." };

        var host = new GameObject("Detached fairy birth microbenchmark") { hideFlags = HideFlags.HideAndDontSave };
        host.transform.position = new Vector3(10000f, 10000f, 0f);
        try
        {
            var arrivals = new EnhancementFairyArrivalQueue();
            var habitat = host.AddComponent<EnhancementFairyHabitat>();
            habitat.ConfigureOffline(items, Array.Empty<string>(), settings, arrivals);
            if (extraWaiting)
            {
                for (int i = 0; i < 5; i++)
                    if (!habitat.ConfirmAcquisition("benchmark-prepared-" + i, items[i]))
                        throw new InvalidOperationException(name + ": could not confirm a distinct arrival.");
                for (int i = 0; i < 600 && habitat.ActiveBirthCount < 5 && arrivals.PendingCount == 5; i++)
                    habitat.AdvancePreview(dt);
                if (habitat.ActiveBirthCount != 5 || arrivals.PendingCount != 5)
                    return new Sample { name = name, available = false,
                        unavailableReason = "The current settings did not allow five births to overlap." };
            }

            var ticks = new long[measuredSteps + 1];
            int syncs = habitat.PhysicsSyncCount, conversions = habitat.FurnitureCoordinateConversionCount;
            int floor = habitat.FloorMinYRecalculationCount, reconciliations = habitat.ReconcileCount;
            int creates = habitat.ViewCreateCount, reuses = habitat.ViewReuseCount;
            int reads = habitat.SpriteMeshReadCount, meshReuses = habitat.SpriteMeshReuseCount, pairChecks = 0;
            int used = 0, minActive = int.MaxValue, maxActive = 0;
            var timer = new Stopwatch();
            long startBytes = allocationAvailable ? GC.GetAllocatedBytesForCurrentThread() : 0;
            timer.Start();
            long started = Stopwatch.GetTimestamp();
            bool confirmed = habitat.ConfirmAcquisition("benchmark-measured-birth", items[extraWaiting ? 5 : 0]);
            ticks[used++] = Stopwatch.GetTimestamp() - started;
            if (!confirmed || extraWaiting && (habitat.ActiveBirthCount != 5 || arrivals.PendingCount != 6))
                throw new InvalidOperationException(name + ": the measured arrival did not enter the expected state.");
            for (int i = 0; i < measuredSteps && arrivals.PendingCount > 0; i++)
            {
                started = Stopwatch.GetTimestamp();
                habitat.AdvancePreview(dt);
                ticks[used++] = Stopwatch.GetTimestamp() - started;
                pairChecks += habitat.PhysicsLastPairChecks;
                minActive = Mathf.Min(minActive, habitat.ActiveCount);
                maxActive = Mathf.Max(maxActive, habitat.ActiveCount);
            }
            timer.Stop();
            long allocated = allocationAvailable ? GC.GetAllocatedBytesForCurrentThread() - startBytes : -1;
            var sample = SampleFor(name, habitat.OwnedTypeCount, habitat.ActiveCount, habitat.PooledObjectCount,
                used, dt, timer, allocated, false);
            sample.simulatedSeconds = (used - 1) * (double)dt;
            sample.completed = arrivals.PendingCount == 0;
            sample.minimumActiveFairies = minActive == int.MaxValue ? habitat.ActiveCount : minActive;
            sample.maximumActiveFairies = maxActive;
            sample.physicsSyncs = habitat.PhysicsSyncCount - syncs;
            sample.pairChecks = pairChecks;
            sample.furnitureConversions = habitat.FurnitureCoordinateConversionCount - conversions;
            sample.floorMinYRecalculations = habitat.FloorMinYRecalculationCount - floor;
            sample.reconciliations = habitat.ReconcileCount - reconciliations;
            sample.viewsCreated = habitat.ViewCreateCount - creates;
            sample.viewsReused = habitat.ViewReuseCount - reuses;
            sample.spriteMeshReads = habitat.SpriteMeshReadCount - reads;
            sample.spriteMeshReuses = habitat.SpriteMeshReuseCount - meshReuses;
            Array.Sort(ticks, 0, used);
            double millisecondsPerTick = 1000d / Stopwatch.Frequency;
            sample.p95Milliseconds = ticks[Mathf.CeilToInt(used * .95f) - 1] * millisecondsPerTick;
            sample.p99Milliseconds = ticks[Mathf.CeilToInt(used * .99f) - 1] * millisecondsPerTick;
            sample.maximumMilliseconds = ticks[used - 1] * millisecondsPerTick;
            return sample;
        }
        finally { Object.DestroyImmediate(host); }
    }

    private static Sample MeasureVisibilityCycles(List<GachaItemData> items, EnhancementFairySettings settings,
        float dt, bool allocationAvailable)
    {
        const string name = "30 detached habitat hide/show cycles";
        const int cycles = 30;
        if (Application.isPlaying || SoundManager.TryGetExistingInstance() != null)
            return new Sample { name = name, available = false,
                unavailableReason = "Visibility measurements require Edit Mode without an existing sound manager." };

        var host = new GameObject("Detached fairy visibility microbenchmark") { hideFlags = HideFlags.HideAndDontSave };
        host.transform.position = new Vector3(10000f, 10000f, 0f);
        try
        {
            var habitat = host.AddComponent<EnhancementFairyHabitat>();
            habitat.ConfigureOffline(items, items.Take(12).Select(item => item.Id), settings);
            if (habitat.ActiveCount != 12)
                throw new InvalidOperationException(name + ": could not prepare twelve fairies.");
            var witness = habitat.GetActiveBrain(0);
            var ticks = new long[cycles];
            int syncs = habitat.PhysicsSyncCount, conversions = habitat.FurnitureCoordinateConversionCount;
            int floor = habitat.FloorMinYRecalculationCount, reconciliations = habitat.ReconcileCount;
            int creates = habitat.ViewCreateCount, reuses = habitat.ViewReuseCount;
            int reads = habitat.SpriteMeshReadCount, meshReuses = habitat.SpriteMeshReuseCount, pairChecks = 0;
            bool suspended = true;
            var timer = new Stopwatch();
            long startBytes = allocationAvailable ? GC.GetAllocatedBytesForCurrentThread() : 0;
            timer.Start();
            for (int i = 0; i < cycles; i++)
            {
                long started = Stopwatch.GetTimestamp();
                habitat.SetFloorVisible(true, false);
                float elapsed = witness.ElapsedSeconds;
                habitat.AdvancePreview(dt);
                suspended &= !habitat.enabled && witness.ElapsedSeconds == elapsed;
                habitat.SetFloorVisible(true, true);
                habitat.AdvancePreview(dt);
                ticks[i] = Stopwatch.GetTimestamp() - started;
                pairChecks += habitat.PhysicsLastPairChecks;
            }
            timer.Stop();
            long allocated = allocationAvailable ? GC.GetAllocatedBytesForCurrentThread() - startBytes : -1;
            if (!suspended || habitat.ActiveCount != 12 || habitat.PooledObjectCount != 12
                || habitat.ViewCreateCount != creates)
                throw new InvalidOperationException(name + ": visibility or pool invariant failed.");
            var sample = SampleFor(name, habitat.OwnedTypeCount, habitat.ActiveCount, habitat.PooledObjectCount,
                cycles, dt, timer, allocated, true);
            sample.minimumActiveFairies = sample.maximumActiveFairies = 12;
            sample.physicsSyncs = habitat.PhysicsSyncCount - syncs;
            sample.pairChecks = pairChecks;
            sample.furnitureConversions = habitat.FurnitureCoordinateConversionCount - conversions;
            sample.floorMinYRecalculations = habitat.FloorMinYRecalculationCount - floor;
            sample.reconciliations = habitat.ReconcileCount - reconciliations;
            sample.viewsCreated = habitat.ViewCreateCount - creates;
            sample.viewsReused = habitat.ViewReuseCount - reuses;
            sample.spriteMeshReads = habitat.SpriteMeshReadCount - reads;
            sample.spriteMeshReuses = habitat.SpriteMeshReuseCount - meshReuses;
            Array.Sort(ticks);
            double millisecondsPerTick = 1000d / Stopwatch.Frequency;
            sample.p95Milliseconds = ticks[Mathf.CeilToInt(cycles * .95f) - 1] * millisecondsPerTick;
            sample.p99Milliseconds = ticks[Mathf.CeilToInt(cycles * .99f) - 1] * millisecondsPerTick;
            sample.maximumMilliseconds = ticks[cycles - 1] * millisecondsPerTick;
            return sample;
        }
        finally { Object.DestroyImmediate(host); }
    }

    private static Sample MeasurePhysics(List<GachaItemData> items, EnhancementFairySettings settings,
        bool dragging, int warmup, int measuredSteps, float dt, bool allocationAvailable)
    {
        string name = dragging ? "One solver-initiated drag" : "Five solver-initiated physical fairies";
        int requested = dragging ? 1 : 5;
        if (Application.isPlaying || SoundManager.TryGetExistingInstance() != null)
            return new Sample { name = name, available = false,
                unavailableReason = "Physics measurements require Edit Mode without an existing sound manager." };
        if (settings.Physics == null || !settings.Physics.Enabled
            || settings.Physics.SafeMaximumPhysicalFairies < requested)
            return new Sample { name = name, available = false,
                unavailableReason = "The current physics settings do not allow this scenario." };

        var host = new GameObject("Detached fairy physics microbenchmark") { hideFlags = HideFlags.HideAndDontSave };
        host.transform.position = new Vector3(10000f, 10000f, 0f);
        try
        {
            var habitat = host.AddComponent<EnhancementFairyHabitat>();
            habitat.ConfigureOffline(items, items.Take(12).Select(item => item.Id), settings);
            for (int i = 0; i < warmup; i++) habitat.AdvancePreview(dt);
            var selected = new EnhancementFairyPhysicsSolver.Body[requested];
            int selectedCount = 0;
            for (int i = 0; i < habitat.ActiveCount && selectedCount < requested; i++)
                if (habitat.TryGetPhysicsBody(habitat.GetActiveBrain(i).ItemId, out var body)
                    && body.Enabled && body.Eligible) selected[selectedCount++] = body;
            if (selectedCount != requested)
                return new Sample { name = name, available = false,
                    unavailableReason = "Not enough eligible visible fairies for the current physics bounds." };

            var starter = new EnhancementFairyPhysicsSolver();
            for (int i = 0; i < selected.Length; i++)
            {
                starter.BeginDrag(selected[i], settings.Physics);
                if (dragging) starter.SetDragTarget(selected[i], selected[i].Position + Vector2.up, settings.Physics);
                else starter.Release(selected[i], new Vector2(1f + i, 3f), settings.Physics);
            }
            if (habitat.PhysicalFairyCount != requested)
                throw new InvalidOperationException(name + ": could not prepare the requested physical bodies.");
            var ticks = new long[measuredSteps];
            int syncs = habitat.PhysicsSyncCount, conversions = habitat.FurnitureCoordinateConversionCount;
            int floor = habitat.FloorMinYRecalculationCount, reconciliations = habitat.ReconcileCount;
            int creates = habitat.ViewCreateCount, reuses = habitat.ViewReuseCount;
            int reads = habitat.SpriteMeshReadCount, meshReuses = habitat.SpriteMeshReuseCount, pairChecks = 0;
            int used = 0, minActive = int.MaxValue, maxActive = 0, minPhysical = requested, maxPhysical = requested;
            var timer = new Stopwatch();
            long startBytes = allocationAvailable ? GC.GetAllocatedBytesForCurrentThread() : 0;
            timer.Start();
            while (used < measuredSteps && habitat.PhysicalFairyCount >= requested)
            {
                long started = Stopwatch.GetTimestamp();
                habitat.AdvancePreview(dt);
                ticks[used++] = Stopwatch.GetTimestamp() - started;
                pairChecks += habitat.PhysicsLastPairChecks;
                minActive = Mathf.Min(minActive, habitat.ActiveCount);
                maxActive = Mathf.Max(maxActive, habitat.ActiveCount);
                minPhysical = Mathf.Min(minPhysical, habitat.PhysicalFairyCount);
                maxPhysical = Mathf.Max(maxPhysical, habitat.PhysicalFairyCount);
            }
            timer.Stop();
            long allocated = allocationAvailable ? GC.GetAllocatedBytesForCurrentThread() - startBytes : -1;
            var sample = SampleFor(name, habitat.OwnedTypeCount, habitat.ActiveCount, habitat.PooledObjectCount,
                used, dt, timer, allocated, false);
            sample.completed = habitat.PhysicalFairyCount < requested;
            sample.minimumActiveFairies = minActive;
            sample.maximumActiveFairies = maxActive;
            sample.minimumPhysicalFairies = minPhysical;
            sample.maximumPhysicalFairies = maxPhysical;
            sample.physicsSyncs = habitat.PhysicsSyncCount - syncs;
            sample.pairChecks = pairChecks;
            sample.furnitureConversions = habitat.FurnitureCoordinateConversionCount - conversions;
            sample.floorMinYRecalculations = habitat.FloorMinYRecalculationCount - floor;
            sample.reconciliations = habitat.ReconcileCount - reconciliations;
            sample.viewsCreated = habitat.ViewCreateCount - creates;
            sample.viewsReused = habitat.ViewReuseCount - reuses;
            sample.spriteMeshReads = habitat.SpriteMeshReadCount - reads;
            sample.spriteMeshReuses = habitat.SpriteMeshReuseCount - meshReuses;
            Array.Sort(ticks, 0, used);
            double millisecondsPerTick = 1000d / Stopwatch.Frequency;
            sample.p95Milliseconds = ticks[Mathf.CeilToInt(used * .95f) - 1] * millisecondsPerTick;
            sample.p99Milliseconds = ticks[Mathf.CeilToInt(used * .99f) - 1] * millisecondsPerTick;
            sample.maximumMilliseconds = ticks[used - 1] * millisecondsPerTick;
            return sample;
        }
        finally { Object.DestroyImmediate(host); }
    }

    private static Sample MeasureHouseRequests(List<GachaItemData> items, EnhancementFairySettings settings,
        int warmup, int measuredSteps, float dt, bool allocationAvailable)
    {
        const string name = "Repeated house emergence requests";
        if (Application.isPlaying || SoundManager.TryGetExistingInstance() != null)
            return new Sample { name = name, available = false,
                unavailableReason = "House measurements require Edit Mode without an existing sound manager." };
        if (items.Count < 24)
            return new Sample { name = name, available = false,
                unavailableReason = "At least 24 eligible owned sprites are required." };

        var host = new GameObject("Detached fairy house microbenchmark") { hideFlags = HideFlags.HideAndDontSave };
        host.transform.position = new Vector3(10000f, 10000f, 0f);
        try
        {
            var habitat = host.AddComponent<EnhancementFairyHabitat>();
            habitat.ConfigureOffline(items, items.Take(24).Select(item => item.Id), settings);
            var entrance = new GameObject("Detached house entrance").transform;
            entrance.SetParent(host.transform, false);
            Rect room = settings.SafeGroundArea;
            entrance.localPosition = new Vector3(Mathf.Min(room.xMax, room.xMin + 13.4f), room.yMin, 0f);
            var owner = new object();
            habitat.RegisterHouse(owner, entrance, new EnhancementFairyHouseSettings());
            var area = host.AddComponent<ThirdFloorFairyPlayArea>();
            area.ConfigureOffline(habitat, new[]
            {
                BenchmarkFurniture(host.transform, Mathf.Lerp(room.xMin, room.xMax, .2f), room.yMin),
                BenchmarkFurniture(host.transform, Mathf.Lerp(room.xMin, room.xMax, .5f), room.yMin),
                BenchmarkFurniture(host.transform, Mathf.Lerp(room.xMin, room.xMax, .8f), room.yMin)
            });
            for (int i = 0; i < warmup; i++) habitat.AdvancePreview(dt);
            var ticks = new long[measuredSteps];
            int syncs = habitat.PhysicsSyncCount, conversions = habitat.FurnitureCoordinateConversionCount;
            int floor = habitat.FloorMinYRecalculationCount, reconciliations = habitat.ReconcileCount;
            int creates = habitat.ViewCreateCount, reuses = habitat.ViewReuseCount;
            int reads = habitat.SpriteMeshReadCount, meshReuses = habitat.SpriteMeshReuseCount, pairChecks = 0;
            int requests = 0, accepted = 0, minActive = int.MaxValue, maxActive = 0;
            bool poolBounded = true;
            var timer = new Stopwatch();
            long startBytes = allocationAvailable ? GC.GetAllocatedBytesForCurrentThread() : 0;
            timer.Start();
            for (int i = 0; i < measuredSteps; i++)
            {
                long started = Stopwatch.GetTimestamp();
                if (i % 12 == 0) { requests++; accepted += habitat.RequestHouseEmergence(owner, 1); }
                habitat.AdvancePreview(dt);
                ticks[i] = Stopwatch.GetTimestamp() - started;
                pairChecks += habitat.PhysicsLastPairChecks;
                minActive = Mathf.Min(minActive, habitat.ActiveCount);
                maxActive = Mathf.Max(maxActive, habitat.ActiveCount);
                poolBounded &= habitat.ActiveCount <= 24 && habitat.PooledObjectCount <= 24;
            }
            timer.Stop();
            long allocated = allocationAvailable ? GC.GetAllocatedBytesForCurrentThread() - startBytes : -1;
            if (!poolBounded)
                throw new InvalidOperationException(name + ": house population invariant failed.");
            var sample = SampleFor(name, habitat.OwnedTypeCount, habitat.ActiveCount, habitat.PooledObjectCount,
                measuredSteps, dt, timer, allocated, false);
            sample.minimumActiveFairies = minActive;
            sample.maximumActiveFairies = maxActive;
            sample.houseRequests = requests;
            sample.houseRequestsAccepted = accepted;
            sample.physicsSyncs = habitat.PhysicsSyncCount - syncs;
            sample.pairChecks = pairChecks;
            sample.furnitureConversions = habitat.FurnitureCoordinateConversionCount - conversions;
            sample.floorMinYRecalculations = habitat.FloorMinYRecalculationCount - floor;
            sample.reconciliations = habitat.ReconcileCount - reconciliations;
            sample.viewsCreated = habitat.ViewCreateCount - creates;
            sample.viewsReused = habitat.ViewReuseCount - reuses;
            sample.spriteMeshReads = habitat.SpriteMeshReadCount - reads;
            sample.spriteMeshReuses = habitat.SpriteMeshReuseCount - meshReuses;
            Array.Sort(ticks);
            double millisecondsPerTick = 1000d / Stopwatch.Frequency;
            sample.p95Milliseconds = ticks[Mathf.CeilToInt(measuredSteps * .95f) - 1] * millisecondsPerTick;
            sample.p99Milliseconds = ticks[Mathf.CeilToInt(measuredSteps * .99f) - 1] * millisecondsPerTick;
            sample.maximumMilliseconds = ticks[measuredSteps - 1] * millisecondsPerTick;
            return sample;
        }
        finally { Object.DestroyImmediate(host); }
    }

    private static FairyFurniturePoint BenchmarkFurniture(Transform parent, float x, float y)
    {
        var approach = new GameObject("Detached furniture approach").transform;
        var activity = new GameObject("Detached furniture activity").transform;
        var exit = new GameObject("Detached furniture exit").transform;
        approach.SetParent(parent, false);
        activity.SetParent(parent, false);
        exit.SetParent(parent, false);
        approach.localPosition = new Vector3(x - .5f, y, 0f);
        activity.localPosition = new Vector3(x, y, 0f);
        exit.localPosition = new Vector3(x + .5f, y, 0f);
        return new FairyFurniturePoint { Approach = approach, Activity = activity, Exit = exit };
    }

    private static Sample MeasureHabitat(List<GachaItemData> items, EnhancementFairySettings settings,
        int ownedTypes, int extra, bool hidden, int warmup, int measuredSteps, float dt, bool allocationAvailable)
    {
        string name = hidden ? "Hidden habitat" : extra > 0 ? (12 + extra) + " house fairies" : ownedTypes == 0
            ? "Empty habitat" : ownedTypes > 12 ? "Visible habitat and roster rotation" : "12 visible fairies";
        if (extra > 0 && ownedTypes < 12 + extra)
            return new Sample { name = name, ownedTypes = ownedTypes, available = false,
                unavailableReason = "Not enough eligible owned sprites for this population." };
        var host = new GameObject("Detached fairy microbenchmark") { hideFlags = HideFlags.HideAndDontSave };
        // Synchronous calls are completed and destroyed before the next rendered frame.
        host.transform.position = new Vector3(10000f, 10000f, 0f);
        try
        {
            var habitat = host.AddComponent<EnhancementFairyHabitat>();
            habitat.ConfigureOffline(items, items.Take(ownedTypes).Select(item => item.Id), settings);
            if (extra > 0)
            {
                var entrance = new GameObject("Detached house entrance").transform;
                entrance.SetParent(host.transform, false);
                Rect room = settings.SafeGroundArea;
                entrance.localPosition = new Vector3(Mathf.Min(room.xMax, room.xMin + 13.4f), room.yMin, 0f);
                var owner = new object();
                habitat.RegisterHouse(owner, entrance, new EnhancementFairyHouseSettings());
                if (habitat.RequestHouseEmergence(owner, extra) != extra)
                    throw new InvalidOperationException(name + ": house did not accept the requested visitors.");
                for (int i = 0; i < 600 && habitat.ActiveCount < 12 + extra; i++) habitat.AdvancePreview(dt);
                if (habitat.ActiveCount != 12 + extra)
                    throw new InvalidOperationException(name + ": actual house emergence did not reach the requested population.");
            }
            for (int i = 0; i < warmup; i++) habitat.AdvancePreview(dt);
            var witness = habitat.ActiveCount > 0 ? habitat.GetActiveBrain(0) : null;
            if (hidden) habitat.SetFloorVisible(true, false);
            float simulationBefore = witness != null ? witness.ElapsedSeconds : 0f;
            var ticks = new long[measuredSteps];
            int syncs = habitat.PhysicsSyncCount, conversions = habitat.FurnitureCoordinateConversionCount;
            int floor = habitat.FloorMinYRecalculationCount, reconciliations = habitat.ReconcileCount;
            int creates = habitat.ViewCreateCount, reuses = habitat.ViewReuseCount;
            int reads = habitat.SpriteMeshReadCount, meshReuses = habitat.SpriteMeshReuseCount, pairChecks = 0;
            int minActive = int.MaxValue, maxActive = 0;
            var timer = new Stopwatch();
            long startBytes = allocationAvailable ? GC.GetAllocatedBytesForCurrentThread() : 0;
            timer.Start();
            for (int i = 0; i < measuredSteps; i++)
            {
                long started = Stopwatch.GetTimestamp();
                habitat.AdvancePreview(dt);
                ticks[i] = Stopwatch.GetTimestamp() - started;
                if (!hidden) pairChecks += habitat.PhysicsLastPairChecks;
                int active = habitat.ActiveCount;
                minActive = Mathf.Min(minActive, active);
                maxActive = Mathf.Max(maxActive, active);
            }
            timer.Stop();
            long allocated = allocationAvailable ? GC.GetAllocatedBytesForCurrentThread() - startBytes : -1;
            bool suspended = hidden && !habitat.enabled && witness != null && witness.ElapsedSeconds == simulationBefore;
            if (habitat.PooledObjectCount > (extra > 0 ? 24 : 12) || habitat.OwnedTypeCount != ownedTypes || (hidden && !suspended))
                throw new InvalidOperationException("Fairy pool/ownership/visibility invariant failed during the benchmark.");
            var sample = SampleFor(name, ownedTypes, habitat.ActiveCount,
                habitat.PooledObjectCount, measuredSteps, dt, timer, allocated, suspended);
            Array.Sort(ticks);
            double millisecondsPerTick = 1000d / Stopwatch.Frequency;
            sample.p95Milliseconds = ticks[Mathf.CeilToInt(measuredSteps * .95f) - 1] * millisecondsPerTick;
            sample.p99Milliseconds = ticks[Mathf.CeilToInt(measuredSteps * .99f) - 1] * millisecondsPerTick;
            sample.maximumMilliseconds = ticks[measuredSteps - 1] * millisecondsPerTick;
            sample.minimumActiveFairies = minActive;
            sample.maximumActiveFairies = maxActive;
            sample.physicsSyncs = habitat.PhysicsSyncCount - syncs;
            sample.pairChecks = pairChecks;
            sample.furnitureConversions = habitat.FurnitureCoordinateConversionCount - conversions;
            sample.floorMinYRecalculations = habitat.FloorMinYRecalculationCount - floor;
            sample.reconciliations = habitat.ReconcileCount - reconciliations;
            sample.viewsCreated = habitat.ViewCreateCount - creates;
            sample.viewsReused = habitat.ViewReuseCount - reuses;
            sample.spriteMeshReads = habitat.SpriteMeshReadCount - reads;
            sample.spriteMeshReuses = habitat.SpriteMeshReuseCount - meshReuses;
            return sample;
        }
        finally { Object.DestroyImmediate(host); }
    }

    private static Sample SampleFor(string name, int owned, int active, int pool, int steps, float dt,
        Stopwatch timer, long allocated, bool suspended) => new Sample
    {
        name = name, ownedTypes = owned, activeFairies = active, pooledObjects = pool, steps = steps,
        simulatedSeconds = steps * (double)dt, elapsedMilliseconds = timer.Elapsed.TotalMilliseconds,
        millisecondsPerStep = timer.Elapsed.TotalMilliseconds / steps,
        managedBytes = allocated, managedBytesPerStep = allocated < 0 ? -1 : allocated / (double)steps,
        hiddenSimulationSuspended = suspended
    };

    private static bool ProbeAllocationCounter(out long countedBytes)
    {
        try
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            var probe = new byte[8192];
            probe[0] = 1;
            countedBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            GC.KeepAlive(probe);
            return countedBytes >= probe.Length;
        }
        catch (NotSupportedException) { countedBytes = -1; return false; }
    }
}
#endif
