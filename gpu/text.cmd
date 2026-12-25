@echo off
rem text.cpp -> text.node, with the compiler of Visual Studio 2022
setlocal
cd /d "%~dp0"
call "C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat" >nul 2>&1
if not exist out mkdir out
cl /nologo /O2 /EHsc /std:c++17 /utf-8 /LD /Foout\ text.cpp /Fe:out\text.dll /link d2d1.lib dwrite.lib gdi32.lib user32.lib || exit /b 1
copy /y out\text.dll text.node >nul && echo text.node
