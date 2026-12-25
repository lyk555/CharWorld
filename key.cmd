@echo off
rem Asks for an OpenAI key (not shown) and stores it in the model settings outside this folder.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0key.ps1" %*
pause
