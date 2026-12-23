param(
    [Parameter(Mandatory)][string]$UnityExe,
    [ValidateRange(60,7200)][int]$TimeoutSeconds=3600,
    [switch]$VerifyNormalScripts
)
$ErrorActionPreference='Stop'
$pathsHelper=Join-Path $PSScriptRoot '..\qa-paths.ps1'
if((Get-FileHash -LiteralPath $pathsHelper -Algorithm SHA256).Hash -cne '50C2E35A3376A0675C82221F52AE1831BD83DEBA9D3D20C98DF91945F91B8A9F'){throw 'Reviewed repository path helper changed.'}
. $pathsHelper
$project=Get-QaIntegratedProjectRoot
$entry=if($VerifyNormalScripts){'AP01QaIntegrationVerification.BuildIntegratedDevelopment'}else{'AP01QaWindowsBuild.BuildDevelopment'}
if(![IO.Path]::IsPathRooted($UnityExe) -or !(Test-Path -LiteralPath $UnityExe -PathType Leaf) -or
   [IO.Path]::GetFileName($UnityExe) -cne 'Unity.exe'){throw 'An explicit installed Unity.exe path is required.'}
$at=[IO.Path]::GetFullPath($UnityExe)
while($at){if((Get-Item -LiteralPath $at -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unity executable path reparse rejected.'};$at=[IO.Path]::GetDirectoryName($at)}
$version=(Get-Item -LiteralPath $UnityExe).VersionInfo.ProductVersion
if($version -notlike '6000.0.16f1*'){throw 'This QA project requires Unity 6000.0.16f1.'}
$id=[guid]::NewGuid().ToString('N')
$runs=Join-Path $project 'QARuns'
if((Test-Path -LiteralPath $runs) -and ((Get-Item -LiteralPath $runs -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'QA run output cannot be a link.'}
[IO.Directory]::CreateDirectory($runs)|Out-Null
$directory=Join-Path $runs ('build-'+$id)
[IO.Directory]::CreateDirectory($directory)|Out-Null
$log=Join-Path $directory 'unity.log'
$ownerFile=Join-Path $directory 'owned-build.json'
$resultFile=Join-Path $directory 'build-invocation-result.json'
$builds=Join-Path $project 'QABuilds'
$before=@();if(Test-Path -LiteralPath $builds){$before=@(Get-ChildItem -LiteralPath $builds -Directory | Select-Object -ExpandProperty Name)}
function HashQaBuildSettings {
    $value=[ordered]@{}
    foreach($relative in @('ProjectSettings\ProjectSettings.asset','ProjectSettings\EditorBuildSettings.asset','Packages\manifest.json','Packages\packages-lock.json')){
        $file=Join-Path $project $relative
        $value[$relative]=if(Test-Path -LiteralPath $file -PathType Leaf){(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()}else{$null}
    }
    return $value
}
function WriteQaBuildNewJson([string]$file,$value){$bytes=[Text.UTF8Encoding]::new($false).GetBytes(($value|ConvertTo-Json -Depth 14));$stream=[IO.File]::Open($file,'CreateNew','Write','Read');try{$stream.Write($bytes,0,$bytes.Length);$stream.Flush($true)}finally{$stream.Dispose()}}
$settingsBefore=HashQaBuildSettings
$record=[ordered]@{schemaVersion=1;invocationId=$id;projectRoot=$project;unityPath=[IO.Path]::GetFullPath($UnityExe);unityVersion=$version;unitySha256=(Get-FileHash -LiteralPath $UnityExe -Algorithm SHA256).Hash.ToLowerInvariant();entry=$entry;verifyNormalScripts=[bool]$VerifyNormalScripts;logPath=$log;startedUtc=[DateTime]::UtcNow.ToString('o');pid=$null;startUtcTicks=$null;exitConfirmed=$false;exitCode=$null;status='NOT_STARTED';settingsBefore=$settingsBefore;settingsAfter=$null;settingsUnchanged=$false;buildId=$null;buildDirectory=$null;error=$null}
$start=[Diagnostics.ProcessStartInfo]::new()
$start.FileName=[IO.Path]::GetFullPath($UnityExe);$start.WorkingDirectory=$project;$start.UseShellExecute=$false;$start.CreateNoWindow=$true
foreach($argument in @('-projectPath',$project,'-batchmode','-nographics','-quit','-executeMethod',$entry,'-logFile',$log)){$start.ArgumentList.Add($argument)}
$start.Environment['PANDA_QA_SUPPRESS_LEGACY_REQUESTS']='1'
$child=[Diagnostics.Process]::new();$child.StartInfo=$start
$lease=$null
try{
    $lease=[IO.File]::Open((Join-Path $runs 'build.lock'),'OpenOrCreate','ReadWrite','None')
    if(!$child.Start()){throw 'Unity process creation was not confirmed.'}
    $ownedHandle=$child.Handle
    $record.pid=$child.Id;$record.startUtcTicks=$child.StartTime.ToUniversalTime().Ticks;$record.status='BUILDING'
    WriteQaBuildNewJson $ownerFile $record
    if(!$child.WaitForExit($TimeoutSeconds*1000)){
        $record.status='TIMEOUT_OWNED_UNITY_LEFT_RUNNING';$record.error='No Unity process was killed. Inspect this exact owned build before another invocation.'
        WriteQaBuildNewJson $resultFile $record
        throw 'Owned Unity build exceeded its deadline and was left running.'
    }
    $record.exitConfirmed=$true;$record.exitCode=$child.ExitCode
    $record.settingsAfter=HashQaBuildSettings
    $record.settingsUnchanged=($record.settingsBefore|ConvertTo-Json -Compress) -ceq ($record.settingsAfter|ConvertTo-Json -Compress)
    $fresh=@();if(Test-Path -LiteralPath $builds){$fresh=@(Get-ChildItem -LiteralPath $builds -Directory | Where-Object {$_.Name -cnotin $before -and $_.Name -cmatch '^(?!0{32}$)[a-f0-9]{32}$'})}
    if($record.exitCode -ne 0 -or !$record.settingsUnchanged -or $fresh.Count -ne 1){throw 'Unity exit, unchanged settings or exact one new build check failed.'}
    $record.buildId=$fresh[0].Name;$record.buildDirectory=$fresh[0].FullName
    $result=Get-Content -LiteralPath (Join-Path $record.buildDirectory 'build-result.json') -Raw|ConvertFrom-Json
    $manifest=Get-Content -LiteralPath (Join-Path $record.buildDirectory 'qa-build-evidence.json') -Raw|ConvertFrom-Json
    if($result.buildId -cne $record.buildId -or $result.status -cne 'Succeeded' -or $result.errors -ne 0 -or
       $result.developmentValidationBuild -ne $true -or $result.playerExecutionApproved -ne $false -or
       $result.originalSettingsRestored -ne $true -or $result.preloadedAssetsRestored -ne $true -or $result.originalSettingsObjectWasDirty -ne $false -or $result.originalPreloadedAssetsSha256 -cne $result.restoredPreloadedAssetsSha256 -or $manifest.buildId -cne $record.buildId){throw 'New QA build result/evidence is not accepted.'}
    $record.status='BUILD_READY_PLAYER_NOT_STARTED'
    WriteQaBuildNewJson $resultFile $record
    Write-Output ('QA_BUILD_READY '+$record.buildId+' '+$resultFile)
}catch{
    if($record.status -cne 'TIMEOUT_OWNED_UNITY_LEFT_RUNNING'){
        $record.status='FAILED';$record.error=$_.Exception.Message
        if(!(Test-Path -LiteralPath $resultFile)){WriteQaBuildNewJson $resultFile $record}
    }
    throw
}finally{
    if($null -ne $lease){$lease.Dispose()}
    if($record.exitConfirmed -or !$record.pid){$child.Dispose()}
}
