# One-time transition of the specifically recorded historical run only.
# Caller must already own QARuns/launch.lock; no process inventory or PID reopen.
. (Join-Path $PSScriptRoot 'qa-recovery-core-v2.ps1')
. (Join-Path $PSScriptRoot 'qa-legacy-historical-observer.ps1')
function Invoke-QaLegacyTransitionReal($owner,[string]$qa,[string]$batchDirectory) {
    $runs=Join-Path $qa 'QARuns';$lock=Join-Path $runs 'launch.lock'
    $ownerType='QaNativeBatchOwner' -as [type]
    if($null -eq $ownerType -or $owner.GetType() -ne $ownerType -or !$owner.IsLeaseFor($lock)){throw 'Transition requires the live common batch lease.'}
    $id='6e5c3a36d48142a2b68486a0469c7f7d'
    $hash='be9fb862f3f2a6c53b97154a0df69ed552b00a1c1f68dc7394f4702f182f212d'
    $active=Join-Path $runs 'active-run.json';$intent=Join-Path $runs 'recovery-in-progress.json'
    if(![IO.File]::Exists($active) -and ![IO.File]::Exists($intent)){return [pscustomobject]@{status='NOT_NEEDED'}}
    if([IO.File]::Exists($active) -and (Get-QaRecoveryHash $active) -cne $hash){throw 'A different active reservation is not eligible for this transition.'}
    if([IO.File]::Exists($intent)){$i=Read-QaRecoveryJson $intent;if($i.runId -cne $id -or $i.reservationSha256 -cne $hash){throw 'Different transition already pending.'}}
    $source=if([IO.File]::Exists($active)){$active}else{Join-Path (Join-Path (Join-Path $runs 'recovery-transactions') $hash) 'original-active-run.json'}
    if((Get-QaRecoveryHash $source) -cne $hash){throw 'Historical reservation missing or changed.'}
    $marker=Read-QaRecoveryJson $source
    # The observer checks the run's directly owned exit record, batch summary,
    # matching build/request, old per-run stop signal and preserved history.
    $observe={param($m,$context)
        if(!$context.owner.IsLeaseFor((Join-Path (Join-Path $context.qa 'QARuns') 'launch.lock'))){throw 'Common lease no longer held.'}
        $h=Get-QaLegacyHistoricalEvidence $m $context.qa $context.batch
        if($h.historicalRunStatus -cne 'TIMED_OUT' -or $null -eq $h.historicalExitCode -or $h.recordedRuns -ne 1 -or $h.requestedRuns -ne 1){throw 'Historical direct exit/batch evidence is not the approved run.'}
        # Common lock serializes the old and new cooperating launchers. The old
        # Stop file is tied to the old runId; the completed batch has no later
        # step. No conclusion is made about unobserved external processes.
        $h.safe=$true;$h.newReservationAllowed=$true
        $h.executionOccupancy='COMMON_LAUNCH_LEASE_HELD'
        $h.newRunInterference='OLD_RUN_CONTROL_IS_RUN_ID_SCOPED; NO_LATER_BATCH_STEP'
        $h.scope='Historical direct exit and current cooperating-launch lease; no system-wide process or startup inspection.'
        return $h
    }
    $context=@{owner=$owner;qa=$qa;batch=$batchDirectory}
    # Validate before writing an intent; transaction repeats checks under lock.
    $null=& $observe $marker $context
    Invoke-QaReservationRecovery $runs $id $hash $observe $null $context $owner
}
