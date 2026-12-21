@echo off
rem Called by the two build scripts with SETLOCAL. Use a distinct output path per target.
set "FC_TARGET=x64"
set "FC_OUT=artifacts\native"
if not "%~1"=="" (
    if /i not "%~1"=="x64" if /i not "%~1"=="arm64" exit /b 2
    set "FC_TARGET=%~1"
    set "FC_OUT=artifacts\native\%~1"
)
set "FC_HOST=x64"
if /i "%PROCESSOR_ARCHITECTURE%"=="ARM64" set "FC_HOST=arm64"
if /i "%PROCESSOR_ARCHITEW6432%"=="ARM64" set "FC_HOST=arm64"
set "FC_VS="
set "FC_COMPONENT=Microsoft.VisualStudio.Component.VC.Tools.x86.x64"
if /i "%FC_TARGET%"=="arm64" set "FC_COMPONENT=Microsoft.VisualStudio.Component.VC.Tools.ARM64"
set "FC_CET=/CETCOMPAT"
if /i "%FC_TARGET%"=="arm64" set "FC_CET="
call :findvs
if defined FC_VS goto system
if /i not "%FC_TARGET%"=="arm64" goto missing
if /i not "%FC_HOST%"=="x64" goto missing
rem Optional workspace-only ARM64 tools matching the host MSVC headers.
set "FC_COMPONENT=Microsoft.VisualStudio.Component.VC.Tools.x86.x64"
call :findvs
if not defined FC_VS goto missing
call "%FC_VS%\Common7\Tools\VsDevCmd.bat" -arch=x64 -host_arch=x64 >nul
if errorlevel 1 exit /b 1
set "FC_CROSS=%~dp0..\tools\msvc-arm64\%VCToolsVersion%"
if not exist "%FC_CROSS%\bin\Hostx64\arm64\cl.exe" goto missing
if not exist "%FC_CROSS%\lib\arm64\libcmt.lib" goto missing
set "PATH=%FC_CROSS%\bin\Hostx64\arm64;%PATH%"
set "LIB=%FC_CROSS%\lib\arm64;%UniversalCRTSdkDir%Lib\%UCRTVersion%\ucrt\arm64;%WindowsSdkDir%Lib\%WindowsSDKVersion%um\arm64"
rem The desktop cross pack omits legacy POSIX aliases. This DLL and test use none.
if not exist "%FC_CROSS%\lib\arm64\oldnames.lib" set "LINK=/NODEFAULTLIB:oldnames.lib %LINK%"
goto ready

:system
call "%FC_VS%\Common7\Tools\VsDevCmd.bat" -arch=%FC_TARGET% -host_arch=%FC_HOST% >nul
if errorlevel 1 exit /b 1
:ready
if not exist "%FC_OUT%" mkdir "%FC_OUT%"
if not exist "%FC_OUT%" exit /b 1
exit /b 0

:findvs
for /f "usebackq tokens=*" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires %FC_COMPONENT% -property installationPath`) do set "FC_VS=%%i"
exit /b 0

:missing
echo Missing MSVC host %FC_HOST% target %FC_TARGET% tools. 1>&2
if /i "%FC_TARGET%"=="arm64" echo Install the ARM64 C++ tools or use scripts\prepare-msvc-arm64.ps1 -Download with MSVC 14.52.37025 on x64. 1>&2
exit /b 1
