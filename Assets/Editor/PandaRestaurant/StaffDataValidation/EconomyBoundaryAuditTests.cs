#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Unity.Profiling;

public sealed class EconomyBoundaryAuditTests
{
    [Test]
    public void Gold_OnlyPositiveDeltasCountAsIncome()
    {
        var state = new UserInfo.EditorOwnedGoldState(100, 500);
        state.AddMoney(-100);
        state.AddMoney(37);
        Assert.AreEqual(37L, state.Money);
        Assert.AreEqual(537L, state.TotalAddMoney);
        Assert.AreEqual(537L, state.DailyAddMoney);
        Assert.AreEqual(537L, state.WeeklyAddMoney);
        Assert.AreEqual(2, state.ChangeCount);
    }

    [TestCase(0L, 0L, -1L)]
    [TestCase(1L, 0L, long.MinValue)]
    [TestCase(long.MaxValue, 0L, 1L)]
    [TestCase(0L, long.MaxValue, 1L)]
    public void Gold_InvalidDeltaLeavesAllFieldsUntouched(long balance, long income, long delta)
    {
        var state = new UserInfo.EditorOwnedGoldState(balance, income);
        int notifications = 0;
        state.Changed += () => notifications++;
        Assert.IsFalse(state.TryAddMoney(delta));
        Assert.AreEqual(balance, state.Money);
        Assert.AreEqual(income, state.TotalAddMoney);
        Assert.AreEqual(income, state.DailyAddMoney);
        Assert.AreEqual(income, state.WeeklyAddMoney);
        Assert.AreEqual(0, state.ChangeCount);
        Assert.AreEqual(0, notifications);
    }

    [Test]
    public void Diamond_OverflowIsRejectedBeforeNotification()
    {
        int balance = int.MaxValue - 1, notifications = 0;
        var wallet = new StaffPurchaseDiamondWallet(() => balance, v => balance = v, () => notifications++);
        Assert.IsTrue(wallet.TryAddReward(1, out _));
        Assert.IsFalse(wallet.TryAddReward(1, out _));
        Assert.AreEqual(int.MaxValue, balance);
        Assert.AreEqual(1, notifications);
        Assert.IsFalse(wallet.TrySpend(int.MinValue, out _));
        Assert.IsTrue(wallet.TrySpend(int.MaxValue, out _));
        Assert.IsFalse(wallet.TrySpend(1, out _));
        Assert.AreEqual(0, balance);
        Assert.AreEqual(2, notifications);
    }

    [TestCase(GachaPaymentKind.DiamondsSingle, 1, 0, 10, 0)]
    [TestCase(GachaPaymentKind.DiamondsEleven, 10, 1, 100, 0)]
    [TestCase(GachaPaymentKind.TicketSingle, 1, 0, 0, 1)]
    [TestCase(GachaPaymentKind.TicketEleven, 10, 1, 0, 10)]
    public void DrawPlan_CostAndBonusPosition(GachaPaymentKind kind, int basic, int bonus, int dia, int tickets)
    {
        var plan = GachaDrawPlan.ForPayment(kind);
        Assert.AreEqual(dia, plan.DiamondCost);
        Assert.AreEqual(tickets, plan.TicketCost);
        Assert.AreEqual(basic, plan.BaseCount);
        Assert.AreEqual(bonus, plan.BonusCount);
        Assert.AreEqual(basic + bonus, plan.ResultCount);
        for (int i = 0; i < plan.ResultCount; i++)
            Assert.AreEqual(i < basic ? GachaDrawRole.Base : GachaDrawRole.Bonus, plan.Roles[i]);
    }

    [Test]
    public void Timers_ReplacedAndResetTimersSurviveExpiryCallbacks()
    {
        var root = new GameObject("Offline timer");
        root.SetActive(false);
        try
        {
            var manager = root.AddComponent<TimeManager>();
            var tick = (System.Collections.IEnumerator)typeof(TimeManager).GetMethod("UpdateTime",
                BindingFlags.Instance | BindingFlags.NonPublic).Invoke(manager, null);
            manager.SetTime("a", 0);
            manager.SetTime("b", 0);
            manager.OnRemoveTimeHandler += key => manager.SetTime(key == "a" ? "b" : "a", 7);
            Assert.IsTrue(tick.MoveNext());
            Assert.AreEqual(7, manager.GetTime("a") + manager.GetTime("b"));
            manager.SetTime("a", 0);
            manager.SetTime("b", 0);
            manager.OnRemoveTimeHandler += _ => { manager.ResetTime(); manager.SetTime("new", 4); };
            Assert.IsTrue(tick.MoveNext());
            Assert.AreEqual(4, manager.GetTime("new"));
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    [Test]
    public void Autosave_SeparatesFramesAndDropsStalePass()
    {
        var root = new GameObject("Offline save");
        root.SetActive(false);
        try
        {
            var manager = root.AddComponent<GameManager>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var pending = typeof(GameManager).GetField("_pendingStageSave", flags);
            bool valid = true;
            pending.SetValue(manager, (Func<bool>)(() => valid));
            var sent = new List<EStage>();
            Action<EStage, Func<bool>> save = (stage, guard) => { Assert.IsTrue(guard()); sent.Add(stage); };
            var tick = (System.Collections.IEnumerator)typeof(GameManager).GetMethod("SaveStagesForAutosave", flags)
                .Invoke(manager, new object[] { save });
            Assert.IsTrue(tick.MoveNext());
            Assert.IsEmpty(sent);
            Assert.IsTrue(tick.MoveNext());
            valid = false;
            pending.SetValue(manager, (Func<bool>)(() => true));
            for (int i = 2; i <= 4; i++) { Assert.IsTrue(tick.MoveNext()); Assert.AreEqual(i, sent.Count); }
            Assert.IsFalse(tick.MoveNext());
            CollectionAssert.AreEqual(new[] { EStage.Stage1, EStage.Stage1, EStage.Stage2, EStage.Stage3 }, sent);
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    [Test]
    public void Staff_ProductionCatalogUsesCombinedNormalGroup()
    {
        var staff = new List<GachaData>();
        try
        {
            foreach (var data in Resources.LoadAll<StaffData>("StaffData")) staff.Add(GachaStaffData.Create(data));
            Assert.AreEqual(staff.Count, staff.Select(x => x.Id).Distinct().Count());
            for (int i = 0; i < 100; i++)
            {
                var rank = StaffGachaRandomSelector.Select(staff, i, 0).Rank;
                Assert.AreEqual(i < 60 ? Rank.Normal2 : i < 80 ? Rank.Rare : i < 95 ? Rank.Unique : Rank.Special,
                    rank == Rank.Normal1 ? Rank.Normal2 : rank);
            }
            Debug.Log("AUDIT staff=" + string.Join(",", Enumerable.Range(0, 5).Select(i => staff.Count(x => (int)x.Rank == i))));
        }
        finally { foreach (var item in staff) UnityEngine.Object.DestroyImmediate(item); }
    }

    [Test]
    public void Items_CatalogAndDrawCost()
    {
        var items = new List<GachaData>();
        var field = typeof(GachaData).GetField("_rank", BindingFlags.NonPublic | BindingFlags.Instance);
        var rng = UnityEngine.Random.state;
        try
        {
            var rows = Resources.Load<TextAsset>("ItemData/GachaItemData/GachaItemList").text.Split('\n');
            var ids = new HashSet<string>();
            for (int i = 1; i < rows.Length - 1; i++)
            {
                var row = rows[i].Split(',');
                string id = row[0].Replace(" ", "");
                if (id.Length == 0) continue;
                Assert.IsTrue(ids.Add(id), id);
                var item = ScriptableObject.CreateInstance<GachaItemData>();
                items.Add(item);
                field.SetValue(item, (Rank)(int.Parse(row[6]) - 1));
            }
            var catalog = items.ToArray();
            Debug.Log("AUDIT ranks=" + string.Join(",", Enumerable.Range(0, 5).Select(i => catalog.Count(x => (int)x.Rank == i))));
            var normal = ScriptableObject.CreateInstance<GachaItemData>();
            items.Add(normal);
            field.SetValue(normal, Rank.Normal1);
            var all = new ItemManager.DrawPool(items);
            float[] cuts = { 0f, .375f, .75f, .875f, .875f + .0938f };
            for (int i = 0; i < cuts.Length; i++)
            {
                Assert.AreEqual((Rank)i, all.Select(() => cuts[i], _ => 0).Rank);
                if (i == 0) continue;
                float previous = BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(cuts[i]) - 1);
                Assert.AreEqual((Rank)(i - 1), all.Select(() => previous, _ => 0).Rank);
            }
            Assert.AreEqual(Rank.Special, all.Select(() => 1f, _ => 0).Rank);
            var live = new ItemManager.DrawPool(catalog);
            int rolls = 0, picks = 0;
            Assert.AreSame(catalog[0], live.Select(() => { rolls++; return 0; }, _ => { picks++; return 0; }));
            Assert.AreEqual(5, rolls);
            Assert.AreEqual(2, picks);
            var seed = new System.Random(903);
            Func<float> next = () => (float)seed.NextDouble();
            Func<int, int> index = seed.Next;
            int[] counts = new int[5];
            const int draws = 1000000;
            for (int i = 0; i < draws; i++) counts[(int)live.Select(next, index).Rank]++;
            Debug.Log("AUDIT million=" + string.Join(",", counts));
            double[] expected = { 0, .59740447998, .20037078857, .15082099706, .05140373438 };
            for (int i = 0; i < counts.Length; i++)
            {
                double p = expected[i];
                Assert.LessOrEqual(Math.Abs(counts[i] - draws * p), 6 * Math.Sqrt(draws * p * (1 - p)));
            }
            foreach (int size in new[] { 1, 11, 100 })
            {
                var random = new System.Random(903);
                Func<float> roll = () => .375f + .625f * (float)random.NextDouble();
                Func<int, int> pick = random.Next;
                ItemManager.SelectGachaData(catalog.ToList(), roll, pick);
                var watch = new System.Diagnostics.Stopwatch();
                int checksum = 0;
                using var allocations = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC.Alloc", 65535,
                    ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
                watch.Start();
                int batches = size == 100 ? 16 : 100;
                for (int batch = 0; batch < batches; batch++)
                {
                    var pool = new ItemManager.DrawPool(catalog);
                    for (int i = 0; i < size; i++)
                    {
                        var selected = pool.Select(roll, pick);
                        checksum = unchecked(checksum * 31 + Array.IndexOf(catalog, selected));
                    }
                }
                watch.Stop();
                allocations.Stop();
                long value = allocations.ToArray().Sum(x => x.Value);
                Debug.Log($"AUDIT n={size} us={watch.Elapsed.TotalMilliseconds * 1000 / batches:F3} unit={allocations.UnitType} value={value / batches} samples={allocations.Count} hash={checksum}");
            }
        }
        finally
        {
            foreach (var item in items) UnityEngine.Object.DestroyImmediate(item);
            Assert.AreEqual(rng, UnityEngine.Random.state);
        }
    }
}
#endif
