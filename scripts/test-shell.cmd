@echo off
setlocal
if "%~1"=="" exit /b 2
if /i "%~2"=="--custom" (
    set "FC_OPTION=--custom"
    call "%~dp0setup-msvc.cmd"
) else (
    set "FC_OPTION=%~3"
    call "%~dp0setup-msvc.cmd" "%~2"
)
if errorlevel 1 exit /b 1
cl /nologo /std:c++20 /utf-8 /EHsc /O2 /MT /W4 /WX /D_WIN32_WINNT=0x0A00 /DWINVER=0x0A00 tests\ShellTests.cpp /Fo"%FC_OUT%\ShellTests.obj" /Fe"%FC_OUT%\ShellTests.exe" /link /MACHINE:%FC_TARGET% shell32.lib ole32.lib
if errorlevel 1 exit /b 1
if /i "%FC_OPTION%"=="--build-only" exit /b 0
"%FC_OUT%\ShellTests.exe" "%~f1" "%CD%\README.md" "%CD%\THIRD_PARTY_NOTICES.md" "%FC_OPTION%"
exit /b %errorlevel%
