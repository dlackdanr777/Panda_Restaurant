'use strict';

// Reader presentation only. Every quantity and judgment is supplied by the
// existing same-run analysis. Nothing here scores choices or changes gameplay.
const {buildUiCards,renderUiCards}=require('./qa-a8-ui-evidence');
const interactions=require('./qa-a8-interactions');
const esc=x=>String(x??'미기록').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const n=x=>typeof x==='number'&&Number.isFinite(x)?x:null;
const fmt=x=>n(x)===null?'미기록':x.toLocaleString('ko-KR',{maximumFractionDigits:2});
const sum=xs=>xs.some(x=>!Number.isSafeInteger(x))?null:xs.reduce((a,b)=>Number.isSafeInteger(a+b)?a+b:NaN,0);
const p=x=>'<p>'+esc(x)+'</p>';
const q=(value,unit='')=>fmt(value)+(n(value)===null?'':unit);
const quantity=(value,unit='')=>esc(fmt(value))+(n(value)===null?'':'<small>'+esc(unit)+'</small>');
const metrics=rows=>'<div class="reader-metrics">'+rows.map(([label,value,unit])=>'<div class="reader-metric"><span>'+esc(label)+'</span><strong>'+quantity(value,unit)+'</strong></div>').join('')+'</div>';
const card=(title,body,cls='reader-card')=>'<article class="'+cls+'"><h3>'+esc(title)+'</h3>'+body+'</article>';
const fix=x=>'<div class="reader-inline-fix"><span>개선안</span>'+p(x)+'</div>';
const header=(label,title,lead,scope)=>'<header class="reader-panel-head"><p class="reader-kicker">'+esc(label)+'</p><h2>'+esc(title)+'</h2><p class="reader-lead">'+esc(lead)+'</p>'+(scope?'<p class="reader-scope">'+esc(scope)+'</p>':'')+'</header>';
const note=x=>'<p class="reader-note">'+esc(x)+'</p>';
const labelNames={QuestStaffGrant:'무료 직원 받기',StaffEquip:'직원 배치',StaffUpgrade:'직원 성장',StaffDraw:'직원 뽑기',BuyGoal:'가구 구매',OpenGoalShop:'가구 선택',RecipeBuy:'레시피 구매',RecipeUpgrade:'레시피 성장',RecipeOpen:'레시피 선택',Call:'손님 호출',Collect:'코인 수거',Wait:'기다리기',TestPurchase:'테스트 다이아 구매',ExchangeGold:'골드 교환'};
// Same display names as Utility.GachaItemRankStringConverter; original rank
// identifiers remain in the developer records and unchanged JSON/CSV.
const rankNames={Normal1:'노말',Normal2:'노말',Rare:'레어',Unique:'유니크',Special:'스페셜'};
const categoryNames={occlusion:'버튼 가림',overlap:'화면 겹침',text:'글자 표시',outside:'화면 밖',other:'기타 관측'};
const categoryFor=rule=>rule==='UI_INPUT_OCCLUDED_CENTER'||rule==='UI_MISS'?'occlusion':rule==='UI_OVERLAP'?'overlap':rule==='UI_OUTSIDE_DISPLAY'?'outside':/TEXT|GLYPH/.test(rule||'')?'text':'other';
const validImage=s=>s&&/^[a-f0-9]{64}$/i.test(s.sha256||'')&&/^ui-evidence\/[A-Za-z0-9_-]+\.png$/.test(s.reportPath||'');
const safeJson=x=>JSON.stringify(x).replace(/</g,'\\u003c').replace(/\u2028/g,'\\u2028').replace(/\u2029/g,'\\u2029');

function readerFacts(view,names,context,records){
  const e=view.personaEvaluation,source=context.personaEvidence;
  const opportunities=e?.sourceBinding==='SAME_RUN_REPORT_HASH'&&source?.runId===view.runId&&Array.isArray(source.opportunities)?source.opportunities:[];
  const named=id=>names[id]||'이름이 기록되지 않은 대상';
  const choice=c=>!c?'선택 미기록':c.action==='StaffDraw'?(c.targetId==='Single'?'직원 1회 뽑기':c.targetId==='Multi'?'직원 묶음 뽑기':'직원 뽑기'):c.action==='Wait'?'기다리기':c.action?.startsWith('Staff')||c.action==='QuestStaffGrant'?(labelNames[c.action]||'직원 행동')+' · '+named(String(c.targetId||'').split('/').find(x=>/^STAFF[A-Za-z0-9_]*$/.test(x))):named(c.targetId);
  const cases=(e?.rows||[]).filter(r=>r.status==='VIOLATED').map(r=>{
    const raw=opportunities.find(o=>o.id===r.id),candidates=(raw?.candidates||[]).filter(c=>c.eligible===true),selected=candidates.find(c=>c.key===r.selectedKey);
    const alternatives=candidates.filter(c=>c.key!==r.selectedKey&&(e.policyId!=='persona-staff'||c.staffAction===true));
    const decision=context.report?.runId===view.runId?(context.report.events||[]).find(d=>d.kind==='행동 선택'&&typeof d.detail==='string'&&d.detail.startsWith(r.selectedKey+':')&&n(d.processingSeconds)!==null&&n(r.decisionSeconds)!==null&&Math.abs(d.processingSeconds-r.decisionSeconds)<0.000001):null;
    const loggedScores={};
    const scoreText=decision?.detail?.match(/후보점수 (.*?); 상점기준/)?.[1];
    if(scoreText)for(const c of candidates){const key=c.key.replace(/[.*+?^${}()|[\]\\]/g,'\\$&'),match=scoreText.match(new RegExp('(?:^|,)'+key+'=(-?\\d+(?:\\.\\d+)?)(?=,|$)'));if(match)loggedScores[c.key]=Number(match[1]);}
    return {row:r,raw,selected,alternatives,choice,decision,loggedScores};
  });
  const completed=records.draws.items.filter(r=>r.completed),drawRows=[];
  for(const draw of completed)for(const r of draw.results||[])drawRows.push({order:drawRows.length+1,name:r.name||'직원 이름 미기록',grade:rankNames[r.rank]||'등급 이름 미기록',result:r.isNew===true?'신규':r.isNew===false?'중복':'미기록',tokens:r.pandaTokenReward});
  const drawsComplete=records.draws.unitCount!==null&&drawRows.length===records.draws.unitCount;
  return {e,opportunities,cases,named,choice,drawRows,drawsComplete,completed,
    uiCards:buildUiCards(view),stall:(view.observations?.issues||[]).filter(r=>r.code==='E101'),
    staffComplete:(e?.rows||[]).filter(r=>r.effectStatus==='COMPLETED'&&String(r.selectedKey).startsWith('StaffEquip|'))};
}

function choiceExplanation(facts){
  if(!facts.cases.length)return '<div class="reader-inline-summary"><h3>선택을 해석하는 범위</h3>'+p(facts.e?.judgedOpportunities>0?'이번 자료에서 판정한 선택과 실제 행동 완료는 서로 다른 결과입니다. 판정하지 못한 기회와 장기 성향 효과는 별도로 남깁니다.':'판정 가능한 선택 자료가 충분하지 않습니다. 미판정을 올바른 선택이나 0점으로 바꾸지 않습니다.')+'</div>';
  return facts.cases.map((c,i)=>{
    const alt=c.alternatives[0],staff=facts.e?.policyId==='persona-staff',price=x=>n(x?.price)===null?'가격 미기록':q(x.price,x.currency==='Dia'?'D':x.currency==='Gold'?'G':' '+(x.currency||'재화 미기록'));
    const equal=c.selected&&alt&&n(c.selected.price)!==null&&c.selected.price===alt.price&&c.selected.currency===alt.currency;
    const selectedScore=c.selected?c.loggedScores[c.selected.key]:null,alternativeScore=alt?c.loggedScores[alt.key]:null;
    const scoreNote=n(selectedScore)!==null?'실제로 고른 후보의 기록 점수는 '+fmt(selectedScore)+'입니다. '+(n(alternativeScore)!==null?'다른 후보의 기록 점수는 '+fmt(alternativeScore)+'입니다. 두 점수의 가중치별 기여와 최종 계산 이유까지 설명하는 자료는 아닙니다.':'비교할 다른 후보의 점수는 요약 기록에 없어 최종 비교를 완성할 수 없습니다.'):c.decision?'선택 당시의 요약 기록은 있지만 두 후보의 비교 점수를 모두 확인하지 못했습니다.':'이 선택과 같은 판단 시점으로 연결할 계산 이유 기록은 확인하지 못했습니다.';
    const intro=staff&&c.selected?.action==='OpenGoalShop'?'직원 대신 가구를 고른 선택':'평가 기준과 다른 선택';
    return '<article class="reader-case"><div class="reader-case-head"><h3>'+esc(intro+(facts.cases.length>1?' '+(i+1):''))+'</h3><span>'+esc(c.raw?'당시 적격 후보를 함께 확인했습니다':'당시 후보의 상세 자료 미수집')+'</span></div>'+
      '<div class="reader-choice-grid"><div class="reader-choice"><span>'+esc(staff?'함께 가능했던 직원 행동':'다른 적격 선택')+'</span><strong>'+esc(facts.choice(alt))+'</strong><b>'+esc(price(alt))+'</b></div><div class="reader-choice reader-choice-actual"><span>실제로 고른 선택</span><strong>'+esc(facts.choice(c.selected))+'</strong><b>'+esc(price(c.selected))+'</b></div></div>'+p(equal?'두 선택의 기록 가격은 같습니다. 더 저렴해서 골랐다고 설명할 수 없습니다.':'가격과 선택 가능한 범위는 당시 기록된 값만 사용합니다. 가격 차이만으로 선택 원인을 확정하지 않습니다.')+
      '<div class="reader-inline-summary"><h3>확인된 내용과 아직 모르는 이유</h3>'+p(c.row.effectStatus==='COMPLETED'?'선택 접수와 연결된 후속 완료 근거가 있습니다. 마지막 보유 상태나 모든 행동의 완료를 뜻하지는 않습니다.':'선택 기록과 후속 완료 여부를 구분해야 합니다.')+p(scoreNote)+p('최종 비교 이유를 충분히 확인할 수 없습니다. 성향 가중치·재화 부족·심리 상태 중 무엇이 원인인지 임의로 설명하지 않습니다.')+fix('비교한 선택들의 평가 점수와 최종 선택 이유를 같은 기회에 함께 남기는 안을 검토합니다. 의도한 선택 기준이 최종 행동까지 적용됐는지 확인한 뒤, 의도하지 않은 선택일 때만 해당 연결을 보완합니다. 이번 보고서에서 규칙이나 가격을 바꾸지는 않았습니다.')+'</div></article>';
  }).join('');
}

function evaluationPanel(view,model,facts){
  const e=facts.e,rows=e?.rows||[],ok=rows.filter(r=>r.status==='SATISFIED'),bad=rows.filter(r=>r.status==='VIOLATED'),missing=e?.missingOpportunities;
  const scope=n(e?.score)===null?'전체 성향 점수 보류 · '+(n(missing)===null?'미판정 수 미수집':'미판정 '+fmt(missing)+'건'):'기록된 비교 기회의 평가';
  const title=e?.judgedOpportunities>0?(bad.length?'기준에 맞춘 선택과 다른 선택을 함께 확인하세요':'판정한 선택은 성향 기준에 맞았습니다'):'성향을 평가할 선택 자료가 부족합니다';
  const lead=e?.judgedOpportunities>0?'판정한 '+fmt(e.judgedOpportunities)+'번 중 '+fmt(ok.length)+'번이 기준에 맞고 '+fmt(bad.length)+'번은 기준과 달랐습니다.':'선택 기회가 없었던 경우와 기록이 부족했던 경우를 구분합니다.';
  const byKind={};for(const r of ok){const kind=String(r.selectedKey||'').split('|')[0];byKind[kind]=(byKind[kind]||0)+1;}
  return header('성향 평가',title,lead,scope)+'<div class="reader-score-layout"><div class="reader-score"><span>'+esc(model.score.criterionLabel)+'</span><strong>'+quantity(model.score.value,' / 100')+'</strong><p>'+esc(model.score.scopeText)+'</p></div>'+metrics([['기준 충족',e?ok.length:null,'회'],['기준 미충족',e?bad.length:null,'회'],['미판정',missing,'회']])+'</div>'+
    card('어떤 기준으로 확인했나요?',p(e?.criterion?.description||'이 실행에 적용된 평가 규칙 설명이 기록되지 않았습니다.')+p(e?.criterion?.exceptions||'선택 기회와 실제 실행 자료의 범위를 먼저 확인하세요.'))+
    '<div class="reader-composition"><h3>기준에 맞춘 선택의 구성</h3>'+p(Object.keys(byKind).length?Object.entries(byKind).map(([kind,count])=>(labelNames[kind]||'기록된 행동')+' '+fmt(count)+'회').join(' · '):'판정한 선택의 구성은 미기록입니다.')+'</div>'+choiceExplanation(facts)+note('기회별 판단과 직원 업무·구매의 실제 완료는 별개입니다. 짧은 기록으로 인간 심리나 장기 수익을 입증하지 않습니다.');
}

function walletPanel(view,model){
  const t=view.testPurchase||{},entries=t.entries||[],bound=t.available===true&&['OFF','OBSERVED'].includes(t.status),complete=entries.filter(x=>x.status==='COMPLETED');
  const amountFor=kind=>bound?sum(complete.filter(x=>x.kind===kind).map(x=>n(x.diamondDelta)===null?null:Math.max(0,-x.diamondDelta))):null;
  const draw=amountFor('STAFF_GACHA'),vip=amountFor('VIP_FURNITURE_PURCHASE'),exchange=amountFor('GOLD_EXCHANGE'),packages=complete.filter(x=>x.kind==='TEST_PURCHASE'),gold=model.wallet.gold,dia=model.wallet.diamonds;
  const packageGroups=new Map();for(const row of packages){const key=JSON.stringify([n(row.grantedDiamonds),n(row.virtualKrw)]);const group=packageGroups.get(key)||{diamonds:n(row.grantedDiamonds),price:n(row.virtualKrw),count:0};group.count++;packageGroups.set(key,group);}
  const packageExplanation=bound?(packages.length?[...packageGroups.values()].map(g=>q(g.diamonds,'D')+' 지급 패키지 · '+q(g.price,'원')+' × '+fmt(g.count)+'회').join(' / '):'완료된 테스트 패키지 구매 기록은 없습니다.'):'지급 패키지 자료 미수집';
  const dominant=n(draw)!==null&&draw>0&&n(dia.used)!==null&&draw>dia.used/2;
  const flow=(label,w,unit)=>card(label,'<div class="reader-wallet-flow"><div><span>성장 시작</span><strong>'+quantity(w.start,unit)+'</strong></div><span aria-hidden="true">→</span><div><span>마지막 기록</span><strong>'+quantity(w.end,unit)+'</strong></div></div>'+note('기록된 사용 '+q(w.used,unit)+' · '+w.inflowText));
  return header('지갑',dominant?'사용한 다이아 대부분은 직원 뽑기에 들어갔습니다':'받고 사용한 재화를 구분해 보세요','영업 수입·재화 교환·테스트 지급은 서로 다른 기록입니다.')+metrics([['테스트 결제',t.spentKrw,'원'],['다이아 사용',dia.used,'D'],['영업 수입',view.economy?.growthBusinessIncome,'G']])+
    '<div class="reader-two">'+flow('골드 변화',gold,'G')+flow('다이아 변화',dia,'D')+'</div>'+card('다이아는 어디에 썼나요?',metrics([['직원 뽑기',draw,'D'],['가구 구매',vip,'D'],['골드 교환',exchange,'D']])+p('다이아 사용은 완료한 의미 거래를 기준으로 나눴습니다. 같은 지갑 변동을 다시 더하지 않습니다.'))+
    '<div class="reader-inline-summary"><h3>지급과 사용은 이렇게 이어졌습니다</h3><div class="reader-inline-pair"><section><h4>테스트 지급</h4>'+p(packageExplanation)+'</section><section><h4>다이아 사용</h4>'+p('직원 뽑기 '+q(draw,'D')+' · 가구 '+q(vip,'D')+' · 교환 '+q(exchange,'D')+' · 마지막 '+q(dia.end,'D'))+'</section></div>'+p(bound?'완료된 테스트 패키지 구매 '+fmt(packages.length)+'건 · 이번 회차 가상 사용 '+q(t.spentKrw,'원')+' · 확정 예산 '+q(t.budgetKrw,'원'):'이 회차의 가상 과금 원장을 수집하지 못했습니다.')+p('이번 회차 사용액과 저장을 포함한 누적 가상 사용 '+q(t.cumulativeSpentKrw,'원')+'은 구분합니다. 실제 결제는 없습니다.')+p('골드 교환은 영업 수입에 포함하지 않습니다. 잔액 막대는 기록된 사용량과 마지막 잔액 안의 비중이며, 최대 보유 한도나 목표 달성률이 아닙니다.')+'</div>';
}

function purchasesPanel(records,facts){
  const r=records.purchases,known=r.furnitureCount!==null,rows=r.items;
  return header('구매',known?'구매·소유 확인이 연결된 기록 '+fmt(rows.length)+'건입니다':'구매 완료를 확인할 기록이 부족합니다',known?'가구 '+fmt(r.furnitureCount)+'건 · 레시피 '+fmt(r.recipeCount)+'건. 요청이나 차감만으로 구매 완료로 올리지 않습니다.':'가격 차감만 있는 기록과 실제 소유 확인을 구분합니다.')+
    metrics([['구매 기록',known?rows.length:null,'건'],['사용 골드',known?sum(rows.filter(x=>x.currency==='Gold').map(x=>x.cost)):null,'G'],['사용 다이아',known?sum(rows.filter(x=>x.currency==='Dia').map(x=>x.cost)):null,'D']])+
    '<div class="reader-two">'+rows.map(r=>'<article class="reader-product"><span>'+esc(r.kind==='recipe'?'레시피':'가구')+'</span><h3>'+esc(r.name||facts.named(r.id))+'</h3><strong>'+quantity(r.cost,r.currency==='Dia'?'D':'G')+'</strong><p>구매·소유 확인</p></article>').join('')+'</div>'+note(r.note)+
    (r.unconfirmedItems.length?card('완료로 올리지 않은 기록',p('차감·실패·후속 미확정 '+fmt(r.unconfirmedItems.length)+'건이 별도로 있습니다. 구매 완료 건수에 포함하지 않았습니다.')):'');
}

function staffPanel(view,records,facts){
  const accepted=kind=>(view.mainActions||[]).find(r=>r.kind===kind)?.acceptedCount;
  const completedNames=[...new Set(facts.staffComplete.map(r=>String(r.selectedKey).split('|')[1]?.split('/')[0]).filter(Boolean))];
  return header('직원','종료 시점의 직원 명단은 남아 있지 않습니다','시작 때 확인한 일부 직원과 성장 중 행동 기록을 구분합니다.')+metrics([['무료 직원 받기 요청',accepted('QuestStaffGrant'),'회'],['직원 배치 요청',accepted('StaffEquip'),'회'],['완료한 뽑기',records.draws.completedCount,'회']])+
    '<div class="reader-two">'+card('시작 때 확인된 일부 직원',records.staff.items.length?records.staff.items.map(s=>'<div class="reader-inline-note"><strong>'+esc(s.name||facts.named(s.id))+'</strong><span>'+esc('레벨 '+fmt(s.level)+' · '+(({Manager:'매니저',Marketer:'마케터'})[s.placement]||'배치 미기록'))+'</span></div>').join(''):p('시작 시점의 부분 직원 상태도 미기록입니다.'))+
    card('후속 완료 근거가 연결된 직원 배치',completedNames.length?p(completedNames.map(facts.named).join(' · '))+note('이 실행 중 완료 근거가 있는 배치입니다. 마지막 배치 상태나 전체 명단은 아닙니다.'):p('배치 접수와 후속 완료가 연결된 직원 이름 자료는 미수집입니다.'))+'</div>'+note(records.staff.note)+'<div class="reader-next"><span>다음 확인</span><p>이번에 나온 직원과 중복 보상은 뽑기 결과에서 읽을 수 있습니다.</p><a href="#a7-draw">뽑기 결과 ›</a></div>';
}

function drawsPanel(records,facts){
  const known=records.draws.requestCount!==null,rows=facts.drawRows,complete=facts.drawsComplete;
  const fresh=complete?rows.filter(r=>r.result==='신규').length:null,duplicate=complete?rows.filter(r=>r.result==='중복').length:null,rewards=complete?sum(rows.map(r=>r.tokens)):null;
  const spent=known?sum(facts.completed.map(r=>r.cost)):null;
  return header('뽑기',known?'직원 뽑기 '+fmt(records.draws.completedCount)+'회가 완료됐습니다':'뽑기 결과를 수집하지 못했습니다',known?'요청 '+fmt(records.draws.requestCount)+'회와 완료 '+fmt(records.draws.completedCount)+'회를 구분합니다.':'뽑기 미기록은 보유 직원이 없다는 뜻이 아닙니다.')+metrics([['완료한 뽑기',records.draws.completedCount,'회'],['신규 결과',fresh,'명'],['중복 결과',duplicate,'회']])+note('사용 '+q(spent,'D')+' · 중복 보상 토큰 '+q(rewards,'개'))+
    '<div class="reader-card"><h3>어떤 직원이 나왔나요?</h3><div class="reader-controls"><label>직원 이름 찾기<input id="reader-draw-search" type="search" placeholder="직원 이름"></label><label>뽑기 결과 구분<select id="reader-draw-filter"><option value="all">전체 결과</option><option value="new">신규</option><option value="duplicate">중복</option></select></label></div><div id="reader-draw-list" aria-live="polite"></div><div class="reader-pagination"><button type="button" id="reader-draw-prev">이전</button><span id="reader-draw-page"></span><button type="button" id="reader-draw-next">다음</button></div></div>'+
    '<script type="application/json" id="reader-draw-data">'+safeJson(known?rows:null)+'</script>'+card('뽑기 기록을 읽는 방법',p('요청·완료 횟수와 결과 인원은 다릅니다. 한 번에 여러 직원을 뽑은 경우에도 결과 인원을 요청 횟수로 바꾸지 않습니다.')+p(complete?'완료 결과와 직원별 목록 수가 일치합니다.':'직원별 결과가 전부 기록됐는지 확인할 수 없어 신규·중복 합계를 확정하지 않습니다.')+note('이 목록은 이번 뽑기의 결과입니다. 종료 시점의 전체 보유 직원 명단은 아닙니다.'));
}

function endPanel(view,model){
  const s=view.settingsEvaluation,cfg=view.configuration,settings=cfg?.rows||[],get=key=>settings.find(r=>r.key===key)?.requested;
  const bool=x=>x===true?'켜짐':x===false?'꺼짐':'미기록';
  return header('종료·설정',model.goal.label+' · '+model.end.label,'목표 달성과 종료·정리 결과를 구분해 읽습니다.')+metrics([['목표 성장 시간',view.timing?.requestedTimeSeconds,'초'],['성장 게임 시간',view.timing?.growthIntervalGameSeconds,'초'],['같은 구간 실제 시간',view.timing?.growthRealtimeSeconds,'초']])+
    '<div class="reader-two">'+card('선택한 종료 조건',(view.goals||[]).map(g=>p(g.label+' · 목표 '+(g.key==='purchase'?'지정 상품':q(g.target,g.unit))+' / 관측 '+(g.key==='purchase'?(g.achieved===true?'구매 확인':g.achieved===false?'미달':'미기록'):q(g.actual,g.unit)))).join('')+note('조건이 여러 개면 하나라도 충족했을 때 종료하는 기존 OR 계약을 사용합니다.'))+
    card('종료 결과의 의미',p(model.end.detail)+p('이번 실행이 끝났다는 사실은 게임의 모든 기능이 합격했다는 뜻이 아닙니다. 사용자 중지와 목표 달성·시간 한도·실행 오류를 구분합니다.')+note('프로세스 전체 '+q(view.timing?.processWallSeconds,'초')+' · 성장 준비 '+q(view.timing?.growthPreparationSeconds,'초')+' · 정리 '+q(view.timing?.cleanupSeconds,'초')+' — 시작점과 집계 범위가 서로 다릅니다.'))+'</div>'+
    card(s?.mismatchContracts?'설정 전달에 다른 값이 있습니다':s?.matchedContracts===s?.expectedContracts?'설정대로 전달됐습니다':'설정 전달을 전부 확인하지 못했습니다',metrics([['일치',s?.matchedContracts,'항목'],['불일치',s?.mismatchContracts,'항목'],['미수집',s?.missingContracts,'항목']])+p('성향 '+model.title+' · '+model.accountLabel)+p('인트로 건너뛰기 '+bool(get('skipIntro'))+' · 첫 튜토리얼 '+(get('tutorialMode')==='skip'?'건너뛰기':get('tutorialMode')==='natural'?'자연 진행':'미기록'))+p('사운드 '+bool(get('soundEnabled'))+' · 불러오기 '+(cfg?.loadSlot>0?'슬롯 '+cfg.loadSlot:cfg?.loadSlot===0?'없음':'미기록')+' · 저장 '+(cfg?.saveSlot>0?'슬롯 '+cfg.saveSlot:cfg?.saveSlot===0?'안 함':'미기록'))+note('시작 뒤 Editor에서 바꾼 값이 아니라 이 실행에 확정된 설정입니다.'));
}

function photoHtml(shot,caption){return '<figure class="reader-evidence-figure"><button type="button" class="reader-zoom-trigger" data-zoom-src="'+esc(shot.reportPath)+'" data-zoom-caption="'+esc(caption)+'"><img loading="lazy" src="'+esc(shot.reportPath)+'" alt="'+esc(caption)+'"><span>크게 보기</span></button><figcaption>'+esc(caption)+' · <a href="'+esc(shot.reportPath)+'" target="_blank" rel="noopener">원본 이미지</a></figcaption></figure>';}
function photosPanel(view){const shots=(view.uiObservation?.screenshots||[]).filter(validImage);return header('사진',shots.length?'실행 중 대표 화면 '+fmt(shots.length)+'장이 연결돼 있습니다':'이 실행의 사진을 확보하지 못했습니다','실행 중 관측 사진이며 종료 시점의 식당 모습과는 구분합니다.')+(shots.length?'<div class="reader-two">'+shots.map((s,i)=>card('대표 관측 '+(i+1),photoHtml(s,'이 실행의 대표 화면 '+(i+1))+note('관측 '+(s.observationUtc||'시각 미기록')+' · 캡처 '+(s.captureUtc||'시각 미기록')))).join('')+'</div>':'<div class="reader-photo-empty">이 실행에 연결해 사용할 수 있는 이미지가 없습니다. 다른 실행의 사진으로 대신하지 않습니다.</div>')+card('사진에서 확인할 수 있는 범위',p('이 사진이 문제 발생 순간과 같은지 여부는 각 UI 개선안에서 따로 표시합니다. 대표 화면이 있다는 사실만으로 버튼 조작 실패나 글자 잘림이 입증되지는 않습니다.'));
}

function issuePanel(view,facts){
  const counts=view.uiObservation?.grouping?.counts||{},cards=facts.uiCards;
  const filters=[['all','전체'],...Object.entries(categoryNames)];
  return header('확인할 문제',cards.length?'화면 후보 '+fmt(cards.length)+'개를 실제 장면과 대조해야 합니다':'이번 자료의 검사 범위부터 확인하세요','후보 수는 확정된 게임 오류 수가 아닙니다.')+metrics([['화면 확인 후보',counts.candidateGroups,'개'],['규칙으로 확인',counts.confirmedGroups,'개'],['자료 부족',counts.incompleteGroups,'개']])+note('영업 정체와 화면 후보는 서로 다른 검사입니다. 정상 분류·미지원·미도달·자료 부족도 별도로 보존합니다.')+
    '<div class="reader-issue-filters">'+filters.map(([key,label])=>'<button type="button" data-reader-group="'+key+'" aria-pressed="'+(key==='all'?'true':'false')+'">'+esc(label)+'</button>').join('')+'</div>'+['occlusion','overlap','text','outside','other'].map(k=>'<span id="a7-ui-'+k+'" data-reader-category="'+k+'" class="reader-category-anchor"></span>').join('')+
    '<div class="reader-pagination"><button id="reader-issue-prev" type="button">이전 후보</button><span id="reader-candidate-position"></span><button id="reader-issue-next" type="button">다음 후보</button></div>'+cards.map(c=>'<article class="reader-ui-card reader-candidate-brief" data-reader-group="'+esc(categoryFor(c.rule))+'" id="reader-candidate-'+esc(c.groupId)+'" tabindex="-1"><h3>'+esc(c.title)+'</h3>'+p(c.observed)+p(c.unknown)+'<a href="#a8-ui-'+esc(c.groupId)+'">이 항목의 화면·개선안 ›</a></article>').join('')+(cards.length?'':note('확인 후보가 미기록이거나 관측하지 않은 상태일 수 있습니다. 오류 0건·전체 합격으로 표시하지 않습니다.'));
}

function businessExplanation(view,facts){
  const checks=view.observations?.checks||[],check=checks.find(c=>c.code==='E101'),incidents=facts.stall;
  if(!incidents.length)return card('영업 흐름을 확인한 범위',p(check?.status==='CHECKED_NO_FINDING'?'기록된 검사 기회에서는 해당 정체 신호를 남기지 않았습니다. 검사하지 않은 손님이나 구간까지 정상이라는 뜻은 아닙니다.':'현재 자료로 영업 정체의 발생 여부를 전부 판단할 수 없습니다.')+p('전체 수입이나 정상 종료만으로 중간에 정체가 없었다고 결론 내리지 않습니다.'));
  const resolved=incidents.filter(r=>r.resolved===true).length;
  return '<article class="reader-inline-plan" id="reader-business-explanation"><header><span class="reader-plan-number">1</span><div><h3>영업 진행에 변화가 없다는 신호가 '+fmt(incidents.length)+'건 있습니다</h3><p>기존 검사 신호 · 원인 미확인</p></div></header>'+metrics([['정체 의심',incidents.length,'건'],['전체 손님 정산',view.finalSnapshot?.completedCustomers,'명'],['전체 영업 수입',view.economy?.growthBusinessIncome,'G']])+'<div class="reader-inline-pair"><section><h4>어떤 일이 기록됐나요?</h4>'+p('기존 영업 상태 관측에서 일정 구간의 변화가 없다는 신호가 기록됐습니다. '+(resolved?'그중 '+fmt(resolved)+'건은 뒤에 상태 변화를 관측해 신호가 해제된 기록도 있습니다.':'이 자료에서 신호 해제 후의 상태는 확인하지 못했습니다.'))+'</section><section><h4>무엇을 뜻하나요?</h4>'+p('정상적인 대기와 실제 손님 처리가 멈춘 상황을 아직 구분할 수 없습니다. 전체 손님 수와 수입이 정체 뒤의 실적이라는 뜻도 아닙니다.')+'</section></div>'+fix('해당 신호 전후의 손님 입장·대기·정산 변화와 감지 시각을 함께 대조하는 안을 검토합니다. 정상 대기였다면 검사 분류를, 실제 처리가 멈췄다면 해당 손님 처리 흐름을 확인합니다. 이번 디자인 적용에서는 게임이나 검사 규칙을 변경하지 않았습니다.')+'</article>';
}

function suggestionsPanel(view,model,facts){
  const withImages=facts.uiCards.filter(c=>c.image).length;
  const ending=model.end.tone==='danger'?card('종료 상태를 먼저 확인하세요',p('목표 도달 기록과 정상 종료 근거가 서로 다릅니다. 현재 자료로 종료 원인은 확정하지 못했습니다.')+p('마지막 상태·정리·직접 종료 확인을 대조한 뒤 실행기와 게임 중 어느 경로인지 구분해야 합니다.')):'';
  return header('개선 방향','확인된 내용과 개선안을 함께 정리했습니다','영업 흐름 · 화면 표시 · 성향 선택. 제안은 검토 방향이며 자동 수정 결과가 아닙니다.')+ending+businessExplanation(view,facts)+
    '<article class="reader-inline-plan" id="reader-ui-explanation"><header><span class="reader-plan-number">2</span><div><h3>글자와 버튼을 실제 화면과 함께 확인하세요</h3><p>'+esc('UI 개선안 '+fmt(facts.uiCards.length)+'개 · 연결 사진 '+fmt(withImages)+'개 · 캡처 미확보 '+fmt(facts.uiCards.length-withImages)+'개')+'</p></div></header>'+note('기존 묶음 하나당 카드 하나입니다. 반복 적중 횟수만큼 사진을 늘리지 않으며, 같은 사진이 관련된 여러 항목의 근거일 수 있습니다. 사진이 있어도 오류 확정으로 바꾸지 않습니다.')+renderUiCards(facts.uiCards)+(facts.uiCards.length?'':p('이 자료에 연결된 UI 개선 후보가 없습니다. 미지원·미도달·미수집 상태는 개발자 검사 범위에 보존합니다.'))+'</article>'+
    '<article class="reader-inline-plan" id="reader-choice-explanation"><header><span class="reader-plan-number">3</span><div><h3>성향 기준과 실제 선택을 구분해 읽으세요</h3><p>'+esc(facts.cases.length?'기준과 다른 선택 '+fmt(facts.cases.length)+'건':'선택 기회와 판정 범위 확인')+'</p></div></header>'+choiceExplanation(facts)+'</article>';
}

function namespaceRaw(html){return html.replace(/\b(id|for|aria-controls|aria-labelledby|aria-describedby)="([^"]+)"/g,(_,attr,value)=>attr+'="'+value.split(/\s+/).map(x=>'raw-'+x).join(' ')+'"').replace(/\bhref="#([^"]+)"/g,(_,id)=>'href="#raw-'+id+'"');}
function buildReader(view,names,context,a7){
  const records=a7.records,facts=readerFacts(view,names,context,records),model={...a7.model,improvement:{...a7.model.improvement}};
  // Plain Korean reader wording, independent of sample values.
  if(model.end.tone!=='danger'&&facts.stall.length)model.improvement={title:'영업이 멈춘 구간을 확인하세요',detail:'정체 신호와 정상 대기를 구분해야 합니다.',targetId:'reader-business-explanation'};
  const panels=[['a7-evaluation','성향 평가',evaluationPanel(view,model,facts)],['a7-wallet','지갑',walletPanel(view,model)],['a7-purchases','구매',purchasesPanel(records,facts)],['a7-staff','직원',staffPanel(view,records,facts)],['a7-draw','뽑기',drawsPanel(records,facts)],['a7-end','종료·설정',endPanel(view,model)],['a7-restaurant','사진',photosPanel(view)],['a7-issues','확인할 문제',issuePanel(view,facts)],['a7-suggestions','개선 방향',suggestionsPanel(view,model,facts)]];
  const tabs=panels.map(([id,label],i)=>'<button type="button" role="tab" id="reader-tab-'+id+'" aria-controls="'+id+'" aria-selected="'+(i===0?'true':'false')+'" tabindex="'+(i===0?'0':'-1')+'" data-panel="'+id+'" data-reader-target="'+id+'">'+esc(label)+'</button>').join('');
  const bodies=panels.map(([id,label,html],i)=>'<section class="reader-panel'+(i===0?' is-active':'')+'" id="'+id+'" role="tabpanel" aria-labelledby="reader-tab-'+id+'" tabindex="-1"'+(i===0?'':' hidden')+'>'+html+'<div class="reader-next"><button type="button" data-reader-back>읽던 위치로 돌아가기</button><a href="#reader-details">상세 목록으로 ↑</a></div></section>').join('');
  const raw='<details class="reader-developer" id="a7-records"><summary>개발자 원자료 · 기술 진단용</summary><div id="raw-top" class="a7-details"><p>이 구역은 원시 식별자와 전체 기술 기록을 보존합니다. 일반 설명의 개선안을 읽기 위해 이 구역을 열 필요는 없습니다.</p><dl class="a7-identity">'+[['요청 ID',view.requestId],['실행 ID',view.runId],['빌드 ID',view.buildId],['원 Player 판정',view.outcome?.sourceVerdict]].map(([key,value])=>'<div><dt>'+esc(key)+'</dt><dd>'+esc(value)+'</dd></div>').join('')+'</dl>'+a7.panels.map(panel=>'<details class="a7-detail" id="raw-'+esc(panel.id)+'"><summary>'+esc(panel.title)+'</summary><div class="a7-detail-body">'+namespaceRaw(panel.html)+'<a href="#reader-details">독자 상세로 돌아가기 ↑</a></div></details>').join('')+'</div></details>';
  const html='<div class="reader-app" id="reader-details"><div class="reader-toolbar"><div><p>상세 보고서</p><h2>필요한 내용부터 확인하세요</h2></div><a href="#top">첫 화면으로 ↑</a></div><div class="reader-tabs" role="tablist" aria-label="상세 주제">'+tabs+'</div>'+bodies+'</div>'+raw+
    '<dialog id="reader-image-dialog" aria-labelledby="reader-image-caption"><div class="reader-image-toolbar"><p id="reader-image-caption" data-zoom-caption-text></p><button type="button" data-zoom-close>닫기</button></div><img data-zoom-image alt=""><a data-zoom-original target="_blank" rel="noopener">원본 이미지 열기</a></dialog>';
  return {model,detailsHtml:html,styles:interactions.styles,script:interactions.script,uiCards:facts.uiCards};
}
module.exports={buildReader,readerFacts,namespaceRaw};
