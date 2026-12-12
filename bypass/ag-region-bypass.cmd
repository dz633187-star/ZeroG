@echo off
rem Launcher for ag-region-bypass.ps1 (Antigravity region patch, Windows).
rem Passes all arguments through. Examples:
rem   ag-region-bypass.cmd              interactive menu
rem   ag-region-bypass.cmd --check --json
rem   ag-region-bypass.cmd --patch --json
rem   ag-region-bypass.cmd --restore

setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0ag-region-bypass.ps1" %*
set "EX=%ERRORLEVEL%"

rem Keep the window open on error, but only for an interactive double-click
rem (no arguments). Controller programs pass flags, so they never pause here.
if "%EX%"=="0" goto :done
if not "%~1"=="" goto :done
echo.
echo [ag-region-bypass] Error (exit code %EX%). See the message above.
echo Press any key to close...
pause >nul

:done
exit /b %EX%
