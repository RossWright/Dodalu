@echo off
setlocal EnableExtensions

set "CONFIG=Debug"
set "SHOW_HELP="
set "APP_ARGS="

:parse
if "%~1"=="" goto parsed
if /I "%~1"=="/?" set "SHOW_HELP=1" & shift & goto parse
if /I "%~1"=="help" set "SHOW_HELP=1" & shift & goto parse
if /I "%~1"=="-h" set "SHOW_HELP=1" & shift & goto parse
if /I "%~1"=="--help" set "SHOW_HELP=1" & shift & goto parse
if /I "%~1"=="Release" set "CONFIG=Release" & shift & goto parse
if /I "%~1"=="release" set "CONFIG=Release" & shift & goto parse
set "APP_ARGS=%APP_ARGS% %~1"
shift
goto parse

:parsed
echo.
echo === Dodalu run.bat ===
echo.
echo Usage:
echo   run.bat                 Build Debug and launch Dodalu
echo   run.bat Release         Build Release and launch
echo.
echo Dev launches always pass --leave-mcp so this bin\ copy does not silently
echo rewrite Cursor/Codex/etc. MCP paths away from your installed Dodalu.
echo Use the installed app ^(or launch Dodalu.exe without --leave-mcp^) when you
echo intentionally want to register/repair MCP against this build.
echo.

if defined SHOW_HELP (
  echo Help only — not launching.
  exit /b 0
)

dotnet build "%~dp0src\RossWright.Dodalu.App\RossWright.Dodalu.App.csproj" -c %CONFIG%
if errorlevel 1 exit /b %errorlevel%

set "APP=%~dp0src\RossWright.Dodalu.App\bin\%CONFIG%\net10.0\Dodalu.exe"
if not exist "%APP%" (
  echo Built app was not found at:
  echo   %APP%
  exit /b 1
)

if not exist "%~dp0src\RossWright.Dodalu.App\bin\%CONFIG%\net10.0\RossWright.Dodalu.Mcp.exe" (
  echo RossWright.Dodalu.Mcp.exe was not copied beside the app. Build may have failed to include MCP.
  exit /b 1
)

echo Launching %APP% --leave-mcp%APP_ARGS%
start "" "%APP%" --leave-mcp%APP_ARGS%
