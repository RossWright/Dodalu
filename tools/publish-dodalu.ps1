param(
    [string]$Runtime = "win-x64",
    [string]$Configuration = "Release",
    [string]$Version = ""
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$appProject = Join-Path $root "src\RossWright.Dodalu.App\RossWright.Dodalu.App.csproj"
$mcpProject = Join-Path $root "src\RossWright.Dodalu.Mcp\RossWright.Dodalu.Mcp.csproj"
$outputPath = Join-Path $root "src\RossWright.Dodalu.App\bin\$Configuration\net10.0\$Runtime\publish"

if (Test-Path $outputPath) {
    Remove-Item -LiteralPath $outputPath -Recurse -Force
}

New-Item -ItemType Directory -Path $outputPath | Out-Null

$versionArgs = @()
if (-not [string]::IsNullOrWhiteSpace($Version)) {
    $versionArgs += "-p:Version=$Version"
    $versionArgs += "-p:InformationalVersion=$Version"
}

# MCP first so RID output exists if the app Build target copies beside itself.
dotnet publish $mcpProject `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=false `
    @versionArgs `
    -o $outputPath
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

dotnet publish $appProject `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=false `
    @versionArgs `
    -o $outputPath
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

Write-Host "Published Dodalu desktop app and MCP server to $outputPath"
if ($Runtime -like "win-*") {
    Write-Host "Run: $outputPath\Dodalu.exe"
    Write-Host "MCP: $outputPath\RossWright.Dodalu.Mcp.exe"
}
else {
    Write-Host "Run: $outputPath/Dodalu"
    Write-Host "MCP: $outputPath/RossWright.Dodalu.Mcp"
}
