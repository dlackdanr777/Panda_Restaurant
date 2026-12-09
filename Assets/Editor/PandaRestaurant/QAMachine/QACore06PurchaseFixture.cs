#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using BackEnd;
using Muks.BackEnd;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine
{
    // Non-Play production purchase slice. Every mutable dependency belongs to this lifetime.
    // The original one-argument path stays inactive and never opens a view.
    // An optional external view is owned/rendered/destroyed by its caller boundary.
    // Neither path replaces singletons, live profiles, server transport, or shared subscriptions.
    public sealed class QACore06PurchaseFixture : IDisposable
    {
        readonly object owner = new object();
        readonly string account = "core06-owned:" + Guid.NewGuid().ToString("N");
        readonly string gameRow = "core06-game:" + Guid.NewGuid().ToString("N");
        readonly string stageRow = "core06-stage:" + Guid.NewGuid().ToString("N");
        FurnitureDataManager.EditorOwnedTableCatalog catalog;
        GameObject purchaseHost, ratingHost;
        UIFurniture purchase;
        readonly bool externalView;
        bool shopUiPrepared;
        int uiButtonRequests;
        GameManager rating;
        GameDataSaveCoordinator.EditorMemoryScope memory;
        GameDataSaveCoordinator coordinator;
        GameDataSdkInitializationPolicy memoryPolicy;
        bool current = true, disposed, stageBound, ratingBound, purchaseBound, subscribed;
        int attempts, accepted, rejected, ratingNotifications;
        string lastRejection;
        JObject terminal;
        JObject cleanup = new JObject { ["closeEntry"] = false, ["disposed"] = false };
        public UserInfo.EditorOwnedGoldState GoldState { get; }
        public UIFurniture View => purchase;
        public StageInfo Stage { get; private set; }
        public FurnitureData Product { get; private set; }
        public FurnitureData NextProduct { get; private set; }
        public int Score => disposed ? (int)(terminal?["score"] ?? 0) : Stage.Score + rating.AddScore;
        bool IsCurrent() => current && GoldState.IsCurrent;
        public QACore06PurchaseFixture(UserInfo.EditorOwnedGoldState gold) : this(gold, null) { }
        public QACore06PurchaseFixture(UserInfo.EditorOwnedGoldState gold, UIFurniture existingUi)
        {
            GoldState = gold ?? throw new ArgumentNullException(nameof(gold));
            if (!gold.IsCurrent || Application.isPlaying) throw new InvalidOperationException("Fresh non-Play Gold owner required.");
            if ((object)existingUi != null && (existingUi == null || existingUi.gameObject.activeInHierarchy))
                throw new InvalidOperationException("The external shop view must be fresh and inactive before owner binding.");
            externalView = existingUi != null;
            try
            {
                catalog = FurnitureDataManager.CreateEditorOwnedTableCatalog(owner, IsCurrent);
                Product = catalog.Get("TABLE01_01"); NextProduct = catalog.Get("TABLE01_02");
                Stage = new StageInfo();
                Stage.BindEditorOwnedFurniture(owner, IsCurrent, catalog.Get); stageBound = true;
                // Host activation/Awake never precedes owner binding. These hosts stay inactive.
                ratingHost = new GameObject("QA Core06 owned rating") { hideFlags = HideFlags.HideAndDontSave };
                ratingHost.SetActive(false); rating = ratingHost.AddComponent<GameManager>();
                rating.BindEditorOwnedFurnitureRating(owner, IsCurrent, Stage.GetGiveFurnitureDataList); ratingBound = true;
                Stage.OnGiveFurnitureHandler += OnFurnitureGranted;
                rating.OnChangeScoreHandler += OnRatingChanged; subscribed = true;
                if (externalView) purchase = existingUi;
                else
                {
                    purchaseHost = new GameObject("QA Core06 owned purchase", typeof(RectTransform)) { hideFlags = HideFlags.HideAndDontSave };
                    purchaseHost.SetActive(false); purchase = purchaseHost.AddComponent<UIFurniture>();
                }
                purchase.BindEditorOwnedPurchase(owner, IsCurrent, catalog.Items, Stage, GoldState, () => Score, OnRejected);
                purchaseBound = true; purchase.OnBuyEvent += OnAccepted;
                memory = GameDataSaveCoordinator.EditorMemoryScope.Create(owner, account, gameRow);
                memory.InitializeRow(owner, "GameData", gameRow, GamePayload());
                memory.InitializeRow(owner, "Stage1Data", stageRow, StagePayload());
                bool initialized = false;
                var settings = new GameDataSdkRetrySettings(typeof(Backend).Assembly.GetName().Version, false, false, true);
                GameDataSdkInitializationPolicy.ObserveInitialization(() => settings, () => initialized,
                    () => { initialized = true; return new GameDataRawResponse(true, "200", null, "Owned memory transport policy only"); }, out memoryPolicy);
                if (memoryPolicy == null || !memoryPolicy.IsSupported) throw new InvalidOperationException("Unsupported owned SDK boundary.");
                coordinator = memory.CreateCoordinator(owner,
                    () => new GameDataSaveReadiness(true, true, IsCurrent(), true, account, memory.Target,
                        initializationPolicy: memoryPolicy),
                    () => QAEconomySdkValues.ToParam(GamePayload()), IsCurrent,
                    (identity, payload) => identity != null && memory.Target.Matches(identity.Target) ? null : "Different owned target");
            }
            catch { Dispose(); throw; }
        }
        void RequireCurrent()
        { if (!IsCurrent() || disposed) throw new InvalidOperationException("Purchase owner ended; no global fallback."); }
        void OnFurnitureGranted() { RequireCurrent(); rating.InvokeEditorOwnedFurnitureRating(owner); }
        void OnRatingChanged() { RequireCurrent(); ratingNotifications++; }
        void OnAccepted() { RequireCurrent(); accepted++; }
        void OnRejected(string reason) { RequireCurrent(); rejected++; lastRejection = reason; }
        public bool Buy()
        {
            RequireCurrent();
            if (externalView) throw new InvalidOperationException("The supplied shop must use its actual button event, not the direct fixture purchase API.");
            attempts++; int before = accepted;
            purchase.InvokeEditorOwnedPurchase(owner, Product); return accepted == before + 1;
        }
        public void PrepareShopUi()
        {
            RequireCurrent();
            if (!externalView || shopUiPrepared || purchase == null || purchase.gameObject.activeInHierarchy)
                throw new InvalidOperationException("Prepare the fresh inactive external shop view once before activation.");
            purchase.PrepareEditorOwnedShopUi(owner, Product, RecordUiButtonRequest);
            shopUiPrepared = purchase.EditorOwnedUiPrepared;
            if (!shopUiPrepared) throw new InvalidOperationException("Owned shop preparation did not complete.");
        }
        // Observation only. The production view calls this on its owned UI handler path.
        // No purchase API is invoked by this method.
        public void RecordUiButtonRequest()
        {
            RequireCurrent();
            if (!externalView || !shopUiPrepared) throw new InvalidOperationException("An owned external shop UI must be prepared before observing button requests.");
            attempts++; uiButtonRequests++;
        }
        public void RatingRecheck() { RequireCurrent(); rating.InvokeEditorOwnedFurnitureRating(owner); }
        JObject GamePayload() => new JObject {
            ["Money"] = GoldState.Money, ["TotalAddMoney"] = GoldState.TotalAddMoney,
            ["DailyAddMoney"] = GoldState.DailyAddMoney, ["WeeklyAddMoney"] = GoldState.WeeklyAddMoney };
        JObject StagePayload() => QAEconomySdkValues.ReadObject(Stage.SaveData().GetParam().GetJson());
        public JObject SaveCheckpoint()
        {
            RequireCurrent();
            // This is an explicit two-row QA checkpoint. BuyFurniture itself has no save/receipt API.
            var expectedGame = GamePayload(); var expectedStage = StagePayload();
            bool stageConfirmed = false;
            var gameRequest = coordinator.RequestAutosave();
            string stageRequest = memory.Queue(owner, "ExplicitStageCheckpoint", "Stage1Data", account, stageRow,
                expectedStage, success => { RequireCurrent(); stageConfirmed = success; });
            var deliveries = new JArray();
            foreach (var write in memory.Writes().Where(w => w.Status == "Pending"))
                deliveries.Add(new JObject { ["requestId"] = write.RequestId, ["callbackDelivered"] = memory.Reply(owner, write.RequestId, true) });
            var gameReadback = QAEconomySdkValues.ReadMemoryRow(memory.ReadRow(owner, "GameData", account, gameRow), account, gameRow);
            var stageReadback = QAEconomySdkValues.ReadMemoryRow(memory.ReadRow(owner, "Stage1Data", account, stageRow), account, stageRow);
            bool exact = JToken.DeepEquals(expectedGame, gameReadback) && JToken.DeepEquals(expectedStage, stageReadback);
            var writes = memory.Writes();
            bool gameConfirmed = gameRequest.Status == GameDataSaveRequestStatus.SuccessConfirmed;
            bool callbacksCompleted = writes.Count == 2 && writes.All(w => w.Status == "Success"
                && w.CallbackCompleted && !w.CallbackRunning && string.IsNullOrEmpty(w.Error));
            bool confirmed = gameConfirmed && stageConfirmed && callbacksCompleted;
            return new JObject {
                ["status"] = exact && confirmed ? "CONFIRMED" : !exact ? "CONTENT_MISMATCH" : "CONFIRMATION_INCOMPLETE",
                ["saveRequests"] = writes.Count,
                ["confirmed"] = writes.Count(w => w.Status == "Success" && w.CallbackCompleted && string.IsNullOrEmpty(w.Error)),
                ["failed"] = writes.Count(w => w.Status == "Failure" || !string.IsNullOrEmpty(w.Error)),
                ["pending"] = writes.Count(w => w.Status == "Pending"),
                ["gameConfirmed"] = gameConfirmed, ["allCallbacksCompleted"] = callbacksCompleted,
                ["callbackErrors"] = new JArray(writes.Where(w => !string.IsNullOrEmpty(w.Error)).Select(w => w.Error)),
                ["replyDeliveries"] = deliveries,
                ["gameRowGold"] = gameReadback["Money"], ["gameRowPositiveTotal"] = gameReadback["TotalAddMoney"],
                ["stageOwnedIds"] = stageReadback["GiveFurnitureList"], ["stageBaseScore"] = stageReadback["Score"],
                ["derivedScore"] = Score, ["roundTripMatches"] = exact, ["ContentStatus"] = exact ? "EXACT" : "MISMATCH",
                ["gameRequestStatus"] = gameRequest.Status.ToString(), ["stageRequestId"] = stageRequest, ["stageConfirmed"] = stageConfirmed,
                ["gameReadback"] = gameReadback, ["stageReadback"] = stageReadback,
                ["writes"] = JArray.FromObject(writes), ["memorySnapshot"] = JObject.FromObject(memory.Snapshot()),
                ["saveContract"] = "Explicit owned checkpoint; not automatic furniture purchase receipt",
                ["scope"] = "Gold/statistics partial GameData fields plus production StageInfo.SaveData/GetParam; no full user profile claim",
                ["sdkInitialization"] = "Synthetic owned-memory policy; actual installed SDK value serialization/readback only; no SDK.Initialize/network"
            };
        }
        public JObject Capture()
        {
            if (disposed && terminal != null)
            { var frozen = (JObject)terminal.DeepClone(); frozen["current"] = false; frozen["cleanup"] = cleanup.DeepClone(); return frozen; }
            var ids = Stage == null ? new JArray() : new JArray(Stage.GetGiveFurnitureDataList().Select(x => x.Id));
            bool ready = Stage != null && rating != null && NextProduct != null;
            int score = ready ? Stage.Score + rating.AddScore : 0;
            bool nextRating = ready && UserInfo.IsScoreValid(NextProduct, score);
            bool nextGold = ready && UserInfo.IsMoneyValid(NextProduct, GoldState.Money);
            return new JObject {
                ["gold"] = GoldState.Money, ["positiveTotal"] = GoldState.TotalAddMoney,
                ["dailyPositive"] = GoldState.DailyAddMoney, ["weeklyPositive"] = GoldState.WeeklyAddMoney,
                ["score"] = score, ["baseScore"] = Stage?.Score ?? 0, ["ownedIds"] = ids, ["ownedCount"] = ids.Count,
                ["purchaseAttempts"] = attempts, ["acceptedPurchases"] = accepted, ["rejectedPurchases"] = rejected,
                ["externalView"] = externalView, ["shopUiPrepared"] = shopUiPrepared, ["uiButtonRequests"] = uiButtonRequests,
                ["lastRejection"] = lastRejection, ["ratingNotifications"] = ratingNotifications,
                ["nextRatingEligible"] = nextRating, ["nextGoldEligible"] = nextGold,
                ["nextEligible"] = nextRating && nextGold && NextProduct.UnlockData.UnlockType == UnlockConditionType.None
                    && !Stage.IsGiveFurniture(NextProduct.Id),
                ["current"] = IsCurrent() && !disposed, ["saveRequests"] = memory?.Writes().Count ?? 0,
                ["product"] = Product == null ? null : ProductCapture(Product), ["nextProduct"] = NextProduct == null ? null : ProductCapture(NextProduct),
                ["initialContext"] = new JObject {
                    ["time"] = "Explicit post-Skip purchase slice; no Skip run",
                    ["staffRecipeEvidence"] = "STAFF11@1 Floor1 Marketer and FOOD01@1 inherited from 05H; not consumed by selected purchase slice",
                    ["ownedStageScope"] = "Furniture empty/equipped empty, base score 0; staff/menu are not reconstructed or claimed saved by this slice",
                    ["tutorialGrant"] = "Gold seed already includes start grant when caller selects 5000; never grant again",
                    ["display"] = externalView
                        ? "Current CSV registration, Floor1 Table1, UnlockCondition None; actual rendering/input evidence belongs to the caller UI boundary"
                        : "Current CSV registration, Floor1 Table1, UnlockCondition None; actual shop screen not exercised" },
                ["cleanup"] = cleanup.DeepClone(), ["memorySnapshot"] = memory == null ? null : JObject.FromObject(memory.Snapshot())
            };
        }
        static JObject ProductCapture(FurnitureData data) => new JObject {
            ["id"] = data.Id, ["currency"] = data.MoneyType.ToString(), ["price"] = data.BuyPrice,
            ["requiredScore"] = data.BuyScore, ["addScore"] = data.AddScore, ["type"] = data.Type.ToString(),
            ["floor"] = data.FloorType.ToString(), ["unlockCondition"] = data.UnlockData.UnlockType.ToString(),
            ["unlockId"] = data.UnlockData.UnlockId, ["equipEffect"] = data.EquipEffectType.ToString(), ["equipEffectValue"] = data.EffectValue };
        public void CloseEntry()
        {
            if (!current) return;
            // Latch first: even a diagnostic snapshot failure must not leave an entry or memory callback open.
            current = false; cleanup["closeEntry"] = true;
            try { terminal = Capture(); }
            finally { memory?.RequestClose(owner, "Core06 owner entry closed"); }
        }
        public void Dispose()
        {
            if (disposed) return;
            var errors = new List<string>();
            try { CloseEntry(); } catch (Exception ex) { current = false; errors.Add("close: " + ex.Message); }
            // Called only after the synchronous invocation/callback returned. Release exact owned subscriptions.
            try
            {
                if (subscribed)
                {
                    Stage.OnGiveFurnitureHandler -= OnFurnitureGranted;
                    if (rating != null) rating.OnChangeScoreHandler -= OnRatingChanged; subscribed = false;
                }
                if (purchase != null && purchaseBound) { purchase.OnBuyEvent -= OnAccepted; purchase.CloseEditorOwnedPurchase(owner); }
                if (rating != null && ratingBound) rating.CloseEditorOwnedFurnitureRating(owner);
                if (stageBound) Stage.CloseEditorOwnedFurniture(owner);
                cleanup["subscriptionsReleased"] = true;
            }
            catch (Exception ex) { errors.Add("subscriptions: " + ex.Message); }
            try
            {
                if (memory != null)
                {
                    bool released = memory.TryDispose(owner, coordinator, out var snapshot);
                    cleanup["memoryDisposed"] = released; cleanup["rowsDiscarded"] = snapshot.RowsDiscarded;
                    cleanup["pendingCallbacks"] = snapshot.PendingCallbacks; cleanup["registeredInstance"] = snapshot.RegisteredInstance;
                    cleanup["memorySnapshot"] = JObject.FromObject(snapshot);
                    if (!released) errors.Add("memory: " + snapshot.Error);
                }
            }
            catch (Exception ex) { errors.Add("memory: " + ex.Message); }
            try { if (purchaseHost != null) UnityEngine.Object.DestroyImmediate(purchaseHost); }
            catch (Exception ex) { errors.Add("purchase host: " + ex.Message); }
            try { if (ratingHost != null) UnityEngine.Object.DestroyImmediate(ratingHost); }
            catch (Exception ex) { errors.Add("rating host: " + ex.Message); }
            try { catalog?.Dispose(); }
            catch (Exception ex) { errors.Add("catalog: " + ex.Message); }
            cleanup["hostsDestroyed"] = purchaseHost == null && ratingHost == null;
            cleanup["externalViewDestructionOwner"] = externalView ? "caller UI boundary" : "not applicable";
            cleanup["externalViewRemainingAtFixtureDisposal"] = externalView && purchase != null;
            cleanup["ownedSpritesRemaining"] = catalog?.OwnedSpriteCount ?? 0;
            GoldState.Close(); disposed = true; cleanup["disposed"] = true;
            cleanup["error"] = errors.Count == 0 ? JValue.CreateNull() : new JValue(string.Join("; ", errors));
            if (errors.Count != 0) throw new InvalidOperationException("Owned purchase cleanup incomplete: " + string.Join("; ", errors));
        }
    }
}
#endif
