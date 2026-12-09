#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomyExperimentContext
    {
        public string Version = "1", Description, Objective, SnapshotContentHash, SnapshotCreatedUtc, BasePlanHash;
        public bool HistoricalSnapshot;
        public QAEconomyModelPlan BasePlan;
        public List<QAEconomyExperimentOverride> Overrides = new List<QAEconomyExperimentOverride>();
        public List<string> Exclusions = new List<string>();
    }
    [Serializable] public sealed class QAEconomyExperimentOverride
    {
        public string InputId, EffectiveInputId, ProductId, Unit, CurrencyId, Reason;
        public decimal? SourceValue;
        public decimal Value;
        public int? ScenarioRevision;
        public List<string> EventIds = new List<string>();
        public List<QAEconomyProvenance> SourceProvenance = new List<QAEconomyProvenance>();
    }
    public sealed class QAEconomyExperimentCandidate
    { public QAEconomySnapshot Snapshot; public QAEconomyModelPlan Plan; }

    // Scenario editing only. The common model engine validates and calculates the effective plan.
    public static class QAEconomyExperiments
    {
        public const string RelativeOutputRoot = "Logs/QAMachineDevelopment/Expansion/05_Economy/05I_ScenarioWorkbench";
        public const string Policy = "05I experiment: fixed snapshot and current model-v1 engine; explicit nonnegative inputs, separated currencies, ModelSecond, no production calls, no release/economic approval or automatic retry. Fixed income does not model purchase effects.";
        public static QAEconomyModelPlan Create(QAEconomySnapshot snapshot, QAEconomyModelPlan basePlan, string name, string description, bool historical = false)
        {
            if (snapshot == null || basePlan == null) throw new ArgumentException("고정 스냅샷과 기존 모델이 필요합니다.");
            if (basePlan.Purpose == "EXPERIMENT")
            {
                var existing = Duplicate(basePlan, name, description); existing.Experiment.HistoricalSnapshot = historical; return existing;
            }
            if (string.IsNullOrWhiteSpace(snapshot.ContentHash) || snapshot.ContentHash != QAEconomyStore.ComputeContentHash(snapshot))
                throw new ArgumentException("스냅샷의 확정 내용 지문이 없거나 다릅니다.");
            var plan = QAEconomyModelEngine.Copy(basePlan); var original = QAEconomyModelEngine.Copy(basePlan);
            plan.ModelId = "experiment-" + Guid.NewGuid().ToString("N"); plan.ScenarioId = plan.ModelId + "-scenario";
            plan.Revision = 1; plan.ParentRevisionId = basePlan.RevisionId; plan.RevisionId = null;
            plan.Name = name; plan.Purpose = "EXPERIMENT"; plan.PurposeEvidence = Policy;
            plan.ScenarioSource = "EXPERIMENT_FROM:" + basePlan.ModelId + ":" + basePlan.RevisionId;
            plan.Experiment = new QAEconomyExperimentContext { BasePlan = original,
                BasePlanHash = QAEconomyModelEngine.ComputeInputHash(snapshot, original), Description = description, Objective = description,
                HistoricalSnapshot = historical, SnapshotContentHash = snapshot.ContentHash, SnapshotCreatedUtc = snapshot.CreatedUtc,
                Exclusions = new List<string> { "실계정·서버 저장·광고·결제·장기 플레이·가챠·경제 적정성은 제외", "05H 관찰은 선택 준비/Skip/저장 경로만 확인; 이후 영업 검증 근거로 사용하지 않음", "수입은 명시 사건만 적용; 구매 효과는 고정 수입에 자동 반영하지 않음" } };
            if(plan.CoreGrowth != null)
            {
                plan.Experiment.Exclusions.RemoveAll(x => x.StartsWith("수입은 명시 사건", StringComparison.Ordinal));
                plan.Experiment.Exclusions.Add("06C는 선택 정산 산식과 구매 소유 평점/다음 자격을 연결. 소유만의 구매는 장착·수입계수를 바꾸지 않음; 실제 관찰은 별도 증거.");
            }
            plan.Assumptions.Add(Policy);
            plan.Assumptions.Add("실험의 시작 잔액/소유/해금은 기준 모델을 복사함. 이미 반영한 지급은 이후 수입으로 중복 추가하지 않음.");
            return plan;
        }
        public static QAEconomyModelPlan Duplicate(QAEconomyModelPlan plan, string name, string description)
        {
            Require(plan); var copy = QAEconomyModelEngine.Copy(plan);
            copy.ParentRevisionId = plan.RevisionId ?? plan.ParentRevisionId; copy.RevisionId = null; copy.Revision = 1;
            copy.ModelId = "experiment-" + Guid.NewGuid().ToString("N"); copy.ScenarioId = copy.ModelId + "-scenario";
            copy.Name = name; copy.Experiment.Description = description; copy.Experiment.Objective = description;
            foreach (var change in copy.Experiment.Overrides) change.ScenarioRevision = copy.Revision;
            return copy;
        }
        public static QAEconomyInput AddAssumption(QAEconomyModelPlan plan, string name, string currency, string unit, decimal amount, string reason, string category = "ModelAssumption")
        {
            Require(plan); if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("수치와 반복 행동 가정의 설명이 필요합니다.");
            var input = QAEconomyModelExamples.Amount("experiment.input." + Guid.NewGuid().ToString("N"), currency, unit, amount, Precision(amount));
            input.Name = name; input.Category = category; input.Condition = reason; input.ApprovalEvidence = "명시 실험 가정; 출시 승인 아님";
            input.Provenance = new List<QAEconomyProvenance> { AssumptionEvidence(plan, input.Id, reason) }; plan.Inputs.Add(input); return input;
        }
        public static void Override(QAEconomySnapshot snapshot, QAEconomyModelPlan plan, string inputId, decimal amount, string reason)
        {
            Require(plan); if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("변경 이유가 필요합니다.");
            var existing = plan.Experiment.Overrides.FirstOrDefault(x => x.InputId == inputId || x.EffectiveInputId == inputId);
            string originalId = existing?.InputId ?? inputId;
            var original = SourceInput(snapshot, plan, originalId);
            if (original == null)
            {
                var assumption = plan.Inputs.SingleOrDefault(x => x.Id == originalId);
                if (assumption == null || assumption.Provenance.Any(x => x.EvidenceKind != "ModelAssumption")) throw new ArgumentException("변경 대상 입력이 없습니다.");
                original = QAEconomyModelEngine.Copy(assumption);
            }
            var products = PurchaseTargets(plan).Where(x => x.Kind == "Purchase" && (x.AmountInputId == originalId || x.AmountInputId == existing?.EffectiveInputId))
                .Select(x => x.OwnedId).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray();
            if (products.Length > 1) throw new ArgumentException("서로 다른 상품이 입력을 공유합니다. 상품별 별도 금액 입력을 먼저 지정하십시오.");
            string product = products.SingleOrDefault();
            if (product != null && PurchaseTargets(plan).Any(x => x.Kind == "Purchase" && x.OwnedId == product && x.CurrencyId != original.CurrencyId))
                throw new ArgumentException("동일 상품의 통화 계약이 다릅니다.");
            var effective = existing == null ? QAEconomyModelEngine.Copy(original) : plan.Inputs.Single(x => x.Id == existing.EffectiveInputId);
            if (existing == null)
            {
                effective.Id = "experiment.override." + Guid.NewGuid().ToString("N"); plan.Inputs.Add(effective);
                existing = new QAEconomyExperimentOverride { InputId = originalId, EffectiveInputId = effective.Id, ProductId = product,
                    SourceValue = original.Value?.Number, Unit = original.Unit, CurrencyId = original.CurrencyId,
                    SourceProvenance = QAEconomyModelEngine.Copy(original.Provenance) };
                plan.Experiment.Overrides.Add(existing);
            }
            effective.Value = QAEconomyValue.Known(amount, amount.ToString(CultureInfo.InvariantCulture), Precision(amount));
            effective.Category = "ExperimentOverride"; effective.Condition = reason;
            effective.Provenance = new List<QAEconomyProvenance> { AssumptionEvidence(plan, effective.Id, reason) };
            effective.References = new List<string>(); effective.Approval = "NotRequired"; effective.ApprovalEvidence = "실험 변경; 원천 승인 아님";
            existing.Value = amount; existing.Reason = reason; existing.ScenarioRevision = plan.Revision;
            string from = originalId, to = effective.Id;
            foreach (var e in plan.Events)
            {
                bool selected = product == null ? e.AmountInputId == from || e.AmountInputId == to : e.Kind == "Purchase" && e.OwnedId == product;
                if (selected)
                {
                    if (e.CurrencyId != original.CurrencyId) throw new ArgumentException("동일 상품의 통화 계약이 다릅니다.");
                    e.AmountInputId = to;
                }
                if (e.RequiresBalanceInputId == from) e.RequiresBalanceInputId = to;
            }
            foreach (var s in plan.Starts) if (s.InputId == from) s.InputId = to;
            foreach (var g in plan.Goals) if (g.AmountInputId == from) g.AmountInputId = to;
            foreach (var d in plan.Deliveries) if (d.OverrideAmountInputId == from) d.OverrideAmountInputId = to;
            RemapPolicyInputs(plan.Policies, from, to);
            QAEconomyCoreGrowth.Remap(plan.CoreGrowth, from, to);
            existing.EventIds = plan.Events.Where(x => x.AmountInputId == to).Select(x => x.Id).ToList();
        }
        public static void Reset(QAEconomyModelPlan plan, string inputId)
        {
            Require(plan); var change = plan.Experiment.Overrides.FirstOrDefault(x => x.InputId == inputId || x.EffectiveInputId == inputId);
            if (change == null) return;
            foreach (var e in plan.Events)
            { if (e.AmountInputId == change.EffectiveInputId) e.AmountInputId = plan.Experiment.BasePlan.Events.FirstOrDefault(x => x.Id == e.Id)?.AmountInputId ?? change.InputId;
                if (e.RequiresBalanceInputId == change.EffectiveInputId) e.RequiresBalanceInputId = change.InputId; }
            foreach (var s in plan.Starts) if (s.InputId == change.EffectiveInputId) s.InputId = change.InputId;
            foreach (var g in plan.Goals) if (g.AmountInputId == change.EffectiveInputId) g.AmountInputId = change.InputId;
            foreach (var d in plan.Deliveries) if (d.OverrideAmountInputId == change.EffectiveInputId) d.OverrideAmountInputId = change.InputId;
            RemapPolicyInputs(plan.Policies, change.EffectiveInputId, change.InputId);
            QAEconomyCoreGrowth.Remap(plan.CoreGrowth, change.EffectiveInputId, change.InputId);
            plan.Inputs.RemoveAll(x => x.Id == change.EffectiveInputId); plan.Experiment.Overrides.Remove(change);
        }
        public static List<string> DescribeChanges(QAEconomyModelPlan plan)
        {
            var result = new List<string>(); if (plan?.Experiment?.BasePlan == null) return result;
            var before = JObject.FromObject(plan.Experiment.BasePlan); var after = JObject.FromObject(plan);
            foreach (string field in new[] { "Starts", "InitialOwned", "InitialUnlocks", "IncludedEventIds", "StartTime", "EndTime", "TimeUnit", "Events", "Deliveries", "Goals", "Assumptions", "Policies", "CoreGrowth" })
                if (!JToken.DeepEquals(before[field], after[field])) result.Add(field + ": 기준 모델과 다른 명시 실험 조건");
            if (plan.Experiment.Overrides.Any(x => plan.Starts.Any(s => s.InputId == x.EffectiveInputId))
                && JToken.DeepEquals(before["InitialOwned"], after["InitialOwned"]) && JToken.DeepEquals(before["InitialUnlocks"], after["InitialUnlocks"]))
                result.Add("초기 잔액 직접 변경; 초기 보유·해금은 기준 상태 유지. 튜토리얼 지급 재계산 또는 추가 수입이 아님.");
            return result;
        }
        public static QAEconomyExperimentCandidate CreateSyntheticExample()
        {
            var snapshot = QAEconomyModelExamples.CreateSelfTestSnapshot(); var basis = QAEconomyModelExamples.CreateSelfTestPlan(snapshot);
            basis.Inputs.Single(x => x.Id == "model.start.Gold").Value = QAEconomyValue.Known(1000, "1000");
            basis.Inputs.Single(x => x.Id == "model.income.Gold").Value = QAEconomyValue.Known(200, "200");
            basis.Inputs.Single(x => x.Id == "model.price.item").Value = QAEconomyValue.Known(500, "500");
            basis.Name = "합성 도구 사례 1000 + 200 - 500"; basis.Assumptions = new List<string> { Policy, "독립 고정 사례: 1000 + 200 - 500 = 700 Gold. 실제 가격 권고 아님." };
            return new QAEconomyExperimentCandidate { Snapshot = snapshot, Plan = Create(snapshot, basis, "합성 기준안", "가격·지급량 비교 도구 정확성 확인") };
        }
        public static QAEconomyExperimentCandidate CreateEarlyExample(string root)
        {
            var candidate = QAEconomyEarlyFlow.CreateCandidate(root);
            var plan = Create(candidate.Snapshot, candidate.Plan, "초기 무과금 흐름 실험", "05C/D 준비·Skip 이후 시작, 명시된 초기 구매 순서의 모델 실험");
            plan.Assumptions.Add("Gold 5000/STAFF11·FOOD01 및 명시 초기 보유·해금은 시작 상태에 반영됨. 5000 지급 수입은 다시 추가하지 않음.");
            plan.Assumptions.Add("정산100·팁50은 기존 선택 조건일 뿐 자동 반복하지 않음. 반복하려면 횟수·간격·이유를 명시. 구매 효과는 고정 수입에 반영하지 않음.");
            return new QAEconomyExperimentCandidate { Snapshot = candidate.Snapshot, Plan = plan };
        }
        public static List<QAEconomyModelProblem> Validate(QAEconomySnapshot snapshot, QAEconomyModelPlan plan)
        {
            try { return Inspect(snapshot, plan); }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is NullReferenceException)
            { return new List<QAEconomyModelProblem> { new QAEconomyModelProblem { Code="EXPERIMENT_INVALID_INPUT", Field="Experiment", Message="실험 참조/목록이 불완전합니다: " + e.Message } }; }
        }
        static List<QAEconomyModelProblem> Inspect(QAEconomySnapshot snapshot, QAEconomyModelPlan plan)
        {
            var issues = new List<QAEconomyModelProblem>(); Action<string,string> add = (code,message) => issues.Add(new QAEconomyModelProblem { Code=code, Field="Experiment", Message=message });
            var c = plan.Experiment;
            if (c == null || c.BasePlan == null || c.Version != "1") { add("EXPERIMENT_CONTEXT", "불변 기준 모델/실험 버전이 없습니다."); return issues; }
            if (string.IsNullOrWhiteSpace(c.Description) || string.IsNullOrWhiteSpace(c.Objective) || string.IsNullOrWhiteSpace(plan.Name)) add("EXPERIMENT_PURPOSE", "이름·설명·실험 목적이 필요합니다.");
            if (string.IsNullOrWhiteSpace(snapshot.ContentHash) || c.SnapshotContentHash != snapshot.ContentHash || snapshot.ContentHash != QAEconomyStore.ComputeContentHash(snapshot)
                || c.BasePlan.SnapshotId != snapshot.SnapshotId || c.BasePlan.SnapshotFingerprint != snapshot.SourceFingerprint
                || c.BasePlanHash != QAEconomyModelEngine.ComputeInputHash(snapshot, c.BasePlan)) add("EXPERIMENT_BASE_INTEGRITY", "고정 스냅샷·기준 모델 내용/참조 지문이 다릅니다.");
            if (c.Exclusions == null || c.Exclusions.Count == 0) add("EXPERIMENT_EXCLUSIONS", "미사용 광고/과금/성장 범위의 제외 이유가 필요합니다.");
            if (c.Overrides == null) { add("EXPERIMENT_OVERRIDES", "변경 목록이 없습니다."); return issues; }
            foreach (var original in c.BasePlan.Inputs ?? new List<QAEconomyInput>())
            {
                var now = plan.Inputs?.SingleOrDefault(x => x.Id == original.Id);
                if (!Same(original, now)) add("EXPERIMENT_SOURCE_INPUT_CHANGED", "기준 입력 직접 수정 금지: " + original.Id);
            }
            foreach (var change in c.Overrides)
            {
                var original = SourceInput(snapshot, plan, change.InputId) ?? plan.Inputs?.FirstOrDefault(x => x.Id == change.InputId);
                var effective = plan.Inputs?.SingleOrDefault(x => x.Id == change.EffectiveInputId);
                if (original == null || effective == null || string.IsNullOrWhiteSpace(change.Reason) || change.EffectiveInputId == change.InputId
                    || original.Value?.Number != change.SourceValue || original.Unit != change.Unit || original.CurrencyId != change.CurrencyId
                    || !Same(original.Provenance, change.SourceProvenance) || effective.Value?.Number != change.Value
                    || effective.Unit != change.Unit || effective.CurrencyId != change.CurrencyId || change.ScenarioRevision != plan.Revision)
                    add("EXPERIMENT_OVERRIDE_CONTRACT", "원천값·단위·출처·변경값·이유·버전 대응이 다릅니다: " + change.InputId);
                if (change.ProductId != null && PurchaseTargets(plan).Where(x => x.Kind == "Purchase" && x.OwnedId == change.ProductId).Any(x => x.AmountInputId != change.EffectiveInputId))
                    add("EXPERIMENT_PRODUCT_PRICE", "동일 상품 사건의 실험 가격이 일관되지 않습니다: " + change.ProductId);
                if (change.ProductId != null && plan.Events.Any(x => x.AmountInputId == change.EffectiveInputId && (x.Kind != "Purchase" || x.OwnedId != change.ProductId)))
                    add("EXPERIMENT_PRODUCT_PRICE", "상품 가격 변경이 관계없는 사건에 연결되었습니다.");
                if (change.SourceProvenance == null || change.SourceProvenance.Count == 0) add("EXPERIMENT_SOURCE_EVIDENCE", "변경 전 입력의 출처가 없습니다.");
                foreach (var evidence in change.SourceProvenance ?? new List<QAEconomyProvenance>())
                {
                    if (evidence == null || string.IsNullOrWhiteSpace(evidence.SourcePath) || string.IsNullOrWhiteSpace(evidence.SourceSha256)
                        || string.IsNullOrWhiteSpace(evidence.Location) || string.IsNullOrWhiteSpace(evidence.ExtractedUtc) || string.IsNullOrWhiteSpace(evidence.EvidenceKind))
                    { add("EXPERIMENT_SOURCE_EVIDENCE", "변경 전 입력 출처 필드가 불완전합니다."); continue; }
                    if (evidence.EvidenceKind == "ModelAssumption" || evidence.EvidenceKind == "TestFixture") continue;
                    var source = snapshot.Sources.FirstOrDefault(x => string.Equals(x.Path.Replace('\\','/'), evidence.SourcePath.Replace('\\','/'), StringComparison.OrdinalIgnoreCase));
                    if (source == null || source.Sha256 != evidence.SourceSha256 || source.Sha256 != source.AfterSha256 || !string.IsNullOrEmpty(source.Error))
                        add("EXPERIMENT_SOURCE_EVIDENCE", "변경 전 입력 출처가 고정 스냅샷 원천과 다릅니다.");
                }
                if (!change.EventIds.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(plan.Events.Where(x => x.AmountInputId == change.EffectiveInputId).Select(x => x.Id).OrderBy(x => x, StringComparer.Ordinal)))
                    add("EXPERIMENT_OVERRIDE_EVENT_LINK", "변경 목록과 실제 대상 사건 ID가 다릅니다.");
                if (plan.Events.Any(x => x.AmountInputId == change.EffectiveInputId) && plan.IncludedEventIds.Contains(change.InputId))
                    add("START_EVENT_DOUBLE_COUNT", "이미 시작에 반영된 원천 입력을 변경 ID로 다시 지급할 수 없습니다.");
            }
            if (c.Overrides.Select(x => x.InputId).Distinct(StringComparer.Ordinal).Count() != c.Overrides.Count
                || c.Overrides.Select(x => x.EffectiveInputId).Distinct(StringComparer.Ordinal).Count() != c.Overrides.Count) add("EXPERIMENT_OVERRIDE_DUPLICATE", "중복 변경 ID입니다.");
            Func<string,string> originalId = id => c.Overrides.FirstOrDefault(x => x.EffectiveInputId == id)?.InputId ?? id;
            var starting = new HashSet<string>(plan.Starts.Select(x => originalId(x.InputId)), StringComparer.Ordinal);
            if (plan.Events.Any(x => x.Kind == "Income" && starting.Contains(originalId(x.AmountInputId))))
                add("START_EVENT_DOUBLE_COUNT", "시작 잔액 입력을 이후 수입으로 다시 지급할 수 없습니다. 별도 금액·행동 가정을 작성하십시오.");
            return issues;
        }
        static QAEconomyInput SourceInput(QAEconomySnapshot snapshot, QAEconomyModelPlan plan, string id)
            => (snapshot?.Inputs ?? new List<QAEconomyInput>()).Concat(plan.Experiment.BasePlan.Inputs ?? new List<QAEconomyInput>()).SingleOrDefault(x => x.Id == id);
        static IEnumerable<QAEconomyModelEvent> PurchaseTargets(QAEconomyModelPlan plan)
            => (plan.Events ?? new List<QAEconomyModelEvent>()).Concat(plan.Policies?.Purchase?.Target == null ? Enumerable.Empty<QAEconomyModelEvent>() : new[] { plan.Policies.Purchase.Target });
        static void RemapPolicyInputs(QAEconomyPolicyConfiguration policy, string from, string to)
        {
            if (policy == null) return;
            var target = policy.Purchase?.Target;
            if (target != null) { if (target.AmountInputId == from) target.AmountInputId = to; if (target.RequiresBalanceInputId == from) target.RequiresBalanceInputId = to; }
            if (policy.Advertisement != null)
            {
                if (policy.Advertisement.RewardAmountInputId == from) policy.Advertisement.RewardAmountInputId = to;
                foreach (var d in policy.Advertisement.Deliveries ?? new List<QAEconomyAdDelivery>()) if (d.OverrideAmountInputId == from) d.OverrideAmountInputId = to;
            }
            if (policy.Paid != null)
            {
                if (policy.Paid.PriceInputId == from) policy.Paid.PriceInputId = to;
                if (policy.Paid.BudgetInputId == from) policy.Paid.BudgetInputId = to;
                foreach (var grant in policy.Paid.Grants ?? new List<QAEconomyPolicyGrant>()) if (grant.AmountInputId == from) grant.AmountInputId = to;
                foreach (var d in policy.Paid.Deliveries ?? new List<QAEconomyPaidDelivery>())
                {
                    if (d.OverridePriceInputId == from) d.OverridePriceInputId = to;
                    if (d.OverrideGrantAmountInputIds != null) foreach (string key in d.OverrideGrantAmountInputIds.Keys.ToArray()) if (d.OverrideGrantAmountInputIds[key] == from) d.OverrideGrantAmountInputIds[key] = to;
                }
            }
        }
        static bool Same(object a, object b) => JToken.DeepEquals(a == null ? null : JToken.FromObject(a), b == null ? null : JToken.FromObject(b));
        static int Precision(decimal value) => (decimal.GetBits(value)[3] >> 16) & 0x7f;
        static void Require(QAEconomyModelPlan plan) { if (plan?.Purpose != "EXPERIMENT" || plan.Experiment?.BasePlan == null) throw new ArgumentException("명시 실험 시나리오가 필요합니다."); }
        static QAEconomyProvenance AssumptionEvidence(QAEconomyModelPlan plan, string id, string reason)
            => new QAEconomyProvenance { SourcePath = "experiment://" + plan.ModelId, SourceSha256 = QAEconomyStore.Hash(Encoding.UTF8.GetBytes(reason)), Location = id,
                EvidenceKind = "ModelAssumption", ExtractedUtc = DateTime.UtcNow.ToString("o"), Member = "Explicit experiment input" };
    }
}
#endif
