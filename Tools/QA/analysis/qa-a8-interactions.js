'use strict';

// Reader styles are preserved from the approved, hash-verified A8 document.
// No example run, candidate, account or purchase data is embedded here.
const styles = String.raw`
.reader-app{margin:34px 0 26px;color:#F3F6F9;font-family:inherit;font-size:20px;line-height:1.65;font-variant-numeric:tabular-nums}.reader-app *{box-sizing:border-box}.reader-toolbar{display:flex;align-items:center;justify-content:space-between;gap:24px;margin-bottom:18px}.reader-toolbar p{margin:0;color:#B7C3CD;font-size:18px}.reader-toolbar h2{margin:3px 0 0;font-size:27px;line-height:1.4}.reader-toolbar>a{font-size:18px;white-space:nowrap;color:#CBD6E0}.reader-tabs{display:flex;gap:8px;flex-wrap:wrap;margin-bottom:24px;padding-bottom:18px;border-bottom:1px solid #3B4B58}.reader-tabs>button,.reader-controls input,.reader-controls select,.reader-pagination button,.reader-candidate-controls button{font:inherit;font-size:18px;line-height:1.45;color:#CBD6E0;background:#17232D;border:1px solid #3B4B58;border-radius:9px;padding:10px 15px}.reader-tabs>button{cursor:pointer}.reader-tabs>button[aria-selected="true"]{background:#C4CFD9;color:#18232D;border-color:#C4CFD9;font-weight:700}.reader-app button:focus-visible,.reader-app a:focus-visible,.reader-app input:focus-visible,.reader-app select:focus-visible{outline:3px solid #E7B868;outline-offset:3px}.reader-app button:disabled{opacity:.4;cursor:default}.reader-panel{background:#202D38;border-radius:17px;padding:30px 32px;scroll-margin-top:22px;margin-bottom:24px}.reader-app.reader-enhanced .reader-panel[hidden]{display:none}.reader-panel-head{margin-bottom:24px}.reader-kicker{color:#B7C3CD;font-size:18px;margin:0 0 7px}.reader-panel h2{font-size:32px;letter-spacing:-.025em;line-height:1.4;margin:0 0 9px;color:#F3F6F9}.reader-lead{font-size:21px;margin:0;color:#D8E0E7;line-height:1.65}.reader-scope{font-size:18px;line-height:1.5;color:#E7B868;margin:10px 0 0}.reader-panel h3{font-size:22px;line-height:1.45;margin:0 0 12px;color:#F3F6F9}.reader-panel p{overflow-wrap:break-word}.reader-panel a{color:#CBD6E0;text-underline-offset:4px}.reader-metrics{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:18px;margin-bottom:25px}.reader-metric{background:#17232D;border:1px solid #354652;border-radius:12px;padding:19px 20px}.reader-metric>span{display:block;font-size:18px;color:#B7C3CD}.reader-metric strong{display:block;font-size:38px;line-height:1.3;margin-top:8px;color:#F3F6F9}.reader-metric small,.reader-score small,.reader-product small,.reader-choice small,.reader-wallet-flow small,.reader-spend small{font-size:19px;font-weight:400;color:#B7C3CD;margin-left:5px}.reader-score-layout{display:grid;grid-template-columns:240px minmax(0,1fr);gap:22px;margin-bottom:25px}.reader-score-layout .reader-metrics{margin:0}.reader-score{padding:19px 22px;background:#25333F;border:1px solid #4B5A62;border-radius:12px}.reader-score>span{font-size:18px;color:#B7C3CD}.reader-score strong{display:block;font-size:49px;line-height:1.3;color:#E7B868;margin:4px 0}.reader-score p{font-size:18px;color:#B7C3CD;margin:4px 0 0}.reader-score-layout .reader-metric{padding:19px 17px}.reader-composition{padding:20px 22px;background:#17232D;border-radius:12px;margin-bottom:25px}.reader-composition h3{font-size:21px;margin:0 0 6px}.reader-composition p{font-size:18px;color:#B7C3CD;margin:0}.reader-segments{height:10px;display:flex;overflow:hidden;border-radius:5px;margin-top:15px;background:#3B4B58}.reader-segments span:nth-child(1){background:#72CBB0}.reader-segments span:nth-child(2){background:#A5B8C8}.reader-segments span:nth-child(3){background:#E7B868}.reader-case{margin-bottom:25px}.reader-case-head{display:flex;align-items:baseline;justify-content:space-between;gap:20px;margin-bottom:15px}.reader-case-head h3{margin:0}.reader-case-head>span{font-size:18px;color:#B7C3CD}.reader-choice-grid,.reader-two{display:grid;grid-template-columns:1fr 1fr;gap:20px;margin-bottom:22px}.reader-choice{padding:21px 23px;border:1px solid #425762;border-radius:12px;background:#17232D;display:grid;grid-template-columns:1fr auto;gap:6px 20px}.reader-choice>span{grid-column:1/-1;font-size:18px;color:#B7C3CD}.reader-choice>strong{font-size:25px;line-height:1.45}.reader-choice>b{font-size:29px;line-height:1.35}.reader-choice-actual{border-color:#A78C5D}.reader-next{border-top:1px solid #3B4B58;padding-top:18px;margin-top:22px;display:flex;gap:10px 20px;flex-wrap:wrap;align-items:baseline}.reader-next>span{font-size:18px;color:#B7C3CD;white-space:nowrap}.reader-next>p{font-size:20px;line-height:1.55;margin:0;flex:1;min-width:220px}.reader-next>a{font-size:18px;white-space:nowrap}.reader-card{background:#17232D;border:1px solid #354652;border-radius:12px;padding:23px}.reader-note{color:#B7C3CD;font-size:18px;line-height:1.6;margin:14px 0 0}.reader-wallet-flow{display:flex;gap:18px;align-items:center;justify-content:space-between;margin:22px 0 0}.reader-wallet-flow>div>span{display:block;font-size:18px;color:#B7C3CD}.reader-wallet-flow strong{font-size:31px;line-height:1.4;display:block;margin-top:5px;white-space:nowrap}.reader-wallet-flow>span{font-size:25px;color:#B7C3CD}.reader-spend>div:not(.reader-meter){display:flex;justify-content:space-between;gap:18px;align-items:baseline;font-size:20px;margin-top:13px}.reader-spend strong{font-size:27px;line-height:1.4}.reader-meter{height:10px;background:#3B4B58;overflow:hidden;border-radius:5px;margin:12px 0}.reader-meter i{display:block;height:100%;background:#72CBB0}.reader-inline-note{background:#17232D;border-radius:10px;padding:16px 20px;display:flex;gap:10px 24px;justify-content:space-between;flex-wrap:wrap;margin:0 0 23px}.reader-inline-note strong{font-size:21px}.reader-inline-note>span{font-size:18px;color:#B7C3CD}.reader-product{background:#17232D;border:1px solid #3B4B58;border-radius:12px;padding:25px}.reader-product>span{font-size:18px;color:#B7C3CD}.reader-product h3{font-size:27px;margin:10px 0 17px}.reader-product>strong{font-size:36px;line-height:1.3}.reader-product>p{font-size:18px;color:#72CBB0;margin:13px 0 0}.reader-person{display:flex;align-items:center;gap:17px;margin:21px 0}.reader-avatar{width:52px;height:52px;display:grid;place-items:center;background:#344958;border-radius:50%;font-size:25px}.reader-person strong{font-size:26px;line-height:1.4}.reader-person p{font-size:19px;color:#B7C3CD;margin:3px 0 0}.reader-name-list{list-style:none;display:grid;grid-template-columns:1fr 1fr;gap:13px;margin:20px 0;padding:0}.reader-name-list li{font-size:21px;padding:9px 0;border-bottom:1px solid #354652}.reader-list-head{display:flex;justify-content:space-between;align-items:center;gap:20px;flex-wrap:wrap;margin:25px 0 14px}.reader-list-head h3{margin:0}.reader-controls{display:flex;gap:10px;flex-wrap:wrap}.reader-controls input{width:210px}.reader-controls select{min-width:130px}.reader-draw-list{display:grid;grid-template-columns:1fr 1fr;gap:10px}.reader-draw-row{display:grid;grid-template-columns:minmax(0,1fr) auto;align-items:center;gap:6px 16px;padding:15px 18px;background:#17232D;border:1px solid #354652;border-radius:10px}.reader-draw-row strong{font-size:21px;line-height:1.4}.reader-draw-row small{font-size:18px;line-height:1.5;color:#B7C3CD}.reader-draw-row .reader-result{font-size:18px;color:#72CBB0}.reader-draw-row .reader-result.reader-duplicate{color:#E7B868}.reader-draw-row .reader-token{font-size:18px;color:#B7C3CD;text-align:right}.reader-pagination{display:flex;justify-content:center;align-items:center;gap:24px;margin:18px 0 4px}.reader-pagination>span{font-size:18px;color:#B7C3CD}.reader-pagination button{cursor:pointer}.reader-empty{color:#B7C3CD;font-size:20px;padding:25px;grid-column:1/-1;text-align:center}.reader-steps{display:grid;grid-template-columns:repeat(3,1fr);gap:16px;list-style:none;margin:4px 0 25px;padding:0}.reader-steps li{display:flex;gap:12px;align-items:center;padding:18px 20px;background:#17232D;border-radius:11px}.reader-steps li>span{width:28px;height:28px;flex:0 0 28px;display:grid;place-items:center;background:#72CBB0;color:#111B24;font-size:18px;border-radius:50%}.reader-steps strong{font-size:20px;line-height:1.4}.reader-settings{display:grid;grid-template-columns:repeat(3,1fr);gap:18px 24px;margin-top:20px}.reader-settings>div>span{display:block;font-size:18px;color:#B7C3CD}.reader-settings strong{display:block;font-size:20px;line-height:1.5;margin-top:4px}.reader-photo-placeholder{border:1px dashed #53616B;background:#17232D;border-radius:14px;padding:48px 24px;text-align:center;margin-bottom:22px}.reader-photo-glyph{font-size:58px;color:#B7C3CD;line-height:1.2;margin-bottom:17px}.reader-photo-placeholder h3{font-size:25px}.reader-photo-placeholder p{font-size:19px;color:#B7C3CD;margin:10px 0 0}.reader-categories{display:grid;grid-template-columns:repeat(5,1fr);gap:12px;margin:22px 0}.reader-category{font:inherit;border:1px solid #3B4B58;background:#17232D;color:#CBD6E0;padding:14px 12px;border-radius:10px;cursor:pointer;text-align:left}.reader-category>span{display:block;font-size:18px}.reader-category>strong{display:block;font-size:27px;line-height:1.4;margin-top:4px}.reader-category[aria-pressed="true"]{border-color:#D5AF6E;background:#29343C}.reader-candidate{padding:22px 24px;border-radius:12px;background:#17232D;border:1px solid #3B4B58}.reader-candidate>p{font-size:20px;line-height:1.6;margin:12px 0}.reader-candidate .reader-note{font-size:18px;color:#B7C3CD}.reader-candidate-controls{display:flex;align-items:center;justify-content:space-between;gap:15px;margin-top:22px}.reader-candidate-controls>a{font-size:18px}.reader-candidate-controls button{cursor:pointer}.reader-actions{display:grid;gap:18px}.reader-actions>article{display:grid;grid-template-columns:38px minmax(0,1fr) auto;gap:19px;align-items:start;padding:23px;background:#17232D;border:1px solid #3B4B58;border-radius:12px}.reader-order{font-size:23px;line-height:1.5;color:#B7C3CD}.reader-actions h3{font-size:24px;line-height:1.4;margin:0 0 6px}.reader-actions p{font-size:18px;color:#B7C3CD;line-height:1.55;margin:0 0 10px}.reader-actions strong{font-size:20px;line-height:1.55;font-weight:500}.reader-actions a{font-size:18px;white-space:nowrap}.reader-design-note{font-size:17px;color:#B7C3CD;margin:22px 0 0}.reader-developer{margin:25px 0;border:1px solid #3B4B58;border-radius:12px;padding:0;background:#17232D;scroll-margin-top:20px}.reader-developer>summary{padding:18px 22px;font-size:19px;color:#B7C3CD;cursor:pointer}.reader-developer>.a7-details{margin:20px}.reader-raw-top{padding:5px 22px 18px;color:#B7C3CD;font-size:18px}.reader-raw-top p{font-size:18px;line-height:1.6}.reader-raw-top a{font-size:18px;color:#CBD6E0}.reader-sr-only{position:absolute;width:1px;height:1px;overflow:hidden;clip:rect(0,0,0,0);white-space:nowrap;padding:0;border:0}
@media(max-width:1000px){.reader-score-layout{grid-template-columns:200px 1fr;gap:15px}.reader-score-layout .reader-metrics{gap:12px}.reader-score-layout .reader-metric{padding:17px 13px}.reader-metric strong{font-size:34px}.reader-score strong{font-size:45px}.reader-score small{font-size:18px}.reader-wallet-flow{gap:12px}.reader-wallet-flow strong{font-size:27px}.reader-steps li{padding:16px}.reader-steps strong{font-size:19px}.reader-categories{gap:9px}.reader-category>span{font-size:18px}}
@media(max-width:800px){.reader-panel{padding:25px}.reader-panel h2{font-size:29px}.reader-score-layout{grid-template-columns:1fr}.reader-score{display:flex;align-items:center;justify-content:space-between;gap:20px;flex-wrap:wrap}.reader-score strong{margin:0}.reader-score p{margin:0}.reader-choice-grid,.reader-two{gap:16px}.reader-choice{padding:19px;grid-template-columns:1fr}.reader-choice>span{grid-column:auto}.reader-choice>b{font-size:27px}.reader-two{grid-template-columns:1fr}.reader-categories{grid-template-columns:repeat(3,1fr)}.reader-settings{grid-template-columns:repeat(2,1fr)}.reader-steps{grid-template-columns:1fr}.reader-next{display:block}.reader-next>p{margin:7px 0 9px}.reader-actions>article{grid-template-columns:28px 1fr;gap:15px}.reader-actions a{grid-column:2}.reader-toolbar h2{font-size:25px}.reader-list-head{align-items:flex-start}.reader-draw-list{grid-template-columns:1fr 1fr}}
@media(max-width:560px){.reader-toolbar{display:block}.reader-toolbar>a{display:inline-block;margin-top:12px}.reader-tabs{gap:7px}.reader-tabs>button{font-size:18px;padding:8px 12px}.reader-panel{padding:22px 20px}.reader-panel h2{font-size:27px}.reader-lead{font-size:20px}.reader-metrics{grid-template-columns:1fr;gap:10px}.reader-metric{display:flex;align-items:center;justify-content:space-between;gap:16px;padding:14px 18px}.reader-metric strong{font-size:32px;margin:0}.reader-score-layout .reader-metric{padding:14px 18px}.reader-score-layout .reader-metrics{gap:10px}.reader-score{padding:18px;gap:10px 15px}.reader-score strong{font-size:42px}.reader-case-head{display:block}.reader-case-head>span{display:block;margin-top:8px}.reader-choice-grid{grid-template-columns:1fr}.reader-choice{grid-template-columns:1fr auto}.reader-choice>span{grid-column:1/-1}.reader-choice>strong{font-size:22px}.reader-choice>b{font-size:25px}.reader-composition{padding:18px}.reader-card{padding:19px}.reader-product{padding:22px}.reader-categories{grid-template-columns:1fr 1fr}.reader-candidate{padding:19px}.reader-candidate-controls{flex-wrap:wrap}.reader-candidate-controls>a{order:3;width:100%;text-align:center}.reader-controls{width:100%}.reader-controls input{width:100%;max-width:250px}.reader-controls label:first-child{flex:1;min-width:140px}.reader-controls select{min-width:115px}.reader-draw-list{grid-template-columns:1fr}.reader-settings{grid-template-columns:1fr 1fr;gap:18px}.reader-settings strong{font-size:19px}.reader-actions>article{padding:19px}.reader-actions h3{font-size:22px}.reader-photo-placeholder{padding:35px 20px}.reader-photo-placeholder h3{font-size:23px}}
@media(prefers-reduced-motion:reduce){.reader-app{scroll-behavior:auto}}
@media print{.reader-tabs,.reader-pagination,.reader-controls,.reader-developer,.reader-toolbar>a,.reader-candidate-controls{display:none}.reader-app.reader-enhanced .reader-panel[hidden]{display:none}.reader-panel,.reader-card,.reader-metric,.reader-score,.reader-choice,.reader-product,.reader-candidate,.reader-actions>article{break-inside:avoid}.reader-app{color:#18232D}.reader-panel{border:1px solid #B7C3CD}}


.reader-app .reader-inline-plans{display:grid;gap:28px;margin-top:24px}
.reader-app .reader-inline-plan{padding:28px;background:#1D2A35;border:1px solid #364652;border-radius:16px}
.reader-app .reader-inline-head{display:flex;gap:16px;align-items:flex-start;margin:0 0 24px}
.reader-app .reader-inline-order{flex:0 0 36px;display:grid;place-items:center;width:36px;height:36px;border-radius:10px;background:#344653;color:#F3F6F9;font-size:20px;font-weight:700}
.reader-app .reader-inline-head h3{font-size:26px;line-height:1.4;margin:0 0 8px;letter-spacing:-.025em}
.reader-app .reader-inline-head p{margin:0;font-size:17px;line-height:1.55;color:#B7C3CD}
.reader-app .reader-inline-facts{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:16px;margin-bottom:24px}
.reader-app .reader-inline-facts>div{padding:18px 20px;background:#25343F;border-radius:12px}
.reader-app .reader-inline-facts span{display:block;color:#B7C3CD;font-size:17px;margin-bottom:8px}
.reader-app .reader-inline-facts strong{font-size:30px;font-weight:700;line-height:1.3}
.reader-app .reader-inline-facts small{font-size:18px;font-weight:400;color:#B7C3CD;margin-left:6px}
.reader-app .reader-inline-pair{display:grid;grid-template-columns:1fr 1fr;gap:24px;margin:24px 0}
.reader-app .reader-inline-pair h4,.reader-app .reader-inline-ui h4{font-size:20px;line-height:1.45;margin:0 0 12px;color:#F3F6F9}
.reader-app .reader-inline-pair p,.reader-app .reader-inline-ui p,.reader-app .reader-inline-summary p{font-size:18px;line-height:1.7;margin:0 0 12px;color:#E0E7EC;word-break:keep-all;overflow-wrap:break-word}
.reader-app .reader-inline-fix{border-left:3px solid #72CBB0;background:#23343B;padding:16px 20px;border-radius:0 10px 10px 0;margin-top:20px}
.reader-app .reader-inline-fix>span{display:block;font-size:16px;font-weight:700;color:#8ED5BC;margin-bottom:7px}
.reader-app .reader-inline-fix p{font-size:18px;line-height:1.65;margin:0;color:#EEF4F6;word-break:keep-all;overflow-wrap:break-word}
.reader-app .reader-inline-ui-grid{display:grid;grid-template-columns:1fr 1fr;gap:20px}
.reader-app .reader-inline-ui{padding:22px;background:#25333F;border-radius:12px;display:flex;flex-direction:column}
.reader-app .reader-inline-ui .reader-inline-fix{margin-top:auto}
.reader-app .reader-inline-ui .reader-inline-limit{font-size:17px;color:#B7C3CD;margin-bottom:20px}
.reader-app .reader-inline-summary{padding:24px;margin-top:24px;background:#25333F;border-radius:12px}
.reader-app .reader-inline-summary h3{font-size:22px;margin:0 0 16px;color:#F3F6F9}
.reader-app .reader-inline-summary .reader-note{font-size:17px;color:#B7C3CD;margin-bottom:0}
.reader-app .reader-candidate .reader-inline-limit{font-size:18px;line-height:1.65;color:#B7C3CD}
.reader-app .reader-candidate-controls{justify-content:space-between;margin-top:20px}
@media(max-width:850px){.reader-app .reader-inline-ui-grid,.reader-app .reader-inline-pair{grid-template-columns:1fr}.reader-app .reader-inline-plan{padding:22px}.reader-app .reader-inline-head h3{font-size:24px}}
@media(max-width:600px){.reader-app .reader-inline-facts{grid-template-columns:1fr}.reader-app .reader-inline-plan{padding:18px}.reader-app .reader-inline-head{gap:12px}.reader-app .reader-inline-ui{padding:18px}.reader-app .reader-inline-fix{padding:14px 16px}}

.reader-app .reader-ui-card[hidden]{display:none}
.reader-app .reader-ui-card{min-width:0;scroll-margin-top:24px}
.reader-app .reader-ui-card figure,.reader-app .reader-evidence-figure{margin:18px 0}
.reader-app .reader-ui-card figure>button[data-zoom-src],.reader-app .reader-evidence-figure>button[data-zoom-src]{display:block;width:100%;padding:10px;border:1px solid #3B4B58;border-radius:10px;background:#111B24;cursor:zoom-in}
.reader-app .reader-ui-card figure img,.reader-app .reader-evidence-figure img{display:block;width:auto;max-width:100%;height:auto;max-height:480px;object-fit:contain;margin:0 auto}
.reader-app .reader-ui-card figcaption,.reader-app .reader-evidence-figure figcaption{font-size:17px;line-height:1.55;color:#B7C3CD;margin-top:8px}
.reader-app .reader-capture-missing{padding:20px;border:1px dashed #3B4B58;border-radius:10px;color:#B7C3CD;font-size:18px;line-height:1.6}
#reader-image-dialog{max-width:calc(100vw - 32px);width:1100px;max-height:calc(100vh - 32px);padding:20px 24px;border:1px solid #3B4B58;border-radius:14px;background:#17232D;color:#F3F6F9;overflow:auto;font-family:inherit}
#reader-image-dialog::backdrop{background:rgba(7,13,18,.88)}
#reader-image-dialog [data-zoom-image]{display:block;width:auto;max-width:100%;height:auto;max-height:calc(100vh - 170px);object-fit:contain;margin:18px auto}
#reader-image-dialog [data-zoom-caption-text]{font-size:18px;line-height:1.6;color:#CBD6E0;overflow-wrap:anywhere}
#reader-image-dialog [data-zoom-close]{min-height:44px;padding:8px 16px;border:1px solid #3B4B58;border-radius:8px;background:#25333F;color:#F3F6F9;font:inherit;font-size:18px;cursor:pointer}
#reader-image-dialog [data-zoom-original]{display:inline-block;margin:10px 0;color:#CBD6E0;font-size:18px;text-underline-offset:4px}
#reader-image-dialog button:focus-visible,#reader-image-dialog a:focus-visible,#reader-image-dialog:focus-visible{outline:3px solid #E7B868;outline-offset:4px}
@media(max-width:650px){#reader-image-dialog{padding:16px;width:calc(100vw - 24px);max-width:calc(100vw - 24px)}.reader-app .reader-ui-card figure>button[data-zoom-src]{padding:5px}}
@media print{.reader-app .reader-ui-card[hidden],.reader-app .reader-panel[hidden]{display:none}#reader-image-dialog{display:none!important}.reader-app .reader-ui-card figure img{max-height:none}}
`;

const script = String.raw`
(function(){
  'use strict';
  var app=document.getElementById('reader-details');if(!app)return;
  var panels=Array.from(app.querySelectorAll('.reader-panel'));
  var tabs=Array.from(app.querySelectorAll('button[data-panel],button[data-reader-target]'));
  var lastReader=null,activePanel=null;
  var issuePanel=document.getElementById('a7-issues');
  var issueCards=Array.from((issuePanel||app).querySelectorAll('.reader-ui-card[data-reader-group]'));
  var groupButtons=Array.from((issuePanel||app).querySelectorAll('button[data-reader-group]'));
  var group='all',issueIndex=0;
  var labels={all:'전체',occlusion:'버튼 가림',overlap:'화면 겹침',text:'글자 넘침',outside:'화면 밖',other:'기타 관측'};
  function byId(id){return document.getElementById(id);}
  function reduced(){return !!(window.matchMedia&&window.matchMedia('(prefers-reduced-motion: reduce)').matches);}
  function focus(el){if(!el||typeof el.focus!=='function')return;if(!el.hasAttribute('tabindex')&&!/^(A|BUTTON|INPUT|SELECT|TEXTAREA|SUMMARY)$/.test(el.tagName))el.setAttribute('tabindex','-1');try{el.focus({preventScroll:true});}catch(e){el.focus();}}
  function moveTo(el,shouldFocus,instant){if(!el)return;if(shouldFocus)focus(focusTarget(el));el.scrollIntoView({block:'start',behavior:instant||reduced()?'auto':'smooth'});}
  function openParents(target){for(var el=target;el;el=el.parentElement)if(el.tagName==='DETAILS')el.open=true;}
  function focusTarget(target){return target&&target.tagName==='DETAILS'?target.querySelector('summary'):target;}
  function rememberReader(origin){
    if(!activePanel)return;
    var el=origin||document.activeElement;
    if(!el||!el.isConnected)el=tabs.find(function(tab){return tabTarget(tab)===activePanel.id;})||activePanel;
    lastReader={x:window.scrollX||0,y:window.scrollY||0,panelId:activePanel.id,focus:el,hash:location.hash};
    updateBackButtons();
  }
  function updateBackButtons(){
    app.querySelectorAll('button[data-reader-back]').forEach(function(button){button.disabled=!lastReader;});
  }
  function restoreReader(){
    if(!lastReader)return false;
    var saved=lastReader,panel=byId(saved.panelId);if(!panel)return false;lastReader=null;
    activate(panel,false,false);
    setHash(saved.hash||'#'+encodeURIComponent(saved.panelId));updateBackButtons();
    requestAnimationFrame(function(){var el=saved.focus&&saved.focus.isConnected?saved.focus:tabs.find(function(tab){return tabTarget(tab)===saved.panelId;})||panel;focus(el);window.scrollTo({left:saved.x,top:saved.y,behavior:'auto'});});
    return true;
  }
  function setHash(hash){try{history.replaceState(null,'',hash);}catch(e){}}
  function tabTarget(tab){return tab.dataset.panel||tab.dataset.readerTarget;}
  function visibleIssues(){return issueCards.filter(function(card){return !card.hidden;});}
  function updateIssuePosition(){
    var visible=visibleIssues(),position=byId('reader-candidate-position');
    issueIndex=Math.max(0,Math.min(issueIndex,Math.max(0,visible.length-1)));
    if(position)position.textContent=visible.length?(issueIndex+1)+' / '+visible.length+' · '+(labels[group]||'선택 분류'):'이 분류의 후보가 없습니다.';
    var prev=byId('reader-issue-prev'),next=byId('reader-issue-next');if(prev)prev.disabled=!visible.length||issueIndex===0;if(next)next.disabled=!visible.length||issueIndex===visible.length-1;
  }
  function filterIssues(value){
    group=value||'all';issueIndex=0;
    issueCards.forEach(function(card){card.hidden=group!=='all'&&card.dataset.readerGroup!==group;});
    groupButtons.forEach(function(button){button.setAttribute('aria-pressed',String(button.dataset.readerGroup===group));});
    updateIssuePosition();
  }
  function activate(target,scroll,shouldFocus){
    if(!target)return false;
    var panel=target.classList.contains('reader-panel')?target:target.closest('.reader-panel');
    if(panel&&panels.indexOf(panel)!==-1){
      panels.forEach(function(p){p.hidden=p!==panel;});activePanel=panel;
      tabs.forEach(function(tab){var selected=tabTarget(tab)===panel.id;tab.setAttribute('aria-selected',String(selected));tab.tabIndex=selected?0:-1;});
      if(target.dataset.readerCategory)filterIssues(target.dataset.readerCategory);
      else if(target.matches('button[data-reader-group]'))filterIssues(target.dataset.readerGroup);
      var card=target.matches('.reader-ui-card[data-reader-group]')?target:target.closest('.reader-ui-card[data-reader-group]');
      if(card&&issueCards.indexOf(card)!==-1){if(card.hidden)filterIssues(card.dataset.readerGroup);issueIndex=visibleIssues().indexOf(card);updateIssuePosition();}
    }
    openParents(target);
    if(scroll)requestAnimationFrame(function(){moveTo(target,shouldFocus,false);});
    else if(shouldFocus)focus(focusTarget(target));
    return true;
  }
  function navigate(hash,scroll,shouldFocus,origin){
    var id;try{id=decodeURIComponent(hash.replace(/^#/,''));}catch(e){return false;}
    var target=byId(id);if(!target)return false;
    if(id!=='reader-details'&&activePanel)rememberReader(origin);
    return activate(target,scroll,shouldFocus);
  }
  document.addEventListener('click',function(event){
    if(event.defaultPrevented||event.button!==0||event.metaKey||event.ctrlKey||event.shiftKey||event.altKey)return;
    var link=event.target.closest('a[href^="#"]');if(!link)return;
    var hash=link.getAttribute('href');if(navigate(hash,true,true,link)){event.preventDefault();setHash(hash);}
  },true);
  document.querySelectorAll('.reader-developer>summary').forEach(function(summary){summary.addEventListener('click',function(){if(!summary.parentElement.open)rememberReader();});});
  app.querySelectorAll('button[data-reader-back]').forEach(function(button){button.addEventListener('click',restoreReader);});
  tabs.forEach(function(tab){
    tab.addEventListener('click',function(){var id=tabTarget(tab),target=byId(id);if(activate(target,false,false))setHash('#'+encodeURIComponent(id));});
    tab.addEventListener('keydown',function(event){var at=tabs.indexOf(tab),next=at;if(event.key==='ArrowRight')next=(at+1)%tabs.length;else if(event.key==='ArrowLeft')next=(at+tabs.length-1)%tabs.length;else if(event.key==='Home')next=0;else if(event.key==='End')next=tabs.length-1;else return;event.preventDefault();tabs[next].focus();tabs[next].click();});
  });
  groupButtons.forEach(function(button){button.addEventListener('click',function(){filterIssues(button.dataset.readerGroup);});});
  function stepIssue(delta){var visible=visibleIssues();if(!visible.length)return;issueIndex=Math.max(0,Math.min(issueIndex+delta,visible.length-1));updateIssuePosition();moveTo(visible[issueIndex],true,false);}
  var issuePrev=byId('reader-issue-prev'),issueNext=byId('reader-issue-next');if(issuePrev)issuePrev.addEventListener('click',function(){stepIssue(-1);});if(issueNext)issueNext.addEventListener('click',function(){stepIssue(1);});
  issueCards.forEach(function(card){card.addEventListener('focusin',function(){var at=visibleIssues().indexOf(card);if(at!==-1){issueIndex=at;updateIssuePosition();}});});

  var drawData=null,drawSource=byId('reader-draw-data');if(drawSource){try{var parsed=JSON.parse(drawSource.textContent);if(Array.isArray(parsed))drawData=parsed.filter(function(row){return row&&typeof row==='object'&&!Array.isArray(row);});}catch(e){}}
  var drawPage=0,drawPageSize=6,drawList=byId('reader-draw-list'),drawSearch=byId('reader-draw-search'),drawFilter=byId('reader-draw-filter');
  function resultLabel(row){return row.result==null||row.result===''?'결과 미기록':String(row.result);}
  function renderDraw(){
    if(!drawList)return;
    var pageLabel=byId('reader-draw-page'),prev=byId('reader-draw-prev'),next=byId('reader-draw-next');drawList.replaceChildren();
    if(!drawData){var missing=document.createElement('p');missing.className='reader-empty';missing.textContent='뽑기 결과 자료가 미수집입니다.';drawList.append(missing);if(pageLabel)pageLabel.textContent='결과 자료 미수집';if(prev)prev.disabled=true;if(next)next.disabled=true;return;}
    var query=drawSearch?drawSearch.value.trim().toLowerCase():'',filter=drawFilter?drawFilter.value:'all';
    var filterLabels={new:'신규',duplicate:'중복',unknown:'결과 미기록'};filter=filterLabels[filter]||filter;
    var rows=drawData.filter(function(row){var name=row.name==null?'이름 미기록':String(row.name);return (!query||name.toLowerCase().indexOf(query)!==-1)&&(filter==='all'||filter===''||resultLabel(row)===filter);});
    var pages=Math.max(1,Math.ceil(rows.length/drawPageSize));drawPage=Math.max(0,Math.min(drawPage,pages-1));
    rows.slice(drawPage*drawPageSize,(drawPage+1)*drawPageSize).forEach(function(row){
      var line=document.createElement('div');line.className='reader-draw-row';
      var name=document.createElement('strong');name.textContent=row.name==null?'이름 미기록':String(row.name);
      var state=document.createElement('span');state.className='reader-result'+(resultLabel(row)==='중복'?' reader-duplicate':'');state.textContent=resultLabel(row);
      var detail=document.createElement('small');detail.textContent=(row.order==null?'순서 미기록':String(row.order)+'번째 결과')+' · '+(row.grade==null?'등급 미기록':String(row.grade));
      var token=document.createElement('span');token.className='reader-token';token.textContent=typeof row.tokens==='number'&&Number.isFinite(row.tokens)?row.tokens===0?'토큰 보상 없음':'토큰 '+(row.tokens>0?'+':'')+String(row.tokens):'토큰 보상 미기록';
      line.append(name,state,detail,token);drawList.append(line);
    });
    if(!rows.length){var empty=document.createElement('p');empty.className='reader-empty';empty.textContent='선택한 조건에 맞는 결과가 없습니다.';drawList.append(empty);}
    if(pageLabel)pageLabel.textContent=(drawPage+1)+' / '+pages+' · '+rows.length+'개 결과';if(prev)prev.disabled=drawPage===0;if(next)next.disabled=drawPage>=pages-1;
  }
  if(drawSearch)drawSearch.addEventListener('input',function(){drawPage=0;renderDraw();});if(drawFilter)drawFilter.addEventListener('change',function(){drawPage=0;renderDraw();});
  var drawPrev=byId('reader-draw-prev'),drawNext=byId('reader-draw-next');if(drawPrev)drawPrev.addEventListener('click',function(){drawPage--;renderDraw();});if(drawNext)drawNext.addEventListener('click',function(){drawPage++;renderDraw();});

  var dialog=byId('reader-image-dialog'),zoomState=null;
  function relativeImage(src){
    if(typeof src!=='string'||!src||/^[\\/]|[:?#\\\u0000-\u0020]/.test(src)||! /\.(png|jpe?g|webp)$/i.test(src))return false;
    return src.split('/').every(function(part){var decoded;try{decoded=decodeURIComponent(part);}catch(e){return false;}return !!decoded&&decoded!=='.'&&decoded!=='..'&&!/[\\/:?#\u0000-\u0020]/.test(decoded);});
  }
  function restoreZoom(){
    if(!zoomState)return;var state=zoomState;zoomState=null;
    document.body.style.overflow=state.bodyOverflow;
    requestAnimationFrame(function(){if(state.trigger&&state.trigger.isConnected)focus(state.trigger);window.scrollTo({left:state.x,top:state.y,behavior:'auto'});});
  }
  function closeZoom(){if(!dialog||!zoomState)return;if(typeof dialog.close==='function'&&dialog.open){dialog.close();restoreZoom();}else{dialog.removeAttribute('open');restoreZoom();}}
  function openZoom(trigger){
    if(!dialog||zoomState)return;var src=trigger.dataset.zoomSrc;if(!relativeImage(src))return;
    var image=dialog.querySelector('[data-zoom-image]'),caption=dialog.querySelector('[data-zoom-caption-text]'),original=dialog.querySelector('[data-zoom-original]'),close=dialog.querySelector('[data-zoom-close]');if(!image)return;
    zoomState={trigger:trigger,x:window.scrollX||0,y:window.scrollY||0,bodyOverflow:document.body.style.overflow};
    image.setAttribute('src',src);image.setAttribute('alt',trigger.dataset.zoomCaption||'이 보고서에 연결된 실제 화면 캡처');if(caption)caption.textContent=trigger.dataset.zoomCaption||'이 보고서에 연결된 실제 화면 캡처';
    if(original){original.setAttribute('href',src);original.setAttribute('target','_blank');original.setAttribute('rel','noopener');}
    document.body.style.overflow='hidden';dialog.setAttribute('aria-modal','true');
    try{if(typeof dialog.showModal==='function')dialog.showModal();else dialog.setAttribute('open','');}catch(e){dialog.setAttribute('open','');}
    focus(close||dialog);
  }
  app.addEventListener('click',function(event){var trigger=event.target.closest('[data-zoom-src]');if(!trigger||event.defaultPrevented||event.button!==0||event.metaKey||event.ctrlKey||event.shiftKey||event.altKey)return;if(!relativeImage(trigger.dataset.zoomSrc))return;event.preventDefault();openZoom(trigger);});
  if(dialog){
    dialog.querySelectorAll('[data-zoom-close]').forEach(function(button){button.addEventListener('click',closeZoom);});
    dialog.addEventListener('cancel',function(event){event.preventDefault();closeZoom();});dialog.addEventListener('close',restoreZoom);
    dialog.addEventListener('click',function(event){if(event.target===dialog)closeZoom();});
    dialog.addEventListener('keydown',function(event){
      if(!zoomState)return;if(event.key==='Escape'){event.preventDefault();closeZoom();return;}if(event.key!=='Tab')return;
      var controls=Array.from(dialog.querySelectorAll('button:not([disabled]),a[href],input:not([disabled]),select:not([disabled]),textarea:not([disabled]),[tabindex]:not([tabindex="-1"])')).filter(function(el){return !el.hidden&&!el.closest('[hidden]');});
      if(!controls.length){event.preventDefault();focus(dialog);return;}
      var first=controls[0],last=controls[controls.length-1],current=document.activeElement;
      if(event.shiftKey&&(current===first||controls.indexOf(current)===-1)){event.preventDefault();focus(last);}else if(!event.shiftKey&&(current===last||controls.indexOf(current)===-1)){event.preventDefault();focus(first);}
    });
  }
  document.querySelectorAll('.a7-detail-body table').forEach(function(table){
    var existing=table.closest('.a7-table-scroll,.table-scroll,.table-wrap');
    if(existing){if(!existing.hasAttribute('tabindex'))existing.setAttribute('tabindex','0');if(!existing.hasAttribute('role'))existing.setAttribute('role','region');if(!existing.hasAttribute('aria-label'))existing.setAttribute('aria-label','상세 표 · 가로로 스크롤');return;}
    var wrapper=document.createElement('div');wrapper.className='a7-table-scroll';wrapper.setAttribute('tabindex','0');wrapper.setAttribute('role','region');wrapper.setAttribute('aria-label','상세 표 · 가로로 스크롤');table.parentNode.insertBefore(wrapper,table);wrapper.appendChild(table);
  });
  app.classList.add('reader-enhanced');filterIssues('all');renderDraw();updateBackButtons();
  var firstPanel=byId('a7-evaluation')||panels[0];if(firstPanel)activate(firstPanel,false,false);
  window.addEventListener('hashchange',function(){navigate(location.hash,true,true);});if(location.hash)navigate(location.hash,true,false);
})();
`;

module.exports = {styles,script};
