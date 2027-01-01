function Assert-QaEditorStopEvidence($report,$step) {
 if($report.stopRequestSource -cne 'EDITOR_REQUEST' -or $report.cleanupConfirmed -isnot [bool] -or !$report.cleanupConfirmed){throw 'Editor stop source or cleanup unavailable.'}
 if($report.end -ceq 'UserStop' -and $report.runnerEnd -ceq 'UserStop'){return 'STARTED_STAGE'}
 # New Players identify the actual preparation boundary independently of
 # whether Intro/Tutorial has appeared. No growth/restore success is implied.
 if($null -ne $report.stopObservation){
  $observation=$report.stopObservation;$termination=$report.termination
  $fields=if($observation -is [Collections.IDictionary]){@($observation.Keys)}else{@($observation.psobject.Properties.Name)}
  $snapshots=if($termination -is [Collections.IDictionary]){@($termination.Keys)}elseif($null -ne $termination){@($termination.psobject.Properties.Name)}else{@()}
  $noGrowth=$null -eq $termination -or ($termination.outcome -ceq 'USER_STOP' -and
      @('startSnapshot','targetSnapshot','finalSnapshot'|Where-Object {$_ -cnotin $snapshots}).Count -eq 0 -and
      $null -eq $termination.startSnapshot -and $null -eq $termination.targetSnapshot -and $null -eq $termination.finalSnapshot)
  if($fields.Count -ne 5 -or ($observation.schemaVersion -isnot [int] -and $observation.schemaVersion -isnot [long]) -or $observation.schemaVersion -ne 1 -or $observation.runId -cne $step.runId -or $report.runId -cne $step.runId -or
     $observation.phase -cnotin @('INITIALIZATION','INTRO','TUTORIAL','PREPARATION') -or $observation.source -cne 'EDITOR_REQUEST' -or
     $observation.growthStarted -isnot [bool] -or $observation.growthStarted -or !$noGrowth -or
     $report.end -cne 'USER_STOP_BEFORE_STAGE' -or $report.runnerEnd -cne 'NOT_STARTED' -or $report.status -cne 'INCONCLUSIVE'){
    throw 'Owned preparation Stop boundary was not established.'
  }
  return ('PREPARATION_'+$observation.phase)
 }
 # A stop during owned tutorial setup has its own explicit result; it does not
 # assert that the Stage1 runner started or that any growth test completed.
 if($step.tutorialMode -ceq 'observe-complete' -and $report.end -ceq 'USER_STOP_BEFORE_STAGE' -and
    $report.runnerEnd -ceq 'NOT_STARTED' -and $report.status -ceq 'INCONCLUSIVE' -and
    $null -ne $report.tutorialObservation -and $report.tutorialObservation.mode -ceq 'observe-complete' -and
    $report.tutorialObservation.phase -ceq 'PREPARING'){return 'BEFORE_STAGE'}
 # Explicit new intro setup only. Missing legacy fields never imply this proof.
 $intro=$report.introObservation;$termination=$report.termination
 $snapshotFields=if($termination -is [Collections.IDictionary]){@($termination.Keys)}elseif($null -ne $termination){@($termination.psobject.Properties.Name)}else{@()}
 if($step.skipIntro -is [bool] -and $report.actualSettings.skipIntro -is [bool] -and $report.actualSettings.skipIntro -ceq $step.skipIntro -and
    ($step.loadSlot -is [int] -or $step.loadSlot -is [long]) -and $step.loadSlot -eq 0 -and
    ($step.saveSlot -is [int] -or $step.saveSlot -is [long]) -and $step.saveSlot -eq 0 -and
    $report.slotLoadStatus -ceq 'NOT_REQUESTED' -and $report.slotSaveStatus -ceq 'NOT_REQUESTED' -and
    $report.end -ceq 'USER_STOP_BEFORE_STAGE' -and $report.runnerEnd -ceq 'NOT_STARTED' -and $report.status -ceq 'INCONCLUSIVE' -and
    $intro.requested -is [bool] -and $intro.requested -ceq $step.skipIntro -and $intro.introSceneEntered -is [bool] -and $intro.introSceneEntered -and
    $intro.status -ceq 'PENDING' -and ($intro.skipInvocationCount -is [int] -or $intro.skipInvocationCount -is [long]) -and $intro.skipInvocationCount -eq 0 -and
    $intro.transitionObserved -is [bool] -and !$intro.transitionObserved -and $termination.outcome -ceq 'USER_STOP' -and
    'startSnapshot' -cin $snapshotFields -and 'targetSnapshot' -cin $snapshotFields -and 'finalSnapshot' -cin $snapshotFields -and
    $null -eq $termination.startSnapshot -and $null -eq $termination.targetSnapshot -and $null -eq $termination.finalSnapshot){return 'INTRO_BEFORE_STAGE'}
 throw 'Editor stop outcome not confirmed.'
}
