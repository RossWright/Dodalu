# Stops RossWright.Dodalu.Mcp processes that lock a destination path (usually app bin).
param(
    [Parameter(Mandatory = $true)]
    [string]$Path
)

$ErrorActionPreference = 'SilentlyContinue'
$full = [System.IO.Path]::GetFullPath($Path)
if (-not (Test-Path -LiteralPath $full)) {
    exit 0
}

Get-CimInstance Win32_Process -Filter "Name = 'RossWright.Dodalu.Mcp.exe'" |
    Where-Object {
        $_.ExecutablePath -and
        [string]::Equals($_.ExecutablePath, $full, [StringComparison]::OrdinalIgnoreCase)
    } |
    ForEach-Object {
        Write-Host "Stopping RossWright.Dodalu.Mcp (PID $($_.ProcessId)) locking $full"
        Stop-Process -Id $_.ProcessId -Force
    }

Start-Sleep -Milliseconds 250
exit 0
