function Test-QaJsonInteger($value) { return $value -is [int] -or $value -is [long] }
function Assert-QaSharedUiPlan($owner,[string]$batchId,$steps) {
 if($null -eq $owner -or $batchId -cnotmatch '^(?!0{32}$)[a-f0-9]{32}$' -or $owner.batchId -cne $batchId -or
    $owner.route -cne 'SHARED_SINGLE_V2' -or $owner.buildId -cne '27ee0fcbe64342fdbc99e14624310817' -or
    !(Test-QaJsonInteger $owner.seed) -or $owner.seed -ne 20261215 -or !(Test-QaJsonInteger $owner.seconds) -or $owner.seconds -ne 600 -or
    $owner.goalId -cne 'TABLE01_02' -or $owner.policyId -cne 'goal' -or !(Test-QaJsonInteger $owner.runCount) -or $owner.runCount -ne 1 -or
    $owner.seedMode -cne 'fixed' -or $owner.tutorialMode -cne 'observe-complete' -or
    !(Test-QaJsonInteger $owner.loadSlot) -or $owner.loadSlot -ne 0 -or !(Test-QaJsonInteger $owner.saveSlot) -or $owner.saveSlot -ne 0 -or @($steps).Count -ne 1){throw 'UI reservation identity or approved plan differs.'}
 $s=@($steps)[0]
 # Old plans predate both slot fields. New plans must carry both exact values;
 # omission of only one field is not a valid reservation handoff.
 if($null -ne $s.loadSlot -or $null -ne $s.saveSlot){
  if(!(Test-QaJsonInteger $s.loadSlot) -or !(Test-QaJsonInteger $s.saveSlot) -or $s.loadSlot -ne $owner.loadSlot -or $s.saveSlot -ne $owner.saveSlot){throw 'UI slot request and Player plan differ.'}
 }
 if($s.buildId -cne $owner.buildId -or $s.seed -ne $owner.seed -or $s.seconds -ne $owner.seconds -or
    $s.goalId -cne $owner.goalId -or $s.policyId -cne $owner.policyId -or $s.tutorialMode -cne $owner.tutorialMode -or
    $s.runId -cnotmatch '^(?!0{32}$)[a-f0-9]{32}$' -or $s.profile -cne 'fresh-temporary-no-slots' -or
    $s.plannedStopAfterSeconds -ne 0 -or $s.watchdogTestAfterStage1Seconds -ne 0 -or
    $s.buildHash -cne '02180502294303adc9c67168b143c6a19fb8d02a8f0c7621b91b1a6b305ffce4' -or
    $s.manifestHash -cne 'f4b1c43db3fb5013e8a8ffcb1037bd790cbbe4f2dfeb1764c479ff434b4cae8e'){throw 'Runner plan does not match the scoped UI reservation.'}
}

# Only the already exercised 9d fixed-seed 3/10-run plan is eligible for UI handoff.
function Assert-QaSharedBatchUiPlan($owner,[string]$batchId,$steps) {
 if($null -eq $owner -or $batchId -cnotmatch '^(?!0{32}$)[a-f0-9]{32}$' -or $owner.batchId -cne $batchId -or
    $owner.route -cne 'SHARED_BATCH_V2' -or $owner.buildId -cne '9d102cd2f4ff4125b554216d3ae2713a' -or
    !(Test-QaJsonInteger $owner.seed) -or $owner.seed -ne 20261215 -or !(Test-QaJsonInteger $owner.seconds) -or $owner.seconds -ne 30 -or
    $owner.goalId -cne 'TABLE01_02' -or $owner.policyId -cne 'goal' -or !(Test-QaJsonInteger $owner.runCount) -or $owner.runCount -notin @(3,10) -or
    $owner.seedMode -cne 'fixed' -or $owner.tutorialMode -cne 'skip' -or !(Test-QaJsonInteger $owner.loadSlot) -or $owner.loadSlot -ne 0 -or
    !(Test-QaJsonInteger $owner.saveSlot) -or $owner.saveSlot -ne 0 -or @($steps).Count -ne $owner.runCount){throw 'Batch UI reservation identity or approved plan differs.'}
 $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
 $expectedExe=Join-Path (Get-QaIntegratedProjectRoot) 'QABuilds\9d102cd2f4ff4125b554216d3ae2713a\PandaRestaurant-Autoplay-QA.exe'
 foreach($s in @($steps)) {
  if($null -ne $s.loadSlot -or $null -ne $s.saveSlot){
   if(!(Test-QaJsonInteger $s.loadSlot) -or !(Test-QaJsonInteger $s.saveSlot) -or $s.loadSlot -ne 0 -or $s.saveSlot -ne 0){throw 'Batch steps cannot use slots.'}
  }
  if($s.runId -cnotmatch '^(?!0{32}$)[a-f0-9]{32}$' -or !$seen.Add([string]$s.runId) -or
     $s.buildId -cne $owner.buildId -or ![string]::Equals([string]$s.exe,$expectedExe,[StringComparison]::OrdinalIgnoreCase) -or
     !(Test-QaJsonInteger $s.seed) -or $s.seed -ne $owner.seed -or !(Test-QaJsonInteger $s.seconds) -or $s.seconds -ne $owner.seconds -or $s.goalId -cne $owner.goalId -or $s.policyId -cne $owner.policyId -or
     $s.tutorialMode -cne $owner.tutorialMode -or $s.profile -cne 'fresh-temporary-no-slots' -or
     !(Test-QaJsonInteger $s.plannedStopAfterSeconds) -or $s.plannedStopAfterSeconds -ne 0 -or
     !(Test-QaJsonInteger $s.watchdogTestAfterStage1Seconds) -or $s.watchdogTestAfterStage1Seconds -ne 0 -or
     !(Test-QaJsonInteger $s.preparationLimitSeconds) -or $s.preparationLimitSeconds -ne 0 -or
     !(Test-QaJsonInteger $s.startupAndExitAllowanceSeconds) -or $s.startupAndExitAllowanceSeconds -ne 180 -or
     !(Test-QaJsonInteger $s.watchdogSeconds) -or $s.watchdogSeconds -ne 210 -or
     $s.buildHash -cne '02180502294303adc9c67168b143c6a19fb8d02a8f0c7621b91b1a6b305ffce4' -or
     $s.manifestHash -cne 'f30c2e1359711c17d873fa2f610a3537e35ff7b80e77b777053e8094c540a180'){throw 'Batch UI runner step differs from scoped reservation.'}
 }
}
