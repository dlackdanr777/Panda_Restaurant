# Recovery is a transaction, not a successful Player report. Callers must
# independently inspect process, launcher, child and shared-resource state.
# All entry points use QARuns/launch.lock; incomplete transactions use a gate.
function Write-QaRecoveryNewFile([string]$path,[byte[]]$bytes,[string]$label='',[scriptblock]$fault=$null) {
    # A partial temp file is never interpreted as an intent or committed record.
    # It is left as forensic evidence if writing fails or the process dies.
    $tmp=$path+'.partial-'+[Guid]::NewGuid().ToString('N')
    $stream=[IO.File]::Open($tmp,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
    try {
        $half=[int][Math]::Floor($bytes.Length/2);$stream.Write($bytes,0,$half)
        if($fault -and $label){& $fault ('during-'+$label)}
        $stream.Write($bytes,$half,$bytes.Length-$half);$stream.Flush($true)
    } finally {$stream.Dispose()}
    [IO.File]::Move($tmp,$path) # same-directory atomic publication; no overwrite
}
function Write-QaRecoveryJson([string]$path,$obj,[string]$label='',[scriptblock]$fault=$null) {
    Write-QaRecoveryNewFile $path ([Text.UTF8Encoding]::new($false).GetBytes(($obj|ConvertTo-Json -Depth 30))) $label $fault
}
function Get-QaRecoveryHash([string]$path) {
    if(!(Test-Path -LiteralPath $path -PathType Leaf) -or ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Missing or unsafe recovery file: $path"}
    return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}
function Read-QaRecoveryJson([string]$path) {
    if(!(Test-Path -LiteralPath $path -PathType Leaf) -or ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Missing or reparse JSON evidence.'}
    # Read sharing excludes cooperating writers while the handle is open. This
    # is not proof against replacement between the attribute check and open.
    $s=[IO.File]::Open($path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
    try {
        if($s.Length -le 0 -or $s.Length -gt 1048576){throw 'JSON evidence exceeds the allowed size.'}
        $bytes=[byte[]]::new([int]$s.Length);$n=0
        while($n -lt $bytes.Length){$read=$s.Read($bytes,$n,$bytes.Length-$n);if($read -le 0){throw 'Truncated JSON evidence.'};$n+=$read}
        $value=ConvertFrom-Json -InputObject ([Text.UTF8Encoding]::new($false,$true).GetString($bytes)) -ErrorAction Stop
        if($null -eq $value -or $value -isnot [pscustomobject]){throw 'Expected a JSON object.'}
        return $value
    } finally {$s.Dispose()}
}
function Assert-QaRecoveryGateClear([string]$runs) {
    $p=Join-Path $runs 'recovery-in-progress.json'
    if([IO.File]::Exists($p) -or [IO.Directory]::Exists($p)){throw 'Recovery transaction pending; launch blocked.'}
}
function Invoke-QaReservationRecovery([string]$runs,[string]$runId,[string]$reservationHash,[scriptblock]$observe,[scriptblock]$fault,$observationContext=$null,$leaseOverride=$null) {
    if($runId -cnotmatch '^(?!0{32}$)[a-f0-9]{32}$' -or $reservationHash -cnotmatch '^[a-f0-9]{64}$'){throw 'Invalid recovery identity.'}
    $runs=[IO.Path]::GetFullPath($runs)
    if(!(Test-Path -LiteralPath $runs -PathType Container) -or ((Get-Item -LiteralPath $runs -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unsafe runs directory.'}
    $lock=Join-Path $runs 'launch.lock'; $active=Join-Path $runs 'active-run.json'; $intent=Join-Path $runs 'recovery-in-progress.json'
    if((Test-Path -LiteralPath $lock) -and ((Get-Item -LiteralPath $lock -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unsafe lock.'}
    $ownLease=$null -eq $leaseOverride
    if($ownLease){$lease=[IO.File]::Open($lock,[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)}
    else {
        $ownerType='QaNativeBatchOwner' -as [type]
        if($null -eq $ownerType -or $leaseOverride.GetType() -ne $ownerType -or !$leaseOverride.IsLeaseFor($lock)){throw 'Recovery lease is not the live common owner for this runs directory.'}
        $lease=$leaseOverride
    }
    try {
        if((Get-Item -LiteralPath $lock -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unsafe lock.'}
        $batch=Join-Path $runs 'active-batch.json'
        if([IO.File]::Exists($batch) -or [IO.Directory]::Exists($batch)){throw 'Batch owner exists.'}
        $release=Join-Path $runs 'release-in-progress.json'
        if([IO.File]::Exists($release) -or [IO.Directory]::Exists($release)){throw 'A reservation release transaction is pending.'}
        $archiveRoot=Join-Path $runs 'recovery-transactions'
        if(Test-Path -LiteralPath $archiveRoot){if((Get-Item -LiteralPath $archiveRoot -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unsafe recovery root.'}}
        else {[IO.Directory]::CreateDirectory($archiveRoot)|Out-Null}
        $dir=Join-Path $archiveRoot $reservationHash
        if(Test-Path -LiteralPath $dir){if((Get-Item -LiteralPath $dir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unsafe transaction.'}}
        else {[IO.Directory]::CreateDirectory($dir)|Out-Null}
        $archived=Join-Path $dir 'original-active-run.json';$copy=Join-Path $dir 'original-bytes-copy.json'
        $prepared=Join-Path $dir 'prepared.json';$commit=Join-Path $dir 'committed.json'
        if([IO.File]::Exists($commit)) {
            $c=Read-QaRecoveryJson $commit
            if($c.runId -cne $runId -or $c.reservationSha256 -cne $reservationHash -or $c.preparedSha256 -cne (Get-QaRecoveryHash $prepared) -or (Get-QaRecoveryHash $archived) -cne $reservationHash -or (Get-QaRecoveryHash $copy) -cne $reservationHash){throw 'Committed transaction mismatch.'}
            if([IO.File]::Exists($active) -and (Get-QaRecoveryHash $active) -ceq $reservationHash){throw 'Old reservation reappeared after commit.'}
            if([IO.File]::Exists($intent)) {
                $i=Read-QaRecoveryJson $intent
                if($i.runId -cne $runId -or $i.reservationSha256 -cne $reservationHash){throw 'Another recovery is pending.'}
                [IO.File]::Delete($intent)
            }
            return [pscustomobject]@{status='ALREADY_COMMITTED';runId=$runId;transaction=$dir}
        }
        if([IO.File]::Exists($intent)) {
            $i=Read-QaRecoveryJson $intent
            if($i.runId -cne $runId -or $i.reservationSha256 -cne $reservationHash){throw 'Another recovery is pending.'}
        } else {
            if(!(Test-Path -LiteralPath $active -PathType Leaf) -or (Get-QaRecoveryHash $active) -cne $reservationHash){throw 'Reservation hash mismatch.'}
            Write-QaRecoveryJson $intent ([ordered]@{schemaVersion=1;runId=$runId;reservationSha256=$reservationHash;createdUtc=[DateTime]::UtcNow.ToString('o')}) 'intent' $fault
            if($fault){& $fault 'after-intent'}
        }
        $source=if([IO.File]::Exists($active)){$active}else{$archived}
        if((Get-QaRecoveryHash $source) -cne $reservationHash){throw 'Reservation changed during recovery.'}
        $marker=Read-QaRecoveryJson $source
        if($marker.runId -cne $runId -or $marker.request.runId -cne $runId -or [int]$marker.pid -le 0 -or [long]$marker.startUtcTicks -le 0){throw 'Reservation identity incomplete.'}
        $request=Join-Path (Join-Path $runs $runId) 'request.json'
        [void](Get-QaRecoveryHash $request)
        $a=($marker.request|ConvertTo-Json -Depth 30 -Compress);$b=((Read-QaRecoveryJson $request)|ConvertTo-Json -Depth 30 -Compress)
        if($a -cne $b -or $marker.log -cne (Join-Path (Join-Path $runs $runId) 'player.log') -or $marker.request.logPath -cne $marker.log -or $marker.request.exe -cne $marker.exe){throw 'Request, executable, or log identity mismatch.'}
        $observed=& $observe $marker $observationContext
        if(!$observed -or !$observed.safe){throw 'Process or shared-resource safety not established.'}
        $historicalExit=if($null -ne $observed.historicalExitCode){$observed.historicalExitCode}else{'UNKNOWN'}
        $historicalRun=if($observed.historicalRunStatus){[string]$observed.historicalRunStatus}else{'NOT_RECORDED_IN_OBSERVATION'}
        $historicalForce=if($null -ne $observed.historicalForceTerminated){[bool]$observed.historicalForceTerminated}else{$null}
        $historicalVerdict=if($observed.originalPlayerVerdict){[string]$observed.originalPlayerVerdict}else{'NOT_RECORDED'}
        if(!(Test-Path -LiteralPath $copy)) {Write-QaRecoveryNewFile $copy ([IO.File]::ReadAllBytes($source)) 'copy' $fault}
        if((Get-QaRecoveryHash $copy) -cne $reservationHash){throw 'Preserved bytes differ.'}
        if(!(Test-Path -LiteralPath $prepared)) {
            Write-QaRecoveryJson $prepared ([ordered]@{schemaVersion=1;runId=$runId;reservationSha256=$reservationHash;requestSha256=(Get-QaRecoveryHash $request);preparedUtc=[DateTime]::UtcNow.ToString('o');observation=$observed;historicalExitCode=$historicalExit;historicalRunStatus=$historicalRun;historicalForceTerminated=$historicalForce;internalCleanup='UNVERIFIED';originalPlayerVerdict=$historicalVerdict;recoveryVerdict='INCONCLUSIVE';reason='Prior run no longer occupies execution resources; historical outcome unchanged.'}) 'prepared' $fault
        } else {
            $p=Read-QaRecoveryJson $prepared
            if($p.runId -cne $runId -or $p.reservationSha256 -cne $reservationHash -or $p.requestSha256 -cne (Get-QaRecoveryHash $request)){throw 'Prepared record mismatch.'}
        }
        if($fault){& $fault 'after-prepared'}
        $observedAgain=& $observe $marker $observationContext
        if(!$observedAgain -or !$observedAgain.safe){throw 'Safety changed before commit.'}
        if($observed.untouchedBatchAndRunEvidence -and (($observed.untouchedBatchAndRunEvidence|ConvertTo-Json -Depth 10 -Compress) -cne ($observedAgain.untouchedBatchAndRunEvidence|ConvertTo-Json -Depth 10 -Compress))){throw 'Previous run evidence changed during observation.'}
        if([IO.File]::Exists($active)) {
            if((Get-QaRecoveryHash $active) -cne $reservationHash -or [IO.File]::Exists($archived)){throw 'Active reservation or archive changed.'}
            [IO.File]::Move($active,$archived)
        } elseif((Get-QaRecoveryHash $archived) -cne $reservationHash) {throw 'Archived reservation mismatch.'}
        if($fault){& $fault 'after-move'}
        Write-QaRecoveryJson $commit ([ordered]@{schemaVersion=1;runId=$runId;reservationSha256=$reservationHash;preparedSha256=(Get-QaRecoveryHash $prepared);archivedSha256=(Get-QaRecoveryHash $archived);committedUtc=[DateTime]::UtcNow.ToString('o');finalObservation=$observedAgain;historicalExitCode=$historicalExit;historicalRunStatus=$historicalRun;historicalForceTerminated=$historicalForce;internalCleanup='UNVERIFIED';originalPlayerVerdict=$historicalVerdict;recoveryVerdict='INCONCLUSIVE';activeOccupancy='ENDED_BY_RECOVERY'}) 'commit' $fault
        if($fault){& $fault 'after-commit'}
        [IO.File]::Delete($intent)
        return [pscustomobject]@{status='COMMITTED';runId=$runId;transaction=$dir}
    } finally {if($ownLease){$lease.Dispose()}}
}
