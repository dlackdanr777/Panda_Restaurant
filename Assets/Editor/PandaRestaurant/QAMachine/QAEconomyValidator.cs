#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomyValidationIssue
    {
        public string Code, Kind, Field, InputId, Reason;
        public bool BlocksCalculation = true;
        public List<QAEconomyProvenance> Provenance = new List<QAEconomyProvenance>();
    }

    [Serializable] public sealed class QAEconomyValidationResult
    {
        public string Scope = "ECONOMY_INPUT_VALIDATION", SnapshotId, ScenarioId, Readiness = "NOT_READY";
        public string SnapshotValidationHash, ScenarioValidationHash;
        public int StructuralCount, EvidenceCount, ApprovalCount;
        public List<QAEconomyValidationIssue> Issues = new List<QAEconomyValidationIssue>();
    }

    // Pure inspection of supplied DTOs. This does not evaluate production constants,
    // call game code, read files, mutate inputs, or perform economy calculations.
    public static class QAEconomyValidator
    {
        public static readonly string[] TimeBases = { "GameSecond", "RealSecond", "RealMinute", "Business", "Session", "CalendarDay", "CalendarWeek" };
        private static readonly string[] States = { "Known", "Missing", "Unresolved", "Conflict", "NotApplicable" };
        private static readonly string[] Approvals = { "Pending", "Approved", "Rejected", "NotRequired" };

        public static QAEconomyValidationResult Validate(QAEconomySnapshot snapshot, QAEconomyScenario scenario,
            IList<QAEconomySource> currentSources = null)
        {
            var check = new Inspection(snapshot, scenario);
            check.Run(currentSources);
            return check.Result;
        }

        private sealed class Inspection
        {
            private readonly QAEconomySnapshot snapshot;
            private readonly QAEconomyScenario scenario;
            private readonly Dictionary<string, QAEconomyInput> sourceInputs = new Dictionary<string, QAEconomyInput>(StringComparer.Ordinal);
            private readonly Dictionary<string, QAEconomyInput> scenarioInputs = new Dictionary<string, QAEconomyInput>(StringComparer.Ordinal);
            private readonly Dictionary<string, QAEconomyCurrency> currencies = new Dictionary<string, QAEconomyCurrency>(StringComparer.Ordinal);
            public readonly QAEconomyValidationResult Result = new QAEconomyValidationResult();

            public Inspection(QAEconomySnapshot snapshot, QAEconomyScenario scenario)
            {
                this.snapshot = snapshot; this.scenario = scenario;
                Result.SnapshotId = snapshot == null ? null : snapshot.SnapshotId;
                Result.ScenarioId = scenario == null ? null : scenario.ScenarioId;
                Result.SnapshotValidationHash = snapshot == null ? null : QAEconomyStore.ComputeContentHash(snapshot);
                Result.ScenarioValidationHash = scenario == null ? null : QAEconomyStore.Hash(Encoding.UTF8.GetBytes(QAEconomyStore.ToJson(scenario)));
            }

            public void Run(IList<QAEconomySource> current)
            {
                if (snapshot == null) Add("SNAPSHOT_REQUIRED", "STRUCTURE", "Snapshot", null, "입력 스냅샷이 없습니다.");
                if (scenario == null) Add("SCENARIO_REQUIRED", "STRUCTURE", "Scenario", null, "검증할 시나리오가 없습니다.");
                if (scenario != null) Index(scenario.Inputs, scenarioInputs, "Scenario.Inputs");
                if (snapshot != null)
                {
                    if (snapshot.SchemaVersion != 1) Add("UNSUPPORTED_SCHEMA", "STRUCTURE", "Snapshot.SchemaVersion", null, "지원하는 스냅샷 스키마는 1입니다.");
                    Required(snapshot.SnapshotId, "Snapshot.SnapshotId");
                    Required(snapshot.SourceFingerprint, "Snapshot.SourceFingerprint");
                    Required(snapshot.CreatedUtc, "Snapshot.CreatedUtc");
                    Index(snapshot.Inputs, sourceInputs, "Snapshot.Inputs");
                    IndexCurrencies();
                    foreach (var item in sourceInputs.Values) InspectInput(item, "Snapshot.Inputs[" + item.Id + "]", false);
                    InspectSources(current);
                    InspectStarts();
                }
                if (scenario != null)
                {
                    if (scenario.SchemaVersion != 1) Add("UNSUPPORTED_SCHEMA", "STRUCTURE", "Scenario.SchemaVersion", null, "지원하는 시나리오 스키마는 1입니다.");
                    Required(scenario.ScenarioId, "Scenario.ScenarioId");
                    if (!scenario.Version.HasValue || scenario.Version < 1) Add("INVALID_VERSION", "STRUCTURE", "Scenario.Version", null, "초안 버전은 양의 정수여야 합니다.");
                    if (scenario.Status != "DRAFT") Add("SCENARIO_STATUS", "STRUCTURE", "Scenario.Status", null, "05A 시나리오는 DRAFT로 저장합니다. 계산 실행 상태를 만들지 않습니다.");
                    Approval(scenario.Approval, scenario.ApprovalEvidence, "Scenario.Approval", null, true);
                    if (snapshot != null && (scenario.SnapshotId != snapshot.SnapshotId || scenario.SnapshotFingerprint != snapshot.SourceFingerprint))
                        Add("SNAPSHOT_REFERENCE_MISMATCH", "STRUCTURE", "Scenario.SnapshotId", null, "시나리오의 스냅샷 ID/원천 지문과 선택 스냅샷이 다릅니다.");
                    foreach (var item in scenarioInputs.Values) InspectInput(item, "Scenario.Inputs[" + item.Id + "]", true);
                    InspectEvents();
                }
                // Reference validation follows both indexes so forward references work.
                foreach (var item in sourceInputs.Values) References(item, false);
                foreach (var item in scenarioInputs.Values) References(item, true);
                Result.StructuralCount = Result.Issues.Count(x => x.Kind == "STRUCTURE");
                Result.EvidenceCount = Result.Issues.Count(x => x.Kind == "EVIDENCE");
                Result.ApprovalCount = Result.Issues.Count(x => x.Kind == "APPROVAL");
                Result.Readiness = Result.Issues.Any(x => x.BlocksCalculation) ? "NOT_READY" : "READY";
            }

            private void Index(List<QAEconomyInput> rows, Dictionary<string, QAEconomyInput> target, string field)
            {
                if (rows == null) { Add("COLLECTION_REQUIRED", "STRUCTURE", field, null, "입력 목록이 null입니다."); return; }
                for (int i = 0; i < rows.Count; i++)
                {
                    var item = rows[i];
                    if (item == null || string.IsNullOrWhiteSpace(item.Id)) { Add("INPUT_ID_REQUIRED", "STRUCTURE", field + "[" + i + "]", null, "항목과 안정적인 ID가 필요합니다."); continue; }
                    if (target.ContainsKey(item.Id)) Add("DUPLICATE_ID", "STRUCTURE", field, item, "동일 입력 목록 범위에서 ID가 중복됩니다.");
                    else target.Add(item.Id, item);
                }
            }

            private void IndexCurrencies()
            {
                if (snapshot.Currencies == null) { Add("COLLECTION_REQUIRED", "STRUCTURE", "Snapshot.Currencies", null, "재화 목록이 null입니다."); return; }
                foreach (var currency in snapshot.Currencies)
                {
                    if (currency == null || string.IsNullOrWhiteSpace(currency.Id)) { Add("CURRENCY_ID_REQUIRED", "STRUCTURE", "Currencies", null, "재화의 원본 식별자가 필요합니다."); continue; }
                    if (currencies.ContainsKey(currency.Id)) { Add("DUPLICATE_ID", "STRUCTURE", "Currencies", null, "재화 ID 중복: " + currency.Id); continue; }
                    currencies.Add(currency.Id, currency);
                    Approval(currency.Approval, currency.ApprovalEvidence, "Currencies[" + currency.Id + "].Approval", null, true);
                    Required(currency.OriginalId, "Currencies[" + currency.Id + "].OriginalId");
                    Required(currency.Unit, "Currencies[" + currency.Id + "].Unit");
                    if (!currency.Precision.HasValue) Add("CURRENCY_PRECISION_UNRESOLVED", "EVIDENCE", "Currencies[" + currency.Id + "].Precision", null, "재화의 정밀도가 미확인입니다.");
                    else if (currency.Precision < 0 || currency.Precision > 28) Add("INVALID_PRECISION", "STRUCTURE", "Currencies[" + currency.Id + "].Precision", null, "재화 정밀도는 decimal 표현 범위 0~28이어야 합니다.");
                    if (currency.MinimumUnit == null || currency.MinimumUnit.State != "Known" || !currency.MinimumUnit.Number.HasValue)
                        Add("MINIMUM_UNIT_UNRESOLVED", "EVIDENCE", "Currencies[" + currency.Id + "].MinimumUnit", null, "최소 단위 미확인; 1로 가정하지 않습니다.");
                    else if (currency.MinimumUnit.Number <= 0) Add("INVALID_MINIMUM_UNIT", "STRUCTURE", "Currencies[" + currency.Id + "].MinimumUnit", null, "최소 단위는 양수여야 합니다.");
                }
            }

            private void InspectInput(QAEconomyInput item, string field, bool inScenario)
            {
                Required(item.Unit, field + ".Unit", item);
                if (item.Value == null) { Add("VALUE_REQUIRED", "STRUCTURE", field + ".Value", item, "값 객체가 없습니다. 미정은 명시적인 상태로 보존해야 합니다."); return; }
                var value = item.Value;
                bool blocking = (item.Required || inScenario) && value.State != "NotApplicable";
                if (!States.Contains(value.State)) Add("INVALID_VALUE_STATE", "STRUCTURE", field + ".Value.State", item, "알 수 없는 값 상태입니다.");
                if (value.State != "Known" && value.Number.HasValue)
                    Add("UNKNOWN_HAS_NUMBER", "STRUCTURE", field + ".Value", item, "미확인/상충/해당 없음 상태에 수치가 채워져 있습니다. 후보 값은 Candidates에 보존합니다.");
                if (value.State == "Conflict")
                {
                    Add("SOURCE_CONFLICT", "EVIDENCE", field + ".Value", item, "상충 원천은 자동 선택하지 않습니다. 모든 후보와 출처를 확인해야 합니다.", blocking);
                    if (value.Candidates == null || value.Candidates.Count < 2 || value.Candidates.Any(x => x == null || x.Value == null || x.Provenance == null || x.Provenance.Count == 0))
                        Add("CONFLICT_CANDIDATES_REQUIRED", "STRUCTURE", field + ".Value.Candidates", item, "상충 값에는 서로 비교할 후보 2개 이상과 각 출처가 필요합니다.");
                }
                else if (item.Required && (value.State == "Missing" || value.State == "Unresolved"))
                    Add("REQUIRED_VALUE_UNRESOLVED", "EVIDENCE", field + ".Value", item, "계산 필수값이 " + value.State + " 상태입니다. 0이나 무제한으로 대체하지 않습니다.", blocking);
                if (value.State == "NotApplicable" && string.IsNullOrWhiteSpace(item.Condition))
                    Add("NOT_APPLICABLE_REASON_REQUIRED", "EVIDENCE", field + ".Condition", item, "적용 대상 아님의 조건/이유가 필요합니다.");
                bool numeric = !string.IsNullOrWhiteSpace(item.CurrencyId) || value.DecimalPlaces.HasValue || NumericUnit(item.Unit);
                if (value.State == "Known" && numeric && !value.Number.HasValue)
                    Add("INVALID_NUMERIC", "STRUCTURE", field + ".Value.Number", item, "수치 계약의 Known 값에 유효한 decimal 수치가 없습니다. 원문: " + (value.Raw ?? "미수집"));
                if (value.State == "Known" && !value.Number.HasValue && string.IsNullOrWhiteSpace(value.Text) && string.IsNullOrWhiteSpace(value.Raw))
                    Add("KNOWN_VALUE_EMPTY", "STRUCTURE", field + ".Value", item, "Known 상태에 값이 없습니다.");
                if (value.DecimalPlaces.HasValue && (value.DecimalPlaces < 0 || value.DecimalPlaces > 28))
                    Add("INVALID_PRECISION", "STRUCTURE", field + ".Value.DecimalPlaces", item, "수치 정밀도가 지원 범위를 벗어납니다.");
                if (value.Number.HasValue)
                {
                    decimal number = value.Number.Value;
                    if (number < 0) Add("NEGATIVE_AMOUNT", "STRUCTURE", field + ".Value.Number", item, "05A 금액·수량·가격·횟수는 비음수입니다. 지출은 사건 분류로 구분합니다.");
                    if (value.DecimalPlaces >= 0 && value.DecimalPlaces <= 28 && decimal.Round(number, value.DecimalPlaces.Value) != number)
                        Add("NUMERIC_PRECISION", "STRUCTURE", field + ".Value.Number", item, "명시한 원본 정밀도를 초과합니다.");
                    if (item.Unit == "count" && decimal.Truncate(number) != number)
                        Add("FRACTIONAL_COUNT", "STRUCTURE", field + ".Value.Number", item, "횟수는 정수여야 합니다.");
                }
                if (!string.IsNullOrWhiteSpace(item.CurrencyId))
                {
                    QAEconomyCurrency currency;
                    if (!currencies.TryGetValue(item.CurrencyId, out currency)) Add("CURRENCY_REFERENCE_MISSING", "STRUCTURE", field + ".CurrencyId", item, "선언되지 않은 재화입니다. 이름이 비슷해도 자동 매핑하지 않습니다.");
                    else
                    {
                        if (item.Unit != currency.Unit) Add("CURRENCY_UNIT_MISMATCH", "STRUCTURE", field + ".Unit", item, "재화 " + currency.Id + "의 단위 " + currency.Unit + "와 입력 단위가 다릅니다.");
                        if (value.Number.HasValue && currency.Precision >= 0 && currency.Precision <= 28 && decimal.Round(value.Number.Value, currency.Precision.Value) != value.Number.Value)
                            Add("CURRENCY_PRECISION", "STRUCTURE", field + ".Value.Number", item, "재화의 원본 정밀도를 초과합니다.");
                        if (value.Number.HasValue && currency.MinimumUnit != null && currency.MinimumUnit.State == "Known" && currency.MinimumUnit.Number > 0 && value.Number.Value % currency.MinimumUnit.Number.Value != 0)
                            Add("CURRENCY_MINIMUM_UNIT", "STRUCTURE", field + ".Value.Number", item, "재화 최소 단위의 배수가 아닙니다.");
                    }
                }
                if (!string.IsNullOrWhiteSpace(item.TimeBasis))
                {
                    if (!TimeBases.Contains(item.TimeBasis)) Add("TIME_BASIS_UNSUPPORTED", "STRUCTURE", field + ".TimeBasis", item, "게임초·현실시간·영업회·세션·달력 경계를 명시된 계약으로 구분해야 합니다.");
                    else if (DurationUnit(item.Unit) && DurationUnit(item.TimeBasis) && item.Unit != item.TimeBasis && item.Category != "Conversion")
                        Add("TIME_UNIT_MISMATCH", "STRUCTURE", field + ".Unit", item, "값의 시간 단위와 적용 시간 기준이 다릅니다. 자동 환산하지 않습니다.");
                }
                if (item.Category == "Conversion")
                {
                    if (item.References == null || item.References.Distinct(StringComparer.Ordinal).Count() < 2 || item.Provenance == null || item.Provenance.Count == 0
                        || value.State != "Known" || !value.Number.HasValue || value.Number <= 0)
                        Add("UNSUPPORTED_CONVERSION", "EVIDENCE", field, item, "환산에는 출발·도착 입력 참조와 양의 환산 규칙 및 원천 근거가 필요합니다.");
                }
                if (item.Provenance == null || item.Provenance.Count == 0)
                    Add("PROVENANCE_MISSING", "EVIDENCE", field + ".Provenance", item, "값의 원천/행동 가정 근거가 없습니다.", blocking);
                else foreach (var p in item.Provenance)
                {
                    if (p == null || string.IsNullOrWhiteSpace(p.SourcePath) || string.IsNullOrWhiteSpace(p.SourceSha256)
                        || (string.IsNullOrWhiteSpace(p.Location) && string.IsNullOrWhiteSpace(p.Member) && string.IsNullOrWhiteSpace(p.RecordId) && !p.Line.HasValue)
                        || string.IsNullOrWhiteSpace(p.ExtractedUtc) || string.IsNullOrWhiteSpace(p.EvidenceKind))
                        Add("PROVENANCE_INCOMPLETE", "EVIDENCE", field + ".Provenance", item, "원천 경로·해시·위치·추출 시각·근거 종류가 모두 필요합니다.", blocking);
                    else if (new[] { "CurrentData", "CurrentCode", "CodeTypeContract", "PriorAudit" }.Contains(p.EvidenceKind))
                    {
                        var origin = snapshot == null || snapshot.Sources == null ? null : snapshot.Sources.FirstOrDefault(x => x != null && Normalize(x.Path) == Normalize(p.SourcePath));
                        if (origin == null || origin.Sha256 != p.SourceSha256)
                            Add("PROVENANCE_SOURCE_MISMATCH", "EVIDENCE", field + ".Provenance", item, "현행 원천 출처의 경로/해시가 스냅샷 원천 목록과 대응하지 않습니다.", blocking);
                    }
                }
                Approval(item.Approval, item.ApprovalEvidence, field + ".Approval", item, blocking);
            }

            private void References(QAEconomyInput item, bool local)
            {
                if (item.References == null) { Add("REFERENCE_LIST_REQUIRED", "STRUCTURE", "Inputs[" + item.Id + "].References", item, "참조 목록은 null일 수 없습니다."); return; }
                foreach (string id in item.References) Resolve(id, "Inputs[" + item.Id + "].References", local);
            }

            private QAEconomyInput Resolve(string id, string field, bool local)
            {
                QAEconomyInput item;
                if (string.IsNullOrWhiteSpace(id)) { Add("REFERENCE_MISSING", "STRUCTURE", field, null, "빈 입력 참조입니다."); return null; }
                if (local && scenarioInputs.ContainsKey(id) && sourceInputs.ContainsKey(id))
                { Add("AMBIGUOUS_REFERENCE", "STRUCTURE", field, null, "스냅샷/시나리오에 같은 ID가 있어 참조를 선택할 수 없습니다: " + id); return null; }
                if (local && scenarioInputs.TryGetValue(id, out item)) return item;
                if (sourceInputs.TryGetValue(id, out item)) return item;
                Add("REFERENCE_MISSING", "STRUCTURE", field, null, "존재하지 않는 입력 참조: " + id); return null;
            }

            private void InspectStarts()
            {
                if (snapshot.Starts == null) { Add("COLLECTION_REQUIRED", "STRUCTURE", "Snapshot.Starts", null, "시작 조건 목록이 null입니다."); return; }
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var start in snapshot.Starts)
                {
                    if (start == null || string.IsNullOrWhiteSpace(start.Id)) { Add("START_ID_REQUIRED", "STRUCTURE", "Starts", null, "시작 조건 ID가 없습니다."); continue; }
                    if (!seen.Add(start.Id)) Add("DUPLICATE_ID", "STRUCTURE", "Starts", null, "동일 시작 조건 목록의 ID 중복: " + start.Id);
                    foreach (var list in new[] { start.BalanceInputIds, start.OwnedInputIds, start.IncludedEventIds, start.PendingEventIds })
                    {
                        if (list == null) { Add("REFERENCE_LIST_REQUIRED", "STRUCTURE", "Starts[" + start.Id + "]", null, "시작 상태 참조 목록이 null입니다."); continue; }
                        var refs = new HashSet<string>(StringComparer.Ordinal);
                        foreach (string id in list)
                        {
                            if (!refs.Add(id ?? "")) Add("DUPLICATE_START_REFERENCE", "STRUCTURE", "Starts[" + start.Id + "]", null, "시작 상태의 동일 참조가 중복됐습니다: " + id);
                            Resolve(id, "Starts[" + start.Id + "]", false);
                        }
                    }
                    foreach (string id in (start.IncludedEventIds ?? new List<string>()).Intersect(start.PendingEventIds ?? new List<string>(), StringComparer.Ordinal))
                    {
                        QAEconomyInput input;
                        if (sourceInputs.TryGetValue(id, out input) && input.Recurrence == "Once")
                            Add("START_EVENT_DOUBLE_COUNT", "STRUCTURE", "Starts[" + start.Id + "]", input, "동일 일회성 사건이 시작 상태 반영 목록과 이후 발생 목록에 동시에 있습니다.");
                    }
                }
            }

            private void InspectEvents()
            {
                var start = snapshot == null || snapshot.Starts == null ? null : snapshot.Starts.FirstOrDefault(x => x != null && x.Id == scenario.StartId);
                if (start == null) Add("START_REFERENCE_MISSING", "STRUCTURE", "Scenario.StartId", null, "선택한 시작 조건이 스냅샷에 없습니다.");
                else
                {
                    if (scenario.ReleaseAnalysis && start.IsDebug) Add("DEBUG_IN_RELEASE", "STRUCTURE", "Scenario.StartId", null, "Editor 디버그 시작 상태는 출시 분석 입력에서 제외해야 합니다.");
                    if (start.Status != "Known") Add("START_STATE_UNRESOLVED", "EVIDENCE", "Scenario.StartId", null, "시작 상태가 " + (start.Status ?? "미기록") + "입니다. 지급 사건만으로 최종 잔액을 추정하지 않습니다.");
                    foreach (string id in (start.BalanceInputIds ?? new List<string>()).Concat(start.OwnedInputIds ?? new List<string>()).Concat(start.IncludedEventIds ?? new List<string>()).Concat(start.PendingEventIds ?? new List<string>()))
                        DebugClosure(id, new HashSet<string>(StringComparer.Ordinal), false);
                }
                foreach (var input in scenarioInputs.Values) if (scenario.ReleaseAnalysis && input.IsDebug) Add("DEBUG_IN_RELEASE", "STRUCTURE", "Scenario.Inputs", input, "출시 분석에 Editor 디버그 입력이 포함돼 있습니다.");
                if (scenario.Events == null) { Add("COLLECTION_REQUIRED", "STRUCTURE", "Scenario.Events", null, "사건 목록이 null입니다."); return; }
                var ids = new HashSet<string>(StringComparer.Ordinal);
                var applications = new HashSet<string>(StringComparer.Ordinal);
                foreach (var use in scenario.Events)
                {
                    if (use == null || string.IsNullOrWhiteSpace(use.Id)) { Add("EVENT_USE_ID_REQUIRED", "STRUCTURE", "Scenario.Events", null, "사건 사용 ID가 필요합니다."); continue; }
                    if (!ids.Add(use.Id)) Add("DUPLICATE_ID", "STRUCTURE", "Scenario.Events", null, "동일 사건 목록의 ID 중복: " + use.Id);
                    var input = Resolve(use.EventInputId, "Scenario.Events[" + use.Id + "]", true);
                    if (!use.Enabled || input == null) continue;
                    DebugClosure(input.Id, new HashSet<string>(StringComparer.Ordinal), true);
                    if (string.IsNullOrWhiteSpace(use.Scope)) Add("EVENT_SCOPE_REQUIRED", "STRUCTURE", "Scenario.Events[" + use.Id + "].Scope", input, "일회성/반복 사건의 적용 범위가 필요합니다.");
                    if (input.Recurrence != "Once" && input.Recurrence != "Repeatable")
                        Add("RECURRENCE_UNRESOLVED", "EVIDENCE", "Scenario.Events[" + use.Id + "]", input, "일회성/반복 여부가 미확인입니다.");
                    else if (input.Recurrence == "Once")
                    {
                        string key = input.Id + "\n" + use.Scope;
                        if (!applications.Add(key)) Add("DUPLICATE_ONE_TIME_EVENT", "STRUCTURE", "Scenario.Events[" + use.Id + "]", input, "같은 범위의 일회성 사건이 두 번 반영됩니다.");
                        if (!use.IncludedInStart && start != null && start.IncludedEventIds != null && start.IncludedEventIds.Contains(input.Id))
                            Add("START_EVENT_DOUBLE_COUNT", "STRUCTURE", "Scenario.Events[" + use.Id + "]", input, "시작 잔액/보유 상태에 이미 포함된 일회성 지급을 이후 사건으로 다시 반영했습니다.");
                    }
                    else
                    {
                        if (string.IsNullOrWhiteSpace(use.OccurrenceId)) Add("REPEAT_OCCURRENCE_REQUIRED", "STRUCTURE", "Scenario.Events[" + use.Id + "]", input, "반복 사건에는 개별 발생 ID가 필요합니다.");
                        else if (!applications.Add(input.Id + "\n" + use.Scope + "\n" + use.OccurrenceId))
                            Add("DUPLICATE_REPEAT_OCCURRENCE", "STRUCTURE", "Scenario.Events[" + use.Id + "]", input, "같은 범위/발생 ID의 반복 사건이 중복됐습니다. 서로 다른 정상 발생은 허용합니다.");
                    }
                }
            }

            private void DebugClosure(string id, HashSet<string> visited, bool local)
            {
                if (scenario == null || !scenario.ReleaseAnalysis || !visited.Add(id ?? "")) return;
                QAEconomyInput input;
                if (!(local && scenarioInputs.TryGetValue(id ?? "", out input)) && !sourceInputs.TryGetValue(id ?? "", out input)) return;
                if (input.IsDebug) Add("DEBUG_IN_RELEASE", "STRUCTURE", "Scenario.SelectedReferences", input, "선택 상태/사건의 참조 경로에 Editor 디버그 입력이 포함됐습니다.");
                foreach (string reference in input.References ?? new List<string>()) DebugClosure(reference, visited, local);
            }

            private void InspectSources(IList<QAEconomySource> current)
            {
                if (snapshot.Sources == null || snapshot.Sources.Count == 0) { Add("SOURCES_REQUIRED", "EVIDENCE", "Snapshot.Sources", null, "원천 지문 대상이 없습니다."); return; }
                var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var source in snapshot.Sources)
                {
                    if (source == null || string.IsNullOrWhiteSpace(source.Path)) { Add("SOURCE_PATH_REQUIRED", "STRUCTURE", "Snapshot.Sources", null, "원천 경로가 없습니다."); continue; }
                    if (!paths.Add(Normalize(source.Path))) Add("DUPLICATE_ID", "STRUCTURE", "Snapshot.Sources", null, "동일 원천 경로가 중복됩니다: " + source.Path);
                    if (string.IsNullOrWhiteSpace(source.Sha256) || !string.IsNullOrWhiteSpace(source.Error))
                        Add("SOURCE_UNREADABLE", "EVIDENCE", "Sources[" + source.Path + "]", null, "원천 읽기를 완성하지 못했습니다: " + source.Error);
                    if (string.IsNullOrWhiteSpace(source.AfterSha256) || source.Sha256 != source.AfterSha256)
                        Add("SOURCE_CHANGED_DURING_READ", "EVIDENCE", "Sources[" + source.Path + "]", null, "읽기 전후 지문이 다르거나 사후 지문이 없어 완전한 추출로 취급하지 않습니다.");
                    if (current == null) continue;
                    var now = current.FirstOrDefault(x => x != null && string.Equals(Normalize(x.Path), Normalize(source.Path), StringComparison.OrdinalIgnoreCase));
                    bool same = now != null && !string.IsNullOrWhiteSpace(now.Sha256) && now.Sha256 == source.Sha256 && now.Sha256 == now.AfterSha256 && string.IsNullOrWhiteSpace(now.Error);
                    if (!same)
                    {
                        bool historical = scenario != null && scenario.HistoricalSelection;
                        Add(historical ? "HISTORICAL_SNAPSHOT_SELECTED" : "STALE_SNAPSHOT", "EVIDENCE", "Sources[" + source.Path + "]", null,
                            historical ? "명시적으로 선택한 과거 스냅샷입니다. 현재 원천과 다르거나 현재 대조가 불완전하며 현행 기준으로 표시하지 않습니다." : "현재 원천과 스냅샷이 다르거나 현재 대조가 불완전합니다. 새 스냅샷 또는 명시적인 과거 재현 선택이 필요합니다.", !historical);
                    }
                }
                if (current == null) Add("CURRENT_SOURCE_NOT_CHECKED", "EVIDENCE", "Snapshot.Sources", null, "현재 원천 대조를 제공하지 않았습니다.", scenario == null || !scenario.HistoricalSelection);
            }

            private void Approval(string state, string evidence, string field, QAEconomyInput input, bool blocking)
            {
                if (!Approvals.Contains(state)) Add("INVALID_APPROVAL_STATE", "STRUCTURE", field, input, "알 수 없는 승인 상태입니다.");
                else if (state != "Approved" && state != "NotRequired") Add("APPROVAL_PENDING", "APPROVAL", field, input, "승인 상태: " + state + ". 현행 코드/자료에 존재하는 것과 분석용 승인은 다릅니다.", blocking);
                else if (string.IsNullOrWhiteSpace(evidence)) Add("APPROVAL_EVIDENCE_REQUIRED", "APPROVAL", field, input, "승인 또는 승인 불필요의 근거가 없습니다.", blocking);
            }
            private void Required(string value, string field, QAEconomyInput input = null)
            { if (string.IsNullOrWhiteSpace(value)) Add("FIELD_REQUIRED", "STRUCTURE", field, input, "필수 식별/단위/메타데이터가 없습니다."); }
            private void Add(string code, string kind, string field, QAEconomyInput input, string reason, bool blocking = true)
            {
                Result.Issues.Add(new QAEconomyValidationIssue { Code = code, Kind = kind, Field = field, InputId = input == null ? null : input.Id,
                    Reason = reason, BlocksCalculation = blocking, Provenance = input == null || input.Provenance == null ? new List<QAEconomyProvenance>() : new List<QAEconomyProvenance>(input.Provenance) });
            }
            private static string Normalize(string value) { return (value ?? "").Replace('\\', '/'); }
            private static bool DurationUnit(string unit) { return unit == "GameSecond" || unit == "RealSecond" || unit == "RealMinute"; }
            private static bool NumericUnit(string unit) { return unit == "count" || unit == "cash" || unit == "point" || TimeBases.Contains(unit); }
        }
    }
}
#endif
