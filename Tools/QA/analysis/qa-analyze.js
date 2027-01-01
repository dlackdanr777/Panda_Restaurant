#!/usr/bin/env node
'use strict';

// Offline analysis of explicitly selected QA-owned records. Never starts a player.
// Unknown/missing data remain unknown; the report's own verdict is unchanged.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const { summarize: summarizeEconomy, compareRuns: compareEconomyRuns } = require('./qa-economy');
const { analyze: analyzePerformance } = require('./qa-performance');
const { summarize: summarizePersona, compare: comparePersonas, parseCounterfactual, describeChoice } = require('./qa-persona');
const { summarize: summarizeBatch } = require('./qa-batch');
const { summarize: summarizeMemory } = require('./qa-memory');
const { summarize: summarizeMinuteTimeline } = require('./qa-minute-timeline');
const { summarize: summarizeCollection, html: collectionHtml } = require('./qa-collection');
const { aggregateIssueStatistics } = require('./qa-issue-statistics');
const { createDefinedChecks } = require('./qa-defined-rules');
const { buildOverview, overviewHtml, batchOverviewHtml, executionCsvRows, aggregateBatchTestPurchases } = require('./qa-overview');
const runContext = require('./qa-run-context');
const personaEvaluator = require('./qa-evaluation');

const MAX_JSON = 8 * 1024 * 1024;
const MAX_RECORDS = 20000;
const MAX_COUNTERFACTUAL_RECORDS = 64;
const WORKSPACE = path.resolve(__dirname, '..', '..', '..');
const marker=JSON.parse(fs.readFileSync(path.join(WORKSPACE,'Tools','QA','qa-project.json'),'utf8'));
if(marker.schemaVersion!==1||marker.projectKind!=='PANDA_RESTAURANT_QA_INTEGRATED') throw Error('Integrated QA project marker mismatch.');
function fail(message) { throw new Error(message); }
function inside(root, value) {
  const normalize = s => process.platform === 'win32' ? path.resolve(s).toLowerCase() : path.resolve(s);
  const r=normalize(root), p=normalize(value);
  return p===r || p.startsWith(r+path.sep);
}
function validateBatchOutputLocation(out,file,runs) {
  const same=(a,b)=>inside(a,b)&&inside(b,a);
  const batchFolder=path.dirname(file);
  if(inside(out,file)||inside(out,runs)||inside(batchFolder,out)||inside(out,batchFolder))
    fail('Output and batch/run inputs must be separate.');
  if(inside(runs,out)) {
    // QARuns is an input container, not one run. The existing Editor contract
    // writes new reports beside sequential-* evidence, never into an input.
    const match=/^sequential-([a-f0-9]{32})$/.exec(path.basename(batchFolder));
    const evidence=path.join(runs,'evidence');
    const outputName=match&&new RegExp('^ui-batch-analysis-'+match[1]+'-[a-f0-9]{32}$');
    if(!same(runs,path.join(WORKSPACE,'QARuns'))||!match||path.basename(file)!=='batch-summary.json'||
      !same(batchFolder,path.join(evidence,'sequential-'+match[1]))||!same(path.dirname(out),evidence)||!outputName.test(path.basename(out)))
      fail('Output inside QARuns is not a bound new UI batch analysis directory.');
  }
  if(fs.existsSync(out))fail('Output directory already exists; select a new location.');
}
function workspacePath(value) {
  const target=path.resolve(value);
  if (!inside(WORKSPACE,target)) fail('Input/output outside the independent QA workspace.');
  const rootReal=fs.realpathSync.native(WORKSPACE);
  if(fs.lstatSync(WORKSPACE).isSymbolicLink()||!inside(rootReal,WORKSPACE)||!inside(WORKSPACE,rootReal)) fail('QA project root resolves through a link.');
  let current=WORKSPACE;
  for (const part of path.relative(WORKSPACE,target).split(path.sep).filter(Boolean)) {
    current=path.join(current,part);
    try {
      const info=fs.lstatSync(current);
      if (info.isSymbolicLink()) fail('Symbolic links and reparse points are not allowed.');
      if (!inside(rootReal,fs.realpathSync.native(current))) fail('Resolved path outside the independent QA workspace.');
    } catch (e) { if (e.code==='ENOENT') break; throw e; }
  }
  return target;
}
function readJSON(file, required = false) {
  file=workspacePath(file);
  if (!fs.existsSync(file)) { if (required) fail('Required file missing: ' + path.basename(file)); return null; }
  const s = fs.statSync(file); if (!s.isFile() || s.size > MAX_JSON) fail('Invalid or oversized JSON: ' + path.basename(file));
  const data = JSON.parse(fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, ''));
  if (!data || Array.isArray(data) || typeof data !== 'object') fail('Expected JSON object: ' + path.basename(file));
  return data;
}
function digest(file) {
  file=workspacePath(file); if (!fs.existsSync(file)) return null;
  const hash=crypto.createHash('sha256'), buffer=Buffer.alloc(65536), fd=fs.openSync(file,'r');
  try { for (;;) { const n=fs.readSync(fd,buffer,0,buffer.length,null); if (!n) break; hash.update(buffer.subarray(0,n)); } }
  finally { fs.closeSync(fd); }
  return hash.digest('hex');
}
function text(value) { return typeof value === 'string' && value.length <= 160 ? value : null; }
function number(value) { return typeof value === 'number' && Number.isFinite(value) && (!Number.isInteger(value) || Number.isSafeInteger(value)) ? value : null; }
function scalar(value) { return value === null || ['string','number','boolean'].includes(typeof value); }
function safeState(event) {
  const out = {};
  for (const k of ['gold','diamonds','lifetimeIncome','score','waitingPeople','goalOwned','goalEquipped','targetOwned','targetEquipped'])
    if (scalar(event[k]) && (event[k] === null || typeof event[k] !== 'string' || /^-?\d+(?:\.\d+)?$|^(?:True|False)$/i.test(event[k])))
      out[k] = typeof event[k] === 'number' ? number(event[k]) : event[k];
  return out;
}
function safeId(value) { return typeof value === 'string' && /^[A-Za-z0-9_.-]{1,100}$/.test(value) ? value : null; }
function action(event) {
  if (!event || event.kind !== '행동 접수' || typeof event.detail !== 'string') return null;
  const m = /^([A-Za-z][A-Za-z0-9_]{0,79})\|([A-Za-z0-9_./-]{1,100}):/.exec(event.detail);
  if (!m) return null;
  return { action: m[1], targetId: m[2], observedContextTargetId:safeId(event.targetId), playSeconds: number(event.playSeconds),
    processingSeconds: number(event.processingSeconds), state: safeState(event) };
}
function sourceRecord(dir) {
  const requestFile = path.join(dir, 'request.json');
  const resultFile = path.join(dir, 'run-result.json');
  const reportFile = path.join(dir, 'collected', 'player-report.json');
  return { request: readJSON(requestFile, true), result: readJSON(resultFile), report: readJSON(reportFile),
    hashes: { request: digest(requestFile), result: digest(resultFile), report: digest(reportFile),
      stream:digest(path.join(dir,'simulation-events-v1.jsonl')), playerLog:digest(path.join(dir,'player.log')),
      diagnostic:digest(path.join(dir,'player-diagnostic-v1.jsonl')),
      inputEvidence:digest(path.join(dir,'input-evidence.json')),uiObservation:digest(path.join(dir,'ui-observations.json')) } };
}
function sameRunSaveArtifact(dir,request) {
  const result={status:'NOT_CAPTURED',sha256:null,fileName:null,scope:'Same-run immutable QA proposal only. Structural supported-format check; no full payload restoration, authenticity or snapshot-digest verification.'};
  if(!Number.isInteger(request.saveSlot)||request.saveSlot<1||request.saveSlot>3||!(/^[a-f0-9]{32}$/.test(request.runId||'')))return result;
  if(path.basename(path.dirname(dir))!=='QARuns'||!inside(WORKSPACE,path.dirname(path.dirname(dir)))||!inside(path.dirname(path.dirname(dir)),WORKSPACE))return result;
  const fileName='slot-'+request.saveSlot+'-'+request.runId+'.json';
    const scope=request.verificationSlotScope||'';
  if(scope&&!/^(?!0{32}$)[a-f0-9]{32}$/.test(scope)){result.status='INVALID_SUPPORTED_FORMAT';return result;}
  const slotRoot=scope?path.join(WORKSPACE,'QASlots','verification',scope):path.join(WORKSPACE,'QASlots');
  let published=false,file=workspacePath(path.join(slotRoot,'pending',fileName));
  if(!fs.existsSync(file)){
    const current=workspacePath(path.join(slotRoot,'slot-'+request.saveSlot+'.json'));
    if(fs.existsSync(current)){const envelope=readJSON(current);if(envelope?.sourceRunId===request.runId){file=current;published=true;}}
  }
  result.fileName=fileName;
  if(!fs.existsSync(file)){result.status='MISSING';return result;}
  if(!fs.statSync(file).isFile()||fs.statSync(file).size>MAX_JSON){result.status='INVALID_SUPPORTED_FORMAT';return result;}
  const bytes=fs.readFileSync(file);result.sha256=crypto.createHash('sha256').update(bytes).digest('hex');
  let value;
  try{value=JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(bytes).replace(/^\uFEFF/,''));}
  catch{result.status='INVALID_SUPPORTED_FORMAT';return result;}
  if(!value||typeof value!=='object'||Array.isArray(value)){result.status='INVALID_SUPPORTED_FORMAT';return result;}
  if(value.schema!==2){result.status='UNSUPPORTED_FORMAT';return result;}
  const object=x=>x&&typeof x==='object'&&!Array.isArray(x),hash=x=>typeof x==='string'&&/^[a-f0-9]{64}$/i.test(x);
  const sameContent=hash(request.manifestHash)&&hash(value.contentSha256)&&request.manifestHash.toLowerCase()===value.contentSha256.toLowerCase();
  result.status=value.sourceRunId===request.runId&&sameContent&&hash(value.snapshotSha256)&&typeof value.savedUtc==='string'&&Number.isFinite(Date.parse(value.savedUtc))&&object(value.payload)&&['game','stage1','stage2','stage3'].every(k=>object(value.payload[k]))
    ?(published?'SUPPORTED_SAME_RUN_PUBLISHED':'SUPPORTED_SAME_RUN_PENDING'):'INVALID_SUPPORTED_FORMAT';
  return result;
}
// Preserve the valid contiguous prefix of a damaged or oversized diagnostic
// stream. Never join performance samples across unreadable or missing data.
function diagnosticPrefix(dir,runId) {
  const file=workspacePath(path.join(dir,'player-diagnostic-v1.jsonl'));
  if (!fs.existsSync(file)) return {available:false,records:[],malformedLines:0,incomplete:null,reason:'NOT_RECORDED'};
  const fd=fs.openSync(file,'r'), chunk=Buffer.alloc(16384), records=[];
  let pending=Buffer.alloc(0), consumed=0, malformed=0, incomplete=false, reason=null;
  try {
    while (!incomplete && consumed<MAX_JSON && records.length<MAX_RECORDS) {
      const n=fs.readSync(fd,chunk,0,Math.min(chunk.length,MAX_JSON-consumed),null);
      if (!n) break;
      consumed+=n; pending=Buffer.concat([pending,chunk.subarray(0,n)]);
      let ix;
      while (!incomplete && records.length<MAX_RECORDS && (ix=pending.indexOf(10))>=0) {
        let bytes=pending.subarray(0,ix); pending=pending.subarray(ix+1);
        if (bytes.length && bytes[bytes.length-1]===13) bytes=bytes.subarray(0,bytes.length-1);
        if (!bytes.length) continue;
        let d;
        try {
          let line=new TextDecoder('utf-8',{fatal:true}).decode(bytes);
          if (!records.length) line=line.replace(/^\uFEFF/,'');
          if (!line.trim()) continue;
          d=JSON.parse(line);
        } catch { malformed++; incomplete=true; reason='INVALID_RECORD'; break; }
        if (!d || Array.isArray(d) || typeof d!=='object' || d.runId!==runId) {
          malformed++; incomplete=true; reason='INVALID_RECORD_OR_RUN_ID'; break;
        }
        records.push(d);
      }
    }
    // An unterminated last record may have been torn by a crash.
    if (!incomplete) {
      const one=Buffer.alloc(1), hasMore=fs.readSync(fd,one,0,1,null)>0;
      if (records.length>=MAX_RECORDS && (pending.length || hasMore)) {incomplete=true;reason='DIAGNOSTIC_RECORD_LIMIT';}
      else if (consumed>=MAX_JSON && (pending.length || hasMore)) {incomplete=true;reason='DIAGNOSTIC_BYTE_LIMIT';}
      else if (pending.length || hasMore) {incomplete=true;reason='INCOMPLETE_LAST_RECORD';}
    }
  } finally {fs.closeSync(fd);}
  return {available:true,records,malformedLines:malformed,incomplete,reason};
}
function diagnosticLast(dir,runId) {
  const prefix=diagnosticPrefix(dir,runId);
  let lastAction=null;
  for (const d of prefix.records) {
    const a=action({kind:d.lastActionKind,detail:d.lastActionDetail,playSeconds:d.lastActionPlaySeconds,gold:d.lastEventGold});
    if (a) lastAction={...a,observedUtc:text(d.utc),observedPhase:text(d.phase),wallSeconds:number(d.wallSeconds),frame:number(d.frame)};
  }
  return {available:prefix.available,lastAction,malformedLines:prefix.malformedLines,incomplete:prefix.incomplete,reason:prefix.reason,
    scope:'Last sampled accepted dispatch in the valid prefix, not necessarily the most recent sample in the file, a full trace, or proof of completion.'};
}
function diagnosticPerformance(dir,runId) {
  const prefix=diagnosticPrefix(dir,runId);
  if (!prefix.available) return {available:false,reason:prefix.reason,warnings:[]};
  const result=analyzePerformance(prefix.records,runId);
  result.available=true;result.malformedLines=prefix.malformedLines;
  result.sourceIncomplete=prefix.incomplete;result.sourceIncompleteReason=prefix.reason;
  if(prefix.incomplete)result.coverage+=' Only the valid contiguous prefix was read; later data are unknown.';
  return result;
}
// Bounded streaming reader: the logger can retain up to 20,000 records, and a
// process crash may leave an incomplete last line. Never infer process death.
function streamEvidence(dir,runId,requestPolicy,requestSeed,observeDefined) {
  const file=workspacePath(path.join(dir,'simulation-events-v1.jsonl'));
  const result={available:false,startObserved:false,endObserved:false,abnormalFinishObserved:false,
    records:0,malformedLines:0,incomplete:false,acceptedRecords:0,actions:[],progressSamples:0,transactionSamples:0,unclassifiedExceptions:[],observedEffects:[],effectActionRecords:0,effectCapableRecords:0,lastProgress:null,lastValidRecord:null,lastObservedAction:null,purchaseDebitObservations:0,purchaseDebitsWithoutTarget:0,purchaseOwnershipCandidates:[],initialRecordCount:0,initialRowsFingerprint:null,sourceExecutionKind:null,sourceProfileKind:null,sourceStart:null,firstUtc:null,appliedTermination:null,termination:null,soundEnabled:null,actualSettings:null,randomConfigurationSeed:null,policyComparisonSummary:null,policyComparisonSummaryRecords:0,gameChipDiagnostics:[],transactionObservations:[],requiredStaffObservations:[],policyCounterfactual:{recordsSeen:0,legacyRecords:0,invalidRecords:0,captureLimitReached:false,endRecords:0,endOmittedRegularRecords:null,endHadFailure:null,records:[]}};
  if (!fs.existsSync(file)) return result;
  result.available=true;
  const fd=fs.openSync(file,'r'), chunk=Buffer.alloc(16384), pendingPurchases=new Map(); let pending=Buffer.alloc(0), sequence=0;
  function line(bytes) {
    if (!bytes.length) return;
    result.records++;
    if (result.incomplete) return; // Only the contiguous valid prefix is evidence.
    if (result.records>MAX_RECORDS || bytes.length>8192) {result.incomplete=true;return;}
    let d;
    try { d=JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(bytes)); }
    catch { result.malformedLines++; result.incomplete=true; return; }
    if (!d || d.schema!=='ap01-simulation-events-v1' || d.sequence!==sequence+1) {result.malformedLines++;result.incomplete=true;return;}
    sequence=d.sequence;
    if (d.type==='START') {
      if (result.startObserved || d.runId!==runId || d.sequence!==1) {result.incomplete=true;return;}
      result.startObserved=true;
      result.sourceExecutionKind=['POLICY','REPLAY_ACCEPTED_DISPATCH'].includes(d.executionKind)?d.executionKind:null;
      result.sourceProfileKind=['fresh-temporary-no-slots','SLOT_PROFILE'].includes(d.profileKind)?d.profileKind:null;
      result.sourceStart={buildHash:text(d.buildSha256),contentHash:text(d.contentSha256),policyId:safeId(d.policy),policyVersion:text(d.policyVersion),
        seed:number(d.seed),goalId:safeId(d.goalId),seconds:number(d.durationSeconds),tutorialMode:safeId(d.tutorialMode)};
      result.firstUtc=text(d.utc);
      result.appliedTermination=d.appliedTermination&&typeof d.appliedTermination==='object'&&!Array.isArray(d.appliedTermination)?d.appliedTermination:null;
      result.soundEnabled=typeof d.soundEnabled==='boolean'?d.soundEnabled:null;
      result.actualSettings=d.actualSettings&&typeof d.actualSettings==='object'&&!Array.isArray(d.actualSettings)?{skipIntro:typeof d.actualSettings.skipIntro==='boolean'?d.actualSettings.skipIntro:null}:null;
      result.randomConfigurationSeed=typeof d.randomConfigurationSeed==='string'?text(d.randomConfigurationSeed):null;
    } else if (!result.startObserved) {result.incomplete=true;return;}
    if (observeDefined) observeDefined(d);
    if (d.type==='INITIAL_OBSERVATION') {
      result.initialRecordCount++;
      result.initialRowsFingerprint=result.initialRecordCount===1 && d.initialRowsFingerprintSchema==='QA_SYNTHETIC_ROWS_JSON_V1_ORDERED' && typeof d.initialRowsSha256==='string' && /^[0-9a-f]{64}$/.test(d.initialRowsSha256)
        ? {schema:d.initialRowsFingerprintSchema,sha256:d.initialRowsSha256}:null;
    }
    if(d.type==='GAME_CHIP_DIAGNOSTIC'){
      if(result.gameChipDiagnostics.length>=192){result.incomplete=true;return;}
      result.gameChipDiagnostics.push({recordClass:safeId(d.recordClass),purpose:safeId(d.diagnosticPurpose),phase:safeId(d.phase),changeKind:safeId(d.changeKind),inputName:text(d.inputName),inputSha256:text(d.inputSha256),facts:d.facts&&typeof d.facts==='object'&&!Array.isArray(d.facts)?d.facts:null});
    }
    const knownTypes=['GAME_CHIP_DIAGNOSTIC','START','INITIAL_OBSERVATION','ACTION_OBSERVATION','TRANSACTION_OBSERVATION','PROGRESS','FINAL_PROGRESS','TUTORIAL','ERROR','REPLAY_FIRST_DIVERGENCE','POLICY_COUNTERFACTUAL','POLICY_COUNTERFACTUAL_UNAVAILABLE','POLICY_COUNTERFACTUAL_LIMIT','POLICY_COUNTERFACTUAL_SUMMARY','FINISH_REQUESTED','ABNORMAL_FINISH','END','SLOT_RESTORE_OBSERVATION','QA_RULE_OBSERVATION','PSYCHOLOGY_OBSERVATION'];
    result.lastValidRecord={sequence:d.sequence,type:knownTypes.includes(d.type)?d.type:null,
      utc:typeof d.utc==='string' && /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?Z$/.test(d.utc) ? d.utc : null};
    if (d.type==='END') result.endObserved=true;
    if ((d.type==='FINISH_REQUESTED'||d.type==='END')&&d.termination&&typeof d.termination==='object'&&!Array.isArray(d.termination)) result.termination=d.termination;
    if (d.type==='ABNORMAL_FINISH') result.abnormalFinishObserved=true;
    if (d.type==='END') {
      const c=result.policyCounterfactual;c.endRecords++;
      const n=d.logging?.omittedRegularRecords, first=d.logging?.firstFailure, previous=d.logging?.previousFailure;
      const valid=Number.isSafeInteger(n) && n>=0 && (first===null || typeof first==='string') && (previous===null || typeof previous==='string');
      c.endOmittedRegularRecords=c.endRecords===1 && valid?n:null;
      c.endHadFailure=c.endRecords===1 && valid?(first!==null || previous!==null):null;
    }
    if (d.type==='POLICY_COUNTERFACTUAL') {
      const c=result.policyCounterfactual;c.recordsSeen++;
      if (!Object.prototype.hasOwnProperty.call(d,'personaVirtualChoices')) c.legacyRecords++;
      else {
        const parsed=parseCounterfactual(d,result.sourceStart?.seed,result.sourceStart?.policyId,requestPolicy,requestSeed);
        if (!parsed) c.invalidRecords++;
        else if (c.records.length<MAX_COUNTERFACTUAL_RECORDS) c.records.push(parsed);
        else c.captureLimitReached=true;
      }
    }
    if (d.type==='POLICY_COUNTERFACTUAL_SUMMARY') {
      result.policyComparisonSummaryRecords++;
      const names=['callbackCalls','zeroCandidates','oneCandidate','multipleCandidates','observationErrors','eventWriteAttemptsBeforeSummary','eventWriteFailuresBeforeSummary'];
      const valid=names.every(k=>Number.isSafeInteger(d[k]) && d[k]>=0) && typeof d.callbackRegistered==='boolean' &&
        typeof d.streamFailureBeforeSummary==='boolean' && typeof d.comparisonDetailLimitReached==='boolean' &&
        Number.isSafeInteger(d.zeroCandidates+d.oneCandidate+d.multipleCandidates) &&
        d.zeroCandidates+d.oneCandidate+d.multipleCandidates<=d.callbackCalls && d.observationErrors<=d.callbackCalls &&
        (d.callbackRegistered || d.callbackCalls===0) &&
        d.eventWriteFailuresBeforeSummary<=d.eventWriteAttemptsBeforeSummary;
      result.policyComparisonSummary=result.policyComparisonSummaryRecords===1 && valid ?
        {callbackRegistered:d.callbackRegistered,...Object.fromEntries(names.map(k=>[k,d[k]])),
          streamFailureBeforeSummary:d.streamFailureBeforeSummary,comparisonDetailLimitReached:d.comparisonDetailLimitReached,
          summaryRecordObserved:true,scope:'In-process observation; absent or invalid summary is unknown, not zero.'}:null;
    }
    if (d.type==='ACTION_OBSERVATION') {
      result.effectActionRecords++;
      if (Object.prototype.hasOwnProperty.call(d,'observedEffect')) result.effectCapableRecords++;
      if (d.kind==='행동 접수') result.acceptedRecords++;
      const a=action({...d,diamonds:d.dia}); if (a) result.actions.push(a);
      const effects={Order:'ORDER_ACCEPTED',Serve:'SERVING_STARTED',Clean:'TABLE_EMPTY_AFTER_CLEAN'};
      if (a && effects[a.action]===d.observedEffect)
        result.observedEffects.push({action:a.action,targetId:a.targetId,effect:d.observedEffect,sequence:d.sequence,playSeconds:a.playSeconds});
      if (d.kind==='행동 접수' || d.kind==='행동 실패') {
        const observed=action({...d,kind:'행동 접수',diamonds:d.dia});
        result.lastObservedAction={kind:d.kind==='행동 접수'?'ACCEPTED':'FAILED',sequence:d.sequence,
          action:observed?.action??null,targetId:observed?.targetId??null,playSeconds:number(d.playSeconds)};
      }
    }
    if (d.type==='PROGRESS' || d.type==='FINAL_PROGRESS') {
      result.progressSamples++;
      result.lastProgress={wallSeconds:number(d.wallSeconds),gameClockSeconds:number(d.gameClockSeconds),stagePlaySeconds:number(d.stagePlaySeconds),
        gold:number(d.gold),dia:number(d.dia),score:number(d.score),scene:safeId(d.scene),targetId:safeId(d.targetId)};
    }
    if (d.type==='TRANSACTION_OBSERVATION') {
      result.transactionSamples++;
      // Internal HTML presentation only. Existing serialized summaries, ledger
      // arithmetic and rule judgments are unchanged by these bound records.
      result.transactionObservations.push({id:safeId(d.id),kind:safeId(d.kind),source:safeId(d.source),reference:safeId(d.reference),before:number(d.before),after:number(d.after),amount:number(d.amount),condition:typeof d.condition==='boolean'?d.condition:null,afterStop:typeof d.afterStop==='boolean'?d.afterStop:null,sequence:d.sequence,utc:text(d.utc)});
      const id=safeId(d.reference), amount=number(d.amount), before=number(d.before), after=number(d.after);
      if (d.kind==='BALANCE_MUTATION' && d.source==='FURNITURE_PURCHASE' && Number.isSafeInteger(amount) && amount<0) {
        result.purchaseDebitObservations++;
        if (!id) result.purchaseDebitsWithoutTarget++;
      }
      if (d.kind==='BALANCE_MUTATION' && d.source==='FURNITURE_PURCHASE' && id && d.condition===true && d.afterStop===false &&
          Number.isSafeInteger(amount) && amount<0 && Number.isSafeInteger(before) && Number.isSafeInteger(after) &&
          Number.isSafeInteger(after-before) && after-before===amount)
        pendingPurchases.set(id,{targetId:id,purchaseSequence:d.sequence,amount,firstFalse:null,lastFalse:null,ownedSeen:false,lastTime:null,clockDiscontinuity:false});
    }
    if(d.type==='SLOT_RESTORE_OBSERVATION'&&d.observationPhase==='STAGE_READY_BEFORE_FIRST_BOT_TICK'&&d.requiredStaffSemantic&&typeof d.requiredStaffSemantic==='object'&&!Array.isArray(d.requiredStaffSemantic))
      result.requiredStaffObservations.push({observationPhase:d.observationPhase,requiredStaffSemantic:d.requiredStaffSemantic,sequence:d.sequence,utc:text(d.utc)});
    if ((d.type==='ACTION_OBSERVATION' || d.type==='PROGRESS' || d.type==='FINAL_PROGRESS') &&
        safeId(d.targetId) && pendingPurchases.has(d.targetId) && typeof d.targetOwned==='boolean') {
      const p=pendingPurchases.get(d.targetId), t=number(d.playSeconds ?? d.stagePlaySeconds);
      if (t!==null && t>=0) { if (p.lastTime!==null && t<p.lastTime) p.clockDiscontinuity=true; p.lastTime=t; }
      if (d.targetOwned===true) p.ownedSeen=true;
      else if (t!==null && t>=0 && !p.ownedSeen) {
        if (!p.firstFalse) p.firstFalse={sequence:d.sequence,playSeconds:t};
        else if (t>=p.firstFalse.playSeconds+5) p.lastFalse={sequence:d.sequence,playSeconds:t};
      }
    }
    if (d.type==='ERROR' && ((d.kind==='UNKNOWN_EXCEPTION' && d.code==null && d.category==='UNKNOWN') || d.code==='E901'))
      result.unclassifiedExceptions.push({kind:'UNKNOWN_EXCEPTION',code:null,category:'UNKNOWN',
        evidence:'QA bootstrap caught an exception; its origin and game responsibility are not established.',phase:safeId(d.stage),utc:text(d.utc),
        legacyCodeIgnored:d.code==='E901'});
  }
  try {
    while (result.records<=MAX_RECORDS) {
      const n=fs.readSync(fd,chunk,0,chunk.length,null); if (!n) break;
      pending=Buffer.concat([pending,chunk.subarray(0,n)]);
      let ix; while ((ix=pending.indexOf(10))>=0) {line(pending.subarray(0,ix));pending=pending.subarray(ix+1);}
      if (pending.length>8192) {result.incomplete=true;break;}
    }
    if (pending.length) {result.incomplete=true;result.malformedLines++;}
    if (result.records>MAX_RECORDS) result.incomplete=true;
  } finally { fs.closeSync(fd); }
  result.purchaseOwnershipCandidates=[...pendingPurchases.values()].filter(p=>!p.ownedSeen && !p.clockDiscontinuity && p.firstFalse && p.lastFalse);
  // An untrusted partial stream is evidence only of the portion successfully read.
  return result;
}
function unityExceptionEvidence(dir) {
  const file=workspacePath(path.join(dir,'player.log'));
  const result={available:false,scanIncomplete:false,exceptions:[],bootstrapBlockedEvidence:null,scope:'Header and adjacent stack-shaped line only; text may itself be logged. Full message and stack are omitted; game responsibility unknown. One bounded AP01_BOOT_BLOCKED message is preserved separately as recorded Player startup evidence, not a game diagnosis.'};
  if (!fs.existsSync(file)) return result;
  if (fs.statSync(file).size>MAX_JSON) {result.scanIncomplete=true;return result;}
  const lines=fs.readFileSync(file,'utf8').split(/\r?\n/); result.available=true;
  for (let i=0;i<lines.length;i++) {
    if(!result.bootstrapBlockedEvidence && /^AP01_BOOT_BLOCKED [^\x00-\x1f]+$/.test(lines[i]))
      result.bootstrapBlockedEvidence={source:'PLAYER_RECORDED_STARTUP_BLOCK',file:'player.log',line:i+1,message:lines[i].slice(0,512),truncated:lines[i].length>512,scope:'Recorded text only; not an inferred cause or a game defect verdict.'};
    const m=/^((?:[A-Za-z_][A-Za-z0-9_]*\.)*(?:[A-Za-z_][A-Za-z0-9_]*Exception|Exception)):(?:\s|$)/.exec(lines[i]);
    if (!m) continue;
    const adjacent=lines.slice(i+1,i+4).some(s=>/^\s*at\s+\S/.test(s) || /^\s*\S[^\r\n]*\(at\s+Assets\//.test(s));
    if (adjacent) result.exceptions.push({line:i+1,exceptionType:m[1]});
    if (result.exceptions.length>=1000) {result.scanIncomplete=true;break;}
  }
  return result;
}
function directExitRecorded(request,result) {
  const e=result?.processExitEvidence;
  if (e?.schemaVersion===2) {
    // V4's proof describes the creation-owned exit observation; it does not
    // establish why the process ended or prove the whole Job is empty.
    const utc=typeof e.observedUtc==='string' && /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?Z$/.test(e.observedUtc)
      ? Date.parse(e.observedUtc) : NaN;
    const validUtc=Number.isFinite(utc) && new Date(utc).toISOString().slice(0,19)===e.observedUtc.slice(0,19);
    let timeOrder=false;
    if (validUtc && typeof e.startUtcTicks==='string' && /^\d{15,20}$/.test(e.startUtcTicks)) {
      const ticks=BigInt(e.startUtcTicks), unixEpochTicks=621355968000000000n;
      const fraction=(e.observedUtc.match(/\.(\d{1,7})Z$/)?.[1] || '').padEnd(7,'0');
      const wholeSecond=Date.parse(e.observedUtc.slice(0,19)+'Z');
      const observedTicks=unixEpochTicks+BigInt(wholeSecond)*10000n+BigInt(fraction);
      timeOrder=ticks>=unixEpochTicks && ticks<=observedTicks;
    }
    const forceValid=e.wasForceTerminated===undefined && result.forceTerminated===null &&
      e.forceTerminationAttempted===result.forceTerminationAttempted && e.forceTerminationRequested===result.forceTerminationRequested &&
      e.terminationCause===result.terminationCause &&
      ((e.forceTerminationAttempted===false && e.forceTerminationRequested===false && e.terminationCause==='UNKNOWN') ||
       (e.forceTerminationAttempted===true && e.forceTerminationRequested===true && e.terminationCause==='UNKNOWN_AFTER_FORCE_REQUEST'));
    return !!(e.source==='CREATION_OWNED_EXIT_OBSERVATION' && e.identitySource==='LIVE_DIRECT_PROCESS_HANDLE' &&
      e.imagePathSource==='DIRECT_HANDLE_BEFORE_RESUME' && e.commandLineVerification==='NOT_REQUERIED' && e.exitConfirmed===true &&
      typeof request?.runId==='string' && /^[a-f0-9]{32}$/.test(request.runId) && e.runId===request.runId && e.runId===result.runId &&
      typeof request.requestId==='string' && /^[a-f0-9]{32}$/.test(request.requestId) && request.requestId===result.requestId &&
      result.creationAttempted===true && result.creationState==='CREATED' && Number.isSafeInteger(e.pid) && e.pid>0 && e.pid===result.pid &&
      typeof e.exeSha256==='string' && /^[a-f0-9]{64}$/i.test(e.exeSha256) && typeof request.buildHash==='string' &&
      e.exeSha256.toLowerCase()===request.buildHash.toLowerCase() && timeOrder && Number.isSafeInteger(e.exitCode) && e.exitCode===result.exitCode && forceValid);
  }
  const legacyForce = e && typeof e.wasForceTerminated==='boolean' && e.wasForceTerminated===result.forceTerminated &&
    result.forceTerminationAttempted===undefined && result.forceTerminationRequested===undefined && result.terminationCause===undefined;
  const currentForce = e && e.wasForceTerminated===null && result.forceTerminated===null &&
    e.forceTerminationAttempted===result.forceTerminationAttempted && e.forceTerminationRequested===result.forceTerminationRequested &&
    e.terminationCause===result.terminationCause &&
    ((result.forceTerminationAttempted===false && result.forceTerminationRequested===false && result.terminationCause==='UNKNOWN') ||
     (result.forceTerminationAttempted===true && result.forceTerminationRequested===true && result.terminationCause==='UNKNOWN_AFTER_FORCE_REQUEST'));
  const forceEvidenceValid = legacyForce || currentForce;
  return !!(e && e.schemaVersion===1 && e.source==='DIRECT_PROCESS_HANDLE_WAIT' && e.identitySource==='LIVE_DIRECT_PROCESS_HANDLE' &&
    e.commandLineVerification==='NOT_REQUERIED' && e.exitConfirmed===true && e.runId===request.runId && e.runId===result.runId &&
    Number.isSafeInteger(e.pid) && e.pid>0 && e.pid===result.pid && typeof e.startUtcTicks==='string' && /^\d{15,20}$/.test(e.startUtcTicks) &&
    typeof e.exeSha256==='string' && /^[a-f0-9]{64}$/i.test(e.exeSha256) && typeof request.buildHash==='string' &&
    e.exeSha256.toLowerCase()===request.buildHash.toLowerCase() && typeof e.observedUtc==='string' && /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d+)?Z$/.test(e.observedUtc) &&
    Number.isFinite(Date.parse(e.observedUtc)) && Number.isSafeInteger(e.exitCode) && e.exitCode===result.exitCode && forceEvidenceValid);
}
function analyze(dir) {
  dir=workspacePath(dir);
  const { request, result, report, hashes } = sourceRecord(dir);
  const runId = safeId(request.runId); if (!runId) fail('Missing or invalid runId');
  if ((result && result.runId && result.runId !== runId) || (report && report.runId && report.runId !== runId)) fail('runId mismatch among records');
  if (request.requestId && result?.requestId && request.requestId !== result.requestId) fail('requestId mismatch among request and result');
  const events = Array.isArray(report?.events) ? report.events : [];
  if (events.length > MAX_RECORDS) fail('Too many report events');
  const ledger = report?.ledger && typeof report.ledger === 'object' ? report.ledger : null;
  const entries = Array.isArray(ledger?.entries) ? ledger.entries : [];
  if (entries.length > MAX_RECORDS) fail('Too many ledger entries');
  const definedCollector=createDefinedChecks({request,report,result});
  const stream = streamEvidence(dir,runId,safeId(request.policyId),number(request.seed),definedCollector.observe);
  const saveArtifact=sameRunSaveArtifact(dir,request);
  if(saveArtifact.sha256)hashes.slotArtifact=saveArtifact.sha256;
  const defined=definedCollector.finish({available:stream.available,incomplete:stream.incomplete,endObserved:stream.endObserved,
    omittedRecords:stream.policyCounterfactual.endOmittedRegularRecords,loggingFailure:stream.policyCounterfactual.endHadFailure,saveArtifact});
  const unityExceptions=unityExceptionEvidence(dir);
  const growthEconomy=summarizeEconomy(report);
  const performance=diagnosticPerformance(dir,runId);
  const reportActions=events.map(action).filter(Boolean);
  const useStream = stream.startObserved && (!report || report.eventLimitReached === true || stream.actions.length > reportActions.length);
  const timeline = useStream ? stream.actions : reportActions;
  const acceptedCount = useStream ? stream.acceptedRecords : events.filter(e=>e?.kind==='행동 접수').length;
  const unparsedAcceptedCount = acceptedCount-timeline.length;
  const purchases = entries.filter(e => e && e.source === 'FURNITURE_PURCHASE').map(e => ({
    targetId: safeId(e.sourceReference), playSeconds: number(e.playSeconds), before: number(e.before), after: number(e.after), observed: number(e.observed)
  }));
  const issues = [];
  function issue(code, category, evidence, phase) { issues.push({ code, category, evidence, phase: phase || null }); }
  const exitRecorded=directExitRecorded(request,result);
  if (stream.startObserved && !stream.endObserved && !stream.incomplete && exitRecorded)
    issue('E001','UNKNOWN','No complete END in an intact observed stream; direct-owned process exit was separately recorded. This does not establish the cause.');
  if (result?.status === 'TIMED_OUT') issue('E002','UNKNOWN','Runner recorded a timeout. Root cause and game responsibility are unconfirmed.');
  if (result && exitRecorded && number(result.exitCode) !== null && result.exitCode !== 0 && result.forceTerminationRequested === false)
    issue('E005','UNKNOWN','Direct-owned process exited nonzero; this runner recorded no force request. External termination and underlying cause are unknown.');
  if (ledger && number(ledger.requestedDeltaMismatchCount) > 0)
    issue('E201','GAME_SUSPECT','Observed ledger includes requested-versus-observed delta mismatch; source coverage and reason require investigation.');
  if (ledger?.discontinuity === true) issue('E201','UNKNOWN','Ledger reports a discontinuity; full transaction coverage is not established.');
  if (growthEconomy.status === 'OBSERVED_ARITHMETIC_ANOMALY' && !issues.some(i=>i.code==='E201'))
    issue('E201','UNKNOWN','Independent check found inconsistent observed ledger arithmetic or ordering; origin and full coverage are unknown.');
  if (ledger && entries.some(e => number(e?.after) !== null && e.after < 0))
    issue('E205','GAME_SUSPECT','A recorded ledger after-value is negative; validate valid account and game rules before classification.');
  for (const candidate of stream.purchaseOwnershipCandidates)
    issues.push({code:'E202',category:'UNKNOWN',targetId:candidate.targetId,purchaseSequence:candidate.purchaseSequence,
      firstObservation:candidate.firstFalse,lastObservation:candidate.lastFalse,
      evidence:'Explicit same-target purchase debit followed by two not-owned samples at least five game seconds apart. Debit alone is not purchase success; later or unrecorded state changes, delayed processing, and origin remain unknown.'});
  for (const observed of unityExceptions.exceptions)
    issues.push({code:'E004',category:'UNKNOWN',evidence:'Unity log contains an exception-shaped header and adjacent stack-shaped line; origin and whether it was thrown remain unverified.',line:observed.line,exceptionType:observed.exceptionType});
  issues.push(...performance.warnings);
  issues.push(...defined.issues);
  // E001 is not inferred from absent report or a timeout: exit must be independently confirmed.
  const summary = {
    schemaVersion: 1, tool: 'qa-offline-analysis-v1', source: 'EXISTING_QA_RECORDS', runId,
    recordKind:['SYNTHETIC','CONTROLLED_QA','OBSERVED_QA'].includes(request.recordKind) ? request.recordKind : 'UNDECLARED',
    inputs: { gameBuildId: safeId(request.buildId), gameBuildHash: text(request.buildHash), contentHash: text(request.manifestHash),
      policyId: safeId(report?.policyId || request.policyId), policyVersion: text(report?.policyVersion), seed: number(request.seed),
      profile: safeId(request.profile), targetId: safeId(request.goalId), requestedSeconds: number(request.seconds),
      tutorialMode:safeId(request.tutorialMode), skipIntro:typeof request.skipIntro==='boolean'?request.skipIntro:null, plannedStopAfterSeconds:number(request.plannedStopAfterSeconds),
      runtimeDiagnostic:safeId(request.runtimeDiagnostic),verificationSlotScope:safeId(request.verificationSlotScope),
      chipDiagnosticInput:text(request.chipDiagnosticInput),chipDiagnosticSha256:text(request.chipDiagnosticSha256),
      psychologyMode:safeId(request.psychologyMode),psychologyScenario:safeId(request.psychologyScenario),psychologyRiskMode:safeId(request.psychologyRiskMode),
      psychologyConfigSha256:text(request.psychologyConfigSha256),
      preparationLimitSeconds:number(request.preparationLimitSeconds),watchdogSeconds:number(request.watchdogSeconds),
      unityRandomSeedApplied:typeof report?.unityRandomSeedApplied==='boolean'?report.unityRandomSeedApplied:null,
      observedOpeningGold:number(ledger?.opening),
      testPurchaseEnabled:typeof request.testPurchaseOptions?.enabled==='boolean'?request.testPurchaseOptions.enabled:null,
      testPurchaseBudgetKrw:number(request.testPurchaseOptions?.budgetKrw),testPurchaseBudgetUnit:text(request.testPurchaseOptions?.budgetUnit),
      testPurchaseOptions:request.testPurchaseOptions&&typeof request.testPurchaseOptions==='object'?request.testPurchaseOptions:null,
      observedOpeningDiamonds:number(report?.testPurchase?.opening?.diamonds),
      observedOpeningCumulativeSpentKrw:number(report?.testPurchase?.opening?.cumulativeSpentKrw) },
    execution: { runnerStatus: text(result?.status), sourceVerdict: text(report?.status || result?.sourceStatus),
      forced: typeof result?.forceTerminated === 'boolean' ? result.forceTerminated : null,
      forceTerminationAttempted: typeof result?.forceTerminationAttempted === 'boolean' ? result.forceTerminationAttempted : null,
      forceTerminationRequested: typeof result?.forceTerminationRequested === 'boolean' ? result.forceTerminationRequested : null,
      terminationCause:text(result?.terminationCause),
      exitCode: number(result?.exitCode), directExitRecorded:exitRecorded, finishedDataAvailable: !!report, historicalEvidenceDoesNotEstablishCurrentProcessState: true },
    verdictExplanation: { basis: report?.status === 'INCONCLUSIVE' && report?.verdictBasis === 'OBSERVATION_ONLY_FIXED' ? 'OBSERVATION_ONLY_FIXED' : null,
      startupBuildMatch: typeof report?.buildManifestMatchedAtStartup === 'boolean' ? report.buildManifestMatchedAtStartup : null,
      buildAuthenticityVerified: typeof report?.hashIdentityVerified === 'boolean' ? report.hashIdentityVerified : null,
      ownedSessionCleanupConfirmed: typeof report?.cleanupConfirmed === 'boolean' ? report.cleanupConfirmed : null,
      ledgerStatus: text(ledger?.status), ledgerProvenance: text(ledger?.provenanceStatus),
      eventLimitReached: typeof report?.eventLimitReached === 'boolean' ? report.eventLimitReached : null,
      scope: 'Reported fields only. Fixed basis is read only when explicitly recorded; old records remain unknown. Startup matching is not authenticity. Cleanup is limited to owned session; complete transaction coverage is not established.' },
    economy: { ledgerAvailable: !!ledger, ledgerVerdict: text(ledger?.status), provenance: text(ledger?.provenanceStatus),
      opening: number(ledger?.opening), closing: ledger?.closingObserved === true ? number(ledger?.closing) : null,
      observedNet: ledger?.netObserved === true ? number(ledger?.observedNet) : null,
      unknownSourceCount: number(ledger?.unknownSourceCount), completeCoverageProven:false,
      observedRecordingAnomaly: ledger ? (ledger.eventLimitReached === true || ledger.discontinuity === true || ledger.closingObserved !== true || ledger.netObserved !== true) : null,
      purchases, firstPurchaseGameSeconds: purchases.length ? purchases[0].playSeconds : null,
      scope: 'Observed ledger only; cannot infer full income, delivery, purchase success or acceptance without coverage.' },
    actionTrace: { recordedAcceptedActions: acceptedCount, parsedActions:timeline.length, unparsedAcceptedActions:unparsedAcceptedCount,
      source:useStream?'STREAM':report?'COLLECTED_REPORT':'UNAVAILABLE', eventLimitReached: typeof report?.eventLimitReached === 'boolean' ? report.eventLimitReached : null,
      diagnosticSample:diagnosticLast(dir,runId) },
    stream: {available:stream.available,startObserved:stream.startObserved,endObserved:stream.endObserved,abnormalFinishObserved:stream.abnormalFinishObserved,
      records:stream.records,malformedLines:stream.malformedLines,incomplete:stream.incomplete,progressSamples:stream.progressSamples,
      lastValidRecord:stream.lastValidRecord,lastObservedAction:stream.lastObservedAction,
      transactionSamples:stream.transactionSamples,lastProgress:stream.lastProgress,
      policyComparisonSummary:stream.policyComparisonSummary,policyComparisonSummaryRecords:stream.policyComparisonSummaryRecords,
      policyCounterfactual:{...stream.policyCounterfactual,streamIncomplete:stream.incomplete,available:stream.available,summary:stream.policyComparisonSummary,scope:'Virtual choices are not dispatches, completions or human preferences. Each fresh seeded policy has no prior history; after 3 seconds assumes the entire observed game state is frozen.'},
      unclassifiedExceptions:stream.unclassifiedExceptions,observedEffects:stream.effectCapableRecords>0 ? stream.observedEffects : null,
      effectCoverage:!stream.available?'STREAM_UNAVAILABLE':stream.effectActionRecords===0?'NO_ACTION_RECORDS':stream.effectCapableRecords===0?'FIELD_NOT_RECORDED':stream.effectCapableRecords<stream.effectActionRecords?'FIELD_PRESENT_PARTIALLY':'FIELD_PRESENT_ON_ACTION_RECORDS',
      purchaseDebitObservations:stream.available ? stream.purchaseDebitObservations : null,
      purchaseDebitsWithoutTarget:stream.available ? stream.purchaseDebitsWithoutTarget : null,purchaseOwnershipCandidates:stream.purchaseOwnershipCandidates,
      scope:'START/END are in-process records; neither confirms OS exit. Missing stream does not imply a failure.'},
    unityExceptionScan:unityExceptions,
    performance,
    growthEconomy: {status:growthEconomy.status, observedCategories:growthEconomy.observedCategories ?? null,
      quality:growthEconomy.quality ?? null, incomeWindows:growthEconomy.incomeWindows ?? null, nextGoalEstimate:null,
      stallAssessment:'NOT_ENOUGH_EVIDENCE',employeeAndRecipe:'NOT_COLLECTED'},
    ruleChecksSchema:defined.schema,ruleChecks:defined.ruleChecks,ruleCriteria:defined.criteria,runtimePsychology:defined.runtimePsychology,saveArtifact,
    gameChipDiagnostic:{recordClass:request.chipDiagnosticInput?'DIAGNOSTIC':null,inputName:text(request.chipDiagnosticInput),inputSha256:text(request.chipDiagnosticSha256),
      bindingMatched:stream.gameChipDiagnostics.length>0&&stream.gameChipDiagnostics.every(d=>d.recordClass==='DIAGNOSTIC'&&d.inputName===request.chipDiagnosticInput&&d.inputSha256===request.chipDiagnosticSha256),
      events:stream.gameChipDiagnostics,unsupportedFeatures:stream.gameChipDiagnostics.filter(d=>d.phase==='UNSUPPORTED_GAME_ACTION').map(d=>({...d.facts,evaluated:false,passed:null})),
      passed:null,scope:'Controlled game-chip input observations. Unsupported declared features are not evaluated or passed; existing rule results remain separate.'},
    issues, unimplemented: ['E102-E106','E203-E204','E302-E303','E402-E403','E602','E901-E904'],
    representativeRuleScope:'Only six explicitly defined bounded checks were added. Unsupported cases, missing data and non-reached cases are not PASS. This is not approval of all former 22 catalog codes.',
    coverage: 'E001 requires valid direct exit evidence and an intact START-without-END stream. E002, sampled timing E003/E006 warnings, exception-shaped E004, direct nonzero E005, limited E201/E205 and same-target E202 are implemented. Six bounded representative checks E101/E301/E401/E501/E502/E601 are separately declared in ruleChecks; support, reached opportunities, evaluations and observed episodes are distinct. E202 requires explicit transaction target and two later not-owned samples five game seconds apart; debit is not purchase success and unrecorded changes remain possible. Timing thresholds are screening choices, not a diagnosis. Missing conditions and unimplemented rule families are not PASS.', hashes
  };
  const source=stream.sourceStart, sameHash=(a,b)=>typeof a==='string'&&typeof b==='string'&&/^[0-9a-f]{64}$/i.test(a)&&a.toLowerCase()===b.toLowerCase();
  const comparableState=(a,b)=>['gold','diamonds','lifetimeIncome','score','waitingPeople','goalOwned','goalEquipped','targetOwned','targetEquipped'].every(k=>
    a?.[k]!=null&&b?.[k]!=null&&String(a[k]).toLowerCase()===String(b[k]).toLowerCase());
  const tracesAgree=stream.actions.length===timeline.length && stream.acceptedRecords===stream.actions.length && stream.actions.every((a,i)=>{
    const b=timeline[i];return a.action===b?.action && a.targetId===b.targetId && a.observedContextTargetId===b.observedContextTargetId &&
      a.processingSeconds!==null && a.processingSeconds===b.processingSeconds && comparableState(a.state,b.state);
  });
  const replaySourceConsistent=!!(source && stream.startObserved && stream.endObserved && !stream.incomplete && stream.initialRecordCount===1 &&
    stream.initialRowsFingerprint && stream.sourceExecutionKind==='POLICY' && stream.sourceProfileKind==='fresh-temporary-no-slots' &&
    sameHash(source.buildHash,request.buildHash) && sameHash(source.contentHash,request.manifestHash) && source.policyId===request.policyId &&
    source.policyVersion && source.policyVersion===report?.policyVersion && source.seed!==null && source.seed===number(request.seed) &&
    source.goalId && source.goalId===safeId(request.goalId) && source.seconds!==null && source.seconds>0 && source.seconds===number(request.seconds) &&
    source.tutorialMode && source.tutorialMode===safeId(request.tutorialMode) && request.profile==='fresh-temporary-no-slots' &&
    result?.status==='COMPLETE' && exitRecorded && result.exitCode===0 && tracesAgree && timeline.length>0);
  const plan = { schemaVersion: 1, sourceRunId: runId, gameBuildId: safeId(request.buildId), buildHash: text(request.buildHash),
    contentHash: text(request.manifestHash), policyId: safeId(report?.policyId || request.policyId), policyVersion: text(report?.policyVersion),
    seed: number(request.seed), initialProfile: safeId(request.profile), goalId:safeId(request.goalId), tutorialMode:safeId(request.tutorialMode),
    requestedSeconds:number(request.seconds),skipIntro:typeof request.skipIntro==='boolean'?request.skipIntro:null,
    sourceExecutionKind:stream.startObserved&&!stream.incomplete&&stream.endObserved?stream.sourceExecutionKind:null,
    sourceProfileKind:stream.startObserved&&!stream.incomplete&&stream.endObserved?stream.sourceProfileKind:null,
    sourceRecordConsistency:replaySourceConsistent?'MATCHED':'INSUFFICIENT',
    initialRowsFingerprintSchema:stream.startObserved&&!stream.incomplete&&stream.endObserved?stream.initialRowsFingerprint?.schema??null:null,
    initialRowsSha256:stream.startObserved&&!stream.incomplete&&stream.endObserved?stream.initialRowsFingerprint?.sha256??null:null, actions: timeline,
    status: useStream ? (unparsedAcceptedCount ? 'INCOMPLETE_UNPARSED_ACTIONS' : stream.incomplete || !stream.endObserved ? 'INCOMPLETE_STREAM_ONLY' : timeline.length ? 'OBSERVED_ACCEPTED_ACTIONS_ONLY' : 'INSUFFICIENT_NO_ACCEPTED_ACTIONS') : !report ? 'INSUFFICIENT_NO_COLLECTED_REPORT' : report.eventLimitReached ? 'INCOMPLETE_EVENT_LIMIT' : unparsedAcceptedCount ? 'INCOMPLETE_UNPARSED_ACTIONS' : timeline.length ? 'OBSERVED_ACCEPTED_ACTIONS_ONLY' : 'INSUFFICIENT_NO_ACCEPTED_ACTIONS',
    executionCapability: 'NOT_IMPLEMENTED',
    limitations: ['Recorded accepted dispatch is not verified action completion.', 'Initial state and all timing, callback and random state are not captured.', 'Same seed or matching recorded actions do not guarantee error reproduction.'] };
  const context=runContext.context({request,report,summary,inputEvidence:readJSON(path.join(dir,'input-evidence.json')),
    uiObservation:readJSON(path.join(dir,'ui-observations.json')),inputHash:hashes.inputEvidence,uiHash:hashes.uiObservation});
  summary.inputEvidence=context.input; summary.featureCoverage=context.featureCoverage; summary.uiObservation=context.ui;
  const personaEvaluationFile=path.join(dir,'persona-evaluation-evidence.json');
  const personaEvaluationEvidence=readJSON(personaEvaluationFile);
  hashes.personaEvaluationEvidence=digest(personaEvaluationFile);
  const evaluationDescriptor=report?.personaEvaluationEvidence;
  const evaluationBinding=!personaEvaluationEvidence?'NOT_COLLECTED':!evaluationDescriptor?'REPORT_DESCRIPTOR_NOT_COLLECTED':
    evaluationDescriptor.runId===runId&&evaluationDescriptor.fileName==='persona-evaluation-evidence.json'&&['CAPTURED','PARTIAL'].includes(evaluationDescriptor.status)&&
    typeof evaluationDescriptor.sha256==='string'&&evaluationDescriptor.sha256.toLowerCase()===hashes.personaEvaluationEvidence?'SAME_RUN_REPORT_HASH':'REPORT_DESCRIPTOR_MISMATCH';
  summary.personaEvaluation=personaEvaluator.evaluate({request,report,evidence:evaluationBinding==='SAME_RUN_REPORT_HASH'?personaEvaluationEvidence:null,runId,inputEvidence:summary.inputEvidence});
  summary.personaEvaluation.sourceBinding=evaluationBinding;
  if(personaEvaluationEvidence&&evaluationBinding!=='SAME_RUN_REPORT_HASH')summary.personaEvaluation.reason='선택 기회 파일과 원 Player 보고서의 실행·파일 SHA 연결이 '+(evaluationBinding==='REPORT_DESCRIPTOR_NOT_COLLECTED'?'미수집입니다.':'일치하지 않습니다.')+' 이 파일을 실행 성향 점수로 사용하지 않습니다.';
  summary.personaEvaluation.sourceSha256=hashes.personaEvaluationEvidence;
  summary.analysisProvenance={schemaVersion:1,reportFormatVersion:'QA_REPORT_A8_20261229_V1',analyzerSha256:digest(__filename),
    evaluatorModuleSha256:digest(path.join(__dirname,'qa-evaluation.js')),evaluatorRulesSha256:personaEvaluator.rulesSha256,
    featureScopeModuleSha256:digest(path.join(__dirname,'qa-feature-scope.js')),overviewModuleSha256:digest(path.join(__dirname,'qa-overview.js')),
    contextModuleSha256:digest(path.join(__dirname,'qa-run-context.js')),a7PresentationModuleSha256:digest(path.join(__dirname,'qa-a7-overview.js')),a7RendererModuleSha256:digest(path.join(__dirname,'qa-a7-report.js')),a7RecordsModuleSha256:digest(path.join(__dirname,'qa-a7-records.js')),a8ReaderModuleSha256:digest(path.join(__dirname,'qa-a8-reader.js')),a8InteractionsModuleSha256:digest(path.join(__dirname,'qa-a8-interactions.js')),a8UiEvidenceModuleSha256:digest(path.join(__dirname,'qa-a8-ui-evidence.js')),generatedUtc:new Date().toISOString(),
    sourceRunId:runId,sourceRequestSha256:hashes.request,sourcePlayerReportSha256:hashes.report,
    sourceAnalysis:'RUN_RECORDS_REANALYZED_TO_NEW_DIRECTORY',originalAnalysisId:null,
    scope:'Original run and original analysis are never overwritten. No original analysis selection was supplied; source identity is bound to the immutable run records.'};
  growthEconomy.inputEvidence={status:context.input.status,catalogSha256:context.input.catalogSha256};
  const runnerSettingsFile=path.join(dir,'runner-applied-settings.json'),runnerSettingsRaw=readJSON(runnerSettingsFile);
  hashes.runnerSettingsReceipt=digest(runnerSettingsFile);
  const runnerSettingsReceipt=runnerSettingsRaw?.runId===runId&&runnerSettingsRaw?.requestId===request.requestId&&/^[a-f0-9]{64}$/i.test(runnerSettingsRaw?.argvSha256||'')&&runnerSettingsRaw?.settings&&typeof runnerSettingsRaw.settings==='object'?runnerSettingsRaw:null;
  summary.runnerSettingsEvidence={status:runnerSettingsReceipt?'SAME_RUN_RECEIPT':runnerSettingsRaw?'INVALID_OR_UNBOUND':'NOT_COLLECTED',sha256:hashes.runnerSettingsReceipt};
  summary.executionOverview=buildOverview({request,result,report,summary,plan,economy:growthEconomy,stream,runnerSettingsReceipt});
  return { summary, plan, growthEconomy, report, stream, personaEvidence:evaluationBinding==='SAME_RUN_REPORT_HASH'?personaEvaluationEvidence:null };
}
function compare(expected, actual) {
  if (expected.executionCapability !== 'NOT_IMPLEMENTED' || actual.executionCapability !== 'NOT_IMPLEMENTED' || !Array.isArray(expected.actions) || !Array.isArray(actual.actions)) fail('Unsupported plan');
  const differences = [];
  for (const k of ['gameBuildId','buildHash','contentHash','policyId','policyVersion','seed','initialProfile']) {
    if (expected[k] == null || actual[k] == null) differences.push({ field: k, status:'UNKNOWN', expected: expected[k] ?? null, observed: actual[k] ?? null });
    else if (expected[k] !== actual[k]) differences.push({ field: k, status:'DIFFERENT', expected: expected[k], observed: actual[k] });
  }
  let firstActionDifference = null, unavailable = false;
  const unparsed = expected.status === 'INCOMPLETE_UNPARSED_ACTIONS' || actual.status === 'INCOMPLETE_UNPARSED_ACTIONS';
  if (unparsed) { firstActionDifference={reason:'UNPARSED_ACTIONS_PREVENT_ORDER_COMPARISON'}; unavailable=true; }
  for (let i = 0; !unparsed && i < Math.max(expected.actions.length, actual.actions.length); i++) {
    const a = expected.actions[i], b = actual.actions[i];
    if (!a || !b) {
      if ((!a && expected.status !== 'OBSERVED_ACCEPTED_ACTIONS_ONLY') || (!b && actual.status !== 'OBSERVED_ACCEPTED_ACTIONS_ONLY')) {
        firstActionDifference={index:i,reason:'TRACE_NOT_AVAILABLE_OR_TRUNCATED'}; unavailable=true;
      } else firstActionDifference={index:i,expected:a || null,observed:b || null,reason:'ACTION_OR_TARGET'};
      break;
    }
    if (a.action !== b.action || a.targetId !== b.targetId) { firstActionDifference = { index: i, expected: a, observed: b, reason: 'ACTION_OR_TARGET' }; break; }
    const keys = [...new Set([...Object.keys(a.state || {}), ...Object.keys(b.state || {})])].sort();
    for (const key of keys) {
      if (!(key in (a.state || {})) || !(key in (b.state || {})) || a.state[key] === null || b.state[key] === null) { firstActionDifference = {index:i, field:key, reason:'STATE_NOT_COMPARABLE'}; unavailable=true; break; }
      if (a.state[key] !== b.state[key]) { firstActionDifference = {index:i, field:key, reason:'STATE_DIFFERENT', expected:a.state[key], observed:b.state[key]}; break; }
    }
    if (firstActionDifference) break;
  }
  return { schemaVersion: 1, sourceRunId: expected.sourceRunId, comparisonRunId: actual.sourceRunId, conditionDifferences: differences,
    firstActionDifference, status: differences.some(d => d.status === 'DIFFERENT') || (firstActionDifference && !unavailable) ? 'DIFFERENCE_OBSERVED'
      : unavailable || expected.status !== 'OBSERVED_ACCEPTED_ACTIONS_ONLY' || actual.status !== 'OBSERVED_ACCEPTED_ACTIONS_ONLY' ? 'COMPARISON_INCONCLUSIVE'
      : 'NO_RECORDED_DIFFERENCE_NOT_REPRODUCTION',
    replayExecuted: false, sameBugReproduced: null, limitations: 'Offline comparison of recorded accepted actions and selected state only; not a deterministic replay or error reproduction.' };
}
function aggregate(summaries) {
  const seen = new Set(), groups = new Map();
  for (const s of summaries) {
    if (s?.tool !== 'qa-offline-analysis-v1' || !safeId(s.runId) || !Array.isArray(s.issues) || !s.execution || !s.inputs) fail('Invalid summary');
    if (seen.has(s.runId)) fail('Duplicate runId in input');
    seen.add(s.runId);
    for (const i of s.issues) {
      if (!/^E\d{3}$/.test(i.code) || !/^(UNKNOWN|GAME_SUSPECT|SIMULATOR_ERROR|PERFORMANCE_WARNING)$/.test(i.category)) fail('Invalid issue');
      const recordKind=['SYNTHETIC','CONTROLLED_QA','OBSERVED_QA'].includes(s.recordKind)?s.recordKind:'UNDECLARED';
      const key = i.code + '|' + i.category + '|' + recordKind;
      if (!groups.has(key)) groups.set(key,{ code:i.code, category:i.category, recordKind, occurrences:0, affectedRuns:new Set(), representativeRunIds:[],countIncomplete:false });
      const g=groups.get(key); g.occurrences++; g.affectedRuns.add(s.runId);
      if ((i.code==='E003' || i.code==='E006') && (s.performance?.truncated===true || s.performance?.sourceIncomplete===true)) g.countIncomplete=true;
      if (!g.representativeRunIds.includes(s.runId) && g.representativeRunIds.length < 3) g.representativeRunIds.push(s.runId);
    }
  }
  return {schemaVersion:1,source:'EXPLICIT_OFFLINE_SUMMARIES',runs:summaries.length,
    runnerComplete:summaries.filter(s=>s.execution.runnerStatus==='COMPLETE').length,
    runnerTimedOut:summaries.filter(s=>s.execution.runnerStatus==='TIMED_OUT').length,
    sourcePass:summaries.filter(s=>s.execution.sourceVerdict==='PASS').length,
    sourceInconclusive:summaries.filter(s=>s.execution.sourceVerdict==='INCONCLUSIVE').length,
    issues:[...groups.values()].map(g=>({code:g.code,category:g.category,recordKind:g.recordKind,occurrences:g.occurrences,countStatus:g.countIncomplete?'LOWER_BOUND':'RETAINED_OBSERVATIONS',affectedRuns:g.affectedRuns.size,representativeRunIds:g.representativeRunIds,attempts:null,rate:null})),
    issueStatistics:aggregateIssueStatistics(summaries),
    limits:'Attempt denominators and error-reproduction results are generally not captured; rates require explicit complete per-code opportunity records and attribution. Runner completion and source PASS are distinct.'};
}
function csv(rows) {
  const cell = x => { let s = x == null ? '' : String(x); if (/^[=+\-@\t\r]/.test(s)) s = "'" + s; return '"' + s.replace(/"/g,'""') + '"'; };
  return rows.map(r => r.map(cell).join(',')).join('\r\n')+'\r\n';
}
function output(out, data) {
  out=workspacePath(out);
  if (fs.existsSync(out)) fail('Output directory already exists; select a new location.');
  fs.mkdirSync(out, {recursive:true});
  for (const [name, content] of Object.entries(data)) {
    const target=workspacePath(path.join(out,name));
    if(!inside(out,target))fail('Output member outside the new analysis directory.');
    fs.mkdirSync(path.dirname(target),{recursive:true});
    fs.writeFileSync(target, content, {encoding:'utf8',flag:'wx'});
  }
}
function json(x) { return JSON.stringify(x,null,2)+'\n'; }
function htmlEscape(x) { return String(x).replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;').replace(/"/g,'&quot;'); }
function koreanStatus(value) {
  const labels={COMPLETE:'실행기 완료',TIMED_OUT:'시간 초과',INCOMPLETE:'실행 미완료',INCONCLUSIVE:'판정 보류',PASS:'통과',FAIL:'실패',
    OBSERVED_ARITHMETIC_MATCH:'관측된 원장 계산 일치',OBSERVED_ARITHMETIC_ANOMALY:'관측된 원장 불일치 후보',INSUFFICIENT:'자료 부족',UNAVAILABLE:'원장 미수집',
    MATCH:'기록된 값 일치',DIFFERENT:'기록된 값 다름',UNKNOWN:'미수집',
    DESCRIPTIVE_ONLY_PARTIAL_CONDITIONS_MATCH:'일부 기록 조건 일치 · 참고 비교',DESCRIPTIVE_DIFFERENT_OR_UNKNOWN_CONDITIONS:'조건 차이·미확인 있음 · 단순 수치 대조',INCOMPARABLE_OR_INCOMPLETE:'조건 불일치 또는 자료 부족 · 차이 계산 보류'};
  return labels[value] || (value ? String(value) : '미수집');
}
function economyHtml(summary,economy,reference) {
  const money=x=>x===null || x===undefined ? '미수집' : Number(x).toLocaleString('ko-KR')+' Gold';
  const seconds=x=>x===null || x===undefined ? '미수집' : Number(x).toFixed(1)+'초';
  const labels={tutorialReward:'튜토리얼 보상 관측',coinCollection:'코인 수거 관측',furnitureSpend:'가구 구매 차감 관측',recipeSpend:'레시피 구매 차감 관측',unclassified:'출처 미분류 변동'};
  const categories=economy.observedCategories || {};
  const cards=Object.entries(labels).map(([key,label])=>'<div class="card"><div>'+label+'</div><strong>'+htmlEscape(money(categories[key]))+'</strong></div>').join('');
  const rows=(economy.observedPurchases || []).map(p=>'<tr><td>'+htmlEscape(reference.names[p.targetId]||'이름 미확인')+'<br><small>'+htmlEscape(p.targetId||'ID 미수집')+'</small></td><td>'+htmlEscape(seconds(p.ledgerWallSeconds))+'</td><td>'+htmlEscape(money(p.observed))+'</td><td>'+htmlEscape(money(p.after))+'</td></tr>').join('');
  const observed=(economy.observedContent || []).filter(x=>x.firstObservedOwnedStageSeconds!==null||x.firstObservedEquippedStageSeconds!==null).map(x=>'<tr><td>'+htmlEscape(reference.names[x.targetId]||'이름 미확인')+'<br><small>'+htmlEscape(x.targetId)+'</small></td><td>'+htmlEscape(seconds(x.firstObservedOwnedStageSeconds))+'</td><td>'+htmlEscape(seconds(x.firstObservedEquippedStageSeconds))+'</td></tr>').join('');
  const w=economy.incomeWindows, rate=x=>x?.coinsPerMinute===null||x?.coinsPerMinute===undefined?'미수집':htmlEscape(Number(x.coinsPerMinute).toLocaleString('ko-KR'))+' Gold/분';
  return '<!doctype html><html lang="ko"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>경제·성장 관측</title><style>body{font-family:system-ui,sans-serif;max-width:1100px;margin:40px auto;padding:0 24px;color:#17304b}h1{font-size:30px}h2{margin-top:36px}p,td,th{line-height:1.6}table{border-collapse:collapse;width:100%}td,th{border-bottom:1px solid #cbd5e1;padding:12px;text-align:left}.cards{display:grid;grid-template-columns:repeat(auto-fit,minmax(210px,1fr));gap:12px}.card{background:#eef6f7;border-radius:12px;padding:18px}.card strong{font-size:24px;display:block;margin-top:8px}.note{background:#fff6df;padding:14px;border-radius:8px}small{color:#55677b}</style><body><h1>경제·성장 관측 결과</h1><p>실행 '+htmlEscape(summary.runId)+' · '+htmlEscape(koreanStatus(summary.execution.runnerStatus))+' · 게임 원본 '+htmlEscape(koreanStatus(summary.execution.sourceVerdict))+'</p><p class="note">이 화면은 기록된 일부 관측값입니다. 실행 완료가 전체 게임 검증 통과를 의미하지 않습니다. 계정 복원 대입은 수입에 넣지 않습니다.</p><h2>얼마를 얻고 사용했나요?</h2><div class="cards">'+cards+'</div><p>원장 시작 '+htmlEscape(money(economy.opening))+' → 마지막 '+htmlEscape(money(economy.closing))+' · '+htmlEscape(koreanStatus(economy.status))+'</p><p><small>계산에 포함된 변동만 보여줍니다. 전체 재화 변동과 지급 완료는 확인되지 않았습니다.</small></p><h2>가구 구매 관측</h2><table><thead><tr><th>가구</th><th>원장 경과 시간</th><th>관측된 잔액 변동</th><th>변동 직후 잔액</th></tr></thead><tbody>'+(rows||'<tr><td colspan="4">기록된 구매 관측 없음 또는 미수집</td></tr>')+'</tbody></table><p><small>가구 이름은 해당 실행에서 보존한 입력만 사용합니다. 당시 이름이 없는 과거 자료는 미확인입니다. 구매 완료는 별도 확인이 필요합니다.</small></p><h2>구매 전후 코인 수거 관측</h2><div class="cards"><div class="card"><div>첫 구매 전</div><strong>'+rate(w?.beforeFirstPurchase)+'</strong><small>원장 시작 ~ '+htmlEscape(seconds(w?.beforeFirstPurchase?.endSeconds))+'</small></div><div class="card"><div>마지막 구매 후</div><strong>'+rate(w?.afterLastPurchase)+'</strong><small>'+htmlEscape(seconds(w?.afterLastPurchase?.startSeconds))+' ~ 마지막 거래 '+htmlEscape(seconds(w?.afterLastPurchase?.endSeconds))+'</small></div></div><p><small>해당 구간에 관측된 수거액을 시간으로 나눈 값입니다. 일부 관측이며 구매가 변화를 일으켰다는 근거는 아닙니다.</small></p><h2>보유·배치가 처음 관측된 시점</h2><table><thead><tr><th>가구</th><th>보유 관측</th><th>배치 관측</th></tr></thead><tbody>'+(observed||'<tr><td colspan="3">관측 자료 없음</td></tr>')+'</tbody></table><p><small>Stage 행동 시간 기준입니다. 원장 시간과 시작점이 다르므로 두 시간의 차이를 계산하지 않습니다.</small></p><h2>아직 판단할 수 없는 항목</h2><p>직원·레시피 성장, 다음 목표까지 걸리는 시간, 진행 정체의 원인과 전체 거래 정확성은 추가 관측이 필요합니다.</p></body></html>';
}
function legacyIssuesHtml(summary) {
  const titles={E001:'종료 기록 누락',E002:'제한 시간 초과',E003:'게임 시간과 실제 시간의 차이',E004:'예외 형태의 로그 관측',E005:'비정상 종료 코드',E006:'긴 프레임 간격 관측',E101:'손님·영업 진행 정체 의심',E201:'재화 변동 불일치 후보',E202:'가구 차감 이후 보유 미확인 후보',E205:'음수 재화 관측',E301:'직원 배치·상태 불일치',E401:'확인 후 UI 차단 지속',E501:'저장 실패·결과·지원 형식',E502:'선언된 복원 항목 불일치',E601:'성장 목표 정체 의심'};
  const categories={UNKNOWN:'원인 미확정',GAME_SUSPECT:'게임 오류 의심',PERFORMANCE_WARNING:'성능 관찰 경고',SIMULATOR_ERROR:'시뮬레이터 오류'};
  const rows=summary.issues.map(i=>{
    let details='기록된 근거를 확인해야 합니다.';
    if(i.code==='E003') details=`실제 ${Number(i.wallSeconds).toFixed(1)}초 동안 게임 시간 ${Number(i.gameSeconds).toFixed(1)}초, ${i.frames}프레임 관측`;
    else if(i.code==='E006')details=`기록된 최대 프레임 간격 ${Number(i.maxFrameMilliseconds).toFixed(0)}ms`;
    else if(i.code==='E004')details=`예외 형태와 스택 형태가 인접한 줄 ${i.line ?? '미수집'}; 실제 예외인지는 미확정`;
    else if(i.code==='E202')details='대상 '+i.targetId+'의 차감 이후, 5초 이상 떨어진 두 관측에서 보유하지 않은 상태였습니다. 구매 완료·지연·이후 변경과 원인은 미확정입니다.';
    else if(i.code==='E002')details='실행기에서 제한 시간 초과를 기록했습니다.';
    else if(i.code==='E001')details='정상 종료 기록이 없고 별도의 직접 종료 기록이 확인됐습니다.';
    if(i.episodeId) details=(titles[i.code]||i.code)+' · '+(i.scope||'')+' · 관측 지속 '+(i.durationSeconds===null?'미확정':Number(i.durationSeconds).toFixed(1)+'초')+' · '+(i.resolved?'해소/구간 종료 관측':'마지막 관측까지 미해소')+' · 원인 미확정';
    const action=i.lastSampledAction ? `${i.lastSampledAction.action} · ${i.lastSampledAction.targetId}`:'미수집';
    return '<tr><td><strong>'+htmlEscape(titles[i.code]||i.code)+'</strong><br><small>'+htmlEscape(i.code)+'</small></td><td>'+htmlEscape(categories[i.category]||i.category)+'</td><td>'+htmlEscape(details)+'</td><td>'+htmlEscape(action)+'</td></tr>';
  }).join('');
  const p=summary.performance || {};
  return '<!doctype html><html lang="ko"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>오류·성능 관측</title><style>body{font-family:system-ui,sans-serif;max-width:1100px;margin:40px auto;padding:0 24px;color:#17304b}p,td,th{line-height:1.6}table{border-collapse:collapse;width:100%}td,th{border-bottom:1px solid #cbd5e1;padding:12px;text-align:left}.note{background:#fff6df;padding:14px;border-radius:8px}small{color:#55677b}</style><body><h1>오류·성능 관측 결과</h1><p>실행 '+htmlEscape(summary.runId)+' · '+htmlEscape(koreanStatus(summary.execution.runnerStatus))+' · 게임 원본 '+htmlEscape(koreanStatus(summary.execution.sourceVerdict))+'</p><p class="note">경고는 추가 확인이 필요한 기록이며 게임 결함 확정이 아닙니다. 마지막 행동은 관측된 접수 상태로 완료를 뜻하지 않습니다. 표시한 기준은 탐색용이며 정상 판정 기준이 아닙니다.</p><table><thead><tr><th>관측 항목</th><th>분류</th><th>기록 내용</th><th>마지막 관측 행동</th></tr></thead><tbody>'+(rows||'<tr><td colspan="4">선택한 기록에서 구현된 규칙의 경고가 없습니다. 미검사 항목이 남아 있습니다.</td></tr>')+'</tbody></table><h2>성능 자료의 범위</h2>'+(p.sourceIncomplete===true?'<p class="note">진단 기록이 손상됐거나 분석 상한에 도달해 정상적으로 읽힌 앞부분만 표시합니다. 이후 구간은 미확인입니다.</p>':!p.available?'<p class="note">진단 기록이 없어 성능을 판단할 수 없습니다.</p>':'')+'<p>게임·실제 시간 비교 가능 구간 '+htmlEscape(p.ratioEligibleWindows??'미수집')+'개 · 상세 프레임 측정 구간 '+htmlEscape(p.longFrameMetricsAvailableWindows??'미수집')+'개</p><p>게임 시간 경고는 관측 양 끝의 시간배율이 1이고 실제 10초 이상·30프레임 이상 진행한 구간에서 비율이 0.5 미만일 때 표시합니다. 중간 시간배율·일시정지·포커스와 원인은 미확정입니다. 긴 프레임은 실제 프레임 간격 계측에서 1초 이상이 확인된 경우만 표시합니다.</p><p>기록 상한·유실이나 미수집이 있을 수 있습니다. 경고가 없어도 게임 전체가 정상이라는 뜻은 아닙니다.</p></body></html>';
}
const ruleStatusNames={NOT_REACHED:'상황 미도달',DATA_MISSING:'자료 부족',UNSUPPORTED_CASE:'미지원 상황',UNSUPPORTED:'미지원',EXCLUDED:'정상·의도 대기 제외',CHECKED_NO_FINDING:'관측 범위 검사 · 징후 없음',FINDING:'의심 징후/명시 실패 관측'};
function ruleChecksHtml(rows) {
  const show=x=>x===null||x===undefined?'미확정':String(x);
  const body=(rows||[]).map(r=>'<tr>'+[r.code+' · '+r.name+(r.recordKind?' ['+r.recordKind+']':''),'대표 범위 지원',ruleStatusNames[r.status]||r.status,r.opportunities,r.evaluations,r.incidents,r.affectedRuns,r.scope].map(v=>'<td>'+htmlEscape(show(v))+'</td>').join('')+'</tr>').join('');
  return '<section><h2>정해진 여섯 검사 유형</h2><p class="note">미지원·미도달·자료 부족은 오류0개나 통과가 아닙니다. 기회와 평가는 기록된 표본/실제 요청 단위이며 전체 프레임·모든 행동 기회·자연 발생률이 아닙니다. 지속된 같은 증상은 한 사건으로 묶고, 원인까지 같다고 판단하지 않습니다.</p><table><tr><th>유형</th><th>지원</th><th>관측 결과</th><th>기회</th><th>평가</th><th>발생 사건</th><th>영향 회차</th><th>범위</th></tr>'+body+'</table></section>';
}
function issuesHtml(summary) {
  const controlled=summary.recordKind==='CONTROLLED_QA';
  const diagnostic=controlled?'<p class="note">DIAGNOSTIC · 통제된 QA 입력: '+htmlEscape(summary.inputs?.runtimeDiagnostic||summary.inputs?.chipDiagnosticInput||'verification-slot')+'<br>설정 SHA256: '+htmlEscape(summary.inputs?.psychologyConfigSha256||summary.inputs?.chipDiagnosticSha256||'해당 없음')+'<br>자연 발생 게임 오류와 분리해 집계합니다.</p>':'';
    const chip=summary.gameChipDiagnostic;
  const featureRows=(chip?.unsupportedFeatures||[]).map(f=>'<tr><td>'+htmlEscape(f.declaredAction||'미수집')+'</td><td>UNSUPPORTED · 검사하지 않음</td><td>판정 없음</td><td>'+htmlEscape(f.affectedScope||'미수집')+'</td></tr>').join('');
  const chipHtml=chip?.inputName?'<section><h2>통제된 게임칩 교체 관측</h2><p>입력 '+htmlEscape(chip.inputName)+' · SHA256 '+htmlEscape(chip.inputSha256)+' · 요청/관측 결합 '+(chip.bindingMatched?'기록 일치':'미확정')+'</p><p>실제 출시 버전 두 개를 검증한 결과가 아닙니다. 새 행동의 미지원과 기존 검사 결과를 분리합니다.</p><table><tr><th>선언된 기능</th><th>지원</th><th>판정</th><th>영향 범위</th></tr>'+featureRows+'</table><details><summary>기록된 연결부 변화</summary><pre>'+htmlEscape(JSON.stringify(chip.events,null,2))+'</pre></details></section>':'';
  return legacyIssuesHtml(summary).replace('</h1>','</h1>'+diagnostic+chipHtml+ruleChecksHtml(summary.ruleChecks));
}
function issueCsvRows(summary) {
  // Keep declarations outside issues/rule incident counts. Empty numeric cells
  // mean unknown/not applicable, never zero findings or a successful check.
  const columns=['runId','code','category','evidence','rowType','support','status','opportunities','evaluations','incidents','affectedRuns','opportunityUnit','countScope',
    'statusMeaning','declaredAction','affectedScope','recordClass','evaluated','passed','judgementStatus','executionStatus','inputName','inputSha256','bindingMatched'];
  const chip=summary.gameChipDiagnostic;
  const rows=[
    ...summary.issues.map(i=>({runId:summary.runId,code:i.code,category:i.category,evidence:i.evidence,rowType:'ISSUE_EPISODE'})),
    ...(summary.ruleChecks||[]).map(r=>({runId:summary.runId,code:r.code,evidence:r.reason||r.scope,rowType:'RULE_SUPPORT',support:r.support,status:r.status,
      opportunities:r.opportunities,evaluations:r.evaluations,incidents:r.incidents,affectedRuns:r.affectedRuns,opportunityUnit:r.opportunityUnit,countScope:r.countScope,
      statusMeaning:ruleStatusNames[r.status]||r.status})),
    ...(chip?.unsupportedFeatures||[]).map(f=>({runId:summary.runId,evidence:f.progressForDeclaredFeature,rowType:'GAME_CHIP_FEATURE_SUPPORT',support:'UNSUPPORTED',status:'UNSUPPORTED',
      evaluations:0,countScope:'DECLARATION_ONLY_NOT_ISSUE_COUNT',statusMeaning:'미지원 · 검사하지 않음 · 판정 없음',declaredAction:f.declaredAction,
      affectedScope:f.affectedScope,recordClass:chip.recordClass,evaluated:false,passed:null,judgementStatus:'NOT_EVALUATED',
      executionStatus:f.progressForDeclaredFeature==='BLOCKED_UNSUPPORTED_ACTION_NOT_ATTEMPTED'?'NOT_ATTEMPTED_UNSUPPORTED':'NOT_EVALUATED',
      inputName:chip.inputName,inputSha256:chip.inputSha256,bindingMatched:chip.bindingMatched}))
  ];
  return [columns,...rows.map(row=>columns.map(column=>row[column]??null))];
}
function minuteTimelineHtml(t,reference) {
  const seconds=x=>x===null||x===undefined?'미수집':Number(x).toFixed(1)+'초';
  const value=x=>x===null||x===undefined?'미수집':Number(x).toLocaleString('ko-KR');
  const names={Collect:'코인 수거',Serve:'음식 제공',Order:'주문 받기',Clean:'테이블 정리',Wash:'설거지',Guide:'손님 안내',Call:'손님 호출',OpenGoalShop:'상점 열기',BuyGoal:'가구 구매',EquipGoal:'가구 배치',CloseGoalShop:'상점 닫기'};
  const rows=t.ledger.minutes.map(b=>'<tr><td>'+b.minute+'분</td><td>'+htmlEscape(seconds(b.startSeconds))+' ~ '+htmlEscape(seconds(b.observedThroughSeconds))+'</td><td>'+b.coinObservations+'건 · '+htmlEscape(value(b.observedCoinAmount))+' Gold</td><td>'+b.purchaseObservations+'건 · '+htmlEscape(value(b.observedPurchaseDelta))+' Gold</td></tr>').join('');
  const buys=(t.ledger.purchases||[]).map(p=>'<tr><td>'+htmlEscape(seconds(p.ledgerSeconds))+'</td><td>'+htmlEscape(p.category==='recipeSpend'?'레시피':'가구')+'</td><td>'+htmlEscape(reference.names[p.targetId]||'이름 미확인')+'<br><small>'+htmlEscape(p.targetId||'대상 미수집')+'</small></td><td>'+htmlEscape(value(p.observedDelta))+' Gold</td><td>'+htmlEscape(value(p.after))+' Gold</td></tr>').join('');
  const a=t.stage.lastAcceptedAction;
  return '<!doctype html><html lang="ko"><meta charset="utf-8"><title>시간별 경제와 마지막 행동</title><style>body{font-family:system-ui,sans-serif;max-width:1050px;margin:40px auto;padding:0 24px;color:#17304b;line-height:1.65}table{border-collapse:collapse;width:100%}td,th{padding:12px;border-bottom:1px solid #cbd5e1;text-align:left}.note{background:#fff6df;padding:15px;border-radius:8px}small{color:#55677b}</style><h1>시간별 경제와 마지막 행동</h1><p>실행 '+htmlEscape(t.runId||'미수집')+' · 원본 판정 '+htmlEscape(koreanStatus(t.sourceVerdict))+'</p><p class="note">기록된 부분만 보여줍니다. 0건은 해당 기록에서 수거가 관측되지 않았다는 뜻입니다. 실제 수거의 부재, 성장 정체, 재미 또는 이탈은 판단할 수 없습니다.</p><h2>분별 코인과 구매 기록</h2><p>원장 기록 시작부터의 실제 경과 시간입니다. 마지막 원장 거래 시각 '+htmlEscape(seconds(t.ledger.lastTransactionSeconds))+'까지만 표시합니다. 게임 행동 시간과 기준점이 다릅니다.</p><table><tr><th>구간</th><th>표시 범위</th><th>수거 관측</th><th>구매 차감 관측</th></tr>'+(rows||'<tr><td colspan="4">원장 시간 자료 미수집</td></tr>')+'</table><p><small>마지막 구간은 일부만 기록됐을 수 있습니다. 시간 미수집 거래 '+htmlEscape(value(t.ledger.incompleteClockRows))+'건 · 1,440분 기록 제한 '+(t.ledger.binLimitReached?'도달':'미도달 또는 원장 미수집')+'. 전체 수입·지출 기록을 보장하지 않습니다.</small></p><h2>기록된 구매 차감</h2><table><tr><th>원장 경과</th><th>구분</th><th>대상</th><th>잔액 변동</th><th>변동 뒤 잔액</th></tr>'+(buys||'<tr><td colspan="5">구매 차감 기록 없음 또는 미수집</td></tr>')+'</table><p><small>이름은 현재 QA 사본의 가구표를 참고하며 실행 당시와의 일치는 미확인입니다. 차감은 구매·보유 완료 자체를 증명하지 않습니다.</small></p><h2>마지막 행동 관측</h2><p>마지막 접수: '+htmlEscape(a?(names[a.action]||a.action)+' · '+seconds(a.stageSeconds):'미수집')+'<br>마지막 Stage 상태 표본: '+htmlEscape(seconds(t.stage.lastSampleStageSeconds))+'<br>두 관측 간격: '+htmlEscape(seconds(t.stage.lastAcceptedToLastSampleSeconds))+'</p><p><small>이 간격은 같은 Stage 행동 시간의 두 기록 차이입니다. 그 사이 실제 행동 부재, 멈춤 또는 행동 완료를 증명하지 않습니다. 행동 기록 출처 '+htmlEscape(t.stage.actionSource||'미수집')+' · 순서/시각 불확실 '+(t.stage.untimedOrNonmonotonic===true?'있음':t.stage.untimedOrNonmonotonic===false?'감지되지 않음':'미확인')+'.</small></p></html>';
}
// Psychology is an optional planning hypothesis and may never block the source analysis.
function psychologyFiles(summary,growthEconomy,implementation) {
  try {
    const mod=implementation||require('./qa-psychology');
    let input=require('./qa-psychology-default.json');
    if(summary.inputs?.runtimeDiagnostic==='model-end'){
      const diagnosticConfig=workspacePath(path.join(WORKSPACE,'Assets','QAResources','Resources','qa-psychology-diagnostic-end.json'));
      if(summary.recordKind!=='CONTROLLED_QA'||digest(diagnosticConfig)!=='010d818bd21b7388d0ca9ac25f3073e5d2bbc4933f016d619b6fa0af342f6721'||summary.inputs.psychologyConfigSha256!==digest(diagnosticConfig))throw Error('Diagnostic model configuration mismatch.');
      input=readJSON(diagnosticConfig,true);
    }
    const config=mod.normalizeConfig(input);
    const result=mod.analyze(summary,growthEconomy,config,{mode:summary.inputs?.psychologyScenario||'base',riskMode:summary.inputs?.psychologyRiskMode||'continue'});
    result.sources={sourceRelationship:'같은 단일 분석에서 생성한 요약 및 원장 관측. 원장 전체 수집 여부는 미확인.'};
    return require('./qa-psychology-report').render(result,config);
  } catch {
    const result={schemaVersion:1,tool:'qa-psychology-hypothesis-v1',runId:summary.runId,
      sourceVerdict:summary.execution?.sourceVerdict??null,behaviorApplied:false,
      estimate:{status:'INCONCLUSIVE_ANALYSIS_ERROR'},reason:'MODEL_OR_INPUT_UNAVAILABLE'};
    return {'psychology.json':json(result),'psychology.csv':csv([['status'],[result.estimate.status]]),
      'psychology.html':'<!doctype html><html lang="ko"><meta charset="utf-8"><title>가상 심리 가설 분석</title><h1>가상 심리 가설 분석 미확정</h1><p>심리 모델 또는 입력을 읽지 못했습니다. 기존 게임 실행 판정은 변경하지 않았습니다. 실제 사람의 감정·이탈률·매출을 판단할 수 없습니다.</p>',
      'psychology-config.json':json({status:'UNAVAILABLE_OR_INVALID'})};
  }
}
function analysisFiles(dir,sourceAnalysisPath=null) {
    const {summary,plan,growthEconomy,report,stream,personaEvidence}=analyze(dir);
    if(sourceAnalysisPath){
      const source=readJSON(sourceAnalysisPath,true);
      if(source.tool!=='qa-offline-analysis-v1'||source.runId!==summary.runId||source.hashes?.request!==summary.hashes.request)
        fail('Original analysis does not match the selected raw run request.');
      Object.assign(summary.analysisProvenance,{originalAnalysisRelativePath:path.relative(WORKSPACE,workspacePath(sourceAnalysisPath)).replace(/\\/g,'/'),
        originalAnalysisSha256:digest(sourceAnalysisPath),originalAnalyzerSha256:source.analysisProvenance?.analyzerSha256??null,
        sourceAnalysis:'EXPLICIT_SELECTED_ANALYSIS_REANALYZED_FROM_ORIGINAL_RUN',originalAnalysisId:path.basename(path.dirname(sourceAnalysisPath)),
        scope:'Original run and selected original analysis are never overwritten. The new analysis records the selected original analysis path and hash; source identity remains bound to the original run records.'});
    }
    const rows=issueCsvRows(summary);
    const reference={names:summary.inputEvidence.names,hash:summary.inputEvidence.catalogSha256};
    const collection=summarizeCollection(growthEconomy,{runId:summary.runId,gameBuildHash:summary.inputs?.gameBuildHash,
      sourceVerdict:summary.execution?.sourceVerdict,currentQaNames:reference.names});
    const collectionRows=[['targetId','runRecordedName','firstObservedOwnedStageSeconds','firstObservedEquippedStageSeconds'],
      ...(collection.observed.items||[]).map(x=>[x.targetId,x.currentQaReferenceName,x.firstObservedOwnedStageSeconds,x.firstObservedEquippedStageSeconds])];
    const minuteTimeline=summarizeMinuteTimeline(summary,plan,growthEconomy);
    const minuteRows=[['ledgerMinute','ledgerStartSeconds','ledgerObservedThroughSeconds','recordedCoinCount','recordedCoinAmount','recordedPurchaseCount','recordedPurchaseDelta'],
      ...minuteTimeline.ledger.minutes.map(b=>[b.minute,b.startSeconds,b.observedThroughSeconds,b.coinObservations,b.observedCoinAmount,b.purchaseObservations,b.observedPurchaseDelta])];
    const purchaseRows=[['ledgerSeconds','category','targetId','runRecordedName','observedDelta','after'],
      ...(minuteTimeline.ledger.purchases||[]).map(p=>[p.ledgerSeconds,p.category,p.targetId,reference.names[p.targetId]||null,p.observedDelta,p.after])];
    growthEconomy.runNameReference={tableHash:reference.hash,source:summary.inputEvidence.source,status:summary.inputEvidence.status,scope:'Names only from this run Player-loaded input; missing historical names remain unknown.'};
    const ledgerRows=[['sequence','category','source','targetId','runRecordedName','ledgerWallSeconds','before','after','requested','observed'],
      ...(growthEconomy.timeline || []).map(e=>[e.sequence,e.kind,e.source,e.targetId,reference.names[e.targetId]||null,e.ledgerWallSeconds,e.before,e.after,e.requested,e.observed])];
    const persona=summarizePersona(summary,plan);
    const psychology=psychologyFiles(summary,growthEconomy);
    const personaRows=[['행동','접수 관측 횟수','처음 관측된 Stage 시간(초)'],...persona.actions.map(x=>[x.label,x.acceptedCount,x.firstObservedStageSeconds])];
    const personaHtml='<!doctype html><html lang="ko"><meta charset="utf-8"><title>플레이 행동 관측</title><style>body{font-family:system-ui;max-width:1000px;margin:40px auto;padding:0 24px;color:#17304b}td,th{border-bottom:1px solid #ccc;padding:12px;text-align:left}.note{background:#fff6df;padding:15px}</style><h1>플레이 행동 관측</h1><p>실행 '+htmlEscape(persona.runId)+' · 성향 '+htmlEscape(persona.inputs.policyId||'미수집')+'</p><p class="note">기록된 행동 접수만 표시합니다. 접수는 행동 완료가 아니며 미기록 행동이 없었다는 뜻도 아닙니다. 게임 시간은 재화 원장의 시간과 서로 다릅니다.</p><table><tr><th>행동</th><th>접수 관측 횟수</th><th>최초 관측 Stage 시간(초)</th></tr>'+personaRows.slice(1).map(r=>'<tr>'+r.map(v=>'<td>'+htmlEscape(v??'미수집')+'</td>').join('')+'</tr>').join('')+'</table><p>기록 출처: '+htmlEscape(persona.evidence.source)+' · 기록 상태: '+htmlEscape(persona.evidence.planStatus)+' · 원본 판정: '+htmlEscape(persona.sourceVerdict||'미수집')+'</p>';
    const counter=persona.counterfactual;
    const csum=counter?.summary;
    const cfail=counter?.streamIncomplete || counter?.captureLimitReached || (counter?.invalidRecords??0)>0 ||
      (counter?.endOmittedRegularRecords??0)>0 || counter?.endHadFailure===true ||
      (csum?.eventWriteFailuresBeforeSummary??0)>0 || csum?.streamFailureBeforeSummary===true || csum?.comparisonDetailLimitReached===true ||
      (csum?.observationErrors??0)>0;
    const cstatus=!counter?.available ? '미수집' : cfail ? '일부 누락·손상' :
      !csum || csum.callbackRegistered!==true || counter.endRecords!==1 || counter.endOmittedRegularRecords===null || counter.endHadFailure===null ||
      csum.multipleCandidates!==counter.recordsSeen || csum.eventWriteAttemptsBeforeSummary!==counter.recordsSeen || counter.legacyRecords>0
        ? '기록 범위 미확인' : '기록된 비교 구간에 누락 표시 없음';
    const counterRows=[['관측 시간(초)','구분','성향','즉시 선택','동일 상태 3초 후 가상 선택','결과']];
    for(const rec of counter?.records || []) {
      counterRows.push([rec.stageSeconds,'실제 정책 선택',rec.actualPolicy,describeChoice(rec.actualSelectedKey,rec.namesById),'해당 없음','선택 기록 · 접수/완료 별도']);
      for(const v of rec.virtualChoices) counterRows.push([rec.stageSeconds,'가상 정책',v.label,describeChoice(v.immediateKey,rec.namesById),describeChoice(v.frozenAfter3SecondsKey,rec.namesById),({IMMEDIATE:'즉시 선택',FROZEN_AFTER_3_SECONDS:'동일 상태 3초 후 가상 선택',NO_VIRTUAL_CHOICE:'가상 선택 없음'})[v.result]]);
    }
    const counterBody=counterRows.slice(1).map(r=>'<tr>'+r.map(v=>'<td>'+htmlEscape(v??'미수집')+'</td>').join('')+'</tr>').join('');
    const counterNote='<section><h2>같은 상태에서 살펴본 가상 성향 선택</h2><p class="note">실제 선택과 모델의 가상 선택을 분리해 표시합니다. 가상 정책은 실행되지 않았으며, 이전 행동 이력과 대기 시간은 알 수 없습니다. 3초 후 값은 게임 상태와 후보가 그대로라는 가정이며 사람의 심리나 행동 완료를 뜻하지 않습니다. 표본은 최대 64개입니다.</p><p>가상 선택 기록 '+(counter?.available?(counter.records.length+'개'):'미수집')+' · 구형 '+(counter?.legacyRecords??'미수집')+' · 형식 불일치 '+(counter?.invalidRecords??'미수집')+' · 한도 도달 '+(!counter?.available?'미수집':counter.captureLimitReached?'예':'아니요')+' · 기록 범위 '+cstatus+' · 종료 시 일반 기록 누락 '+(counter?.endOmittedRegularRecords??'미수집')+' · 비교 기록 쓰기 실패 '+(csum?.eventWriteFailuresBeforeSummary??'미수집')+'</p><table><tr>'+counterRows[0].map(x=>'<th>'+htmlEscape(x)+'</th>').join('')+'</tr>'+counterBody+'</table></section>';
    const flag=x=>x===true?'예':x===false?'아니요':'미수집';
    const goalNote=persona.goalObservation?'<h2>목표 가구 상태 관측</h2><p>대상 '+htmlEscape(persona.goalObservation.targetId)+' · Stage 시간 '+htmlEscape(persona.goalObservation.stageSeconds.toFixed(1))+'초 · 보유 '+flag(persona.goalObservation.owned)+' · 배치 '+flag(persona.goalObservation.equipped)+'</p><p>행동 접수 때의 마지막 관측이며, 실행 종료 시점의 상태나 목표 미달성 판정이 아닙니다.</p>':'<p>목표 가구 상태는 대상과 시각이 연결된 관측이 없어 미확인입니다.</p>';
    const streamSummary=summary.stream, lastRecord=streamSummary.lastValidRecord, lastAction=streamSummary.lastObservedAction;
    const terminationNote=summary.execution.directExitRecorded ? '직접 소유 프로세스 종료 기록 확인' : '직접 소유 프로세스 종료를 확인할 증거가 없거나 불일치';
    const continuityHtml='<!doctype html><html lang="ko"><meta charset="utf-8"><title>마지막 관측 기록</title><style>body{font-family:system-ui;max-width:900px;margin:40px auto;padding:0 24px;color:#17304b}p,td,th{line-height:1.6}td,th{padding:12px;border-bottom:1px solid #ddd;text-align:left}.note{background:#fff6df;padding:15px}</style><h1>마지막 관측 기록</h1><p>실행 '+htmlEscape(summary.runId)+'</p><p class="note">기록이 남은 부분만 표시합니다. 마지막 행동 접수는 완료가 아니며, 이후 행동이나 종료 원인을 추정하지 않습니다.</p><table><tr><th>실행기 결과</th><td>'+htmlEscape(koreanStatus(summary.execution.runnerStatus))+'</td></tr><tr><th>프로세스 종료</th><td>'+htmlEscape(terminationNote)+'</td></tr><tr><th>끝 기록</th><td>'+htmlEscape(!streamSummary.available?'스트림 미수집':streamSummary.incomplete?'일부 손상·누락 · 정상 구간까지만 표시':'읽은 구간에 형식 손상 없음')+'</td></tr><tr><th>마지막 정상 행</th><td>'+htmlEscape(lastRecord?(lastRecord.sequence+' · '+(lastRecord.type||'종류 미확인')+' · '+(lastRecord.utc||'시각 미수집')):'미수집')+'</td></tr><tr><th>마지막 행동 관측</th><td>'+htmlEscape(lastAction?((lastAction.kind==='ACCEPTED'?'접수':'실패 관측')+' · '+(lastAction.action||'행동 미확인')+' · '+(lastAction.targetId||'대상 미확인')+' · 게임 시간 '+(lastAction.playSeconds??'미수집')+'초'):'미수집')+'</td></tr><tr><th>종료 원인</th><td>미확정 · 실행기 상태만으로 게임 원인을 판정하지 않습니다.</td></tr></table><p>행동 상세 원문은 노출하지 않습니다. 별도의 플레이어 로그 및 직접 프로세스 종료 증거를 함께 확인하세요.</p>';
    const captures={};let captureBytes=0;
    for(const shot of summary.uiObservation.screenshots||[]){
      if(!shot||typeof shot.path!=='string'||!/^[A-Za-z0-9_./-]{1,180}\.png$/.test(shot.path)||shot.path.split(/[\\/]/).includes('..'))continue;
      const file=workspacePath(path.resolve(dir,shot.path));
      if(!inside(dir,file)||!fs.existsSync(file)){shot.failureReason=shot.failureReason||'대표 화면 파일 미확보';continue;}
      if(/^[a-f0-9]{64}$/i.test(shot.sha256||'')&&digest(file)!==shot.sha256.toLowerCase()){shot.failureReason='대표 화면의 기록된 SHA와 원본 파일이 일치하지 않습니다.';continue;}
      const size=fs.statSync(file).size;
      if(size>8*1024*1024||captureBytes+size>24*1024*1024||Object.keys(captures).length>=8){shot.failureReason='분석 복사 한도 초과';continue;}
      const name='ui-evidence/'+path.basename(file);
      if(captures[name]){shot.failureReason='동일 이름 캡처 중복';continue;}
      const bytes=fs.readFileSync(file);if(!bytes.subarray(0,8).equals(Buffer.from([137,80,78,71,13,10,26,10]))){shot.failureReason='PNG 형식 미확인';continue;}
      const imageSha256=crypto.createHash('sha256').update(bytes).digest('hex');
      if(/^[a-f0-9]{64}$/i.test(shot.sha256||'')&&imageSha256!==shot.sha256.toLowerCase()){shot.failureReason='대표 화면을 읽는 동안 기록된 SHA와 일치하지 않았습니다.';continue;}
      captureBytes+=size;captures[name]=bytes;shot.reportPath=name;shot.sha256=imageSha256;
    }
    return {summary,plan,files:{'summary.json':json(summary),'overview.json':json(summary.executionOverview),'overview.html':overviewHtml(summary.executionOverview,reference.names,{report,stream,growthEconomy,personaEvidence}),
      'execution-summary.csv':csv(executionCsvRows(summary.executionOverview)),
      'persona-evaluation.json':json(summary.personaEvaluation),'persona-evaluation.csv':csv(personaEvaluator.csvRows(summary.personaEvaluation)),
      'feature-coverage.json':json(summary.featureCoverage),'feature-coverage.csv':csv(runContext.coverageRows(summary.featureCoverage,summary.runId)),
      'run-inputs.json':json(summary.inputEvidence),'run-inputs.csv':csv(runContext.inputRows(summary.inputEvidence,summary.runId)),
      'ui-observations.json':json(summary.uiObservation),'ui-observations.csv':csv(runContext.uiRows(summary.uiObservation)),...captures,
      'replay-plan.json':json(plan),'issues.csv':csv(rows),'issues.html':issuesHtml(summary),'continuity.html':continuityHtml,
      'persona-observed.json':json(persona),'persona-observed.csv':csv(personaRows),'persona-observed.html':personaHtml+goalNote+counterNote,
      'persona-counterfactual.csv':csv(counterRows),
      'growth-economy.json':json(growthEconomy),'growth-economy.csv':csv(ledgerRows),'growth-economy.html':economyHtml(summary,growthEconomy,reference),
      'collection-observed.json':json(collection),'collection-observed.csv':csv(collectionRows),'collection-observed.html':collectionHtml(collection),
      'minute-timeline.json':json(minuteTimeline),'minute-timeline.csv':csv(minuteRows),'minute-purchases.csv':csv(purchaseRows),
      'minute-timeline.html':minuteTimelineHtml(minuteTimeline,reference),...psychology}};
}
function run() {
  const [mode, ...args] = process.argv.slice(2);
  if ((mode === 'analyze' && args.length === 2)||(mode==='reanalyze'&&args.length===3)) {
    const dir=path.resolve(args[0]), out=path.resolve(args[args.length-1]);
    if (inside(dir,out) || inside(out,dir)) fail('Output and input directories must be separate.');
    const sourceAnalysis=mode==='reanalyze'?workspacePath(args[1]):null;
    if(sourceAnalysis&&inside(out,sourceAnalysis))fail('Output must not contain the selected original analysis.');
    const {summary,plan,files}=analysisFiles(dir,sourceAnalysis);
    output(out,files);
    console.log(json({status:'OK',runId:summary.runId,issues:summary.issues.length,recordedAcceptedActions:plan.actions.length,output:out}));
  } else if (mode === 'batch' && args.length === 3) {
    const file=workspacePath(args[0]), runs=workspacePath(args[1]), out=workspacePath(args[2]);
    validateBatchOutputLocation(out,file,runs);
    if (!fs.existsSync(runs) || !fs.statSync(runs).isDirectory()) fail('Run directory is missing.');
    const batch=readJSON(file,true), batchMatch=/^sequential-([a-f0-9]{32})$/.exec(path.basename(path.dirname(file))), batchId=batchMatch?batchMatch[1]:null;
    const result=summarizeBatch(batch,id=>{
      const dir=workspacePath(path.join(runs,id)), requestFile=path.join(dir,'request.json'), resultFile=path.join(dir,'run-result.json'), jobFile=path.join(dir,'job-drain-observation.json'), memoryFile=workspacePath(path.join(dir,'owned-process-memory-v1.jsonl'));
      const request=readJSON(requestFile), runResult=readJSON(resultFile), job=readJSON(jobFile);
      const direct=!!(request && request.runId===id && directExitRecorded(request,runResult));
      let memory=null;
      if (fs.existsSync(memoryFile)) {
        if (!fs.statSync(memoryFile).isFile() || fs.statSync(memoryFile).size>MAX_JSON) memory={status:'INVALID_OR_OVERSIZED',samples:0};
        else { try { memory=summarizeMemory(new TextDecoder('utf-8',{fatal:true}).decode(fs.readFileSync(memoryFile)),batchId,id,runResult,direct); }
          catch { memory={status:'INVALID_ENCODING_OR_RECORD',samples:0}; } }
      }
      return {result:runResult,job,directExitRecorded:direct,memory,
        hashes:{request:digest(requestFile),result:digest(resultFile),job:digest(jobFile),memory:memory?.status==='INVALID_OR_OVERSIZED'?null:digest(memoryFile)}};
    });
    result.batchHash=digest(file);
    for(const row of result.rows) {
      const inputDirectory=workspacePath(path.join(runs,row.runId));
      if(inside(inputDirectory,out)||inside(out,inputDirectory))fail('Output overlaps a batch member run directory.');
    }
    const lines=[['runId','runnerStatus','classification','sourceVerdict','exitCode','directExitRecorded','jobEmpty','remainingOwnedJobMembers','memoryStatus','memorySamples','sampledWorkingSetPeakBytes','sampledPrivatePeakBytes'],...result.rows.map(x=>[x.runId,x.runnerStatus,x.classification,x.sourceVerdict,x.exitCode,x.directExitRecorded,x.jobEmpty,x.remainingOwnedJobMembers,x.memory.status,x.memory.samples,x.memory.observedWorkingSetPeakBytes??null,x.memory.observedPrivatePeakBytes??null])];
    const classes={RUNNER_COMPLETE_WITH_EXIT_AND_JOB_ZERO:'실행기 완료 · 종료·Job 0 확인',TIMEOUT_RECORDED:'시간 초과 기록',NONZERO_EXIT_RECORDED:'비0 종료 기록',NOT_STARTED_RECORDED:'미시작 기록',STOP_RECORDED:'중단 기록',UNCONFIRMED:'미확정'};
    const boolText=x=>x===true?'확인':x===false?'미확인 또는 아니요':'미수집';
    const memoryText=x=>x?.status==='SAMPLED_PARTIAL' ? (x.samples+'개 표본 · 작업 집합 최대 '+(x.observedWorkingSetPeakBytes/1048576).toFixed(1)+' MiB · 전용 최대 '+(x.observedPrivatePeakBytes/1048576).toFixed(1)+' MiB') : '미수집/미확인';
    const table=result.rows.map(x=>'<tr>'+[x.runId,koreanStatus(x.runnerStatus),classes[x.classification]||'미확인',koreanStatus(x.sourceVerdict),x.exitCode??'미수집',boolText(x.directExitRecorded),boolText(x.jobEmpty),x.remainingOwnedJobMembers??'미수집',memoryText(x.memory)].map(v=>'<td>'+htmlEscape(v)+'</td>').join('')+'</tr>').join('');
    const headers=['회차','실행기 기록','확인 범위','원본 판정','종료 코드','직접 종료 증거','소유 Job 비움','소유 Job 잔여','Player 메모리 표본'];
    const doc='<!doctype html><html lang="ko"><meta charset="utf-8"><title>순차 실행 관측</title><style>body{font-family:system-ui;margin:35px;color:#17304b}td,th{border-bottom:1px solid #ddd;padding:9px;text-align:left}.note{background:#fff6df;padding:15px}</style><h1>순차 실행 관측</h1><p>요청 '+result.requestedRuns+'회 · 기록된 회차 '+result.recordedRuns+'회 · 미기록 '+result.unrecordedRuns+'회</p><p class="note">실행기 완료는 게임 PASS가 아닙니다. 미기록 회차가 시작되지 않았다고 단정하지 않습니다. 메모리는 직접 소유 Player의 기록된 표본만 나타내며 최고점·누수·호스트 전체 사용량을 입증하지 않습니다. Job 범위의 0은 PC 전체 프로세스의 부재를 뜻하지 않습니다.</p><table><tr>'+headers.map(x=>'<th>'+htmlEscape(x)+'</th>').join('')+'</tr>'+table+'</table>';
    const reports=[], childFiles={};
    for(const row of result.rows){
      const runDir=workspacePath(path.join(runs,row.runId));
      if(!fs.existsSync(path.join(runDir,'request.json'))){reports.push({runId:row.runId,overview:null,reportPath:null,error:'실행 요청 미수집'});continue;}
      try{
        const analyzed=analysisFiles(runDir), relative='runs/'+row.runId;
        for(const [name,content]of Object.entries(analyzed.files))childFiles[relative+'/'+name]=content;
        reports.push({runId:row.runId,overview:analyzed.summary.executionOverview,reportPath:relative+'/overview.html',error:null});
      }catch(e){reports.push({runId:row.runId,overview:null,reportPath:null,error:'회차 보고서 생성 실패: '+String(e.message).slice(0,200)});}
    }
    result.executionReports=reports.map(x=>({runId:x.runId,reportPath:x.reportPath,error:x.error,overview:x.overview}));
    result.testPurchaseAggregate=aggregateBatchTestPurchases(result,reports);
    result.rows.forEach((row,i)=>{row.testPurchase=result.testPurchaseAggregate.perRun[i]??null;});
    lines[0].push('requestId','terminationConditions','terminationOutcome','matchedConditions','growthGameSeconds','growthBusinessIncome','completedCustomers','finalGold','reportPath','reportError','skipIntroRequested','skipIntroApplied','introObservationStatus','growthIntervalGameSeconds','growthRealtimeSeconds','growthClockBasis','growthPreparationSeconds','goalToCleanupSeconds','cleanupSeconds','finishToReportSeconds');
    reports.forEach((entry,i)=>{const v=entry.overview;lines[i+1].push(v?.requestId??null,v?.configuration.conditionsRequested?JSON.stringify(v.configuration.conditionsRequested):null,
      v?.outcome.code??null,v?.outcome.matchedConditions?.join('|')??null,v?.timing.growthGameSeconds??null,v?.economy.growthBusinessIncome??null,
      v?.finalSnapshot?.completedCustomers??null,v?.economy.finalBalance??null,entry.reportPath,entry.error,
      v?.configuration.rows.find(r=>r.key==='skipIntro')?.requested??null,v?.configuration.rows.find(r=>r.key==='skipIntro')?.applied??null,v?.introObservation?.status??null,
      v?.timing.growthIntervalGameSeconds??null,v?.timing.growthRealtimeSeconds??null,v?.timing.growthClockBasis??null,v?.timing.growthPreparationSeconds??null,v?.timing.goalToCleanupSeconds??null,v?.timing.cleanupSeconds??null,v?.timing.finishToReportSeconds??null);});
    lines[0].push('testPurchaseRequestedEnabled','testPurchaseBudgetKrw','testPurchaseBudgetUnit','testPurchaseObservedEnabled','testPurchaseObservedSpentKrw','testPurchaseObservationStatus');
    result.testPurchaseAggregate.perRun.forEach((row,i)=>lines[i+1].push(row.requestedEnabled,row.budgetKrw,row.budgetUnit,row.observedEnabled,row.observedSpentKrw,row.observationStatus));
    output(out,{'batch-observation.json':json(result),'batch-observation.csv':csv(lines),'batch-observation.html':doc,
      'overview.html':batchOverviewHtml(result,reports),'overview.json':json({schemaVersion:1,tool:'qa-batch-execution-overview-v1',batchHash:result.batchHash,requestedRuns:result.requestedRuns,recordedRuns:result.recordedRuns,testPurchaseAggregate:result.testPurchaseAggregate,executionReports:result.executionReports}),...childFiles});
    console.log(json({status:'OK',recordedRuns:result.recordedRuns,output:out}));
  } else if (mode === 'compare-persona' && args.length === 3) {
    const a=path.resolve(args[0]),b=path.resolve(args[1]),out=path.resolve(args[2]);
    if ([a,b].some(f=>inside(out,f))) fail('Output must not contain inputs.');
    const result=comparePersonas(readJSON(a,true),readJSON(b,true));
    const rows=[['행동','첫 실행 접수 관측','두 번째 실행 접수 관측'],...result.actions.map(x=>[x.label,x.first,x.second])];
    const conditionLabels={gameBuildHash:'실행 파일 해시',contentHash:'콘텐츠 매니페스트 해시',policyVersion:'성향 버전',seed:'시드',profile:'시작 프로필',targetId:'목표 가구 ID',requestedSeconds:'설정 시간(초)',tutorialMode:'튜토리얼 방식',plannedStopAfterSeconds:'예정된 중단 시간(초)',preparationLimitSeconds:'준비 제한 시간(초)',watchdogSeconds:'감시 제한 시간(초)',unityRandomSeedApplied:'Unity 난수 시드 적용 기록',observedOpeningGold:'관측 시작 코인'};
    const statusLabels={SAME:'기록값 동일',DIFFERENT:'기록값 다름',UNKNOWN:'미확인'};
    const effectLabels={ORDER_ACCEPTED:'동일 주문 수락 상태 관측',SERVING_STARTED:'동일 주문 서빙 시작 관측',TABLE_EMPTY_AFTER_CLEAN:'청소 직후 테이블 Empty 상태 관측'};
    const effectCount=(side,code)=>Array.isArray(side?.observedEffects) ? side.observedEffects.filter(x=>x?.effect===code).length+'건 기록' : '미수집';
    const effectTable='<h2>별도로 기록된 상태 변화</h2><p>해당 표시는 기록된 동기 상태만 뜻하며 식사·전체 청소·수입 지급 완료는 미검증입니다. 기록이 없을 때 실제 상태가 없었다는 뜻은 아닙니다.</p><table><tr><th>관측</th><th>첫 실행</th><th>두 번째 실행</th></tr>'+Object.keys(effectLabels).map(k=>'<tr><td>'+htmlEscape(effectLabels[k])+'</td><td>'+htmlEscape(effectCount(result.evidence.first,k))+'</td><td>'+htmlEscape(effectCount(result.evidence.second,k))+'</td></tr>').join('')+'</table>';
    const document='<!doctype html><html lang="ko"><meta charset="utf-8"><title>플레이 행동 비교</title><style>body{font-family:system-ui;max-width:1000px;margin:40px auto;padding:0 24px;color:#17304b}td,th{border-bottom:1px solid #ccc;padding:12px;text-align:left}.note{background:#fff6df;padding:15px}</style><h1>플레이 행동 비교</h1><p>'+htmlEscape(result.firstRunId)+' → '+htmlEscape(result.secondRunId)+'</p><p>성향: '+htmlEscape(result.policy.first||'미수집')+' → '+htmlEscape(result.policy.second||'미수집')+'</p><p class="note">기록된 행동 접수 횟수를 나란히 표시합니다. 0은 읽어낸 접수가 없다는 뜻이며, 실제 시도가 없었다는 뜻은 아닙니다. 완료 여부, 기록 누락, 실제 플레이 조건 차이는 별도로 확인해야 합니다. 행동 차이의 원인을 성향이나 게임 버전으로 단정할 수 없습니다.</p><h2>실행 조건</h2><ul>'+result.conditions.map(c=>'<li>'+htmlEscape(conditionLabels[c.key]||c.key)+': '+htmlEscape(c.first??'미수집')+' → '+htmlEscape(c.second??'미수집')+' · '+htmlEscape(statusLabels[c.status]||'미확인')+'</li>').join('')+'</ul><p>마지막 Stage 시간 관측: '+htmlEscape(result.evidence.first?.lastObservedStageSeconds??'미수집')+'초 / '+htmlEscape(result.evidence.second?.lastObservedStageSeconds??'미수집')+'초 · 행동 완료: 미검증</p><table><tr><th>행동</th><th>첫 실행</th><th>두 번째 실행</th></tr>'+rows.slice(1).map(r=>'<tr>'+r.map(v=>'<td>'+htmlEscape(v??'미수집')+'</td>').join('')+'</tr>').join('')+'</table>';
    const comparedRows=[['rowType','key','first','second','status'],...result.conditions.map(x=>['CONDITION',x.key,typeof x.first==='object'&&x.first!==null?JSON.stringify(x.first):x.first,typeof x.second==='object'&&x.second!==null?JSON.stringify(x.second):x.second,x.status]),...result.actions.map(x=>['ACCEPTED_ACTION',x.label,x.first,x.second,'RECORDED_COUNTS_ONLY'])];
    output(out,{'persona-comparison.json':json(result),'persona-comparison.csv':csv(comparedRows),'persona-comparison.html':document+effectTable});
    console.log(json({status:'OK',comparison:result.interpretation,output:out}));
  } else if (mode === 'compare-growth' && args.length === 3) {
    const a=path.resolve(args[0]),b=path.resolve(args[1]),out=path.resolve(args[2]);
    if ([a,b].some(f=>inside(out,f))) fail('Output must not contain inputs.');
    const result=compareEconomyRuns(readJSON(a,true),readJSON(b,true));
    const labels={tutorialReward:'튜토리얼 보상 관측',coinCollection:'코인 수거 관측',furnitureSpend:'가구 구매 차감 관측',recipeSpend:'레시피 구매 차감 관측',unclassified:'출처 미분류 변동',closing:'원장 마감 잔액'};
    const rows=[['항목','첫 실행','두 번째 실행','두 번째 - 첫 실행'],...result.fields.map(x=>[labels[x.key]||x.key,x.first,x.second,x.difference])];
    const table=rows.slice(1).map(row=>'<tr>'+row.map(v=>'<td>'+htmlEscape(v===null?'미수집/비교불가':v)+'</td>').join('')+'</tr>').join('');
    const conditionNames={policyId:'플레이 성향',policyVersion:'성향 설정 버전',seed:'난수 시드',profile:'초기 프로필 종류',targetId:'목표 가구',requestedSeconds:'설정 플레이 시간'};
    const value=x=>x==null?'미수집':typeof x==='object'?JSON.stringify(x):String(x);
    const conditions=result.conditions.map(x=>'<li>'+htmlEscape(conditionNames[x.key]||x.key)+': '+htmlEscape(value(x.first))+' → '+htmlEscape(value(x.second))+' · '+htmlEscape(koreanStatus(x.status))+'</li>').join('');
    const document='<!doctype html><html lang="ko"><meta charset="utf-8"><title>경제·성장 실행 비교</title><style>body{font-family:system-ui,sans-serif;max-width:1000px;margin:40px auto;padding:0 24px;color:#17304b}table{border-collapse:collapse;width:100%}td,th{border-bottom:1px solid #ccc;padding:12px;text-align:left}.note{background:#fff6df;padding:15px}</style><body><h1>경제·성장 실행 비교</h1><p>'+htmlEscape(result.firstRunId)+' → '+htmlEscape(result.secondRunId)+'</p><p class="note">실행 조건과 일부 재화 관측을 나란히 보여줍니다. 최초 보유 콘텐츠와 실제 관측 시간이 동일하다고 입증되지 않았으며, 차이가 게임 버전 때문이라는 뜻은 아닙니다. 같은 단위의 기록값 차이는 단순 뺄셈이며, 조건 차이와 자료 누락을 별도로 확인해야 합니다.</p><p>상태: '+htmlEscape(koreanStatus(result.status))+' · 원본 판정: '+htmlEscape(koreanStatus(result.sourceVerdicts.first))+' / '+htmlEscape(koreanStatus(result.sourceVerdicts.second))+'</p><h2>실행 조건</h2><ul>'+conditions+'</ul><h2>기록된 재화 변동</h2><table><thead><tr><th>항목</th><th>첫 실행</th><th>두 번째 실행</th><th>차이</th></tr></thead><tbody>'+table+'</tbody></table></body></html>';
    const contextRows=[['condition','first','second','status'],...result.conditions.map(x=>[x.key,value(x.first),value(x.second),x.status])];
    const inputRows=[['catalogKey','firstRecordedInput','secondRecordedInput'],...(result.priceInputs.inputDifferences||[]).map(x=>[x.key,value(x.first),value(x.second)])];
    const inputHtml='<h2>당시 가격·상품 입력 차이</h2><p>입력 보존 '+htmlEscape(result.priceInputs.firstStatus)+' / '+htmlEscape(result.priceInputs.secondStatus)+' · 해시 '+htmlEscape(result.priceInputs.firstHash||'미확인')+' / '+htmlEscape(result.priceInputs.secondHash||'미확인')+'</p><p>아래 차이는 원인이나 우열 판정이 아닙니다. 과거 자료가 없으면 현재 표로 채우지 않습니다.</p><pre>'+htmlEscape(json(result.priceInputs.inputDifferences))+'</pre>';
    output(out,{'growth-comparison.json':json(result),'growth-comparison.csv':csv(rows),'growth-comparison-conditions.csv':csv(contextRows),'growth-comparison-inputs.csv':csv(inputRows),'growth-comparison.html':document.replace('</body>',inputHtml+'</body>')});
    console.log(json({status:'OK',comparison:result.status,output:out}));
  } else if (mode === 'compare' && args.length === 3) {
    const a=path.resolve(args[0]),b=path.resolve(args[1]),out=path.resolve(args[2]);
    if ([a,b].some(f=>inside(out,f))) fail('Output must not contain inputs.');
    const comparison=compare(readJSON(a,true),readJSON(b,true)); output(out,{'comparison.json':json(comparison)}); console.log(json({status:'OK',comparison:comparison.status,output:out}));
  } else if (mode === 'aggregate' && args.length >= 2 && args.length <= 1001) {
    const out=path.resolve(args[0]), files=args.slice(1).map(f=>path.resolve(f));
    if (files.some(f=>inside(out,f))) fail('Output must not contain inputs.');
    const result=aggregate(files.map(f=>readJSON(f,true)));
    const details=result.issueStatistics.issues;
    const rows=[['code','record_kind','recorded_observations','affected_runs','reached_runs','attempts','affected_attempts','rate','first_observed_utc','last_observed_utc','denominator_status','rowType','support','status','opportunities','evaluations','incidents','countScope'],
      ...details.map(i=>[i.code,i.recordKind,i.observations,i.affectedRuns,i.reachedRuns,i.attempts,i.affectedAttempts,i.rate,i.firstObservedUtc,i.lastObservedUtc,i.denominatorStatus,'ISSUE_SUMMARY',null,null,null,null,null,null]),
      ...result.issueStatistics.ruleChecks.map(r=>[r.code,r.recordKind,null,r.affectedRuns,null,null,null,null,null,null,null,'RULE_SUPPORT',r.support,r.status,r.opportunities,r.evaluations,r.incidents,r.countScope])];
    const show=v=>v===null?'미수집·판정 불가':String(v);
    const table=details.map(i=>'<tr>'+[i.code,i.recordKind,i.observations,i.affectedRuns,i.reachedRuns,i.attempts,i.rate,i.firstObservedUtc,i.lastObservedUtc,i.denominatorStatus].map(x=>'<td>'+htmlEscape(show(x))+'</td>').join('')+'</tr>').join('');
    const groupRows=details.map(i=>'<h3>'+htmlEscape(i.code)+'</h3><p>입력 표시: '+htmlEscape(JSON.stringify(i.byRecordKind))+'<br>성향: '+htmlEscape(JSON.stringify(i.byPolicy))+'<br>게임 버전: '+htmlEscape(JSON.stringify(i.byGameVersion))+'</p>').join('');
    const document='<!doctype html><html lang="ko"><meta charset="utf-8"><title>QA 기록 분석</title><body><h1>QA 기록 분석</h1><p>선택한 실행: '+result.runs+'건 · 실행기 완료: '+result.runnerComplete+'건 · 시간 초과: '+result.runnerTimedOut+'건</p><p>원본 PASS: '+result.sourcePass+'건 · INCONCLUSIVE: '+result.sourceInconclusive+'건. 실행기 완료와 원본 판정은 다릅니다.</p><p>건수는 탐지기가 보존한 관측 건수이며 동일 원인의 중복 신호일 수 있습니다. 합성·통제 장애는 별도 표시하며 출처 표시는 독립 인증이 아닙니다. 미수집은 0이 아닙니다. 시각은 일부만 기록됐을 수 있습니다.</p><table><thead><tr><th>코드</th><th>입력 종류 표시</th><th>기록된 관측</th><th>영향 회차</th><th>실제 도달 회차</th><th>기록된 시도</th><th>시도 대비 비율</th><th>첫 관측 UTC</th><th>최근 관측 UTC</th><th>분모 상태</th></tr></thead><tbody>'+table+'</tbody></table>'+groupRows+'<p>원인 미상은 게임 오류 확정이 아닙니다. QA 빌드 식별자는 게임 버전이 아닙니다.</p></body></html>';
    output(out,{'aggregate.json':json(result),'issues.csv':csv(rows),'index.html':document.replace('</body>',ruleChecksHtml(result.issueStatistics.ruleChecks)+'</body>')}); console.log(json({status:'OK',runs:result.runs,output:out}));
  } else fail('Usage: node qa-analyze.js analyze RUN_DIRECTORY NEW_OUTPUT_DIRECTORY | batch BATCH_SUMMARY RUNS_DIRECTORY NEW_OUTPUT_DIRECTORY | compare PLAN_A PLAN_B NEW_OUTPUT_DIRECTORY | compare-persona OBSERVATION_A OBSERVATION_B NEW_OUTPUT_DIRECTORY | compare-growth SUMMARY_A SUMMARY_B NEW_OUTPUT_DIRECTORY | aggregate NEW_OUTPUT_DIRECTORY SUMMARY...');
}
if (require.main === module) { try { run(); } catch(e) { console.error(e.message); process.exitCode=1; } }
module.exports = { analyze, compare, aggregate, action, csv, psychologyFiles, issueCsvRows, issuesHtml, analysisFiles, validateBatchOutputLocation };
