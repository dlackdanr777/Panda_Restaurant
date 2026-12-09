#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    public sealed class QAHistoryEntry
    {
        public string ReportPath, RunId, Error;
        public bool IsCorrupt;
        public QARunSummary Summary;
    }

    public sealed class QAHistoricalRun
    {
        public string ReportPath, Error;
        public bool IsCorrupt;
        public JObject Raw;
        public QARunSummary Summary;
    }

    // Read-only index. Refresh is explicit; OnGUI reads only cached summaries.
    // No migration, report rewrite, rerun, or controller/settings mutation occurs here.
    public sealed class QAHistoryStore
    {
        private sealed class CachedEntry
        {
            public long Length, ModifiedTicks;
            public QAHistoryEntry Entry;
        }
        private readonly string rootDirectory;
        private readonly Dictionary<string, CachedEntry> cache = new Dictionary<string, CachedEntry>(StringComparer.OrdinalIgnoreCase);
        private IReadOnlyList<QAHistoryEntry> entries = new List<QAHistoryEntry>().AsReadOnly();
        private string detailPath;
        private long detailLength, detailModified;
        private QAHistoricalRun detail;
        public IReadOnlyList<QAHistoryEntry> Entries => entries;
        public string LastError { get; private set; }

        public QAHistoryStore(string rootDirectory) { this.rootDirectory = Path.GetFullPath(rootDirectory); }

        public void Refresh()
        {
            LastError = null;
            var next = new List<QAHistoryEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!Directory.Exists(rootDirectory)) { cache.Clear(); entries = next.AsReadOnly(); return; }
                foreach (string directory in Directory.EnumerateDirectories(rootDirectory))
                {
                    string path = Path.Combine(directory, "report.json");
                    if (!File.Exists(path)) continue;
                    seen.Add(path);
                    try
                    {
                        var info = new FileInfo(path);
                        if (!cache.TryGetValue(path, out CachedEntry item) || item.Length != info.Length || item.ModifiedTicks != info.LastWriteTimeUtc.Ticks)
                        {
                            var read = LoadFile(path);
                            item = new CachedEntry { Length = info.Length, ModifiedTicks = info.LastWriteTimeUtc.Ticks,
                                Entry = new QAHistoryEntry { ReportPath = path, RunId = read.Summary?.RunId ?? Path.GetFileName(directory),
                                    IsCorrupt = read.IsCorrupt, Error = read.Error, Summary = read.Summary } };
                            cache[path] = item;
                        }
                        next.Add(item.Entry);
                    }
                    catch (Exception error)
                    {
                        next.Add(new QAHistoryEntry { ReportPath = path, RunId = Path.GetFileName(directory), IsCorrupt = true,
                            Error = QAReportWriter.Sanitize(error.Message) });
                    }
                }
                foreach (string stale in cache.Keys.Where(x => !seen.Contains(x)).ToArray()) cache.Remove(stale);
            }
            catch (Exception error) { LastError = QAReportWriter.Sanitize(error.Message); }
            entries = next.OrderByDescending(x => x.Summary?.StartedUtc ?? x.RunId, StringComparer.Ordinal).ToList().AsReadOnly();
        }

        public QAHistoricalRun LoadDetail(QAHistoryEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.ReportPath))
                return new QAHistoricalRun { IsCorrupt = true, Error = "선택한 기록 경로 정보 없음." };
            try
            {
                var info = new FileInfo(entry.ReportPath);
                if (detail == null || !string.Equals(detailPath, entry.ReportPath, StringComparison.OrdinalIgnoreCase)
                    || !info.Exists || detailLength != info.Length || detailModified != info.LastWriteTimeUtc.Ticks)
                {
                    detail = LoadFile(entry.ReportPath); detailPath = entry.ReportPath;
                    detailLength = info.Exists ? info.Length : -1;
                    detailModified = info.Exists ? info.LastWriteTimeUtc.Ticks : -1;
                }
                return detail;
            }
            catch (Exception error)
            {
                return new QAHistoricalRun { ReportPath = entry.ReportPath, IsCorrupt = true, Error = QAReportWriter.Sanitize(error.Message) };
            }
        }

        // Also used by the explicitly labelled tool-verification preview. It does
        // not add that file to ordinary run history or alter any source JSON.
        public static QAHistoricalRun LoadFile(string reportPath)
        {
            var result = new QAHistoricalRun { ReportPath = reportPath };
            try
            {
                using (var stream = new FileStream(reportPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream))
                using (var json = new JsonTextReader(reader) { DateParseHandling = DateParseHandling.None, MaxDepth = 128 })
                {
                    result.Raw = JObject.Load(json);
                    while (json.Read())
                        if (json.TokenType != JsonToken.Comment) throw new JsonReaderException("JSON 객체 뒤에 추가 내용이 있습니다.");
                }
                result.Summary = QARunPresentation.Parse(result.Raw);
            }
            catch (Exception error)
            {
                result.Raw = null; result.IsCorrupt = true;
                result.Error = "읽을 수 없는 기록 (원본 유지): " + QAReportWriter.Sanitize(error.Message);
            }
            return result;
        }
    }
}
#endif
