#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PandaRestaurant.Editor.QAMachine
{
    /// <summary>
    /// QA-EXP-03A: fixed, independent memory sessions using the production exchange service.
    /// Only the store response boundary is wrapped; transaction planning, committing and
    /// serialization remain in GachaEconomyService / GachaEconomyMemoryStore.
    /// </summary>
    public static class QACoreTransactionScenarios
    {
        private const string SequentialKey = "core03a:exchange:sequential";
        private const string PendingKey = "core03a:exchange:pending-duplicate";
        private const string StaleKey = "core03a:exchange:stale-callback";

        public static void Configure(IList<QAScenarioDefinition> definitions)
        {
            Bind(definitions, "g09.12", SequentialKey,
                "고정 메모리 상품 A→B 순차 교환: 서로 다른 생산 거래 ID, 각 완료 알림 1회, 단계별 토큰·지급·품절·영수증·저장 복원 대응. 실제 빠른 UI 클릭/시간 성능은 미검증.");
            Bind(definitions, "g09.13", PendingKey,
                "Sending/Indeterminate 중 같은 상품 재요청 거절 및 저장 완료 후 원본 callback 재전달 무효화. 실제 생산 교환·메모리 저장 사용. UI 중복 입력/실서버 멱등성은 미검증.");
            Bind(definitions, "g13.10", StaleKey,
                "A 완료→B 저장 대기 중 A의 완료/거절 callback 재전달: B의 상태·현재 거래·잔액·지급·알림 보존 후 B 정상 완료. 네트워크 순서·시간 초과·실계정은 미검증.");
        }

        private static void Bind(IList<QAScenarioDefinition> definitions, string id, string key, string scope)
        {
            var definition = definitions.SingleOrDefault(x => x.Id == id);
            // Never override a connection that was supplied elsewhere or added by the user.
            if (definition == null || definition.IsSupported) return;
            definition.AdapterKey = key;
            definition.Environment = QAEnvironment.Isolated;
            definition.SupportedModes = QAMode.Normal;
            definition.MaxIterations = 1;
            definition.IterationUnit = "고정 입력 메모리 거래 사례 1개 (시드 미사용, 최대 1회)";
            definition.Description = scope;
            definition.SupportReason = "연결 — " + scope + " QA-EXP-03A 고정 사례이며 시드 변경은 입력 다양성을 늘리지 않습니다.";
        }

        public static bool Supports(string key)
            => key == SequentialKey || key == PendingKey || key == StaleKey;

        public static IEnumerator Execute(string key, QAIterationContext context)
        {
            if (!Supports(key) || context.Mode != QAMode.Normal)
            {
                context.Mark(QAStatus.BLOCKED, "03A 고정 교환 사례는 등록된 정상 모드만 지원합니다.", "환경 문제");
                yield break;
            }
            context.Components = "GachaEconomyService.TryExchange/Send + GachaEconomyMemoryStore.Save/Serialize/Restore";
            context.Record("03A 고정 입력 및 범위", "tokens=200, diamonds=300, A=40, B=60, quantity=1, displayVersion=1; QA seed unused",
                "개별 메모리 세션·실제 생산 거래; UI/실계정/네트워크 없음", key);
            using (var fixture = new Fixture(context))
            {
                if (key == SequentialKey) Sequential(fixture);
                else if (key == PendingKey) PendingDuplicate(fixture);
                else StaleCallback(fixture);
            }
        }

        private static void Sequential(Fixture f)
        {
            var c = f.Context;
            if (!f.Purchase(Fixture.ProductA, true, "03A-sequential-distinct-transactions/A")) return;
            var a = f.Service.LastTransaction;
            f.CheckCompleted(a, Fixture.ProductA, Fixture.ItemA, 200, 160);
            f.CheckState("A 완료", 160, 1, 0, 1, 1, 1, a);

            if (!f.Purchase(Fixture.ProductB, true, "03A-sequential-distinct-transactions/B")) return;
            var b = f.Service.LastTransaction;
            c.Check(!ReferenceEquals(a, b) && a.Id != b.Id, "서로 다른 교환은 서로 다른 생산 거래", "서로 다른 객체/ID", a.Id + " / " + b.Id);
            f.CheckCompleted(b, Fixture.ProductB, Fixture.ItemB, 160, 100);
            c.Check(a.After.HasSameState(b.Before), "두 번째 거래 시작 상태는 첫 번째 완료 상태", "A.After = B.Before", a.After.HasSameState(b.Before).ToString());
            f.CheckState("A와 B 완료", 100, 1, 1, 2, 2, 2, b);
            f.CheckPublishedOnce(a, b);
        }

        private static void PendingDuplicate(Fixture f)
        {
            var c = f.Context;
            f.Store.Inner.DeferNextSave = true;
            if (!f.Purchase(Fixture.ProductA, true, "03A-pending-sending-reject/원본")) return;
            var a = f.Service.LastTransaction;
            f.CheckPending(a, GachaTransactionStatus.Sending);
            f.CheckState("Sending", 200, 0, 0, 1, 0, 0, null);
            f.Purchase(Fixture.ProductA, false, "03A-pending-sending-reject/중복");
            f.CheckPending(a, GachaTransactionStatus.Sending);
            f.CheckState("Sending 중 중복 거절", 200, 0, 0, 1, 0, 0, null);

            f.CompletePending(GachaStoreResult.Indeterminate);
            f.CheckPending(a, GachaTransactionStatus.Indeterminate);
            f.Purchase(Fixture.ProductA, false, "existing:ItemSingleStock-Indeterminate-request-reject/중복");
            f.CheckPending(a, GachaTransactionStatus.Indeterminate);
            f.CheckState("Indeterminate 중 중복 거절", 200, 0, 0, 1, 0, 0, null);

            f.CompletePending(GachaStoreResult.Confirmed);
            f.CheckCompleted(a, Fixture.ProductA, Fixture.ItemA, 200, 160);
            f.CheckState("원본 저장 완료", 160, 1, 0, 1, 1, 1, a);
            int changes = f.ChangedCount;
            f.Redeliver(a, GachaStoreResult.Confirmed, "03A-terminal-callback-redelivery");
            c.Check(f.ChangedCount == changes, "중복 terminal callback은 Changed를 다시 발행하지 않음", changes.ToString(), f.ChangedCount.ToString());
            f.CheckCompleted(a, Fixture.ProductA, Fixture.ItemA, 200, 160);
            f.CheckState("동일 원본 callback 재전달 후", 160, 1, 0, 1, 1, 1, a);
            f.CheckPublishedOnce(a);
        }

        private static void StaleCallback(Fixture f)
        {
            var c = f.Context;
            if (!f.Purchase(Fixture.ProductA, true, "03A-old-terminal-response-during-new-pending/A")) return;
            var a = f.Service.LastTransaction;
            f.CheckCompleted(a, Fixture.ProductA, Fixture.ItemA, 200, 160);
            f.Store.Inner.DeferNextSave = true;
            if (!f.Purchase(Fixture.ProductB, true, "03A-old-terminal-response-during-new-pending/B")) return;
            var b = f.Service.LastTransaction;
            c.Check(a.Id != b.Id, "A와 B는 서로 다른 생산 거래 ID", "different", a.Id + " / " + b.Id);
            f.CheckPending(b, GachaTransactionStatus.Sending);
            f.CheckState("B 대기 중", 160, 1, 0, 2, 1, 1, a);
            int changes = f.ChangedCount;
            foreach (var response in new[] { GachaStoreResult.Confirmed, GachaStoreResult.RejectedBeforeCommit })
            {
                f.Redeliver(a, response, "03A-old-terminal-response-during-new-pending");
                c.Check(ReferenceEquals(f.Service.LastTransaction, b), "A 구 응답이 현재 거래 B를 바꾸지 않음", b.Id, f.Service.LastTransaction?.Id);
                c.Check(f.ChangedCount == changes, "A 구 응답은 새 상태 알림을 만들지 않음", changes.ToString(), f.ChangedCount.ToString());
                f.CheckCompleted(a, Fixture.ProductA, Fixture.ItemA, 200, 160);
                f.CheckPending(b, GachaTransactionStatus.Sending);
                f.CheckState("A의 " + response + " 구 응답 후", 160, 1, 0, 2, 1, 1, a);
            }
            f.CompletePending(GachaStoreResult.Confirmed);
            f.CheckCompleted(b, Fixture.ProductB, Fixture.ItemB, 160, 100);
            f.CheckState("B 원본 저장 완료", 100, 1, 1, 2, 2, 2, b);
            f.CheckPublishedOnce(a, b);
        }

        /// <summary>Retains only real response delegates. Redelivery never saves or commits again.</summary>
        private sealed class ResponseBoundaryStore : IGachaEconomyStore
        {
            public readonly GachaEconomyMemoryStore Inner;
            private readonly Dictionary<GachaEconomyTransaction, Action<GachaStoreResult, string>> callbacks
                = new Dictionary<GachaEconomyTransaction, Action<GachaStoreResult, string>>();
            public ResponseBoundaryStore(GachaEconomySnapshot initial) { Inner = new GachaEconomyMemoryStore(initial); }
            public GachaEconomySnapshot Capture() => Inner.Capture();
            public bool CanStart(out string error) => Inner.CanStart(out error);
            public void Save(GachaEconomyTransaction transaction, Action<GachaStoreResult, string> completed)
            {
                callbacks[transaction] = completed;
                Inner.Save(transaction, completed);
            }
            public void Redeliver(GachaEconomyTransaction transaction, GachaStoreResult response)
            {
                if (!callbacks.TryGetValue(transaction, out var callback))
                    throw new InvalidOperationException("QA response boundary has no original callback for the transaction.");
                callback(response, response == GachaStoreResult.Confirmed ? null : "03A delayed terminal response");
            }
            public void ReleaseCallbacks() => callbacks.Clear();
        }

        private sealed class Fixture : IDisposable
        {
            public const string ItemA = "QA03A-ITEM-A", ItemB = "QA03A-ITEM-B";
            public const string ProductA = "item:" + ItemA, ProductB = "item:" + ItemB;
            public readonly QAIterationContext Context;
            public ResponseBoundaryStore Store { get; private set; }
            public GachaEconomyService Service { get; private set; }
            public int ChangedCount { get; private set; }
            private readonly List<Object> owned = new List<Object>();
            private readonly List<GachaEconomyTransaction> completions = new List<GachaEconomyTransaction>();
            private readonly List<GachaEconomyTransaction> commits = new List<GachaEconomyTransaction>();
            private readonly UnityEngine.Random.State initialRandom;
            private bool disposed;

            public Fixture(QAIterationContext context)
            {
                Context = context;
                initialRandom = UnityEngine.Random.state;
                try
                {
                    var settings = ScriptableObject.CreateInstance<GachaEconomySettings>(); owned.Add(settings);
                    var catalog = new GachaData[] { Item(ItemA), Item(ItemB) };
                    var offers = new GachaExchangeCatalogSaveData(mixed: new GachaExchangeDisplaySaveData(1,
                        new[] { new GachaExchangeSlotSaveData(ProductA, 40, 1), new GachaExchangeSlotSaveData(ProductB, 60, 1) }));
                    var account = new StaffAccountSaveData(StaffAccountSaveConverter.CurrentVersion,
                        Array.Empty<StaffAccountStaffRecord>(), 200,
                        new GachaEconomySaveData(2, 3, 7, 11, exchange: offers));
                    Store = new ResponseBoundaryStore(new GachaEconomySnapshot("offline:qa03a", account, 300, totalDrawCount: 13));
                    Service = new GachaEconomyService(Store, catalog, settings,
                        (machine, candidates, guaranteed) => { throw new InvalidOperationException("03A exchange fixture must not draw."); },
                        displayRandom: new System.Random(1717));
                    Service.Committed += OnCommitted;
                    Service.Changed += OnChanged;
                    CheckState("초기 고정 상태", 200, 0, 0, 0, 0, 0, null);
                }
                catch { Dispose(); throw; }
            }

            private GachaItemData Item(string id)
            {
                var item = ScriptableObject.CreateInstance<GachaItemData>(); owned.Add(item);
                SetField(typeof(BasicData), item, "_id", id);
                SetField(typeof(BasicData), item, "_name", id);
                SetField(typeof(GachaData), item, "_rank", Rank.Normal2);
                SetField(typeof(GachaItemData), item, "_upgradeType", UpgradeType.UPGRADE01);
                return item;
            }
            private static void SetField(Type declaringType, object target, string name, object value)
            {
                var field = declaringType.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
                if (field == null) throw new InvalidOperationException("QA fixture field missing: " + declaringType.Name + "." + name);
                field.SetValue(target, value);
            }
            private void OnChanged() { ChangedCount++; }
            private void OnCommitted(GachaEconomyTransaction transaction) { commits.Add(transaction); }
            private void OnCompleted(GachaEconomyTransaction transaction)
            {
                completions.Add(transaction);
                Context.AcquisitionCount += transaction.Results.Count;
                Context.Record("실제 완료 callback", transaction.Id, "해당 생산 거래 1회", transaction.Status + "; results=" + transaction.Results.Count);
            }
            public bool Purchase(string productId, bool expected, string condition)
            {
                Context.PurchaseRequests++;
                bool accepted = Service.TryExchange(productId, 1, 1, OnCompleted, out string error);
                Context.Record(condition, "TryExchange(" + productId + ", quantity=1, expectedDisplayVersion=1)",
                    "accepted=" + expected, "accepted=" + accepted + "; error=" + (error ?? "none"));
                Context.Check(accepted == expected, condition + " 요청 수락 판정", expected.ToString(), accepted.ToString());
                if (expected) Context.Check(Service.LastTransaction != null, "생산 거래 객체 생성", "non-null", Service.LastTransaction?.Id ?? "null");
                return accepted == expected && (!expected || Service.LastTransaction != null);
            }
            public void CompletePending(GachaStoreResult result)
            {
                Context.Record("메모리 저장 응답", "inner.CompletePending(" + result + ")", "Confirmed는 직렬화/설치 후 callback", "생산 메모리 저장소에 전달");
                Store.Inner.CompletePending(result);
            }
            public void Redeliver(GachaEconomyTransaction transaction, GachaStoreResult response, string condition)
            {
                Context.Record(condition, transaction.Id + "; response=" + response, "원본 callback만 전달; 추가 Save/commit 없음", "captured Action 호출");
                Store.Redeliver(transaction, response);
            }
            public void CheckPending(GachaEconomyTransaction transaction, GachaTransactionStatus expected)
            {
                Context.Check(transaction.Status == expected && Service.IsBusy, "현재 거래 대기 상태", expected + "; busy=True", transaction.Status + "; busy=" + Service.IsBusy);
                Context.Check(ReferenceEquals(Service.LastTransaction, transaction), "현재 거래 객체 보존", transaction.Id, Service.LastTransaction?.Id);
            }
            public void CheckCompleted(GachaEconomyTransaction transaction, string product, string item, long before, long after)
            {
                Context.Check(transaction.Status == GachaTransactionStatus.Completed && transaction.Error == null,
                    "완료된 거래 상태/오류", "Completed; error=null", transaction.Status + "; error=" + transaction.Error);
                Context.Check(transaction.Operation == GachaEconomyOperation.Purchase && !transaction.IsDraw && transaction.ProductId == product,
                    "실제 생산 교환 대상", "Purchase; " + product, transaction.Operation + "; " + transaction.ProductId);
                Context.Check(transaction.Before.Account.PandaTokens == before && transaction.After.Account.PandaTokens == after,
                    "고정 상품 비용 차감", before + "→" + after, transaction.Before.Account.PandaTokens + "→" + transaction.After.Account.PandaTokens);
                Context.Check(transaction.Results.Count == 1 && transaction.Results[0].Id == item && transaction.Results[0].Kind == GachaAcquisitionKind.Item
                    && transaction.Results[0].PandaTokenReward == 0 && transaction.Results[0].IsNew,
                    "교환 대상 1개 지급 및 신규 결과", item + "; count=1; new=True; tokenReward=0", string.Join(",", transaction.Results.Select(x => x.Id + ":" + x.Kind + ":new=" + x.IsNew + ":reward=" + x.PandaTokenReward)));
                CheckReceipt(transaction.After, transaction);
            }
            public void CheckState(string label, long tokens, int a, int b, int saves, int committed, int published, GachaEconomyTransaction receipt)
            {
                var snapshot = Service.Snapshot;
                var economy = snapshot.Account.GachaEconomy;
                Context.Check(snapshot.Account.PandaTokens == tokens && Count(snapshot.ItemCounts, ItemA) == a && Count(snapshot.ItemCounts, ItemB) == b
                    && snapshot.ItemCounts.Count == a + b, label + " 지갑/보유", "tokens=" + tokens + "; A=" + a + "; B=" + b,
                    "tokens=" + snapshot.Account.PandaTokens + "; A=" + Count(snapshot.ItemCounts, ItemA) + "; B=" + Count(snapshot.ItemCounts, ItemB) + "; inventoryKeys=" + snapshot.ItemCounts.Count);
                Context.Check(snapshot.Diamonds == 300 && snapshot.TotalDrawCount == 13 && snapshot.Account.Staff.Count == 0 && snapshot.RecipeLevels.Count == 0
                    && economy.ItemTickets == 2 && economy.StaffTickets == 3 && economy.ItemCounter == 7 && economy.StaffCounter == 11,
                    label + " 비교환 재화/카운터 보존", "diamonds=300; draws=13; staff/recipes=0; tickets=2/3; counters=7/11",
                    snapshot.Diamonds + ";" + snapshot.TotalDrawCount + ";" + snapshot.Account.Staff.Count + ";" + snapshot.RecipeLevels.Count + ";" + economy.ItemTickets + "/" + economy.StaffTickets + ";" + economy.ItemCounter + "/" + economy.StaffCounter);
                Context.Check(snapshot.ItemLevels.Count == a + b && Count(snapshot.ItemLevels, ItemA) == a && Count(snapshot.ItemLevels, ItemB) == b
                    && economy.Acquired.Count == a + b && (a == 0 || economy.Acquired.Contains("Item:" + ItemA)) && (b == 0 || economy.Acquired.Contains("Item:" + ItemB)),
                    label + " 해금 레벨/획득 이력", "각 획득 아이템 level=1, history 1개", "levelKeys=" + snapshot.ItemLevels.Count + "; history=" + string.Join(",", economy.Acquired));
                var display = economy.Exchange.Mixed;
                Context.Check(display.Version == 1 && display.Slots.Count == 2 && SlotMatches(display, ProductA, 40, a) && SlotMatches(display, ProductB, 60, b),
                    label + " 저장 진열/구매 횟수", "version=1; A(40,1," + a + "); B(60,1," + b + ")", "version=" + display.Version + "; " + string.Join(",", display.Slots.Select(x => x.ProductId + ":" + x.Price + ":" + x.Quantity + ":" + x.PurchaseCount)));
                Context.Check(Store.Inner.SaveAttempts == saves && Store.Inner.CommitCount == committed, label + " 저장 시도/실제 commit",
                    saves + "/" + committed, Store.Inner.SaveAttempts + "/" + Store.Inner.CommitCount);
                Context.Check(commits.Count == published && completions.Count == published && Context.AcquisitionCount == published,
                    label + " Committed/완료 callback/획득 결과 개수", published + "/" + published + "/" + published, commits.Count + "/" + completions.Count + "/" + Context.AcquisitionCount);
                if (receipt == null)
                    Context.Check(economy.LastTransactionId.Length == 0 && economy.LastTransactionJson.Length == 0, label + " 미완료 거래 receipt 미반영", "empty", economy.LastTransactionId);
                else CheckReceipt(snapshot, receipt);
                var restored = GachaEconomyMemoryStore.Restore(Store.Inner.SavedJson);
                Context.Check(restored.HasSameState(snapshot), label + " 저장 JSON 복원과 현재 상태 대응", "same state", restored.HasSameState(snapshot).ToString());
            }
            private void CheckReceipt(GachaEconomySnapshot snapshot, GachaEconomyTransaction transaction)
            {
                var economy = snapshot.Account.GachaEconomy;
                JObject receipt;
                try { receipt = JObject.Parse(economy.LastTransactionJson); }
                catch (Exception ex) { Context.Check(false, "생산 receipt JSON 해석", "valid JSON object", ex.GetType().Name + ": " + ex.Message); return; }
                Context.Check(economy.LastTransactionId == transaction.Id && (string)receipt["Id"] == transaction.Id
                    && (string)receipt["ProductId"] == transaction.ProductId && (string)receipt["State"] == "Committed"
                    && receipt["IsDraw"]?.Type == JTokenType.Boolean && (bool)receipt["IsDraw"] == false,
                    "receipt와 실제 생산 교환 ID/대상 대응", transaction.Id + "; " + transaction.ProductId + "; Committed; IsDraw=False", economy.LastTransactionId + "; " + receipt.ToString(Newtonsoft.Json.Formatting.None));
                Context.Check(receipt["TokensBefore"]?.Type == JTokenType.Integer && receipt["TokensAfter"]?.Type == JTokenType.Integer
                    && (long)receipt["TokensBefore"] == transaction.Before.Account.PandaTokens && (long)receipt["TokensAfter"] == snapshot.Account.PandaTokens,
                    "receipt 지갑 전후 대응", transaction.Before.Account.PandaTokens + "→" + snapshot.Account.PandaTokens, receipt["TokensBefore"] + "→" + receipt["TokensAfter"]);
                var results = receipt["Results"] as JArray;
                string expectedResult = transaction.Results.Count == 1 ? transaction.Results[0].Id : "production result count must be 1";
                Context.Check(transaction.Results.Count == 1 && results != null && results.Count == 1
                    && results[0] is JObject && (string)results[0]["Id"] == expectedResult,
                    "receipt 지급 대상 1개 대응", expectedResult, results?.ToString(Newtonsoft.Json.Formatting.None) ?? "missing");
            }
            public void CheckPublishedOnce(params GachaEconomyTransaction[] transactions)
            {
                foreach (var transaction in transactions)
                    Context.Check(completions.Count(x => ReferenceEquals(x, transaction)) == 1 && commits.Count(x => ReferenceEquals(x, transaction)) == 1,
                        "생산 거래별 완료 callback/Committed 각 1회", transaction.Id + ":1/1",
                        transaction.Id + ":" + completions.Count(x => ReferenceEquals(x, transaction)) + "/" + commits.Count(x => ReferenceEquals(x, transaction)));
            }
            private static int Count(IReadOnlyDictionary<string, int> dictionary, string id) => dictionary.TryGetValue(id, out int value) ? value : 0;
            private static bool SlotMatches(GachaExchangeDisplaySaveData display, string product, long price, int purchased)
                => display.Slots.Any(x => x.ProductId == product && x.Price == price && x.Quantity == 1 && x.PurchaseCount == purchased);
            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                if (Service != null) { Service.Committed -= OnCommitted; Service.Changed -= OnChanged; }
                Store?.ReleaseCallbacks();
                foreach (var item in owned) if (item != null) Object.DestroyImmediate(item);
                Context.Check(owned.All(x => x == null), "03A 소유 ScriptableObject 정리", "remaining=0", "remaining=" + owned.Count(x => x != null));
                Context.Check(UnityEngine.Random.state.Equals(initialRandom), "03A 전역 게임 RNG 미변경", "unchanged (복원 없이 관찰)", UnityEngine.Random.state.Equals(initialRandom).ToString());
                owned.Clear();
            }
        }
    }
}
#endif
