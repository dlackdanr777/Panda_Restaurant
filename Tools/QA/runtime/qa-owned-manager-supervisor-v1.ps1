# Parent of the same reviewed manager script, not a new service or launch gate.
# Only the direct manager handle and its authenticated exported original handles
# are used. Historical reservation files are never altered by this helper.
function Invoke-QaOwnedManagerSupervisor {
 [CmdletBinding()]
 param(
  [Parameter(Mandatory)][Diagnostics.ProcessStartInfo]$StartInfo,
  [Parameter(Mandatory)][string]$BatchDirectory,
  [Parameter(Mandatory)][ValidatePattern('^(?!0{32}$)[a-f0-9]{32}$')][string]$BatchId,
  [Parameter(Mandatory)][string]$RunRoot,
  [ValidateRange(1000,86400000)][int]$ManagerTimeoutMs=7200000,
  [ValidateRange(1,30000)][int]$DrainWaitMs=15000,
  [scriptblock]$FinalizeCurrentBatch
 )
 $workspace=Get-QaIntegratedProjectRoot
 $batchPath=[IO.Path]::GetFullPath($BatchDirectory);$runPath=[IO.Path]::GetFullPath($RunRoot)
 foreach($path in @($batchPath,$runPath)){
  if(!$path.StartsWith($workspace+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Supervisor paths must stay in the approved QA workspace.'}
  $at=$path
  while($at -and $at.Length -ge $workspace.Length){if((Test-Path -LiteralPath $at) -and ((Get-Item -LiteralPath $at -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Supervisor path reparse rejected.'};$at=[IO.Path]::GetDirectoryName($at)}
 }
 if($StartInfo.UseShellExecute -or !$StartInfo.CreateNoWindow -or $StartInfo.RedirectStandardOutput -or $StartInfo.RedirectStandardError -or $StartInfo.RedirectStandardInput -or ![IO.Path]::IsPathRooted($StartInfo.FileName)){throw 'Supervisor requires a direct hidden manager without redirected pipes.'}
 if(!(Test-Path -LiteralPath $runPath -PathType Container)){throw 'QA run root missing.'}
 if(!('QaNotificationSupervisor' -as [type])){Add-Type -Path (Join-Path $PSScriptRoot 'qa-notification-supervisor-v1.cs')}
 # This is per-request evidence, not another execution lock. The worker alone
 # creates BatchDirectory and continues to own the existing common launch lease.
 $supervisors=Join-Path $runPath 'ui-requests\supervisors';[IO.Directory]::CreateDirectory($supervisors)|Out-Null
 $stateDirectory=Join-Path $supervisors $BatchId
 if(Test-Path -LiteralPath $stateDirectory){throw 'Duplicate supervisor request: no manager creation retried.'}
 [IO.Directory]::CreateDirectory($stateDirectory)|Out-Null
 function NewSupervisorJson([string]$path,$value){$bytes=[Text.UTF8Encoding]::new($false).GetBytes(($value|ConvertTo-Json -Depth 14));$f=[IO.File]::Open($path,'CreateNew','Write','Read');try{$f.Write($bytes,0,$bytes.Length);$f.Flush($true)}finally{$f.Dispose()}}
 function ReadSupervisorJson([string]$path){if(!(Test-Path -LiteralPath $path -PathType Leaf)){return $null};$item=Get-Item -LiteralPath $path -Force;if(($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $item.Length -gt 256KB){throw 'Supervisor evidence path invalid or too large.'};return [IO.File]::ReadAllText($path)|ConvertFrom-Json}
 $record=[ordered]@{schemaVersion=1;scope='CURRENT_DIRECT_MANAGER_AND_ACKNOWLEDGED_GROUPS_ONLY';batchId=$BatchId;requestId=$BatchId;batchDirectory=$batchPath;runRoot=$runPath;managerCreationAttempted=$false;managerCreated=$false;managerPid=$null;managerIdentity=$null;managerExitObserved=$false;managerExitCode=$null;managerExitEvidence=$null;occupancyState='STARTING';creationCoverage='UNKNOWN';creationCoverageComplete=$false;creationAttemptCount=0;groupPacketCount=0;creationAttempts=@();reservationRecoveryRequired=$false;reservationReleaseConfirmed=$false;reservationReleaseState='UNCONFIRMED';currentFinalization=$null;historicalReservations='NOT_MODIFIED_OR_REEVALUATED';startedUtc=[DateTime]::UtcNow.ToString('o');finishedUtc=$null;groups=@();error=$null}
 $groups=@{};$packetFirstSeen=@{};$manager=$null;$managerHandle=[IntPtr]::Zero;$failure=$null;$managerExited=$false;$managerExitCode=$null;$releaseKnown=$false
 # Explicit current-batch test arm. This does not bypass any worker preflight.
 $testBatch=[Environment]::GetEnvironmentVariable('PANDA_QA_TEST_MANAGER_DEATH_BATCH_ID')
 $testEnabled=$testBatch -ceq $BatchId -and $testBatch -cmatch '^(?!0{32}$)[a-f0-9]{32}$' -and $StartInfo.Environment['PANDA_QA_TEST_MANAGER_DEATH_BATCH_ID'] -ceq $BatchId
 foreach($flag in @('PANDA_QA_UI_INTEGRATION','PANDA_QA_DEVELOPMENT_VALIDATION','PANDA_QA_HEADLESS_DEVELOPMENT_SMOKE','PANDA_QA_SUPPRESS_LEGACY_REQUESTS')){
  if([Environment]::GetEnvironmentVariable($flag) -cne '1' -or $StartInfo.Environment[$flag] -cne '1'){$testEnabled=$false}
 }
 $testFinished=$false
 $testStage='NOT_STARTED'
 $record['managerDeathTest']=[ordered]@{armed=$testEnabled;intentWritten=$false;methodInvoked=$false;requested=$false;resultFileWritten=$false;error=$null;errorStage=$null;innerErrorType=$null;resultWriteError=$null;terminationCause='NOT_REQUESTED'}
 function TestExactWorkerArgument([Diagnostics.ProcessStartInfo]$start,[string]$key,[string]$value){
  $argumentValues=@($start.ArgumentList);$positions=@(for($i=0;$i -lt $argumentValues.Count;$i++){if($argumentValues[$i] -ceq $key){$i}})
  return $positions.Count -eq 1 -and $positions[0]+1 -lt $argumentValues.Count -and $argumentValues[$positions[0]+1] -ceq $value
 }
 function AssertTestProofUnchanged($paths,$hashes,$stopPaths){
  foreach($name in $paths.Keys){
   $path=$paths[$name];$item=Get-Item -LiteralPath $path -Force -ErrorAction Stop
   if($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
      (Get-FileHash -LiteralPath $path -Algorithm SHA256 -ErrorAction Stop).Hash.ToLowerInvariant() -cne $hashes[$name]){throw 'approval evidence changed after intent'}
  }
  foreach($stopPath in $stopPaths){if(Test-Path -LiteralPath $stopPath){throw 'user stop requested before test invocation'}}
 }
 # Read only newline-terminated snapshot bytes, allowing the owned writer.
 function ReadCompleteLiveTestLines([string]$path){
  $stream=[IO.File]::Open($path,[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
  try{
   $length=$stream.Length
   if($length -gt 16777216){throw 'live evidence exceeds bounded read'}
   $bytes=[byte[]]::new([int]$length);$offset=0
   while($offset -lt $bytes.Length){$n=$stream.Read($bytes,$offset,$bytes.Length-$offset);if($n -le 0){throw 'live evidence shortened while reading'};$offset+=$n}
   $end=[Array]::LastIndexOf($bytes,[byte]10);if($end -lt 0){return}
   $text=[Text.Encoding]::UTF8.GetString($bytes,0,$end+1)
   foreach($line in $text.Split([char]10)){if($line.Length -gt 0){$line.TrimEnd([char]13)}}
  }finally{$stream.Dispose()}
 }
 $watch=[Diagnostics.Stopwatch]::StartNew()
 try{
  NewSupervisorJson (Join-Path $stateDirectory 'supervisor-request.json') ([ordered]@{schemaVersion=1;batchId=$BatchId;requestId=$BatchId;phase='BEFORE_MANAGER_CREATION';creationAttempted=$false})
  $manager=[Diagnostics.Process]::new();$manager.StartInfo=$StartInfo
  $record.managerCreationAttempted=$true
  if(!$manager.Start()){throw 'Manager creation returned no process resource; no retry permitted.'}
  $record.managerCreated=$true;$managerHandle=$manager.Handle;$record.managerPid=$manager.Id
  try{$record.managerIdentity=[QaNotificationSupervisor]::DirectManagerIdentity($managerHandle)}catch{$record.managerIdentity=@{managerPid=$manager.Id;image='UNAVAILABLE';source='EXACT_CREATION_HANDLE';error=$_.Exception.GetType().Name}}
  NewSupervisorJson (Join-Path $stateDirectory 'manager-created.json') ([ordered]@{schemaVersion=1;batchId=$BatchId;requestId=$BatchId;pid=$record.managerPid;identity=$record.managerIdentity;source='DIRECT_PROCESS_START_HANDLE';creationAttempted=$true})
  $record.occupancyState='RUNNING'
  while($true){
   if(Test-Path -LiteralPath $batchPath -PathType Container){
    $files=@([IO.Directory]::EnumerateFiles($batchPath,'owned-group-*.json',[IO.SearchOption]::TopDirectoryOnly)|Where-Object {$_ -notlike '*.ack.json'}|Select-Object -First 101)
    if($files.Count -gt 100){throw 'Supervisor group count exceeded reviewed limit.'}
    foreach($packetPath in $files){
     $name=[IO.Path]::GetFileName($packetPath)
     if($name -cnotmatch '^owned-group-((?!0{32})[a-f0-9]{32})\.json$'){throw 'Owned group packet filename invalid.'}
     $runId=$Matches[1]
     if(!$packetFirstSeen.ContainsKey($packetPath)){$packetFirstSeen[$packetPath]=[Diagnostics.Stopwatch]::StartNew()}
     try{$packet=ReadSupervisorJson $packetPath}catch{if($packetFirstSeen[$packetPath].ElapsedMilliseconds -lt 2000){continue};throw}
     if(!$packet){continue}
     if($packet.schemaVersion -ne 1 -or $packet.batchId -cne $BatchId -or $packet.requestId -cne $BatchId -or $packet.runId -cne $runId){throw 'Owned group packet request identity mismatch.'}
     $hash=(Get-FileHash -LiteralPath $packetPath -Algorithm SHA256).Hash.ToLowerInvariant()
     if($groups.ContainsKey($runId)){if($groups[$runId].packetSha256 -cne $hash){throw 'Acknowledged owned group packet changed.'};continue}
     $g=$packet.group
     if(!$g -or $g.ownershipId -cnotmatch '^[a-f0-9]{32}$' -or [int]$g.pid -le 0 -or [long]$g.startUtcTicks -le 0 -or ![string]::Equals([IO.Path]::GetFullPath($g.lockPath),(Join-Path $runPath 'launch.lock'),[StringComparison]::OrdinalIgnoreCase)){throw 'Owned group creation identity or lease path invalid.'}
     $retained=[QaNotificationSupervisor]::RetainOwnedGroup($managerHandle,[IntPtr]::new([long]$g.jobHandleValue),[IntPtr]::new([long]$g.processHandleValue),[IntPtr]::new([long]$g.leaseHandleValue),$g.ownershipId,[int]$g.pid,$g.imagePath,[long]::Parse($g.startUtcTicks),$g.lockPath)
     $entry=@{runId=$runId;requestId=$BatchId;packetSha256=$hash;packetPath=$packetPath;ackPath=(Join-Path $batchPath ('owned-group-'+$runId+'.ack.json'));packet=$packet;ownershipId=$g.ownershipId;observer=$retained;observation=$retained.Observe();emptyConfirmed=$false;released=$false}
     $groups[$runId]=$entry
     # Re-read after handle verification. The ACK authenticates precisely the
     # immutable packet whose handles were duplicated from our direct manager.
     if((Get-FileHash -LiteralPath $packetPath -Algorithm SHA256).Hash.ToLowerInvariant() -cne $hash){throw 'Owned group packet changed before ACK.'}
     NewSupervisorJson (Join-Path $batchPath ('owned-group-'+$runId+'.ack.json')) ([ordered]@{schemaVersion=1;batchId=$BatchId;requestId=$BatchId;runId=$runId;ownershipId=$g.ownershipId;packetSha256=$hash;status='ORIGINAL_HANDLES_RETAINED'})
    }
   }
   # Observe releases an exited child reference, but keep original Job/lease
   # duplicates until worker exit and current reservation finalization finish.
   foreach($entry in $groups.Values){$entry.observation=$entry.observer.Observe();$entry.emptyConfirmed=$entry.observer.WaitForRunEmpty(0)}
   # Test branch deliberately never interrupts the parent observation loop.
   # Missing/not-ready evidence is polled; a mismatch cancels this test only.
   if($testEnabled -and !$testFinished -and $groups.Count -gt 0){
    try{
     $testStage='PLAN_AND_OWNERSHIP'
     if($groups.Count -ne 1){throw 'multiple groups outside single-run test'}
     foreach($pair in @(@('-BatchId',$BatchId),@('-RunCount','1'),@('-DurationSeconds','60'),@('-Seed','20261215'),
       @('-SeedMode','fixed'),@('-GoalId','TABLE01_02'),@('-PolicyId','goal'),@('-TutorialMode','skip'),
       @('-LoadSlot','0'),@('-SaveSlot','0'),@('-PlannedStopAfterSeconds','0'),@('-WatchdogTestAfterStage1Seconds','0'),@('-ExecutionManager','development-v4'))){
       if(!(TestExactWorkerArgument $StartInfo $pair[0] $pair[1])){throw 'worker command differs from approved single 60-second plan'}
     }
     if(@($StartInfo.ArgumentList|Where-Object {$_ -ceq '-OwnedWorker'}).Count -ne 1){throw 'direct worker argument missing or duplicated'}
     $entry=@($groups.Values)[0];$run=$entry.runId
     $batchFile=Join-Path $batchPath 'batch-request.json';$attemptFile=Join-Path $batchPath ('worker-creation-'+$run+'.json')
     $activeFile=Join-Path $runPath 'active-run.json';$runDir=Join-Path $runPath $run
     $batchOwnerFile=Join-Path $runPath 'active-batch.json';$uiFile=Join-Path $runPath ('ui-requests\'+$BatchId+'.json');$ownerFile=Join-Path $runPath ('shared-worker-'+$BatchId+'.json');$requestFile=Join-Path $runDir 'request.json'
     $playerLog=Join-Path $runDir 'player.log';$eventLog=Join-Path $runDir 'simulation-events-v1.jsonl'
     $stopFile=Join-Path $runPath ('ui-requests\'+$BatchId+'-stop-request.json')
     $stopPaths=@($stopFile,(Join-Path $batchPath 'stop-current.json'),(Join-Path $batchPath 'stop-after-current.json'),(Join-Path $runDir 'stop-request.json'))
     foreach($stopPath in $stopPaths){if(Test-Path -LiteralPath $stopPath){throw 'user stop already requested; test cancelled'}}
     if((Test-Path -LiteralPath $batchFile -PathType Leaf) -and (Test-Path -LiteralPath $attemptFile -PathType Leaf) -and
        (Test-Path -LiteralPath $entry.ackPath -PathType Leaf) -and (Test-Path -LiteralPath $activeFile -PathType Leaf) -and
        (Test-Path -LiteralPath $playerLog -PathType Leaf) -and (Test-Path -LiteralPath $eventLog -PathType Leaf) -and
        (Test-Path -LiteralPath $batchOwnerFile -PathType Leaf) -and (Test-Path -LiteralPath $uiFile -PathType Leaf) -and
        (Test-Path -LiteralPath $ownerFile -PathType Leaf) -and (Test-Path -LiteralPath $requestFile -PathType Leaf)){
      foreach($path in @($batchPath,$runDir,$playerLog,$eventLog,$entry.packetPath,$entry.ackPath,$activeFile,$batchOwnerFile,$uiFile,$ownerFile,$requestFile)){
       if((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'test evidence reparse rejected'}
      }
      # Bind bytes before parsing; check after semantic validation and before request.
      $proofPaths=[ordered]@{plan=$batchFile;uiIntent=$uiFile;uiOwner=$ownerFile;batchOwner=$batchOwnerFile;
       activeRun=$activeFile;runRequest=$requestFile;attempt=$attemptFile;packet=$entry.packetPath;ack=$entry.ackPath}
      $proof=[ordered]@{}
      foreach($name in $proofPaths.Keys){
       $path=$proofPaths[$name];$item=Get-Item -LiteralPath $path -Force -ErrorAction Stop
       if($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'initial proof file invalid'}
       $proof[$name]=(Get-FileHash -LiteralPath $path -Algorithm SHA256 -ErrorAction Stop).Hash.ToLowerInvariant()
      }
      $plan=ReadSupervisorJson $batchFile;$attempt=ReadSupervisorJson $attemptFile;$ack=ReadSupervisorJson $entry.ackPath;$active=ReadSupervisorJson $activeFile
      $ui=ReadSupervisorJson $uiFile;$batchOwner=ReadSupervisorJson $batchOwnerFile;$owner=ReadSupervisorJson $ownerFile;$runRequest=ReadSupervisorJson $requestFile
      $attempts=@([IO.Directory]::EnumerateFiles($batchPath,'worker-creation-*.json',[IO.SearchOption]::TopDirectoryOnly))
      if($plan.schemaVersion -ne 2 -or $plan.batchId -cne $BatchId -or $plan.requestId -cne $BatchId -or @($plan.steps).Count -ne 1 -or
         $attempts.Count -ne 1 -or $attempt.runId -cne $run -or $attempt.batchId -cne $BatchId -or $attempt.requestId -cne $BatchId -or $attempt.creationAttempted -ne $true){throw 'current creation coverage mismatch'}
      $step=$plan.steps[0]
      if($plan.seedMode -cne 'fixed' -or $plan.baseSeed -ne 20261215 -or
         !(TestExactWorkerArgument $StartInfo '-BuildId' ([string]$step.buildId))){throw 'worker build or seeded plan mismatch'}
      if($ui.schemaVersion -ne 2 -or $ui.requestId -cne $BatchId -or $ui.batchId -cne $BatchId -or
         $ui.route -cne 'SHARED_SINGLE_V2' -or $ui.runCount -ne 1 -or $ui.seedMode -cne 'fixed' -or
         ($ui|ConvertTo-Json -Depth 20 -Compress) -cne ($batchOwner|ConvertTo-Json -Depth 20 -Compress)){
         throw 'immutable UI request and active batch owner mismatch'
      }
      foreach($field in @('buildId','seed','seconds','goalId','policyId','tutorialMode','loadSlot','saveSlot','buildHash','manifestHash')){
       if(($ui.$field|ConvertTo-Json -Depth 20 -Compress) -cne ($step.$field|ConvertTo-Json -Depth 20 -Compress)){throw 'UI request differs from current step'}
      }
      foreach($field in $step.PSObject.Properties.Name){
       if($field -cne 'logPath' -and ($runRequest.$field|ConvertTo-Json -Depth 20 -Compress) -cne ($step.$field|ConvertTo-Json -Depth 20 -Compress)){throw 'run request differs from current step'}
      }
      if($runRequest.logPath -cne (Join-Path $runDir 'player.log')){throw 'run log ownership mismatch'}
      $self=[Diagnostics.Process]::GetCurrentProcess()
      try{
       if($owner.batchId -cne $BatchId -or $owner.route -cne 'SHARED_SINGLE_V2' -or [int]$owner.pid -ne $self.Id -or
          [long]$owner.startUtcTicks -ne $self.StartTime.ToUniversalTime().Ticks -or
          ![string]::Equals([string]$owner.exe,$self.MainModule.FileName,[StringComparison]::OrdinalIgnoreCase)){
        throw 'direct UI-started supervisor owner mismatch'
       }
      } finally {$self.Dispose()}
      if($step.runId -cne $run -or $step.requestId -cne $BatchId -or $step.seconds -ne 60 -or $step.seed -ne 20261215 -or
         $step.goalId -cne 'TABLE01_02' -or $step.policyId -cne 'goal' -or $step.tutorialMode -cne 'skip' -or
         $step.profile -cne 'fresh-temporary-no-slots' -or $step.loadSlot -ne 0 -or $step.saveSlot -ne 0 -or
         $step.plannedStopAfterSeconds -ne 0 -or $step.watchdogTestAfterStage1Seconds -ne 0){throw 'current step is not the scoped plan'}
      if($step.buildId -cnotmatch '^(?!0{32}$)[a-f0-9]{32}$' -or $step.buildHash -cnotmatch '^[a-f0-9]{64}$' -or $step.manifestHash -cnotmatch '^[a-f0-9]{64}$'){throw 'build identity malformed'}
      $build=Join-Path (Split-Path -Parent $runPath) ('QABuilds\'+$step.buildId)
      $expectedExe=Join-Path $build 'PandaRestaurant-Autoplay-QA.exe';$manifest=Join-Path $build 'qa-build-evidence.json';$buildResult=Join-Path $build 'build-result.json'
      foreach($path in @($build,$expectedExe,$manifest,$buildResult)){if((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'test build reparse rejected'}}
      foreach($pair in @(@('buildResult',$buildResult),@('exe',$expectedExe),@('manifest',$manifest))){
       $proofPaths[$pair[0]]=$pair[1]
       $proof[$pair[0]]=(Get-FileHash -LiteralPath $pair[1] -Algorithm SHA256 -ErrorAction Stop).Hash.ToLowerInvariant()
      }
      $buildInfo=ReadSupervisorJson $buildResult
      if($buildInfo.buildId -cne $step.buildId -or $buildInfo.status -cne 'Succeeded' -or $buildInfo.errors -ne 0 -or
         $buildInfo.developmentValidationBuild -ne $true -or $buildInfo.playerExecutionApproved -ne $false -or
         ![string]::Equals($expectedExe,$step.exe,[StringComparison]::OrdinalIgnoreCase) -or
         (Get-FileHash -LiteralPath $expectedExe -Algorithm SHA256).Hash.ToLowerInvariant() -cne $step.buildHash -or
         (Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash.ToLowerInvariant() -cne $step.manifestHash){throw 'development build identity or content mismatch'}
      if($ack.schemaVersion -ne 1 -or $ack.batchId -cne $BatchId -or $ack.requestId -cne $BatchId -or $ack.runId -cne $run -or
         $ack.ownershipId -cne $entry.ownershipId -or $ack.packetSha256 -cne $entry.packetSha256 -or
         $ack.status -cne 'ORIGINAL_HANDLES_RETAINED' -or (Get-FileHash -LiteralPath $entry.packetPath -Algorithm SHA256).Hash.ToLowerInvariant() -cne $entry.packetSha256){throw 'exact retained ACK mismatch'}
      $obs=$entry.observer.Observe()
      if(($active.request|ConvertTo-Json -Depth 20 -Compress) -cne ($runRequest|ConvertTo-Json -Depth 20 -Compress) -or
         $active.log -cne $runRequest.logPath -or $active.exe -cne $step.exe -or
         $active.runId -cne $run -or $active.pid -ne $obs.childPid -or ([string]$active.startUtcTicks) -cne $obs.childStartUtcTicks -or
         $obs.managerPid -ne $record.managerIdentity.managerPid -or $obs.managerStartUtcTicks -cne $record.managerIdentity.managerStartUtcTicks -or
         ![string]::Equals($obs.childImage,$expectedExe,[StringComparison]::OrdinalIgnoreCase) -or !$entry.observer.IsLeaseFor((Join-Path $runPath 'launch.lock'))){throw 'retained worker/player identity mismatch'}
      if($obs.managerExitObserved -or $obs.childExitObserved -or $obs.active -lt 1 -or [QaNotificationSupervisor]::WaitDirectManager($managerHandle,0)){throw 'manager or player already exited'}
      if((Get-Item -LiteralPath $playerLog).Length -gt 16777216 -or (Get-Item -LiteralPath $eventLog).Length -gt 16777216){throw 'live evidence exceeds bounded read'}
      $testStage='LIVE_EVENT_SNAPSHOT'
       $lines=@(ReadCompleteLiveTestLines $eventLog);
       $testStage='LIVE_EVENT_VALIDATE'
       if($lines.Count -gt 0){
       $start=$lines[0]|ConvertFrom-Json
       if($start.type -cne 'START' -or $start.runId -cne $run -or $start.buildSha256 -cne $step.buildHash -or
          $start.contentSha256 -cne $step.manifestHash -or $start.policy -cne 'goal' -or $start.seed -ne 20261215 -or
          $start.goalId -cne 'TABLE01_02' -or $start.durationSeconds -ne 60 -or $start.tutorialMode -cne 'skip'){throw 'Player START identity mismatch'}
       $last=$lines[-1]|ConvertFrom-Json
       if($last.type -cin @('END','ABNORMAL_FINISH') -or (Test-Path -LiteralPath (Join-Path $runDir 'run-result.json'))){throw 'Player finished before test'}
       $testStage='LIVE_PLAYER_LOG_SNAPSHOT'
        $text=(@(ReadCompleteLiveTestLines $playerLog) -join "`n")
       if([regex]::IsMatch($text,'(?m)^AP01_STAGE1_AUTOPLAY_STARTED '+[regex]::Escape($run)+'\r?$')){
        $testStage='INTENT_AND_FINAL_RECHECK'
         # Reject changes during validation before writing the immutable intent.
        AssertTestProofUnchanged $proofPaths $proof $stopPaths
        $sha=[Security.Cryptography.SHA256]::Create()
        try{$startHash=([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes([string]$lines[0])))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
        $testFinished=$true
        $intent=[ordered]@{schemaVersion=1;batchId=$BatchId;runId=$run;ownershipId=$entry.ownershipId;packetSha256=$entry.packetSha256;
         managerPid=$obs.managerPid;managerStartUtcTicks=$obs.managerStartUtcTicks;source='DIRECT_RETAINED_MANAGER_HANDLE';
         action='REQUEST_MANAGER_TERMINATION';proofSha256=$proof;startRecordSha256=$startHash;
         observedUtc=[DateTime]::UtcNow.ToString('o');scope='test request only; termination cause may be unknown'}
        $intentPath=Join-Path $stateDirectory 'manager-death-test-intent.json'
        NewSupervisorJson $intentPath $intent
        $storedIntent=ReadSupervisorJson $intentPath
        if([Convert]::ToBase64String([IO.File]::ReadAllBytes($intentPath)) -cne [Convert]::ToBase64String([Text.UTF8Encoding]::new($false).GetBytes(($intent|ConvertTo-Json -Depth 14)))){throw 'written intent differs from approved proof'}
        $intentHash=(Get-FileHash -LiteralPath $intentPath -Algorithm SHA256).Hash.ToLowerInvariant()
        $record.managerDeathTest.intentWritten=$true
        # No evidence is weakened by writing intent: same files, START line,
        # Stage1 signal, ownership and every Stop channel are rechecked.
        AssertTestProofUnchanged $proofPaths $proof $stopPaths
        if((Get-Item -LiteralPath $intentPath -Force -ErrorAction Stop).Attributes -band [IO.FileAttributes]::ReparsePoint -or
           (Get-FileHash -LiteralPath $intentPath -Algorithm SHA256 -ErrorAction Stop).Hash.ToLowerInvariant() -cne $intentHash){throw 'test intent changed after approval'}
        $attemptsAgain=@([IO.Directory]::EnumerateFiles($batchPath,'worker-creation-*.json',[IO.SearchOption]::TopDirectoryOnly))
        if($attemptsAgain.Count -ne 1 -or $groups.Count -ne 1){throw 'creation coverage changed before test invocation'}
        $again=@(ReadCompleteLiveTestLines $eventLog)
        if($again.Count -eq 0 -or $again[0] -cne $lines[0] -or (Test-Path -LiteralPath (Join-Path $runDir 'run-result.json'))){throw 'Player stream changed or finished before test invocation'}
        $lastAgain=$again[-1]|ConvertFrom-Json
        if($lastAgain.type -cin @('END','ABNORMAL_FINISH') -or ![regex]::IsMatch((@(ReadCompleteLiveTestLines $playerLog) -join "`n"),'(?m)^AP01_STAGE1_AUTOPLAY_STARTED '+[regex]::Escape($run)+'\r?$')){throw 'Player readiness lost before test invocation'}
        $recheck=$entry.observer.Observe()
        if($recheck.managerExitObserved -or $recheck.childExitObserved -or $recheck.active -lt 1 -or
           $recheck.managerPid -ne $obs.managerPid -or $recheck.managerStartUtcTicks -cne $obs.managerStartUtcTicks -or
           $recheck.childPid -ne $obs.childPid -or $recheck.childStartUtcTicks -cne $obs.childStartUtcTicks -or
           !$entry.observer.IsLeaseFor((Join-Path $runPath 'launch.lock')) -or [QaNotificationSupervisor]::WaitDirectManager($managerHandle,0)){
         throw 'current test ownership or stop state changed before request'
        }
        $testStage='REQUEST_TERMINATION'
        $requested=$false;$requestError=$null;$record.managerDeathTest.methodInvoked=$true
        try{$entry.observer.RequestRetainedManagerTerminationForTest();$requested=$true}catch{$requestError=$_.Exception.GetType().Name}
        $record.managerDeathTest.requested=$requested;$record.managerDeathTest.error=$requestError
        $record.managerDeathTest.terminationCause=if($requested){'UNKNOWN_AFTER_FORCE_REQUEST'}else{'UNKNOWN_NO_CONFIRMED_REQUEST'}
        try{
         NewSupervisorJson (Join-Path $stateDirectory 'manager-death-test-request.json') ([ordered]@{schemaVersion=1;batchId=$BatchId;runId=$run;methodInvoked=$true;requested=$requested;error=$requestError;terminationCause=$record.managerDeathTest.terminationCause;observedUtc=[DateTime]::UtcNow.ToString('o')})
         $record.managerDeathTest.resultFileWritten=$true
        }catch{$record.managerDeathTest.resultWriteError=$_.Exception.GetType().Name}
       }
      }
     }
    }catch{
     $testFinished=$true
     $record.managerDeathTest.error=$_.Exception.GetType().Name
     $record.managerDeathTest.errorStage=$testStage
     $record.managerDeathTest.innerErrorType=if($_.Exception.InnerException){$_.Exception.InnerException.GetType().Name}else{$null}
     try{NewSupervisorJson (Join-Path $stateDirectory 'manager-death-test-skipped.json') ([ordered]@{schemaVersion=1;batchId=$BatchId;status='SKIPPED_OR_UNCONFIRMED';error=$record.managerDeathTest.error;errorStage=$testStage;innerErrorType=$record.managerDeathTest.innerErrorType;observedUtc=[DateTime]::UtcNow.ToString('o')})}catch{}
    }
   }
   $managerExited=[QaNotificationSupervisor]::WaitDirectManager($managerHandle,0)
   if($managerExited){break}
   if($watch.ElapsedMilliseconds -ge $ManagerTimeoutMs){throw [TimeoutException]::new('Owned manager exceeded parent observation deadline; retain direct owner, no replacement manager.')}
   Start-Sleep -Milliseconds 25
  }
 }catch{
  $failure=$_.Exception
  # One cooperative request through the existing manager control path. Do not
  # kill/restart a manager merely because its observation/ACK failed.
  if($managerHandle -ne [IntPtr]::Zero){
   try{
    if(![QaNotificationSupervisor]::WaitDirectManager($managerHandle,0)){
     $stopPath=Join-Path $runPath ('ui-requests\'+$BatchId+'-stop-request.json')
     $stop=ReadSupervisorJson $stopPath
     if(!$stop){NewSupervisorJson $stopPath ([ordered]@{schemaVersion=1;requestId=$BatchId;batchId=$BatchId;action='STOP_CURRENT_AND_REMAINING'})}
     elseif($stop.requestId -cne $BatchId -or $stop.batchId -cne $BatchId -or $stop.action -cne 'STOP_CURRENT_AND_REMAINING'){throw 'Existing manager stop identity mismatch.'}
     $stopClock=[Diagnostics.Stopwatch]::StartNew()
     while($stopClock.ElapsedMilliseconds -lt $DrainWaitMs -and ![QaNotificationSupervisor]::WaitDirectManager($managerHandle,0)){
      foreach($entry in $groups.Values){$entry.observation=$entry.observer.Observe();$entry.emptyConfirmed=$entry.observer.WaitForRunEmpty(0)}
      Start-Sleep -Milliseconds 25
     }
    }
   }catch{$failure.Data['QaSupervisorStopObservationError']=$_.Exception.Message}
  }
 }
 finally{
  if($managerHandle -ne [IntPtr]::Zero){try{$managerExited=[QaNotificationSupervisor]::WaitDirectManager($managerHandle,0);if($managerExited){$managerExitCode=[QaNotificationSupervisor]::DirectManagerExitCode($managerHandle)}}catch{if(!$failure){$failure=$_.Exception}}}
  $normalRelease=$false;$noCreation=$false;$shouldDispose=$false;$recordWriteOk=$false
  if($managerExited){
   foreach($entry in $groups.Values){
    if(!$entry.emptyConfirmed){
     try{$entry.observer.RequestOwnedTerminationAfterManagerExit();$entry.emptyConfirmed=$entry.observer.WaitForEmpty($DrainWaitMs);$entry.observation=$entry.observer.Observe()}
     catch{if(!$failure){$failure=$_.Exception};$entry.error=$_.Exception.Message}
    }
   }
   try{
    $attempts=@();if(Test-Path -LiteralPath $batchPath -PathType Container){$attempts=@([IO.Directory]::EnumerateFiles($batchPath,'worker-creation-*.json',[IO.SearchOption]::TopDirectoryOnly)|Select-Object -First 101)}
    if($attempts.Count -gt 100){throw 'Creation coverage exceeded reviewed limit.'}
    $covered=$attempts.Count -eq $groups.Count
    $attemptRecords=[Collections.Generic.List[object]]::new()
    foreach($attemptPath in $attempts){$a=ReadSupervisorJson $attemptPath;if(!$a -or $a.schemaVersion -ne 1 -or $a.batchId -cne $BatchId -or $a.requestId -cne $BatchId -or $a.runId -cnotmatch '^(?!0{32}$)[a-f0-9]{32}$' -or [IO.Path]::GetFileName($attemptPath) -cne ('worker-creation-'+$a.runId+'.json') -or !$a.creationAttempted -or !$groups.ContainsKey([string]$a.runId)){$covered=$false;break};$attemptRecords.Add(@{runId=$a.runId;path=$attemptPath;sha256=(Get-FileHash -LiteralPath $attemptPath -Algorithm SHA256).Hash.ToLowerInvariant()})}
    $terminal=ReadSupervisorJson (Join-Path $batchPath 'worker-terminal.json');$summary=ReadSupervisorJson (Join-Path $batchPath 'batch-summary.json')
    $noCreation=$terminal -and $terminal.batchId -ceq $BatchId -and $terminal.requestId -ceq $BatchId -and $terminal.playerCreationAttempted -eq $false
    $normalRelease=$false
    $normalCandidate=$summary -and $summary.schemaVersion -eq 2 -and $summary.batchId -ceq $BatchId -and $summary.requestId -ceq $BatchId -and $summary.occupancyState -ceq 'RELEASE_CONFIRMED' -and $summary.reservationReleaseConfirmed -eq $true
    if($normalCandidate){
     # The core writes its summary before its release transaction. A summary
     # alone cannot prove that marker removal and the transaction completed.
     # Inspect only this request's receipt; shared marker/gate existence is an
     # additional refusal condition, never permission to change old records.
     $receipt=ReadSupervisorJson (Join-Path $batchPath 'batch-release.json')
     $gatesAbsent=$true
     foreach($name in @('active-run.json','active-batch.json','release-in-progress.json','batch-release-in-progress.json')){if(Test-Path -LiteralPath (Join-Path $runPath $name)){$gatesAbsent=$false;break}}
     $normalRelease=$gatesAbsent -and $receipt -and $receipt.schemaVersion -eq 1 -and $receipt.batchId -ceq $BatchId -and $receipt.requestId -ceq $BatchId -and $receipt.status -ceq 'RELEASE_CONFIRMED' -and $receipt.summarySha256 -ceq (Get-FileHash -LiteralPath (Join-Path $batchPath 'batch-summary.json') -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    $record.creationCoverage=if($noCreation){'NO_PLAYER_CREATION_RECORDED'}elseif($attempts.Count -gt 0 -and $covered){'ALL_RECORDED_ATTEMPTS_ACKNOWLEDGED'}elseif($normalRelease){'WORKER_NORMAL_RELEASE_CONFIRMED'}else{'UNKNOWN'}
    $record.creationAttemptCount=$attempts.Count;$record.groupPacketCount=$groups.Count;$record.creationAttempts=@($attemptRecords.ToArray());$record.creationCoverageComplete=($attempts.Count -gt 0 -and $covered)
    $allEmpty=@($groups.Values|Where-Object {!$_.emptyConfirmed}).Count -eq 0
    $releaseKnown=$allEmpty -and ($noCreation -or $normalRelease -or ($attempts.Count -gt 0 -and $covered))
   }catch{if(!$failure){$failure=$_.Exception}}
  }
  $record.managerExitObserved=$managerExited;$record.managerExitCode=$managerExitCode
  if($managerExited){$record.managerExitEvidence=[ordered]@{source='DIRECT_CREATED_MANAGER_HANDLE_WAIT';exitConfirmed=$true;pid=$record.managerPid;imagePath=$record.managerIdentity.managerImage;startUtcTicks=$record.managerIdentity.managerStartUtcTicks;exitCode=$managerExitCode;observedUtc=[DateTime]::UtcNow.ToString('o')}}
  $record.occupancyState=if($managerExited -and $releaseKnown){'RELEASE_CONFIRMED'}else{'OCCUPANCY_UNCONFIRMED'}
  $record.groups=@($groups.Values|ForEach-Object{[ordered]@{runId=$_.runId;requestId=$_.requestId;ownershipId=$_.ownershipId;packetSha256=$_.packetSha256;packetPath=$_.packetPath;ackPath=$_.ackPath;emptyConfirmed=$_.emptyConfirmed;released=$_.released;observation=$_.observation;error=$_.error}})
  if($releaseKnown -and $managerExited){
   if($normalRelease){$record.reservationReleaseConfirmed=$true;$record.reservationReleaseState='WORKER_RELEASE_CONFIRMED';$shouldDispose=$true}
   elseif($noCreation){$record.reservationReleaseState='NOT_STARTED_CURRENT_REQUEST';$shouldDispose=$true}
   else{
    $record.reservationRecoveryRequired=$true
    if($FinalizeCurrentBatch -and $record.creationCoverageComplete -and $groups.Count -gt 0){
     try{
      # Persist physical exit facts before asking the common finalizer to touch
      # this current batch. The callback must revalidate IDs, hashes and lease.
      NewSupervisorJson (Join-Path $stateDirectory 'supervisor-occupancy.json') $record
      $lease=@($groups.Values)[0].observer
      if(!$lease.IsLeaseFor((Join-Path $runPath 'launch.lock'))){throw 'Retained original common lease unavailable before finalization.'}
      $outcome=& $FinalizeCurrentBatch $lease $record @($groups.Values)
      if(!$outcome -or $outcome.reservationReleaseConfirmed -ne $true){throw 'Current batch finalization did not confirm reservation release.'}
      $record.currentFinalization=$outcome;$record.reservationReleaseConfirmed=$true;$record.reservationReleaseState='SUPERVISOR_CURRENT_RELEASE_CONFIRMED';$record.reservationRecoveryRequired=$false;$shouldDispose=$true
     }catch{if(!$failure){$failure=$_.Exception};$record.reservationReleaseState='CURRENT_FINALIZATION_FAILED'}
    }else{$record.reservationReleaseState='CURRENT_FINALIZATION_REQUIRED'}
   }
  }
  $record.finishedUtc=[DateTime]::UtcNow.ToString('o');if($failure){$record.error=$failure.Message}
  if($shouldDispose){
   try{
    $occupancyPath=Join-Path $stateDirectory 'supervisor-occupancy.json'
    if(![IO.File]::Exists($occupancyPath)){NewSupervisorJson $occupancyPath $record}
    foreach($entry in $groups.Values){$entry.observer.Dispose();$entry.observation=$entry.observer.Snapshot();$entry.released=$true;$entry.observer=$null}
   }catch{if(!$failure){$failure=$_.Exception};$failure.Data['QaSupervisorLeaseReleaseError']=$_.Exception.Message}
  }
  $record.groups=@($groups.Values|ForEach-Object{[ordered]@{runId=$_.runId;requestId=$_.requestId;ownershipId=$_.ownershipId;packetSha256=$_.packetSha256;packetPath=$_.packetPath;ackPath=$_.ackPath;emptyConfirmed=$_.emptyConfirmed;released=$_.released;observation=$_.observation;error=$_.error}})
  if($failure){$record.error=$failure.Message}
  try{NewSupervisorJson (Join-Path $stateDirectory 'supervisor-result.json') $record;$recordWriteOk=$true}catch{if(!$failure){$failure=$_.Exception};$failure.Data['QaSupervisorRecordWriteError']=$_.Exception.Message}
  if($failure -or $record.occupancyState -cne 'RELEASE_CONFIRMED' -or $record.reservationRecoveryRequired){
   if(!$failure){$failure=[InvalidOperationException]::new('Manager occupancy or creation coverage remains unconfirmed; no reservation released.')}
   $failure.Data['QaOccupancyUnconfirmed']=($record.occupancyState -cne 'RELEASE_CONFIRMED');$failure.Data['QaSupervisorEvidence']=$record
   $failure.Data['QaReservationRecoveryRequired']=$record.reservationRecoveryRequired
   if(!$managerExited){$failure.Data['QaOwnedManagerProcess']=$manager;$failure.Data['QaOwnedManagerHandleValue']=$managerHandle.ToInt64()}
   $retained=@($groups.Values|Where-Object {!$_.released});if($retained.Count -gt 0){$failure.Data['QaRetainedOwnedGroups']=$retained}
  }
  if($manager -and $managerExited){$manager.Dispose()}
 }
 if($failure){throw $failure}
 return [int]$managerExitCode
}
