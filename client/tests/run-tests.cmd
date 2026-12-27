@echo off
setlocal
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set OUT=%TEMP%\ZeroGTests.exe

echo [1/2] Compiling ZeroGTests.exe...
"%CSC%" /nologo /target:exe /main:ZeroGTests.TestRunner /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Core.dll /r:System.Security.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /out:"%OUT%" "%~dp0..\src\*.cs" "%~dp0ZeroGTests.cs"
if %errorlevel% neq 0 (
    echo [ERROR] Failed to compile ZeroGTests.exe
    exit /b %errorlevel%
)

echo [2/2] Running ZeroGTests...
"%OUT%"
set RC=%errorlevel%
del /q "%OUT%" >nul 2>&1
exit /b %RC%
