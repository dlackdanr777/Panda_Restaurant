#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Muks.BackEnd;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    /// <summary>
    /// 03B additions to two existing IDs. Every added case owns a fresh memory session;
    /// catalog/settings are borrowed read-only. No Scene, account singleton or SDK access.
    /// </summary>
    public static class QABoundaryRetryScenarios
    {
        public const string Minus = "03B-balance-minus-unit";
        public const string Exact = "03B-balance-exact";
        public const string Plus = "03B-balance-plus-unit";
        public const string ChangedRetry = "03B-retry-token-state-changed";
        private const string LegacyPoor = "existing:exchange:poor-zero";
        private const string LegacyRetry = "existing:exchange:failure-same-before-retry";
        private const string ItemId = "GOTCHA01", ProductId = "item:GOTCHA01";
        private const long Price = 40;

        public static void ExecuteExtension(QAIterationContext c, IReadOnlyList<GachaData> catalog, GachaEconomySettings settings)
        {
            if (c == null || (c.ScenarioId != "g09.07" && c.ScenarioId != "g09.19")) return;
            if (c.ScenarioId == "g09.19") FinishLegacyRetry(c);
            // Fixed cases are additional to the existing mode-dependent case. They never
            // consume c.Random or UnityEngine.Random and do not change supported modes.
            var matches = catalog?.OfType<GachaItemData>().Where(x => x.Id == ItemId).ToArray();
            var item = matches != null && matches.Length == 1 ? matches[0] : null;
            bool ready = item != null && item.Rank == Rank.Normal2 && settings != null && settings.ItemPrice(item.Rank) == Price;
            string reason = "실제 GOTCHA01 / Normal2 / 가격 40 입력 계약 확인=" + ready;
            if (c.ScenarioId == "g09.07")
            {
                Run(c, Minus, Price - 1, ready, reason, condition => Boundary(condition, catalog, settings, Price - 1, false));
                Run(c, Exact, Price, ready, reason, condition => Boundary(condition, catalog, settings, Price, true));
                Run(c, Plus, Price + 1, ready, reason, condition => Boundary(condition, catalog, settings, Price + 1, true));
            }
            else Run(c, ChangedRetry, Price + 1, ready, reason, condition => ChangedStateRetry(condition, catalog, settings));
        }

        public static void RecordLegacyPoor(QAIterationContext c, GachaEconomySnapshot before,
            GachaEconomyMemoryStore store, GachaEconomyService service, bool accepted)
        {
            if (c == null || c.ScenarioId != "g09.07") return;
            var condition = new Condition(c, LegacyPoor, before.Account.PandaTokens, c.PurchaseRequests - 1, c.AcquisitionCount);
            condition.Check(!accepted && before.HasSameState(service.Snapshot) && service.LastTransaction == null,
                "기존 토큰 0 교환 무변경 거절", "accepted=False; unchanged; transaction=null", "accepted=" + accepted + "; unchanged=" + before.HasSameState(service.Snapshot));
            condition.Check(store.SaveAttempts == 0 && store.CommitCount == 0 && GachaEconomyMemoryStore.Restore(store.SavedJson).HasSameState(before),
                "기존 토큰 0 저장 경계 미진입", "saves=0; commits=0; serialized unchanged", Observe(service.Snapshot, store.SaveAttempts, store.CommitCount).ToString(Formatting.None));
            condition.End(Observe(service.Snapshot, store.SaveAttempts, store.CommitCount));
        }

        public static void BeforeLegacyRetry(QAIterationContext c, GachaEconomySnapshot before,
            GachaEconomyMemoryStore store, GachaEconomyService service, GachaEconomyTransaction retained)
        {
            if (c == null || c.ScenarioId != "g09.19") return;
            var input = new JObject { ["condition_id"] = LegacyRetry, ["tokens"] = before.Account.PandaTokens,
                ["new_condition"] = false, ["purchase_base"] = c.PurchaseRequests - 1, ["acquisition_base"] = c.AcquisitionCount,
                ["seed_used"] = c.Mode == QAMode.Random || c.Mode == QAMode.Combined };
            c.Record("03B.condition.begin", LegacyRetry, "PASS", input.ToString(Formatting.None));
            bool valid = retained != null && retained.Status == GachaTransactionStatus.Rejected && retained.Before.HasSameState(before)
                && before.HasSameState(service.Snapshot) && store.SaveAttempts == 1 && store.CommitCount == 0
                && GachaEconomyMemoryStore.Restore(store.SavedJson).HasSameState(before);
            c.Check(valid, "03B 기존 실패 주입 직후 상태", "Rejected; original Before/current/saved; saves=1; commits=0",
                Observe(service.Snapshot, store.SaveAttempts, store.CommitCount, retained).ToString(Formatting.None), "P0");
            input["passed"] = valid; input["transaction_id"] = retained?.Id;
            input["observation"] = Observe(service.Snapshot, store.SaveAttempts, store.CommitCount, retained);
            c.Record("03B.legacy.retry.before", LegacyRetry, "RejectedBeforeCommit; state unchanged", input.ToString(Formatting.None));
        }

        public static void AfterLegacyRetry(QAIterationContext c, GachaEconomySnapshot before,
            GachaEconomyMemoryStore store, GachaEconomyService service, GachaEconomyTransaction retained, bool retry)
        {
            if (c == null || c.ScenarioId != "g09.19") return;
            bool valid = retry && retained != null && ReferenceEquals(retained, service.LastTransaction)
                && retained.Status == GachaTransactionStatus.Completed && retained.Before.HasSameState(before)
                && retained.After.HasSameState(service.Snapshot) && store.SaveAttempts == 2 && store.CommitCount == 1;
            c.Check(valid, "03B 기존 동일 상태 재시도 실제 관찰", "same transaction; Completed; saves=2; commits=1",
                "retry=" + retry + "; same=" + ReferenceEquals(retained, service.LastTransaction) + "; " + Observe(service.Snapshot, store.SaveAttempts, store.CommitCount, retained).ToString(Formatting.None), "P0");
            bool purchase = CompletedPurchaseMatches(before, service.Snapshot, retained) && GachaEconomyMemoryStore.Restore(store.SavedJson).HasSameState(service.Snapshot);
            c.Check(purchase, "03B 기존 재시도 지급·구매·영수증·저장 정합성", "actual transaction ID; price deduction; one acquisition; one purchase; saved equality", purchase.ToString(), "P0");
            c.Record("03B.legacy.retry.after", LegacyRetry, "same transaction accepted once", new JObject
            { ["passed"] = valid && purchase, ["retry_calls"] = 1, ["retry_accepted"] = retry,
                ["transaction_id"] = retained?.Id, ["observation"] = Observe(service.Snapshot, store.SaveAttempts, store.CommitCount, retained) }.ToString(Formatting.None));
        }

        private static void FinishLegacyRetry(QAIterationContext c)
        {
            var pre = Checkpoint(c, "03B.legacy.retry.before");
            var post = Checkpoint(c, "03B.legacy.retry.after");
            // Called after the unchanged adapter's sold-out retry and restore checks, but
            // before any new 03B case, so the parent status still belongs to this control.
            bool valid = pre != null && post != null && (bool?)pre["passed"] == true && (bool?)post["passed"] == true && c.Status == QAStatus.PASS;
            c.Check(pre != null && post != null, "03B 기존 재시도 증거 체크포인트", "before and after present", "before=" + (pre != null) + "; after=" + (post != null), "P0");
            c.Record("03B.condition.end", LegacyRetry, "PASS", new JObject
            {
                ["condition_id"] = LegacyRetry, ["verdict"] = valid ? "PASS" : "FAIL", ["new_condition"] = false,
                ["executed"] = pre != null && post != null,
                ["purchase_requests"] = c.PurchaseRequests - ((int?)pre?["purchase_base"] ?? 0),
                ["acquisition_results"] = c.AcquisitionCount - ((int?)pre?["acquisition_base"] ?? 0),
                ["retry_calls"] = (int?)post?["retry_calls"] ?? 0, ["observation"] = post?["observation"]?.DeepClone(),
                ["includes_original_sold_out_and_restore_checks"] = true
            }.ToString(Formatting.None));
        }

        private static JObject Checkpoint(QAIterationContext c, string action)
        {
            var record = c.Actions.LastOrDefault(x => x.Action == action);
            return record == null ? null : JObject.Parse(record.Actual);
        }

        private static void Run(QAIterationContext c, string id, long tokens, bool ready, string reason, Action<Condition> run)
        {
            var condition = new Condition(c, id, tokens);
            try
            {
                if (!ready) { condition.Outcome = "BLOCKED"; condition.Executed = false; c.Mark(QAStatus.BLOCKED, reason, "환경 문제"); }
                else run(condition);
            }
            catch (Exception error)
            {
                condition.Outcome = condition.Passed ? "INCONCLUSIVE" : "FAIL";
                c.Mark(QAStatus.INCONCLUSIVE, id + " 검사 중 예외: " + error.Message, "도구 오류");
                c.StackTrace = error.ToString(); condition.Observation["exception"] = error.GetType().FullName + ": " + error.Message;
            }
            finally { condition.End(condition.Observation); }
        }

        private static void Boundary(Condition condition, IReadOnlyList<GachaData> catalog, GachaEconomySettings settings, long tokens, bool expected)
        {
            using (var fixture = new Fixture(condition, catalog, settings, tokens))
            {
                var before = fixture.Service.Snapshot;
                bool accepted = fixture.Purchase(out string error);
                var after = fixture.Service.Snapshot; var tx = fixture.Service.LastTransaction;
                condition.Check(accepted == expected, "가격 경계 수락", expected.ToString(), "accepted=" + accepted + "; error=" + error);
                if (!expected)
                {
                    condition.Check(tx == null && before.HasSameState(after), "P-1 거절 시 거래·재화·지급·구매 상태 보존", "transaction=null; full snapshot unchanged", "transaction=" + tx?.Id + "; same=" + before.HasSameState(after));
                    condition.Check(fixture.Store.SaveAttempts == 0 && fixture.Store.CommitCount == 0 && fixture.Completed == 0 && fixture.Committed == 0,
                        "P-1 저장 및 알림 없음", "saves=commits=completion=publication=0", fixture.Observation().ToString(Formatting.None));
                }
                else
                {
                    condition.Check(CompletedPurchaseMatches(before, after, tx), "가격 경계 실제 차감·단일 지급·품절·영수증", "price=40; item=1; purchase=1; production receipt ID", fixture.Observation().ToString(Formatting.None));
                    condition.Check(after.Account.PandaTokens == tokens - Price && fixture.Store.SaveAttempts == 1 && fixture.Store.CommitCount == 1
                        && fixture.Completed == 1 && fixture.Committed == 1, "가격 경계 원자적 단일 반영", "tokens=" + (tokens - Price) + "; saves=commits=callbacks=1", fixture.Observation().ToString(Formatting.None));
                }
                condition.Check(GachaEconomyMemoryStore.Restore(fixture.Store.SavedJson).HasSameState(after), "가격 경계 저장 복원", "same snapshot", GachaEconomyMemoryStore.Restore(fixture.Store.SavedJson).HasSameState(after).ToString());
                condition.Observation = fixture.Observation(); condition.Observation["accepted"] = accepted;
            }
        }

        private static void ChangedStateRetry(Condition condition, IReadOnlyList<GachaData> catalog, GachaEconomySettings settings)
        {
            using (var fixture = new Fixture(condition, catalog, settings, Price + 1))
            {
                var before = fixture.Service.Snapshot;
                fixture.Store.Inner.FailNextSave = true;
                bool accepted = fixture.Purchase(out string error);
                var retained = fixture.Service.LastTransaction;
                condition.Check(!accepted && retained != null && retained.Status == GachaTransactionStatus.Rejected && before.HasSameState(fixture.Service.Snapshot)
                    && fixture.Store.SaveAttempts == 1 && fixture.Store.CommitCount == 0,
                    "변경 재시도 전 저장 실패", "Rejected; before=current; saves=1; commits=0", "accepted=" + accepted + "; " + fixture.Observation().ToString(Formatting.None));
                if (retained == null) return;
                string retainedBefore = GachaEconomyMemoryStore.Serialize(retained.Before);
                var staffCatalog = catalog.OfType<GachaStaffData>().Select(x => x.StaffData).ToArray();
                var restore = new GameDataRestoreContext(() => before.AccountId);
                var query = restore.BeginQuery();
                var row = new JObject
                {
                    ["owner_inDate"] = new JObject { ["S"] = query.AccountInDate },
                    ["inDate"] = new JObject { ["S"] = "offline:qa03b-row" },
                    ["Dia"] = new JObject { ["N"] = before.Diamonds.ToString(CultureInfo.InvariantCulture) },
                    ["StaffAccount"] = new JObject { ["S"] = AccountJson(before.Account) }
                };
                // Injected local restore only: no BackendManager, live query or legacy Stage.
                var restored = restore.TryRestore(query, true, new JObject { ["rows"] = new JArray(row) }.ToString(Formatting.None), () => staffCatalog, () => true);
                condition.Check(restored.Status == GameDataRestoreStatus.Ready, "토큰 변경 전 로컬 검증 복원", "Ready", restored.Status + "; " + restored.Reason);
                if (restored.Status != GameDataRestoreStatus.Ready) return;
                var runtime = new StaffAccountRuntime(() => restore.Result, () => restore.LegacyQuery, () => fixture.Store.CanStart(out _), () => staffCatalog);
                condition.Check(runtime.Snapshot != null && AccountJson(runtime.Snapshot) == AccountJson(before.Account), "실제 토큰 API의 시작 계정", "same serialized account", runtime.Snapshot == null ? "null" : AccountJson(runtime.Snapshot));
                bool changed = runtime.TryChangePandaTokens(1, out error);
                condition.Check(changed && runtime.Snapshot != null && runtime.Snapshot.PandaTokens == Price + 2,
                    "생산 토큰 변경 API +1", "accepted; tokens=42", "accepted=" + changed + "; tokens=" + runtime.Snapshot?.PandaTokens + "; " + error);
                if (!changed || runtime.Snapshot == null) return;
                var changedSnapshot = new GachaEconomySnapshot(before.AccountId, runtime.Snapshot, before.Diamonds,
                    Copy(before.ItemCounts), Copy(before.ItemLevels), Copy(before.RecipeLevels), before.TotalDrawCount);
                bool onlyTokens = OnlyTokensChanged(before, changedSnapshot, 1);
                condition.Check(onlyTokens, "설치 전 PandaTokens 외 전체 상태 불변", "only PandaTokens 41→42", onlyTokens.ToString());
                if (!onlyTokens) return; // Never install an inconsistent state into the boundary.
                fixture.Store.InstallValidatedMemoryRefresh(changedSnapshot);
                condition.Check(OnlyTokensChanged(before, fixture.Service.Snapshot, 1) && fixture.Store.Refreshes == 1 && retainedBefore == GachaEconomyMemoryStore.Serialize(retained.Before)
                    && ReferenceEquals(retained, fixture.Service.LastTransaction), "메모리 경계 설치 및 기존 거절 거래 보존", "one validated refresh; original tx/Before unchanged", fixture.Observation().ToString(Formatting.None));
                var retryBefore = fixture.Service.Snapshot; int saves = fixture.Store.SaveAttempts;
                condition.RetryCalls++;
                bool retry = fixture.Service.RetryRejected(fixture.OnCompleted, out error);
                condition.Context.Record("03B.RetryRejected", ChangedRetry, "False; different Before", "accepted=" + retry + "; error=" + error);
                condition.Check(!retry && ReferenceEquals(retained, fixture.Service.LastTransaction) && retained.Status == GachaTransactionStatus.Rejected
                    && retainedBefore == GachaEconomyMemoryStore.Serialize(retained.Before), "상태 변경 후 이전 거래 재시도 거절", "False; same rejected tx; original Before", "retry=" + retry + "; status=" + retained.Status);
                condition.Check(retryBefore.HasSameState(fixture.Service.Snapshot) && fixture.Store.SaveAttempts == saves && fixture.Store.CommitCount == 0
                    && fixture.Completed == 0 && fixture.Committed == 0, "거절 재시도는 추가 저장·지급·구매·영수증 없음", "unchanged; additional saves=0; commits=callbacks=0", fixture.Observation().ToString(Formatting.None));
                condition.Check(GachaEconomyMemoryStore.Restore(fixture.Store.SavedJson).HasSameState(retryBefore), "변경된 현재 상태의 메모리 저장 복원", "tokens=42; same snapshot", GachaEconomyMemoryStore.Restore(fixture.Store.SavedJson).HasSameState(retryBefore).ToString());
                condition.Observation = fixture.Observation(); condition.Observation["retry_accepted"] = retry;
                condition.Observation["initial_tokens"] = Price + 1; condition.Observation["token_delta"] = 1;
                condition.Observation["additional_save_attempts_for_retry"] = fixture.Store.SaveAttempts - saves;
                condition.Observation["original_before_preserved"] = retainedBefore == GachaEconomyMemoryStore.Serialize(retained.Before);
            }
        }

        private static bool CompletedPurchaseMatches(GachaEconomySnapshot before, GachaEconomySnapshot after, GachaEconomyTransaction tx)
        {
            if (tx == null || tx.Status != GachaTransactionStatus.Completed || tx.Operation != GachaEconomyOperation.Purchase || tx.IsDraw
                || tx.Results.Count != 1 || !before.HasSameState(tx.Before) || !after.HasSameState(tx.After)) return false;
            var slotBefore = before.Account.GachaEconomy.Exchange.Mixed.Slots.SingleOrDefault(x => x.ProductId == tx.ProductId);
            var slotAfter = after.Account.GachaEconomy.Exchange.Mixed.Slots.SingleOrDefault(x => x.ProductId == tx.ProductId);
            var result = tx.Results[0];
            if (slotBefore == null || slotAfter == null || slotBefore.Quantity != 1 || slotAfter.PurchaseCount != slotBefore.PurchaseCount + 1
                || slotAfter.Price != slotBefore.Price || after.Account.PandaTokens != before.Account.PandaTokens - slotBefore.Price
                || tx.ProductId != "item:" + result.Id || result.Kind != GachaAcquisitionKind.Item || result.PandaTokenReward != 0
                || Count(after.ItemCounts, result.Id) != Count(before.ItemCounts, result.Id) + 1
                || after.Account.GachaEconomy.LastTransactionId != tx.Id || !result.IsNew) return false;
            if (before.AccountId != after.AccountId || before.Diamonds != after.Diamonds || before.TotalDrawCount != after.TotalDrawCount
                || before.Account.GachaEconomy.ItemTickets != after.Account.GachaEconomy.ItemTickets
                || before.Account.GachaEconomy.StaffTickets != after.Account.GachaEconomy.StaffTickets
                || before.Account.GachaEconomy.ItemCounter != after.Account.GachaEconomy.ItemCounter
                || before.Account.GachaEconomy.StaffCounter != after.Account.GachaEconomy.StaffCounter) return false;
            if (after.ItemCounts.Count != before.ItemCounts.Count + (before.ItemCounts.ContainsKey(result.Id) ? 0 : 1)
                || after.ItemCounts.Any(x => x.Value != Count(before.ItemCounts, x.Key) + (x.Key == result.Id ? 1 : 0))
                || after.ItemLevels.Count != before.ItemLevels.Count + (before.ItemLevels.ContainsKey(result.Id) ? 0 : 1)
                || after.ItemLevels.Any(x => x.Value != (x.Key == result.Id ? Math.Max(1, Count(before.ItemLevels, x.Key)) : Count(before.ItemLevels, x.Key)))
                || !JToken.DeepEquals(JObject.FromObject(before.RecipeLevels), JObject.FromObject(after.RecipeLevels))
                || !JToken.DeepEquals(JObject.Parse(AccountJson(before.Account))["Staff"], JObject.Parse(AccountJson(after.Account))["Staff"])) return false;
            var oldSlots = before.Account.GachaEconomy.Exchange.Mixed.Slots;
            var newSlots = after.Account.GachaEconomy.Exchange.Mixed.Slots;
            if (oldSlots.Count != newSlots.Count || oldSlots.Any(old => !newSlots.Any(next => next.ProductId == old.ProductId
                && next.Price == old.Price && next.Quantity == old.Quantity && next.PurchaseCount == old.PurchaseCount + (old.ProductId == tx.ProductId ? 1 : 0)))) return false;
            var receipt = JObject.Parse(after.Account.GachaEconomy.LastTransactionJson);
            var results = receipt["Results"] as JArray;
            return (string)receipt["Id"] == tx.Id && (string)receipt["State"] == "Committed" && (string)receipt["ProductId"] == tx.ProductId
                && (bool?)receipt["IsDraw"] == false && (long?)receipt["TokensBefore"] == before.Account.PandaTokens
                && (long?)receipt["TokensAfter"] == after.Account.PandaTokens && results != null && results.Count == 1 && (string)results[0]["Id"] == result.Id;
        }

        private static bool OnlyTokensChanged(GachaEconomySnapshot before, GachaEconomySnapshot after, long delta)
        {
            if (after.Account.PandaTokens != checked(before.Account.PandaTokens + delta)) return false;
            var a = JObject.Parse(GachaEconomyMemoryStore.Serialize(before)); var b = JObject.Parse(GachaEconomyMemoryStore.Serialize(after));
            var aa = JObject.Parse((string)a["Account"]); var ba = JObject.Parse((string)b["Account"]);
            aa.Remove("PandaTokens"); ba.Remove("PandaTokens"); a["Account"] = aa; b["Account"] = ba;
            return JToken.DeepEquals(a, b);
        }

        private static string AccountJson(StaffAccountSaveData account)
        {
            if (!StaffAccountSaveConverter.TrySerialize(account, out string json, out string error)) throw new InvalidOperationException(error);
            return json;
        }
        private static Dictionary<string, int> Copy(IReadOnlyDictionary<string, int> values) => values.ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
        private static int Count(IReadOnlyDictionary<string, int> values, string id) => values.TryGetValue(id, out int n) ? n : 0;
        private static JObject Observe(GachaEconomySnapshot value, int saves, int commits, GachaEconomyTransaction tx = null)
        {
            var state = value.Account.GachaEconomy;
            return new JObject { ["tokens"] = value.Account.PandaTokens, ["diamonds"] = value.Diamonds,
                ["items"] = JObject.FromObject(value.ItemCounts), ["item_levels"] = JObject.FromObject(value.ItemLevels),
                ["purchase_counts"] = new JObject(state.Exchange.Mixed.Slots.Select(x => new JProperty(x.ProductId, x.PurchaseCount))),
                ["display_version"] = state.Exchange.Mixed.Version, ["receipt_id"] = state.LastTransactionId,
                ["save_attempts"] = saves, ["commit_count"] = commits, ["transaction_id"] = tx?.Id, ["transaction_status"] = tx?.Status.ToString() };
        }

        private sealed class Condition
        {
            internal readonly QAIterationContext Context;
            internal readonly string Id;
            private readonly int purchaseBase, acquisitionBase;
            internal bool Passed = true, Executed = true;
            internal string Outcome;
            internal int RetryCalls;
            internal JObject Observation = new JObject();
            internal Condition(QAIterationContext c, string id, long tokens, int? purchases = null, int? acquisitions = null)
            {
                Context = c; Id = id; purchaseBase = purchases ?? c.PurchaseRequests; acquisitionBase = acquisitions ?? c.AcquisitionCount;
                c.Record("03B.condition.begin", id, "PASS", new JObject { ["condition_id"] = id, ["tokens"] = tokens,
                    ["price"] = id == LegacyPoor ? (JToken)JValue.CreateNull() : Price, ["quantity"] = 1,
                    ["seed_used"] = id.StartsWith("existing:", StringComparison.Ordinal) && (c.Mode == QAMode.Random || c.Mode == QAMode.Combined),
                    ["new_condition"] = !id.StartsWith("existing:", StringComparison.Ordinal) }.ToString(Formatting.None));
            }
            internal void Check(bool success, string name, string expected, string actual)
            { Passed &= success; Context.Check(success, Id + "/" + name, expected, actual, "P0"); }
            internal void End(JObject observation)
            {
                Context.Record("03B.condition.end", Id, "PASS", new JObject { ["condition_id"] = Id,
                    ["verdict"] = Outcome ?? (Passed ? "PASS" : "FAIL"), ["new_condition"] = !Id.StartsWith("existing:", StringComparison.Ordinal),
                    ["executed"] = Executed, ["purchase_requests"] = Context.PurchaseRequests - purchaseBase,
                    ["acquisition_results"] = Context.AcquisitionCount - acquisitionBase, ["retry_calls"] = RetryCalls,
                    ["observation"] = observation }.ToString(Formatting.None));
            }
        }

        private sealed class Fixture : IDisposable
        {
            internal readonly Condition Condition;
            internal readonly MemoryRefreshBoundary Store;
            internal readonly GachaEconomyService Service;
            internal int Completed, Committed;
            internal Fixture(Condition condition, IReadOnlyList<GachaData> catalog, GachaEconomySettings settings, long tokens)
            {
                Condition = condition;
                var display = new GachaExchangeCatalogSaveData(mixed: new GachaExchangeDisplaySaveData(1,
                    new[] { new GachaExchangeSlotSaveData(ProductId, Price, 1) }));
                var account = new StaffAccountSaveData(StaffAccountSaveConverter.CurrentVersion, Array.Empty<StaffAccountStaffRecord>(), tokens,
                    new GachaEconomySaveData(2, 3, 7, 11, exchange: display));
                Store = new MemoryRefreshBoundary(new GachaEconomySnapshot("offline:qa03b:" + condition.Id, account, 300, totalDrawCount: 13));
                Service = new GachaEconomyService(Store, catalog, settings,
                    (machine, candidates, guaranteed) => { throw new InvalidOperationException("03B fixed exchange must not draw."); }, displayRandom: new System.Random(1717));
                Service.Committed += OnCommitted;
            }
            internal bool Purchase(out string error)
            {
                Condition.Context.PurchaseRequests++;
                bool accepted = Service.TryExchange(ProductId, 1, 1, OnCompleted, out error);
                Condition.Context.Record("03B.TryExchange", Condition.Id + "; " + ProductId + "; quantity=1; expectedVersion=1", "production exchange", "accepted=" + accepted + "; error=" + error);
                return accepted;
            }
            private void OnCommitted(GachaEconomyTransaction tx) { Committed++; }
            internal void OnCompleted(GachaEconomyTransaction tx) { Completed++; Condition.Context.AcquisitionCount += tx.Results.Count; }
            internal JObject Observation()
            {
                var value = Observe(Service.Snapshot, Store.SaveAttempts, Store.CommitCount, Service.LastTransaction);
                value["completed_callbacks"] = Completed; value["committed_notifications"] = Committed; value["memory_refreshes"] = Store.Refreshes;
                return value;
            }
            public void Dispose() { Service.Committed -= OnCommitted; }
        }

        /// <summary>Only a validated external memory refresh boundary; all saves still use the production MemoryStore.</summary>
        private sealed class MemoryRefreshBoundary : IGachaEconomyStore
        {
            internal GachaEconomyMemoryStore Inner { get; private set; }
            private int previousAttempts, previousCommits;
            internal int SaveAttempts => previousAttempts + Inner.SaveAttempts;
            internal int CommitCount => previousCommits + Inner.CommitCount;
            internal int Refreshes { get; private set; }
            internal string SavedJson => Inner.SavedJson;
            internal MemoryRefreshBoundary(GachaEconomySnapshot initial) { Inner = new GachaEconomyMemoryStore(initial); }
            public GachaEconomySnapshot Capture() => Inner.Capture();
            public bool CanStart(out string error) => Inner.CanStart(out error);
            public void Save(GachaEconomyTransaction tx, Action<GachaStoreResult, string> completed) => Inner.Save(tx, completed);
            internal void InstallValidatedMemoryRefresh(GachaEconomySnapshot next)
            {
                if (!CanStart(out string error) || Capture().AccountId != next.AccountId || !OnlyTokensChanged(Capture(), next, 1))
                    throw new InvalidOperationException("03B unsafe memory refresh: " + error);
                string json = GachaEconomyMemoryStore.Serialize(next);
                var restored = GachaEconomyMemoryStore.Restore(json);
                if (!next.HasSameState(restored)) throw new InvalidOperationException("03B memory refresh serialization mismatch.");
                previousAttempts += Inner.SaveAttempts; previousCommits += Inner.CommitCount;
                Inner = new GachaEconomyMemoryStore(restored); Refreshes++;
            }
        }
    }
}
#endif
