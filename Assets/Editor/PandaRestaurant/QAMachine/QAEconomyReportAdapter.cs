#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;

namespace PandaRestaurant.Editor.QAMachine
{
    /// <summary>Maps input validation into the shared writer without game counters.</summary>
    public static class QAEconomyReportAdapter
    {
        public static QARunReport Create(QAEconomySnapshot snapshot, QAEconomyScenario scenario,
            QAEconomyValidationResult validation, string reportDirectory)
        {
            if (snapshot == null || scenario == null || validation == null) throw new ArgumentNullException("경제 입력/시나리오/검증 결과");
            if (validation.SnapshotId != snapshot.SnapshotId || validation.ScenarioId != scenario.ScenarioId)
                throw new ArgumentException("검증 결과가 선택한 스냅샷/시나리오와 다릅니다.");
            string snapshotHash = QAEconomyStore.ComputeContentHash(snapshot);
            string scenarioHash = QAEconomyStore.Hash(Encoding.UTF8.GetBytes(QAEconomyStore.ToJson(scenario)));
            if (validation.SnapshotValidationHash != snapshotHash || validation.ScenarioValidationHash != scenarioHash)
                throw new ArgumentException("검증 이후 입력 또는 초안 내용이 변경되었습니다. 현재 편집본을 다시 검증하세요.");
            if (string.IsNullOrWhiteSpace(reportDirectory)) throw new ArgumentException("새 보고서 경로가 필요합니다.");
            var inputs = (snapshot.Inputs ?? new System.Collections.Generic.List<QAEconomyInput>())
                .Concat(scenario.Inputs ?? new System.Collections.Generic.List<QAEconomyInput>()).Where(x => x != null).ToList();
            var metadata = new QAEconomyReportMetadata
            {
                SnapshotId = snapshot.SnapshotId, SourceFingerprint = snapshot.SourceFingerprint,
                SnapshotContentHash = snapshot.ContentHash, ScenarioId = scenario.ScenarioId,
                ScenarioRevisionId = scenario.RevisionId, ScenarioName = scenario.Name,
                ScenarioState = scenario.Status, ScenarioApproval = scenario.Approval,
                ScenarioContentHash = scenarioHash,
                HistoricalSelection = scenario.HistoricalSelection, Readiness = validation.Readiness,
                Scope = "정적 경제 입력의 구조·근거·승인·원천 변경 검증. 실제 게임, 장기 경제 계산, 가격 적정성 및 Unity 화면 검증은 수행하지 않았습니다.",
                SourceCount = snapshot.Sources == null ? 0 : snapshot.Sources.Count,
                InputCount = inputs.Count, MissingCount = inputs.Count(x => x.Value == null || x.Value.State == "Missing" || x.Value.State == "Unresolved"),
                ConflictCount = inputs.Count(x => x.Value != null && x.Value.State == "Conflict"),
                UnapprovedCount = inputs.Count(x => x.Approval != "Approved"),
                StructuralCount = validation.StructuralCount, EvidenceCount = validation.EvidenceCount,
                ApprovalCount = validation.ApprovalCount, GameFeatureCount = 0
            };
            foreach (var source in snapshot.Sources ?? new System.Collections.Generic.List<QAEconomySource>())
                if (source != null) metadata.Sources.Add(new QAEconomyReportSource
                { Path = source.Path, Sha256 = source.Sha256, AfterSha256 = source.AfterSha256, PriorSha256 = source.PriorSha256, Status = source.Status });
            foreach (var issue in validation.Issues ?? new System.Collections.Generic.List<QAEconomyValidationIssue>())
                if (issue != null) metadata.Findings.Add(new QAEconomyReportFinding
                {
                    Code = issue.Code, Kind = issue.Kind, Field = issue.Field, InputId = issue.InputId,
                    Reason = issue.Reason, BlocksCalculation = issue.BlocksCalculation,
                    Source = string.Join("\n", (issue.Provenance ?? new System.Collections.Generic.List<QAEconomyProvenance>())
                        .Where(p => p != null).Select(p => p.SourcePath + " # " + p.Location + " / " + p.RecordId + " / " + p.Member
                            + " / line " + p.Line + " column " + p.Column + " / " + p.EvidenceKind + " / " + p.ExtractedUtc + " / SHA256 " + p.SourceSha256))
                });
            string now = DateTime.UtcNow.ToString("o");
            var report = new QARunReport
            {
                FormatVersion = 2, RunId = "economy-input-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8),
                State = "COMPLETED", Phase = "ENDED", StartedUtc = now, FinishedUtc = now,
                TimeZoneId = "UTC", ReportDirectory = Path.GetFullPath(reportDirectory), EconomyInput = metadata,
                UnityVersion = "미실행", OperatingSystem = Environment.OSVersion.ToString(),
                WorkspaceResult = "INCONCLUSIVE: 입력 파일 검증은 전체 Workspace·게임·Editor 검증이 아닙니다.",
                CoverageLimit = metadata.Scope, StopReason = "경제 입력 검증 완료 · 계산 준비 상태 " + metadata.Readiness,
                SourceIdentity = new QASourceIdentity { Scope = "ECONOMY_INPUT_SOURCES", Value = snapshot.SourceFingerprint,
                    Algorithm = "SHA256", Limit = "선택한 원천별 비원자적 정적 추출; 실제 런타임 적용값·전체 프로젝트 보존 증명 아님" },
                Settings = null, IsSelfTest = false
            };
            report.Notes.Add("게임 기능/반복/획득 결과는 모두 0입니다. 경제 자료 행과 도구 검사 수를 게임 기능 수에 합산하지 않습니다.");
            report.Notes.Add("입력 검증이 정상 동작한 것과 시나리오 승인·계산 준비 상태는 별개입니다. 승인되지 않은 초안도 저장할 수 있습니다.");
            report.Notes.Add("Unity 내부 컴파일·센터 조작·화면·HTML 시각 검수 미실행. 이전 Workspace INCONCLUSIVE를 해소하지 않습니다.");
            return report;
        }

        public static QARunReport Write(QAEconomySnapshot snapshot, QAEconomyScenario scenario,
            QAEconomyValidationResult validation, string reportDirectory, string projectRoot = null)
        {
            projectRoot = Path.GetFullPath(projectRoot ?? Directory.GetCurrentDirectory());
            reportDirectory = QAEconomyStore.RequireChild(reportDirectory, Path.Combine(projectRoot, QAEconomyStore.RelativeOutputRoot));
            QAEconomyStore.RejectReparse(reportDirectory, projectRoot);
            var report = Create(snapshot, scenario, validation, reportDirectory);
            foreach (string name in new[] { "report.json", "report.html", "issues.csv", "economy-inputs.csv" })
                if (File.Exists(Path.Combine(report.ReportDirectory, name))) throw new IOException("기존 보고서를 덮어쓸 수 없습니다. 새 경로를 선택하세요.");
            Directory.CreateDirectory(report.ReportDirectory);
            QAEconomyStore.RejectReparse(report.ReportDirectory, projectRoot);
            QAReportWriter.Write(report);
            return report;
        }

    }
}
#endif
