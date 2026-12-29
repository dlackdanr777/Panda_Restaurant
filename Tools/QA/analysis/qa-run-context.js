'use strict';

// Registered connections only, not automatic discovery of every game feature.
const crypto=require('node:crypto');
const featureScope=require('./qa-feature-scope');
const STATES=Object.freeze({CHECKED:'검사함',NOT_REACHED:'이번 실행에서 미도달',UNSUPPORTED:'현재 시뮬레이터 미지원',INCOMPLETE:'자료 부족·관찰 불완전',CONNECTION_ERROR:'기존 지원 기능의 연결 이상'});
const UI_STATES={OBSERVED:'기록된 샘플 관측',PARTIAL:'관찰 불완전',DISABLED:'이번 실행 관측 끔',NOT_REACHED:'이번 실행에서 관측 기회 미도달',NOT_COLLECTED:'관측 자료 미수집',INVALID_OR_UNBOUND:'회차 연결 또는 자료 형식 미확인',CANDIDATE:'사람이 확인할 후보',CONFIRMED:'규칙으로 확인한 이상',INCOMPLETE:'판정 자료 부족',EXPECTED:'정상 연출·예외로 구분'};
const RESULTS={NO_SIGN_IN_EVALUATED_SCOPE:'평가한 범위에서 징후 없음',SUSPECT_RECORDED:'이상 징후 기록 · 원인 미확정',SAME_TARGET_OWNERSHIP_SUSPECT:'같은 대상의 차감 이후 보유 미확인 후보',DEBIT_OBSERVED_OWNERSHIP_SEPARATE:'차감 관측 · 보유·배치 결과 별도',CONFIRMED_RULE_FINDING:'규칙상 이상 확인 · 범위 한정',HUMAN_REVIEW_CANDIDATES:'사람이 확인할 UI 후보 있음',PARTIAL_SCOPE_ONLY:'일부 샘플만 관찰',NO_SIGN_IN_SAMPLED_SCOPE:'관측한 샘플에서 징후 없음',OBSERVED_ARITHMETIC_MATCH:'기록된 원장 산술 일치',OBSERVED_ARITHMETIC_ANOMALY:'기록된 원장 산술 이상 후보'};
const RULE_FEATURES=[['business','영업·손님 진행','E101'],['staff-placement','직원 배치·상태','E301'],['popup-confirm','지원 팝업 확인·차단 해제','E401'],['save','요청한 저장','E501'],['restore','정의된 저장값 복원','E502'],['growth','목표 성장 진행','E601']];
const object=x=>x&&typeof x==='object'&&!Array.isArray(x);
const n=x=>typeof x==='number'&&Number.isFinite(x)?x:null;
const s=x=>typeof x==='string'?x:null;
const hash=x=>typeof x==='string'&&/^[a-f0-9]{64}$/i.test(x)?x.toLowerCase():null;
const esc=x=>String(x??'미확인').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const json=x=>JSON.stringify(x,null,2)+'\n';
const UI_RULES={UI_INPUT_OCCLUDED_CENTER:'버튼 중심 입력 가림',UI_OUTSIDE_DISPLAY:'화면 밖 UI',UI_OVERLAP:'UI 겹침',UI_OVERFLOW:'UI 영역 초과',TEXT_OVERFLOW:'문자 표시 영역 초과',TEXT_NOT_SETTLED:'문자·배치 갱신 미완료',TEXT_TYPING_OR_VISIBILITY_LIMIT:'문자 표시 진행 중',TEXT_MISSING_GLYPH:'표시 글리프 누락',TEXT_SOURCE_MISMATCH:'통제 원문 불일치',UI_CLIPPED:'UI 잘림'};
const PRIORITIES={HIGH:'높음',REVIEW:'검토',MEDIUM:'보통',LOW:'낮음',INFO:'정보',UNKNOWN:'미확인'};
const safeUtc=x=>typeof x==='string'&&Number.isFinite(Date.parse(x))?x:null;
const hasRuntimePriority=x=>['HIGH','REVIEW','MEDIUM','LOW','INFO','UNKNOWN'].includes(x.severity);
const priorityFor=x=>hasRuntimePriority(x)?x.severity:x.status==='EXPECTED'||x.status==='INCOMPLETE'?'INFO':x.status==='CONFIRMED'||['UI_INPUT_OCCLUDED_CENTER','UI_OUTSIDE_DISPLAY'].includes(x.rule)?'HIGH':'MEDIUM';
function groupUi(ui){
  const available=['OBSERVED','PARTIAL','DISABLED','NOT_REACHED'].includes(ui.status),records=Array.isArray(ui.observations)?ui.observations:[],groups=new Map();
  const counts={rawRecordCount:available?records.length:null,recordedHitCount:available?0:null,additionalHitCount:available?0:null,missingHitCountRecords:0,groupCount:available?0:null,confirmedGroups:available?0:null,candidateGroups:available?0:null,expectedGroups:available?0:null,incompleteGroups:available?0:null};
  let stableRecords=0;
  for(let index=0;index<records.length;index++){
    const x=records[index],stable=s(x.stableTarget)&&s(x.contextKey),dynamicClone=/\(Clone\)/i.test(x.stableTarget||x.target||''),identityBasis=stable?(dynamicClone?'RUNTIME_STABLE_PATH_CONTEXT_CLONE_INSTANCE_RETAINED':'RUNTIME_STABLE_TARGET_AND_CONTEXT'):'LEGACY_RUN_LOCAL_INSTANCE_RULE_CONTEXT_NOT_CAPTURED';
    const identity=stable?[x.scene,x.screen,x.stableTarget,x.targetComponent??null,x.rule,x.status,x.contextKey,dynamicClone?x.instanceId??x.id??index:null]:[x.scene,x.screen,x.target,x.instanceId??x.id??index,x.rule,x.status];
    const key=JSON.stringify(identity),id='uig-'+crypto.createHash('sha256').update(key).digest('hex').slice(0,16);
    let group=groups.get(key);if(!group){group={id,identityBasis,scene:x.scene??null,screen:x.screen??null,target:x.target??null,stableTarget:stable?x.stableTarget:null,stableTargetSource:x.stableTargetSource??null,targetComponent:x.targetComponent??null,rule:x.rule??null,status:x.status??null,contextKey:stable?x.contextKey:null,
      severity:priorityFor(x),severityBasis:hasRuntimePriority(x)?'RUNTIME_REVIEW_PRIORITY':'ANALYZER_REVIEW_PRIORITY_NOT_CONFIRMED_IMPACT',classificationReason:x.classificationReason??x.detail??null,classificationBasis:x.classificationBasis??null,contextAssessment:x.contextAssessment??null,textDisplayEvidence:x.textDisplayEvidence??null,navigationOcclusionEvidence:x.navigationOcclusionEvidence??null,originalClassification:x.originalClassification??null,
      rawRecordCount:0,recordedHitCount:0,additionalHitCount:0,missingHitCountRecords:0,sourceObservationIds:[],instanceIds:[],textExamples:[],firstUtc:null,lastUtc:null,firstFrame:null,lastFrame:null,screenshotIds:[],representativeScreenshotId:null};groups.set(key,group);}
    group.rawRecordCount++;if(stable)stableRecords++;
    if(Number.isSafeInteger(x.count)&&x.count>=1){group.recordedHitCount+=x.count;group.additionalHitCount+=x.count-1;counts.recordedHitCount+=x.count;counts.additionalHitCount+=x.count-1;}else{group.missingHitCountRecords++;counts.missingHitCountRecords++;}
    group.sourceObservationIds.push(x.id??null);if(x.instanceId!=null&&!group.instanceIds.includes(x.instanceId))group.instanceIds.push(x.instanceId);
    if(s(x.text)&&group.textExamples.length<5&&!group.textExamples.includes(x.text))group.textExamples.push(x.text);
    for(const [field,earliest] of [['firstUtc',true],['lastUtc',false]]){const value=safeUtc(x[field]);if(value&&(!group[field]||(earliest?Date.parse(value)<Date.parse(group[field]):Date.parse(value)>Date.parse(group[field]))))group[field]=value;}
    for(const [field,earliest] of [['firstFrame',true],['lastFrame',false]]){const value=n(x[field]);if(value!==null&&(group[field]===null||(earliest?value<group[field]:value>group[field])))group[field]=value;}
    if(x.screenshotId&&!group.screenshotIds.includes(x.screenshotId))group.screenshotIds.push(x.screenshotId);
  }
  const priority={HIGH:0,REVIEW:1,MEDIUM:1,LOW:2,INFO:3,UNKNOWN:4},statusOrder={CONFIRMED:0,CANDIDATE:1,INCOMPLETE:2,EXPECTED:3};
  const result=[...groups.values()].sort((a,b)=>(statusOrder[a.status]??4)-(statusOrder[b.status]??4)||(priority[a.severity]??4)-(priority[b.severity]??4)||b.recordedHitCount-a.recordedHitCount||a.id.localeCompare(b.id));
  for(const group of result){group.representativeScreenshotId=group.screenshotIds.find(id=>(ui.screenshots||[]).some(shot=>shot.id===id&&shot.status==='CAPTURED'))??group.screenshotIds[0]??null;group.additionalHitCount=group.missingHitCountRecords?null:Math.max(0,group.recordedHitCount-1);if(group.missingHitCountRecords)group.recordedHitCount=null;}
  if(available){counts.groupCount=result.length;for(const [key,status] of [['confirmedGroups','CONFIRMED'],['candidateGroups','CANDIDATE'],['expectedGroups','EXPECTED'],['incompleteGroups','INCOMPLETE']])counts[key]=result.filter(x=>x.status===status).length;}
  counts.additionalHitCount=available&&!counts.missingHitCountRecords?Math.max(0,counts.recordedHitCount-result.length):null;
  if(counts.missingHitCountRecords)counts.recordedHitCount=null;
  return {schemaVersion:1,algorithm:'SAME_SCENE_SCREEN_STABLE_TARGET_RULE_STATUS_CONTEXT_V1',counts,groups:result,stableIdentityRecords:stableRecords,legacyIdentityRecords:records.length-stableRecords,
    countBasis:'원시 레코드는 런타임 누적 finding입니다. 적중은 count의 합이며 고유 프레임·사용자·확정 오류 수가 아닙니다. 추가 반복은 각 묶음 첫 적중을 뺀 값입니다.',
    identityScope:(records.length-stableRecords?'과거 상황·안정 대상 식별이 없는 레코드는 실행 내 instanceId를 유지합니다. 동명 상품·복제 대상을 추정 병합하거나 현재 판정으로 재분류하지 않습니다.':'런타임이 기록한 안정 대상·규칙·상태·상황이 같은 레코드만 묶습니다. 서로 다른 상태와 상황은 별도입니다.')+' Clone 경로는 같은 행에 다른 상품이 연결될 수 있어 인스턴스를 추가로 구분합니다. UI 대상 묶음은 특정 상품 동일성의 보증이 아닙니다.'};
}
function context({request,report,summary,inputEvidence,uiObservation,inputHash,uiHash}){
  const runId=summary.runId, descriptor=report?.inputEvidence;
  const valid=object(inputEvidence)&&inputEvidence.schemaVersion===1&&inputEvidence.runId===runId&&inputEvidence.source==='PLAYER_LOADED_DATA'&&
    inputEvidence.contentHash===request.manifestHash&&object(inputEvidence.catalog)&&hash(inputHash)&&
    (!descriptor||(descriptor.status==='CAPTURED'&&hash(descriptor.sha256)===hash(inputHash)&&hash(descriptor.catalogSha256)===hash(inputEvidence.catalogSha256)));
  const catalog=valid?inputEvidence.catalog:null,names={};
  if(catalog)for(const kind of ['furniture','food','staff'])for(const item of catalog[kind]||[])if(s(item?.id)&&s(item?.name))names[item.id]=item.name;
  const diagnostic=!!request.chipDiagnosticInput||typeof request.runtimeDiagnostic==='string'&&!['','none'].includes(request.runtimeDiagnostic)||request.uiDiagnostic===true;
  const purpose=diagnostic?'DIAGNOSTIC':['NORMAL_PLAY','UI_FOCUS','DIAGNOSTIC'].includes(uiObservation?.purpose)?uiObservation.purpose:
    ['NORMAL_PLAY','UI_FOCUS','DIAGNOSTIC'].includes(request.executionPurpose)?request.executionPurpose:'UNKNOWN';
  const input={schemaVersion:1,status:valid?'CAPTURED':inputEvidence?'INVALID_OR_UNBOUND':'NOT_COLLECTED',source:valid?'PLAYER_LOADED_DATA':null,
    fileSha256:hash(inputHash),catalogSha256:valid?hash(inputEvidence.catalogSha256):null,capturedUtc:valid?s(inputEvidence.capturedUtc):null,
    purpose,catalog,accountAtCapture:valid?inputEvidence.accountAtCapture??null:null,names,
    featureScope:valid?inputEvidence.featureScope??null:null,personaEvaluationRules:valid?inputEvidence.personaEvaluationRules??null:null,
    scope:'당시 Player가 읽은 작은 입력만 보존합니다. 과거 누락 값을 현재 Editor CSV로 채우지 않습니다. 계정 값은 명시 캡처 시각의 값이며 전체 시작 상태가 아닙니다.'};
  const uiValid=object(uiObservation)&&uiObservation.schemaVersion===1&&uiObservation.runId===runId&&['OBSERVED','PARTIAL','DISABLED','NOT_REACHED'].includes(uiObservation.status)&&Array.isArray(uiObservation.observations)&&uiObservation.observations.length<=1000;
  const rawUi=uiValid?{...uiObservation,sourceSha256:hash(uiHash),binding:'SAME_RUN_ID',
    confirmed:uiObservation.observations.filter(x=>x.status==='CONFIRMED').length,candidates:uiObservation.observations.filter(x=>x.status==='CANDIDATE').length,
    incomplete:uiObservation.observations.filter(x=>x.status==='INCOMPLETE').length,expected:uiObservation.observations.filter(x=>x.status==='EXPECTED').length}:
    {schemaVersion:1,runId,purpose,status:uiObservation?'INVALID_OR_UNBOUND':'NOT_COLLECTED',sourceSha256:hash(uiHash),observations:[],screenshots:[],visitedScreens:[],supportedScreens:[],confirmed:null,candidates:null,incomplete:null,expected:null};
  const ui=featureScope.reclassifyUi(rawUi);
  ui.grouping=groupUi(ui);
  const features=RULE_FEATURES.map(([id,name,ruleId])=>{
    const check=(summary.ruleChecks||[]).find(x=>x.code===ruleId);let state='INCOMPLETE',result=null;
    if(check){if(check.support?.startsWith('UNSUPPORTED'))state='UNSUPPORTED';
      else if(check.evaluations>0){state='CHECKED';result=check.incidents>0?'SUSPECT_RECORDED':'NO_SIGN_IN_EVALUATED_SCOPE';}
      else if(check.status==='NOT_REACHED')state='NOT_REACHED';
      if(/MISSING|INCOMPLETE|INVALID|NOT_RECORDED|PARTIAL/.test(check.status||''))state='INCOMPLETE';
      if(report?.ruleObservationFailed===true&&check.support==='SUPPORTED_LIMITED')state='CONNECTION_ERROR';}
    if(state!=='CHECKED')result=null;
    return {id,name,support:check?.support??'RECORDED_BUILD_SUPPORT_UNKNOWN',state,stateLabel:STATES[state],result,ruleId,
      opportunities:check?.opportunities??null,evaluations:check?.evaluations??null,incidents:check?.incidents??null,source:'SAME_RUN_DEFINED_RULE',detail:state==='CONNECTION_ERROR'?'기존 런타임 검사 관측기가 실패를 기록했습니다. 게임 기능 미지원으로 바꾸지 않습니다.':check?.reason||check?.scope||'기존 기록에 해당 검사 연결 근거가 없습니다.'};
  });
  const purchases=summary.economy?.purchases||[];
  const purchaseErrors=(summary.issues||[]).filter(x=>x.code==='E202');
  const ledgerStatus=summary.growthEconomy?.status;
  const ledgerState=['OBSERVED_ARITHMETIC_MATCH','OBSERVED_ARITHMETIC_ANOMALY'].includes(ledgerStatus)?'CHECKED':'INCOMPLETE';
  features.unshift({id:'gold-ledger',name:'수입·지출 원장 계산 대조',support:'SUPPORTED_OBSERVED_HOOKS_ONLY',state:ledgerState,stateLabel:STATES[ledgerState],
    result:ledgerState==='CHECKED'?ledgerStatus:null,source:'SAME_RUN_GOLD_LEDGER_ARITHMETIC',opportunities:null,evaluations:ledgerState==='CHECKED'?1:null,incidents:null,
    detail:'기록된 원장의 산술 대조입니다. 게임 전체 재화 변동의 완전 수집 또는 원인 확정이 아닙니다.'});
  features.unshift({id:'furniture-purchase',name:'가구 구매·재화 차감·보유 관측',support:'SUPPORTED_LIMITED',
    state:report?.ledgerEntryObserverFailed===true?'CONNECTION_ERROR':purchases.length?'CHECKED':summary.economy?.ledgerAvailable?'NOT_REACHED':'INCOMPLETE',
    stateLabel:STATES[report?.ledgerEntryObserverFailed===true?'CONNECTION_ERROR':purchases.length?'CHECKED':summary.economy?.ledgerAvailable?'NOT_REACHED':'INCOMPLETE'],
    result:purchaseErrors.length?'SAME_TARGET_OWNERSHIP_SUSPECT':purchases.length?'DEBIT_OBSERVED_OWNERSHIP_SEPARATE':null,
    opportunities:purchases.length||null,evaluations:purchases.length||null,incidents:purchaseErrors.length||null,
    source:'SAME_RUN_GOLD_LEDGER_AND_E202',detail:'차감 기록은 구매 전체 성공이 아닙니다. 보유·배치와 대상별 후속 관측을 함께 확인합니다.'});
  for(const declared of summary.gameChipDiagnostic?.unsupportedFeatures||[])features.push({id:'declared-'+(declared.declaredAction||features.length),name:declared.declaredAction||'이름 미확인 선언',support:'DECLARED_UNSUPPORTED',state:'UNSUPPORTED',stateLabel:STATES.UNSUPPORTED,result:null,recordClass:'DIAGNOSTIC',detail:declared.affectedScope||null,source:'CONTROLLED_GAME_CHIP_DECLARATION'});
  const samples=ui.performance?.samples??0;
  features.push({id:'visible-ui',name:'실제로 표시된 문자·UI',support:'SUPPORTED_BOUNDED_OBSERVATION',
    state:!uiValid||ui.status==='DISABLED'?'INCOMPLETE':samples>0?ui.status==='PARTIAL'?'INCOMPLETE':'CHECKED':'NOT_REACHED',
    stateLabel:STATES[!uiValid||ui.status==='DISABLED'?'INCOMPLETE':samples>0?ui.status==='PARTIAL'?'INCOMPLETE':'CHECKED':'NOT_REACHED'],
    result:!uiValid||!samples?null:ui.confirmed>0?'CONFIRMED_RULE_FINDING':ui.candidates>0?'HUMAN_REVIEW_CANDIDATES':ui.status==='PARTIAL'?'PARTIAL_SCOPE_ONLY':'NO_SIGN_IN_SAMPLED_SCOPE',
    opportunities:samples||null,evaluations:samples||null,incidents:ui.confirmed,source:'SAME_RUN_UI_OBSERVATIONS',detail:'방문·샘플 범위만 포함합니다. 화면 조작과 기능 업무 검수는 별도입니다.'});
  const coverage={schemaVersion:1,registryId:'QA_REGISTERED_CONNECTIONS_20261228_V1',executionPurpose:purpose,recordClass:purpose==='DIAGNOSTIC'?'DIAGNOSTIC':null,features,newFeatureInventoryStatus:'UNKNOWN',
    newFeatureInventoryLabel:'신규 기능 목록 미확인',unsupportedCount:features.filter(x=>x.state==='UNSUPPORTED').length,
    unsupportedCountScope:'REGISTERED_AND_DECLARED_FEATURES_ONLY_NOT_ALL_GAME_FEATURES',scope:'기존 실제 연결 및 해당 실행 기록의 작은 등록 목록입니다. enum 이름이나 기능 목록 부재를 지원 완료·미지원 0개로 해석하지 않습니다.'};
  return {input,ui,featureCoverage:featureScope.apply({coverage,inputEvidence:valid?inputEvidence:null,request,report,summary})};
}
function coverageRows(coverage,runId){const heads=['runId','executionPurpose','recordClass','rowType','featureId','featureName','support','state','stateLabel','result','opportunities','evaluations','incidents','source','detail','inventoryStatus','supportListStatus','inventoryVersion','supportVersion','inventorySha256','supportSha256','unsupportedCount','inventoryIssues','supportIssues'];const rows=[{rowType:'SCOPE',source:'SAME_RUN_PRESERVED_LISTS',detail:coverage.inventoryScope},...coverage.features.map(x=>({...x,rowType:'FEATURE',featureId:x.id,featureName:x.name}))];return [heads,...rows.map(x=>heads.map(k=>k==='runId'?runId:k==='executionPurpose'?coverage.executionPurpose:k==='recordClass'?coverage.recordClass:Array.isArray(x[k]??coverage[k])?JSON.stringify(x[k]??coverage[k]):x[k]??coverage[k]??null))];}
function inputRows(input,runId){const heads=['runId','status','source','catalogSha256','kind','id','name','moneyType','buyPrice','buyScore','baseSellPrice','setId','details'];const rows=[];for(const kind of ['furniture','food','staff'])for(const x of input.catalog?.[kind]||[])rows.push([runId,input.status,input.source,input.catalogSha256,kind,x.id,x.name,x.moneyType,x.buyPrice,x.buyScore,x.baseSellPrice??null,x.setId??null,JSON.stringify(x)]);if(!rows.length)rows.push([runId,input.status,input.source,input.catalogSha256,...Array(9).fill(null)]);return [heads,...rows];}
function uiRows(ui){
  const asyncFields=['workerStartedUtc','encodingCompletedUtc','resultAppliedUtc','resultAppliedFrame','captureToResultAppliedSeconds','requestMainThreadMs','completionMainThreadMs','totalSynchronousMs','encodingMs'];
  const captureFields=shot=>Object.fromEntries(asyncFields.map(key=>[key,shot?.[key]??null]));
  const heads=['runId','purpose','rowType','observationId','groupId','rule','status','scene','screen','target','stableTarget','targetComponent','instanceId','instanceIds','contextKey','classificationReason','severity','severityBasis','identityBasis','text','font','firstUtc','lastUtc','firstFrame','lastFrame','count','rawRecordCount','recordedHitCount','additionalHitCount','sourceObservationIds','observationUtc','observationFrame','screenshotId','captureStatus','captureUtc','captureFrame','captureScene','currentObservedScreens','captureFailureReason','screenshotRelativePath',...asyncFields,'controlledCaseObservation','classificationBasis','textDisplayEvidence','navigationOcclusionEvidence','contextAssessment','originalClassification','partialReasons','partialReasonsScope','lastFailure','captureQueue','measurementScope','costBreakdown','detail'];
  const grouping=ui.grouping||groupUi(ui),rows=[{...grouping.counts,rowType:'SCOPE',status:ui.status,count:ui.performance?.samples??null,partialReasons:ui.partialReasons??null,partialReasonsScope:ui.partialReasonsScope??null,lastFailure:ui.lastFailure??null,captureQueue:ui.captureQueue??null,measurementScope:ui.performance?.measurementScope??'LEGACY_SAMPLE_WALL_CLOCK_SUBSTAGES_NOT_COLLECTED',costBreakdown:ui.performance??null,detail:grouping.countBasis+' '+grouping.identityScope+' GROUP와 OBSERVATION은 같은 자료의 다른 표현이므로 두 행 유형의 횟수를 합산하지 않습니다. 관측 없음·부분 기록은 이상 없음이나 합격이 아닙니다.'}];
  for(const x of grouping.groups){const shot=(ui.screenshots||[]).find(y=>y.id===x.representativeScreenshotId);rows.push({...x,rowType:'GROUP',groupId:x.id,count:x.recordedHitCount,screenshotId:x.representativeScreenshotId,captureStatus:shot?.status??null,captureUtc:shot?.captureUtc??null,captureFrame:shot?.captureFrame??null,captureScene:shot?.captureScene??null,currentObservedScreens:shot?.currentObservedScreens??null,captureFailureReason:shot?.failureReason??null,screenshotRelativePath:shot?.reportPath??shot?.path??null,...captureFields(shot),detail:'같은 대상·규칙·상태·상황의 검토 묶음입니다. 실제 결함 수나 독립 관측 프레임 수가 아닙니다.'});}
  for(const x of ui.observations){const shot=(ui.screenshots||[]).find(y=>y.id===x.screenshotId),group=grouping.groups.find(g=>g.sourceObservationIds.includes(x.id));rows.push({...x,rowType:'OBSERVATION',groupId:group?.id??null,observationId:x.id,captureStatus:shot?.status??null,captureUtc:shot?.captureUtc??null,captureFrame:shot?.captureFrame??null,captureScene:shot?.captureScene??null,currentObservedScreens:shot?.currentObservedScreens??null,captureFailureReason:shot?.failureReason??null,screenshotRelativePath:shot?.reportPath??shot?.path??null,...captureFields(shot)});}
  for(const x of ui.controlledCaseObservations||[])rows.push({...x,rowType:'CONTROLLED_CASE',status:'OBSERVATION_OPPORTUNITY_ONLY',count:x.sampleCount,controlledCaseObservation:x,detail:'통제 대상이 실제로 샘플링된 관측 기회입니다. 합격·오탐 없음 판정이 아닙니다.'});
  return [heads,...rows.map(row=>heads.map(k=>k==='runId'?ui.runId:k==='purpose'?ui.purpose:object(row[k])||Array.isArray(row[k])?JSON.stringify(row[k]):row[k]??null))];
}
function partialReasonHtml(ui){
  const labels={CENTER_RAYCAST_BUDGET:'중심 입력 검사 예산',ROOT_CANVAS_LIMIT:'루트 Canvas 수 한도',FRAME_NODE_LIMIT:'화면 UI 대상 수 한도',FRAME_DEPTH_LIMIT:'UI 계층 깊이 한도',FRAME_RAY_BUDGET:'프레임 입력 검사 예산',FRAME_PARTIAL_DETAIL_NOT_RETAINED:'프레임 일부 관측·세부 이유 미보존'};
  if(!Array.isArray(ui.partialReasons))return '<p class="muted">프레임·예산별 관찰 불완전 사유는 당시 미수집입니다. 마지막 실패 값이 비어 있어도 전체 관측 완료를 뜻하지 않습니다.</p>';
  return '<p class="note">프레임·예산별 불완전 사유: '+(ui.partialReasons.length?ui.partialReasons.map(x=>esc(labels[x.code]||x.code)+' '+esc(x.sampleCount)+'샘플 (처음 '+esc(x.firstSample)+' / 마지막 '+esc(x.lastSample)+')').join(' · '):'기록된 사유 없음')+'. 같은 샘플에 여러 이유가 있을 수 있어 합산하지 않습니다. 캡처·문자 상황 제한·예외는 별도 기록입니다.</p>';
}
function renderUiSummary(view){
  const ui=view.uiObservation;if(!ui)return '';const grouping=ui.grouping||groupUi(ui),c=grouping.counts,review=grouping.groups.filter(x=>x.status==='CONFIRMED'||x.status==='CANDIDATE');
  const cards=[['🔎 사람이 확인할 묶음',c.candidateGroups],['⚠ 규칙으로 확인한 이상',c.confirmedGroups],['○ 정상 연출·예외 묶음',c.expectedGroups],['… 판정 불완전 묶음',c.incompleteGroups]];
  let body='<section class="ui-review-summary"><h2>문자·UI: 먼저 확인할 후보 묶음</h2><p>관측 상태 <strong>'+esc(UI_STATES[ui.status]||ui.status)+'</strong> · 원본 게임 전체 판정과 별도입니다.</p><div class="cards">'+cards.map(([label,value])=>'<div class="card">'+esc(label)+'<strong>'+esc(value)+'개</strong></div>').join('')+'</div><p>원시 누적 레코드 '+esc(c.rawRecordCount)+'개 · 기록된 적중 '+esc(c.recordedHitCount)+'회 · 각 묶음 첫 적중 이후 추가 반복 '+esc(c.additionalHitCount)+'회</p><p class="muted">'+esc(grouping.countBasis)+' '+esc(grouping.identityScope)+'</p>';
  body+=partialReasonHtml(ui);
  if(review.length)body+='<div class="table-scroll"><table><thead><tr><th>우선순위·분류</th><th>규칙·대상</th><th>반복·발생 구간</th><th>이유·대표 증거</th></tr></thead><tbody>'+review.slice(0,8).map(x=>'<tr><td>'+esc(PRIORITIES[x.severity]||x.severity)+' · '+esc(UI_STATES[x.status]||x.status)+'</td><td>'+esc(UI_RULES[x.rule]||x.rule)+'<br>'+esc(x.screen)+' · '+esc(x.target)+'</td><td>적중 '+esc(x.recordedHitCount)+'회 / 원시 '+esc(x.rawRecordCount)+'개<br>'+esc(x.firstUtc)+' ~ '+esc(x.lastUtc)+'</td><td>'+esc(x.classificationReason)+'<br><a href="#'+esc(x.id)+'">묶음 근거와 대표 화면 보기</a></td></tr>').join('')+'</tbody></table></div><p>우선순위는 검토 순서이며 실제 영향도·게임 결함 확정이 아닙니다. '+(review.length>8?'나머지 '+esc(review.length-8)+'개는 아래 전체 묶음에서 확인하세요.':'')+'</p>';
  else body+='<p class="note">확인할 후보 묶음이 기록되지 않았습니다. 미관측·관찰 불완전·정상 사례는 이상 없음과 다릅니다.</p>';
  const used=new Set();for(const group of review){const shot=(ui.screenshots||[]).find(x=>x.id===group.representativeScreenshotId&&x.reportPath);if(!shot||used.has(shot.id))continue;used.add(shot.id);body+='<figure><a href="#'+esc(group.id)+'"><img loading="lazy" style="display:block;max-width:100%;height:auto" src="'+esc(shot.reportPath)+'" alt="'+esc((UI_RULES[group.rule]||group.rule)+' 대표 관측 화면')+'"></a><figcaption>'+esc(UI_RULES[group.rule]||group.rule)+' · '+esc(group.screen)+' · 관측 frame '+esc(shot.observationFrame)+' / 캡처 frame '+esc(shot.captureFrame)+' · 대표 맥락이며 최초 발생 순간과 다를 수 있습니다.</figcaption></figure>';if(used.size>=2)break;}
  return body+'<p><a href="#ui-group-details">전체 묶음·원시 자료·관측 제한 보기</a></p></section>';
}
function renderUiCosts(ui){
  const performance=ui.performance||{},asyncAccounting=n(performance.captureRequestMainThreadMs)!==null,labels={targetDiscovery:'대상·Canvas·문자 탐색',layoutAndOcclusion:'레이아웃·가림 판단',findingComposition:'구조 관측 자료 구성',textInspectionAndFindingComposition:'문자 검사·관측 자료 구성',screenAndCaptureSelection:'화면·대표 캡처 선택',captureReadback:'캡처 요청·동기 GPU 읽기',captureRawCopy:'캡처 원시 바이트 복사',imageEncoding:'동기 PNG 인코딩',workerImageEncoding:'Worker PNG 인코딩 · 별도 스레드',captureCompletionPump:'메인 스레드 완료 반영 · 쓰기 포함',imageWriteAndDurableFlush:'이미지 파일 쓰기·Flush',captureStopDrainWait:'종료 시 제한된 인코더 대기',reportOutput:'관측 JSON 출력'};
  let body='<details><summary>관측 비용의 측정 범위와 세부 구간</summary><p>샘플 벽시계 합계 '+esc(performance.totalCostMs)+'ms · 평균 '+esc(performance.meanCostMs)+'ms · 최대 '+esc(performance.maxCostMs)+'ms.</p>';
  body+='<p>'+(asyncAccounting?'이번 기록의 샘플 합계는 메인 스레드의 탐색·판단·캡처 읽기·원시 바이트 복사·작업 접수까지만 포함합니다. Worker 인코딩, 다른 프레임의 완료 반영·파일 쓰기, 종료 시 대기, JSON 출력은 별도입니다. Worker 벽시계는 게임 진행과 겹칠 수 있으며 메인 스레드 정지 시간으로 대입하지 않습니다.':performance.measurementScope==='MAIN_THREAD_SYNCHRONOUS_SAMPLE_WALL_CLOCK'?'이번 기록은 메인 스레드에서 수행한 샘플의 동기 벽시계 구간입니다. 캡처·GPU 읽기·인코딩·쓰기의 대기가 포함될 수 있으며 각 구간은 아래 기록값으로 구분합니다.':'이 과거 기록에는 동기 세부 구간의 측정 필드가 없습니다. 전체 샘플·캡처 기록만 표시하고 현재 실행의 세부 비용을 채워 넣지 않습니다.')+'</p>';
  if(asyncAccounting)body+='<p>캡처 메인 요청 '+esc(performance.captureRequestMainThreadMs)+'ms (샘플 안) · 완료 반영 '+esc(performance.captureCompletionMainThreadMs)+'ms (샘플 밖) · 종료 인코더 대기 '+esc(performance.captureStopDrainWaitMs)+'ms (별도). 서로 다른 프레임의 합계를 한 프레임 지연으로 표시하지 않습니다.</p>';
  const stages=object(performance.stages)?Object.entries(performance.stages):[];
  if(stages.length)body+='<div class="table-scroll"><table><thead><tr><th>측정 구간</th><th>합계 ms</th><th>최대 ms</th><th>호출 수</th><th>기록된 측정 범위</th></tr></thead><tbody>'+stages.map(([name,x])=>'<tr>'+[labels[name]||name,x?.totalMs??null,x?.maximumMs??null,x?.calls??null,object(performance.stageScope)?performance.stageScope[name]??null:s(performance.stageScope)].map(value=>'<td>'+esc(value)+'</td>').join('')+'</tr>').join('')+'</tbody></table></div>';
  body+='<p class="muted">부분집합과 별도 구간을 구분하며 겹치는 값을 더해서 총비용으로 계산하지 않습니다. '+(asyncAccounting?'captureCostMs는 서로 다른 프레임의 메인 요청과 완료 반영의 합이며, 전체가 샘플 합계 안에 들어가지 않습니다. ':'동기 캡처의 세부 구간은 기존 샘플 합계·captureCostMs의 부분집합입니다. ')+'관측 JSON 출력·콜백은 별도 범위입니다. · 비동기 작업 '+esc(performance.asynchronousWork??'미수집')+'</p>';
  return body+'</details>';
}
function render(view){const c=view.featureCoverage,input=view.inputEvidence,ui=view.uiObservation;if(!c)return '';
  const row=x=>'<tr>'+x.map(v=>'<td>'+esc(v)+'</td>').join('')+'</tr>';
  const table=(h,rows)=>'<div class="table-scroll"><table><thead><tr>'+h.map(x=>'<th>'+esc(x)+'</th>').join('')+'</tr></thead><tbody>'+rows+'</tbody></table></div>';
  const provenance=view.analysisProvenance||{};
  const lineage=provenance.sourceAnalysis==='EXPLICIT_SELECTED_ANALYSIS_REANALYZED_FROM_ORIGINAL_RUN'?
    '<p class="note"><strong>분석 구분: 선택한 원분석의 재분석본</strong> · 원분석을 보존한 별도 결과입니다.</p><details><summary>연결한 원분석 확인</summary><p>원분석 ID <code>'+esc(provenance.originalAnalysisId)+'</code></p><p>원분석 SHA256 <code>'+esc(provenance.originalAnalysisSha256)+'</code></p><p>보존 위치 '+esc(provenance.originalAnalysisRelativePath)+'</p></details>':
    '<p class="muted">분석 구분: 실행 기록 분석 · 원분석을 선택하지 않은 분석입니다.</p>';
  let body='<section><h2>실행 당시 데이터와 분석 이력</h2>'+lineage+'<p>입력 보존: <strong>'+esc(({CAPTURED:'실제 Player 입력 보존',NOT_COLLECTED:'당시 입력 미수집',INVALID_OR_UNBOUND:'입력 식별 일치 확인 못함'})[input.status]||input.status)+'</strong> · 목적 '+esc(({NORMAL_PLAY:'일반 성향 플레이',UI_FOCUS:'UI 집중점검',DIAGNOSTIC:'통제 진단'})[input.purpose]||input.purpose)+' · 가격표 SHA256 <code>'+esc(input.catalogSha256)+'</code></p><p>'+esc(input.scope)+'</p><p>상품명은 이 실행의 보존 입력만 사용합니다. 당시 이름이 없으면 ID와 이름 미확인으로 표시합니다.</p><details><summary>보존한 가격·상품명</summary>'+table(['종류','상품','가격','재화'],['furniture','food','staff'].flatMap(kind=>(input.catalog?.[kind]||[]).map(x=>row([kind,(x.name||'이름 미확인')+' / '+x.id,x.buyPrice,x.moneyType]))).join(''))+'</details><details><summary>분석 형식·도구 식별</summary><p>보고서 형식 '+esc(view.analysisProvenance?.reportFormatVersion)+' · 분석기 '+esc(view.analysisProvenance?.analyzerSha256)+' · 원 실행 '+esc(view.runId)+'</p></details><p>재분석은 별도 폴더에 생성합니다. 원 보고서·원 실행 파일을 변경하지 않습니다.</p></section>';
  body+='<section><h2>기능별 검사 범위</h2><p class="note">검사함은 정상 판정이 아닙니다. 결과를 별도 열에서 확인하세요. <strong>'+esc(c.newFeatureInventoryLabel)+'</strong> · 이 표는 게임 전체 기능 목록이 아닙니다.</p>'+table(['기능','이번 범위','검사 결과','기회 / 평가','근거'],c.features.map(x=>row([x.name+' / '+x.id,x.stateLabel,RESULTS[x.result]||x.result||'판정 없음',(x.opportunities??'미확인')+' / '+(x.evaluations??'미확인'),x.source])).join(''))+'<p class="muted">'+esc(c.scope)+'</p><p>당시 게임 목록 '+esc(c.inventoryStatus)+' / '+esc(c.inventoryVersion)+' · QA 지원 목록 '+esc(c.supportListStatus)+' / '+esc(c.supportVersion)+'</p><details><summary>기능 목록 출처·확인 오류</summary><pre>'+esc(JSON.stringify({inventoryScope:c.inventoryScope,inventorySha256:c.inventorySha256,supportSha256:c.supportSha256,inventoryIssues:c.inventoryIssues,supportIssues:c.supportIssues,buildSourceValidation:c.buildSourceValidation},null,2))+'</pre></details></section>';
  const grouping=ui.grouping||groupUi(ui);
  body+='<section id="ui-group-details"><h2>문자·UI 관측과 대표 화면</h2><p>관측 상태 <strong>'+esc(UI_STATES[ui.status]||ui.status)+'</strong> · 원시 레코드의 규칙상 확인 '+esc(ui.confirmed)+'개 / 후보 '+esc(ui.candidates)+'개 / 불완전 '+esc(ui.incomplete)+'개 / 정상 사례 '+esc(ui.expected)+'개. 고유 검토 묶음과 반복 횟수는 위 요약과 아래 근거에서 별도로 읽습니다.</p><p>관측한 화면: '+esc((ui.visitedScreens||[]).map(x=>x.name||x.id).join(', ')||'미수집')+'</p><p>미방문 지원 화면: '+esc((ui.supportedScreens||[]).filter(x=>!(ui.visitedScreens||[]).some(v=>v.id===(x.id||x))).map(x=>x.name||x.id||x).join(', ')||'목록 없음 또는 모두 방문')+'</p><p>관측 샘플 '+esc(ui.performance?.samples)+' · 샘플 벽시계 평균 '+esc(ui.performance?.meanCostMs)+'ms · 최대 '+esc(ui.performance?.maxCostMs)+'ms. 이 수치의 동기·비동기 범위는 비용 상세를 확인하세요.</p>';
  for(const x of grouping.groups){const shot=(ui.screenshots||[]).find(y=>y.id===x.representativeScreenshotId);body+='<details id="'+esc(x.id)+'"><summary>'+esc(PRIORITIES[x.severity]||x.severity)+' · '+esc(UI_STATES[x.status]||x.status)+' · '+esc(UI_RULES[x.rule]||x.rule)+' · '+esc(x.target)+' · 적중 '+esc(x.recordedHitCount)+'회</summary><p>'+esc(x.classificationReason)+'</p><p>'+esc(x.scene)+' / '+esc(x.screen)+' · '+esc(x.firstUtc)+' ~ '+esc(x.lastUtc)+' · 원시 레코드 '+esc(x.rawRecordCount)+'개 · 추가 반복 '+esc(x.additionalHitCount)+'회</p><p>대상 식별: '+esc(x.identityBasis)+' · 상황 '+esc(x.contextKey)+'</p>';
    if(shot?.reportPath)body+='<p><a href="#ui-capture-'+esc(shot.id)+'">대표 화면과 관측·캡처 시각 보기</a></p>';else body+='<p>대표 화면: '+esc(shot?.failureReason||'연결된 캡처 없음 · 이 묶음의 시각적 판정 자료가 불완전합니다.')+'</p>';
    body+='<details><summary>묶음 기술 근거</summary><pre>'+esc(JSON.stringify(x,null,2))+'</pre></details></details>';}
  body+='<details><summary>원시 누적 관측 '+esc(grouping.counts.rawRecordCount)+'개 · 상세 기술 정보</summary><p>'+esc(grouping.countBasis)+'</p>';
  for(const x of ui.observations)body+='<details><summary>'+esc(x.id)+' · '+esc(x.rule)+' · '+esc(UI_STATES[x.status]||x.status)+' · '+esc(x.target)+'</summary><pre>'+esc(JSON.stringify(x,null,2))+'</pre></details>';
  body+='</details>';
  if(!ui.observations.length)body+='<p class="note">관측 결과가 없다는 사실만으로 문자·UI 이상 없음으로 판정하지 않습니다. 관측 상태와 방문 화면을 확인하세요.</p>';
  if(ui.controlledCaseObservations?.length)body+='<details><summary>통제 대상의 실제 관측 기회 · 합격 판정 아님</summary>'+table(['대상','관측 샘플','확인한 형태','첫·마지막 프레임'],ui.controlledCaseObservations.map(x=>row([x.target,x.sampleCount,(x.observedAs||[]).join(', '),x.firstFrame+' / '+x.lastFrame])).join(''))+'<p>실제로 샘플링된 대상과 범위입니다. 사례를 만들었다는 사실이나 샘플 횟수를 검출 성공·오탐 없음으로 바꾸지 않습니다.</p></details>';
  for(const shot of ui.screenshots||[])if(shot.reportPath)body+='<details id="ui-capture-'+esc(shot.id)+'"><summary>대표 관측 화면 · '+esc(shot.id)+'</summary><img loading="lazy" style="max-width:100%;height:auto" src="'+esc(shot.reportPath)+'" alt="대표 관측 화면"><p>관측 '+esc(shot.observationUtc)+' / frame '+esc(shot.observationFrame)+' · 실제 캡처 '+esc(shot.captureUtc)+' / frame '+esc(shot.captureFrame)+' · 캡처 장면 '+esc(shot.captureScene)+'</p>'+(shot.resultAppliedUtc?'<p>인코딩 시작 '+esc(shot.workerStartedUtc)+' · 인코딩 완료 '+esc(shot.encodingCompletedUtc)+' · 결과 반영 '+esc(shot.resultAppliedUtc)+' / frame '+esc(shot.resultAppliedFrame)+' · 캡처 반환~반영 '+esc(shot.captureToResultAppliedSeconds)+'초. 결과 반영 시각은 이미지가 찍힌 시각이 아닙니다.</p>':'')+'<p>해당 시점의 대표 화면이며 이상 발생 순간이나 전체 화면 검사 완료를 뜻하지 않습니다.</p></details>';
  return body+renderUiCosts(ui)+'<details><summary>관측 한도·비용·캡처 상태 원문</summary><pre>'+esc(JSON.stringify({limits:ui.limits,partialReasons:ui.partialReasons,partialReasonsScope:ui.partialReasonsScope,contextLimits:ui.contextLimits,captureQueue:ui.captureQueue,deduplication:ui.deduplication,performance:ui.performance,screenshots:ui.screenshots},null,2))+'</pre></details></section>';
}
module.exports={context,coverageRows,inputRows,uiRows,render,renderUiSummary,groupUi,STATES};
