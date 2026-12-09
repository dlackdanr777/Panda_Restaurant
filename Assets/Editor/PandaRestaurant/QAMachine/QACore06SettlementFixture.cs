#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable]
    public sealed class QACore06SettlementSnapshot
    {
        public long GoldBefore, Gold, TotalAddMoney, DailyAddMoney, WeeklyAddMoney;
        public long? GoldAfterDrop, GoldAtRequest, GoldAfterCollection, GoldAfterDuplicate;
        public int? MenuPrice, CalculatedOrderGold, PlannedGold, TipUncollected;
        public long AreaGold;
        public int AreaCoinCount, CollectionCompletionDeliveries, GoldCommitCalls, DuplicateDeliveries,
            RejectedAfterClose, PendingCollectionCallbacks, OwnedObjectsRemaining, CollectionsRemaining;
        public string CleanupStatus, FoodId = "FOOD01", ProductionScope = "Single-order scalar calculation -> StartCoinAnime -> DropCoin -> GiveCoin completion; no customer/cooking/serving Play flow";
        public int RecipeLevel = 1;
        public float CustomerPriceMultiplier = 1f, RestaurantPriceMultiplier = 1f, FeverMultiplier = 1f,
            BaseTipMultiplier = 0.5f, SatisfactionTipMultiplier = 1f, TipPayoutBonusPercent = 0f;
        public Dictionary<string, string> SourceHashes;
    }

    // Owns only detached objects and callback dependencies. The purchase/profile owner owns GoldState.
    public sealed class QACore06SettlementFixture : IDisposable, DropCoinArea.IEditorSettlementOwner
    {
        readonly object token = new object(), account = new object();
        readonly UserInfo.EditorOwnedGoldState gold;
        readonly Dictionary<PointerDownSpriteRenderer, object> collections = new Dictionary<PointerDownSpriteRenderer, object>();
        readonly List<PointerDownSpriteRenderer> coins = new List<PointerDownSpriteRenderer>();
        readonly List<Action> completions = new List<Action>();
        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        readonly Dictionary<string, string> hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly long initialGold;
        Scene scene;
        GameObject host;
        TableManager manager;
        TableData table;
        DropCoinArea area;
        FoodData food;
        bool closed, disposed, disposeRequested, dropped, requested, firstDelivered, duplicateDelivered;
        bool areaBound, managerBound;
        int depth, deliveries, commits, duplicates, rejected, pending;
        int? menu, order, planned, tip;
        long? afterDrop, atRequest, afterCollection, afterDuplicate;
        string cleanup = "ACTIVE";

        public QACore06SettlementFixture(UserInfo.EditorOwnedGoldState gold)
        {
            this.gold = gold ?? throw new ArgumentNullException(nameof(gold));
            if (!gold.IsCurrent) throw new InvalidOperationException("A current owned Gold state is required.");
            initialGold = gold.Money;
            try
            {
                CaptureSourceHashes();
                // Exactly one selected source row. No source asset, runtime catalog or singleton is modified.
                var rows = File.ReadAllLines(ProjectFile("Assets/Resources/FoodData/FoodDataList.csv"))
                    .Skip(1).Select(line => line.TrimEnd('\r').Split(','))
                    .Where(row => row.Length > 0 && row[0].Trim() == "FOOD01").ToArray();
                if (rows.Length != 1 || rows[0].Length < 13) throw new InvalidOperationException("Unique complete FOOD01 source row required.");
                var row = rows[0];
                int sellPrice = int.Parse(row[11], NumberStyles.Integer, CultureInfo.InvariantCulture);
                float cookSeconds = float.Parse(row[12], NumberStyles.Float, CultureInfo.InvariantCulture);
                // Matches the existing owned-memory FoodData constructor boundary; sprites are unused by scalar calculation.
                food = new FoodData(null, null, row[1], "FOOD01", row[3], Utility.GetFoodType(row[2].Replace(" ", "")),
                    MoneyType.Gold, 0, 0, false, "", sellPrice, cookSeconds, null);
                food.hideFlags = HideFlags.HideAndDontSave; owned.Add(food);
                scene = EditorSceneManager.NewPreviewScene();
                host = new GameObject("QA 06C owned settlement"); host.SetActive(false);
                host.hideFlags = HideFlags.HideAndDontSave;
                SceneManager.MoveGameObjectToScene(host, scene); owned.Add(host);
                // Inactive hierarchy is established before any production component is created.
                manager = host.AddComponent<TableManager>();
                manager.BindEditorSettlementOwner(token, () => IsCurrent, 1f); managerBound = true;
                table = Child("owned table").AddComponent<TableData>();
                table.FloorType = ERestaurantFloorType.Floor1; table.SitIndex = 0;
                var chair = Child("owned chair").transform;
                area = Child("owned coin area").AddComponent<DropCoinArea>();
                Set(area, "_dropArea", Child("owned drop target").transform);
                Set(area, "_coinEndTr", Child("owned collect target").transform);
                Set(area, "_maxCoinCount", 1); Set(area, "_areaRangeX", 1f);
                Set(area, "_coinEndTime", 0.2f); Set(area, "_coinAnimeInterval", 0.02f);
                area.BindEditorSettlementOwner(this); areaBound = true;
                Set(table, "_chairTrs", new[] { chair }); Set(table, "_dropCoinAreas", new[] { area });
                area.Init(new CoinAreaData(), ERestaurantFloorType.Floor1);
            }
            catch
            {
                try { Dispose(); } catch { cleanup = "CONSTRUCTION_CLEANUP_FAILED"; }
                throw;
            }
        }

        public UserInfo.EditorOwnedGoldState GoldState => gold;
        public object Token => token;
        public bool IsCurrent => !closed && !disposed && gold.IsCurrent;
        public IDictionary<PointerDownSpriteRenderer, object> Collections => collections;

        public QACore06SettlementSnapshot CalculateAndDrop()
        {
            Enter();
            try
            {
                if (dropped) throw new InvalidOperationException("This fixture owns one order only.");
                dropped = true;
                var result = manager.EditorDropOwnedOrder(token, table, food, 1, 1f, 1f, 0.5f, 1f, 0f);
                menu = result.MenuPrice; order = result.OrderPrice; planned = checked((int)area.CurrentMoney);
                tip = result.TipPayout; afterDrop = gold.Money;
                return Capture();
            }
            finally { Exit(); }
        }
        public QACore06SettlementSnapshot RequestCollection()
        {
            Enter();
            try
            {
                if (!dropped || requested || coins.Count != 1) throw new InvalidOperationException("One newly dropped coin is required.");
                requested = true;
                coins[0].OnPointerDown(null); // The event installed by production DropCoin invokes production GiveCoin.
                atRequest = gold.Money;
                if (completions.Count != 1) throw new InvalidOperationException("One production completion callback required.");
                return Capture();
            }
            finally { Exit(); }
        }
        public QACore06SettlementSnapshot DeliverCollectionCompletion(bool duplicate = false)
        {
            // Deliberately permits the retained actual callback after CloseEntry. Its production account guard must reject it.
            if (disposed || !requested || completions.Count != 1) throw new InvalidOperationException("A retained production completion is required.");
            if (duplicate ? (!firstDelivered || duplicateDelivered) : firstDelivered)
                throw new InvalidOperationException("Deliver first completion once, then the same callback once.");
            depth++;
            try
            {
                deliveries++;
                if (duplicate) { duplicates++; duplicateDelivered = true; } else { firstDelivered = true; pending = 0; }
                completions[0](); // Same captured delegate on first, duplicate, and owner-ended observations.
                if (duplicate) afterDuplicate = gold.Money; else afterCollection = gold.Money;
                return Capture();
            }
            finally { Exit(); }
        }
        public void CloseEntry()
        {
            closed = true; pending = 0;
            if (!disposed) cleanup = "ENTRY_CLOSED";
            // The callback witness remains solely for explicit stale-delivery observation until Dispose.
        }
        public QACore06SettlementSnapshot Capture()
        {
            return new QACore06SettlementSnapshot
            {
                GoldBefore = initialGold, Gold = gold.Money, TotalAddMoney = gold.TotalAddMoney,
                DailyAddMoney = gold.DailyAddMoney, WeeklyAddMoney = gold.WeeklyAddMoney,
                GoldAfterDrop = afterDrop, GoldAtRequest = atRequest, GoldAfterCollection = afterCollection,
                GoldAfterDuplicate = afterDuplicate, MenuPrice = menu, CalculatedOrderGold = order, PlannedGold = planned,
                TipUncollected = tip, AreaGold = area == null ? 0 : area.CurrentMoney, AreaCoinCount = area == null ? 0 : area.Count,
                CollectionCompletionDeliveries = deliveries, GoldCommitCalls = commits, DuplicateDeliveries = duplicates,
                RejectedAfterClose = rejected, PendingCollectionCallbacks = pending, CollectionsRemaining = collections.Count,
                OwnedObjectsRemaining = owned.Count(value => value != null), CleanupStatus = cleanup,
                SourceHashes = new Dictionary<string, string>(hashes, StringComparer.Ordinal)
            };
        }
        public void Dispose()
        {
            if (disposed) return;
            CloseEntry(); disposeRequested = true;
            if (depth == 0) Release();
        }
        void Release()
        {
            // Closing entry precedes release; all production callbacks have returned before instance dependencies are detached.
            var errors = new List<Exception>();
            try { if (areaBound && area != null) area.ReleaseEditorSettlementOwner(token); } catch (Exception e) { errors.Add(e); }
            try { if (managerBound && manager != null) manager.ReleaseEditorSettlementOwner(token); } catch (Exception e) { errors.Add(e); }
            foreach (var coin in coins) if (coin != null) { coin.RemoveAllEvent(); coin.gameObject.SetActive(false); }
            coins.Clear(); collections.Clear(); completions.Clear(); pending = 0;
            for (int i = owned.Count - 1; i >= 0; --i)
                try { if (owned[i] != null) UnityEngine.Object.DestroyImmediate(owned[i]); } catch (Exception e) { errors.Add(e); }
            try { if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene); } catch (Exception e) { errors.Add(e); }
            disposed = true; cleanup = errors.Count == 0 && owned.All(value => value == null) ? "CLOSED" : "CLEANUP_FAILED";
            if (errors.Count != 0) throw new AggregateException("Owned settlement cleanup failed.", errors);
        }
        void Enter() { Guard(); depth++; }
        void Exit() { depth--; if (depth == 0 && disposeRequested && !disposed) Release(); }
        void Guard() { if (!IsCurrent) throw new InvalidOperationException("Owned settlement entry is closed; no production fallback."); }
        GameObject Child(string name)
        {
            var value = new GameObject(name); value.SetActive(false); value.hideFlags = HideFlags.HideAndDontSave;
            SceneManager.MoveGameObjectToScene(value, scene); value.transform.SetParent(host.transform, false);
            owned.Add(value); return value;
        }
        static void Set(object target, string name, object value)
        {
            var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null) throw new MissingFieldException(target.GetType().FullName, name);
            field.SetValue(target, value);
        }
        public PointerDownSpriteRenderer SpawnCoin(Vector3 position, Quaternion rotation)
        {
            Guard(); var value = Child("owned coin"); value.transform.SetPositionAndRotation(position, rotation);
            var coin = value.AddComponent<PointerDownSpriteRenderer>(); coins.Add(coin);
            value.SetActive(true); // activeSelf only: host stays inactive throughout; production image-return guard remains real.
            return coin;
        }
        void RequireCoin(PointerDownSpriteRenderer coin)
        {
            if (coin == null || !coins.Contains(coin) || host == null || !coin.transform.IsChildOf(host.transform))
                throw new InvalidOperationException("Only this fixture's coin can reach its dependency boundary.");
        }
        public void DespawnCoin(PointerDownSpriteRenderer coin)
        { RequireCoin(coin); coin.RemoveAllEvent(); coin.gameObject.SetActive(false); }
        public void StopAnimation(PointerDownSpriteRenderer coin) { RequireCoin(coin); }
        public void MoveX(PointerDownSpriteRenderer coin, float target, float seconds)
        { Guard(); RequireCoin(coin); var p = coin.transform.position; p.x = target; coin.transform.position = p; }
        public void MoveY(PointerDownSpriteRenderer coin, float target, float seconds, Action completed)
        { Guard(); RequireCoin(coin); var p = coin.transform.position; p.y = target; coin.transform.position = p; completed(); }
        public void Idle(PointerDownSpriteRenderer coin, Vector3 target) { Guard(); RequireCoin(coin); coin.transform.position = target; }
        public void Collect(PointerDownSpriteRenderer coin, Vector3 target, float seconds, Action completed)
        {
            Guard(); RequireCoin(coin);
            if (completed == null || completions.Count != 0) throw new InvalidOperationException("Exactly one deferred collection is supported.");
            completions.Add(completed); pending++;
        }
        public void Sound(ERestaurantFloorType floor, bool collecting) { Guard(); }
        public object CaptureAccount() { Guard(); return account; }
        public bool IsAccountCurrent(object captured)
        {
            bool current = IsCurrent && ReferenceEquals(captured, account);
            if (!current) rejected++;
            return current;
        }
        public void AddMoney(long amount) { Guard(); commits++; gold.AddMoney(amount); }
        static string ProjectFile(string relative) => Path.GetFullPath(Path.Combine(Application.dataPath, "..", relative));
        void CaptureSourceHashes()
        {
            foreach (string path in new[] { "Assets/Scripts/Restaurant/DropCoinArea.cs", "Assets/Scripts/Table/TableManager.cs",
                "Assets/Scripts/Table/TableData.cs", "Assets/Scripts/Food/FoodData.cs", "Assets/Scripts/UserData/UserInfo.cs",
                "Assets/Scripts/Staff/StaffPaymentTipCalculator.cs", "Assets/Scripts/Restaurant/PointerDown.cs",
                "Assets/Scripts/Save/LoadUserData.cs", "Assets/Resources/FoodData/FoodDataList.csv",
                "Assets/Editor/PandaRestaurant/QAMachine/QACore06SettlementFixture.cs" })
                using (var sha = SHA256.Create()) hashes[path] = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(ProjectFile(path)))).Replace("-", "").ToLowerInvariant();
        }
    }
}
#endif
