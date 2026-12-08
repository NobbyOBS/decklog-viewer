@echo off
rem Starts the card server by hand. Not needed if the OBS script is loaded.
powershell.exe -NoProfile -File "%~dp0server.ps1"
pause
