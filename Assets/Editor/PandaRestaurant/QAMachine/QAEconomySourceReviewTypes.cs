#if UNITY_EDITOR
using System;
using System.Collections.Generic;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomySourceCandidate
    {
        public QAEconomySnapshot Snapshot;
        public QAEconomyModelPlan Plan;
        public QAEconomySourceReviewContext Context;
    }
    [Serializable] public sealed class QAEconomySourceReviewContext
    {
        public string ContractVersion = "1", CandidateId, Policy, TargetProductId, ContentHash;
        public string PlanningApproval = "Pending", GameComparison = "NOT_VERIFIED", EconomicAssessment = "NOT_EVALUATED";
        public string Notice = "현행 소스와 고정 분석 조건에 따른 검토 결과, 실제 플레이 대조 전";
        public int ConfirmedPaymentLimit = 100;
        public decimal? NewGold, TutorialGranted, TutorialSpent, TutorialNet, StartGold,
            ExpectedSettlementGold, ConfirmedSettlementGold, InitialDeficit, PurchaseCost;
        public bool? AlreadyOwned, InitiallyAffordable;
        public int? AdditionalConfirmedPaymentsRequired;
        public QAEconomySourceStartContract StartContract;
        public QAEconomySourceStartState StartState;
        public QAEconomySourcePurchaseContract PurchaseContract;
        public QAEconomySourcePurchaseAssessment PurchaseAssessment;
        public QAEconomySettlementContract SettlementContract;
        public QAEconomySettlementInput SettlementInput;
        public QAEconomySettlementResult SettlementResult;
        public List<QAEconomySource> Sources = new List<QAEconomySource>();
        public List<QAEconomySourceFact> Facts = new List<QAEconomySourceFact>();
        public List<QAEconomyModelProblem> Issues = new List<QAEconomyModelProblem>();
        public List<string> Assumptions = new List<string>(), Exclusions = new List<string>();
    }
}
#endif
