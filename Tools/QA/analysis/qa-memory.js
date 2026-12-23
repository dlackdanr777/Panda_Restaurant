'use strict';

// Input is bounded by the caller. These are sampled direct-Player values,
// not the computer, Job, children, continuous peaks, or memory leak proof.
function summarize(raw,batchId,runId,result,directExitRecorded) {
  if (raw===null) return {status:'NOT_COLLECTED',samples:0,observedWorkingSetPeakBytes:null,observedPrivatePeakBytes:null};
  if (!/^[a-f0-9]{32}$/.test(batchId||'') || !/^[a-f0-9]{32}$/.test(runId||'') || !directExitRecorded)
    return {status:'IDENTITY_NOT_CONFIRMED',samples:0,observedWorkingSetPeakBytes:null,observedPrivatePeakBytes:null};
  const e=result?.processExitEvidence;
  if (!e || e.runId!==runId || e.pid!==result.pid || typeof e.startUtcTicks!=='string' || !/^\d{15,20}$/.test(e.startUtcTicks) ||
      typeof e.exeSha256!=='string' || !/^[a-f0-9]{64}$/i.test(e.exeSha256) || !Number.isFinite(Date.parse(e.observedUtc)))
    return {status:'IDENTITY_NOT_CONFIRMED',samples:0,observedWorkingSetPeakBytes:null,observedPrivatePeakBytes:null};
  const startMs=Number((BigInt(e.startUtcTicks)-621355968000000000n)/10000n), exitMs=Date.parse(e.observedUtc);
  const lines=raw.split('\n'), complete=raw.endsWith('\n'); let incomplete=!complete, invalid=0, unavailable=0, lastMs=null;
  if (!complete) lines.pop();
  let values=[];
  for (const line of lines) {
    if (!line) continue;
    if (line.length>8192 || values.length+invalid+unavailable>=20000) {incomplete=true;break;}
    let d;try {d=JSON.parse(line);} catch {incomplete=true;break;}
    const validIdentity=d?.schemaVersion===1 && d.batchId===batchId && d.runId===runId && d.pid===e.pid &&
      d.startUtcTicks===e.startUtcTicks && typeof d.exeSha256==='string' && d.exeSha256.toLowerCase()===e.exeSha256.toLowerCase() &&
      d.identitySource==='LIVE_DIRECT_PROCESS_HANDLE';
    const t=typeof d?.observedUtc==='string'?Date.parse(d.observedUtc):NaN;
    if (!validIdentity || !Number.isFinite(t) || t+1<startMs || t>exitMs+1 || (lastMs!==null && t<lastMs)) {invalid++;continue;}
    lastMs=t;
    if (d.type==='SAMPLE_UNAVAILABLE' && d.workingSetBytes===null && d.privateBytes===null) {unavailable++;continue;}
    if (d.type!=='SAMPLE' || !Number.isSafeInteger(d.workingSetBytes) || d.workingSetBytes<0 || !Number.isSafeInteger(d.privateBytes) || d.privateBytes<0) {invalid++;continue;}
    values.push({utc:d.observedUtc,workingSetBytes:d.workingSetBytes,privateBytes:d.privateBytes});
  }
  return {status:values.length?'SAMPLED_PARTIAL':'NO_VALID_SAMPLE',samples:values.length,invalidRecords:invalid,unavailableRecords:unavailable,incomplete,
    first:values[0]??null,last:values.length?values[values.length-1]:null,
    observedWorkingSetPeakBytes:values.length?Math.max(...values.map(v=>v.workingSetBytes)):null,
    observedPrivatePeakBytes:values.length?Math.max(...values.map(v=>v.privateBytes)):null,
    scope:'Recorded direct-Player samples only. Maxima are sampled maxima, not continuous peaks; child/host memory and memory leak conclusions are not established.'};
}
module.exports={summarize};
