param([Parameter(Mandatory=$true)][string]$BuildId,[Parameter(Mandatory=$true)][string]$CecilPath,[switch]$ValidateOnly)
$ErrorActionPreference='Stop'
$qaPaths=Join-Path $PSScriptRoot '..\qa-paths.ps1'
if(!(Test-Path -LiteralPath $qaPaths -PathType Leaf) -or ((Get-Item -LiteralPath $qaPaths -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or (Get-FileHash -LiteralPath $qaPaths -Algorithm SHA256).Hash -cne '50C2E35A3376A0675C82221F52AE1831BD83DEBA9D3D20C98DF91945F91B8A9F'){throw 'Reviewed repository path helper missing or changed.'}
. $qaPaths

if($BuildId -cnotmatch '^[0-9a-f]{32}$' -or $BuildId -eq ('0'*32)){throw 'Invalid build ID.'}
$workspace=Get-QaIntegratedProjectRoot
$root=Join-Path $workspace "QABuilds\$BuildId"
if(!(Test-Path -LiteralPath $root -PathType Container)){throw 'Build directory missing.'}
foreach($p in @($workspace,$workspace,(Join-Path $workspace 'QABuilds'),$root)){if(((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){throw "Reparse directory rejected: $p"}}
$result=Get-Content -LiteralPath (Join-Path $root 'build-result.json') -Raw | ConvertFrom-Json
$fixtureFlag=$result.PSObject.Properties['watchdogFixtureBuild']
if($null -ne $fixtureFlag -and ($fixtureFlag.Value -isnot [bool] -or $fixtureFlag.Value -ne $false)){throw 'Fixture or invalid fixture flag is prohibited in normal QA builds.'}
$startup="Assets/QAGenerated/$BuildId/AP01Launch.unity"
if($result.buildId -cne $BuildId -or $result.status -cne 'Succeeded' -or $result.errors -ne 0 -or $result.startupScene -cne $startup){throw 'Build report mismatch/failure.'}
if($result.originalSettingsRestored -ne $true -or $result.preloadedAssetsRestored -ne $true -or $result.originalSettingsObjectWasDirty -ne $false -or $result.originalPreloadedAssetsSha256 -cne $result.restoredPreloadedAssetsSha256 -or $result.selectedSourceInputsUnchanged -ne $true -or $result.settingsIdentityUnchanged -ne $true -or
   $result.originalSettingsSha256 -cne $result.restoredSettingsSha256 -or $result.projectSettingsFileBeforeSha256 -cne $result.projectSettingsFileAfterSha256){throw 'Integrated build source/settings stability or original settings restoration not established.'}
$dataName='PandaRestaurant-Autoplay-QA_Data'; $data=Join-Path $root $dataName
$generatedService=Join-Path $data 'StreamingAssets\UnityServicesProjectConfiguration.json'
if(Test-Path -LiteralPath $generatedService){throw 'Generated Unity Services configuration remains in the QA Player.'}
if($result.serviceIsolationEvidencePath -cne 'qa-service-isolation.json'){throw 'Exact per-build service isolation evidence is missing.'}
$serviceFile=Join-Path $root 'qa-service-isolation.json'
if(((Get-Item -LiteralPath $serviceFile -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
   (Get-FileHash -LiteralPath $serviceFile -Algorithm SHA256).Hash.ToLowerInvariant() -cne $result.serviceIsolationEvidenceSha256){throw 'Service isolation receipt missing, reparse or changed.'}
$service=Get-Content -LiteralPath $serviceFile -Raw|ConvertFrom-Json
if($service.buildId -cne $BuildId -or $service.scope -cne 'EXPLICIT_QA_PLAYER_BUILD_ONLY' -or
   $result.serviceIsolationEvidenceBinding -cne 'SAME_BUILD_ID_AND_OWNED_JOURNAL' -or
   $result.serviceIsolationEvidenceStatus -cne 'RESTORED_EXACT_CONTENT_AND_META' -or
   $service.status -cne 'RESTORED_EXACT_CONTENT_AND_META' -or $service.packedServiceSettingsAbsent -ne $true -or
   $service.generatedServiceConfigAbsent -ne $true -or $service.checkedPackedFiles -lt 1 -or $service.checkedPackedEntries -lt 1 -or
   @($service.settings).Count -ne 6 -or @($service.settings|Where-Object {$_.restored -ne $true}).Count -ne 0){throw 'Packed SDK resource absence or exact source/meta restoration was not established.'}
$serializationPaths=@('Assets/2D Pipeline.asset','Assets/UniversalRenderPipelineGlobalSettings.asset','Assets/Settings/URP-Balanced.asset','Assets/Settings/URP-Performant.asset')
$serializationAssets=@($service.serializationAssets)
if($serializationAssets.Count -ne $serializationPaths.Count){throw 'Exact four serialization asset restoration rows are missing.'}
foreach($path in $serializationPaths){
    $rows=@($serializationAssets|Where-Object {$_.path -ceq $path})
    if($rows.Count -ne 1 -or $rows[0].restored -ne $true -or $rows[0].beforeSha256 -cnotmatch '^[0-9a-f]{64}$' -or
       $rows[0].afterBuildSha256 -cnotmatch '^[0-9a-f]{64}$' -or $rows[0].metaSha256 -cnotmatch '^[0-9a-f]{64}$' -or
       $rows[0].beforeSha256 -cne $rows[0].restoredSha256){throw 'Serialization asset exact-byte restoration was not established.'}
}
$identity=[IO.File]::ReadAllLines((Join-Path $data 'app.info'));if($identity.Count -ne 2 -or $identity[0] -cne 'PandaRestaurant_QA_8b3301a4' -or $identity[1] -cne 'Autoplay_QA_Player_8b3301a4'){throw 'QA Player identity mismatch.'}
$scenes=[Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes((Join-Path $data 'globalgamemanagers')))
$found=@([regex]::Matches($scenes,'Assets/(?:QAGenerated|Scenes)/[^\x00-\x1F]*?\.unity')|ForEach-Object {$_.Value})
$expected=@($startup,'Assets/Scenes/FirstLoadingScene.unity','Assets/Scenes/Stage1.unity','Assets/Scenes/LoadingScene.unity','Assets/Scenes/IntroScene.unity')
if($found.Count -ne $expected.Count){throw 'Unexpected serialized scene path markers.'};for($i=0;$i -lt $expected.Count;$i++){if($found[$i] -cne $expected[$i]){throw 'Unexpected serialized scene path order.'}}
$level=[Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes((Join-Path $data 'level0')));if(!$level.Contains('QA launch')){throw 'QA launch scene marker missing.'}
$base=Join-Path $PSScriptRoot 'qa-83a-initializers-observed-baseline.txt'
if((Get-FileHash -LiteralPath $base -Algorithm SHA256).Hash -cne '8DE5151893C8E5ED39EF46F3BD222781CB5AF85461A7782BE3414023ABB9517B'){throw 'Initializer baseline mismatch.'}
$registryFile=Join-Path $data 'RuntimeInitializeOnLoads.json'
if($service.generatedServiceInitializersAbsent -ne $true -or $service.initializerRegistryBeforeSha256 -cnotmatch '^[0-9a-f]{64}$' -or
   $service.initializerRegistryAfterSha256 -cnotmatch '^[0-9a-f]{64}$' -or
   (Get-Item -LiteralPath $registryFile -Force).Attributes -band [IO.FileAttributes]::ReparsePoint -or
   (Get-FileHash -LiteralPath $registryFile -Algorithm SHA256).Hash.ToLowerInvariant() -cne $service.initializerRegistryAfterSha256 -or
   $null -eq $service.PSObject.Properties['removedInitializerEntries'] -or $service.removedInitializerEntries -isnot [array]){throw 'Generated initializer registry provenance or absence was not established.'}
$removedSeen=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($removed in $service.removedInitializerEntries){
    if($removed -isnot [string] -or !$removedSeen.Add($removed)){throw 'Invalid or duplicate removed initializer row.'}
    $parts=$removed.Split('|')
    if($parts.Count -ne 5 -or $parts[0] -cnotmatch '^(Unity\.LevelPlay|Unity\.Purchasing[A-Za-z0-9_.-]*|Unity\.Services\.[A-Za-z0-9_.-]+|TheBackend\.ToolKit\.GoogleLogin[A-Za-z0-9_.-]*)$' -or
       $parts[2].Length -eq 0 -or $parts[3].Length -eq 0 -or $parts[4] -cnotmatch '^\d+$' -or
       $service.excludedAssemblies -cnotcontains $parts[0] -or (Test-Path -LiteralPath (Join-Path $data ('Managed/'+$parts[0]+'.dll')))){throw 'Removed initializer does not belong to an excluded, absent service assembly.'}
}
$registry=Get-Content -LiteralPath $registryFile -Raw|ConvertFrom-Json
if(@($registry.root|Where-Object {$_.assemblyName -cmatch '^(Unity\.LevelPlay$|Unity\.Purchasing|Unity\.Services\.|TheBackend\.ToolKit\.GoogleLogin)'}).Count -ne 0){throw 'Service initializer remains in the actual QA registry.'}
$expectedInit=@([IO.File]::ReadAllLines($base)|Sort-Object);$actualInit=@($registry.root | ForEach-Object {"$($_.assemblyName)|$($_.nameSpace)|$($_.className)|$($_.methodName)|$($_.loadTypes)"}|Sort-Object)
if($expectedInit.Count -ne $actualInit.Count -or @(Compare-Object -ReferenceObject $expectedInit -DifferenceObject $actualInit -CaseSensitive).Count -ne 0){throw 'Player initializer list differs from observed baseline.'}
$managed=Join-Path $data 'Managed';$null=Assert-QaIntegratedTool 'cecil' $CecilPath;[void][Reflection.Assembly]::LoadFrom($CecilPath)
$violations=[Collections.Generic.List[string]]::new()
function Visit([Mono.Cecil.TypeDefinition]$t,[string]$file){
 if($file -eq 'Assembly-CSharp.dll' -and $t.FullName -ceq 'AP01WatchdogFixture'){$violations.Add('Test-only watchdog fixture is prohibited in a normal build.')}
 if($file -eq 'Assembly-CSharp.dll' -and $t.FullName -in @('Muks.BackEnd.PopupStoreAccountFileJournal','Muks.BackEnd.PopupStoreServerFileJournal')){$violations.Add("File journal type remains: $($t.FullName)")}
 foreach($m in $t.Methods){if(!$m.HasBody){continue};foreach($i in $m.Body.Instructions){if($i.Operand -isnot [Mono.Cecil.MethodReference]){continue};$r=$i.Operand;$d=$r.DeclaringType.FullName
  if($d -like 'BackEnd.SendQueue*' -or $d -like 'BackEnd.Functions.*' -or ($d -eq 'BackEnd.Backend' -and $r.Name -notin @('get_IsInitialized','get_IsLogin'))){$violations.Add("$file | $($m.FullName) | $($r.FullName)")}
 }};foreach($nested in $t.NestedTypes){Visit $nested $file}
}
foreach($f in Get-ChildItem -LiteralPath $managed -File -Filter '*.dll') {if($f.Name -eq 'Backend.dll'){continue};try{$a=[Mono.Cecil.AssemblyDefinition]::ReadAssembly($f.FullName)}catch{throw "Could not inspect managed assembly $($f.Name): $($_.Exception.Message)"};try{foreach($t in $a.MainModule.Types){Visit $t $f.Name}}finally{$a.Dispose()}}
if($violations.Count){throw ('Forbidden IL references or journal types: '+($violations -join '; '))}
$dirs=@($data,(Join-Path $root 'MonoBleedingEdge'),(Join-Path $root 'D3D12'));$files=[Collections.Generic.List[IO.FileInfo]]::new()
foreach($f in Get-ChildItem -LiteralPath $root -Force -File){if($f.Extension -in @('.exe','.dll')){$files.Add($f)}}
foreach($dir in $dirs){if(!(Test-Path -LiteralPath $dir -PathType Container)){throw "Expected payload directory missing: $dir"};$ditem=Get-Item -LiteralPath $dir -Force;if($ditem.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Reparse directory rejected: $dir"};foreach($entry in Get-ChildItem -LiteralPath $dir -Recurse -Force){if($entry.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Reparse payload rejected: $($entry.FullName)"};if(!$entry.PSIsContainer){$files.Add($entry)}}}
foreach($f in $files){if($f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Reparse file rejected: $($f.FullName)"}}
[string[]]$relative=@($files | ForEach-Object {$_.FullName.Substring($root.Length+1).Replace('\','/')})
[Array]::Sort($relative,[StringComparer]::Ordinal)
$seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($path in $relative){if(!$seen.Add($path)){throw 'Duplicate paths.'}}
$native=@($relative|Where-Object {($_ -match '(?i)\.(dll|exe|so|dylib|bundle)$') -and ($_ -notlike "$dataName/Managed/*")}|Sort-Object -CaseSensitive)
$allowedNative=@('D3D12/D3D12Core.dll','MonoBleedingEdge/EmbedRuntime/MonoPosixHelper.dll','MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll',"$dataName/Plugins/x86_64/lib_burst_generated.dll",'PandaRestaurant-Autoplay-QA.exe','UnityCrashHandler64.exe','UnityPlayer.dll')|Sort-Object -CaseSensitive
if($native.Count -ne $allowedNative.Count -or @(Compare-Object -ReferenceObject $allowedNative -DifferenceObject $native -CaseSensitive).Count -ne 0){throw ('Native executable list mismatch: '+($native -join ', '))}
$hashes=@(foreach($path in $relative){(Get-FileHash -LiteralPath (Join-Path $root $path) -Algorithm SHA256).Hash.ToLowerInvariant()})
$manifest=[ordered]@{schemaVersion=1;buildId=$BuildId;companyName='PandaRestaurant_QA_8b3301a4';productName='Autoplay_QA_Player_8b3301a4';startupScene=$startup;paths=$relative;sha256=$hashes;serviceIsolationEvidenceSha256=$result.serviceIsolationEvidenceSha256;selectedSourceInputsSha256=$result.sourceManifestSha256}
if($null -ne $result.PSObject.Properties['gameInputsSha256']){
    $gameInputsFile=Join-Path $root 'game-inputs.json'
    if($result.gameInputsPath -cne 'game-inputs.json' -or $result.gameInputsUnchanged -ne $true -or
       $result.gameInputsSha256 -cnotmatch '^[0-9a-f]{64}$' -or ((Get-Item -LiteralPath $gameInputsFile -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
       (Get-FileHash -LiteralPath $gameInputsFile -Algorithm SHA256).Hash.ToLowerInvariant() -cne $result.gameInputsSha256){throw 'Game input manifest identity is missing or changed.'}
    $manifest.gameInputsSha256=$result.gameInputsSha256
    $manifest.gameInputsFingerprint=$result.gameInputsFingerprint
}
if($ValidateOnly){Write-Output "VALIDATION_ONLY_PASSED build=$BuildId files=$($relative.Count) initializerCount=$($actualInit.Count)";return}
$dest=Join-Path $root 'qa-build-evidence.json';if(Test-Path -LiteralPath $dest){throw 'Refusing to overwrite evidence manifest.'}
$json=$manifest|ConvertTo-Json -Depth 5;$bytes=[Text.UTF8Encoding]::new($false).GetBytes($json);$stream=$null
try{$stream=[IO.File]::Open($dest,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None);$stream.Write($bytes,0,$bytes.Length);$stream.Flush()}catch{if($null -ne $stream){$stream.Dispose();[IO.File]::Delete($dest)};throw}finally{if($null -ne $stream){$stream.Dispose()}}
Write-Output "EVIDENCE_CREATED path=$dest files=$($relative.Count) sha256=$((Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash.ToLowerInvariant())"
