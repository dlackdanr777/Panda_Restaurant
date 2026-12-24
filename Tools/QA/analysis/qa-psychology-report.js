'use strict';
// Offline report, no Unity process, game writes, payments, or source log changes.
const fs=require('fs'),path=require('path'),crypto=require('crypto');
const {analyze,normalizeConfig}=require('./qa-psychology');
const esc=s=>String(s??'미수집').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const hash=b=>crypto.createHash('sha256').update(b).digest('hex');
const workspace=path.resolve(__dirname,'../../..');
function contains(parent,child) {
  const r=path.relative(parent.toLowerCase(),child.toLowerCase());
  return r==='' || (!r.startsWith('..'+path.sep) && r!=='..' && !path.isAbsolute(r));
}
function safePath(value,kind) {
  const p=path.resolve(value);
  if (!contains(workspace,p)) throw Error('Path is outside QA workspace');
  const rel=path.relative(workspace,p), parts=rel?rel.split(path.sep):[];
  let current=workspace;
  const root=fs.lstatSync(current);
  if(root.isSymbolicLink() || !root.isDirectory()) throw Error('QA workspace is not a real directory');
  if(path.resolve(fs.realpathSync.native(workspace)).toLowerCase()!==workspace.toLowerCase()) throw Error('QA workspace ancestor resolves through a link');
  for(let i=0;i<parts.length;i++) {
    current=path.join(current,parts[i]);
    let s;
    try { s=fs.lstatSync(current); }
    catch(e) {
      if(e.code==='ENOENT' && kind==='new-directory' && i===parts.length-1) return p;
      throw e;
    }
    if(s.isSymbolicLink()) throw Error('Links and junctions are not permitted');
    if(i<parts.length-1 && !s.isDirectory()) throw Error('Parent is not a directory');
    if(i===parts.length-1) {
      if(kind==='new-directory') throw Error('Output directory already exists');
      if(kind==='directory' && !s.isDirectory()) throw Error('Input is not a directory');
      if(kind==='file' && !s.isFile()) throw Error('Input is not a file');
    }
  }
  if(kind==='new-directory') throw Error('Output directory already exists');
  if(kind==='file' && !parts.length) throw Error('Input is not a file');
  return p;
}
function report(dir,out,configPath,mode='base',noLink=false,riskMode='continue') {
  dir=safePath(dir,'directory'); out=safePath(out,'new-directory'); configPath=safePath(configPath,'file');
  if(contains(dir,out) || contains(out,dir) || contains(out,configPath)) throw Error('Output and inputs must be separate');
  const summaryPath=safePath(path.join(dir,'summary.json'),'file'),economyPath=safePath(path.join(dir,'growth-economy.json'),'file');
  const summaryBytes=fs.readFileSync(summaryPath),economyBytes=fs.readFileSync(economyPath);
  const config=normalizeConfig(JSON.parse(fs.readFileSync(configPath,'utf8'))); if(noLink) config.collection.linkEnabled=false;
  const data=analyze(JSON.parse(summaryBytes),JSON.parse(economyBytes),config,{mode,riskMode});
  data.sources={summarySha256:hash(summaryBytes),growthEconomySha256:hash(economyBytes),sourceRelationship:'같은 분석 폴더의 파일. 경제 파일은 독립 실행 ID가 없어 추가 검증하지 못함.'};
  const files=render(data,config);
  fs.mkdirSync(out,{recursive:false});
  for(const [name,text] of Object.entries(files)) fs.writeFileSync(path.join(out,name),text,{encoding:'utf8',flag:'wx'});
  return {runId:data.runId,events:data.estimate.timeline.length,status:data.estimate.status,out};
}
function renderPosthoc(data,config) {
  const mode=data.mode;
  const header=['sequence','ledger_seconds','observed_kind','observed_gold_delta','observed_gold_after','estimated_fun','estimated_collection','estimated_dropout_partial'];
  const rows=data.estimate.timeline.map((x,i)=>[x.sequence,x.ledgerSeconds,data.observation.events[i].kind,data.observation.events[i].observedGoldDelta,data.observation.events[i].observedGoldAfter,x.model.fun,x.model.collection,x.model.dropoutRiskPartial]);
  const csv=[header,...rows].map(r=>r.map(x=>'"'+String(x??'').replace(/"/g,'""')+'"').join(',')).join('\r\n')+'\r\n';
  const events=data.estimate.timeline, last=events.at(-1)?.model, end=events.at(-1)?.ledgerSeconds||1;
  const pts=k=>events.map(x=>`${round2(45+710*x.ledgerSeconds/end)},${round2(210-1.8*x.model[k])}`).join(' ');
  const chart=events.length?`<svg viewBox="0 0 790 235" role="img" aria-label="원장 시각별 가상 점수"><line x1="45" y1="210" x2="755" y2="210" stroke="#aab"/><line x1="45" y1="30" x2="45" y2="210" stroke="#aab"/><text x="7" y="35">100</text><text x="20" y="212">0</text><polyline fill="none" stroke="#0b7188" stroke-width="3" points="${pts('fun')}"/><polyline fill="none" stroke="#bb4d3b" stroke-width="3" points="${pts('collection')}"/><polyline fill="none" stroke="#8855aa" stroke-width="3" points="${pts('dropoutRiskPartial')}"/></svg>`:'<p>계산할 관측이 없습니다.</p>';
  const html=`<!doctype html><html lang="ko"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>가상 심리 가설 분석</title><style>body{font-family:system-ui,sans-serif;color:#17304b;max-width:1040px;margin:36px auto;padding:0 20px;line-height:1.65}h1{font-size:30px}.note{background:#fff2d5;padding:16px;border-radius:8px}.cards{display:flex;gap:12px;flex-wrap:wrap}.card{background:#edf5f7;padding:16px;min-width:180px;border-radius:8px}strong{font-size:26px;display:block}svg{width:100%;height:auto;background:#f7fafb}table{border-collapse:collapse;width:100%}td,th{padding:8px;border-bottom:1px solid #ccd;text-align:left}</style><h1>가상 심리 가설 분석</h1><p>실행 ${esc(data.runId)} · 기획 가정 ${esc(mode)} · 게임 원본 판정 ${esc(data.sourceVerdict)} · 관측 ${events.length}건</p><p class="note">이 그래프는 게임 원장 일부에 임의의 기획 계수를 적용한 모형입니다. 실제 이용자의 재미·감정·이탈률·매출을 측정하거나 예측한 결과가 아닙니다. 행동과 실제 게임, 결제를 변경하지 않았습니다.</p><h2>가정에 따른 변화</h2><p>청록: 재미 · 빨강: 수집 욕구 · 보라: 이탈 위험 부분 추정 / 가로축: 원장 처리 시간</p>${chart}<div class="cards"><div class="card">마지막 가상 재미<strong>${esc(last?.fun)}</strong></div><div class="card">마지막 가상 수집 욕구<strong>${esc(last?.collection)}</strong></div><div class="card">마지막 부분 이탈 지수<strong>${esc(last?.dropoutRiskPartial)}</strong></div></div><p>가상 과금 고려: ${esc(last?.paymentInterest?.status)}. 상품·무료 대안 등이 없는 경우 미확정이며, 무료 전용 가상 플레이어는 구매하지 않습니다.</p><h2>관측과 해석 구분</h2><p>원장에 남은 Gold 변동만 확인했습니다. 구매 차감은 물건 획득 완료를 보장하지 않습니다. 거래 기록의 누락 가능성과 관측 사이 상태는 미확인입니다.</p><table><tr><th>순번</th><th>원장 시간(초)</th><th>관측된 분류</th><th>Gold 변동</th><th>가상 재미</th></tr>${rows.map(r=>`<tr><td>${esc(r[0])}</td><td>${esc(round2(r[1]))}</td><td>${esc(r[2])}</td><td>${esc(r[3])}</td><td>${esc(r[5])}</td></tr>`).join('')}</table><h2>판정의 한계</h2><ul>${data.estimate.limitations.map(x=>`<li>${esc(x)}</li>`).join('')}</ul><p>원본 판정 ${esc(data.sourceVerdict)} · 분석 설정 SHA-256 ${esc(data.modelConfigHash)} · 이탈 임계점: ${esc(data.estimate.dropout.status)}</p></html>`;
  return {'psychology.json':JSON.stringify(data,null,2)+'\n','psychology.csv':csv,'psychology.html':html,'psychology-config.json':JSON.stringify(config,null,2)+'\n'};
}
function render(data,config) {
  const files=renderPosthoc(data,config),r=data.runtime||{status:'NOT_RECORDED',behaviorApplied:null};
  const show=x=>x===null||x===undefined?'미확정':String(x),flag=x=>x===true?'적용 관측':x===false?'미적용 관측':'미관측';
  const decisions=r.decisions||[],inputs=r.inputs||[];
  const body=decisions.slice(0,32).map(d=>'<tr>'+[d.currentInputSequence,
    (d.baseSelectedKey||'선택 없음')+' → '+(d.selectedKey||'명시 대기/선택 없음'),
    '점수 '+show(d.selectedCorrection)+' / 대기 '+show(d.delayCorrectionSeconds)+'초',
    flag(d.appliedInDecision)+(d.waiting===true?' · 의도 대기':''),
    d.dispatch?.accepted===true?'접수 관측':d.dispatch?.accepted===false?'거절 관측':'접수 미관측'].map(x=>'<td>'+esc(x)+'</td>').join('')+'</tr>').join('');
  const observedInputs=inputs.slice(0,16).map(x=>'<tr>'+[x.inputSequence,x.inputKind,x.reference,JSON.stringify(x.beforeState),JSON.stringify(x.afterState)].map(v=>'<td>'+esc(show(v))+'</td>').join('')+'</tr>').join('');
  const section='<section><h2>실행 중 동적 모델 적용 관측</h2><p class="note">'+esc(r.status)+' · 모드 '+esc(show(r.mode))+' · 시나리오 '+esc(show(r.scenario))+' · 위험 관찰 '+esc(show(r.riskMode))+' · 실제 의사결정 사용 '+esc(flag(r.behaviorApplied))+'. 설정 ON이나 아래 사후 그래프만으로 적용을 확정하지 않습니다. 선택이 같아도 보정 사용은 별도입니다. 접수는 게임 효과 완료가 아닙니다.</p><p>입력 '+esc(show(r.inputCount))+' · 의사결정 '+esc(show(r.decisionCount))+' · 적용 '+esc(show(r.appliedDecisionCount))+' · 선택 변경 '+esc(show(r.changedSelectionCount))+' · 의도 대기 '+esc(show(r.waitingDecisionCount))+' · 접수 연결 '+esc(show(r.acceptedDispatchCount))+' · 모델 종료 적용 '+esc(show(r.endApplied))+'</p><p>모델 '+esc(show(r.modelVersion))+' · 원 설정 '+esc(show(r.rawConfigSha256))+' · 실행 결합 설정 '+esc(show(r.boundConfigSha256))+'</p><table><tr><th>입력 순번</th><th>기존 선택 → 실제 선택</th><th>실제 보정</th><th>계산 사용</th><th>후속 요청</th></tr>'+body+'</table><h3>관측 사건과 가상 상태 전후</h3><table><tr><th>입력</th><th>사건 종류</th><th>기존 사건 참조</th><th>전</th><th>후</th></tr>'+observedInputs+'</table><p>표는 보존된 일부 기록이며 입력/판단 시계와 원장 시계를 서로 빼지 않습니다. MODEL_HYPOTHESIS 종료는 가정상 종료 정보이며 게임 크래시나 실제 사람의 이탈이 아닙니다. 원 Player 판정은 보존합니다.</p></section>';
  files['psychology.html']=files['psychology.html'].replace('<h2>가정에 따른 변화</h2>',section+'<h2>사후 가정에 따른 변화</h2>').replace('행동과 실제 게임, 결제를 변경하지 않았습니다.','이 사후 계산 자체는 행동·게임 규칙·결제를 변경하지 않습니다. 실행 중 적용은 별도 관측 표로 확인합니다.');
  const header=['sequence','ledger_seconds','observed_kind','observed_gold_delta','observed_gold_after','estimated_fun','estimated_collection','estimated_dropout_partial',
    'record_type','runtime_mode','runtime_scenario','runtime_risk_mode','runtime_model_version','runtime_behavior_applied','decision_id','input_sequence','processing_seconds','base_selected_key','selected_key','selection_changed','applied_in_decision','waiting','selected_correction','delay_correction_seconds','accepted','input_kind','before_state_json','after_state_json','runtime_state_json',
    'raw_config_sha256','bound_config_sha256','runtime_status','hypothetical_end_reason','hypothetical_end_requested_reason','observed_play_seconds'];
  const meta=[r.mode,r.scenario,r.riskMode,r.modelVersion,r.behaviorApplied];
  const rows=data.estimate.timeline.map((x,i)=>[x.sequence,x.ledgerSeconds,data.observation.events[i].kind,data.observation.events[i].observedGoldDelta,data.observation.events[i].observedGoldAfter,x.model.fun,x.model.collection,x.model.dropoutRiskPartial,'POSTHOC_ESTIMATE',...meta]);
  for(const d of decisions)rows.push([null,null,null,null,null,null,null,null,'RUNTIME_DECISION',...meta,d.decisionId,d.currentInputSequence,d.processingSeconds,d.baseSelectedKey,d.selectedKey,d.selectionChanged,d.appliedInDecision,d.waiting,d.selectedCorrection,d.delayCorrectionSeconds,d.dispatch?.accepted??null,null,null,null,JSON.stringify(d.state)]);
  for(const x of inputs)rows.push([null,x.ledgerProcessingSeconds,null,null,null,null,null,null,'RUNTIME_INPUT',...meta,null,x.inputSequence,null,null,null,null,null,null,null,null,null,x.inputKind,JSON.stringify(x.beforeState),JSON.stringify(x.afterState),null]);
  const runtimeSummary=Array(header.length).fill(null);runtimeSummary[8]='RUNTIME_SUMMARY';meta.forEach((x,i)=>runtimeSummary[9+i]=x);
  runtimeSummary[28]=JSON.stringify(r.lastState??r.initialState??null);
  [r.rawConfigSha256,r.boundConfigSha256,r.status,r.hypotheticalEndReason,r.hypotheticalEndRequestedReason,r.observedPlaySeconds].forEach((x,i)=>runtimeSummary[29+i]=x);
  rows.push(runtimeSummary);
  const cell=x=>{let value=x===null||x===undefined?'':String(x);if(typeof x==='string'&&/^[=+\-@\t\r]/.test(value))value="'"+value;return '"'+value.replace(/"/g,'""')+'"';};
  files['psychology.csv']=[header,...rows].map(row=>header.map((_,i)=>cell(row[i])).join(',')).join('\r\n')+'\r\n';
  return files;
}
function round2(n){return Math.round(n*100)/100;}
if(require.main===module){
  const [input,out,config=path.join(__dirname,'qa-psychology-default.json'),mode='base',link='linked',risk='continue']=process.argv.slice(2);
  if(!input||!out||!['linked','unlinked'].includes(link)||!['continue','stop-at-threshold'].includes(risk)) throw Error('Usage: node qa-psychology-report.js ANALYSIS_DIR NEW_OUTPUT_DIR [CONFIG_JSON] [conservative|base|positive] [linked|unlinked] [continue|stop-at-threshold]');
  process.stdout.write(JSON.stringify(report(input,out,config,mode,link==='unlinked',risk))+'\n');
}
module.exports={report,render};
