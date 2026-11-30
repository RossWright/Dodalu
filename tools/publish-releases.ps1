param(
    [Parameter(Mandatory = $true)]
    [string]$Version,

    [ValidateSet("win-stable", "win-beta", "linux-stable", "linux-beta")]
    [string]$Channel = "win-stable",

    [string]$Configuration = "Release",

    [string]$Repository = "RossWright/Dodalu"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

# Allow SemVer + prerelease (e.g. 2026.0.0-beta.13) for local/CI dogfood.
if ($Version -notmatch '^\d+(\.\d+){1,3}(-[0-9A-Za-z.-]+)?$') {
    throw "Version must look like 2026.0.0, 2026.0.0-19, or 2026.0.0-19.0 (got '$Version')."
}

Write-Host "=== 1/2 Pack Velopack ($Channel $Version) ==="
& (Join-Path $PSScriptRoot "pack-velopack.ps1") `
    -Channel $Channel `
    -Version $Version `
    -Configuration $Configuration
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

$packOut = Join-Path $root "artifacts\velopack\$Channel"
if (-not (Test-Path -LiteralPath $packOut)) {
    throw "Pack output missing: $packOut"
}

Write-Host "=== 2/2 Upload $packOut to GitHub Releases ($Repository) ==="
$publish = Join-Path $PSScriptRoot "publish-github-release.sh"
if (-not (Get-Command bash -ErrorAction SilentlyContinue)) {
    throw "bash is required to upload the GitHub Release (Git Bash or WSL)."
}

$env:DODALU_RELEASES_REPO = $Repository
& bash $publish --version $Version --pack-dir $packOut
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

Write-Host ""
Write-Host "Release: https://github.com/$Repository/releases/tag/v$Version"
Write-Host "The installed app checks that release. Set GH_TOKEN if the upload was skipped."
