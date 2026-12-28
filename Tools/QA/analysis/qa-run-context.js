'use strict';

// Registered connections only, not automatic discovery of every game feature.
const crypto=require('node:crypto');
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
    scope:'당시 Player가 읽은 작은 입력만 보존합니다. 과거 누락 값을 현재 Editor CSV로 채우지 않습니다. 계정 값은 명시 캡처 시각의 값이며 전체 시작 상태가 아닙니다.'};
  const uiValid=object(uiObservation)&&uiObservation.schemaVersion===1&&uiObservation.runId===runId&&['OBSERVED','PARTIAL','DISABLED','NOT_REACHED'].includes(uiObservation.status)&&Array.isArray(uiObservation.observations)&&uiObservation.observations.length<=1000;
  const ui=uiValid?{...uiObservation,sourceSha256:hash(uiHash),binding:'SAME_RUN_ID',
    confirmed:uiObservation.observations.filter(x=>x.status==='CONFIRMED').length,candidates:uiObservation.observations.filter(x=>x.status==='CANDIDATE').length,
    incomplete:uiObservation.observations.filter(x=>x.status==='INCOMPLETE').length,expected:uiObservation.observations.filter(x=>x.status==='EXPECTED').length}:
    {schemaVersion:1,runId,purpose,status:uiObservation?'INVALID_OR_UNBOUND':'NOT_COLLECTED',sourceSha256:hash(uiHash),observations:[],screenshots:[],visitedScreens:[],supportedScreens:[],confirmed:null,candidates:null,incomplete:null,expected:null};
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
  return {input,ui,featureCoverage:{schemaVersion:1,registryId:'QA_REGISTERED_CONNECTIONS_20261228_V1',executionPurpose:purpose,recordClass:purpose==='DIAGNOSTIC'?'DIAGNOSTIC':null,features,newFeatureInventoryStatus:'UNKNOWN',
    newFeatureInventoryLabel:'신규 기능 목록 미확인',unsupportedCount:features.filter(x=>x.state==='UNSUPPORTED').length,
    unsupportedCountScope:'REGISTERED_AND_DECLARED_FEATURES_ONLY_NOT_ALL_GAME_FEATURES',scope:'기존 실제 연결 및 해당 실행 기록의 작은 등록 목록입니다. enum 이름이나 기능 목록 부재를 지원 완료·미지원 0개로 해석하지 않습니다.'}};
}
function coverageRows(coverage,runId){const heads=['runId','executionPurpose','recordClass','featureId','featureName','support','state','stateLabel','result','opportunities','evaluations','incidents','source','detail'];return [heads,...coverage.features.map(x=>heads.map(k=>k==='runId'?runId:k==='executionPurpose'?coverage.executionPurpose:k==='recordClass'?coverage.recordClass:k==='featureId'?x.id:k==='featureName'?x.name:x[k]??null))];}
function inputRows(input,runId){const heads=['runId','status','source','catalogSha256','kind','id','name','moneyType','buyPrice','buyScore','baseSellPrice','setId','details'];const rows=[];for(const kind of ['furniture','food','staff'])for(const x of input.catalog?.[kind]||[])rows.push([runId,input.status,input.source,input.catalogSha256,kind,x.id,x.name,x.moneyType,x.buyPrice,x.buyScore,x.baseSellPrice??null,x.setId??null,JSON.stringify(x)]);if(!rows.length)rows.push([runId,input.status,input.source,input.catalogSha256,...Array(9).fill(null)]);return [heads,...rows];}
function uiRows(ui){
  const heads=['runId','purpose','rowType','observationId','rule','status','scene','screen','target','instanceId','text','font','firstUtc','lastUtc','firstFrame','lastFrame','count','observationUtc','observationFrame','screenshotId','captureStatus','captureUtc','captureFrame','captureScene','currentObservedScreens','captureFailureReason','screenshotRelativePath','controlledCaseObservation','detail'];
  const rows=[{rowType:'SCOPE',status:ui.status,count:ui.performance?.samples??null,detail:'전체 관측 상태와 샘플 수입니다. 관측 없음·부분 기록은 이상 없음이나 합격이 아닙니다.'}];
  for(const x of ui.observations){const shot=(ui.screenshots||[]).find(y=>y.id===x.screenshotId);rows.push({...x,rowType:'OBSERVATION',observationId:x.id,captureStatus:shot?.status??null,captureUtc:shot?.captureUtc??null,captureFrame:shot?.captureFrame??null,captureScene:shot?.captureScene??null,currentObservedScreens:shot?.currentObservedScreens??null,captureFailureReason:shot?.failureReason??null,screenshotRelativePath:shot?.reportPath??shot?.path??null});}
  for(const x of ui.controlledCaseObservations||[])rows.push({...x,rowType:'CONTROLLED_CASE',status:'OBSERVATION_OPPORTUNITY_ONLY',count:x.sampleCount,controlledCaseObservation:x,detail:'통제 대상이 실제로 샘플링된 관측 기회입니다. 합격·오탐 없음 판정이 아닙니다.'});
  return [heads,...rows.map(row=>heads.map(k=>k==='runId'?ui.runId:k==='purpose'?ui.purpose:object(row[k])||Array.isArray(row[k])?JSON.stringify(row[k]):row[k]??null))];
}
function render(view){const c=view.featureCoverage,input=view.inputEvidence,ui=view.uiObservation;if(!c)return '';
  const row=x=>'<tr>'+x.map(v=>'<td>'+esc(v)+'</td>').join('')+'</tr>';
  const table=(h,rows)=>'<div class="table-scroll"><table><thead><tr>'+h.map(x=>'<th>'+esc(x)+'</th>').join('')+'</tr></thead><tbody>'+rows+'</tbody></table></div>';
  const provenance=view.analysisProvenance||{};
  const lineage=provenance.sourceAnalysis==='EXPLICIT_SELECTED_ANALYSIS_REANALYZED_FROM_ORIGINAL_RUN'?
    '<p class="note"><strong>분석 구분: 선택한 원분석의 재분석본</strong> · 원분석을 보존한 별도 결과입니다.</p><details><summary>연결한 원분석 확인</summary><p>원분석 ID <code>'+esc(provenance.originalAnalysisId)+'</code></p><p>원분석 SHA256 <code>'+esc(provenance.originalAnalysisSha256)+'</code></p><p>보존 위치 '+esc(provenance.originalAnalysisRelativePath)+'</p></details>':
    '<p class="muted">분석 구분: 실행 기록 분석 · 원분석을 선택하지 않은 분석입니다.</p>';
  let body='<section><h2>실행 당시 데이터와 분석 이력</h2>'+lineage+'<p>입력 보존: <strong>'+esc(({CAPTURED:'실제 Player 입력 보존',NOT_COLLECTED:'당시 입력 미수집',INVALID_OR_UNBOUND:'입력 식별 일치 확인 못함'})[input.status]||input.status)+'</strong> · 목적 '+esc(({NORMAL_PLAY:'일반 성향 플레이',UI_FOCUS:'UI 집중점검',DIAGNOSTIC:'통제 진단'})[input.purpose]||input.purpose)+' · 가격표 SHA256 <code>'+esc(input.catalogSha256)+'</code></p><p>'+esc(input.scope)+'</p><p>상품명은 이 실행의 보존 입력만 사용합니다. 당시 이름이 없으면 ID와 이름 미확인으로 표시합니다.</p><details><summary>보존한 가격·상품명</summary>'+table(['종류','상품','가격','재화'],['furniture','food','staff'].flatMap(kind=>(input.catalog?.[kind]||[]).map(x=>row([kind,(x.name||'이름 미확인')+' / '+x.id,x.buyPrice,x.moneyType]))).join(''))+'</details><details><summary>분석 형식·도구 식별</summary><p>보고서 형식 '+esc(view.analysisProvenance?.reportFormatVersion)+' · 분석기 '+esc(view.analysisProvenance?.analyzerSha256)+' · 원 실행 '+esc(view.runId)+'</p></details><p>재분석은 별도 폴더에 생성합니다. 원 보고서·원 실행 파일을 변경하지 않습니다.</p></section>';
  body+='<section><h2>기능별 검사 범위</h2><p class="note">검사함은 정상 판정이 아닙니다. 결과를 별도 열에서 확인하세요. <strong>'+esc(c.newFeatureInventoryLabel)+'</strong> · 이 표는 게임 전체 기능 목록이 아닙니다.</p>'+table(['기능','이번 범위','검사 결과','기회 / 평가','근거'],c.features.map(x=>row([x.name+' / '+x.id,x.stateLabel,RESULTS[x.result]||x.result||'판정 없음',(x.opportunities??'미확인')+' / '+(x.evaluations??'미확인'),x.source])).join(''))+'<p class="muted">'+esc(c.scope)+'</p></section>';
  body+='<section><h2>문자·UI 관측과 대표 화면</h2><p>관측 상태 <strong>'+esc(UI_STATES[ui.status]||ui.status)+'</strong> · 규칙상 확인 '+esc(ui.confirmed)+' · 사람이 확인할 후보 '+esc(ui.candidates)+' · 관찰 불완전 '+esc(ui.incomplete)+'</p><p>관측한 화면: '+esc((ui.visitedScreens||[]).map(x=>x.name||x.id).join(', ')||'미수집')+'</p><p>미방문 지원 화면: '+esc((ui.supportedScreens||[]).filter(x=>!(ui.visitedScreens||[]).some(v=>v.id===(x.id||x))).map(x=>x.name||x.id||x).join(', ')||'목록 없음 또는 모두 방문')+'</p><p>관측 샘플 '+esc(ui.performance?.samples)+' · 평균 비용 '+esc(ui.performance?.meanCostMs)+'ms · 최대 '+esc(ui.performance?.maxCostMs)+'ms</p>';
  for(const x of ui.observations){const shot=(ui.screenshots||[]).find(y=>y.id===x.screenshotId);body+='<details><summary>'+esc(x.rule)+' · '+esc(UI_STATES[x.status]||x.status)+' · '+esc(x.target)+'</summary><p>'+esc(x.detail)+'</p><p>'+esc(x.scene)+' / '+esc(x.screen)+' · '+esc(x.firstUtc)+' ~ '+esc(x.lastUtc)+' · '+esc(x.count)+'회</p><pre>'+esc(JSON.stringify({text:x.text,font:x.font,rect:x.rect,observationUtc:x.observationUtc,observationFrame:x.observationFrame},null,2))+'</pre>';
    if(shot?.reportPath)body+='<img style="max-width:100%;height:auto" src="'+esc(shot.reportPath)+'" alt="'+esc(x.rule+' 대표 화면')+'"><p>관측 '+esc(shot.observationUtc)+' / frame '+esc(shot.observationFrame)+' · 실제 캡처 '+esc(shot.captureUtc)+' / frame '+esc(shot.captureFrame)+' · 캡처 장면 '+esc(shot.captureScene)+'</p>';
    else body+='<p>대표 화면: '+esc(shot?.failureReason||'이 관측에 연결된 캡처 없음')+'</p>';body+='</details>';}
  if(!ui.observations.length)body+='<p class="note">관측 결과가 없다는 사실만으로 문자·UI 이상 없음으로 판정하지 않습니다. 관측 상태와 방문 화면을 확인하세요.</p>';
  if(ui.controlledCaseObservations?.length)body+='<details><summary>통제 대상의 실제 관측 기회 · 합격 판정 아님</summary>'+table(['대상','관측 샘플','확인한 형태','첫·마지막 프레임'],ui.controlledCaseObservations.map(x=>row([x.target,x.sampleCount,(x.observedAs||[]).join(', '),x.firstFrame+' / '+x.lastFrame])).join(''))+'<p>실제로 샘플링된 대상과 범위입니다. 사례를 만들었다는 사실이나 샘플 횟수를 검출 성공·오탐 없음으로 바꾸지 않습니다.</p></details>';
  const linked=new Set(ui.observations.map(x=>x.screenshotId).filter(Boolean));
  for(const shot of ui.screenshots||[])if(shot.reportPath&&!linked.has(shot.id))body+='<details><summary>대표 관측 화면 · '+esc(shot.id)+'</summary><img style="max-width:100%;height:auto" src="'+esc(shot.reportPath)+'" alt="대표 관측 화면"><p>관측 '+esc(shot.observationUtc)+' / frame '+esc(shot.observationFrame)+' · 실제 캡처 '+esc(shot.captureUtc)+' / frame '+esc(shot.captureFrame)+'</p><p>해당 시점의 대표 화면이며 이상 발생 순간이나 전체 화면 검사 완료를 뜻하지 않습니다.</p></details>';
  return body+'<details><summary>관측 한도·비용·캡처 상태</summary><pre>'+esc(JSON.stringify({limits:ui.limits,performance:ui.performance,screenshots:ui.screenshots},null,2))+'</pre></details></section>';
}
module.exports={context,coverageRows,inputRows,uiRows,render,STATES};
