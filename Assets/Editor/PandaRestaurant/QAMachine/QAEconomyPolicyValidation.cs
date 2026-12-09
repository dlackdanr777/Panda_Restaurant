#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    public static class QAEconomyPolicyValidation
    {
        public static IEnumerable<string> RequiredInputIds(QAEconomyPolicyConfiguration p)
        {
            if (p == null) yield break;
            if (p.Purchase?.Target != null) { yield return p.Purchase.Target.AmountInputId; yield return p.Purchase.Target.RequiresBalanceInputId; }
            if (p.Advertisement != null)
            {
                yield return p.Advertisement.RewardAmountInputId;
                foreach (var x in p.Advertisement.Deliveries ?? new List<QAEconomyAdDelivery>()) if (x != null) yield return x.OverrideAmountInputId;
            }
            if (p.Paid != null)
            {
                yield return p.Paid.PriceInputId; yield return p.Paid.BudgetInputId;
                foreach (var x in p.Paid.Grants ?? new List<QAEconomyPolicyGrant>()) if (x != null) yield return x.AmountInputId;
                foreach (var d in p.Paid.Deliveries ?? new List<QAEconomyPaidDelivery>())
                    if (d != null)
                    { yield return d.OverridePriceInputId; foreach (var x in d.OverrideGrantAmountInputIds ?? new Dictionary<string, string>()) yield return x.Value; }
            }
        }

        public static List<QAEconomyModelProblem> Validate(QAEconomySnapshot snapshot, QAEconomyModelPlan plan)
        {
            var result = new List<QAEconomyModelProblem>();
            var p = plan?.Policies; if (p == null) return result;
            Action<string, string> issue = (code, text) => result.Add(new QAEconomyModelProblem { Code = code, Field = "Policies", Message = text });
            long scheduleCount = (long)(p.Purchase?.Decisions?.Count ?? 0) + (p.Advertisement?.Requests?.Count ?? 0)
                + (p.Advertisement?.Completions?.Count ?? 0) + (p.Advertisement?.Deliveries?.Count ?? 0)
                + (p.Paid?.Decisions?.Count ?? 0) + (p.Paid?.Deliveries?.Count ?? 0);
            if (scheduleCount > 1000) { issue("POLICY_SCHEDULE_CAP", "정책 제어 일정 정의는 총 1000개 이하입니다."); return result; }
            Action<string, string, string, string> identity = (id, version, source, kind) =>
            { if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(version) || string.IsNullOrWhiteSpace(source) || (kind != "ModelAssumption" && kind != "TestFixture")) issue("POLICY_IDENTITY", "정책 ID·버전·출처와 명시 가정/합성 근거가 필요합니다. 현재 기본형은 실제 운영 정책 승인을 주장하지 않습니다."); };
            identity(p.Id, p.Version, p.Source, p.EvidenceKind);
            if (p.SchemaVersion != 1 || string.IsNullOrWhiteSpace(p.Assumption)) issue("POLICY_CONTRACT", "정책 schema 1 및 분석 가정 설명이 필요합니다.");
            if (plan.TimeUnit != "ModelSecond" || p.DayLength <= 0 || p.DayOrigin < 0 || p.DayBoundary != "HalfOpen"
                || p.CooldownBasis != "LastSuccessfulCommit" || p.SameTimeOrder != "ExplicitOrderThenCommittedPurchaseDecision") issue("TIME_POLICY", "정책 시간은 ModelSecond, 양수 모의 일 길이, 비음수 원점, 반열린 구간 및 마지막 성공 확정 쿨다운입니다.");
            if (p.MaxDecisions < 1 || p.MaxDecisions > 1000 || p.MaxCandidates < 1 || p.MaxCandidates > 1000) issue("POLICY_CAP", "정책 판단/후보 상한은 각각 1..1000입니다.");
            var input = (snapshot?.Inputs ?? new List<QAEconomyInput>()).Concat(plan.Inputs ?? new List<QAEconomyInput>())
                .Where(x => x != null && x.Id != null).GroupBy(x => x.Id, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.First(), StringComparer.Ordinal);
            var starts = new HashSet<string>((plan.Starts ?? new List<QAEconomyModelBalance>()).Where(x => x != null).Select(x => x.CurrencyId), StringComparer.Ordinal);
            Action<string, string> currency = (id, cur) =>
            { QAEconomyInput v; if (string.IsNullOrWhiteSpace(id) || !input.TryGetValue(id, out v) || v.CurrencyId != cur || !starts.Contains(cur ?? "")) issue("POLICY_CURRENCY", "정책 금액의 재화와 시작 잔액이 일치해야 합니다: " + id); };
            Action<List<string>> ids = list => { if (list == null || list.Any(string.IsNullOrWhiteSpace) || list.Distinct(StringComparer.Ordinal).Count() != list.Count) issue("POLICY_IDENTIFIER_LIST", "정책 선행 식별자 목록에 빈 값/중복이 있습니다."); };
            var policyIds = new List<string>();
            var points = new List<Tuple<string, decimal, int>>();
            Action<string, decimal, int> point = (id, time, order) =>
            { if (string.IsNullOrWhiteSpace(id) || time < 0) issue("TIME_POLICY_POINT", "판단/요청/전달 ID와 비음수 시각이 필요합니다."); points.Add(Tuple.Create(id, time, order)); };
            if (p.Purchase != null)
            {
                var q = p.Purchase; identity(q.Id, q.Version, q.Source, q.EvidenceKind); policyIds.Add(q.Id);
                var e = q.Target;
                if (e == null || e.Kind != "Purchase" || string.IsNullOrWhiteSpace(e.Id) || string.IsNullOrWhiteSpace(e.Scope) || string.IsNullOrWhiteSpace(e.OwnedId) || e.Repurchasable || e.RepeatCount != 1 || e.RepeatInterval.HasValue)
                    issue("POLICY_PURCHASE_TARGET", "기본 구매 정책에는 일회성 Purchase 대상/범위/보유 ID가 필요합니다.");
                if (e != null)
                {
                    currency(e.AmountInputId, e.CurrencyId); if (!string.IsNullOrEmpty(e.RequiresBalanceInputId)) currency(e.RequiresBalanceInputId, e.CurrencyId);
                    ids(e.RequiresOwned); ids(e.RequiresUnlock);
                    QAEconomyInput amount; if (input.TryGetValue(e.AmountInputId ?? "", out amount) && amount.Value?.Number == 0 && !e.AllowFree) issue("FREE_CONTRACT_REQUIRED", "무료 정책 구매는 명시 허용이 필요합니다.");
                }
                if (q.Decisions == null) issue("POLICY_COLLECTION", "구매 판단 목록이 null입니다.");
                else foreach (var d in q.Decisions) { if (d == null) issue("POLICY_POINT", "판단 항목이 null입니다."); else point(d.Id, d.Time, d.Order); }
            }
            if (p.Advertisement != null)
            {
                var q = p.Advertisement; identity(q.Id, q.Version, q.Source, q.EvidenceKind); policyIds.Add(q.Id);
                currency(q.RewardAmountInputId, q.CurrencyId);
                if (q.DailySuccessLimit < 1 || q.Cooldown < 0) issue("POLICY_AD_LIMIT", "광고 성공 상한은 양수, 쿨다운은 비음수입니다.");
                if (q.Requests == null || q.Completions == null || q.Deliveries == null) issue("POLICY_COLLECTION", "광고 요청/완료/재전달 목록이 필요합니다.");
                var requests = (q.Requests ?? new List<QAEconomyPolicyPoint>()).Where(x => x != null).ToList();
                foreach (var d in requests) point(d.Id, d.Time, d.Order);
                var completions = (q.Completions ?? new List<QAEconomyAdCompletion>()).Where(x => x != null).ToList();
                var tx = new HashSet<string>(StringComparer.Ordinal);
                foreach (var d in completions)
                {
                    point(d.Id, d.Time, d.Order); var req = requests.FirstOrDefault(x => x.Id == d.RequestId);
                    if (req == null || req.Time > d.Time || (req.Time == d.Time && req.Order >= d.Order)) issue("POLICY_AD_REQUEST", "완료 전에 명시 요청이 처리되어야 합니다.");
                    if (string.IsNullOrWhiteSpace(d.TransactionId) || !tx.Add(d.TransactionId)) issue("POLICY_TRANSACTION_ID", "광고 거래 정의 ID는 고유해야 하며 재전달은 Deliveries로 구분합니다.");
                    if (d.Outcome != "Success" && d.Outcome != "Failure" && d.Outcome != "Cancelled") issue("POLICY_AD_OUTCOME", "모의 완료는 Success/Failure/Cancelled만 허용합니다.");
                }
                if (completions.GroupBy(x => x.RequestId, StringComparer.Ordinal).Any(x => x.Count() > 1)) issue("POLICY_AD_COMPLETION", "한 요청에는 하나의 완료 정의만 허용합니다. 재전달은 별도 목록입니다.");
                foreach (var d in q.Deliveries ?? new List<QAEconomyAdDelivery>())
                    if (d == null) issue("POLICY_DELIVERY", "재전달 항목이 null입니다.");
                    else { point(d.Id, d.Time, d.Order); var c = completions.FirstOrDefault(x => x.Id == d.CompletionId); if (c == null || c.Time > d.Time || (c.Time == d.Time && c.Order >= d.Order)) issue("POLICY_DELIVERY", "재전달은 기존 완료 뒤에 있어야 합니다."); }
                if (requests.Count != (q.Requests?.Count ?? 0) || completions.Count != (q.Completions?.Count ?? 0)) issue("POLICY_COLLECTION", "광고 항목이 null입니다.");
            }
            if (p.Paid != null)
            {
                var q = p.Paid; identity(q.Id, q.Version, q.Source, q.EvidenceKind); policyIds.Add(q.Id);
                if (string.IsNullOrWhiteSpace(q.ProductId) || string.IsNullOrWhiteSpace(q.ProductVersion) || string.IsNullOrWhiteSpace(q.CashCurrencyId) || string.IsNullOrWhiteSpace(q.CashUnit)
                    || q.CashMinimumUnit <= 0 || q.CashPrecision < 0 || q.CashPrecision > 28 || q.PurchaseLimit < 1) issue("POLICY_PAID_CONTRACT", "가정 상품/버전, 현금 통화/단위/정밀도/최소 단위 및 구매 제한이 필요합니다.");
                if ((snapshot?.Currencies ?? new List<QAEconomyCurrency>()).Any(x => x?.Id == q.CashCurrencyId)) issue("POLICY_CASH_DISTINCT", "현금 통화 ID는 Gold/Dia 등 모델 재화와 구분해야 합니다.");
                foreach (var id in new[] { q.PriceInputId, q.BudgetInputId })
                {
                    QAEconomyInput v; if (string.IsNullOrWhiteSpace(id) || !input.TryGetValue(id, out v) || v.Unit != q.CashUnit || !string.IsNullOrEmpty(v.CurrencyId)) issue("POLICY_CASH_INPUT", "현금 가격/예산은 재화와 분리된 정확한 현금 단위 입력이어야 합니다.");
                    else if (v.Value?.Number.HasValue == true && (q.CashMinimumUnit <= 0 || v.Value.Number.Value % q.CashMinimumUnit != 0 || (q.CashPrecision >= 0 && q.CashPrecision <= 28 && decimal.Round(v.Value.Number.Value, q.CashPrecision) != v.Value.Number.Value))) issue("POLICY_CASH_UNIT", "현금 입력이 명시 최소 단위/정밀도에 맞지 않습니다.");
                }
                if (q.Grants == null || q.Grants.Count == 0 || q.Grants.Count > 16 || q.Grants.Any(x => x == null)) issue("POLICY_GRANTS", "상품의 유효 지급 목록 1..16개가 필요합니다.");
                else { foreach (var g in q.Grants) currency(g.AmountInputId, g.CurrencyId); if (q.Grants.GroupBy(x => x.CurrencyId).Any(x => x.Count() > 1)) issue("POLICY_GRANTS", "한 거래 지급 목록에서 통화는 중복될 수 없습니다."); }
                if (q.Decisions == null || q.Deliveries == null) issue("POLICY_COLLECTION", "유료 판단/전달 목록이 필요합니다.");
                var ds = (q.Decisions ?? new List<QAEconomyPaidDecision>()).Where(x => x != null).ToList(); var tx = new HashSet<string>(StringComparer.Ordinal);
                foreach (var d in ds) { point(d.Id, d.Time, d.Order); if (string.IsNullOrWhiteSpace(d.TransactionId) || !tx.Add(d.TransactionId)) issue("POLICY_TRANSACTION_ID", "유료 거래 정의는 고유해야 하며 재전달은 별도 목록입니다."); }
                foreach (var d in q.Deliveries ?? new List<QAEconomyPaidDelivery>())
                    if (d == null) issue("POLICY_DELIVERY", "유료 전달이 null입니다.");
                    else
                    {
                        point(d.Id, d.Time, d.Order); var origin = ds.FirstOrDefault(x => x.Id == d.DecisionId);
                        if (origin == null || origin.Time > d.Time || (origin.Time == d.Time && origin.Order >= d.Order)) issue("POLICY_DELIVERY", "유료 재전달은 원래 판단 뒤에 있어야 합니다.");
                        if (d.OverrideGrantAmountInputIds == null || d.OverrideGrantAmountInputIds.Any(x => string.IsNullOrWhiteSpace(x.Value) || !(q.Grants ?? new List<QAEconomyPolicyGrant>()).Any(g => g?.CurrencyId == x.Key))) issue("POLICY_DELIVERY", "재전달 지급 override는 기존 상품 지급 통화를 지정해야 합니다.");
                    }
                if (ds.Count != (q.Decisions?.Count ?? 0)) issue("POLICY_COLLECTION", "유료 판단이 null입니다.");
            }
            if (policyIds.Distinct(StringComparer.Ordinal).Count() != policyIds.Count) issue("POLICY_IDENTITY", "정책 ID는 고유해야 합니다.");
            if (points.Count > 1000) issue("POLICY_SCHEDULE_CAP", "정책 제어 일정 정의는 총 1000개 이하입니다.");
            if (points.GroupBy(x => x.Item1, StringComparer.Ordinal).Any(x => x.Count() > 1)) issue("POLICY_POINT_ID", "정책 일정 ID는 고유해야 합니다.");
            for (int i = 0; i < points.Count; i++)
            {
                for (int j = i + 1; j < points.Count; j++) if (points[i].Item2 == points[j].Item2 && points[i].Item3 == points[j].Item3) issue("ORDER_POLICY_AMBIGUOUS", "정책 일정의 동일 시각 순서가 겹칩니다.");
                foreach (var e in plan.Events ?? new List<QAEconomyModelEvent>())
                    if (e?.Time.HasValue == true && e.Order == points[i].Item3 && e.RepeatCount > 0)
                    { try { decimal last = checked(e.Time.Value + (e.RepeatInterval ?? 0) * (e.RepeatCount - 1)); if (points[i].Item2 >= e.Time.Value && points[i].Item2 <= last) issue("ORDER_POLICY_AMBIGUOUS", "정책과 기존 사건 일정 순위 범위가 겹칩니다."); } catch (OverflowException) { } }
                foreach (var d in plan.Deliveries ?? new List<QAEconomyModelDelivery>()) if (d != null && d.Time == points[i].Item2 && d.Order == points[i].Item3) issue("ORDER_POLICY_AMBIGUOUS", "정책과 기존 재전달 순서가 겹칩니다.");
            }
            return result;
        }
    }
}
#endif
