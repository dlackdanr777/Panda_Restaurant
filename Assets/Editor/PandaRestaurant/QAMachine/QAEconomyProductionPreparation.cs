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
    [Serializable] public sealed class QAEconomyProductionPreparationMetadata
    {
        public string AdapterCode = "IMPLEMENTED", CompositionCode = "IMPLEMENTED_NOT_INVOKED", RunnerCode = "IMPLEMENTED";
        public string Acquisition = "EXTERNAL_CODE_AND_STUB_CHECKS", ActualObservationReason = "NOT_EXECUTED";
        public int ProductionPreparationCalls, ActualSkipCalls, UnityStarts, PlayRuns, WholeGameQaRuns;
        public QAEconomySkipObservationFrame ActualNewState, ActualAfterPreparation, ActualBeforeSkip, ActualAfterSkip;
        public List<QAEconomyReportSource> ProductionSources = new List<QAEconomyReportSource>();
        public List<string> EventContract = new List<string>
        {
            "NewState: source-derived Gold0, reward marker=false, clear=false; actual field values uncollected",
            "Preparation: actual production operation calculates grant and memory-save receipt; no direct5000 assignment",
            "BeforeSkip: captured only after preparation and placement confirmed",
            "SkipRecipe: actual shared recipe body, no Gold grant",
            "Completion: request/response/current/complete observed before explicit runner cleanup"
        };
    }

    // Pure evidence integration. No object composition, entry call, tick or permission grant occurs here.
    public static class QAEconomyProductionPreparation
    {
        public const string RelativeOutputRoot = "Logs/QAMachineDevelopment/Expansion/05_Economy/05F_ProductionBridge";
        public static bool ExecutionAuthorized => false; // This phase does not provide an authorized Unity entry.
        public static string RequirePath(string root, string path)
        {
            root = Path.GetFullPath(root);
            string full = QAEconomyStore.RequireChild(path, Path.Combine(root, RelativeOutputRoot));
            QAEconomyStore.RejectReparse(full, root); return full;
        }
        public static bool IsProductionReportPath(string root, string path)
        {
            try { RequirePath(root, path); return true; } catch (ArgumentException) { return false; }
        }
        public static bool ProductionSourcesMatch(string root, JObject report)
        {
            var rows = report?["EconomyObservation"]?["ProductionBridge"]?["ProductionSources"] as JArray;
            if (rows == null || rows.Count != 3) return false;
            var expected = new HashSet<string>(new[] { "Assets/Scripts/Tutorial/FirstTutorial.cs", "Assets/Scripts/Server/BackendFirstTutorial.cs", "Assets/Scripts/UserData/UserInfo.cs" }
                .Select(p => Path.GetFullPath(Path.Combine(root, p))), StringComparer.OrdinalIgnoreCase);
            foreach(var row in rows)
            {
                string path = Path.GetFullPath((string)row["Path"]);
                if (!expected.Remove(path)) return false;
                QAEconomyStore.RejectReparse(path, root);
                if (!File.Exists(path) || QAEconomyStore.Hash(File.ReadAllBytes(path)) != (string)row["Sha256"]) return false;
            }
            return expected.Count == 0;
        }
        public static QARunReport Write(string root, string directory, string toolStatus, IEnumerable<string> evidence)
        {
            root = Path.GetFullPath(root); directory = RequirePath(root, directory);
            if (Directory.Exists(directory)) throw new IOException("Existing production-preparation evidence cannot be overwritten.");
            var bridge = new QAEconomyProductionPreparationMetadata();
            foreach (var relative in new[] { "Assets/Scripts/Tutorial/FirstTutorial.cs", "Assets/Scripts/Server/BackendFirstTutorial.cs", "Assets/Scripts/UserData/UserInfo.cs" })
            {
                var p=Path.Combine(root,relative);
                bridge.ProductionSources.Add(new QAEconomyReportSource { Path=Path.GetFullPath(p), Sha256=QAEconomyStore.Hash(File.ReadAllBytes(p)), Status="REPORT_TIME_SOURCE_ONLY" });
            }
            var metadata = new QAEconomyObservationReportMetadata
            {
                Preparation="IMPLEMENTED", ToolVerification=toolStatus??"NOT_ASSESSED", ProductionConnection="APPLIED_ALLOWED_THREE_FILES",
                ProductionIsolation="NOT_VERIFIED_IN_UNITY", ExecutionAuthorization="NOT_GRANTED", ProductionBridge=bridge,
                Record=null, InitialContract=null, MemoryRequests=null, EvidencePaths=(evidence??Enumerable.Empty<string>()).ToList(),
                Blockers=new List<string>{"실제 Unity 객체 생명주기·생산 경로 격리는 미검증입니다.","이번 정식 Unity 실행 허용이 없습니다. 단일 승인값으로 실행을 열지 않습니다.","실제 준비/Skip/저장 관찰값은 null이며 대역 검사와 별도입니다.","Workspace INCONCLUSIVE, 실제 게임 대조·경제 적정성·화면 검수 미완료 유지."}
            };
            foreach(var p in Directory.GetFiles(Path.Combine(root,"Assets/Editor/PandaRestaurant/QAMachine"),"*.cs").OrderBy(x=>x,StringComparer.Ordinal))
                metadata.QaSources.Add(new QAEconomyReportSource {Path=p,Sha256=QAEconomyStore.Hash(File.ReadAllBytes(p)),Status="REPORT_TIME_SOURCE_ONLY"});
            var report=new QARunReport
            {
                FormatVersion=2, RunId="05F-preparation-"+Guid.NewGuid().ToString("N"), State="INCONCLUSIVE", Phase="ENDED", TimeZoneId="UTC",
                StartedUtc=DateTime.UtcNow.ToString("o"), FinishedUtc=DateTime.UtcNow.ToString("o"), ReportDirectory=directory,
                StopReason="준비 코드 검증 기록. 실제 생산 관찰 미실행 및 Workspace 확인 제한 유지.", EconomyObservation=metadata, IsSelfTest=true,
                WorkspaceResult="INCONCLUSIVE: 기존 Workspace 확인 제한 유지", UnityVersion="External C# only; Unity not started",
                CoverageLimit="실제 코드·독립 대역 검증만. Unity 객체 생성/생산 준비/Skip/전체게임QA 실행0.",
                StartState=new QAStartStateMetadata {CollectionStatus="NOT_COLLECTED",Reason="생산 경로를 실행하지 않아 관찰 필드는 null"}
            };
            report.Notes.Add("준비 지급과 Skip은 별도 사건. 메모리 저장 성공은 실제 저장 내구성 검증이 아닙니다.");
            report.Notes.Add("카탈로그251/81/170, 기존 경제초안 DRAFT/Pending/NOT_READY, 03C BLOCKED_ISOLATION/04A 대기 유지.");
            Directory.CreateDirectory(directory);RequirePath(root,directory);QAReportWriter.Write(report);return report;
        }
        public static JObject Read(string root,string path)
        {
            path=RequirePath(root,path);
            if(Path.GetFileName(path)!="report.json")throw new ArgumentException("Select a common report.json.");
            using(var r=new JsonTextReader(new StreamReader(path,Encoding.UTF8))){r.DateParseHandling=DateParseHandling.None;r.FloatParseHandling=FloatParseHandling.Decimal;
                var obj=JObject.Load(r,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
                if((string)obj["EconomyObservation"]?["Domain"]!="SKIP_OBSERVATION_PREPARATION"||obj["EconomyObservation"]?["ProductionBridge"]==null)throw new InvalidDataException("Missing05F preparation metadata.");return obj;}
        }
    }
}
#endif
