param(
    [string]$Version = "2026.0.0-beta.18",
    [string]$Channel = "win-beta",
    [string]$PublishDir = "",
    [string]$OutputDir = "",
    [string]$Configuration = "Release",
    [string]$AzureTrustedSignFile = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

if ([string]::IsNullOrWhiteSpace($PublishDir)) {
    $PublishDir = Join-Path $root "src\RossWright.Dodalu.App\bin\$Configuration\net10.0\win-x64\publish"
}
if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $OutputDir = Join-Path $root "artifacts\velopack\$Channel"
}

if (-not (Test-Path -LiteralPath (Join-Path $PublishDir "Dodalu.exe"))) {
    throw "Publish directory is missing Dodalu.exe: $PublishDir"
}

function ConvertTo-MsiProductVersion([string]$ProductVersion) {
    # Keep in lockstep with ProductReleaseVersion.ToMsiProductVersion.
    # Major must be < 256. Market year 2026 cannot be major.
    # 2026.0.0-beta.18 → 26.0.18 (legacy installs).
    # 2026.0.0-19.0 → 26.0.1900; 2026.0.0-19 → 26.0.1999; 2026.0.0 → 26.0.50000.
    if ($ProductVersion -match '^(\d+)\.(\d+)\.(\d+)-beta\.(\d+)$') {
        $year = [int]$Matches[1] % 100
        return "$year.$($Matches[2]).$($Matches[4])"
    }

    if ($ProductVersion -match '^(\d+)\.(\d+)\.(\d+)-(\d+)\.(\d+)$') {
        $year = [int]$Matches[1] % 100
        $build = ([int]$Matches[4] * 100) + [int]$Matches[5]
        return "$year.$($Matches[2]).$build"
    }

    if ($ProductVersion -match '^(\d+)\.(\d+)\.(\d+)-(\d+)$') {
        $year = [int]$Matches[1] % 100
        $build = ([int]$Matches[4] * 100) + 99
        return "$year.$($Matches[2]).$build"
    }

    if ($ProductVersion -match '^(\d+)\.(\d+)\.(\d+)$') {
        $year = [int]$Matches[1] % 100
        $build = 50000 + [int]$Matches[3]
        return "$year.$($Matches[2]).$build"
    }

    throw "Cannot map '$ProductVersion' to an MSI ProductVersion (major.minor.build)."
}

function Find-SigningDlib {
    $roots = @(
        (Join-Path $env:USERPROFILE ".nuget\packages\microsoft.trusted.signing.client")
        (Join-Path $env:USERPROFILE ".dotnet\tools\.store")
    )
    foreach ($search in $roots) {
        if (-not (Test-Path -LiteralPath $search)) {
            continue
        }

        $hit = Get-ChildItem -LiteralPath $search -Filter "Azure.CodeSigning.Dlib.dll" -Recurse -ErrorAction SilentlyContinue |
            Select-Object -First 1
        if ($hit) {
            return $hit.FullName
        }
    }

    return $null
}

function Install-SigningDlib {
    $restoreDir = Join-Path $OutputDir "trusted-signing-restore"
    New-Item -ItemType Directory -Force -Path $restoreDir | Out-Null
    $proj = Join-Path $restoreDir "sign.csproj"
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.Trusted.Signing.Client" Version="1.0.95" />
  </ItemGroup>
</Project>
"@ | Set-Content -LiteralPath $proj -Encoding utf8
    dotnet restore $proj --verbosity quiet
    if ($LASTEXITCODE -ne 0) {
        throw "Could not restore Microsoft.Trusted.Signing.Client"
    }

    return Find-SigningDlib
}

$msiVersion = ConvertTo-MsiProductVersion $Version
$stage = Join-Path $root "artifacts\msi-publish"
if (Test-Path -LiteralPath $stage) {
    Remove-Item -LiteralPath $stage -Recurse -Force
}

New-Item -ItemType Directory -Force -Path $stage | Out-Null
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
Copy-Item -Path (Join-Path $PublishDir "*") -Destination $stage -Recurse -Force
Set-Content -LiteralPath (Join-Path $stage "dodalu-no-self-update") -Value "" -Encoding ascii

$wixProj = Join-Path $root "packaging\wix\Dodalu.Installer.wixproj"
$wixOut = Join-Path $root "artifacts\wix"
New-Item -ItemType Directory -Force -Path $wixOut | Out-Null

Write-Host "Building per-machine MSI (ProductVersion $msiVersion) from $stage"
dotnet build $wixProj `
    -c $Configuration `
    -p:PublishFolder="$stage\" `
    -p:MsiVersion=$msiVersion `
    -p:OutputPath="$wixOut\"
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

$built = Get-ChildItem -LiteralPath $wixOut -Filter "*.msi" | Select-Object -First 1
if (-not $built) {
    throw "WiX build did not produce an .msi in $wixOut"
}

$versionedName = "Dodalu-$Version-win-x64.msi"
$aliasName = "Dodalu-$Channel.msi"
$versionedPath = Join-Path $OutputDir $versionedName
$aliasPath = Join-Path $OutputDir $aliasName
Copy-Item -LiteralPath $built.FullName -Destination $versionedPath -Force
Copy-Item -LiteralPath $built.FullName -Destination $aliasPath -Force

if (-not [string]::IsNullOrWhiteSpace($AzureTrustedSignFile) -and (Test-Path -LiteralPath $AzureTrustedSignFile)) {
    $signtool = Get-Command signtool -ErrorAction SilentlyContinue
    if (-not $signtool) {
        $sdk = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Directory -ErrorAction SilentlyContinue |
            Sort-Object Name -Descending |
            ForEach-Object { Join-Path $_.FullName "x64\signtool.exe" } |
            Where-Object { Test-Path $_ } |
            Select-Object -First 1
        if ($sdk) {
            $signtool = Get-Command $sdk
        }
    }

    $dlib = Find-SigningDlib
    if (-not $dlib) {
        $dlib = Install-SigningDlib
    }

    if (-not $signtool -or -not $dlib) {
        throw "Signing was requested but signtool or Azure.CodeSigning.Dlib.dll was not found."
    }

    Write-Host "Signing MSI with Azure Artifact Signing"
    foreach ($msi in @($versionedPath, $aliasPath)) {
        & $signtool.Source sign /v /fd SHA256 /tr http://timestamp.acs.microsoft.com /td SHA256 `
            /dlib $dlib /dmdf $AzureTrustedSignFile $msi
        if ($LASTEXITCODE -ne 0) {
            throw "signtool failed for $msi"
        }

        $sig = Get-AuthenticodeSignature -FilePath $msi
        Write-Host "MSI signature: $($sig.Status) — $($sig.SignerCertificate.Subject) ($([IO.Path]::GetFileName($msi)))"
        if ($sig.Status -ne "Valid") {
            throw "Signed MSI Authenticode status is $($sig.Status), expected Valid."
        }
    }
}
else {
    Write-Host "MSI unsigned (no AzureTrustedSignFile)."
}

Write-Host "MSI artifacts: $versionedPath"
Write-Host "MSI alias:     $aliasPath"
Write-Host "Install everyone (admin):  msiexec /i `"$versionedPath`" ALLUSERS=1 /qn"
Write-Host "Install just this user:    msiexec /i `"$versionedPath`" MSIINSTALLPERUSER=1 ALLUSERS=`"`" /qn"
Write-Host "Disable update checks:     msiexec /i `"$versionedPath`" ALLUSERS=1 DISABLEUPDATES=1 /qn"
Write-Host "Interactive: double-click the MSI and choose Everyone or Just me."
