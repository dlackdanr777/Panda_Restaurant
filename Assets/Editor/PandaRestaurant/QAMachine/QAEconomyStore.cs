#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace PandaRestaurant.Editor.QAMachine
{
    public sealed class QAEconomyStore
    {
        public const string RelativeOutputRoot = "Logs/QAMachineDevelopment/Expansion/05_Economy/05A_InputFoundation";
        readonly string projectRoot, allowedRoot, outputDirectory;
        public string OutputDirectory => outputDirectory;
        internal static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            FloatParseHandling = FloatParseHandling.Decimal, DateParseHandling = DateParseHandling.None,
            TypeNameHandling = TypeNameHandling.None, Culture = CultureInfo.InvariantCulture,
            NullValueHandling = NullValueHandling.Include
        };

        public QAEconomyStore(string projectRoot, string outputDirectory)
        {
            this.projectRoot = Path.GetFullPath(projectRoot ?? throw new ArgumentNullException(nameof(projectRoot)));
            allowedRoot = Path.GetFullPath(Path.Combine(this.projectRoot, RelativeOutputRoot));
            this.outputDirectory = RequireChild(outputDirectory, allowedRoot);
            RejectReparse(this.outputDirectory, this.projectRoot);
        }
        public static string ToJson(object value) => JsonConvert.SerializeObject(value, Formatting.Indented, JsonSettings);
        public static QAEconomyScenario CloneScenario(QAEconomyScenario value)
            => JsonConvert.DeserializeObject<QAEconomyScenario>(ToJson(value), JsonSettings);
        internal static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }
        public static string ComputeContentHash(QAEconomySnapshot snapshot)
        {
            var obj = JObject.FromObject(snapshot, JsonSerializer.Create(JsonSettings));
            obj.Remove("contentHash");
            return Hash(Encoding.UTF8.GetBytes(obj.ToString(Formatting.None)));
        }
        public string SaveSnapshot(QAEconomySnapshot snapshot, string fileName = null)
        {
            if (snapshot == null || string.IsNullOrWhiteSpace(snapshot.SnapshotId)) throw new ArgumentException("Snapshot ID is required.");
            var copy = JsonConvert.DeserializeObject<QAEconomySnapshot>(ToJson(snapshot), JsonSettings);
            var hash = ComputeContentHash(copy);
            if (!string.IsNullOrEmpty(copy.ContentHash) && copy.ContentHash != hash)
                throw new InvalidDataException("Snapshot was edited after its content hash was assigned. Import a new snapshot.");
            copy.ContentHash = hash;
            fileName = fileName ?? "economy-input-snapshot-" + SafeId(copy.SnapshotId) + ".json";
            if (Path.GetFileName(fileName) != fileName || !fileName.StartsWith("economy-input-snapshot", StringComparison.Ordinal)
                || !fileName.EndsWith(".json", StringComparison.Ordinal) || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new ArgumentException("Snapshot output must be an economy-input-snapshot*.json leaf name.");
            return WriteNew(Path.Combine(outputDirectory, fileName), ToJson(copy));
        }
        public QAEconomySnapshot LoadSnapshot(string path)
        {
            var obj = ReadObject(path);
            if (obj.GetValue("schemaVersion", StringComparison.OrdinalIgnoreCase) == null) obj["schemaVersion"] = null;
            var snapshot = obj.ToObject<QAEconomySnapshot>(JsonSerializer.Create(JsonSettings));
            if (!string.IsNullOrEmpty(snapshot.ContentHash) && snapshot.ContentHash != ComputeContentHash(snapshot))
                throw new InvalidDataException("Snapshot content hash mismatch; stored source was not changed.");
            return snapshot;
        }
        public string SaveScenario(QAEconomyScenario draft)
        {
            if (draft == null || string.IsNullOrWhiteSpace(draft.ScenarioId)) throw new ArgumentException("Scenario ID is required.");
            var copy = CloneScenario(draft);
            SafeId(copy.ScenarioId);
            int highest = string.IsNullOrEmpty(copy.RevisionId) ? 0 : Math.Max(0, copy.Version ?? 0);
            foreach (var path in ListScenarios())
            {
                // Do not hide corrupt history. The user can inspect it without replacing it.
                var prior = LoadScenario(path);
                if (prior.ScenarioId == copy.ScenarioId) highest = Math.Max(highest, prior.Version ?? 0);
            }
            copy.ParentRevisionId = copy.RevisionId;
            copy.RevisionId = Guid.NewGuid().ToString("N");
            copy.Version = checked(highest + 1);
            copy.Status = "DRAFT";
            var fileName = SafeId(copy.ScenarioId) + "-v" + copy.Version + "-" + copy.RevisionId + ".json";
            return WriteNew(Path.Combine(outputDirectory, "scenario-drafts", fileName), ToJson(copy));
        }
        public QAEconomyScenario LoadScenario(string path)
        {
            var obj = ReadObject(path);
            foreach (string key in new[] { "schemaVersion", "version" })
                if (obj.GetValue(key, StringComparison.OrdinalIgnoreCase) == null) obj[key] = null;
            return obj.ToObject<QAEconomyScenario>(JsonSerializer.Create(JsonSettings));
        }
        public List<string> ListSnapshots() => List(outputDirectory, "economy-input-snapshot*.json");
        public List<string> ListScenarios() => List(Path.Combine(outputDirectory, "scenario-drafts"), "*.json");
        List<string> List(string directory, string pattern)
        {
            RequireChild(directory, allowedRoot); RejectReparse(directory, projectRoot);
            return Directory.Exists(directory) ? Directory.GetFiles(directory, pattern, SearchOption.TopDirectoryOnly)
                .OrderBy(p => p, StringComparer.Ordinal).ToList() : new List<string>();
        }
        JObject ReadObject(string path)
        {
            path = RequireChild(path, allowedRoot); RejectReparse(path, projectRoot);
            if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Only JSON history is supported.");
            using (var reader = new JsonTextReader(new StreamReader(path, Encoding.UTF8)))
            {
                reader.DateParseHandling = DateParseHandling.None; reader.FloatParseHandling = FloatParseHandling.Decimal;
                return JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            }
        }
        string WriteNew(string path, string json)
        {
            path = RequireChild(path, allowedRoot); RejectReparse(path, projectRoot);
            Directory.CreateDirectory(Path.GetDirectoryName(path)); RejectReparse(path, projectRoot);
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false))) writer.Write(json);
            return path;
        }
        internal static string RequireChild(string path, string root)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Replace('\\', '/').Split('/').Any(p => p == ".."))
                throw new ArgumentException("Empty paths and parent traversal are forbidden.");
            string full = Path.GetFullPath(path), boundary = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!full.StartsWith(boundary + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Path must be strictly inside the declared QA directory.");
            string relative = full.Substring(boundary.Length + 1);
            if (relative.IndexOf(':') >= 0) throw new ArgumentException("Alternate streams are forbidden.");
            return full;
        }
        internal static void RejectReparse(string path, string root)
        {
            var current = Path.GetFullPath(path);
            var stop = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            while (current.Length >= stop.Length)
            {
                if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Reparse-point paths are not permitted: " + current);
                if (string.Equals(current, stop, StringComparison.OrdinalIgnoreCase)) break;
                current = Path.GetDirectoryName(current);
                if (string.IsNullOrEmpty(current)) break;
            }
        }
        static string SafeId(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 120 || value.Any(c => !(char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.'))
                || value.Contains("..")) throw new ArgumentException("Invalid immutable identifier.");
            return value;
        }
        public static List<QAEconomyScenario> CreateDrafts(QAEconomySnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            var result = new List<QAEconomyScenario>();
            foreach (string policy in new[] { "free-no-ads", "free-with-ads", "paid-comparison" })
            {
                var draft = new QAEconomyScenario
                {
                    ScenarioId = policy, Version = 1, SnapshotId = snapshot.SnapshotId, SnapshotFingerprint = snapshot.SourceFingerprint,
                    Name = policy == "free-no-ads" ? "무과금 · 광고 미사용" : policy == "free-with-ads" ? "무과금 · 광고 이용" : "과금 비교 확장 초안",
                    StartId = "new-save", Approval = "Pending", ApprovalEvidence = "사용자 분석 정책 초안; 출시 기준/행동 가정 승인 미수집"
                };
                draft.Inputs.Add(Policy("policy.cash-budget", "현금 지출 예산", "cash", policy == "paid-comparison"
                    ? QAEconomyValue.Unknown("예산 미승인", "Missing") : QAEconomyValue.Known(0m, "0"), "Cash"));
                draft.Inputs.Add(Policy("policy.cash-currency", "현금 통화", "currency-code", policy == "paid-comparison"
                    ? QAEconomyValue.Unknown("ISO 통화/가격 원천 미선택", "Missing") : QAEconomyValue.Unknown("현금 지출 0 정책", "NotApplicable")));
                draft.Inputs.Add(Policy("policy.ad-views", "광고 횟수", "count", policy == "free-no-ads"
                    ? QAEconomyValue.Known(0m, "0") : QAEconomyValue.Unknown("횟수·한도·보상 및 일 경계 미승인", "Missing")));
                draft.Inputs.Add(Policy("assumption.session-duration", "세션 길이", "RealSecond", QAEconomyValue.Unknown("행동 가정 미정", "Missing"), null, "RealSecond"));
                draft.Inputs.Add(Policy("assumption.sessions-per-day", "접속 횟수", "count", QAEconomyValue.Unknown("행동 가정 미정", "Missing"), null, "CalendarDay"));
                foreach (var name in new[] { "products", "timing", "strategy" })
                    draft.Inputs.Add(Policy("assumption.purchase-" + name, "구매 " + name, "policy", policy == "paid-comparison"
                        ? QAEconomyValue.Unknown("상품·시점·전략 미정", "Missing") : QAEconomyValue.Unknown("현금 지출 0 정책", "NotApplicable")));
                result.Add(draft);
            }
            return result;
        }
        static QAEconomyInput Policy(string id, string name, string unit, QAEconomyValue value, string currency = null, string time = null)
            => new QAEconomyInput { Id = id, Name = name, Category = id.StartsWith("policy.", StringComparison.Ordinal) ? "Policy" : "Assumption",
                Unit = unit, CurrencyId = currency, TimeBasis = time, Value = value, Required = value.State != "NotApplicable",
                Condition = "분석용 사용자 정책 초안; 실제 행동/게임 규칙 아님", Approval = "Pending" };
    }
}
#endif
