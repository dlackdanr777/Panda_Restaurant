#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine.AutoPlay
{
#if PANDA_QA_EXPERIMENTAL_ACTIONS
    internal interface IAPExperimentalPersona
    {
        IReadOnlyDictionary<string, int> Traits { get; }
        string WaitingReason { get; }
        void ObserveDispatch(APDecision decision, bool accepted);
    }
#endif
    // These policies only choose among the live bridge's candidates. They do
    // not infer player feelings, create game events, or grant game resources.
    internal static class AP01PlayerPolicies
    {
        internal const string Version = "2";
        internal static JObject ReadDecisionContext(IAPDecisionPolicy policy)
        {
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            if (policy is PersonaCandidate persona) return persona.DecisionContext();
#endif
            return new JObject { ["available"] = false };
        }
        internal static IReadOnlyDictionary<string, int> FixedTraits(IAPDecisionPolicy policy)
        {
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            if (policy is IAPExperimentalPersona persona) return persona.Traits;
#endif
            return null;
        }
        internal static void AttachPsychology(IAPDecisionPolicy policy, AP01RuntimePsychology model)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            if (policy is PersonaCandidate persona) { persona.AttachPsychology(model); return; }
#endif
            if (model.Enabled) throw new ArgumentException("Dynamic psychology supports the ten actual persona policies only.");
        }
        internal static string Intent(IAPDecisionPolicy policy)
        {
#if PANDA_QA_EXPERIMENTAL_ACTIONS
            if (policy is PersonaCandidate persona) return persona.Intent;
#endif
            return "UNKNOWN";
        }
        internal static IAPDecisionPolicy Create(string id, int seed)
        {
            switch (id)
            {
                case "goal": return new APGoalPolicy();
                case "operations": return new OperationsPolicy();
                case "slow": return new SlowPolicy(seed);
                case "saving": return new SavingPolicy(seed);
                case "explore": return new ExplorePolicy(seed);
                default: throw new ArgumentException("Unsupported QA play policy.");
            }
        }

        // Development-only candidates. Deliberately absent from Create, the
        // Player argument parser and the UI until real bridge validation.
        // Neither policy changes game timing, invokes UI, or supplies actions.
        internal static IAPDecisionPolicy CreateUnvalidatedCandidate(string id, int seed)
        {
            switch (id)
            {
                case "spend-now-candidate": return new SpendNowCandidate(seed);
                case "quick-operations-candidate": return new QuickOperationsCandidate(seed);
                case "customer-first-candidate": return new WorkPriorityCandidate(seed, false);
                case "maintenance-first-candidate": return new WorkPriorityCandidate(seed, true);
#if PANDA_QA_EXPERIMENTAL_ACTIONS
                case "explore-ui-candidate": return new ExperimentalUiPolicy();
                case "persona-efficient": case "persona-random-buy": case "persona-saver":
                case "persona-spender": case "persona-collector": case "persona-staff":
                case "persona-active": case "persona-relaxed": case "persona-explorer":
                case "persona-stress": return new PersonaCandidate(id, seed);
#endif
                default: throw new ArgumentException("Unknown unvalidated policy candidate.");
            }
        }

#if PANDA_QA_EXPERIMENTAL_ACTIONS
        internal static bool IsExperimentalPersona(string id)
        {
            switch (id)
            {
                case "persona-efficient": case "persona-random-buy": case "persona-saver":
                case "persona-spender": case "persona-collector": case "persona-staff":
                case "persona-active": case "persona-relaxed": case "persona-explorer":
                case "persona-stress": return true;
                default: return false;
            }
        }

        // Experimental only: select exclusively among the bridge's actual
        // candidates. Furniture metadata, if present, is game-catalog data for
        // bridge-admitted items only; an absent candidate remains unavailable.
        private sealed class PersonaCandidate : IAPDecisionPolicy, IAPExperimentalPersona
        {
            private readonly string profile;
            private readonly int policySeed;
            private readonly Dictionary<string, int> lastVariationByKey = new Dictionary<string, int>(StringComparer.Ordinal);
            private string lastVariationSelectedKey;
            private bool variationAppliedToSelection;
            private readonly int collection, growth, efficiency, spending, saving, patience, exploration, repeatTolerance, activity, paymentIntent;
            private readonly Dictionary<string, int> traits;
            private readonly APGoalPolicy shop = new APGoalPolicy();
            private uint random;
            private readonly uint choiceSalt;
            private string waitingKey;
            private double readyAt;
            private APAction? lastAcceptedAction;
            private int consecutiveAccepted;
            private AP01RuntimePsychology psychology;
            private double readyDelayBase, readyDelayApplied;
            private long effectiveGoldReserve;
            internal string Intent { get; private set; } = "UNKNOWN";
            internal void AttachPsychology(AP01RuntimePsychology model)
            {
                if (psychology != null) throw new InvalidOperationException("Psychology is already attached to this policy instance.");
                psychology = model;
            }
            public IReadOnlyDictionary<string, int> Traits => traits;
            internal JObject DecisionContext() => new JObject { ["available"] = true, ["profile"] = profile,
                ["reserveGold"] = effectiveGoldReserve, ["waitingReason"] = WaitingReason, ["waitingKey"] = waitingKey,
                ["readyAt"] = readyAt, ["declaredDelaySeconds"] = readyDelayApplied, ["choiceSalt"] = choiceSalt,
                ["randomAlgorithm"] = "SEEDED_XORSHIFT32_FNV_STABLE_VARIATION", ["lastAcceptedAction"] = lastAcceptedAction?.ToString(),
                ["consecutiveAccepted"] = consecutiveAccepted, ["traits"] = JObject.FromObject(traits),
                ["randomProof"] = new JObject { ["rule"] = "SEEDED_FNV_VARIATION_V1", ["seed"] = policySeed, ["choiceSalt"] = choiceSalt,
                    ["exploration"] = exploration, ["candidateKeys"] = new JArray(lastVariationByKey.Keys), ["variationsByKey"] = JObject.FromObject(lastVariationByKey),
                    ["appliedToSelection"] = variationAppliedToSelection, ["selectedKey"] = lastVariationSelectedKey } };
            public string WaitingReason { get; private set; }
            internal PersonaCandidate(string profile, int seed)
            {
                this.profile = profile; policySeed = seed;
                random = unchecked((uint)seed ^ 0x8a45f21du);
                if (random == 0) random = 0x6d2b79f5u;
                int collect = 50, g = 50, e = 50, c = 50, s = 50, p = 50, x = 50, repeat = 50, a = 50, pay = 20;
                switch (profile)
                {
                    case "persona-efficient": g = 80; e = 90; break;
                    case "persona-random-buy": c = 85; x = 85; break;
                    case "persona-saver": s = 95; c = 15; break;
                    case "persona-spender": c = 95; s = 10; pay = 80; break;
                    case "persona-collector": collect = 95; c = 75; x = 85; break;
                    case "persona-staff": g = 80; e = 65; break;
                    case "persona-active": a = 95; break;
                    case "persona-relaxed": a = 15; p = 80; break;
                    case "persona-explorer": x = 95; break;
                    case "persona-stress": a = 90; x = 95; repeat = 90; pay = 55; break;
                    default: throw new ArgumentException("Unknown persona candidate.");
                }
                collection = Adjust(collect); growth = Adjust(g); efficiency = Adjust(e); spending = Adjust(c);
                saving = Adjust(s); patience = Adjust(p); exploration = Adjust(x); repeatTolerance = Adjust(repeat);
                activity = Adjust(a); paymentIntent = Adjust(pay); // a model-only interest, never a payment budget or transaction
                traits = new Dictionary<string, int>(StringComparer.Ordinal) {
                    ["collection"] = collection, ["growth"] = growth, ["efficiency"] = efficiency,
                    ["spending"] = spending, ["saving"] = saving, ["patience"] = patience,
                    ["exploration"] = exploration, ["repeatTolerance"] = repeatTolerance,
                    ["activity"] = activity, ["paymentIntent"] = paymentIntent };
                choiceSalt = Next();
            }
            private uint Next() { unchecked { random ^= random << 13; random ^= random >> 17; random ^= random << 5; return random; } }
            private int Adjust(int baseline) => Math.Max(0, Math.Min(100, baseline + (int)(Next() % 11u) - 5));
            private int StableVariation(string key)
            {
                unchecked
                {
                    uint hash = 2166136261u ^ choiceSalt;
                    foreach (char value in key) { hash ^= value; hash *= 16777619u; }
                    return (int)(hash % (uint)(1 + exploration / 5));
                }
            }
            public void ObserveDispatch(APDecision decision, bool accepted)
            {
                psychology?.ObserveDispatch(decision, accepted);
                if (!accepted || decision == null) return;
                if (lastAcceptedAction == decision.Action) consecutiveAccepted = Math.Min(10, consecutiveAccepted + 1);
                else { lastAcceptedAction = decision.Action; consecutiveAccepted = 1; }
            }
            public APDecision Choose(APObservation state, ISet<string> rejected = null)
            {
                if (state == null) throw new ArgumentNullException(nameof(state));
                WaitingReason = null;
                lastVariationByKey.Clear(); lastVariationSelectedKey = null; variationAppliedToSelection = false;
                Intent = "OTHER";
                string paymentSignal = !state.Gold.HasValue || !state.TargetOwned.HasValue ? "신호 입력 미확인" :
                    (state.TargetOwned == false && state.Gold.Value <= 500 && paymentIntent >= 60 ? "저잔액 모델 신호 일치" : "저잔액 모델 신호 불일치");
                string paymentConsideration = state.PaymentOptions.Count == 0 ? paymentSignal + "; 현재 적격 로컬 테스트 과금·소비 후보 없음" : "실제 로컬 테스트 과금·다이아 후보 " + state.PaymentOptions.Count + "개; 확정 예산·보유 기준 적용";
                // Once an owned recipe view is open, finish or close that
                // transaction before choosing unrelated restaurant actions.
                foreach (var action in new[] { APAction.RecipeSelect, APAction.RecipeBuy, APAction.RecipeClose })
                {
                    if (!state.Available.Contains(action) || !state.Targets.TryGetValue(action, out var targets) || targets == null) continue;
                    foreach (string target in targets)
                    {
                        if (string.IsNullOrWhiteSpace(target)) continue;
                        var step = new APDecision { Action = action, TargetId = target, Reason = profile + "; 진행 중인 레시피 화면 거래 유지" };
                        if (rejected == null || !rejected.Contains(step.Key))
                        { Intent = "PURSUE_TARGET"; psychology?.PreserveTransaction(); return step; }
                    }
                }
                // Keep an already-open transaction together; do not leave an
                // actual shop half-finished for a different preferred action.
                if (state.Available.Contains(APAction.SelectGoal) || state.Available.Contains(APAction.BuyGoal) ||
                    state.Available.Contains(APAction.EquipGoal) || state.Available.Contains(APAction.CloseGoalShop))
                {
                    var transaction = state.Snapshot();
                    transaction.Available.RemoveAll(a => a != APAction.SelectGoal && a != APAction.BuyGoal &&
                        a != APAction.EquipGoal && a != APAction.CloseGoalShop);
                    // A legacy goal policy permits an implicit @global target;
                    // these experiments admit only explicit bridge targets.
                    transaction.Available.RemoveAll(a => !transaction.Targets.TryGetValue(a, out var targets) ||
                        targets == null || !targets.Exists(target => !string.IsNullOrWhiteSpace(target)));
                    var decision = shop.Choose(transaction, rejected);
                    Intent = "PURSUE_TARGET"; psychology?.PreserveTransaction();
                    if (decision != null) decision.Reason += "; 진행 중인 거래 유지, " + profile;
                    return decision;
                }
                bool freePlacement = (state.TargetId == null ? state.GoalOwned : state.TargetOwned) == true &&
                    (state.TargetId == null ? state.GoalEquipped : state.TargetEquipped) == false;
                // Entry threshold is an explicit play-style assumption, not a
                // game price or an invented deduction. Missing Gold is unknown.
                long entryThreshold = Math.Max(Math.Max(0, saving - spending) * 30L, state.MinimumGoldReserve.GetValueOrDefault());
                effectiveGoldReserve = entryThreshold;
                bool reserveBlocked = false;
                var options = new SortedDictionary<string, APDecision>(StringComparer.Ordinal);
                foreach (var action in state.Available)
                {
                    if (!state.Targets.TryGetValue(action, out var targets) || targets == null) continue;
                    foreach (var target in targets)
                    {
                        if (string.IsNullOrWhiteSpace(target)) continue;
                        if (action == APAction.OpenGoalShop)
                        {
                            bool targetFreePlacement = freePlacement && string.Equals(target, state.TargetId, StringComparison.Ordinal);
                            if (!targetFreePlacement)
                            {
                                bool diamondFurniture = state.FurnitureOptions.TryGetValue(target, out var priceInfo) && priceInfo != null && priceInfo.Currency == "Dia";
                                if (diamondFurniture)
                                { if (!state.Diamonds.HasValue || priceInfo.Price < 0 || state.Diamonds.Value < priceInfo.Price) continue; }
                                else
                                {
                                    if (!state.Gold.HasValue || state.Gold.Value < entryThreshold) { if (state.Gold.HasValue) reserveBlocked = true; continue; }
                                    if (state.FurnitureOptions.TryGetValue(target, out var info) && (info == null || info.Price < 0 || state.Gold.Value < info.Price || state.Gold.Value - info.Price < entryThreshold))
                                    { if (info != null && info.Price >= 0 && state.Gold.Value >= info.Price) reserveBlocked = true; continue; }
                                }
                            }
                        }
                        if (action == APAction.RecipeOpen && (!state.Gold.HasValue || !state.RecipePrice.HasValue ||
                            state.RecipePrice.Value < 0 || state.Gold.Value < state.RecipePrice.Value ||
                            state.Gold.Value - state.RecipePrice.Value < entryThreshold)) continue;
                        if (action == APAction.StaffUpgrade && (!state.Gold.HasValue || !state.StaffOptions.TryGetValue(target, out var staff) ||
                            staff == null || staff.Price < 0 || state.Gold.Value < staff.Price ||
                            state.Gold.Value - staff.Price < entryThreshold)) continue;
                        if (action == APAction.StaffEquip && (!state.StaffEquipOptions.TryGetValue(target, out var equip) ||
                            equip == null || !string.Equals(equip.Target, target, StringComparison.Ordinal))) continue;
                        if ((action == APAction.TestPurchase || action == APAction.ExchangeGold || action == APAction.StaffDraw) &&
                            (!state.PaymentOptions.TryGetValue(target, out var spend) || spend == null || spend.Price < 0 ||
                             (spend.Currency == "Dia" && (!state.Diamonds.HasValue || state.Diamonds.Value < spend.Price)))) continue;
                        var item = new APDecision { Action = action, TargetId = target };
                        if (rejected != null && rejected.Contains(item.Key)) continue;
                        if (options.Count >= 2048) throw new InvalidOperationException("Candidate limit exceeded.");
                        options[item.Key] = item;
                    }
                }
                APDecision best = null;
                int bestScore = int.MinValue;
                APDecision baseBest = null;
                int baseBestScore = int.MinValue, selectedBaseScore = int.MinValue;
                int effectiveCollection = psychology != null && psychology.Enabled
                    ? Math.Max(0, Math.Min(100, (int)Math.Floor(collection + psychology.CollectionDelta + 0.5))) : collection;
                var scoreDetails = new List<string>();
                foreach (var item in options.Values)
                {
                    int score;
                    switch (item.Action)
                    {
                        case APAction.Collect: score = 100 + efficiency + growth / 2; break;
                        case APAction.OpenGoalShop: case APAction.SelectGoal: case APAction.BuyGoal:
                            score = 100 + spending + growth / 3 + exploration / 4 - saving / 2
                                + (state.TargetOwned == false ? collection / 2 : 0); break;
                        case APAction.EquipGoal: score = 100 + growth; break;
                        case APAction.Guide: case APAction.Order: case APAction.Serve: case APAction.Call:
                            score = 100 + activity + growth / 3; break;
                        case APAction.Clean: case APAction.Wash: score = 100 + activity / 2 + efficiency / 2; break;
                        case APAction.RecipeOpen:
                            score = 100 + spending + growth / 3 + exploration / 2 + collection / 4 - saving / 2;
                            break;
                        case APAction.StaffUpgrade:
                            score = 100 + spending / 2 + growth / 2 + efficiency / 4 - saving / 2 +
                                (profile == "persona-staff" ? 130 : 0);
                            break;
                        case APAction.TestPurchase:
                            score = 100 + paymentIntent + growth / 2 + efficiency / 2 - saving / 2 + (profile == "persona-staff" ? 80 : 0); break;
                        case APAction.ExchangeGold:
                            score = 100 + growth / 2 + efficiency / 2 + spending / 2 - saving / 2; break;
                        case APAction.StaffDraw:
                            score = 100 + spending / 2 + growth / 2 + collection / 4 - saving / 2 + (profile == "persona-staff" ? 130 : 0); break;
                        case APAction.QuestStaffGrant:
                        case APAction.StaffEquip:
                            score = 100 + growth / 2 + activity / 2 + (profile == "persona-staff" ? 130 : 0);
                            break;
                        default: score = 100 + exploration; break;
                    }
                    if (item.Action == APAction.OpenGoalShop && state.FurnitureOptions.TryGetValue(item.TargetId, out var furniture) && furniture != null)
                    {
                        // These are policy weights, not game balance estimates:
                        // use actual catalog score/price and known current set ownership.
                        long scoreRatio = furniture.AddScore > 0 ? Math.Min(100L, (long)furniture.AddScore * 1000L / Math.Max(1, furniture.Price)) : 0;
                        long currencyBalance = furniture.Currency == "Dia" ? state.Diamonds.GetValueOrDefault() : state.Gold.GetValueOrDefault();
                        long budgetFraction = currencyBalance > 0 ? Math.Min(100L, (long)furniture.Price * 100L / currencyBalance) : 0;
                        score += (int)(scoreRatio * efficiency / 100L);
                        score += (int)(budgetFraction * (spending - saving) / 200L);
                        if (furniture.IsNewSet == true) score += collection / 2 + exploration / 4;
                    }
                    // The same seed and offered pair retain the same variation
                    // while waiting, so re-observation cannot starve dispatch.
                    // Preference for variety applies only to actions actually accepted by the
                    // adapter, not repeated polling or failed dispatches. It cannot create work.
                    if (lastAcceptedAction == item.Action)
                        score -= (100 - repeatTolerance) * Math.Min(3, consecutiveAccepted) / 4;
                    int actualVariation = StableVariation(item.Key);
                    lastVariationByKey[item.Key] = actualVariation;
                    score += actualVariation;
                    int baseScore = score;
                    if (baseScore > baseBestScore) { baseBestScore = baseScore; baseBest = item; }
                    // Preserve every real eligibility/reserve check and all transaction
                    // branches above. Only existing collection score terms are rebound.
                    if (psychology != null && psychology.Enabled)
                    {
                        if ((item.Action == APAction.OpenGoalShop || item.Action == APAction.SelectGoal || item.Action == APAction.BuyGoal) && state.TargetOwned == false)
                            score += effectiveCollection / 2 - collection / 2;
                        if (item.Action == APAction.RecipeOpen) score += effectiveCollection / 4 - collection / 4;
                        if (item.Action == APAction.OpenGoalShop && state.FurnitureOptions.TryGetValue(item.TargetId, out var scoredFurniture) && scoredFurniture != null && scoredFurniture.IsNewSet == true)
                            score += effectiveCollection / 2 - collection / 2;
                    }
                    if (scoreDetails.Count < 6) scoreDetails.Add(item.Key + "=" + score);
                    if (score <= bestScore) continue;
                    bestScore = score; best = item; selectedBaseScore = baseScore;
                }
                if (best != null)
                {
                    // Reaction delay is a policy assumption, not Unity time scaling.
                    double baseDelay = (100 - activity) * 0.02 + patience * 0.005;
                    double delay = baseDelay + (psychology?.DelayCorrection(activity) ?? 0);
                    if (waitingKey != best.Key)
                    { waitingKey = best.Key; readyDelayBase = baseDelay; readyDelayApplied = delay; readyAt = state.ProcessingSeconds + delay; }
                    bool waiting = state.ProcessingSeconds < readyAt;
                    psychology?.RecordDecision(state, options.Count, baseBest, best, baseBestScore, bestScore,
                        selectedBaseScore, readyDelayBase, readyDelayApplied, waiting);
                    Intent = best.Action == APAction.OpenGoalShop || best.Action == APAction.EquipGoal ||
                        best.Action == APAction.RecipeOpen || best.Action == APAction.StaffUpgrade || best.Action == APAction.StaffEquip ||
                        best.Action == APAction.QuestStaffGrant ? "PURSUE_TARGET" : reserveBlocked ? "SAVE" : "OTHER";
                    string detail = profile + "; 후보점수 " + string.Join(",", scoreDetails) +
                        (options.Count > scoreDetails.Count ? ",...(" + options.Count + "개)" : "") +
                        "; 상점기준 " + entryThreshold + "G; 반복접수 " + consecutiveAccepted +
                        "; 결제 성향 모델 신호 " + paymentIntent + "/100, " + paymentConsideration +
                        " (성향은 모델 가정; 실제 과금 아님; 확정된 로컬 예산만 허용); 반응대기 " + delay.ToString("0.00", CultureInfo.InvariantCulture) + "초 (모델 가정)";
                    if (psychology != null && psychology.Enabled)
                        detail += "; 동적심리 " + psychology.CurrentDecisionId + "; collection=" + collection + "→" + effectiveCollection +
                            "; 선택보정=" + (bestScore - selectedBaseScore) + "; 가정모델, 실제감정 아님";
                    if (best.Action == APAction.OpenGoalShop && state.FurnitureOptions.TryGetValue(best.TargetId, out var chosen) && chosen != null)
                        detail += "; 선택 가구=" + chosen.Name + "(" + chosen.Id + "), 실제 가격=" + chosen.Price +
                            ", 가구 평점=" + chosen.AddScore + ", 세트=" + (chosen.SetId ?? "미확인") +
                            ", 미보유 세트=" + (chosen.IsNewSet.HasValue ? chosen.IsNewSet.Value.ToString() : "미확인") +
                            "; 효율·세트 선호 가중치는 모델 가정";
                    if (best.Action == APAction.RecipeOpen)
                        detail += "; 선택 레시피=" + best.TargetId + ", 실제 가격=" + state.RecipePrice + "; 거래 완료는 별도 관찰";
                    if (best.Action == APAction.StaffUpgrade && state.StaffOptions.TryGetValue(best.TargetId, out var chosenStaff))
                        detail += "; 선택 직원=" + chosenStaff.Name + "(" + chosenStaff.Id + "), 현재 레벨=" + chosenStaff.Level +
                            ", 실제 가격=" + chosenStaff.Price + "; 직원 선호 가중치는 모델 가정, 결과는 별도 관찰";
                    if (best.Action == APAction.QuestStaffGrant)
                        detail += "; 현재 무료 고용 후보=" + best.TargetId + "; 기존 게임의 현재 퀘스트 조건 확인; 배치와 업무는 별도 관찰";
                    if (best.Action == APAction.StaffEquip && state.StaffEquipOptions.TryGetValue(best.TargetId, out var equippedStaff))
                        detail += "; 보유 직원=" + equippedStaff.Name + "(" + equippedStaff.Id + "), 빈 역할=" + equippedStaff.Role +
                            "; 무상 배치, 직원 선호는 모델 가정; 실제 배치·활동·저장 별도";
                    lastVariationSelectedKey = best.Key;
                    if (waiting) { WaitingReason = best.Key + "; " + detail; return null; }
                    variationAppliedToSelection = true;
                    waitingKey = null;
                    best.Reason = detail;
                }
                else { waitingKey = null; Intent = reserveBlocked ? "SAVE" : "OTHER";
                    psychology?.RecordDecision(state, 0, null, null, 0, 0, 0, 0, 0, false);
                    WaitingReason = "실행 가능한 후보 없음 또는 상점 진입 보류; 상점기준 " + entryThreshold +
                    "G; " + paymentConsideration + " (모델 신호, 제안·결제 없음)"; }
                return best;
            }
        }

        // Internal diagnostic only: choose bridge-provided targets, never manufacture availability.
        private sealed class ExperimentalUiPolicy : IAPDecisionPolicy
        {
            private static readonly APAction[] Order = { APAction.CameraKitchen, APAction.CameraHall,
                APAction.RecipeOpen, APAction.RecipeSelect, APAction.RecipeBuy, APAction.RecipeClose };
            private readonly APGoalPolicy fallback = new APGoalPolicy();
            public APDecision Choose(APObservation state, ISet<string> rejected = null)
            {
                if (state == null) throw new ArgumentNullException(nameof(state));
                foreach (var action in Order)
                {
                    if (!state.Available.Contains(action) || !state.Targets.TryGetValue(action, out var targets) || targets == null) continue;
                    foreach (string target in targets)
                        if (!string.IsNullOrWhiteSpace(target) && (rejected == null || !rejected.Contains(action + "|" + target)))
                            return new APDecision { Action = action, TargetId = target, Reason = "실제 제공된 미검증 화면 행동 후보" };
                }
                return fallback.Choose(state, rejected);
            }
        }
#endif

        // Candidates differ only in which already-admitted work they prefer.
        // Employee assignment, recipe purchase and physical UI are not offered
        // by this policy and are not inferred from its name.
        private sealed class WorkPriorityCandidate : IAPDecisionPolicy
        {
            private static readonly APAction[] CustomerFirst = { APAction.Serve, APAction.Order, APAction.Guide, APAction.Call,
                APAction.Collect, APAction.Clean, APAction.Wash };
            private static readonly APAction[] MaintenanceFirst = { APAction.Wash, APAction.Clean, APAction.Collect,
                APAction.Serve, APAction.Order, APAction.Guide, APAction.Call };
            private readonly APGoalPolicy goal = new APGoalPolicy();
            private readonly APAction[] order;
            private uint random;
            internal WorkPriorityCandidate(int seed, bool maintenance)
            {
                order = maintenance ? MaintenanceFirst : CustomerFirst;
                random = unchecked((uint)seed ^ (maintenance ? 0x73f14291u : 0x2a8ce053u));
                if (random == 0) random = 0x6d2b79f5u;
            }
            private uint Next() { unchecked { random ^= random << 13; random ^= random >> 17; random ^= random << 5; return random; } }
            public APDecision Choose(APObservation state, ISet<string> rejected = null)
            {
                if (state == null) throw new ArgumentNullException(nameof(state));
                // Unlike legacy global actions, this candidate never creates a
                // target: require an explicit nonempty bridge-supplied target.
                var safe = state.Snapshot();
                safe.Available.RemoveAll(a => !safe.Targets.TryGetValue(a, out var t) || t == null || !t.Exists(x => !string.IsNullOrWhiteSpace(x)));
                bool inShop = state.Available.Contains(APAction.SelectGoal) || state.Available.Contains(APAction.BuyGoal) ||
                    state.Available.Contains(APAction.EquipGoal) || state.Available.Contains(APAction.CloseGoalShop);
                if (inShop)
                {
                    safe.Available.RemoveAll(a => a != APAction.SelectGoal && a != APAction.BuyGoal &&
                        a != APAction.EquipGoal && a != APAction.CloseGoalShop);
                    return goal.Choose(safe, rejected);
                }
                foreach (var a in order)
                {
                    if (!safe.Available.Contains(a)) continue;
                    var choices = new SortedSet<string>(StringComparer.Ordinal);
                    foreach (string target in safe.Targets[a])
                    {
                        if (string.IsNullOrWhiteSpace(target)) continue;
                        var key = a + "|" + target;
                        if (rejected == null || !rejected.Contains(key)) choices.Add(target);
                        if (choices.Count > 2048) throw new InvalidOperationException("Candidate limit exceeded.");
                    }
                    if (choices.Count == 0) continue;
                    int index = (int)(Next() % (uint)choices.Count);
                    foreach (string target in choices) if (index-- == 0)
                        return new APDecision { Action = a, TargetId = target, Reason = "실제 제공된 행동 중 우선순위로 선택한 미검증 성향 후보" };
                }
                return goal.Choose(safe, rejected);
            }
        }

        private sealed class SpendNowCandidate : IAPDecisionPolicy
        {
            private readonly APGoalPolicy goal = new APGoalPolicy();
            private uint random;
            private readonly uint shopPriorityPercent;
            internal SpendNowCandidate(int seed)
            {
                random = unchecked((uint)seed ^ 0x5d2ac7efu);
                if (random == 0) random = 0x6d2b79f5u;
                shopPriorityPercent = 70u + Next() % 26u;
            }
            private uint Next() { unchecked { random ^= random << 13; random ^= random >> 17; random ^= random << 5; return random; } }
            public APDecision Choose(APObservation state, ISet<string> rejected = null)
            {
                if (state == null) throw new ArgumentNullException(nameof(state));
                bool inShop = state.Available.Contains(APAction.SelectGoal) || state.Available.Contains(APAction.BuyGoal) ||
                    state.Available.Contains(APAction.EquipGoal) || state.Available.Contains(APAction.CloseGoalShop);
                if (inShop || (state.Available.Contains(APAction.OpenGoalShop) && Next() % 100u < shopPriorityPercent))
                {
                    var snapshot = state.Snapshot();
                    snapshot.Available.RemoveAll(a => a != APAction.SelectGoal && a != APAction.BuyGoal &&
                        a != APAction.EquipGoal && a != APAction.CloseGoalShop && a != APAction.OpenGoalShop);
                    var selected = goal.Choose(snapshot, rejected);
                    if (selected != null) { selected.Reason += "; 소비 우선 후보: 실제 제공된 상점 행동"; return selected; }
                }
                var fallback = goal.Choose(state, rejected);
                if (fallback != null) fallback.Reason += "; 소비 우선 후보의 일반 행동";
                return fallback;
            }
        }

        // Chooses promptly from available bridge actions; no forced clicks,
        // repeated input, physical pointer events or engine speed changes.
        private sealed class QuickOperationsCandidate : IAPDecisionPolicy
        {
            private readonly APGoalPolicy goal = new APGoalPolicy();
            private uint random;
            internal QuickOperationsCandidate(int seed)
            { random = unchecked((uint)seed ^ 0xc217e31du); if (random == 0) random = 0x6d2b79f5u; }
            private uint Next() { unchecked { random ^= random << 13; random ^= random >> 17; random ^= random << 5; return random; } }
            private static int Weight(APAction action) => action == APAction.Serve || action == APAction.Order ? 4 :
                action == APAction.Guide ? 3 : action == APAction.Collect || action == APAction.Call ||
                action == APAction.Clean || action == APAction.Wash ? 2 : 1;
            public APDecision Choose(APObservation state, ISet<string> rejected = null)
            {
                if (state == null) throw new ArgumentNullException(nameof(state));
                if (state.Available.Contains(APAction.SelectGoal) || state.Available.Contains(APAction.BuyGoal) ||
                    state.Available.Contains(APAction.EquipGoal) || state.Available.Contains(APAction.CloseGoalShop))
                {
                    var snapshot = state.Snapshot();
                    snapshot.Available.RemoveAll(a => a != APAction.SelectGoal && a != APAction.BuyGoal &&
                        a != APAction.EquipGoal && a != APAction.CloseGoalShop);
                    return goal.Choose(snapshot, rejected);
                }
                var choices = new SortedDictionary<string, APDecision>(StringComparer.Ordinal);
                foreach (var action in state.Available)
                {
                    if (!state.Targets.TryGetValue(action, out var targets) || targets == null) continue;
                    foreach (var target in targets)
                    {
                        if (string.IsNullOrWhiteSpace(target)) continue;
                        var decision = new APDecision { Action = action, TargetId = target, Reason = "신속 운영 후보: 실제 제공된 행동만 선택" };
                        if ((rejected == null || !rejected.Contains(decision.Key)) && !choices.ContainsKey(decision.Key))
                        { if (choices.Count >= 2048) throw new InvalidOperationException("Candidate limit exceeded."); choices.Add(decision.Key, decision); }
                    }
                }
                int total = 0; foreach (var item in choices.Values) total += Weight(item.Action);
                if (total == 0) return null;
                int pick = (int)(Next() % (uint)total);
                foreach (var item in choices.Values) { pick -= Weight(item.Action); if (pick < 0) return item; }
                throw new InvalidOperationException("Candidate selection failed.");
            }
        }

        // Deliberately limited to the one furniture goal the bridge exposes.
        // This is a shop-entry balance threshold, not a post-purchase reserve.
        private sealed class SavingPolicy : IAPDecisionPolicy
        {
            private readonly APGoalPolicy goal = new APGoalPolicy();
            private readonly long reserve;
            internal SavingPolicy(int seed)
            {
                uint mixed = unchecked((uint)seed * 1664525u + 1013904223u);
                reserve = 1500L + (mixed % 1001u);
            }
            public APDecision Choose(APObservation state, ISet<string> rejected = null)
            {
                if (state == null) throw new ArgumentNullException(nameof(state));
                var candidates = state.Snapshot();
                bool? owned = state.TargetId == null ? state.GoalOwned : state.TargetOwned;
                bool? equipped = state.TargetId == null ? state.GoalEquipped : state.TargetEquipped;
                bool freePlacement = owned == true && equipped == false;
                if (!freePlacement && (!state.Gold.HasValue || state.Gold.Value < reserve))
                {
                    // Once the bridge has opened a shop it may offer no close
                    // until the purchase/equip sequence completes. Gate entry,
                    // not an in-progress transaction, to avoid stranding it.
                    candidates.Available.RemoveAll(a => a == APAction.OpenGoalShop);
                }
                var selected = goal.Choose(candidates, rejected);
                if (selected != null) selected.Reason += "; 구매용 상점 진입 잔액 기준 " + reserve + " Gold";
                return selected;
            }
        }

        // Seeded exploration of already admitted action/target pairs only.
        // It cannot add content, fabricate a purchase or override bridge checks.
        private sealed class ExplorePolicy : IAPDecisionPolicy
        {
            private uint random;
            internal ExplorePolicy(int seed)
            {
                random = unchecked((uint)seed ^ 0xa511e9b3u);
                if (random == 0) random = 0x6d2b79f5u;
            }
            private uint Next() { unchecked { random ^= random << 13; random ^= random >> 17; random ^= random << 5; return random; } }
            public APDecision Choose(APObservation state, ISet<string> rejected = null)
            {
                if (state == null) throw new ArgumentNullException(nameof(state));
                var choices = new SortedDictionary<string, APDecision>(StringComparer.Ordinal);
                foreach (var action in state.Available)
                {
                    if (!state.Targets.TryGetValue(action, out var targets)) targets = new List<string> { "@global" };
                    if (targets == null) continue;
                    foreach (var target in targets)
                    {
                        if (string.IsNullOrWhiteSpace(target)) continue;
                        var decision = new APDecision { Action = action, TargetId = target, Reason = "시드 기반 탐색: 실제 제시된 행동" };
                        if ((rejected == null || !rejected.Contains(decision.Key)) && !choices.ContainsKey(decision.Key))
                            choices.Add(decision.Key, decision);
                    }
                }
                if (choices.Count == 0) return null;
                int index = (int)(Next() % (uint)choices.Count);
                foreach (var choice in choices.Values) if (index-- == 0) return choice;
                throw new InvalidOperationException("Policy candidate selection failed.");
            }
        }

        private sealed class OperationsPolicy : IAPDecisionPolicy
        {
            private readonly APGoalPolicy goal = new APGoalPolicy();
            private static readonly APAction[] Work = { APAction.Serve, APAction.Order, APAction.Clean,
                APAction.Wash, APAction.Collect, APAction.Guide, APAction.Call };
            public APDecision Choose(APObservation state, ISet<string> rejected = null)
            {
                if (state == null) throw new ArgumentNullException(nameof(state));
                // Once a shop is in progress, do not interleave unrelated work.
                if (state.Available.Contains(APAction.SelectGoal) || state.Available.Contains(APAction.BuyGoal)
                    || state.Available.Contains(APAction.EquipGoal) || state.Available.Contains(APAction.CloseGoalShop))
                {
                    var transaction = state.Snapshot();
                    foreach (var work in Work) transaction.Available.Remove(work);
                    return goal.Choose(transaction, rejected);
                }
                foreach (var action in Work)
                {
                    if (!state.Available.Contains(action)) continue;
                    if (!state.Targets.TryGetValue(action, out var targets)) targets = new List<string> { "@global" };
                    foreach (string target in targets)
                    {
                        if (string.IsNullOrWhiteSpace(target)) continue;
                        var decision = new APDecision { Action = action, TargetId = target, Reason = "운영 우선 정책: 실제 제시된 행동" };
                        if (rejected == null || !rejected.Contains(decision.Key)) return decision;
                    }
                }
                return goal.Choose(state, rejected);
            }
        }

        private sealed class SlowPolicy : IAPDecisionPolicy
        {
            private readonly APGoalPolicy goal = new APGoalPolicy();
            private uint random;
            private string waitingKey;
            private double readyAt;
            internal SlowPolicy(int seed) { random = unchecked((uint)seed ^ 0x9e3779b9u); if (random == 0) random = 0x6d2b79f5u; }
            private uint Next() { unchecked { random ^= random << 13; random ^= random >> 17; random ^= random << 5; return random; } }
            public APDecision Choose(APObservation state, ISet<string> rejected = null)
            {
                if (state == null) throw new ArgumentNullException(nameof(state));
                var candidate = goal.Choose(state, rejected);
                if (candidate == null) { waitingKey = null; return null; }
                if (!string.Equals(waitingKey, candidate.Key, StringComparison.Ordinal))
                {
                    waitingKey = candidate.Key;
                    readyAt = state.ProcessingSeconds + 1d + (Next() % 2001u) / 1000d;
                }
                if (state.ProcessingSeconds < readyAt) return null;
                waitingKey = null;
                candidate.Reason += "; 느린 반응(실시간 1~3초 대기)";
                return candidate;
            }
        }
    }

    // In-memory replay candidate. It is deliberately not registered in
    // AP01PlayerPolicies.Create or exposed by the Player command line/UI.
    // A future file loader must separately verify QA-only path, ownership and
    // the run/build identity before passing bounded text to Parse.
    internal sealed class APReplayPolicy : IAPDecisionPolicy
    {
        private sealed class Step
        {
            internal APAction Action;
            internal string Target, ContextTarget;
            internal double ProcessingSeconds;
            internal readonly Dictionary<string, string> State = new Dictionary<string, string>(StringComparer.Ordinal);
        }
        private const int MaxActions = 10000, MaxText = 4 * 1024 * 1024;
        private const double WaitSeconds = 10;
        private static readonly string[] StateFields = { "gold", "diamonds", "lifetimeIncome", "score", "waitingPeople", "goalOwned", "goalEquipped", "targetOwned", "targetEquipped" };
        private readonly List<Step> steps;
        private int index;
        private bool awaitingDispatch;
        internal bool Terminal { get; private set; }
        internal bool TraceReached { get; private set; }
        internal string Detail { get; private set; }
        internal Action<int, string> DivergenceObserved;
        internal int Index => index;
        internal bool SourceStateIncomplete { get; private set; }
        private APReplayPolicy(List<Step> values) { steps = values; }

        internal static APReplayPolicy Parse(string json, string sourceRunId, string buildId,
            string buildHash, string contentHash, string policyId, string policyVersion, int seed, string profile)
        {
            if (string.IsNullOrEmpty(json) || json.Length > MaxText) throw new ArgumentException("Replay plan size.");
            JObject root;
            using (var reader = new JsonTextReader(new StringReader(json)) { MaxDepth = 32, DateParseHandling = DateParseHandling.None })
            {
                root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (reader.Read()) throw new ArgumentException("Trailing replay content.");
            }
            if ((int?)root["schemaVersion"] != 1 || (string)root["executionCapability"] != "NOT_IMPLEMENTED" ||
                (string)root["status"] != "OBSERVED_ACCEPTED_ACTIONS_ONLY") throw new ArgumentException("Incomplete replay plan.");
            Match(root, "sourceRunId", sourceRunId, false); Match(root, "gameBuildId", buildId, false);
            Match(root, "buildHash", buildHash, true); Match(root, "contentHash", contentHash, true);
            Match(root, "policyId", policyId, false); Match(root, "policyVersion", policyVersion, false);
            Match(root, "initialProfile", profile, false);
            if (profile != "fresh-temporary-no-slots" || (int?)root["seed"] != seed)
                throw new ArgumentException("Replay profile or seed mismatch.");
            if (!(root["actions"] is JArray items) || items.Count == 0 || items.Count > MaxActions)
                throw new ArgumentException("Replay action count.");
            var steps = new List<Step>(items.Count);
            bool stateIncomplete = false;
            double prior = -1;
            foreach (var token in items)
            {
                if (!(token is JObject item) || !Enum.TryParse((string)item["action"], false, out APAction action) ||
                    !Enum.IsDefined(typeof(APAction), action) || action.ToString() != (string)item["action"])
                    throw new ArgumentException("Replay action invalid.");
                string target = (string)item["targetId"], context = (string)item["observedContextTargetId"];
                if (!SafeTarget(target) || (context != null && !SafeTarget(context))) throw new ArgumentException("Replay target invalid.");
                if (context == null) stateIncomplete = true;
                var time = (double?)item["processingSeconds"];
                if (!time.HasValue || double.IsNaN(time.Value) || double.IsInfinity(time.Value) || time.Value < prior || time.Value < 0 || time.Value > 86400)
                    throw new ArgumentException("Replay timing invalid.");
                var step = new Step { Action = action, Target = target, ContextTarget = context, ProcessingSeconds = time.Value };
                if (!(item["state"] is JObject state)) throw new ArgumentException("Replay state absent.");
                foreach (string field in StateFields)
                {
                    var value = state[field];
                    if (value == null || value.Type == JTokenType.Null) { stateIncomplete = true; continue; } // unobserved, never equal-by-assumption
                    string v = value.ToString();
                    if (field.EndsWith("Owned", StringComparison.Ordinal) || field.EndsWith("Equipped", StringComparison.Ordinal))
                    { if (!bool.TryParse(v, out bool parsed)) throw new ArgumentException("Replay boolean invalid."); v = parsed.ToString(); }
                    else { if (!long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed)) throw new ArgumentException("Replay integer invalid."); v = parsed.ToString(CultureInfo.InvariantCulture); }
                    step.State.Add(field, v);
                }
                steps.Add(step); prior = time.Value;
            }
            return new APReplayPolicy(steps) { SourceStateIncomplete = stateIncomplete };
        }

        private static void Match(JObject root, string key, string expected, bool ignoreCase)
        {
            if (string.IsNullOrEmpty(expected) || !string.Equals((string)root[key], expected,
                ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new ArgumentException("Replay condition mismatch: " + key);
        }
        private static bool SafeTarget(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 100 || value.Contains("..")) return false;
            foreach (char c in value)
                if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '.' || c == '/' || c == '-')) return false;
            return true;
        }
        // These are only target identity shapes supported by the existing
        // bridge. Catalog IDs are compared against the currently offered game
        // target; this does not establish full state equivalence or reproduction.
        // New action kinds must not silently become replayable.
        private static bool ReplayTargetSupported(APAction action, string target)
        {
            switch (action)
            {
                case APAction.OpenGoalShop: case APAction.SelectGoal:
                case APAction.BuyGoal: case APAction.EquipGoal:
                    return SafeTarget(target) && !target.Contains("/");
                case APAction.CloseGoalShop:
                    return target == "UIFurniture" || target == "RestaurantAdminUI";
                case APAction.Call: return target == "Floor1/customer-call";
                case APAction.Wash: return target == "Floor1/sink";
                default: return false;
            }
        }
        public APDecision Choose(APObservation state, ISet<string> rejected = null)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (Terminal || awaitingDispatch) return null;
            var step = steps[index];
            // A missing recorded value is not an implicit match. Stop before dispatch.
            if (step.ContextTarget == null || step.State.Count != StateFields.Length)
            { Diverge("SOURCE_STATE_INCOMPLETE;action=" + step.Action + ";target=" + step.Target); return null; }
            if (step.Action == APAction.Collect || step.Action == APAction.Order || step.Action == APAction.Serve || step.Action == APAction.Clean || step.Action == APAction.Guide)
            { Diverge("UNSTABLE_INSTANCE_TARGET;action=" + step.Action + ";target=" + step.Target); return null; }
            if (!ReplayTargetSupported(step.Action, step.Target))
            { Diverge("ACTION_OR_TARGET_NOT_REPLAY_VALIDATED;action=" + step.Action + ";target=" + step.Target); return null; }
            if (state.ProcessingSeconds < step.ProcessingSeconds) return null;
            if (state.ProcessingSeconds > step.ProcessingSeconds + WaitSeconds)
            { Diverge("CANDIDATE_TIMEOUT;action=" + step.Action + ";target=" + step.Target + ";expectedSeconds=" +
                step.ProcessingSeconds.ToString("R", CultureInfo.InvariantCulture) + ";observedSeconds=" +
                state.ProcessingSeconds.ToString("R", CultureInfo.InvariantCulture)); return null; }
            bool candidate = state.Available.Contains(step.Action) && state.Targets.TryGetValue(step.Action, out var targets)
                && targets != null && targets.Contains(step.Target);
            if (!candidate)
            {
                return null;
            }
            if (step.ContextTarget != null && !string.Equals(step.ContextTarget, state.TargetId, StringComparison.Ordinal))
            { Diverge(state.TargetId == null ? "CONTEXT_TARGET_UNOBSERVED" : "CONTEXT_TARGET_DIFFERENT"); return null; }
            foreach (var expected in step.State)
            {
                string actual = StateValue(state, expected.Key);
                if (actual == null) { Diverge("STATE_UNOBSERVED:" + expected.Key); return null; }
                if (!string.Equals(actual, expected.Value, StringComparison.Ordinal)) { Diverge("STATE_DIFFERENT:" + expected.Key + ":expected=" + expected.Value + ":observed=" + actual); return null; }
            }
            var decision = new APDecision { Action = step.Action, TargetId = step.Target, Reason = "재현 기록의 접수 행동 시도; 완료는 별도 확인" };
            if (rejected != null && rejected.Contains(decision.Key)) { Diverge("REJECTED_BY_SESSION"); return null; }
            awaitingDispatch = true; return decision;
        }
        internal void ObserveDispatch(APDecision decision, bool accepted)
        {
            if (Terminal) return;
            var step = steps[index];
            if (!awaitingDispatch || decision == null || decision.Action != step.Action || decision.TargetId != step.Target)
            { Diverge("DISPATCH_IDENTITY_MISMATCH"); return; }
            awaitingDispatch = false;
            if (!accepted) { Diverge("DISPATCH_REJECTED"); return; }
            index++;
            if (index == steps.Count) { Terminal = TraceReached = true;
                Detail = "RECORDED_ACCEPTANCES_REACHED_NOT_COMPLETION_OR_REPRODUCTION;" +
                    (SourceStateIncomplete ? "STATE_COMPARISON_INCOMPLETE" : "RECORDED_FIELDS_ONLY_NOT_FULL_STATE"); }
        }
        internal void StopAtPlayTimeLimit() { if (!Terminal) Diverge("PLAY_TIME_LIMIT;remaining=" + (steps.Count - index)); }
        private void Diverge(string reason)
        {
            if (Terminal) return;
            Terminal = true; Detail = "index=" + index + ";" + reason;
            try { DivergenceObserved?.Invoke(index, reason); } catch (Exception) { /* Never dispatch because diagnostics failed. */ }
        }
        private static string StateValue(APObservation s, string field)
        {
            object value = field switch {
                "gold" => s.Gold, "diamonds" => s.Diamonds, "lifetimeIncome" => s.LifetimeIncome,
                "score" => s.Score, "waitingPeople" => s.WaitingPeople, "goalOwned" => s.GoalOwned,
                "goalEquipped" => s.GoalEquipped, "targetOwned" => s.TargetOwned, "targetEquipped" => s.TargetEquipped,
                _ => null };
            return value == null ? null : Convert.ToString(value, CultureInfo.InvariantCulture);
        }
    }
}
#endif
