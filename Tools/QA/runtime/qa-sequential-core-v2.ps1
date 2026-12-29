function Write-QaNewJson([string]$path,$value) {
    $bytes=[Text.UTF8Encoding]::new($false).GetBytes(($value|ConvertTo-Json -Depth 20))
    $stream=[IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
    try{$stream.Write($bytes,0,$bytes.Length);$stream.Flush($true)}finally{$stream.Dispose()}
}

# Durable operations are replayable only for exactly the same content. Never
# turn a conflicting pre-existing record into success or overwrite its bytes.
function Write-QaSameJson([string]$path,$value) {
    if([IO.Directory]::Exists($path)){throw 'Operational record is a directory.'}
    if([IO.File]::Exists($path)) {
        if((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Operational record reparse rejected.'}
        # Compare the exact deterministic serialization. Parsing ISO strings
        # into DateTime would change their precision on a retry.
        $expected=$value|ConvertTo-Json -Depth 20
        if([IO.File]::ReadAllText($path) -cne $expected){throw 'Operational record content conflict.'}
        return
    }
    Write-QaNewJson $path $value
}

# Freeze the final payload without JSON date coercion or shared mutable child
# dictionaries. Retries operate only on this snapshot, never on game actions.
function Copy-QaFinalizationValue($value) {
    if($null -eq $value){return $null}
    if($value -is [Collections.IDictionary]){
        $copy=[ordered]@{}
        foreach($key in $value.Keys){$copy[$key]=Copy-QaFinalizationValue $value[$key]}
        return $copy
    }
    if($value.GetType().FullName -ceq 'System.Management.Automation.PSCustomObject'){
        $copy=[ordered]@{}
        foreach($property in $value.PSObject.Properties){$copy[$property.Name]=Copy-QaFinalizationValue $property.Value}
        return $copy
    }
    if($value -is [Collections.IEnumerable] -and $value -isnot [string]){
        $copy=[Collections.Generic.List[object]]::new()
        foreach($item in $value){$copy.Add((Copy-QaFinalizationValue $item))}
        return ,$copy.ToArray()
    }
    return $value
}

function Invoke-QaBoundedFinalization([scriptblock]$operation,$snapshot,[string]$errorPath,[string]$scope) {
    $clock=[Diagnostics.Stopwatch]::StartNew();$failures=[Collections.Generic.List[object]]::new();$last=$null
    for($attempt=1;$attempt -le 3;$attempt++){
        try{$null=& $operation $snapshot;return}
        catch{
            $last=$_;$cause=$_.Exception
            while($cause.InnerException){$cause=$cause.InnerException}
            $failures.Add([ordered]@{attempt=$attempt;type=$cause.GetType().Name;reason=$cause.Message;elapsedMilliseconds=$clock.ElapsedMilliseconds})
            # Sharing/lock violations can be momentary. Content conflicts,
            # access denial and storage exhaustion need intervention, not loops.
            $code=$cause.HResult -band 0xffff
            if($cause -isnot [IO.IOException] -or $code -notin @(32,33) -or $attempt -ge 3 -or $clock.ElapsedMilliseconds -ge 1000){break}
            Start-Sleep -Milliseconds 50
        }
    }
    try{Write-QaSameJson $errorPath ([ordered]@{schemaVersion=1;scope=$scope;status='FINALIZATION_UNCONFIRMED';attempts=@($failures);sameSnapshotUsed=$true;elapsedMilliseconds=$clock.ElapsedMilliseconds})}
    catch{Write-Warning ('Finalization diagnostic unavailable: '+$_.Exception.GetType().Name)}
    throw $last
}

# Publish the PID only by replacing the exact pending reservation. A crash
# between Process.Start and publication still leaves PID 0 as unresolved.
function Set-QaStartedReservation([string]$path,[string]$expectedHash,$marker) {
    if(!(Test-Path -LiteralPath $path -PathType Leaf) -or
       ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
       (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() -cne $expectedHash){throw 'Pending reservation changed.'}
    $old=Get-Content -LiteralPath $path -Raw|ConvertFrom-Json
    if($old.runId -cne $marker.runId -or $old.request.runId -cne $marker.runId -or
       [int]$old.pid -ne 0 -or [int]$marker.pid -le 0 -or [long]$marker.startUtcTicks -le 0){throw 'Pending reservation identity mismatch.'}
    $tmp=Join-Path (Split-Path -Parent $path) ('.started-'+[guid]::NewGuid().ToString('N')+'.tmp')
    Write-QaNewJson $tmp $marker
    if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() -cne $expectedHash){throw 'Pending reservation changed before publish.'}
    [IO.File]::Replace($tmp,$path,[System.Management.Automation.Language.NullString]::Value)
}

function Get-QaBatchSeeds([int]$count,[long]$seed,[int]$seconds,[string]$mode,[bool]$tutorialExtended=$false,[bool]$configured=$false) {
    $maxSeconds=if($tutorialExtended -and !$configured){660}else{3600}
    if($count -lt 1 -or $count -gt 100 -or $seconds -lt $(if($configured){1}else{30}) -or $seconds -gt $maxSeconds -or
       ($configured -and ($count -gt 10 -or [long]$count*$seconds -gt 3600)) -or
       $seed -lt 1 -or $seed -gt [int]::MaxValue -or
       $mode -cnotin @('fixed','increment')) { throw 'Invalid batch count, duration, seed or seed mode.' }
    $last=$seed + $(if($mode -ceq 'increment'){$count-1}else{0})
    if($last -gt [int]::MaxValue){throw 'Batch seed would exceed Int32.'}
    return @(for($i=0;$i -lt $count;$i++){[int]($seed + $(if($mode -ceq 'increment'){$i}else{0}))})
}

# Explicit experimental scenario; never infer tutorial completion from a
# configured duration or an exit code. Old callers keep the skip defaults.
function Get-QaSlotPlan($loadSlot,$saveSlot,[int]$count,[string]$tutorialMode,[int]$stopAfter=0,[int]$watchdogDelay=0) {
    if (($loadSlot -isnot [int] -and $loadSlot -isnot [long]) -or ($saveSlot -isnot [int] -and $saveSlot -isnot [long]) -or
        $loadSlot -lt 0 -or $loadSlot -gt 3 -or $saveSlot -lt 0 -or $saveSlot -gt 3) { throw 'Slot numbers must be integers from 0 to 3.' }
    $hasSlot=$loadSlot -ne 0 -or $saveSlot -ne 0
    if ($hasSlot -and ($count -ne 1 -or $tutorialMode -cne 'skip' -or $stopAfter -ne 0 -or $watchdogDelay -ne 0)) {
        throw 'Slots require one normal skip-mode run without diagnostic timers.'
    }
    return [ordered]@{loadSlot=[int]$loadSlot;saveSlot=[int]$saveSlot;profile=$(if($hasSlot){'SLOT_PROFILE'}else{'fresh-temporary-no-slots'})}
}

function Get-QaTutorialPlan([string]$tutorialMode,[int]$count,[int]$seconds,[int]$stopAfter,[string]$goal,[string]$policy,[int]$watchdogTestAfterStage1Seconds=0,[int]$loadSlot=0,[int]$saveSlot=0,[bool]$configured=$false) {
    if($tutorialMode -cnotin @('skip','observe-complete')){throw 'Tutorial mode not supported.'}
    $slot=Get-QaSlotPlan $loadSlot $saveSlot $count $tutorialMode $stopAfter $watchdogTestAfterStage1Seconds
    $operationsComparison=$policy -ceq 'operations' -and $count -eq 1 -and $seconds -eq 600 -and $stopAfter -eq 0 -and $watchdogTestAfterStage1Seconds -eq 0
    if(!$configured -and $tutorialMode -ceq 'observe-complete' -and ($goal -cne 'TABLE01_02' -or ($policy -cne 'goal' -and !$operationsComparison))){
        throw 'Tutorial growth observation supports only the scoped table02 goal policy.'
    }
    if($stopAfter -ne 0){
        $post600=$tutorialMode -ceq 'observe-complete' -and $count -eq 1 -and $seconds -eq 660 -and
            $stopAfter -ge 605 -and $stopAfter -lt $seconds
        $short=$tutorialMode -ceq 'skip' -and $count -eq 1 -and $seconds -eq 60 -and
            $stopAfter -ge 35 -and $stopAfter -lt $seconds -and $goal -ceq 'TABLE01_02' -and $policy -ceq 'goal'
        if(!$post600 -and !$short){
            throw 'Planned stop is restricted to one 60-second fresh skip run after 35 seconds or one scoped 660-second tutorial run after 605 seconds.'
        }
    }
    if($watchdogTestAfterStage1Seconds -ne 0 -and
       ($tutorialMode -cne 'skip' -or $count -ne 1 -or $seconds -ne 60 -or $stopAfter -ne 0 -or
        $goal -cne 'TABLE01_02' -or $policy -cne 'goal' -or $watchdogTestAfterStage1Seconds -lt 5 -or $watchdogTestAfterStage1Seconds -gt 30)){
        throw 'Watchdog test requires one fresh 60-second skip run and a 5-30 second delay after Stage1 start.'
    }
    $preparation=if($tutorialMode -ceq 'observe-complete'){300}else{0}
    $grace=if($tutorialMode -ceq 'observe-complete'){120}else{180}
    return [ordered]@{tutorialMode=$tutorialMode;growthSeconds=$seconds;plannedStopAfterSeconds=$stopAfter;
        preparationLimitSeconds=$preparation;startupAndExitAllowanceSeconds=$grace;
        watchdogTestAfterStage1Seconds=$watchdogTestAfterStage1Seconds;
        watchdogSeconds=$preparation+$seconds+$grace;profile=$slot.profile;loadSlot=$slot.loadSlot;saveSlot=$slot.saveSlot}
}

function Test-QaStage1Started([string]$path,[string]$runId) {
    if($runId -cnotmatch '^(?!0{32}$)[a-f0-9]{32}$'){throw 'Invalid Stage1 evidence run ID.'}
    if(![IO.File]::Exists($path)){return $false}
    if((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Stage1 log reparse rejected.'}
    try {
        $stream=[IO.File]::Open($path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::ReadWrite)
        try {
            if($stream.Length -gt 8MB){throw 'Stage1 test log exceeds bounded read limit.'}
            $reader=[IO.StreamReader]::new($stream,[Text.Encoding]::UTF8,$true,4096,$true)
            try {$contents=$reader.ReadToEnd()} finally {$reader.Dispose()}
        } finally {$stream.Dispose()}
    } catch [IO.IOException] {return $false}
    $exact='(?m)^AP01_STAGE1_AUTOPLAY_STARTED '+[regex]::Escape($runId)+'\r?\n'
    return [regex]::IsMatch($contents,$exact)
}

function Assert-QaWatchdogGrace([long]$elapsedMilliseconds,[long]$targetMilliseconds=15000) {
    if($targetMilliseconds -lt 15000 -or $elapsedMilliseconds -lt $targetMilliseconds){
        throw 'Monotonic grace period not completed.'
    }
}

# Startup and cooperative Stop are different intervals. A signal is durable
# immediately, but a Player cannot receive it before its bootstrap is ready.
# Only new Players declaring this contract use the readiness record; old builds
# keep the previous bounded Stop contract rather than gaining assumed evidence.
function Test-QaStopReceiverCapability([string]$assemblyPath) {
    $assembly=[Mono.Cecil.AssemblyDefinition]::ReadAssembly($assemblyPath)
    try {
        $boot=@($assembly.MainModule.Types|Where-Object Name -ceq 'AP01PlayerBootstrap')
        if($boot.Count -ne 1){return $false}
        $literals=@($boot[0].Methods|Where-Object HasBody|ForEach-Object {$_.Body.Instructions}|Where-Object {$_.OpCode.Code -ceq [Mono.Cecil.Cil.Code]::Ldstr}|ForEach-Object {[string]$_.Operand})
        return 'stop-receiver-ready.json' -cin $literals
    } finally {$assembly.Dispose()}
}

function Test-QaStopReceiverReady([string]$runDirectory,[string]$runId) {
    $path=Join-Path $runDirectory 'stop-receiver-ready.json'
    if([IO.Directory]::Exists($path)){throw 'Stop receiver readiness is not a file.'}
    if(![IO.File]::Exists($path)){return $false}
    $item=Get-Item -LiteralPath $path -Force
    if(($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $item.Length -gt 4096){throw 'Invalid Stop receiver readiness file.'}
    try {$value=[IO.File]::ReadAllText($path)|ConvertFrom-Json -DateKind String}
    catch {return $false} # The tiny CreateNew record may still be flushing.
    $names=@($value.psobject.Properties.Name)
    $stamp=[DateTime]::MinValue
    if($names.Count -ne 5 -or @('schemaVersion','runId','phase','stopPollingReady','observedUtc'|Where-Object {$_ -cnotin $names}).Count -ne 0 -or
       ($value.schemaVersion -isnot [int] -and $value.schemaVersion -isnot [long]) -or $value.schemaVersion -ne 1 -or $value.runId -cne $runId -or $value.phase -cne 'PREPARATION' -or
       $value.stopPollingReady -isnot [bool] -or !$value.stopPollingReady -or
       ![DateTime]::TryParse([string]$value.observedUtc,[Globalization.CultureInfo]::InvariantCulture,[Globalization.DateTimeStyles]::RoundtripKind,[ref]$stamp) -or
       $stamp.Kind -ne [DateTimeKind]::Utc){throw 'Stop receiver readiness identity or phase mismatch.'}
    return $true
}

function Get-QaStopWaitPhase([bool]$readyRequired,[bool]$receiverReady,[long]$processElapsedMs,[long]$startupLimitMs,[long]$overallLimitMs,[long]$publishedElapsedMs,[long]$receiverGraceMs) {
    if($processElapsedMs -lt 0 -or $publishedElapsedMs -lt 0 -or $startupLimitMs -le 0 -or $overallLimitMs -le 0){throw 'Invalid Stop wait intervals.'}
    if($readyRequired -and !$receiverReady){
        if($publishedElapsedMs -ge 15000 -and ($processElapsedMs -ge $startupLimitMs -or $processElapsedMs -ge $overallLimitMs)){return 'STARTUP_LIMIT_REACHED'}
        return 'WAITING_FOR_STOP_RECEIVER'
    }
    if($receiverGraceMs -ge 15000){return 'STOP_GRACE_EXPIRED'}
    return 'COOPERATIVE_STOP_GRACE'
}

function Write-QaWatchdogGraceEvidence([string]$path,[string]$runId,$identity,[string]$stopHash,[DateTime]$stopPublishedUtc,[long]$elapsedMilliseconds) {
    Assert-QaWatchdogGrace $elapsedMilliseconds 15000
    if($runId -cnotmatch '^(?!0{32}$)[a-f0-9]{32}$' -or $identity.pid -le 0 -or
       $identity.startUtcTicks -le 0 -or [string]::IsNullOrEmpty($identity.exe) -or
       $identity.exeHash -cnotmatch '^[a-f0-9]{64}$' -or $stopHash -cnotmatch '^[a-f0-9]{64}$' -or
       $stopPublishedUtc.Kind -ne [DateTimeKind]::Utc){throw 'Incomplete grace evidence identity.'}
    $completedUtc=[DateTime]::UtcNow
    if($completedUtc -lt $stopPublishedUtc){throw 'Wall clock moved backwards; grace evidence cannot be ordered.'}
    Write-QaNewJson $path ([ordered]@{schemaVersion=1;runId=$runId;pid=$identity.pid;
        startUtcTicks=$identity.startUtcTicks;exe=$identity.exe;exeHash=$identity.exeHash;
        identitySource=$identity.identitySource;commandLineVerification=$identity.commandLineVerification;
        stopRequestSha256=$stopHash;stopPublishedUtc=$stopPublishedUtc.ToString('o');
        graceCompletedUtc=$completedUtc.ToString('o');targetGraceMilliseconds=15000;
        monotonicElapsedMilliseconds=$elapsedMilliseconds})
    return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Get-QaPsychologyOptions($s) {
    $names=@('psychologyMode','psychologyScenario','psychologyRiskMode')
    $present=@($names|Where-Object {if($s -is [Collections.IDictionary]){$s.Contains($_)}else{$null -ne $s.psobject.Properties[$_]}}).Count
    if($present -ne 0 -and $present -ne 3){throw 'Partial runtime psychology settings are not accepted.'}
    $mode=if($null -eq $s.psobject.Properties['psychologyMode']){'off'}else{[string]$s.psychologyMode}
    $scenario=if($null -eq $s.psobject.Properties['psychologyScenario']){'base'}else{[string]$s.psychologyScenario}
    $risk=if($null -eq $s.psobject.Properties['psychologyRiskMode']){'continue'}else{[string]$s.psychologyRiskMode}
    if($s -is [Collections.IDictionary]){
        $mode=if($s.Contains('psychologyMode')){[string]$s.psychologyMode}else{'off'}
        $scenario=if($s.Contains('psychologyScenario')){[string]$s.psychologyScenario}else{'base'}
        $risk=if($s.Contains('psychologyRiskMode')){[string]$s.psychologyRiskMode}else{'continue'}
    }
    if($mode -cnotin @('off','on') -or $scenario -cnotin @('base','conservative','positive') -or $risk -cnotin @('continue','stop-at-threshold')){
        throw 'Unsupported runtime psychology settings.'
    }
    if(($mode -ceq 'on' -or $scenario -cne 'base' -or $risk -cne 'continue') -and
       $s.policyId -cnotin @('persona-efficient','persona-random-buy','persona-saver','persona-spender','persona-collector','persona-staff','persona-active','persona-relaxed','persona-explorer','persona-stress')){
        throw 'Runtime psychology requires an explicit supported persona, without fallback.'
    }
    return [ordered]@{mode=$mode;scenario=$scenario;riskMode=$risk}
}

function Get-QaIntroSkipOption($s) {
    $present=if($s -is [Collections.IDictionary]){$s.Contains('skipIntro')}else{$null -ne $s.psobject.Properties['skipIntro']}
    if(!$present){return $null} # Legacy requests preserve their original intro behavior and arguments.
    if($s.skipIntro -isnot [bool]){throw 'Per-run intro skip must be an explicit Boolean.'}
    return [bool]$s.skipIntro
}

function Get-QaTestPurchaseOptions($s) {
    $value=$s.testPurchaseOptions
    if($null -eq $value){return $null} # Retained requests do not acquire a current payment setting.
    $names=@('version','enabled','budgetKrw','budgetUnit','trigger','packageSelection','allowedSpends','minimumGold','diamondReserve')
    $keys=if($value -is [Collections.IDictionary]){@($value.Keys)}else{@($value.psobject.Properties.Name)}
    if($keys.Count -ne 9 -or @($names|Where-Object {$_ -cnotin $keys}).Count -ne 0 -or $value.version -ne 1 -or
       ($value.version -isnot [int] -and $value.version -isnot [long]) -or $value.enabled -isnot [bool] -or
       $value.budgetUnit -cne 'PER_RUN' -or $value.trigger -cne 'WHEN_SUPPORTED_SPEND_BLOCKED' -or
       $value.packageSelection -cne 'MINIMUM_COST_TO_COVER_NEED'){throw 'Invalid local test-purchase contract.'}
    foreach($key in @('budgetKrw','minimumGold','diamondReserve')){
        $v=$value.$key
        if(($v -isnot [int] -and $v -isnot [long]) -or $v -lt 0 -or $v -gt 1000000000){throw 'Virtual budget/reserve outside the bounded integer range.'}
    }
    $scope=@($value.allowedSpends);$allowed=@('GOLD_EXCHANGE','STAFF_GACHA','VIP_FURNITURE')
    if($value.allowedSpends -isnot [Array] -or $scope.Count -lt 1 -or $scope.Count -gt 3 -or @($scope|Select-Object -Unique).Count -ne $scope.Count -or
       @($scope|Where-Object {$_ -isnot [string] -or $_ -cnotin $allowed}).Count -ne 0 -or (!$value.enabled -and $value.budgetKrw -ne 0)){
        throw 'Invalid purchase spend scope or disabled budget.'
    }
    return [ordered]@{version=1;enabled=[bool]$value.enabled;budgetKrw=[long]$value.budgetKrw;budgetUnit='PER_RUN';
        trigger='WHEN_SUPPORTED_SPEND_BLOCKED';packageSelection='MINIMUM_COST_TO_COVER_NEED';
        allowedSpends=@($allowed|Where-Object {$_ -cin $scope});minimumGold=[long]$value.minimumGold;diamondReserve=[long]$value.diamondReserve}
}

function Get-QaSettingsSnapshot($s) {
    $p=Get-QaTestPurchaseOptions $s
    return [ordered]@{policyId=$s.policyId;seed=$s.seed;tutorialMode=$s.tutorialMode;skipIntro=$s.skipIntro;
        terminationConditions=(Get-QaTerminationConditions $s);psychologyMode=$s.psychologyMode;soundEnabled=$s.soundEnabled;
        uiObservationEnabled=$s.uiObservationEnabled;executionPurpose=$s.executionPurpose;loadSlot=$s.loadSlot;saveSlot=$s.saveSlot;
        testPurchaseEnabled=$(if($null -eq $p){$null}else{$p.enabled});budgetKrw=$(if($null -eq $p){$null}else{$p.budgetKrw});
        budgetUnit=$(if($null -eq $p){$null}else{$p.budgetUnit})}
}

function Assert-QaTestPurchasePlanMatches($actual,$expected) {
    $a=Get-QaTestPurchaseOptions $actual;$b=Get-QaTestPurchaseOptions $expected
    if(($null -eq $a) -ne ($null -eq $b) -or ($null -ne $a -and ($a|ConvertTo-Json -Depth 10 -Compress) -cne ($b|ConvertTo-Json -Depth 10 -Compress))){throw 'Test-purchase settings differ from immutable request.'}
}

function Assert-QaTestPurchaseCapability([string]$assemblyPath) {
    $assembly=[Mono.Cecil.AssemblyDefinition]::ReadAssembly($assemblyPath)
    try {
        $types=$assembly.MainModule.Types
        foreach($name in @('AP01PlayerTestPayments','AP01PlayerDecisionEvidence','AP01QaRunSettings')){
            if(@($types|Where-Object Name -ceq $name).Count -ne 1){throw 'Selected build does not support payment/evaluation evidence.'}
        }
        $boot=@($types|Where-Object Name -ceq 'AP01PlayerBootstrap')
        $literals=@($boot.Methods|Where-Object HasBody|ForEach-Object {$_.Body.Instructions}|Where-Object {$_.OpCode.Code -ceq [Mono.Cecil.Cil.Code]::Ldstr}|ForEach-Object {[string]$_.Operand})
        if('-qaTestPurchaseJson' -cnotin $literals){throw 'Build does not parse test-purchase options.'}
    } finally {$assembly.Dispose()}
}

function Get-QaUiObservationOptions($s) {
    $names=@('executionPurpose','uiObservationEnabled','uiDiagnostic')
    $present=@($names|Where-Object {if($s -is [Collections.IDictionary]){$s.Contains($_)}else{$null -ne $s.psobject.Properties[$_]}}).Count
    if($present -eq 0){return $null} # Old requests do not acquire new settings.
    if($present -ne 3 -or $s.executionPurpose -cnotin @('NORMAL_PLAY','UI_FOCUS','DIAGNOSTIC') -or
       $s.uiObservationEnabled -isnot [bool] -or $s.uiDiagnostic -isnot [bool]){throw 'Incomplete or invalid UI observation options.'}
    if($s.uiDiagnostic -and ($s.executionPurpose -cne 'DIAGNOSTIC' -or !$s.uiObservationEnabled -or $s.loadSlot -ne 0 -or $s.saveSlot -ne 0 -or $s.psychologyMode -cne 'off')){throw 'UI diagnostic requires its explicit temporary-profile OFF scope.'}
    return [ordered]@{executionPurpose=$s.executionPurpose;uiObservationEnabled=$s.uiObservationEnabled;uiDiagnostic=$s.uiDiagnostic}
}

function Assert-QaUiObservationPlanMatches($actual,$expected) {
    $a=Get-QaUiObservationOptions $actual;$b=Get-QaUiObservationOptions $expected
    if(($null -eq $a) -ne ($null -eq $b) -or ($null -ne $a -and ($a|ConvertTo-Json -Compress) -cne ($b|ConvertTo-Json -Compress))){throw 'UI observation settings differ from immutable request.'}
}

function Get-QaTerminationConditions($s) {
    $intro=Get-QaIntroSkipOption $s
    $value=$s.terminationConditions
    if($null -eq $value){
        $partial=if($s -is [Collections.IDictionary]){$s.Contains('soundEnabled') -or $s.Contains('randomConfigurationSeed')}else{$null -ne $s.psobject.Properties['soundEnabled'] -or $null -ne $s.psobject.Properties['randomConfigurationSeed']}
        if($partial -or $null -ne $intro){throw 'Per-run options without termination conditions are not a legacy request.'}
        return $null
    }
    $names=@('schemaVersion','combination','timeSeconds','purchaseId','customerCount','goldBasis','goldAmount','maxObservationSeconds')
    $properties=if($value -is [Collections.IDictionary]){@($value.Keys)}else{@($value.psobject.Properties.Name)}
    if($properties.Count -ne $names.Count -or @($names|Where-Object {$_ -cnotin $properties}).Count -ne 0 -or
       $value.schemaVersion -isnot [ValueType] -or $value.schemaVersion -ne 1 -or $value.combination -cne 'OR'){throw 'Termination schema or OR rule invalid.'}
    foreach($name in @('schemaVersion','timeSeconds','customerCount','goldAmount','maxObservationSeconds')){
        $item=if($value -is [Collections.IDictionary]){$value[$name]}else{$value.psobject.Properties[$name].Value}
        if($item -isnot [int] -and $item -isnot [long]){throw 'Termination numbers must be integers.'}
    }
    if($value.maxObservationSeconds -lt 1 -or $value.maxObservationSeconds -gt 3600 -or $value.maxObservationSeconds -ne $s.seconds -or
       $value.timeSeconds -lt 0 -or $value.timeSeconds -gt $value.maxObservationSeconds -or $value.customerCount -lt 0 -or $value.customerCount -gt 10000 -or
       $value.goldAmount -lt 0 -or $value.goldAmount -gt 1000000000 -or $value.purchaseId -isnot [string] -or
       ($value.purchaseId -ne '' -and $value.purchaseId -cnotmatch '^[A-Z][A-Z0-9_]{0,63}$') -or
       $value.goldBasis -cnotin @('business-income','current-balance') -or
       ($value.timeSeconds -eq 0 -and $value.purchaseId -eq '' -and $value.customerCount -eq 0 -and $value.goldAmount -eq 0)){
        throw 'Termination targets are missing, invalid or differ from the observation budget.'
    }
    if($s.soundEnabled -isnot [bool] -or $s.randomConfigurationSeed -isnot [string] -or
       ($s.randomConfigurationSeed -ne '' -and ($s.randomConfigurationSeed -cnotmatch '^[1-9][0-9]{0,9}$' -or [long]$s.randomConfigurationSeed -gt [int]::MaxValue))){throw 'Per-run sound or random-configuration seed invalid.'}
    return [ordered]@{schemaVersion=1;combination='OR';timeSeconds=[int]$value.timeSeconds;purchaseId=[string]$value.purchaseId;
        customerCount=[int]$value.customerCount;goldBasis=[string]$value.goldBasis;goldAmount=[long]$value.goldAmount;maxObservationSeconds=[int]$value.maxObservationSeconds}
}

function Assert-QaTerminationPlanMatches($actual,$expected) {
    $a=Get-QaTerminationConditions $actual;$b=Get-QaTerminationConditions $expected
    $actualIntro=Get-QaIntroSkipOption $actual;$expectedIntro=Get-QaIntroSkipOption $expected
    if(($null -eq $actualIntro) -ne ($null -eq $expectedIntro) -or $actualIntro -cne $expectedIntro){throw 'Intro skip differs from immutable request.'}
    if(($null -eq $a) -ne ($null -eq $b)){throw 'Termination conditions missing from one bound plan.'}
    if($null -ne $a -and (($a|ConvertTo-Json -Compress) -cne ($b|ConvertTo-Json -Compress) -or
        $actual.soundEnabled -cne $expected.soundEnabled -or $actual.randomConfigurationSeed -cne $expected.randomConfigurationSeed)){
        throw 'Termination, per-run sound or random-configuration seed differs from immutable request.'
    }
}

function Assert-QaTerminationCapability([string]$assemblyPath) {
    $assembly=[Mono.Cecil.AssemblyDefinition]::ReadAssembly($assemblyPath)
    try{
        $types=$assembly.MainModule.Types;$boot=@($types|Where-Object Name -ceq 'AP01PlayerBootstrap');$writer=@($types|Where-Object Name -ceq 'AP01PlayerRunReport')
        if($boot.Count -ne 1 -or $writer.Count -ne 1 -or @($types|Where-Object Name -ceq 'AP01TerminationConditions').Count -ne 1){throw 'Build has no explicit termination capability.'}
        $literals=@($boot[0].Methods|Where-Object HasBody|ForEach-Object {$_.Body.Instructions}|Where-Object {$_.OpCode.Code -ceq [Mono.Cecil.Cil.Code]::Ldstr}|ForEach-Object {[string]$_.Operand})
        foreach($flag in @('-qaTerminationJson','-qaSoundEnabled','-qaRandomConfigurationSeed')){if($flag -cnotin $literals){throw 'Build does not parse a required configured-run argument.'}}
        $emit=@($writer[0].Methods|Where-Object {$_.Name -ceq 'Emit' -and $_.HasBody})
        if($emit.Count -ne 1){throw 'Build has no unique actual report emitter.'}
        $reportKeys=@($emit[0].Body.Instructions|Where-Object {$_.OpCode.Code -ceq [Mono.Cecil.Cil.Code]::Ldstr}|ForEach-Object {[string]$_.Operand})
        foreach($field in @('termination','soundEnabled','randomConfigurationSeed')){if($field -cnotin $reportKeys){throw 'Build does not emit a configured-run setting.'}}
        if(@($emit[0].Body.Instructions|Where-Object {$_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.DeclaringType.Name -ceq 'AP01TerminationConditions' -and $_.Operand.Name -ceq 'Snapshot'}).Count -ne 1){throw 'Report emitter does not capture the actual termination snapshot.'}
    }finally{$assembly.Dispose()}
}

function Assert-QaIntroSkipCapability([string]$assemblyPath) {
    Assert-QaTerminationCapability $assemblyPath
    $assembly=[Mono.Cecil.AssemblyDefinition]::ReadAssembly($assemblyPath)
    try{
        $boot=@($assembly.MainModule.Types|Where-Object Name -ceq 'AP01PlayerBootstrap')
        $writer=@($assembly.MainModule.Types|Where-Object Name -ceq 'AP01PlayerRunReport')
        $literals=@($boot[0].Methods|Where-Object HasBody|ForEach-Object {$_.Body.Instructions}|Where-Object {$_.OpCode.Code -ceq [Mono.Cecil.Cil.Code]::Ldstr}|ForEach-Object {[string]$_.Operand})
        if('-qaSkipIntro' -cnotin $literals){throw 'Build does not parse the independent intro skip setting.'}
        $emit=@($writer[0].Methods|Where-Object {$_.Name -ceq 'Emit' -and $_.HasBody})
        $reportKeys=@($emit[0].Body.Instructions|Where-Object {$_.OpCode.Code -ceq [Mono.Cecil.Cil.Code]::Ldstr}|ForEach-Object {[string]$_.Operand})
        foreach($field in @('actualSettings','skipIntro')){if($field -cnotin $reportKeys){throw 'Build does not emit the applied intro skip setting.'}}
    }finally{$assembly.Dispose()}
}

function Get-QaPlayerArguments($s) {
    if($s.runId -cnotmatch '^(?!0{32}$)[a-f0-9]{32}$' -or $s.tutorialMode -cnotin @('skip','observe-complete')){
        throw 'Invalid Player argument identity or tutorial mode.'
    }
    # Older recorded plans predate both fields; never accept only one missing.
    $load=$s.loadSlot; $save=$s.saveSlot
    if($null -eq $load -and $null -eq $save){$load=0;$save=0}
    $slot=Get-QaSlotPlan $load $save 1 $s.tutorialMode $s.plannedStopAfterSeconds $s.watchdogTestAfterStage1Seconds
    $termination=Get-QaTerminationConditions $s
    $configured=$null -ne $termination
    if($s.profile -cne $slot.profile){throw 'Slot profile and Player arguments differ.'}
    $boundedControlled=$s.recordKind -ceq 'CONTROLLED_QA' -and $s.requestRunCount -eq 1 -and $s.seconds -ge 30 -and $s.seconds -le 240 -and
        $s.goalId -ceq 'TABLE01_02' -and $s.tutorialMode -ceq 'skip' -and $slot.loadSlot -eq 0 -and $slot.saveSlot -eq 0 -and
        $s.plannedStopAfterSeconds -eq 0 -and $s.watchdogTestAfterStage1Seconds -eq 0 -and
        (($s.runtimeDiagnostic -cin @('business-stall','growth-stall','model-end') -and !$s.chipDiagnosticInput) -or
         (($null -eq $s.runtimeDiagnostic -or $s.runtimeDiagnostic -ceq 'none') -and $s.chipDiagnosticInput -cmatch '^[A-Za-z0-9_.-]+\.json$' -and $s.chipDiagnosticSha256 -cmatch '^[a-f0-9]{64}$'))
    $argsList=[Collections.Generic.List[string]]::new()
    foreach($v in @('-logFile',$s.logPath,'-qaRunId',$s.runId,'-qaBuildSha256',$s.buildHash,
        '-qaContentSha256',$s.manifestHash,'-qaSeed',"$($s.seed)",'-qaSeconds',"$($s.seconds)",
        '-qaGoalId',$s.goalId,'-qaPolicy',$s.policyId)){ $argsList.Add([string]$v) }
    $ui=Get-QaUiObservationOptions $s
    if($null -ne $ui){
        foreach($v in @('-qaExecutionPurpose',$ui.executionPurpose,'-qaUiObservation',([string]$ui.uiObservationEnabled).ToLowerInvariant(),'-qaUiDiagnostic',([string]$ui.uiDiagnostic).ToLowerInvariant())){$argsList.Add([string]$v)}
    }
    $purchase=Get-QaTestPurchaseOptions $s
    if($null -ne $purchase){$argsList.Add('-qaTestPurchaseJson');$argsList.Add(($purchase|ConvertTo-Json -Depth 10 -Compress))}
    if($s.commerceDiagnostic -and $s.commerceDiagnostic -cne 'none'){
        if($s.commerceDiagnostic -cnotin @('all-spends','restore') -or $s.requestRunCount -ne 1 -or $s.recordKind -cne 'CONTROLLED_QA' -or
           $s.executionPurpose -cne 'DIAGNOSTIC' -or $s.uiDiagnostic -or $s.tutorialMode -cne 'skip' -or $s.psychologyMode -cne 'off' -or
           $null -eq $purchase -or $s.runtimeDiagnostic -cne 'none' -or $s.chipDiagnosticInput -or $configured -or
           ($s.commerceDiagnostic -ceq 'all-spends' -and (!$purchase.enabled -or $purchase.budgetKrw -ne 11000)) -or
           ($s.commerceDiagnostic -ceq 'restore' -and ($purchase.enabled -or $purchase.budgetKrw -ne 0)) -or
           $s.seconds -ne 60 -or !$s.verificationSlotScope -or
           ($s.commerceDiagnostic -ceq 'all-spends' -and ($slot.loadSlot -ne 0 -or $slot.saveSlot -ne 1)) -or
           ($s.commerceDiagnostic -ceq 'restore' -and ($slot.loadSlot -ne 1 -or $slot.saveSlot -ne 0))){throw 'Commerce diagnostic requires its exact owned verification plan.'}
        foreach($v in @('-qaCommerceDiagnostic',$s.commerceDiagnostic,'-qaCommerceDiagnosticRunId',$s.runId)){$argsList.Add([string]$v)}
    }
    $reviewedPersonaIds=@('persona-efficient','persona-random-buy','persona-saver','persona-spender','persona-collector','persona-staff','persona-active','persona-relaxed','persona-explorer','persona-stress')
    if($s.policyId -ilike 'persona-*' -and $s.policyId -cnotin $reviewedPersonaIds){throw 'Unreviewed or differently cased persona.'}
    if($s.policyId -cin $reviewedPersonaIds){
        if((!$configured -and $s.seconds -notin @(60,600) -and !$boundedControlled) -or $s.goalId -cne 'TABLE01_02' -or ($s.seed -isnot [int] -and $s.seed -isnot [long]) -or $s.seed -lt 1 -or $s.seed -gt [int]::MaxValue -or
           (!$configured -and $s.tutorialMode -cne 'skip') -or !(($slot.loadSlot -eq 0 -and $slot.saveSlot -eq 0) -or ($slot.loadSlot -eq 0 -and $slot.saveSlot -ge 1 -and $slot.saveSlot -le 3) -or ($slot.loadSlot -ge 1 -and $slot.loadSlot -le 3 -and ($slot.saveSlot -eq 0 -or $slot.saveSlot -eq $slot.loadSlot))) -or
           $s.plannedStopAfterSeconds -ne 0 -or $s.watchdogTestAfterStage1Seconds -ne 0){
            throw 'Experimental persona requires the bounded 60- or 600-second QA plan and scoped slot conditions.'
        }
        $argsList.Add('-qaExperimentalActionsRunId'); $argsList.Add([string]$s.runId)
    }
    if($configured){
        if($boundedControlled -or $s.recordKind -cne 'OBSERVED_QA' -or $s.verificationSlotScope -or $s.runtimeDiagnostic -cne 'none' -or $s.chipDiagnosticInput){throw 'Configured conditions may not broaden a controlled diagnostic.'}
        foreach($v in @('-qaTerminationJson',($termination|ConvertTo-Json -Compress),'-qaSoundEnabled',([string]$s.soundEnabled).ToLowerInvariant())){$argsList.Add([string]$v)}
        if($s.randomConfigurationSeed -ne ''){$argsList.Add('-qaRandomConfigurationSeed');$argsList.Add([string]$s.randomConfigurationSeed)}
        $intro=Get-QaIntroSkipOption $s
        if($null -ne $intro){$argsList.Add('-qaSkipIntro');$argsList.Add(([string]$intro).ToLowerInvariant())}
    }
    $model=Get-QaPsychologyOptions $s
    # Default OFF retains arguments understood by previous QA builds. New builds
    # still record their per-run OFF model; non-default settings never fall back.
    if($model.mode -ceq 'on' -or $model.scenario -cne 'base' -or $model.riskMode -cne 'continue'){
        foreach($v in @('-qaPsychologyMode',$model.mode,'-qaPsychologyScenario',$model.scenario,'-qaPsychologyRiskMode',$model.riskMode)){$argsList.Add([string]$v)}
    }
    if($s.tutorialMode -ceq 'observe-complete'){ $argsList.Add('-qaTutorialMode'); $argsList.Add($s.tutorialMode) }
    if($slot.loadSlot -ne 0){$argsList.Add('-qaLoadSlot');$argsList.Add("$($slot.loadSlot)")}
    if($slot.saveSlot -ne 0){$argsList.Add('-qaSaveSlot');$argsList.Add("$($slot.saveSlot)")}
    if($s.plannedStopAfterSeconds -gt 0){
        $post600=$s.tutorialMode -ceq 'observe-complete' -and $s.seconds -eq 660 -and
            $s.plannedStopAfterSeconds -ge 605 -and $s.plannedStopAfterSeconds -lt $s.seconds
        $short=$s.tutorialMode -ceq 'skip' -and $s.seconds -eq 60 -and
            $s.plannedStopAfterSeconds -ge 35 -and $s.plannedStopAfterSeconds -lt $s.seconds -and
            $s.goalId -ceq 'TABLE01_02' -and $s.policyId -ceq 'goal'
        if(!$post600 -and !$short){
            throw 'Invalid Player planned-stop request.'
        }
        foreach($v in @('-qaStopRunId',$s.runId,'-qaStopAfterSeconds',"$($s.plannedStopAfterSeconds)")){$argsList.Add([string]$v)}
    }
    $diagnostic=if($s.runtimeDiagnostic){[string]$s.runtimeDiagnostic}else{'none'}
    if($diagnostic -cne 'none'){
        if($diagnostic -cnotin @('business-stall','growth-stall','model-end') -or $s.recordKind -cne 'CONTROLLED_QA' -or $s.seconds -gt 240 -or
           $slot.loadSlot -ne 0 -or $slot.saveSlot -ne 0 -or $s.tutorialMode -cne 'skip' -or $s.chipDiagnosticInput){throw 'Controlled runtime diagnostic plan invalid.'}
        foreach($v in @('-qaRuntimeDiagnosticRunId',$s.runId,'-qaRuntimeDiagnostic',$diagnostic)){$argsList.Add([string]$v)}
    }
    if($s.verificationSlotScope){
        if($s.verificationSlotScope -cnotmatch '^(?!0{32}$)[a-f0-9]{32}$' -or ($slot.loadSlot -eq 0 -and $slot.saveSlot -eq 0) -or $diagnostic -cne 'none' -or $s.chipDiagnosticInput){throw 'Verification slot scope invalid.'}
        $argsList.Add('-qaVerificationSlotScope');$argsList.Add([string]$s.verificationSlotScope)
    }
    if($s.chipDiagnosticInput){
        if($s.chipDiagnosticInput -cnotmatch '^[A-Za-z0-9_.-]+\.json$' -or $s.chipDiagnosticSha256 -cnotmatch '^[a-f0-9]{64}$' -or
           $s.recordKind -cne 'CONTROLLED_QA' -or $s.seconds -gt 240 -or $slot.loadSlot -ne 0 -or $slot.saveSlot -ne 0 -or $s.tutorialMode -cne 'skip' -or $diagnostic -cne 'none'){throw 'Chip diagnostic plan invalid.'}
        foreach($v in @('-qaChipDiagnosticRunId',$s.runId,'-qaChipDiagnosticInput',$s.chipDiagnosticInput,'-qaChipDiagnosticSha256',$s.chipDiagnosticSha256)){$argsList.Add([string]$v)}
    }
    return $argsList.ToArray()
}

function Assert-QaModelStopReport($step,$report) {
    $model=Get-QaPsychologyOptions $step
    if($model.mode -cne 'on' -or $model.riskMode -cne 'stop-at-threshold' -or
       $report.psychologyMode -cne $model.mode -or $report.psychologyScenario -cne $model.scenario -or $report.psychologyRiskMode -cne $model.riskMode -or
       $report.stopRequestSource -cne 'MODEL_HYPOTHESIS' -or $report.end -cne 'UserStop' -or $report.runnerEnd -cne 'UserStop' -or
       $report.modelHypotheticalEndRequested -isnot [bool] -or !$report.modelHypotheticalEndRequested -or
       $report.modelHypotheticalEndApplied -isnot [bool] -or !$report.modelHypotheticalEndApplied -or
       $report.modelHypotheticalEndReason -isnot [string] -or [string]::IsNullOrWhiteSpace($report.modelHypotheticalEndReason) -or
       ($report.observedPlaySeconds -isnot [int] -and $report.observedPlaySeconds -isnot [long] -and $report.observedPlaySeconds -isnot [double] -and $report.observedPlaySeconds -isnot [decimal]) -or
       ($report.plannedDurationSeconds -isnot [int] -and $report.plannedDurationSeconds -isnot [long] -and $report.plannedDurationSeconds -isnot [double] -and $report.plannedDurationSeconds -isnot [decimal]) -or
       [double]::IsNaN([double]$report.observedPlaySeconds) -or
       [double]::IsInfinity([double]$report.observedPlaySeconds) -or $report.observedPlaySeconds -lt 0 -or $report.observedPlaySeconds -gt $step.seconds -or
       $report.plannedDurationSeconds -ne $step.seconds -or $report.cleanupConfirmed -isnot [bool] -or !$report.cleanupConfirmed){throw 'Model stop was not established by the bound settings and actual stopped/cleaned report.'}
    return [ordered]@{source='MODEL_HYPOTHESIS';reason=$report.modelHypotheticalEndReason;plannedSeconds=$step.seconds;observedPlaySeconds=$report.observedPlaySeconds}
}

function Assert-QaSlotOutcome($step,$report,[bool]$stopped) {
    $slot=Get-QaSlotPlan $step.loadSlot $step.saveSlot 1 $step.tutorialMode $step.plannedStopAfterSeconds $step.watchdogTestAfterStage1Seconds
    $expectedLoad=if($slot.loadSlot -eq 0){'NOT_REQUESTED'}else{'RESTORED_SYNTHETIC_ROWS'}
    if($report.slotLoadStatus -cne $expectedLoad){throw 'Requested slot load was not confirmed.'}
    if($slot.saveSlot -eq 0){if($report.slotSaveStatus -cne 'NOT_REQUESTED'){throw 'Unrequested slot save status.'}}
    elseif($stopped){if($report.slotSaveStatus -cne 'SKIPPED_NON_COMPLETE'){throw 'Stopped run must not publish a slot.'}}
    elseif($report.slotSaveStatus -cnotin @('PUBLISHED','AWAITING_USER_CONFIRMATION')){throw 'Requested slot save was not confirmed.'}
    return [ordered]@{loadStatus=$report.slotLoadStatus;saveStatus=$report.slotSaveStatus;
        reviewRequired=($report.slotSaveStatus -ceq 'AWAITING_USER_CONFIRMATION')}
}

function Assert-QaShortOwnedStopEvidence($report) {
    if($report.end -cne 'UserStop' -or $report.runnerEnd -cne 'UserStop' -or
       $report.stopRequestSource -cne 'AUTOMATIC_TEST_TIMER'){
        throw 'Requested owned short stop not confirmed.'
    }
    $lastPlay=if($null -ne $report.decisions){$report.decisions.lastPlaySeconds}else{$null}
    if($lastPlay -isnot [ValueType] -or [double]::IsNaN([double]$lastPlay) -or
       [double]::IsInfinity([double]$lastPlay) -or $lastPlay -lt 30){
        throw 'At least 30 seconds of observed growth before short stop was not established.'
    }
}

function Assert-QaTutorialGrowthEvidence($report,[bool]$plannedStop,[bool]$requireTenMinutes=$false) {
    $observation=$report.tutorialObservation
    if($null -eq $observation -or $observation.mode -cne 'observe-complete' -or
       $observation.phase -cne 'NATURAL_TUTORIAL_COMPLETE'){throw 'Natural tutorial completion not established.'}
    $events=@($observation.events)
    $kinds=@('SINK_BOWLS_BEFORE','SINK_WASHING_OBSERVED','SINK_EMPTY_OBSERVED','NATURAL_TUTORIAL_COMPLETE')
    $last=-1
    foreach($kind in $kinds){
        $indexes=@(for($i=0;$i -lt $events.Count;$i++){if($events[$i].kind -ceq $kind){$i}})
        if($indexes.Count -ne 1 -or $indexes[0] -le $last){throw 'Natural tutorial event sequence incomplete or duplicated.'}
        $last=$indexes[0]
    }
    if($plannedStop){
        if($report.end -cne 'UserStop' -or $report.runnerEnd -cne 'UserStop' -or
           $report.stopRequestSource -cne 'AUTOMATIC_TEST_TIMER'){throw 'Planned stop not confirmed.'}
    } elseif($report.end -cne 'Complete' -or $report.runnerEnd -cne 'Complete'){
        throw 'Tutorial growth did not complete.'
    }
    if($plannedStop -or $requireTenMinutes){
        $ten=@($report.events|Where-Object { $_.kind -ceq '10분 관측' -and $_.playSeconds -is [ValueType] -and $_.playSeconds -ge 600 })
        $lastPlay=if($null -ne $report.decisions){$report.decisions.lastPlaySeconds}else{$null}
        if($lastPlay -isnot [ValueType] -or [double]::IsNaN([double]$lastPlay) -or
           [double]::IsInfinity([double]$lastPlay) -or $lastPlay -lt 600 -or $ten.Count -ne 1){
            throw 'Actual post-tutorial 600-second observation not established.'
        }
    }
}
function Assert-QaBatchResourceLimit([long]$qaFree,[long]$evidenceFree,[long]$artifactBytes) {
    if($qaFree -lt 1GB -or $evidenceFree -lt 1GB){throw 'Batch disk free space below 1 GiB; no further Player started.'}
    if($artifactBytes -lt 0 -or $artifactBytes -ge 1GB){throw 'Batch observed output reached 1 GiB; no further Player started.'}
}
function Get-QaBatchArtifactBytes([string]$batchDirectory,[string]$runRoot,$steps) {
    [long]$size=0
    $roots=@($batchDirectory)+@($steps|ForEach-Object {Join-Path $runRoot $_.runId})
    foreach($root in $roots){
        if(!(Test-Path -LiteralPath $root)){continue}
        if((Get-Item -LiteralPath $root -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Reparse point in batch outputs.'}
        foreach($item in @(Get-ChildItem -LiteralPath $root -Recurse -Force)){
            if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Reparse point in batch outputs.'}
            if(!$item.PSIsContainer){$size=checkedAdd-QaBytes $size $item.Length}
        }
    }
    return $size
}
function checkedAdd-QaBytes([long]$a,[long]$b) {
    if($a -lt 0 -or $b -lt 0 -or $a -gt [long]::MaxValue-$b){throw 'Batch output size overflow.'}
    return $a+$b
}

# Receipt-gated release: even a crash after deleting active-run leaves an
# explicit gate until the separate receipt is durable. No later launch may
# treat mere marker absence as proof of a finished release.
function Complete-QaSequentialReservation([string]$pendingPath,[string]$runDirectory,$result,$lease=$null,[string]$lockPath='', [string]$expectedOwnerHash='') {
    $snapshot=Copy-QaFinalizationValue $result
    Invoke-QaBoundedFinalization {
        param($stable)
        if($null -ne $lease -and !$lease.IsLeaseFor($lockPath)){throw 'Original batch lease no longer held during finalization.'}
        if($expectedOwnerHash -and [IO.File]::Exists($pendingPath) -and (Get-FileHash -LiteralPath $pendingPath -Algorithm SHA256).Hash -cne $expectedOwnerHash){throw 'Run owner changed before finalization retry.'}
        Complete-QaSequentialReservationOnce $pendingPath $runDirectory $stable
    } $snapshot (Join-Path $runDirectory 'reservation-finalization-error.json') 'RUN_RESERVATION'
}
function Complete-QaSequentialReservationOnce([string]$pendingPath,[string]$runDirectory,$result) {
    $runs=Split-Path -Parent $pendingPath
    $gate=Join-Path $runs 'release-in-progress.json'
    $receiptPath=Join-Path $runDirectory 'reservation-release.json'
    if([IO.Directory]::Exists($gate) -or [IO.Directory]::Exists($receiptPath)){throw 'Run finalization target is a directory; occupancy preserved.'}
    $resultPath=Join-Path $runDirectory 'run-result.json'
    Write-QaSameJson $resultPath $result
    $resultHash=(Get-FileHash -LiteralPath $resultPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $intent=[ordered]@{runId=$result.runId;pid=$result.pid;status='RESULT_WRITTEN_RELEASE_PENDING';resultSha256=$resultHash}
    $receipt=[ordered]@{schemaVersion=2;runId=$result.runId;pid=$result.pid;status='RELEASED';resultSha256=$resultHash}
    if([IO.File]::Exists($receiptPath)) {
        Write-QaSameJson $receiptPath $receipt
        if([IO.File]::Exists($pendingPath) -or [IO.Directory]::Exists($pendingPath)){throw 'Release receipt conflicts with occupied marker.'}
    } else {
        if(![IO.File]::Exists($pendingPath) -and ![IO.File]::Exists($gate)){throw 'Run owner absent without a matching release transaction.'}
        Write-QaSameJson $gate $intent
        if([IO.Directory]::Exists($pendingPath)){throw 'Run marker is a directory.'}
        if([IO.File]::Exists($pendingPath)) {
            if((Get-Item -LiteralPath $pendingPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Run marker reparse rejected.'}
            $saved=ConvertFrom-Json -AsHashtable -InputObject ([IO.File]::ReadAllText($pendingPath))
            if($saved.runId -cne $result.runId -or [int]$saved.pid -ne [int]$result.pid){throw 'Run marker owner changed during finalization.'}
            [IO.File]::Delete($pendingPath)
        }
        Write-QaSameJson $receiptPath $receipt
    }
    if([IO.File]::Exists($gate)){Write-QaSameJson $gate $intent;[IO.File]::Delete($gate)}
}

# This applies only to a child created and still owned by this manager, while
# its original batch lease is held.  It is never a historical recovery path.
# A game cleanup report can be absent after force termination; retain that
# uncertainty in the result while requiring direct-exit and empty-Job evidence.
function Get-QaObservedFailedReleaseProof($child,$step,$identity,$result,[string]$pendingPath) {
    if(!(Test-QaNativeOwnedChild $child) -or $null -eq $identity -or
       $identity.identitySource -cne 'LIVE_DIRECT_PROCESS_HANDLE' -or
       $null -eq $result.processExitEvidence -or !$result.processExitEvidence.exitConfirmed -or
       $result.processExitEvidence.runId -cne $step.runId -or
       [int]$result.processExitEvidence.pid -ne $child.Id -or
       [int]$identity.pid -ne $child.Id -or !$child.HasExited -or
       !$child.WaitForJobEmpty(0) -or $child.ActiveJobMembers -ne 0) {
        throw 'Failed run cannot be released: live owned exit or Job evidence missing.'
    }
    if(!(Test-Path -LiteralPath $pendingPath -PathType Leaf) -or
       ((Get-Item -LiteralPath $pendingPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Failed run reservation missing or reparse.'
    }
    $before=(Get-FileHash -LiteralPath $pendingPath -Algorithm SHA256).Hash
    $saved=ConvertFrom-Json -AsHashtable -InputObject ([IO.File]::ReadAllText($pendingPath))
    if($saved.runId -cne $step.runId -or [int]$saved.pid -ne $child.Id -or
       [long]$saved.startUtcTicks -ne [long]$identity.startUtcTicks -or
       $saved.exe -cne $identity.exe -or $saved.log -cne $step.logPath -or
       ($saved.request|ConvertTo-Json -Depth 30 -Compress) -cne ($step|ConvertTo-Json -Depth 30 -Compress)) {
        throw 'Failed run reservation identity changed; release refused.'
    }
    if((Get-FileHash -LiteralPath $pendingPath -Algorithm SHA256).Hash -cne $before){throw 'Failed reservation changed while reading.'}
    return [pscustomobject]@{runId=$step.runId;pid=$child.Id;reservationSha256=$before}
}
function Assert-QaOwnedReleaseProof($proof,$step,$result,[string]$pendingPath) {
    if($null -eq $proof -or $proof.runId -cne $step.runId -or [int]$proof.pid -ne [int]$result.pid -or
       !(Test-Path -LiteralPath $pendingPath -PathType Leaf) -or
       ((Get-Item -LiteralPath $pendingPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
       (Get-FileHash -LiteralPath $pendingPath -Algorithm SHA256).Hash -cne $proof.reservationSha256) {
        throw 'Failed reservation proof missing or changed; release refused.'
    }
}
function Complete-QaObservedFailedReservation($proof,$step,$result,[string]$pendingPath,[string]$runDirectory,$lease=$null,[string]$lockPath='') {
    Assert-QaOwnedReleaseProof $proof $step $result $pendingPath
    $result.ownedJobEmptyObserved=$true
    $result.ownedChildDisposed=$true
    $result.internalCleanup='UNKNOWN'
    $result.releaseBasis='LIVE_DIRECT_EXIT_AND_OWNED_JOB_EMPTY'
    $result.occupancyState='RELEASE_CONFIRMED'
    Complete-QaSequentialReservation $pendingPath $runDirectory $result $lease $lockPath $proof.reservationSha256
}

# This lock serializes a stop request with the final check and process start.
# The separate launch lease remains held for the entire batch, as before.
function Open-QaBatchControlGate([string]$batchDirectory) {
    if(!(Test-Path -LiteralPath $batchDirectory -PathType Container) -or
       ((Get-Item -LiteralPath $batchDirectory -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Invalid batch control directory.' }
    $path=Join-Path $batchDirectory 'control.lock'
    if((Test-Path -LiteralPath $path) -and ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Batch control lock is a reparse point.' }
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while($true) {
        try {
            $gate=[IO.File]::Open($path,[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
            if((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { $gate.Dispose(); throw 'Batch control lock is a reparse point.' }
            return $gate
        } catch [IO.IOException] {
            if($clock.ElapsedMilliseconds -ge 2000){throw 'Batch control lock unavailable.'}
            Start-Sleep -Milliseconds 20
        }
    }
}
function Test-QaBatchStop([string]$batchDirectory,[string]$batchId) {
    if(Test-QaRequestStop $batchId){return $true}
    $path=Join-Path $batchDirectory 'stop-after-current.json'
    if([IO.Directory]::Exists($path)){throw 'Batch stop request is not a file.'}
    if(![IO.File]::Exists($path)){return $false}
    if((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Batch stop request is a reparse point.'}
    $request=Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
    if($request.schemaVersion -ne 1 -or $request.batchId -cne $batchId -or $request.action -cne 'STOP_AFTER_CURRENT') { throw 'Batch stop request mismatch.' }
    return $true
}

# A current-run stop is deliberately distinct from STOP_AFTER_CURRENT.
# It can only target the single run named in the immutable batch plan.
# Caller publishes it atomically under the batch control gate.
function Test-QaSingleStop([string]$batchDirectory,[string]$batchId,[string]$runId) {
    if(Test-QaRequestStop $batchId){return $true}
    $path=Join-Path $batchDirectory 'stop-current.json'
    if([IO.Directory]::Exists($path)){throw 'Current stop request is not a file.'}
    if(![IO.File]::Exists($path)){return $false}
    if((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Current stop request is a reparse point.'}
    $request=Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
    if($request.schemaVersion -ne 1 -or $request.batchId -cne $batchId -or
       $request.runId -cne $runId -or $request.action -cne 'STOP_CURRENT' -or
       @($request.PSObject.Properties).Count -ne 4){throw 'Current stop request mismatch.'}
    return $true
}

function Test-QaRequestStop([string]$batchId) {
    if($batchId -cnotmatch '^(?!0{32}$)[a-f0-9]{32}$'){return $false}
    # Request-level cancellation is immutable and is safe before a manager has
    # accepted the request. It never implies that an existing process exited.
    if(!$script:QaUiRequestRoot){return $false}
    $path=Join-Path $script:QaUiRequestRoot ($batchId+'-stop-request.json')
    if([IO.Directory]::Exists($path)){throw 'Request stop is not a file.'}
    if(![IO.File]::Exists($path)){return $false}
    if((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Request stop reparse rejected.'}
    $r=Get-Content -LiteralPath $path -Raw|ConvertFrom-Json
    if($r.schemaVersion -ne 1 -or $r.requestId -cne $batchId -or $r.batchId -cne $batchId -or $r.action -cne 'STOP_CURRENT_AND_REMAINING'){throw 'Request stop identity mismatch.'}
    return $true
}

# This publication function needs no OS-wide process inspection. The live
# external runner alone validates and acts on the exact Player it started.
# An unknown worker or already-finished run must be represented to UI as
# unconfirmed, never as successful termination.
function Publish-QaSingleStop([string]$batchDirectory,[string]$runRoot,[string]$batchId,[string]$runId) {
    foreach($id in @($batchId,$runId)){
        if($id -cnotmatch '^(?!0{32}$)[a-f0-9]{32}$'){throw 'Invalid single-run identity.'}
    }
    foreach($path in @($batchDirectory,$runRoot)){
        if(!(Test-Path -LiteralPath $path -PathType Container) -or
           ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Control directory missing or reparse.'}
    }
    $gate=Open-QaBatchControlGate $batchDirectory
    try {
        $planPath=Join-Path $batchDirectory 'batch-request.json'
        $ownerPath=Join-Path $runRoot 'active-batch.json'
        $activePath=Join-Path $runRoot 'active-run.json'
        $stopPath=Join-Path $batchDirectory 'stop-current.json'
        foreach($path in @($planPath,$ownerPath,$activePath)){
            if(!(Test-Path -LiteralPath $path -PathType Leaf) -or
               ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Control ownership evidence missing or reparse.'}
        }
        $plan=Get-Content -LiteralPath $planPath -Raw|ConvertFrom-Json
        $owner=Get-Content -LiteralPath $ownerPath -Raw|ConvertFrom-Json
        $active=Get-Content -LiteralPath $activePath -Raw|ConvertFrom-Json
        if($plan.batchId -cne $batchId -or $owner.batchId -cne $batchId -or
           @($plan.steps).Count -ne 1 -or $plan.steps[0].runId -cne $runId -or
           $active.runId -cne $runId -or $active.request.runId -cne $runId -or
           [int]$active.pid -le 0 -or [long]$active.startUtcTicks -le 0){throw 'Single-run ownership is incomplete or changed.'}
        if([IO.File]::Exists($stopPath)){
            if(!(Test-QaSingleStop $batchDirectory $batchId $runId)){throw 'Existing stop mismatch.'}
            return 'ALREADY_REQUESTED'
        }
        if([IO.Directory]::Exists($stopPath)){throw 'Control path is a directory.'}
        $temporary=Join-Path $batchDirectory ('.stop-current-'+[guid]::NewGuid().ToString('N')+'.tmp')
        Write-QaNewJson $temporary ([ordered]@{schemaVersion=1;batchId=$batchId;runId=$runId;action='STOP_CURRENT'})
        [IO.File]::Move($temporary,$stopPath)
        return 'REQUESTED'
    } finally {$gate.Dispose()}
}

# PID alone is not proof of ownership. Values are captured again immediately
# before any timeout action; inability to obtain any one of them blocks it.
function Test-QaOwnedSnapshot($expected,$observed) {
    if($null -eq $expected -or $null -eq $observed){return $false}
    try {
        if($expected.runId -cnotmatch '^(?!0{32}$)[0-9a-f]{32}$' -or
           [int]$expected.pid -le 0 -or [long]$expected.startUtcTicks -le 0 -or
           [int]$observed.pid -ne [int]$expected.pid -or
           [long]$observed.startUtcTicks -ne [long]$expected.startUtcTicks -or
           [math]::Abs([long]$observed.cimStartUtcTicks - [long]$expected.startUtcTicks) -gt 9){return $false}
        $want=[IO.Path]::GetFullPath([string]$expected.exe)
        if(![string]::Equals($want,[IO.Path]::GetFullPath([string]$observed.exe),[StringComparison]::OrdinalIgnoreCase) -or
           ![string]::Equals($want,[IO.Path]::GetFullPath([string]$observed.cimExe),[StringComparison]::OrdinalIgnoreCase)){return $false}
        if([string]$observed.commandLine -cnotmatch ('(?:^|\s)-qaRunId\s+"?'+[regex]::Escape([string]$expected.runId)+'"?(?:\s|$)')){return $false}
        if([string]$observed.exeHash -cne [string]$expected.buildHash){return $false}
        return $true
    } catch { return $false }
}
function Test-QaDirectOwnedSnapshot($expected,$observed) {
    if($null -eq $expected -or $null -eq $observed){return $false}
    try {
        if($expected.runId -cnotmatch '^(?!0{32}$)[0-9a-f]{32}$' -or
           [int]$expected.pid -le 0 -or [long]$expected.startUtcTicks -le 0 -or
           [int]$observed.pid -ne [int]$expected.pid -or
           [long]$observed.startUtcTicks -ne [long]$expected.startUtcTicks -or
           [IntPtr]$expected.handle -eq [IntPtr]::Zero -or [IntPtr]$observed.handle -ne [IntPtr]$expected.handle){return $false}
        $want=[IO.Path]::GetFullPath([string]$expected.exe)
        if(![string]::Equals($want,[IO.Path]::GetFullPath([string]$observed.exe),[StringComparison]::OrdinalIgnoreCase)){return $false}
        return [string]$observed.exeHash -ceq [string]$expected.buildHash
    } catch { return $false }
}
function Test-QaNativeOwnedChild($child) {
    $type='QaNativeBatchOwner+OwnedChild' -as [type]
    return ($null -ne $child -and $null -ne $type -and $child.GetType() -eq $type)
}
function Wait-QaProtectedJobDrain([scriptblock]$query,[string]$runDirectory,$result,[int]$limitMs=15000,[scriptblock]$terminate=$null) {
    if($limitMs -lt 1 -or $limitMs -gt 60000){throw 'Invalid owned Job drain limit.'}
    $clock=[Diagnostics.Stopwatch]::StartNew();$lastError=$null;$requested=$false
    while($true) {
        try {if([bool](& $query)){return $true}} catch {$lastError=$_.Exception.GetType().Name+': '+$_.Exception.Message}
        if($clock.ElapsedMilliseconds -ge $limitMs) {
            if(!$requested -and $null -ne $terminate) {
                # This callback belongs to the same creation-owned Job, never a PID lookup.
                $null=& $terminate;$requested=$true;$clock.Restart();continue
            }
            $result.occupancyState='OCCUPANCY_UNCONFIRMED'
            try {Write-QaSameJson (Join-Path $runDirectory 'cleanup-wait-pending.json') ([ordered]@{
                schemaVersion=2;runId=$result.runId;scope='OWNED_JOB_ONLY';state='OCCUPANCY_UNCONFIRMED';
                accountingError=$lastError;terminationRequested=$requested;nextRunAllowed=$false})}catch{}
            throw 'Owned Job termination could not be confirmed within the bounded wait.'
        }
        Start-Sleep -Milliseconds 50
    }
}
function Assert-QaNativeJobEmpty($child,[string]$runDirectory) {
    if(!(Test-QaNativeOwnedChild $child)){return}
    $before=$child.ActiveJobMembers;$clock=[Diagnostics.Stopwatch]::StartNew()
    $drained=$child.WaitForJobEmpty(5000);$after=$child.ActiveJobMembers
    try {Write-QaSameJson (Join-Path $runDirectory 'job-drain-observation.json') ([ordered]@{
        schemaVersion=1;scope='QA_JOB_ACCOUNTING';directPid=$child.Id;activeAfterDirectExit=$before;
        activeAfterWait=$after;jobEmptyObserved=$drained;waitMilliseconds=$clock.ElapsedMilliseconds;
        observedUtc=[DateTime]::UtcNow.ToString('o');limitations='Counts do not independently identify Job members.'})}catch{Write-Warning ('Job drain diagnostic unavailable: '+$_.Exception.Message)}
    if(!$drained -or $after -ne 0){throw 'Direct child exited but QA Job still has active members; no collection or next run.'}
}
function Write-QaOwnedJobObservation($child,[string]$runDirectory,[string]$phase) {
    if(!(Test-QaNativeOwnedChild $child)){return}
    try {
    $path=Join-Path $runDirectory 'job-observations.jsonl'
    if((Test-Path -LiteralPath $path) -and ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Job observation path reparse rejected.'}
    if([IO.File]::Exists($path) -and (Get-Item -LiteralPath $path).Length -ge 2MB){return}
    $record=[ordered]@{schemaVersion=1;observedUtc=[DateTime]::UtcNow.ToString('o');phase=$phase;scope='OWNED_JOB_ONLY';directPid=$child.Id;observation=$null;error=$null;notificationOverflow=$null;notificationError=$null;notifications=@()}
    try{$record.observation=$child.ObserveJob()}catch{$record.error=$_.Exception.GetType().Name}
    try{$notices=$child.GetJobNotificationSnapshot();$record.notificationOverflow=$notices[0];$record.notificationError=$notices[1];$record.notifications=@($notices[2])}catch{$record.notificationError=$_.Exception.GetType().Name}
    if([Environment]::GetEnvironmentVariable('PANDA_QA_CHAOS_SUPERVISED') -ceq '1'){$record.notificationPortHandle=$child.NotificationPortHandle.ToInt64().ToString()}
    $line=($record|ConvertTo-Json -Depth 8 -Compress)+"`n";$bytes=[Text.UTF8Encoding]::new($false).GetBytes($line)
    $stream=[IO.File]::Open($path,[IO.FileMode]::Append,[IO.FileAccess]::Write,[IO.FileShare]::Read)
    try{$stream.Write($bytes,0,$bytes.Length);$stream.Flush($true)}finally{$stream.Dispose()}
    } catch {Write-Warning ('Optional Job observation unavailable: '+$_.Exception.GetType().Name)}
}
function Get-QaOwnedSnapshot($child,$step,$pendingPath,[IntPtr]$ownedHandle,[bool]$allowExited=$false) {
    # Only the direct Process object returned by this live runner's start call
    # is eligible. Never reconstruct a process handle from an old PID.
    $native=Test-QaNativeOwnedChild $child
    if((!$native -and $child -isnot [Diagnostics.Process]) -or $ownedHandle -eq [IntPtr]::Zero){throw 'Direct owned process handle unavailable.'}
    if(!$native){$child.Refresh()}
    if($child.HasExited -and !$allowExited){throw 'Owned Player already exited.'}
    foreach($path in @($pendingPath,(Join-Path (Split-Path $step.logPath) 'request.json'),$step.exe)) {
        if(!(Test-Path -LiteralPath $path -PathType Leaf) -or ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Ownership file missing or reparse.'}
    }
    $marker=ConvertFrom-Json -AsHashtable -InputObject ([IO.File]::ReadAllText($pendingPath))
    $request=ConvertFrom-Json -AsHashtable -InputObject ([IO.File]::ReadAllText((Join-Path (Split-Path $step.logPath) 'request.json')))
    if($marker.runId -cne $step.runId -or $marker.request.runId -cne $step.runId -or
       $request.runId -cne $step.runId -or $marker.exe -cne $step.exe -or $marker.log -cne $step.logPath -or
       $request.exe -cne $step.exe -or $request.logPath -cne $step.logPath -or
       $request.buildHash -cne $step.buildHash -or $marker.request.buildHash -cne $step.buildHash -or
       [int]$marker.pid -ne $child.Id -or
       ($marker.request|ConvertTo-Json -Depth 30 -Compress) -cne ($request|ConvertTo-Json -Depth 30 -Compress) -or
       ($step|ConvertTo-Json -Depth 30 -Compress) -cne ($request|ConvertTo-Json -Depth 30 -Compress)){throw 'Ownership reservation or request mismatch.'}
    $observed=@{pid=$child.Id;startUtcTicks=$child.StartTime.ToUniversalTime().Ticks;
        handle=if($native){[IntPtr]$child.GetDirectExitEvidence().creationHandleValue}else{$child.Handle};exe=if($native){$child.ImagePath}else{$child.MainModule.FileName};
        exeHash=(Get-FileHash -LiteralPath $step.exe -Algorithm SHA256).Hash.ToLowerInvariant();
        identitySource='LIVE_DIRECT_PROCESS_HANDLE';imagePathSource=if($native){'DIRECT_HANDLE_BEFORE_RESUME'}else{'PROCESS_MAIN_MODULE'};commandLineVerification='NOT_REQUERIED'}
    $expected=@{runId=$step.runId;pid=$marker.pid;startUtcTicks=$marker.startUtcTicks;exe=$step.exe;buildHash=$step.buildHash;handle=$ownedHandle}
    if(!(Test-QaDirectOwnedSnapshot $expected $observed)){throw 'Owned Player identity mismatch.'}
    return $observed
}
function Set-QaDirectExitEvidence($result,$identity,$child) {
    $native=Test-QaNativeOwnedChild $child
    if($null -eq $identity -or $identity.identitySource -cne 'LIVE_DIRECT_PROCESS_HANDLE' -or
       (!$native -and $child -isnot [Diagnostics.Process]) -or !$child.HasExited -or
       [IntPtr]$identity.handle -eq [IntPtr]::Zero -or [int]$identity.pid -ne $child.Id -or
       $identity.exeHash -cnotmatch '^[a-f0-9]{64}$'){throw 'Direct process exit evidence unavailable or mismatched.'}
    if($native){
        $cached=$child.GetDirectExitEvidence()
        if(!$cached.exitObserved -or [long]$cached.creationHandleValue -ne ([IntPtr]$identity.handle).ToInt64() -or
           [long]$cached.startUtcTicks -ne [long]$identity.startUtcTicks -or
           ![string]::Equals([string]$cached.imagePath,[string]$identity.exe,[StringComparison]::OrdinalIgnoreCase)){
            throw 'Cached creation-owned exit evidence mismatch.'
        }
        $observedUtc=$cached.observedUtc
    }else{
        if($child.Handle -ne [IntPtr]$identity.handle){throw 'Direct process handle changed.'}
        $observedUtc=[DateTime]::UtcNow.ToString('o')
    }
    if($null -ne $result.processExitEvidence){return}
    $result.processExitEvidence=[ordered]@{schemaVersion=2;source='CREATION_OWNED_EXIT_OBSERVATION';
        runId=$result.runId;pid=[int]$identity.pid;startUtcTicks=([long]$identity.startUtcTicks).ToString([Globalization.CultureInfo]::InvariantCulture);
        identitySource=$identity.identitySource;imagePathSource=$identity.imagePathSource;commandLineVerification=$identity.commandLineVerification;
        exeSha256=[string]$identity.exeHash;observedUtc=$observedUtc;exitCode=$child.ExitCode;exitConfirmed=$true;
        forceTerminationAttempted=$result.forceTerminationAttempted;forceTerminationRequested=$result.forceTerminationRequested;terminationCause=$result.terminationCause}
}
function Complete-QaBatchReservation([string]$batchOwner,[string]$expectedOwnerHash,[string]$pendingPath,[string]$batchDirectory,[string]$batchId,$summary,$lease,[string]$lockPath) {
    $snapshot=Copy-QaFinalizationValue $summary
    Invoke-QaBoundedFinalization {
        param($stable)
        Complete-QaBatchReservationOnce $batchOwner $expectedOwnerHash $pendingPath $batchDirectory $batchId $stable $lease $lockPath
    } $snapshot (Join-Path $batchDirectory 'batch-finalization-error.json') 'BATCH_RESERVATION'
}
function Complete-QaBatchReservationOnce([string]$batchOwner,[string]$expectedOwnerHash,[string]$pendingPath,[string]$batchDirectory,[string]$batchId,$summary,$lease,[string]$lockPath) {
    if($null -eq $lease){throw 'No current batch lease.'}
    if($lease -isnot [IO.FileStream] -and !$lease.IsLeaseFor($lockPath)){throw 'Original batch lease unavailable.'}
    if($lease -is [IO.FileStream] -and (!$lease.CanWrite -or ![string]::Equals($lease.Name,[IO.Path]::GetFullPath($lockPath),[StringComparison]::OrdinalIgnoreCase))){throw 'Batch stream lease mismatch.'}
    if([IO.File]::Exists($pendingPath) -or [IO.Directory]::Exists($pendingPath)){throw 'Active run remains; batch release refused.'}
    $gate=Join-Path (Split-Path -Parent $batchOwner) 'batch-release-in-progress.json'
    $receiptPath=Join-Path $batchDirectory 'batch-release.json'
    if([IO.Directory]::Exists($gate) -or [IO.Directory]::Exists($receiptPath)){throw 'Batch finalization target is a directory; occupancy preserved.'}
    $summaryPath=Join-Path $batchDirectory 'batch-summary.json'
    Write-QaSameJson $summaryPath $summary
    $summaryHash=(Get-FileHash -LiteralPath $summaryPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $intent=[ordered]@{schemaVersion=1;batchId=$batchId;requestId=$batchId;summarySha256=$summaryHash;status='RELEASE_PENDING'}
    $receipt=[ordered]@{schemaVersion=1;batchId=$batchId;requestId=$batchId;summarySha256=$summaryHash;status='RELEASE_CONFIRMED'}
    if([IO.File]::Exists($receiptPath)){
        Write-QaSameJson $receiptPath $receipt
        if([IO.File]::Exists($batchOwner) -or [IO.Directory]::Exists($batchOwner)){throw 'Batch release conflicts with occupancy.'}
    }else{
        if([IO.File]::Exists($batchOwner)){
            if((Get-Item -LiteralPath $batchOwner -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Batch owner reparse rejected.'}
            if((Get-FileHash -LiteralPath $batchOwner -Algorithm SHA256).Hash -cne $expectedOwnerHash){throw 'Batch owner changed.'}
            $saved=Get-Content -LiteralPath $batchOwner -Raw|ConvertFrom-Json
            if($saved.batchId -cne $batchId){throw 'Batch owner identity changed.'}
        }elseif(![IO.File]::Exists($gate)){throw 'Batch owner absent without a matching release transaction.'}
        Write-QaSameJson $gate $intent
        if([IO.Directory]::Exists($batchOwner)){throw 'Batch owner is a directory.'}
        if([IO.File]::Exists($batchOwner)){[IO.File]::Delete($batchOwner)}
        Write-QaSameJson $receiptPath $receipt
    }
    if([IO.File]::Exists($gate)){Write-QaSameJson $gate $intent;[IO.File]::Delete($gate)}
}

function Read-QaCurrentFinalizationJson([string]$path) {
    $item=Get-Item -LiteralPath $path -Force -ErrorAction Stop
    if($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $item.Length -gt 4MB){throw 'Current finalization record is not a bounded regular file.'}
    if(!(Get-Command ConvertFrom-Json).Parameters.ContainsKey('DateKind')){throw 'Noncoercing JSON read support is required for current finalization.'}
    return [IO.File]::ReadAllText($path)|ConvertFrom-Json -AsHashtable -DateKind String
}

# Only the surviving parent of this current manager can call this with its
# retained original handles. It cannot reconstruct a historical Job or PID.
function Invoke-QaSupervisedCurrentFinalization($lease,$record,$groups) {
    $id=[string]$record.batchId
    if($id -cnotmatch '^(?!0{32}$)[a-f0-9]{32}$' -or $record.requestId -cne $id -or
       $id -ceq '4baa597e837d4f8d993d75f5278057d9' -or
       $record.managerExitObserved -ne $true -or $record.creationCoverageComplete -ne $true -or
       $record.creationCoverage -cne 'ALL_RECORDED_ATTEMPTS_ACKNOWLEDGED' -or $record.occupancyState -cne 'RELEASE_CONFIRMED'){
        throw 'Current manager exit or acknowledged creation coverage unavailable; no historical transition is supported.'
    }
    $manager=$record.managerExitEvidence;$managerIdentity=$record.managerIdentity
    if($manager.source -cne 'DIRECT_CREATED_MANAGER_HANDLE_WAIT' -or $manager.exitConfirmed -ne $true -or
       [int]$manager.pid -le 0 -or [int]$manager.pid -ne [int]$managerIdentity.managerPid -or
       [long]$manager.startUtcTicks -ne [long]$managerIdentity.managerStartUtcTicks -or
       $manager.imagePath -cne $managerIdentity.managerImage -or $manager.exitCode -ne $record.managerExitCode){throw 'Direct manager creation/exit identity mismatch.'}
    $workspace=Get-QaIntegratedProjectRoot
    $runs=[IO.Path]::GetFullPath([string]$record.runRoot);$batch=[IO.Path]::GetFullPath([string]$record.batchDirectory)
    foreach($path in @($runs,$batch)){
        if(!$path.StartsWith($workspace+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Current finalization must stay inside the approved QA workspace.'}
        $at=$path
        while($at -and $at.Length -ge $workspace.Length){if((Test-Path -LiteralPath $at) -and ((Get-Item -LiteralPath $at -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Current finalization path reparse rejected.'};$at=[IO.Path]::GetDirectoryName($at)}
    }
    $lock=Join-Path $runs 'launch.lock'
    if($null -eq $lease -or $lease.GetType().FullName -cne 'QaNotificationSupervisor+RetainedOwnedGroup' -or !$lease.IsLeaseFor($lock)){throw 'Original retained common lease unavailable.'}
    $claim=Read-QaCurrentFinalizationJson (Join-Path $batch 'manager-request-claim.json')
    if($claim.schemaVersion -ne 1 -or $claim.batchId -cne $id -or $claim.requestId -cne $id -or $claim.attemptId -cnotmatch '^(?!0{32}$)[a-f0-9]{32}$'){throw 'Current manager request claim mismatch.'}
    $plan=Read-QaCurrentFinalizationJson (Join-Path $batch 'batch-request.json');$steps=@($plan.steps)
    if($plan.schemaVersion -ne 2 -or $plan.batchId -cne $id -or $plan.requestId -cne $id -or $steps.Count -lt 1 -or $steps.Count -gt 100){throw 'Current batch plan identity mismatch.'}
    $stepMap=@{}
    foreach($step in $steps){
        if($step.runId -cnotmatch '^(?!0{32}$)[a-f0-9]{32}$' -or $step.runId -ceq '9c506b5c254c42648fac89aa6bc50236' -or $step.requestId -cne $id -or $stepMap.ContainsKey([string]$step.runId) -or
           $step.buildHash -cnotmatch '^[a-f0-9]{64}$' -or $step.manifestHash -cnotmatch '^[a-f0-9]{64}$' -or ![IO.Path]::IsPathRooted([string]$step.exe)){throw 'Current step identity/build evidence mismatch.'}
        $stepMap[[string]$step.runId]=$step
    }
    $ownerPath=Join-Path $runs 'active-batch.json';$pending=Join-Path $runs 'active-run.json'
    $summaryPath=Join-Path $batch 'batch-summary.json';$receiptPath=Join-Path $batch 'batch-release.json'
    $resumeBatchRelease=$false;$ownerHash=''
    if(![IO.File]::Exists($ownerPath)){
        $savedSummary=Read-QaCurrentFinalizationJson $summaryPath
        if([IO.Directory]::Exists($ownerPath) -or (Test-Path -LiteralPath $pending) -or
           (Test-Path -LiteralPath (Join-Path $runs 'release-in-progress.json')) -or
           $savedSummary.batchId -cne $id -or $savedSummary.requestId -cne $id -or $savedSummary.schemaVersion -ne 2 -or
           $savedSummary.occupancyState -cne 'RELEASE_CONFIRMED' -or $savedSummary.reservationReleaseConfirmed -ne $true){throw 'Missing current marker without matching released summary.'}
        $summaryHash=(Get-FileHash -LiteralPath $summaryPath -Algorithm SHA256).Hash.ToLowerInvariant()
        $batchGatePath=Join-Path $runs 'batch-release-in-progress.json'
        if(Test-Path -LiteralPath $batchGatePath){
            $gate=Read-QaCurrentFinalizationJson $batchGatePath
            if($gate.schemaVersion -ne 1 -or $gate.batchId -cne $id -or $gate.requestId -cne $id -or $gate.summarySha256 -cne $summaryHash -or $gate.status -cne 'RELEASE_PENDING'){throw 'Partial current batch release gate does not match its original summary.'}
            $resumeBatchRelease=$true # Full retained coverage is revalidated below.
        }else{
            $receipt=Read-QaCurrentFinalizationJson $receiptPath
            if($receipt.schemaVersion -ne 1 -or $receipt.batchId -cne $id -or $receipt.requestId -cne $id -or $receipt.status -cne 'RELEASE_CONFIRMED' -or $receipt.summarySha256 -cne $summaryHash){throw 'Missing current marker without a complete matching manager release receipt.'}
            return @{reservationReleaseConfirmed=$true;batchId=$id;requestId=$id;status='EXISTING_RELEASE_RECEIPT_CONFIRMED'}
        }
    }
    if(!$resumeBatchRelease){$owner=Read-QaCurrentFinalizationJson $ownerPath;$ownerHash=(Get-FileHash -LiteralPath $ownerPath -Algorithm SHA256).Hash}
    else{
        # Request data is reconstructed only for matching the immutable plan;
        # occupancy proof remains the exact transaction plus retained handles.
        $owner=@{batchId=$id;requestId=$id;owner='EXTERNAL_SEQUENTIAL';requestedRuns=$steps.Count}
        $uiOwner=Join-Path $runs ('ui-requests\'+$id+'.json')
        if([IO.File]::Exists($uiOwner)){$owner=Read-QaCurrentFinalizationJson $uiOwner}
    }
    if($owner.batchId -cne $id -or $owner.requestId -cne $id){throw 'Another batch owns execution; current finalizer refused.'}
    $uiPath=Join-Path $runs ('ui-requests\'+$id+'.json')
    if([IO.File]::Exists($uiPath)){
        $ui=Read-QaCurrentFinalizationJson $uiPath
        if(($owner|ConvertTo-Json -Depth 20 -Compress) -cne ($ui|ConvertTo-Json -Depth 20 -Compress) -or $ui.schemaVersion -ne 2){throw 'Current batch owner differs from its immutable UI request.'}
        if($ui.runCount -ne $steps.Count -or $ui.seedMode -cne $plan.seedMode -or $ui.seed -ne $plan.baseSeed){throw 'Current UI plan count/seed mismatch.'}
        for($i=0;$i -lt $steps.Count;$i++){
            foreach($field in @('buildId','goalId','policyId','tutorialMode','buildHash','manifestHash','loadSlot','saveSlot')){if($steps[$i][$field] -cne $ui[$field]){throw 'Current UI/worker plan field mismatch.'}}
            if($steps[$i].seconds -ne $ui.seconds -or $steps[$i].seed -ne ($ui.seed+$(if($ui.seedMode -ceq 'increment'){$i}else{0}))){throw 'Current UI/worker plan time or seed mismatch.'}
            $actualModel=Get-QaPsychologyOptions $steps[$i];$expectedModel=Get-QaPsychologyOptions $ui
            foreach($field in @('mode','scenario','riskMode')){if($actualModel[$field] -cne $expectedModel[$field]){throw 'Current UI/worker model plan mismatch.'}}
            Assert-QaTerminationPlanMatches $steps[$i] $ui
            Assert-QaUiObservationPlanMatches $steps[$i] $ui
            Assert-QaTestPurchasePlanMatches $steps[$i] $ui
        }
    }elseif($owner.owner -cne 'EXTERNAL_SEQUENTIAL' -or $owner.requestedRuns -ne $steps.Count){throw 'Current external request owner/plan mismatch.'}
    $groups=@($groups);$attempts=@($record.creationAttempts)
    $physicalAttempts=@([IO.Directory]::EnumerateFiles($batch,'worker-creation-*.json',[IO.SearchOption]::TopDirectoryOnly)|Select-Object -First 101)
    if($groups.Count -lt 1 -or $groups.Count -gt 100 -or $groups.Count -ne $record.groupPacketCount -or $groups.Count -ne $record.creationAttemptCount -or
       $attempts.Count -ne $groups.Count -or $physicalAttempts.Count -ne $groups.Count){throw 'Current creation coverage is not exhaustive.'}
    $groupMap=@{};$newResults=@{};$existingResults=@{};$sourceResults=@{};$resolutions=@{};$pendingSnapshot=$null
    foreach($group in $groups){
        $run=[string]$group.runId;$observer=$group.observer
        if(!$stepMap.ContainsKey($run) -or $groupMap.ContainsKey($run) -or $group.requestId -cne $id -or
           $null -eq $observer -or $observer.GetType().FullName -cne 'QaNotificationSupervisor+RetainedOwnedGroup' -or !$observer.IsLeaseFor($lock) -or
           !$observer.WaitForEmpty(0) -or !$observer.HasExited -or $observer.ActiveJobMembers -ne 0){throw 'Current retained group is not an exited, empty, creation-owned group.'}
        $observed=$observer.Observe();$exit=$observer.GetDirectExitEvidence();$step=$stepMap[$run]
        if(!$observed.managerExitObserved -or $observed.managerPid -ne $manager.pid -or $observed.managerStartUtcTicks -cne [string]$manager.startUtcTicks -or
           $observed.managerImage -cne $manager.imagePath -or !$exit.exitObserved -or $exit.ownershipId -cne $group.ownershipId){throw 'Current retained manager/child exit identity mismatch.'}
        $packetPath=Join-Path $batch ('owned-group-'+$run+'.json');$ackPath=Join-Path $batch ('owned-group-'+$run+'.ack.json');$attemptPath=Join-Path $batch ('worker-creation-'+$run+'.json')
        if($group.packetPath -cne $packetPath -or $group.ackPath -cne $ackPath){throw 'Current group evidence paths mismatch.'}
        $packet=Read-QaCurrentFinalizationJson $packetPath;$ack=Read-QaCurrentFinalizationJson $ackPath;$attempt=Read-QaCurrentFinalizationJson $attemptPath
        $packetHash=(Get-FileHash -LiteralPath $packetPath -Algorithm SHA256).Hash.ToLowerInvariant();$attemptHash=(Get-FileHash -LiteralPath $attemptPath -Algorithm SHA256).Hash.ToLowerInvariant()
        $recordedAttempts=@($attempts|Where-Object {$_.runId -ceq $run -and $_.path -ceq $attemptPath -and $_.sha256 -ceq $attemptHash})
        if($recordedAttempts.Count -ne 1 -or $attempt.schemaVersion -ne 1 -or $attempt.requestId -cne $id -or $attempt.batchId -cne $id -or $attempt.runId -cne $run -or $attempt.creationAttempted -ne $true -or
           $packet.schemaVersion -ne 1 -or $packet.batchId -cne $id -or $packet.requestId -cne $id -or $packet.runId -cne $run -or $packetHash -cne $group.packetSha256 -or
           $ack.schemaVersion -ne 1 -or $ack.batchId -cne $id -or $ack.requestId -cne $id -or $ack.runId -cne $run -or $ack.ownershipId -cne $exit.ownershipId -or
           $ack.packetSha256 -cne $packetHash -or $ack.status -cne 'ORIGINAL_HANDLES_RETAINED'){throw 'Current creation attempt/packet/ACK coverage mismatch.'}
        $g=$packet.group
        if($g.ownershipId -cne $exit.ownershipId -or [int]$g.pid -ne [int]$exit.pid -or [long]$g.startUtcTicks -ne [long]$exit.startUtcTicks -or
           $g.imagePath -cne $exit.imagePath -or [long]$g.processHandleValue -ne [long]$exit.creationHandleValue -or
           ![string]::Equals([IO.Path]::GetFullPath([string]$g.lockPath),$lock,[StringComparison]::OrdinalIgnoreCase) -or
           $step.exe -cne $exit.imagePath -or (Get-FileHash -LiteralPath $step.exe -Algorithm SHA256).Hash.ToLowerInvariant() -cne $step.buildHash){throw 'Current packet/direct child image or build identity mismatch.'}
        $runDir=Join-Path $runs $run;$request=Read-QaCurrentFinalizationJson (Join-Path $runDir 'request.json')
        foreach($field in $step.Keys){if($field -cne 'logPath' -and ($request[$field]|ConvertTo-Json -Depth 20 -Compress) -cne ($step[$field]|ConvertTo-Json -Depth 20 -Compress)){throw 'Current run request differs from its plan.'}}
        if($request.logPath -cne (Join-Path $runDir 'player.log')){throw 'Current run log ownership path mismatch.'}
        $resultPath=Join-Path $runDir 'run-result.json';$runReceipt=Join-Path $runDir 'reservation-release.json'
        if([IO.File]::Exists($resultPath)){
            $result=Read-QaCurrentFinalizationJson $resultPath
            if($result.runId -cne $run -or $result.requestId -cne $id -or [int]$result.pid -ne [int]$exit.pid -or
               ($null -ne $result.exitCode -and $result.exitCode -ne $exit.exitCode) -or $result.creationAttempted -ne $true -or
               $result.creationState -cne 'CREATED') {throw 'Existing current run result conflicts with retained creation/exit evidence.'}
            $sourceResults[$run]=$result
            $view=Copy-QaFinalizationValue $result
            if($result.occupancyState -cne 'RELEASE_CONFIRMED' -or $null -eq $result.exitCode){
                $sourceHash=(Get-FileHash -LiteralPath $resultPath -Algorithm SHA256).Hash.ToLowerInvariant()
                $resolutionPath=Join-Path $runDir 'current-occupancy-resolution.json'
                $resolutions[$run]=[ordered]@{schemaVersion=1;runId=$run;requestId=$id;batchId=$id;status='RELEASE_CONFIRMED';
                    basis='PARENT_RETAINED_ORIGINAL_MANAGER_AND_JOB_EXIT';sourceResult='run-result.json';sourceResultSha256=$sourceHash;
                    sourceExecutionStatus=$result.status;sourceOccupancyState=$result.occupancyState;ownershipId=$exit.ownershipId;packetSha256=$packetHash;
                    observedExitCode=$exit.exitCode;directExitEvidence=$exit;managerExitEvidence=$manager;ownedJobEmptyObserved=$true;internalCleanup='UNKNOWN'}
                $view.sourceOccupancyState=$result.occupancyState;$view.occupancyState='RELEASE_CONFIRMED'
                $view.currentOccupancyResolutionPath=$resolutionPath;$view.sourceResultSha256=$sourceHash;$view.observedExitCode=$exit.exitCode
                # The raw execution/game verdict and old exit field remain as
                # recorded. This separate view resolves only current occupancy.
            }
            if([IO.File]::Exists($runReceipt)){
                $rr=Read-QaCurrentFinalizationJson $runReceipt
                if($rr.runId -cne $run -or [int]$rr.pid -ne [int]$exit.pid -or $rr.status -cne 'RELEASED' -or $rr.resultSha256 -cne (Get-FileHash -LiteralPath $resultPath -Algorithm SHA256).Hash.ToLowerInvariant()){throw 'Existing current run release receipt mismatch.'}
                $existingResults[$run]=$view
            }else{$newResults[$run]=$view}
        }else{
            $newResults[$run]=[ordered]@{runId=$run;requestId=$id;status='INCOMPLETE';reason='MANAGER_EXIT_BEFORE_FINALIZATION';exitCode=$exit.exitCode;pid=$exit.pid;
                creationAttempted=$true;creationState='CREATED';occupancyState='RELEASE_CONFIRMED';internalCleanup='UNKNOWN';sourceStatus=$null;collectionPath=$null;
                ownedJobEmptyObserved=$true;releaseBasis='PARENT_RETAINED_ORIGINAL_MANAGER_AND_JOB_EXIT';ownershipId=$exit.ownershipId;
                processExitEvidence=[ordered]@{schemaVersion=2;source='PARENT_RETAINED_CREATION_HANDLE';runId=$run;pid=$exit.pid;startUtcTicks=[string]$exit.startUtcTicks;exitCode=$exit.exitCode;exitConfirmed=$true;observedUtc=$exit.observedUtc;exeSha256=$step.buildHash}}
            $sourceResults[$run]=$newResults[$run]
        }
        $groupMap[$run]=$group
    }
    if(Test-Path -LiteralPath $pending){
        $pendingSnapshot=Read-QaCurrentFinalizationJson $pending;$run=[string]$pendingSnapshot.runId
        if(!$stepMap.ContainsKey($run) -or $pendingSnapshot.request.requestId -cne $id -or
           $pendingSnapshot.request.runId -cne $run){throw 'Another run owns the current pending reservation.'}
        $request=Read-QaCurrentFinalizationJson (Join-Path (Join-Path $runs $run) 'request.json')
        foreach($field in $stepMap[$run].Keys){if($field -cne 'logPath' -and ($request[$field]|ConvertTo-Json -Depth 20 -Compress) -cne ($stepMap[$run][$field]|ConvertTo-Json -Depth 20 -Compress)){throw 'Pending current request differs from its batch plan.'}}
        if($request.logPath -cne (Join-Path (Join-Path $runs $run) 'player.log') -or
           ($pendingSnapshot.request|ConvertTo-Json -Depth 20 -Compress) -cne ($request|ConvertTo-Json -Depth 20 -Compress)){throw 'Pending current request file differs from its marker.'}
        if($groupMap.ContainsKey($run)){
            $exit=$groupMap[$run].observer.GetDirectExitEvidence()
            if([int]$pendingSnapshot.pid -ne [int]$exit.pid -or [long]$pendingSnapshot.startUtcTicks -ne [long]$exit.startUtcTicks -or
               $pendingSnapshot.exe -cne $exit.imagePath -or $pendingSnapshot.log -cne $request.logPath -or
               ($pendingSnapshot.request|ConvertTo-Json -Depth 20 -Compress) -cne ($request|ConvertTo-Json -Depth 20 -Compress)){throw 'Current pending run identity differs from its retained child.'}
        }elseif([int]$pendingSnapshot.pid -ne 0 -or (Test-Path -LiteralPath (Join-Path $batch ('worker-creation-'+$run+'.json')))){throw 'An unacknowledged creation owns the current reservation.'}
    }
    # Only one current reservation can require operational completion. Every
    # earlier created run must already have a receipt or the same release gate.
    foreach($run in $newResults.Keys){
        if($pendingSnapshot -and $pendingSnapshot.runId -cne $run){throw 'Unfinished results conflict with a different current run reservation.'}
        if(!$pendingSnapshot){
            $gate=Read-QaCurrentFinalizationJson (Join-Path $runs 'release-in-progress.json')
            $sha=[Security.Cryptography.SHA256]::Create()
            try{$bytes=[Text.UTF8Encoding]::new($false).GetBytes(($sourceResults[$run]|ConvertTo-Json -Depth 20));$hash=[BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
            if($gate.runId -cne $run -or [int]$gate.pid -ne [int]$newResults[$run].pid -or $gate.status -cne 'RESULT_WRITTEN_RELEASE_PENDING' -or $gate.resultSha256 -cne $hash){throw 'Unfinished current result differs from its durable release transaction.'}
        }
    }
    $rows=[Collections.Generic.List[object]]::new()
    foreach($step in $steps){
        $run=[string]$step.runId
        if($existingResults.ContainsKey($run)){$rows.Add($existingResults[$run])}
        elseif($newResults.ContainsKey($run)){$rows.Add($newResults[$run])}
        else{$rows.Add([ordered]@{runId=$run;requestId=$id;status='NOT_STARTED';reason='MANAGER_EXIT_BEFORE_STEP_CREATION';creationAttempted=$false;creationState='NOT_STARTED';pid=0;exitCode=$null;occupancyState='RELEASE_CONFIRMED';internalCleanup='NOT_STARTED';sourceStatus=$null;collectionPath=$null})}
    }
    $summary=[ordered]@{schemaVersion=2;batchId=$id;requestId=$id;status='INCOMPLETE';reason='MANAGER_EXIT_BEFORE_FINALIZATION';sourceVerdict='See each original sourceStatus; never promoted';requestedRuns=$steps.Count;recordedRuns=$rows.Count;runs=@($rows.ToArray());occupancyState='RELEASE_CONFIRMED';reservationReleaseConfirmed=$true;internalCleanup='SEE_RUNS';managerExitEvidence=$manager}
    if([IO.File]::Exists($summaryPath)){
        $savedSummary=Read-QaCurrentFinalizationJson $summaryPath
        if($savedSummary.schemaVersion -ne 2 -or $savedSummary.batchId -cne $id -or $savedSummary.requestId -cne $id -or $savedSummary.occupancyState -cne 'RELEASE_CONFIRMED' -or
           $savedSummary.reservationReleaseConfirmed -ne $true -or $savedSummary.requestedRuns -ne $steps.Count -or @($savedSummary.runs).Count -ne $rows.Count){throw 'Existing current batch summary conflicts with retained finalization.'}
        for($i=0;$i -lt $rows.Count;$i++){if(($savedSummary.runs[$i]|ConvertTo-Json -Depth 20 -Compress) -cne ($rows[$i]|ConvertTo-Json -Depth 20 -Compress)){throw 'Existing current batch rows conflict with retained finalization.'}}
        $summary=$savedSummary
    }
    # All identity/coverage checks completed under the original retained lease.
    foreach($run in $resolutions.Keys){Write-QaSameJson (Join-Path (Join-Path $runs $run) 'current-occupancy-resolution.json') $resolutions[$run]}
    foreach($run in $newResults.Keys){
        if(!$lease.IsLeaseFor($lock)){throw 'Retained original lease lost before run finalization.'}
        $expected=if([IO.File]::Exists($pending)){(Get-FileHash -LiteralPath $pending -Algorithm SHA256).Hash}else{''}
        Complete-QaSequentialReservation $pending (Join-Path $runs $run) $sourceResults[$run] $lease $lock $expected
    }
    if($pendingSnapshot -and !$groupMap.ContainsKey([string]$pendingSnapshot.runId)){
        $run=[string]$pendingSnapshot.runId;$row=@($rows|Where-Object {$_.runId -ceq $run})[0]
        Complete-QaSequentialReservation $pending (Join-Path $runs $run) $row $lease $lock (Get-FileHash -LiteralPath $pending -Algorithm SHA256).Hash
    }
    Complete-QaBatchReservation $ownerPath $ownerHash $pending $batch $id $summary $lease $lock
    return @{reservationReleaseConfirmed=$true;batchId=$id;requestId=$id;status='MANAGER_EXIT_FAILURE_PRESERVED_AND_CURRENT_OCCUPANCY_RELEASED';summarySha256=(Get-FileHash -LiteralPath $summaryPath -Algorithm SHA256).Hash.ToLowerInvariant()}
}
# This separate runner monitors elapsed wall time independently of the Player
# main thread. Unverified ownership or Job accounting keeps the reservation.
function Invoke-QaSequentialCore($steps,[scriptblock]$preflight,[scriptblock]$start,[scriptblock]$collect,
                                  [int]$timeoutMs,[string]$pendingPath,[string]$batchDirectory,[string]$runRoot,[string]$lockPath,[string]$batchId='', [scriptblock]$ownerFactory=$null,[scriptblock]$legacyTransition=$null) {
    $results=[Collections.Generic.List[object]]::new()
    $stoppedBeforeNext=$false
    $consecutiveTimeouts=0
    $lastFailure=$null;$consecutiveFailures=0
    $lease=$null
    try {
        if((Test-Path -LiteralPath $lockPath) -and ((Get-Item -LiteralPath $lockPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Shared lock reparse point rejected.'}
        # The native owner holds this same lease for the batch and hands the
        # handle to each direct child; never take a second competing lock.
        if($null -ne $ownerFactory){$lease=& $ownerFactory $lockPath}
        else {$lease=[IO.File]::Open($lockPath,[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)}
        if($null -eq $lease){throw 'Owner did not acquire shared launch lock.'}
    } catch {
        $summary=[ordered]@{status='INCOMPLETE';reason='Shared launch lock unavailable; no run started.';sourceVerdict='See original reports';requestedRuns=$steps.Count;recordedRuns=0;runs=@()}
        Write-QaNewJson (Join-Path $batchDirectory 'batch-unconfirmed-observation.json') $summary
        return [pscustomobject]$summary
    }
    try {
    $supervisedRecoveryGate=Join-Path $runRoot 'supervised-recovery-in-progress.json'
    if([IO.File]::Exists($supervisedRecoveryGate) -or [IO.Directory]::Exists($supervisedRecoveryGate)){throw 'Supervised recovery transaction pending; launch blocked.'}
    $batchReleaseGate=Join-Path $runRoot 'batch-release-in-progress.json'
    if([IO.File]::Exists($batchReleaseGate) -or [IO.Directory]::Exists($batchReleaseGate)){throw 'Batch release finalization pending; launch blocked.'}
    # An explicitly configured historical transition executes under the same
    # already-held lease, before a new batch reservation or Player exists.
    if($null -ne $legacyTransition){if($null -eq $ownerFactory){throw 'Historical transition requires a native batch owner.'};$null=& $legacyTransition $lease}
    $recoveryGate=Join-Path $runRoot 'recovery-in-progress.json'
    if([IO.File]::Exists($recoveryGate) -or [IO.Directory]::Exists($recoveryGate)){throw 'Recovery transaction pending; launch blocked.'}
    $releaseGate=Join-Path $runRoot 'release-in-progress.json'
    if([IO.File]::Exists($releaseGate) -or [IO.Directory]::Exists($releaseGate)){throw 'Reservation release pending; launch blocked.'}
    $batchOwner=Join-Path $runRoot 'active-batch.json'
    if([IO.Directory]::Exists($batchOwner)){throw 'Batch reservation is not a file.'}
    $ownBatchReservation=$false
    if([IO.File]::Exists($batchOwner)){
        if((Get-Item -LiteralPath $batchOwner -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Batch reservation is a reparse point.'}
        $owner=Get-Content -LiteralPath $batchOwner -Raw|ConvertFrom-Json
        if(!$batchId -or $owner.batchId -cne $batchId){throw 'A different batch owns execution.'}
        if(@($steps).Count -eq 1){
            if(!(Get-Command Assert-QaSharedUiPlan -ErrorAction SilentlyContinue)){throw 'UI reservation validator missing.'}
            Assert-QaSharedUiPlan $owner $batchId $steps
        } else {
            if(!(Get-Command Assert-QaSharedBatchUiPlan -ErrorAction SilentlyContinue)){throw 'Batch UI reservation validator missing.'}
            Assert-QaSharedBatchUiPlan $owner $batchId $steps
        }
    } else {
        if($batchId -cnotmatch '^(?!0{32}$)[a-f0-9]{32}$'){throw 'A unique batch ID is required.'}
        if($null -ne $script:QaUiRequest -and $script:QaUiRequest.requestId -ceq $batchId){
            $owner=$script:QaUiRequest
        }else{$owner=[ordered]@{batchId=$batchId;requestId=$batchId;owner='EXTERNAL_SEQUENTIAL';requestedRuns=$steps.Count}}
        Write-QaNewJson $batchOwner $owner
        $ownBatchReservation=$true
    }
    $batchOwnerHash=(Get-FileHash -LiteralPath $batchOwner -Algorithm SHA256).Hash
    Write-QaSameJson (Join-Path $batchDirectory 'worker-accepted.json') ([ordered]@{schemaVersion=1;batchId=$batchId;requestId=$batchId;creationAttempted=$false;phase='ACCEPTED'})
    $currentStopSupported=(@($steps).Count -eq 1) -or ($owner.route -ceq 'SHARED_BATCH_V2')
    foreach($step in $steps) {
        $runDirectory=Join-Path $runRoot $step.runId
        if([IO.Directory]::Exists($runDirectory) -or [IO.File]::Exists($runDirectory)){throw 'Run output already exists.'}
        [IO.Directory]::CreateDirectory($runDirectory)|Out-Null
        $step.logPath=Join-Path $runDirectory 'player.log'
        Write-QaNewJson (Join-Path $runDirectory 'request.json') $step
        $result=[ordered]@{runId=$step.runId;requestId=$batchId;status='INCOMPLETE';reason='not started';exitCode=$null;pid=0;collectionPath=$null;sourceStatus=$null;
            creationAttempted=$false;creationState='NOT_STARTED';occupancyState='STARTING';internalCleanup='UNKNOWN';auxiliaryOccupancy='NOT_STARTED';
            forceTerminated=$null;forceTerminationAttempted=$false;forceTerminationRequested=$false;terminationCause='UNKNOWN'}
        $child=$null;$ownedHandle=[IntPtr]::Zero;$launchIdentity=$null;$hasExited=$false;$markerOwned=$false;$cancelled=$false;$gate=$null;$pendingSuccessfulRelease=$false
        try {
            if($step.watchdogTestAfterStage1Seconds -gt 0){
                if($steps.Count -ne 1){throw 'Watchdog test cannot use a batch.'}
                $null=Get-QaTutorialPlan $step.tutorialMode 1 $step.seconds $step.plannedStopAfterSeconds $step.goalId $step.policyId $step.watchdogTestAfterStage1Seconds $step.loadSlot $step.saveSlot ($null -ne (Get-QaTerminationConditions $step))
            }
            $null=& $preflight $step $runDirectory
            $stopReceiverReadyRequired=Test-QaStopReceiverCapability (Join-Path ([IO.Path]::GetDirectoryName($step.exe)) 'PandaRestaurant-Autoplay-QA_Data\Managed\Assembly-CSharp.dll')
            if($batchId){$gate=Open-QaBatchControlGate $batchDirectory}
            try {
                if($batchId -and (Test-QaBatchStop $batchDirectory $batchId)) {$cancelled=$true;$stoppedBeforeNext=$true}
                else {
                    if([IO.File]::Exists($pendingPath) -or [IO.Directory]::Exists($pendingPath)){throw 'An unresolved prior child marker exists.'}
                    Write-QaNewJson $pendingPath ([ordered]@{runId=$step.runId;pid=0;request=$step})
                    $markerOwned=$true
                    $pendingHash=(Get-FileHash -LiteralPath $pendingPath -Algorithm SHA256).Hash.ToLowerInvariant()
                    # Set before entering the OS-capable callback. A null return
                    # or exception after this point is NOT proof of no creation.
                    Write-QaSameJson (Join-Path $batchDirectory ('worker-creation-'+$step.runId+'.json')) ([ordered]@{
                        schemaVersion=1;batchId=$batchId;requestId=$batchId;runId=$step.runId;creationAttempted=$true})
                    $result.creationAttempted=$true;$result.creationState='CREATION_ATTEMPTED'
                    $child=& $start $step $lease
                    if($null -ne $ownerFactory) {
                        if(!(Test-QaNativeOwnedChild $child)){throw 'Native owner did not return its direct child.'}
                    } elseif($child -isnot [Diagnostics.Process]){throw 'Process start did not return exactly one Process.'}
                    $ownedHandle=if(Test-QaNativeOwnedChild $child){[IntPtr]$child.GetDirectExitEvidence().creationHandleValue}else{$child.Handle}
                    if($ownedHandle -eq [IntPtr]::Zero){throw 'Started process handle unavailable.'}
                    $result.pid=$child.Id
                    $result.creationState='CREATED';$result.occupancyState='RUNNING'
                    $marker=[ordered]@{runId=$step.runId;pid=$child.Id;startUtcTicks=$child.StartTime.ToUniversalTime().Ticks;
                        exe=$step.exe;log=$step.logPath;request=$step}
                    Set-QaStartedReservation $pendingPath $pendingHash $marker
                    # A short-lived child can exit between creation and marker
                    # publication. Its original handle remains the identity.
                    $launchIdentity=Get-QaOwnedSnapshot $child $step $pendingPath $ownedHandle $true
                    if($null -ne $ownerFactory -and [Environment]::GetEnvironmentVariable('PANDA_QA_SUPERVISED_MANAGER') -ceq '1'){
                        $packetPath=Join-Path $batchDirectory ('owned-group-'+$step.runId+'.json')
                        $packet=[ordered]@{schemaVersion=1;batchId=$batchId;requestId=$batchId;runId=$step.runId;group=$lease.GetObservationHandles()}
                        Write-QaSameJson $packetPath $packet
                        $packetHash=(Get-FileHash -LiteralPath $packetPath -Algorithm SHA256).Hash.ToLowerInvariant()
                        $ackPath=Join-Path $batchDirectory ('owned-group-'+$step.runId+'.ack.json')
                        $ackClock=[Diagnostics.Stopwatch]::StartNew()
                        while(![IO.File]::Exists($ackPath) -and $ackClock.ElapsedMilliseconds -lt 5000){Start-Sleep -Milliseconds 25}
                        if(![IO.File]::Exists($ackPath) -or ((Get-Item -LiteralPath $ackPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Owned observer acknowledgement unavailable.'}
                        $ack=Get-Content -LiteralPath $ackPath -Raw|ConvertFrom-Json
                        if($ack.batchId -cne $batchId -or $ack.requestId -cne $batchId -or $ack.runId -cne $step.runId -or $ack.ownershipId -cne $packet.group.ownershipId -or $ack.packetSha256 -cne $packetHash){throw 'Owned observer acknowledgement mismatch.'}
                    }
                }
            } finally { if($gate){$gate.Dispose();$gate=$null} }
            if(!$cancelled){
            $clock=[Diagnostics.Stopwatch]::StartNew()
            Write-QaOwnedJobObservation $child $runDirectory 'START'
            $nextJobObservation=1000L;$nextMemoryObservation=0L
            $stageClock=$null;$timeoutKind='OVERALL';$userStopRequested=$false
            while(!($hasExited=$child.WaitForExit(250))){
                if($null -ne $ownerFactory -and $clock.ElapsedMilliseconds -ge $nextMemoryObservation){
                    try {
                        if(!(Get-Command Write-QaDirectMemoryObservation -ErrorAction SilentlyContinue)){throw 'Direct memory observer unavailable.'}
                        Write-QaDirectMemoryObservation $runDirectory $ownedHandle $batchId $step.runId $launchIdentity
                    } catch {
                        # Missing telemetry never becomes zero or a game success.
                        $memoryError=Join-Path $runDirectory 'owned-process-memory-error.json'
                        try {if(![IO.File]::Exists($memoryError)){Write-QaNewJson $memoryError ([ordered]@{runId=$step.runId;reason=$_.Exception.Message;status='MEMORY_UNAVAILABLE'})}}catch{}
                    }
                    $nextMemoryObservation=$clock.ElapsedMilliseconds+3000
                }
                if($clock.ElapsedMilliseconds -ge $nextJobObservation){
                    Write-QaOwnedJobObservation $child $runDirectory 'RUNNING'
                    $nextJobObservation=$clock.ElapsedMilliseconds+1000
                }
                # The validated UI batch may also stop its current Player. A malformed
                # request never kills the child or disables the external watchdog.
                if($currentStopSupported -and $batchId){
                    try {
                        if(Test-QaSingleStop $batchDirectory $batchId $step.runId){
                            $null=Get-QaOwnedSnapshot $child $step $pendingPath $ownedHandle
                            $userStopRequested=$true;break
                        }
                    } catch {
                        $reject=Join-Path $runDirectory 'stop-current-rejected.json'
                        try {
                            if(![IO.File]::Exists($reject) -and ![IO.Directory]::Exists($reject)){
                                Write-QaNewJson $reject ([ordered]@{runId=$step.runId;reason=$_.Exception.Message})
                            }
                        } catch { } # A failed diagnostic must never disarm the watcher.
                    }
                }
                if($step.watchdogTestAfterStage1Seconds -gt 0 -and $null -eq $stageClock -and (Test-QaStage1Started $step.logPath $step.runId)){
                    # A matching log line alone is not ownership proof.
                    $identity=Get-QaOwnedSnapshot $child $step $pendingPath $ownedHandle
                    Write-QaNewJson (Join-Path $runDirectory 'watchdog-stage1-ready.json') ([ordered]@{
                        schemaVersion=1;runId=$step.runId;pid=$identity.pid;startUtcTicks=$identity.startUtcTicks;
                        exe=$identity.exe;exeHash=$identity.exeHash;observedUtc=[DateTime]::UtcNow.ToString('o');
                        identitySource=$identity.identitySource;commandLineVerification=$identity.commandLineVerification;
                        overallElapsedMilliseconds=$clock.ElapsedMilliseconds;testAfterStage1Seconds=$step.watchdogTestAfterStage1Seconds;
                        source='EXACT_STAGE1_STARTED_LINE_AND_OWNED_PROCESS'})
                    $stageClock=[Diagnostics.Stopwatch]::StartNew()
                }
                if($null -ne $stageClock -and $stageClock.ElapsedMilliseconds -ge ([long]$step.watchdogTestAfterStage1Seconds*1000)){
                    $timeoutKind='STAGE1_TEST';break
                }
                if($clock.ElapsedMilliseconds -ge $timeoutMs){break}
            }
            if(!$hasExited){
                $result.status=if($userStopRequested){'STOP_UNCONFIRMED'}else{'TIMED_OUT'}
                $result.reason=if($userStopRequested){'User requested stop.'}else{'Deadline reached.'}
                $stopPath=Join-Path $runDirectory 'stop-request.json'
                $identity=Get-QaOwnedSnapshot $child $step $pendingPath $ownedHandle
                $controlEvidence=if($userStopRequested){'stop-current-accepted.json'}else{'watchdog-timeout.json'}
                Write-QaNewJson (Join-Path $runDirectory $controlEvidence) ([ordered]@{
                    runId=$step.runId;pid=$identity.pid;startUtcTicks=$identity.startUtcTicks;exe=$identity.exe;
                    exeHash=$identity.exeHash;observedUtc=[DateTime]::UtcNow.ToString('o');
                    identitySource=$identity.identitySource;commandLineVerification=$identity.commandLineVerification;
                    timeoutMs=if($timeoutKind -ceq 'STAGE1_TEST'){[long]$step.watchdogTestAfterStage1Seconds*1000}else{$timeoutMs};
                    timeoutKind=$timeoutKind;overallElapsedMilliseconds=$clock.ElapsedMilliseconds;
                    afterStage1ElapsedMilliseconds=if($null -ne $stageClock){$stageClock.ElapsedMilliseconds}else{$null};
                    action='REQUEST_GRACEFUL_STOP';logPath=$step.logPath})
                if(Test-Path -LiteralPath $step.logPath -PathType Leaf){
                    if((Get-Item -LiteralPath $step.logPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Player log reparse point rejected.'}
                    $tail=@(Get-Content -LiteralPath $step.logPath -Tail 80 -ErrorAction Stop)
                    Write-QaNewJson (Join-Path $runDirectory 'watchdog-last-log-lines.json') ([ordered]@{runId=$step.runId;observedUtc=[DateTime]::UtcNow.ToString('o');lines=$tail})
                }
                if([IO.File]::Exists($stopPath) -or [IO.Directory]::Exists($stopPath)){throw 'Stop request already exists; refusing replacement.'}
                Write-QaNewJson $stopPath ([ordered]@{schemaVersion=1;runId=$step.runId;action='STOP'})
                $stopPublishedUtc=[DateTime]::UtcNow
                if((Get-Item -LiteralPath $stopPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Stop request reparse rejected.'}
                $stopHash=(Get-FileHash -LiteralPath $stopPath -Algorithm SHA256).Hash.ToLowerInvariant()
                $graceClock=[Diagnostics.Stopwatch]::StartNew()
                $receiverGraceClock=if(!$stopReceiverReadyRequired){[Diagnostics.Stopwatch]::StartNew()}else{$null}
                $startupLimitMs=[long]$step.startupAndExitAllowanceSeconds*1000
                if($startupLimitMs -le 0 -or $startupLimitMs -gt $timeoutMs){throw 'Invalid existing Player startup allowance.'}
                $result.stopReceptionState=if($stopReceiverReadyRequired){'WAITING_FOR_STOP_RECEIVER'}else{'LEGACY_STOP_CONTRACT'}
                $result.stopReceiverReadyRequired=$stopReceiverReadyRequired
                $result.stopRequestedAfterProcessMilliseconds=$clock.ElapsedMilliseconds
                $lastStopPhase=$null
                $graceExited=$false
                while(!($graceExited=$child.WaitForExit(250))){
                    if($stopReceiverReadyRequired -and $null -eq $receiverGraceClock){
                        # The original creation handle/marker still establishes
                        # ownership; a matching Player file alone never does.
                        $null=Get-QaOwnedSnapshot $child $step $pendingPath $ownedHandle $true
                        if(Test-QaStopReceiverReady $runDirectory $step.runId){
                            $receiverGraceClock=[Diagnostics.Stopwatch]::StartNew()
                            $result.stopReceiverObservedAfterProcessMilliseconds=$clock.ElapsedMilliseconds
                            $result.stopReceptionState='RECEIVER_READY'
                        }
                    }
                    $receiverElapsed=if($null -ne $receiverGraceClock){$receiverGraceClock.ElapsedMilliseconds}else{-1L}
                    $waitPhase=Get-QaStopWaitPhase $stopReceiverReadyRequired ($null -ne $receiverGraceClock) $clock.ElapsedMilliseconds $startupLimitMs $timeoutMs $graceClock.ElapsedMilliseconds $receiverElapsed
                    if($waitPhase -cne $lastStopPhase){
                        Write-QaSameJson (Join-Path $runDirectory ('stop-wait-'+$waitPhase.ToLowerInvariant()+'.json')) ([ordered]@{schemaVersion=1;runId=$step.runId;requestId=$batchId;
                            phase=$waitPhase;observedUtc=[DateTime]::UtcNow.ToString('o');processElapsedMilliseconds=$clock.ElapsedMilliseconds;
                            stopPublishedElapsedMilliseconds=$graceClock.ElapsedMilliseconds;receiverGraceMilliseconds=$receiverElapsed;
                            startupLimitMilliseconds=$startupLimitMs;overallLimitMilliseconds=$timeoutMs;stopRequestSha256=$stopHash})
                        $lastStopPhase=$waitPhase
                    }
                    if($waitPhase -cin @('STARTUP_LIMIT_REACHED','STOP_GRACE_EXPIRED')){break}
                }
                $result.stopWaitTerminalPhase=if($graceExited){'PROCESS_EXIT_OBSERVED'}else{$lastStopPhase}
                if($graceExited) {
                    $hasExited=$true;$result.exitCode=$child.ExitCode
                    Set-QaDirectExitEvidence $result $launchIdentity $child
                    Write-QaOwnedJobObservation $child $runDirectory 'DIRECT_EXIT'
                    Assert-QaNativeJobEmpty $child $runDirectory
                    if($child.ExitCode -eq 0){
                        $collection=& $collect $step $runDirectory $true
                        if($collection -is [Collections.IDictionary] -and $collection.valid -and $collection.cleanupConfirmed){
                            $result.collectionPath=$collection.path;$result.sourceStatus=$collection.sourceStatus
                            if($null -ne $collection.slotOutcome){$result.slotOutcome=$collection.slotOutcome}
                            if($userStopRequested -and $collection.outcome -ceq 'COMPLETE_BEFORE_STOP_RECEIPT'){
                                $result.status='COMPLETE';$result.stopOutcome='COMPLETED_BEFORE_STOP_RECEIPT'
                                $result.reason='Player completed and cleaned before receiving the late Stop; not a successful Stop.'
                            } elseif($userStopRequested){
                                $result.status='STOPPED'
                                $result.stopReceptionState='PLAYER_STOP_REPORT_CONFIRMED'
                                $result.reason='User-requested stop was received; owned cleanup verified. Not a completed growth run.'
                            } else {
                                $result.reason='Timed out; cooperative stop exited and owned cleanup verified. Not a successful run.'
                            }
                            $savedMarker=ConvertFrom-Json -AsHashtable -InputObject ([IO.File]::ReadAllText($pendingPath))
                            if($savedMarker.runId -cne $step.runId -or $savedMarker.pid -ne $child.Id){throw 'Shared run reservation changed; refusing removal.'}
                            # Publish final result before ending active ownership.
                            # A write failure or crash therefore leaves the marker.
                            if(Test-QaNativeOwnedChild $child){$pendingSuccessfulRelease=$true}
                            else {Complete-QaSequentialReservation $pendingPath $runDirectory $result;$markerOwned=$false}
                        }
                    }
                } else {
                    # A durable grace record proves the full monotonic wait after
                    # publishing this exact stop file. Failure is fail-closed.
                    $graceElapsed=$graceClock.ElapsedMilliseconds
                    Assert-QaWatchdogGrace $graceElapsed 15000
                    $identity=Get-QaOwnedSnapshot $child $step $pendingPath $ownedHandle
                    if((Get-Item -LiteralPath $stopPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint -or
                       (Get-FileHash -LiteralPath $stopPath -Algorithm SHA256).Hash.ToLowerInvariant() -cne $stopHash){throw 'Stop request changed during grace.'}
                    $gracePath=Join-Path $runDirectory 'watchdog-grace-complete.json'
                    $graceHash=Write-QaWatchdogGraceEvidence $gracePath $step.runId $identity $stopHash $stopPublishedUtc $graceElapsed
                    # Recheck identity and both evidence hashes immediately before Kill.
                    $identity=Get-QaOwnedSnapshot $child $step $pendingPath $ownedHandle
                    if((Get-Item -LiteralPath $stopPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint -or
                       (Get-Item -LiteralPath $gracePath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint -or
                       (Get-FileHash -LiteralPath $stopPath -Algorithm SHA256).Hash.ToLowerInvariant() -cne $stopHash -or
                       (Get-FileHash -LiteralPath $gracePath -Algorithm SHA256).Hash.ToLowerInvariant() -cne $graceHash){
                        throw 'Watchdog evidence changed before termination.'
                    }
                    $graceObserved=Get-Content -LiteralPath $gracePath -Raw | ConvertFrom-Json
                    $forceUtc=[DateTime]::UtcNow
                    if($forceUtc -lt [DateTime]::Parse([string]$graceObserved.graceCompletedUtc).ToUniversalTime()){
                        throw 'Wall clock moved backwards before force evidence.'
                    }
                    Write-QaNewJson (Join-Path $runDirectory 'watchdog-force-attempt.json') ([ordered]@{
                        runId=$step.runId;pid=$identity.pid;startUtcTicks=$identity.startUtcTicks;exe=$identity.exe;
                        exeHash=$identity.exeHash;observedUtc=$forceUtc.ToString('o');graceEvidenceSha256=$graceHash;
                        identitySource=$identity.identitySource;commandLineVerification=$identity.commandLineVerification;
                        phase='INTENT_RECORDED_BEFORE_KILL_CALL';terminationCause='UNKNOWN'})
                    $null=Get-QaOwnedSnapshot $child $step $pendingPath $ownedHandle
                    if((Get-Item -LiteralPath $stopPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint -or
                       (Get-Item -LiteralPath $gracePath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint -or
                       (Get-FileHash -LiteralPath $stopPath -Algorithm SHA256).Hash.ToLowerInvariant() -cne $stopHash -or
                       (Get-FileHash -LiteralPath $gracePath -Algorithm SHA256).Hash.ToLowerInvariant() -cne $graceHash){
                        throw 'Watchdog evidence changed before force call.'
                    }
                    $result.forceTerminationAttempted=$true
                    if(Test-QaNativeOwnedChild $child){$child.RequestTermination()}else{$child.Kill()}
                    $result.forceTerminationRequested=$true
                    $result.terminationCause='UNKNOWN_AFTER_FORCE_REQUEST'
                    $hasExited=$child.WaitForExit(15000)
                    if($hasExited){$result.exitCode=$child.ExitCode;Set-QaDirectExitEvidence $result $launchIdentity $child;Write-QaOwnedJobObservation $child $runDirectory 'DIRECT_EXIT';Assert-QaNativeJobEmpty $child $runDirectory}
                    $limitDescription=if($lastStopPhase -ceq 'STARTUP_LIMIT_REACHED'){'Startup/receiver readiness limit expired'}else{'Cooperative Stop grace expired'}
                    $result.reason=if($hasExited){$limitDescription+'; force requested and direct Player exit observed; termination cause unknown. Internal Unity cleanup not verified.'}else{$limitDescription+'; force requested but exit not confirmed at that observation.'}
                }
            }
            else {
                $result.exitCode=$child.ExitCode
                Set-QaDirectExitEvidence $result $launchIdentity $child
                Write-QaOwnedJobObservation $child $runDirectory 'DIRECT_EXIT'
                Assert-QaNativeJobEmpty $child $runDirectory
                if($child.ExitCode -ne 0){
                    $result.reason='Player exited with a nonzero code.'
                    # A report can describe failure without proving successful
                    # game cleanup. Collect it only after this creation-owned
                    # direct exit and empty Job; never enter the success path.
                    if((Test-QaNativeOwnedChild $child) -and $result.processExitEvidence.exitConfirmed -and $child.ActiveJobMembers -eq 0){
                        try {
                            $collection=& $collect $step $runDirectory $false $true
                            if($collection -isnot [Collections.IDictionary] -or !$collection.valid -or
                               $collection.outcome -cne 'FAILED_REPORT_OBSERVATION_ONLY' -or
                               $collection.cleanupConfirmed -isnot [bool]){throw 'Failed report observation validation failed.'}
                            $result.collectionPath=$collection.path;$result.sourceStatus=$collection.sourceStatus
                            $result.collectionOutcome=$collection.outcome;$result.sourceEnd=$collection.sourceEnd
                            $result.sourceCleanupConfirmed=$collection.cleanupConfirmed
                        } catch {
                            $result.collectionError=$_.Exception.GetType().Name+': '+$_.Exception.Message
                            if($_.Exception.Data['QaOccupancyUnconfirmed']){$result.auxiliaryOccupancy='OCCUPANCY_UNCONFIRMED'}
                        }
                    }
                }
                else {
                    $collection=& $collect $step $runDirectory
                    if($collection -isnot [Collections.IDictionary] -or !$collection.valid){throw 'Collection or result validation failed.'}
                    $result.collectionPath=$collection.path;$result.sourceStatus=$collection.sourceStatus
                    if($null -ne $collection.slotOutcome){$result.slotOutcome=$collection.slotOutcome}
                    if($null -ne $collection.termination){$result.termination=$collection.termination}
                    if($collection.outcome -ceq 'STOPPED_AS_PLANNED'){
                        if($collection.intentionalModelStop -eq $true){
                            $modelReport=Get-Content -LiteralPath $collection.path -Raw|ConvertFrom-Json
                            $result.modelHypothesis=Assert-QaModelStopReport $step $modelReport
                        }else{
                            if($steps.Count -ne 1){throw 'Unexpected planned-stop batch.'}
                            $null=Get-QaTutorialPlan $step.tutorialMode 1 $step.seconds $step.plannedStopAfterSeconds $step.goalId $step.policyId
                            if($step.plannedStopAfterSeconds -eq 0){throw 'Unexpected planned-stop collection.'}
                        }
                        # Expose an intentional model exit through the already
                        # supported Stop terminal, preserving its separate cause.
                        $result.status=if($collection.intentionalModelStop -eq $true){'STOPPED'}else{'STOPPED_AS_PLANNED'}
                        $result.reason=if($collection.intentionalModelStop -eq $true){'Model-hypothesis stop observed and cleaned; not a program failure or full-duration completion.'}else{'Planned stop observed after the scoped checks; not a natural completion or acceptance.'}
                    } else {
                        if($null -ne $collection.outcome -and $collection.outcome -cne 'COMPLETE'){throw 'Unknown collection outcome.'}
                        $result.status='COMPLETE';$result.reason='Player exited and collected report passed scope checks; source verdict is unchanged.'
                    }
                }
                # A nonzero exit alone does not prove cleanup; keep its marker.
                if($result.status -in @('COMPLETE','STOPPED_AS_PLANNED') -or
                   ($result.status -ceq 'STOPPED' -and $null -ne $result.modelHypothesis -and $result.modelHypothesis.source -ceq 'MODEL_HYPOTHESIS')){
                    $savedMarker=ConvertFrom-Json -AsHashtable -InputObject ([IO.File]::ReadAllText($pendingPath))
                    if($savedMarker.runId -cne $step.runId -or $savedMarker.pid -ne $child.Id){throw 'Shared run reservation changed; refusing removal.'}
                    if(Test-QaNativeOwnedChild $child){$pendingSuccessfulRelease=$true}
                    else {Complete-QaSequentialReservation $pendingPath $runDirectory $result;$markerOwned=$false}
                }
            }
            }
        } catch {
            $primaryError=$_
            # A callback may throw after native creation but before returning
            # the child. Recover only the object this very owner still holds.
            if($null -eq $child -and $result.creationAttempted -and $null -ne $ownerFactory -and $null -ne $lease){
                try{
                    $created=$lease.CurrentOwnedChild
                    if($null -ne $created -and !$created.IsDisposed -and (Test-QaNativeOwnedChild $created)){
                        $child=$created;$ownedHandle=[IntPtr]$child.GetDirectExitEvidence().creationHandleValue
                        $result.pid=$child.Id;$result.creationState='CREATED'
                        $existing=Get-Content -LiteralPath $pendingPath -Raw|ConvertFrom-Json
                        if($existing.runId -cne $step.runId -or [int]$existing.pid -ne 0){throw 'Pending reservation changed after callback failure.'}
                        Set-QaStartedReservation $pendingPath $pendingHash ([ordered]@{runId=$step.runId;pid=$child.Id;startUtcTicks=$child.StartTime.ToUniversalTime().Ticks;exe=$step.exe;log=$step.logPath;request=$step})
                        $launchIdentity=Get-QaOwnedSnapshot $child $step $pendingPath $ownedHandle $true
                    }
                }catch{$result.creationRecoveryError=$_.Exception.Message}
            }
            if($result.status -notin @('TIMED_OUT','STOP_UNCONFIRMED')){$result.status='INCOMPLETE'}
            $result.managementError=$primaryError.Exception.GetType().Name+': '+$primaryError.Exception.Message
            if($primaryError.Exception.Data['QaOccupancyUnconfirmed']){$result.auxiliaryOccupancy='OCCUPANCY_UNCONFIRMED'}
            if($result.reason -ceq 'not started'){$result.reason=$result.managementError}
            $result.reservationStateAtFailure=if($markerOwned){'OWNED_MARKER_PRESENT_AT_EXCEPTION'}else{'NO_OWNED_MARKER_AT_EXCEPTION'}
        } finally {
            if($null -ne $child){
                # Keep both the Job and the batch lease until all QA Job
                # members have exited. Failed accounting is unknown, not zero.
                if(Test-QaNativeOwnedChild $child){
                    $jobEmptyObserved=$false;$childDisposed=$false;$releaseProof=$null
                    try {
                        $null=Wait-QaProtectedJobDrain { $child.WaitForJobEmpty(250) } $runDirectory $result 15000 {
                            Write-QaSameJson (Join-Path $runDirectory 'job-termination-intent.json') ([ordered]@{schemaVersion=1;runId=$step.runId;batchId=$batchId;directPid=$child.Id;scope='CREATION_OWNED_JOB_ONLY';action='TERMINATE_AFTER_BOUNDED_DRAIN'})
                            $result.jobTerminationAttempted=$true
                            $child.RequestOwnedJobTermination()
                            $result.jobTerminationRequested=$true
                            $result.terminationCause='UNKNOWN_AFTER_JOB_FORCE_REQUEST'
                        }
                        $jobEmptyObserved=$true
                        # The original owner caches late exit observations even
                        # after its process handle has been released.
                        $hasExited=$child.HasExited
                        if($hasExited -and $null -ne $launchIdentity){$result.exitCode=$child.ExitCode;Set-QaDirectExitEvidence $result $launchIdentity $child}
                        # Only a direct exit already captured from the original
                        # live handle can qualify. A late unrecorded exit keeps
                        # its reservation; never reconstruct it from a PID.
                        $observedFailure=$result.status -cin @('TIMED_OUT','STOP_UNCONFIRMED','INCOMPLETE')
                        if($markerOwned -and ($observedFailure -or $pendingSuccessfulRelease) -and $hasExited -and $null -ne $launchIdentity -and $result.auxiliaryOccupancy -cne 'OCCUPANCY_UNCONFIRMED') {
                            $releaseProof=Get-QaObservedFailedReleaseProof $child $step $launchIdentity $result $pendingPath
                        }
                        # Preserve exit/empty-Job evidence before notification
                        # finalization. Dispose must still succeed before release.
                        $notices=$child.FinishJobNotifications()
                        try {Write-QaSameJson (Join-Path $runDirectory 'job-notifications.json') ([ordered]@{
                            schemaVersion=1;scope='OWNED_JOB_ONLY';overflow=$notices[0];workerError=$notices[1];
                            events=@($notices[2]);limitations='A creation notification can arrive after a process has exited or its PID has been reused; only a matching live Job member is identified. Absence is not proof.'})}catch{$result.optionalDiagnostics='JOB_NOTIFICATIONS_WRITE_FAILED'}
                    } catch {
                        $result.cleanupObservationError=$_.Exception.GetType().Name+': '+$_.Exception.Message
                    } finally {
                        if($jobEmptyObserved){
                            try {$child.Dispose();$childDisposed=$true}
                            catch {$result.disposalError=$_.Exception.GetType().Name+': '+$_.Exception.Message}
                        }
                    }
                    if($null -ne $releaseProof -and $childDisposed) {
                        try {
                            if($null -eq $lease -or !$lease.IsLeaseFor($lockPath)){throw 'Original batch lease no longer held.'}
                            if($pendingSuccessfulRelease) {
                                Assert-QaOwnedReleaseProof $releaseProof $step $result $pendingPath
                                $result.ownedJobEmptyObserved=$true;$result.ownedChildDisposed=$true
                                $result.occupancyState='RELEASE_CONFIRMED';$result.internalCleanup='CONFIRMED'
                                Complete-QaSequentialReservation $pendingPath $runDirectory $result $lease $lockPath $releaseProof.reservationSha256
                            } else {Complete-QaObservedFailedReservation $releaseProof $step $result $pendingPath $runDirectory $lease $lockPath}
                            $markerOwned=$false
                        } catch {$result.finalizationError=$_.Exception.GetType().Name+': '+$_.Exception.Message}
                    }
                    if($markerOwned -and $pendingSuccessfulRelease){
                        $result.executionOutcomeBeforeFinalization=$result.status
                        if($result.status -cnotin @('TIMED_OUT','STOP_UNCONFIRMED')){$result.status='INCOMPLETE'}
                        $result.cleanupFinalization='UNCONFIRMED'
                        try {Write-QaNewJson (Join-Path $runDirectory 'cleanup-finalization-error.json') ([ordered]@{
                            runId=$step.runId;status='FINALIZATION_UNCONFIRMED';executionReason=$result.reason;error=$result.finalizationError;
                            observedUtc=[DateTime]::UtcNow.ToString('o');nextRunAllowed=$false})}
                        catch {Write-Warning ('Could not persist finalization error; reservation remains: '+$_.Exception.Message)}
                    }
                } else {$child.Dispose()}
            } elseif($markerOwned -and !$result.creationAttempted) {
                $result.status='NOT_STARTED';$result.creationState='NOT_STARTED';$result.occupancyState='RELEASE_CONFIRMED'
                Complete-QaSequentialReservation $pendingPath $runDirectory $result
                $markerOwned=$false
            }
            if(!$markerOwned -and !$result.creationAttempted){$result.occupancyState='RELEASE_CONFIRMED';$result.status='NOT_STARTED';$result.creationState='NOT_STARTED'}
            if($markerOwned){$result.occupancyState='OCCUPANCY_UNCONFIRMED'}
            if(!$cancelled -and !(Test-Path -LiteralPath (Join-Path $runDirectory 'run-result.json'))){Write-QaNewJson (Join-Path $runDirectory 'run-result.json') $result}
        }
        if($cancelled){break}
        $results.Add([pscustomobject]$result)
        if($result.status -eq 'TIMED_OUT' -and !$markerOwned -and ($result.collectionPath -or $result.ownedJobEmptyObserved)){
            $consecutiveTimeouts++
            if($consecutiveTimeouts -ge 2){break}
            continue
        }
        if($result.status -ne 'COMPLETE'){
            if($result.occupancyState -ceq 'RELEASE_CONFIRMED' -and $result.creationAttempted -and $result.status -ceq 'INCOMPLETE'){
                $failure=[string]$result.exitCode+'|'+[string]$result.managementError
                if($failure -ceq $lastFailure){$consecutiveFailures++}else{$consecutiveFailures=1;$lastFailure=$failure}
                if($consecutiveFailures -lt 2){continue}
            }
            break
        }
        $consecutiveFailures=0;$lastFailure=$null
        $consecutiveTimeouts=0
    }
    $summary=[ordered]@{status=if($stoppedBeforeNext){'STOPPED_AFTER_CURRENT'}elseif($results.Count -gt 0 -and $results[$results.Count-1].status -ceq 'STOPPED' -and @($results|Where-Object status -notin @('COMPLETE','STOPPED')).Count -eq 0 -and @($results|Where-Object status -eq 'STOPPED').Count -eq 1){'STOPPED'}elseif($results.Count -eq 1 -and $results[0].status -ceq 'STOPPED_AS_PLANNED'){'STOPPED_AS_PLANNED'}elseif($results.Count -eq $steps.Count -and @($results|Where-Object status -ne 'COMPLETE').Count -eq 0){'COMPLETE'}else{'INCOMPLETE'};
        sourceVerdict='See each original sourceStatus; never promoted';requestedRuns=$steps.Count;recordedRuns=$results.Count;runs=@($results)}
    $canRelease=![IO.File]::Exists($pendingPath) -and ![IO.Directory]::Exists($pendingPath) -and
        ![IO.File]::Exists((Join-Path $runRoot 'release-in-progress.json')) -and
        @($results|Where-Object {$_.occupancyState -cne 'RELEASE_CONFIRMED'}).Count -eq 0
    $summary.schemaVersion=2;$summary.batchId=$batchId;$summary.requestId=$batchId
    $summary.occupancyState=if($canRelease){'RELEASE_CONFIRMED'}else{'OCCUPANCY_UNCONFIRMED'}
    $summary.reservationReleaseConfirmed=$canRelease;$summary.internalCleanup='SEE_RUNS'
    # Unconfirmed observations remain durable without occupying the canonical
    # terminal-summary path needed by this same manager's retained parent.
    $summaryPath=Join-Path $batchDirectory $(if($canRelease){'batch-summary.json'}else{'batch-unconfirmed-observation.json'})
    Write-QaSameJson $summaryPath $summary
    if($canRelease){Complete-QaBatchReservation $batchOwner $batchOwnerHash $pendingPath $batchDirectory $batchId $summary $lease $lockPath}
    return [pscustomobject]$summary
    } finally {$lease.Dispose()}
}
