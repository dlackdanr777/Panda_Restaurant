'use strict';

// Descriptive observations only. The ledger and Stage clocks have different origins.
const validTime=x=>typeof x==='number' && Number.isFinite(x) && x>=0 ? x : null;
const safeAmount=x=>Number.isSafeInteger(x)?x:null;
const LIMIT=1440;
function sum(a) {
  let n=0n;
  for (const x of a) { if(safeAmount(x)===null)return null; n+=BigInt(x); }
  return n<=BigInt(Number.MAX_SAFE_INTEGER)&&n>=BigInt(Number.MIN_SAFE_INTEGER)?Number(n):null;
}
function summarize(summary,plan,economy) {
  const rows=Array.isArray(economy?.timeline)?economy.timeline:null;
  const actions=Array.isArray(plan?.actions)?plan.actions:null;
  const times=rows?.map(x=>validTime(x.ledgerWallSeconds)).filter(x=>x!==null)??[];
  const max=times.length?Math.max(...times):null;
  const bins=[];
  if(max!==null) {
    const count=Math.min(LIMIT,Math.floor(max/60)+1);
    for(let i=0;i<count;i++)bins.push({minute:i+1,startSeconds:i*60,endSeconds:(i+1)*60,
      observedThroughSeconds:Math.min((i+1)*60,max),coinObservations:0,observedCoinAmount:0,
      purchaseObservations:0,observedPurchaseDelta:0});
    const coins=Array.from({length:count},()=>[]),spend=Array.from({length:count},()=>[]);
    for(const row of rows) {
      const t=validTime(row?.ledgerWallSeconds); if(t===null)continue;
      const i=Math.floor(t/60); if(i>=count)continue;
      if(row.kind==='coinCollection'){bins[i].coinObservations++;coins[i].push(row.observed);}
      if(row.kind==='furnitureSpend'||row.kind==='recipeSpend'){bins[i].purchaseObservations++;spend[i].push(row.observed);}
    }
    for(let i=0;i<count;i++) { bins[i].observedCoinAmount=sum(coins[i]);bins[i].observedPurchaseDelta=sum(spend[i]); }
  }
  const timed=actions?.filter(a=>validTime(a?.playSeconds)!==null)??[];
  const monotonic=!!actions && timed.length===actions.length && timed.every((a,i)=>i===0||a.playSeconds>=timed[i-1].playSeconds);
  const parsedAll=summary?.actionTrace?.unparsedAcceptedActions===0;
  const last=monotonic && parsedAll && timed.length?timed[timed.length-1]:null;
  const horizon=validTime(summary?.stream?.lastProgress?.stagePlaySeconds);
  const gap=last && horizon!==null && horizon>=last.playSeconds ? horizon-last.playSeconds:null;
  return {schemaVersion:1,tool:'qa-minute-timeline-v1',runId:summary?.runId??null,
    sourceVerdict:summary?.execution?.sourceVerdict??null,
    ledger:{available:!!rows,clock:'LEDGER_PROCESSING_SECONDS_SINCE_LEDGER_START',lastTransactionSeconds:max,
      incompleteClockRows:rows?rows.length-times.length:null,binLimitReached:max!==null&&Math.floor(max/60)>=LIMIT,
      coverage:'RECORDED_HOOKS_ONLY',minutes:bins,
      purchases:rows?rows.filter(r=>r.kind==='furnitureSpend'||r.kind==='recipeSpend').map(r=>({sequence:r.sequence,category:r.kind,targetId:r.targetId,
        ledgerSeconds:validTime(r.ledgerWallSeconds),observedDelta:safeAmount(r.observed),after:safeAmount(r.after)})):null},
    stage:{clock:'STAGE_PLAY_SECONDS_SINCE_BRIDGE_START',actionSource:summary?.actionTrace?.source??null,
      traceStatus:plan?.status??null,unparsedAcceptedActions:summary?.actionTrace?.unparsedAcceptedActions??null,
      untimedOrNonmonotonic:actions?!monotonic:null,
      lastAcceptedAction:last?{action:last.action,targetId:last.targetId,stageSeconds:last.playSeconds}:null,
      lastSampleStageSeconds:horizon,lastAcceptedToLastSampleSeconds:gap},
    scope:'Observed records only. A zero count means no recorded observation, not proof no collection. Last accepted dispatch is not completion; no claim of stagnation, enjoyment or dropout. Do not align ledger and Stage clocks.'};
}
module.exports={summarize};
