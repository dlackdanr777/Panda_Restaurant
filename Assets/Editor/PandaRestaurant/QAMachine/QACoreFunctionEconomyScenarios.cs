#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QACore06Check
    {
        public string Domain, Name, Expected, Actual;
        public bool Passed;
    }
    [Serializable] public sealed class QACore06Case
    {
        public string Id, Status = "NOT_RUN", Error;
        public bool ProfileCreated, ProfileDisposed;
        public JObject Before, After, Save, PurchaseCleanup;
        public QACore06SettlementSnapshot Settlement, SettlementCleanup;
        public List<QACore06Check> Checks = new List<QACore06Check>();
    }
    [Serializable] public sealed class QACore06Bundle
    {
        public string Version = "06C-core-v1", RunId, StartedUtc, FinishedUtc, Status = "RUNNING", EvidencePath;
        public int ProductionCaseAttempts, ProfilesCreated, ProfilesDisposed, PurchaseRequests, Acquisitions;
        public string EvidenceLevel = "Owned non-Play production APIs; no full customer PlayerLoop or physical UI";
        public string InitialContext = "Gold5000 and positive counters5000 from05H; FOOD01@1/STAFF11@1 context inherited, not a repeated Skip. Selected API dependencies are explicitly owned.";
        public List<QACore06Case> Cases = new List<QACore06Case>();
        public Dictionary<string,string> SourceHashes = new Dictionary<string,string>();
    }

    /// <summary>One owned four-case bundle shared by three catalog IDs within the same controller run.</summary>
    public static class QACoreFunctionEconomyScenarios
    {
        public const string Key = "core06c:business-purchase-growth";
        static string cachedRun;
        static QACore06Bundle cached;
        public static QACore06Bundle LastBundle => cached == null ? null :
            JsonConvert.DeserializeObject<QACore06Bundle>(JsonConvert.SerializeObject(cached));

        public static void Configure(IList<QAScenarioDefinition> definitions)
        {
            foreach (string id in new[] { "g01.11", "g08.01", "g08.16" })
            {
                var d = definitions.SingleOrDefault(x => x.Id == id);
                if (d == null || d.IsSupported) continue;
                d.AdapterKey = Key; d.Environment = QAEnvironment.Isolated;
                d.SupportedModes = QAMode.Normal; d.MaxIterations = 1;
                d.IterationUnit = "06C 고정 생산 4사례/독립 소유 상태4개; 같은 실행의 3개 ID는 공유 결과 재사용";
                d.Description = "원천 FOOD01 정산100 수거→TABLE01_01 Gold500 구매→보유 평점10→TABLE01_02 자격. 정상5000, 부족499, 정확500, 수거 owner취소. 비Play 생산 API·메모리 저장이며 팁수거/설치/실서버/화면/영업 완주는 제외.";
                d.SupportReason = "연결 — 명시 초기 상태·소유 주입으로 생산 본문 실행. 고정 정상 모드만 지원하며 시드 변경은 입력을 늘리지 않습니다. 동일 controller run에서 거래·저장은 공유합니다.";
            }
        }
        public static bool Supports(string key) => key == Key;

        public static IEnumerator Execute(string key, QAIterationContext context)
        {
            if (!Supports(key) || context.Mode != QAMode.Normal)
            { context.Mark(QAStatus.BLOCKED, "06C 고정 정상 모드만 지원합니다.", "환경 문제"); yield break; }
            string run = QAMachineController.Report?.RunId ?? "direct-" + Guid.NewGuid().ToString("N");
            bool reused = cached != null && cachedRun == run && cached.Status != "RUNNING";
            if (!reused)
            {
                cachedRun = run;
                cached = new QACore06Bundle { RunId = run, StartedUtc = DateTime.UtcNow.ToString("o") };
                bool completed = false;
                try
                {
                    CaptureSourceHashes(cached);
                    RunCase(cached, "source-main", Main);
                    yield return null;
                    RunCase(cached, "gold-before-price-499", c => PurchaseBoundary(c, 499, false));
                    yield return null;
                    RunCase(cached, "gold-exact-price-500", c => PurchaseBoundary(c, 500, true));
                    yield return null;
                    RunCase(cached, "owned-collection-cancel", CancelCollection);
                    completed = true;
                }
                finally
                {
                    cached.FinishedUtc = DateTime.UtcNow.ToString("o");
                    cached.Status = !completed ? "INTERRUPTED" :
                        cached.Cases.Any(x => x.Status == "INCONCLUSIVE") ? "INCONCLUSIVE" :
                        cached.Cases.Any(x => x.Status == "FAIL") ? "FAIL" : "PASS";
                    WriteEvidence(cached);
                    if (!completed) context.Mark(QAStatus.INCONCLUSIVE, "06C 묶음 중단; 완료 사례만 보존", "중단");
                }
            }
            ApplyToContext(cached, context, reused);
        }

        static void RunCase(QACore06Bundle bundle, string id, Action<QACore06Case> action)
        {
            var c = new QACore06Case { Id = id, Status = "RUNNING" };
            bundle.Cases.Add(c); bundle.ProductionCaseAttempts++;
            try
            {
                action(c);
                c.Status = c.Error!=null ? "INCONCLUSIVE" : c.Checks.Any(x => !x.Passed) ? "FAIL" : "PASS";
            }
            catch (Exception e)
            {
                c.Status = "INCONCLUSIVE";
                c.Error = (c.Error??"") + " Setup/tool/production exception requires attribution: " + QAReportWriter.Sanitize(e.ToString());
            }
            if (c.ProfileCreated) bundle.ProfilesCreated++;
            if (c.ProfileDisposed) bundle.ProfilesDisposed++;
            if (c.After != null)
            {
                bundle.PurchaseRequests += c.After.Value<int?>("purchaseAttempts") ?? 0;
                bundle.Acquisitions += c.After.Value<int?>("acceptedPurchases") ?? 0;
            }
        }

        static void Check(QACore06Case c, string domain, string name, bool pass, object expected, object actual)
            => c.Checks.Add(new QACore06Check { Domain=domain, Name=name, Passed=pass,
                Expected=Convert.ToString(expected, System.Globalization.CultureInfo.InvariantCulture),
                Actual=actual is JToken jt ? jt.ToString(Formatting.None) : Convert.ToString(actual, System.Globalization.CultureInfo.InvariantCulture) });

        static void Main(QACore06Case c)
        {
            var gold = new UserInfo.EditorOwnedGoldState(5000, 5000);
            QACore06PurchaseFixture purchase = null;
            QACore06SettlementFixture settlement = null;
            try
            {
                purchase = new QACore06PurchaseFixture(gold);
                c.ProfileCreated = true;
                settlement = new QACore06SettlementFixture(gold);
                c.Before = purchase.Capture();
                Check(c,"Growth","다음 가구는 처음에 평점 부족",c.Before.Value<bool?>("nextRatingEligible")==false,false,c.Before["nextRatingEligible"]);
                var dropped = settlement.CalculateAndDrop();
                Check(c,"Settlement","원천 FOOD01 주문·정산 산식",dropped.MenuPrice==100 && dropped.CalculatedOrderGold==100 && dropped.PlannedGold==100,"100 / 100 / 100",JsonConvert.SerializeObject(dropped));
                Check(c,"Settlement","예정 정산은 입금 아님",gold.Money==5000,5000,gold.Money);
                settlement.RequestCollection();
                Check(c,"Settlement","수거 요청은 완료 전 입금 아님",gold.Money==5000,5000,gold.Money);
                settlement.DeliverCollectionCompletion();
                Check(c,"Settlement","유효 수거 완료 한 번만 지급",gold.Money==5100 && gold.TotalAddMoney==5100 && gold.DailyAddMoney==5100 && gold.WeeklyAddMoney==5100,"Gold and positive counters5100",gold.Money+"/"+gold.TotalAddMoney+"/"+gold.DailyAddMoney+"/"+gold.WeeklyAddMoney);
                settlement.DeliverCollectionCompletion(true);
                c.Settlement=settlement.Capture();
                Check(c,"Settlement","같은 캡처 완료 재전달 추가 지급 없음",gold.Money==5100 && c.Settlement.GoldCommitCalls==1,"Gold5100 / commit1",gold.Money+"/"+c.Settlement.GoldCommitCalls);
                bool accepted=purchase.Buy();
                Check(c,"Purchase","원천 상품 정상 구매",accepted,true,accepted);
                Check(c,"Purchase","구매 후 Gold와 양수 수입 누적",gold.Money==4600 && gold.TotalAddMoney==5100,"Gold4600 / positive5100",gold.Money+"/"+gold.TotalAddMoney);
                bool duplicate=purchase.Buy();
                purchase.RatingRecheck();
                c.After=purchase.Capture();
                Check(c,"Purchase","기보유 재구매 거절·소유1",!duplicate && gold.Money==4600 && c.After.Value<int?>("ownedCount")==1,"rejected / Gold4600 / owned1",c.After);
                Check(c,"Purchase","구매·거절은 자동 저장 receipt를 만들지 않음",c.After.Value<int?>("saveRequests")==0,0,c.After["saveRequests"]);
                Check(c,"Growth","소유 평점 재합산·재통지 불증가",purchase.Score==10,10,purchase.Score);
                Check(c,"Growth","다음 가구 실제 평점·잔액·종합 자격",c.After.Value<bool?>("nextRatingEligible")==true && c.After.Value<bool?>("nextGoldEligible")==true && c.After.Value<bool?>("nextEligible")==true,"true / true / true",c.After);
                c.Save=purchase.SaveCheckpoint();
                VerifySave(c,4600);
            }
            finally { Cleanup(c, purchase, settlement, gold); }
        }

        static void PurchaseBoundary(QACore06Case c, long initial, bool expectedAccepted)
        {
            var gold=new UserInfo.EditorOwnedGoldState(initial,initial);
            QACore06PurchaseFixture purchase=null;
            try
            {
                purchase=new QACore06PurchaseFixture(gold); c.ProfileCreated=true;
                c.Before=purchase.Capture();
                bool accepted=purchase.Buy();
                c.After=purchase.Capture();
                Check(c,"Purchase","가격 경계 구매 수락/거절",accepted==expectedAccepted,expectedAccepted,accepted);
                Check(c,"Purchase","경계 Gold·소유·누적",gold.Money==(expectedAccepted?0:499)
                    && c.After.Value<int?>("ownedCount")== (expectedAccepted?1:0) && gold.TotalAddMoney==initial,
                    expectedAccepted?"Gold0 / owned1 / positive500":"Gold499 / owned0 / positive499",c.After);
                Check(c,"Growth","거절·정확 경계 평점",purchase.Score==(expectedAccepted?10:0),expectedAccepted?10:0,purchase.Score);
                Check(c,"Growth","다음 상품 평점 자격과 부족 잔액 구분",c.After.Value<bool?>("nextRatingEligible")==expectedAccepted
                    && c.After.Value<bool?>("nextGoldEligible")==false && c.After.Value<bool?>("nextEligible")==false,
                    "rating="+expectedAccepted+" / gold=false / eligible=false",c.After);
                Check(c,"Purchase","명시 checkpoint 전 저장 요청 없음",c.After.Value<int?>("saveRequests")==0,0,c.After["saveRequests"]);
                if (expectedAccepted) { c.Save=purchase.SaveCheckpoint(); VerifySave(c,0); }
            }
            finally { Cleanup(c,purchase,null,gold); }
        }

        static void CancelCollection(QACore06Case c)
        {
            var gold=new UserInfo.EditorOwnedGoldState(5000,5000);
            QACore06SettlementFixture settlement=null;
            try
            {
                settlement=new QACore06SettlementFixture(gold); c.ProfileCreated=true;
                settlement.CalculateAndDrop(); settlement.RequestCollection(); settlement.CloseEntry();
                settlement.DeliverCollectionCompletion();
                c.Settlement=settlement.Capture();
                Check(c,"Settlement","종료 owner의 구 완료는 지급 거절",gold.Money==5000 && gold.TotalAddMoney==5000
                    && c.Settlement.GoldCommitCalls==0 && c.Settlement.RejectedAfterClose>0,
                    "Gold5000 / commit0 / rejected owner callback",JsonConvert.SerializeObject(c.Settlement));
            }
            finally { Cleanup(c,null,settlement,gold); }
        }

        static void VerifySave(QACore06Case c,long expectedGold)
        {
            // Exact producer fields are checked below; missing values remain failure, never zero.
            Check(c,"Purchase","명시 메모리 checkpoint 내용 일치",c.Save?.Value<bool?>("roundTripMatches")==true,
                "roundTripMatches=true; server receipt not asserted",c.Save);
            Check(c,"Purchase","checkpoint Gold",c.Save?.Value<long?>("gameRowGold")==expectedGold,expectedGold,c.Save?["gameRowGold"]);
            Check(c,"Purchase","checkpoint 소유·기본 평점·파생 평점 독립 확인",
                c.Save?["stageOwnedIds"] is JArray ids && ids.Count==1 && ids[0].Value<string>()=="TABLE01_01"
                && c.Save.Value<int?>("stageBaseScore")==0 && c.Save.Value<int?>("derivedScore")==10
                && c.Save.Value<long?>("gameRowPositiveTotal")== (expectedGold==4600?5100:500),
                "TABLE01_01 only / base0 / derived10 / positive="+(expectedGold==4600?5100:500),c.Save);
            Check(c,"Purchase","Game/Stage 저장 확정과 내용 축",c.Save?.Value<string>("status")=="CONFIRMED"
                && c.Save.Value<string>("ContentStatus")=="EXACT" && c.Save.Value<int?>("saveRequests")==2
                && c.Save.Value<int?>("confirmed")==2 && c.Save.Value<int?>("failed")==0 && c.Save.Value<int?>("pending")==0,
                "Game/Stage requests2 / confirmed2 / failed0 / pending0 / exact content",c.Save);
        }

        static void Cleanup(QACore06Case c,QACore06PurchaseFixture purchase,QACore06SettlementFixture settlement,UserInfo.EditorOwnedGoldState gold)
        {
            var failures=new List<string>();
            try { settlement?.CloseEntry(); } catch(Exception e) { failures.Add(e.Message); }
            try { settlement?.Dispose(); } catch(Exception e) { failures.Add(e.Message); }
            try { purchase?.Dispose(); } catch(Exception e) { failures.Add(e.Message); }
            gold.Close();
            if (settlement!=null)
            {
                c.SettlementCleanup=settlement.Capture();
                Check(c,"All","수거 소유 객체·lease 정리",c.SettlementCleanup.OwnedObjectsRemaining==0 && c.SettlementCleanup.CollectionsRemaining==0,
                    "objects0 / collections0",JsonConvert.SerializeObject(c.SettlementCleanup));
            }
            if (purchase!=null)
            {
                c.PurchaseCleanup=purchase.Capture();
                var cleanup=c.PurchaseCleanup["cleanup"] as JObject;
                Check(c,"All","구매 소유 저장·구독·객체 정리",cleanup?.Value<bool?>("disposed")==true
                    && cleanup.Value<bool?>("memoryDisposed")==true && cleanup.Value<bool?>("rowsDiscarded")==true
                    && cleanup.Value<bool?>("subscriptionsReleased")==true && cleanup.Value<int?>("pendingCallbacks")==0
                    && cleanup.Value<bool?>("hostsDestroyed")==true && cleanup.Value<int?>("ownedSpritesRemaining")==0
                    && cleanup.Value<bool?>("registeredInstance")==false,
                    "disposed / memory disposed / rows discarded / subscriptions released / pending0",cleanup);
            }
            c.ProfileDisposed=c.ProfileCreated && failures.Count==0 && c.Checks.Where(x=>x.Domain=="All").All(x=>x.Passed);
            Check(c,"All","소유 종료·정리 예외 없음",failures.Count==0 && !gold.IsCurrent,"closed; no cleanup error",string.Join(" | ",failures));
            if (failures.Count!=0) c.Error="Cleanup failure: "+string.Join(" | ",failures);
        }

        static void ApplyToContext(QACore06Bundle bundle,QAIterationContext c,bool reused)
        {
            string domain=c.ScenarioId=="g01.11"?"Settlement":c.ScenarioId=="g08.16"?"Growth":"Purchase";
            c.Components="TableManager/FoodData/DropCoinArea → shared UserInfo money mutation → UIFurniture/StageInfo/GameManager; owned SDK memory checkpoint";
            c.Record("06C 공유 실행",bundle.RunId,"3 catalog IDs may reuse one owned bundle",
                "reused="+reused+"; productionCases="+(reused?0:bundle.ProductionCaseAttempts)+"; profiles="+(reused?0:bundle.ProfilesCreated)+"; evidence="+bundle.EvidencePath);
            foreach(var item in bundle.Cases)
            {
                c.Record(item.Id,"production API; no Play",item.Status,item.Error??"see core-function-economy.json");
                foreach(var check in item.Checks.Where(x=>x.Domain=="All"||x.Domain==domain))
                    c.Check(check.Passed,check.Name,check.Expected,check.Actual,"P0");
            }
            if(bundle.Status=="INTERRUPTED"||bundle.Status=="INCONCLUSIVE")
                c.Mark(QAStatus.INCONCLUSIVE,"06C 실행/정리 증거가 완전하지 않습니다.","도구/환경 또는 생산 예외 원인 미확정");
            c.PurchaseRequests=reused?0:bundle.PurchaseRequests; c.AcquisitionCount=reused?0:bundle.Acquisitions;
            if(c.Status==QAStatus.PASS) { c.Summary="06C 선택 생산 경계·독립 기대 일치"; c.Expected="selected fixed production boundary"; c.Actual="source-main Gold4600 / score10 / next eligibility true; scoped boundaries"; }
        }

        static void CaptureSourceHashes(QACore06Bundle bundle)
        {
            string root=Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath,".."));
            foreach(string rel in new[] {
                "Assets/Scripts/UserData/UserInfo.cs","Assets/Scripts/Restaurant/DropCoinArea.cs","Assets/Scripts/Table/TableManager.cs",
                "Assets/Scripts/UI/FurnitureUI/UIFurniture.cs","Assets/Scripts/UserData/StageInfo.cs","Assets/Scripts/Manager/GameManager.cs",
                "Assets/Scripts/Manager/FurnitureDataManager.cs",
                "Assets/Resources/FurnitureData/CSVData/TableData.csv","Assets/Resources/FoodData/FoodDataList.csv",
                "Assets/Editor/PandaRestaurant/QAMachine/QACoreFunctionEconomyScenarios.cs",
                "Assets/Editor/PandaRestaurant/QAMachine/QACore06PurchaseFixture.cs","Assets/Editor/PandaRestaurant/QAMachine/QACore06SettlementFixture.cs"})
                using(var sha=SHA256.Create()) bundle.SourceHashes[rel]=BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Path.Combine(root,rel)))).Replace("-","");
        }
        static void WriteEvidence(QACore06Bundle bundle)
        {
            string directory=QAMachineController.Report?.ReportDirectory;
            if(string.IsNullOrEmpty(directory)) return;
            bundle.EvidencePath=Path.Combine(directory,"core-function-economy.json");
            using(var file=new FileStream(bundle.EvidencePath,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
            using(var writer=new StreamWriter(file,new System.Text.UTF8Encoding(false)))
                writer.Write(JsonConvert.SerializeObject(bundle,Formatting.Indented));
        }
    }
}
#endif

