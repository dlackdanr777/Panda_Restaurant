#if PANDA_QA_PLAYER && PANDA_QA_WATCHDOG_FIXTURE && !UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Text;
using System.Threading;
using Newtonsoft.Json.Linq;
using UnityEngine;

// A deliberately finite main-thread stall in an explicitly built test-only
// Player. It never changes services or a profile and is absent from QA builds
// made without PANDA_QA_WATCHDOG_FIXTURE.
internal static class AP01WatchdogFixture
{
    internal const int StallMilliseconds = 75000;
    internal static void VerifyAndWait(string root, string runId, string fixtureRunId, bool exactSession, Action beforeWait)
    {
        if (!exactSession || runId != fixtureRunId || !Guid.TryParseExact(runId, "N", out var parsed) ||
            parsed == Guid.Empty || parsed.ToString("N") != runId) throw new InvalidOperationException("Fixture ownership or runId mismatch.");
        string qa = Path.GetFullPath(root), runs = Path.Combine(qa, "QARuns"), run = Path.Combine(runs, runId);
        string marker = Path.Combine(runs, "active-run.json");
        foreach (string path in new[] { qa, runs, run, marker })
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("Fixture path uses a reparse point.");
        var reservation = JObject.Parse(File.ReadAllText(marker));
        int pid; long startTicks; string executable;
        using (var self = Process.GetCurrentProcess())
        {
            string exe = Path.GetFullPath(self.MainModule.FileName);
            pid = self.Id; startTicks = self.StartTime.ToUniversalTime().Ticks; executable = exe;
            string buildRoot = Path.GetFullPath(Path.Combine(qa, "QAFixtureBuilds")) + Path.DirectorySeparatorChar;
            string buildDir = Path.GetDirectoryName(exe), buildId = Path.GetFileName(buildDir);
            foreach (string path in new[] { buildRoot.TrimEnd(Path.DirectorySeparatorChar), buildDir, exe })
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("Fixture build path uses a reparse point.");
            if (!exe.StartsWith(buildRoot, StringComparison.OrdinalIgnoreCase) ||
                !Guid.TryParseExact(buildId, "N", out var id) || id == Guid.Empty || id.ToString("N") != buildId ||
                !string.Equals(exe, Path.Combine(buildRoot, buildId, "PandaRestaurant-Autoplay-QA.exe"), StringComparison.OrdinalIgnoreCase) ||
                (string)reservation["runId"] != runId || (string)reservation["request"]?["runId"] != runId ||
                (int?)reservation["pid"] != self.Id || (long?)reservation["startUtcTicks"] != self.StartTime.ToUniversalTime().Ticks ||
                !string.Equals((string)reservation["exe"], exe, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals((string)reservation["request"]?["exe"], exe, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals((string)reservation["log"], Path.Combine(run, "player.log"), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Fixture process or reservation mismatch.");
        }
        beforeWait?.Invoke();
        UnityEngine.Debug.Log("AP01_WATCHDOG_FIXTURE_WAIT runId=" + runId + " maxMs=" + StallMilliseconds);
        Thread main = Thread.CurrentThread;
        var witness = new Thread(() => ObserveAndPublish(main, run, runId, pid, startTicks, executable, 5000));
        witness.IsBackground = true;
        witness.Start();
        Thread.Sleep(StallMilliseconds);
        UnityEngine.Debug.Log("AP01_WATCHDOG_FIXTURE_RETURN runId=" + runId);
    }

    // A missing or incomplete witness never authorizes a watchdog kill.
    internal static void ObserveAndPublish(Thread main, string directory, string runId, int pid, long ticks, string exe, int limitMs)
    {
        try
        {
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < limitMs)
            {
                if ((main.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0)
                {
                    var signal = new JObject { ["schemaVersion"] = 1, ["runId"] = runId, ["pid"] = pid,
                        ["startUtcTicks"] = ticks, ["exe"] = exe, ["phase"] = "MAIN_THREAD_WAIT_OBSERVED",
                        ["observedUtc"] = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) };
                    string final = Path.Combine(directory, "watchdog-fixture-entered.json");
                    string temp = final + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    byte[] bytes = new UTF8Encoding(false).GetBytes(signal.ToString(Newtonsoft.Json.Formatting.None));
                    using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    { output.Write(bytes, 0, bytes.Length); output.Flush(true); }
                    File.Move(temp, final); // Create-only publication; never replace an existing witness.
                    return;
                }
                Thread.Sleep(50);
            }
        }
        catch { /* The adapter fails closed when no complete witness exists. */ }
    }
}
#endif
