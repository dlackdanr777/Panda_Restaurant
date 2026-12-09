#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    // This separate, purpose-bound readiness never rewrites the 05A approval/readiness axis.
    public static class QAEconomyModelValidator
    {
        public static QAEconomyModelReadiness Validate(QAEconomySnapshot snapshot, QAEconomyModelPlan plan,
            IList<QAEconomySource> currentSources = null)
        { return new Inspection(snapshot, plan, currentSources).Run(); }

        public static List<string> RequiredInputIds(QAEconomySnapshot snapshot, QAEconomyModelPlan plan)
        {
            var index = new Dictionary<string, QAEconomyInput>(StringComparer.Ordinal);
            foreach (var item in (snapshot?.Inputs ?? new List<QAEconomyInput>()).Concat(plan?.Inputs ?? new List<QAEconomyInput>()))
                if (item != null && !string.IsNullOrEmpty(item.Id) && !index.ContainsKey(item.Id)) index.Add(item.Id, item);
            var required = new HashSet<string>(StringComparer.Ordinal);
            var pending = new Queue<string>();
            Action<string> add = id => { if (!string.IsNullOrWhiteSpace(id) && required.Add(id)) pending.Enqueue(id); };
            if (plan != null)
            {
                foreach (var id in plan.RequiredInputIds ?? new List<string>()) add(id);
                foreach (var x in plan.Starts ?? new List<QAEconomyModelBalance>()) add(x?.InputId);
                foreach (var x in plan.Events ?? new List<QAEconomyModelEvent>()) { add(x?.AmountInputId); add(x?.RequiresBalanceInputId); }
                foreach (var x in plan.Deliveries ?? new List<QAEconomyModelDelivery>()) add(x?.OverrideAmountInputId);
                foreach (var x in plan.Goals ?? new List<QAEconomyModelGoal>()) add(x?.AmountInputId);
                foreach (var id in QAEconomyPolicyValidation.RequiredInputIds(plan.Policies)) add(id);
                foreach (var id in QAEconomyCoreGrowth.RequiredInputs(plan.CoreGrowth)) add(id);
                if (plan.EmitRealTime) add(plan.RealSecondsPerTimeUnitInputId);
            }
            while (pending.Count > 0)
            {
                QAEconomyInput input;
                if (index.TryGetValue(pending.Dequeue(), out input)) foreach (string reference in input.References ?? new List<string>()) add(reference);
            }
            return required.OrderBy(x => x, StringComparer.Ordinal).ToList();
        }
        public static List<string> RequiredSourcePaths(QAEconomySnapshot snapshot, QAEconomyModelPlan plan)
        {
            var required = new HashSet<string>(RequiredInputIds(snapshot, plan), StringComparer.Ordinal);
            var inputs = (snapshot?.Inputs ?? new List<QAEconomyInput>()).Concat(plan?.Inputs ?? new List<QAEconomyInput>())
                .Where(x => x != null && required.Contains(x.Id)).ToList();
            var currencies = new HashSet<string>(inputs.Where(x => !string.IsNullOrEmpty(x.CurrencyId)).Select(x => x.CurrencyId), StringComparer.Ordinal);
            var provenance = inputs.SelectMany(x => x.Provenance ?? new List<QAEconomyProvenance>())
                .Concat((snapshot?.Currencies ?? new List<QAEconomyCurrency>()).Where(x => x != null && currencies.Contains(x.Id)).SelectMany(x => x.Provenance ?? new List<QAEconomyProvenance>()))
                .Concat(plan?.Purpose == "EXPERIMENT" ? (plan.Experiment?.Overrides ?? new List<QAEconomyExperimentOverride>()).Where(x => x != null).SelectMany(x => x.SourceProvenance ?? new List<QAEconomyProvenance>()) : Enumerable.Empty<QAEconomyProvenance>());
            var declared = new HashSet<string>((snapshot?.Sources ?? new List<QAEconomySource>()).Where(x => x != null).Select(x => Normalize(x.Path)), StringComparer.OrdinalIgnoreCase);
            return provenance.Where(x => x != null && !IsSynthetic(x.EvidenceKind) && declared.Contains(Normalize(x.SourcePath)))
                .Select(x => Normalize(x.SourcePath))
                .Concat(plan?.Purpose == "SOURCE_REVIEW" ? (plan.SourceReview?.Sources ?? new List<QAEconomySource>()).Where(x => x != null).Select(x => Normalize(x.Path)) : Enumerable.Empty<string>())
                .Concat(plan?.Purpose == "EARLY_FLOW" ? (plan.EarlyFlow?.Sources ?? new List<QAEconomySource>()).Where(x => x != null).Select(x => Normalize(x.Path)) : Enumerable.Empty<string>())
                .Concat(plan?.Purpose == "EXPERIMENT" ? (plan.Experiment?.BasePlan?.EarlyFlow?.Sources ?? new List<QAEconomySource>())
                    .Concat(plan.Experiment?.BasePlan?.SourceReview?.Sources ?? new List<QAEconomySource>()).Where(x => x != null).Select(x => Normalize(x.Path)) : Enumerable.Empty<string>())
                .Concat((plan?.CoreGrowth?.Sources ?? new List<QAEconomySource>()).Select(x => Normalize(x.Path)))
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.Ordinal).ToList();
        }
        public static decimal CurrencyMaximum(QAEconomyCurrency currency)
        {
            if (currency?.StorageType == "Int32") return int.MaxValue;
            if (currency?.StorageType == "Int64") return long.MaxValue;
            return decimal.MaxValue;
        }
        static string Normalize(string path) => (path ?? "").Replace('\\', '/');
        static bool IsSynthetic(string kind) => kind == "ModelAssumption" || kind == "TestFixture";

        sealed class Inspection
        {
            readonly QAEconomySnapshot snapshot;
            readonly QAEconomyModelPlan plan;
            readonly IList<QAEconomySource> current;
            readonly QAEconomyModelReadiness result = new QAEconomyModelReadiness();
            readonly Dictionary<string, QAEconomyInput> inputs = new Dictionary<string, QAEconomyInput>(StringComparer.Ordinal);
            readonly Dictionary<string, QAEconomyCurrency> currencies = new Dictionary<string, QAEconomyCurrency>(StringComparer.Ordinal);
            readonly Dictionary<string, QAEconomyModelEvent> events = new Dictionary<string, QAEconomyModelEvent>(StringComparer.Ordinal);
            readonly HashSet<string> startingCurrencies = new HashSet<string>(StringComparer.Ordinal);
            bool toolPurpose, reviewPurpose, experimentPurpose;
            public Inspection(QAEconomySnapshot snapshot, QAEconomyModelPlan plan, IList<QAEconomySource> current)
            { this.snapshot = snapshot; this.plan = plan; this.current = current; }
            public QAEconomyModelReadiness Run()
            {
                if (snapshot == null) Add("SNAPSHOT_REQUIRED", "Snapshot", "스냅샷이 없습니다.");
                if (plan == null) Add("PLAN_REQUIRED", "Plan", "별도 모델 설정이 없습니다.");
                if (snapshot == null || plan == null) return result;
                result.OriginalDraftStatus = plan.OriginalDraftStatus;
                result.OriginalDraftReadiness = plan.OriginalDraftReadiness;
                toolPurpose = plan.Purpose == "MODEL_SELF_TEST" || plan.Purpose == "REFERENCE_SAMPLE";
                reviewPurpose = plan.Purpose == "SOURCE_REVIEW" || plan.Purpose == "EARLY_FLOW";
                experimentPurpose = plan.Purpose == "EXPERIMENT";
                if (!toolPurpose && !reviewPurpose && !experimentPurpose && plan.Purpose != "BASELINE_DRAFT") Add("PURPOSE_INVALID", "Purpose", "허용된 모델 목적이 아닙니다.");
                Required(plan.ModelId, "ModelId"); Required(plan.ScenarioId, "ScenarioId"); Required(plan.PurposeEvidence, "PurposeEvidence");
                Required(plan.Source, "Source"); Required(plan.ScenarioSource, "ScenarioSource"); Required(plan.Scope, "Scope");
                if (plan.SchemaVersion != 1 || plan.ModelVersion != "1") Add("MODEL_VERSION", "ModelVersion", "지원 모델 계약은 schema 1 / model 1입니다.");
                if (snapshot.SchemaVersion != 1) Add("SNAPSHOT_SCHEMA", "Snapshot.SchemaVersion", "05A schemaVersion 1이 필요합니다.");
                if (string.IsNullOrWhiteSpace(snapshot.SnapshotId) || string.IsNullOrWhiteSpace(snapshot.SourceFingerprint)
                    || plan.SnapshotId != snapshot.SnapshotId || plan.SnapshotFingerprint != snapshot.SourceFingerprint)
                    Add("SNAPSHOT_REFERENCE_MISMATCH", "SnapshotId", "고정된 스냅샷 ID/원천 지문이 선택 자료와 다릅니다.");
                if (!string.IsNullOrEmpty(snapshot.ContentHash) && snapshot.ContentHash != QAEconomyStore.ComputeContentHash(snapshot))
                    Add("SNAPSHOT_CONTENT_CHANGED", "Snapshot.ContentHash", "원본 스냅샷 내용 지문이 일치하지 않습니다.");
                if (plan.Assumptions == null || plan.Assumptions.Count == 0 || plan.Assumptions.Any(string.IsNullOrWhiteSpace))
                    Add("ASSUMPTIONS_REQUIRED", "Assumptions", "합성 시작 상태·사건·시간과 계산 정책의 명시적인 근거가 필요합니다.");
                if (!toolPurpose && !reviewPurpose && !experimentPurpose && (plan.OriginalDraftReadiness != "READY" || plan.OriginalDraftStatus != "DRAFT"))
                    Add("BASELINE_NOT_APPROVED", "OriginalDraftReadiness", "기존 초안은 준비·승인이 완료되지 않았습니다. 모델 검증용 준비와 실제 기준 승인은 별개입니다.");
                IndexInputs(snapshot.Inputs, "Snapshot.Inputs"); IndexInputs(plan.Inputs, "Plan.Inputs"); IndexCurrencies();
                result.RequiredInputIds = RequiredInputIds(snapshot, plan);
                var selected = new HashSet<string>(result.RequiredInputIds, StringComparer.Ordinal);
                foreach (var item in inputs.Values)
                    if (!selected.Contains(item.Id)) result.ExcludedInputs.Add(new QAEconomyModelExcludedInput { InputId = item.Id,
                        Reason = item.IsDebug ? "선택 시작 상태·사건·목표가 참조하지 않는 디버그 증분; 자동 포함 금지."
                        : "선택 시작 잔액·명시 사건·목표·시간 출력의 참조 경로 밖입니다. 광고/과금/영업 등 미사용 가정을 0으로 대체하지 않습니다." });
                foreach (var id in result.RequiredInputIds)
                {
                    QAEconomyInput input;
                    if (!inputs.TryGetValue(id, out input)) Add("REQUIRED_INPUT_MISSING", "Inputs[" + id + "]", "선택 범위에 필요한 입력이 없습니다.");
                    else InspectInput(input);
                }
                if (plan.Purpose == "REFERENCE_SAMPLE" && !inputs.Values.Any(x => selected.Contains(x.Id)
                    && (x.Provenance ?? new List<QAEconomyProvenance>()).Any(p => p != null && !IsSynthetic(p.EvidenceKind))))
                    Add("REFERENCE_SOURCE_REQUIRED", "Purpose", "가격 참조 예시에는 고정 스냅샷의 실제 원천 입력이 하나 이상 필요합니다. 전부 합성인 경우 독립 도구 검증 목적을 사용해야 합니다.");
                InspectStarts(); InspectTime(); InspectEvents(); InspectGoals(); InspectCurrentSources();
                result.Issues.AddRange(QAEconomyPolicyValidation.Validate(snapshot, plan));
                result.Issues.AddRange(QAEconomyCoreGrowth.Validate(snapshot, plan));
                if (plan.Purpose == "SOURCE_REVIEW") result.Issues.AddRange(QAEconomySourceReview.Validate(snapshot, plan));
                if (plan.Purpose == "EARLY_FLOW") result.Issues.AddRange(QAEconomyEarlyFlow.Validate(snapshot, plan));
                if (experimentPurpose) result.Issues.AddRange(QAEconomyExperiments.Validate(snapshot, plan));
                bool balanceIssue = result.Issues.Any(x => !x.Code.StartsWith("TIME_", StringComparison.Ordinal) && !x.Code.StartsWith("ORDER_", StringComparison.Ordinal));
                result.BalanceReady = !balanceIssue;
                result.ModelTimeReady = !result.Issues.Any(x => x.Code.StartsWith("TIME_", StringComparison.Ordinal) || x.Code.StartsWith("ORDER_", StringComparison.Ordinal));
                result.RealTimeReady = plan.EmitRealTime && !result.Issues.Any(x => x.Field == "RealSecondsPerTimeUnitInputId") && result.ModelTimeReady;
                result.CanRun = result.Issues.Count == 0;
                result.Status = !result.CanRun ? "NOT_READY" : experimentPurpose ? "EXPERIMENT_READY" : plan.Purpose == "MODEL_SELF_TEST" ? "MODEL_READY" : plan.Purpose == "REFERENCE_SAMPLE" ? "REFERENCE_READY" : reviewPurpose ? "SOURCE_REVIEW_READY" : "BASELINE_READY";
                return result;
            }
            void IndexInputs(List<QAEconomyInput> values, string field)
            {
                if (values == null) { Add("INPUT_COLLECTION", field, "입력 목록이 null입니다."); return; }
                foreach (var value in values)
                {
                    if (value == null || string.IsNullOrWhiteSpace(value.Id)) { Add("INPUT_ID", field, "입력의 안정적인 ID가 필요합니다."); continue; }
                    if (inputs.ContainsKey(value.Id)) Add("DUPLICATE_INPUT_ID", field, "입력 정의가 중복됩니다: " + value.Id + ". 원천을 같은 ID로 덮어쓰지 않습니다.");
                    else inputs.Add(value.Id, value);
                }
            }
            void IndexCurrencies()
            {
                if (snapshot.Currencies == null) { Add("CURRENCY_COLLECTION", "Snapshot.Currencies", "재화 목록이 없습니다."); return; }
                foreach (var currency in snapshot.Currencies)
                {
                    if (currency == null || string.IsNullOrWhiteSpace(currency.Id)) { Add("CURRENCY_ID", "Currencies", "재화 ID가 없습니다."); continue; }
                    if (currencies.ContainsKey(currency.Id)) Add("DUPLICATE_CURRENCY_ID", "Currencies", "재화 정의 중복: " + currency.Id);
                    else currencies.Add(currency.Id, currency);
                }
            }
            void InspectInput(QAEconomyInput input)
            {
                string field = "Inputs[" + input.Id + "]";
                if (input.IsDebug) Add("DEBUG_INPUT_EXCLUDED", field, "디버그 증분은 이 모델의 입력으로 허용되지 않습니다.");
                if (input.Value == null || input.Value.State != "Known" || !input.Value.Number.HasValue)
                { Add("REQUIRED_VALUE_UNRESOLVED", field, "선택 입력의 명시적 수치가 필요합니다. Missing/Unresolved/Conflict/NotApplicable을 0으로 채우지 않습니다."); return; }
                Required(input.Unit, field + ".Unit");
                decimal amount = input.Value.Number.Value;
                if (amount < 0) Add("AMOUNT_RANGE", field, "수입·가격·시작 잔액 입력은 비음수입니다. 지출 부호는 사건 종류가 정합니다.");
                if (!input.Value.DecimalPlaces.HasValue || input.Value.DecimalPlaces < 0 || input.Value.DecimalPlaces > 28)
                    Add("PRECISION_REQUIRED", field, "decimal 정밀도 0~28을 명시해야 합니다.");
                else if (decimal.Round(amount, input.Value.DecimalPlaces.Value) != amount) Add("AMOUNT_PRECISION", field, "명시 정밀도를 초과합니다. 자동 반올림하지 않습니다.");
                Provenance(input.Provenance, field);
                if (!toolPurpose && !reviewPurpose && !experimentPurpose) Approval(input.Approval, input.ApprovalEvidence, field);
                if (!string.IsNullOrWhiteSpace(input.CurrencyId))
                {
                    QAEconomyCurrency currency;
                    if (!currencies.TryGetValue(input.CurrencyId, out currency)) { Add("CURRENCY_MISSING", field, "재화가 정의되지 않았습니다."); return; }
                    InspectCurrency(currency);
                    if (input.Unit != currency.Unit) Add("UNIT_MISMATCH", field, "재화 단위가 다릅니다. 서로 다른 재화나 현금을 자동 환산하지 않습니다.");
                    if (currency.Precision >= 0 && currency.Precision <= 28 && decimal.Round(amount, currency.Precision.Value) != amount)
                        Add("CURRENCY_PRECISION", field, "재화 정밀도를 초과합니다.");
                    if (currency.MinimumUnit?.State == "Known" && currency.MinimumUnit.Number > 0 && amount % currency.MinimumUnit.Number.Value != 0)
                        Add("MINIMUM_UNIT", field, "재화 최소 단위의 배수가 아닙니다.");
                    if (amount > CurrencyMaximum(currency)) Add("AMOUNT_RANGE", field, "원천 저장형의 비음수 범위를 초과합니다.");
                }
            }
            readonly HashSet<string> inspectedCurrencies = new HashSet<string>(StringComparer.Ordinal);
            void InspectCurrency(QAEconomyCurrency currency)
            {
                if (!inspectedCurrencies.Add(currency.Id)) return;
                string field = "Currencies[" + currency.Id + "]";
                Required(currency.Unit, field + ".Unit"); Required(currency.OriginalId, field + ".OriginalId");
                if (!currency.Precision.HasValue || currency.Precision < 0 || currency.Precision > 28) Add("CURRENCY_PRECISION", field, "정밀도 0~28이 필요합니다.");
                if (currency.MinimumUnit?.State != "Known" || !currency.MinimumUnit.Number.HasValue || currency.MinimumUnit.Number <= 0)
                    Add("MINIMUM_UNIT", field, "양수 최소 단위의 확정 근거가 필요합니다.");
                else if (currency.Precision >= 0 && currency.Precision <= 28 && decimal.Round(currency.MinimumUnit.Number.Value, currency.Precision.Value) != currency.MinimumUnit.Number.Value)
                    Add("MINIMUM_UNIT_PRECISION", field, "최소 단위와 정밀도 계약이 다릅니다.");
                if (currency.StorageType != "Int32" && currency.StorageType != "Int64" && currency.StorageType != "Decimal")
                    Add("CURRENCY_RANGE_UNKNOWN", field, "지원하는 정확한 금액 저장 범위가 필요합니다.");
                if ((currency.StorageType == "Int32" || currency.StorageType == "Int64")
                    && (currency.Precision != 0 || (currency.MinimumUnit?.Number.HasValue == true && decimal.Truncate(currency.MinimumUnit.Number.Value) != currency.MinimumUnit.Number.Value)))
                    Add("INTEGER_CURRENCY_CONTRACT", field, "정수 저장형은 소수 정밀도/최소 단위를 지원하지 않습니다. decimal 계약과 혼용하지 않습니다.");
                Provenance(currency.Provenance, field);
                if (!toolPurpose && !reviewPurpose && !experimentPurpose) Approval(currency.Approval, currency.ApprovalEvidence, field);
            }
            void Provenance(List<QAEconomyProvenance> evidence, string field)
            {
                if (evidence == null || evidence.Count == 0) { Add("EVIDENCE_REQUIRED", field, "원천 또는 합성 가정의 근거가 없습니다."); return; }
                foreach (var item in evidence)
                {
                    if (item == null || string.IsNullOrWhiteSpace(item.SourcePath) || string.IsNullOrWhiteSpace(item.SourceSha256)
                        || string.IsNullOrWhiteSpace(item.Location) || string.IsNullOrWhiteSpace(item.ExtractedUtc) || string.IsNullOrWhiteSpace(item.EvidenceKind))
                    { Add("EVIDENCE_INCOMPLETE", field, "근거 경로·지문·위치·시점·종류가 필요합니다."); continue; }
                    if (plan.Purpose == "MODEL_SELF_TEST" && !IsSynthetic(item.EvidenceKind))
                        Add("SELF_TEST_SOURCE", field, "독립 합성 검증은 실제 게임 경제값을 포함하지 않습니다. 원천 가격은 참조 예시를 사용합니다.");
                    if (!IsSynthetic(item.EvidenceKind))
                    {
                        var source = snapshot.Sources?.FirstOrDefault(x => x != null && string.Equals(Normalize(x.Path), Normalize(item.SourcePath), StringComparison.OrdinalIgnoreCase));
                        if (source == null || source.Sha256 != item.SourceSha256 || source.Sha256 != source.AfterSha256 || !string.IsNullOrEmpty(source.Error))
                            Add("SOURCE_PROVENANCE_MISMATCH", field, "입력 근거 지문이 스냅샷 원천과 일치하지 않거나 안정적 읽기가 확인되지 않았습니다.");
                    }
                }
            }
            void InspectStarts()
            {
                if (plan.Starts == null || plan.Starts.Count == 0) { Add("STARTS_REQUIRED", "Starts", "사용 재화의 독립 시작 잔액을 명시해야 합니다."); return; }
                foreach (var start in plan.Starts)
                {
                    if (start == null || string.IsNullOrWhiteSpace(start.CurrencyId)) { Add("START_CURRENCY", "Starts", "시작 재화가 없습니다."); continue; }
                    if (!startingCurrencies.Add(start.CurrencyId)) Add("DUPLICATE_START", "Starts", "동일 재화 시작 잔액이 중복됩니다.");
                    MatchCurrency(start.InputId, start.CurrencyId, "Starts");
                }
                StringSet(plan.InitialOwned, "InitialOwned"); StringSet(plan.InitialUnlocks, "InitialUnlocks"); StringSet(plan.IncludedEventIds, "IncludedEventIds");
            }
            void InspectTime()
            {
                if (!plan.StartTime.HasValue || !plan.EndTime.HasValue || plan.StartTime < 0 || plan.EndTime < plan.StartTime)
                    Add("TIME_RANGE", "Time", "비음수 시작·종료와 종료≥시작을 명시해야 합니다.");
                if (!(new[] { "ModelSecond", "GameSecond", "RealSecond", "RealMinute", "Business", "Session", "CalendarDay", "CalendarWeek" }).Contains(plan.TimeUnit))
                    Add("TIME_UNIT", "TimeUnit", "확인되지 않은 시간축입니다. 모델초·게임초·현실시간·세션을 자동 환산하지 않습니다.");
                if (plan.Boundaries != "InclusiveStartAndEnd") Add("TIME_BOUNDARY", "Boundaries", "V1은 시작 목표 검사 후 시작 사건 처리, 종료 사건 포함 계약입니다.");
                if (plan.MaxEvents < 1 || plan.MaxEvents > 1000) Add("EVENT_CAP", "MaxEvents", "이번 실행은 최대 1,000개 처리 사건이어야 합니다.");
                if (plan.MaxWallTimeSeconds <= 0 || plan.MaxWallTimeSeconds > 10) Add("WALL_TIME_CAP", "MaxWallTimeSeconds", "실시간 상한은 0초 초과 10초 이하여야 합니다.");
                if (plan.EmitRealTime)
                {
                    QAEconomyInput conversion;
                    if (string.IsNullOrWhiteSpace(plan.RealSecondsPerTimeUnitInputId) || !inputs.TryGetValue(plan.RealSecondsPerTimeUnitInputId, out conversion)
                        || conversion.Value?.State != "Known" || !conversion.Value.Number.HasValue || conversion.Value.Number <= 0
                        || conversion.Unit != "RealSecond" || conversion.TimeBasis != plan.TimeUnit || conversion.Category != "Conversion")
                        Add("TIME_CONVERSION_REQUIRED", "RealSecondsPerTimeUnitInputId", "현실 소요일 출력에는 시간축 단위당 현실초의 양수 변환 근거가 필요합니다.");
                }
            }
            void InspectEvents()
            {
                if (plan.Events == null || plan.Deliveries == null) { Add("EVENT_COLLECTION", "Events", "사건 정의와 전달 목록을 각각 명시해야 합니다."); return; }
                if ((long)plan.Events.Count + plan.Deliveries.Count > 1000) Add("DEFINITION_CAP", "Events", "작은 도구 모델의 사건/전달 정의는 합계 1,000개 이하입니다. 반복 회수는 별개입니다.");
                foreach (var e in plan.Events)
                {
                    if (e == null || string.IsNullOrWhiteSpace(e.Id)) { Add("EVENT_ID", "Events", "사건 ID가 없습니다."); continue; }
                    string field = "Events[" + e.Id + "]";
                    if (events.ContainsKey(e.Id)) { Add("DUPLICATE_EVENT_DEFINITION", field, "사건 정의 ID가 중복됩니다. 재전달은 Deliveries에 별도로 기록해야 합니다."); continue; }
                    events.Add(e.Id, e);
                    Required(e.Scope, field + ".Scope");
                    if (e.Kind != "Income" && e.Kind != "Purchase" && e.Kind != "Unlock" && !(e.Kind == "PlannedIncome" && plan.CoreGrowth != null)) Add("EVENT_KIND", field, "단발/반복 수입, 구매, 비용이 분리된 해금만 지원합니다.");
                    MatchCurrency(e.AmountInputId, e.CurrencyId, field);
                    if (!string.IsNullOrWhiteSpace(e.RequiresBalanceInputId)) MatchCurrency(e.RequiresBalanceInputId, e.CurrencyId, field + ".RequiresBalanceInputId");
                    if (!startingCurrencies.Contains(e.CurrencyId ?? "")) Add("START_CURRENCY_MISSING", field, "해당 재화의 명시 시작 잔액이 필요합니다.");
                    if (!e.Time.HasValue || e.Time < 0) Add("TIME_EVENT", field, "사건 시각을 명시해야 합니다.");
                    if (!e.Order.HasValue) Add("ORDER_REQUIRED", field, "동시 사건의 안정적인 처리 순서를 명시해야 합니다.");
                    if (e.RepeatCount < 1 || (e.RepeatCount > 1 && (!e.RepeatInterval.HasValue || e.RepeatInterval <= 0)))
                        Add("TIME_REPEAT", field, "반복 회수는 양수이며 반복 간격은 시간 진행이 있는 양수여야 합니다.");
                    if (e.RepeatInterval.HasValue && e.RepeatInterval <= 0) Add("TIME_REPEAT", field, "명시된 반복 간격은 양수여야 합니다.");
                    if (e.Time.HasValue && e.RepeatInterval.HasValue && e.RepeatCount > 0)
                        try { checked { decimal last = e.Time.Value + e.RepeatInterval.Value * (e.RepeatCount - 1); if (last < e.Time.Value) Add("TIME_REPEAT", field, "반복 종료가 시작보다 빠릅니다."); } }
                        catch (OverflowException) { Add("TIME_OVERFLOW", field, "반복 종료 시각 계산이 decimal 범위를 넘습니다."); }
                    if (e.Kind == "Purchase" && string.IsNullOrWhiteSpace(e.OwnedId)) Add("PURCHASE_TARGET", field, "구매 완료 보유 대상을 명시해야 합니다.");
                    if (e.Kind == "Unlock" && string.IsNullOrWhiteSpace(e.UnlockId)) Add("UNLOCK_TARGET", field, "해금 완료 대상을 명시해야 합니다.");
                    QAEconomyInput amount;
                    if (inputs.TryGetValue(e.AmountInputId ?? "", out amount) && amount.Value?.State == "Known" && amount.Value.Number == 0
                        && e.Kind != "Income" && e.Kind != "PlannedIncome" && !e.AllowFree) Add("FREE_CONTRACT_REQUIRED", field, "가격 0 구매/해금은 무료 허용 계약을 명시해야 합니다.");
                    if ((plan.IncludedEventIds ?? new List<string>()).Contains(e.Id) || (plan.IncludedEventIds ?? new List<string>()).Contains(e.AmountInputId))
                        Add("START_EVENT_DOUBLE_COUNT", field, "시작 상태에 이미 반영된 사건을 이후 사건으로 다시 정의했습니다.");
                    StringSet(e.RequiresOwned, field + ".RequiresOwned"); StringSet(e.RequiresUnlock, field + ".RequiresUnlock");
                }
                var deliveryIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var d in plan.Deliveries)
                {
                    if (d == null || string.IsNullOrWhiteSpace(d.Id)) { Add("DELIVERY_ID", "Deliveries", "전달 ID가 필요합니다."); continue; }
                    string field = "Deliveries[" + d.Id + "]";
                    if (!deliveryIds.Add(d.Id)) Add("DUPLICATE_DELIVERY_ID", field, "전달 기록 ID가 중복됩니다.");
                    QAEconomyModelEvent e;
                    if (!events.TryGetValue(d.EventId ?? "", out e)) Add("DELIVERY_EVENT_MISSING", field, "재전달할 사건 정의가 없습니다.");
                    else
                    {
                        if (d.Occurrence < 1 || d.Occurrence > e.RepeatCount) Add("DELIVERY_OCCURRENCE", field, "재전달 발생 회차가 정의 범위 밖입니다.");
                        if (!string.IsNullOrWhiteSpace(d.OverrideAmountInputId)) MatchCurrency(d.OverrideAmountInputId, e.CurrencyId, field);
                    }
                    if (!d.Time.HasValue || d.Time < 0) Add("TIME_DELIVERY", field, "전달 시각이 없습니다.");
                    if (!d.Order.HasValue) Add("ORDER_REQUIRED", field, "전달 처리 순서를 명시해야 합니다.");
                }
                InspectOrder();
            }
            void InspectOrder()
            {
                // An explicit global rank also resolves repeat collisions without expanding a large queue.
                // Equal ranks are accepted only where their possible schedule ranges cannot overlap.
                var ranges = new List<Tuple<int, decimal, decimal, string>>();
                foreach (var e in events.Values)
                {
                    if (!e.Order.HasValue || !e.Time.HasValue || e.RepeatCount < 1) continue;
                    try { decimal last = checked(e.Time.Value + (e.RepeatInterval ?? 0) * (e.RepeatCount - 1)); ranges.Add(Tuple.Create(e.Order.Value, e.Time.Value, last, e.Id)); }
                    catch (OverflowException) { }
                }
                foreach (var d in plan.Deliveries.Where(x => x != null && x.Order.HasValue && x.Time.HasValue)) ranges.Add(Tuple.Create(d.Order.Value, d.Time.Value, d.Time.Value, d.Id));
                for (int i = 0; i < ranges.Count; i++)
                    for (int j = i + 1; j < ranges.Count; j++)
                        if (ranges[i].Item1 == ranges[j].Item1 && ranges[i].Item2 <= ranges[j].Item3 && ranges[j].Item2 <= ranges[i].Item3)
                            Add("ORDER_AMBIGUOUS", "Events.Order", "같은 순위의 일정 범위가 겹칩니다: " + ranges[i].Item4 + ", " + ranges[j].Item4 + ". 서로 다른 명시 순위를 지정해야 합니다.");
            }
            void InspectGoals()
            {
                if (plan.Goals == null) { Add("GOAL_COLLECTION", "Goals", "목표 목록을 명시해야 합니다."); return; }
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var goal in plan.Goals)
                {
                    if (goal == null || string.IsNullOrWhiteSpace(goal.Id)) { Add("GOAL_ID", "Goals", "목표 ID가 없습니다."); continue; }
                    if (!ids.Add(goal.Id)) Add("DUPLICATE_GOAL_ID", "Goals", "목표 ID가 중복됩니다.");
                    if (goal.Kind == "Balance")
                    {
                        MatchCurrency(goal.AmountInputId, goal.CurrencyId, "Goals[" + goal.Id + "]");
                        if (!startingCurrencies.Contains(goal.CurrencyId ?? "")) Add("GOAL_CURRENCY", "Goals", "목표 재화의 시작 상태가 없습니다.");
                    }
                    else if (goal.Kind == "Owned" || goal.Kind == "Unlocked" || (goal.Kind == "PurchaseEligible" && plan.CoreGrowth != null)) Required(goal.TargetId, "Goals[" + goal.Id + "].TargetId");
                    else Add("GOAL_KIND", "Goals", "잔액 확보·실제 보유·해금 목표를 구분해야 합니다.");
                }
            }
            void InspectCurrentSources()
            {
                foreach (string path in RequiredSourcePaths(snapshot, plan))
                {
                    var old = snapshot.Sources?.FirstOrDefault(x => x != null && string.Equals(Normalize(x.Path), path, StringComparison.OrdinalIgnoreCase));
                    var now = current?.FirstOrDefault(x => x != null && string.Equals(Normalize(x.Path), path, StringComparison.OrdinalIgnoreCase));
                    bool historical = experimentPurpose && plan.Experiment?.HistoricalSnapshot == true;
                    if (old == null || now == null || (!historical && now.Sha256 != old.Sha256) || now.Sha256 != now.AfterSha256 || !string.IsNullOrEmpty(now.Error)
                        || string.IsNullOrWhiteSpace(old.Sha256) || old.Sha256 != old.AfterSha256 || !string.IsNullOrEmpty(old.Error))
                        Add("REFERENCE_CURRENT_SOURCE_UNCONFIRMED", "Sources[" + path + "]", "고정 과거 원천과 현재 원본의 대응이 미확인/불일치입니다. 참조 모델만 보류하며 현재 값으로 조용히 바꾸지 않습니다.");
                }
            }
            void MatchCurrency(string id, string currency, string field)
            {
                QAEconomyInput input;
                if (string.IsNullOrWhiteSpace(id) || !inputs.TryGetValue(id, out input)) { Add("REQUIRED_INPUT_MISSING", field, "금액 입력이 없습니다."); return; }
                if (string.IsNullOrWhiteSpace(currency) || currency != input.CurrencyId) Add("CURRENCY_MISMATCH", field, "선택 금액과 사건/목표의 재화가 일치하지 않습니다.");
            }
            void StringSet(List<string> values, string field)
            {
                if (values == null || values.Any(string.IsNullOrWhiteSpace)) { Add("IDENTIFIER_LIST", field, "명시적 식별자 목록이 필요합니다."); return; }
                if (values.Distinct(StringComparer.Ordinal).Count() != values.Count) Add("DUPLICATE_IDENTIFIER", field, "정의 목록의 식별자가 중복됩니다.");
            }
            void Approval(string state, string evidence, string field)
            { if ((state != "Approved" && state != "NotRequired") || string.IsNullOrWhiteSpace(evidence)) Add("BASELINE_APPROVAL_REQUIRED", field, "실제 경제 기준 입력의 승인 근거가 없습니다."); }
            void Required(string value, string field) { if (string.IsNullOrWhiteSpace(value)) Add("FIELD_REQUIRED", field, "필수 모델 식별·범위·근거가 없습니다."); }
            void Add(string code, string field, string message) { result.Issues.Add(new QAEconomyModelProblem { Code = code, Field = field, Message = message }); }
        }
    }
}
#endif
