#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    // Reads terminal saved results only. Comparison never begins a model or production observation.
    public static class QAEconomyComparison
    {
        public static QAEconomyComparisonResult CompareSaved(string root, string reportPathA, string reportPathB,
            IEnumerable<string> selectedVariables = null)
        {
            var a = ReadSaved(root, reportPathA); var b = ReadSaved(root, reportPathB);
            var result = Compare(a, b, selectedVariables);
            return result;
        }
        public static QAEconomyComparisonSource ReadSaved(string root, string path)
        {
            root = Path.GetFullPath(root); path = Path.GetFullPath(path);
            QAEconomyStore.RequireChild(path, Path.Combine(root, "Logs"));
            QAEconomyStore.RejectReparse(path, root);
            if (!string.Equals(Path.GetFileName(path), "report.json", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("저장된 모델 report.json을 선택하세요.");
            byte[] bytes = File.ReadAllBytes(path); string hash = QAEconomyStore.Hash(bytes);
            JObject json;
            using (var reader = new JsonTextReader(new StringReader(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF')))
                { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal })
                json = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            var token = (json.GetValue("EconomyModel", StringComparison.OrdinalIgnoreCase) as JObject)?.GetValue("Result", StringComparison.OrdinalIgnoreCase);
            var r = token?.ToObject<QAEconomyModelResult>(JsonSerializer.Create(QAEconomyModelEngine.JsonSettings));
            if (r?.Plan == null || r.Snapshot == null || r.Counts == null || r.Status == "RUNNING" || r.Status == "READY")
                throw new InvalidDataException("종료된 실제 모델 결과와 고정 입력이 필요합니다.");
            if (r.InputHash != QAEconomyModelEngine.ComputeInputHash(r.Snapshot, r.Plan)
                || (string)json.GetValue("RunId", StringComparison.OrdinalIgnoreCase) != r.RunId)
                throw new InvalidDataException("저장 결과의 실행 ID 또는 입력 지문이 일치하지 않습니다.");
            if (hash != QAEconomyStore.Hash(File.ReadAllBytes(path))) throw new IOException("결과를 읽는 중 파일이 변경됐습니다.");
            var source = new QAEconomyComparisonSource { RunId = r.RunId, ReportPath = path, FileSha256 = hash, InputHash = r.InputHash,
                Status = r.Status, EndReason = r.EndReason, Result = r };
            source.PurchaseCommitted = r.Ledger.Count(x => x.Kind == "Purchase" && x.Outcome == "COMMITTED");
            source.PurchaseRejected = r.Ledger.Count(x => x.Kind == "Purchase" && x.Outcome == "REJECTED");
            source.PurchaseUnprocessed = UnprocessedPurchases(r);
            var shortage = r.Ledger.FirstOrDefault(x => x.Kind == "Purchase" && x.Outcome == "REJECTED" && x.Reason == "Insufficient balance.");
            if (shortage != null) source.FirstPurchaseShortage = new QAEconomyComparisonShortage { EventId = shortage.EventId,
                Occurrence = shortage.Occurrence, Time = shortage.Time, CurrencyId = shortage.CurrencyId,
                Requested = shortage.RequestedAmount, Before = shortage.Before, Shortage = Difference(shortage.RequestedAmount, shortage.Before), Reason = shortage.Reason };
            return source;
        }
        static QAEconomyComparisonResult Compare(QAEconomyComparisonSource a, QAEconomyComparisonSource b, IEnumerable<string> selected)
        {
            var r = new QAEconomyComparisonResult { ComparisonId = "comparison-" + Guid.NewGuid().ToString("N"),
                CreatedUtc = DateTime.UtcNow.ToString("o"), A = a, B = b, TimeUnit = a.Result.Plan.TimeUnit,
                SelectedVariables = (selected ?? DeclaredVariables(a.Result.Plan).Concat(DeclaredVariables(b.Result.Plan))).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToList() };
            var pa = NormalizedPlan(a.Result.Plan); var pb = NormalizedPlan(b.Result.Plan);
            bool complete = Complete(a.Result) && Complete(b.Result);
            bool time = pa.TimeUnit == pb.TimeUnit && pa.Boundaries == pb.Boundaries && pa.StartTime == pb.StartTime && pa.EndTime == pb.EndTime;
            bool version = pa.ModelVersion == pb.ModelVersion;
            r.Status = !complete ? "PARTIAL" : !time || !version ? "INCOMPATIBLE" : "COMPARABLE";
            r.Reason = !complete ? "한쪽 이상이 정상 완주하지 않아 부분값만 표시하며 성과 차이 계산을 보류합니다."
                : !time ? "모델 시간축·기간·경계가 달라 차이 계산을 보류합니다." : !version ? "모델 계약 버전이 달라 차이 계산을 보류합니다."
                : "저장된 두 결과의 선언된 조건 안에서만 비교합니다. 좋음/나쁨 또는 경제 적정성 판정이 아닙니다.";
            AddDifference(r,"Snapshot","SnapshotId",a.Result.SnapshotId,b.Result.SnapshotId,false);
            AddDifference(r,"Snapshot","SnapshotFingerprint",a.Result.SnapshotFingerprint,b.Result.SnapshotFingerprint,false);
            AddDifference(r,"Version","ModelId",pa.ModelId,pb.ModelId,false);
            AddDifference(r,"Version","Revision",pa.Revision,pb.Revision,false);
            AddDifference(r,"Version","RevisionId",pa.RevisionId,pb.RevisionId,false);
            AddDifference(r,"Version","ModelVersion",pa.ModelVersion,pb.ModelVersion,false);
            AddDifference(r,"Time","TimeUnit",pa.TimeUnit,pb.TimeUnit,false);
            AddDifference(r,"Time","StartTime",pa.StartTime,pb.StartTime,false);
            AddDifference(r,"Time","EndTime",pa.EndTime,pb.EndTime,false);
            AddDifference(r,"Time","Boundaries",pa.Boundaries,pb.Boundaries,false);
            AddDifference(r,"Start","Starts",pa.Starts,pb.Starts,false);
            AddDifference(r,"Start","InitialOwned",pa.InitialOwned,pb.InitialOwned,false);
            AddDifference(r,"Start","InitialUnlocks",pa.InitialUnlocks,pb.InitialUnlocks,false);
            AddDifference(r,"Start","IncludedEventIds",pa.IncludedEventIds,pb.IncludedEventIds,false);
            AddDifference(r,"Events","Events",EconomicEvents(pa),EconomicEvents(pb),false);
            AddDifference(r,"Events","Deliveries",pa.Deliveries,pb.Deliveries,false);
            AddDifference(r,"PolicyInput","Policies",pa.Policies,pb.Policies,false);
            AddDifference(r,"GrowthInput","CoreGrowth",pa.CoreGrowth,pb.CoreGrowth,false);
            bool policyComparison=pa.Policies!=null||pb.Policies!=null;
            if(policyComparison)
            {
                AddDifference(r,"Provenance","Plan.Source",new{pa.Source,pa.ScenarioSource},new{pb.Source,pb.ScenarioSource},false);
                AddDifference(r,"Provenance","Snapshot.Sources",a.Result.Snapshot.Sources.Select(x=>new{x.Path,x.Sha256,x.Status}),b.Result.Snapshot.Sources.Select(x=>new{x.Path,x.Sha256,x.Status}),false);
            }
            AddDifference(r,"Goals","Goals",pa.Goals,pb.Goals,false);
            AddDifference(r,"Assumptions","Assumptions",pa.Assumptions,pb.Assumptions,false);
            AddDifference(r,"Limits","MaxEvents",pa.MaxEvents,pb.MaxEvents,false);
            AddDifference(r,"Limits","MaxWallTimeSeconds",pa.MaxWallTimeSeconds,pb.MaxWallTimeSeconds,false);
            var ai=Inputs(a.Result); var bi=Inputs(b.Result);
            foreach (string id in ai.Keys.Concat(bi.Keys).Distinct(StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal))
            {
                ai.TryGetValue(id,out var av); bi.TryGetValue(id,out var bv);
                AddDifference(r,"Input",id,InputCondition(av),InputCondition(bv),r.SelectedVariables.Contains(id));
                if(policyComparison)AddDifference(r,"InputSource",id,InputProvenance(av),InputProvenance(bv),r.SelectedVariables.Contains(id));
            }
            r.RawDifferences = QAEconomyModelEngine.Copy(r.Differences);
            r.RawDifferences.RemoveAll(x => x.Axis == "Events" && x.Path == "Events");
            string rawA = Json(EconomicEvents(pa, false)), rawB = Json(EconomicEvents(pb, false));
            if (rawA != rawB) r.RawDifferences.Add(new QAEconomyComparisonDifference { Axis = "Events", Path = "Events", A = rawA, B = rawB });
            r.ComparisonRules = new List<string> {
                "Purchase.UnlockId의 null/빈 문자열만 비교 의미상 동일하게 취급합니다. 입력 지문·원본·중복 내용 지문·RequiresUnlock은 변경하지 않습니다.",
                "고정 Events/Deliveries와 원천·기간·목표·단위는 입력 조건으로 계속 비교합니다. 정책이 생성한 행동 차이는 별도 결과 축입니다."
            };
            r.GeneratedActionDifferences = new List<QAEconomyComparisonDifference>();
            if (a.Result.Policy != null || b.Result.Policy != null)
            {
                string actionsA = Json(GeneratedPolicyOutput(a.Result.Policy)), actionsB = Json(GeneratedPolicyOutput(b.Result.Policy));
                if (actionsA != actionsB) r.GeneratedActionDifferences.Add(new QAEconomyComparisonDifference {
                    Axis = "GeneratedPolicyOutput", Path = "Policy", A = actionsA, B = actionsB, SelectedVariable = false });
                r.Limitations.Add("정책/예산/보상 입력이 다른 분석입니다. 생성 행동 차이만으로 비교를 차단하지 않으며 단일 가격 효과나 실제 경제 적정성으로 해석하지 않습니다.");
            }
            var important=r.Differences.Where(x=>x.Axis!="Version" && !(x.Axis=="Snapshot"&&x.Path=="SnapshotId")).ToList();
            r.OnlySelectedConditionsDiffer=important.All(x=>x.SelectedVariable);
            r.MultipleEconomicConditionsDiffer=important.Count>1;
            if (!r.OnlySelectedConditionsDiffer) r.Limitations.Add("선택 변수 밖의 조건 차이가 있습니다. 단일 가격/지급량의 효과라고 단정하지 않습니다.");
            foreach (var id in a.Result.CurrencyTotals.Select(x=>x.CurrencyId).Concat(b.Result.CurrencyTotals.Select(x=>x.CurrencyId)).Distinct(StringComparer.Ordinal))
            {
                var av=a.Result.CurrencyTotals.SingleOrDefault(x=>x.CurrencyId==id); var bv=b.Result.CurrencyTotals.SingleOrDefault(x=>x.CurrencyId==id);
                var ac=a.Result.Snapshot.Currencies.SingleOrDefault(x=>x.Id==id); var bc=b.Result.Snapshot.Currencies.SingleOrDefault(x=>x.Id==id);
                bool currency=ac!=null && bc!=null && CurrencyContract(ac)==CurrencyContract(bc);
                string reason=!complete || !time || !version?r.Reason:!currency?"통화 단위·최소 단위·저장 정밀도 계약이 다릅니다.":av==null||bv==null?"한쪽 통화 결과가 없습니다.":null;
                var row=new QAEconomyComparisonCurrency { CurrencyId=id,Unit=currency?ac.Unit:(ac?.Unit??"미수집")+" / "+(bc?.Unit??"미수집"),
                    Status=reason==null?"COMPARABLE":"HELD",Reason=reason };
                row.Start=Metric(av?.Start,bv?.Start,reason);row.Income=Metric(av?.Income,bv?.Income,reason);
                row.Expense=Metric(av?.Expense,bv?.Expense,reason);row.End=Metric(av?.End,bv?.End,reason);r.Currencies.Add(row);
            }
            if(r.Status=="COMPARABLE"&&r.Currencies.Any(x=>x.Status=="HELD"))
            {r.Status="INCOMPATIBLE";r.Reason="일부 통화의 단위/결과가 비교 불가능합니다. 해당 축의 차이를 보류하며 다른 축과 합산하지 않습니다.";}
            if(a.Result.Policy!=null || b.Result.Policy!=null)
                r.PolicyMetrics=PolicyMetrics(a.Result,b.Result,complete&&time&&version?null:r.Reason);
            foreach (string id in pa.Goals.Select(x=>x.Id).Concat(pb.Goals.Select(x=>x.Id)).Distinct(StringComparer.Ordinal))
            {
                var ad=pa.Goals.SingleOrDefault(x=>x.Id==id);var bd=pb.Goals.SingleOrDefault(x=>x.Id==id);
                var av=a.Result.Goals.SingleOrDefault(x=>x.Id==id);var bv=b.Result.Goals.SingleOrDefault(x=>x.Id==id);
                string meaningA=GoalMeaning(ad,ai),meaningB=GoalMeaning(bd,bi);
                string reason=!complete||!time||!version?r.Reason:meaningA!=meaningB?"목표 의미/대상/금액/단위가 달라 도달 시각 차이를 계산하지 않습니다."
                    :av==null||bv==null?"한쪽 목표 결과가 없습니다.":av.Status!="SATISFIED"||bv.Status!="SATISFIED"?"미도달·미평가·중단 시각은 빈값으로 보존합니다.":null;
                r.Goals.Add(new QAEconomyComparisonGoal { Id=id,Kind=ad?.Kind??bd?.Kind,ADefinition=meaningA,BDefinition=meaningB,
                    AStatus=av?.Status??"NOT_EVALUATED",BStatus=bv?.Status??"NOT_EVALUATED",
                    AFirstTime=av?.Status=="SATISFIED"?av.FirstTime:null,BFirstTime=bv?.Status=="SATISFIED"?bv.FirstTime:null,
                    Status=reason==null?"COMPARABLE":"HELD",Reason=reason,DeltaTime=reason==null?Difference(bv.FirstTime,av.FirstTime):null });
            }
            foreach (string id in pa.InitialOwned.Concat(pb.InitialOwned).Concat(a.Result.Owned).Concat(b.Result.Owned).Distinct(StringComparer.Ordinal))
            {
                int ae=a.Result.OwnedQuantities.SingleOrDefault(x=>x.Id==id)?.Count??0,be=b.Result.OwnedQuantities.SingleOrDefault(x=>x.Id==id)?.Count??0;
                r.Ownership.Add(new QAEconomyComparisonOwned { Kind="Owned",Id=id,AStart=pa.InitialOwned.Contains(id)?1:0,BStart=pb.InitialOwned.Contains(id)?1:0,
                    AEnd=ae,BEnd=be,DeltaEnd=complete&&time&&version?(int?)(be-ae):null,Status=complete&&time&&version?"COMPARABLE":"HELD",Reason=complete&&time&&version?null:r.Reason });
            }
            foreach (string id in pa.InitialUnlocks.Concat(pb.InitialUnlocks).Concat(a.Result.Unlocked).Concat(b.Result.Unlocked).Distinct(StringComparer.Ordinal))
            {
                int ae=a.Result.Unlocked.Contains(id)?1:0,be=b.Result.Unlocked.Contains(id)?1:0;
                r.Ownership.Add(new QAEconomyComparisonOwned { Kind="Unlock",Id=id,AStart=pa.InitialUnlocks.Contains(id)?1:0,BStart=pb.InitialUnlocks.Contains(id)?1:0,
                    AEnd=ae,BEnd=be,DeltaEnd=complete&&time&&version?(int?)(be-ae):null,Status=complete&&time&&version?"COMPARABLE":"HELD",Reason=complete&&time&&version?null:r.Reason });
            }
            r.Limitations.Add("통화는 독립 원장입니다. 환율 합산·실제 현금 지출·현실 일수 환산을 하지 않습니다.");
            r.Limitations.Add("A/B 원시 결과의 입력·실험 override·가정·제외·원장을 함께 보존합니다. 결과 비교는 모델 실행 0회입니다.");
            r.Limitations.Add("구매 이후 고정 수입 가정과 실제 생산식의 차이는 각 계획의 Assumptions 및 Experiment에 기록됩니다.");
            return r;
        }
        public static QARunReport Write(string root,QAEconomyComparisonResult result)
        {
            if(result?.A==null||result.B==null) throw new ArgumentException("두 저장 결과가 필요합니다.");
            if(!string.Equals(Path.GetFullPath(root),Path.GetFullPath(Directory.GetCurrentDirectory()),StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("공통 writer의 현재 프로젝트 경로가 다릅니다.");
            // Re-read pinned documents, never re-run their model. Prevent a changed file or edited UI DTO being published.
            var current=CompareSaved(root,result.A.ReportPath,result.B.ReportPath,result.SelectedVariables);
            if(current.A.FileSha256!=result.A.FileSha256||current.B.FileSha256!=result.B.FileSha256)
                throw new IOException("비교 선택 후 원본 결과가 변경됐습니다.");
            current.ComparisonId=result.ComparisonId;current.CreatedUtc=result.CreatedUtc;current.RequestSource=result.RequestSource;
            string id=DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-05I-compare-"+Guid.NewGuid().ToString("N").Substring(0,8);
            string directory=QAReportWriter.CreateDirectory(id);current.ReportDirectory=directory;
            var report=new QARunReport { FormatVersion=2,RunId=id,State="COMPLETED",Phase="ENDED",StartedUtc=current.CreatedUtc,
                FinishedUtc=DateTime.UtcNow.ToString("o"),TimeZoneId="Asia/Seoul",ReportDirectory=directory,EconomyComparison=current,
                UnityVersion="저장된 순수 모델 결과 비교; Unity/생산 실행 없음",OperatingSystem=Environment.OSVersion.ToString(),
                CoverageLimit="저장 결과의 조건별 비교입니다. 경제 적정성·실제 게임 대조 미검증.",WorkspaceResult="INCONCLUSIVE: 비교는 전체 Workspace 검증이 아닙니다.",
                SourceIdentity=new QASourceIdentity { Scope="SAVED_MODEL_RESULTS_A_B",Algorithm="SHA256",Value=current.A.FileSha256+" / "+current.B.FileSha256,
                    Files=new List<string>{current.A.ReportPath,current.B.ReportPath},Limit="각 원본 실행 입력 지문과 파일 무결성을 확인하며 원본을 덮어쓰지 않습니다." } };
            report.Notes.Add("모델 계산 0회, 실제 프로필/생산 관찰/Skip/Play 0회. 경제 적정성 평가 없음.");
            QAReportWriter.Write(report);return report;
        }
        static bool Complete(QAEconomyModelResult r)=>r.Status=="COMPLETED"&&r.Counts.ModelCompleted==1&&r.Counts.Errors==0&&r.Counts.Unprocessed==0
            &&(r.Plan.Policies==null||(r.Policy?.Counts!=null&&r.Policy.Counts.ControlsUnprocessed==0));
        static Dictionary<string,QAEconomyInput> Inputs(QAEconomyModelResult r)
        {
            var values=r.Snapshot.Inputs.Concat(r.Plan.Inputs).ToDictionary(x=>x.Id,StringComparer.Ordinal);
            foreach(var change in r.Plan.Experiment?.Overrides??new List<QAEconomyExperimentOverride>())
            { if(values.TryGetValue(change.EffectiveInputId,out var effective)){values[change.InputId]=effective;values.Remove(change.EffectiveInputId);} }
            return values;
        }
        static IEnumerable<string> DeclaredVariables(QAEconomyModelPlan p)=>(p.Experiment?.Overrides??new List<QAEconomyExperimentOverride>()).Select(x=>x.InputId);
        static QAEconomyModelPlan NormalizedPlan(QAEconomyModelPlan original)
        {
            var p=QAEconomyModelEngine.Copy(original);
            Func<string,string> id=x=>p.Experiment?.Overrides.FirstOrDefault(c=>c.EffectiveInputId==x)?.InputId??x;
            foreach(var s in p.Starts)s.InputId=id(s.InputId);
            foreach(var e in p.Events){e.AmountInputId=id(e.AmountInputId);e.RequiresBalanceInputId=id(e.RequiresBalanceInputId);}
            foreach(var d in p.Deliveries)d.OverrideAmountInputId=id(d.OverrideAmountInputId);
            foreach(var g in p.Goals)g.AmountInputId=id(g.AmountInputId);
            if(p.CoreGrowth!=null){p.CoreGrowth.FoodBaseInputId=id(p.CoreGrowth.FoodBaseInputId);p.CoreGrowth.PurchasePriceInputId=id(p.CoreGrowth.PurchasePriceInputId);}
            return p;
        }
        static object InputCondition(QAEconomyInput x)=>x==null?null:new {x.CurrencyId,x.Unit,x.TimeBasis,State=x.Value?.State,Number=x.Value?.Number,Text=x.Value?.Text,Precision=x.Value?.DecimalPlaces};
        static object InputProvenance(QAEconomyInput x)=>x==null?null:new{x.Condition,x.CommitPoint,x.Recurrence,x.EventScope,x.Approval,x.ApprovalEvidence,x.References,
            Provenance=x.Provenance?.Select(p=>new{p.SourcePath,p.SourceSha256,p.Location,p.RecordId,p.Member,p.EvidenceKind,p.Line,p.Column}).ToArray()};
        static string CurrencyContract(QAEconomyCurrency c)=>Json(new {c.Unit,c.StorageType,c.Precision,MinimumUnit=c.MinimumUnit?.Number});
        static object EconomicEvents(QAEconomyModelPlan p, bool semantic = true)=>p.Events.Select(e=>new { e.Id,e.Kind,e.CurrencyId,e.AmountInputId,e.RequiresBalanceInputId,e.OwnedId,
            UnlockId=semantic && e.Kind=="Purchase" && e.UnlockId=="" ? null : e.UnlockId,
            e.Time,e.Order,e.RepeatCount,e.RepeatInterval,e.Repurchasable,e.AllowFree,e.RequiresOwned,e.RequiresUnlock }).ToArray();
        static object GeneratedPolicyOutput(QAEconomyPolicyResult p)=>p==null?null:new {p.Counts,p.Decisions,p.Actions,p.Transactions,p.Advertisement,p.Cash};
        static List<QAEconomyComparisonPolicyMetric> PolicyMetrics(QAEconomyModelResult a,QAEconomyModelResult b,string held)
        {
            var rows=new List<QAEconomyComparisonPolicyMetric>();var ap=a.Policy;var bp=b.Policy;
            string missing=ap==null||bp==null?"한쪽 정책 기록은 미수집입니다. 구형 기록을 비활성 0으로 채우지 않습니다.":held;
            Action<string,string,decimal?,decimal?,string> add=(id,unit,av,bv,reason)=>rows.Add(new QAEconomyComparisonPolicyMetric{Id=id,Unit=unit,Value=Metric(av,bv,reason??missing??(!av.HasValue||!bv.HasValue?"한쪽 지표 미수집 또는 적용 안 함; 0으로 대체하지 않습니다.":null))});
            add("advertisement.requests","request",ap?.Advertisement?.Requests,bp?.Advertisement?.Requests,null);
            add("advertisement.mockCompletions","completion",ap?.Advertisement?.MockCompletions,bp?.Advertisement?.MockCompletions,null);
            add("advertisement.successCommits","transaction",ap?.Advertisement?.SuccessCommits,bp?.Advertisement?.SuccessCommits,null);
            add("policy.waiting","decision",ap?.Counts?.Waiting,bp?.Counts?.Waiting,null);
            add("policy.committed","transaction",ap?.Counts?.Committed,bp?.Counts?.Committed,null);
            var ac=ap?.Cash;var bc=bp?.Cash;var ad=a.Plan.Policies?.Paid;var bd=b.Plan.Policies?.Paid;
            bool sameCash=ac!=null&&bc!=null&&(!ac.Enabled||!bc.Enabled||
                (ad!=null&&bd!=null&&ad.CashCurrencyId==bd.CashCurrencyId&&ad.CashUnit==bd.CashUnit&&ad.CashMinimumUnit==bd.CashMinimumUnit&&ad.CashPrecision==bd.CashPrecision));
            string unit=ac?.Enabled==true?ac.CurrencyId+" / "+ac.Unit:bc?.Enabled==true?bc.CurrencyId+" / "+bc.Unit:"N/A (both disabled)";
            string cashReason=ac==null||bc==null?"현금 결과 미수집":!sameCash?"현금 통화·단위·최소 단위·정밀도가 다릅니다.":null;
            add("cash.spent",unit,ac?.Spent,bc?.Spent,cashReason);
            string budgetReason=cashReason??(ac?.Enabled==true&&bc?.Enabled==true?null:"한쪽 이상 유료 정책 비활성: 예산은 N/A이며 0으로 비교하지 않습니다.");
            add("cash.initialBudget",unit,ac?.InitialBudget,bc?.InitialBudget,budgetReason);
            add("cash.remainingBudget",unit,ac?.RemainingBudget,bc?.RemainingBudget,budgetReason);
            return rows;
        }
        static string GoalMeaning(QAEconomyModelGoal g,Dictionary<string,QAEconomyInput> inputs)
        { if(g==null)return "MISSING";inputs.TryGetValue(g.AmountInputId??"",out var amount);return Json(new {g.Kind,g.CurrencyId,g.TargetId,Amount=g.Kind=="Balance"?InputCondition(amount):null}); }
        static void AddDifference(QAEconomyComparisonResult r,string axis,string path,object a,object b,bool selected)
        { string x=Json(a),y=Json(b);if(x!=y)r.Differences.Add(new QAEconomyComparisonDifference { Axis=axis,Path=path,A=x,B=y,SelectedVariable=selected||r.SelectedVariables.Contains(path) }); }
        static QAEconomyComparisonMetric Metric(decimal? a,decimal? b,string held)
        {
            var r=new QAEconomyComparisonMetric { A=a,B=b,Status=held==null?"COMPARABLE":"HELD",Reason=held };
            if(held!=null||!a.HasValue||!b.HasValue){r.RatioStatus="HELD";return r;}
            try { r.Delta=checked(b.Value-a.Value); }
            catch(OverflowException){r.Status="HELD";r.Reason="차이가 decimal 범위를 넘습니다.";r.RatioStatus="HELD";return r;}
            if(a.Value==0){r.RatioStatus="N/A_BASE_ZERO";return r;}
            try { r.Percent=checked(r.Delta.Value/a.Value*100m);r.RatioStatus="CALCULATED"; }
            catch(OverflowException){r.RatioStatus="N/A_RANGE";}
            return r;
        }
        static decimal? Difference(decimal? a,decimal? b)
        { if(!a.HasValue||!b.HasValue)return null;try{return checked(a.Value-b.Value);}catch(OverflowException){return null;} }
        static long? UnprocessedPurchases(QAEconomyModelResult r)
        {
            if(r.Counts.ModelCompleted==1&&r.Counts.Unprocessed==0)return 0;
            // Future state-based purchases are not predeclared events. A partial policy
            // run cannot know how many later decisions would have proposed a purchase.
            if(r.Plan.Policies!=null)return null;
            if(!r.Plan.StartTime.HasValue||!r.Plan.EndTime.HasValue||r.Readiness?.CanRun!=true)return null;
            try
            {
                long scheduled=0;var purchases=r.Plan.Events.Where(x=>x.Kind=="Purchase").ToList();
                foreach(var e in purchases)
                {
                    if(!e.Time.HasValue)return null;
                    if(e.RepeatCount==1){if(e.Time>=r.Plan.StartTime&&e.Time<=r.Plan.EndTime)scheduled++;continue;}
                    if(!e.RepeatInterval.HasValue||e.RepeatInterval<=0)return null;
                    decimal first=Math.Max(0m,decimal.Ceiling((r.Plan.StartTime.Value-e.Time.Value)/e.RepeatInterval.Value));
                    decimal last=Math.Min(e.RepeatCount-1m,decimal.Floor((r.Plan.EndTime.Value-e.Time.Value)/e.RepeatInterval.Value));
                    if(last>=first)scheduled=checked(scheduled+(long)(last-first+1));
                }
                scheduled=checked(scheduled+r.Plan.Deliveries.LongCount(x=>purchases.Any(p=>p.Id==x.EventId)&&x.Time>=r.Plan.StartTime&&x.Time<=r.Plan.EndTime));
                return Math.Max(0,scheduled-r.Ledger.LongCount(x=>x.Kind=="Purchase"));
            }
            catch(OverflowException){return null;}
        }
        static string Json(object x)=>JsonConvert.SerializeObject(x,Formatting.None,QAEconomyModelEngine.JsonSettings);
        static string H(string x)=>WebUtility.HtmlEncode(QAReportWriter.SanitizeFull(x));
        static string N(decimal? x)=>x.HasValue?x.Value.ToString(CultureInfo.InvariantCulture):"N/A";
        public static string RenderHtml(QAEconomyComparisonResult r)
        {
            var h=new StringBuilder("<h2>저장 결과 A/B 비교</h2><p>").Append(H(r.Status+" · "+r.Reason)).Append("</p><p>모델 시간: ").Append(H(r.TimeUnit)).Append(" · 비교 재계산 0회 · 경제 적정성 평가 없음</p>");
            h.Append("<table><tr><th></th><th>A</th><th>B</th></tr>");
            foreach(var key in new[]{"RunId","ReportPath","FileSha256","InputHash","Status","EndReason"})
            { var a=typeof(QAEconomyComparisonSource).GetField(key).GetValue(r.A)?.ToString();var b=typeof(QAEconomyComparisonSource).GetField(key).GetValue(r.B)?.ToString();h.Append("<tr><th>").Append(H(key)).Append("</th><td>").Append(key=="ReportPath"?Link(a):H(a)).Append("</td><td>").Append(key=="ReportPath"?Link(b):H(b)).Append("</td></tr>"); }
            h.Append("</table>");
            if(r.A.Result.Policy!=null || r.B.Result.Policy!=null)
            {
                var pa=QAEconomyPolicyReport.Summary(r.A.Result); var pb=QAEconomyPolicyReport.Summary(r.B.Result);
                h.Append("<h3>분석용 정책 · 입력 가정과 생성 결과</h3><p>각 정책의 비활성 0과 미수집/N/A는 구분합니다. 현금은 독립 단위로 표시하며 재화와 합산하지 않습니다. 서로 다른 정책의 차이는 단일 가격 효과가 아닙니다.</p><table><tr><th>항목</th><th>A</th><th>B</th></tr>");
                foreach(string key in pa.Keys.Concat(pb.Keys).Distinct(StringComparer.Ordinal))
                { pa.TryGetValue(key,out var av);pb.TryGetValue(key,out var bv);h.Append("<tr><th>").Append(H(key)).Append("</th><td>").Append(H(av??"NOT_COLLECTED")).Append("</td><td>").Append(H(bv??"NOT_COLLECTED")).Append("</td></tr>"); }
                h.Append("</table>");
                h.Append("<h4>정책 지표별 비교 가능 범위</h4><table><tr><th>지표 / 단위</th><th>A</th><th>B</th><th>차이</th><th>상태 / 사유</th></tr>");
                foreach(var row in r.PolicyMetrics??new List<QAEconomyComparisonPolicyMetric>())
                    h.Append("<tr><td>").Append(H(row.Id+" / "+row.Unit)).Append("</td><td>").Append(N(row.Value.A)).Append("</td><td>").Append(N(row.Value.B)).Append("</td><td>").Append(N(row.Value.Delta)).Append("</td><td>").Append(H(row.Value.Status+" / "+row.Value.Reason)).Append("</td></tr>");
                h.Append("</table>");
            }
            h.Append("<h3>통화별 원장</h3><table><tr><th>통화/단위</th><th>지표</th><th>A</th><th>B</th><th>B−A</th><th>변화율</th><th>상태/사유</th></tr>");
            foreach(var c in r.Currencies)foreach(var m in new[]{new {Name="시작",Value=c.Start},new {Name="확정 수입",Value=c.Income},new {Name="확정 지출",Value=c.Expense},new {Name="종료",Value=c.End}})
                h.Append("<tr><td>").Append(H(c.CurrencyId+" / "+c.Unit)).Append("</td><td>").Append(m.Name).Append("</td><td>").Append(N(m.Value.A)).Append("</td><td>").Append(N(m.Value.B)).Append("</td><td>").Append(N(m.Value.Delta)).Append("</td><td>").Append(m.Value.Percent.HasValue?N(m.Value.Percent)+"%":H(m.Value.RatioStatus)).Append("</td><td>").Append(H(m.Value.Reason??m.Value.Status)).Append("</td></tr>");
            h.Append("</table><h3>목표와 구매</h3><p>구매 확정 A/B ").Append(r.A.PurchaseCommitted).Append("/").Append(r.B.PurchaseCommitted).Append(" · 거절 ").Append(r.A.PurchaseRejected).Append("/").Append(r.B.PurchaseRejected).Append(" · 미처리 ").Append(r.A.PurchaseUnprocessed?.ToString()??"N/A").Append("/").Append(r.B.PurchaseUnprocessed?.ToString()??"N/A").Append("</p><table><tr><th>목표</th><th>A 상태/시각</th><th>B 상태/시각</th><th>시각 차이/사유</th></tr>");
            foreach(var g in r.Goals)h.Append("<tr><td>").Append(H(g.Id+" / "+g.Kind)).Append("</td><td>").Append(H(g.AStatus)+" / "+N(g.AFirstTime)).Append("</td><td>").Append(H(g.BStatus)+" / "+N(g.BFirstTime)).Append("</td><td>").Append(N(g.DeltaTime)+" / "+H(g.Reason)).Append("</td></tr>");
            h.Append("</table>");
            if(r.A.Result.CoreGrowth!=null||r.B.Result.CoreGrowth!=null)
            {h.Append("<h3>원천 성장 상태 A</h3>").Append(QAEconomyCoreGrowthReport.Html(r.A.Result)).Append("<h3>원천 성장 상태 B</h3>").Append(QAEconomyCoreGrowthReport.Html(r.B.Result));}
            h.Append("<details><summary>조건 차이·원시 차이·생성 행동·최초 부족·보유/해금</summary><pre>").Append(H(Json(new {r.Differences,r.RawDifferences,r.ComparisonRules,r.GeneratedActionDifferences,r.OnlySelectedConditionsDiffer,r.MultipleEconomicConditionsDiffer,r.A.FirstPurchaseShortage,BFirstShortage=r.B.FirstPurchaseShortage,r.Ownership}))).Append("</pre></details>");
            h.Append("<details><summary>고정 입력·변경 목록·가정·원장 전체</summary><pre>").Append(H(Json(new {A=r.A.Result,B=r.B.Result}))).Append("</pre></details><p>").Append(H(string.Join(" / ",r.Limitations))).Append("</p>");
            return h.ToString();
        }
        public static string Csv(QAEconomyComparisonResult r)
        {
            var s=new StringBuilder("comparisonId,type,id,field,A,B,delta,status,reason\n");
            Action<string,string,string,string,string,string,string,string> row=(type,id,field,a,b,d,status,reason)=>s.AppendLine(string.Join(",",new[]{r.ComparisonId,type,id,field,a,b,d,status,reason}.Select(Cell)));
            row("source","run","identity",Json(new {r.A.RunId,r.A.ReportPath,r.A.FileSha256,r.A.InputHash,r.A.Status,r.A.EndReason}),Json(new {r.B.RunId,r.B.ReportPath,r.B.FileSha256,r.B.InputHash,r.B.Status,r.B.EndReason}),"",r.Status,r.Reason);
            foreach(var c in r.Currencies)foreach(var m in new[]{new {Name="Start",Value=c.Start},new {Name="Income",Value=c.Income},new {Name="Expense",Value=c.Expense},new {Name="End",Value=c.End}})
            { row("currency",c.CurrencyId,m.Name,N(m.Value.A),N(m.Value.B),N(m.Value.Delta),m.Value.Status,m.Value.Reason);
                row("ratio",c.CurrencyId,m.Name,"","",N(m.Value.Percent),m.Value.RatioStatus,"퍼센트; 기준 0은 계산 불가"); }
            row("purchase","count","committed",r.A.PurchaseCommitted.ToString(CultureInfo.InvariantCulture),r.B.PurchaseCommitted.ToString(CultureInfo.InvariantCulture),"",r.Status,"확정 구매");
            row("purchase","count","rejected",r.A.PurchaseRejected.ToString(CultureInfo.InvariantCulture),r.B.PurchaseRejected.ToString(CultureInfo.InvariantCulture),"",r.Status,"거절 구매");
            row("purchase","count","unprocessed",r.A.PurchaseUnprocessed?.ToString(CultureInfo.InvariantCulture)??"N/A",r.B.PurchaseUnprocessed?.ToString(CultureInfo.InvariantCulture)??"N/A","",r.Status,"차단되어 정의를 평가하지 못했으면 N/A");
            row("purchase","shortage","first",Json(r.A.FirstPurchaseShortage),Json(r.B.FirstPurchaseShortage),"",r.Status,"실제 Insufficient balance 거절 원장만 사용");
            foreach(var g in r.Goals)row("goal",g.Id,g.Kind,g.AStatus+" / "+N(g.AFirstTime),g.BStatus+" / "+N(g.BFirstTime),N(g.DeltaTime),g.Status,g.Reason);
            foreach(var d in r.Differences)row("condition",d.Path,d.Axis,d.A,d.B,"",d.SelectedVariable?"SELECTED":"OTHER","선언된 좁은 정규화 후 의미 조건 차이; 원시는 raw_condition 및 원본 Plan");
            foreach(var d in r.RawDifferences??new List<QAEconomyComparisonDifference>())row("raw_condition",d.Path,d.Axis,d.A,d.B,"","PRESERVED","정규화 전 원시 조건 차이");
            foreach(var d in r.GeneratedActionDifferences??new List<QAEconomyComparisonDifference>())row("generated_output",d.Path,d.Axis,d.A,d.B,"","OUTPUT_DIFFERENCE","정책의 결과 차이; 고정 입력 차이와 별도");
            foreach(var rule in r.ComparisonRules??new List<string>())row("comparison_rule","scope","rule",rule,"","","DECLARED","입력과 원본 지문 불변");
            foreach(var metric in r.PolicyMetrics??new List<QAEconomyComparisonPolicyMetric>())row("policy_metric",metric.Id,metric.Unit,N(metric.Value.A),N(metric.Value.B),N(metric.Value.Delta),metric.Value.Status,metric.Value.Reason);
            foreach(var o in r.Ownership)row("ownership",o.Id,o.Kind,o.AStart+" → "+o.AEnd,o.BStart+" → "+o.BEnd,o.DeltaEnd?.ToString(CultureInfo.InvariantCulture)??"",o.Status,o.Reason);
            foreach(var side in new[]{new {Name="A",Source=r.A},new {Name="B",Source=r.B}})
            {
                var model=side.Source.Result;
                Action<string,string,object> detail=(type,id,value)=>row("detail_"+type,id,side.Name,side.Name=="A"?Json(value):"",side.Name=="B"?Json(value):"","",model.Status,"고정 원본 결과의 값; 비교로 재실행하지 않음");
                detail("plan_identity",model.Plan.ModelId,new {model.Plan.ModelId,model.Plan.Name,model.Plan.Revision,model.Plan.RevisionId,model.Plan.ParentRevisionId,model.Plan.ModelVersion,model.Plan.Purpose,model.Plan.PurposeEvidence,model.Plan.Source,model.Plan.ScenarioSource,model.Plan.SnapshotId,model.Plan.SnapshotFingerprint,model.Plan.StartTime,model.Plan.EndTime,model.Plan.TimeUnit,model.Plan.Boundaries,model.Plan.MaxEvents,model.Plan.MaxWallTimeSeconds,model.Plan.EmitRealTime,model.Plan.RealSecondsPerTimeUnitInputId,model.Plan.InitialOwned,model.Plan.InitialUnlocks,model.Plan.IncludedEventIds});
                foreach(var item in model.Snapshot.Inputs)detail("snapshot_input",item.Id,item);
                foreach(var item in model.Plan.Inputs)detail("plan_input",item.Id,item);
                foreach(var item in model.Snapshot.Currencies)detail("currency_contract",item.Id,item);
                foreach(var item in model.Plan.Starts)detail("start",item.CurrencyId,item);
                foreach(var item in model.Plan.Events)detail("event",item.Id,item);
                foreach(var item in model.Plan.Deliveries)detail("delivery",item.Id,item);
                if(model.Plan.Policies!=null)detail("policy_input",model.Plan.ModelId,model.Plan.Policies);
                if(model.Plan.CoreGrowth!=null){detail("growth_input",model.Plan.ModelId,model.Plan.CoreGrowth);detail("growth_result",model.Plan.ModelId,model.CoreGrowth);}
                if(model.Policy!=null)detail("policy_result",model.Plan.ModelId,model.Policy);
                foreach(var item in model.Plan.Goals)detail("goal_definition",item.Id,item);
                foreach(var item in model.Goals)detail("goal_result",item.Id,item);
                for(int i=0;i<model.Plan.Assumptions.Count;i++)detail("assumption",i.ToString(CultureInfo.InvariantCulture),model.Plan.Assumptions[i]);
                foreach(var item in model.Ledger)detail("ledger",item.ProcessingIndex.ToString(CultureInfo.InvariantCulture),item);
                foreach(var item in model.Readiness?.ExcludedInputs??new List<QAEconomyModelExcludedInput>())detail("excluded",item.InputId,item);
                if(model.Plan.Experiment!=null)
                {
                    var experiment=model.Plan.Experiment;
                    detail("experiment_identity",model.Plan.RevisionId,new {experiment.Version,experiment.Description,experiment.Objective,experiment.HistoricalSnapshot,experiment.BasePlanHash,experiment.SnapshotContentHash,experiment.SnapshotCreatedUtc,experiment.Exclusions});
                    foreach(var item in experiment.Overrides)detail("override",item.InputId,item);
                }
            }
            return s.ToString();
        }
        static string Cell(string text)
        { return QAReportWriter.CsvFull(text); }
        static string Link(string path)
        { return string.IsNullOrEmpty(path)?"":("<a href=\""+H(new Uri(Path.GetFullPath(path)).AbsoluteUri)+"\">"+H(path)+"</a>"); }
    }
}
#endif
