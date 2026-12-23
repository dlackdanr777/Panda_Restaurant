'use strict';

// A batch is an execution-manager observation, never a game-wide PASS.
// load(id) reads only caller-specified, bounded QA run evidence.
function summarize(batch, load) {
  if (!batch || !Number.isSafeInteger(batch.requestedRuns) || batch.requestedRuns<1 || batch.requestedRuns>100 ||
      !Number.isSafeInteger(batch.recordedRuns) || batch.recordedRuns<0 || !Array.isArray(batch.runs) ||
      batch.runs.length!==batch.recordedRuns || batch.recordedRuns>batch.requestedRuns) throw Error('Invalid or incomplete batch summary.');
  const ids=new Set(), rows=[];
  for (const item of batch.runs) {
    if (!item || typeof item.runId!=='string' || !/^[a-f0-9]{32}$/.test(item.runId) || ids.has(item.runId)) throw Error('Invalid or duplicate batch run ID.');
    ids.add(item.runId);
    const e=load(item.runId), d=e?.result, job=e?.job;
    const matching=!!d && d.runId===item.runId && d.status===item.status && d.pid===item.pid && d.exitCode===item.exitCode;
    const direct=matching && e.directExitRecorded===true;
    const validJob=matching && Number.isSafeInteger(d.pid) && d.pid>0 && job?.schemaVersion===1 && job.scope==='QA_JOB_ACCOUNTING' && job.directPid===d.pid &&
      Number.isSafeInteger(job.activeAfterWait) && job.activeAfterWait>=0 && typeof job.jobEmptyObserved==='boolean' &&
      job.jobEmptyObserved===(job.activeAfterWait===0) && typeof job.observedUtc==='string' && Number.isFinite(Date.parse(job.observedUtc));
    const jobEmpty=validJob ? job.jobEmptyObserved : null;
    const nonzero=direct && Number.isSafeInteger(d.exitCode) && d.exitCode!==0;
    let classification='UNCONFIRMED';
    if (matching && d.status==='COMPLETE' && d.exitCode===0 && direct && jobEmpty===true && d.forceTerminationRequested===false) classification='RUNNER_COMPLETE_WITH_EXIT_AND_JOB_ZERO';
    else if (matching && d.status==='TIMED_OUT') classification='TIMEOUT_RECORDED';
    else if (matching && d.reason==='not started' && d.pid===null) classification='NOT_STARTED_RECORDED';
    else if (nonzero) classification='NONZERO_EXIT_RECORDED';
    else if (matching && ['STOPPED','STOPPED_AS_PLANNED','STOP_UNCONFIRMED'].includes(d.status)) classification='STOP_RECORDED';
    rows.push({runId:item.runId,runnerStatus:typeof item.status==='string'?item.status:null,durableResultMatches:d?matching:null,
      classification,sourceVerdict:matching && typeof d.sourceStatus==='string'?d.sourceStatus:null,exitCode:direct?d.exitCode:null,
      directExitRecorded:matching?direct:null,forceRequestByRunner:matching && typeof d.forceTerminationRequested==='boolean'?d.forceTerminationRequested:null,
      forceTerminated:matching && typeof d.forceTerminated==='boolean'?d.forceTerminated:null,
      terminationCause:matching && typeof d.terminationCause==='string'?d.terminationCause:null,
      jobEmpty,remainingOwnedJobMembers:validJob?job.activeAfterWait:null,
      memory:matching && direct ? (e.memory??{status:'NOT_COLLECTED',samples:0}) : {status:'IDENTITY_NOT_CONFIRMED',samples:0},hashes:e?.hashes??null,
      scope:'Job count is limited to the observed owned Job and does not prove absence of unrelated or escaped processes. Memory is sampled direct-Player memory only; actual termination cause is not inferred.'});
  }
  const count=c=>rows.filter(r=>r.classification===c).length;
  return {schemaVersion:1,tool:'qa-batch-observation-v1',status:typeof batch.status==='string'?batch.status:null,
    requestedRuns:batch.requestedRuns,recordedRuns:batch.recordedRuns,unrecordedRuns:batch.requestedRuns-batch.recordedRuns,
    counts:{runnerCompleteWithExitAndJobZero:count('RUNNER_COMPLETE_WITH_EXIT_AND_JOB_ZERO'),timeoutRecorded:count('TIMEOUT_RECORDED'),
      nonzeroExitRecorded:count('NONZERO_EXIT_RECORDED'),notStartedRecorded:count('NOT_STARTED_RECORDED'),stopRecorded:count('STOP_RECORDED'),unconfirmed:count('UNCONFIRMED'),
      forceRequestsByRunner:rows.filter(r=>r.forceRequestByRunner===true).length,
      forceTerminationRecorded:rows.filter(r=>r.forceTerminated===true).length},
    rows,memoryTrend:rows.some(r=>r.memory?.status==='SAMPLED_PARTIAL')?'PER_RUN_SAMPLES_ONLY':'NOT_COLLECTED',scope:'Manager completion is not source PASS. Unrecorded requested runs are not automatically proven unstarted. Direct-Player memory samples do not prove peak host memory, a leak, or current process state.'};
}
module.exports={summarize};
