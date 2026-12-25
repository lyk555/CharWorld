@echo off
rem eye.hlsl + eye.cpp -> eye.node, with the compilers of Visual Studio 2022 and the Windows SDK
setlocal
cd /d "%~dp0"
call "C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat" >nul 2>&1
if not exist out mkdir out
call :hlsl vs vs_5_0 || exit /b 1
call :hlsl ps ps_5_0 || exit /b 1
call :hlsl vsThick vs_5_0 || exit /b 1
call :hlsl psThick ps_5_0 || exit /b 1
for %%e in (cells shade stand cast folk drawn drop) do call :hlsl %%e cs_5_0 || exit /b 1
cl /nologo /O2 /EHsc /std:c++17 /LD /Foout\ eye.cpp /Fe:out\eye.dll /link d3d11.lib dxgi.lib || exit /b 1
copy /y out\eye.dll eye.node >nul && echo eye.node
exit /b 0
:hlsl
fxc /nologo /T %2 /E %1 /O3 /Fh out\%1.h /Vn g_%1 eye.hlsl > out\%1.log 2>&1 || (type out\%1.log & exit /b 1)
exit /b 0
