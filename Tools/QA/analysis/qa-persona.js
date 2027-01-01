'use strict';

// Describes recorded accepted dispatches, not action completions or player intent.
const names={Call:'손님 호출',Guide:'손님 안내',Order:'주문 받기',Serve:'음식 제공',Clean:'테이블 정리',Wash:'설거지',Collect:'코인 수거',OpenGoalShop:'목표 상점 열기',SelectGoal:'목표 가구 선택',BuyGoal:'목표 가구 구매 요청',EquipGoal:'목표 가구 배치 요청',CloseGoalShop:'목표 상점 닫기',
  RecipeOpen:'레시피 화면 열기 요청',RecipeSelect:'레시피 선택 요청',RecipeBuy:'레시피 구매 요청',RecipeClose:'레시피 화면 닫기 요청',
  StaffUpgrade:'직원 성장 요청',StaffEquip:'직원 배치 요청',QuestStaffGrant:'직원 무료 고용 요청',StaffDraw:'직원 뽑기 요청',
  TestPurchase:'테스트 다이아 패키지 구매 요청',ExchangeGold:'다이아·Gold 교환 요청',CloseStartupNotice:'출석 안내 닫기 요청',ConfirmCustomerIntroduction:'손님 소개 확인 요청',
  CameraKitchen:'주방 화면 이동 요청',CameraHall:'홀 화면 이동 요청'};
const recipe=new Set(['RecipeOpen','RecipeSelect','RecipeBuy','RecipeClose']);
const staff=new Set(['StaffUpgrade','StaffEquip','QuestStaffGrant','StaffDraw']);
const payment=new Set(['TestPurchase','ExchangeGold']);
const view=new Set(['CameraKitchen','CameraHall']);
const notice=new Set(['CloseStartupNotice','ConfirmCustomerIntroduction']);
function knownName(action){return Object.hasOwn(names,action)?names[action]:null;}
function labelFor(action){return `${knownName(action)||'이름 미확인'} (${action})`;}
const shop=new Set(['OpenGoalShop','SelectGoal','BuyGoal','EquipGoal','CloseGoalShop']);

const personaLabels={'persona-efficient':'효율 중시','persona-random-buy':'무작위 구매','persona-saver':'저축 중시','persona-spender':'소비 중시','persona-collector':'수집 중시','persona-staff':'직원 중시','persona-active':'활발한 플레이','persona-relaxed':'느긋한 플레이','persona-explorer':'탐색 중시','persona-stress':'반복 탐색'};
const knownPersonas=Object.keys(personaLabels), keyPattern=/^[A-Za-z][A-Za-z0-9_]{0,79}\|[A-Za-z0-9_@.\/:\-]{1,160}$/;
const safeKey=x=>typeof x==='string' && keyPattern.test(x)?x:null;
const safeName=x=>typeof x==='string' && x.length>0 && x.length<=80 && !/[\u0000-\u001f\u007f]/.test(x)?x:null;
const safeNonneg=x=>Number.isSafeInteger(x) && x>=0?x:null;
function parseCounterfactual(d, startSeed, startPolicy, requestPolicy, requestSeed) {
  if (!d || !Number.isSafeInteger(d.seed) || d.seed!==startSeed || d.seed!==requestSeed || !Number.isFinite(d.playSeconds) || d.playSeconds<0 ||
      !Array.isArray(d.offeredKeys) || d.offeredKeys.length<2 || d.offeredKeys.length>64 ||
      !Array.isArray(d.suppressedKeys) || d.suppressedKeys.length>64 ||
      !d.offeredKeys.every(safeKey) || !d.suppressedKeys.every(safeKey) || new Set(d.offeredKeys).size!==d.offeredKeys.length ||
      !Array.isArray(d.personaVirtualChoices) || d.personaVirtualChoices.length!==knownPersonas.length ||
      typeof d.actualPolicy!=='string' || !/^[a-z][a-z0-9-]{0,63}$/.test(d.actualPolicy) || d.actualPolicy!==startPolicy || d.actualPolicy!==requestPolicy ||
      !Number.isFinite(d.processingSeconds) || d.processingSeconds<0) return null;
  const offered=new Set(d.offeredKeys), rejected=new Set(d.suppressedKeys), validKey=x=>safeKey(x) && offered.has(x) && !rejected.has(x);
  if (d.actualSelectedKey!==null && !validKey(d.actualSelectedKey)) return null;
  const seen=new Set(), choices=[];
  for (const v of d.personaVirtualChoices) {
    if (!v || !knownPersonas.includes(v.policyId) || seen.has(v.policyId)) return null;seen.add(v.policyId);
    if (!(v.result==='IMMEDIATE' && validKey(v.immediateKey) && v.frozenAfter3SecondsKey===null) &&
        !(v.result==='FROZEN_AFTER_3_SECONDS' && v.immediateKey===null && validKey(v.frozenAfter3SecondsKey)) &&
        !(v.result==='NO_VIRTUAL_CHOICE' && v.immediateKey===null && v.frozenAfter3SecondsKey===null)) return null;
    choices.push({policyId:v.policyId,label:personaLabels[v.policyId]+' ('+v.policyId+')',immediateKey:v.immediateKey,frozenAfter3SecondsKey:v.frozenAfter3SecondsKey,result:v.result});
  }
  const namesById=Object.create(null);
  for(const collection of ['furnitureOptions','staffUpgradeOptions','staffEquipOptions']) {
    if (!Array.isArray(d[collection]) || d[collection].length>64) return null;
    for(const item of d[collection]) if(item && typeof item.target==='string' && /^[A-Za-z0-9_./:\-]{1,160}$/.test(item.target)) {
      const n=safeName(item.name);if(n)namesById[item.target]=n;
    }
  }
  return {sequence:d.sequence,stageSeconds:d.playSeconds,seed:d.seed,actualPolicy:d.actualPolicy,actualSelectedKey:d.actualSelectedKey,
    offeredKeys:[...d.offeredKeys],suppressedKeys:[...d.suppressedKeys],gold:safeNonneg(d.gold),
    recipePrice:safeNonneg(d.recipePrice),namesById,virtualChoices:choices};
}
function describeChoice(key,namesById) {
  if (key===null) return '기록된 선택 없음';
  const i=key.indexOf('|'), action=key.slice(0,i), id=key.slice(i+1), name=namesById?.[id];
  return labelFor(action)+' · '+(name?name+' ('+id+')':id);
}

function summarize(summary, plan) {
  if (!summary || !plan || summary.runId!==plan.sourceRunId || !Array.isArray(plan.actions)) throw new Error('Mismatched or missing run data');
  const observed = new Map();
  let goalObservation=null;
  const parseBool=x=>typeof x==='boolean'?x:typeof x==='string' && /^(true|false)$/i.test(x)?x.toLowerCase()==='true':null;
  for (const entry of plan.actions) {
    if (!entry || typeof entry.action!=='string' || !/^[A-Za-z][A-Za-z0-9_]{0,79}$/.test(entry.action)) continue;
    const current=observed.get(entry.action)||{action:entry.action,label:labelFor(entry.action),group:shop.has(entry.action)?'SHOP':recipe.has(entry.action)?'RECIPE':staff.has(entry.action)?'STAFF':payment.has(entry.action)?'LOCAL_PAYMENT':view.has(entry.action)?'VIEW':notice.has(entry.action)?'NOTICE':knownName(entry.action)?'BUSINESS':'OTHER',acceptedCount:0,firstObservedStageSeconds:null};
    current.acceptedCount++;
    if (typeof entry.playSeconds==='number' && Number.isFinite(entry.playSeconds) && entry.playSeconds>=0 && (current.firstObservedStageSeconds===null || entry.playSeconds<current.firstObservedStageSeconds)) current.firstObservedStageSeconds=entry.playSeconds;
    observed.set(entry.action,current);
    if (summary.inputs?.targetId && entry.observedContextTargetId===summary.inputs.targetId && typeof entry.playSeconds==='number' && Number.isFinite(entry.playSeconds) && entry.playSeconds>=0) {
      const owned=parseBool(entry.state?.targetOwned),equipped=parseBool(entry.state?.targetEquipped);
      if ((owned!==null || equipped!==null) && (!goalObservation || entry.playSeconds>=goalObservation.stageSeconds))
        goalObservation={targetId:summary.inputs.targetId,stageSeconds:entry.playSeconds,owned,equipped,scope:'State sampled when an action was accepted; not necessarily end-of-run state.'};
    }
  }
  return {schemaVersion:1,tool:'qa-persona-observation-v1',runId:summary.runId,inputs:summary.inputs,sourceVerdict:summary.execution?.sourceVerdict??null,runnerStatus:summary.execution?.runnerStatus??null,
    evidence:{source:summary.actionTrace?.source??'UNAVAILABLE',recordedAcceptedActions:summary.actionTrace?.recordedAcceptedActions??null,parsedActions:plan.actions.length,unparsedAcceptedActions:summary.actionTrace?.unparsedAcceptedActions??null,eventLimitReached:summary.actionTrace?.eventLimitReached??null,planStatus:plan.status??null,
      lastObservedStageSeconds:summary.stream?.lastProgress?.stagePlaySeconds??null,completionOfActions:'NOT_ESTABLISHED',
      observedEffects:summary.stream?.observedEffects??null,effectCoverage:summary.stream?.effectCoverage??null,
      effectScope:'Only explicitly recorded synchronous state observations. Serving started is not eating completed; table empty is not proof of all cleanup or rewards.'},
    actions:[...observed.values()].sort((a,b)=>b.acceptedCount-a.acceptedCount||a.action.localeCompare(b.action)),goalObservation,
    counterfactual:summary.stream?.policyCounterfactual??null,
    scope:'Recorded accepted dispatches only. They do not prove completion, full coverage, intent or a statistically representative player. Stage action clock is not the ledger clock.'};
}
function compare(a,b) {
  if (a?.tool!=='qa-persona-observation-v1'||b?.tool!=='qa-persona-observation-v1') throw new Error('Unsupported persona observations');
  if (!a.runId || !b.runId || a.runId===b.runId) throw new Error('Choose two distinct recorded runs');
  const keys=['gameBuildHash','contentHash','policyVersion','seed','profile','targetId','requestedSeconds','tutorialMode',
    'plannedStopAfterSeconds','preparationLimitSeconds','watchdogSeconds','unityRandomSeedApplied','observedOpeningGold','testPurchaseOptions','observedOpeningDiamonds','observedOpeningCumulativeSpentKrw'];
  const conditions=keys.map(key=>({key,first:a.inputs?.[key]??null,second:b.inputs?.[key]??null,status:a.inputs?.[key]==null||b.inputs?.[key]==null?'UNKNOWN':JSON.stringify(a.inputs[key])===JSON.stringify(b.inputs[key])?'SAME':'DIFFERENT'}));
  const policy={first:a.inputs?.policyId??null,second:b.inputs?.policyId??null};
  const all=new Set([...a.actions.map(x=>x.action),...b.actions.map(x=>x.action)]);
  const actions=[...all].sort().map(action=>({action,label:labelFor(action),first:a.actions.find(x=>x.action===action)?.acceptedCount??0,second:b.actions.find(x=>x.action===action)?.acceptedCount??0}));
  return {schemaVersion:1,tool:'qa-persona-comparison-v1',firstRunId:a.runId,secondRunId:b.runId,policy,conditions,actions,
    recordedConditionSummary:{same:conditions.filter(x=>x.status==='SAME').length,different:conditions.filter(x=>x.status==='DIFFERENT').length,unknown:conditions.filter(x=>x.status==='UNKNOWN').length,
      scope:'Recorded fields only; SAME does not establish a matching initial inventory, observed duration or causal relationship.'},
    evidence:{first:a.evidence??null,second:b.evidence??null,completionOfActions:'NOT_ESTABLISHED'},
    interpretation:'DESCRIPTIVE_ONLY',scope:'Observed accepted dispatch counts only. Missing entries mean no parsed observation, not proof of zero attempts. Matching fields do not prove identical initial state, observation coverage, game behavior or causal differences.'};
}
module.exports={summarize,compare,names,parseCounterfactual,describeChoice};
