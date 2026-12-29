'use strict';

// The existing AddMoney ledger observes a limited interval and call sites only.
// Restore/profile assignment happens outside that ledger and is never counted as income.
const safeInteger = x => typeof x==='number' && Number.isSafeInteger(x) ? x : null;
const clock = x => typeof x==='number' && Number.isFinite(x) && x>=0 ? x : null;
const safeId = x => typeof x==='string' && /^[A-Za-z0-9_.-]{1,100}$/.test(x) ? x : null;
function safeSum(values) {
  let n=0n;
  for (const x of values) { if (safeInteger(x)===null) return null; n+=BigInt(x); }
  return n <= BigInt(Number.MAX_SAFE_INTEGER) && n >= BigInt(Number.MIN_SAFE_INTEGER) ? Number(n) : null;
}
function decimalRate(amount, seconds) {
  if (amount===null || seconds===null || seconds<=0) return null;
  const rate=amount*60/seconds;
  return Number.isFinite(rate) && Math.abs(rate)<=Number.MAX_SAFE_INTEGER ? Math.round(rate*100)/100 : null;
}
function summarize(report) {
  const ledger=report && report.ledger && typeof report.ledger==='object' ? report.ledger : null;
  if (!ledger || !Array.isArray(ledger.entries)) return {status:'UNAVAILABLE',coverage:'NO_COLLECTED_LEDGER',sourceVerdict:report?.status || null};
  const entries=ledger.entries;
  if (entries.length>10000) throw Error('Ledger exceeds supported bound.');
  const rows=[], categories={tutorialReward:[],coinCollection:[],furnitureSpend:[],recipeSpend:[],staffSpend:[],goldExchange:[],unclassified:[]};
  let continuity=true, math=true, order=true, missing=false, discrepancy=false, previous=safeInteger(ledger.opening), expectedSequence=1, lastClock=-1;
  for (const e of entries) {
    const before=safeInteger(e?.before),after=safeInteger(e?.after),observed=safeInteger(e?.observed),requested=safeInteger(e?.requested),at=clock(e?.processingSeconds);
    if (before===null || after===null || observed===null || requested===null) {math=false;missing=true;}
    else if (BigInt(after)-BigInt(before)!==BigInt(observed) || observed!==requested) {math=false;discrepancy=true;}
    if (previous===null || before===null) {continuity=false;missing=true;} else if (previous!==before) {continuity=false;discrepancy=true;}
    if (safeInteger(e?.sequence)===null || at===null) {order=false;missing=true;}
    else if (e.sequence!==expectedSequence || at<lastClock) {order=false;discrepancy=true;}
    expectedSequence++; if(at!==null)lastClock=at;
    previous=after;
    let category='unclassified';
    if ((e?.source==='TUTORIAL_START_REWARD'||e?.source==='TUTORIAL_COMPLETION_REWARD') && observed!==null && observed>=0) category='tutorialReward';
    else if(e?.source==='COIN_COLLECTION' && observed!==null && observed>=0) category='coinCollection';
    else if(e?.source==='GOLD_EXCHANGE' && observed!==null && observed>0) category='goldExchange';
    else if(e?.source==='FURNITURE_PURCHASE' && observed!==null && observed<=0) category='furnitureSpend';
    else if(e?.source==='RECIPE_PURCHASE' && observed!==null && observed<=0) category='recipeSpend';
    else if(e?.source==='STAFF_UPGRADE' && observed!==null && observed<=0) category='staffSpend';
    categories[category].push(observed);
    rows.push({sequence:safeInteger(e?.sequence),kind:category,source:safeId(e?.source),targetId:safeId(e?.sourceReference),
      ledgerGameSeconds:clock(e?.playSeconds),ledgerWallSeconds:at,before,after,requested,observed});
  }
  const opening=safeInteger(ledger.opening),closing=ledger.closingObserved===true?safeInteger(ledger.closing):null,
    net=ledger.netObserved===true?safeInteger(ledger.observedNet):null,sum=safeSum(rows.map(r=>r.observed));
  const balanced=ledger.closingObserved===true && ledger.netObserved===true && ledger.discontinuity===false && ledger.eventLimitReached===false &&
    opening!==null && closing!==null && net!==null && sum!==null && continuity && math && order &&
    BigInt(closing)-BigInt(opening)===BigInt(sum) && net===sum && previous===closing;
  const anomalous=(discrepancy || ledger.discontinuity===true ||
    (opening!==null && closing!==null && sum!==null && BigInt(closing)-BigInt(opening)!==BigInt(sum)));
  const purchases=rows.filter(r=>r.kind==='furnitureSpend'), first=purchases[0] || null,last=purchases[purchases.length-1] || null;
  const firstAt=first?.ledgerWallSeconds ?? null,lastAt=last?.ledgerWallSeconds ?? null,lastTransactionAt=rows.length ? rows[rows.length-1].ledgerWallSeconds : null;
  const coins=rows.filter(r=>r.kind==='coinCollection');
  const beforeCoins=firstAt===null ? null : safeSum(coins.filter(r=>r.ledgerWallSeconds!==null && r.ledgerWallSeconds<firstAt).map(r=>r.observed));
  const afterCoins=lastAt===null ? null : safeSum(coins.filter(r=>r.ledgerWallSeconds!==null && r.ledgerWallSeconds>lastAt && lastTransactionAt!==null && r.ledgerWallSeconds<=lastTransactionAt).map(r=>r.observed));
  const intervalKnown=balanced && ledger.unknownSourceCount===0 && firstAt!==null && lastAt!==null && lastTransactionAt!==null;
  const observedContent = {};
  for (const e of Array.isArray(report.events)?report.events:[]) {
    const id=safeId(e?.targetId),seconds=clock(e?.playSeconds); if (!id || seconds===null) continue;
    if (!observedContent[id]) observedContent[id]={targetId:id,firstObservedOwnedStageSeconds:null,firstObservedEquippedStageSeconds:null};
    if (String(e.targetOwned).toLowerCase()==='true' && observedContent[id].firstObservedOwnedStageSeconds===null)
      observedContent[id].firstObservedOwnedStageSeconds=seconds;
    if (String(e.targetEquipped).toLowerCase()==='true' && observedContent[id].firstObservedEquippedStageSeconds===null)
      observedContent[id].firstObservedEquippedStageSeconds=seconds;
  }
  return {status:anomalous?'OBSERVED_ARITHMETIC_ANOMALY':balanced?'OBSERVED_ARITHMETIC_MATCH':'INSUFFICIENT',
    sourceVerdict:report?.status || null,ledgerVerdict:ledger.status || null,opening,closing,observedNet:net,
    observedCategories:{tutorialReward:safeSum(categories.tutorialReward),coinCollection:safeSum(categories.coinCollection),
      furnitureSpend:safeSum(categories.furnitureSpend),recipeSpend:categories.recipeSpend.length?safeSum(categories.recipeSpend):null,
      staffSpend:categories.staffSpend.length?safeSum(categories.staffSpend):null,goldExchange:categories.goldExchange.length?safeSum(categories.goldExchange):null,unclassified:safeSum(categories.unclassified)},
    counts:{ledgerEntries:entries.length,unclassified:categories.unclassified.length},
    quality:{continuity,math,order,missingValues:missing,closingObserved:ledger.closingObserved===true,netObserved:ledger.netObserved===true,
      eventLimitReached:ledger.eventLimitReached===true,completeCoverageProven:false},
    observedPurchases:purchases,
    incomeWindows:{basis:'LEDGER_PROCESSING_SECONDS_SINCE_LEDGER_START',
      beforeFirstPurchase:intervalKnown?{startSeconds:0,endSeconds:firstAt,observedCoinCollection:beforeCoins,coinsPerMinute:decimalRate(beforeCoins,firstAt)}:null,
      afterLastPurchase:intervalKnown?{startSeconds:lastAt,endSeconds:lastTransactionAt,observedCoinCollection:afterCoins,coinsPerMinute:decimalRate(afterCoins,lastTransactionAt-lastAt)}:null,
      scope:'Observed hook amounts over explicitly stated partial windows, not a full-session earnings estimate or evidence purchase caused a change.'},
    nextGoalEstimate:null,stallAssessment:'NOT_ENOUGH_EVIDENCE',employeeAndRecipe:'NOT_COLLECTED',
    observedContent:Object.values(observedContent),observationTimeScope:'Stage action time and ledger time use different origins; do not subtract across them.',
    timeline:rows,scope:'Observed AddMoney after restore only; restore assignments, unrelated direct writes and full transaction coverage are not proven.'};
}
function compareRuns(a,b) {
  if (a?.tool!=='qa-offline-analysis-v1' || b?.tool!=='qa-offline-analysis-v1' || !a.growthEconomy || !b.growthEconomy || !a.inputs || !b.inputs || !a.execution || !b.execution)
    throw Error('Both input files must be analyzed growth summaries.');
  if (a.runId===b.runId) throw Error('Choose different runs.');
  const conditions=['policyId','policyVersion','seed','profile','targetId','requestedSeconds','tutorialMode','skipIntro','psychologyMode','psychologyScenario','psychologyRiskMode','psychologyConfigSha256'].map(key=>({key,
    first:a.inputs[key]??null,second:b.inputs[key]??null,status:a.inputs[key]==null||b.inputs[key]==null?'UNKNOWN':a.inputs[key]===b.inputs[key]?'MATCH':'DIFFERENT'}));
  const context=(key,first,second)=>conditions.push({key,first:first??null,second:second??null,
    status:first==null||second==null?'UNKNOWN':JSON.stringify(first)===JSON.stringify(second)?'MATCH':'DIFFERENT'});
  context('catalogSha256',a.inputEvidence?.catalogSha256,b.inputEvidence?.catalogSha256);
  context('startStateAtCapture',a.inputEvidence?.accountAtCapture,b.inputEvidence?.accountAtCapture);
  context('terminationConditions',a.executionOverview?.configuration?.conditionsRequested,b.executionOverview?.configuration?.conditionsRequested);
  context('executionPurpose',a.inputEvidence?.purpose,b.inputEvidence?.purpose);
  context('observedGrowthGameSeconds',a.executionOverview?.timing?.growthIntervalGameSeconds,b.executionOverview?.timing?.growthIntervalGameSeconds);
  context('observedGrowthRealtimeSeconds',a.executionOverview?.timing?.growthRealtimeSeconds,b.executionOverview?.timing?.growthRealtimeSeconds);
  context('testPurchaseOptions',a.inputs?.testPurchaseOptions,b.inputs?.testPurchaseOptions);
  context('initialDiamonds',a.inputs?.observedOpeningDiamonds,b.inputs?.observedOpeningDiamonds);
  context('initialCumulativeVirtualKrw',a.inputs?.observedOpeningCumulativeSpentKrw,b.inputs?.observedOpeningCumulativeSpentKrw);
  context('personaEvaluationRulesVersion',a.personaEvaluation?.recordedRulesVersion??a.personaEvaluation?.rulesVersion,b.personaEvaluation?.recordedRulesVersion??b.personaEvaluation?.rulesVersion);
  context('personaEvaluationRulesSha256',a.personaEvaluation?.recordedRulesSha256??a.personaEvaluation?.rulesSha256,b.personaEvaluation?.recordedRulesSha256??b.personaEvaluation?.rulesSha256);
  const bothCompleted=a.execution.runnerStatus==='COMPLETE' && b.execution.runnerStatus==='COMPLETE';
  const bothArithmetic=a.growthEconomy.status==='OBSERVED_ARITHMETIC_MATCH' && b.growthEconomy.status==='OBSERVED_ARITHMETIC_MATCH';
  const initialGoldEqual=Number.isSafeInteger(a.economy?.opening) && Number.isSafeInteger(b.economy?.opening) && a.economy.opening===b.economy.opening;
  const comparable=conditions.every(c=>c.status==='MATCH') && bothCompleted && bothArithmetic && initialGoldEqual;
  function diff(x,y) {
    if(!Number.isSafeInteger(x) || !Number.isSafeInteger(y)) return null;
    const n=BigInt(y)-BigInt(x);return n<=BigInt(Number.MAX_SAFE_INTEGER)&&n>=BigInt(Number.MIN_SAFE_INTEGER)?Number(n):null;
  }
  const first=a.growthEconomy.observedCategories || {}, second=b.growthEconomy.observedCategories || {};
  const fields=['tutorialReward','coinCollection','goldExchange','furnitureSpend','recipeSpend','staffSpend','unclassified'].map(key=>({key,first:first[key]??null,second:second[key]??null,difference:diff(first[key],second[key])}));
  for(const [key,get]of [['virtualKrw',x=>x.executionOverview?.testPurchase?.spentKrw],['finalDiamonds',x=>x.executionOverview?.testPurchase?.closing?.diamonds],['personaComplianceScore',x=>x.personaEvaluation?.score]])fields.push({key,first:get(a)??null,second:get(b)??null,difference:diff(get(a),get(b))});
  fields.push({key:'closing',first:a.economy?.closing??null,second:b.economy?.closing??null,difference:diff(a.economy?.closing,b.economy?.closing)});
  const catalogItems=summary=>['furniture','food','staff'].flatMap(kind=>(summary.inputEvidence?.catalog?.[kind]||[]).map(x=>({kind,...x})));
  const firstItems=new Map(catalogItems(a).map(x=>[x.kind+':'+x.id,x])),secondItems=new Map(catalogItems(b).map(x=>[x.kind+':'+x.id,x]));
  const inputDifferences=[...new Set([...firstItems.keys(),...secondItems.keys()])].map(key=>{const first=firstItems.get(key),second=secondItems.get(key);return {key,
    first:first?{id:first.id,name:first.name,buyPrice:first.buyPrice,moneyType:first.moneyType,baseSellPrice:first.baseSellPrice??null,sellPricesByLevel:first.sellPricesByLevel??null,upgrades:first.upgrades??null}:null,
    second:second?{id:second.id,name:second.name,buyPrice:second.buyPrice,moneyType:second.moneyType,baseSellPrice:second.baseSellPrice??null,sellPricesByLevel:second.sellPricesByLevel??null,upgrades:second.upgrades??null}:null};}).filter(x=>JSON.stringify(x.first)!==JSON.stringify(x.second));
  return {schemaVersion:1,firstRunId:a.runId,secondRunId:b.runId,
    builds:{first:a.inputs.gameBuildHash??null,second:b.inputs.gameBuildHash??null},conditions,bothCompleted,bothArithmetic,initialGoldEqual,
    status:comparable?'DESCRIPTIVE_ONLY_PARTIAL_CONDITIONS_MATCH':'DESCRIPTIVE_DIFFERENT_OR_UNKNOWN_CONDITIONS',fields,
    numericDifferenceScope:'ARITHMETIC_DIFFERENCE_OF_RECORDED_SAME_UNIT_VALUES_ONLY_NOT_CAUSAL',
    priceInputs:{firstStatus:a.inputEvidence?.status??'NOT_COLLECTED',secondStatus:b.inputEvidence?.status??'NOT_COLLECTED',firstHash:a.inputEvidence?.catalogSha256??null,secondHash:b.inputEvidence?.catalogSha256??null,inputDifferences,
      scope:'Only preserved Player-loaded catalogs; absent old data are unknown, never replaced from current CSV.'},
    sourceVerdicts:{first:a.execution.sourceVerdict??null,second:b.execution.sourceVerdict??null},
    limitations:['Full initial inventory and elapsed observation windows are not proven identical.','Amounts reflect limited observed hooks, not full economy or causal effects.','This comparison does not prove either build is better or that a bug was reproduced.']};
}
module.exports={summarize,compareRuns};
