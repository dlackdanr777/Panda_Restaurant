#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomyEarlyFlowContext
    {
        public string Version = "1", Id, Mode, Policy = QAEconomyEarlyFlow.Policy, ContentHash;
        public string PlanningApproval = "Pending", GameComparison = "NOT_VERIFIED", EconomicAssessment = "NOT_EVALUATED";
        public int ConfirmedPaymentLimit = 100;
        public QAEconomySourceStartContract StartContract;
        public QAEconomySourceStartState StartState;
        public QAEconomyEarlyPurchaseContract PurchaseContract;
        public QAEconomySettlementContract SettlementContract;
        public QAEconomySettlementInput SettlementInput;
        public QAEconomyEarlyPaymentContract PaymentContract;
        public QAEconomyEarlyTipCondition TipCondition;
        public QAEconomyEarlyProjection Projection;
        public List<QAEconomySource> Sources = new List<QAEconomySource>();
        public List<string> Assumptions = new List<string>();
    }
    [Serializable] public sealed class QAEconomyEarlyProjection
    {
        public List<string> TargetIds = new List<string>(), Blocks = new List<string>();
        public List<QAEconomyInput> Inputs = new List<QAEconomyInput>();
        public List<QAEconomyModelEvent> Events = new List<QAEconomyModelEvent>();
        public List<QAEconomyEarlyPurchaseResult> Purchases = new List<QAEconomyEarlyPurchaseResult>();
        public List<QAEconomyEarlyPaymentTransition> PaymentTransitions = new List<QAEconomyEarlyPaymentTransition>();
        public QAEconomyEarlyPurchaseState FinalState;
        public decimal StartGold, SettlementGold, TipGold, Expense;
        public decimal? FirstDeficit;
        public string FirstDeficitProduct;
        public int PurchasesBeforeIncome, ConfirmedPaymentCount;
    }
    public sealed class QAEconomyEarlyCandidate
    {
        public QAEconomySnapshot Snapshot;
        public QAEconomyModelPlan Plan;
        public QAEconomyEarlyFlowContext Context;
    }
    // Pure source projection; commits are independently checked against the unchanged 05B engine ledger.
    public static class QAEconomyEarlyFlow
    {
        public const string RelativeOutputRoot = "Logs/QAMachineDevelopment/Expansion/05_Economy/05D_EarlyFlow";
        // The immutable v1 phrase whole-tutorial means the remaining FirstTutorial only, not other tutorial flags.
        public const string Policy = "05D-v1: player first-description confirmed whole-tutorial Skip; saved preparation/completion; free/no-ads/no-debug; initial eligible Floor1 Gold targets fixed at price then ordinal ID, at most3; balance separate; no automatic equipment; income only when short. Optional PAYMENT_LINK is separate.";
        public static QAEconomyEarlyCandidate CreateCandidate(string root, bool paymentLink = false)
        {
            var basis = QAEconomySourceReview.CreateCandidate(root);
            var c = new QAEconomyEarlyFlowContext {
                Id = "early-" + Guid.NewGuid().ToString("N"), Mode = paymentLink ? "PAYMENT_LINK" : "MAIN",
                StartContract = basis.Context.StartContract, StartState = basis.Context.StartState,
                SettlementContract = basis.Context.SettlementContract, SettlementInput = basis.Context.SettlementInput,
                PaymentContract = QAEconomyEarlyPayment.ReadContract(root), TipCondition = QAEconomyEarlyPayment.CreateCondition()
            };
            c.PurchaseContract = QAEconomyEarlyPurchase.ReadContract(root, c.StartState);
            c.Sources = c.StartContract.Sources.Concat(c.PurchaseContract.Sources).Concat(c.SettlementContract.Sources).Concat(c.PaymentContract.Sources)
                .GroupBy(x => x.Path, StringComparer.OrdinalIgnoreCase).Select(g => {
                    if (g.Select(x => x.Sha256).Distinct().Count() != 1) throw new InvalidOperationException("Source changed during capture: " + g.Key);
                    return g.First();
                }).OrderBy(x => x.Path, StringComparer.Ordinal).ToList();
            c.Assumptions.Add(Policy);
            c.Assumptions.Add("Skip 전 준비 저장 성공으로 Gold5000/STAFF11 Floor1 Marketer가 이미 반영됨. 첫 설명에서 건너뛰기 확인 후 FOOD01 지급 및 완료 저장 성공 뒤가 모델 시작점. 실제 플레이 미관찰.");
            c.Assumptions.Add("가격/ID 정렬은 검토 정책이며 유저 취향 아님. 처음 자격을 갖춘 목표만 고정. 0가격 상품도 실제 무료 구매 계약에 따라 포함. 보유 점수는 전체 가구·주방 소유에서 재합산.");
            c.Assumptions.Add("지급은 FOOD01 level1/CUSTOMER01 첫 방문/주문1/만족도0/피버없음/기본Table1·Burner1/수동서비스/추가효과없음에 한정. 정산100과 팁50은 별도이며 확정 전 지갑 제외.");
            c.Assumptions.Add("팁 지연 callback 동안 스테이지·계정·팁 풀 변동/재진입 없음. 이는 분석 조건이며 생산 코드의 계정 보호 기능이 아님. 모델 receipt ID는 서버 idempotency 키가 아님.");
            c.Assumptions.Add("확정된 코인 callback과 팁 TipCollection만 Gold 수입. 한 주문 이후 반복 고객·만족도·피버 변화는 미지원; 추가 수입이 필요하면 해당 이후 단계 차단.");
            c.Assumptions.Add("구매는 소유만 증가하고 자동장착 없음. 이후 수입의 장착 계수는 유지하되 새로운 주문 상태/방문/만족도/피버가 미확인인 반복 지급은 하지 않음.");
            c.Assumptions.Add("ModelSecond는 순서 좌표. 1000사건/10초/확정지급100상한; 본 좁은 연결은 정산1+팁1까지. PAYMENT_LINK는 자연 구매에 필요한 수입과 분리.");
            c.Projection = Project(c);
            c.ContentHash = ContextHash(c);
            var snapshot = basis.Snapshot;
            snapshot.SnapshotId = c.Id + "-snapshot"; snapshot.Scope = Policy; snapshot.Sources = c.Sources;
            snapshot.SourceFingerprint = Fingerprint(c.Sources);
            snapshot.Inputs = c.Projection.Inputs;
            snapshot.Notes = c.Assumptions.ToList();
            snapshot.ContentHash = QAEconomyStore.ComputeContentHash(snapshot);
            var p = new QAEconomyModelPlan {
                ModelId = c.Id, ScenarioId = c.Id + "-scenario", Name = paymentLink ? "지급 경로 연결 검사" : "초기 소수 구매 원천 검토",
                Purpose = "EARLY_FLOW", PurposeEvidence = Policy, Source = "QAEconomyEarlyFlow source adapters v1", ScenarioSource = "NEW_05D",
                SnapshotId = snapshot.SnapshotId, SnapshotFingerprint = snapshot.SourceFingerprint,
                OriginalDraftStatus = "NOT_APPLICABLE", OriginalDraftReadiness = "NOT_APPLICABLE", Scope = Policy,
                StartTime = 0, EndTime = c.Projection.Events.Count, Assumptions = c.Assumptions.ToList(), EarlyFlow = c,
                InitialOwned = Owned(c.StartState), InitialUnlocks = new[] { "Floor1", c.StartState.UnlockedFloor }.Distinct().ToList(),
                IncludedEventIds = c.StartState.Timeline.Select(x => x.Id).ToList(), Events = c.Projection.Events
            };
            p.Starts.Add(new QAEconomyModelBalance { CurrencyId = "Gold", InputId = "early.start.Gold" });
            p.Goals = c.Projection.TargetIds.Select(id => new QAEconomyModelGoal { Id = "own-" + id, Kind = "Owned", TargetId = id }).ToList();
            return new QAEconomyEarlyCandidate { Snapshot = snapshot, Plan = p, Context = c };
        }
        public static QAEconomyEarlyProjection Project(QAEconomyEarlyFlowContext c)
        {
            var p = new QAEconomyEarlyProjection();
            var start = QAEconomySourceStartBuilder.Build(c.StartContract);
            var state = QAEconomyEarlyPurchase.CreateState(start, c.PurchaseContract);
            p.StartGold = start.Gold; p.FinalState = state;
            p.Inputs.Add(Input("early.start.Gold", "DerivedValue", start.Gold, c.StartContract.Facts
                .Where(x => x.Id == "new-save-gold" || x.Id == "tutorial-confirmed-gold").SelectMany(x => x.Evidence).ToList(), "정상 신규+준비 보상; Skip 완료 성공 후"));
            p.TargetIds = c.Mode == "PAYMENT_LINK" ? new List<string> { "TABLE01_01" } : c.PurchaseContract.TargetIds.ToList();
            if (!start.CanUse || !state.CanUse) { p.Blocks.Add("시작/소유 원천 미확인"); return p; }
            bool paid = false;
            if (c.Mode == "PAYMENT_LINK")
            {
                if (!Pay(c, p, state)) return p;
                paid = true;
            }
            foreach (string id in p.TargetIds)
            {
                var a = QAEconomyEarlyPurchase.Assess(c.PurchaseContract, state, id);
                if (!a.Eligible) { p.Blocks.Add(id + ": " + string.Join("; ", a.Reasons)); break; }
                if (a.MissingGold > 0)
                {
                    if (!p.FirstDeficit.HasValue) { p.FirstDeficit = a.MissingGold; p.FirstDeficitProduct = id; }
                    if (paid) { p.Blocks.Add("추가 주문 상태 미확인: 반복 지급 없이 이후 구매 차단"); break; }
                    if (!state.CanContinueIncome || !Pay(c, p, state)) { p.Blocks.Add(id + ": 유효한 정산 상태 미확인"); break; }
                    paid = true;
                }
                // Conditions and affordability are checked again after any confirmed income.
                var purchase = QAEconomyEarlyPurchase.Apply(c.PurchaseContract, state, id);
                p.Purchases.Add(purchase);
                if (purchase.Outcome != "COMMITTED") { p.Blocks.Add(id + ": " + string.Join("; ", purchase.Reasons)); break; }
                var product = c.PurchaseContract.Catalog.Single(x => x.Id == id);
                string inputId = "early.price." + id;
                p.Inputs.Add(Input(inputId, "SourceFact", product.Price, product.Evidence, "고정 목표의 현재 원천 Gold 가격"));
                p.Events.Add(new QAEconomyModelEvent { Id = "early-purchase-" + id, Scope = c.Id, Kind = "Purchase", CurrencyId = "Gold",
                    AmountInputId = inputId, OwnedId = id, Time = p.Events.Count + 1, Order = p.Events.Count + 1,
                    AllowFree = product.Price == 0, Repurchasable = false, RequiresUnlock = new List<string> { "Floor1" } });
                p.Expense += product.Price;
                if (!paid) p.PurchasesBeforeIncome++;
            }
            return p;
        }
        static bool Pay(QAEconomyEarlyFlowContext c, QAEconomyEarlyProjection p, QAEconomyEarlyPurchaseState state)
        {
            if (!state.CanContinueIncome || QAEconomyEarlyPurchase.IncomeCompatibilityIssues(c.PurchaseContract, state).Count != 0
                || state.EquippedFurnitureIds.Count != 0 || state.EquippedKitchenIds.Count != 0)
            { p.Blocks.Add("수입 전 상태/장착 효과 미확인"); return false; }
            var evaluation = QAEconomySourceSettlement.Evaluate(c.SettlementContract, c.SettlementInput);
            if (evaluation.Status != "READY") { p.Blocks.AddRange(evaluation.Issues); return false; }
            var s = new QAEconomyEarlyPaymentSession(c.SettlementContract, c.SettlementInput, c.PaymentContract, c.TipCondition, c.Id + "-payment");
            p.PaymentTransitions.Add(s.CompleteMeal(true, true));
            p.PaymentTransitions.Add(s.ConfirmMealTip(true, true));
            p.PaymentTransitions.Add(s.RequestSettlementCollection("coin-one", 1, true));
            p.PaymentTransitions.Add(s.ConfirmSettlementCollection("coin-one", true, true));
            var coin = s.TakeSettlementIncome(p.Events.Count + 1, p.Events.Count + 1);
            if (coin == null) { p.Blocks.Add("정산 확정 전: 후속 입금/구매 차단"); return false; }
            p.Inputs.Add(coin.Input); p.Events.Add(coin.Event);
            p.SettlementGold += coin.Input.Value.Number.Value; state.Gold += coin.Input.Value.Number.Value; p.ConfirmedPaymentCount++;
            p.PaymentTransitions.Add(s.RequestTipCollection("tip-one"));
            p.PaymentTransitions.Add(s.ConfirmTipCollection("tip-one", true, true, true, true));
            var tip = s.TakeTipIncome(p.Events.Count + 1, p.Events.Count + 1);
            if (tip == null) { p.Blocks.Add("팁 확정 전: 미수거 금액 제외; 이후 구매 차단"); return false; }
            p.Inputs.Add(tip.Input); p.Events.Add(tip.Event);
            p.TipGold += tip.Input.Value.Number.Value; state.Gold += tip.Input.Value.Number.Value; p.ConfirmedPaymentCount++;
            return true;
        }
        public static List<QAEconomyModelProblem> Validate(QAEconomySnapshot snapshot, QAEconomyModelPlan plan)
        {
            var issues = new List<QAEconomyModelProblem>();
            Action<string, string> add = (code, message) => issues.Add(new QAEconomyModelProblem { Code = code, Field = "EarlyFlow", Message = message });
            var c = plan?.EarlyFlow;
            if (c == null) { add("EARLY_CONTEXT_MISSING", "05D 계약 없음"); return issues; }
            try
            {
                if (c.Version != "1" || c.Policy != Policy || (c.Mode != "MAIN" && c.Mode != "PAYMENT_LINK") || c.Id != plan.ModelId || c.ConfirmedPaymentLimit != 100)
                    add("EARLY_POLICY", "버전/범위/정책/상한 불일치");
                if (c.ContentHash != ContextHash(c)) add("EARLY_HASH", "계약 내용 지문 불일치");
                if (c.PlanningApproval != "Pending" || c.GameComparison != "NOT_VERIFIED" || c.EconomicAssessment != "NOT_EVALUATED")
                    add("EARLY_AXES", "승인/게임대조/적정성 축 변경 금지");
                if (!Same(QAEconomySourceStartBuilder.Build(c.StartContract), c.StartState) || !c.StartState.CanUse)
                    add("EARLY_START", "시작 상태 재구성 불일치/미확인");
                var recipe = c.StartState.Recipes.SingleOrDefault(x => x.Id == c.SettlementInput.FoodId);
                if (recipe == null || recipe.Level != c.SettlementInput.RecipeLevel || c.StartState.Satisfaction != c.SettlementInput.Satisfaction
                    || c.StartState.FeverGauge != 0 || c.SettlementInput.FeverActive != false || c.SettlementInput.NoEquippedFurnitureOrKitchen != true
                    || c.StartState.EquippedFurnitureIds.Count != 0 || c.StartState.EquippedKitchenIds.Count != 0
                    || c.StartState.Staff.Count != 1 || c.StartState.Staff[0].Id != "STAFF11" || c.StartState.Staff[0].Level != 1
                    || c.StartState.Staff[0].Floor != "Floor1" || c.StartState.Staff[0].Role != "Marketer")
                    add("EARLY_JOINT_STATE", "입금 조건이 실제 모델 시작 프로필과 다름");
                if (c.PurchaseContract.ContentHash != QAEconomyEarlyPurchase.ContractHash(c.PurchaseContract))
                    add("EARLY_PURCHASE_HASH", "구매 원천 계약 변경");
                var projection = Project(c);
                if (!Same(projection, c.Projection)) add("EARLY_PROJECTION", "원천 상태 전이 재계산 불일치");
                if (!projection.FinalState.CanUse || !c.StartState.CanUse || c.PurchaseContract.TargetIds.Count == 0)
                    add("EARLY_SOURCE_BLOCKED", "필수 시작/상품 원천 미확인");
                if (!Same(snapshot.Inputs, projection.Inputs) || plan.Inputs.Count != 0 || !Same(plan.Events, projection.Events) || plan.Deliveries.Count != 0)
                    add("EARLY_EVENTS", "확정 입금/가격/구매 사건이 원천 전이와 다름");
                if (!Same(plan.Assumptions, c.Assumptions) || plan.SourceReview != null || plan.EmitRealTime || plan.TimeUnit != "ModelSecond"
                    || plan.StartTime != 0 || plan.EndTime != projection.Events.Count || plan.Starts.Count != 1
                    || plan.Starts[0].InputId != "early.start.Gold" || plan.Starts[0].CurrencyId != "Gold")
                    add("EARLY_SCOPE", "선택 분석 조건/시간/잔액 범위 변경");
                if (!Same(plan.InitialOwned, Owned(c.StartState)) || !Same(plan.InitialUnlocks, new[] { "Floor1", c.StartState.UnlockedFloor }.Distinct().ToList())
                    || !Same(plan.IncludedEventIds, c.StartState.Timeline.Select(x => x.Id).ToList()))
                    add("EARLY_OWNED", "초기 소유/해금/이미 반영한 지급 변경");
                var targets = c.PurchaseContract.Catalog.Where(x => x.InitialEligible).OrderBy(x => x.Price).ThenBy(x => x.Id, StringComparer.Ordinal).Take(3).Select(x => x.Id).ToList();
                if (!Same(targets, c.PurchaseContract.TargetIds)) add("EARLY_TARGETS", "초기 자격·가격/ID 정책과 목표 다름");
                if (!Same(plan.Goals, projection.TargetIds.Select(id => new QAEconomyModelGoal { Id = "own-" + id, Kind = "Owned", TargetId = id }).ToList()))
                    add("EARLY_GOALS", "고정 목표 변경");
                var union = c.StartContract.Sources.Concat(c.PurchaseContract.Sources).Concat(c.SettlementContract.Sources).Concat(c.PaymentContract.Sources);
                if (snapshot.SourceFingerprint != Fingerprint(c.Sources) || !Keys(snapshot.Sources).SequenceEqual(Keys(c.Sources)) || !Keys(union).SequenceEqual(Keys(c.Sources)))
                    add("EARLY_SOURCES", "시작/지급/구매 필수 원천 집합 불일치");
                var gold = snapshot.Currencies.SingleOrDefault(x => x.Id == "Gold");
                if (snapshot.Currencies.Count != 1 || gold == null || gold.StorageType != "Int64" || gold.Precision != 0 || gold.MinimumUnit?.Number != 1 || gold.OriginalId != "UserInfo.Money")
                    add("EARLY_GOLD", "원천 Gold 정수 계약 불일치");
                if (projection.ConfirmedPaymentCount > c.ConfirmedPaymentLimit) add("EARLY_PAYMENT_CAP", "확정 지급 상한");
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is NullReferenceException || e is OverflowException)
            { add("EARLY_CONTRACT_MISSING", "필수 원천/상태 누락 또는 불일치: " + e.Message); }
            return issues;
        }
        public static List<string> VerifyCommittedState(QAEconomyModelResult result)
        {
            var errors = new List<string>(); var c = result?.Plan?.EarlyFlow;
            if (c?.Projection?.FinalState == null || result.Counts.ModelCompleted != 1) { errors.Add("미완료 모델/필수 상태 미수집: 투영 상태를 확정 상태로 표시할 수 없음"); return errors; }
            var p = c.Projection; var gold = result.CurrencyTotals.SingleOrDefault(x => x.CurrencyId == "Gold");
            if (gold == null || gold.Start != p.StartGold || gold.Income != p.SettlementGold + p.TipGold || gold.Expense != p.Expense || gold.End != p.FinalState.Gold)
                errors.Add("Gold 원장과 상태 전이 불일치");
            foreach (var q in p.FinalState.OwnedQuantities)
                if (result.OwnedQuantities.SingleOrDefault(x => x.Id == q.Key)?.Count != q.Value) errors.Add("보유 수량 불일치: " + q.Key);
            foreach (var transaction in p.Purchases.Where(x => x.Outcome == "COMMITTED"))
            {
                var entry = result.Ledger.SingleOrDefault(x => x.EventId == "early-purchase-" + transaction.Id && x.Outcome == "COMMITTED");
                if (entry == null || entry.Before != transaction.BeforeGold || entry.After != transaction.AfterGold
                    || !entry.OwnedChanges.Contains(transaction.Id + " +1")) errors.Add("구매 전후 원장 불일치: " + transaction.Id);
            }
            if (result.Ledger.Count(x => x.Kind == "Income" && x.Outcome == "COMMITTED") != p.ConfirmedPaymentCount
                || result.Ledger.Count(x => x.Kind == "Purchase" && x.Outcome == "COMMITTED") != p.Purchases.Count(x => x.Outcome == "COMMITTED"))
                errors.Add("확정 사건 수 불일치");
            return errors;
        }
        public static IEnumerable<KeyValuePair<string, string>> Summary(QAEconomyModelPlan plan, QAEconomyModelResult result)
        {
            var c = plan.EarlyFlow; if (c == null) yield break;
            var p = c.Projection;
            if (p?.FinalState == null) { yield return Pair("입력 계약", "필수 계획 상태 미수집/차단 · 미확인 금액은 미산출"); yield break; }
            yield return Pair("시작 프로필", "일반 플레이어 첫 설명에서 첫 튜토리얼(FirstTutorial)의 남은 안내 Skip · 준비/완료 저장 성공 조건. 다른 튜토리얼 완료 아님");
            yield return Pair("범위", c.Mode == "MAIN" ? "초기 고정 목표 구매" : "별도 지급 경로 연결 검사; 구매에 자연적으로 필요한 수입 아님");
            yield return Pair("고정 목표", string.Join("; ", p.TargetIds));
            var total = result?.CurrencyTotals.SingleOrDefault(x => x.CurrencyId == "Gold");
            var committed = result?.Ledger.Where(x => x.Outcome == "COMMITTED").ToList();
            yield return Pair("시작 Gold / 추가 수거 전 구매 수", result == null ? N(p.StartGold) + " / " + p.PurchasesBeforeIncome + " (계획)" :
                total == null ? "미산출" : N(total.Start) + " / " + committed.TakeWhile(x => x.Kind != "Income").Count(x => x.Kind == "Purchase"));
            yield return Pair("계획상 첫 부족", p.FirstDeficit.HasValue ? p.FirstDeficitProduct + " / " + N(p.FirstDeficit.Value) : "선택 범위 부족 없음");
            yield return Pair("정산 / 별도 팁 / 합계 / 확정 지급 수", result == null ? N(p.SettlementGold) + " / " + N(p.TipGold) + " / " + N(p.SettlementGold + p.TipGold) + " / " + p.ConfirmedPaymentCount + " (계획)" :
                total == null ? "미산출" : N(committed.Where(x => x.Kind == "Income" && x.EventId.StartsWith("01source-payment", StringComparison.Ordinal)).Sum(x => x.Delta ?? 0)) + " / " +
                N(committed.Where(x => x.Kind == "Income" && x.EventId.StartsWith("02source-tip", StringComparison.Ordinal)).Sum(x => x.Delta ?? 0)) + " / " + N(total.Income) + " / " + committed.Count(x => x.Kind == "Income"));
            yield return Pair("구매 비용 / 종료 Gold / 전체 보유 평점", result == null ? N(p.Expense) + " / " + N(p.FinalState.Gold) + " / " + N(p.FinalState.Score) + " (계획)" :
                total == null ? "미산출" : N(total.Expense) + " / " + N(total.End) + " / " + (VerifyCommittedState(result).Count == 0 ? N(p.FinalState.Score) : "미확정 · 계획 상태와 별도"));
            yield return Pair("차단 이유", p.Blocks.Count == 0 ? "없음; 선택한 소수 상품에 한정" : string.Join("; ", p.Blocks));
            yield return Pair("다음 수입", "자동장착 없음; 장착 계수 유지. 후속 고객/만족도/피버 상태 재확인 없이 반복 지급하지 않음");
            yield return Pair("원장과 구매 후 상태", result == null ? "계획 투영; 아직 실행되지 않음" : string.Join("; ", VerifyCommittedState(result).DefaultIfEmpty("확정 원장과 일치")));
        }
        static KeyValuePair<string,string> Pair(string k,string v) => new KeyValuePair<string,string>(k,v);
        static string N(decimal n) => n.ToString("G29", CultureInfo.InvariantCulture);
        static QAEconomyInput Input(string id,string category,decimal amount,List<QAEconomyProvenance> evidence,string condition)
            => new QAEconomyInput { Id=id, Name=id, Category=category, CurrencyId="Gold", Unit="Gold", Required=true, Approval="Pending",
                ApprovalEvidence="원천 검토; 출시 승인 아님", Condition=condition, Value=QAEconomyValue.Known(amount,N(amount),0), Provenance=evidence };
        static List<string> Owned(QAEconomySourceStartState s) => s.OwnedFurnitureIds.Concat(s.OwnedKitchenIds).Concat(s.Staff.Select(x=>x.Id)).Concat(s.Recipes.Select(x=>x.Id)).OrderBy(x=>x,StringComparer.Ordinal).ToList();
        static IEnumerable<string> Keys(IEnumerable<QAEconomySource> s) => s.Select(x=>x.Path+"|"+x.Sha256).Distinct().OrderBy(x=>x,StringComparer.Ordinal);
        static string Fingerprint(IEnumerable<QAEconomySource> s) => QAEconomyStore.Hash(Encoding.UTF8.GetBytes(string.Join("\n",Keys(s))));
        public static string ContextHash(QAEconomyEarlyFlowContext c) { var t=JObject.Parse(QAEconomyStore.ToJson(c));t.Remove("contentHash");return QAEconomyStore.Hash(Encoding.UTF8.GetBytes(t.ToString(Formatting.None))); }
        static bool Same(object a,object b) => JToken.DeepEquals(JToken.Parse(QAEconomyStore.ToJson(a)),JToken.Parse(QAEconomyStore.ToJson(b)));
    }
}
#endif

