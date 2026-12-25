@echo off
rem the residents' world -> life/run/life.exe. While a window has that open the new one waits in life/run.new: main.mjs puts it in its place when it is next opened.
cd /d "%~dp0"
dotnet publish CharWorld.Life.csproj -c Release -o ..\run.new -v q -nologo
if errorlevel 1 exit /b 1
if exist ..\run.old rd /s /q ..\run.old
if exist ..\run ren ..\run run.old || exit /b 0
ren ..\run.new run
if exist ..\run.old rd /s /q ..\run.old
