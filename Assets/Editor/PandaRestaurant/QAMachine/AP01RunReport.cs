#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine.AutoPlay
{
    // Reports observed events only; a command being accepted is not proof of
    // payment, placement, cleanup or a successful business cycle.
    internal static class AP01RunReport
    {
        internal static string Write(string id, APPlaySession session, string end, JObject initial, JObject cleanup, JArray errors, JObject goldLedger = null)
        {
            if (string.IsNullOrWhiteSpace(id) || !id.StartsWith("AP01B-", StringComparison.Ordinal)
                || id.Any(c => !char.IsLetterOrDigit(c) && c != '-')) throw new ArgumentException("Invalid owned run ID.");
            if (session == null) throw new ArgumentNullException(nameof(session));
            string directory = QAReportWriter.CreateDirectory(id);
            var first = session.Events.FirstOrDefault(x => x.Gold.HasValue && x.LifetimeIncome.HasValue);
            var last = session.Events.LastOrDefault(x => x.Gold.HasValue && x.LifetimeIncome.HasValue);
            long? income = null, spend = null;
            if (first != null && last != null && last.LifetimeIncome >= first.LifetimeIncome)
            {
                try
                {
                    income = checked(last.LifetimeIncome.Value - first.LifetimeIncome.Value);
                    long derivedSpend = checked(first.Gold.Value + income.Value - last.Gold.Value);
                    if (derivedSpend >= 0) spend = derivedSpend;
                }
                catch (OverflowException) { income = null; spend = null; }
            }
            var events = new JArray(session.Events.Select(e => new JObject {
                ["playSeconds"] = e.PlaySeconds, ["processingSeconds"] = e.ProcessingSeconds,
                ["kind"] = QAReportWriter.Sanitize(e.Kind), ["detail"] = QAReportWriter.Sanitize(e.Detail),
                ["gold"] = e.Gold, ["diamonds"] = e.Diamonds, ["positiveGoldTotal"] = e.LifetimeIncome,
                ["score"] = e.Score, ["waitingPeople"] = e.WaitingPeople,
                ["goalOwned"] = e.GoalOwned, ["goalEquipped"] = e.GoalEquipped }));
            var report = new JObject {
                ["schema"] = "AP01B-observation-v1", ["runId"] = id, ["status"] = "INCONCLUSIVE",
                ["reason"] = "개별 관측과 실행 범위는 아래 기록을 확인; 전체 성장·정리 성공을 자동 판정하지 않음",
                ["end"] = QAReportWriter.Sanitize(end), ["initial"] = initial == null ? null : initial.DeepClone(),
                ["cleanup"] = cleanup == null ? null : cleanup.DeepClone(), ["errors"] = errors == null ? new JArray() : errors.DeepClone(),
                ["goldLedger"] = goldLedger?.DeepClone() ?? new JObject { ["status"] = "NOT_OBSERVED", ["reason"] = "소유 거래 원장이 시작되지 않았거나 보고서로 전달되지 않음" },
                ["positiveGoldCounterDelta"] = income, ["derivedNetSpend"] = spend,
                ["moneyMeaning"] = "누적 양수 재화 카운터 증분과 잔액으로 추정한 순지출; 영업 수입만의 증명 또는 거래별 원장 아님",
                ["eventLimitReached"] = session.EventLimitReached, ["events"] = events };
            File.WriteAllText(Path.Combine(directory, "autoplay-report.json"), report.ToString(Formatting.Indented), new UTF8Encoding(false));
            var csv = new StringBuilder("play_seconds,processing_seconds,kind,detail,gold,diamonds,positive_gold_total,score,waiting_people,goal_owned,goal_equipped\r\n");
            foreach (JObject e in events)
                csv.AppendLine(string.Join(",", new[] { "playSeconds", "processingSeconds", "kind", "detail", "gold", "diamonds", "positiveGoldTotal", "score", "waitingPeople", "goalOwned", "goalEquipped" }.Select(k => Csv((string)e[k]))));
            File.WriteAllText(Path.Combine(directory, "autoplay-events.csv"), csv.ToString(), new UTF8Encoding(true));
            var transactions = goldLedger?["entries"] as JArray;
            if (transactions != null)
            {
                var transactionCsv = new StringBuilder("run_id,play_seconds,processing_seconds,currency,before,after,requested_delta,observed_delta,source\r\n");
                foreach (JObject e in transactions)
                    transactionCsv.AppendLine(string.Join(",", new[] { "runId", "playSeconds", "processingSeconds", "currency", "before", "after", "requestedDelta", "observedDelta", "source" }.Select(k => Csv((string)e[k]))));
                File.WriteAllText(Path.Combine(directory, "autoplay-transactions.csv"), transactionCsv.ToString(), new UTF8Encoding(true));
            }
            var html = new StringBuilder("<!doctype html><html lang='ko'><meta charset='utf-8'><title>자동 플레이 관측</title><body><h1>자동 플레이 관측 · 판정 보류</h1>");
            html.Append("<p>실행: ").Append(H(id)).Append(" / 종료: ").Append(H(end)).Append("</p><p>")
                .Append(H((string)report["moneyMeaning"])).Append("</p><p>실제 Gold 원장: ")
                .Append(H((string)report["goldLedger"]["status"])).Append(". 원장 범위·금액은 JSON과 거래 CSV를 확인하세요.</p>")
                .Append("<p>미관측 값은 빈칸입니다.</p><table border='1'><tr><th>게임 시간(초)</th><th>기록</th><th>내용</th><th>코인</th></tr>");
            foreach (JObject e in events)
                html.Append("<tr><td>").Append(H((string)e["playSeconds"])).Append("</td><td>").Append(H((string)e["kind"]))
                    .Append("</td><td>").Append(H((string)e["detail"])).Append("</td><td>").Append(H((string)e["gold"])).Append("</td></tr>");
            html.Append("</table></body></html>");
            File.WriteAllText(Path.Combine(directory, "autoplay-report.html"), html.ToString(), new UTF8Encoding(false));
            return directory;
        }
        private static string Csv(string value) => "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";
        private static string H(string value) => WebUtility.HtmlEncode(value ?? "");
    }
}
#endif
