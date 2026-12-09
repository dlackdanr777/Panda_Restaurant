#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PandaRestaurant.Editor.QAMachine
{
    // Examples produce new DTOs only; they never approve or rewrite an imported draft.
    public static class QAEconomyModelExamples
    {
        public const string AssumptionContract = "05B model-only assumptions v1: independent memory; exact decimal amounts; model elapsed seconds; inclusive start/end; no production economy, save, ads, payments or real-time equivalence; income is synthetic; purchases increment one explicitly named owned item; no random input, discount, loan or implicit retry.";
        public static QAEconomySnapshot CreateSelfTestSnapshot()
        {
            var snapshot = new QAEconomySnapshot
            {
                SnapshotId = "model-self-test-" + Guid.NewGuid().ToString("N"),
                SourceFingerprint = QAEconomyStore.Hash(Encoding.UTF8.GetBytes(AssumptionContract)),
                CreatedUtc = DateTime.UtcNow.ToString("o"), ImportStatus = "MODEL_ONLY_SYNTHETIC",
                Scope = "MODEL_SELF_TEST: all currencies/amounts are explicit tool fixtures, not live game state"
            };
            snapshot.Currencies.Add(Currency("Gold", "Gold", "Int64", 0, 1m));
            snapshot.Currencies.Add(Currency("Dia", "diamond", "Int32", 0, 1m));
            snapshot.Currencies.Add(Currency("PandaTokens", "token", "Int64", 0, 1m));
            snapshot.Currencies.Add(Currency("ModelCash", "model-cash", "Decimal", 2, 0.01m));
            snapshot.Notes.Add(AssumptionContract);
            snapshot.Notes.Add("ModelCash is an artificial test ledger. It has no ISO currency, exchange rate or game reward conversion.");
            snapshot.ContentHash = QAEconomyStore.ComputeContentHash(snapshot);
            return snapshot;
        }
        public static QAEconomyModelPlan CreateSelfTestPlan(QAEconomySnapshot snapshot)
        {
            var plan = Base(snapshot, "MODEL_SELF_TEST", "도구 검증용 · 100 + 50 − 40", "model-self-test", "MODEL_ONLY_NEW_SCENARIO");
            plan.Inputs.Add(Amount("model.start.Gold", "Gold", "Gold", 100m));
            plan.Inputs.Add(Amount("model.income.Gold", "Gold", "Gold", 50m));
            plan.Inputs.Add(Amount("model.price.item", "Gold", "Gold", 40m));
            plan.Starts.Add(new QAEconomyModelBalance { CurrencyId = "Gold", InputId = "model.start.Gold" });
            foreach (var currency in snapshot.Currencies.Where(x => x != null && x.Id != "Gold"))
            {
                string id = "model.start." + currency.Id;
                plan.Inputs.Add(Amount(id, currency.Id, currency.Unit, 0m, currency.Precision ?? 0));
                plan.Starts.Add(new QAEconomyModelBalance { CurrencyId = currency.Id, InputId = id });
            }
            plan.Events.Add(new QAEconomyModelEvent { Id = "synthetic-income", Scope = plan.ModelId, Kind = "Income", CurrencyId = "Gold", AmountInputId = "model.income.Gold", Time = 1m, Order = 1 });
            plan.Events.Add(new QAEconomyModelEvent { Id = "synthetic-purchase", Scope = plan.ModelId, Kind = "Purchase", CurrencyId = "Gold", AmountInputId = "model.price.item", Time = 2m, Order = 2, OwnedId = "synthetic-item" });
            Goals(plan, "model.price.item", "synthetic-item");
            plan.Assumptions.Add("Independent hand calculation: 100 + 50 - 40 = 110 Gold; income 50; expense 40; one synthetic owned item; all other explicitly initialized ledgers remain 0.");
            return plan;
        }
        public static QAEconomyModelPlan CreateReferencePlan(QAEconomySnapshot snapshot)
        {
            var plan = Base(snapshot, "REFERENCE_SAMPLE", "가격 참조 예시 · TABLE01_01", "reference-table01-01", "NEW_REFERENCE_SCENARIO_FROM_05A_SNAPSHOT");
            plan.Inputs.Add(Amount("reference.start.Gold", "Gold", "Gold", 100m));
            plan.Inputs.Add(Amount("reference.income.Gold", "Gold", "Gold", 250m));
            plan.Starts.Add(new QAEconomyModelBalance { CurrencyId = "Gold", InputId = "reference.start.Gold" });
            plan.Events.Add(new QAEconomyModelEvent { Id = "reference-synthetic-income", Scope = plan.ModelId, Kind = "Income", CurrencyId = "Gold",
                AmountInputId = "reference.income.Gold", Time = 1m, Order = 1, RepeatCount = 2, RepeatInterval = 1m });
            plan.Events.Add(new QAEconomyModelEvent { Id = "reference-table-purchase", Scope = plan.ModelId, Kind = "Purchase", CurrencyId = "Gold",
                AmountInputId = "price.TABLE01_01", Time = 3m, Order = 2, OwnedId = "TABLE01_01" });
            Goals(plan, "price.TABLE01_01", "TABLE01_01");
            plan.Assumptions.Add("가격은 원천 참조, 시작 상태·수입·사건 시각은 합성. 실제 영업 수입·플레이 소요일·가격 적정성 또는 실제 구매 조건을 검증하지 않습니다.");
            plan.Assumptions.Add("The source price is referenced by ID price.TABLE01_01 in the fixed 05A snapshot. There is no 500 constant or fallback substitution in the model.");
            plan.Assumptions.Add("The model starts with an empty owned/unlocked set and permits this sample purchase without production rating/installation/save prerequisites. That is an explicit model assumption, not a production rule.");
            return plan;
        }
        public static QAEconomyModelPlan CreateBaselinePlan(QAEconomySnapshot snapshot, QAEconomyScenario draft)
        {
            if (draft == null) throw new ArgumentNullException(nameof(draft));
            var plan = Base(snapshot, "BASELINE_DRAFT", "기준 미승인 · " + draft.Name, "baseline-scope-" + draft.ScenarioId, "READ_ONLY_05A_DRAFT:" + draft.ScenarioId + ":" + draft.RevisionId);
            plan.ScenarioId = "05b-scope-" + draft.ScenarioId + "-" + Guid.NewGuid().ToString("N");
            plan.ScenarioRevisionId = draft.RevisionId;
            plan.OriginalDraftStatus = draft.Status;
            plan.OriginalDraftReadiness = "NOT_READY";
            plan.Inputs = QAEconomyStore.CloneScenario(draft).Inputs;
            plan.Scope = "Balance-only Gold business-income/purchase scope; no ad, cash, retention or real-time metric. Original baseline approval remains pending.";
            var start = snapshot.Starts?.FirstOrDefault(x => x != null && x.Id == draft.StartId);
            string gold = (start?.BalanceInputIds ?? new List<string>()).FirstOrDefault(id => snapshot.Inputs?.Any(x => x != null && x.Id == id && x.CurrencyId == "Gold") == true) ?? "baseline.start.Gold.unresolved";
            plan.Starts.Add(new QAEconomyModelBalance { CurrencyId = "Gold", InputId = gold });
            plan.Events.Add(new QAEconomyModelEvent { Id = "baseline-business-income", Scope = plan.ModelId, Kind = "Income", CurrencyId = "Gold", AmountInputId = "settlement.business-income", Time = 1m, Order = 1 });
            plan.Events.Add(new QAEconomyModelEvent { Id = "baseline-table-purchase", Scope = plan.ModelId, Kind = "Purchase", CurrencyId = "Gold", AmountInputId = "price.TABLE01_01", Time = 2m, Order = 2, OwnedId = "TABLE01_01" });
            if (start != null) plan.IncludedEventIds = new List<string>(start.IncludedEventIds ?? new List<string>());
            Goals(plan, "price.TABLE01_01", "TABLE01_01");
            plan.RequiredInputIds.Add("handoff.05A-01");
            plan.RequiredInputIds.Add("handoff.05A-07");
            plan.Assumptions.Add("Readiness preview only: original draft NOT_READY is preserved. Event times merely identify a requested order; real-world income cadence, purchase prerequisites, and release baseline are unapproved. Engine must block.");
            plan.Assumptions.Add("The selected balance-only scope excludes unused ad limits, paid products, session/day conversion and unrelated handoff gaps with explicit exclusion reasons; no missing values become zero.");
            return plan;
        }
        public static QAEconomyInput Amount(string id, string currencyId, string unit, decimal amount, int precision = 0)
            => new QAEconomyInput { Id = id, Category = "ModelAssumption", Name = id, CurrencyId = currencyId, Unit = unit,
                Value = QAEconomyValue.Known(amount, amount.ToString(CultureInfo.InvariantCulture), precision), Required = true,
                Approval = "NotRequired", ApprovalEvidence = "Tool fixture only; never release-baseline approval", Condition = AssumptionContract,
                Provenance = new List<QAEconomyProvenance> { Evidence(id) } };
        static QAEconomyCurrency Currency(string id, string unit, string storage, int precision, decimal minimum)
            => new QAEconomyCurrency { Id = id, OriginalId = "MODEL_FIXTURE:" + id, DisplayName = id + " (tool fixture)", Unit = unit, StorageType = storage,
                Precision = precision, MinimumUnit = QAEconomyValue.Known(minimum, minimum.ToString(CultureInfo.InvariantCulture), precision), Approval = "NotRequired",
                ApprovalEvidence = "Model contract only; not production currency approval", Provenance = new List<QAEconomyProvenance> { Evidence("currency:" + id) } };
        static QAEconomyProvenance Evidence(string location)
            => new QAEconomyProvenance { SourcePath = "model://05B/AssumptionContract", SourceSha256 = QAEconomyStore.Hash(Encoding.UTF8.GetBytes(AssumptionContract)),
                Location = location, EvidenceKind = "ModelAssumption", ExtractedUtc = DateTime.UtcNow.ToString("o"), Member = "QAEconomyModelExamples.AssumptionContract" };
        static QAEconomyModelPlan Base(QAEconomySnapshot snapshot, string purpose, string name, string idPrefix, string scenarioSource)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            string id = idPrefix + "-" + Guid.NewGuid().ToString("N");
            return new QAEconomyModelPlan { ModelId = id, Name = name, Purpose = purpose, PurposeEvidence = AssumptionContract,
                Source = "QAEconomyModelExamples/explicit new model; fixed snapshot " + snapshot.SnapshotId,
                ScenarioSource = scenarioSource, SnapshotId = snapshot.SnapshotId, SnapshotFingerprint = snapshot.SourceFingerprint,
                ScenarioId = id + "-scenario", OriginalDraftStatus = "NOT_APPLICABLE", OriginalDraftReadiness = "NOT_APPLICABLE",
                Scope = "Model-only Gold balance/ownership/goals; no game comparison, real-world timing or economic suitability",
                StartTime = 0m, EndTime = 10m, TimeUnit = "ModelSecond", MaxEvents = 1000, MaxWallTimeSeconds = 10m,
                Assumptions = new List<string> { AssumptionContract } };
        }
        static void Goals(QAEconomyModelPlan plan, string price, string owned)
        {
            plan.Goals.Add(new QAEconomyModelGoal { Id = "can-afford", Kind = "Balance", CurrencyId = "Gold", AmountInputId = price });
            plan.Goals.Add(new QAEconomyModelGoal { Id = "purchase-completed", Kind = "Owned", TargetId = owned });
        }
    }
}
#endif
