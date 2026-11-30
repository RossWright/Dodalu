param(
    [ValidateSet("win-stable", "win-beta", "win-alpha", "linux-stable", "linux-beta", "linux-alpha")]
    [string]$Channel = "win-stable",
    [string]$Version = "2026.0.0-beta.18",
    [string]$Configuration = "Release",
    # Azure Artifact Signing metadata.json (UTF-8 no BOM). Windows only.
    # When omitted, builds from AZURE_TRUSTED_SIGNING_{ENDPOINT,ACCOUNT,PROFILE} if set.
    [string]$AzureTrustedSignFile = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

if ($Channel.StartsWith("win-")) {
    & (Join-Path $PSScriptRoot "publish-dodalu.ps1") -Runtime "win-x64" -Configuration $Configuration -Version $Version
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    $packDir = Join-Path $root "src\RossWright.Dodalu.App\bin\$Configuration\net10.0\win-x64\publish"
    $mainExe = "Dodalu.exe"
    $runtime = "win-x64"
    $icon = Join-Path $root "art\logo.ico"
}
elseif ($Channel.StartsWith("linux-")) {
    # Prefer the bash helper on native Linux; PowerShell path still works via pwsh + vpk [linux].
    $publishSh = Join-Path $PSScriptRoot "publish-dodalu.sh"
    if (Test-Path $publishSh) {
        & bash $publishSh --runtime linux-x64 --configuration $Configuration --version $Version
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
    else {
        & (Join-Path $PSScriptRoot "publish-dodalu.ps1") -Runtime "linux-x64" -Configuration $Configuration -Version $Version
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }

    $packDir = Join-Path $root "src\RossWright.Dodalu.App\bin\$Configuration\net10.0\linux-x64\publish"
    $mainExe = "Dodalu"
    $runtime = "linux-x64"
    $icon = Join-Path $root "art\logo.png"
    Write-Host "Velopack ships Linux as a self-updating AppImage; .deb wraps it for first install."
}
else {
    throw "Unsupported channel: $Channel"
}

if (-not (Get-Command vpk -ErrorAction SilentlyContinue)) {
    Write-Host "Installing vpk dotnet tool..."
    dotnet tool update -g vpk
}

$out = Join-Path $root "artifacts\velopack\$Channel"
New-Item -ItemType Directory -Force -Path $out | Out-Null

function Resolve-AzureTrustedSignFile {
    param([string]$ExplicitPath)

    if (-not [string]::IsNullOrWhiteSpace($ExplicitPath)) {
        if (-not (Test-Path -LiteralPath $ExplicitPath)) {
            throw "AzureTrustedSignFile not found: $ExplicitPath"
        }
        return (Resolve-Path -LiteralPath $ExplicitPath).Path
    }

    $endpoint = $env:AZURE_TRUSTED_SIGNING_ENDPOINT
    $account = $env:AZURE_TRUSTED_SIGNING_ACCOUNT
    $profile = $env:AZURE_TRUSTED_SIGNING_PROFILE
    if ([string]::IsNullOrWhiteSpace($endpoint) -or
        [string]::IsNullOrWhiteSpace($account) -or
        [string]::IsNullOrWhiteSpace($profile)) {
        return $null
    }

    $metaPath = Join-Path $out "trusted-signing-metadata.json"
    # Force AzureCliCredential (azure/login). Other DefaultAzureCredential
    # sources on GitHub runners often authenticate as the wrong identity and 403.
    $json = (@{
            Endpoint               = $endpoint.TrimEnd('/')
            CodeSigningAccountName = $account
            CertificateProfileName = $profile
            ExcludeCredentials     = @(
                "ManagedIdentityCredential"
                "EnvironmentCredential"
                "WorkloadIdentityCredential"
                "SharedTokenCacheCredential"
                "VisualStudioCredential"
                "VisualStudioCodeCredential"
                "AzurePowerShellCredential"
                "AzureDeveloperCliCredential"
                "InteractiveBrowserCredential"
            )
        } | ConvertTo-Json -Compress)
    $utf8NoBom = New-Object System.Text.UTF8Encoding $false
    [System.IO.File]::WriteAllText($metaPath, $json, $utf8NoBom)
    Write-Host "Wrote Artifact Signing metadata: $metaPath"
    return $metaPath
}

$packId = if ($Channel.StartsWith("win-")) { "Dodalu.App" } else { "Dodalu" }
$vpkArgs = @(
    "pack",
    "--packId", $packId,
    "--packVersion", $Version,
    "--packDir", $packDir,
    "--mainExe", $mainExe,
    "--channel", $Channel,
    "--runtime", $runtime,
    "--icon", $icon,
    "--outputDir", $out,
    "--packTitle", "Dodalu"
)

$signFile = $null
if ($Channel.StartsWith("win-")) {
    $signFile = Resolve-AzureTrustedSignFile -ExplicitPath $AzureTrustedSignFile
    if ($signFile) {
        $vpkArgs += @("--azureTrustedSignFile", $signFile)
        Write-Host "Signing Windows pack with Azure Artifact Signing ($signFile)"
    }
    else {
        Write-Host "Windows pack unsigned (no AzureTrustedSignFile / AZURE_TRUSTED_SIGNING_*)."
    }
}

if ($Channel.StartsWith("linux-")) {
    # Cross-compile from Windows needs the [linux] directive; on Linux host vpk pack is fine.
    # Always use the directive so this script works from either OS.
    $vpkArgs = @("[linux]") + $vpkArgs + @("--categories", "Utility;Development;")
}

& vpk @vpkArgs
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Velopack artifacts in $out"
if ($Channel.StartsWith("linux-")) {
    $packDeb = Join-Path $PSScriptRoot "pack-deb.sh"
    if (Test-Path $packDeb) {
        & bash $packDeb --channel $Channel --version $Version --output-dir $out
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        Write-Host "First install: sudo apt install ./artifacts/velopack/$Channel/dodalu_${Version}_amd64.deb"
    }
    else {
        Write-Host "Linux: chmod +x the .AppImage and run it (pack-deb.sh missing)."
    }
}
else {
    if ($signFile) {
        $setup = Get-ChildItem -LiteralPath $out -Filter "*-Setup.exe" | Select-Object -First 1
        if ($setup) {
            $sig = Get-AuthenticodeSignature -FilePath $setup.FullName
            Write-Host "Setup signature: $($sig.Status) — $($sig.SignerCertificate.Subject)"
            if ($sig.Status -ne "Valid") {
                throw "Signed Setup.exe Authenticode status is $($sig.Status), expected Valid."
            }
        }
    }

    $packMsi = Join-Path $PSScriptRoot "pack-msi.ps1"
    & $packMsi -Version $Version -Channel $Channel -PublishDir $packDir -OutputDir $out -Configuration $Configuration -AzureTrustedSignFile "$signFile"
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Write-Host "Use publish.bat <version> to upload this channel to GitHub Releases."
}
