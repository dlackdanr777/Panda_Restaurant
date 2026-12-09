#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomyObservationReportMetadata
    {
        public string Domain = "SKIP_OBSERVATION_PREPARATION", Preparation = "IMPLEMENTED", ToolVerification;
        public string ProductionConnection = "UNAPPLIED", ProductionIsolation = "NOT_VERIFIED", ExecutionAuthorization = "NOT_AVAILABLE";
        public int UnityStarts, PlayRuns, ProductionSkipCalls, GameQaRuns, NewGameConnections;
        public QAEconomyObservationMemoryContract InitialContract;
        public QAEconomySkipCollectedRecord Record;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public QAEconomyProductionPreparationMetadata ProductionBridge;
        public List<QAEconomyObservationSaveRequest> MemoryRequests;
        public List<QAEconomyReportSource> QaSources = new List<QAEconomyReportSource>();
        public List<string> EvidencePaths = new List<string>();
        public List<string> Blockers = new List<string>
        {
            "생산 연결 패치 미적용. QA 데이터와 실제 UserInfo/저장 객체의 연결·격리는 미검증입니다.",
            "UserInfo recipe·전역 이벤트·UI 부수 동작은 후속 격리 조건입니다. 현재 실행 경로는 연결하지 않았습니다.",
            "정식 Unity 실행 허용 경로 미확인. 문서의 승인값 또는 단일 플래그로 실행을 활성화하지 않습니다.",
            "합성 수집기 검사만 수행 가능. 실제 게임 대조·경제 적정성·화면 검수 미완료입니다."
        };
    }

    /// <summary>Evidence IO only; never used by the memory save transport.</summary>
    public static class QAEconomyObservationReport
    {
        public const string RelativeOutputRoot = "Logs/QAMachineDevelopment/Expansion/05_Economy/05E_ObservationPreparation";
        public static bool RuntimeExecutionAvailable => false; // No production delegate/runner exists in 05E.

        public static JObject ReadCompatible(string root, string path)
        {
            if (QAEconomyProductionPreparation.IsProductionReportPath(root, path))
                return QAEconomyProductionPreparation.Read(root, path);
            return Read(root, path);
        }

        public static string RequirePath(string root, string path)
        {
            root = Path.GetFullPath(root);
            string safe = QAEconomyStore.RequireChild(path, Path.Combine(root, RelativeOutputRoot));
            QAEconomyStore.RejectReparse(safe, root);
            return safe;
        }

        public static QARunReport Write(string root, string directory, QAEconomyObservationMemoryContract contract,
            QAEconomySkipCollectedRecord record, IEnumerable<QAEconomyObservationSaveRequest> requests,
            string verification, IEnumerable<string> evidencePaths)
        {
            if (contract == null || record == null || !record.Ended) throw new ArgumentException("An ended collector and source contract are required.");
            if (contract.ContentHash != QAEconomyObservationMemory.ContractHash(contract) || record.SourceFingerprint != contract.SourceFingerprint)
                throw new ArgumentException("The record and unchanged source contract must match.");
            var savedRequests = (requests ?? Enumerable.Empty<QAEconomyObservationSaveRequest>()).ToList();
            if (savedRequests.Any(x => x == null || x.RunId != record.RunId || x.ProfileId != record.ProfileId || x.SourceFingerprint != record.SourceFingerprint))
                throw new ArgumentException("Only this collector owner's memory requests may be attached.");
            directory = RequirePath(root, directory);
            if (Directory.Exists(directory)) throw new IOException("A new 05E report directory is required; existing evidence is preserved.");
            var metadata = new QAEconomyObservationReportMetadata
            {
                InitialContract = QAEconomyObservationMemory.Copy(contract), Record = QAEconomyObservationMemory.Copy(record),
                MemoryRequests = QAEconomyObservationMemory.Copy(savedRequests),
                ToolVerification = verification ?? "NOT_ASSESSED",
                EvidencePaths = (evidencePaths ?? Enumerable.Empty<string>()).ToList()
            };
            foreach (string path in Directory.GetFiles(Path.Combine(root, "Assets/Editor/PandaRestaurant/QAMachine"), "*.cs").OrderBy(x => x, StringComparer.Ordinal))
                metadata.QaSources.Add(new QAEconomyReportSource { Path = path, Sha256 = QAEconomyStore.Hash(File.ReadAllBytes(path)), Status = "REPORT_TIME_SOURCE_ONLY" });
            var report = new QARunReport
            {
                FormatVersion = 2, RunId = record.RunId, State = "INCONCLUSIVE", Phase = "ENDED", TimeZoneId = "UTC",
                StopReason = "Workspace 확인 제한 유지; QA 준비 기록은 실제 게임 실행 판정을 해소하지 않습니다.",
                StartedUtc = record.Signals.FirstOrDefault()?.CapturedUtc, FinishedUtc = DateTime.UtcNow.ToString("o"),
                EconomyObservation = metadata, ReportDirectory = directory, IsSelfTest = true,
                UnityVersion = "External QA data/stub only; Unity not started", OperatingSystem = Environment.OSVersion.ToString(),
                WorkspaceResult = "INCONCLUSIVE: 기존 Workspace 확인 제한 유지",
                CoverageLimit = "QA 데이터·메모리 저장 대역·합성 수집 계약. 실제 생산 연결·격리·게임 대조 미검증.",
                SourceIdentity = new QASourceIdentity { Scope = "05E_SOURCE_CONTRACT", Algorithm = "SHA256", Value = contract.SourceFingerprint,
                    Limit = "컴파일 DLL 대응은 별도 compile-inputs/compile-result 근거. 보고서 자체가 컴파일 증거가 아님." },
                StartState = new QAStartStateMetadata { CollectionStatus = "DETACHED_NEW_SAVE_SOURCE_CONTRACT", Source = contract.SourceFingerprint,
                    Reason = "신규 저장 Gold 0; 준비 확인 후 Skip 직전 값은 별도 신호로 수집" }
            };
            report.Notes.Add("합성 수집 검사 / 격리 원본 직접 호출 / 화면 Skip 관찰을 구분합니다. 뒤 두 가지 실제 수행 0회.");
            report.Notes.Add("메모리 저장 성공 조건은 실제 파일 저장·영속성 검증이 아닙니다. 카탈로그 251/81/170, 03C BLOCKED_ISOLATION, 04A 대기 유지.");
            Directory.CreateDirectory(directory); RequirePath(root, directory);
            QAReportWriter.Write(report);
            return report;
        }

        public static JObject Read(string root, string path)
        {
            path = RequirePath(root, path);
            if (Path.GetFileName(path) != "report.json") throw new ArgumentException("Select a common report.json inside 05E.");
            using (var reader = new JsonTextReader(new StreamReader(path, Encoding.UTF8)))
            {
                reader.DateParseHandling = DateParseHandling.None; reader.FloatParseHandling = FloatParseHandling.Decimal;
                var result = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if ((string)result["EconomyObservation"]?["Domain"] != "SKIP_OBSERVATION_PREPARATION") throw new InvalidDataException("Not an observation preparation report.");
                return result;
            }
        }

        public static bool SourcesMatch(string root, JObject report)
        {
            var rows = report?["EconomyObservation"]?["QaSources"] as JArray;
            if (rows == null || rows.Count == 0) return false;
            string qa = Path.GetFullPath(Path.Combine(root, "Assets/Editor/PandaRestaurant/QAMachine"));
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows)
            {
                string p = QAEconomyStore.RequireChild((string)row["Path"], qa);
                QAEconomyStore.RejectReparse(p, root);
                if (!string.Equals(Path.GetDirectoryName(p), qa, StringComparison.OrdinalIgnoreCase) || Path.GetExtension(p) != ".cs" || !seen.Add(p) || !File.Exists(p)
                    || QAEconomyStore.Hash(File.ReadAllBytes(p)) != (string)row["Sha256"]) return false;
            }
            return seen.SetEquals(Directory.GetFiles(qa, "*.cs"));
        }
    }
}
#endif
