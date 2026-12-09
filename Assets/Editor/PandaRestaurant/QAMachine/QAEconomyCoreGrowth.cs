#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomyCoreProductionEvidence
    {
        public string Status = "NOT_RUN", ReportPath, RunId, SourceHash, Scope;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)] public string EvidenceSha256;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)] public string BaselineConditionHash;
        public decimal? ExpectedSettlementGold, ActualSettlementGold, ExpectedFinalGold, ActualFinalGold,
            ExpectedScore, ActualScore, SettlementDelta, FinalGoldDelta, ScoreDelta;
        public bool? ActualNextEligible;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)] public int? ActualPrimaryQuantity;
    }
    [Serializable] public sealed class QAEconomyCoreGrowthConfiguration
    {
        public string Version = "1", RuleId = "06C-FOOD01-TABLE01_01-OWNERSHIP-V1", RulesHash;
        public string PendingEventId = "core-settlement-planned", CollectionEventId = "core-settlement-collected";
        public string FoodBaseInputId = "core.food-base.Gold", PurchasePriceInputId = "core.price.TABLE01_01";
        public QAEconomySourceStartState StartState;
        public QAEconomySettlementContract Settlement;
        public QAEconomySettlementInput SettlementInput;
        public QAEconomySourcePurchaseContract Purchase, NextPurchase;
        public List<QAEconomySource> Sources = new List<QAEconomySource>();
        public QAEconomyCoreProductionEvidence ProductionEvidence = new QAEconomyCoreProductionEvidence();
        public string GrowthMeaning = "Unique furniture ownership score is resummed; buying does not equip. TABLE01_02 eligibility is observed, not purchased. No income increase is inferred.";
    }
    [Serializable] public sealed class QAEconomyCoreGrowthTransition
    {
        public string EventId, Outcome, Reason, Kind;
        public long ProcessingIndex;
        public decimal Time, GoldBefore, GoldAfter, ScoreBefore, ScoreAfter;
        public bool NextEligibleBefore, NextEligibleAfter;
        public int PrimaryQuantity;
    }
    [Serializable] public sealed class QAEconomyCoreGrowthResult
    {
        public string RuleId, RulesHash, CalculationKind = "SOURCE_RULE_CALCULATED_FROM_FROZEN_INPUTS";
        public string ProductionComparison = "NOT_RUN", IncomeEffect = "NO_EFFECT_FROM_OWNERSHIP_ONLY_PURCHASE";
        public decimal InitialScore, Score, PlannedGold, ConfirmedSettlementGold;
        public int UncollectedTip;
        public bool Planned, Collected, InitialNextEligible, NextEligible;
        public QAEconomySettlementResult Calculation;
        public QAEconomyCoreProductionEvidence ProductionEvidence;
        public List<QAEconomyCoreGrowthTransition> Transitions = new List<QAEconomyCoreGrowthTransition>();
    }

    // Source-backed optional contract; all balances remain in QAEconomyModelSession.
    public static class QAEconomyCoreGrowth
    {
        public static string RulesHash(QAEconomyCoreGrowthConfiguration c) => c == null ? null :
            QAEconomyStore.Hash(Encoding.UTF8.GetBytes(QAEconomyStore.ToJson(new { c.Version, c.RuleId, c.StartState, c.Settlement, c.SettlementInput, c.Purchase, c.NextPurchase, c.Sources, c.GrowthMeaning })));
        public static IEnumerable<string> RequiredInputs(QAEconomyCoreGrowthConfiguration c)
            => c == null ? Enumerable.Empty<string>() : new[] { c.FoodBaseInputId, c.PurchasePriceInputId };
        public static void Remap(QAEconomyCoreGrowthConfiguration c, string from, string to)
        { if(c==null)return; if(c.FoodBaseInputId==from)c.FoodBaseInputId=to; if(c.PurchasePriceInputId==from)c.PurchasePriceInputId=to; }
        public static QAEconomySettlementResult Calculate(QAEconomyCoreGrowthConfiguration c, decimal foodBase)
        {
            if (foodBase < 0 || foodBase > int.MaxValue || decimal.Truncate(foodBase) != foodBase) throw new ArgumentException("FOOD01 base price requires exact Int32 Gold.");
            var rule = QAEconomyModelEngine.Copy(c.Settlement);
            // A scenario override is an explicit experiment; the original captured rule is untouched.
            rule.BaseSellPrice = (int)foodBase; rule.ContentHash = QAEconomySourceSettlement.ContractHash(rule);
            var result = QAEconomySourceSettlement.Evaluate(rule, c.SettlementInput);
            if (result.Status != "READY" || !result.ExpectedCoinGold.HasValue || !result.PendingTipAfter.HasValue)
                throw new InvalidOperationException("Selected settlement calculation blocked: " + string.Join("; ", result.Issues));
            return result;
        }
        public static List<QAEconomyModelProblem> Validate(QAEconomySnapshot snapshot, QAEconomyModelPlan p)
        {
            var issues = new List<QAEconomyModelProblem>(); var c = p?.CoreGrowth; if(c==null)return issues;
            Action<string> add = s => issues.Add(new QAEconomyModelProblem { Code="CORE_GROWTH_CONTRACT", Field="CoreGrowth", Message=s });
            try
            {
                if(c.Version!="1" || c.RulesHash!=RulesHash(c)) add("Fixed source rule fingerprint differs.");
                if(c.StartState==null || !c.StartState.CanUse || c.StartState.Issues.Count!=0 || c.StartState.OwnedFurnitureIds.Count!=0 || c.StartState.OwnedKitchenIds.Count!=0 || c.StartState.EquippedFurnitureIds.Count!=0 || c.StartState.EquippedKitchenIds.Count!=0) add("This narrow source start requires confirmed empty furniture/kitchen ownership and equipment.");
                if(c.Purchase?.ItemId!="TABLE01_01" || c.NextPurchase?.ItemId!="TABLE01_02" || c.Purchase.Issues.Count!=0 || c.NextPurchase.Issues.Count!=0 || !c.Purchase.StaticRegistrationConfirmed || !c.NextPurchase.StaticRegistrationConfirmed || c.Purchase.CurrencyId!="Gold" || c.NextPurchase.CurrencyId!="Gold" || c.Purchase.UnlockCondition!="None" || c.NextPurchase.UnlockCondition!="None") add("The two source table contracts are incomplete.");
                if(c.Settlement==null || c.Settlement.ContentHash!=QAEconomySourceSettlement.ContractHash(c.Settlement)) add("Settlement source contract changed.");
                if(p.Policies!=null) add("This source path uses one explicit purchase; automatic policy actions are not part of its declared contract.");
                if(p.InitialOwned.Any(x=>x!="FOOD01"&&x!="STAFF11"&&x!="TABLE01_01")) add("Unsupported initial owned ID; its score/effect is unknown.");
                if(!p.InitialOwned.Contains("FOOD01") || !p.InitialOwned.Contains("STAFF11") || !p.InitialUnlocks.Contains("Floor1")) add("Required source start recipe/staff/floor is absent.");
                if(p.InitialUnlocks.Any(x=>x!="Floor1")) add("Additional initial unlock state is outside this path.");
                var all = snapshot.Inputs.Concat(p.Inputs).ToDictionary(x=>x.Id,StringComparer.Ordinal);
                foreach(string id in RequiredInputs(c)) if(!all.ContainsKey(id) || all[id].CurrencyId!="Gold" || all[id].Unit!="Gold" || all[id].Value?.State!="Known" || !all[id].Value.Number.HasValue) add("Required exact Gold input missing: "+id);
                if(issues.Count==0) Calculate(c,all[c.FoodBaseInputId].Value.Number.Value);
                var pending=p.Events.SingleOrDefault(x=>x.Id==c.PendingEventId); var collect=p.Events.SingleOrDefault(x=>x.Id==c.CollectionEventId);
                if(pending==null || collect==null || pending.Kind!="PlannedIncome" || collect.Kind!="Income" || pending.CurrencyId!="Gold" || collect.CurrencyId!="Gold" || pending.AmountInputId!=c.FoodBaseInputId || collect.AmountInputId!=c.FoodBaseInputId || pending.RepeatCount!=1 || collect.RepeatCount!=1 || pending.Time>collect.Time || (pending.Time==collect.Time&&pending.Order>=collect.Order)) add("One planned receipt must precede one collection, using the frozen formula input.");
                if(p.Events.Any(x=>x.Id!=c.PendingEventId&&x.Id!=c.CollectionEventId&&(x.Kind!="Purchase"||x.OwnedId!="TABLE01_01"||x.AmountInputId!=c.PurchasePriceInputId||x.Repurchasable||x.CurrencyId!="Gold"))) add("Only one selected table purchase definition is supported beside the receipt.");
                if(p.Events.Count(x=>x.Kind=="Purchase")!=1) add("Exactly one primary table purchase definition is required.");
                if(p.Deliveries.Any(x=>!string.IsNullOrEmpty(x.OverrideAmountInputId))) add("Formula/purchase redelivery amount changes require a new scenario, not a changed receipt payload.");
                if(p.Goals.Any(x=>x.Kind=="PurchaseEligible"&&x.TargetId!="TABLE01_02")) add("Only TABLE01_02 next-purchase eligibility is linked.");
                if(c.StartState.Score<0 || c.StartState.Score>int.MaxValue || decimal.Truncate(c.StartState.Score)!=c.StartState.Score) add("Initial base score is not an exact supported value.");
            }
            catch(Exception e) when(e is ArgumentException||e is InvalidOperationException||e is NullReferenceException||e is OverflowException)
            { add("Incomplete source-growth contract: "+e.Message); }
            return issues;
        }

        public static QAEconomyExperimentCandidate Create(string root)
        {
            var startContract=QAEconomySourceStartBuilder.ReadContract(root); var start=QAEconomySourceStartBuilder.Build(startContract);
            var settlement=QAEconomySourceSettlement.ReadContract(root); var purchase=QAEconomySourcePurchase.ReadContract(root,"TABLE01_01"); var next=QAEconomySourcePurchase.ReadContract(root,"TABLE01_02");
            if(!start.CanUse || settlement.Status!="READY" || purchase.Issues.Count!=0 || next.Issues.Count!=0)
                throw new InvalidOperationException("Current source contract blocked: "+string.Join("; ",start.Issues.Select(x=>x.Message).Concat(settlement.Issues).Concat(purchase.Issues.Select(x=>x.Message)).Concat(next.Issues.Select(x=>x.Message))));
            var c=new QAEconomyCoreGrowthConfiguration { StartState=start, Settlement=settlement, SettlementInput=QAEconomySourceSettlement.CreateEarlyCondition(settlement), Purchase=purchase, NextPurchase=next };
            c.Sources=startContract.Sources.Concat(settlement.Sources).Concat(purchase.Sources).Concat(next.Sources).GroupBy(x=>x.Path,StringComparer.OrdinalIgnoreCase).Select(g=> {
                if(g.Select(x=>x.Sha256).Distinct().Count()!=1)throw new InvalidOperationException("Source changed while capturing: "+g.Key); return g.First(); }).OrderBy(x=>x.Path,StringComparer.Ordinal).ToList();
            c.RulesHash=RulesHash(c);
            var s=QAEconomyModelExamples.CreateSelfTestSnapshot(); s.SnapshotId="core-growth-"+Guid.NewGuid().ToString("N");
            s.Currencies=s.Currencies.Where(x=>x.Id=="Gold").ToList(); s.Sources=c.Sources;
            s.SourceFingerprint=QAEconomyStore.Hash(Encoding.UTF8.GetBytes(string.Join("\n",c.Sources.Select(x=>x.Path+":"+x.Sha256))));
            s.Scope="06C selected source FOOD01 settlement and TABLE01_01 ownership/next table eligibility; no production API";
            s.Notes=new List<string>{s.Scope}; s.Inputs.Clear();
            Action<string,string,decimal,IEnumerable<QAEconomySourceFact>> input=(id,name,value,facts)=> {
                var v=QAEconomyModelExamples.Amount(id,"Gold","Gold",value); v.Name=name; v.Category="SourceDerived";v.Condition="Frozen selected source condition; edits are explicit scenario assumptions";
                v.Provenance=facts.SelectMany(x=>x.Evidence).Select(x=>QAEconomyModelEngine.Copy(x)).ToList();
                if(v.Provenance.Count==0)throw new InvalidOperationException("Missing source input evidence: "+id);
                foreach(var e in v.Provenance)e.EvidenceKind="SourceDerived";
                s.Inputs.Add(v);
            };
            input("core.start.Gold","준비/Skip 이후 시작 Gold · 지급 이미 포함",start.Gold,startContract.Facts);
            input(c.FoodBaseInputId,"FOOD01 원천 판매 기본 가격 · 정산 산식 입력",settlement.BaseSellPrice,settlement.Facts.Where(x=>x.Id=="food.base-price"));
            input(c.PurchasePriceInputId,"TABLE01_01 원천 구매 가격",purchase.Price,purchase.Facts.Where(x=>x.Id=="target-catalog-row"));
            s.ContentHash=QAEconomyStore.ComputeContentHash(s);
            var p=new QAEconomyModelPlan { ModelId="core-growth-source",ScenarioId="core-growth-source-scenario",Name="06C 정산·Gold 구매·평점 성장",Purpose="REFERENCE_SAMPLE",PurposeEvidence=s.Scope,Source="06C source contracts / "+c.RulesHash,ScenarioSource="06C_CORE_GROWTH",SnapshotId=s.SnapshotId,SnapshotFingerprint=s.SourceFingerprint,Scope=s.Scope,StartTime=0,EndTime=4,CoreGrowth=c,
                InitialOwned=new List<string>{"FOOD01","STAFF11"},InitialUnlocks=new List<string>{"Floor1"},IncludedEventIds=start.Timeline.Select(x=>x.Id).ToList(),
                Assumptions=new List<string>{"명시된 준비/Skip 완료 이후 시작 상태; 이미 반영된 튜토리얼 지급은 수입으로 다시 더하지 않음.","FOOD01 level1/CUSTOMER01 주문1/만족도0/피버 비활성/추가효과없음. 정산 산식을 입력에서 계산하며 생산 결과 재생이 아님.","t1 예정(delta0), t2 유효 수거 확정, t3 구매. ModelSecond는 순서 좌표이며 실제 플레이 시간 아님.","팁은 별도 미수거 풀로 남음. 구매는 소유만 추가·점수 재합산; 장착/수입 증가 없음. 다음 TABLE01_02는 자격만 평가하며 구매하지 않음.","정상 시작 지원금으로 이미 구매 가능해도 그대로 기록. 생산 관찰은 별도 실행이며 모델이 자동 실행하지 않음."} };
            p.Starts.Add(new QAEconomyModelBalance{CurrencyId="Gold",InputId="core.start.Gold"});
            p.Events.Add(new QAEconomyModelEvent{Id=c.PendingEventId,Scope="core-receipt-one",Kind="PlannedIncome",CurrencyId="Gold",AmountInputId=c.FoodBaseInputId,Time=1,Order=10});
            p.Events.Add(new QAEconomyModelEvent{Id=c.CollectionEventId,Scope="core-receipt-one",Kind="Income",CurrencyId="Gold",AmountInputId=c.FoodBaseInputId,Time=2,Order=20});
            p.Events.Add(new QAEconomyModelEvent{Id="core-table-purchase",Scope="core-purchase-one",Kind="Purchase",CurrencyId="Gold",AmountInputId=c.PurchasePriceInputId,OwnedId=purchase.ItemId,Time=3,Order=30,RequiresUnlock=new List<string>{"Floor1"}});
            p.Goals.Add(new QAEconomyModelGoal{Id="core-primary-owned",Kind="Owned",TargetId=purchase.ItemId});
            p.Goals.Add(new QAEconomyModelGoal{Id="core-next-table-eligible",Kind="PurchaseEligible",TargetId=next.ItemId});
            return new QAEconomyExperimentCandidate{Snapshot=s,Plan=QAEconomyExperiments.Create(s,p,"06C 원천 정산·구매·성장 A","원천 조건 A와 단일 가격/정산 기본 가격 변경 B 비교")};
        }
    }
}
#endif
