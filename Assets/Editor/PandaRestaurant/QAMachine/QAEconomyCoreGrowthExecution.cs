#if UNITY_EDITOR
using System;
using System.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    public sealed partial class QAEconomyModelSession
    {
        void InitializeCoreGrowth()
        {
            var c=plan.CoreGrowth;if(c==null)return;
            decimal score=CoreScore(owned.ContainsKey(c.Purchase.ItemId));
            bool eligible=CoreEligible(score,totals["Gold"].End);
            Result.CoreGrowth=new QAEconomyCoreGrowthResult { RuleId=c.RuleId,RulesHash=c.RulesHash,InitialScore=score,Score=score,InitialNextEligible=eligible,NextEligible=eligible,
                ProductionEvidence=QAEconomyModelEngine.Copy(c.ProductionEvidence) };
        }
        decimal CoreScore(bool hasPrimary)
        { var c=plan.CoreGrowth; decimal score=checked(c.StartState.Score+(hasPrimary?c.Purchase.AddScore:0));if(score>int.MaxValue)throw new OverflowException("Ownership score exceeds Int32.");return score; }
        bool CoreEligible(decimal score,decimal gold)
        { var c=plan.CoreGrowth;return score>=c.NextPurchase.RequiredScore&&gold>=c.NextPurchase.Price&&!owned.ContainsKey(c.NextPurchase.ItemId)&&unlocked.Contains("Floor1"); }
        decimal CoreAmount(QAEconomyModelEvent e,string amountId)
        {
            var c=plan.CoreGrowth;
            if(c==null||(e.Id!=c.PendingEventId&&e.Id!=c.CollectionEventId))return Amount(amountId);
            var calculation=QAEconomyCoreGrowth.Calculate(c,Amount(amountId));
            return calculation.ExpectedCoinGold.Value;
        }
        bool CoreSpecialOrReject(QAEconomyModelEvent e,QAEconomyModelLedgerEntry row)
        {
            var c=plan.CoreGrowth;var g=Result.CoreGrowth;if(c==null)return false;
            if(e.Id==c.PendingEventId)
            {
                if(StopRequested())return true;
                g.Calculation=QAEconomyCoreGrowth.Calculate(c,Amount(c.FoodBaseInputId));g.Planned=true;g.PlannedGold=row.RequestedAmount.Value;g.UncollectedTip=g.Calculation.PendingTipAfter.Value;
                row.Outcome="PENDING";row.Reason="Source formula calculated: coin is planned, not credited; separate tip pool remains uncollected.";Record(row);return true;
            }
            if(e.Id==c.CollectionEventId&&(!g.Planned||g.Collected))
            { Reject(row,"REJECTED",g.Collected?"Receipt was already collected.":"No confirmed planned receipt exists before collection.");return true; }
            if(e.Kind=="Purchase"&&g.Score<c.Purchase.RequiredScore)
            { Reject(row,"REJECTED","Source purchase rating requirement is not satisfied.");return true; }
            return false;
        }
        void CoreCommit(QAEconomyModelEvent e,decimal score,decimal nextGold)
        {
            var c=plan.CoreGrowth;var g=Result.CoreGrowth;if(c==null)return;
            g.Score=score;g.NextEligible=CoreEligible(score,nextGold);
            if(e.Id==c.CollectionEventId){g.Collected=true;g.ConfirmedSettlementGold=g.PlannedGold;}
        }
        void RecordCoreTransition(QAEconomyModelLedgerEntry row)
        {
            var c=plan.CoreGrowth;var g=Result.CoreGrowth;if(c==null)return;
            var previous=g.Transitions.LastOrDefault();
            g.Transitions.Add(new QAEconomyCoreGrowthTransition { EventId=row.EventId,Kind=row.Kind,Outcome=row.Outcome,Reason=row.Reason,ProcessingIndex=row.ProcessingIndex,Time=row.Time,
                GoldBefore=row.Before??totals["Gold"].End,GoldAfter=row.After??totals["Gold"].End,ScoreBefore=previous?.ScoreAfter??g.InitialScore,ScoreAfter=g.Score,
                NextEligibleBefore=previous?.NextEligibleAfter??g.InitialNextEligible,NextEligibleAfter=g.NextEligible,PrimaryQuantity=owned.ContainsKey(c.Purchase.ItemId)?owned[c.Purchase.ItemId]:0 });
        }
    }
}
#endif
