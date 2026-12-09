#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    public static class QAReportWriter
    {
        public static string CreateDirectory(string runId)
        {
            string path = Path.GetFullPath(Path.Combine("Logs", "QAMachineRuns", runId));
            if (Directory.Exists(path)) throw new IOException("보고서 폴더가 이미 존재합니다.");
            Directory.CreateDirectory(path);
            return path;
        }

        public static string Sanitize(string value)
        {
            value = SanitizeFull(value);
            return value.Length > 16000 ? value.Substring(0, 16000) + " [truncated]" : value;
        }

        // Exported structured input must keep its full value. Apply the same redaction
        // as display text without the display-only 16k character cap.
        public static string SanitizeFull(string value)
        {
            if (string.IsNullOrEmpty(value)) return value ?? "";
            // Redact the entire Bearer value before generic key/value handling; otherwise
            // replacing only the word 'Bearer' can leave its following credential exposed.
            value = Regex.Replace(value, @"(?i)\bBearer\s+[^\s,""'}]+", "Bearer [REDACTED]");
            value = Regex.Replace(value, @"(?i)(authorization|access[_-]?token|refresh[_-]?token|password|secret|inDate|gamerId|ownerId|accountId|userId)([""']?\s*[=:]\s*)([""'])(?:\\.|(?!\3)[^\r\n])*\3", "$1=[REDACTED]");
            value = Regex.Replace(value, @"(?i)(authorization|access[_-]?token|refresh[_-]?token|password|secret|inDate|gamerId|ownerId|accountId|userId)(\s*[=:]\s*|""\s*:\s*"")[^\s,;""}]+", "$1=[REDACTED]");
            value = Regex.Replace(value, @"\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b", "[EMAIL]");
            value = Regex.Replace(value, @"\beyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\b", "[TOKEN]");
            return value;
        }

        public static QAIterationResult ToResult(QAIterationContext context, double milliseconds)
        {
            return new QAIterationResult
            {
                ScenarioId = Sanitize(context.ScenarioId), Status = context.Status.ToString(), Summary = Sanitize(context.Summary),
                BaseSeed = context.BaseSeed, Seed = context.Seed, Iteration = context.Iteration,
                Expected = Sanitize(context.Expected), Actual = Sanitize(context.Actual),
                PurchaseRequests = context.PurchaseRequests, AcquisitionCount = context.AcquisitionCount,
                Milliseconds = milliseconds, Actions = CleanActions(context.Actions)
            };
        }

        internal static List<QAActionRecord> CleanActions(IEnumerable<QAActionRecord> actions)
        {
            return (actions ?? Enumerable.Empty<QAActionRecord>()).Where(a => a != null).Select(a => new QAActionRecord { Order = a.Order, Action = Sanitize(a.Action), Input = Sanitize(a.Input), Expected = Sanitize(a.Expected), Actual = Sanitize(a.Actual) }).ToList();
        }

        public static void Write(QARunReport report)
        {
            if (report == null) throw new ArgumentNullException(nameof(report));
            report.Connection = QAConnectionReportAdapter.Read(JObject.FromObject(report));
            var summary = QARunPresentation.Build(report);
            report.Presentation = summary;
            string directory = report.ReportDirectory;
            var csv = new StringBuilder("Issue ID,기능,심각도,발생 횟수,첫 발생 시드,반복 번호,재현 가능 여부,상태,요약,증거 경로\r\n");
            foreach (var issue in report.Issues)
                csv.AppendLine(string.Join(",", new[] { issue.Id, issue.ScenarioId, issue.Severity, issue.Occurrences.ToString(), issue.FirstSeed.ToString(), issue.FirstIteration.ToString(), issue.ReplayReason, issue.Status, issue.Summary, issue.EvidencePath }.Select(Csv)));
            File.WriteAllText(Path.Combine(directory, "issues.csv"), csv.ToString(), new UTF8Encoding(true));
            var html = new StringBuilder("<!doctype html><html lang='ko'><meta charset='utf-8'><title>모두의 레스토랑 QA 보고서</title><style>body{font:15px system-ui;margin:36px;max-width:1300px;background:#f6f7f9;color:#152130}table{border-collapse:collapse;width:100%;background:white}td,th{border:1px solid #ccd3db;padding:8px;text-align:left}pre{white-space:pre-wrap;overflow-wrap:anywhere;background:#fff;padding:12px}.FAIL{color:#a40013}.PASS{color:#00764e}small{color:#526171}</style><h1>모두의 레스토랑 — 통합 QA 시뮬레이터</h1>");
            html.Append("<p>Run ID: ").Append(H(QARunPresentation.Text(summary.RunId))).Append(report.IsSelfTest ? " · QA 도구 자체검증 (게임 검증 아님)" : "").Append("</p>");
            WriteConnectionSection(report, html);
            if (report.UiExecution != null)
                WriteUiExecutionSection(report, html, summary);
            else if (report.EconomyComparison != null)
            {
                var comparison = report.EconomyComparison;
                bool completeShape = comparison.A?.Result?.Plan != null && comparison.B?.Result?.Plan != null
                    && comparison.A.Result.Snapshot != null && comparison.B.Result.Snapshot != null;
                html.Append(completeShape ? QAEconomyComparison.RenderHtml(comparison)
                    : "<h2>저장 결과 비교 · 미확인</h2><p>A/B 필수 결과·계획·스냅샷이 빠졌습니다. 누락을 0/PASS로 채우지 않습니다.</p>");
                File.WriteAllText(Path.Combine(directory, "economy-comparison.csv"), completeShape ? QAEconomyComparison.Csv(comparison)
                    : "kind,status,reason\r\ncomparison,INCONCLUSIVE,missing required A/B result plan or snapshot\r\n", new UTF8Encoding(true));
            }
            else if (report.EconomyExecution != null)
                WriteEconomyExecutionSection(report, html, summary);
            else if (report.EconomyObservation != null)
                WriteEconomyObservationSection(report, html);
            else if (report.EconomyModel?.Result?.Plan != null && report.EconomyModel.Result.Readiness != null && report.EconomyModel.Result.Snapshot != null)
                WriteEconomyModelSection(report, html);
            else if (report.EconomyModel != null)
                html.Append("<h2>경제 모델 기록 · 미확인</h2><p>필수 결과·계획·스냅샷·준비 정보가 빠졌습니다. 원문 null을 보존하며 완료로 채우지 않습니다.</p>");
            else if (report.EconomyInput != null)
                WriteEconomySection(report, html);
            else
            {
            html.Append("<h2>전체 판정: <span class='").Append(H(summary.Verdict)).Append("'>").Append(H(summary.VerdictLabel)).Append("</span></h2><p>").Append(H(summary.Reason)).Append("</p>");
            html.Append("<p>실행 단계: ").Append(H(summary.PhaseLabel)).Append(" · 원본 실행 상태: ").Append(H(QARunPresentation.Text(summary.RawState))).Append("</p>");
            html.Append("<p>선택 기능 ").Append(C(summary.SelectedFeatures)).Append("개 · 요청 반복 ").Append(C(summary.Requested)).Append("회 · 시작한 반복 ").Append(C(summary.Started)).Append("회 · 종료된 반복 ").Append(C(summary.Completed)).Append("회 · 중도 종료 ").Append(C(summary.Interrupted)).Append("회 · 시작 전 차단 ").Append(C(summary.BlockedBeforeStart)).Append("회</p>");
            html.Append("<p>종료된 반복은 중도 종료도 포함합니다. 항목 결과 집계: PASS ").Append(C(summary.Pass)).Append(" / FAIL ").Append(C(summary.Fail)).Append(" / SUSPECTED ").Append(C(summary.Suspected)).Append(" / BLOCKED ").Append(C(summary.Blocked)).Append(" / INCONCLUSIVE ").Append(C(summary.Inconclusive)).Append(" / NOT RUN ").Append(C(summary.NotRun)).Append("</p>");
            html.Append("<p>NUnit leaf 검사 사례 수: ").Append(C(summary.NUnitCases)).Append(". 기능 수·반복 수·내부 검사 사례 수는 서로 다른 단위입니다.</p>");
            html.Append("<p>기본 시드 ").Append(C(summary.BaseSeed)).Append(" · ").Append(H(QARunPresentation.Text(summary.Mode))).Append(" · ").Append(H(QARunPresentation.Text(summary.Environment))).Append("</p>");
            html.Append("<p>Workspace: ").Append(H(QARunPresentation.Text(summary.WorkspaceResult))).Append("</p><h3>판정 제한</h3><ul>");
            foreach (string limit in summary.Limitations) html.Append("<li>").Append(H(limit)).Append("</li>");
            html.Append("</ul><p>").Append(H(QARunPresentation.Text(summary.CoverageLimit))).Append("</p>");
            html.Append("<h3>기록과 시작 상태</h3><p>형식 버전: ").Append(C(summary.FormatVersion)).Append(" · 시간대: ").Append(H(QARunPresentation.Text(summary.TimeZoneId))).Append("</p>");
            html.Append("<p>시작 상태: ").Append(H(summary.StartStateSummary)).Append("</p><p>소스 식별: ").Append(H(summary.SourceIdentitySummary)).Append("</p>");
            html.Append("<details><summary>고정 실행 계획과 소스 식별 파일</summary><pre>").Append(H(report.FixedPlan == null ? "독립된 고정 실행 계획 정보 없음" : JsonConvert.SerializeObject(report.FixedPlan, Formatting.Indented))).Append("</pre><pre>").Append(H(report.SourceIdentity?.Files == null ? "파일별 식별 정보 없음" : string.Join("\n", report.SourceIdentity.Files))).Append("</pre></details>");
            html.Append("<p>보고서 경로: ").Append(H(directory)).Append(" · report.json / report.html / issues.csv · 반복 증거 iterations.jsonl: ").Append(File.Exists(Path.Combine(directory, "iterations.jsonl")) ? "파일 있음 (내용 완전성은 별도)" : "파일 없음").Append("</p>");
            html.Append("<table><tr><th>기능 / 항목 판정 / 원본 상태</th><th>범위와 반복 단위</th><th>요청 / 시작 / 종료 / 중도 종료 / 시작 전 차단</th><th>PASS / FAIL / 의심</th><th>차단 / 불확정 / 미실행</th><th>구매 요청 / 획득 결과</th></tr>");
            foreach (var r in summary.Scenarios)
                html.Append("<tr><td>").Append(H(r.Id + " / " + r.GroupName + " / " + r.Name + " / " + r.Verdict + " / 원본 " + QARunPresentation.Text(r.RawStatus))).Append("</td><td>").Append(H(QARunPresentation.Text(r.Support) + " · " + QARunPresentation.Text(r.Unit) + " · " + QARunPresentation.Text(r.Detail))).Append("</td><td>").Append(C(r.Requested)).Append(" / ").Append(C(r.Started)).Append(" / ").Append(C(r.Completed)).Append(" / ").Append(C(r.Interrupted)).Append(" / ").Append(C(r.BlockedBeforeStart)).Append("</td><td>").Append(C(r.Pass)).Append(" / ").Append(C(r.Fail)).Append(" / ").Append(C(r.Suspected)).Append("</td><td>").Append(C(r.Blocked)).Append(" / ").Append(C(r.Inconclusive)).Append(" / ").Append(C(r.NotRun)).Append("</td><td>").Append(C(r.PurchaseRequests)).Append(" / ").Append(C(r.AcquisitionCount)).Append("</td></tr>");
            html.Append("</table><h2>결함과 관찰</h2><p>결함 발견과 원인 확정은 별개입니다. 동일 입력 재실행은 동일 결과 보장을 뜻하지 않습니다.</p>");
            foreach (var i in report.Issues)
            {
                html.Append("<details open><summary>").Append(H(i.Id + " / " + i.Severity + " / " + i.Status + " / " + i.Summary)).Append(" (빈도 ").Append(i.Occurrences).Append(")</summary><p>").Append(H(i.ScenarioId + " · 시드 " + i.FirstSeed + " · 반복 " + i.FirstIteration + " · 모드 " + i.Mode)).Append("</p><p>");
                html.Append(H(i.Replayable ? "재현: QA 창의 해당 이슈 ‘실패 시드 재현’. 기록된 기본 시드·원래 반복 번호·검사 모드·실행 예산을 재사용합니다. " + i.ReplayReason : "자동 재현 미지원: " + i.ReplayReason));
                html.Append("</p><pre>").Append(H("예상: " + i.Expected + "\n실제: " + i.Actual)).Append("</pre><pre>").Append(H(JsonConvert.SerializeObject(i.Actions, Formatting.Indented))).Append("</pre><pre>").Append(H(i.StackTrace)).Append("</pre></details>");
            }
            }
            html.Append("<h2>미검증·실행 메모</h2><ul>");
            foreach (string note in report.Notes) html.Append("<li>").Append(H(note)).Append("</li>");
            html.Append("</ul><p><small>UTC ").Append(H(report.StartedUtc + " → " + report.FinishedUtc)).Append(" · Unity ").Append(H(report.UnityVersion)).Append("</small></p></html>");
            File.WriteAllText(Path.Combine(directory, "report.html"), html.ToString(), new UTF8Encoding(false));
            // JSON is the final completion record: a failed CSV/HTML write must not leave
            // an earlier JSON claiming the entire report set completed successfully.
            // Sanitize a serialization copy, including future fields and controller errors.
            JToken json = JToken.FromObject(report);
            SanitizeJson(json, report.EconomyComparison != null || report.EconomyModel?.Result?.Plan?.Experiment != null || report.EconomyModel?.Result?.Plan?.Policies != null);
            File.WriteAllText(Path.Combine(directory, "report.json"), json.ToString(Formatting.Indented), new UTF8Encoding(false));
        }

        private static void WriteConnectionSection(QARunReport report, StringBuilder html)
        {
            var c = report.Connection;
            html.Append("<details><summary>공통 실행 계약 · 출처와 독립 판정 축</summary><p>기존 모듈 기록의 값과 참조를 연결합니다. NOT_COLLECTED는 미수집이며 다른 모듈의 미구현을 뜻하지 않습니다. 실행 완료·경제 적정성·시각 확인은 서로 다른 축입니다.</p><table>");
            var values = JObject.FromObject(c);
            var csv = new StringBuilder("kind,key,value\r\n");
            foreach (var field in values.Properties())
            {
                if (field.Value is JObject group)
                    foreach (var child in group.Properties())
                    {
                        string value = QAConnectionReportAdapter.Value(child.Value);
                        ModelHtmlRow(html, field.Name + "/" + child.Name, value);
                        csv.AppendLine(string.Join(",", new[] { field.Name, child.Name, value }.Select(Csv)));
                    }
                else
                {
                    string value = QAConnectionReportAdapter.Value(field.Value);
                    ModelHtmlRow(html, field.Name, value);
                    csv.AppendLine(string.Join(",", new[] { "contract", field.Name, value }.Select(Csv)));
                }
            }
            html.Append("</table></details>");
            File.WriteAllText(Path.Combine(report.ReportDirectory, "connection.csv"), csv.ToString(), new UTF8Encoding(true));
        }

        private static void WriteUiExecutionSection(QARunReport report, StringBuilder html, QARunSummary summary)
        {
            var ui = report.UiExecution;
            bool shop = (string)ui["ScenarioId"] == "UI.BASIC_SHOP.GOLD_TABLE01_01";
            html.Append("<h2>게임 UI 대표 관찰 · ").Append(H(summary.VerdictLabel)).Append("</h2><p>").Append(H(summary.Reason))
                .Append(shop ? "</p><p>Gold 표시와 필수 구매 버튼만 검사합니다. 정상 화면과 의도한 표시 오류를 구분하며, 주입 화면 FAIL은 실제 게임 결함으로 합산하지 않습니다. 선택 사례와 실제 구매·저장 횟수는 아래 기록합니다. 비 Play 소유 UI 관찰이며 물리 터치·실계정 거래·경제 적정성 검사가 아닙니다.</p><table>" : "</p><p>상태·완료 신호 관찰과 시각 검수는 별도입니다. 실거래·광고·결제·경제 적정성 검사가 아닙니다.</p><table>" );
            var csv = new StringBuilder("kind,key,value\r\n");
            foreach (string key in new[] { "RequestSource", "InputMethod", "ScenarioId", "ScenarioVersion", "SelectedCases", "Purpose", "Readiness", "Phase", "Execution", "Checks", "SaveContent", "Cleanup", "Workspace", "ScreenVerification", "EconomicAssessment" })
            {
                string value = QAConnectionReportAdapter.Value(ui[key]);
                ModelHtmlRow(html, key, value);
                csv.AppendLine(string.Join(",", new[] { "summary", key, value }.Select(Csv)));
            }
            if (ui["WorkspaceProtection"] is JObject)
                foreach (string key in new[] { "WorkspaceContract", "RawWorkspace", "RawWorkspaceReason", "WorkspaceReason", "UndoGroupDiagnostic", "WorkspaceObservedScope" })
                {
                    string value = QAConnectionReportAdapter.Value(ui[key]);
                    ModelHtmlRow(html, key, value);
                    csv.AppendLine(string.Join(",", new[] { "workspace", key, value }.Select(Csv)));
                }
            html.Append("</table><h3>실제 단계·완료 근거</h3><table><tr><th>단계</th><th>결과</th><th>관찰 시각</th><th>근거</th></tr>");
            foreach (var stage in (ui["Stages"] as JArray ?? new JArray()).OfType<JObject>())
            {
                ModelHtmlRow(html, QAConnectionReportAdapter.Value(stage["Stage"]), QAConnectionReportAdapter.Value(stage["Status"]),
                    QAConnectionReportAdapter.Value(stage["ObservedUtc"]), QAConnectionReportAdapter.Value(stage["Reason"]) + " / " + QAConnectionReportAdapter.Value(stage["Evidence"]));
                foreach (var field in stage.Properties()) csv.AppendLine(string.Join(",", new[] { "stage", QAConnectionReportAdapter.Value(stage["Stage"]) + "/" + field.Name, QAConnectionReportAdapter.Value(field.Value) }.Select(Csv)));
            }
            html.Append("</table>");
            if (shop)
            {
                html.Append("<h3>정상 화면·의도한 오류 검출</h3><table><tr><th>사례</th><th>분류</th><th>화면 판정</th><th>검사기 검증</th><th>기대·실제 표시·관찰 근거</th></tr>");
                foreach (var item in (ui["Cases"] as JArray ?? new JArray()).OfType<JObject>())
                {
                    string id = QAConnectionReportAdapter.Value(item["Id"]);
                    ModelHtmlRow(html, id, (bool?)item["Injected"] == true ? "의도한 소유 표시 오류" : "미주입 정상 화면",
                        QAConnectionReportAdapter.Value(item["ScreenStatus"]), QAConnectionReportAdapter.Value(item["ToolVerification"]),
                        QAConnectionReportAdapter.Value(item["Observations"]));
                    foreach (var field in item.Properties()) csv.AppendLine(string.Join(",", new[] { "case", id + "/" + field.Name, QAConnectionReportAdapter.Value(field.Value) }.Select(Csv)));
                }
                html.Append("</table><h3>실제 소유 화면 렌더링 증거</h3>");
                foreach (var item in (ui["Cases"] as JArray ?? new JArray()).OfType<JObject>())
                    foreach (var capture in item["Screenshots"] as JArray ?? new JArray())
                    {
                        string relative = capture.Type == JTokenType.String ? (string)capture : (string)capture["Path"];
                        string full = null;
                        try { if (!string.IsNullOrWhiteSpace(relative) && !Path.IsPathRooted(relative)) full = Path.GetFullPath(Path.Combine(report.ReportDirectory, relative)); } catch (ArgumentException) { }
                        string prefix = Path.GetFullPath(report.ReportDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                        bool valid = full != null && full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && string.Equals(Path.GetExtension(full), ".png", StringComparison.OrdinalIgnoreCase) && File.Exists(full);
                        if (!valid) { html.Append("<p>화면 증거 미확인: ").Append(H(relative ?? "경로 미수집")).Append("</p>"); continue; }
                        string href = string.Join("/", relative.Replace('\\', '/').Split('/').Select(Uri.EscapeDataString));
                        string label = QAConnectionReportAdapter.Value(item["Id"]) + " / " + relative;
                        html.Append("<figure><a href=\"").Append(H(href)).Append("\"><img src=\"").Append(H(href)).Append("\" alt=\"").Append(H(label)).Append("\" style=\"max-width:100%;height:auto\"></a><figcaption>").Append(H(label)).Append("</figcaption></figure>");
                    }
            }
            html.Append("<details><summary>소유·계수·정리 상세</summary><pre>").Append(H(ui.ToString(Formatting.Indented))).Append("</pre></details>");
            foreach (var field in (ui["Counts"] as JObject ?? new JObject()).Properties())
                csv.AppendLine(string.Join(",", new[] { "count", field.Name, QAConnectionReportAdapter.Value(field.Value) }.Select(Csv)));
            File.WriteAllText(Path.Combine(report.ReportDirectory, "ui-execution.csv"), csv.ToString(), new UTF8Encoding(true));
        }

        private static void WriteEconomyExecutionSection(QARunReport report, StringBuilder html, QARunSummary summary)
        {
            var e = report.EconomyExecution;
            html.Append("<h2>초기 상태 Skip 관찰 · ").Append(H(summary.VerdictLabel)).Append("</h2><p>")
                .Append(H(summary.Reason)).Append("</p><table><tr><th>독립 판정 축</th><th>결과</th></tr>");
            string[] axes = { "RequestSource", "Phase", "Execution", "SaveResponses", "SaveContent", "ReadConversion", "Cleanup", "Workspace" };
            foreach (var key in axes) ModelHtmlRow(html, key, e[key]?.ToString(Formatting.None) ?? "NOT_VERIFIED");
            ModelHtmlRow(html, "전체 프로필 재로드 / 실서버 저장 내구성 / 장기 경제", "NOT_VERIFIED / NOT_VERIFIED / 이번 범위 아님");
            html.Append("</table><h3>실제 실행 수</h3><p>").Append(H(e["CounterSource"]?.ToString() ?? "출처 미수집"))
                .Append(". 아래 수는 순수 모델·합성 검사 수와 합산하지 않습니다.</p><table>");
            string[] counts = { "ProfileAttempts", "PreparationRuns", "SkipCalls", "SaveRequests", "SaveResponseCount", "CleanupAttempts", "PlayRuns", "ReportOpenRequests" };
            foreach (string key in counts) ModelHtmlRow(html, key, e[key]?.ToString() ?? "미수집");
            html.Append("</table><h3>요청별 저장 내용</h3><p>준비·완료 시점별 고정 입력과 확정 행을 대조합니다. 응답 성공만으로 내용 PASS를 만들지 않습니다.</p>");
            var records = e.SelectToken("Production.SaveContent.Records") as JArray
                ?? e.SelectToken("Production.saveContent.records") as JArray ?? new JArray();
            html.Append("<pre>").Append(H(records.ToString(Formatting.Indented))).Append("</pre>");
            var csv = new StringBuilder("kind,key,value\r\n");
            foreach (var key in axes.Concat(counts))
                csv.AppendLine(string.Join(",", new[] { "summary", key, e[key]?.ToString(Formatting.None) ?? "NOT_VERIFIED" }.Select(Csv)));
            foreach (var row in records.OfType<JObject>())
                foreach (var field in row.Properties())
                    csv.AppendLine(string.Join(",", new[] { "request", (row["RequestId"] ?? row["requestId"])?.ToString() + "/" + field.Name, field.Value.ToString(Formatting.None) }.Select(Csv)));
            File.WriteAllText(Path.Combine(report.ReportDirectory, "economy-execution.csv"), csv.ToString(), new UTF8Encoding(true));
            html.Append("<h3>판정 제한</h3><ul>");
            foreach (var limit in summary.Limitations) html.Append("<li>").Append(H(limit)).Append("</li>");
            html.Append("</ul><p>보고서: report.json / report.html / economy-execution.csv / issues.csv</p>");
        }

        private static void WriteEconomyObservationSection(QARunReport report, StringBuilder html)
        {
            var e = report.EconomyObservation;
            html.Append("<h2>").Append(e.ProductionBridge == null ? "05E" : "05F").Append(" Skip 관찰 준비 · 실제 게임 대조 전</h2><table>");
            ModelHtmlRow(html, "QA 준비 코드 / 외부 검사", e.Preparation + " / " + e.ToolVerification);
            ModelHtmlRow(html, "원본 연결 / 생산 격리 / 실행 허용", e.ProductionConnection + " / " + e.ProductionIsolation + " / " + e.ExecutionAuthorization);
            ModelHtmlRow(html, "관찰 방법 / 수집 결과", e.Record == null ? "실제 관찰 미수집 / 생산 준비·Skip 미실행" : e.Record.ObservationKind + " / " + e.Record.Status + " / " + e.Record.ComparisonStatus);
            if (e.ProductionBridge != null)
                ModelHtmlRow(html, "생산 adapter / 객체 구성 / 실행기", e.ProductionBridge.AdapterCode + " / " + e.ProductionBridge.CompositionCode + " / " + e.ProductionBridge.RunnerCode);
            ModelHtmlRow(html, "실제 원본 호출 / 화면 Skip / 신규 게임 연결", "0 / 0 / 0");
            ModelHtmlRow(html, "Workspace", report.WorkspaceResult);
            html.Append("</table><h3>차단 이유</h3><ul>");
            foreach (var reason in e.Blockers) html.Append("<li>").Append(H(reason)).Append("</li>");
            html.Append("</ul><h3>실제 관찰값</h3><p>미수집. 합성 수집기 검사의 값과 예상 계약은 실제 결과가 아닙니다.</p>");
            html.Append("<details><summary>합성 수집·별도 예상 계약·누락 필드·저장 대역 기록</summary><pre>")
                .Append(H(QAEconomyStore.ToJson(e))).Append("</pre></details>");
        }

        private static void WriteEconomySection(QARunReport report, StringBuilder html)
        {
            var e = report.EconomyInput;
            html.Append("<h2>경제 입력 검증 · 계산 준비 상태: ").Append(H(e.Readiness)).Append("</h2><p>").Append(H(e.Scope)).Append("</p>");
            html.Append("<p>원천 스냅샷 ").Append(H(e.SnapshotId)).Append(" · 시나리오 ").Append(H(e.ScenarioName + " / " + e.ScenarioId))
                .Append(" · 상태 ").Append(H(e.ScenarioState + " / 승인 " + e.ScenarioApproval)).Append(" · 저장 버전 ").Append(H(e.ScenarioRevisionId ?? "미저장 초안"))
                .Append(" · 과거 스냅샷 명시 선택 ").Append(e.HistoricalSelection ? "예" : "아니오").Append("</p>");
            html.Append("<p>게임 기능·반복 실행 0개. 원천 ").Append(e.SourceCount).Append("개 · 입력 레코드(원천+초안) ").Append(e.InputCount)
                .Append("개 · 누락/미확정 ").Append(e.MissingCount).Append(" · 상충 ").Append(e.ConflictCount).Append(" · 미승인 ").Append(e.UnapprovedCount).Append("</p>");
            html.Append("<p>구조 오류 ").Append(e.StructuralCount).Append(" · 근거 관련 ").Append(e.EvidenceCount).Append(" · 승인 관련 ").Append(e.ApprovalCount)
                .Append(". 준비 상태는 계산을 차단하는 문제를 기준으로 합니다. 과거 원천 선택 안내는 차단하지 않을 수 있습니다.</p>");
            html.Append("<p>원천 지문: ").Append(H(e.SourceFingerprint)).Append("<br>스냅샷 내용 SHA256: ").Append(H(e.SnapshotContentHash))
                .Append("<br>시나리오 내용 SHA256: ").Append(H(e.ScenarioContentHash)).Append("</p>");
            html.Append("<p>공통 게임 실행 판정은 경제 준비 상태가 아닙니다. Workspace: ").Append(H(report.WorkspaceResult))
                .Append("</p><p>보고서 경로: ").Append(H(report.ReportDirectory)).Append(" · report.json / report.html / economy-inputs.csv / issues.csv(기존 게임 형식, 경제 문제는 별도)</p>");
            html.Append("<h3>입력 검증 문제</h3><table><tr><th>종류 / 코드</th><th>필드 / 입력</th><th>계산 차단</th><th>이유</th><th>출처</th></tr>");
            foreach (var issue in e.Findings)
                html.Append("<tr><td>").Append(H(issue.Kind + " / " + issue.Code)).Append("</td><td>").Append(H(issue.Field + " / " + issue.InputId))
                    .Append("</td><td>").Append(issue.BlocksCalculation ? "예" : "아니오").Append("</td><td>").Append(H(issue.Reason)).Append("</td><td>").Append(H(issue.Source)).Append("</td></tr>");
            html.Append("</table><h3>원천별 지문</h3><table><tr><th>원천</th><th>SHA256 / 추출 후 SHA256</th><th>과거 SHA256 / 상태</th></tr>");
            foreach (var source in e.Sources)
                html.Append("<tr><td>").Append(H(source.Path)).Append("</td><td>").Append(H(source.Sha256 + " / " + source.AfterSha256))
                    .Append("</td><td>").Append(H(source.PriorSha256 + " / " + source.Status)).Append("</td></tr>");
            html.Append("</table>");
            var csv = new StringBuilder("record_type,scope,snapshot_id,source_fingerprint,scenario_id,scenario_revision,scenario_state,readiness,game_feature_count,code,kind,field,input_id,blocks_calculation,reason,source\r\n");
            Action<string, string, string, string, string, string, string, string> row = (type, code, kind, field, input, blocks, reason, source) =>
                csv.AppendLine(string.Join(",", new[] { type, e.Scope, e.SnapshotId, e.SourceFingerprint, e.ScenarioId,
                    e.ScenarioRevisionId, e.ScenarioState, e.Readiness, "0", code, kind, field, input, blocks, reason, source }.Select(Csv)));
            row("summary", "", "", "", "", "", "시나리오 승인: " + e.ScenarioApproval + "; 입력 레코드는 게임 기능 수가 아닙니다.", "snapshot SHA256 " + e.SnapshotContentHash + "; scenario SHA256 " + e.ScenarioContentHash);
            foreach (var source in e.Sources) row("source", "", source.Status, "", "", "", "SHA256 " + source.Sha256 + "; after " + source.AfterSha256 + "; prior " + source.PriorSha256, source.Path);
            foreach (var issue in e.Findings) row("finding", issue.Code, issue.Kind, issue.Field, issue.InputId,
                issue.BlocksCalculation ? "true" : "false", issue.Reason, issue.Source);
            File.WriteAllText(Path.Combine(report.ReportDirectory, "economy-inputs.csv"), csv.ToString(), new UTF8Encoding(true));
        }

        private static void WriteEconomyModelSection(QARunReport report, StringBuilder html)
        {
            var m = report.EconomyModel; var r = m.Result; var p = r.Plan; var ready = r.Readiness; var n = r.Counts;
            html.Append("<h2>경제 모델 · ").Append(H(m.PurposeLabel)).Append("</h2><p><strong>").Append(H(m.ReferenceNotice)).Append("</strong></p>");
            html.Append("<table><tr><th>독립 판정 축</th><th>이번 기록</th></tr>");
            ModelHtmlRow(html, "도구 검사", m.ToolTestStatus);
            ModelHtmlRow(html, "모델 실행 상태 / 종료 이유", r.Status + " / " + r.EndReason);
            ModelHtmlRow(html, "모델 시도 / 실제 시작 / 정상 완료", m.ModelAttempts + " / " + n.ModelStarted + " / " + n.ModelCompleted);
            ModelHtmlRow(html, "선택 범위 준비 상태", ready.Status + " / 잔액 " + ready.BalanceReady + " / 모델 시각 " + ready.ModelTimeReady + " / 현실시간 " + ready.RealTimeReady);
            ModelHtmlRow(html, "입력 출처·승인", p.Purpose == "EXPERIMENT" ? "고정 원천·명시적 사용자 가정·실험 변경값의 별도 분석. 실험 준비는 출시 승인이 아닙니다." :
                p.Purpose == "EARLY_FLOW" ? "현행 원천·초기 Skip 조건의 소수 구매 및 별도 지급 연결; 기획 승인 Pending 유지. 기존 실제 초안과 별도" :
                p.Purpose == "SOURCE_REVIEW" ? "현행 원천 사실·파생값·고정 분석 조건을 대조한 검토 목적; 기획 승인 " + (p.SourceReview?.PlanningApproval ?? "미수집") + " 유지. 기존 실제 초안의 승인과 별도" :
                p.Purpose == "BASELINE_DRAFT" ? "원천 참조 + 실제 경제 초안; 필수 입력·재화의 출시 승인 검사를 유지" : "명시적 도구 검증 목적; 필수 단위·범위·근거 검증은 유지하며 출시 승인을 생성하지 않음");
            ModelHtmlRow(html, "원래 초안 상태 / 준비 상태", (p.OriginalDraftStatus ?? "해당 없음") + " / " + (p.OriginalDraftReadiness ?? "해당 없음") + "; 모델 검증은 출시 승인으로 저장되지 않음");
            ModelHtmlRow(html, "실제 게임 대조", "미검증 / " + m.GameComparison);
            ModelHtmlRow(html, "경제 적정성", "이번 미평가 / " + m.EconomicAssessment);
            ModelHtmlRow(html, "기존 Workspace", report.WorkspaceResult);
            html.Append("</table><p>게임 기능·반복 실행 0. 모델 내부 사건과 도구 사례는 게임 카탈로그 연결 수에 합산하지 않습니다.</p>");
            html.Append(QAEconomyPolicyReport.RenderHtml(r));
            html.Append(QAEconomyCoreGrowthReport.Html(r));
            if (p.Purpose == "SOURCE_REVIEW") WriteSourceReviewSection(r, html);
            if (p.Experiment != null)
            {
                html.Append("<h3>선택 실험 조건</h3><p>").Append(H(p.Name + " · " + p.PurposeEvidence))
                    .Append("</p><p>").Append(H(p.Experiment.Description + " · 목적: " + p.Experiment.Objective))
                    .Append("</p><p>고정 스냅샷과 현재 계산 엔진의 조합입니다. 과거 게임 전체 재현·출시 승인·경제 적정성 판정이 아닙니다.</p><table><tr><th>대상 입력 / 상품 / 사건</th><th>원천값 / 단위</th><th>실험값</th><th>이유 / 개정</th></tr>");
                foreach (var change in p.Experiment.Overrides)
                    ModelHtmlRow(html, change.InputId + " / " + change.ProductId + " / " + string.Join("; ", change.EventIds),
                        MN(change.SourceValue) + " " + change.Unit + " / " + change.CurrencyId, MN(change.Value), change.Reason + " / " + change.ScenarioRevision);
                html.Append("</table>")
                    .Append("<details><summary>원천값·변경값·이유·시나리오 버전·제외 범위</summary><pre>")
                    .Append(WebUtility.HtmlEncode(SanitizeFull(QAEconomyStore.ToJson(p.Experiment)))).Append("</pre></details>");
            }
            if (p.Purpose == "EARLY_FLOW")
            {
                html.Append("<h3>05D 초기 흐름 · 실제 게임 대조 전</h3><table>");
                foreach (var pair in QAEconomyEarlyFlow.Summary(p, r)) ModelHtmlRow(html, pair.Key, pair.Value);
                html.Append("</table><details><summary>계획 투영: 구매 전후 상태·수거 전이·원천·분석 조건 (실제 확정은 원장)</summary><pre>")
                    .Append(H(QAEconomyStore.ToJson(p.EarlyFlow))).Append("</pre></details>");
            }
            html.Append("<h3>재화별 원장 요약</h3><table><tr><th>재화</th><th>시작</th><th>확정 수입</th><th>확정 지출</th><th>종료</th><th>원장 등식</th></tr>");
            foreach (var c in r.CurrencyTotals)
                html.Append("<tr><td>").Append(H(c.CurrencyId)).Append("</td><td>").Append(MN(c.Start)).Append("</td><td>").Append(MN(c.Income))
                    .Append("</td><td>").Append(MN(c.Expense)).Append("</td><td>").Append(MN(c.End)).Append("</td><td>").Append(c.Reconciled ? "일치" : "불일치").Append("</td></tr>");
            if (r.CurrencyTotals.Count == 0) html.Append("<tr><td colspan='6'>계산하지 않음 · 미확인 잔액을 0으로 대체하지 않음</td></tr>");
            html.Append("</table><h3>목표</h3><table><tr><th>목표 / 종류</th><th>상태</th><th>첫 사건 / 회차 / 모델 시각</th><th>현실 경과초</th><th>이유</th></tr>");
            foreach (var g in r.Goals)
                html.Append("<tr><td>").Append(H(g.Id + " / " + g.Kind)).Append("</td><td>").Append(H(g.Status)).Append("</td><td>")
                    .Append(H((g.FirstEventId ?? "미도달/미평가") + " / " + (g.FirstOccurrence.HasValue ? g.FirstOccurrence.ToString() : "해당 없음") + " / " + MN(g.FirstTime) + " " + p.TimeUnit))
                    .Append("</td><td>").Append(MN(g.RealElapsedSeconds)).Append("</td><td>").Append(H(g.Reason)).Append("</td></tr>");
            html.Append("</table><p>보유: ").Append(H(string.Join("; ", r.OwnedQuantities.Select(x => x.Id + " × " + x.Count)))).Append("<br>해금: ").Append(H(string.Join("; ", r.Unlocked))).Append("</p>");
            html.Append("<h3>처리 범위와 종료 이유</h3><p>시도 ").Append(n.Attempted).Append(" / 확정 ").Append(n.Committed).Append(" / 거절 ").Append(n.Rejected)
                .Append(" / 중복 ").Append(n.Duplicate).Append(" / 충돌 ").Append(n.Conflicts).Append(" / 오류 ").Append(n.Errors).Append(" / 기간 내 미처리 ").Append(n.Unprocessed)
                .Append(" / 기간 밖 ").Append(n.OutOfPeriod).Append("</p><p>").Append(H(r.EndReason)).Append("</p>");
            html.Append("<p>취소 요청 UTC / 모델 시각 / 당시 시도 수: ").Append(H((r.CancelRequestedUtc ?? "없음") + " / " + MN(r.CancelRequestedAtModelTime) + " / " + r.CancelRequestedAfterAttempts))
                .Append("<br>마지막 확정 경계: ").Append(H(MN(r.LastCommittedTime) + " / 처리 #" + r.LastCommittedProcessingIndex)).Append("</p>");
            html.Append("<table><tr><th>문제 코드</th><th>필드</th><th>이유</th></tr>");
            foreach (var issue in ready.Issues.Concat(r.Problems)) ModelHtmlRow(html, issue.Code, issue.Field, issue.Message);
            html.Append("</table><details><summary>선택 범위 필수 입력 / 사용하지 않는 미정값</summary><p>").Append(H(string.Join("; ", ready.RequiredInputIds))).Append("</p><ul>");
            foreach (var excluded in ready.ExcludedInputs) html.Append("<li>").Append(H(excluded.InputId + ": " + excluded.Reason)).Append("</li>");
            html.Append("</ul></details><h3>입력·모델 계약</h3><p>").Append(H(m.ModelContract)).Append("</p><p>").Append(H(m.EvidenceScope)).Append("</p>");
            html.Append("<p>스냅샷 ").Append(H(r.SnapshotId)).Append(" / 지문 ").Append(H(r.SnapshotFingerprint)).Append("<br>모델 ").Append(H(p.ModelId + " / 버전 " + p.ModelVersion + " / 시나리오 " + p.ScenarioId))
                .Append("<br>저장 모델 개정 ").Append(H(p.Revision + " / " + (p.RevisionId ?? "미저장") + " / 부모 " + p.ParentRevisionId))
                .Append("<br>실행 입력 SHA256 ").Append(H(r.InputHash)).Append("<br>시간 ").Append(H(MN(p.StartTime) + " → " + MN(p.EndTime) + " " + p.TimeUnit + " / " + p.Boundaries))
                .Append("<br>시드 ").Append(H(r.SeedUsage)).Append("</p><ul>");
            foreach (string a in p.Assumptions) html.Append("<li>").Append(H(a)).Append("</li>");
            html.Append("</ul><details><summary>원장 전체 · economy-ledger.csv에서도 확인</summary><table><tr><th>처리 # / 시각 / 선언 순서</th><th>사건 / 회차 / 전달</th><th>종류 / 재화</th><th>증감 / 이전 / 이후</th><th>결과 / 이유</th><th>변화 / 근거</th></tr>");
            foreach (var e in r.Ledger)
                ModelHtmlRow(html, e.ProcessingIndex + " / " + MN(e.Time) + " " + e.TimeUnit + " / " + e.Order,
                    e.EventId + " / " + e.Occurrence + " / " + e.DeliveryId, e.Kind + " / " + e.CurrencyId,
                    MN(e.Delta) + " / " + MN(e.Before) + " / " + MN(e.After), e.Outcome + " / " + e.Reason,
                    "보유 " + string.Join("; ", e.OwnedChanges) + " / 해금 " + string.Join("; ", e.UnlockChanges) + " / " + string.Join("; ", e.References));
            html.Append("</table></details><details><summary>선택 원천의 이번 비교 증거</summary><table><tr><th>경로 / 읽은 시각</th><th>현재 SHA256 / 재확인 SHA256</th><th>상태 / 오류</th></tr>");
            foreach (var source in r.CurrentSources) ModelHtmlRow(html, source.Path + " / " + source.ReadUtc,
                source.Sha256 + " / " + source.AfterSha256, source.Status + " / " + source.Error);
            html.Append("</table></details><details><summary>고정 모델·스냅샷 원문 및 출처</summary><pre>").Append(H(QAEconomyStore.ToJson(p))).Append("</pre><pre>")
                .Append(H(QAEconomyStore.ToJson(r.Snapshot))).Append("</pre></details><p>증거: ").Append(H(string.Join("; ", m.EvidencePaths))).Append("</p><p>산출물: report.json / report.html / economy-model.csv / economy-ledger.csv / issues.csv(게임 형식 유지, 데이터 0행)</p>");
            WriteModelCsv(report);
        }

        private static void WriteModelCsv(QARunReport report)
        {
            var m = report.EconomyModel; var r = m.Result; var p = r.Plan;
            var prefix = new[] { r.RunId, r.SnapshotId, r.SnapshotFingerprint, r.InputHash, p.ScenarioId, p.ScenarioRevisionId,
                p.ModelId, p.ModelVersion, p.Revision.HasValue ? p.Revision.ToString() : "", p.RevisionId, p.Purpose, string.Join("; ", p.Assumptions), p.TimeUnit, MN(p.StartTime), MN(p.EndTime),
                p.Boundaries, "declared time then declared order", r.Status, r.Readiness.Status, m.ToolTestStatus, "NOT_VERIFIED", "NOT_EVALUATED", string.Join("; ", m.EvidencePaths) };
            const string header = "run_id,snapshot_id,source_fingerprint,input_hash,scenario_id,scenario_revision,model_id,model_version,model_revision,model_revision_id,purpose,assumptions,time_unit,start_time,end_time,boundaries,processing_order,model_status,readiness,tool_test_status,game_comparison,economic_assessment,evidence_paths";
            var csv = new StringBuilder(header + ",record_type,item_id,field,value,reason\r\n");
            Action<string, string, string, string, string> row = (type, id, field, value, reason) => csv.AppendLine(string.Join(",", prefix.Concat(new[] { type, id, field, value, reason }).Select(Csv)));
            row("summary", p.ModelId, "model_attempts/started/completed", m.ModelAttempts + "/" + r.Counts.ModelStarted + "/" + r.Counts.ModelCompleted, r.EndReason);
            row("summary", p.ModelId, "event_attempted/committed/rejected/duplicate/conflict/error/unprocessed/outside", r.Counts.Attempted + "/" + r.Counts.Committed + "/" + r.Counts.Rejected + "/" + r.Counts.Duplicate + "/" + r.Counts.Conflicts + "/" + r.Counts.Errors + "/" + r.Counts.Unprocessed + "/" + r.Counts.OutOfPeriod, "모델 실행 1회와 내부 사건 수는 다른 단위");
            row("approval", p.ScenarioId, "original_draft_status/readiness", p.OriginalDraftStatus + "/" + p.OriginalDraftReadiness, "검증용 준비 판정은 출시 승인 아님");
            if (p.Experiment != null)
            {
                var context = JObject.FromObject(p.Experiment);
                foreach (var node in context.DescendantsAndSelf().Where(x => x is JValue || x is JContainer c && !c.HasValues))
                    csv.AppendLine(string.Join(",", prefix.Concat(new[] { "experiment", p.ModelId, node.Path, node.ToString(Formatting.None), "고정 실험 입력; 출시 승인 없음" }).Select(CsvFull)));
            }
            foreach (var c in r.CurrencyTotals)
            {
                row("currency", c.CurrencyId, "start", MN(c.Start), ""); row("currency", c.CurrencyId, "income", MN(c.Income), "확정 사건만");
                row("currency", c.CurrencyId, "expense", MN(c.Expense), "확정 사건만"); row("currency", c.CurrencyId, "end", MN(c.End), "reconciled=" + c.Reconciled);
            }
            foreach (var g in r.Goals) row("goal", g.Id, g.Kind, g.Status, g.Reason + "; first=" + g.FirstEventId + "/" + g.FirstOccurrence + "/" + MN(g.FirstTime) + "; real_seconds=" + MN(g.RealElapsedSeconds));
            foreach (var i in r.Readiness.Issues.Concat(r.Problems)) row("problem", i.Code, i.Field, "", i.Message);
            foreach (var i in r.Readiness.ExcludedInputs) row("excluded", i.InputId, "unused_input", "", i.Reason);
            foreach (var s in r.Snapshot.Sources ?? new List<QAEconomySource>()) if (s != null) row("source", s.Path, "sha256", s.Sha256, s.Status + "; read_utc=" + s.ReadUtc);
            foreach (var s in r.CurrentSources) if (s != null) row("current_source", s.Path, "sha256/after_sha256", s.Sha256 + "/" + s.AfterSha256, s.Status + "; read_utc=" + s.ReadUtc + "; " + s.Error);
            if (p.Purpose == "SOURCE_REVIEW" && p.SourceReview != null)
            {
                var c = p.SourceReview;
                row("source_review", c.CandidateId, "notice", c.Notice, "실제 플레이 대조 전");
                row("source_review", c.CandidateId, "planning_approval", c.PlanningApproval, "검토 준비 판정과 별도; 기존 초안 승인 변경 없음");
                row("source_review_metric", c.CandidateId, "new_gold", SourceNumber(c.NewGold), "정상 신규 저장의 선택 범위 값");
                row("source_review_metric", c.CandidateId, "tutorial_granted", SourceNumber(c.TutorialGranted), "튜토리얼 이력; 분석 시작 후 수입에 합산하지 않음");
                row("source_review_metric", c.CandidateId, "tutorial_spent", SourceNumber(c.TutorialSpent), "튜토리얼 이력; 분석 시작 후 지출에 합산하지 않음");
                row("source_review_metric", c.CandidateId, "tutorial_net", SourceNumber(c.TutorialNet), "튜토리얼 순증감");
                row("source_review_metric", c.CandidateId, "analysis_start_gold", SourceNumber(c.StartGold), "분석 시작 잔액");
                row("source_review_metric", c.CandidateId, "expected_settlement_gold", SourceNumber(c.ExpectedSettlementGold), "선택 정산 1건 예정액; 자동 수입 아님");
                row("source_review_metric", c.CandidateId, "confirmed_settlement_gold", SourceNumber(c.ConfirmedSettlementGold), "선택 정산 1건의 확정 조건 충족 시 지급액");
                row("source_review_metric", c.TargetProductId, "purchase_cost", SourceNumber(c.PurchaseCost), "선택 대표 상품 비용");
                row("source_review_metric", c.TargetProductId, "initial_deficit", SourceNumber(c.InitialDeficit), "시작 상태 기준 부족액");
                row("source_review_metric", c.TargetProductId, "already_owned", SourceFlag(c.AlreadyOwned), "처음부터 보유했는지 구분");
                row("source_review_metric", c.TargetProductId, "initially_affordable", SourceFlag(c.InitiallyAffordable), "추가 지급 없이 시작 상태 구매 가능한지 구분");
                row("source_review_metric", c.TargetProductId, "additional_confirmed_payments_required", c.AdditionalConfirmedPaymentsRequired.HasValue ? c.AdditionalConfirmedPaymentsRequired.Value.ToString(CultureInfo.InvariantCulture) : "미산출", "같은 고정 조건의 추가 확정 지급 건수; 영업회/현실시간 아님");
                row("source_review_metric", c.CandidateId, "actual_confirmed_payment_count", SourcePaymentCount(r).ToString(CultureInfo.InvariantCulture), "COMMITTED Income / 01source-payment 접두사만 계수; 중복·거절 제외");
                row("source_review", c.CandidateId, "analysis_policy", c.Policy, "출시 기획 승인/대표 유저 사실 아님");
                foreach (string a in c.Assumptions ?? new List<string>()) row("source_review_assumption", c.CandidateId, "analysis_condition", a, "명시 선택 조건");
                foreach (string e in c.Exclusions ?? new List<string>()) row("source_review_excluded", c.CandidateId, "excluded_effect", e, "사용하지 않는 값은 0으로 채우지 않음");
                foreach (var problem in c.Issues ?? new List<QAEconomyModelProblem>()) if (problem != null) row("source_review_issue", problem.Code, problem.Field, "", problem.Message);
                foreach (var source in c.Sources ?? new List<QAEconomySource>()) if (source != null)
                    row("source_review_source", source.Path, "sha256/after_sha256", source.Sha256 + "/" + source.AfterSha256, source.Status + "; read_utc=" + source.ReadUtc + "; " + source.Error);
                foreach (var fact in c.Facts ?? new List<QAEconomySourceFact>()) if (fact != null)
                {
                    row("source_review_fact", fact.Id, fact.Classification + "/" + fact.Status, fact.Number.HasValue ? SourceNumber(fact.Number) : fact.Text ?? "미산출",
                        "unit=" + fact.Unit + "; condition=" + fact.Condition);
                    foreach (var origin in fact.Evidence ?? new List<QAEconomyProvenance>()) if (origin != null)
                        row("source_review_fact_evidence", fact.Id, origin.EvidenceKind, origin.SourceSha256,
                            origin.SourcePath + " # " + origin.Location + " / " + origin.Member + " / " + origin.ExtractedUtc);
                }
                // Full typed evidence is preserved in JSON; CSV also carries an explicit context record.
                row("source_review_contract", c.CandidateId, "context_json", QAEconomyStore.ToJson(c), "공통 문자열 길이 제한 적용 가능; 전체는 report.json의 Plan.SourceReview");
            }
            if (p.Purpose == "EARLY_FLOW" && p.EarlyFlow != null)
            {
                foreach (var pair in QAEconomyEarlyFlow.Summary(p, r)) row("early_flow_summary", p.ModelId, pair.Key, pair.Value, "선택 정책의 소수 상품; 실제 대조 전");
                foreach (var t in p.EarlyFlow.Projection?.PaymentTransitions ?? new List<QAEconomyEarlyPaymentTransition>()) row("early_payment_projection", t.CollectionId, t.Route + "/" + t.Action + "/" + t.Outcome,
                    MN(t.GoldDelta), "PLAN_ONLY; planned_confirmed_total=" + MN(t.TotalConfirmedGold) + "; tip_pool=" + t.TipPool + "; " + t.Reason);
                foreach (var t in p.EarlyFlow.Projection?.Purchases ?? new List<QAEconomyEarlyPurchaseResult>()) row("early_purchase_projection", t.Id, t.Outcome, MN(t.AfterGold),
                    "PLAN_ONLY; score=" + MN(t.BeforeScore) + "->" + MN(t.AfterScore) + "; quantity=" + t.BeforeQuantity + "->" + t.AfterQuantity + "; " + string.Join("; ", t.Reasons));
                row("early_flow_contract", p.ModelId, "context_json", QAEconomyStore.ToJson(p.EarlyFlow), "전체 계약은 report.json의 Plan.EarlyFlow");
            }
            File.WriteAllText(Path.Combine(report.ReportDirectory, "economy-model.csv"), csv.ToString(), new UTF8Encoding(true));
            var ledger = new StringBuilder(header + ",processing_index,event_id,event_scope,occurrence,delivery_id,model_time,declared_order,kind,currency_id,amount_input_id,requested_amount,delta,before,after,outcome,reason,owned_changes,unlock_changes,references\r\n");
            foreach (var e in r.Ledger)
            {
                var cells = prefix.Select(Csv).ToList();
                cells.AddRange(new[] { e.ProcessingIndex.ToString(CultureInfo.InvariantCulture), e.EventId, e.Scope, e.Occurrence.ToString(CultureInfo.InvariantCulture), e.DeliveryId, MN(e.Time), e.Order.ToString(CultureInfo.InvariantCulture), e.Kind, e.CurrencyId, e.AmountInputId }.Select(Csv));
                cells.AddRange(new[] { e.RequestedAmount, e.Delta, e.Before, e.After }.Select(ModelMoneyCsv));
                cells.AddRange(new[] { e.Outcome, e.Reason, string.Join("; ", e.OwnedChanges), string.Join("; ", e.UnlockChanges), string.Join("; ", e.References) }.Select(Csv));
                ledger.AppendLine(string.Join(",", cells));
            }
            File.WriteAllText(Path.Combine(report.ReportDirectory, "economy-ledger.csv"), ledger.ToString(), new UTF8Encoding(true));
            if(p.CoreGrowth != null) File.WriteAllText(Path.Combine(report.ReportDirectory, "economy-growth.csv"), QAEconomyCoreGrowthReport.Csv(r), new UTF8Encoding(true));
            if (p.Policies != null || r.Policy != null)
                File.WriteAllText(Path.Combine(report.ReportDirectory, "economy-policy.csv"), QAEconomyPolicyReport.Csv(r), new UTF8Encoding(true));
        }
        private static string ModelMoneyCsv(decimal? value) => "\"" + (value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "") + "\"";
        private static int SourcePaymentCount(QAEconomyModelResult r) => r.Ledger.Count(x => x.Kind == "Income" && x.Outcome == "COMMITTED" && (x.EventId ?? "").StartsWith("01source-payment", StringComparison.Ordinal));
        private static string SourceNumber(decimal? value) => value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "미산출";
        private static string SourceFlag(bool? value) => value.HasValue ? (value.Value ? "예" : "아니오") : "미확정";
        private static void WriteSourceReviewSection(QAEconomyModelResult result, StringBuilder html)
        {
            var c = result.Plan.SourceReview;
            html.Append("<h3>현행 소스와 고정 분석 조건에 따른 검토 결과, 실제 플레이 대조 전</h3>");
            if (c == null) { html.Append("<p>원천 검토 계약 미수집 · 지표 미산출</p>"); return; }
            html.Append("<p>검토 후보 ").Append(H(c.CandidateId)).Append(" · 기획 승인 ").Append(H(c.PlanningApproval)).Append(" · 검토 준비 판정은 출시 승인이나 경제 적정성 PASS가 아닙니다.</p>");
            html.Append("<table><tr><th>핵심 지표</th><th>확인·계산 범위</th></tr>");
            ModelHtmlRow(html, "신규 저장 Gold", SourceNumber(c.NewGold));
            ModelHtmlRow(html, "튜토리얼 지급 / 소비 / 순증감", SourceNumber(c.TutorialGranted) + " / " + SourceNumber(c.TutorialSpent) + " / " + SourceNumber(c.TutorialNet));
            ModelHtmlRow(html, "분석 시작 Gold", SourceNumber(c.StartGold));
            ModelHtmlRow(html, "선택 정산 1건 예정액 / 확정 조건 충족 시 지급액", SourceNumber(c.ExpectedSettlementGold) + " / " + SourceNumber(c.ConfirmedSettlementGold));
            ModelHtmlRow(html, "대표 목표 상품 / 비용 / 시작 부족액", c.TargetProductId + " / " + SourceNumber(c.PurchaseCost) + " / " + SourceNumber(c.InitialDeficit));
            ModelHtmlRow(html, "시작부터 보유 / 시작부터 구매 가능", SourceFlag(c.AlreadyOwned) + " / " + SourceFlag(c.InitiallyAffordable));
            ModelHtmlRow(html, "추가 확정 지급 필요 건수", c.AdditionalConfirmedPaymentsRequired.HasValue ? c.AdditionalConfirmedPaymentsRequired.Value.ToString(CultureInfo.InvariantCulture) + "건" : "미산출");
            ModelHtmlRow(html, "이번 모델에 실제 반영한 확정 지급", SourcePaymentCount(result).ToString(CultureInfo.InvariantCulture) + "건 / 상한 " + c.ConfirmedPaymentLimit + "건. 영업회·현실초·일수와 다름");
            html.Append("</table><p>튜토리얼 이력은 분석 시작 잔액에 반영된 상태 생성 근거입니다. 아래 분석 시작 후 원장 수입·지출에 다시 합산하지 않습니다. 입력 차단·미확정 지표는 미산출로 남기며, 미처리 기간이 영원한 미도달을 뜻하지 않습니다.</p>");
            html.Append("<p>선택 정책: ").Append(H(c.Policy)).Append("</p><details><summary>원천 사실·파생값·선택 조건·튜토리얼 이력·제외 효과·미확정 상세</summary>");
            html.Append("<table><tr><th>원천 / 읽은 시각</th><th>SHA256 / 재확인</th><th>상태</th></tr>");
            foreach (var source in c.Sources ?? new List<QAEconomySource>()) if (source != null)
                ModelHtmlRow(html, source.Path + " / " + source.ReadUtc, source.Sha256 + " / " + source.AfterSha256, source.Status + " / " + source.Error);
            html.Append("</table><h4>원천 확인값·파생값·분석 조건의 구분</h4><table><tr><th>ID / 분류 / 상태</th><th>값 / 단위</th><th>조건 / 의미</th><th>원천 위치·지문</th></tr>");
            foreach (var fact in c.Facts ?? new List<QAEconomySourceFact>()) if (fact != null)
                ModelHtmlRow(html, fact.Id + " / " + fact.Classification + " / " + fact.Status,
                    (fact.Number.HasValue ? SourceNumber(fact.Number) : fact.Text ?? "미산출") + " / " + fact.Unit, fact.Condition,
                    string.Join("; ", (fact.Evidence ?? new List<QAEconomyProvenance>()).Where(x => x != null).Select(x => x.SourcePath + " # " + x.Location + " / " + x.Member + " / SHA256 " + x.SourceSha256)));
            html.Append("</table><h4>명시 분석 조건</h4><ul>");
            foreach (string a in c.Assumptions ?? new List<string>()) html.Append("<li>").Append(H(a)).Append("</li>");
            html.Append("</ul><h4>제외 효과</h4><ul>");
            foreach (string e in c.Exclusions ?? new List<string>()) html.Append("<li>").Append(H(e)).Append("</li>");
            html.Append("</ul><h4>미확정·상충·차단 필드</h4><table><tr><th>코드</th><th>필드</th><th>영향·이유</th></tr>");
            foreach (var issue in c.Issues ?? new List<QAEconomyModelProblem>()) if (issue != null) ModelHtmlRow(html, issue.Code, issue.Field, issue.Message);
            html.Append("</table><pre>").Append(H(QAEconomyStore.ToJson(c))).Append("</pre><p>전체 계약·이력은 report.json의 EconomyModel.Result.Plan.SourceReview에 보존됩니다.</p></details>");
        }
        private static string MN(decimal? value) => value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "미확인/해당 없음";
        private static void ModelHtmlRow(StringBuilder html, params string[] cells)
        { html.Append("<tr>"); foreach (string cell in cells) html.Append("<td>").Append(H(cell)).Append("</td>"); html.Append("</tr>"); }

        private static string H(string text) => WebUtility.HtmlEncode(Sanitize(text));
        private static string C(int? value) => H(QARunPresentation.Count(value));
        private static void SanitizeJson(JToken token, bool preserveLongText = false)
        {
            if (token is JValue value && value.Type == JTokenType.String)
                value.Value = preserveLongText ? SanitizeFull((string)value.Value) : Sanitize((string)value.Value);
            else
                foreach (JToken child in token.Children()) SanitizeJson(child, preserveLongText);
        }
        private static string Csv(string value)
        {
            value = Sanitize(value);
            if (value.Length > 0 && "=+-@\t\r".IndexOf(value[0]) >= 0) value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        public static string CsvFull(string value)
        {
            value = SanitizeFull(value);
            decimal numeric;
            bool number = decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out numeric);
            if (!number && value.Length > 0 && "=+-@\t\r".IndexOf(value[0]) >= 0) value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }

    public static class QAIssueCollector
    {
        public static QAIssue Add(QARunReport report, QAIterationContext context)
        {
            string identity = QAReportWriter.Sanitize(context.ScenarioId) + "|" + context.Status + "|" + QAReportWriter.Sanitize(context.Severity)
                + "|" + QAReportWriter.Sanitize(context.Summary) + "|" + QAReportWriter.Sanitize(context.Components) + "|" + FirstRelevantFrame(context.StackTrace);
            string fingerprint;
            using (var sha = SHA256.Create()) fingerprint = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-", "").Substring(0, 16);
            var found = report.Issues.Find(i => i.Fingerprint == fingerprint);
            if (found != null) { found.Occurrences++; return found; }
            if (report.Issues.Count >= report.Settings.MaxIssues) return null;
            var issue = new QAIssue
            {
                Id = "QA-" + (report.Issues.Count + 1).ToString("D4"), Fingerprint = fingerprint,
                ScenarioId = QAReportWriter.Sanitize(context.ScenarioId), Status = context.Status.ToString(), Severity = QAReportWriter.Sanitize(context.Severity),
                Summary = QAReportWriter.Sanitize(context.Summary), Occurrences = 1,
                BaseSeed = context.BaseSeed, FirstSeed = context.Seed, FirstIteration = context.Iteration,
                Expected = QAReportWriter.Sanitize(context.Expected), Actual = QAReportWriter.Sanitize(context.Actual),
                StackTrace = QAReportWriter.Sanitize(context.StackTrace), Components = QAReportWriter.Sanitize(context.Components),
                Actions = QAReportWriter.CleanActions(context.Actions), Environment = report.Settings.Environment.ToString(), Mode = report.Settings.Mode.ToString(),
                Replayable = !report.IsSelfTest && report.Settings.Environment == QAEnvironment.Isolated && context.Iteration > 0,
                ReplayReason = report.IsSelfTest ? "QA 엔진의 주입 Fixture는 게임 어댑터로 재현하지 않습니다. 자기검증을 다시 실행하세요."
                    : report.Settings.Environment != QAEnvironment.Isolated ? "실제 PlayerLoop·물리·사용자 입력은 시드만으로 재현할 수 없습니다."
                    : "동일 입력 재실행 가능; 원인과 동일 결과는 미확정이며 누적 메모리 상태는 재구성하지 않습니다.",
                ReplaySettings = new QARunSettings
                {
                    Environment = report.Settings.Environment, Mode = report.Settings.Mode,
                    BaseSeed = context.BaseSeed, ReplayIteration = context.Iteration,
                    MaxSeconds = report.Settings.MaxSeconds, StopOnIssue = report.Settings.StopOnIssue,
                    MaxIssues = report.Settings.MaxIssues, MaxMemoryGrowthMB = report.Settings.MaxMemoryGrowthMB,
                    MaxStepMilliseconds = report.Settings.MaxStepMilliseconds,
                    Selections = new List<QASelection> { new QASelection { ScenarioId = QAReportWriter.Sanitize(context.ScenarioId), Iterations = 1 } }
                },
                EvidencePath = "iterations.jsonl"
            };
            report.Issues.Add(issue);
            return issue;
        }

        private static string FirstRelevantFrame(string stackTrace)
        {
            if (string.IsNullOrWhiteSpace(stackTrace)) return "";
            foreach (string raw in stackTrace.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string frame = raw.Trim();
                string method = frame.StartsWith("at ", StringComparison.Ordinal) ? frame.Substring(3) : frame;
                if (method.StartsWith("System.", StringComparison.Ordinal) || method.StartsWith("NUnit.", StringComparison.Ordinal)
                    || method.StartsWith("UnityEngine.TestTools.", StringComparison.Ordinal) || method.StartsWith("---", StringComparison.Ordinal)) continue;
                frame = Regex.Replace(frame, @"\s*\[0x[0-9a-fA-F]+\]", "");
                frame = Regex.Replace(frame, @"\s+", " ").Replace('\\', '/');
                // Keep method and source line, which distinguish two exception sites in
                // the same scenario, while dropping a machine-specific project prefix.
                int assetStart = frame.IndexOf("/Assets/", StringComparison.Ordinal);
                int sourceStart = frame.LastIndexOf(" in ", StringComparison.Ordinal);
                if (assetStart >= 0 && sourceStart >= 0 && assetStart > sourceStart)
                    frame = frame.Substring(0, sourceStart + 4) + frame.Substring(assetStart + 1);
                return QAReportWriter.Sanitize(frame);
            }
            return "";
        }
    }
}
#endif
