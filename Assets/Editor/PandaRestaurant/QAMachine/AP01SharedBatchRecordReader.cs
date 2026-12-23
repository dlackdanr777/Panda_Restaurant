#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;

// Read-only view of a known common-runner record. It never starts, stops,
// reattaches, recovers, or infers that any process is currently alive.
internal static class AP01SharedBatchRecordReader
{
    private static string Evidence => AP01QaProjectPaths.EvidenceRoot;
    internal sealed class Snapshot
    {
        internal string BatchId, State, Folder, ExecutionOutcome, OccupancyState, InternalCleanup;
        internal readonly List<string> Rows = new List<string>();
    }
    private static void NoReparse(string path)
    {
        for (var item = new DirectoryInfo(Path.GetFullPath(path)); item != null; item = item.Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("연결 경로는 읽을 수 없습니다.");
    }
    private static JObject Read(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length > 4 * 1024 * 1024)
            throw new IOException("기록 파일이 없거나 읽을 수 없습니다.");
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var reader = new StreamReader(file)) return JObject.Parse(reader.ReadToEnd());
    }
    internal static Snapshot Load(string id)
    {
        if (!Guid.TryParseExact(id, "N", out var parsed) || parsed == Guid.Empty || parsed.ToString("N") != id)
            throw new ArgumentException("배치 ID는 32자리 소문자여야 합니다.");
        string folder = Path.Combine(Evidence, "sequential-" + id);
        NoReparse(folder);
        var request = Read(Path.Combine(folder, "batch-request.json"));
        var steps = request["steps"] as JArray;
        if ((string)request["batchId"] != id || steps == null || steps.Count < 1 || steps.Count > 100)
            throw new InvalidDataException("배치 요청 기록이 일치하지 않습니다.");
        var result = new Snapshot { BatchId = id, Folder = folder,
            State = "요청 기록 확인 · 실행 중인지 여부는 이 기록만으로 알 수 없음" };
        string summaryPath = Path.Combine(folder, "batch-summary.json");
        if (!File.Exists(summaryPath)) return result;
        var summary = Read(summaryPath);
        var rows = summary["runs"] as JArray;
        if (rows == null || rows.Count > steps.Count || (int?)summary["requestedRuns"] != steps.Count ||
            (int?)summary["recordedRuns"] != rows.Count)
            throw new InvalidDataException("배치 결과 건수가 요청과 다릅니다.");
        result.ExecutionOutcome = (string)summary["status"] ?? "미수집";
        result.OccupancyState = (string)summary["occupancyState"] ?? "UNKNOWN";
        result.InternalCleanup = (string)summary["internalCleanup"] ?? "UNKNOWN";
        result.State = "실행 결과: " + result.ExecutionOutcome + " · 점유 기록: " + result.OccupancyState +
            " · 내부 정리: " + result.InternalCleanup + " · 현재 잠금 상태와 게임 판정은 별도";
        for (int i = 0; i < rows.Count; i++)
        {
            var expected = (string)steps[i]?["runId"];
            var actual = (string)rows[i]?["runId"];
            if (string.IsNullOrEmpty(expected) || expected != actual) throw new InvalidDataException("회차 식별자가 요청과 다릅니다.");
            result.Rows.Add((i + 1) + "회 · 실행기 " + ((string)rows[i]?["status"] ?? "미수집") +
                " · 원본 " + ((string)rows[i]?["sourceStatus"] ?? "미수집") + " · 종료 코드 " +
                (rows[i]?["exitCode"]?.ToString() ?? "미수집") + " · 점유 " +
                ((string)rows[i]?["occupancyState"] ?? "UNKNOWN") + " · 내부 정리 " +
                ((string)rows[i]?["internalCleanup"] ?? "UNKNOWN"));
        }
        if (rows.Count < steps.Count) result.Rows.Add("미기록 " + (steps.Count - rows.Count) + "회 · 실행 여부 미확인");
        return result;
    }
}
#endif
