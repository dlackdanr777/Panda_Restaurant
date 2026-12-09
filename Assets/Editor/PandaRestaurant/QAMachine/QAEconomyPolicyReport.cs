#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using Newtonsoft.Json;

namespace PandaRestaurant.Editor.QAMachine
{
    // Read-only projection of the existing session's committed result; no economic calculation.
    public static class QAEconomyPolicyReport
    {
        public static Dictionary<string, string> Summary(QAEconomyModelResult model)
        {
            var rows = new Dictionary<string, string>(); var p = model?.Policy;
            if (p == null) { rows["정책 기록"] = "NOT_COLLECTED · 구형 고정 사건 모델; 자동 정책 없음"; return rows; }
            rows["정책 ID / 버전 / 입력 지문"] = p.ConfigurationId + " / " + p.ConfigurationVersion + " / " + p.InputFingerprint;
            rows["출처 / 가정"] = p.EvidenceKind + " / " + p.Source + " / " + p.Assumption;
            rows["시간 의미"] = p.TimeMeaning;
            rows["수입 제한"] = p.IncomeLimitation;
            var n = p.Counts;
            rows["판단 / 대기 / 행동 제안"] = n == null ? "NOT_COLLECTED" : n.Decisions + " / " + n.Waiting + " / " + n.Proposals;
            rows["이미 보유 등 행동 생략"] = n == null ? "NOT_COLLECTED" : n.Skipped.ToString(CultureInfo.InvariantCulture);
            rows["전체 후보 / 새 행동 / 기존 행동 재전달"] = n == null ? "NOT_COLLECTED" : n.Candidates + " / " + n.Proposals + " / " + n.Redeliveries;
            rows["정책 거래 확정 / 거절 / 중복 / 충돌 / 오류"] = n == null ? "NOT_COLLECTED" : n.Committed + " / " + n.Rejected + " / " + n.Duplicate + " / " + n.Conflicts + " / " + n.Errors;
            rows["정책 제어 처리 / 미처리"] = n == null ? "NOT_COLLECTED" : n.ControlsProcessed + " / " + n.ControlsUnprocessed;
            rows["전체 거래 시도 / 전체 원장 행"] = (model.Counts?.Attempted.ToString(CultureInfo.InvariantCulture) ?? "NOT_COLLECTED") + " / " + (model.Ledger?.Count.ToString(CultureInfo.InvariantCulture) ?? "NOT_COLLECTED") + " (서로 다른 단위)";
            var a = p.Advertisement;
            rows["광고 상태"] = a == null ? "NOT_COLLECTED" : a.Enabled ? a.State + " · 분석용 모의 완료" : "DISABLED · 명시 비활성; 알려진 지급 0";
            rows["광고 요청 / 모의 완료 / 성공 지급"] = a == null ? "NOT_COLLECTED" : a.Requests + " / " + a.MockCompletions + " / " + a.SuccessCommits;
            rows["광고 상한 / 쿨다운 거절 / 중복"] = a == null ? "NOT_COLLECTED" : a.CapRejected + " / " + a.CooldownRejected + " / " + a.Duplicate;
            rows["광고 실패 / 취소 / 마지막 성공 시각"] = a == null ? "NOT_COLLECTED" : a.Failed + " / " + a.Cancelled + " / " + Number(a.LastSuccessfulTime);
            var c = p.Cash;
            rows["현금 상태 / 통화 / 단위"] = c == null ? "NOT_COLLECTED" : c.Enabled ? c.State + " / " + c.CurrencyId + " / " + c.Unit : "DISABLED · 통화·예산 N/A; 현금 지출 0";
            rows["초기 예산 / 확정 지출 / 남은 예산"] = c == null ? "NOT_COLLECTED" : Number(c.InitialBudget) + " / " + Number(c.Spent) + " / " + Number(c.RemainingBudget);
            rows["가정 상품 / 버전 / 확정 구매 수"] = c == null ? "NOT_COLLECTED" : c.Enabled ? c.ProductId + " / " + c.ProductVersion + " / " + c.Purchases : "N/A · 유료 정책 비활성";
            rows["상품별 지급 합계"] = c == null ? "NOT_COLLECTED" : c.Enabled ? string.Join("; ", (c.Grants ?? new List<QAEconomyPolicyGrantTotal>()).Select(g => g.CurrencyId + " " + Number(g.Amount))) : "0 · 명시 비활성";
            return rows;
        }

        public static string RenderHtml(QAEconomyModelResult model)
        {
            if (model?.Plan?.Policies == null && model?.Policy == null) return "";
            var h = new StringBuilder("<h3>분석용 경제 정책 · 실제 광고·결제 아님</h3><table><tr><th>항목</th><th>고정 결과</th></tr>");
            foreach (var row in Summary(model)) h.Append("<tr><th>").Append(H(row.Key)).Append("</th><td>").Append(H(row.Value)).Append("</td></tr>");
            h.Append("</table><p>현금과 재화는 합산하지 않습니다. 거래 한 건의 비용·복수 지급은 같은 거래 ID로 추적합니다. 원장 행 수는 거래 수가 아닙니다. 모델 구매 기록은 실제 영수증이 아닙니다.</p>");
            h.Append("<details><summary>정책 판단·대기·제안·확정과 공통 ID</summary><table><tr><th>정책 / 판단 / 행동</th><th>거래 / 전달</th><th>종류 / 시각</th><th>결과 / 이유</th><th>원장 행 수</th></tr>");
            foreach (var t in model.Policy?.Transactions ?? new List<QAEconomyPolicyTransactionRecord>())
                h.Append("<tr><td>").Append(H(t.PolicyId + " / " + t.DecisionId + " / " + t.ActionId)).Append("</td><td>").Append(H(t.TransactionId + " / " + t.DeliveryId))
                    .Append("</td><td>").Append(H(t.Kind + " / " + Number(t.Time))).Append("</td><td>").Append(H(t.Outcome + " / " + t.Reason)).Append("</td><td>").Append(t.LedgerRows).Append("</td></tr>");
            h.Append("</table><h4>정책·행동·거래에 연결된 원장 행</h4><table><tr><th>정책 / 판단 / 행동</th><th>거래 / 전달 / 사건</th><th>재화 / 시각</th><th>증감 / 전 / 후</th><th>상태</th></tr>");
            foreach (var e in model.Ledger ?? new List<QAEconomyModelLedgerEntry>())
                if (!string.IsNullOrEmpty(e.TransactionId))
                    h.Append("<tr><td>").Append(H(e.PolicyId + " / " + e.DecisionId + " / " + e.ActionId)).Append("</td><td>").Append(H(e.TransactionId + " / " + e.DeliveryId + " / " + e.EventId))
                        .Append("</td><td>").Append(H(e.CurrencyId + " / " + Number(e.Time))).Append("</td><td>").Append(H(Number(e.Delta) + " / " + Number(e.Before) + " / " + Number(e.After)))
                        .Append("</td><td>").Append(H(e.Outcome)).Append("</td></tr>");
            h.Append("</table><pre>").Append(H(Json(model.Policy))).Append("</pre></details><details><summary>고정 정책 설정·시간·출처</summary><pre>")
                .Append(H(Json(model.Plan?.Policies))).Append("</pre></details><p>전체 연결 기록: economy-policy.csv. 목표의 FirstEventId는 원장 EventId와 연결되며 정책 판단·행동·거래 ID를 추적할 수 있습니다.</p>");
            return h.ToString();
        }

        public static string Csv(QAEconomyModelResult model)
        {
            var s = new StringBuilder("run_id,input_hash,policy_input_hash,type,policy_id,decision_id,action_id,transaction_id,delivery_id,event_id,item_id,model_time,status,record_json\r\n");
            Action<string,string,string,string,string,string,string,string,decimal?,string,object> row = (type,policy,decision,action,transaction,delivery,evt,id,time,status,value) =>
                s.AppendLine(string.Join(",", new[] { model.RunId, model.InputHash, model.Policy?.InputFingerprint, type, policy, decision, action, transaction, delivery, evt, id, Number(time), status, Json(value) }.Select(QAReportWriter.CsvFull)));
            row("configuration", model.Policy?.ConfigurationId, null,null,null,null,null,null,null,"FIXED_INPUT",model.Plan?.Policies);
            foreach(var item in Summary(model)) row("summary", model.Policy?.ConfigurationId,null,null,null,null,null,item.Key,null,"RECORDED",item.Value);
            foreach(var d in model.Policy?.Decisions ?? new List<QAEconomyPolicyDecisionRecord>()) row("decision",d.PolicyId,d.DecisionId,d.ActionId,null,null,d.TriggerId,d.StateFingerprint,d.Time,d.Outcome,d);
            foreach(var a in model.Policy?.Actions ?? new List<QAEconomyPolicyActionRecord>()) row("action",a.PolicyId,a.DecisionId,a.ActionId,a.TransactionId,a.DeliveryId,null,null,a.Time,a.Outcome,a);
            foreach(var t in model.Policy?.Transactions ?? new List<QAEconomyPolicyTransactionRecord>()) row("transaction",t.PolicyId,t.DecisionId,t.ActionId,t.TransactionId,t.DeliveryId,null,t.ProductId,t.Time,t.Outcome,t);
            foreach(var a in model.Policy?.Advertisement?.Records ?? new List<QAEconomyAdRecord>()) row("advertisement",a.PolicyId,null,null,a.TransactionId,a.DeliveryId,a.RequestId,a.CompletionId,a.Time,a.Outcome,a);
            row("advertisement_summary",model.Plan?.Policies?.Advertisement?.Id,null,null,null,null,null,null,null,model.Policy?.Advertisement?.State,model.Policy?.Advertisement);
            row("cash_summary",model.Plan?.Policies?.Paid?.Id,null,null,null,null,null,model.Policy?.Cash?.ProductId,null,model.Policy?.Cash?.State,model.Policy?.Cash);
            foreach(var e in model.Ledger ?? new List<QAEconomyModelLedgerEntry>()) row("ledger",e.PolicyId,e.DecisionId,e.ActionId,e.TransactionId,e.DeliveryId,e.EventId,e.CurrencyId,e.Time,e.Outcome,e);
            foreach(var g in model.Goals ?? new List<QAEconomyModelGoalResult>()) row("goal",null,null,null,null,null,g.FirstEventId,g.Id,g.FirstTime,g.Status,g);
            return s.ToString();
        }
        static string Number(decimal? value) => value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "N/A";
        static string Json(object value) => JsonConvert.SerializeObject(value, Formatting.None, QAEconomyModelEngine.JsonSettings);
        static string H(string value) => WebUtility.HtmlEncode(QAReportWriter.SanitizeFull(value));
    }
}
#endif
