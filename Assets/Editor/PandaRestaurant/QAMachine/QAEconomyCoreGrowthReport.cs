#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;

namespace PandaRestaurant.Editor.QAMachine
{
    public static class QAEconomyCoreGrowthReport
    {
        static string N(decimal? x)=>x.HasValue?x.Value.ToString("G29",CultureInfo.InvariantCulture):"미수집";
        static string H(string s)=>WebUtility.HtmlEncode(QAReportWriter.SanitizeFull(s??"미수집"));
        public static IEnumerable<KeyValuePair<string,string>> Summary(QAEconomyModelResult r)
        {
            var c=r?.Plan?.CoreGrowth;var g=r?.CoreGrowth;if(c==null)yield break;
            yield return new KeyValuePair<string,string>("06C 규칙 / 원천",c.RuleId+" / "+c.RulesHash);
            yield return new KeyValuePair<string,string>("시작 조건", "Gold " + N(r.Snapshot.Inputs.Concat(r.Plan.Inputs).FirstOrDefault(x=>x.Id==r.Plan.Starts.FirstOrDefault(y=>y.CurrencyId=="Gold")?.InputId)?.Value?.Number) + " / 원천 기본 평점 " + N(c.StartState.Score) + " / 보유 " + string.Join(", ",r.Plan.InitialOwned) + " / 해금 " + string.Join(", ",r.Plan.InitialUnlocks));
            yield return new KeyValuePair<string,string>("상품·성장 조건", c.Purchase.ItemId + " 원천 가격 " + N(c.Purchase.Price) + " → 선택 가격 " + N(r.Snapshot.Inputs.Concat(r.Plan.Inputs).FirstOrDefault(x=>x.Id==c.PurchasePriceInputId)?.Value?.Number) + " Gold / 소유 평점 " + N(c.Purchase.AddScore) + "; 다음 " + c.NextPurchase.ItemId + " 요구 평점 " + N(c.NextPurchase.RequiredScore) + " / Gold " + N(c.NextPurchase.Price));
            yield return new KeyValuePair<string,string>("계산 구분",g?.CalculationKind??"NOT_RUN");
            yield return new KeyValuePair<string,string>("정산 예정 / 확정",g==null?"미실행":N(g.PlannedGold)+" / "+N(g.ConfirmedSettlementGold)+" Gold; 예정은 입금 아님");
            yield return new KeyValuePair<string,string>("별도 팁",g==null?"미수집":g.UncollectedTip+" · 미수거, Gold 수입에 포함하지 않음");
            yield return new KeyValuePair<string,string>("소유 평점",g==null?"미수집":N(g.InitialScore)+" → "+N(g.Score)+"; 전체 선택 소유에서 재합산");
            yield return new KeyValuePair<string,string>("TABLE01_02 다음 구매 자격",g==null?"미수집":g.InitialNextEligible+" → "+g.NextEligible+" (평점·Gold·층·미보유; 실제 구매/해금 아님)");
            yield return new KeyValuePair<string,string>("수입 성장 효과",c.GrowthMeaning);
            yield return new KeyValuePair<string,string>("생산 관찰",(g?.ProductionEvidence?.Status??c.ProductionEvidence?.Status??"NOT_RUN")+" / "+(c.ProductionEvidence?.ReportPath??"미수집"));
            var e=g?.ProductionEvidence??c.ProductionEvidence;
            yield return new KeyValuePair<string,string>("실제 대조 축",g?.ProductionComparison??"NOT_RUN");
            yield return new KeyValuePair<string,string>("관찰 범위 / 실행 / 파일 지문",(e?.Scope??"미수집")+" / "+(e?.RunId??"미수집")+" / "+(e?.EvidenceSha256??"미수집"));
            yield return new KeyValuePair<string,string>("모델 / 생산 실제 / 실제−모델 · 정산",N(e?.ExpectedSettlementGold)+" / "+N(e?.ActualSettlementGold)+" / "+N(e?.SettlementDelta));
            yield return new KeyValuePair<string,string>("모델 / 생산 실제 / 실제−모델 · 종료 Gold",N(e?.ExpectedFinalGold)+" / "+N(e?.ActualFinalGold)+" / "+N(e?.FinalGoldDelta));
            yield return new KeyValuePair<string,string>("모델 / 생산 실제 / 실제−모델 · 평점",N(e?.ExpectedScore)+" / "+N(e?.ActualScore)+" / "+N(e?.ScoreDelta));
            yield return new KeyValuePair<string,string>("경제 적정성","NOT_EVALUATED; ModelSecond 순서 좌표, 현실 일수 환산 없음");
        }
        public static string Html(QAEconomyModelResult r)
        {
            if(r?.Plan?.CoreGrowth==null)return "";
            var b=new StringBuilder("<h3>06C 원천 정산·구매·성장</h3><table><tr><th>항목</th><th>저장된 결과</th></tr>");
            foreach(var x in Summary(r))b.Append("<tr><td>").Append(H(x.Key)).Append("</td><td>").Append(H(x.Value)).Append("</td></tr>");
            b.Append("</table><table><tr><th>시각 / 사건</th><th>판정</th><th>Gold 전 → 후</th><th>평점 전 → 후</th><th>다음 자격 전 → 후</th></tr>");
            foreach(var x in r.CoreGrowth?.Transitions??new List<QAEconomyCoreGrowthTransition>())b.Append("<tr><td>").Append(H(N(x.Time)+" / "+x.EventId)).Append("</td><td>").Append(H(x.Outcome+" / "+x.Reason)).Append("</td><td>").Append(H(N(x.GoldBefore)+" → "+N(x.GoldAfter))).Append("</td><td>").Append(H(N(x.ScoreBefore)+" → "+N(x.ScoreAfter))).Append("</td><td>").Append(H(x.NextEligibleBefore+" → "+x.NextEligibleAfter)).Append("</td></tr>");
            return b.Append("</table><details><summary>고정 원천·산식 입력·실제 관찰 연결 원문</summary><pre>").Append(H(QAEconomyStore.ToJson(new{r.Plan.CoreGrowth,Result=r.CoreGrowth}))).Append("</pre></details>").ToString();
        }
        static string C(string s)=>"\""+(s??"").Replace("\"","\"\"")+"\"";
        public static string Csv(QAEconomyModelResult r)
        {
            var b=new StringBuilder("run_id,input_hash,type,event_id,time,kind,outcome,gold_before,gold_after,score_before,score_after,next_eligible_before,next_eligible_after,reason\r\n");
            foreach(var x in r.CoreGrowth?.Transitions??new List<QAEconomyCoreGrowthTransition>())b.AppendLine(string.Join(",",new[]{r.RunId,r.InputHash,"transition",x.EventId,N(x.Time),x.Kind,x.Outcome,N(x.GoldBefore),N(x.GoldAfter),N(x.ScoreBefore),N(x.ScoreAfter),x.NextEligibleBefore.ToString(),x.NextEligibleAfter.ToString(),x.Reason}.Select(C)));
            foreach(var x in Summary(r))b.AppendLine(string.Join(",",new[]{r.RunId,r.InputHash,"summary",x.Key,"","","","","","","","","",x.Value}.Select(C)));
            return b.ToString();
        }
    }
}
#endif
