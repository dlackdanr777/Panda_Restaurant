'use strict';

// Six bounded screening rules. Observations, episodes, and causal diagnoses are
// deliberately different concepts. No rule starts a Player or changes a save.
const RULES = Object.freeze([
  {code:'E101',name:'손님·영업 진행 정체 의심',unit:'ELIGIBLE_STATE_SAMPLE_OR_POSITIVE_PROGRESS_EVENT',scope:'실제 Bridge 영업 후보의 진행 서명과 별도 실제 수입/상태 변화. 정체 창과 양성 진행의 기회 수를 분리하며 전체 NPC 검사가 아님.'},
  {code:'E301',name:'직원 배치·상태 불일치',unit:'ACCEPTED_STAFF_EQUIP_REQUEST',scope:'같은 직원 ID·층·역할의 수락 요청과 저장/실제 활성 상태. 직원 업무 완료 검사가 아님.'},
  {code:'E401',name:'확인 후 UI 차단 지속',unit:'IDENTIFIED_CONFIRM_REQUEST',scope:'정확히 식별한 기존 확인 callback과 실제 종료 기한. 미지원 화면은 강제 처리하지 않음.'},
  {code:'E501',name:'저장 실패·결과·지원 형식',unit:'DECLARED_SAVE_REQUEST',scope:'해당 요청의 저장 단계·응답·검증/결과 보고. 현재 공개 슬롯을 과거 결과로 사용하지 않음.'},
  {code:'E502',name:'선언된 저장·복원 항목 불일치',unit:'DECLARED_SLOT_RESTORE',scope:'초기 준비 단계와 StageReady의 명시59필드 및 별도 직원11항목. 전체 메모리 비교가 아님.'},
  {code:'E601',name:'성장 목표 정체 의심',unit:'ELIGIBLE_OBSERVATION_SAMPLE',scope:'명시 목표추구·실제 적격 구매 후보가 있는 관측 구간. 저축/다른 투자·모델 대기는 제외.'}
]);
const LIMIT=128, META_LIMIT=10000, GAP=15, thresholds={E101:30,E601:120};
const finite=x=>typeof x==='number' && Number.isFinite(x);
const str=(x,n=180)=>typeof x==='string' && x.length>0 && x.length<=n?x:null;
const bool=x=>typeof x==='boolean';
const count=x=>Number.isSafeInteger(x) && x>=0;
const iso=x=>typeof x==='string' && /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d+)?Z$/.test(x) && Number.isFinite(Date.parse(x))?x:null;
const states=x=>x && typeof x==='object' && !Array.isArray(x)?Object.fromEntries(
  ['fun','achievement','expectation','attachment','frustration','fatigue','boredom','collection','dropoutRiskPartial'].filter(k=>finite(x[k])).map(k=>[k,x[k]])):null;
const stageFields=['UnlockFloor','Score','Tip','Satisfaction','FeverGauge','WaitingCustomerIdList','WaitingPartyQueue','GiveStaffList','EquipStaffDataDic','GiveStaffSkinList','GiveFurnitureList','EquipFurnitureList','GiveKitchenUtensilList','EquipKitchenUtensilList','DropCoinAreaDataList','DropGarbageAreaDataList','SaveTableDataList','SaveKitchenDataList'];
const gameFields=['Money','Dia','UnlockStage','IsFirstTutorialClear','RecipeLevelsById'];
const staffFields=['mode','version','STAFF06Owned','STAFF06Level','STAFF06Stage1Level','STAFF11Owned','STAFF11Level','STAFF11Stage1Level','questStaffGrantMask','Manager','Marketer'];
function projection(d) {
  if(d.projectionSchema!=='QA_HYDRATED_AVAILABLE_FIELDS_V2_OBJECT_KEYS_SORTED_ARRAY_ORDERED'||!d.fieldMatches)return null;
  const all=[];
  for(const row of ['game','stage1','stage2','stage3']) {
    const fields=d.fieldMatches[row],names=row==='game'?gameFields:stageFields;
    if(!fields||Object.keys(fields).length!==names.length||names.some(k=>!Object.prototype.hasOwnProperty.call(fields,k)))return null;
    for(const k of names){const value=fields[k];if(!bool(value)&&value!=='UNKNOWN')return null;all.push({key:row+'.'+k,value});}
  }
  const compared=all.filter(x=>bool(x.value)).length,unknown=all.length-compared;
  if(d.comparedFieldCount!==compared||d.unknownFieldCount!==unknown)return null;
  return {compared,unknown,mismatches:all.filter(x=>x.value===false).map(x=>x.key)};
}
function staffProjection(s) {
  if(s?.schema!=='QA_REQUIRED_STAFF_SEMANTIC_V1'||s.expectedSource!=='LOADED_VALIDATED_SLOT_PAYLOAD'||!s.fieldMatches||Object.keys(s.fieldMatches).length!==staffFields.length)return null;
  if(staffFields.some(k=>!bool(s.fieldMatches[k])&&s.fieldMatches[k]!=='UNKNOWN'))return null;
  return {unknown:staffFields.filter(k=>s.fieldMatches[k]==='UNKNOWN').length,mismatches:staffFields.filter(k=>s.fieldMatches[k]===false).map(k=>'requiredStaffSemantic.'+k)};
}

function createDefinedChecks({request={},report=null,result=null}={}) {
  const runId=request.runId;
  const data=new Map(RULES.map(r=>[r.code,{...r,support:'SUPPORTED_LIMITED',observations:0,opportunitiesSet:new Set(),evaluations:0,
    reasons:new Set(),sources:new Set(),incidents:0,episodes:[],active:new Map(),track:null,notReached:0,excluded:0,
    unsupported:0,missing:0,checked:0,validRows:0,summaries:[],seen:new Set(),positiveProgressEvaluations:0,positiveIncomeEvents:0,positiveStateChanges:0,positiveTrack:null,positiveOpportunitiesSet:new Set(),stallOpportunitiesSet:new Set()} ]));
  const staff=new Map(), saves=new Map(), restores=[];
  const runtime={schema:'QA_RUNTIME_PSYCHOLOGY_OBSERVATION_V1',status:'NOT_RECORDED',observations:0,invalidRecords:0,
    mode:null,scenario:null,riskMode:null,modelVersion:null,rawConfigSha256:null,boundConfigSha256:null,bindingVersion:null,
    fixedTraits:null,initialState:null,lastState:null,inputCount:0,decisionCount:0,appliedDecisionCount:0,
    changedSelectionCount:0,waitingDecisionCount:0,acceptedDispatchCount:0,retainedAcceptedDispatchDetails:0,
    recordedDispatchCount:0,recordedAcceptedDispatchCount:0,decisionMetadataLimit:META_LIMIT,
    decisionMetadataCaptureLimitReached:false,dispatchMetadataCaptureLimitReached:false,
    acceptedDispatchCountScope:'MATCHED_DECISION_ID_AND_SELECTED_KEY_WITHIN_METADATA_LIMIT',endRequested:false,endApplied:false,
    behaviorApplied:null,inputs:[],decisions:[],end:null,captureLimitReached:false,scope:'실행 중 모델 관측. 실제 사람의 심리 측정/접수 후 게임 효과 완료가 아님.'};
  const psychDecisions=new Map(), psychDispatches=[], psychSeen=new Set();
  let typedSeen=false, streamMissing=false,startSupport=null;
  const note=(s,reason)=>{if(s.reasons.size<16)s.reasons.add(reason);};
  function missing(s,reason){s.missing++;note(s,reason);}
  function opportunity(s,id){if(str(id,240)){s.opportunitiesSet.add(id);return id;}missing(s,'OPPORTUNITY_ID_MISSING');return null;}
  function evidence(s,d,reason,identity='state') {
    const t=finite(d.processingSeconds)?d.processingSeconds:null;
    let e=s.active.get(identity);
    if(e){e.lastProcessingSeconds=t;e.lastObservedUtc=iso(d.utc);e.lastSequence=count(d.sequence)?d.sequence:null;e.samples++;return;}
    s.incidents++;
    e={episodeId:s.code+'-'+s.incidents,code:s.code,reason,targetId:str(d.facts?.targetId)||str(d.facts?.staffId),
      opportunityId:str(d.opportunityId,240),firstSequence:count(d.sequence)?d.sequence:null,lastSequence:count(d.sequence)?d.sequence:null,
      firstProcessingSeconds:t,lastProcessingSeconds:t,firstObservedUtc:iso(d.utc),lastObservedUtc:iso(d.utc),samples:1,
      resolved:false,resolution:null,durationSeconds:0};
    s.active.set(identity,e);
    if(s.episodes.length<LIMIT)s.episodes.push(e);else note(s,'EPISODE_DETAIL_LIMIT');
  }
  function close(s,d,resolution) {
    for(const e of s.active.values()) {
      const t=finite(d?.processingSeconds)?d.processingSeconds:e.lastProcessingSeconds;
      e.resolved=true;e.resolution=resolution;e.lastProcessingSeconds=t;
      e.durationSeconds=finite(t)&&finite(e.firstProcessingSeconds)&&t>=e.firstProcessingSeconds?t-e.firstProcessingSeconds:null;
    }
    s.active.clear();
  }
  function reset(s,d,reason){close(s,d,reason);s.track=null;}
  function intentional(d){return d.modelSource==='MODEL_HYPOTHESIS' && ['WAIT','END'].includes(d.modelIntent);}
  function stateRule(s,d) {
    const f=d.facts||{}, t=d.processingSeconds;
    let positiveEvaluated=false;
    if(!finite(t)||t<0){missing(s,'MONOTONIC_CLOCK_MISSING');reset(s,d,'CLOCK_UNKNOWN');return;}
    if(s.code==='E101'&&str(f.businessProgressKey,2048)&&f.businessActionOffered===true&&f.gameplayReady===true&&f.applicationPaused!==true) {
      const prior=s.positiveTrack;
      if(prior&&t>=prior.time&&t-prior.time<=GAP&&prior.key!==f.businessProgressKey&&opportunity(s,d.opportunityId)){s.positiveOpportunitiesSet.add(d.opportunityId);s.evaluations++;positiveEvaluated=true;s.positiveProgressEvaluations++;s.positiveStateChanges++;note(s,'POSITIVE_BUSINESS_STATE_CHANGE_OBSERVED');}
      s.positiveTrack={key:f.businessProgressKey,time:t};
    }
    if(intentional(d)||str(d.normalWaitReason)||f.applicationPaused===true||f.transitionPending===true||f.blockingUi===true||f.gameplayReady===false||finite(f.timeScale)&&f.timeScale!==1) {
      s.excluded++;note(s,intentional(d)?'MODEL_INTENT_EXCLUDED':'NORMAL_WAIT_OR_TRANSITION_EXCLUDED');reset(s,d,'EXCLUDED_INTERVAL');return;
    }
    if(!bool(f.gameplayReady)||!finite(f.timeScale)||!bool(f.applicationPaused)||!bool(f.transitionPending)||!bool(f.blockingUi)||!['NONE','WAIT','END'].includes(d.modelIntent)) {
      missing(s,'WAIT_PAUSE_OR_MODEL_STATE_MISSING');reset(s,d,'UNKNOWN_INTERVAL');return;
    }
    let eligible,key;
    if(s.code==='E101') {
      if(!bool(f.businessActionOffered)||!str(f.businessProgressKey,2048)){missing(s,'BUSINESS_EXPECTATION_MISSING');reset(s,d,'UNKNOWN_INTERVAL');return;}
      eligible=f.businessActionOffered;key=f.businessProgressKey;
    } else {
      if(!bool(f.goalOwned)||!bool(f.goalEquipped)||!str(f.policyIntent)||!str(f.targetId)) {missing(s,'GOAL_OR_POLICY_INTENT_MISSING');reset(s,d,'UNKNOWN_INTERVAL');return;}
      if(f.goalOwned&&f.goalEquipped){s.notReached++;note(s,'DECLARED_GOAL_ALREADY_REACHED');reset(s,d,'GOAL_REACHED');return;}
      if(f.policyIntent==='SAVE'||f.policyIntent==='OTHER'){s.excluded++;note(s,'POLICY_PREFERENCE_EXCLUDED');reset(s,d,'POLICY_EXCLUDED');return;}
      if(f.policyIntent!=='PURSUE_TARGET'){missing(s,'POLICY_INTENT_UNKNOWN');reset(s,d,'UNKNOWN_INTERVAL');return;}
      if(!bool(f.targetOwned)||!bool(f.targetEquipped)||!bool(f.scoreEligible)||!bool(f.unlockEligible)||!bool(f.affordable)||!bool(f.candidateOffered)||!finite(f.gold)||!finite(f.targetPrice)) {
        missing(s,'GOAL_QUALIFICATION_MISSING');reset(s,d,'UNKNOWN_INTERVAL');return;
      }
      eligible=!f.targetOwned&&f.scoreEligible&&f.unlockEligible&&f.affordable&&f.candidateOffered;
      key=f.targetId+'|'+f.targetOwned+'|'+f.targetEquipped;
    }
    if(!eligible){s.notReached++;note(s,'NO_ELIGIBLE_RULE_OPPORTUNITY');reset(s,d,'QUALIFICATION_NOT_MET');return;}
    if(!opportunity(s,d.opportunityId))return;
    s.stallOpportunitiesSet.add(d.opportunityId);
    if(!positiveEvaluated)s.evaluations++;
    if(s.track && (t<s.track.last || t-s.track.last>GAP)){missing(s,'OBSERVATION_GAP_OR_CLOCK_REVERSAL');reset(s,d,'OBSERVATION_GAP');}
    if(!s.track||s.track.key!==key) {
      if(s.track){s.checked++;close(s,d,'OBSERVED_PROGRESS_CHANGED');}
      s.track={key,first:t,last:t};return;
    }
    s.track.last=t;
    if(t-s.track.first>=thresholds[s.code]){s.checked++;evidence(s,d,'UNCHANGED_ELIGIBLE_WINDOW_'+thresholds[s.code]+'_SECONDS');}
  }
  function staffRule(s,d) {
    const f=d.facts||{}, id=str(d.opportunityId,240);
    if(!id){missing(s,'OPPORTUNITY_ID_MISSING');return;}
    if(d.phase==='request_before'){staff.set(id,{...f});return;}
    if(d.phase!=='request_after')return;
    if(f.requestInvoked===false||f.requestAccepted===false){s.notReached++;note(s,'STAFF_REQUEST_NOT_ACCEPTED');return;}
    if(f.requestInvoked!==true||f.requestAccepted!==true){missing(s,'STAFF_ACCEPTANCE_MISSING');return;}
    opportunity(s,id);
    const prior=staff.get(id), before=f.existingUniquenessAllowed??prior?.existingUniquenessAllowed;
    const savedKnown=f.savedStaffObserved===true||f.savedStaffObserved===undefined&&!!str(f.savedStaffId);
    const runtimeKnown=f.runtimeStaffObserved===true||f.runtimeStaffObserved===undefined&&!!str(f.runtimeStaffId);
    if(!str(f.staffId)||!Number.isSafeInteger(f.roleCode)||!str(f.floor)||!bool(before)||!savedKnown||!runtimeKnown||!bool(f.runtimeActive)) {
      missing(s,'STAFF_POST_STATE_OR_EXISTING_GAME_RULE_MISSING');return;
    }
    if(prior && (prior.staffId!==f.staffId||prior.roleCode!==f.roleCode||prior.floor!==f.floor)){missing(s,'STAFF_REQUEST_IDENTITY_CHANGED');return;}
    s.evaluations++;s.checked++;
    if(!before||f.savedStaffId!==f.staffId||f.runtimeStaffId!==f.staffId||!f.runtimeActive)evidence(s,d,'ACCEPTED_STAFF_ASSIGNMENT_STATE_MISMATCH',id);
    else close(s,d,'SAME_STAFF_ROLE_STATE_CONFIRMED');
  }
  function popupRule(s,d) {
    const f=d.facts||{}, id=str(d.opportunityId,240)||str(f.targetId,240);
    if(d.phase==='identity_lost'){missing(s,'CONFIRM_IDENTITY_LOST_WITHOUT_STALL_DIAGNOSIS');close(s,d,'POPUP_IDENTITY_LOST');return;}
    if(f.registeredExact===false||f.exactIdentity===false){s.unsupported++;note(s,'UNSUPPORTED_OR_UNIDENTIFIED_POPUP');return;}
    if(d.phase==='popup_transition') {
      // A presentation release alone is not a checked confirmation request.
      if(f.transition==='RELEASE'||f.blocked===false){close(s,d,'POPUP_RELEASE_OBSERVED');if(s.opportunitiesSet.size===0){s.notReached++;note(s,'PRESENTATION_RELEASE_WITHOUT_CONFIRM_REQUEST');}}
      return;
    }
    // Schema 1's customer confirm emitter passes exactIdentity=true only after
    // the existing registered pending popup/callback/serial guard. It omitted a
    // duplicate registeredExact field. Do not apply this contract to arbitrary
    // presentation events, generic popups, identity_lost or explicit false.
    const guardedCustomerConfirm=d.schemaVersion===1&&f.exactIdentity===true&&
      ['confirm_attempt','confirm_returned','confirm_closed','confirm_deadline'].includes(d.phase)&&
      /^popup-[1-9]\d*$/.test(id||'')&&
      /^(?:CustomerIntroduction\/[A-Za-z0-9_]{1,100}\/\d+\/[1-9]\d*|CustomerVisitMilestone\/[A-Za-z0-9_]{1,100}\/[1-9]\d*\/\d+\/[1-9]\d*)$/.test(f.targetId||'');
    if(!id||(f.registeredExact!==true&&!guardedCustomerConfirm)||f.exactIdentity!==true){missing(s,'EXACT_POPUP_IDENTITY_MISSING');return;}
    if(f.registeredExact!==true){s.sources.add('SCHEMA1_GUARDED_CUSTOMER_CONFIRM_IDENTITY');note(s,'REGISTRATION_FROM_EXISTING_SCHEMA1_EXACT_CONFIRM_GUARD');}
    if(d.phase==='confirm_attempt'){opportunity(s,id);return;}
    if(!['confirm_returned','confirm_closed','confirm_deadline'].includes(d.phase))return;
    opportunity(s,id);
    if(!finite(d.processingSeconds)||!finite(f.deadlineProcessingSeconds)||!bool(f.blocked)||!bool(f.popupActive)||!Number.isSafeInteger(f.callbackDelta)) {
      missing(s,'CONFIRM_CALLBACK_OR_DEADLINE_MISSING');return;
    }
    s.evaluations++;
    if(d.phase==='confirm_closed'&&f.blocked===false&&f.popupActive===false&&f.callbackDelta===1){s.checked++;close(s,d,'CONFIRM_CALLBACK_AND_CLOSE_OBSERVED');return;}
    if(d.processingSeconds>=f.deadlineProcessingSeconds||d.phase==='confirm_deadline') {
      s.checked++;evidence(s,d,'IDENTIFIED_CONFIRMATION_STILL_BLOCKED_AT_EXISTING_DEADLINE',id);
    }
  }
  function saveRule(s,d) {
    const f=d.facts||{}, id=str(d.opportunityId,240);
    if(!Number.isSafeInteger(f.requestSlot)||f.requestSlot<0||f.requestSlot>3){missing(s,'SAVE_SLOT_MISSING_OR_OUT_OF_RANGE');return;}
    if(f.requestSlot===0){s.notReached++;note(s,'SAVE_NOT_REQUESTED');return;}
    if(!id){missing(s,'OPPORTUNITY_ID_MISSING');return;}
    opportunity(s,id);saves.set(id,{...saves.get(id),...f,phase:d.phase});
    if(d.phase==='request')return;
    if(d.phase==='failed'||str(f.slotSaveStatus)?.startsWith('REJECTED_')||d.phase==='published'&&f.rowsValidated===false) {
      s.evaluations++;s.checked++;evidence(s,d,'EXPLICIT_SAVE_FAILURE_OR_INVALID_SUPPORTED_RESULT',id);return;
    }
    if(d.phase==='published') {
      if(f.rowsValidated!==true||!str(f.slotSaveStatus)){missing(s,'PUBLISHED_SAVE_VALIDATION_MISSING');return;}
      if(f.artifactExpectedToPersist===true&&!str(f.pendingFileName)){missing(s,'DECLARED_SAVE_RESULT_FILE_MISSING');return;}
      s.evaluations++;note(s,'SAVE_RESULT_REPORTED_VALIDATED_FILE_CHECK_PENDING');
    }
  }
  function psych(d) {
    if(d.schemaVersion!==1||d.runId!==runId||!['off','on'].includes(d.mode)||!['base','conservative','positive'].includes(d.scenario)||!['continue','stop-at-threshold'].includes(d.riskMode)) {runtime.invalidRecords++;return;}
    const id=d.sequence;
    if(count(id)&&psychSeen.has(id))return;if(count(id))psychSeen.add(id);
    runtime.observations++;runtime.status='RECORDED_RUNTIME_OBSERVATIONS';
    for(const k of ['mode','scenario','riskMode','modelVersion','rawConfigSha256','boundConfigSha256','bindingVersion'])if(str(d[k])) {
      if(runtime[k]!==null&&runtime[k]!==d[k]){runtime.invalidRecords++;return;}runtime[k]=d[k];
    }
    if(d.phase==='INITIAL'){runtime.fixedTraits=d.fixedTraits&&typeof d.fixedTraits==='object'?d.fixedTraits:null;runtime.initialState=states(d.initialState);}
    if(d.phase==='INPUT') {
      runtime.inputCount++;const item={sequence:id,inputSequence:d.inputSequence,inputKind:str(d.inputKind),source:str(d.source),reference:str(d.reference),
        ledgerProcessingSeconds:finite(d.ledgerProcessingSeconds)?d.ledgerProcessingSeconds:null,beforeState:states(d.beforeState),afterState:states(d.afterState),
        duplicate:d.duplicate??null,invalid:d.invalid??null};
      runtime.lastState=item.afterState;if(runtime.inputs.length<LIMIT)runtime.inputs.push(item);else runtime.captureLimitReached=true;
    }
    if(d.phase==='DECISION') {
      runtime.decisionCount++;
      const applied=d.mode==='on'&&d.appliedInDecision===true;
      if(applied)runtime.appliedDecisionCount++;if(d.selectionChanged===true)runtime.changedSelectionCount++;if(d.waiting===true)runtime.waitingDecisionCount++;
      const item={sequence:id,decisionId:d.decisionId,currentInputSequence:d.currentInputSequence,processingSeconds:finite(d.processingSeconds)?d.processingSeconds:null,
        playSeconds:finite(d.playSeconds)?d.playSeconds:null,state:states(d.state),candidateCount:count(d.candidateCount)?d.candidateCount:null,
        baseSelectedKey:str(d.baseSelectedKey,400),selectedKey:str(d.selectedKey,400),selectionChanged:bool(d.selectionChanged)?d.selectionChanged:null,
        appliedInDecision:applied,waiting:bool(d.waiting)?d.waiting:null,baseSelectedScore:finite(d.baseSelectedScore)?d.baseSelectedScore:null,
        selectedScore:finite(d.selectedScore)?d.selectedScore:null,selectedBaseScore:finite(d.selectedBaseScore)?d.selectedBaseScore:null,
        selectedCorrection:finite(d.selectedCorrection)?d.selectedCorrection:null,delayBaseSeconds:finite(d.delayBaseSeconds)?d.delayBaseSeconds:null,
        delayAppliedSeconds:finite(d.delayAppliedSeconds)?d.delayAppliedSeconds:null,delayCorrectionSeconds:finite(d.delayCorrectionSeconds)?d.delayCorrectionSeconds:null,dispatch:null};
      let detail=null;
      if(runtime.decisions.length<LIMIT){runtime.decisions.push(item);detail=item;}else runtime.captureLimitReached=true;
      const decisionId=str(d.decisionId,240);
      if(decisionId&&psychDecisions.has(decisionId)){psychDecisions.get(decisionId).ambiguous=true;runtime.invalidRecords++;}
      else if(decisionId&&psychDecisions.size<META_LIMIT)psychDecisions.set(decisionId,{selectedKey:item.selectedKey,detail,ambiguous:false});
      else if(decisionId)runtime.decisionMetadataCaptureLimitReached=true;
    }
    if(d.phase==='DISPATCH'){
      runtime.recordedDispatchCount++;if(d.accepted===true)runtime.recordedAcceptedDispatchCount++;
      if(psychDispatches.length<META_LIMIT)psychDispatches.push({sequence:id,decisionId:str(d.decisionId,240),selectedKey:str(d.selectedKey,400),accepted:bool(d.accepted)?d.accepted:null});
      else runtime.dispatchMetadataCaptureLimitReached=true;
    }
    if(d.phase==='END_REQUEST'){runtime.endRequested=true;runtime.end={phase:d.phase,reason:str(d.reason),source:'MODEL_HYPOTHESIS'};}
    if(d.phase==='END_APPLIED'){runtime.endApplied=d.mode==='on'&&d.modelIntent==='END'&&d.behaviorApplied===true;runtime.end={phase:d.phase,reason:str(d.reason),source:'MODEL_HYPOTHESIS'};}
  }
  function observe(d) {
    if(!d||typeof d!=='object')return;
    if(d.type==='START'&&d.runId===runId&&d.qaRuleObservation?.schemaVersion===1&&Array.isArray(d.qaRuleObservation.supportedRuleIds)) {
      startSupport=new Set(d.qaRuleObservation.supportedRuleIds.filter(code=>data.has(code)));return;
    }
    if(d.type==='PSYCHOLOGY_OBSERVATION'){psych(d);return;}
    if(d.type==='TRANSACTION_OBSERVATION'&&d.kind==='BALANCE_MUTATION'&&d.source==='COIN_COLLECTION'&&d.condition===true&&d.afterStop===false&&finite(d.amount)&&d.amount>0&&finite(d.before)&&finite(d.after)&&d.after-d.before===d.amount) {
      const s=data.get('E101'), id=count(d.sequence)?'positive-income-stream-'+d.sequence:null;
      if(opportunity(s,id)){s.positiveOpportunitiesSet.add(id);s.evaluations++;s.positiveProgressEvaluations++;s.positiveIncomeEvents++;s.sources.add('EXISTING_POSITIVE_COIN_COLLECTION_HOOK');note(s,'POSITIVE_INCOME_OBSERVED_NOT_A_STALL_ABSENCE_PROOF');}
    }
    if(d.type==='SLOT_RESTORE_OBSERVATION'){restores.push(d);return;}
    if(d.type!=='QA_RULE_OBSERVATION')return;
    const ids=Array.isArray(d.ruleIds)?d.ruleIds:[d.ruleId];
    for(const code of ids) {
      const s=data.get(code);if(!s)continue;typedSeen=true;s.observations++;
      if(d.schemaVersion!==1||d.runId!==runId||!d.facts||typeof d.facts!=='object'){missing(s,'INVALID_RULE_OBSERVATION_SCHEMA_OR_RUN');continue;}
      const unique=count(d.sequence)?d.sequence+'|'+d.phase:null;
      if(unique&&s.seen.has(unique))continue;if(unique)s.seen.add(unique);
      s.sources.add('QA_RULE_OBSERVATION_V1');s.validRows++;
      if(code==='E101'||code==='E601')stateRule(s,d);
      if(code==='E301')staffRule(s,d);
      if(code==='E401')popupRule(s,d);
      if(code==='E501')saveRule(s,d);
    }
  }
  function restoreFinish() {
    const s=data.get('E502'), load=request.loadSlot;
    if(load===0){s.notReached++;note(s,'RESTORE_NOT_REQUESTED');return;}
    if(!Number.isSafeInteger(load)||load<1||load>3){missing(s,'DECLARED_LOAD_SLOT_MISSING');return;}
    opportunity(s,'restore-'+runId);
    for(const d of restores) {
      s.observations++;s.sources.add('EXISTING_SLOT_RESTORE_OBSERVATION');
      if(d.observationPhase!=='AFTER_SYNTHETIC_RESTORE'&&d.observationPhase!=='STAGE_READY_BEFORE_FIRST_BOT_TICK')continue;
      const initial=d.observationPhase==='AFTER_SYNTHETIC_RESTORE', staffResult=d.requiredStaffSemantic;
      const fields=projection(d),staffFieldsResult=staffProjection(staffResult);
      const row={phase:d.observationPhase,status:d.observationStatus??'UNKNOWN',compared:d.comparedFieldCount??null,unknown:d.unknownFieldCount??null,
        fieldMismatches:[],staffStatus:staffResult?.comparisonStatus??'UNKNOWN',staffUnknown:staffResult?.unknownFieldCount??null};
      for(const [name,fields] of Object.entries(d.fieldMatches||{}))for(const [field,value] of Object.entries(fields||{}))if(value===false)row.fieldMismatches.push(name+'.'+field);
      s.summaries.push(row);
      if(d.expectedSource!=='LOADED_VALIDATED_SLOT_PAYLOAD'||!fields||!staffFieldsResult){missing(s,'DECLARED_RESTORE_PROJECTION_MISSING_OR_UNSUPPORTED');continue;}
      s.evaluations++;
      if(initial) {
        note(s,'INITIAL_PHASE_UNKNOWN_FIELDS_RETAINED_NOT_FAILURE');
        if(staffFieldsResult.mismatches.length){s.checked++;evidence(s,{...d,facts:{targetId:'slot-'+load},opportunityId:'restore-'+runId},'DECLARED_INITIAL_STAFF_FIELDS_MISMATCH: '+staffFieldsResult.mismatches.join(','),'restore');}
        else if(staffFieldsResult.unknown>0)missing(s,'INITIAL_REQUIRED_STAFF_FIELDS_UNKNOWN');
        continue;
      }
      if(fields.mismatches.length||staffFieldsResult.mismatches.length){s.checked++;evidence(s,{...d,facts:{targetId:'slot-'+load},opportunityId:'restore-'+runId},'DECLARED_READY_FIELDS_MISMATCH: '+[...fields.mismatches,...staffFieldsResult.mismatches].join(','),'restore');}
      else if(fields.unknown>0||d.allRequiredFieldsObserved!==true||staffFieldsResult.unknown>0){missing(s,'READY_DECLARED_FIELDS_UNKNOWN');}
      else{s.checked++;close(s,d,'DECLARED_READY_FIELDS_MATCH');}
    }
    if(!restores.some(d=>d.observationPhase==='STAGE_READY_BEFORE_FIRST_BOT_TICK'))missing(s,'READY_RESTORE_OBSERVATION_MISSING');
  }
  function saveFallback() {
    const s=data.get('E501'), slot=request.saveSlot;
    if(s.validRows>0){
      if(!s.incidents&&str(report?.slotSaveStatus)?.startsWith('REJECTED_')){s.evaluations++;s.checked++;s.sources.add('EXISTING_REPORTED_SAVE_STATUS');evidence(s,{utc:null,processingSeconds:null,opportunityId:[...saves.keys()][0]||'save-'+runId},'EXPLICIT_REPORTED_SAVE_REJECTION','save');}
      return;
    }
    if(slot===0){s.notReached++;note(s,'SAVE_NOT_REQUESTED');return;}
    if(!Number.isSafeInteger(slot)||slot<1||slot>3){missing(s,'DECLARED_SAVE_SLOT_MISSING');return;}
    opportunity(s,'save-'+runId);s.sources.add('EXISTING_REPORTED_SAVE_STATUS');
    const status=report?.slotSaveStatus;
    if(str(status)?.startsWith('REJECTED_')){s.evaluations++;s.checked++;evidence(s,{utc:null,processingSeconds:null,opportunityId:'save-'+runId},'EXPLICIT_REPORTED_SAVE_REJECTION','save');}
    else if(['AWAITING_USER_CONFIRMATION','PUBLISHED','SAVED'].includes(status)){s.evaluations++;note(s,'LEGACY_REPORTED_RESULT_REQUIRES_IMMUTABLE_FILE_CHECK');}
    else if(status==='SKIPPED_NON_COMPLETE'){s.excluded++;note(s,'SAVE_SKIPPED_NON_COMPLETE');}
    else missing(s,'SAVE_RESPONSE_OR_RESULT_MISSING');
  }
  function finish({available=false,incomplete=false,endObserved=false,omittedRecords=null,loggingFailure=null,saveArtifact=null}={}) {
    streamMissing=!available||incomplete||!endObserved||omittedRecords!==0||loggingFailure!==false;
    const completeStream=available&&!incomplete&&endObserved&&omittedRecords===0&&loggingFailure===false;
    restoreFinish();saveFallback();
    const save=data.get('E501');
    if(save.opportunitiesSet.size>0&&!save.incidents) {
      if(saveArtifact?.status==='SUPPORTED_SAME_RUN_PENDING'||saveArtifact?.status==='SUPPORTED_SAME_RUN_PUBLISHED') {save.checked++;save.sources.add(saveArtifact.status==='SUPPORTED_SAME_RUN_PENDING'?'IMMUTABLE_SAME_RUN_PENDING_FORMAT':'SAME_RUN_CURRENT_PUBLISHED_FORMAT');}
      else if(saveArtifact?.status==='UNSUPPORTED_FORMAT'){save.unsupported++;note(save,'UNSUPPORTED_SAVE_ARTIFACT_SCHEMA');}
      else if(saveArtifact?.status==='INVALID_SUPPORTED_FORMAT') {save.evaluations++;save.checked++;evidence(save,{processingSeconds:null,utc:null,opportunityId:'save-'+runId},'SAME_RUN_SAVE_RESULT_FORMAT_INVALID','save');}
      else {
        const expected=[...saves.values()].some(f=>f.phase==='published'&&f.artifactExpectedToPersist===true);
        if(expected&&saveArtifact?.status==='MISSING'){save.evaluations++;save.checked++;evidence(save,{processingSeconds:null,utc:null,opportunityId:'save-'+runId},'DECLARED_RETAINED_SAVE_RESULT_MISSING','save');}
        else if(!save.excluded)missing(save,'SAVE_IMMUTABLE_FILE_RESULT_NOT_AVAILABLE');
      }
    }
    for(const s of data.values()) {
      if(s.code==='E401'&&s.opportunitiesSet.size>0&&!s.checked&&!s.incidents&&!s.missing)missing(s,'CONFIRM_COMPLETION_NOT_OBSERVED');
      if(s.track&&!s.checked&&!s.incidents)missing(s,'OBSERVATION_WINDOW_SHORTER_THAN_SCREENING_THRESHOLD');
      if(startSupport&&!startSupport.has(s.code)) {
        if(s.validRows)missing(s,'SUPPORT_MARKER_CONFLICTS_WITH_OBSERVATIONS');
        else{s.unsupported++;s.support='UNSUPPORTED_IN_RECORDED_BUILD';note(s,'NOT_SUPPORTED_BY_RECORDED_RUNTIME');}
      } else if(!s.validRows&&!['E501','E502'].includes(s.code)) {
        if(startSupport?.has(s.code)&&completeStream){s.notReached++;note(s,'REGISTERED_RULE_NO_OPPORTUNITY_IN_RETAINED_COMPLETE_STREAM');}
        else missing(s,'RULE_OBSERVATION_NOT_RECORDED');
      }
      if(streamMissing&&s.validRows)missing(s,'STREAM_INCOMPLETE_OR_RECORDS_OMITTED');
      if(report?.ruleObservationFailed===true&&startSupport?.has(s.code))missing(s,'RUNTIME_RULE_OBSERVER_REPORTED_FAILURE');
      for(const e of s.active.values())e.durationSeconds=finite(e.lastProcessingSeconds)&&finite(e.firstProcessingSeconds)?e.lastProcessingSeconds-e.firstProcessingSeconds:null;
    }
    const linkedDecisions=new Set();
    for(const d of psychDispatches) {
      const selected=psychDecisions.get(String(d.decisionId));
      if(selected&&!selected.ambiguous&&selected.selectedKey!==null&&selected.selectedKey===d.selectedKey&&d.accepted!==null){
        if(linkedDecisions.has(d.decisionId)){runtime.invalidRecords++;continue;}
        linkedDecisions.add(d.decisionId);
        if(selected.detail)selected.detail.dispatch=d;
        if(d.accepted){runtime.acceptedDispatchCount++;if(selected.detail)runtime.retainedAcceptedDispatchDetails++;}
      }
    }
    runtime.behaviorApplied=runtime.observations>0?runtime.appliedDecisionCount>0||runtime.endApplied:null;
    const reportSeconds=finite(report?.observedPlaySeconds)?report.observedPlaySeconds:report?.decisions?.lastPlaySeconds;
    const decisionSeconds=runtime.decisions.map(d=>d.playSeconds).filter(finite);
    runtime.observedPlaySeconds=finite(reportSeconds)&&reportSeconds>=0?reportSeconds:decisionSeconds.length?Math.max(...decisionSeconds):null;
    runtime.observedPlaySecondsSource=finite(reportSeconds)&&reportSeconds>=0?'PLAYER_REPORT_LAST_OBSERVATION':decisionSeconds.length?'RETAINED_RUNTIME_DECISION_SAMPLE':null;
    runtime.hypotheticalEndReason=runtime.endApplied?runtime.end?.reason??null:null;
    runtime.hypotheticalEndRequestedReason=runtime.endRequested?runtime.end?.reason??null:null;
    if(runtime.observations>0&&(runtime.invalidRecords>0||streamMissing||!endObserved||runtime.decisionMetadataCaptureLimitReached||runtime.dispatchMetadataCaptureLimitReached)){runtime.status='PARTIAL_RUNTIME_OBSERVATIONS';}
    runtime.recordedStreamComplete=available&&!incomplete&&endObserved&&omittedRecords===0&&loggingFailure===false;
    const rows=[...data.values()].map(s=>{
      const known=s.validRows>0||s.notReached>0||s.opportunitiesSet.size>0;
      const status=s.incidents?'FINDING':s.missing?'DATA_MISSING':s.support==='UNSUPPORTED_IN_RECORDED_BUILD'?'UNSUPPORTED':s.unsupported?'UNSUPPORTED_CASE':s.checked?'CHECKED_NO_FINDING':s.excluded?'EXCLUDED':s.notReached?'NOT_REACHED':'DATA_MISSING';
      const incidentAbsenceChecked=status==='CHECKED_NO_FINDING';
      return {code:s.code,name:s.name,support:s.support,status,opportunities:known?s.opportunitiesSet.size:null,evaluations:s.evaluations,
        incidents:s.incidents?s.incidents:incidentAbsenceChecked?0:null,affectedRuns:s.incidents?1:incidentAbsenceChecked?0:null,
        observations:s.observations,reason:[...s.reasons].join('; ')||null,scope:s.scope,opportunityUnit:s.unit,countScope:'RETAINED_OBSERVATIONS_ONLY',
        complete:s.missing===0&&status!=='DATA_MISSING'&&status!=='UNSUPPORTED_CASE'&&status!=='UNSUPPORTED',sources:[...s.sources],episodes:s.episodes,phaseObservations:s.summaries,
        positiveProgressEvaluations:s.positiveProgressEvaluations,positiveIncomeEvents:s.positiveIncomeEvents,positiveStateChanges:s.positiveStateChanges,
        positiveProgressOpportunities:s.positiveOpportunitiesSet.size,stallScreeningOpportunities:s.stallOpportunitiesSet.size,
        progressScope:s.positiveProgressEvaluations?'코인 수입/영업 상태 변화의 실제 관측 평가. 정체 부재·정체 원인·일시정지 미관측을 보충하는 증명은 아님.':null};
    });
    const issues=rows.flatMap(s=>s.episodes.map(e=>({code:s.code,category:'UNKNOWN',evidence:e.reason,observedUtc:e.firstObservedUtc,
      episodeId:e.episodeId,opportunityId:e.opportunityId,targetId:e.targetId,firstSequence:e.firstSequence,lastSequence:e.lastSequence,
      firstProcessingSeconds:e.firstProcessingSeconds,lastProcessingSeconds:e.lastProcessingSeconds,durationSeconds:e.durationSeconds,
      resolved:e.resolved,resolution:e.resolution,scope:s.scope})));
    return {schema:'QA_SIX_RULE_CHECKS_V1',ruleChecks:rows,issues,runtimePsychology:runtime,
      criteria:{businessUnchangedSeconds:30,growthUnchangedSeconds:120,maxObservationGapSeconds:GAP,
        popupDeadline:'EXISTING_RECORDED_CALLBACK_DEADLINE',scope:'탐색 기준이며 게임의 정상 의무시간·결함 원인·전체 관측을 증명하지 않음.'}};
  }
  return {observe,finish};
}
module.exports={RULES,createDefinedChecks};
