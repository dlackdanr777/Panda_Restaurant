# Read-only historical evidence validation. This derivative never inspects
# processes, never releases reservations, and does not claim runtime safety.
# When used by the transactional core it is called under the common lock.
function Get-QaLegacyHistoricalEvidence($marker,[string]$qa,[string]$batchDirectory,[bool]$fixtureBuild=$false,[bool]$preparationFailure=$false) {
    $qa=[IO.Path]::GetFullPath($qa);$runs=Join-Path $qa 'QARuns'
    $id=[string]$marker.runId
    if($id -cnotmatch '^(?!0{32}$)[0-9a-f]{32}$' -or $marker.request.runId -cne $id){throw 'Run identity incomplete.'}
    $run=Join-Path $runs $id
    $builds=Join-Path $qa $(if($fixtureBuild){'QAFixtureBuilds'}else{'QABuilds'})
    foreach($dir in @($qa,$runs,$run,$batchDirectory,$builds)) {
        if(!(Test-Path -LiteralPath $dir -PathType Container) -or ((Get-Item -LiteralPath $dir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unsafe observation directory.'}
    }
    $exe=[IO.Path]::GetFullPath([string]$marker.exe)
    $buildId=[string]$marker.request.buildId
    if($buildId -cnotmatch '^(?!0{32}$)[0-9a-f]{32}$' -or $exe -cne (Join-Path (Join-Path $builds $buildId) 'PandaRestaurant-Autoplay-QA.exe')){throw 'Executable or build path mismatch.'}
    $build=Split-Path -Parent $exe
    if((Get-Item -LiteralPath $build -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unsafe build directory.'}
    $manifest=Join-Path $build 'qa-build-evidence.json'
    $log=Join-Path $run 'player.log';$request=Join-Path $run 'request.json';$result=Join-Path $run 'run-result.json'
    $batchReq=Join-Path $batchDirectory 'batch-request.json';$batchResult=Join-Path $batchDirectory 'batch-summary.json'
    foreach($p in @($exe,$manifest,$log,$request,$result,$batchReq,$batchResult)){[void](Get-QaRecoveryHash $p)}
    if($marker.log -cne $log -or $marker.request.logPath -cne $log -or $marker.request.exe -cne $exe -or
       (Get-QaRecoveryHash $exe) -cne $marker.request.buildHash -or (Get-QaRecoveryHash $manifest) -cne $marker.request.manifestHash){throw 'File or build identity mismatch.'}
    $saved=Read-QaRecoveryJson $request
    if(($saved|ConvertTo-Json -Depth 30 -Compress) -cne ($marker.request|ConvertTo-Json -Depth 30 -Compress)){throw 'Run request mismatch.'}
    $rr=Read-QaRecoveryJson $result
    $br=Read-QaRecoveryJson $batchReq
    $bs=Read-QaRecoveryJson $batchResult
    if($fixtureBuild -and ($br.scenario -cne 'WATCHDOG_NONRESPONSIVE_FIXTURE_NOT_NORMAL_PLAY' -or $marker.request.fixture -cne 'FINITE_MAIN_THREAD_WAIT_75000MS')){throw 'Fixture scenario identity mismatch.'}
    if($fixtureBuild -and $preparationFailure){throw 'Fixture build and preparation recovery cannot be combined.'}
    if($br.batchId -cnotmatch '^(?!0{32}$)[0-9a-f]{32}$' -or (Split-Path -Leaf $batchDirectory) -cne ('sequential-'+$br.batchId) -or
       $rr.runId -cne $id -or [int]$rr.pid -ne [int]$marker.pid -or $null -eq $rr.exitCode -or
       $rr.forceTerminated -isnot [bool] -or
       $bs.status -cne 'INCOMPLETE' -or [int]$bs.recordedRuns -lt 1 -or @($bs.runs).Count -ne [int]$bs.recordedRuns -or
       @($br.steps).Count -ne [int]$bs.requestedRuns -or [int]$bs.recordedRuns -gt [int]$bs.requestedRuns -or
       @($br.steps|Where-Object runId -ceq $id).Count -ne 1){throw 'Batch and terminal evidence mismatch.'}
    if($preparationFailure){
        if($rr.status -cne 'INCOMPLETE' -or $rr.reason -cne 'Player exited with a nonzero code.' -or [int]$rr.exitCode -ne 1 -or
           $rr.forceTerminated -ne $false -or $null -ne $rr.collectionPath -or $null -ne $rr.sourceStatus -or
           $marker.request.tutorialMode -cne 'skip' -or $marker.request.profile -cne 'fresh-temporary-no-slots') {throw 'Preparation failure result mismatch.'}
    } elseif($rr.status -cne 'TIMED_OUT' -or !$rr.forceTerminated){throw 'Forced timeout result mismatch.'}
    $index=[int]$bs.recordedRuns-1
    if($br.steps[$index].runId -cne $id -or $bs.runs[$index].runId -cne $id -or
       $bs.runs[$index].status -cne $rr.status -or [int]$bs.runs[$index].pid -ne [int]$rr.pid -or
       $bs.runs[$index].exitCode -ne $rr.exitCode -or $bs.runs[$index].forceTerminated -ne $rr.forceTerminated -or
       $bs.runs[$index].sourceStatus -cne $rr.sourceStatus -or $bs.runs[$index].collectionPath -cne $rr.collectionPath){throw 'Terminal result mismatch.'}
    for($i=0;$i -lt $index;$i++){
        if($bs.runs[$i].runId -cne $br.steps[$i].runId -or $bs.runs[$i].status -cne 'COMPLETE'){throw 'Earlier batch result ordering mismatch.'}
    }
    for($i=$index+1;$i -lt @($br.steps).Count;$i++){
        $other=Join-Path $runs ([string]$br.steps[$i].runId)
        if([IO.File]::Exists($other) -or [IO.Directory]::Exists($other)){throw 'A later batch run exists; unstarted status ambiguous.'}
    }
    $forcePath=Join-Path $run 'watchdog-force-attempt.json';$timeoutPath=Join-Path $run 'watchdog-timeout.json';$stopPath=Join-Path $run 'stop-request.json';$gracePath=Join-Path $run 'watchdog-grace-complete.json'
    $loggedPlayerVerdict='NOT_RECORDED';$watchdogEvidence=$null
    if($preparationFailure){
        foreach($p in @($forcePath,$timeoutPath,$stopPath,$gracePath)) {if([IO.File]::Exists($p) -or [IO.Directory]::Exists($p)){throw 'Unexpected stop or watchdog evidence.'}}
        $raw=[IO.File]::ReadAllBytes($log);$text=[Text.UTF8Encoding]::new($false,$true).GetString($raw)
        $lines=[regex]::Split($text,"`r?`n");$prefix='AP01_PLAYER_RUN_REPORT '
        $matches=@($lines|Where-Object {$_.Contains($prefix)})
        if($matches.Count -ne 1 -or !$matches[0].StartsWith($prefix,[StringComparison]::Ordinal) -or
           (!$text.EndsWith("`n",[StringComparison]::Ordinal) -and $lines[-1] -ceq $matches[0])){throw 'Complete unique Player report unavailable.'}
        if(@($lines|Where-Object {$_ -ceq 'AP01_RUN_FINISH PREPARATION_TIMEOUT cleanup=complete'}).Count -ne 1 -or
           @($lines|Where-Object {$_ -ceq 'AP01_BOOT_BLOCKED Stage1 or the real tutorial Skip path did not complete before the preparation deadline.'}).Count -ne 1 -or
           @($lines|Where-Object {$_.StartsWith('AP01_STAGE1_AUTOPLAY_STARTED ',[StringComparison]::Ordinal)}).Count){throw 'Preparation stage or cleanup log mismatch.'}
        $report=ConvertFrom-Json -InputObject $matches[0].Substring($prefix.Length) -ErrorAction Stop
        if($report.runId -cne $id -or $report.status -cne 'INCONCLUSIVE' -or $report.end -cne 'PREPARATION_TIMEOUT' -or
           $report.runnerEnd -cne 'NOT_STARTED' -or $report.cleanupConfirmed -isnot [bool] -or !$report.cleanupConfirmed -or
           $report.buildHashSupplied -cne $marker.request.buildHash -or $report.contentHashSupplied -cne $marker.request.manifestHash -or
           $report.goalId -cne $marker.request.goalId -or $report.policyId -cne $marker.request.policyId -or
           $report.seed -ne $marker.request.seed -or $report.durationSeconds -ne $marker.request.seconds -or
           $report.slotLoadStatus -cne 'NOT_REQUESTED' -or $report.slotSaveStatus -cne 'NOT_REQUESTED' -or
           $report.events -isnot [array] -or @($report.events).Count -ne 0){throw 'Player preparation report mismatch.'}
        $loggedPlayerVerdict=[string]$report.status
    } else {
    foreach($p in @($forcePath,$timeoutPath,$stopPath,$gracePath)){[void](Get-QaRecoveryHash $p)}
    $force=Read-QaRecoveryJson $forcePath
    $timeout=Read-QaRecoveryJson $timeoutPath
    foreach($r in @($force,$timeout)){
        if($r.runId -cne $id -or [int]$r.pid -ne [int]$marker.pid -or [long]$r.startUtcTicks -ne [long]$marker.startUtcTicks -or
           $r.exe -cne $marker.exe -or $r.exeHash -cne $marker.request.buildHash){throw 'Watchdog process identity mismatch.'}
    }
    $stop=Read-QaRecoveryJson $stopPath
    if($timeout.action -cne 'REQUEST_GRACEFUL_STOP' -or [long]$timeout.timeoutMs -le 0 -or
       $stop.schemaVersion -ne 1 -or $stop.runId -cne $id -or $stop.action -cne 'STOP'){throw 'Graceful stop attempt missing.'}
    # timeout.observedUtc predates creation of the stop file and cannot prove
    # a post-request grace period. Require a separate watchdog observation
    # captured after the stop file was durably published, using Stopwatch.
    $grace=Read-QaRecoveryJson $gracePath
    if($grace.schemaVersion -ne 1 -or $grace.runId -cne $id -or [int]$grace.pid -ne [int]$marker.pid -or
       [long]$grace.startUtcTicks -ne [long]$marker.startUtcTicks -or $grace.exe -cne $marker.exe -or
       $grace.exeHash -cne $marker.request.buildHash -or $grace.stopRequestSha256 -cne (Get-QaRecoveryHash $stopPath) -or
       [long]$grace.targetGraceMilliseconds -lt 15000 -or [long]$grace.monotonicElapsedMilliseconds -lt [long]$grace.targetGraceMilliseconds -or
       $force.graceEvidenceSha256 -cne (Get-QaRecoveryHash $gracePath)){throw 'Post-stop monotonic grace evidence missing or mismatched.'}
    $published=[DateTime]::Parse([string]$grace.stopPublishedUtc).ToUniversalTime()
    $completed=[DateTime]::Parse([string]$grace.graceCompletedUtc).ToUniversalTime()
    $attempted=[DateTime]::Parse([string]$force.observedUtc).ToUniversalTime()
    if($completed -lt $published -or $attempted -lt $completed){throw 'Grace event wall-clock order inconsistent.'}
    $watchdogEvidence=@{watchdogForce=(Get-QaRecoveryHash $forcePath);watchdogTimeout=(Get-QaRecoveryHash $timeoutPath);stopRequest=(Get-QaRecoveryHash $stopPath);graceComplete=(Get-QaRecoveryHash $gracePath)}
    }
    $step=$br.steps[$index]
    foreach($k in @('buildId','exe','seed','seconds','goalId','policyId','buildHash','manifestHash')) {
       if([string]$step.$k -cne [string]$marker.request.$k){throw "Batch step mismatch: $k"}
    }
    if($preparationFailure){foreach($k in @('tutorialMode','profile','plannedStopAfterSeconds','preparationLimitSeconds','watchdogTestAfterStage1Seconds')){
       if(-not ($step.PSObject.Properties.Name -ccontains $k) -or [string]$step.$k -cne [string]$marker.request.$k){throw "Preparation batch step mismatch: $k"}
    }}
    if(@($br.steps|Where-Object {($_.PSObject.Properties.Name -contains 'loadSlot') -or ($_.PSObject.Properties.Name -contains 'saveSlot')}).Count){throw 'Unexpected slot request.'}
    $batchStarted=[datetime]::Parse([string]$br.createdUtc).ToUniversalTime()
    if([long]$marker.startUtcTicks -lt $batchStarted.Ticks){throw 'Process start precedes batch request.'}
    if([IO.File]::Exists((Join-Path $runs 'active-batch.json')) -or [IO.Directory]::Exists((Join-Path $runs 'active-batch.json'))){throw 'Active batch reservation.'}
    return [ordered]@{
        safe=$false
        blockingReason='Historical identity validated only; current resource occupancy, auto-resume, and interference are not established.'
        historicalExitCode=$rr.exitCode;historicalRunStatus=[string]$rr.status
        historicalForceTerminated=[bool]$rr.forceTerminated
        originalPlayerVerdict=if($rr.sourceStatus){[string]$rr.sourceStatus}else{'NOT_RECORDED'}
        internalCleanup='UNVERIFIED';executionOccupancy='UNKNOWN';newRunInterference='UNKNOWN'
        newReservationAllowed=$false
        batchId=[string]$br.batchId;requestedRuns=[int]$bs.requestedRuns;recordedRuns=[int]$bs.recordedRuns
        untouchedBatchAndRunEvidence=@{batchRequest=(Get-QaRecoveryHash $batchReq);batchSummary=(Get-QaRecoveryHash $batchResult);
            request=(Get-QaRecoveryHash $request);runResult=(Get-QaRecoveryHash $result);playerLog=(Get-QaRecoveryHash $log);watchdog=$watchdogEvidence}
        buildHash=(Get-QaRecoveryHash $exe);manifestHash=(Get-QaRecoveryHash $manifest)
        previousSlots='No slot parameters in historical sequential runner request; new run must independently use no slots.'
        stopSignal='Old run-specific stop signal; new execution must use a distinct runId.'
        scope='Read-only historical records; no process enumeration or current resource inspection. Cannot authorize recovery.'
    }
}
