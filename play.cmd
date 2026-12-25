@echo off
rem play.cmd [world]   without a name: the first screen. Its own copy of Windows Terminal is in term\, so your terminal stays as it is.
cd /d "%~dp0"
start "" term\WindowsTerminal.exe -F -d "%~dp0." node main.mjs %*
