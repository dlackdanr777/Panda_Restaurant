#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine.AutoPlay
{
    // Observes actual UserInfo.AddMoney mutations only while the supplied
    // ownership guard is true. This is not a server ledger or a complete audit
    // of direct profile replacement or any other currency.
    internal sealed class AP01GoldLedger : IDisposable
    {
        private const int Limit = 10000;
        private readonly string runId;
        private readonly Func<bool> ownsSession;
        private readonly double playStart, processingStart;
        private readonly JArray entries = new JArray();
        private readonly long opening;
        private long previous;
        private long? closing;
        private bool active, overflow, incomplete, discontinuity, atLimit;
        private string issue;

        internal AP01GoldLedger(string id, Func<bool> owner)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("실행 ID가 필요합니다.");
            runId = id; ownsSession = owner ?? throw new ArgumentNullException(nameof(owner));
            if (!ownsSession()) throw new InvalidOperationException("소유 세션을 확인할 수 없습니다.");
            opening = previous = UserInfo.Money;
            playStart = Time.timeAsDouble; processingStart = EditorApplication.timeSinceStartup;
            active = true;
            UserInfo.EditorGoldMutationObserved += OnMutation;
        }

        private void OnMutation(long before, long after, long requested)
        {
            try
            {
                if (!active) return;
                if (!ownsSession()) { incomplete = true; issue = "변동 시 소유권 미확인"; return; }
                if (entries.Count >= Limit) { atLimit = incomplete = true; issue = "원장 기록 상한 도달"; return; }
                if (before != previous) discontinuity = true;
                long? actual = null;
                try { actual = checked(after - before); } catch (OverflowException) { overflow = incomplete = true; }
                string source = DescribeCaller();
                entries.Add(new JObject { ["runId"] = runId, ["playSeconds"] = Time.timeAsDouble - playStart,
                    ["processingSeconds"] = EditorApplication.timeSinceStartup - processingStart,
                    ["currency"] = "Gold", ["before"] = before, ["after"] = after,
                    ["requestedDelta"] = requested, ["observedDelta"] = actual,
                    ["source"] = source, ["sourceMeaning"] = "호출 스택 단서; 거래 목적의 확정 증명은 아님" });
                previous = after;
            }
            catch (Exception)
            {
                // Instrumentation must not change gameplay; a missing event must
                // invalidate coverage rather than look like a zero-value event.
                incomplete = true; issue = "원장 관측 오류";
            }
        }

        private static string DescribeCaller()
        {
            var frames = new StackTrace(false).GetFrames();
            if (frames == null) return "호출 경로 미확인";
            foreach (var frame in frames)
            {
                var method = frame.GetMethod();
                var type = method?.DeclaringType;
                string name = type?.FullName ?? "";
                if (name.Contains("DropCoinArea")) return "DropCoinArea 수거 콜백 경로";
                if (name.Contains("UIFurniture")) return "UIFurniture 상점 경로";
            }
            return "기타 AddMoney 호출 경로 · 목적 미분류";
        }

        // Capture before requesting Stop while the exact owner still exists.
        // Mutations after this point are not claimed to be covered.
        internal void MarkTransactionInconclusive(string reason)
        {
            incomplete = true;
            issue = string.IsNullOrWhiteSpace(reason) ? "거래 결과 미확정" : "거래 결과 미확정: " + reason;
        }

        internal bool Seal()
        {
            if (!active) return closing.HasValue;
            try
            {
                if (!ownsSession()) { incomplete = true; issue = "마지막 잔액 수집 시 소유권 미확인"; return false; }
                closing = UserInfo.Money;
                if (closing.Value != previous) discontinuity = true;
                return true;
            }
            catch (Exception) { incomplete = true; issue = "마지막 잔액 수집 실패"; return false; }
            finally { Dispose(); }
        }

        internal JObject Snapshot()
        {
            long? income = null, spending = null, net = null, residual = null;
            if (entries.Count > 0 && !overflow)
            {
                try
                {
                    long plus = 0, minus = 0, delta = 0;
                    foreach (JObject entry in entries)
                    {
                        long change = (long)entry["observedDelta"];
                        delta = checked(delta + change);
                        if (change > 0) plus = checked(plus + change);
                        if (change < 0) minus = checked(minus - change);
                    }
                    income = plus; spending = minus; net = delta;
                    if (closing.HasValue) residual = checked(closing.Value - opening - delta);
                }
                catch (Exception ex) when (ex is OverflowException || ex is InvalidCastException)
                { overflow = incomplete = true; income = spending = net = residual = null; }
            }
            else if (entries.Count == 0 && closing.HasValue)
            {
                // Only the discrepancy is known: no zero income/spend is invented.
                try { residual = checked(closing.Value - opening); }
                catch (OverflowException) { overflow = incomplete = true; }
            }
            string result = !closing.HasValue || incomplete || overflow ? "INCONCLUSIVE"
                : discontinuity || residual != 0 ? "MISMATCH"
                : entries.Count == 0 ? "NO_OBSERVED_TRANSACTIONS" : "OBSERVED_MATCH";
            return new JObject { ["runId"] = runId, ["currency"] = "Gold", ["status"] = result,
                ["openingBalance"] = opening, ["closingBalanceAtSeal"] = closing,
                ["observedIncome"] = income, ["observedSpending"] = spending, ["observedNet"] = net,
                ["otherUnobservedNetChange"] = residual, ["eventCount"] = entries.Count,
                ["eventLimitReached"] = atLimit, ["balanceDiscontinuity"] = discontinuity,
                ["issue"] = issue, ["entries"] = entries.DeepClone(),
                ["scope"] = "소유 메모리 결속부터 Stop 요청 직전까지 UserInfo.AddMoney 관측; 준비 단계·Stop 이후·직접 프로필 교체·다른 재화는 범위 밖",
                ["meaning"] = "수입/지출은 관측된 양수/음수 변동의 합이며 영업/구매 목적은 자동 확정하지 않음. 잔액 일치는 모든 거래 누락이 없다는 증명이 아님." };
        }

        public void Dispose()
        {
            if (!active) return;
            active = false;
            UserInfo.EditorGoldMutationObserved -= OnMutation;
        }
    }
}
#endif
