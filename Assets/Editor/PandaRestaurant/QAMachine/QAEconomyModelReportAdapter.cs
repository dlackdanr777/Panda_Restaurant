#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomyModelReportMetadata
    {
        public string Domain = "ECONOMY_MODEL", ToolTestStatus, PurposeLabel;
        public string GameComparison = "NOT_VERIFIED", EconomicAssessment = "NOT_EVALUATED";
        public string ReferenceNotice, ModelContract, EvidenceScope;
        public int ModelAttempts = 1, GameFeatures = 0, GameIterations = 0;
        public QAEconomyModelResult Result;
        public List<string> EvidencePaths = new List<string>();
    }

    /// <summary>Pure managed bridge to the common report. No game runner is invoked.</summary>
    public static class QAEconomyModelReportAdapter
    {
        public const string RelativeOutputRoot = "Logs/QAMachineDevelopment/Expansion/05_Economy/05B_ModelEngine";

        public static QARunReport Create(QAEconomySnapshot snapshot, QAEconomyModelPlan plan,
            QAEconomyModelResult result, string reportDirectory, string projectRoot = null,
            string toolTestStatus = "NOT_ASSESSED", IEnumerable<string> evidencePaths = null)
        {
            if (snapshot == null || plan == null || result == null) throw new ArgumentNullException("model report inputs");
            if (result.Status == "RUNNING" || result.Status == "READY") throw new InvalidOperationException("종료 경계 이후 결과만 기록할 수 있습니다.");
            string hash = QAEconomyModelEngine.ComputeInputHash(snapshot, plan);
            if (result.InputHash != hash || result.Plan == null || result.Snapshot == null ||
                QAEconomyModelEngine.ComputeInputHash(result.Snapshot, result.Plan) != hash)
                throw new InvalidOperationException("모델 실행 입력과 보고서 입력 지문이 다릅니다. 결과를 다른 입력에 연결할 수 없습니다.");
            projectRoot = Path.GetFullPath(projectRoot ?? Directory.GetCurrentDirectory());
            reportDirectory = QAEconomyModelStore.RequireOutputDirectory(projectRoot, reportDirectory, plan.Purpose);
            QAEconomyStore.RejectReparse(reportDirectory, projectRoot);
            // Detached serialization copy: later UI edits cannot rewrite run provenance.
            var saved = JsonConvert.DeserializeObject<QAEconomyModelResult>(QAEconomyStore.ToJson(result), QAEconomyStore.JsonSettings);
            var metadata = new QAEconomyModelReportMetadata
            {
                Result = saved, ToolTestStatus = toolTestStatus ?? "NOT_ASSESSED", PurposeLabel = PurposeLabel(plan.Purpose),
                ReferenceNotice = plan.Purpose == "EXPERIMENT" ? "QA 실험 override와 명시 가정을 고정한 계산입니다. 원천 가격·지급량을 변경하거나 출시 기준을 승인하지 않습니다." :
                    plan.Purpose == "SOURCE_REVIEW" || plan.Purpose == "EARLY_FLOW" ? "현행 소스와 고정 분석 조건에 따른 검토 결과, 실제 플레이 대조 전" :
                    plan.Purpose == "REFERENCE_SAMPLE" ? "가격은 원천 참조, 시작 상태·수입·사건 시각은 합성" :
                    plan.Purpose == "MODEL_SELF_TEST" ? "전체 금액·시각은 도구 검증용 합성값이며 실제 게임 경제값이 아닙니다." : "실제 경제 기준 미승인 여부는 선택 범위 준비 상태에서 별도 판정합니다.",
                ModelContract = "시작/종료 경계 포함; 시작 상태 목표 확인 후 같은 시작 시각 사건 처리; 선언한 시각·순서 유지; 재화별 독립 decimal 원장; 난수 시드 미사용",
                EvidenceScope = "외부 엔진 실행 또는 명시적 Editor 모델 실행 범위만 기록합니다. 게임 기능·생산 정산·저장 계약과의 동등성은 미검증입니다.",
                EvidencePaths = evidencePaths == null ? new List<string>() : new List<string>(evidencePaths)
            };
            var report = new QARunReport
            {
                FormatVersion = 2, RunId = saved.RunId, State = saved.Status, Phase = "ENDED",
                StartedUtc = saved.StartedUtc, FinishedUtc = saved.FinishedUtc, TimeZoneId = "UTC",
                StopReason = saved.EndReason, ReportDirectory = reportDirectory, EconomyModel = metadata,
                UnityVersion = saved.RequestSource == "UserButton"
                    ? "Editor 버튼의 순수 모델 요청 · Unity 버전/화면 검수는 별도 실행 근거 참조"
                    : "모델은 Unity 비의존; 이 기록은 Editor/Play 실행 증거가 아님", OperatingSystem = Environment.OSVersion.ToString(),
                WorkspaceResult = "INCONCLUSIVE: 기존 Workspace 확인 제한 유지. 모델 계산은 전체 Workspace 검증이 아닙니다.",
                CoverageLimit = "명시한 입력·사건·모델 가정의 계산 결과입니다. 실제 게임 대조 미검증; 경제 적정성 이번 미평가.",
                SourceIdentity = new QASourceIdentity { Scope = "ECONOMY_MODEL_INPUT", Algorithm = "SHA256", Value = hash,
                    Limit = "고정 스냅샷+모델 계획 직렬화 지문. 소스 빌드 대응은 별도 외부 컴파일 증거 참조." },
                StartState = new QAStartStateMetadata { CollectionStatus = "EXPLICIT_MODEL_INPUT", Source = plan.Source,
                    Reason = "게임 메모리·계정·저장 상태를 읽지 않고 고정 모델 시작 상태만 사용" },
                Settings = null, IsSelfTest = plan.Purpose == "MODEL_SELF_TEST" || plan.Purpose == "REFERENCE_SAMPLE"
            };
            report.Notes.Add("모델 시도 1회와 내부 사건 수를 분리합니다. 입력 차단은 모델 시작·완료 0회이며 게임 Results/Issues는 비어 있습니다.");
            report.Notes.Add(plan.CoreGrowth == null ? "03C BLOCKED_ISOLATION, 04A 생산 UI 연결 대기, Workspace INCONCLUSIVE를 해소하지 않습니다." : "06C 원천 성장 모델은 별도 생산 관찰 근거를 연결합니다. 모델 계산만으로 생산/정리/Workspace PASS를 만들지 않으며 과거 판정은 보존합니다.");
            if(plan.CoreGrowth != null)
            {
                metadata.ReferenceNotice = "06C 원천 입력 정산 산식·소유 평점 재합산·다음 구매 자격. override는 가정 실험; 별도 생산 관찰의 출처/실제 값은 CoreGrowth.ProductionEvidence 참조.";
                metadata.EvidenceScope = "모델은 생산 API를 호출하지 않음. 정산 예정/수거·구매·평점/자격 상태는 공통 원장 확정 경계에서 계산. 생산 대조는 별도 실행 근거만 인정.";
            }
            report.Notes.Add("도구 검사 판정·모델 종료 상태·입력 승인/준비·생산 대조·경제 적정성은 별도 축입니다. 보고서 생성은 HTML 화면 검수 증거가 아닙니다.");
            if (plan.Purpose == "EXPERIMENT")
                report.Notes.Add("실험 버전·effective input·원천/변경값·가정은 EconomyModel.Result.Plan.Experiment 및 Snapshot/Plan/원장에 고정됩니다. 이전 모델 결과를 수정된 UI 입력의 결과로 승격하지 않습니다.");
            return report;
        }

        public static QARunReport Write(QAEconomySnapshot snapshot, QAEconomyModelPlan plan,
            QAEconomyModelResult result, string reportDirectory, string projectRoot = null,
            string toolTestStatus = "NOT_ASSESSED", IEnumerable<string> evidencePaths = null)
        {
            var report = Create(snapshot, plan, result, reportDirectory, projectRoot, toolTestStatus, evidencePaths);
            foreach (string name in new[] { "report.json", "report.html", "issues.csv", "economy-model.csv", "economy-ledger.csv", "economy-policy.csv", "economy-growth.csv" })
                if (File.Exists(Path.Combine(report.ReportDirectory, name))) throw new IOException("기존 모델 보고서는 덮어쓸 수 없습니다.");
            Directory.CreateDirectory(report.ReportDirectory);
            QAEconomyStore.RejectReparse(report.ReportDirectory, Path.GetFullPath(projectRoot ?? Directory.GetCurrentDirectory()));
            QAReportWriter.Write(report);
            return report;
        }

        public static string PurposeLabel(string purpose) => purpose == "EXPERIMENT" ? "사용자 시나리오 실험 · 출시 승인과 별개" : purpose == "EARLY_FLOW" ? "초기 소수 구매 / 별도 지급 경로 원천 검토" : purpose == "SOURCE_REVIEW" ? "현행 소스 기준 검토 모델" : purpose == "MODEL_SELF_TEST" ? "도구 검증용" :
            purpose == "REFERENCE_SAMPLE" ? "가격 참조 예시" : purpose == "BASELINE_DRAFT" ? "실제 경제 초안 · 기준 미승인" : "목적 확인 필요 · " + purpose;
    }
}
#endif
