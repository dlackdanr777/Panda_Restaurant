'use strict';

// An independent, versioned evaluator. Policy-produced ranking scores are never
// read here. Historical missing evidence is not backfilled from current inputs.
const fs=require('node:fs'),crypto=require('node:crypto'),path=require('node:path');
const ruleFile=path.join(__dirname,'qa-evaluation-rules.json');
const ruleBytes=fs.readFileSync(ruleFile),rules=JSON.parse(ruleBytes.toString('utf8'));
const rulesSha256=crypto.createHash('sha256').update(ruleBytes).digest('hex');
const finite=x=>typeof x==='number'&&Number.isFinite(x)?x:null;
const nonnegative=x=>finite(x)!==null&&x>=0?x:null;
const object=x=>x&&typeof x==='object'&&!Array.isArray(x)?x:null;
const string=x=>typeof x==='string'&&x.length<=500?x:null;
const labels={ASSESSED:'평가함',PARTIAL:'일부 평가',NO_OPPORTUNITY:'유효 기회 없음',DATA_MISSING:'핵심 기록 부족',NOT_APPLICABLE:'이번 성향 아님',SATISFIED:'기준 충족',VIOLATED:'기준 위반',EXCLUDED:'의무·통제 행동 제외'};
const investmentActions=new Set(['OpenGoalShop','RecipeOpen','StaffUpgrade','QuestStaffGrant','StaffEquip','StaffDraw','ExchangeGold','BuyVipFurniture']);
const staffActions=new Set(['StaffUpgrade','QuestStaffGrant','StaffEquip','StaffDraw']);
const mandatoryActions=new Set(['ConfirmCustomerIntroduction','CloseStartupNotice','SelectGoal','BuyGoal','EquipGoal','CloseGoalShop','RecipeSelect','RecipeBuy','RecipeClose']);
const decisionKey=x=>typeof x==='string'&&x.length>2&&x.length<=250&&x.includes('|')?x:null;
const safeArray=x=>Array.isArray(x)?x:[];
function missing(reason){return {status:'DATA_MISSING',reason,points:null,maximumPoints:1};}
function noOpportunity(reason){return {status:'NO_OPPORTUNITY',reason,points:null,maximumPoints:0};}
function verdict(ok,reason){return {status:ok?'SATISFIED':'VIOLATED',reason,points:ok?1:0,maximumPoints:1};}
function candidate(raw){
  if(!object(raw)||!decisionKey(raw.key)||typeof raw.action!=='string'||raw.eligible!==true)return null;
  return {...raw,price:nonnegative(raw.price),effectValue:finite(raw.effectValue),currency:string(raw.currency),effectUnit:string(raw.effectUnit)};
}
function assess(policy,o){
  const candidates=safeArray(o.candidates).map(candidate).filter(Boolean),selected=o.selectedKey===null?null:candidates.find(x=>x.key===o.selectedKey);
  if(o.decisionClass==='MANDATORY'||o.decisionClass==='CONTROLLED'||selected?.controlled===true||mandatoryActions.has(selected?.action))
    return {status:'EXCLUDED',reason:'초기화·탐색 필수 단계·통제 강제 행동은 성향 선택 점수에서 제외합니다.',points:null,maximumPoints:0};
  if(o.decisionClass!=='OPTIONAL')return missing('선택적 행동인지 의무·통제 행동인지 당시 구분이 없습니다.');
  if(o.candidateListIncomplete===true||!Array.isArray(o.candidates)||o.candidates.length>128||candidates.length!==o.candidates.length||new Set(candidates.map(x=>x.key)).size!==candidates.length)
    return missing('실제 적격 후보 목록이 누락됐거나 식별·적격성 자료가 불완전합니다.');
  if(o.selectedKey!==null&&!selected)return missing('선택 키가 당시 적격 후보와 연결되지 않습니다.');
  if(o.blockedByModal===true||o.cooldownActive===true||o.mandatoryWait===true)return noOpportunity('모달·쿨다운·필수 대기 구간입니다.');
  const investments=candidates.filter(x=>!x.placementOnly&&x.ownedAtOffer!==true&&(investmentActions.has(x.action)||x.investment===true)),gold=nonnegative(o.gold),reserve=nonnegative(o.reserveGold);
  const affordable=x=>x.currency==='Gold'&&gold!==null&&reserve!==null&&x.price!==null&&gold-x.price>=reserve;
  const pending=()=>missing('선언된 반응 대기 상태이며 이 기회의 최종 선택·접수가 기록되지 않았습니다. 사용자 중지나 실행 종료가 원인이라고 단정하지 않습니다.');
  switch(policy){
    case 'persona-efficient':{
      const known=investments.filter(x=>x.price!==null&&x.effectValue!==null&&x.effectValue>0&&x.effectUnit&&x.currency);
      const comparable=known.filter(x=>known.some(y=>y.key!==x.key&&y.currency===x.currency&&y.effectUnit===x.effectUnit));
      if(!comparable.length)return investments.length>=2&&known.length<investments.length?missing('투자 대안의 실제 가격·증분 효과·단위가 일부 미수집입니다.'):noOpportunity('동일 재화·효과 단위의 양수 증분 투자 대안이 둘 미만입니다.');
      if(o.choicePending===true)return pending();
      if(!selected||!comparable.some(x=>x.key===selected.key))return noOpportunity('이번 판단은 비교 가능한 투자 선택이 아닙니다. 다른 종류의 의무·영업 판단과 효율을 환산하지 않습니다.');
      const peers=comparable.filter(x=>x.currency===selected.currency&&x.effectUnit===selected.effectUnit);
      const better=peers.some(x=>x.price===0&&selected.price>0||x.price>0&&selected.price>0&&x.effectValue*selected.price>selected.effectValue*x.price);
      return verdict(!better,'같은 '+selected.currency+'·'+selected.effectUnit+' 대안 '+peers.length+'개에서 가격 대비 증분 효과를 대조했습니다. 무료·동점은 명시 기준을 적용했습니다.');
    }
    case 'persona-random-buy':{
      if(investments.length<2)return noOpportunity('선택 가능한 투자 대안이 둘 미만입니다.');
      if(o.choicePending===true)return pending();
      const p=object(o.randomProof);
      if(p?.rule==='SEEDED_FNV_VARIATION_V1'){
        const proofKeys=safeArray(p.candidateKeys),variations=object(p.variationsByKey);
        if(!Number.isInteger(p.seed)||!Number.isInteger(p.choiceSalt)||!Number.isInteger(p.exploration)||p.exploration<0||p.exploration>100||!variations||!proofKeys.length||new Set(proofKeys).size!==proofKeys.length||proofKeys.some(k=>!candidates.some(x=>x.key===k)))return missing('시드·선언 후보 집합·FNV 변동의 원시 증거가 불완전합니다.');
        let state=(p.seed^0x8a45f21d)>>>0;if(state===0)state=0x6d2b79f5;
        const draws=[];for(let i=0;i<11;i++){state^=state<<13;state^=state>>>17;state^=state<<5;state>>>=0;draws.push(state);}
        const expectedExploration=Math.max(0,Math.min(100,85+(draws[6]%11)-5));
        const variation=key=>{let h=(2166136261^draws[10])>>>0;for(let i=0;i<key.length;i++){h^=key.charCodeAt(i);h=Math.imul(h,16777619)>>>0;}return h%(1+Math.floor(expectedExploration/5));};
        if(typeof p.appliedToSelection!=='boolean'||!decisionKey(p.selectedKey))return missing('원시 변동이 실제 선택 입력으로 사용됐다는 연결이 미수집입니다.');
        return verdict(p.choiceSalt>>>0===draws[10]&&p.exploration===expectedExploration&&proofKeys.every(k=>Number.isInteger(variations[k])&&variations[k]===variation(k))&&p.appliedToSelection===true&&p.selectedKey===o.selectedKey&&proofKeys.includes(o.selectedKey),'시드에서 10개 특성 추출과 choiceSalt·후보별 FNV 변동을 독립 재계산하고 실제 선택 연결을 대조했습니다. 균등 추첨·장기 분포·정책 최종 점수 검증은 아닙니다.');
      }
      if(!p||p.rule!=='UNIFORM_XORSHIFT32_SORTED_KEYS_V1'||!Number.isInteger(p.stateBefore)||!Number.isInteger(p.rawDraw)||!Array.isArray(p.candidateKeys))return missing('선언된 추첨 규칙·원시 난수·후보 집합 증거가 없습니다. 적격 선택만으로 무작위성을 인정하지 않습니다.');
      const keys=investments.map(x=>x.key).sort();if(JSON.stringify(keys)!==JSON.stringify(p.candidateKeys))return missing('추첨 후보 집합이 실제 투자 후보와 일치하지 않습니다.');
      let value=p.stateBefore>>>0;value^=value<<13;value^=value>>>17;value^=value<<5;value>>>=0;
      return verdict(value===(p.rawDraw>>>0)&&o.selectedKey===keys[value%keys.length],'선언된 xorshift32 원시 추첨과 정렬 후보 인덱스를 독립 계산했습니다. 장기 분포 검증은 아닙니다.');
    }
    case 'persona-saver':{
      if(o.waitAllowed!==true||!investments.some(x=>x.price!==null&&x.price>0))return noOpportunity('선택적 지출과 대기가 동시에 있는 기회가 아닙니다.');
      if(gold===null||reserve===null||investments.some(x=>x.currency==='Gold'&&x.price===null))return missing('보유금·하한·실제 가격이 미수집입니다.');
      if(o.choicePending===true)return pending();
      if(!selected)return verdict(true,'선택적 지출 대신 명시적으로 대기했습니다. 최종 잔액으로 대체한 평가는 아닙니다.');
      if(selected.currency!=='Gold'||selected.price===null)return missing('선택한 지출의 Gold 기준 원가가 없습니다. 다른 재화는 환산하지 않습니다.');
      return verdict(gold-selected.price>=reserve,'선택 전 '+gold+'G − 실제 비용 '+selected.price+'G와 선언 하한 '+reserve+'G를 대조했습니다.');
    }
    case 'persona-spender':{
      if(o.waitAllowed!==true||!investments.length)return noOpportunity('투자와 대기를 함께 선택하는 기회가 아닙니다.');
      if(gold===null||reserve===null)return missing('보유금·하한이 미수집입니다.');
      const valid=investments.filter(affordable);if(!valid.length)return investments.some(x=>x.currency==='Gold'&&x.price===null)?missing('투자 가격이 미수집입니다.'):noOpportunity('하한을 지키며 살 수 있는 적격 Gold 투자가 없습니다.');
      if(o.choicePending===true)return pending();
      return verdict(!!selected&&valid.some(x=>x.key===selected.key),'하한을 지키는 적격 투자 '+valid.length+'개 중 투자 기회를 이용했는지 확인했습니다. 지출액 크기는 가산하지 않습니다.');
    }
    case 'persona-collector':{
      const furniture=investments.filter(x=>x.action==='OpenGoalShop'||x.collectionCandidate===true);
      if(furniture.some(x=>typeof x.isNewSet!=='boolean'))return missing('실제 상품의 기존·새 세트 보유 구분이 미수집입니다.');
      if(!furniture.some(x=>x.isNewSet===true)||!furniture.some(x=>x.isNewSet===false))return noOpportunity('새 범주와 기존 범주의 적격 상품이 동시에 있지 않습니다.');
      if(o.choicePending===true)return pending();
      return verdict(!!selected&&selected.isNewSet===true,'동시 후보에서 미보유 세트·범주 우선 기준을 대조했습니다. 다른 성향과의 선택 차이·인과효과는 별개입니다.');
    }
    case 'persona-staff':{
      const staff=investments.filter(x=>staffActions.has(x.action)||x.staffAction===true),other=investments.filter(x=>!staff.includes(x));
      if(!staff.length||!other.length)return noOpportunity('실제 직원 행동과 다른 투자가 함께 가능한 기회가 아닙니다.');
      if(o.choicePending===true)return pending();
      return verdict(!!selected&&staff.some(x=>x.key===selected.key),'직원 행동 '+staff.map(x=>x.action+(x.price===0?'(무료)':x.price!==null?'(유료)':'(가격 미수집)')).join(', ')+'과 다른 적격 투자를 비교했습니다.');
    }
    case 'persona-active':case 'persona-relaxed':{
      if(!candidates.length)return noOpportunity('적격 행동이 없습니다.');
      if(o.choicePending===true)return pending();
      if(o.timeBasis!==rules.timeBasis||nonnegative(o.firstObservedSeconds)===null||nonnegative(o.acceptedSeconds)===null||nonnegative(o.declaredDelaySeconds)===null||typeof o.accepted!=='boolean')return missing('동일 처리 시계의 최초 기회·선언 지연·접수 시각이 미수집입니다.');
      const reaction=o.acceptedSeconds-o.firstObservedSeconds,delay=o.declaredDelaySeconds;
      if(reaction<0)return missing('반응 시계가 역행했습니다.');
      const inTime=o.accepted===true&&reaction<=delay+rules.reactionToleranceSeconds;
      return verdict(policy==='persona-active'?inTime:inTime&&reaction>=Math.max(0,delay-rules.reactionToleranceSeconds),(policy==='persona-active'?'기회부터 접수까지 ':'유한 대기 후 접수까지 ')+reaction.toFixed(3)+'초, 선언 '+delay+'초, 허용 오차 '+rules.reactionToleranceSeconds+'초를 대조했습니다.');
    }
    case 'persona-explorer':{
      if(!Array.isArray(o.attemptedActionKinds))return missing('이전에 실제 접수된 행동 종류가 미수집입니다.');
      const tried=new Set(o.attemptedActionKinds),fresh=candidates.filter(x=>!tried.has(x.action));
      if(!fresh.length||!candidates.some(x=>tried.has(x.action)))return noOpportunity('미시도 종류와 이미 접수한 종류가 함께 있지 않습니다.');
      if(o.choicePending===true)return pending();
      return verdict(!!selected&&!tried.has(selected.action),'상품 ID 대신 실제 행동 종류의 신규 여부를 비교했습니다.');
    }
    case 'persona-stress':{
      if(!string(o.lastAcceptedAction))return noOpportunity('직전 접수 행동이 없습니다.');
      const repeat=candidates.filter(x=>x.action===o.lastAcceptedAction);
      if(!repeat.length||!candidates.some(x=>x.action!==o.lastAcceptedAction))return noOpportunity('직전 행동이 다시 적격인 상태와 다른 종류 대안이 함께 있지 않습니다.');
      if(o.reeligibleAfterAccepted!==true)return missing('직전 접수 후 다시 적격이 된 실제 기회라는 연결이 없습니다.');
      if(o.choicePending===true)return pending();
      return verdict(!!selected&&selected.action===o.lastAcceptedAction,'다시 적격인 직전 행동과 다른 대안 사이의 반복 선택입니다. 요청 접수와 실제 상태 변화는 별도입니다.');
    }
    default:return missing('지원하지 않는 성향 평가 계약입니다.');
  }
}
function evaluate({request={},report={},evidence=null,runId,inputEvidence=null}={}){
  const policy=string(request.policyId)||string(report.policyId),rule=rules.rules.find(x=>x.policyId===policy);
  const result={schemaVersion:1,tool:'qa-independent-persona-evaluation-v1',runId,policyId:policy,analyzerRulesVersion:rules.version,analyzerRulesSha256:rulesSha256,rulesVersion:null,rulesSha256:null,criterion:null,status:'DATA_MISSING',score:null,points:0,maximumPoints:0,judgedOpportunities:0,validOpportunities:null,excludedOpportunities:0,noOpportunityRecords:0,missingOpportunities:0,duplicateObservationsIgnored:0,invalidRecords:0,completeEvidence:false,completedEffects:0,failedEffects:0,effectUnknown:0,completionRate:null,rows:[],scope:rules.scope,reason:'실행 전에 고정한 평가 규칙과 실제 선택 기회 기록이 미수집입니다.'};
  const captured=inputEvidence?.personaEvaluationRules;
  result.recordedRulesVersion=object(evidence)&&evidence.runId===runId?string(evidence.rulesVersion):null;
  result.recordedRulesSha256=object(evidence)&&evidence.runId===runId&&/^[a-f0-9]{64}$/.test(evidence.rulesSha256||'')?evidence.rulesSha256:null;
  if(!rule)return {...result,reason:'해당 성향의 독립 평가 계약이 없습니다.'};
  if(!object(evidence)||evidence.schemaVersion!==1||evidence.runId!==runId||evidence.policyId!==policy||evidence.rulesVersion!==rules.version||evidence.rulesSha256!==rulesSha256||evidence.capturedBeforePlay!==true||!Array.isArray(evidence.opportunities)||evidence.opportunities.length>rules.maximumOpportunities)
    return result;
  if(captured&&(captured.version!==rules.version||captured.sha256!==rulesSha256))return {...result,reason:'실행 당시 입력의 평가 규칙과 증거의 규칙 식별이 다릅니다.'};
  result.rulesVersion=evidence.rulesVersion;result.rulesSha256=evidence.rulesSha256;result.criterion=rule;
  const seen=new Map();for(const raw of evidence.opportunities){
    if(!object(raw)||!string(raw.id)||!raw.id){result.invalidRecords++;continue;}
    if(seen.has(raw.id)){result.duplicateObservationsIgnored++;if(JSON.stringify(seen.get(raw.id))!==JSON.stringify(raw)){result.invalidRecords++;}continue;}
    seen.set(raw.id,raw);
    const assessed=policy==='persona-random-buy'&&raw.randomProof&&raw.randomProof.rule==='SEEDED_FNV_VARIATION_V1'&&raw.randomProof.seed!==request.seed?missing('원시 추첨 시드와 확정 요청 시드가 일치하지 않습니다.'):assess(policy,raw),row={id:raw.id,selectedKey:raw.selectedKey??null,firstObservedSeconds:nonnegative(raw.firstObservedSeconds),decisionSeconds:nonnegative(raw.decisionSeconds),accepted:typeof raw.accepted==='boolean'?raw.accepted:null,effectStatus:['COMPLETED','FAILED','NOT_COLLECTED'].includes(raw.effectStatus)?raw.effectStatus:'NOT_COLLECTED',effectEvidence:raw.effectEvidence??null,...assessed};
    result.rows.push(row);
    if(assessed.status==='EXCLUDED'){result.excludedOpportunities++;continue;}
    if(assessed.status==='NO_OPPORTUNITY'){result.noOpportunityRecords++;continue;}
    if(assessed.status==='DATA_MISSING'){result.missingOpportunities++;continue;}
    result.judgedOpportunities++;result.points+=assessed.points;result.maximumPoints+=assessed.maximumPoints;
    if(raw.selectedKey!==null){if(row.effectStatus==='COMPLETED'&&row.effectEvidence)result.completedEffects++;else if(row.effectStatus==='FAILED'&&row.effectEvidence)result.failedEffects++;else result.effectUnknown++;}
  }
  result.validOpportunities=result.judgedOpportunities+result.missingOpportunities;
  result.completeEvidence=evidence.limitReached===false&&evidence.observerFailed===false&&result.invalidRecords===0&&result.missingOpportunities===0;
  result.assessedSubsetScore=result.maximumPoints?Math.round(result.points/result.maximumPoints*10000)/100:null;
  result.score=result.completeEvidence?result.assessedSubsetScore:null;
  const effects=result.completedEffects+result.failedEffects+result.effectUnknown;result.completionRate=effects?Math.round(result.completedEffects/effects*10000)/100:null;
  result.status=result.judgedOpportunities?(result.completeEvidence?'ASSESSED':'PARTIAL'):(result.missingOpportunities||result.invalidRecords||!result.completeEvidence?'DATA_MISSING':'NO_OPPORTUNITY');
  result.reason=result.judgedOpportunities?'획득 '+result.points+' / 판정 가능 최대 '+result.maximumPoints+'점 · 판정 기회 '+result.judgedOpportunities+' / 발견한 유효 기회 '+result.validOpportunities+'개. 선택 적절성과 효과 완료는 별도입니다.':result.status==='NO_OPPORTUNITY'?(result.excludedOpportunities?'의무·통제 기회 '+result.excludedOpportunities+'개를 성향 점수에서 제외했습니다. 자발적 성향 비교 기회가 없어 평가 보류이며 0점이 아닙니다.':'이번 실행에는 기준에 맞는 유효 비교 기회가 없었습니다. 감점하지 않습니다.'):'핵심 선택·시계·후보·효과의 누락 또는 관측 제한이 있습니다. 미수집을 성공으로 채우지 않습니다.';
  return result;
}
function csvRows(evaluation){const heads=['runId','policyId','rulesVersion','rulesSha256','rowType','opportunityId','status','score','points','maximumPoints','judgedOpportunities','validOpportunities','selectedKey','accepted','effectStatus','reason'];const rows=[{...evaluation,rowType:'SUMMARY'}];for(const row of evaluation.rows)rows.push({...evaluation,...row,rowType:'OPPORTUNITY',opportunityId:row.id,score:null,judgedOpportunities:null,validOpportunities:null});return [heads,...rows.map(x=>heads.map(k=>x[k]??null))];}
module.exports={rules,rulesSha256,evaluate,assess,csvRows,labels};
