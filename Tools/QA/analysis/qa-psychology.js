'use strict';

// Planning hypotheses over recorded ledger events. No gameplay or payments are performed.
const crypto = require('crypto');
const clamp = x => Math.max(0, Math.min(100, x));
const round = x => Math.round(x * 100) / 100;
const finite = (v, lo, hi, name) => {
  if (typeof v !== 'number' || !Number.isFinite(v) || v < lo || v > hi) throw Error('Invalid configuration: ' + name);
  return v;
};
const KEYS = ['fun', 'achievement', 'expectation', 'attachment', 'frustration', 'fatigue', 'boredom'];
const KINDS = ['tutorialReward', 'coinCollection', 'furnitureSpend', 'recipeSpend'];
const digest = value => crypto.createHash('sha256').update(JSON.stringify(value)).digest('hex');
const defaultConfig = require('./qa-psychology-default.json');

// Earlier configuration files omit these fields. Their defaults remain data, not source constants.
function normalizeConfig(c) {
  if (!c || typeof c !== 'object' || !c.collection || typeof c.collection !== 'object') throw Error('Incomplete psychology configuration');
  return {...c,
    collection:{...c.collection,middleTrait:c.collection.middleTrait===undefined?defaultConfig.collection.middleTrait:c.collection.middleTrait},
    dropoutModel:c.dropoutModel===undefined?{...defaultConfig.dropoutModel}:c.dropoutModel,
    paymentModel:c.paymentModel===undefined?{...defaultConfig.paymentModel}:c.paymentModel};
}

function validate(c) {
  if (!c || typeof c !== 'object' || !c.baseline || !c.player || !c.modes || !c.eventEffects || !c.minutes || !c.collection || !c.dropout || !c.dropoutModel || !c.paymentModel) throw Error('Incomplete psychology configuration');
  for (const k of KEYS) finite(c.baseline[k], 0, 100, 'baseline.' + k);
  for (const k of ['collection', 'patience', 'spending']) finite(c.player[k], 0, 100, 'player.' + k);
  finite(c.player.virtualBudget, 0, 1e9, 'player.virtualBudget');
  if (typeof c.player.freeOnly !== 'boolean' || typeof c.collection.linkEnabled !== 'boolean') throw Error('Invalid boolean configuration');
  for (const k of ['conservative','base','positive']) finite(c.modes[k], 0, 10, 'modes.' + k);
  finite(c.repeatDiminishing, 0, 10, 'repeatDiminishing');
  for (const k of ['fatigueGrowth','boredomGrowth','frustrationGrowth','recoveryPerObservedReward']) finite(c.minutes[k], 0, 100, 'minutes.'+k);
  for (const k of ['low','balanced','high']) for (const p of ['base','increase']) finite(c.collection[k]?.[p], 0, 100, 'collection.'+k+'.'+p);
  finite(c.collection.middleTrait, 0.01, 99.99, 'collection.middleTrait');
  for (const k of KINDS) for (const [name, value] of Object.entries(c.eventEffects[k] || {})) {
    if (!KEYS.includes(name)) throw Error('Unknown event effect ' + name);
    finite(value, -100, 100, 'eventEffects.' + k + '.' + name);
  }
  finite(c.dropout.threshold, 0, 100, 'dropout.threshold');
  finite(c.dropout.sustainSeconds, 1, 86400, 'dropout.sustainSeconds');
  finite(c.dropout.maxEvidenceGapSeconds, 1, 86400, 'dropout.maxEvidenceGapSeconds');
  finite(c.dropoutModel.bias, -1000, 1000, 'dropoutModel.bias');
  for (const k of ['frustration','fatigue','boredom','fun','achievement','expectation','attachment','collection','patience']) finite(c.dropoutModel[k], -10, 10, 'dropoutModel.'+k);
  for (const k of ['funWeight','attachmentWeight','collectionBase','collectionAffinityWeight','convenienceFrustrationWeight','convenienceWaitWeight']) finite(c.paymentModel[k], 0, 10, 'paymentModel.'+k);
  finite(c.paymentModel.waitScaleMinutes, 0.01, 1e6, 'paymentModel.waitScaleMinutes');
  if (c.offer !== null) {
    if (!c.offer || typeof c.offer !== 'object' || typeof c.offer.exists !== 'boolean' || typeof c.offer.freeAlternativeKnown !== 'boolean') throw Error('Invalid hypothetical offer');
    finite(c.offer.price, 0, 1e9, 'offer.price');
    if (c.offer.freeAlternativeKnown) finite(c.offer.freeWaitMinutes, 0, 1e6, 'offer.freeWaitMinutes');
  }
}

function collectionFor(state, c) {
  const t=c.player.collection, middle=c.collection.middleTrait, a=t<=middle?c.collection.low:c.collection.balanced, b=t<=middle?c.collection.balanced:c.collection.high, f=t<=middle?t/middle:(t-middle)/(100-middle);
  const base=a.base+(b.base-a.base)*f, amp=a.increase+(b.increase-a.increase)*f;
  const x=c.collection.linkEnabled?state.fun/100:c.baseline.fun/100, smooth=3*x*x-2*x*x*x;
  return clamp(base+amp*smooth);
}

function interest(state, collection, c) {
  const missing=[];
  if (!c.offer) missing.push('offer_not_provided');
  else if (!c.offer.freeAlternativeKnown) missing.push('free_alternative_unknown');
  if (c.player.freeOnly) return {status:'FREE_ONLY',growth:null,collection:null,convenience:null,missing};
  if (missing.length) return {status:'INCONCLUSIVE',growth:null,collection:null,convenience:null,missing};
  if (!c.offer.exists) return {status:'NO_HYPOTHETICAL_OFFER',growth:null,collection:null,convenience:null,missing:[]};
  if (c.offer.price>c.player.virtualBudget) return {status:'INSUFFICIENT_VIRTUAL_BUDGET',growth:null,collection:null,convenience:null,missing:[]};
  const p=c.paymentModel, affinity=(state.fun*p.funWeight+state.attachment*p.attachmentWeight)/100, inclination=c.player.spending/100, wait=Math.min(1,c.offer.freeWaitMinutes/p.waitScaleMinutes);
  return {status:'HYPOTHETICAL_ONLY',growth:round(clamp(100*affinity*inclination*wait)),
    collection:round(clamp(collection*inclination*(p.collectionBase+p.collectionAffinityWeight*affinity))), convenience:round(clamp((state.frustration*p.convenienceFrustrationWeight+100*wait*p.convenienceWaitWeight)*inclination)),missing:[]};
}

function analyze(summary, economy, config, options={}) {
  config=normalizeConfig(config);
  validate(config);
  if (!summary || typeof summary.runId !== 'string' || !summary.runId || !economy || typeof economy !== 'object') throw Error('Missing analyzed run or economy');
  const ledgerCollected=Array.isArray(economy.timeline);
  if (!ledgerCollected && economy.status!=='UNAVAILABLE') throw Error('Missing ledger timeline');
  const sourceRows=ledgerCollected?economy.timeline:[];
  if (sourceRows.length > 10000) throw Error('Timeline too large');
  if (options.riskMode && !['continue','stop-at-threshold'].includes(options.riskMode)) throw Error('Unknown risk mode');
  const mode=options.mode||'base', factor=config.modes[mode];
  if (!['conservative','base','positive'].includes(mode)) throw Error('Unknown model mode');
  const seen=new Map(), rows=[]; let dropped=0, duplicate=0, last=-1;
  for (const row of sourceRows) {
    if (!row || ![...KINDS,'unclassified'].includes(row.kind) || !Number.isSafeInteger(row.sequence) || row.sequence<=0 || typeof row.ledgerWallSeconds!=='number' || !Number.isFinite(row.ledgerWallSeconds) || row.ledgerWallSeconds<0 || !Number.isSafeInteger(row.observed)) { dropped++;continue; }
    const signature=JSON.stringify([row.kind,row.source,row.targetId,row.ledgerWallSeconds,row.before,row.after,row.observed]);
    if (seen.has(row.sequence)) { if(seen.get(row.sequence)!==signature) throw Error('Conflicting duplicate ledger sequence'); duplicate++;continue; }
    if (row.ledgerWallSeconds<last) throw Error('Nonmonotonic ledger clock');
    seen.set(row.sequence,signature); last=row.ledgerWallSeconds; rows.push(row);
  }
  const state={...config.baseline}, repetitions={}, timeline=[], measured=[], risk=[];
  let prior=0, riskSince=null, previousSample=null, sustainedAt=null;
  for (const row of rows) {
    const elapsed=(row.ledgerWallSeconds-prior)/60; prior=row.ledgerWallSeconds;
    state.fatigue=clamp(state.fatigue+elapsed*config.minutes.fatigueGrowth);
    state.boredom=clamp(state.boredom+elapsed*config.minutes.boredomGrowth);
    state.frustration=clamp(state.frustration+elapsed*config.minutes.frustrationGrowth);
    // Every sequence contributes once; repeating a category has diminishing modeled impact.
    const count=(repetitions[row.kind]||0)+1; repetitions[row.kind]=count;
    const effect=config.eventEffects[row.kind] || {}, scale=factor/(1+(count-1)*config.repeatDiminishing);
    for (const [key,value] of Object.entries(effect)) state[key]=clamp(state[key]+value*scale);
    if (row.kind==='coinCollection' || row.kind==='tutorialReward') state.boredom=clamp(state.boredom-config.minutes.recoveryPerObservedReward*scale);
    const collection=collectionFor(state,config);
    // This is a partial model: no claim is made that game growth or gaps were fully observed.
    const w=config.dropoutModel;
    const rawRisk=clamp(w.bias+w.frustration*state.frustration+w.fatigue*state.fatigue+w.boredom*state.boredom+w.fun*state.fun+w.achievement*state.achievement+w.expectation*state.expectation+w.attachment*state.attachment+w.collection*collection+w.patience*config.player.patience);
    if (rawRisk>=config.dropout.threshold) {
      if (riskSince===null || previousSample===null || row.ledgerWallSeconds-previousSample>config.dropout.maxEvidenceGapSeconds) riskSince=row.ledgerWallSeconds;
      if (sustainedAt===null && row.ledgerWallSeconds-riskSince>=config.dropout.sustainSeconds) sustainedAt=row.ledgerWallSeconds;
    } else riskSince=null;
    previousSample=row.ledgerWallSeconds;
    const values=Object.fromEntries(KEYS.map(k=>[k,round(state[k])]));
    const model={...values,collection:round(collection),dropoutRiskPartial:round(rawRisk),paymentInterest:interest(state,collection,config)};
    const observation={sequence:row.sequence,ledgerSeconds:row.ledgerWallSeconds,kind:row.kind,targetId:row.targetId??null,observedGoldDelta:row.observed,observedGoldAfter:Number.isSafeInteger(row.after)?row.after:null};
    measured.push(observation); timeline.push({sequence:row.sequence,ledgerSeconds:row.ledgerWallSeconds,model}); risk.push(round(rawRisk));
  }
  const eligible=options.riskMode==='stop-at-threshold' && sustainedAt!==null;
  const effectiveCount=eligible?timeline.findIndex(x=>x.ledgerSeconds===sustainedAt)+1:timeline.length;
  return {schemaVersion:1,tool:'qa-psychology-hypothesis-v1',runId:summary.runId,sourceVerdict:summary.execution?.sourceVerdict??null,
    inputs:summary.inputs??null,modelConfigHash:digest(config),mode,
    behaviorApplied:summary.runtimePsychology?.behaviorApplied===true,posthocBehaviorApplied:false,
    runtimeBehaviorApplied:summary.runtimePsychology?.behaviorApplied??null,
    runtime:summary.runtimePsychology??{status:'NOT_RECORDED',behaviorApplied:null,scope:'실행 중 심리 적용 관측이 없는 과거 기록. 사후 계산으로 실제 행동 적용을 추정하지 않음.'},
    linkEnabled:config.collection.linkEnabled,
    observation:{clock:'LEDGER_PROCESSING_SECONDS_SINCE_LEDGER_START',coverage:ledgerCollected?'RECORDED_LEDGER_HOOKS_ONLY':'LEDGER_NOT_COLLECTED',acceptedEvents:rows.length,duplicateEventsIgnored:duplicate,invalidEventsSkipped:dropped,
      missingSignals:['complete_growth_rate','confirmed_content_acquisition','goals_and_waits','actual_human_emotions','actual_purchases_and_revenue'],events:measured},
    estimate:{status:rows.length?'PARTIAL_HYPOTHESIS':'INCONCLUSIVE_NO_OBSERVATIONS',timeline,
      dropout:{status:sustainedAt===null?'NOT_OBSERVED_UNDER_MODEL':'MODEL_THRESHOLD_AT_SAMPLED_EVENTS',sustainedAtSeconds:sustainedAt,
        continuity:'Assumed between samples within configured gap; continuous state was not observed.',observationMode:options.riskMode==='stop-at-threshold'?'MODEL_STOP_ONLY':'CONTINUE_FOR_RECOVERY',modeledActivityEndSeconds:eligible?sustainedAt:null,retentionEligiblePoints:effectiveCount,actualProgramStopped:false},
      limitations:['모든 점수와 변화량은 기획 가설이며 실제 이용자 측정이 아닙니다.','Gold 차감은 구매 완료나 보유 획득 증명이 아닙니다.','원장 누락 및 관측 사이 상태는 알 수 없습니다.','경과 시간에 따른 피로·지루함은 실제 대기 관측이 아니라 모델 가정입니다.','성장 속도 등 결측으로 이탈 지수는 부분 추정입니다.','실제 결제·광고·행동 변경은 수행하지 않습니다.']}};
}
module.exports={analyze,validate,collectionFor,normalizeConfig};
