#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAScenarioSummary
    {
        public string Id, Name, GroupName, RawStatus, Verdict, Unit, Detail, Support;
        public int? Requested, Started, Completed, Interrupted, BlockedBeforeStart;
        public int? Pass, Fail, Suspected, Blocked, Inconclusive, NotRun, PurchaseRequests, AcquisitionCount;
    }

    [Serializable] public sealed class QARunSummary
    {
        public string RunId, RawState, Phase, PhaseLabel, Verdict, VerdictLabel, Reason;
        public string Environment, Mode, StartedUtc, FinishedUtc, TimeZoneId, ReportDirectory;
        public string WorkspaceResult, CoverageLimit, StartStateSummary, SourceIdentitySummary;
        public bool IsLegacy, IsRunning;
        public bool? IsSelfTest;
        public int? FormatVersion, SelectedFeatures, Requested, Started, Completed, Interrupted, BlockedBeforeStart;
        public int? Pass, Fail, Suspected, Blocked, Inconclusive, NotRun, BaseSeed, NUnitCases;
        public int? Closed => Completed;
        public QARunConnection Connection;
        public List<string> Limitations = new List<string>();
        public List<QAScenarioSummary> Scenarios = new List<QAScenarioSummary>();
    }

    // This is the single interpretation of both current reports and legacy JSON.
    // Never deserialize legacy data into default-valued enums/counters first.
    public static class QARunPresentation
    {
        public const int CurrentFormatVersion = 2;
        public static string Count(int? value) => value.HasValue ? value.Value.ToString("N0", CultureInfo.InvariantCulture) : "정보 없음";
        public static string Text(string value) => string.IsNullOrEmpty(value) ? "정보 없음" : value;

        public static QARunSummary Build(QARunReport report, bool isRunning = false)
        {
            if (report == null) return Parse(null, isRunning);
            // Presentation is derived, never an input to the next derivation.
            return Parse(JObject.FromObject(report), isRunning);
        }

        public static QARunSummary Parse(JObject raw, bool isRunning = false)
        {
            var s = new QARunSummary();
            s.Connection = QAConnectionReportAdapter.Read(raw);
            if (raw == null)
            {
                s.IsLegacy = true; s.PhaseLabel = "정보 없음";
                SetVerdict(s, "INCONCLUSIVE", "실행 기록이 없어 전체 판정을 내릴 수 없습니다.");
                return s;
            }
            s.FormatVersion = Number(raw["FormatVersion"]);
            s.IsLegacy = !s.FormatVersion.HasValue || s.FormatVersion < CurrentFormatVersion;
            s.RunId = String(raw["RunId"]); s.RawState = String(raw["State"]);
            s.IsSelfTest = raw["IsSelfTest"]?.Type == JTokenType.Boolean ? (bool?)raw["IsSelfTest"] : null;
            s.Phase = String(raw["Phase"]);
            s.StartedUtc = String(raw["StartedUtc"]); s.FinishedUtc = String(raw["FinishedUtc"]);
            s.TimeZoneId = String(raw["TimeZoneId"]); s.ReportDirectory = String(raw["ReportDirectory"]);
            s.WorkspaceResult = String(raw["WorkspaceResult"]); s.CoverageLimit = String(raw["CoverageLimit"]);
            var settings = raw["FixedPlan"] as JObject ?? raw["Settings"] as JObject;
            s.Environment = EnvironmentName(settings?["Environment"]); s.Mode = ModeName(settings?["Mode"]);
            s.BaseSeed = SignedNumber(settings?["BaseSeed"]);
            var selections = settings?["Selections"] as JArray;
            if (selections != null)
                s.SelectedFeatures = selections.OfType<JObject>().Select(x => String(x["ScenarioId"]))
                    .Where(x => !string.IsNullOrEmpty(x)).Distinct(StringComparer.Ordinal).Count();
            var rows = raw["Results"] as JArray;
            if (rows != null)
            {
                foreach (var token in rows)
                {
                    var row = token as JObject;
                    if (row == null) { AddLimit(s, "Results에 객체가 아닌 항목이 있어 일부 결과를 해석할 수 없습니다."); continue; }
                    var scenario = Scenario(row);
                    s.Scenarios.Add(scenario);
                    string rawStatus = String(row["Status"]);
                    if (!string.IsNullOrEmpty(rawStatus) && !KnownResult(rawStatus))
                        AddLimit(s, "집계 불일치: 알 수 없는 항목 상태 보존: " + String(row["ScenarioId"]) + " = " + rawStatus);
                    if (scenario.Requested > 0 && (rawStatus == "INCONCLUSIVE" && scenario.Inconclusive == 0
                        || rawStatus == "FAIL" && scenario.Fail == 0 || rawStatus == "BLOCKED" && scenario.Blocked == 0
                        || rawStatus == "SUSPECTED" && scenario.Suspected == 0))
                        AddLimit(s, "집계 불일치: 항목 원본 상태와 해당 결과 수가 다릅니다: " + scenario.Id);
                }
            }
            s.Requested = Aggregate(raw, "Planned", rows, "Requested", s);
            s.Completed = Aggregate(raw, "Completed", rows, "Completed", s);
            s.Pass = Aggregate(raw, "Pass", rows, "Pass", s);
            s.Fail = Aggregate(raw, "Fail", rows, "Fail", s);
            s.Suspected = Aggregate(raw, "Suspected", rows, "Suspected", s);
            s.Blocked = Aggregate(raw, "Blocked", rows, "Blocked", s);
            s.Inconclusive = Aggregate(raw, "Inconclusive", rows, "Inconclusive", s);
            s.NotRun = Aggregate(raw, "NotRun", rows, "NotRun", s);
            s.Started = Aggregate(raw, "Started", rows, "Started", s);
            s.BlockedBeforeStart = Aggregate(raw, "BlockedBeforeStart", rows, "BlockedBeforeStart", s);
            s.Interrupted = Aggregate(raw, "Interrupted", rows, "Interrupted", s);
            s.NUnitCases = Number(raw["NUnitCases"]); // Never equate repeats to NUnit leaf cases.
            if (!s.SelectedFeatures.HasValue && rows != null && rows.Count > 0 && s.Scenarios.All(x => x.Requested.HasValue))
                s.SelectedFeatures = s.Scenarios.Count(x => x.Requested > 0);
            if (s.IsLegacy)
                AddLimit(s, "구버전 기록: 수집되지 않은 시작·중도 종료·시작 전 차단·코드 범위·시작 상태는 정보 없음입니다.");
            if (s.FormatVersion > CurrentFormatVersion)
                AddLimit(s, "현재 해석기보다 새로운 기록 버전입니다. 알려진 필드만 표시합니다.");
            if (!(raw["FixedPlan"] is JObject)) AddLimit(s, "독립된 고정 실행 계획 정보 없음. 기존 Settings는 기록 당시 설정으로만 표시합니다.");
            var start = raw["StartState"] as JObject;
            s.StartStateSummary = start == null ? "정보 없음 (시작 계정 상태를 추정하지 않습니다.)"
                : string.Join(" · ", new[] { Text(String(start["CollectionStatus"])), Text(String(start["Source"])), Text(String(start["Reason"])) });
            var source = raw["SourceIdentity"] as JObject;
            s.SourceIdentitySummary = source == null ? "식별 범위 정보 없음; 과거 SourceBaseline만으로 현재 코드와 같다고 판단하지 않습니다."
                : string.Join(" · ", new[] { Text(String(source["Scope"])), Text(String(source["Algorithm"])), Text(String(source["Value"])), Text(String(source["Limit"])) });
            string stopReason = String(raw["StopReason"]);
            if (!string.IsNullOrEmpty(stopReason)) AddLimit(s, stopReason);
            if (!string.IsNullOrEmpty(s.WorkspaceResult) && !s.WorkspaceResult.StartsWith("PASS", StringComparison.OrdinalIgnoreCase))
                AddLimit(s, "Workspace/정리: " + s.WorkspaceResult);
            if (raw["Notes"] is JArray notes)
                foreach (var note in notes) { string text = String(note); if (!string.IsNullOrEmpty(text)) AddLimit(s, text); }
            if (s.Interrupted > 0) AddLimit(s, "종료된 반복 중 " + Count(s.Interrupted) + "회는 중도 종료입니다. 정상 완주와 다릅니다.");
            if (!s.NUnitCases.HasValue) AddLimit(s, "실제 NUnit leaf 검사 사례 수는 수집하지 않았습니다. 반복 횟수와 다른 단위입니다.");
            if (string.IsNullOrEmpty(s.Phase)) s.Phase = InferPhase(s.RawState);
            s.IsRunning = isRunning || IsActivePhase(s.Phase) || IsActivePhase(s.RawState);
            s.PhaseLabel = PhaseLabel(s.Phase);
            if (!string.IsNullOrEmpty(s.Phase) && !IsActivePhase(s.Phase) && s.Phase != "ENDED" && s.Phase != "FINISHED")
                AddLimit(s, "집계 불일치: 알 수 없는 실행 단계 보존: " + s.Phase);
            bool malformed = ValidateCounts(s);
            bool hasFailureIssue = (raw["Issues"] as JArray)?.OfType<JObject>().Any(x => String(x["Status"]) == "FAIL") == true;
            // A confirmed failure stays visible even if cleanup or cancellation is also incomplete.
            if (s.Fail > 0 || hasFailureIssue || s.RawState == "FAIL" || s.RawState == "COMPLETED_WITH_FAILURES")
            {
                SetVerdict(s, "FAIL", "실패 결과가 있습니다. 실행/정리 제한도 함께 확인하세요.");
                if (s.RawState == "INCONCLUSIVE") AddLimit(s, "원본 전체 상태 INCONCLUSIVE를 보존합니다. 실패와 별개로 실행/정리가 불완전합니다.");
            }
            else if (s.IsRunning) SetVerdict(s, "PENDING", "실행 또는 정리가 진행 중이므로 최종 PASS를 내리지 않습니다.");
            else if (s.RawState == "INCONCLUSIVE") SetVerdict(s, "INCONCLUSIVE", "원본 실행 전체 판정이 INCONCLUSIVE입니다. 항목 PASS와 전체 판정은 다릅니다.");
            else if (!KnownState(s.RawState))
                SetVerdict(s, "INCONCLUSIVE", string.IsNullOrEmpty(s.RawState) ? "원본 실행 상태 정보 없음." : "알 수 없는 원본 상태를 보존합니다: " + s.RawState);
            else if (malformed) SetVerdict(s, "INCONCLUSIVE", "기록의 집계가 서로 맞지 않아 전체 판정을 확정할 수 없습니다.");
            else if (s.RawState == "BLOCKED" || s.RawState == "COMPLETED_WITH_BLOCKED") SetVerdict(s, "BLOCKED", "실행이 차단되었습니다. 수행한 반복과 시작 전 차단을 구별하세요.");
            else if (s.RawState == "SUSPECTED" || s.RawState == "COMPLETED_WITH_SUSPECTED" || s.Suspected > 0) SetVerdict(s, "SUSPECTED", "의심 결과가 있으며 실패 원인은 확정되지 않았습니다.");
            else if (s.RawState == "CANCELLED" || s.RawState == "TIMEOUT" || s.RawState == "RELOAD")
                SetVerdict(s, "INCONCLUSIVE", "실행이 중단되어 요청한 전체 반복의 검증 완료를 보장하지 않습니다.");
            else if (s.Requested == 0) SetVerdict(s, "NOT_RUN", "요청 반복이 0회입니다. 실행하지 않은 기록은 PASS가 아닙니다.");
            else if (s.Blocked > 0) SetVerdict(s, "BLOCKED", "차단된 반복이 있습니다.");
            else if (s.Inconclusive > 0 || s.Interrupted > 0 || WorkspaceIncomplete(s.WorkspaceResult))
                SetVerdict(s, "INCONCLUSIVE", "반복 결과 또는 Workspace/정리 확인이 불완전합니다.");
            else if (s.Requested.HasValue && s.Completed < s.Requested || s.NotRun > 0)
                SetVerdict(s, "INCONCLUSIVE", "요청한 반복을 모두 종료하지 못했습니다.");
            else if ((s.RawState == "COMPLETED" || s.RawState == "PASS") && s.Requested > 0
                && s.Completed == s.Requested && s.Pass == s.Requested && s.Fail == 0
                && s.Suspected == 0 && s.Blocked == 0 && s.Inconclusive == 0 && s.NotRun == 0)
                SetVerdict(s, "PASS", "양수인 요청 반복 전체가 기록된 검사 범위에서 PASS입니다.");
            else SetVerdict(s, "INCONCLUSIVE", "PASS에 필요한 실행 상태 또는 결과 집계 정보가 충분하지 않습니다.");
            ApplySaveContentVerdict(raw, s);
            ApplyExperimentPresentation(raw, s);
            ApplyUiPresentation(raw, s);
            return s;
        }

        private static void ApplyUiPresentation(JObject raw, QARunSummary summary)
        {
            var ui = raw["UiExecution"] as JObject;
            if (ui == null) return;
            AddLimit(summary, "게임 UI 상태 관찰과 시각 검수는 별도입니다. 시각 확인: " + QAConnectionReportAdapter.Value(ui["ScreenVerification"]));
            AddLimit(summary, "UI 회수·메모리 프로필·단계 수는 기존 기능 카탈로그/반복 수에 자동 합산하지 않습니다.");
            if (summary.Verdict == "FAIL") return;
            if (String(ui["Checks"]) == "FAIL" || String(ui["Cleanup"]) == "FAIL" || String(ui["Execution"]) == "FAIL")
                SetVerdict(summary, "FAIL", "UI 상태 검사·실행 또는 소유 정리 실패가 있습니다. 게임 결함의 근본 원인 확정과는 별개입니다.");
            else if (summary.IsRunning) SetVerdict(summary, "PENDING", "UI 관찰 또는 소유 정리가 진행 중입니다.");
            else if (summary.RawState == "BLOCKED" || String(ui["Readiness"]) == "BLOCKED")
                SetVerdict(summary, "BLOCKED", "선택 UI의 입력·환경·소유 준비 조건을 충족하지 못했습니다. 실제 진입 수를 별도로 확인하세요.");
            else
            {
                var missing = new[] { "Execution", "Checks", "Cleanup", "Workspace" }.Where(k => String(ui[k]) != "PASS").ToList();
                bool completed = (summary.RawState == "COMPLETED" || summary.RawState == "PASS") && missing.Count == 0;
                SetVerdict(summary, completed ? "PASS" : "INCONCLUSIVE", completed
                    ? "선택 UI의 명시 상태·전환·재진입·소유 정리 범위가 PASS입니다. 시각 품질·실제 포인터·경제 적정성 판정이 아닙니다."
                    : "UI 실행 또는 독립 판정 축이 미완료입니다: " + string.Join(", ", missing) + "; 원본 상태 " + Text(summary.RawState));
            }
        }

        // Model completion and comparison availability are separate from game PASS.
        private static void ApplyExperimentPresentation(JObject raw, QARunSummary summary)
        {
            if (raw["EconomyExecution"] is JObject || summary.Verdict == "FAIL") return;
            if (raw["EconomyComparison"] is JObject comparison)
            {
                string status = String(comparison["Status"]);
                var resultA = (comparison["A"] as JObject)?["Result"] as JObject;
                var resultB = (comparison["B"] as JObject)?["Result"] as JObject;
                bool complete = status == "COMPARABLE" && resultA?["Plan"] is JObject && resultA?["Snapshot"] is JObject
                    && resultB?["Plan"] is JObject && resultB?["Snapshot"] is JObject;
                SetVerdict(summary, complete ? "ANALYSIS" : "INCONCLUSIVE",
                    "저장 결과 비교: " + Text(status) + ". " + Text(String(comparison["Reason"])) + " 경제 적정성·실제 게임 대조 판정이 아닙니다.");
                return;
            }
            var result = (raw["EconomyModel"] as JObject)?["Result"] as JObject;
            var plan = result?["Plan"] as JObject;
            if (raw["EconomyModel"] is JObject && (result == null || plan == null || !(result["Snapshot"] is JObject)))
            {
                SetVerdict(summary, "INCONCLUSIVE", "모델 결과·계획·스냅샷 필수 기록이 누락되어 계산 완료를 확인할 수 없습니다.");
                return;
            }
            if (String(plan?["Purpose"]) != "EXPERIMENT") return;
            string state = String(result["Status"]);
            var counts = result["Counts"] as JObject;
            bool completed = state == "COMPLETED" && Number(counts?["ModelCompleted"]) == 1 && Number(counts?["Errors"]) == 0
                && Number(counts?["Unprocessed"]) == 0;
            SetVerdict(summary, completed ? "ANALYSIS" : state == "INPUT_BLOCKED" ? "BLOCKED" : "INCONCLUSIVE",
                "실험 계산: " + Text(state) + ". 선언한 사건의 처리 결과이며 가격·지급량 적정성이나 실제 게임 PASS를 의미하지 않습니다.");
        }

        private static void ApplySaveContentVerdict(JObject raw, QARunSummary summary)
        {
            var execution = raw["EconomyExecution"] as JObject;
            bool directSkip = summary.Scenarios.Any(x => x.Id == "05G-direct-skip" || x.Id == "05H-center-skip");
            if (execution == null && !directSkip) return;
            string content = String(execution?["SaveContent"]);
            if (execution?["SaveContent"] is JObject contentObject) content = String(contentObject["State"]);
            if (execution == null)
            {
                AddLimit(summary, "저장 내용 주의: 과거 원본 PASS는 보존됩니다. 요청별 확정 행의 저장 내용 판정이 없으므로 현재 요약은 미검증입니다.");
                if (!summary.IsRunning && summary.Verdict != "FAIL")
                    SetVerdict(summary, "INCONCLUSIVE", "과거 실행 완료와 별개로 저장 내용 미검증. 원본 상태·계수는 보존합니다.");
                return;
            }
            AddLimit(summary, "실제 계수 출처: " + Text(String(execution["CounterSource"])) + "; 순수 Runner·Collector 원시 계수와 합산하지 않습니다.");
            AddLimit(summary, "확정 행 재해석은 전체 프로필 재로드·실서버 내구성·장기 경제 검증이 아닙니다.");
            if (content == "FAIL")
                SetVerdict(summary, "FAIL", "QA 저장 내용 불일치가 확인되었습니다. 응답 성공과 별개이며 게임 결함의 원인 확정이 아닙니다.");
            else if (!summary.IsRunning && summary.Verdict != "FAIL")
            {
                string[] required = { "Execution", "SaveResponses", "ReadConversion", "Cleanup", "Workspace" };
                var missing = required.Where(key => String(execution[key]) != "PASS").ToList();
                if (content != "PASS") missing.Insert(0, "SaveContent");
                if (missing.Count > 0)
                    SetVerdict(summary, "INCONCLUSIVE", "실행의 독립 판정 축이 미완료/미검증입니다: " + string.Join(", ", missing));
            }
        }

        private static QAScenarioSummary Scenario(JObject row)
        {
            var r = new QAScenarioSummary { Id = String(row["ScenarioId"]), Name = String(row["Name"]), GroupName = String(row["GroupName"]),
                RawStatus = String(row["Status"]), Unit = String(row["Unit"]), Detail = String(row["Detail"]), Support = String(row["Support"]),
                Requested = Number(row["Requested"]), Started = Number(row["Started"]), Completed = Number(row["Completed"]),
                Interrupted = Number(row["Interrupted"]), BlockedBeforeStart = Number(row["BlockedBeforeStart"]),
                Pass = Number(row["Pass"]), Fail = Number(row["Fail"]), Suspected = Number(row["Suspected"]), Blocked = Number(row["Blocked"]),
                Inconclusive = Number(row["Inconclusive"]), NotRun = Number(row["NotRun"]),
                PurchaseRequests = Number(row["PurchaseRequests"]), AcquisitionCount = Number(row["AcquisitionCount"]) };
            r.Verdict = r.Fail > 0 || r.RawStatus == "FAIL" ? "FAIL" : r.Requested == 0 ? "NOT_RUN"
                : r.RawStatus != null && !KnownResult(r.RawStatus) ? "INCONCLUSIVE"
                : r.Suspected > 0 || r.RawStatus == "SUSPECTED" ? "SUSPECTED" : r.Blocked > 0 || r.RawStatus == "BLOCKED" ? "BLOCKED"
                : r.Inconclusive > 0 || r.Interrupted > 0 || r.RawStatus == "INCONCLUSIVE" ? "INCONCLUSIVE"
                : r.NotRun > 0 || r.Completed < r.Requested ? "NOT_RUN"
                : r.Requested > 0 && r.Completed == r.Requested && r.Pass == r.Requested && r.Fail == 0
                    && r.Suspected == 0 && r.Blocked == 0 && r.Inconclusive == 0 && r.NotRun == 0 ? "PASS" : "INCONCLUSIVE";
            return r;
        }

        private static int? Aggregate(JObject raw, string key, JArray rows, string rowKey, QARunSummary summary)
        {
            int? direct = Number(raw[key]);
            bool directInvalid = raw[key] != null && raw[key].Type != JTokenType.Null && !direct.HasValue;
            bool rowInvalid = rows != null && rows.OfType<JObject>().Any(r => r[rowKey] != null
                && r[rowKey].Type != JTokenType.Null && !Number(r[rowKey]).HasValue);
            if (directInvalid || rowInvalid)
            {
                AddLimit(summary, "집계 불일치: " + key + "에 음수·비정수·범위 초과 값이 있습니다. 누락값이나 0으로 대체하지 않습니다.");
                return null;
            }
            int? sum = Sum(rows, rowKey);
            if (direct.HasValue && sum.HasValue && direct != sum)
                AddLimit(summary, "집계 불일치: " + key + "=" + direct + ", 항목 합=" + sum);
            return direct ?? sum;
        }
        private static int? Sum(JArray rows, string key)
        {
            if (rows == null || rows.Count == 0) return null;
            long sum = 0;
            foreach (var token in rows)
            {
                var row = token as JObject;
                int? number = Number(row?[key]);
                if (!number.HasValue) return null;
                sum += number.Value;
                if (sum > int.MaxValue) return null;
            }
            return (int)sum;
        }
        private static bool ValidateCounts(QARunSummary s)
        {
            bool bad = s.Limitations.Any(x => x.StartsWith("집계 불일치:", StringComparison.Ordinal));
            if (s.Completed > s.Requested || s.Started > s.Requested || s.Completed > s.Started
                || s.BlockedBeforeStart > s.Blocked || s.Interrupted > s.Completed || s.Pass > s.Completed
                || s.Fail > s.Completed || s.Suspected > s.Completed || s.Inconclusive > s.Completed)
                bad = true;
            if (s.Started.HasValue && s.BlockedBeforeStart.HasValue && s.Requested.HasValue
                && (long)s.Started.Value + s.BlockedBeforeStart.Value > s.Requested.Value) bad = true;
            if (s.Pass.HasValue && s.Fail.HasValue && s.Suspected.HasValue && s.Blocked.HasValue
                && s.Inconclusive.HasValue && s.NotRun.HasValue && s.Requested.HasValue)
            {
                long accounted = (long)s.Pass.Value + s.Fail.Value + s.Suspected.Value + s.Blocked.Value + s.Inconclusive.Value + s.NotRun.Value;
                // During an active iteration NotRun still includes that in-flight iteration.
                if (accounted != s.Requested.Value) bad = true;
            }
            if (bad) AddLimit(s, "집계 불일치: 요청·시작·종료·결과 카운터의 관계를 확인해야 합니다.");
            return bad;
        }
        private static bool WorkspaceIncomplete(string value) => !string.IsNullOrEmpty(value)
            && !value.StartsWith("PASS", StringComparison.OrdinalIgnoreCase);
        private static string InferPhase(string state) => IsActivePhase(state) ? state : KnownState(state) ? "ENDED" : null;
        private static bool IsActivePhase(string value) => value == "PREPARING" || value == "RUNNING" || value == "STOP_REQUESTED" || value == "CLEANUP" || value == "FINISHING";
        private static bool KnownState(string value) => new[] { "PREPARING", "RUNNING", "STOP_REQUESTED", "CLEANUP", "FINISHING", "COMPLETED", "COMPLETED_WITH_FAILURES", "COMPLETED_WITH_BLOCKED", "COMPLETED_WITH_SUSPECTED", "PASS", "FAIL", "SUSPECTED", "BLOCKED", "INCONCLUSIVE", "CANCELLED", "TIMEOUT", "RELOAD", "NOT_RUN", "NOT RUN" }.Contains(value);
        private static bool KnownResult(string value) => new[] { "PASS", "FAIL", "SUSPECTED", "BLOCKED", "INCONCLUSIVE", "NOT_RUN", "NOT RUN" }.Contains(value);
        private static string PhaseLabel(string phase)
        {
            switch (phase) { case "PREPARING": return "준비 중"; case "RUNNING": return "실행 중"; case "STOP_REQUESTED": return "중단 요청";
                case "CLEANUP": case "FINISHING": return "정리 중"; case "ENDED": case "FINISHED": return "종료됨"; default: return string.IsNullOrEmpty(phase) ? "정보 없음" : "알 수 없는 단계: " + phase; }
        }
        private static void SetVerdict(QARunSummary s, string verdict, string reason)
        {
            s.Verdict = verdict; s.Reason = reason;
            switch (verdict) { case "PASS": s.VerdictLabel = "PASS · 연결된 범위 통과"; break; case "FAIL": s.VerdictLabel = "FAIL · 실패 있음"; break;
                case "BLOCKED": s.VerdictLabel = "BLOCKED · 차단됨"; break; case "SUSPECTED": s.VerdictLabel = "SUSPECTED · 의심 결과"; break;
                case "NOT_RUN": s.VerdictLabel = "NOT RUN · 미실행"; break; case "PENDING": s.VerdictLabel = "판정 대기"; break;
                case "ANALYSIS": s.VerdictLabel = "분석 완료 · 적정성 미평가"; break;
                default: s.VerdictLabel = "INCONCLUSIVE · 판정 불완전"; break; }
        }
        private static void AddLimit(QARunSummary s, string value) { if (!s.Limitations.Contains(value)) s.Limitations.Add(value); }
        private static string String(JToken value)
        {
            if (value == null || value.Type == JTokenType.Null) return null;
            if (value.Type == JTokenType.String) return (string)value;
            // JObject.Parse normally promotes ISO strings to Date tokens. Their
            // JSON serialization includes quotes, which are not display text.
            // The history reader preserves source strings; callers that already
            // parsed dates receive an invariant round-trip representation here.
            if (value.Type == JTokenType.Date && value is JValue date)
            {
                if (date.Value is DateTimeOffset offset) return offset.ToString("o", CultureInfo.InvariantCulture);
                if (date.Value is DateTime time) return time.ToString("o", CultureInfo.InvariantCulture);
            }
            return value.ToString(Newtonsoft.Json.Formatting.None);
        }
        private static int? Number(JToken token) { int? value = SignedNumber(token); return value >= 0 ? value : null; }
        private static int? SignedNumber(JToken token)
        {
            if (token == null || token.Type != JTokenType.Integer) return null;
            return int.TryParse(token.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : (int?)null;
        }
        private static string EnvironmentName(JToken value)
        {
            string raw = String(value); return raw == "0" || raw == "Isolated" ? "MODE A · 격리 검사" : raw == "1" || raw == "Stage1MemoryPlay" ? "MODE B · Stage1 메모리 관찰" : raw == null ? null : "알 수 없는 환경: " + raw;
        }
        private static string ModeName(JToken value)
        {
            string raw = String(value);
            switch (raw) { case "1": case "Normal": return "Normal"; case "2": case "Boundary": return "Boundary"; case "4": case "Random": return "Random"; case "8": case "Combined": return "Combined"; default: return raw == null ? null : "알 수 없는 모드: " + raw; }
        }
    }
}
#endif
