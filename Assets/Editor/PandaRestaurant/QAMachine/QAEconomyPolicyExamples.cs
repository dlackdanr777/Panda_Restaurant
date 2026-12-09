#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PandaRestaurant.Editor.QAMachine
{
    // Fixed analytical assumptions only. All three choices use the existing model engine and store.
    public static class QAEconomyPolicyExamples
    {
        public const string Contract = "06B explicit analytical assumptions v1: Gold/Dia 0; income Gold 100 at ModelSecond 1 and 11; one target Gold 150; inclusive interval 0..19; synthetic days [0,10),[10,20); no real account, ads SDK, IAP, real-world growth prediction or economic approval.";
        public static QAEconomySnapshot CreateSnapshot()
        {
            var snapshot = QAEconomyModelExamples.CreateSelfTestSnapshot();
            snapshot.SnapshotId = "policy-assumption-" + Guid.NewGuid().ToString("N");
            snapshot.SourceFingerprint = QAEconomyStore.Hash(Encoding.UTF8.GetBytes(Contract));
            snapshot.Scope = "06B explicit analytical assumption fixture; no game catalog or operational price source";
            snapshot.Currencies.RemoveAll(x => x.Id != "Gold" && x.Id != "Dia");
            snapshot.Notes = new List<string> { Contract, "KRW is an explicitly assumed separate analytical cash budget, not renamed ModelCash and not a game currency or payment receipt." };
            snapshot.ContentHash = QAEconomyStore.ComputeContentHash(snapshot);
            return snapshot;
        }
        public static QAEconomyExperimentCandidate Create(string kind, QAEconomySnapshot sharedSnapshot = null)
        {
            if (kind == "F2P") kind = "Free";
            if (kind == "Ad") kind = "Advertisement";
            if (kind != "Free" && kind != "Advertisement" && kind != "Paid") throw new ArgumentException("지원 정책은 Free, Advertisement, Paid입니다.");
            var snapshot = QAEconomyModelEngine.Copy(sharedSnapshot ?? CreateSnapshot());
            string id = "policy-base-" + Guid.NewGuid().ToString("N");
            var basis = new QAEconomyModelPlan
            {
                ModelId = id, ScenarioId = id + "-scenario", Name = "06B 공통 명시 가정", Purpose = "MODEL_SELF_TEST", PurposeEvidence = Contract,
                Source = "model://06B/explicit-assumptions-v1", ScenarioSource = "06B_TOOL_ASSUMPTION_NOT_GAME_SOURCE",
                SnapshotId = snapshot.SnapshotId, SnapshotFingerprint = snapshot.SourceFingerprint,
                OriginalDraftStatus = "NOT_APPLICABLE", OriginalDraftReadiness = "NOT_APPLICABLE",
                Scope = "명시 고정 수입·단일 목표 구매. 성장에 따른 수입 변화·실제 광고·결제·경제 적정성 제외.",
                StartTime = 0, EndTime = 19, TimeUnit = "ModelSecond", MaxEvents = 1000, MaxWallTimeSeconds = 10,
                Assumptions = new List<string> { Contract, "고정 수입은 구매 후에도 바뀌지 않음. 모의 일은 분석 구간이며 실제 하루가 아님." }
            };
            Add(basis, "policy.start.Gold", "Gold", "Gold", 0);
            Add(basis, "policy.start.Dia", "Dia", "diamond", 0);
            Add(basis, "policy.business-income", "Gold", "Gold", 100);
            Add(basis, "policy.target-price", "Gold", "Gold", 150);
            // Shared known assumptions are retained even when their policy is explicitly disabled.
            Add(basis, "policy.ad-reward", "Gold", "Gold", 50);
            Add(basis, "policy.paid-price", null, "KRW", 1000);
            Add(basis, "policy.paid-budget", null, "KRW", 1000);
            Add(basis, "policy.paid-gold", "Gold", "Gold", 100);
            Add(basis, "policy.paid-dia", "Dia", "diamond", 10);
            foreach (var input in basis.Inputs) foreach (var evidence in input.Provenance) evidence.ExtractedUtc = snapshot.CreatedUtc;
            basis.Starts.Add(new QAEconomyModelBalance { CurrencyId = "Gold", InputId = "policy.start.Gold" });
            basis.Starts.Add(new QAEconomyModelBalance { CurrencyId = "Dia", InputId = "policy.start.Dia" });
            basis.Events.Add(new QAEconomyModelEvent { Id = "policy-fixed-income", Scope = "06B_SHARED_FIXED_INPUT", Kind = "Income", CurrencyId = "Gold", AmountInputId = "policy.business-income", Time = 1, Order = 10, RepeatCount = 2, RepeatInterval = 10 });
            basis.Goals.Add(new QAEconomyModelGoal { Id = "policy-target-owned", Kind = "Owned", TargetId = "assumed-target-item" });
            string source = "model://06B/explicit-assumptions-v1";
            basis.Policies = new QAEconomyPolicyConfiguration
            {
                Id = "06b-" + kind.ToLowerInvariant(), Version = "1", Source = source, EvidenceKind = "ModelAssumption", Assumption = Contract,
                DayLength = 10, DayOrigin = 0, MaxDecisions = 1000, MaxCandidates = 1000,
                Purchase = new QAEconomyPurchasePolicy
                {
                    Id = "06b-buy-on-confirmed-state", Version = "1", Source = source, EvidenceKind = "ModelAssumption", AfterCommittedIncome = true,
                    Target = new QAEconomyModelEvent { Id = "policy-target-purchase", Scope = "06B_SHARED_PURCHASE", Kind = "Purchase", CurrencyId = "Gold", AmountInputId = "policy.target-price", OwnedId = "assumed-target-item", Repurchasable = false }
                }
            };
            if (kind == "Advertisement")
            {
                var ad = new QAEconomyAdvertisementPolicy { Id = "06b-mock-ad", Version = "1", Source = source, EvidenceKind = "ModelAssumption", CurrencyId = "Gold", RewardAmountInputId = "policy.ad-reward", DailySuccessLimit = 1, Cooldown = 3 };
                for (int day = 0; day < 2; day++)
                {
                    string suffix = (day + 1).ToString(System.Globalization.CultureInfo.InvariantCulture); decimal time = 2 + day * 10;
                    ad.Requests.Add(new QAEconomyPolicyPoint { Id = "ad-request-" + suffix, Time = time, Order = 20 });
                    ad.Completions.Add(new QAEconomyAdCompletion { Id = "ad-complete-" + suffix, RequestId = "ad-request-" + suffix, TransactionId = "ad-transaction-" + suffix, Time = time, Order = 30, Outcome = "Success" });
                }
                basis.Policies.Advertisement = ad;
            }
            if (kind == "Paid")
                basis.Policies.Paid = new QAEconomyPaidPolicy
                {
                    Id = "06b-assumed-product", Version = "1", Source = source, EvidenceKind = "ModelAssumption", ProductId = "assumed-product-1000krw", ProductVersion = "1",
                    CashCurrencyId = "KRW", CashUnit = "KRW", CashMinimumUnit = 1, CashPrecision = 0,
                    PriceInputId = "policy.paid-price", BudgetInputId = "policy.paid-budget", PurchaseLimit = 1,
                    Grants = new List<QAEconomyPolicyGrant> { new QAEconomyPolicyGrant { CurrencyId = "Gold", AmountInputId = "policy.paid-gold" }, new QAEconomyPolicyGrant { CurrencyId = "Dia", AmountInputId = "policy.paid-dia" } },
                    Decisions = new List<QAEconomyPaidDecision> { new QAEconomyPaidDecision { Id = "paid-decision-1", TransactionId = "paid-transaction-1", Time = 2, Order = 20 } }
                };
            string name = kind == "Free" ? "무과금" : kind == "Advertisement" ? "광고" : "유료";
            var plan = QAEconomyExperiments.Create(snapshot, basis, "06B " + name + " · 명시 가정", "같은 고정 수입·목표·기간에서 " + name + " 정책의 확정 상태와 비용·지급을 비교");
            plan.Experiment.Exclusions = new List<string> { "실제 게임 원천 상품·광고SDK·IAP·계정·저장 접근 없음", "고정 수입은 구매·성장 효과를 반영하지 않음", "ModelSecond 및 모의 일만 사용; 실제 플레이 시간·현실 성장·경제 적정성 미평가" };
            return new QAEconomyExperimentCandidate { Snapshot = snapshot, Plan = plan };
        }
        public static string Kind(QAEconomyPolicyConfiguration policies)
            => policies == null ? null : policies.Paid != null ? "Paid" : policies.Advertisement != null ? "Advertisement" : "Free";
        public static QAEconomyModelPlan CreatePlan(QAEconomySnapshot snapshot, string kind) => Create(kind, snapshot).Plan;
        static void Add(QAEconomyModelPlan plan, string id, string currency, string unit, decimal amount)
        {
            var input = QAEconomyModelExamples.Amount(id, currency, unit, amount);
            input.Condition = Contract; input.ApprovalEvidence = "06B explicit analytical fixture only; no operational price approval";
            input.Provenance = new List<QAEconomyProvenance> { new QAEconomyProvenance { SourcePath = "model://06B/explicit-assumptions-v1", SourceSha256 = QAEconomyStore.Hash(Encoding.UTF8.GetBytes(Contract)), Location = id, EvidenceKind = "ModelAssumption", ExtractedUtc = DateTime.UtcNow.ToString("o"), Member = "QAEconomyPolicyExamples.Contract" } };
            plan.Inputs.Add(input);
        }
    }
    // Accept only values exactly representable by decimal; TryParse alone can round a long fractional input.
    public static class QAEconomyPolicyEditNumbers
    {
        public static bool TryDecimal(string text, out decimal value)
        {
            if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)) return false;
            return Canonical(text) == Canonical(value.ToString(CultureInfo.InvariantCulture));
        }
        public static bool TryInt(string text, out int value) => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
        static string Canonical(string text)
        {
            bool negative = text.StartsWith("-", StringComparison.Ordinal);
            if (negative || text.StartsWith("+", StringComparison.Ordinal)) text = text.Substring(1);
            var parts = text.Split('.'); string whole = parts[0].TrimStart('0'); if (whole.Length == 0) whole = "0";
            string fraction = parts.Length == 2 ? parts[1].TrimEnd('0') : "";
            return (negative && (whole != "0" || fraction.Length != 0) ? "-" : "") + whole + (fraction.Length == 0 ? "" : "." + fraction);
        }
    }
}
#endif
