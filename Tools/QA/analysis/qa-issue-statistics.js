'use strict';
const {RULES}=require('./qa-defined-rules');

// Counts recorded detector observations, never claims true incidence or root cause.
// Opportunity data is optional and is accepted only in the explicit per-code schema;
// older runs generally do not carry it. No action acceptance is relabelled as an attempt.
const validId = s => typeof s === 'string' && /^[A-Za-z0-9_.:-]{1,100}$/.test(s);
const iso = s => typeof s === 'string' && /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d+)?Z$/.test(s) && Number.isFinite(Date.parse(s)) ? new Date(s).toISOString() : null;
const label = s => typeof s === 'string' && s.length > 0 && s.length <= 160 ? s : null;
function inputKind(s) {
  // Caller-declared provenance is not verified merely by its label.
  return ['SYNTHETIC','CONTROLLED_QA','OBSERVED_QA'].includes(s.recordKind) ? s.recordKind : 'UNDECLARED';
}
function aggregateIssueStatistics(summaries) {
  const seen = new Set(), codes = new Map();
  for (const s of summaries) {
    if (!s || !validId(s.runId) || !Array.isArray(s.issues)) throw Error('Invalid run summary');
    if (seen.has(s.runId)) throw Error('Duplicate runId in input');
    seen.add(s.runId);
    for (const i of s.issues) {
      if (!/^E\d{3}$/.test(i?.code || '')) throw Error('Invalid issue code');
      const kind=inputKind(s), key=i.code+'|'+kind;
      if (!codes.has(key)) codes.set(key, {code:i.code,kind,records:[]});
      codes.get(key).records.push({s, issue:i});
    }
  }
  const issues=[];
  for (const {code,kind,records} of codes.values()) {
    const kindSummaries=summaries.filter(s=>inputKind(s)===kind);
    const byRun = new Map();
    for (const item of records) {
      if (!byRun.has(item.s.runId)) byRun.set(item.s.runId, []);
      byRun.get(item.s.runId).push(item.issue);
    }
    const byKind=new Map(), byPolicy=new Map(), byVersion=new Map();
    const add=(map,key,runId)=>{if(!map.has(key))map.set(key,{observations:0,runs:new Set()});const v=map.get(key);v.observations++;v.runs.add(runId);};
    const times=[];
    for (const {s,issue} of records) {
      add(byKind,inputKind(s),s.runId);
      add(byPolicy,label(s.inputs?.policyId),s.runId);
      // QA build IDs identify executable builds, not necessarily game versions.
      add(byVersion,label(s.inputs?.gameVersion),s.runId);
      const t=iso(issue.observedUtc); if(t)times.push(t);
    }
    const rows=map=>[...map.entries()].map(([value,v])=>({value,observations:v.observations,affectedRuns:v.runs.size}));
    let reachCount=0, reachKnown=0, completeCount=0, opportunityCount=0, failedCount=0, denominatorInvalid=false, reachInconsistent=false;
    for (const s of kindSummaries) {
      const x=s.issueOpportunities?.[code];
      if (!x || !['RECORDED_ACTION_OPPORTUNITIES'].includes(x.source) || typeof x.reached!=='boolean') continue;
      const found=byRun.get(s.runId)||[];
      if (!x.reached && found.length>0) { reachInconsistent=true; denominatorInvalid=true; continue; }
      reachKnown++; if(x.reached)reachCount++;
      if(x.complete!==true || !Array.isArray(x.attemptIds) || x.attemptIds.some(id=>!validId(id)) || new Set(x.attemptIds).size!==x.attemptIds.length) continue;
      if (s.stream?.incomplete===true || s.actionTrace?.eventLimitReached===true) { denominatorInvalid=true; continue; }
      const ids=new Set(x.attemptIds);
      // More than one detector observation may refer to the same failed attempt.
      // Failure rate is safe only if each observation references a recorded attempt.
      if ((!x.reached && ids.size>0) || found.some(i=>!validId(i.attemptId) || !ids.has(i.attemptId))) { denominatorInvalid=true; continue; }
      completeCount++; opportunityCount+=ids.size;
      failedCount+=new Set(found.map(i=>i.attemptId)).size;
    }
    const coverageComplete=completeCount===kindSummaries.length && !denominatorInvalid;
    issues.push({code,recordKind:kind,observations:records.length,affectedRuns:byRun.size,
      countStatus:'RECORDED_DETECTOR_OBSERVATIONS_ONLY',
      firstObservedUtc:times.length?times.sort()[0]:null,lastObservedUtc:times.length?times[times.length-1]:null,
      timestampCoverage:{recorded:times.length,total:records.length},
      reachedRuns:!reachInconsistent && reachKnown===kindSummaries.length?reachCount:null,knownReachedRuns:!reachInconsistent && reachKnown?reachCount:null,reachKnownRuns:reachKnown,
      attempts:coverageComplete?opportunityCount:null,affectedAttempts:coverageComplete?failedCount:null,
      rate:coverageComplete && opportunityCount>0 ? failedCount/opportunityCount : null,
      denominatorStatus:denominatorInvalid?'INCONSISTENT':coverageComplete?'RECORDED_COMPLETE':'NOT_COLLECTED_OR_INCOMPLETE',
      byRecordKind:rows(byKind),byPolicy:rows(byPolicy),byGameVersion:rows(byVersion)});
  }
  const ruleChecks=[];
  for(const kind of [...new Set(summaries.map(inputKind))]) {
    const group=summaries.filter(s=>inputKind(s)===kind);
    for(const rule of RULES) {
      const rows=group.map(s=>Array.isArray(s.ruleChecks)?s.ruleChecks.find(r=>r.code===rule.code):null);
      const statuses={};for(const row of rows){const status=row?.status||'DATA_MISSING';statuses[status]=(statuses[status]||0)+1;}
      const sum=key=>rows.every(r=>Number.isSafeInteger(r?.[key])&&r[key]>=0)?rows.reduce((n,r)=>n+r[key],0):null;
      const observedSum=key=>rows.reduce((n,r)=>n+(Number.isSafeInteger(r?.[key])&&r[key]>=0?r[key]:0),0);
      const status=statuses.FINDING?'FINDING':statuses.DATA_MISSING?'DATA_MISSING':statuses.UNSUPPORTED?'UNSUPPORTED':statuses.UNSUPPORTED_CASE?'UNSUPPORTED_CASE':statuses.CHECKED_NO_FINDING?'CHECKED_NO_FINDING':statuses.EXCLUDED?'EXCLUDED':'NOT_REACHED';
      ruleChecks.push({code:rule.code,name:rule.name,recordKind:kind,support:rows.every(r=>r?.support==='UNSUPPORTED_IN_RECORDED_BUILD')?'UNSUPPORTED_IN_RECORDED_BUILD':'SUPPORTED_LIMITED',status,runs:group.length,
        opportunities:sum('opportunities'),evaluations:sum('evaluations'),incidents:sum('incidents'),affectedRuns:sum('affectedRuns'),
        positiveProgressOpportunities:sum('positiveProgressOpportunities'),positiveProgressEvaluations:sum('positiveProgressEvaluations'),stallScreeningOpportunities:sum('stallScreeningOpportunities'),
        observedIncidents:observedSum('incidents'),observedAffectedRuns:observedSum('affectedRuns'),statusRuns:statuses,
        opportunityUnit:rule.unit,countScope:'RETAINED_OBSERVATIONS_ONLY',complete:rows.every(r=>r?.complete===true),
        rate:null,scope:rule.scope});
    }
  }
  return {schemaVersion:1,scope:'Only retained detector observations; labels are declared, not independently authenticated. Null means uncollected or insufficient, not zero. Error observations may be duplicate symptoms; root cause is unknown.',
    runs:summaries.length,issues,ruleChecksSchema:'QA_SIX_RULE_CHECKS_V1',ruleChecks};
}
module.exports={aggregateIssueStatistics};
