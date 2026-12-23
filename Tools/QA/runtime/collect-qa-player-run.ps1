param(
    [Parameter(Mandatory=$true)][string]$LogPath,
    [Parameter(Mandatory=$true)][string]$RunId,
    [string]$OutputRoot,
    [switch]$RunLocalOutput
)
$ErrorActionPreference = 'Stop'
$qaPaths=Join-Path $PSScriptRoot '..\qa-paths.ps1'
if(!(Test-Path -LiteralPath $qaPaths -PathType Leaf) -or ((Get-Item -LiteralPath $qaPaths -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or (Get-FileHash -LiteralPath $qaPaths -Algorithm SHA256).Hash -cne '50C2E35A3376A0675C82221F52AE1831BD83DEBA9D3D20C98DF91945F91B8A9F'){throw 'Reviewed repository path helper missing or changed.'}
. $qaPaths

try {
    if ($RunId -cnotmatch '^[0-9a-f]{32}$' -or $RunId -eq ('0' * 32)) { throw 'Invalid expected run ID.' }
    $evidenceRoot = [IO.Path]::GetFullPath((Join-Path (Get-QaIntegratedProjectRoot) 'QARuns\evidence')).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    $workspace = Get-QaIntegratedProjectRoot
    $qaRoot = $workspace
    $qaRuns = [IO.Path]::GetFullPath((Join-Path $qaRoot 'QARuns'))
    $inputFile = [IO.Path]::GetFullPath($LogPath)
    $qaExpected = [IO.Path]::GetFullPath((Join-Path (Join-Path $qaRuns $RunId) 'player.log'))
    $fromQaRun = [string]::Equals($inputFile,$qaExpected,[StringComparison]::OrdinalIgnoreCase)
    if ($RunLocalOutput -and ($PSBoundParameters.ContainsKey('OutputRoot') -or !$fromQaRun)) { throw 'Run-local output requires the matching QA run log and no output root override.' }
    if (!$RunLocalOutput -and [string]::IsNullOrWhiteSpace($OutputRoot)) { $OutputRoot = Join-Path $evidenceRoot 'collected-player-runs' }; $outputDir = if ($RunLocalOutput) { [IO.Path]::GetFullPath((Join-Path $qaRuns $RunId)) } else { [IO.Path]::GetFullPath($OutputRoot) }
    if ((!$inputFile.StartsWith($evidenceRoot,[StringComparison]::OrdinalIgnoreCase) -and !$fromQaRun) -or (!$RunLocalOutput -and !$outputDir.StartsWith($evidenceRoot,[StringComparison]::OrdinalIgnoreCase))) { throw 'Input must be QA evidence or the matching QARuns/<runId>/player.log; output must be QA evidence or the matching run collected folder.' }
    function Check-NoReparse([string]$path,[string]$stopRoot) {
        $cursor = [IO.Path]::GetFullPath($path)
        $stop = [IO.Path]::GetFullPath($stopRoot).TrimEnd([IO.Path]::DirectorySeparatorChar)
        while ($cursor.StartsWith($stop + [IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase) -or [string]::Equals($cursor,$stop,[StringComparison]::OrdinalIgnoreCase)) {
            if ((Test-Path -LiteralPath $cursor) -and ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse points are not permitted.' }
            if ([string]::Equals($cursor,$stop,[StringComparison]::OrdinalIgnoreCase)) { break }
            $parent = [IO.Path]::GetDirectoryName($cursor.TrimEnd([IO.Path]::DirectorySeparatorChar)); if (!$parent -or $parent -eq $cursor) { break }; $cursor = $parent
        }
    }
    if ($fromQaRun) { Check-NoReparse $inputFile $qaRoot } else { Check-NoReparse $inputFile $evidenceRoot }
    if ($RunLocalOutput) { Check-NoReparse $outputDir $qaRoot } else { Check-NoReparse $outputDir $evidenceRoot }
    $bytes = [IO.File]::ReadAllBytes($inputFile)
    $text = [Text.UTF8Encoding]::new($false,$true).GetString($bytes)
    $marker = 'AP01_PLAYER_RUN_REPORT '
    $lines = [regex]::Split($text, "`r?`n")
    $matches = @($lines | Where-Object { $_.Contains($marker) })
    if ($matches.Count -ne 1 -or !$matches[0].StartsWith($marker,[StringComparison]::Ordinal)) { throw 'Exactly one complete report line is required.' }
    if (!($text.EndsWith("`n",[StringComparison]::Ordinal)) -and $lines[-1] -eq $matches[0]) { throw 'Unterminated report line.' }
    $json = $matches[0].Substring($marker.Length)
    $report = ConvertFrom-Json -InputObject $json -AsHashtable -ErrorAction Stop
    if ($report -isnot [System.Collections.IDictionary] -or $report.runId -cne $RunId -or
        $report.status -isnot [string] -or [string]::IsNullOrEmpty($report.status) -or
        $report.end -isnot [string] -or [string]::IsNullOrEmpty($report.end) -or
        $report.runnerEnd -isnot [string] -or $report.cleanupConfirmed -isnot [bool] -or
        $report.ledgerAvailable -isnot [bool] -or $report.events -isnot [array]) { throw 'Report identity or required fields are invalid.' }
    if ($report.ledgerAvailable -and ($report.ledger -isnot [System.Collections.IDictionary] -or
        $report.ledger.status -isnot [string] -or $report.ledger.entries -isnot [array])) { throw 'Available ledger is malformed.' }
    foreach ($event in $report.events) { if ($event -isnot [System.Collections.IDictionary]) { throw 'Malformed event.' } }
    if ($report.ledgerAvailable) { foreach ($entry in $report.ledger.entries) { if ($entry -isnot [System.Collections.IDictionary]) { throw 'Malformed ledger entry.' } } }
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $logHash = [Convert]::ToHexString($sha.ComputeHash($bytes)).ToLowerInvariant() } finally { $sha.Dispose() }
    [IO.Directory]::CreateDirectory($outputDir) | Out-Null
    if ($RunLocalOutput) { Check-NoReparse $outputDir $qaRoot } else { Check-NoReparse $outputDir $evidenceRoot }
    $target = if ($RunLocalOutput) { Join-Path $outputDir 'collected' } else { Join-Path $outputDir $RunId }
    if ($RunLocalOutput) { Check-NoReparse $target $qaRoot } else { Check-NoReparse $target $evidenceRoot }
    if ([IO.Directory]::Exists($target) -or [IO.File]::Exists($target)) { throw 'Run output already exists; refusing overwrite.' }
    $staging = Join-Path $outputDir ('.staging-' + [Guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($staging) | Out-Null
    $utf8 = [Text.UTF8Encoding]::new($false)
    [IO.File]::WriteAllText((Join-Path $staging 'player-report.json'),$json,$utf8)
    function CsvText($value) {
        if ($null -eq $value) { return '' }
        $s = [string]$value
        if ($s -match '^[\s]*[=+@\-]' -and $s -notmatch '^-[0-9]+(?:\.[0-9]+)?$') { return "'" + $s }
        return $s
    }
    $eventRows = @($report.events | ForEach-Object { [pscustomobject][ordered]@{
        playSeconds=(CsvText $_.playSeconds); processingSeconds=(CsvText $_.processingSeconds); kind=(CsvText $_.kind); detail=(CsvText $_.detail);
        gold=(CsvText $_.gold); diamonds=(CsvText $_.diamonds); lifetimeIncome=(CsvText $_.lifetimeIncome); score=(CsvText $_.score);
        waitingPeople=(CsvText $_.waitingPeople); goalOwned=(CsvText $_.goalOwned); goalEquipped=(CsvText $_.goalEquipped);
        targetId=(CsvText $_.targetId); targetOwned=(CsvText $_.targetOwned); targetEquipped=(CsvText $_.targetEquipped)
    } })
    $eventHeader = '"playSeconds","processingSeconds","kind","detail","gold","diamonds","lifetimeIncome","score","waitingPeople","goalOwned","goalEquipped","targetId","targetOwned","targetEquipped"'
    $eventCsv = if ($eventRows.Count) { ($eventRows | ConvertTo-Csv) -join "`r`n" } else { $eventHeader }
    [IO.File]::WriteAllText((Join-Path $staging 'events.csv'),$eventCsv + "`r`n",$utf8)
    $ledgerRows = if ($report.ledgerAvailable) { @($report.ledger.entries | ForEach-Object { [pscustomobject][ordered]@{
        playSeconds=(CsvText $_.playSeconds); processingSeconds=(CsvText $_.processingSeconds); before=(CsvText $_.before); after=(CsvText $_.after); requested=(CsvText $_.requested); observed=(CsvText $_.observed)
    } }) } else { @() }
    $ledgerHeader = '"playSeconds","processingSeconds","before","after","requested","observed"'
    $ledgerCsv = if ($ledgerRows.Count) { ($ledgerRows | ConvertTo-Csv) -join "`r`n" } else { $ledgerHeader }
    [IO.File]::WriteAllText((Join-Path $staging 'ledger.csv'),$ledgerCsv + "`r`n",$utf8)
    $meta = [ordered]@{ runId=$RunId; sourceLog=$inputFile; sourceLogSha256=$logHash; ledgerAvailable=$report.ledgerAvailable;
        sourceStatus=$report.status; resultInterpretation='Source status is unchanged. CSV rows are observations, not acceptance.' }
    [IO.File]::WriteAllText((Join-Path $staging 'collection.json'),($meta | ConvertTo-Json -Depth 8),$utf8)
    [IO.Directory]::Move($staging,$target)
    Write-Output "COLLECTED $target events=$($eventRows.Count) ledger=$($ledgerRows.Count) sourceStatus=$($report.status)"
    exit 0
} catch {
    [Console]::Error.WriteLine('COLLECTION_BLOCKED ' + $_.Exception.Message)
    exit 1
}
