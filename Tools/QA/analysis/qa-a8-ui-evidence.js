'use strict';

// Reader-facing evidence projection only. Group membership and classification
// remain the analyzer's existing results; a photo never upgrades a candidate.
const object=x=>x&&typeof x==='object'&&!Array.isArray(x)?x:null;
const string=x=>typeof x==='string'&&x.length<=1000?x:null;
const hash=x=>typeof x==='string'&&/^[a-f0-9]{64}$/i.test(x)?x.toLowerCase():null;
const frame=x=>Number.isSafeInteger(x)&&x>=0?x:null;
const safePath=x=>typeof x==='string'&&/^ui-evidence\/[A-Za-z0-9_-]+\.png$/.test(x)?x:null;
const esc=x=>String(x??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const list=x=>Array.isArray(x)?x:[];

function screenLabel(group){
  const target=String(group.target||'');
  if(/Attendance/i.test(target))return '출석부';
  if(/PopupManager|UIPopup/i.test(target))return '안내 팝업';
  return ({LoadingScene:'로딩 화면',STAGE1_MAIN:'식당 화면',UIRestaurantAdmin:'관리 화면',UIRecipe:'음식 화면',DontDestroyOnLoad:'공통 안내 화면'})[group.screen]||'관측 화면';
}
function targetLabel(group){
  const text=list(group.textExamples).find(x=>typeof x==='string'&&x.trim());
  if(text)return '‘'+text.trim().slice(0,60)+'’ 글자';
  const target=String(group.target||'');
  const labels=[[/Attendance Ad Button/,'두배 받기 버튼'],[/Attendance Button/,'보상 받기 버튼'],[/Add Customer Button/,'손님 호출 버튼'],[/UIManagement Button/,'관리 버튼'],[/UIPictorialBook Button/,'도감 버튼'],[/UIShop Button/,'상점 버튼'],[/UIChallenge Button/,'도전과제 버튼'],[/Main Challenge UI Button/,'주요 퀘스트 버튼'],[/UIGacha Button/,'직원 뽑기 버튼'],[/Watch Ad Button/,'광고 보상 버튼'],[/Mailbox Button/,'우편함 버튼'],[/DropDown Button/,'메뉴 버튼'],[/Money UI/,'골드 표시'],[/Dia UI/,'다이아 표시'],[/2F UI Tip Button/,'2층 팁 버튼'],[/1F UI Tip Button/,'1층 팁 버튼'],[/GuideButton/,'안내 버튼'],[/Button Group\/Button1/,'안내 확인 버튼'],[/Exit Button/,'닫기 버튼']];
  return labels.find(([pattern])=>pattern.test(target))?.[1]||'화면 요소';
}
function explanation(group,screen,target){
  const evidence=object(group.textDisplayEvidence),rule=group.rule;
  let title,observed,suggestion,confirmed,unknown;
  if(rule==='TEXT_OVERFLOW'){
    title=screen+'의 '+target+' 여백 확인';
    const glyph=list(evidence?.generatedGlyphBoundsScreen),rect=list(evidence?.textRectScreen);
    const rectangle=x=>x.length===4&&x.every(v=>typeof v==='number'&&Number.isFinite(v))&&x[2]>=0&&x[3]>=0;
    const inside=evidence?.geometryStatus==='OBSERVED'&&evidence?.isTextTruncated===false&&evidence?.generatedGlyphOutsideActiveClip===false&&rectangle(glyph)&&rectangle(rect)&&
      glyph[0]>=rect[0]&&glyph[1]>=rect[1]&&glyph[0]+glyph[2]<=rect[0]+rect[2]&&glyph[1]+glyph[3]<=rect[1]+rect[3];
    const wider=typeof glyph[2]==='number'&&Number.isFinite(glyph[2])&&typeof rect[2]==='number'&&Number.isFinite(rect[2])&&glyph[2]>rect[2];
    observed=wider?'측정된 글자 폭이 배정된 글자 영역보다 약 '+(glyph[2]-rect[2]).toFixed(1)+'px 넓습니다.':'글자 영역을 넘친다는 구조 관측이 기록됐습니다.';
    suggestion='글자 주변 여백과 글자 영역·버튼 너비를 함께 확인해 주세요. 여러 숫자 길이와 창 크기에서도 읽히는지 살펴봐 주세요.';
    confirmed=evidence?.isTextTruncated===true?'텍스트 구성 요소가 잘림 상태를 기록했습니다.':evidence?.generatedGlyphOutsideActiveClip===true?'생성된 글자 영역이 활성 가림 영역 밖에 놓인 관측이 있습니다.':'실제 잘림을 입증하는 화면 근거는 확인되지 않았습니다.';
    unknown='구조 관측과 실제 픽셀 표시의 차이, 디자인 의도는 아직 확인하지 못했습니다. 사진만으로 오류를 확정하지 않습니다.';
    if(inside){
      observed='넘침 신호가 기록됐지만, 이때 생성된 글자 영역은 배정된 글자 상자 안에 있습니다.';
      suggestion='글자를 바로 줄이기보다 여백과 글자 상자 설정, 넘침 신호가 발생한 판정 조건을 먼저 검토해 주세요.';
      confirmed='측정된 글자 영역은 상자 안에 있으며, 잘림 상태나 활성 가림 영역 밖의 글자는 기록되지 않았습니다.';
    }
  }else if(rule==='TEXT_MISSING_GLYPH'||rule==='MISSING_GLYPH'){
    title=screen+'의 '+target+' 문자 표시 확인';observed='현재 글꼴에서 표시할 수 없는 문자에 관한 관측이 기록됐습니다.';
    suggestion='해당 문자의 글꼴 포함 여부와 대체 글꼴 설정을 확인해 주세요.';confirmed='문자 관측 규칙이 남긴 상태를 유지했습니다.';unknown='모든 언어와 실제 화면의 전체 문자 표시를 검사한 것은 아닙니다.';
  }else if(rule==='UI_INPUT_OCCLUDED_CENTER'||rule==='UI_MISS'){
    title=screen+'의 '+target+' 입력 경로 확인';observed='버튼 중심을 검사했을 때 다른 요소가 입력을 받거나 대상에 도달하지 않는 관측이 기록됐습니다.';
    suggestion='앞에 열린 화면이 정상적으로 입력을 막는 상황인지 먼저 확인하고, 실제로 눌러야 하는 버튼의 입력 영역을 점검해 주세요.';
    confirmed='기록된 것은 중심점 입력 경로이며 실제 사용자 클릭 결과와는 구분됩니다.';unknown='버튼 전체의 입력 성공 여부와 화면 전환·팝업에 따른 정상 차단 여부는 확정하지 못했습니다.';
    const navigation=object(group.navigationOcclusionEvidence);
    if(rule==='UI_INPUT_OCCLUDED_CENTER'&&navigation?.hitOwnerType==='UIRestaurantAdmin'&&navigation.hitOwnerState==='Disappearing'&&navigation.hitInsideOwner===true&&navigation.targetInsideOwner===false){
      observed='관리 화면이 닫히는 동안, '+target+'의 중심 입력 검사에 관리 화면 안의 요소가 걸린 기록입니다.';
      suggestion='관리 화면이 완전히 닫힌 뒤에도 같은 차단이 이어지는지 먼저 확인해 주세요. 계속되는 경우에만 입력 차단 영역과 화면 종료 처리를 점검해 주세요.';
      confirmed='당시 관리 화면은 닫힘 처리 중이었고, 검사 대상은 관리 화면 소속이 아닌 요소였습니다.';
      unknown='닫힘이 끝난 뒤에도 차단이 지속됐는지, 실제 버튼 누르기가 실패했는지는 확인하지 못했습니다. 닫는 중의 정상 차단일 가능성을 구분해야 합니다.';
    }
  }else if(rule==='UI_OUTSIDE_DISPLAY'){
    title=screen+'의 '+target+' 화면 경계 확인';observed='화면 요소가 표시 경계 밖에 놓인 구조 관측이 기록됐습니다.';
    suggestion='가장자리에 두려는 디자인인지 확인하고, 필요한 글자와 입력 영역이 화면 안에 남는지 살펴봐 주세요.';
    confirmed='화면 경계와 요소 배치의 관측입니다.';unknown='실제 잘림·입력 실패와 디자인 의도는 아직 확인하지 못했습니다.';
  }else if(rule==='UI_OVERLAP'){
    title=screen+'의 '+target+' 겹침 확인';observed='화면 요소끼리 겹치는 구조 관측이 기록됐습니다.';
    suggestion='겹친 요소의 배치와 글자·입력 영역을 함께 확인해 주세요. 장식처럼 의도한 겹침인지도 구분해 주세요.';
    confirmed='같은 대상에서 기록된 겹침 관측을 묶었습니다.';unknown='실제로 내용을 가리거나 버튼 입력을 방해하는지는 확인하지 못했습니다.';
  }else{
    title=screen+'의 '+target+' 표시 확인';observed='이 화면 요소를 확인할 UI 관측이 기록됐습니다.';
    suggestion='사진과 관측 대상을 함께 확인하고 실제 사용에 불편이 있는지 점검해 주세요.';confirmed='기존 UI 묶음과 판정 상태를 유지했습니다.';unknown='이번 규칙이 확인하지 않은 실제 표시·조작 결과는 미확인입니다.';
  }
  return {title,observed,suggestion,confirmed,unknown};
}
function matchingObservation(group,observation){
  if(!observation||!list(group.sourceObservationIds).includes(observation.id)||observation.rule!==group.rule)return false;
  if(observation.status!==group.status||(observation.contextKey??null)!==(group.contextKey??null))return false;
  if(group.stableTarget&&observation.stableTarget&&group.stableTarget!==observation.stableTarget)return false;
  if(group.targetComponent&&observation.targetComponent&&group.targetComponent!==observation.targetComponent)return false;
  if(list(group.instanceIds).length&&!group.instanceIds.includes(observation.instanceId))return false;
  return observation.target===group.target&&observation.screen===group.screen&&observation.scene===group.scene;
}
function buildUiCards(view){
  const ui=object(view?.uiObservation),runId=string(view?.runId),observations=list(ui?.observations),shots=list(ui?.screenshots);
  const expectedUiHash=hash(view?.sourceHashes?.uiObservation);
  const bound=!!runId&&ui?.runId===runId&&ui.binding==='SAME_RUN_ID'&&expectedUiHash!==null&&hash(ui.sourceSha256)===expectedUiHash;
  return list(ui?.grouping?.groups).filter(group=>group&&['CONFIRMED','CANDIDATE'].includes(group.status)).map(group=>{
    const screen=screenLabel(group),target=targetLabel(group),sourceObservations=observations.filter(x=>matchingObservation(group,x));
    const card={runId,groupId:string(group.id),target:string(group.target),rule:string(group.rule),status:string(group.status),screenLabel:screen,targetLabel:target,
      ...explanation(group,screen,target),image:null,missingReason:null,
      evidence:{uiSourceSha256:hash(ui?.sourceSha256),expectedUiSourceSha256:expectedUiHash,sourceBinding:string(ui?.binding),sourceObservationIds:list(group.sourceObservationIds),sourceScreenshotIds:list(group.screenshotIds),recordedHitCount:frame(group.recordedHitCount)}};
    if(!bound){card.missingReason='이 실행의 UI 관측과 사진의 연결 근거를 확인하지 못했습니다.';return card;}
    const linked=sourceObservations.filter(x=>typeof x.screenshotId==='string');
    if(!linked.length){card.missingReason='이 관측 항목에 연결된 캡처 정보가 기록되지 않았습니다.';return card;}
    for(const observation of linked){
      const shot=shots.find(x=>x?.id===observation.screenshotId);
      if(!shot)continue;
      if(shot.runId&&shot.runId!==runId)continue;
      if(shot.status!=='CAPTURED'||!safePath(shot.reportPath)||!hash(shot.sha256))continue;
      const observationFrame=frame(observation.observationFrame)??frame(observation.firstFrame),captureFrame=frame(shot.captureFrame);
      const sameFrame=observationFrame!==null&&captureFrame!==null&&observationFrame===captureFrame;
      const caption=screen+' · '+target;
      card.image={reportPath:shot.reportPath,sha256:hash(shot.sha256),captureId:string(shot.id),observationId:string(observation.id),
        observationUtc:string(observation.observationUtc)??string(observation.firstUtc),observationFrame,captureUtc:string(shot.captureUtc),captureFrame,
        captureScene:string(shot.captureScene),captureScreen:string(shot.screen),width:frame(shot.width),height:frame(shot.height),
        relation:sameFrame?'SAME_OBSERVATION_FRAME':'RELATED_REPRESENTATIVE_FRAME',caption,
        relationText:sameFrame?'이 관측과 같은 프레임에 촬영한 화면입니다. 사진만으로 문제의 실제 영향을 확정하지 않습니다.':'관련 대표 화면입니다. 문제 발생 순간과 정확히 일치하는지는 미확인입니다.'};
      break;
    }
    if(!card.image)card.missingReason='관측에 연결된 사진 파일을 이 보고서에서 확인할 수 없습니다.';
    return card;
  });
}
function renderUiCards(cards){
  return list(cards).map((card,index)=>{
    const id='a8-ui-'+(string(card.groupId)||'unidentified-'+index),rule=String(card.rule||'');
    const readerGroup=rule==='UI_INPUT_OCCLUDED_CENTER'||rule==='UI_MISS'?'occlusion':rule==='UI_OVERLAP'?'overlap':rule==='UI_OUTSIDE_DISPLAY'?'outside':/TEXT|GLYPH/.test(rule)?'text':'other';
    const photo=card.image&&safePath(card.image.reportPath)&&hash(card.image.sha256)?card.image:null;
    const picture=photo?'<figure class="a8-ui-photo"><button type="button" class="a8-image-open" data-zoom-src="'+esc(photo.reportPath)+'" data-zoom-caption="'+esc(photo.caption)+'" aria-label="'+esc(photo.caption+' 크게 보기')+'"><img src="'+esc(photo.reportPath)+'" alt="'+esc(photo.caption)+'" style="display:block;width:100%;height:auto;object-fit:contain"></button><figcaption>'+esc(photo.caption)+'</figcaption></figure><p class="a8-evidence-note">'+esc(photo.relationText)+'</p><div class="a8-image-actions"><button type="button" data-zoom-src="'+esc(photo.reportPath)+'" data-zoom-caption="'+esc(photo.caption)+'">크게 보기</button><a href="'+esc(photo.reportPath)+'" target="_blank" rel="noopener">원본 이미지</a></div>':'<div class="a8-missing-image" role="note"><strong>이 항목의 캡처를 확보하지 못했습니다</strong><p>'+esc(card.missingReason||'연결된 사진이 미기록입니다.')+'</p></div>';
    return '<article class="reader-ui-card a8-ui-improvement" data-reader-group="'+readerGroup+'" id="'+esc(id)+'"><h3>'+esc(card.title)+'</h3>'+picture+'<dl class="a8-explanation"><dt>관찰한 내용</dt><dd>'+esc(card.observed)+'</dd><dt>개선 제안</dt><dd>'+esc(card.suggestion)+'</dd><dt>확인한 사실</dt><dd>'+esc(card.confirmed)+'</dd><dt>아직 확인하지 못한 부분</dt><dd>'+esc(card.unknown)+'</dd></dl></article>';
  }).join('');
}

module.exports={buildUiCards,renderUiCards};
