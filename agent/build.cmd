@echo off
rem Builds the building agent into agent\run (from life\src).
dotnet publish "%~dp0CharWorld.Agent.csproj" -c Release -o "%~dp0run" --nologo -v q
