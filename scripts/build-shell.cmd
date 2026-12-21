@echo off
setlocal
call "%~dp0setup-msvc.cmd" "%~1"
if errorlevel 1 exit /b 1
cl /nologo /std:c++20 /utf-8 /EHsc /O2 /MT /W4 /WX /DUNICODE /D_UNICODE /D_WIN32_WINNT=0x0A00 /DWINVER=0x0A00 /guard:cf /LD src\FileCompressor.Shell\Shell.cpp /Fo"%FC_OUT%\Shell.obj" /link /MACHINE:%FC_TARGET% /guard:cf %FC_CET% /Brepro /DEF:src\FileCompressor.Shell\Shell.def /OUT:"%FC_OUT%\FileCompressor.Shell.dll" /IMPLIB:"%FC_OUT%\Shell.lib" shlwapi.lib shell32.lib ole32.lib advapi32.lib propsys.lib
exit /b %errorlevel%
