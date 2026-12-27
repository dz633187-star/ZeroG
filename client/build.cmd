@echo off
setlocal
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe

echo [0/4] Compiling skydive_proxy.dll...
set "VCVARS="
if not defined VCVARS if exist "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat" set "VCVARS=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat"
if not defined VCVARS if exist "C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat" set "VCVARS=C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat"
if not defined VCVARS if exist "C:\Program Files\Microsoft Visual Studio\2022\Professional\VC\Auxiliary\Build\vcvars64.bat" set "VCVARS=C:\Program Files\Microsoft Visual Studio\2022\Professional\VC\Auxiliary\Build\vcvars64.bat"
if not defined VCVARS if exist "C:\Program Files\Microsoft Visual Studio\2022\Enterprise\VC\Auxiliary\Build\vcvars64.bat" set "VCVARS=C:\Program Files\Microsoft Visual Studio\2022\Enterprise\VC\Auxiliary\Build\vcvars64.bat"
if not defined VCVARS (
    echo [ERROR] Visual Studio BuildTools vcvars64.bat not found
    exit /b 1
)
call :init_vc "%VCVARS%"
if %errorlevel% neq 0 (
    echo [ERROR] Failed to initialize MSVC x64 environment
    exit /b %errorlevel%
)
cl.exe /nologo /O2 /MT /LD /W3 "%~dp0skydive_proxy.c" ws2_32.lib /Fe:"%~dp0skydive_proxy.dll" /Fo:"%TEMP%\skydive_proxy.obj"
if %errorlevel% neq 0 (
    echo [ERROR] Failed to compile skydive_proxy.dll
    exit /b %errorlevel%
)
if exist "%~dp0skydive_proxy.lib" del /q "%~dp0skydive_proxy.lib" >nul 2>&1
if exist "%~dp0skydive_proxy.exp" del /q "%~dp0skydive_proxy.exp" >nul 2>&1

echo [1/4] Compiling AntigravityProxy.exe...
"%CSC%" /nologo /target:winexe /win32icon:"%~dp0AntigravityProxy.ico" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Core.dll /r:System.Security.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /resource:"%~dp0..\bypass\ag-region-bypass.ps1",ag-region-bypass.ps1 /resource:"%~dp0..\bypass\ag-region-bypass.cmd",ag-region-bypass.cmd /resource:"%~dp0skydive_proxy.dll",skydive_proxy.dll /out:"%~dp0AntigravityProxy.exe" "%~dp0src\*.cs"
if %errorlevel% neq 0 (
    echo [ERROR] Failed to compile AntigravityProxy.exe
    exit /b %errorlevel%
)

echo [2/4] Compiling Uninstall.exe...
"%CSC%" /nologo /target:winexe /win32icon:"%~dp0AntigravityProxy.ico" /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:"%~dp0Uninstall.exe" "%~dp0Uninstall.cs"
if %errorlevel% neq 0 (
    echo [ERROR] Failed to compile Uninstall.exe
    exit /b %errorlevel%
)

if not "%ZEROG_SKIP_SIGN%"=="1" (
    echo [2b/4] Signing AntigravityProxy.exe and Uninstall.exe...
    powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0sign.ps1" -Files "%~dp0AntigravityProxy.exe","%~dp0Uninstall.exe"
    if errorlevel 1 (
        echo [ERROR] Failed to sign AntigravityProxy.exe / Uninstall.exe
        exit /b 1
    )
)

echo [3/4] Compiling AntigravityProxySetup.exe (self-contained)...
"%CSC%" /nologo /target:winexe /win32icon:"%~dp0AntigravityProxy.ico" /r:Microsoft.CSharp.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /resource:"%~dp0AntigravityProxy.exe",AntigravityProxy.exe /resource:"%~dp0Uninstall.exe",Uninstall.exe /resource:"%~dp0AntigravityProxy.ico",AntigravityProxy.ico /resource:"%~dp0..\bypass\ag-region-bypass.ps1",ag-region-bypass.ps1 /resource:"%~dp0..\bypass\ag-region-bypass.cmd",ag-region-bypass.cmd /out:"%~dp0AntigravityProxySetup.exe" "%~dp0Installer.cs"
if %errorlevel% neq 0 (
    echo [ERROR] Failed to compile AntigravityProxySetup.exe
    exit /b %errorlevel%
)

if not "%ZEROG_SKIP_SIGN%"=="1" (
    echo [3b/4] Signing AntigravityProxySetup.exe...
    powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0sign.ps1" -Files "%~dp0AntigravityProxySetup.exe"
    if errorlevel 1 (
        echo [ERROR] Failed to sign AntigravityProxySetup.exe
        exit /b 1
    )
)

echo [OK] All targets compiled and signed successfully!
exit /b 0

:init_vc
call %~s1 >nul
exit /b %errorlevel%
