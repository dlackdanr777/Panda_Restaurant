#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

// Diagnostic only. File IO and flushing happen on a bounded background worker;
// an incomplete/missing trace is never proof of success or of a particular hang.
internal sealed class AP01PhaseTrace
{
    private const int MaxRecords = 64;
    private readonly ConcurrentQueue<string> pending = new ConcurrentQueue<string>();
    private readonly AutoResetEvent wake = new AutoResetEvent(false);
    private readonly string root, runId;
    private int accepted, failed, complete;
    private AP01PhaseTrace(string qaRoot, string id) { root = qaRoot; runId = id; }
    internal bool Failed => Volatile.Read(ref failed) != 0;

    internal static AP01PhaseTrace Start(string qaRoot, string id)
    {
        try
        {
            if (!Guid.TryParseExact(id, "N", out var guid) || guid == Guid.Empty || guid.ToString("N") != id) return null;
            var trace = new AP01PhaseTrace(Path.GetFullPath(qaRoot), id);
            var worker = new Thread(trace.WriteLoop) { IsBackground = true, Name = "AP01 phase trace" };
            worker.Start();
            return trace;
        }
        catch (Exception) { return null; }
    }

    internal void Record(string phase)
    {
        try
        {
            if (Failed || Volatile.Read(ref complete) != 0 || string.IsNullOrEmpty(phase) || phase.Length > 100) return;
            foreach (char c in phase) if (!(c >= 'a' && c <= 'z') && c != '_') { Interlocked.Exchange(ref failed, 1); return; }
            int sequence = Interlocked.Increment(ref accepted);
            if (sequence > MaxRecords) { Interlocked.Exchange(ref failed, 1); return; }
            string line = "{\"runId\":\"" + runId + "\",\"sequence\":" + sequence.ToString(CultureInfo.InvariantCulture) +
                ",\"utc\":\"" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) +
                "\",\"monotonicTicks\":" + Stopwatch.GetTimestamp().ToString(CultureInfo.InvariantCulture) +
                ",\"monotonicFrequency\":" + Stopwatch.Frequency.ToString(CultureInfo.InvariantCulture) +
                ",\"phase\":\"" + phase + "\"}";
            pending.Enqueue(line);
            wake.Set();
        }
        catch (Exception) { Interlocked.Exchange(ref failed, 1); }
    }

    internal void Complete()
    {
        try { Interlocked.Exchange(ref complete, 1); wake.Set(); }
        catch (Exception) { Interlocked.Exchange(ref failed, 1); }
    }

    private void WriteLoop()
    {
        try
        {
            var qa = new DirectoryInfo(root);
            var runs = new DirectoryInfo(Path.Combine(qa.FullName, "QARuns"));
            var run = new DirectoryInfo(Path.Combine(runs.FullName, runId));
            if (!qa.Exists || !runs.Exists || !run.Exists) throw new IOException("QA run directory unavailable");
            for (var part = run; part != null; part = part.Parent)
                if ((part.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Reparse path rejected");
            using (var stream = new FileStream(Path.Combine(run.FullName, "player-phase-trace-v1.jsonl"), FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            {
                while (true)
                {
                    while (pending.TryDequeue(out string line))
                    {
                        byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
                        stream.Write(bytes, 0, bytes.Length);
                        stream.Flush(true);
                    }
                    if (Volatile.Read(ref complete) != 0 || Failed) break;
                    wake.WaitOne();
                }
            }
        }
        catch (Exception) { Interlocked.Exchange(ref failed, 1); }
        finally { wake.Dispose(); }
    }
}

// Observation only: record at most eight condition changes, reserving the
// bounded stream for the later finish/cleanup phases.
internal sealed class AP01PreparationStateTrace
{
    private readonly Action<string> record;
    private int previous = -1, changes;
    internal AP01PreparationStateTrace(Action<string> record) { this.record = record; }
    internal void Observe(bool stageValid, bool stageLoaded, bool tutorialClear, bool tutorialActive)
    {
        try
        {
            int state = (stageValid ? 8 : 0) | (stageLoaded ? 4 : 0) | (tutorialClear ? 2 : 0) | (tutorialActive ? 1 : 0);
            if (state == previous) return;
            previous = state;
            if (changes >= 8) { if (changes == 8) { changes = 9; record?.Invoke("prepare_state_limit"); } return; }
            changes++;
            record?.Invoke("prepare_stage_" + (stageValid ? "valid" : "invalid") + "_" + (stageLoaded ? "loaded" : "unloaded") +
                "_clear_" + (tutorialClear ? "true" : "false") + "_active_" + (tutorialActive ? "true" : "false"));
        }
        catch (Exception) { }
    }
}

internal sealed class AP01PreparationAttemptBudget
{
    private bool first, late;
    internal bool ShouldTrace(bool nearDeadline)
    {
        if (!first) { first = true; return true; }
        if (!late && nearDeadline) { late = true; return true; }
        return false;
    }
}
#endif
