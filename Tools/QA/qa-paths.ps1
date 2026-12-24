# Repository paths only. Dot-sourcing this helper never starts a process.
function Get-QaIntegratedProjectRoot {
    $root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
    $marker=Join-Path $root 'Tools\QA\qa-project.json'
    foreach($path in @($root,$marker,(Join-Path $root 'ProjectSettings\ProjectVersion.txt'))){
        if(!(Test-Path -LiteralPath $path)){throw 'Integrated QA project identity missing.'}
        $at=[IO.Path]::GetFullPath($path)
        while($at){if((Test-Path -LiteralPath $at) -and ((Get-Item -LiteralPath $at -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Integrated QA project path reparse rejected.'};$at=[IO.Path]::GetDirectoryName($at)}
    }
    $model=[IO.File]::ReadAllText($marker)|ConvertFrom-Json
    if($model.schemaVersion -ne 1 -or $model.projectKind -cne 'PANDA_RESTAURANT_QA_INTEGRATED'){throw 'Integrated QA project marker mismatch.'}
    return $root
}
function Assert-QaIntegratedTool([string]$kind,[string]$path){
    $root=Get-QaIntegratedProjectRoot
    $trust=[IO.File]::ReadAllText((Join-Path $root 'Tools\QA\toolchain-trust.json'))|ConvertFrom-Json
    if($trust.schemaVersion -ne 1 -or ![IO.Path]::IsPathRooted($path) -or !(Test-Path -LiteralPath $path -PathType Leaf)){throw 'QA tool configuration invalid.'}
    $at=[IO.Path]::GetFullPath($path)
    while($at){if((Get-Item -LiteralPath $at -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'QA tool path reparse rejected.'};$at=[IO.Path]::GetDirectoryName($at)}
    $hash=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    if($hash -cne $trust.$kind.sha256){throw ('Reviewed QA tool image mismatch: '+$kind)}
    return [ordered]@{kind=$kind;path=[IO.Path]::GetFullPath($path);sha256=$hash;requiredVersion=$trust.$kind.version}
}
