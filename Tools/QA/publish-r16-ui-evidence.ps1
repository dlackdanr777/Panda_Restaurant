param(
    [switch]$Push,
    [string]$Remote = "origin",
    [string]$TargetBranch = "qa-evidence/d4ea74e2-5c05-4980-8fb8-b50f244de10e"
)

$ErrorActionPreference = "Stop"
$CorrelationId = "d4ea74e2-5c05-4980-8fb8-b50f244de10e"
$RepositoryRoot = (git rev-parse --show-toplevel).Trim()
$PublishRelative = "Review/$CorrelationId/publish"
$PublishRoot = Join-Path $RepositoryRoot ($PublishRelative -replace "/", "\")
$ManifestPath = Join-Path $PublishRoot "manifest.csv"
$ReviewPath = Join-Path $PublishRoot "Review.md"
$TemporaryIndex = Join-Path $RepositoryRoot ("Temp\QA\publish-" + [guid]::NewGuid().ToString("N") + ".index")
$Commit = $null

function Invoke-Git {
    param([string[]]$Arguments)
    & git @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "git $($Arguments -join ' ') failed with exit code $LASTEXITCODE."
    }
}

function Read-BigEndianInt {
    param([byte[]]$Bytes, [int]$Offset)
    return (($Bytes[$Offset] -shl 24) -bor ($Bytes[$Offset + 1] -shl 16) -bor
        ($Bytes[$Offset + 2] -shl 8) -bor $Bytes[$Offset + 3])
}

try {
    if (-not (Test-Path $ManifestPath)) {
        throw "PUBLISH_PENDING: manifest.csv is missing. Complete a valid album capture first."
    }

    $SourceHead = (git rev-parse HEAD).Trim()
    $Rows = @(Import-Csv -Path $ManifestPath)
    if ($Rows.Count -eq 0) {
        throw "PUBLISH_PENDING: manifest.csv contains no publishable captures."
    }

    $TotalBytes = [int64]0
    $ByPath = @{}
    foreach ($Row in $Rows) {
        $RelativePath = [string]$Row.path
        if ([string]::IsNullOrWhiteSpace($RelativePath) -or $RelativePath.Contains("..") -or
            $RelativePath.StartsWith("/") -or $RelativePath.StartsWith("\")) {
            throw "Manifest path is invalid: $RelativePath"
        }
        $FilePath = Join-Path $PublishRoot ($RelativePath -replace "/", "\")
        if (-not (Test-Path -PathType Leaf $FilePath)) {
            throw "Manifest file is missing: $RelativePath"
        }
        $Info = Get-Item $FilePath
        if ($Info.Length -gt 100000000) {
            throw "Manifest file exceeds 100,000,000 bytes: $RelativePath"
        }
        $Bytes = [System.IO.File]::ReadAllBytes($FilePath)
        if ($Bytes.Length -lt 24 -or $Bytes[0] -ne 137 -or $Bytes[1] -ne 80 -or
            $Bytes[2] -ne 78 -or $Bytes[3] -ne 71 -or
            $Bytes[$Bytes.Length - 8] -ne 73 -or $Bytes[$Bytes.Length - 7] -ne 69 -or
            $Bytes[$Bytes.Length - 6] -ne 78 -or $Bytes[$Bytes.Length - 5] -ne 68) {
            throw "Manifest file is not a complete PNG: $RelativePath"
        }
        $Width = Read-BigEndianInt -Bytes $Bytes -Offset 16
        $Height = Read-BigEndianInt -Bytes $Bytes -Offset 20
        if ($Width -ne [int]$Row.width -or $Height -ne [int]$Row.height) {
            throw "PNG dimensions do not match manifest: $RelativePath"
        }
        $Hash = (Get-FileHash -Algorithm SHA256 -Path $FilePath).Hash.ToLowerInvariant()
        if ($Hash -ne ([string]$Row.sha256).ToLowerInvariant() -or
            $Info.Length -ne [int64]$Row.bytes) {
            throw "PNG bytes or SHA-256 do not match manifest: $RelativePath"
        }
        if ($ByPath.ContainsKey($RelativePath)) {
            throw "Manifest contains a duplicate path: $RelativePath"
        }
        $ByPath[$RelativePath] = $true
        $Row.sourceVersion = $SourceHead
        $Row.status = if ($Row.requestedLanguage -eq $Row.renderedLanguage) { "READY" } else { "REVIEW" }
        $TotalBytes += $Info.Length
    }

    $ManifestLines = $Rows | ConvertTo-Csv -NoTypeInformation
    $Utf8 = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllLines($ManifestPath, $ManifestLines, $Utf8)
    if (Test-Path $ReviewPath) {
        $ReviewText = [System.IO.File]::ReadAllText($ReviewPath)
        $ReviewText = [regex]::Replace($ReviewText, "(?m)^- source:.*$",
            "- source: ``$SourceHead`` / Unity 6000.0.16f1")
        [System.IO.File]::WriteAllText($ReviewPath, $ReviewText, $Utf8)
    }

    $ActualPngs = @(Get-ChildItem $PublishRoot -Recurse -File -Filter *.png |
        ForEach-Object {
            $_.FullName.Substring($PublishRoot.Length).TrimStart("\").Replace("\", "/")
        })
    $ManifestPaths = @($Rows | ForEach-Object { [string]$_.path })
    $Unlisted = @($ActualPngs | Where-Object { $ManifestPaths -notcontains $_ })
    if ($Unlisted.Count -gt 0) {
        throw "Publish folder contains PNG files missing from manifest: $($Unlisted -join ', ')"
    }

    $Base = $SourceHead
    $RemoteLine = @(git ls-remote --exit-code $Remote "refs/heads/$TargetBranch" 2>$null)
    if ($LASTEXITCODE -eq 0 -and $RemoteLine.Count -gt 0) {
        $Base = ($RemoteLine[0] -split "`t")[0]
    }

    $OldIndex = $env:GIT_INDEX_FILE
    try {
        New-Item -ItemType Directory -Force -Path (Split-Path $TemporaryIndex -Parent) | Out-Null
        $env:GIT_INDEX_FILE = $TemporaryIndex
        Invoke-Git @("read-tree", $Base)
        Invoke-Git @("add", "--", $PublishRelative)
        $Staged = @(git diff --cached --name-only $Base)
        if ($LASTEXITCODE -ne 0) {
            throw "Could not inspect the temporary evidence index."
        }
        if ($Staged.Count -eq 0) {
            throw "No publish files differ from the selected branch base."
        }
        foreach ($Path in $Staged) {
            if (-not ($Path -eq $PublishRelative -or $Path.StartsWith("$PublishRelative/"))) {
                throw "Temporary index contains a path outside publish/: $Path"
            }
            $BlobBytes = [int64](git cat-file -s ":$Path")
            if ($LASTEXITCODE -ne 0 -or $BlobBytes -gt 100000000) {
                throw "Staged blob exceeds the limit or cannot be read: $Path"
            }
        }
        $Tree = (git write-tree).Trim()
        $Message = "Panda UI R16 evidence " + $CorrelationId +
            "`n`nCo-authored-by: Copilot <223556219+Copilot@users.noreply.github.com>"
        $Commit = (& git commit-tree $Tree -p $Base -m $Message).Trim()
        if ($LASTEXITCODE -ne 0) {
            throw "Could not create the evidence commit object."
        }
        if ($Push) {
            Invoke-Git @("push", $Remote, "${Commit}:refs/heads/$TargetBranch")
        }
    }
    finally {
        $env:GIT_INDEX_FILE = $OldIndex
        if (Test-Path $TemporaryIndex) {
            Remove-Item -LiteralPath $TemporaryIndex -Force
        }
        if (Test-Path ($TemporaryIndex + ".lock")) {
            Remove-Item -LiteralPath ($TemporaryIndex + ".lock") -Force
        }
    }

    [pscustomobject]@{
        SourceHead = $SourceHead
        BaseCommit = $Base
        Commit = $Commit
        Branch = $TargetBranch
        Pushed = [bool]$Push
        Images = $Rows.Count
        Bytes = $TotalBytes
        Review = "$PublishRelative/Review.md"
        Manifest = "$PublishRelative/manifest.csv"
    } | ConvertTo-Json
}
catch {
    Write-Error $_
    exit 1
}
