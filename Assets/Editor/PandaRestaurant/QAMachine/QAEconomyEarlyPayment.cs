#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomyEarlyPaymentContract
    {
        public string Version = "1", Status = "BLOCKED", ContentHash;
        public List<QAEconomySourceFact> Facts = new List<QAEconomySourceFact>();
        public List<QAEconomySource> Sources = new List<QAEconomySource>();
        public List<string> Issues = new List<string>();
    }
    [Serializable] public sealed class QAEconomyEarlyTipCondition
    {
        public string StageId, Evidence;
        public bool? StableStageAndAccount, NoOtherTipChanges, NonReentrant, NoAds;
    }
    [Serializable] public sealed class QAEconomyEarlyPaymentTransition
    {
        public int Sequence;
        public string Route, Action, Phase, Outcome, Reason, PaymentId, CollectionId;
        public decimal GoldDelta, ConfirmedSettlementGold, ConfirmedTipGold, TotalConfirmedGold,
            CoinAreaGold, PendingCollectionGold;
        public int TipPool, PendingTipAmount;
    }
    [Serializable] public sealed class QAEconomyEarlyPaymentResult
    {
        public string Status = "READY", PaymentId, TipPhase = "NOT_REQUESTED", ContractHash, ConditionHash;
        public decimal ConfirmedSettlementGold, ConfirmedTipGold, TotalConfirmedGold;
        public int TipPool, PendingTipAmount;
        public List<string> Issues = new List<string>();
        public List<QAEconomyEarlyPaymentTransition> Transitions = new List<QAEconomyEarlyPaymentTransition>();
        public List<QAEconomySourceFact> Facts = new List<QAEconomySourceFact>();
        public List<QAEconomySource> Sources = new List<QAEconomySource>();
    }

    // A narrow interpretation of the normal, non-ad tip collection. No production object is used.
    public static class QAEconomyEarlyPayment
    {
        public static QAEconomyEarlyPaymentContract ReadContract(string projectRoot)
        {
            const string ui = "Assets/Scripts/UI/TipUI/UITip.cs", stage = "Assets/Scripts/UserData/StageInfo.cs",
                user = "Assets/Scripts/UserData/UserInfo.cs", table = "Assets/Scripts/Table/TableManager.cs";
            var c = new QAEconomyEarlyPaymentContract(); var r = new QAEconomySourceReader(projectRoot);
            try
            {
                r.RequireContains(ui, "_collectTipButton.onClick.AddListener(OnCollectTipButtonClicked);", "normal tip button binding");
                r.RequireContains(ui, "if (UserInfo.GetTip(UserInfo.CurrentStage) <= 0)", "empty tip click guard");
                r.RequireContains(ui, "GiveTipAnime(false);", "normal non-ad collection");
                r.RequireContains(ui, "Tween.Wait(_hideDuration, () =>", "delayed tip callback");
                r.RequireContains(ui, "int tip = isAds ? UserInfo.GetTip(UserInfo.CurrentStage) * 2 : UserInfo.GetTip(UserInfo.CurrentStage);", "callback reads current stage/pool");
                r.RequireContains(ui, "UserInfo.TipCollection(UserInfo.CurrentStage, isAds);", "Gold commit before decorative coin animation");
                string uiBody = Between(r.Text(ui), "private void GiveTipAnime(bool isAds)", "private void OnChangeMoneyEvent()");
                int commitAt = uiBody.IndexOf("UserInfo.TipCollection(UserInfo.CurrentStage, isAds);", StringComparison.Ordinal);
                if (commitAt < 0 || commitAt >= uiBody.IndexOf("ObjectPoolManager.Instance.SpawnUIEffect", StringComparison.Ordinal))
                    throw new InvalidDataException("Tip commit/animation order is outside the supported contract.");
                string body = Between(r.Text(stage), "public void TipCollection(bool isWatchingAds = false)", "public void TipCollection(int value");
                if (!body.Contains("int addMoneyValue = isWatchingAds ? _tip * 2 : _tip;")
                    || !body.Contains("UserInfo.AddMoney(addMoneyValue);") || !body.Contains("_tip = 0;")
                    || body.IndexOf("UserInfo.AddMoney(addMoneyValue);", StringComparison.Ordinal) >= body.IndexOf("_tip = 0;", StringComparison.Ordinal))
                    throw new InvalidDataException("Selected whole-pool tip credit/clear sequence is unconfirmed.");
                r.RequireContains(user, "_stageInfos[stageIndex].TipCollection(isWatchingAds);", "selected stage bridge");
                r.RequireContains(user, "public static void AddMoney(long value)", "same Gold wallet as settlement");
                r.RequireContains(table, "UserInfo.AddTip(paymentStage, finalPaymentTip);", "meal tip into separate pool");
                Add(c, r, "tip.normal-click", "SourceFact", "Rule", "Normal collect button rejects empty pool and selects isAds=false.", ui, "private void OnCollectTipButtonClicked()", "OnCollectTipButtonClicked");
                Add(c, r, "tip.callback-commit", "SourceFact", "Gold", "Delayed callback reads the then-current stage/pool; whole-pool Gold credit precedes visual coin animation.", ui, "UserInfo.TipCollection(UserInfo.CurrentStage, isAds);", "GiveTipAnime delayed callback");
                Add(c, r, "tip.whole-pool-credit", "SourceFact", "Gold", "Non-ad whole-pool value is credited once per synchronous call, then pool is cleared. No persistent receipt key is present.", stage, "public void TipCollection(bool isWatchingAds = false)", "TipCollection(bool)");
                Add(c, r, "tip.stage-bridge", "SourceFact", "Stage", "The call indexes the current selected stage. The UI delayed path does not capture the original stage/account identity.", user, "_stageInfos[stageIndex].TipCollection(isWatchingAds);", "UserInfo.TipCollection");
                Add(c, r, "tip.separate-origin", "SourceFact", "Tip", "Meal tip enters a distinct pool; meal coin amount is not inclusive of this later tip collection.", table, "UserInfo.AddTip(paymentStage, finalPaymentTip);", "EndEat delayed tip callback");
                Add(c, r, "tip.same-gold-wallet", "SourceFact", "Gold", "Tip and meal coin collection both call the same Gold AddMoney; Tip is not a second spendable currency in the model ledger.", user, "public static void AddMoney(long value)", "UserInfo.AddMoney");
                Add(c, r, "tip.scope-no-source-identity", "AnalysisCondition", "Scope", "Model requires unchanged stage/account, no concurrent pool change and no reentrant collection. These are scope conditions, not source identity/idempotency protections.", ui, "Tween.Wait(_hideDuration, () =>", "GiveTipAnime limited comparison scope");
                c.Status = "READY";
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is InvalidOperationException)
            { c.Issues.Add(e.GetType().Name + ": " + e.Message); }
            c.Sources = r.Sources.ToList(); c.ContentHash = Hash(c); return c;
        }
        public static QAEconomyEarlyTipCondition CreateCondition() => new QAEconomyEarlyTipCondition
        {
            StageId = "Stage1", StableStageAndAccount = true, NoOtherTipChanges = true, NonReentrant = true, NoAds = true,
            Evidence = "Selected first post-Skip meal only; initially empty tip pool; same Stage1/account from normal tip click through delayed commit; no other tip accrual, collection or synchronous reentry. No live observation or production identity guarantee."
        };
        public static string Hash(QAEconomyEarlyPaymentContract c)
        { if (c == null) return null; var t = JObject.Parse(QAEconomyStore.ToJson(c)); t.Remove("contentHash"); return QAEconomyStore.Hash(Encoding.UTF8.GetBytes(t.ToString(Formatting.None))); }
        internal static T Copy<T>(T value) => JsonConvert.DeserializeObject<T>(QAEconomyStore.ToJson(value));
        static string Between(string text, string start, string end)
        { int a = text.IndexOf(start, StringComparison.Ordinal), b = a < 0 ? -1 : text.IndexOf(end, a + start.Length, StringComparison.Ordinal); if (a < 0 || b < 0) throw new InvalidDataException("Tip source method boundaries missing."); return text.Substring(a, b - a); }
        static void Add(QAEconomyEarlyPaymentContract c, QAEconomySourceReader r, string id, string kind, string unit, string text, string path, string needle, string member)
            => c.Facts.Add(new QAEconomySourceFact { Id = id, Classification = kind, Status = kind == "AnalysisCondition" ? "Selected" : "Known", Unit = unit, Text = text,
                Condition = "First single meal, whole pool, normal non-ad collection, stable stage/account, no concurrent tip change or reentry", Evidence = new List<QAEconomyProvenance> { r.Evidence(path, needle, member) } });
    }

    // Owns one meal receipt and its separate tip collection; it cannot create a second meal.
    public sealed class QAEconomyEarlyPaymentSession
    {
        readonly QAEconomySettlementReceipt meal;
        readonly QAEconomyEarlyPaymentResult result;
        readonly string paymentId;
        QAEconomySettlementTransition mealView;
        string tipCollectionId;
        bool ready, tipPoolAccepted, tipRequested, tipClaimed, tipIssued, tipBlocked;
        int poolAtRequest;
        public QAEconomyEarlyPaymentResult Result => QAEconomyEarlyPayment.Copy(result);

        public QAEconomyEarlyPaymentSession(QAEconomySettlementContract settlementContract, QAEconomySettlementInput settlementInput,
            QAEconomyEarlyPaymentContract tipContract, QAEconomyEarlyTipCondition tipCondition, string paymentId)
        {
            if (String.IsNullOrWhiteSpace(paymentId)) throw new ArgumentException("Stable model payment identity required.", nameof(paymentId));
            this.paymentId = paymentId;
            var sc = QAEconomyEarlyPayment.Copy(settlementContract); var si = QAEconomyEarlyPayment.Copy(settlementInput);
            var tc = QAEconomyEarlyPayment.Copy(tipContract); var condition = QAEconomyEarlyPayment.Copy(tipCondition);
            result = new QAEconomyEarlyPaymentResult { PaymentId = paymentId, ContractHash = tc?.ContentHash,
                ConditionHash = QAEconomyStore.Hash(Encoding.UTF8.GetBytes(QAEconomyStore.ToJson(condition))) };
            var calculation = QAEconomySourceSettlement.Evaluate(sc, si);
            if (calculation.Status != "READY") result.Issues.AddRange(calculation.Issues);
            if (tc == null || tc.Status != "READY" || tc.ContentHash != QAEconomyEarlyPayment.Hash(tc)) result.Issues.Add("TIP_SOURCE_CONTRACT_UNCONFIRMED");
            if (si?.InitialTip != 0) result.Issues.Add("FIRST_PAYMENT_REQUIRES_SOURCE_EMPTY_TIP_POOL");
            if (condition == null || condition.StageId != "Stage1" || condition.StableStageAndAccount != true || condition.NoOtherTipChanges != true
                || condition.NonReentrant != true || condition.NoAds != true || String.IsNullOrWhiteSpace(condition.Evidence)) result.Issues.Add("TIP_ANALYSIS_SCOPE_UNCONFIRMED");
            result.Facts.AddRange(sc?.Facts ?? new List<QAEconomySourceFact>()); result.Facts.AddRange(tc?.Facts ?? new List<QAEconomySourceFact>());
            result.Sources = (sc?.Sources ?? new List<QAEconomySource>()).Concat(tc?.Sources ?? new List<QAEconomySource>()).GroupBy(x => x.Path).Select(x => x.First()).ToList();
            if ((sc?.Sources ?? new List<QAEconomySource>()).Concat(tc?.Sources ?? new List<QAEconomySource>()).GroupBy(x => x.Path).Any(g => g.Select(x => x.Sha256).Distinct().Count() != 1)) result.Issues.Add("PAYMENT_SOURCE_CHANGED_BETWEEN_CONTRACTS");
            ready = result.Issues.Count == 0;
            if (!ready) { result.Status = "BLOCKED"; result.TipPhase = "BLOCKED"; }
            meal = new QAEconomySettlementReceipt(sc, si, paymentId);
        }
        public QAEconomyEarlyPaymentTransition CompleteMeal(bool currentUse, bool eatingCompleted)
            => Meal("CompleteMeal", () => meal.CompleteMeal(currentUse, eatingCompleted));
        public QAEconomyEarlyPaymentTransition ConfirmMealTip(bool currentUse, bool callbackCompleted)
        {
            if (!ready) return Record("TipPool", "ConfirmMealTip", "BLOCKED", "Required source or selected condition is incomplete.");
            mealView = meal.ConfirmTip(currentUse, callbackCompleted);
            if (mealView.Outcome == "TIP_POOL_COMMITTED" && !tipPoolAccepted)
            { tipPoolAccepted = true; result.TipPool = mealView.TipPool; }
            result.PendingTipAmount = mealView.PendingTipAmount;
            return Record("TipPool", "ConfirmMealTip", mealView.Outcome, mealView.Reason);
        }
        public QAEconomyEarlyPaymentTransition RequestSettlementCollection(string collectionId, int representedCoinCount, bool accountCurrent)
            => Meal("RequestSettlementCollection", () => meal.RequestCollection(collectionId, representedCoinCount, accountCurrent));
        public QAEconomyEarlyPaymentTransition ConfirmSettlementCollection(string collectionId, bool callbackCompleted, bool accountCurrent)
            => Meal("ConfirmSettlementCollection", () => meal.Confirm(collectionId, callbackCompleted, accountCurrent));
        public QAEconomySettlementIncome TakeSettlementIncome(decimal time, int order)
        { return ready ? meal.TakeConfirmedIncome(time, order) : null; }

        public QAEconomyEarlyPaymentTransition RequestTipCollection(string collectionId)
        {
            if (!ready || tipBlocked) return Record("Tip", "RequestTipCollection", "BLOCKED", "Tip contract or unchanged-stage/pool scope unavailable.");
            if (tipRequested) return Record("Tip", "RequestTipCollection", collectionId == tipCollectionId ? "DUPLICATE" : "CONFLICT", "This model payment owns one tip request; no second collection is created.");
            if (String.IsNullOrWhiteSpace(collectionId)) return Record("Tip", "RequestTipCollection", "BLOCKED", "Stable model collection identity required.");
            if (!tipPoolAccepted || result.TipPool <= 0) return Record("Tip", "RequestTipCollection", "PENDING", "Normal tip button has no collectible pool; pending meal tip is not Gold.");
            tipRequested = true; tipCollectionId = collectionId; poolAtRequest = result.TipPool; result.TipPhase = "DELAY_PENDING";
            return Record("Tip", "RequestTipCollection", "PENDING", "Normal non-ad click requests the delayed callback. Pool and Gold are unchanged.");
        }
        public QAEconomyEarlyPaymentTransition ConfirmTipCollection(string collectionId, bool delayElapsed,
            bool stageAccountUnchanged = true, bool poolUnchanged = true, bool nonReentrant = true)
        {
            if (!ready || tipBlocked) return Record("Tip", "ConfirmTipCollection", "BLOCKED", "Tip contract or unchanged-stage/pool scope unavailable.");
            if (!tipRequested) return Record("Tip", "ConfirmTipCollection", "PENDING", "Normal collection request is required.");
            if (!String.Equals(collectionId, tipCollectionId, StringComparison.Ordinal)) return Record("Tip", "ConfirmTipCollection", "CONFLICT", "Different model request identity, no credit.");
            if (tipClaimed) return Record("Tip", "ConfirmTipCollection", "DUPLICATE", "This modeled pool was already credited and cleared; zero additional Gold. No production durable receipt key is claimed.");
            if (!delayElapsed) return Record("Tip", "ConfirmTipCollection", "PENDING", "The delayed TipCollection call has not run; decorative animation completion is not required for credit.");
            if (!stageAccountUnchanged || !poolUnchanged || !nonReentrant || result.TipPool != poolAtRequest)
            {
                tipBlocked = true; result.Status = "PARTIAL_BLOCKED"; result.TipPhase = "SCOPE_BLOCKED";
                result.Issues.Add("TIP_RUNTIME_SCOPE_CHANGED");
                return Record("Tip", "ConfirmTipCollection", "BLOCKED", "The source rereads current stage/pool and has no captured account guard. Changed stage/account, concurrent pool changes or reentry are outside this model; no source rejection guarantee is inferred.");
            }
            decimal delta = result.TipPool;
            tipClaimed = true; result.ConfirmedTipGold = delta; result.TipPool = 0; result.TipPhase = "CONFIRMED";
            return Record("Tip", "ConfirmTipCollection", "COMMITTED", "The selected non-ad TipCollection call credits the entire pool to the same Gold wallet, then clears it; visual coins are not additional income.", delta);
        }
        public QAEconomySettlementIncome TakeTipIncome(decimal time, int order)
        {
            if (!ready || tipBlocked || !tipClaimed || tipIssued) return null;
            if (time < 0) throw new ArgumentOutOfRangeException(nameof(time));
            string id = "02source-tip-" + paymentId, inputId = id + "-amount";
            var evidence = result.Facts.SelectMany(x => x.Evidence).Select(x => new QAEconomyProvenance { SourcePath = x.SourcePath, SourceSha256 = x.SourceSha256,
                ExtractedUtc = x.ExtractedUtc, Line = x.Line, Column = x.Column, Location = x.Location, RecordId = x.RecordId, Member = x.Member, EvidenceKind = "SourceDerived" }).ToList();
            var income = new QAEconomySettlementIncome
            {
                Input = new QAEconomyInput { Id = inputId, Category = "SourceDerived", Name = "별도 팁 수거 확정 Gold", Unit = "Gold", CurrencyId = "Gold", TimeBasis = "ModelSecond",
                    Required = true, Approval = "Pending", ApprovalEvidence = "Source review only; no live observation or production durable duplicate guarantee.",
                    Value = QAEconomyValue.Known(result.ConfirmedTipGold, result.ConfirmedTipGold.ToString(CultureInfo.InvariantCulture), 0),
                    Condition = "Whole first-meal pool; normal non-ad delayed TipCollection; unchanged stage/account/pool; no reentry; " + result.ConditionHash,
                    CommitPoint = "MODELED_NORMAL_TIPCOLLECTION_CALL_CONFIRMED", Recurrence = "OneShot", EventScope = paymentId + "/" + tipCollectionId, Provenance = evidence },
                Event = new QAEconomyModelEvent { Id = id, Scope = "source-tip/" + paymentId + "/" + tipCollectionId, Kind = "Income", CurrencyId = "Gold", AmountInputId = inputId, Time = time, Order = order, RepeatCount = 1 }
            };
            tipIssued = true; return income;
        }
        QAEconomyEarlyPaymentTransition Meal(string action, Func<QAEconomySettlementTransition> next)
        {
            if (!ready) return Record("Settlement", action, "BLOCKED", "Required source or selected condition is incomplete.");
            mealView = next(); result.ConfirmedSettlementGold = mealView.TotalConfirmedGold;
            result.PendingTipAmount = mealView.PendingTipAmount;
            return Record("Settlement", action, mealView.Outcome, mealView.Reason, mealView.GoldDelta);
        }
        QAEconomyEarlyPaymentTransition Record(string route, string action, string outcome, string reason, decimal delta = 0)
        {
            result.TotalConfirmedGold = checked(result.ConfirmedSettlementGold + result.ConfirmedTipGold);
            var transition = new QAEconomyEarlyPaymentTransition { Sequence = result.Transitions.Count + 1, Route = route, Action = action, Phase = route == "Settlement" ? mealView?.Phase ?? "BLOCKED" : result.TipPhase,
                Outcome = outcome, Reason = reason, PaymentId = paymentId, CollectionId = route == "Settlement" ? mealView?.CollectionId : tipCollectionId,
                GoldDelta = delta, ConfirmedSettlementGold = result.ConfirmedSettlementGold, ConfirmedTipGold = result.ConfirmedTipGold, TotalConfirmedGold = result.TotalConfirmedGold,
                CoinAreaGold = mealView?.CoinAreaGold ?? 0, PendingCollectionGold = mealView?.PendingCollectionGold ?? 0, TipPool = result.TipPool, PendingTipAmount = result.PendingTipAmount };
            result.Transitions.Add(transition); return QAEconomyEarlyPayment.Copy(transition);
        }
    }
}
#endif
