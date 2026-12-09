#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PandaRestaurant.Editor.QAMachine
{
    /// <summary>Exercises QA presentation contracts only. Never starts a game runner or changes Play state.</summary>
    public static class QAFoundationVerification
    {
        public const string OutputRoot = "Logs/QAMachineDevelopment/Expansion/02_FoundationUI/20261203-161536-efd94df7/self-tests";
        private const string AuditRoot = "Logs/QAMachineDevelopment/Expansion/01_Audit/20261203-153554-4b2ba989";
        private const string CsvHeader = "Issue ID,기능,심각도,발생 횟수,첫 발생 시드,반복 번호,재현 가능 여부,상태,요약,증거 경로";
        public static string LastOutputDirectory { get; private set; }
        public static string LastPreviewPath { get; private set; }
        private static bool running;

        [MenuItem("Tools/Panda Restaurant/QA Machine/도구 자체 검증 (게임 실행 없음)")]
        public static void RunFromMenu()
        {
            try
            {
                JObject result = Run();
                string marker = "[QA-EXP-02-FOUNDATION] " + result["status"] + " cases=" + result["case_count"]
                    + " passed=" + result["passed"] + " failed=" + result["failed"] + " path=" + LastOutputDirectory;
                if ((string)result["status"] == "PASS_TOOL_ONLY") Debug.Log(marker);
                else Debug.LogError(marker);
            }
            catch (Exception error) { Debug.LogError("[QA-EXP-02-FOUNDATION] NOT_COMPLETED " + error); }
        }

        public static JObject Run()
        {
            if (running || EditorApplication.isCompiling || EditorApplication.isUpdating
                || EditorApplication.isPlayingOrWillChangePlaymode || QAMachineController.IsRunning)
                throw new InvalidOperationException("게임 실행·컴파일·다른 QA 실행 중에는 도구 자체 검증을 시작하지 않습니다.");
            running = true;
            try { return Execute(); }
            finally { running = false; }
        }

        private static JObject Execute()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string directory = Path.Combine(root, OutputRoot, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            if (Directory.Exists(directory)) throw new IOException("자체 검증 폴더 충돌");
            Directory.CreateDirectory(directory);
            LastOutputDirectory = directory;
            LastPreviewPath = null;
            string started = DateTime.UtcNow.ToString("O");
            Dictionary<string, string> before = SourceHashes(root);
            JObject editorBefore = EditorWitness();
            QARunReport currentReference = QAMachineController.Report;
            string currentJson = JsonConvert.SerializeObject(currentReference);
            string currentLabel = QAMachineController.CurrentLabel;
            var cases = new JArray();

            Case(cases, "01-complete-pass", "정상 계획 완료", true,
                "요청 4 / 시작 4 / 종료 4 / PASS 4 / 전체 PASS / 종료 단계", c =>
            {
                var report = Report("normal", "COMPLETED", 4, 4, 4, 4);
                c["input"] = JToken.FromObject(report);
                var summary = QARunPresentation.Build(report);
                c["actual"] = JToken.FromObject(summary);
                Require(summary.Verdict == "PASS" && summary.Requested == 4 && summary.Started == 4
                    && summary.Completed == 4 && summary.Pass == 4 && !summary.IsRunning, "완료 및 요청 단위 판정");
                Require(summary.Phase == "ENDED", "최종 단계는 ENDED");
                WriteInput(directory, "synthetic-normal", report, c);
            });

            Case(cases, "02-preblocked-400", "400 요청 · 0 수행 · 400 사전 차단", true,
                "Requested=400, Started=0, Completed=0, BlockedBeforeStart=400, Verdict=BLOCKED", c =>
            {
                var report = Report("preblocked", "BLOCKED", 400, 0, 0, 0, blocked: 400);
                report.Results[0].BlockedBeforeStart = 400;
                report.StopReason = "합성 안전 전제 미충족. 실제 안전 가드를 호출하거나 해제하지 않음.";
                report.WorkspaceResult = "NOT RUN · 합성 사전 차단";
                c["input"] = JToken.FromObject(report);
                var summary = QARunPresentation.Build(report);
                c["actual"] = JToken.FromObject(summary);
                Require(summary.Verdict == "BLOCKED" && summary.Requested == 400 && summary.Started == 0
                    && summary.Completed == 0 && summary.BlockedBeforeStart == 400 && summary.Blocked == 400,
                    "사전 차단은 실제 시작/종료에 포함하지 않음");
                WriteInput(directory, "synthetic-preblocked", report, c);
            });

            Case(cases, "03-pass-101-inconclusive", "항목 PASS 101 · 전체 판정 불가", true,
                "Pass=101, Verdict=INCONCLUSIVE, RawState=INCONCLUSIVE, Workspace 원인 유지", c =>
            {
                var report = Report("101-pass-inconclusive", "INCONCLUSIVE", 101, 101, 101, 101);
                report.WorkspaceResult = "INCONCLUSIVE · 합성 Workspace 비교 미완료";
                c["input"] = JToken.FromObject(report);
                var summary = QARunPresentation.Build(report);
                c["actual"] = JToken.FromObject(summary);
                Require(summary.Pass == 101 && summary.Verdict == "INCONCLUSIVE" && summary.RawState == "INCONCLUSIVE",
                    "항목 PASS가 원시 전체 판정을 덮어쓰지 않음");
                Require(Contains(summary, "Workspace"), "판정 불가 원인 유지");
                LastPreviewPath = WriteInput(directory, "synthetic-101-pass-inconclusive", report, c);
            });

            Case(cases, "04-stop-cleanup", "일부 완료 후 중단 요청 · 정리 · 종료", true,
                "실행 중 정리는 최종 PASS 아님; 3 종료/7 미실행과 중단 사유 보존", c =>
            {
                var report = Report("partial-stop", "RUNNING", 10, 3, 3, 2, inconclusive: 1, notRun: 7);
                report.StopReason = "합성 사용자 중단 요청";
                report.Phase = "STOP_REQUESTED";
                c["input"] = JToken.FromObject(report);
                var stop = QARunPresentation.Build(report, true);
                report.Phase = "CLEANUP";
                var cleanup = QARunPresentation.Build(report, true);
                report.State = "CANCELLED"; report.Phase = "ENDED";
                var ended = QARunPresentation.Build(report, false);
                c["actual"] = new JObject { ["stop"] = JToken.FromObject(stop), ["cleanup"] = JToken.FromObject(cleanup), ["ended"] = JToken.FromObject(ended) };
                Require(stop.Verdict == "PENDING" && cleanup.Verdict == "PENDING" && stop.IsRunning && cleanup.IsRunning,
                    "정리가 끝나기 전 최종 판정 금지");
                Require(stop.Phase == "STOP_REQUESTED" && cleanup.Phase == "CLEANUP" && ended.Phase == "ENDED",
                    "중단 요청/정리/종료 단계 구분");
                Require(ended.Verdict != "PASS" && !ended.IsRunning && ended.Completed == 3 && ended.NotRun == 7
                    && Contains(ended, "중단"), "부분 수행 및 중단 이유 보존");
            });

            Case(cases, "05-no-execution", "빈 계획과 0 수행", true,
                "빈 계획·0 수행는 PASS 금지, 실행 중 빈 결과는 PENDING", c =>
            {
                var empty = Report("empty", "COMPLETED", 0, 0, 0, 0);
                empty.Settings.Selections.Clear(); empty.FixedPlan.Selections.Clear();
                var unstarted = Report("unstarted", "COMPLETED", 8, 0, 0, 0, notRun: 8);
                var active = Report("preparing", "RUNNING", 8, 0, 0, 0);
                active.Phase = "PREPARING";
                var a = QARunPresentation.Build(empty);
                var b = QARunPresentation.Build(unstarted);
                var d = QARunPresentation.Build(active, true);
                c["input"] = new JObject { ["empty"] = JToken.FromObject(empty), ["unstarted"] = JToken.FromObject(unstarted), ["active"] = JToken.FromObject(active) };
                c["actual"] = new JObject { ["empty"] = JToken.FromObject(a), ["unstarted"] = JToken.FromObject(b), ["active"] = JToken.FromObject(d) };
                Require(a.Verdict != "PASS" && b.Verdict != "PASS" && d.Verdict == "PENDING", "FAIL 0 또는 COMPLETED만으로 PASS 금지");
            });

            Case(cases, "06-failure-with-limitations", "확인된 실패와 미완료 · 정리 제한", true,
                "전체 FAIL와 원시 INCONCLUSIVE/미실행/Workspace 정리 제한을 동시에 보존", c =>
            {
                var report = Report("fail-with-cleanup", "INCONCLUSIVE", 10, 2, 2, 1, fail: 1, notRun: 8);
                report.StopReason = "합성 정리 오류"; report.WorkspaceResult = "INCONCLUSIVE · 합성 Workspace 정리 제한";
                c["input"] = JToken.FromObject(report);
                var summary = QARunPresentation.Build(report);
                c["actual"] = JToken.FromObject(summary);
                Require(summary.Verdict == "FAIL" && summary.Fail == 1 && summary.NotRun == 8 && summary.RawState == "INCONCLUSIVE",
                    "실패를 불확정/미완료로 숨기지 않음");
                Require(Contains(summary, "정리") && summary.Limitations.Count > 0, "정리 제한도 동시에 노출");
            });

            Case(cases, "07-legacy-missing", "전체 판정 · 버전 · 시작 상태 누락", true,
                "누락된 수치/버전은 null, 판정은 PASS 아님, 원문은 변경하지 않음", c =>
            {
                var raw = JObject.Parse("{\"RunId\":\"SYNTHETIC-legacy-missing\",\"Notes\":[\"도구 검증용 합성 자료\"]}");
                string original = raw.ToString(Formatting.None);
                var summary = QARunPresentation.Parse(raw);
                c["input"] = raw.DeepClone(); c["actual"] = JToken.FromObject(summary);
                Require(summary.IsLegacy && summary.FormatVersion == null && summary.Requested == null
                    && summary.Started == null && summary.Completed == null && summary.Pass == null,
                    "정보 없음과 0회를 구분");
                Require(summary.Verdict != "PASS" && summary.Limitations.Count > 0 && raw.ToString(Formatting.None) == original,
                    "구버전 누락 안내 및 읽기 전용 파싱");
            });

            Case(cases, "08-unknown-and-corrupt", "알 수 없는 상태 · 손상된 기록", true,
                "알 수 없는 원문 유지/전체 PASS 금지; 손상 1개가 정상 이력 조회를 막지 않음", c =>
            {
                string historyRoot = NewDirectory(directory, "synthetic-history");
                var valid = Report("history-valid", "COMPLETED", 1, 1, 1, 1);
                WriteInput(historyRoot, "valid", valid, c);
                var unknown = JToken.FromObject(Report("history-unknown", "FUTURE_UNRECOGNIZED_STATE", 1, 1, 1, 1)) as JObject;
                string unknownPath = Path.Combine(NewDirectory(historyRoot, "unknown"), "report.json");
                NewText(unknownPath, unknown.ToString(Formatting.Indented));
                string brokenPath = Path.Combine(NewDirectory(historyRoot, "truncated"), "report.json");
                NewText(brokenPath, "{\"RunId\":\"SYNTHETIC-corrupt\",\"State\":");
                var parsed = QARunPresentation.Parse(unknown);
                var numericResults = new JArray();
                foreach (string malformed in new[] { "negative-request", "string-count", "overflow-row" })
                {
                    var numeric = JObject.FromObject(Report("bad-number", "COMPLETED", 1, 1, 1, 1));
                    if (malformed == "negative-request") numeric["Planned"] = -1;
                    else if (malformed == "string-count") numeric["Completed"] = "1";
                    else numeric["Results"][0]["Pass"] = 2147483648L;
                    var checkedNumeric = QARunPresentation.Parse(numeric);
                    numericResults.Add(new JObject { ["variant"] = malformed, ["input"] = numeric, ["summary"] = JToken.FromObject(checkedNumeric) });
                }
                var history = new QAHistoryStore(historyRoot); history.Refresh();
                var good = history.Entries.FirstOrDefault(e => e.RunId == valid.RunId);
                // History normalizes paths; the caller may supply mixed Windows separators.
                var bad = history.Entries.FirstOrDefault(e => SamePath(e.ReportPath, brokenPath));
                var detail = good == null ? null : history.LoadDetail(good);
                c["input"] = new JObject { ["root"] = historyRoot, ["unknown_raw_state"] = "FUTURE_UNRECOGNIZED_STATE", ["truncated_file"] = brokenPath };
                c["actual"] = new JObject { ["unknown"] = JToken.FromObject(parsed), ["invalid_numbers"] = numericResults, ["entries"] = history.Entries.Count,
                    ["indexed_paths"] = JArray.FromObject(history.Entries.Select(e => e.ReportPath)), ["corrupt_path_matched"] = bad != null,
                    ["corrupt_entries"] = history.Entries.Count(e => e.IsCorrupt), ["valid_detail_loaded"] = detail != null && !detail.IsCorrupt, ["history_error"] = history.LastError };
                Require(parsed.RawState == "FUTURE_UNRECOGNIZED_STATE" && parsed.Verdict != "PASS", "unknown 원문 및 해석 불가 판정");
                Require(numericResults.All(x => (string)x["summary"]["Verdict"] != "PASS"), "명시된 손상 수치를 정상 합계로 대체하여 PASS 처리하지 않음");
                Require(history.Entries.Count == 3 && history.Entries.Count(e => e.IsCorrupt) == 1 && bad != null && bad.IsCorrupt && detail != null && !detail.IsCorrupt,
                    "손상 기록 격리 및 정상 상세 열람");
                Require(File.ReadAllText(brokenPath).EndsWith(":"), "손상 원문 자동 수정 금지");
            });

            Case(cases, "09-selection-and-fixed-plan", "숨겨진 선택 · 고정 계획 불변", true,
                "숨겨진 선택 유지/보이는 적격만 추가/미지원 선택은 명시적 시작 차단/외부 변경에 계획 불변", c =>
            {
                var definitions = new[] { Definition("a"), Definition("b"), Definition("c"), Definition("unsupported", false) };
                var settings = new QARunSettings { BaseSeed = 123, Mode = QAMode.Normal, Environment = QAEnvironment.Isolated,
                    Selections = new List<QASelection> { new QASelection { ScenarioId = "a", Iterations = 2 }, new QASelection { ScenarioId = "b", Iterations = 3 } } };
                var visible = new HashSet<string>(StringComparer.Ordinal) { "a", "c", "unsupported" };
                var plan = QASelectionPlan.Analyze(settings, settings.Selections, definitions, visible);
                string frozenBefore = JsonConvert.SerializeObject(plan.CreateSettings());
                QASelectionPlan.SelectVisible(settings.Selections, new[] { definitions[0], definitions[2], definitions[3] }, settings);
                bool visibleSelectionCorrect = settings.Selections.Select(s => s.ScenarioId).SequenceEqual(new[] { "a", "b", "c" });
                settings.BaseSeed = 999; settings.Mode = QAMode.Boundary; settings.Selections[0].Iterations = 77;
                var detached = plan.CreateSettings(); detached.Selections.Clear(); detached.BaseSeed = 987;
                string frozenAfter = JsonConvert.SerializeObject(plan.CreateSettings());
                var invalidSettings = new QARunSettings { Selections = new List<QASelection> { new QASelection { ScenarioId = "unsupported", Iterations = 5 } } };
                var invalid = QASelectionPlan.Analyze(invalidSettings, invalidSettings.Selections, definitions);
                c["input"] = new JObject { ["selected"] = new JArray("a:2", "b:3"), ["visible"] = JArray.FromObject(visible), ["mutations"] = "draft seed/mode/iterations and returned-copy selection list changed" };
                c["actual"] = new JObject { ["selected_count"] = plan.SelectedCount, ["hidden_count"] = plan.HiddenSelectedCount, ["requested"] = plan.RequestedIterations,
                    ["visible_selection_correct"] = visibleSelectionCorrect, ["before"] = JObject.Parse(frozenBefore), ["after"] = JObject.Parse(frozenAfter), ["unsupported_can_start"] = invalid.CanStart, ["excluded"] = JToken.FromObject(invalid.Excluded) };
                Require(plan.SelectedCount == 2 && plan.HiddenSelectedCount == 1 && plan.RequestedIterations == 5 && plan.CanStart, "필터는 가시성만 변경");
                Require(visibleSelectionCorrect && frozenBefore == frozenAfter, "보이는 적격 선택 범위 및 깊은 복사");
                Require(!invalid.CanStart && invalid.SelectedCount == 1 && invalid.RequestedIterations == 5 && invalid.Excluded.Count == 1,
                    "미지원 선택을 조용히 제외하지 않음");
            });

            Case(cases, "10-history-versus-current", "과거 조회와 종료 후 현재 상태 분리", true,
                "이력 읽기가 현재 Report/라벨을 변경하지 않음; 종료는 실행 중 문구를 남기지 않음", c =>
            {
                var active = Report("synthetic-active", "RUNNING", 5, 1, 1, 1);
                active.Phase = "RUNNING";
                string activeJson = JsonConvert.SerializeObject(active);
                var history = new QAHistoryStore(Path.Combine(directory, "synthetic-history")); history.Refresh();
                var entry = history.Entries.First(e => !e.IsCorrupt);
                var detail = history.LoadDetail(entry);
                var liveSummary = QARunPresentation.Build(active, true);
                var ended = Report("synthetic-ended", "COMPLETED", 5, 5, 5, 5);
                var endedSummary = QARunPresentation.Build(ended, false);
                c["input"] = new JObject { ["active"] = JToken.FromObject(active), ["history_report_path"] = entry.ReportPath, ["ended"] = JToken.FromObject(ended) };
                c["actual"] = new JObject { ["live"] = JToken.FromObject(liveSummary), ["history"] = JToken.FromObject(detail.Summary), ["ended"] = JToken.FromObject(endedSummary),
                    ["controller_unchanged"] = ReferenceEquals(currentReference, QAMachineController.Report) && currentJson == JsonConvert.SerializeObject(QAMachineController.Report) && currentLabel == QAMachineController.CurrentLabel };
                Require(!detail.IsCorrupt && activeJson == JsonConvert.SerializeObject(active) && liveSummary.RunId != detail.Summary.RunId, "live 모델과 history 모델 독립");
                Require(liveSummary.IsRunning && liveSummary.Verdict == "PENDING" && !endedSummary.IsRunning && endedSummary.Phase == "ENDED", "종료 후 표시 단계 해제");
                Require((bool)c["actual"]["controller_unchanged"], "이력 판독은 실제 Controller.Report/라벨 불변");
            });

            Case(cases, "11-historical-101-readonly", "과거 주방 1+100 PASS 원문 회귀", false,
                "두 원문 합계 PASS 101, 각 전체 INCONCLUSIVE 유지, 읽기 전후 SHA 동일", c =>
            {
                var results = new JArray(); int pass = 0;
                foreach (string id in new[] { "20261203-054156-351-46d55b84", "20261203-054252-957-19d0f74d" })
                {
                    string path = Path.Combine(root, "Logs/QAMachineRuns", id, "report.json");
                    string hashBefore = Hash(path); JObject raw = JObject.Parse(File.ReadAllText(path));
                    var summary = QARunPresentation.Parse(raw); string hashAfter = Hash(path);
                    pass += summary.Pass ?? 0;
                    results.Add(new JObject { ["source"] = path, ["before_sha256"] = hashBefore, ["after_sha256"] = hashAfter, ["summary"] = JToken.FromObject(summary) });
                    Require(summary.RawState == "INCONCLUSIVE" && summary.Verdict == "INCONCLUSIVE" && hashBefore == hashAfter,
                        "과거 원시 판정 및 원문 보존 " + id);
                }
                c["input"] = "과거 report.json 두 개: 원본 읽기만 수행, 재실행·재작성 없음";
                c["actual"] = new JObject { ["pass_sum"] = pass, ["sources"] = results };
                Require(pass == 101, "두 개의 다른 과거 실행을 합친 참고 항목 PASS 수");
            });

            Case(cases, "12-report-compatibility", "새 HTML · JSON · CSV 공통 요약", true,
                "HTML/JSON 동일 INCONCLUSIVE 및101PASS, CSV 기존 헤더 유지, 합성자료 표시", c =>
            {
                string target = NewDirectory(directory, "synthetic-writer-output");
                var report = Report("writer", "INCONCLUSIVE", 101, 101, 101, 101);
                report.WorkspaceResult = "INCONCLUSIVE · 합성 Workspace 비교 제한"; report.ReportDirectory = target;
                c["input"] = JToken.FromObject(report);
                QAReportWriter.Write(report);
                var raw = JObject.Parse(File.ReadAllText(Path.Combine(target, "report.json")));
                string html = File.ReadAllText(Path.Combine(target, "report.html"));
                // Mono may encode Korean text as numeric HTML entities. Test the visible
                // decoded wording without weakening the writer's HTML escaping.
                string decodedHtml = WebUtility.HtmlDecode(html);
                string firstLine = File.ReadLines(Path.Combine(target, "issues.csv")).First();
                var summary = QARunPresentation.Parse(raw);
                var historyRead = QAHistoryStore.LoadFile(Path.Combine(target, "report.json"));
                var expectedStartedUtc = new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero);
                c["actual"] = new JObject { ["summary"] = JToken.FromObject(summary), ["serialized_presentation"] = raw["Presentation"], ["csv_header"] = firstLine,
                    ["html_has_global_verdict"] = decodedHtml.Contains("전체 판정"), ["html_has_raw_state"] = decodedHtml.Contains("원본 실행 상태"),
                    ["html_has_inconclusive"] = decodedHtml.Contains("INCONCLUSIVE"), ["html_has_synthetic_label"] = decodedHtml.Contains("도구 검증용 합성 자료"),
                    ["html_has_not_game_label"] = decodedHtml.Contains("게임 검증 아님"), ["html_check_basis"] = "HTML entity decoded visible wording; original escaping preserved",
                    ["jtoken_date_parseable"] = SameUtcInstant(summary.StartedUtc, expectedStartedUtc), ["history_date_parseable"] = !historyRead.IsCorrupt && SameUtcInstant(historyRead.Summary.StartedUtc, expectedStartedUtc) };
                c["evidence"] = new JArray(Path.Combine(target, "report.json"), Path.Combine(target, "report.html"), Path.Combine(target, "issues.csv"));
                Require(raw["Presentation"] != null && (string)raw["Presentation"]["Verdict"] == "INCONCLUSIVE"
                    && (int?)raw["Presentation"]["Pass"] == 101 && summary.Verdict == "INCONCLUSIVE" && summary.Pass == 101, "JSON와 공통 요약 동일");
                Require(firstLine == CsvHeader && decodedHtml.Contains("전체 판정") && decodedHtml.Contains("원본 실행 상태")
                    && decodedHtml.Contains("INCONCLUSIVE") && decodedHtml.Contains("도구 검증용 합성 자료") && decodedHtml.Contains("게임 검증 아님"),
                    "CSV 호환성과 HTML의 전체 판정/합성 표시");
                Require(SameUtcInstant(summary.StartedUtc, expectedStartedUtc) && !historyRead.IsCorrupt
                    && SameUtcInstant(historyRead.Summary.StartedUtc, expectedStartedUtc), "JToken.Date 및 이력 문자열 날짜는 추가 따옴표 없이 같은 UTC 시각");
            });

            JObject editorAfter = EditorWitness();
            Dictionary<string, string> after = SourceHashes(root);
            string[] changes = before.Keys.Union(after.Keys).Where(p => !before.ContainsKey(p) || !after.ContainsKey(p) || before[p] != after[p]).ToArray();
            bool editorUnchanged = JToken.DeepEquals(editorBefore, editorAfter);
            bool controllerUnchanged = ReferenceEquals(currentReference, QAMachineController.Report) && currentJson == JsonConvert.SerializeObject(QAMachineController.Report)
                && currentLabel == QAMachineController.CurrentLabel;
            int passed = cases.Count(c => (string)c["status"] == "PASS");
            var final = new JObject
            {
                ["task_id"] = "QA-EXP-02", ["verification_kind"] = "QA tool presentation/history/plan only; no game execution",
                ["schema_version"] = 1, ["started_utc"] = started, ["finished_utc"] = DateTime.UtcNow.ToString("O"),
                ["status"] = passed == cases.Count && changes.Length == 0 && editorUnchanged && controllerUnchanged ? "PASS_TOOL_ONLY" : "FAIL_TOOL_ONLY",
                ["case_count"] = cases.Count, ["passed"] = passed, ["failed"] = cases.Count - passed, ["cases"] = cases,
                ["synthetic"] = "모의 입력은 도구 판정 검증용이며 게임 QA 결과가 아닙니다. 과거 두 원문만 historical-readonly로 구별합니다.",
                ["game_runner_invoked"] = false, ["play_changed"] = false, ["sdk_or_account_access"] = false, ["git_access"] = false,
                ["ui_visual_observation"] = "NOT_RUN: root의 별도 Editor 창 직접 관찰 증거와 구분",
                ["preview_path"] = LastPreviewPath,
                ["sourcepreservation"] = new JObject { ["checked_files"] = before.Count, ["before"] = JObject.FromObject(before), ["after"] = JObject.FromObject(after),
                    ["changed_paths"] = JArray.FromObject(changes), ["editor_before"] = editorBefore, ["editor_after"] = editorAfter, ["editor_unchanged"] = editorUnchanged,
                    ["controller_unchanged"] = controllerUnchanged, ["scope_limit"] = "확인한 QA 코드/meta·1차4자료·기존report.json 범위. 전체 프로젝트 불변 또는 게임 로직 검증 아님." }
            };
            string resultPath = Path.Combine(directory, "self-test-results.json");
            NewText(resultPath, final.ToString(Formatting.Indented));
            JObject.Parse(File.ReadAllText(resultPath));
            return final;
        }

        private static void Case(JArray cases, string id, string name, bool synthetic, string expected, Action<JObject> execute)
        {
            var result = new JObject { ["id"] = id, ["name"] = name, ["source"] = synthetic ? "synthetic-tool-input" : "historical-readonly",
                ["synthetic"] = synthetic, ["input"] = null, ["expected"] = expected, ["actual"] = null, ["evidence"] = new JArray() };
            cases.Add(result);
            try { execute(result); result["status"] = "PASS"; }
            catch (Exception error)
            {
                result["status"] = "FAIL"; result["error"] = QAReportWriter.Sanitize(error.ToString());
                if (result["actual"].Type == JTokenType.Null) result["actual"] = "관찰 완료 전 예외: " + QAReportWriter.Sanitize(error.Message);
                if (result["input"].Type == JTokenType.Null) result["input"] = "사례 입력 준비/읽기 중 예외; error 참조";
            }
        }

        private static QARunReport Report(string id, string state, int requested, int started, int completed, int pass,
            int fail = 0, int blocked = 0, int inconclusive = 0, int notRun = 0)
        {
            var settings = new QARunSettings { BaseSeed = 123, Selections = new List<QASelection> { new QASelection { ScenarioId = "synthetic.case", Iterations = requested } } };
            return new QARunReport { RunId = "SYNTHETIC-QA-EXP-02-" + id, State = state, Phase = "ENDED", FormatVersion = 2,
                StartedUtc = "2026-12-03T00:00:00Z", FinishedUtc = "2026-12-03T00:00:01Z", TimeZoneId = "UTC",
                IsSelfTest = true, Settings = settings, FixedPlan = QASelectionPlan.CloneSettings(settings),
                WorkspaceResult = "PASS · 합성 입력값. 실제 게임 또는 Workspace 검증 결과가 아님.",
                CoverageLimit = "도구 검증용 합성 자료. 실행기·게임·SDK·실계정·Play를 실행하지 않았습니다.",
                Notes = new List<string> { "도구 검증용 합성 자료; NUnit 실제 사례 수/게임 시작 상태는 미수집." },
                Results = new List<QAScenarioResult> { new QAScenarioResult { ScenarioId = "synthetic.case", Name = "도구 검증용 합성 항목", GroupName = "게임 카탈로그 외부",
                    Environment = "Isolated", Unit = "합성 요청 반복", Support = "게임 실행 미지원", Detail = "표시/집계 계약만 검사", Requested = requested,
                    Started = started, Completed = completed, Pass = pass, Fail = fail, Blocked = blocked, BlockedBeforeStart = 0, Inconclusive = inconclusive, NotRun = notRun } } };
        }

        private static QAScenarioDefinition Definition(string id, bool supported = true) => new QAScenarioDefinition {
            Id = id, Name = "합성 " + id, GroupId = "synthetic", GroupName = "도구 검증", AdapterKey = supported ? "synthetic-never-executed" : null,
            SupportedModes = QAMode.Normal, Environment = QAEnvironment.Isolated, MaxIterations = 1000, SupportReason = "합성 미지원 항목" };

        private static bool Contains(QARunSummary summary, string text) => (summary.Reason ?? "").Contains(text)
            || (summary.Limitations ?? new List<string>()).Any(s => (s ?? "").Contains(text));
        private static void Require(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
        private static bool SamePath(string a, string b) => !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b)
            && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        private static bool SameUtcInstant(string value, DateTimeOffset expected) => !string.IsNullOrEmpty(value) && !value.Contains("\"")
            && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset parsed)
            && parsed.ToUniversalTime() == expected.ToUniversalTime();

        private static string NewDirectory(string parent, string name)
        {
            string path = Path.Combine(parent, name);
            if (Directory.Exists(path)) throw new IOException("자체 검증 입력 폴더를 덮어쓰지 않습니다: " + path);
            Directory.CreateDirectory(path); return path;
        }

        private static string WriteInput(string parent, string name, QARunReport report, JObject result)
        {
            string path = Path.Combine(NewDirectory(parent, name), "report.json");
            NewText(path, JsonConvert.SerializeObject(report, Formatting.Indented));
            ((JArray)result["evidence"]).Add(path); return path;
        }

        private static void NewText(string path, string text)
        {
            string scope = Path.GetFullPath(LastOutputDirectory) + Path.DirectorySeparatorChar;
            if (!Path.GetFullPath(path).StartsWith(scope, StringComparison.OrdinalIgnoreCase)) throw new IOException("자체 검증 폴더 밖 쓰기 거절");
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var writer = new StreamWriter(file, new UTF8Encoding(false))) writer.Write(text);
        }

        private static Dictionary<string, string> SourceHashes(string root)
        {
            var paths = new List<string>();
            string qa = Path.Combine(root, "Assets/Editor/PandaRestaurant/QAMachine");
            paths.AddRange(Directory.GetFiles(qa).Where(p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)));
            foreach (string name in new[] { "audit-report-ko.md", "coverage.csv", "economy-inventory.csv", "audit-index.json" }) paths.Add(Path.Combine(root, AuditRoot, name));
            string history = Path.Combine(root, "Logs/QAMachineRuns");
            if (Directory.Exists(history)) paths.AddRange(Directory.GetFiles(history, "report.json", SearchOption.AllDirectories));
            return paths.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p, StringComparer.Ordinal).ToDictionary(p => p, Hash, StringComparer.OrdinalIgnoreCase);
        }

        private static string Hash(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path)) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }

        private static JObject EditorWitness()
        {
            var scenes = new JArray();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                scenes.Add(new JObject { ["handle"] = scene.handle, ["path"] = scene.path, ["dirty"] = scene.isDirty, ["loaded"] = scene.isLoaded });
            }
            return new JObject { ["is_playing"] = EditorApplication.isPlayingOrWillChangePlaymode, ["scenes"] = scenes,
                ["scene_setup"] = JArray.FromObject(EditorSceneManager.GetSceneManagerSetup()), ["selection"] = JArray.FromObject(Selection.instanceIDs),
                ["undo_group"] = Undo.GetCurrentGroup(), ["undo_name"] = Undo.GetCurrentGroupName(), ["unity_random"] = JsonUtility.ToJson(UnityEngine.Random.state) };
        }
    }
}
#endif
