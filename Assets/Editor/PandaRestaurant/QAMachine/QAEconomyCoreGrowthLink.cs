#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    // Reads a completed immutable observation only. It cannot create an owner or execute a producer.
    public static class QAEconomyCoreGrowthLink
    {
        static string Key(string path) => path.Replace('\\','/');
        static bool Equal(string a,string b) => string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
        static string Within(string root,string relative)
        {
            string prefix=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
            string path=Path.GetFullPath(Path.Combine(root,relative));
            if(!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Evidence path escapes its declared root.");
            return path;
        }
        public static string ConditionHash(QAEconomySnapshot s,QAEconomyModelPlan p)
        {
            if(p?.CoreGrowth==null)return null;
            var inputs=s.Inputs.Concat(p.Inputs).ToDictionary(x=>x.Id,StringComparer.Ordinal);
            Func<string,decimal?> amount=id=>id!=null&&inputs.TryGetValue(id,out var value)?value.Value?.Number:null;
            return QAEconomyStore.Hash(Encoding.UTF8.GetBytes(QAEconomyStore.ToJson(new {
                p.CoreGrowth.RulesHash,p.StartTime,p.EndTime,p.TimeUnit,p.Boundaries,p.InitialOwned,p.InitialUnlocks,p.IncludedEventIds,p.Deliveries,
                Starts=p.Starts.Select(x=>new{x.CurrencyId,Value=amount(x.InputId)}),
                Events=p.Events.Select(x=>new{x.Id,x.Scope,x.Kind,x.CurrencyId,Value=amount(x.AmountInputId),x.Time,x.Order,x.RepeatCount,x.RepeatInterval,x.OwnedId,x.UnlockId,x.RequiresOwned,x.RequiresUnlock,x.RequiresBalanceInputId,x.AllowFree,x.Repurchasable})
            })));
        }
        public static string SelectionStatus(QAEconomySnapshot s,QAEconomyModelPlan p)
        {
            var e=p?.CoreGrowth?.ProductionEvidence;
            if(e?.Status!="OBSERVATION_LINKED")return e?.Status??"NOT_RUN";
            return e.BaselineConditionHash==ConditionHash(s,p)&&p.Experiment?.Overrides.Count==0?"OBSERVATION_LINKED · 기준 A":"ASSUMED_EXPERIMENT · 기준 A 관찰은 참고만 사용";
        }
        static JObject ReadObject(byte[] bytes)
        {
            // Bundle DTO dates are strings. Avoid promoting only file-side ISO strings to date tokens.
            using(var text=new StringReader(Encoding.UTF8.GetString(bytes)))
            using(var reader=new Newtonsoft.Json.JsonTextReader(text){DateParseHandling=Newtonsoft.Json.DateParseHandling.None})
                return JObject.Load(reader);
        }
        public static JObject ReadSaved(string root,string path)
            => ReadObject(File.ReadAllBytes(Within(Path.Combine(root,"Logs/QAMachineRuns"),path)));
        public static string TryLink(string root,QAEconomyExperimentCandidate candidate,JObject latest)
        {
            var c=candidate?.Plan?.CoreGrowth;if(c==null)throw new ArgumentException("Selected core-growth candidate required.");
            c.ProductionEvidence=new QAEconomyCoreProductionEvidence();
            try
            {
                if(latest==null || (string)latest["Status"]!="PASS")return "NOT_RUN · 성공한 기존 생산 관찰 없음";
                if(candidate.Plan.Experiment?.BasePlan==null || candidate.Plan.Experiment.Overrides.Count!=0 || ConditionHash(candidate.Snapshot,candidate.Plan)!=ConditionHash(candidate.Snapshot,candidate.Plan.Experiment.BasePlan))
                    return "NOT_RUN · 편집된 실험 조건의 생산 관찰 없음; 기준 A에서 연결하세요";
                string path=Within(Path.Combine(root,"Logs/QAMachineRuns"),(string)latest["EvidencePath"]??"");
                if(!File.Exists(path))return "NOT_RUN · 생산 결과 파일 미수집";
                byte[] bytes=File.ReadAllBytes(path);string evidenceHash=QAEconomyStore.Hash(bytes);
                var bundle=ReadObject(bytes);
                if((string)bundle["Version"]!="06C-core-v1" || (string)bundle["Status"]!="PASS" || (string)bundle["RunId"]!=(string)latest["RunId"] || !JToken.DeepEquals(bundle,latest))throw new InvalidDataException("Cached observation differs from its saved immutable evidence.");
                var hashes=(bundle["SourceHashes"] as JObject)?.Properties().ToDictionary(x=>Key(x.Name),x=>(string)x.Value,StringComparer.OrdinalIgnoreCase);
                if(hashes==null || hashes.Count==0)throw new InvalidDataException("Production source hashes missing.");
                foreach(var x in hashes)if(!Equal(QAEconomyStore.Hash(File.ReadAllBytes(Within(root,x.Key))),x.Value))throw new InvalidDataException("Production source changed: "+x.Key);
                int shared=0;
                foreach(var source in c.Sources)
                {
                    if(!Equal(QAEconomyStore.Hash(File.ReadAllBytes(Within(root,source.Path))),source.Sha256))throw new InvalidDataException("Model source changed: "+source.Path);
                    if(hashes.TryGetValue(Key(source.Path),out var observed)) { shared++;if(!Equal(observed,source.Sha256))throw new InvalidDataException("Shared source differs: "+source.Path); }
                }
                if(shared==0)throw new InvalidDataException("No shared source evidence.");
                var main=(bundle["Cases"] as JArray)?.OfType<JObject>().SingleOrDefault(x=>(string)x["Id"]=="source-main");
                var before=main?["Before"] as JObject;var after=main?["After"] as JObject;var settlement=main?["Settlement"] as JObject;
                if((string)main?["Status"]!="PASS" || before==null || after==null || settlement==null ||
                    before.Value<decimal?>("gold")!=c.StartState.Gold || before.Value<decimal?>("score")!=c.StartState.Score ||
                    !(before["ownedIds"] is JArray initialOwned) || initialOwned.Count!=0 || settlement.Value<int?>("MenuPrice")!=c.Settlement.BaseSellPrice)
                    throw new InvalidDataException("Observed selected start/menu condition is incomplete or differs.");
                decimal? initial=settlement.Value<decimal?>("GoldBefore"),collected=settlement.Value<decimal?>("GoldAfterCollection"),final=after.Value<decimal?>("gold"),score=after.Value<decimal?>("score");
                bool? eligible=after.Value<bool?>("nextEligible");var owned=after["ownedIds"] as JArray;
                if(!initial.HasValue || !collected.HasValue || !final.HasValue || !score.HasValue || !eligible.HasValue || owned==null || initial!=c.StartState.Gold || !settlement.Value<decimal?>("CalculatedOrderGold").HasValue)
                    throw new InvalidDataException("Actual scalar values are missing; zero is not substituted.");
                if(evidenceHash!=QAEconomyStore.Hash(File.ReadAllBytes(path)))throw new IOException("Production evidence changed while reading.");
                c.ProductionEvidence=new QAEconomyCoreProductionEvidence {
                    Status="OBSERVATION_LINKED",ReportPath=path,RunId=(string)bundle["RunId"],EvidenceSha256=evidenceHash,
                    SourceHash=QAEconomyStore.Hash(Encoding.UTF8.GetBytes(QAEconomyStore.ToJson(hashes.OrderBy(x=>x.Key,StringComparer.Ordinal)))),
                    BaselineConditionHash=ConditionHash(candidate.Snapshot,candidate.Plan),ActualSettlementGold=collected-initial,
                    ActualFinalGold=final,ActualScore=score,ActualNextEligible=eligible,ActualPrimaryQuantity=owned.Count(x=>(string)x==c.Purchase.ItemId),
                    Scope=(string)bundle["EvidenceLevel"]+"; selected source-main only; inherited explicit 05H start, not a fresh Skip; full Play/UI/economic suitability not observed; shared sources="+shared
                };
                return "OBSERVATION_LINKED · 성공한 기존 source-main 관찰 연결 (추가 생산 실행 0회)";
            }
            catch(Exception e) when(e is IOException||e is InvalidDataException||e is UnauthorizedAccessException||e is ArgumentException||e is InvalidOperationException||e is FormatException||e is OverflowException||e is Newtonsoft.Json.JsonException)
            { c.ProductionEvidence=new QAEconomyCoreProductionEvidence { Scope="Observation held: "+QAReportWriter.Sanitize(e.Message) };return "NOT_RUN · "+QAReportWriter.Sanitize(e.Message); }
        }
        public static void UpdateComparison(QAEconomyModelResult result)
        {
            var g=result?.CoreGrowth;var c=result?.Plan?.CoreGrowth;if(g==null || c==null)return;
            var evidence=QAEconomyModelEngine.Copy(c.ProductionEvidence)??new QAEconomyCoreProductionEvidence();
            g.ProductionEvidence=evidence;
            if(evidence.Status!="OBSERVATION_LINKED"){g.ProductionComparison="NOT_RUN";return;}
            if(evidence.BaselineConditionHash!=ConditionHash(result.Snapshot,result.Plan) || result.Plan.Experiment?.Overrides.Count!=0)
            {
                g.ProductionComparison=evidence.Status="ASSUMED_EXPERIMENT";
                evidence.Scope+="; changed scenario B has no matching production observation; source A retained by report link only.";
                evidence.ActualSettlementGold=evidence.ActualFinalGold=evidence.ActualScore=null;evidence.ActualNextEligible=null;evidence.ActualPrimaryQuantity=null;
                return;
            }
            if(result.Status!="COMPLETED"){g.ProductionComparison="NOT_COMPLETED";return;}
            evidence.ExpectedSettlementGold=g.ConfirmedSettlementGold;evidence.ExpectedFinalGold=result.CurrencyTotals.Single(x=>x.CurrencyId=="Gold").End;evidence.ExpectedScore=g.Score;
            evidence.SettlementDelta=evidence.ActualSettlementGold-evidence.ExpectedSettlementGold;
            evidence.FinalGoldDelta=evidence.ActualFinalGold-evidence.ExpectedFinalGold;evidence.ScoreDelta=evidence.ActualScore-evidence.ExpectedScore;
            g.ProductionComparison=evidence.SettlementDelta==0&&evidence.FinalGoldDelta==0&&evidence.ScoreDelta==0&&evidence.ActualNextEligible==g.NextEligible&&evidence.ActualPrimaryQuantity==(result.OwnedQuantities.SingleOrDefault(x=>x.Id==c.Purchase.ItemId)?.Count??0)?"MATCH_SELECTED_PATH":"DIFFERENT_SELECTED_PATH";
        }
    }
}
#endif
