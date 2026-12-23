function Assert-QaEditorStopEvidence($report,$step) {
 if($report.stopRequestSource -cne 'EDITOR_REQUEST' -or $report.cleanupConfirmed -isnot [bool] -or !$report.cleanupConfirmed){throw 'Editor stop source or cleanup unavailable.'}
 if($report.end -ceq 'UserStop' -and $report.runnerEnd -ceq 'UserStop'){return 'STARTED_STAGE'}
 # A stop during owned tutorial setup has its own explicit result; it does not
 # assert that the Stage1 runner started or that any growth test completed.
 if($step.tutorialMode -ceq 'observe-complete' -and $report.end -ceq 'USER_STOP_BEFORE_STAGE' -and
    $report.runnerEnd -ceq 'NOT_STARTED' -and $report.status -ceq 'INCONCLUSIVE' -and
    $null -ne $report.tutorialObservation -and $report.tutorialObservation.mode -ceq 'observe-complete' -and
    $report.tutorialObservation.phase -ceq 'PREPARING'){return 'BEFORE_STAGE'}
 throw 'Editor stop outcome not confirmed.'
}
