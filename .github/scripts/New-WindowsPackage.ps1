[CmdletBinding()]
param(
    [string]$OutputDirectory,
    [string]$DotNet = 'dotnet'
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).ProviderPath
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $repoRoot 'artifacts/windows-release'
}
$outputRoot = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$buildRoot = [IO.Directory]::CreateTempSubdirectory('epinelps-windows-package-').FullName
$stage = Join-Path $buildRoot 'stage'
$zipName = 'epinelps-windows-x64.zip'

try {
    New-Item -ItemType Directory -Path $stage | Out-Null
    foreach ($project in 'ServerSelector.Desktop', 'EpinelPS') {
        $publish = Join-Path $buildRoot $project
        & $DotNet publish (Join-Path $repoRoot "$project/$project.csproj") `
            --configuration Release --runtime win-x64 --self-contained true `
            --artifacts-path (Join-Path $buildRoot 'build') --output $publish
        if ($LASTEXITCODE -ne 0) {
            throw "Publish failed for $project (exit $LASTEXITCODE)."
        }
        Get-ChildItem -LiteralPath $publish -Force | Copy-Item -Destination $stage -Recurse -Force
    }
    Copy-Item -LiteralPath (Join-Path $repoRoot 'ServerSelector.Desktop/sodium.dll') -Destination $stage -Force

    $required = 'EpinelPS.exe', 'ServerSelector.Desktop.exe', 'gameconfig.json', 'gameversion.json', 'sodium.dll'
    foreach ($name in $required) {
        $file = Get-Item -LiteralPath (Join-Path $stage $name)
        if ($file.PSIsContainer -or $file.Length -le 0) {
            throw "Invalid package file: $name"
        }
    }
    foreach ($name in 'db.json', 'serverselectorsettings.json', 'cache', 'logs') {
        if (Test-Path -LiteralPath (Join-Path $stage $name)) {
            throw "Unexpected runtime file or directory: $name"
        }
    }

    $tempZip = Join-Path $buildRoot $zipName
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $tempZip, [IO.Compression.CompressionLevel]::Optimal, $false)
    [IO.Directory]::CreateDirectory($outputRoot) | Out-Null
    $zip = Join-Path $outputRoot $zipName
    [IO.File]::Move($tempZip, $zip, $true)
    Write-Host "Created $zip"
}
finally {
    $resolved = (Resolve-Path -LiteralPath $buildRoot).ProviderPath
    $tempParent = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath([IO.Path]::GetTempPath()))
    if ([IO.Path]::GetDirectoryName($resolved) -eq $tempParent -and [IO.Path]::GetFileName($resolved).StartsWith('epinelps-windows-package-')) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
