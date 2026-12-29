'use strict';

// Reads only definitions preserved in this run's authenticated input snapshot.
// No current-project inventory is ever used to fill an old run.
const crypto=require('node:crypto');
const labels={CHECKED:'검사함',NOT_REACHED:'이번 실행에서 미도달',UNSUPPORTED:'현재 시뮬레이터 미지원',INCOMPLETE:'자료 부족·관찰 불완전',CONNECTION_ERROR:'기존 지원 기능의 연결 이상'};
const obj=x=>x&&typeof x==='object'&&!Array.isArray(x);
const sha=s=>crypto.createHash('sha256').update(s,'utf8').digest('hex');
function validate(saved,kind){
  if(!obj(saved))return {status:'NOT_COLLECTED',issues:['LIST_NOT_COLLECTED'],definition:null};
  if(saved.status==='MISSING')return {status:'MISSING',issues:['LIST_MISSING'],definition:null};
  if(typeof saved.rawJson!=='string'||Buffer.byteLength(saved.rawJson)>262144||saved.sha256!==sha(saved.rawJson))return {status:'INVALID_OR_UNBOUND',issues:['RAW_OR_HASH_INVALID'],definition:null};
  let d;try{d=JSON.parse(saved.rawJson);}catch{return {status:'PARSE_FAILED',issues:['JSON_PARSE_FAILED'],definition:null};}
  const issues=[];
  if(!obj(d)||d.schemaVersion!==1||d.kind!==kind||!d.listVersion||!d.scope||!Array.isArray(d.features)||!d.features.length||d.features.length>128)return {status:'INVALID',issues:['HEADER_OR_LIST_INVALID'],definition:null};
  const ids=new Set();
  for(const f of d.features){
    if(!obj(f)||typeof f.id!=='string'||!/^[a-z][a-z0-9-]{0,63}$/.test(f.id)||typeof f.name!=='string'||!f.name.trim()||typeof f.active!=='boolean'){issues.push('ROW_INVALID');continue;}
    if(ids.has(f.id))issues.push('DUPLICATE_ID:'+f.id);ids.add(f.id);
    if(!Array.isArray(f.sourceRefs)||!f.sourceRefs.length||f.sourceRefs.some(r=>!obj(r)||typeof r.path!=='string'||!r.path.startsWith('Assets/Scripts/')||r.path.includes('\\')||r.path.split('/').some(p=>p==='.'||p==='..')||!r.path.endsWith('.cs')||typeof r.symbol!=='string'||!r.symbol.trim()))issues.push('SOURCE_UNCONFIRMED:'+f.id);
    if(kind==='QA_SUPPORT_DEFINITIONS'&&!['SUPPORTED_LIMITED','UNSUPPORTED'].includes(f.support))issues.push('SUPPORT_INVALID:'+f.id);
  }
  // The runtime strict parser rejects duplicate JSON property names. Do not
  // silently upgrade its error just because JSON.parse accepted the last one.
  if(saved.status!=='VALID')issues.push('RUNTIME_VALIDATION:'+String(saved.status));
  const status=issues.some(x=>x.startsWith('DUPLICATE_ID:'))?'DUPLICATE_ID':issues.some(x=>x.startsWith('SOURCE_UNCONFIRMED:'))?'SOURCE_UNCONFIRMED':issues.length?'INVALID':'VALID';
  return {status,issues,definition:d,sha256:saved.sha256};
}
const paymentKinds={'test-payment':['TEST_PURCHASE'],'diamond-gold-exchange':['GOLD_EXCHANGE'],'staff-draw':['STAFF_GACHA'],'vip-furniture':['VIP_FURNITURE_PURCHASE','VIP_FURNITURE_EQUIP']};
function apply({coverage,inputEvidence,request,report,summary}){
  const preserved=inputEvidence?.featureScope;
  const inventory=validate(preserved?.inventory,'GAME_FEATURE_INVENTORY'),support=validate(preserved?.support,'QA_SUPPORT_DEFINITIONS');
  const buildSource=preserved?.buildSourceValidation;
  if(inventory.status==='VALID'&&support.status==='VALID'){
    const bound=buildSource?.status==='CAPTURED'&&buildSource.buildId===request?.buildId&&/^[a-f0-9]{64}$/.test(buildSource.gameInputsSha256||'');
    for(const [name,list] of [['inventory',inventory],['support',support]])if(!bound||buildSource.validation?.[name]?.status!=='VALID'||buildSource.validation?.[name]?.sourceStatus!=='REFERENCES_FOUND'||buildSource.validation?.[name]?.definitionSha256!==list.sha256){
      list.status='SOURCE_UNCONFIRMED';list.issues.push('BUILD_SOURCE_REFERENCES_UNCONFIRMED');
    }
  }
  const result={...coverage,registryId:'SAME_RUN_GAME_AND_QA_LISTS_V1',inventoryStatus:inventory.status,supportListStatus:support.status,
    inventoryVersion:inventory.definition?.listVersion??null,supportVersion:support.definition?.listVersion??null,
    inventorySha256:inventory.sha256??null,supportSha256:support.sha256??null,inventoryIssues:inventory.issues,supportIssues:support.issues,
    inventoryScope:inventory.definition?.scope??'해당 실행의 기능 목록 미수집. 현재 목록으로 보완하지 않습니다.',
    newFeatureInventoryStatus:inventory.status==='VALID'&&support.status==='VALID'?'COMPARED_SAME_RUN_LISTS':inventory.status,
    newFeatureInventoryLabel:inventory.status==='VALID'&&support.status==='VALID'?'실행 당시 게임·QA 목록 대조':'실행 당시 기능 목록 확인 불완전',
    sourceVerification:preserved?.sourceVerification??'NOT_COLLECTED',
    scope:'작게 등록한 대표 기능의 해당 실행 목록 대조입니다. 자동 전체 발견·게임 전체 지원·정상 판정이 아닙니다.'};
  if(inventory.status!=='VALID'||support.status!=='VALID'){
    result.features=(coverage.features||[]).map(f=>({...f,inventoryBinding:'UNKNOWN_LIST_INVALID_OR_NOT_COLLECTED'}));
    result.unsupportedCount=null;result.unsupportedCountScope='UNKNOWN_LIST_INVALID_OR_NOT_COLLECTED';return result;
  }
  const legacy=new Map((coverage.features||[]).map(f=>[f.id,f])),supported=new Map(support.definition.features.map(f=>[f.id,f]));
  const features=[];
  for(const game of inventory.definition.features){
    if(!game.active)continue;
    const qa=supported.get(game.id);let row={id:game.id,name:game.name,active:true,support:qa?.support??'NOT_REGISTERED',state:'INCOMPLETE',result:null,opportunities:null,evaluations:null,incidents:null,
      inventoryVersion:result.inventoryVersion,supportVersion:result.supportVersion,sourceRefs:game.sourceRefs,source:'SAME_RUN_FEATURE_LIST_COMPARISON'};
    if(!qa||!qa.active||qa.support==='UNSUPPORTED'){row.state='UNSUPPORTED';row.detail=qa?.reason??'게임 목록에 등록돼 있으나 해당 실행의 QA 지원 정의가 없습니다.';}
    else if(qa.coverageId&&legacy.has(qa.coverageId)){row={...row,...legacy.get(qa.coverageId),id:game.id,name:game.name,source:'SAME_RUN_SUPPORTED_CONNECTION_AND_RULE'};}
    else if(qa.coverageId){row.state='CONNECTION_ERROR';row.detail='당시 QA 지원 정의의 기존 검사 연결이 현재 실행 분석에서 누락됐습니다. 신규 기능 미지원으로 숨기지 않습니다.';}
    else if(paymentKinds[game.id]){
      const payment=report?.testPurchase;
      if(!obj(payment)||payment.kind!=='QA_LOCAL_TEST_ONLY')row.detail='이 실행의 로컬 거래 관측 자료가 없습니다. 지원 선언만으로 완료 처리하지 않습니다.';
      else if(typeof payment.runId!=='string'||!payment.runId||payment.runId!==summary?.runId||payment.runId!==request?.runId){row.state='INCOMPLETE';row.detail='거래 자료의 실행 ID가 현재 요청·보고서와 일치하지 않아 이 실행의 검사 결과로 사용하지 않습니다.';}
      else if(payment.available===false){row.state='CONNECTION_ERROR';row.detail='기존 지원 거래 모듈을 사용할 수 없다고 기록했습니다. 미지원 신규 기능으로 바꾸지 않습니다.';}
      else if(!Array.isArray(payment.entries)){row.state='INCOMPLETE';row.detail='거래 기록 목록이 없어 처리 여부를 판정할 수 없습니다.';}
      else{
        const entries=payment.entries.filter(e=>paymentKinds[game.id].includes(e.kind));const complete=entries.filter(e=>e.status==='COMPLETED');
        row.opportunities=entries.length;row.evaluations=complete.length;row.state=complete.length?'CHECKED':entries.some(e=>['INDETERMINATE','CANCELLED'].includes(e.status))?'INCOMPLETE':'NOT_REACHED';
        row.result=complete.length?'OBSERVED_LOCAL_TRANSACTION_PATH':null;row.detail='완료된 실제 로컬 거래 경로의 관측입니다. 거절·취소는 성공이 아니며 운영 결제나 전체 기능 판정이 아닙니다.';
      }
    }else if(game.id==='first-tutorial'){
      const observation=report?.tutorialObservation;
      if(request?.tutorialMode==='skip'){row.state='NOT_REACHED';row.detail='이번 실행은 첫 튜토리얼 생략 설정입니다. 자연 튜토리얼 검사가 아닙니다.';}
      else if(obj(observation)&&Array.isArray(observation.events)&&observation.events.length){row.state='CHECKED';row.evaluations=observation.events.length;row.result='RECORDED_TUTORIAL_OBSERVATIONS';row.detail='동일 실행에서 기록한 튜토리얼 관측만 포함합니다.';}
      else row.detail='튜토리얼 관측 자료가 없거나 충분하지 않습니다.';
    }else{row.detail='제한된 실제 행동 연결은 지원하지만 이번 보고서에 이 기능의 독립적인 업무 평가 결과가 없습니다. 미실행 성공이나 미지원으로 바꾸지 않습니다.';}
    row.stateLabel=labels[row.state];row.inventoryBinding='SAME_RUN_PRESERVED_LISTS';features.push(row);
  }
  for(const f of coverage.features||[])if(!features.some(x=>x.id===f.id))features.push({...f,inventoryBinding:'CROSS_CUTTING_QA_OBSERVATION_OR_CONTROLLED_DECLARATION'});
  result.features=features;result.unsupportedCount=features.filter(x=>x.state==='UNSUPPORTED').length;
  result.unsupportedCountScope='ACTIVE_REGISTERED_GAME_FEATURES_AND_EXPLICIT_DIAGNOSTIC_DECLARATIONS_ONLY';
  result.unmatchedSupportIds=support.definition.features.filter(f=>f.active&&!inventory.definition.features.some(g=>g.id===f.id)).map(f=>f.id);
  return result;
}
function reclassifyUi(ui){
  if(!obj(ui))return ui;
  const result=JSON.parse(JSON.stringify(ui));let updated=0;
  for(const row of result.observations||[]){
    if(row.controlledDiagnostic===true)continue;
    if(row.rule==='TEXT_OVERFLOW'&&row.status==='CANDIDATE'&&!row.textDisplayEvidence){
      row.originalClassification={status:row.status,severity:row.severity??null,reason:row.classificationReason??row.detail??null};
      row.classificationBasis='LEGACY_STRUCTURAL_OVERFLOW_DISPLAY_CLIPPING_UNCOLLECTED';row.severity='LOW';
      row.classificationReason='문자 상자의 구조상 영역 초과 기록입니다. 당시 생성 글리프·마스크·실제 잘림 근거가 미수집되어 표시 문제는 미확정입니다.';
      row.detail=row.classificationReason;updated++;
    }else if(row.rule==='UI_INPUT_OCCLUDED_CENTER'&&!row.navigationOcclusionEvidence){
      row.classificationBasis='CENTER_OCCLUSION_TOP_VIEW_CONTEXT_UNCOLLECTED';
      row.contextAssessment='실제 적중 대상은 기록됐지만 당시 최상위 화면·소유·정착 상태가 없어 정상 배경 차단인지 확정하지 않습니다. 동명 객체는 합치지 않습니다.';updated++;
    }else if(row.rule==='UI_OUTSIDE_DISPLAY'){
      row.classificationBasis='DISPLAY_BOUNDARY_ONLY';row.contextAssessment='화면 경계 밖 배치는 관측됐습니다. 가장자리 디자인 의도·입력 실패는 미확정이며 중심 적중이 있으면 별도로 표시합니다.';updated++;
    }
  }
  result.reclassification={version:'ui-display-context-20261229-v1',updatedRecords:updated,rawRecordsUnchanged:true,
    scope:'해석 문구·검토 우선순위만 보완합니다. 과거 미수집 상태를 현재 런타임의 정상 판정으로 소급하지 않으며 원상태와 개별 인스턴스를 유지합니다.'};
  return result;
}
module.exports={apply,reclassifyUi,validate};
