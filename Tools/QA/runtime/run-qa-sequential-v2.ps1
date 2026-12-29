param(
 [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{32}$')][string]$BuildId,
 [ValidateScript({ $_ -cmatch '^(?!0{32}$)[0-9a-f]{32}$' })][string]$BatchId,
 [ValidateRange(1,100)][int]$RunCount=2,
 [ValidateRange(1,2147483647)][int]$Seed=20261215,
 [ValidateRange(1,3600)][int]$DurationSeconds=45,
 [ValidateSet('fixed','increment')][string]$SeedMode='fixed',
 [ValidateSet('TABLE01_01','TABLE01_02','TABLE01_05')][string]$GoalId='TABLE01_02',
 [ValidateSet('goal','operations','slow','saving','explore','persona-efficient','persona-random-buy','persona-saver','persona-spender','persona-collector','persona-staff','persona-active','persona-relaxed','persona-explorer','persona-stress')][string]$PolicyId='goal',
 [ValidateSet('skip','observe-complete')][string]$TutorialMode='skip',
 [ValidateSet('off','on')][string]$PsychologyMode='off',
 [ValidateSet('base','conservative','positive')][string]$PsychologyScenario='base',
 [ValidateSet('continue','stop-at-threshold')][string]$PsychologyRiskMode='continue',
 [ValidateRange(0,3)][int]$LoadSlot=0,
 [ValidateRange(0,3)][int]$SaveSlot=0,
 [ValidateRange(0,659)][int]$PlannedStopAfterSeconds=0,
 [ValidateRange(0,30)][int]$WatchdogTestAfterStage1Seconds=0,
 [ValidateSet('legacy','joblist-v3','observe-job-v3','development-v4')][string]$ExecutionManager='legacy',
 [ValidateSet('none','business-stall','growth-stall','model-end')][string]$RuntimeDiagnostic='none',
 [string]$VerificationSlotScope='',
 [string]$ChipDiagnosticInput='',
 [string]$ChipDiagnosticSha256='',
 [string]$TerminationJson='',
 [ValidateSet('true','false')][string]$SoundEnabled='true',
 [string]$RandomConfigurationSeed='',
 [ValidateSet('true','false')][string]$SkipIntro='',
 [ValidateSet('NORMAL_PLAY','UI_FOCUS','DIAGNOSTIC')][string]$ExecutionPurpose='',
 [ValidateSet('true','false')][string]$UiObservation='',
 [ValidateSet('true','false')][string]$UiDiagnostic='',
 [string]$TestPurchaseJson='',
 [ValidateSet('none','all-spends','restore')][string]$CommerceDiagnostic='none',
 [switch]$OwnedWorker
)
$ErrorActionPreference='Stop'
$qaPaths=Join-Path $PSScriptRoot '..\qa-paths.ps1'
if(!(Test-Path -LiteralPath $qaPaths -PathType Leaf) -or ((Get-Item -LiteralPath $qaPaths -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or (Get-FileHash -LiteralPath $qaPaths -Algorithm SHA256).Hash -cne '50C2E35A3376A0675C82221F52AE1831BD83DEBA9D3D20C98DF91945F91B8A9F'){throw 'Reviewed repository path helper missing or changed.'}
. $qaPaths
$toolchain=[ordered]@{projectRoot=(Get-QaIntegratedProjectRoot);powershell=(Assert-QaIntegratedTool 'powershell' (Join-Path $PSHOME 'pwsh.exe'))}

$controlledDiagnostic=$RuntimeDiagnostic -cne 'none' -or ![string]::IsNullOrEmpty($ChipDiagnosticInput)
$configuredRun=$TerminationJson -ne ''
$commerceControlled=$CommerceDiagnostic -cne 'none'
if($commerceControlled -and ($configuredRun -or $controlledDiagnostic -or $ExecutionManager -cne 'development-v4' -or
   $RunCount -ne 1 -or $DurationSeconds -ne 60 -or $SeedMode -cne 'fixed' -or $GoalId -cne 'TABLE01_02' -or
   $TutorialMode -cne 'skip' -or $PsychologyMode -cne 'off' -or $PsychologyScenario -cne 'base' -or $PsychologyRiskMode -cne 'continue' -or
   $ExecutionPurpose -cne 'DIAGNOSTIC' -or $UiDiagnostic -cne 'false' -or $TestPurchaseJson -eq '' -or
   $VerificationSlotScope -cnotmatch '^(?!0{32}$)[a-f0-9]{32}$' -or
   ($CommerceDiagnostic -ceq 'all-spends' -and ($LoadSlot -ne 0 -or $SaveSlot -ne 1)) -or
   ($CommerceDiagnostic -ceq 'restore' -and ($LoadSlot -ne 1 -or $SaveSlot -ne 0)))){throw 'Commerce diagnostic requires its exact private slot plan.'}
$uiOptionCount=@(@($ExecutionPurpose,$UiObservation,$UiDiagnostic)|Where-Object {$_ -ne ''}).Count
if($uiOptionCount -ne 0 -and ($uiOptionCount -ne 3 -or (!$configuredRun -and !$commerceControlled))){throw 'UI observation settings require a complete explicit configured-run triple.'}
if(!$configuredRun -and ($DurationSeconds -lt 30 -or $RandomConfigurationSeed -ne '' -or $SoundEnabled -cne 'true' -or $SkipIntro -ne '')){throw 'New run options require explicit termination conditions; legacy duration remains at least 30 seconds.'}
if($configuredRun -and ($controlledDiagnostic -or $VerificationSlotScope -ne '' -or $ExecutionManager -cne 'development-v4' -or $PlannedStopAfterSeconds -ne 0 -or $WatchdogTestAfterStage1Seconds -ne 0 -or $RunCount -gt 10 -or [long]$RunCount*$DurationSeconds -gt 3600)){
 throw 'Configured runs require the existing development route without controlled diagnostic timers or inputs.'
}
if($configuredRun){foreach($flag in @('PANDA_QA_UI_INTEGRATION','PANDA_QA_DEVELOPMENT_VALIDATION','PANDA_QA_SUPPRESS_LEGACY_REQUESTS')){
 if([Environment]::GetEnvironmentVariable($flag) -cne '1'){throw 'BLOCKED: configured QA execution arm missing.'}
}}
if($RuntimeDiagnostic -cnotin @('none','business-stall','growth-stall','model-end') -or
   ($VerificationSlotScope -ne '' -and ($VerificationSlotScope -cnotmatch '^(?!0{32}$)[a-f0-9]{32}$' -or $RunCount -ne 1 -or ($LoadSlot -eq 0 -and $SaveSlot -eq 0))) -or
   ($controlledDiagnostic -and ($ExecutionManager -cne 'development-v4' -or $RunCount -ne 1 -or $DurationSeconds -gt 240 -or $SeedMode -cne 'fixed' -or
    $GoalId -cne 'TABLE01_02' -or $TutorialMode -cne 'skip' -or $LoadSlot -ne 0 -or $SaveSlot -ne 0 -or $VerificationSlotScope -ne '' -or
    ($RuntimeDiagnostic -cne 'none' -and $ChipDiagnosticInput -ne '')))){throw 'BLOCKED: controlled diagnostic or verification slot scope differs.'}
if($RuntimeDiagnostic -ceq 'model-end'){
 if($PsychologyMode -cne 'on' -or $PsychologyScenario -cne 'base' -or $PsychologyRiskMode -cne 'stop-at-threshold'){throw 'Model-end diagnostic requires its bound ON/base/stop model input.'}
}elseif($controlledDiagnostic -and ($PsychologyMode -cne 'off' -or $PsychologyScenario -cne 'base' -or $PsychologyRiskMode -cne 'continue')){throw 'Controlled game diagnostic requires its default OFF model input.'}
if($ChipDiagnosticInput -ne ''){
 if($ChipDiagnosticInput -cnotmatch '^[A-Za-z0-9_.-]+\.json$' -or [IO.Path]::GetFileName($ChipDiagnosticInput) -cne $ChipDiagnosticInput -or $ChipDiagnosticSha256 -cnotmatch '^[a-f0-9]{64}$'){throw 'Chip input identity invalid.'}
 $chipPath=Join-Path (Get-QaIntegratedProjectRoot) ('Tools\QA\Inputs\'+$ChipDiagnosticInput)
 $at=$chipPath;while($at){if((Get-Item -LiteralPath $at -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Chip input path reparse rejected.'};$at=[IO.Path]::GetDirectoryName($at)}
 if((Get-FileHash -LiteralPath $chipPath -Algorithm SHA256).Hash.ToLowerInvariant() -cne $ChipDiagnosticSha256){throw 'Chip input hash mismatch.'}
}elseif($ChipDiagnosticSha256 -ne ''){throw 'Chip input hash without input name.'}
$psychologyConfigSha256=if($RuntimeDiagnostic -ceq 'model-end'){'010d818bd21b7388d0ca9ac25f3073e5d2bbc4933f016d619b6fa0af342f6721'}else{''}
$recordKind=if($controlledDiagnostic -or $VerificationSlotScope -ne '' -or $commerceControlled){'CONTROLLED_QA'}else{'OBSERVED_QA'}
$reviewedPersonaIds=@('persona-efficient','persona-random-buy','persona-saver','persona-spender','persona-collector','persona-staff','persona-active','persona-relaxed','persona-explorer','persona-stress')
if($PsychologyMode -cnotin @('off','on') -or $PsychologyScenario -cnotin @('base','conservative','positive') -or $PsychologyRiskMode -cnotin @('continue','stop-at-threshold')){throw 'BLOCKED: noncanonical psychology settings.'}
if(($PsychologyMode -ceq 'on' -or $PsychologyScenario -cne 'base' -or $PsychologyRiskMode -cne 'continue') -and
   ($PolicyId -cnotin $reviewedPersonaIds -or $ExecutionManager -cne 'development-v4' -or $TutorialMode -cne 'skip')){throw 'BLOCKED: runtime model settings require the supported development persona route.'}
if($PolicyId -ilike 'persona-*' -and $PolicyId -cnotin $reviewedPersonaIds){throw 'BLOCKED: persona ID is unknown or differently cased.'}
if($PolicyId -cin $reviewedPersonaIds){
 if($ExecutionManager -cne 'development-v4' -or (!$configuredRun -and ($RunCount -notin @(1,3,10) -or ($DurationSeconds -notin @(60,600) -and !$controlledDiagnostic) -or
    ($RunCount -eq 10 -and $DurationSeconds -eq 600) -or $TutorialMode -cne 'skip')) -or $SeedMode -cnotin @('fixed','increment') -or ($SeedMode -ceq 'increment' -and ([long]$Seed + $RunCount - 1) -gt [int]::MaxValue) -or $GoalId -cne 'TABLE01_02' -or
    !(($LoadSlot -eq 0 -and $SaveSlot -eq 0) -or ($RunCount -eq 1 -and $SeedMode -ceq 'fixed' -and (($LoadSlot -eq 0 -and $SaveSlot -ge 1 -and $SaveSlot -le 3) -or ($LoadSlot -ge 1 -and $LoadSlot -le 3 -and ($SaveSlot -eq 0 -or $SaveSlot -eq $LoadSlot))))) -or
    $PlannedStopAfterSeconds -ne 0 -or $WatchdogTestAfterStage1Seconds -ne 0){
  throw 'BLOCKED: persona requires the bounded 1/3/10 x 60 or 1/3 x 600 development plan with eligible slot conditions.'
 }
 foreach($flag in @('PANDA_QA_UI_INTEGRATION','PANDA_QA_DEVELOPMENT_VALIDATION','PANDA_QA_SUPPRESS_LEGACY_REQUESTS')){
  if([Environment]::GetEnvironmentVariable($flag) -cne '1'){throw 'BLOCKED: persona development arm missing.'}
 }
}
$goal05PreparationTrial=$ExecutionManager -ceq 'development-v4' -and
 $RunCount -eq 1 -and $Seed -eq 20261215 -and $SeedMode -ceq 'fixed' -and
 $GoalId -ceq 'TABLE01_05' -and $PolicyId -ceq 'goal' -and $TutorialMode -ceq 'skip' -and
 $PlannedStopAfterSeconds -eq 0 -and $WatchdogTestAfterStage1Seconds -eq 0 -and
 (($DurationSeconds -eq 1800 -and ($LoadSlot -eq 0 -or $LoadSlot -eq 3) -and $SaveSlot -eq 3) -or ($DurationSeconds -eq 600 -and $LoadSlot -eq 3 -and $SaveSlot -eq 3))
if($GoalId -ceq 'TABLE01_05'){
 if(!$goal05PreparationTrial){throw 'BLOCKED: goal05 preparation requires exact single 1800-second preparation or 600-second slot3 continuation.'}
 foreach($flag in @('PANDA_QA_UI_INTEGRATION','PANDA_QA_DEVELOPMENT_VALIDATION','PANDA_QA_SUPPRESS_LEGACY_REQUESTS')){
  if([Environment]::GetEnvironmentVariable($flag) -cne '1'){throw 'BLOCKED: goal05 preparation development arm missing.'}
 }
}
$script:QaPlayerCreationAttempted=$false
$script:QaReviewedCoreSha256='A2980406903BFC50F379C033155555F5DB5F578A656C8EED9E58C2FC065A3F2A'
$workspace=Get-QaIntegratedProjectRoot
$evidence=Join-Path $workspace 'QARuns\evidence'
$qa=$workspace
$runRoot=Join-Path $qa 'QARuns'
$script:QaUiRequestRoot=Join-Path $runRoot 'ui-requests'
if (!$PSBoundParameters.ContainsKey('BatchId')) { $BatchId=[Guid]::NewGuid().ToString('N') }
# An exact per-invocation diagnostic arm is never a user setting. The owned
# worker inherits only this request identity; no global environment is changed.
$stopReceiverDiagnosticRequest=[Environment]::GetEnvironmentVariable('PANDA_QA_STOP_BEFORE_RECEIVER_DIAGNOSTIC')
$stopReceiverDiagnosticArmed=![string]::IsNullOrEmpty($stopReceiverDiagnosticRequest)
if($stopReceiverDiagnosticArmed -and (
 !$PSBoundParameters.ContainsKey('BatchId') -or $stopReceiverDiagnosticRequest -cne $BatchId -or
 !$configuredRun -or $ExecutionManager -cne 'development-v4' -or $RunCount -ne 1 -or
 $ExecutionPurpose -cne 'DIAGNOSTIC' -or $UiDiagnostic -cne 'false' -or $LoadSlot -ne 0 -or $SaveSlot -ne 0 -or
 $PsychologyMode -cne 'off' -or $PsychologyScenario -cne 'base' -or $PsychologyRiskMode -cne 'continue' -or
 $TutorialMode -cne 'skip' -or $RuntimeDiagnostic -cne 'none' -or $VerificationSlotScope -ne '' -or
 $ChipDiagnosticInput -ne '' -or $PlannedStopAfterSeconds -ne 0 -or $WatchdogTestAfterStage1Seconds -ne 0)){
 throw 'BLOCKED: pre-receiver Stop diagnostic requires its exact explicit request and a single fresh configured DIAGNOSTIC run without other diagnostics.'
}
$batchDirectory=Join-Path $evidence "sequential-$BatchId"
# The user's existing UI/script entry is the parent. It launches this same
# reviewed script once as the worker; it never creates or claims the worker's
# batch directory. The worker remains the sole common-lease/state writer.
if(!$OwnedWorker){
 try{
  $parentHelpers=[ordered]@{
   'qa-owned-manager-supervisor-v1.ps1'='82C271A306847F2D50FAF36550E44B77B7686C2E7B8FA76E0AC22A426ADF35B2'
   'qa-notification-supervisor-v1.cs'='D3121E40F416BCA93E78AC75A6BC97825723DEE1CB8D225C9C49531A576ECD16'
  }
  foreach($name in $parentHelpers.Keys){$path=Join-Path $PSScriptRoot $name;if(!(Test-Path -LiteralPath $path -PathType Leaf) -or ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -cne $parentHelpers[$name]){throw 'BLOCKED: reviewed parent supervisor source missing or changed.'}}
  if((Get-Item -LiteralPath $PSCommandPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Manager entry reparse rejected.'}
  . (Join-Path $PSScriptRoot 'qa-owned-manager-supervisor-v1.ps1')
  $shellPath=Join-Path $PSHOME 'pwsh.exe'
  if(!(Test-Path -LiteralPath $shellPath -PathType Leaf) -or ((Get-Item -LiteralPath $shellPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Direct manager PowerShell executable unavailable.'}
  $worker=[Diagnostics.ProcessStartInfo]::new();$worker.FileName=$shellPath;$worker.UseShellExecute=$false;$worker.CreateNoWindow=$true
  foreach($value in @('-NoProfile','-NonInteractive','-File',$PSCommandPath,'-OwnedWorker',
   '-BuildId',$BuildId,'-BatchId',$BatchId,'-RunCount',$RunCount.ToString([Globalization.CultureInfo]::InvariantCulture),
   '-Seed',$Seed.ToString([Globalization.CultureInfo]::InvariantCulture),'-DurationSeconds',$DurationSeconds.ToString([Globalization.CultureInfo]::InvariantCulture),
   '-SeedMode',$SeedMode,'-GoalId',$GoalId,'-PolicyId',$PolicyId,'-TutorialMode',$TutorialMode,
   '-PsychologyMode',$PsychologyMode,'-PsychologyScenario',$PsychologyScenario,'-PsychologyRiskMode',$PsychologyRiskMode,
   '-LoadSlot',$LoadSlot.ToString([Globalization.CultureInfo]::InvariantCulture),'-SaveSlot',$SaveSlot.ToString([Globalization.CultureInfo]::InvariantCulture),
   '-PlannedStopAfterSeconds',$PlannedStopAfterSeconds.ToString([Globalization.CultureInfo]::InvariantCulture),
   '-WatchdogTestAfterStage1Seconds',$WatchdogTestAfterStage1Seconds.ToString([Globalization.CultureInfo]::InvariantCulture),'-RuntimeDiagnostic',$RuntimeDiagnostic,'-VerificationSlotScope',$VerificationSlotScope,'-ChipDiagnosticInput',$ChipDiagnosticInput,'-ChipDiagnosticSha256',$ChipDiagnosticSha256,'-ExecutionManager',$ExecutionManager)){$worker.ArgumentList.Add($value)}
  if($configuredRun){foreach($value in @('-TerminationJson',$TerminationJson,'-SoundEnabled',$SoundEnabled,'-RandomConfigurationSeed',$RandomConfigurationSeed)){$worker.ArgumentList.Add($value)}}
  if($SkipIntro -ne ''){$worker.ArgumentList.Add('-SkipIntro');$worker.ArgumentList.Add($SkipIntro)}
  if($ExecutionPurpose -ne ''){foreach($value in @('-ExecutionPurpose',$ExecutionPurpose,'-UiObservation',$UiObservation,'-UiDiagnostic',$UiDiagnostic)){$worker.ArgumentList.Add($value)}}
  if($TestPurchaseJson -ne ''){$worker.ArgumentList.Add('-TestPurchaseJson');$worker.ArgumentList.Add($TestPurchaseJson)}
  if($commerceControlled){$worker.ArgumentList.Add('-CommerceDiagnostic');$worker.ArgumentList.Add($CommerceDiagnostic)}
  $worker.Environment['PANDA_QA_SUPERVISED_MANAGER']='1'
  # Selecting an internal mode is not permission to weaken its prior gate.
  # The development arm must already have been explicitly present in parent.
  if($ExecutionManager -cne 'development-v4' -or [Environment]::GetEnvironmentVariable('PANDA_QA_DEVELOPMENT_VALIDATION') -cne '1'){$null=$worker.Environment.Remove('PANDA_QA_DEVELOPMENT_VALIDATION')}
  $finalizeCurrent={param($lease,$record,$groups)
   $corePath=Join-Path $PSScriptRoot 'qa-sequential-core-v2.ps1'
   if(!(Test-Path -LiteralPath $corePath -PathType Leaf) -or ((Get-Item -LiteralPath $corePath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
      (Get-FileHash -LiteralPath $corePath -Algorithm SHA256).Hash -cne $script:QaReviewedCoreSha256){throw 'Reviewed common finalization core missing, reparse or changed.'}
   . $corePath
   Invoke-QaSupervisedCurrentFinalization $lease $record $groups
  }
  $exitCode=Invoke-QaOwnedManagerSupervisor -StartInfo $worker -BatchDirectory $batchDirectory -BatchId $BatchId -RunRoot $runRoot -FinalizeCurrentBatch $finalizeCurrent
  exit $exitCode
 }catch{
  Write-Error ('Owned manager parent failed: '+$_.Exception.Message) -ErrorAction Continue
  exit 1
 }
}
if([Environment]::GetEnvironmentVariable('PANDA_QA_SUPERVISED_MANAGER') -cne '1'){throw 'BLOCKED: internal worker requires the retained-owner parent handshake.'}
# Missing acknowledgement is not permission to retry Player creation.
if(Test-Path -LiteralPath $batchDirectory){Write-Output ('DUPLICATE_REQUEST_NO_LAUNCH '+$BatchId);exit 1}
[IO.Directory]::CreateDirectory($batchDirectory)|Out-Null
# Directory creation is not an atomic request claim. Only the winner may
# publish acceptance or a terminal rejection for this request.
try {
 $claim=[IO.File]::Open((Join-Path $batchDirectory 'manager-request-claim.json'),[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
 try{$b=[Text.UTF8Encoding]::new($false).GetBytes((@{schemaVersion=1;batchId=$BatchId;requestId=$BatchId;attemptId=[guid]::NewGuid().ToString('N')}|ConvertTo-Json));$claim.Write($b,0,$b.Length);$claim.Flush($true)}finally{$claim.Dispose()}
}catch [IO.IOException]{Write-Output ('DUPLICATE_REQUEST_NO_LAUNCH '+$BatchId);exit 1}
try {
$managerGate=Join-Path $PSScriptRoot 'qa-owned-manager-gate.ps1'
if(!(Test-Path -LiteralPath $managerGate -PathType Leaf) -or ((Get-Item -LiteralPath $managerGate -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'BLOCKED: execution manager selector missing or reparse.'}
if((Get-FileHash -LiteralPath $managerGate -Algorithm SHA256).Hash -cne 'FD73695E225F74E7290FF3FC387F3CD7A6076C4CC8B462A592A54E393810E167'){throw 'Reviewed execution manager selector changed.'}
. $managerGate
$reviewedHelpers=[ordered]@{
 'qa-direct-memory-v1.ps1'='C289899580A2E9A65EE5922FC79EFBD1E83813B6664BA70BED3B95BB1338904F'
 'qa-shared-ui-plan-v1.ps1'='5B310AC464E0F291F40D7DBA69DF85E7C31F53131255F55F22212A3653C20BBD'
 'qa-editor-stop-evidence-v1.ps1'='7BE974A490DD4078D070B7E7FC92E7A2AE0E603E771AF1DCBADB5AA5CED78258'
 'qa-owned-collector-v1.ps1'='4665DCABD5762A4DCE7593971C3321BA9CD0C21C71668EDBD7FF8ED130259FB9'
}
foreach($name in $reviewedHelpers.Keys){
 $helper=Join-Path $PSScriptRoot $name
 if(!(Test-Path -LiteralPath $helper -PathType Leaf) -or ((Get-Item -LiteralPath $helper -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or (Get-FileHash -LiteralPath $helper -Algorithm SHA256).Hash -cne $reviewedHelpers[$name]){throw 'BLOCKED: reviewed helper missing or changed.'}
 . $helper
}
Assert-QaExecutionManagerSelection $ExecutionManager
if(($LoadSlot -ne 0 -or $SaveSlot -ne 0) -and ($RunCount -ne 1 -or $TutorialMode -cne 'skip' -or $PlannedStopAfterSeconds -ne 0 -or $WatchdogTestAfterStage1Seconds -ne 0)){
 throw 'Slots require one normal skip-mode run without diagnostic timers.'
}
$initialSlotTrial=$ExecutionManager -ceq 'development-v4' -and
 $RunCount -eq 1 -and $DurationSeconds -eq 60 -and $Seed -eq 20261215 -and $SeedMode -ceq 'fixed' -and
 $GoalId -ceq 'TABLE01_02' -and $PolicyId -ceq 'goal' -and $TutorialMode -ceq 'skip' -and
 $PlannedStopAfterSeconds -eq 0 -and $WatchdogTestAfterStage1Seconds -eq 0 -and
 (($LoadSlot -eq 0 -and $SaveSlot -ge 1 -and $SaveSlot -le 3) -or ($LoadSlot -ge 1 -and $LoadSlot -le 3 -and $SaveSlot -eq 0) -or ($LoadSlot -eq 3 -and $SaveSlot -eq 3))
$personaSlotTrial=$ExecutionManager -ceq 'development-v4' -and $PolicyId -cin $reviewedPersonaIds -and
 $RunCount -eq 1 -and $DurationSeconds -in @(60,600) -and $SeedMode -ceq 'fixed' -and
 $GoalId -ceq 'TABLE01_02' -and $TutorialMode -ceq 'skip' -and
 $PlannedStopAfterSeconds -eq 0 -and $WatchdogTestAfterStage1Seconds -eq 0 -and
 (($LoadSlot -eq 0 -and $SaveSlot -ge 1 -and $SaveSlot -le 3) -or
  ($LoadSlot -ge 1 -and $LoadSlot -le 3 -and ($SaveSlot -eq 0 -or $SaveSlot -eq $LoadSlot)))
$configuredSlot=$configuredRun -and $RunCount -eq 1 -and $TutorialMode -ceq 'skip' -and $SeedMode -ceq 'fixed' -and $GoalId -ceq 'TABLE01_02' -and
 ($PolicyId -cin $reviewedPersonaIds -or $PolicyId -cin @('goal','operations','slow')) -and ($LoadSlot -eq 0 -or $SaveSlot -eq 0 -or $SaveSlot -eq $LoadSlot)
if(($LoadSlot -ne 0 -or $SaveSlot -ne 0) -and !$initialSlotTrial -and !$personaSlotTrial -and !$goal05PreparationTrial -and !$configuredSlot){throw 'BLOCKED: only a scoped single development slot1-3 save/restore trial is eligible.'}
if($PolicyId -cin @('saving','explore')){throw 'BLOCKED: policy implementation is not verified for the selected build.'}
# Player launch gates remain independent of the new parent/worker handshake.
# The per-request directory/claim above is evidence, not a live launch lease.
if($ExecutionManager -cin @('observe-job-v3','joblist-v3')){
 Assert-QaObserveDiagnosticPlan $BuildId $RunCount $DurationSeconds $SeedMode $GoalId $PolicyId $TutorialMode $PlannedStopAfterSeconds $WatchdogTestAfterStage1Seconds
 if($PolicyId -ceq 'operations' -and $Seed -ne 20261215){throw 'BLOCKED: this comparison requires the observed baseline seed.'}
 if($ExecutionManager -ceq 'joblist-v3' -and ($DurationSeconds -ne 30 -or $RunCount -ne 1)){throw 'BLOCKED: supervised automatic-termination trial requires exactly one 30-second run.'}
} elseif($ExecutionManager -cne 'development-v4') {Assert-QaLegacyPlayerLaunchAllowed}
$workspace=Get-QaIntegratedProjectRoot
$evidence=Join-Path $workspace 'QARuns\evidence'
$qa=$workspace
$runRoot=Join-Path $qa 'QARuns'
$build=Join-Path $qa "QABuilds\$BuildId"
$exe=Join-Path $build 'PandaRestaurant-Autoplay-QA.exe'
$manifestPath=Join-Path $build 'qa-build-evidence.json'
$checker=Join-Path $qa 'Tools\QA\build\qa-player-build-evidence.ps1'
$collector=Join-Path $PSScriptRoot 'collect-qa-player-run.ps1'
foreach($p in @($workspace,$qa,$runRoot,(Join-Path $qa 'QABuilds'),$build,$evidence,$exe,$manifestPath,$checker,$collector)) {
 if(!(Test-Path -LiteralPath $p)){throw "Required QA path missing: $p"}
 if((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Reparse path rejected: $p"}
}
if((Get-FileHash -LiteralPath $checker -Algorithm SHA256).Hash -cne 'AD9EFF614E381CD3F06EEC5E88BF07640609698E6BAAA52D45612289825BA49B'){throw 'Build verifier changed.'}
if((Get-FileHash -LiteralPath $collector -Algorithm SHA256).Hash -cne '7B06EB2F730784D2BD26AE1378768E0600F4E3BFCFCA34725BFE91A1D3534B3C'){throw 'Collector changed.'}
$corePath=Join-Path $PSScriptRoot 'qa-sequential-core-v2.ps1'
if(!(Test-Path -LiteralPath $corePath -PathType Leaf) -or ((Get-Item -LiteralPath $corePath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
   (Get-FileHash -LiteralPath $corePath -Algorithm SHA256).Hash -cne $script:QaReviewedCoreSha256){throw 'Reviewed common core missing, reparse or changed.'}
. $corePath
$testPurchaseOptions=$null
if($TestPurchaseJson -ne ''){
 if($TestPurchaseJson.Length -gt 4096){throw 'Purchase settings too large.'}
 $testPurchaseOptions=Get-QaTestPurchaseOptions @{testPurchaseOptions=(ConvertFrom-Json -InputObject $TestPurchaseJson -AsHashtable)}
 if(($CommerceDiagnostic -ceq 'all-spends' -and (!$testPurchaseOptions.enabled -or $testPurchaseOptions.budgetKrw -ne 11000)) -or
    ($CommerceDiagnostic -ceq 'restore' -and ($testPurchaseOptions.enabled -or $testPurchaseOptions.budgetKrw -ne 0))){throw 'Controlled commerce requires its exact declared per-run budget.'}
}
$terminationConditions=$null
if($configuredRun){
 $terminationConditions=ConvertFrom-Json -InputObject $TerminationJson -AsHashtable
 $terminationConditions=Get-QaTerminationConditions @{terminationConditions=$terminationConditions;seconds=$DurationSeconds;soundEnabled=($SoundEnabled -ceq 'true');randomConfigurationSeed=$RandomConfigurationSeed}
 $TerminationJson=$terminationConditions|ConvertTo-Json -Compress
 if($TutorialMode -ceq 'observe-complete' -and ($PsychologyMode -cne 'off' -or $PsychologyScenario -cne 'base' -or $PsychologyRiskMode -cne 'continue')){throw 'Natural tutorial currently supports default OFF psychology only.'}
}
$nativeOwnerSource=Join-Path $PSScriptRoot 'qa-native-owner-v4.cs'
if(!(Test-Path -LiteralPath $nativeOwnerSource -PathType Leaf) -or ((Get-Item -LiteralPath $nativeOwnerSource -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Native owner source missing or reparse.'}
if((Get-FileHash -LiteralPath $nativeOwnerSource -Algorithm SHA256).Hash -cne 'D63D1C15E0DD44C1BC8AF147E1098717641D53558DE6ED449DD4744FB75A55B0'){throw 'Native owner source changed.'}
Add-Type -Path $nativeOwnerSource
$transitionScript=Join-Path $PSScriptRoot 'legacy\qa-legacy-transition-v3.ps1'
if(!(Test-Path -LiteralPath $transitionScript -PathType Leaf) -or ((Get-Item -LiteralPath $transitionScript -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Legacy transition source missing or reparse.'}
$reviewedLegacy=[ordered]@{
 'qa-legacy-transition-v3.ps1'='07D4B4887A8A5DBB7987768015C185E78CA94BB2100FE5C067DDF99E7B767143'
 'qa-recovery-core-v2.ps1'='26D51596D64ED0A732C70318159628399D4B8C9BF5D88B300229054226142EFA'
 'qa-legacy-historical-observer.ps1'='E4EE94B1C949F40DEF22AF1E6F76BD0D370219C052973AF41063FA7148CA161B'
}
foreach($name in $reviewedLegacy.Keys){$path=Join-Path $PSScriptRoot ('legacy\'+$name);if(!(Test-Path -LiteralPath $path -PathType Leaf) -or ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -cne $reviewedLegacy[$name]){throw 'Reviewed legacy source closure missing or changed.'}}
. $transitionScript
$plan=Get-QaTutorialPlan $TutorialMode $RunCount $DurationSeconds $PlannedStopAfterSeconds $GoalId $PolicyId $WatchdogTestAfterStage1Seconds $LoadSlot $SaveSlot $configuredRun
$seeds=@(Get-QaBatchSeeds $RunCount $Seed $DurationSeconds $SeedMode ($TutorialMode -ceq 'observe-complete') $configuredRun)
$qaDisk=[IO.DriveInfo]::new([IO.Path]::GetPathRoot($qa))
$evidenceDisk=[IO.DriveInfo]::new([IO.Path]::GetPathRoot($evidence))
Assert-QaBatchResourceLimit $qaDisk.AvailableFreeSpace $evidenceDisk.AvailableFreeSpace 0
$manifest=Get-Content -LiteralPath $manifestPath -Raw|ConvertFrom-Json
if($manifest.schemaVersion -ne 1 -or $manifest.buildId -cne $BuildId -or $manifest.companyName -cne 'PandaRestaurant_QA_8b3301a4' -or $manifest.productName -cne 'Autoplay_QA_Player_8b3301a4'){throw 'Manifest identity mismatch.'}
if($ExecutionManager -ceq 'development-v4'){
 $buildResult=Get-Content -LiteralPath (Join-Path $build 'build-result.json') -Raw|ConvertFrom-Json
 if($buildResult.developmentValidationBuild -ne $true -or $buildResult.playerExecutionApproved -ne $false -or
    $buildResult.status -cne 'Succeeded' -or $buildResult.errors -ne 0 -or
    (!$configuredRun -and ($RunCount -notin @(1,3,10) -or ($RunCount -gt 1 -and $DurationSeconds -ne 30 -and $PolicyId -cnotin $reviewedPersonaIds) -or
    ($RunCount -eq 1 -and $DurationSeconds -notin @(30,45,60,600) -and !$goal05PreparationTrial -and !$controlledDiagnostic))) -or
    (($LoadSlot -ne 0 -or $SaveSlot -ne 0) -and !$initialSlotTrial -and !$personaSlotTrial -and !$goal05PreparationTrial -and !$configuredSlot) -or
    $WatchdogTestAfterStage1Seconds -ne 0 -or $PlannedStopAfterSeconds -ne 0){throw 'Development validation requires an identified development build and bounded reviewed plan.'}
}
$manifestHash=(Get-FileHash -LiteralPath $manifestPath -Algorithm SHA256).Hash.ToLowerInvariant()
$cecilPath=[Environment]::GetEnvironmentVariable('PANDA_QA_CECIL_PATH')
$null=Assert-QaIntegratedTool 'cecil' $cecilPath
[void][Reflection.Assembly]::LoadFrom($cecilPath)
$policyAssembly=[Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $build 'PandaRestaurant-Autoplay-QA_Data\Managed\Assembly-CSharp.dll'))
try {
 $policyType=@($policyAssembly.MainModule.Types|Where-Object Name -ceq 'AP01PlayerPolicies')
 $versionField=@($policyType.Fields|Where-Object {$_.Name -ceq 'Version' -and $_.HasConstant})
 if($versionField.Count -ne 1 -or [string]$versionField[0].Constant -cnotin @('1','2')){throw 'Selected build has no supported policy version.'}
 $selectedPolicyVersion=[string]$versionField[0].Constant
} finally {$policyAssembly.Dispose()}
# The selected manifest hash is pinned in every immutable UI step and fully checked again before Player creation. SlotStore still requires that exact content hash.
$buildHash=(Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
if($ExecutionManager -cin @('observe-job-v3','joblist-v3')){
 $expectedManifest=switch -CaseSensitive ($BuildId){
  '9d102cd2f4ff4125b554216d3ae2713a' {'f30c2e1359711c17d873fa2f610a3537e35ff7b80e77b777053e8094c540a180'}
  '27ee0fcbe64342fdbc99e14624310817' {'f4b1c43db3fb5013e8a8ffcb1037bd790cbbe4f2dfeb1764c479ff434b4cae8e'}
  default {throw 'BLOCKED: unreviewed diagnostic build.'}
 }
 if($manifestHash -cne $expectedManifest -or $buildHash -cne '02180502294303adc9c67168b143c6a19fb8d02a8f0c7621b91b1a6b305ffce4'){throw 'BLOCKED: QA diagnostic build or manifest hash changed.'}
}

$batchDirectory=Join-Path $evidence "sequential-$batchId"

$steps=@(for($i=0;$i -lt $RunCount;$i++){
 $step=[ordered]@{runId=[Guid]::NewGuid().ToString('N');requestId=$BatchId;buildId=$BuildId;exe=$exe;seed=$seeds[$i];seconds=$DurationSeconds;goalId=$GoalId;policyId=$PolicyId;buildHash=$buildHash;manifestHash=$manifestHash;logPath='';
  tutorialMode=$TutorialMode;plannedStopAfterSeconds=$PlannedStopAfterSeconds;preparationLimitSeconds=$plan.preparationLimitSeconds;
  startupAndExitAllowanceSeconds=$plan.startupAndExitAllowanceSeconds;watchdogSeconds=$plan.watchdogSeconds;profile=$plan.profile;
  watchdogTestAfterStage1Seconds=$WatchdogTestAfterStage1Seconds;loadSlot=$LoadSlot;saveSlot=$SaveSlot;
  psychologyMode=$PsychologyMode;psychologyScenario=$PsychologyScenario;psychologyRiskMode=$PsychologyRiskMode;requestRunCount=$RunCount;recordKind=$recordKind;runtimeDiagnostic=$RuntimeDiagnostic;verificationSlotScope=$VerificationSlotScope;chipDiagnosticInput=$ChipDiagnosticInput;chipDiagnosticSha256=$ChipDiagnosticSha256;psychologyConfigSha256=$psychologyConfigSha256;toolchain=$toolchain}
 if($configuredRun){$step.terminationConditions=$terminationConditions;$step.soundEnabled=$SoundEnabled -ceq 'true';$step.randomConfigurationSeed=$RandomConfigurationSeed}
 if($SkipIntro -ne ''){$step.skipIntro=$SkipIntro -ceq 'true'}
 if($ExecutionPurpose -ne ''){$step.executionPurpose=$ExecutionPurpose;$step.uiObservationEnabled=$UiObservation -ceq 'true';$step.uiDiagnostic=$UiDiagnostic -ceq 'true';$null=Get-QaUiObservationOptions $step}
 if($null -ne $testPurchaseOptions){
  $step.testPurchaseOptions=$testPurchaseOptions;$step.commerceDiagnostic=$CommerceDiagnostic;$step.policyVersion=$selectedPolicyVersion
  $step.runOrdinal=$i+1;$step.sourceSettings=Get-QaSettingsSnapshot $step;$step.sourceSettingsOrigin='EXPLICIT_RUNNER_ARGUMENTS'
 }
 $step
})
$uiIntentPath=Join-Path $script:QaUiRequestRoot ($BatchId+'.json')
if([IO.File]::Exists($uiIntentPath)){
 if((Get-Item -LiteralPath $uiIntentPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'UI request reparse rejected.'}
 $ui=Get-Content -LiteralPath $uiIntentPath -Raw|ConvertFrom-Json
 $uiModel=Get-QaPsychologyOptions $ui
 Assert-QaTerminationPlanMatches $steps[0] $ui
 Assert-QaUiObservationPlanMatches $steps[0] $ui
 Assert-QaTestPurchasePlanMatches $steps[0] $ui
 if($null -ne $ui.sourceSettings){
  if(($ui.sourceSettings|ConvertTo-Json -Depth 20 -Compress) -cne ((Get-QaSettingsSnapshot $steps[0])|ConvertTo-Json -Depth 20 -Compress)){throw 'Original UI settings differ from runner settings.'}
  foreach($s in $steps){$s.sourceSettingsOrigin=$ui.sourceSettingsOrigin}
 }
 if($uiModel.mode -cne $PsychologyMode -or $uiModel.scenario -cne $PsychologyScenario -or $uiModel.riskMode -cne $PsychologyRiskMode){throw 'UI runtime model settings differ from manager arguments.'}
 if($ui.schemaVersion -ne 2 -or $ui.requestId -cne $BatchId -or $ui.batchId -cne $BatchId -or
    $ui.buildId -cne $BuildId -or $ui.seed -ne $Seed -or $ui.seconds -ne $DurationSeconds -or
    $ui.goalId -cne $GoalId -or $ui.policyId -cne $PolicyId -or $ui.runCount -ne $RunCount -or
    $ui.seedMode -cne $SeedMode -or $ui.tutorialMode -cne $TutorialMode -or
    $ui.loadSlot -ne $LoadSlot -or $ui.saveSlot -ne $SaveSlot -or $ui.runtimeDiagnostic -cne $RuntimeDiagnostic -or $ui.verificationSlotScope -cne $VerificationSlotScope -or $ui.chipDiagnosticInput -cne $ChipDiagnosticInput -or $ui.chipDiagnosticSha256 -cne $ChipDiagnosticSha256 -or $ui.recordKind -cne $recordKind -or $ui.psychologyConfigSha256 -cne $psychologyConfigSha256 -or
    $ui.buildHash -cne $buildHash -or $ui.manifestHash -cne $manifestHash -or
    $ui.route -cne $(if($RunCount -eq 1){'SHARED_SINGLE_V2'}else{'SHARED_BATCH_V2'})){throw 'UI immutable request differs from manager arguments.'}
 $script:QaUiRequest=$ui
}
Write-QaNewJson (Join-Path $batchDirectory 'batch-request.json') ([ordered]@{schemaVersion=2;requestId=$batchId;batchId=$batchId;steps=$steps;seedMode=$SeedMode;baseSeed=$Seed;plan=$plan;createdUtc=[DateTime]::UtcNow.ToString('o');toolchain=$toolchain})
$preflight={
 param($s,$dir)
 Assert-QaBatchResourceLimit $qaDisk.AvailableFreeSpace $evidenceDisk.AvailableFreeSpace (Get-QaBatchArtifactBytes $batchDirectory $runRoot $steps)
 if((Get-FileHash -LiteralPath $manifestPath -Algorithm SHA256).Hash.ToLowerInvariant() -cne $s.manifestHash){throw 'Manifest changed.'}
 $out=@(& $checker -BuildId $s.buildId -CecilPath ([Environment]::GetEnvironmentVariable('PANDA_QA_CECIL_PATH')) -ValidateOnly)
 if($out.Count -ne 1 -or $out[0] -notmatch '^VALIDATION_ONLY_PASSED build='){throw 'Read-only build validation did not pass.'}
 if($null -ne (Get-QaTerminationConditions $s)){Assert-QaTerminationCapability (Join-Path $build 'PandaRestaurant-Autoplay-QA_Data\Managed\Assembly-CSharp.dll')}
 if($null -ne (Get-QaIntroSkipOption $s)){Assert-QaIntroSkipCapability (Join-Path $build 'PandaRestaurant-Autoplay-QA_Data\Managed\Assembly-CSharp.dll')}
 if($null -ne (Get-QaTestPurchaseOptions $s)){Assert-QaTestPurchaseCapability (Join-Path $build 'PandaRestaurant-Autoplay-QA_Data\Managed\Assembly-CSharp.dll')}
 if($manifest.paths.Count -ne $manifest.sha256.Count -or $manifest.paths.Count -eq 0){throw 'Manifest entries malformed.'}
 $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
 for($j=0;$j -lt $manifest.paths.Count;$j++){
  $rel=[string]$manifest.paths[$j]
  if(!$seen.Add($rel) -or $rel -notmatch '^[A-Za-z0-9_. /-]+$' -or $rel -match '(^|/)\.\.?(/|$)' -or $rel.StartsWith('/')){throw 'Unsafe manifest path.'}
  $path=Join-Path $build $rel
  if(!(Test-Path -LiteralPath $path -PathType Leaf) -or ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Manifest payload missing or reparse.'}
  if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() -cne $manifest.sha256[$j]){throw "Payload mismatch: $rel"}
 }
 if($out[0] -notmatch ("files="+$manifest.paths.Count+"(?: |$)")){throw 'Manifest payload count mismatch.'}
 if((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant() -cne $s.buildHash){throw 'Executable changed.'}
 if($stopReceiverDiagnosticArmed){
  if($BatchId -cne $stopReceiverDiagnosticRequest -or $s.requestId -cne $BatchId -or $s.executionPurpose -cne 'DIAGNOSTIC' -or
     $s.uiDiagnostic -isnot [bool] -or $s.uiDiagnostic -or $s.loadSlot -ne 0 -or $s.saveSlot -ne 0 -or
     ![IO.Directory]::Exists($dir) -or ([IO.Path]::GetFullPath($dir) -cne [IO.Path]::GetFullPath((Join-Path $runRoot $s.runId)))){throw 'Pre-receiver diagnostic step identity differs.'}
  $at=$dir;while($at){if((Get-Item -LiteralPath $at -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Pre-receiver diagnostic path reparse rejected.'};$at=[IO.Path]::GetDirectoryName($at)}
  $assembly=[Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $build 'PandaRestaurant-Autoplay-QA_Data\Managed\Assembly-CSharp.dll'))
  try{
   $boot=@($assembly.MainModule.Types|Where-Object Name -ceq 'AP01PlayerBootstrap')
   if($boot.Count -ne 1 -or @($boot[0].Methods|Where-Object {$_.HasBody -and $_.Name -cin @('ReadStopReceiverDiagnostic','WriteStopReceiverDiagnosticState')}).Count -ne 2){throw 'Build has no pre-receiver Stop diagnostic capability.'}
  }finally{$assembly.Dispose()}
  $controlPath=Join-Path $dir 'stop-before-receiver-diagnostic.json'
  Write-QaNewJson $controlPath ([ordered]@{schemaVersion=1;runId=$s.runId;buildSha256=$s.buildHash;action='WAIT_FOR_OWNED_STOP_BEFORE_READY'})
  Write-QaNewJson (Join-Path $batchDirectory 'stop-before-receiver-diagnostic-arm.json') ([ordered]@{schemaVersion=1;requestId=$BatchId;runId=$s.runId;buildId=$s.buildId;recordClass='CONTROLLED_QA';purpose='STOP_BEFORE_RECEIVER_READY';controlSha256=(Get-FileHash -LiteralPath $controlPath -Algorithm SHA256).Hash.ToLowerInvariant();observedUtc=[DateTime]::UtcNow.ToString('o');maximumWaitSeconds=15;creationAttempted=$false;source='EXACT_REQUEST_OWNED_WORKER_PREFLIGHT'})
 }
}
$start={
 param($s,$owner)
 if($ExecutionManager -cnotin @('observe-job-v3','joblist-v3','development-v4')){Assert-QaLegacyPlayerLaunchAllowed}
 $script:QaPlayerCreationAttempted=$true
 if($owner -isnot [QaNativeBatchOwner]){throw 'Native batch owner missing.'}
 $arguments=[string[]]@(Get-QaPlayerArguments $s)
 if($null -ne $s.testPurchaseOptions){
  # Record what the actual argument list will deliver, before creating this owned child.
  $applied=[ordered]@{}
  foreach($name in @('policyId','seed','tutorialMode','skipIntro','terminationConditions','psychologyMode','soundEnabled','uiObservationEnabled','executionPurpose','loadSlot','saveSlot','testPurchaseEnabled','budgetKrw','budgetUnit')){$applied[$name]=$null}
  $lookup=@{};for($n=0;$n -lt $arguments.Count-1;$n+=2){$lookup[$arguments[$n]]=$arguments[$n+1]}
  $p=ConvertFrom-Json -InputObject $lookup['-qaTestPurchaseJson'] -AsHashtable
  $applied.policyId=$lookup['-qaPolicy'];$applied.seed=[int]$lookup['-qaSeed'];$applied.tutorialMode=if($lookup.ContainsKey('-qaTutorialMode')){$lookup['-qaTutorialMode']}else{'skip'}
  $applied.skipIntro=if($lookup.ContainsKey('-qaSkipIntro')){$lookup['-qaSkipIntro'] -ceq 'true'}else{$null}
  $applied.terminationConditions=if($lookup.ContainsKey('-qaTerminationJson')){ConvertFrom-Json -InputObject $lookup['-qaTerminationJson'] -AsHashtable}else{$null}
  $applied.psychologyMode=if($lookup.ContainsKey('-qaPsychologyMode')){$lookup['-qaPsychologyMode']}else{'off'}
  $applied.soundEnabled=if($lookup.ContainsKey('-qaSoundEnabled')){$lookup['-qaSoundEnabled'] -ceq 'true'}else{$null}
  $applied.uiObservationEnabled=if($lookup.ContainsKey('-qaUiObservation')){$lookup['-qaUiObservation'] -ceq 'true'}else{$null};$applied.executionPurpose=$lookup['-qaExecutionPurpose']
  $applied.loadSlot=if($lookup.ContainsKey('-qaLoadSlot')){[int]$lookup['-qaLoadSlot']}else{0};$applied.saveSlot=if($lookup.ContainsKey('-qaSaveSlot')){[int]$lookup['-qaSaveSlot']}else{0}
  $applied.testPurchaseEnabled=$p.enabled;$applied.budgetKrw=$p.budgetKrw;$applied.budgetUnit=$p.budgetUnit
  $sha=[Security.Cryptography.SHA256]::Create();try{$argvSha=([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes(($arguments|ConvertTo-Json -Compress))))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
  Write-QaNewJson (Join-Path (Join-Path $runRoot $s.runId) 'runner-applied-settings.json') ([ordered]@{runId=$s.runId;requestId=$s.requestId;settings=$applied;argvSha256=$argvSha})
 }
 $owner.Start($s.exe,$build,$arguments)
}
$collect={
 param($s,$dir,[bool]$allowWatchdogStop=$false,[bool]$observeFailedReport=$false)
 # The reviewed collector has no child creation. Keep its lifetime inside this
 # manager so a dead manager cannot leave a separate unobserved pwsh collector.
 $collectorExit=Invoke-QaInProcessCollector -ScriptPath $collector -Parameters @{LogPath=$s.logPath;RunId=$s.runId;RunLocalOutput=$true} -TimeoutMs 60000 -StopWaitMs 5000 -EvidencePath (Join-Path $dir 'collector-ownership.json')
 if($collectorExit -ne 0){throw 'Collector exited nonzero.'}
 $path=Join-Path $dir 'collected\player-report.json'
 $report=Get-Content -LiteralPath $path -Raw|ConvertFrom-Json
 if($report.runId -cne $s.runId -or $report.seed -ne $s.seed -or $report.durationSeconds -ne $s.seconds -or $report.goalId -cne $s.goalId){throw 'Collected report run configuration mismatch.'}
 if($report.policyId -cne $s.policyId -or $report.policyVersion -cne $selectedPolicyVersion){throw 'Collected report policy identity differs from selected build.'}
 if($report.buildHashSupplied -cne $s.buildHash -or $report.contentHashSupplied -cne $s.manifestHash -or !$report.buildManifestMatchedAtStartup){throw 'Collected build evidence mismatch.'}
 if($null -ne $s.testPurchaseOptions){Assert-QaTestPurchasePlanMatches @{testPurchaseOptions=$report.testPurchase.options} $s}
 if($null -ne (Get-QaUiObservationOptions $s)){
  $actualUi=@{executionPurpose=$report.actualSettings.executionPurpose;uiObservationEnabled=$report.actualSettings.uiObservationEnabled;uiDiagnostic=$report.actualSettings.uiDiagnostic;loadSlot=$s.loadSlot;saveSlot=$s.saveSlot;psychologyMode=$s.psychologyMode}
  Assert-QaUiObservationPlanMatches $actualUi $s
 }
 if($null -ne $s.terminationConditions){
  $applied=@{terminationConditions=$report.termination.conditions;seconds=$report.durationSeconds;soundEnabled=$report.soundEnabled;randomConfigurationSeed=$report.randomConfigurationSeed}
  if($null -ne (Get-QaIntroSkipOption $s)){$applied.skipIntro=$report.actualSettings.skipIntro}
  Assert-QaTerminationPlanMatches $applied $s
  if($null -eq $report.termination -or $report.termination.outcome -cnotin @('TARGET_REACHED','MAX_OBSERVATION_REACHED','USER_STOP','MODEL_END','EXECUTION_ERROR')){throw 'Configured termination result missing or not terminal.'}
  if($report.end -ceq 'Complete' -and $report.termination.outcome -cnotin @('TARGET_REACHED','MAX_OBSERVATION_REACHED')){throw 'Normal completion has no normal termination reason.'}
  if($report.termination.outcome -ceq 'TARGET_REACHED' -and @($report.termination.matchedConditions).Count -eq 0){throw 'Target completion has no matched condition.'}
 }
 if($observeFailedReport){
  # This is source evidence, not successful execution or cleanup. The caller
  # independently retains the nonzero exit and the original release proof.
  $failureEnds=@('OwnershipLost','ObservationFailure','DispatchException','CleanupFailure','WallClockTimeout','ReplayDiverged')
  if($allowWatchdogStop -or $report.end -cnotin $failureEnds -or $report.runnerEnd -cne $report.end -or
     $report.cleanupConfirmed -isnot [bool]){throw 'Expected a known failed source report; success was not inferred.'}
  if($s.loadSlot -ne 0 -or $s.saveSlot -ne 0 -or $report.slotLoadStatus -cne 'NOT_REQUESTED' -or
     $report.slotSaveStatus -cne 'NOT_REQUESTED'){throw 'Failed report observation requires the existing fresh temporary profile scope.'}
  return @{valid=$true;path=$path;sourceStatus=$report.status;cleanupConfirmed=$report.cleanupConfirmed;
      sourceEnd=$report.end;outcome='FAILED_REPORT_OBSERVATION_ONLY';slotOutcome=$null}
 }
 if(!$report.cleanupConfirmed){throw 'Owned cleanup was not confirmed.'}
 $expectedModel=Get-QaPsychologyOptions $s
 if($expectedModel.mode -ceq 'on' -or $expectedModel.scenario -cne 'base' -or $expectedModel.riskMode -cne 'continue' -or $null -ne $report.psychologyMode){
  if($report.psychologyMode -cne $expectedModel.mode -or $report.psychologyScenario -cne $expectedModel.scenario -or $report.psychologyRiskMode -cne $expectedModel.riskMode){throw 'Collected runtime psychology settings differ from the request.'}
 }
 $modelStop=$report.stopRequestSource -ceq 'MODEL_HYPOTHESIS'
 if($modelStop){$null=Assert-QaModelStopReport $s $report}
 if(($s.tutorialMode -ceq 'observe-complete' -or $s.plannedStopAfterSeconds -gt 0) -and
    ($report.slotLoadStatus -cne 'NOT_REQUESTED' -or $report.slotSaveStatus -cne 'NOT_REQUESTED')){throw 'Expected fresh temporary profile without slots.'}
 if($s.tutorialMode -ceq 'observe-complete' -and ($null -eq $report.tutorialObservation -or $report.tutorialObservation.mode -cne $s.tutorialMode)){throw 'Tutorial mode missing or mismatched.'}
 if($modelStop){
  if($allowWatchdogStop -or $s.plannedStopAfterSeconds -ne 0 -or $s.tutorialMode -cne 'skip'){throw 'Model stop cannot replace a requested timer/editor stop or tutorial proof.'}
 } elseif($allowWatchdogStop){
  if($report.end -ceq 'Complete' -and $report.runnerEnd -ceq 'Complete' -and [string]::IsNullOrEmpty([string]$report.stopRequestSource)){
   # A click after Finish started cannot turn a natural completion into Stop.
   return @{valid=$true;path=$path;sourceStatus=$report.status;cleanupConfirmed=$true;outcome='COMPLETE_BEFORE_STOP_RECEIPT';slotOutcome=$null;termination=$report.termination}
  }
  $null=Assert-QaEditorStopEvidence $report $s
 } elseif($s.tutorialMode -ceq 'observe-complete' -and $null -eq $s.terminationConditions) {
  Assert-QaTutorialGrowthEvidence $report ($s.plannedStopAfterSeconds -gt 0) ($s.seconds -ge 600)
 } elseif($s.plannedStopAfterSeconds -gt 0) {
  Assert-QaShortOwnedStopEvidence $report
 } elseif($report.end -cne 'Complete' -or $report.runnerEnd -cne 'Complete'){throw 'Execution did not complete.'}
 $slotOutcome=$null
 if($s.loadSlot -ne 0 -or $s.saveSlot -ne 0){$slotOutcome=Assert-QaSlotOutcome $s $report ($allowWatchdogStop -or $modelStop)}
 $outcome=if($modelStop -or (!$allowWatchdogStop -and $s.plannedStopAfterSeconds -gt 0)){'STOPPED_AS_PLANNED'}else{'COMPLETE'}
 return @{valid=$true;path=$path;sourceStatus=$report.status;cleanupConfirmed=$true;outcome=$outcome;slotOutcome=$slotOutcome;intentionalModelStop=$modelStop;termination=$report.termination}
}
$pending=Join-Path $runRoot 'active-run.json'
$ownerFactory={param($lockPath)
 if($ExecutionManager -cin @('joblist-v3','observe-job-v3','development-v4')){
  # Separate selection gate remains closed. In this mode the owner validates
  # the exact QA build and manifest paths/hashes before taking the lease and
  # again before creating a Job-contained Player.
  [QaNativeBatchOwner]::CreateForValidatedQaBuild($lockPath,$exe,$buildHash,$manifestPath,$manifestHash,($ExecutionManager -ceq 'joblist-v3'))
 } else { [QaNativeBatchOwner]::new($lockPath) }
}
$legacyTransition=$null
$summary=Invoke-QaSequentialCore $steps $preflight $start $collect ($plan.watchdogSeconds*1000) $pending $batchDirectory $runRoot (Join-Path $runRoot 'launch.lock') $batchId $ownerFactory $legacyTransition
if(!$script:QaPlayerCreationAttempted -and $summary.occupancyState -cne 'RELEASE_CONFIRMED'){
 throw 'Manager rejected the request before entering Player creation; existing occupancy is unchanged.'
}
$summary|ConvertTo-Json -Depth 20
if($summary.status -cne 'COMPLETE' -and $summary.status -cne 'STOPPED_AFTER_CURRENT' -and $summary.status -cne 'STOPPED_AS_PLANNED' -and $summary.status -cne 'STOPPED'){exit 1}
exit 0

} catch {
    $failure=[ordered]@{schemaVersion=1;requestId=$BatchId;batchId=$BatchId;
        status=$(if($script:QaPlayerCreationAttempted){'MANAGER_ERROR'}else{'REJECTED_BEFORE_PLAYER_CREATION'});
        playerCreationAttempted=[bool]$script:QaPlayerCreationAttempted;
        occupancyState=$(if($script:QaPlayerCreationAttempted){'OCCUPANCY_UNCONFIRMED'}else{'NOT_STARTED'});
        reason=$_.Exception.GetType().Name+': '+$_.Exception.Message}
    try {
        $path=Join-Path $batchDirectory 'worker-terminal.json'
        $bytes=[Text.UTF8Encoding]::new($false).GetBytes(($failure|ConvertTo-Json -Depth 8))
        $f=[IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
        try{$f.Write($bytes,0,$bytes.Length);$f.Flush($true)}finally{$f.Dispose()}
    }catch{Write-Warning ('Manager error record unavailable: '+$_.Exception.GetType().Name)}
    Write-Error ($failure|ConvertTo-Json -Compress) -ErrorAction Continue
    exit 1
}
