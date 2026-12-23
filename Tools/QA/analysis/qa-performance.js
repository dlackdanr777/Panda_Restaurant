'use strict';

// Limited observation rules, not a diagnosis. Only observed endpoint values
// are available on historical recordings; values between samples are unknown.
const LIMIT=20;
const finite=x=>typeof x==='number'&&Number.isFinite(x)?x:null;
const utc=x=>typeof x==='string' && /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d+)?Z$/.test(x)?x:null;
function lastAction(r) {
  if(r?.lastActionKind!=='행동 접수' || typeof r.lastActionDetail!=='string') return null;
  const m=/^([A-Za-z][A-Za-z0-9_]{0,79})\|([A-Za-z0-9_./-]{1,100}):/.exec(r.lastActionDetail);
  return m?{action:m[1],targetId:m[2],scope:'Last sampled accepted dispatch, not proof of completion.'}:null;
}
function analyze(records,runId) {
  let prev=null,invalid=0,observations=0,ratioCount=0,longFrameCount=0,ratioEligible=0,longFrameMetrics=0;
  const warnings=[];
  const add=w=>{if(warnings.length<LIMIT)warnings.push(w)};
  for (const r of records) {
    if (!r||r.runId!==runId||r.phase!=='tick_return') continue;
    const wall=finite(r.wallSeconds),game=finite(r.gameClockSeconds),frame=finite(r.frame),scale=finite(r.timeScale);
    if (wall===null||game===null||!Number.isSafeInteger(frame)||frame<0||wall<0||scale===null) {invalid++;continue;}
    observations++;
    const max=finite(r.timingMaxFrameMilliseconds),frames=finite(r.timingFrames),over=finite(r.timingFramesOver1000ms);
    if(max!==null && max>=0 && Number.isSafeInteger(frames) && frames>0 && Number.isSafeInteger(over) && over>=0) longFrameMetrics++;
    if (max!==null && max>=1000 && Number.isSafeInteger(frames) && frames>0 && Number.isSafeInteger(over) && over>0) {
      longFrameCount++; add({code:'E006',category:'PERFORMANCE_WARNING',endUtc:utc(r.utc),endWallSeconds:wall,
        maxFrameMilliseconds:max,frames,framesAtLeast1000ms:over,lastSampledAction:lastAction(r),
        evidence:'Recorder observed a frame interval of at least 1000 ms. Cause, game impact and unobserved periods remain unknown.'});
    }
    if (prev && wall>prev.wall && game>=prev.game && frame>prev.frame) {
      const elapsed=wall-prev.wall,gameElapsed=game-prev.game,deltaFrames=frame-prev.frame,ratio=gameElapsed/elapsed;
      const eligible=elapsed>=10 && deltaFrames>=30 && scale===1 && prev.scale===1 && r.applicationPaused!==true && prev.paused!==true;
      if(eligible)ratioEligible++;
      if (eligible && ratio<0.5) {
        ratioCount++;add({code:'E003',category:'PERFORMANCE_WARNING',startUtc:prev.utc,endUtc:utc(r.utc),startWallSeconds:prev.wall,endWallSeconds:wall,
          wallSeconds:elapsed,gameSeconds:gameElapsed,frames:deltaFrames,gameToWallRatio:ratio,
          focusAtStart:prev.focused,focusAtEnd:typeof r.focused==='boolean'?r.focused:null,
          pausedAtStart:prev.pauseKnown?prev.paused:null,pausedAtEnd:r.applicationPauseKnown===true?!!r.applicationPaused:null,lastSampledAction:lastAction(r),
          evidence:'Endpoint samples show game/wall ratio below 0.5 over at least 10 s with advancing frames. Pause, focus and time scale between endpoints, expected game timing and cause are not established.'});
      }
    } else if(prev) invalid++;
    prev={wall,game,frame,scale,utc:utc(r.utc),focused:typeof r.focused==='boolean'?r.focused:null,
      paused:typeof r.applicationPaused==='boolean'?r.applicationPaused:null,pauseKnown:r.applicationPauseKnown===true};
  }
  return {schemaVersion:1,method:'LIMITED_DIAGNOSTIC_WINDOWS',thresholds:{minimumWallSeconds:10,minimumAdvancingFrames:30,
    gameToWallRatioBelow:0.5,endpointTimeScale:1,longFrameAtLeastMilliseconds:1000},
    observations,invalidOrNonmonotonicPairs:invalid,ratioEligibleWindows:ratioEligible,longFrameMetricsAvailableWindows:longFrameMetrics,ratioWindows:ratioCount,longFrameWindows:longFrameCount,warnings,
    truncated:ratioCount+longFrameCount>warnings.length,coverage:'Diagnostic endpoint samples only; thresholds are screening choices, not game requirements. No inferred game defect, unseen frame or execution success.'};
}
module.exports={analyze};
