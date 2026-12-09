#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    // Explicit construction only. This class does not load or execute any production type.
    public static class QAEconomySourceReview
    {
        public const string RelativeOutputRoot = "Logs/QAMachineDevelopment/Expansion/05_Economy/05C_SourceBaseline";
        public const string Policy = "05C-v1: confirmed normal new save; successful tutorial preparation; first-description explicit Skip before first customer; completion confirmed; no paid/ads/debug/optional consumption; one eligible Gold purchase; no real-time conversion.";
        public const string StartInputId = "source.start.Gold", PriceInputId = "price.TABLE01_01";

        public static QAEconomySourceCandidate CreateCandidate(string projectRoot)
        {
            var c = new QAEconomySourceReviewContext { CandidateId = "source-review-" + Guid.NewGuid().ToString("N"), Policy = Policy, TargetProductId = "TABLE01_01" };
            c.StartContract = QAEconomySourceStartBuilder.ReadContract(projectRoot);
            c.StartState = QAEconomySourceStartBuilder.Build(c.StartContract);
            c.PurchaseContract = QAEconomySourcePurchase.ReadContract(projectRoot, c.TargetProductId);
            c.PurchaseAssessment = QAEconomySourcePurchase.Assess(c.StartState, c.PurchaseContract);
            c.SettlementContract = QAEconomySourceSettlement.ReadContract(projectRoot);
            c.SettlementInput = QAEconomySourceSettlement.CreateEarlyCondition(c.SettlementContract);
            // Conditions are selected, but their simultaneous compatibility is checked below.
            c.SettlementInput.Satisfaction = c.StartState.CanUse ? c.StartState.Satisfaction : (decimal?)null;
            c.SettlementInput.RecipeLevel = c.StartState.Recipes.FirstOrDefault(x => x.Id == c.SettlementContract.FoodId)?.Level;
            c.SettlementInput.HasRecipe = c.StartState.CanUse && c.StartState.Recipes.Any(x => x.Id == c.SettlementContract.FoodId);
            c.SettlementInput.NoEquippedFurnitureOrKitchen = c.StartState.CanUse && c.StartState.EquippedFurnitureIds.Count == 0 && c.StartState.EquippedKitchenIds.Count == 0;
            c.SettlementInput.FeverActive = c.StartState.CanUse ? c.StartState.FeverGauge > 0 : (bool?)null;
            c.SettlementResult = QAEconomySourceSettlement.Evaluate(c.SettlementContract, c.SettlementInput);
            c.Issues.AddRange(c.StartState.Issues); c.Issues.AddRange(c.PurchaseContract.Issues);
            foreach (string message in c.SettlementResult.Issues) c.Issues.Add(Problem("SETTLEMENT_UNCONFIRMED", message));
            var groups = c.StartState.Sources.Concat(c.PurchaseContract.Sources).Concat(c.SettlementContract.Sources).GroupBy(x => x.Path, StringComparer.OrdinalIgnoreCase);
            foreach (var g in groups)
            {
                if (g.Select(x => x.Sha256).Distinct(StringComparer.Ordinal).Count() != 1) c.Issues.Add(Problem("SOURCE_CHANGED_DURING_CAPTURE", g.Key));
                c.Sources.Add(g.First());
            }
            c.Sources = c.Sources.OrderBy(x => x.Path, StringComparer.Ordinal).ToList();
            c.Facts.AddRange(c.StartState.Facts); c.Facts.AddRange(c.PurchaseAssessment.Facts); c.Facts.AddRange(c.SettlementContract.Facts); c.Facts.AddRange(c.SettlementResult.Facts);
            if (c.StartState.CanUse)
            {
                c.NewGold = c.StartContract.InitialGold; c.TutorialGranted = c.StartContract.TutorialGold;
                c.TutorialSpent = 0m; c.TutorialNet = c.TutorialGranted - c.TutorialSpent; c.StartGold = c.StartState.Gold;
            }
            if (c.PurchaseContract.Issues.Count == 0 && c.PurchaseContract.StaticRegistrationConfirmed)
            {
                c.PurchaseCost = c.PurchaseContract.Price;
                if (c.StartState.CanUse)
                {
                    c.InitialDeficit = c.PurchaseAssessment.MissingGold; c.AlreadyOwned = c.PurchaseAssessment.AlreadyOwned;
                    c.InitiallyAffordable = c.PurchaseAssessment.AlreadyAffordable; c.AdditionalConfirmedPaymentsRequired = c.PurchaseAssessment.AdditionalPayoutCount;
                }
            }
            if (c.SettlementResult.Status == "READY")
            {
                c.ExpectedSettlementGold = c.SettlementResult.ExpectedCoinGold;
                // This is the conditional per-receipt amount, not an executed candidate income.
                c.ConfirmedSettlementGold = c.SettlementResult.ExpectedCoinGold;
            }
            c.Assumptions.Add(Policy);
            c.Assumptions.Add("신규/보상/완료 저장의 성공 및 현재 계정·presentation 일치 조건을 선택했다. 실제 계정 응답이나 UI 성공 관찰이 아니다.");
            c.Assumptions.Add("정산: FOOD01 level 1 / CUSTOMER01 첫 방문 / 1주문 / Floor1 / 만족도 0 / 피버 없음 / 직원 STAFF11 level 1 Marketer / 기본 Table1·Burner1 / 수동 주문·서빙. 소유/장착 추가효과·스킨·가챠·자동수거 없음.");
            c.Assumptions.Add("1개 코인 표현의 빈 영역에서 수거 요청 후 callback 완료 및 현재 계정 일치 때만 Income. 팁은 별도 callback의 팁 풀이며 Gold 수금에서 제외. 모델 receipt/collection ID는 도구 식별자이며 생산 서버의 idempotency 키를 뜻하지 않는다.");
            c.Assumptions.Add("선택 상태는 시작부터 목표 가격을 충족하여 추가 확정 지급 0건. 정산→Income 연결은 별도 최소 어댑터 검사로 확인한다. 반복 조건의 지속 가능성·자원 재생은 이번에 주장하지 않는다.");
            c.Assumptions.Add("ModelSecond는 사건 순서용 내부 좌표. 구매 사건 1에서 종료하며 영업 횟수·현실초·일수로 환산하지 않는다.");
            c.Exclusions.AddRange(new[] { "광고/결제/Editor 디버그 지급/선택 소비/퀘스트/오프라인 보상", "일반 튜토리얼 고객 분기 및 완료 이전 실제 경과", "팁 수금과 분당 팁·추가 가구/직원/가챠/스킨 효과", "장기 반복·실제 유저 행동·서버 응답·UI 실행·경제 적정성" });
            c.Facts.Add(new QAEconomySourceFact { Id = "source-review-policy", Classification = "AnalysisCondition", Status = "Selected", Unit = "Policy", Text = Policy,
                Condition = c.StartContract.BranchId, Evidence = c.StartContract.Facts.Where(x => x.Id == "early-skip-policy").SelectMany(x => x.Evidence).ToList() });
            c.Facts.Add(new QAEconomySourceFact { Id = "game-comparison", Classification = "Unresolved", Status = "NOT_VERIFIED", Unit = "Observation",
                Text = "선택 분기의 실제 초기 잔액·스킵·정산·수거·구매를 생산 게임에서 대조하지 않았다.", Condition = "이번 허용 범위는 오프라인 C#" });

            var snapshot = new QAEconomySnapshot { SnapshotId = c.CandidateId + "-snapshot", CreatedUtc = DateTime.UtcNow.ToString("o"),
                ImportStatus = c.Issues.Count == 0 ? "SOURCE_CAPTURED" : "PARTIAL", Scope = Policy, Sources = c.Sources.ToList(), SourceFingerprint = Fingerprint(c.Sources) };
            var moneyEvidence = c.StartContract.Facts.Where(x => x.Id == "new-save-gold" || x.Id == "tutorial-confirmed-gold").SelectMany(x => x.Evidence).ToList();
            snapshot.Currencies.Add(new QAEconomyCurrency { Id = "Gold", OriginalId = "UserInfo.Money", DisplayName = "Gold", Unit = "Gold", StorageType = "Int64", Precision = 0,
                MinimumUnit = QAEconomyValue.Known(1m, "1", 0), Approval = "Pending", ApprovalEvidence = "원천 Int64 지급·신규 저장의 정수 단위 해석; 기획 승인 아님", Provenance = moneyEvidence.Concat(c.SettlementContract.Facts.Where(x => x.Id == "wallet.credit").SelectMany(x => x.Evidence)).ToList() });
            snapshot.Inputs.Add(Input(StartInputId, "DerivedValue", c.StartGold, moneyEvidence, "분기별 시작 상태 생성 결과. 튜토리얼 지급 포함, 이후 재지급 금지."));
            snapshot.Inputs.Add(Input(PriceInputId, "SourceFact", c.PurchaseCost, c.PurchaseContract.Facts.Where(x => x.Id == "target-catalog-row").SelectMany(x => x.Evidence).ToList(), "현행 Gold 상품 한 개의 가격/선행 조건"));
            snapshot.Notes.AddRange(c.Assumptions);
            snapshot.ContentHash = QAEconomyStore.ComputeContentHash(snapshot);
            c.ContentHash = ContextHash(c);
            var plan = new QAEconomyModelPlan { ModelId = c.CandidateId, ScenarioId = c.CandidateId + "-scenario", Name = c.Notice, Purpose = "SOURCE_REVIEW", PurposeEvidence = Policy,
                Source = "QAEconomySourceReview / source adapters v1", ScenarioSource = "NEW_SOURCE_REVIEW_05C", SnapshotId = snapshot.SnapshotId, SnapshotFingerprint = snapshot.SourceFingerprint,
                OriginalDraftStatus = "NOT_APPLICABLE", OriginalDraftReadiness = "NOT_APPLICABLE", Scope = Policy, StartTime = 0m, EndTime = 1m,
                Assumptions = c.Assumptions.ToList(), SourceReview = c, InitialOwned = Owned(c.StartState), InitialUnlocks = new List<string> { "Floor1", c.StartState.UnlockedFloor ?? "UNCONFIRMED" }.Distinct().ToList(),
                IncludedEventIds = c.StartState.Timeline.Select(x => x.Id).ToList() };
            plan.Starts.Add(new QAEconomyModelBalance { CurrencyId = "Gold", InputId = StartInputId });
            plan.Events.Add(new QAEconomyModelEvent { Id = "source-purchase-" + c.TargetProductId, Scope = c.CandidateId, Kind = "Purchase", CurrencyId = "Gold", AmountInputId = PriceInputId,
                Time = 1m, Order = 1, OwnedId = c.TargetProductId, Repurchasable = c.PurchaseContract.Repurchasable, RequiresUnlock = new List<string> { "Floor1" } });
            plan.Goals.Add(new QAEconomyModelGoal { Id = "can-afford", Kind = "Balance", CurrencyId = "Gold", AmountInputId = PriceInputId });
            plan.Goals.Add(new QAEconomyModelGoal { Id = "purchase-completed", Kind = "Owned", TargetId = c.TargetProductId });
            return new QAEconomySourceCandidate { Snapshot = snapshot, Plan = plan, Context = c };
        }

        // A narrow versioned policy: deserialized/editable booleans do not bypass source, state or event checks.
        public static List<QAEconomyModelProblem> Validate(QAEconomySnapshot snapshot, QAEconomyModelPlan plan)
        {
            var issues = new List<QAEconomyModelProblem>();
            Action<string, string> add = (code, message) => issues.Add(Problem(code, message));
            var c = plan?.SourceReview;
            if (c == null) { add("SOURCE_REVIEW_CONTEXT_MISSING", "원천 검토 계약 없음"); return issues; }
            try
            {
                if (c.ContractVersion != "1" || c.Policy != Policy || c.CandidateId != plan.ModelId || c.ConfirmedPaymentLimit != 100)
                    add("SOURCE_POLICY_INVALID", "버전/분기/후보/확정 지급 상한이 선택 정책과 다릅니다.");
                if (c.ContentHash == null || c.ContentHash != ContextHash(c)) add("SOURCE_CONTEXT_CHANGED", "원천 계약/조건/파생값의 캡처 지문이 다릅니다. 새 후보를 생성하십시오.");
                if (c.PlanningApproval != "Pending" || c.GameComparison != "NOT_VERIFIED" || c.EconomicAssessment != "NOT_EVALUATED")
                    add("SOURCE_REVIEW_AXIS", "원천 검토는 기획 승인·실제 게임 대조·경제 적정성 판정을 바꾸지 않습니다.");
                issues.AddRange(c.Issues);
                if (c.StartContract == null || c.StartState == null || c.PurchaseContract == null || c.PurchaseAssessment == null || c.SettlementContract == null || c.SettlementInput == null || c.SettlementResult == null)
                { add("SOURCE_CONTRACT_MISSING", "시작·정산·구매 계약 일부 없음"); return issues; }
                var state = QAEconomySourceStartBuilder.Build(c.StartContract);
                var purchase = QAEconomySourcePurchase.Assess(state, c.PurchaseContract);
                var settlement = QAEconomySourceSettlement.Evaluate(c.SettlementContract, c.SettlementInput);
                if (!state.CanUse || !Same(state, c.StartState)) add("SOURCE_START_MISMATCH", "원천 사건 이력으로 재생성한 시작 상태와 다릅니다.");
                if (!Same(purchase, c.PurchaseAssessment) || !purchase.CanPurchase || purchase.AdditionalPayoutCount != 0)
                    add("SOURCE_PURCHASE_BLOCKED", "현재 v1 선택 후보는 초기 미보유·구매 가능 조건이 모두 확인되어야 합니다: " + string.Join("; ", purchase.Reasons));
                if (settlement.Status != "READY" || !Same(settlement, c.SettlementResult)) add("SOURCE_SETTLEMENT_BLOCKED", "선택 정산의 원천/조건 계산 불일치: " + string.Join("; ", settlement.Issues));
                var recipe = state.Recipes.SingleOrDefault(x => x.Id == c.SettlementInput.FoodId);
                if (recipe == null || recipe.Level != c.SettlementInput.RecipeLevel || c.SettlementInput.Satisfaction != state.Satisfaction || state.FeverGauge != 0 || c.SettlementInput.FeverActive != false
                    || state.EquippedFurnitureIds.Count != 0 || state.EquippedKitchenIds.Count != 0 || c.SettlementInput.NoEquippedFurnitureOrKitchen != true
                    || state.Staff.Count != 1 || state.Staff[0].Id != "STAFF11" || state.Staff[0].Level != 1 || state.Staff[0].Role != "Marketer" || state.Staff[0].Floor != "Floor1")
                    add("SOURCE_JOINT_CONDITIONS", "선택 메뉴·직원·배치·만족도·피버 조건이 시작 상태와 동시에 성립하지 않습니다.");
                if (c.TargetProductId != c.PurchaseContract.ItemId || c.NewGold != c.StartContract.InitialGold || c.TutorialGranted != c.StartContract.TutorialGold || c.TutorialSpent != 0
                    || c.TutorialNet != c.TutorialGranted || c.StartGold != state.Gold || c.StartGold != c.NewGold + c.TutorialNet || c.PurchaseCost != c.PurchaseContract.Price
                    || c.InitialDeficit != purchase.MissingGold || c.AlreadyOwned != purchase.AlreadyOwned || c.InitiallyAffordable != purchase.AlreadyAffordable || c.AdditionalConfirmedPaymentsRequired != 0
                    || c.ExpectedSettlementGold != settlement.ExpectedCoinGold || c.ConfirmedSettlementGold != settlement.ExpectedCoinGold)
                    add("SOURCE_METRIC_MISMATCH", "시작/정산/구매 핵심 수치가 계약의 재계산과 다릅니다.");
                if (!plan.InitialOwned.OrderBy(x => x).SequenceEqual(Owned(state).OrderBy(x => x)) || !plan.IncludedEventIds.SequenceEqual(state.Timeline.Select(x => x.Id))
                    || !plan.InitialUnlocks.OrderBy(x => x).SequenceEqual(new[] { "Floor1", state.UnlockedFloor }.Distinct().OrderBy(x => x)))
                    add("SOURCE_INITIAL_STATE", "보유/해금/이미 반영한 튜토리얼 사건이 생성 상태와 다릅니다.");
                var inputs = snapshot.Inputs.Concat(plan.Inputs).ToList();
                CheckAmount(inputs, StartInputId, c.StartGold, "DerivedValue", add); CheckAmount(inputs, PriceInputId, c.PurchaseCost, "SourceFact", add);
                var gold = snapshot.Currencies.SingleOrDefault(x => x != null && x.Id == "Gold");
                if (gold == null || gold.OriginalId != "UserInfo.Money" || gold.Unit != "Gold" || gold.StorageType != "Int64" || gold.Precision != 0 || gold.MinimumUnit?.Number != 1m)
                    add("SOURCE_CURRENCY_CONTRACT", "원천 Gold의 Int64/정수 최소단위 계약과 다릅니다.");
                if (!plan.Assumptions.SequenceEqual(c.Assumptions)) add("SOURCE_ANALYSIS_CONDITIONS", "원천 검토의 선택 조건이 모델과 계약 사이에서 다릅니다.");
                if (plan.Starts.Count != 1 || plan.Starts[0].CurrencyId != "Gold" || plan.Starts[0].InputId != StartInputId || plan.StartTime != 0 || plan.EndTime != 1 || plan.TimeUnit != "ModelSecond" || plan.EmitRealTime)
                    add("SOURCE_START_TIME", "선택 시작/내부 시각 계약 불일치");
                var e = plan.Events.Count == 1 ? plan.Events[0] : null;
                if (e == null || e.Id != "source-purchase-" + c.TargetProductId || e.Scope != c.CandidateId || e.Kind != "Purchase" || e.CurrencyId != "Gold" || e.AmountInputId != PriceInputId
                    || e.OwnedId != c.TargetProductId || e.Time != 1 || e.Order != 1 || e.RepeatCount != 1 || e.Repurchasable != c.PurchaseContract.Repurchasable || e.AllowFree || e.RequiresOwned.Count != 0
                    || !e.RequiresUnlock.SequenceEqual(new[] { "Floor1" }) || e.UnlockId != null || e.RequiresBalanceInputId != null || plan.Deliveries.Count != 0)
                    add("SOURCE_EVENT_POLICY", "v1 후보는 초기 잔액으로 검증된 구매 1건입니다. 미확정 수입/반복/재전달을 추가할 수 없습니다.");
                if (plan.Goals.Count != 2 || !plan.Goals.Any(g => g.Id == "can-afford" && g.Kind == "Balance" && g.CurrencyId == "Gold" && g.AmountInputId == PriceInputId)
                    || !plan.Goals.Any(g => g.Id == "purchase-completed" && g.Kind == "Owned" && g.TargetId == c.TargetProductId)) add("SOURCE_GOAL_POLICY", "가격 확보/실제 모델 소유 목표가 필요합니다.");
                if (snapshot.SourceFingerprint != Fingerprint(c.Sources) || !SourceKeys(snapshot.Sources).SequenceEqual(SourceKeys(c.Sources))
                    || !SourceKeys(c.StartContract.Sources.Concat(c.PurchaseContract.Sources).Concat(c.SettlementContract.Sources)).SequenceEqual(SourceKeys(c.Sources)))
                    add("SOURCE_DEPENDENCY_SET", "시작·정산·구매의 전체 의존 원천 집합/지문이 다릅니다.");
                foreach (var fact in c.Facts.Where(x => x.Classification != "Unresolved" && x.Classification != "Excluded"))
                    if (string.IsNullOrWhiteSpace(fact.Condition) || string.IsNullOrWhiteSpace(fact.Unit) || fact.Evidence.Count == 0 || fact.Evidence.Any(p => !c.Sources.Any(s => s.Path == p.SourcePath && s.Sha256 == p.SourceSha256)))
                        add("SOURCE_FACT_EVIDENCE", "값/정책의 단위·적용 조건·원천 근거 불완전: " + fact.Id);
            }
            catch (Exception e) when (e is InvalidOperationException || e is ArgumentException || e is NullReferenceException || e is OverflowException)
            { add("SOURCE_CONTRACT_INVALID", "필수 계약 구조/값 오류: " + e.Message); }
            return issues;
        }
        public static string ContextHash(QAEconomySourceReviewContext context)
        { var token = JObject.Parse(QAEconomyStore.ToJson(context)); token.Remove("contentHash"); return QAEconomyStore.Hash(Encoding.UTF8.GetBytes(token.ToString(Newtonsoft.Json.Formatting.None))); }
        static bool Same(object a, object b) => JToken.DeepEquals(JToken.Parse(QAEconomyStore.ToJson(a)), JToken.Parse(QAEconomyStore.ToJson(b)));
        static List<string> Owned(QAEconomySourceStartState s) => s.OwnedFurnitureIds.Concat(s.OwnedKitchenIds).Concat(s.Staff.Select(x => x.Id)).Concat(s.Recipes.Select(x => x.Id)).OrderBy(x => x, StringComparer.Ordinal).ToList();
        static IEnumerable<string> SourceKeys(IEnumerable<QAEconomySource> sources) => sources.Select(s => s.Path + "|" + s.Sha256).Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal);
        static string Fingerprint(IEnumerable<QAEconomySource> sources) => QAEconomyStore.Hash(Encoding.UTF8.GetBytes(string.Join("\n", SourceKeys(sources))));
        static QAEconomyInput Input(string id, string category, decimal? amount, List<QAEconomyProvenance> evidence, string condition)
            => new QAEconomyInput { Id = id, Name = id, Category = category, Unit = "Gold", CurrencyId = "Gold", Required = true, Approval = "Pending", Condition = condition,
                Value = amount.HasValue ? QAEconomyValue.Known(amount.Value, amount.Value.ToString(CultureInfo.InvariantCulture), 0) : QAEconomyValue.Unknown("필수 원천 계약 미확정"), Provenance = evidence };
        static void CheckAmount(List<QAEconomyInput> inputs, string id, decimal? expected, string category, Action<string, string> add)
        { var a = inputs.Where(x => x != null && x.Id == id).ToList(); if (a.Count != 1 || a[0].Value?.Number != expected || a[0].Value?.State != "Known" || a[0].Unit != "Gold" || a[0].CurrencyId != "Gold" || a[0].Category != category || string.IsNullOrWhiteSpace(a[0].Condition)) add("SOURCE_AMOUNT_MISMATCH", id); }
        static QAEconomyModelProblem Problem(string code, string message) => new QAEconomyModelProblem { Code = code, Field = "SourceReview", Message = message };
    }
}
#endif
