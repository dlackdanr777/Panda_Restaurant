#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine
{
    // This partial is only a form and saved-result reader. It never calculates a policy or wallet.
    public sealed partial class QAEconomyWorkbenchPanel
    {
        bool showPolicy = true, showPolicySaved = true, policyPending;
        QAEconomySnapshot sharedPolicySnapshot;
        readonly Dictionary<string, QAEconomyComparisonSource> savedPolicies = new Dictionary<string, QAEconomyComparisonSource>(StringComparer.Ordinal);
        static readonly string[] PolicyKinds = { "Free", "Advertisement", "Paid" };

        void DrawPolicySelection()
        {
            EditorGUILayout.LabelField("06B 경제 정책 기본형 · 명시 가정", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("세 예시는 같은 시작 Gold/Dia 0, t=1·11 수입 Gold100, 목표 가격150, 기간0..19를 공유합니다. 모의 일10 ModelSecond이며 실제 하루·광고 상품·결제 가격이 아닙니다. 정책별로 직접 계산하고 무과금 저장 결과를 두 비교에 재사용합니다.", MessageType.Info);
            foreach (string kind in PolicyKinds)
                if (GUILayout.Button(PolicyName(kind) + " 정책 예시 선택 · 명시 가정")) Try(() =>
                {
                    if (sharedPolicySnapshot == null) sharedPolicySnapshot = QAEconomyPolicyExamples.CreateSnapshot();
                    var candidate = QAEconomyPolicyExamples.Create(kind, sharedPolicySnapshot);
                    Select(candidate.Snapshot, candidate.Plan); showPolicy = true;
                    notice = PolicyName(kind) + " 정책을 새 실험으로 선택했습니다. 같은 센터의 복제·버전 저장·입력 확인·순수 모델 계산을 사용합니다.";
                });
        }
        void DrawPolicyEditor()
        {
            if (plan.Policies == null)
            {
                Label("정책", "기존 고정 사건 모델 · 정책 자동 행동 없음"); return;
            }
            showPolicy = EditorGUILayout.Foldout(showPolicy, "06B · 선택 정책 입력/적용", true);
            if (!showPolicy) return;
            var p = plan.Policies;
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            Label("분석 종류", PolicyName(QAEconomyPolicyExamples.Kind(p)) + " · 명시 가정 모델, 실제 원천/상품 승인 아님");
            Label("활성 정책", "상태 기반 목표 구매" + (p.Advertisement == null ? " / 광고 명시 비활성" : " / 광고 모의 완료") + (p.Paid == null ? " / 유료 명시 비활성" : " / 가정 상품·현금 예산"));
            Label("시간·상태 의미", "시작/종료 포함; 모의 일 [기준+n×길이, 기준+(n+1)×길이). 일별 상한 초기화와 마지막 성공 지급 기준 쿨다운은 별개. 확정된 상태만 읽어 구매하며 부족하면 거래 없는 대기.");
            EditorGUI.BeginChangeCheck();
            p.Id = EditorGUILayout.TextField("설정 ID", p.Id ?? "");
            p.Version = EditorGUILayout.TextField("정책 설정 버전", p.Version ?? "");
            p.Source = EditorGUILayout.TextField("가정 출처", p.Source ?? "");
            p.Assumption = EditorGUILayout.TextField("가정·비교 목적", p.Assumption ?? "");
            p.DayLength = PolicyDecimal("모의 일 길이 · ModelSecond", "day-length", p.DayLength);
            p.DayOrigin = PolicyDecimal("모의 일 기준 시각", "day-origin", p.DayOrigin);
            p.MaxDecisions = PolicyInt("정책 판단 상한 · 1~1000", "max-decisions", p.MaxDecisions);
            p.MaxCandidates = PolicyInt("행동 후보 상한 · 1~1000", "max-candidates", p.MaxCandidates);
            if (EditorGUI.EndChangeCheck()) PolicyEdited();
            DrawPurchasePolicy(p.Purchase);
            if (p.Advertisement != null) DrawAdPolicy(p.Advertisement);
            if (p.Paid != null) DrawPaidPolicy(p.Paid);
            if (policyPending) EditorGUILayout.HelpBox("정책 편집이 적용 전입니다. 잘못된 숫자는 입력 문자를 보존하며 이전 값으로 계산하지 않습니다. 아래 적용 후 입력 확인을 진행하세요.", MessageType.Warning);
            using (new EditorGUI.DisabledScope(!policyPending || invalid.Keys.Any(x => x.StartsWith("policy.", StringComparison.Ordinal))))
                if (GUILayout.Button("정책 편집 적용")) { policyPending = false; Edited(); notice = "정책 설정을 실험에 적용했습니다. 금액 변경은 해당 변경 적용 버튼을 사용한 뒤 입력 확인·새 버전 저장을 진행하세요."; }
            EditorGUILayout.EndVertical();
        }
        void DrawPurchasePolicy(QAEconomyPurchasePolicy purchase)
        {
            if (purchase?.Target == null) { EditorGUILayout.HelpBox("상태 기반 구매 정책/대상 입력이 없습니다. 준비 검사에서 차단됩니다.", MessageType.Warning); return; }
            EditorGUILayout.LabelField("공통 목표 구매 정책", EditorStyles.boldLabel);
            var target = purchase.Target;
            EditorGUI.BeginChangeCheck();
            purchase.Id = EditorGUILayout.TextField("구매 정책 ID", purchase.Id ?? "");
            purchase.Version = EditorGUILayout.TextField("구매 정책 버전", purchase.Version ?? "");
            purchase.AfterCommittedIncome = EditorGUILayout.Toggle("전체 수입·지급 확정 뒤 판단", purchase.AfterCommittedIncome);
            target.OwnedId = EditorGUILayout.TextField("한 번 구매할 상품 ID", target.OwnedId ?? "");
            target.UnlockId = OptionalTextField("구매 시 해금 ID · 선택", target.UnlockId);
            target.CurrencyId = CurrencyChoice("구매 통화", target.CurrencyId);
            target.AllowFree = EditorGUILayout.Toggle("명시적 무료 가격 허용", target.AllowFree);
            EditLines("구매 선행 보유 ID · 줄마다 하나", "policy.required-owned", target.RequiresOwned);
            EditLines("구매 선행 해금 ID · 줄마다 하나", "policy.required-unlock", target.RequiresUnlock);
            target.RequiresBalanceInputId = InputChoice("추가 잔액 선행 조건 · 선택", target.RequiresBalanceInputId, target.CurrencyId);
            if (EditorGUI.EndChangeCheck()) PolicyEdited();
            string oldPrice = target.AmountInputId;
            target.AmountInputId = InputChoice("목표 상품 가격 입력", target.AmountInputId, target.CurrencyId);
            if (oldPrice != target.AmountInputId) PolicyEdited();
            DrawAmount(target.AmountInputId);
            DrawPolicyPoints("명시 구매 판단", "purchase-decision", purchase.Decisions);
        }
        void DrawAdPolicy(QAEconomyAdvertisementPolicy ad)
        {
            EditorGUILayout.LabelField("광고 · 모의 완료 보상 1종", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            ad.Id = EditorGUILayout.TextField("광고 정책 ID", ad.Id ?? "");
            ad.Version = EditorGUILayout.TextField("광고 정책 버전", ad.Version ?? "");
            ad.CurrencyId = CurrencyChoice("보상 통화", ad.CurrencyId);
            ad.DailySuccessLimit = PolicyInt("모의 일 성공 지급 상한", "ad-limit", ad.DailySuccessLimit);
            ad.Cooldown = PolicyDecimal("마지막 성공 지급 후 쿨다운", "ad-cooldown", ad.Cooldown);
            if (EditorGUI.EndChangeCheck()) PolicyEdited();
            string prior = ad.RewardAmountInputId; ad.RewardAmountInputId = InputChoice("광고 보상 금액 입력", ad.RewardAmountInputId, ad.CurrencyId);
            if (prior != ad.RewardAmountInputId) PolicyEdited(); DrawAmount(ad.RewardAmountInputId);
            DrawPolicyPoints("모의 광고 요청", "ad-request", ad.Requests);
            foreach (var completion in ad.Completions.ToArray())
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox); EditorGUI.BeginChangeCheck();
                Label("모의 완료 ID", completion.Id);
                completion.RequestId = EditorGUILayout.TextField("연결 요청 ID", completion.RequestId ?? "");
                completion.TransactionId = EditorGUILayout.TextField("보상 거래 ID", completion.TransactionId ?? "");
                completion.Time = PolicyDecimal("모의 완료 모델 시각", "completion." + completion.Id + ".time", completion.Time);
                completion.Order = PolicyInt("같은 시각 완료 순서", "completion." + completion.Id + ".order", completion.Order);
                completion.Outcome = Choice("명시 모의 완료 결과", completion.Outcome, new[] { "Success", "Failure", "Cancelled" }, new[] { "성공", "실패", "취소" });
                if (EditorGUI.EndChangeCheck()) PolicyEdited();
                if (GUILayout.Button("이 모의 완료 제외")) { ad.Completions.Remove(completion); RemovePolicyBuffer("completion." + completion.Id + "."); PolicyEdited(); }
                EditorGUILayout.EndVertical();
            }
            if (GUILayout.Button("모의 완료 입력 추가"))
            {
                string id = Guid.NewGuid().ToString("N").Substring(0, 8);
                ad.Completions.Add(new QAEconomyAdCompletion { Id = "ad-complete-" + id, TransactionId = "ad-transaction-" + id, RequestId = ad.Requests.LastOrDefault()?.Id, Time = plan.StartTime ?? 0, Order = 30 }); PolicyEdited();
            }
            Label("지급 규칙", "요청/모의 완료/성공 지급 별도 집계. 실패·취소는 미지급. 확정 직전 상한·쿨다운·중복 재검사. 성공 지급 전 상한·쿨다운 미소비. 이전 날 완료 재전달도 새 지급 아님.");
            if (ad.Deliveries.Count > 0) Label("완료 재전달 입력", ad.Deliveries.Count + "건 · 저장 모델의 명시 전달 계약 보존, 화면에서 자동 생성 안 함");
        }
        void DrawPaidPolicy(QAEconomyPaidPolicy paid)
        {
            EditorGUILayout.LabelField("유료 · 가정 상품 1종/분리 현금 예산", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            paid.Id = EditorGUILayout.TextField("유료 정책 ID", paid.Id ?? "");
            paid.Version = EditorGUILayout.TextField("유료 정책 버전", paid.Version ?? "");
            paid.ProductId = EditorGUILayout.TextField("가정 상품 ID", paid.ProductId ?? "");
            paid.ProductVersion = EditorGUILayout.TextField("상품 버전", paid.ProductVersion ?? "");
            paid.CashCurrencyId = EditorGUILayout.TextField("분석 현금 통화", paid.CashCurrencyId ?? "");
            paid.CashUnit = EditorGUILayout.TextField("현금 입력 단위", paid.CashUnit ?? "");
            paid.CashMinimumUnit = PolicyDecimal("현금 최소 단위", "cash-minimum", paid.CashMinimumUnit);
            paid.CashPrecision = PolicyInt("현금 소수 자릿수", "cash-precision", paid.CashPrecision);
            paid.PurchaseLimit = PolicyInt("상품 구매 제한", "paid-limit", paid.PurchaseLimit);
            if (EditorGUI.EndChangeCheck()) PolicyEdited();
            paid.PriceInputId = CashInputChoice("현금 가격 입력", paid.PriceInputId, paid.CashUnit);
            DrawAmount(paid.PriceInputId);
            paid.BudgetInputId = CashInputChoice("초기 현금 예산 입력", paid.BudgetInputId, paid.CashUnit);
            DrawAmount(paid.BudgetInputId);
            foreach (var grant in paid.Grants)
            {
                string prior = grant.AmountInputId;
                grant.AmountInputId = InputChoice("동시 지급 " + grant.CurrencyId, grant.AmountInputId, grant.CurrencyId);
                if (prior != grant.AmountInputId) PolicyEdited(); DrawAmount(grant.AmountInputId);
            }
            foreach (var decision in paid.Decisions.ToArray())
            {
                EditorGUI.BeginChangeCheck(); Label("상품 구매 판단 ID", decision.Id);
                decision.TransactionId = EditorGUILayout.TextField("현금·지급 공통 거래 ID", decision.TransactionId ?? "");
                decision.Time = PolicyDecimal("구매 판단 모델 시각", "paid." + decision.Id + ".time", decision.Time);
                decision.Order = PolicyInt("같은 시각 판단 순서", "paid." + decision.Id + ".order", decision.Order);
                if (EditorGUI.EndChangeCheck()) PolicyEdited();
                if (GUILayout.Button("이 상품 구매 판단 제외")) { paid.Decisions.Remove(decision); RemovePolicyBuffer("paid." + decision.Id + "."); PolicyEdited(); }
            }
            if (GUILayout.Button("상품 구매 판단 입력 추가"))
            {
                string id = Guid.NewGuid().ToString("N").Substring(0, 8);
                paid.Decisions.Add(new QAEconomyPaidDecision { Id = "paid-decision-" + id, TransactionId = "paid-transaction-" + id, Time = plan.StartTime ?? 0, Order = 20 }); PolicyEdited();
            }
            Label("원자적 확정", "현재 예산·가격·제한·모든 지급을 먼저 검사한 뒤 현금 지출·예산·재화·구매 기록을 한 거래로 확정. KRW와 Gold/Dia는 합산하지 않음. 실제 결제 영수증 아님.");
            if (paid.Deliveries.Count > 0) Label("거래 재전달 입력", paid.Deliveries.Count + "건 · 저장 모델의 명시 전달 계약 보존, 화면에서 자동 생성 안 함");
        }
        void DrawPolicyPoints(string label, string prefix, List<QAEconomyPolicyPoint> points)
        {
            foreach (var point in points.ToArray())
            {
                EditorGUI.BeginChangeCheck(); Label(label + " ID", point.Id);
                point.Time = PolicyDecimal(label + " 모델 시각", prefix + "." + point.Id + ".time", point.Time);
                point.Order = PolicyInt(label + " 동일 시각 순서", prefix + "." + point.Id + ".order", point.Order);
                if (EditorGUI.EndChangeCheck()) PolicyEdited();
                if (GUILayout.Button(label + " 제외 · " + point.Id)) { points.Remove(point); RemovePolicyBuffer(prefix + "." + point.Id + "."); PolicyEdited(); }
            }
            if (GUILayout.Button(label + " 입력 추가")) { points.Add(new QAEconomyPolicyPoint { Id = prefix + "-" + Guid.NewGuid().ToString("N").Substring(0, 8), Time = plan.StartTime ?? 0, Order = 20 }); PolicyEdited(); }
        }
        decimal PolicyDecimal(string label, string key, decimal value)
        {
            string k = "policy." + key; if (!text.ContainsKey(k)) text[k] = value.ToString(CultureInfo.InvariantCulture);
            string next = EditorGUILayout.TextField(label, text[k]); if (next == text[k]) return value;
            text[k] = next; PolicyEdited();
            if (QAEconomyPolicyEditNumbers.TryDecimal(next, out decimal parsed)) { invalid.Remove(k); return parsed; }
            invalid[k] = label + ": 정확한 십진수가 필요합니다. 잘못된 입력 문자를 보존했고 0/이전 값으로 실행하지 않습니다."; return value;
        }
        int PolicyInt(string label, string key, int value)
        {
            string k = "policy." + key; if (!text.ContainsKey(k)) text[k] = value.ToString(CultureInfo.InvariantCulture);
            string next = EditorGUILayout.TextField(label, text[k]); if (next == text[k]) return value;
            text[k] = next; PolicyEdited();
            if (QAEconomyPolicyEditNumbers.TryInt(next, out int parsed)) { invalid.Remove(k); return parsed; }
            invalid[k] = label + ": 정수가 필요합니다. 빈 입력/오류를 0으로 대체하지 않습니다."; return value;
        }
        string CashInputChoice(string label, string current, string unit)
        {
            var choices = Inputs.Where(x => string.IsNullOrEmpty(x.CurrencyId) && x.Unit == unit).ToArray();
            string value = Choice(label, current, new[] { "" }.Concat(choices.Select(x => x.Id)).ToArray(), new[] { "현금 입력 선택 필요" }.Concat(choices.Select(x => (x.Name ?? x.Id) + " · " + Number(x.Value?.Number) + " " + x.Unit)).ToArray());
            if (value != current) PolicyEdited(); return value;
        }
        void PolicyEdited() { policyPending = true; Edited(); }
        void RemovePolicyBuffer(string prefix)
        { foreach (string key in text.Keys.Where(x => x.StartsWith("policy." + prefix, StringComparison.Ordinal)).ToArray()) { text.Remove(key); invalid.Remove(key); } }

        void DrawPolicySavedResults()
        {
            showPolicySaved = EditorGUILayout.Foldout(showPolicySaved, "06B · 저장된 세 정책 결과 요약/두 쌍 비교", true);
            if (!showPolicySaved) return;
            Label("읽기 전용", "선택한 report.json의 실행 ID·고정 입력 지문을 확인해 읽습니다. 결과 등록·비교는 모델을 재계산하지 않습니다. 현재 편집값과 다른 이전 결과도 저장 버전 그대로 표시합니다.");
            foreach (string kind in PolicyKinds)
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.LabelField(PolicyName(kind) + " 저장 결과", EditorStyles.boldLabel);
                if (GUILayout.Button(PolicyName(kind) + " report.json 선택")) Try(() =>
                {
                    string path = EditorUtility.OpenFilePanel(PolicyName(kind) + " 저장 모델 report.json", EconomyDirectory, "json");
                    if (!string.IsNullOrEmpty(path)) RememberPolicyResult(kind, path);
                });
                string recent = QAEconomyModelController.ReportDirectory;
                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(recent) || QAEconomyModelController.IsRunning || QAEconomyPolicyExamples.Kind(QAEconomyModelController.Result?.Plan?.Policies) != kind))
                    if (GUILayout.Button("최근 계산을 " + PolicyName(kind) + " 저장 결과로 등록")) Try(() => RememberPolicyResult(kind, Path.Combine(recent, "report.json")));
                if (savedPolicies.TryGetValue(kind, out var saved))
                {
                    Label("저장 버전", saved.Result.Plan.ModelId + " / revision " + saved.Result.Plan.Revision + " / " + saved.Result.Plan.RevisionId);
                    Label("결과 출처", saved.ReportPath); Label("종료 상태", saved.Status + " / " + saved.EndReason);
                    foreach (var c in saved.Result.CurrencyTotals) Label(c.CurrencyId, Number(c.Start) + " + " + Number(c.Income) + " - " + Number(c.Expense) + " = " + Number(c.End));
                    foreach (var goal in saved.Result.Goals) Label("목표 " + goal.Id, GoalStatusLabel(goal.Status) + " / ModelSecond " + Number(goal.FirstTime));
                    var p = saved.Result.Policy;
                    if (p != null)
                    {
                        Label("정책 판단/대기/제안", p.Counts.Decisions + " / " + p.Counts.Waiting + " / " + p.Counts.Proposals);
                        Label("거래 확정/거절/중복/미처리", p.Counts.Committed + " / " + p.Counts.Rejected + " / " + p.Counts.Duplicate + " / " + p.Counts.ControlsUnprocessed);
                        Label("광고 요청/모의 완료/성공 지급", p.Advertisement.Enabled ? p.Advertisement.Requests + " / " + p.Advertisement.MockCompletions + " / " + p.Advertisement.SuccessCommits : "명시 비활성 · 알려진 0");
                        Label("현금", p.Cash.Enabled ? p.Cash.CurrencyId + " 초기 " + Number(p.Cash.InitialBudget) + " / 지출 " + Number(p.Cash.Spent) + " / 잔여 " + Number(p.Cash.RemainingBudget) : "명시 비활성 · 지출 0 / 초기·잔여 예산 적용 안 함");
                    }
                    Label("입력 지문", saved.InputHash);
                }
                else Label("저장 결과", "미선택 · 0건 완료로 처리하지 않음");
                EditorGUILayout.EndVertical();
            }
            foreach (string kind in new[] { "Advertisement", "Paid" })
                using (new EditorGUI.DisabledScope(!savedPolicies.ContainsKey("Free") || !savedPolicies.ContainsKey(kind)))
                    if (GUILayout.Button("무과금 ↔ " + PolicyName(kind) + " 저장 결과 비교 · 재계산 없음")) Try(() =>
                    {
                        resultA = savedPolicies["Free"].ReportPath; resultB = savedPolicies[kind].ReportPath;
                        selectedVariables = "Policies";
                        comparison = QAEconomyComparison.CompareSaved(root, resultA, resultB, new[] { "Policies" });
                        comparison.RequestSource = "UserButton";
                        comparisonDirectory = QAEconomyComparison.Write(root, comparison).ReportDirectory;
                        showComparison = true; notice = "무과금 저장 결과를 재사용해 " + PolicyName(kind) + "와 비교했습니다. 정책·보상·예산 차이를 단일 가격 효과로 표시하지 않습니다.";
                    });
        }
        void RememberPolicyResult(string kind, string path)
        {
            var saved = QAEconomyComparison.ReadSaved(root, path);
            if (QAEconomyPolicyExamples.Kind(saved.Result.Plan.Policies) != kind) throw new InvalidDataException("선택한 결과의 고정 정책 종류가 " + PolicyName(kind) + "와 다릅니다.");
            if (saved.Result.Policy == null) throw new InvalidDataException("정책 실행 기록이 없는 결과입니다. 정책 이름만으로 완료를 인정하지 않습니다.");
            savedPolicies[kind] = saved; notice = PolicyName(kind) + " 저장 결과를 읽었습니다. 추가 모델 계산은 없습니다.";
        }
        static string PolicyName(string kind) => kind == "Free" ? "무과금" : kind == "Advertisement" ? "광고" : kind == "Paid" ? "유료" : "미선택";
    }
}
#endif
