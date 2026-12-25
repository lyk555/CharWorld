@echo off
rem keys.cpp -> keys.node, with the compiler of Visual Studio 2022
setlocal
cd /d "%~dp0"
call "C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat" >nul 2>&1
if not exist out mkdir out
cl /nologo /O2 /EHsc /std:c++17 /utf-8 /LD /Foout\ keys.cpp /Fe:out\keys.dll /link user32.lib || exit /b 1
copy /y out\keys.dll keys.node >nul && echo keys.node
