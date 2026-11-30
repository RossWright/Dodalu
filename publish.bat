@echo off
setlocal EnableExtensions
cd /d "%~dp0"

if "%~1"=="" (
  echo Usage: publish.bat ^<version^> [channel]
  echo   version  e.g. 2026.0.1
  echo   channel  win-stable ^(default^), win-beta, linux-stable, or linux-beta
  echo.
  echo Packs Velopack and uploads that channel to GitHub Releases on RossWright/Dodalu.
  echo Set GH_TOKEN first. Prefer CI: push tag v*-beta* — see docs\CICD.md.
  exit /b 1
)

set "VERSION=%~1"
set "CHANNEL=%~2"
if "%CHANNEL%"=="" set "CHANNEL=win-stable"

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\publish-releases.ps1" -Version "%VERSION%" -Channel "%CHANNEL%"
exit /b %ERRORLEVEL%
