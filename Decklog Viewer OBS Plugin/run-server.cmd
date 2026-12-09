@echo off
rem Started by the OBS script: run-server.cmd PORT OBS_PROCESS_ID
rem Runs server.ps1 and starts it again (up to 5 times) if it stops with an error.
rem Exit codes from server.ps1: 0 = OBS closed, 1 = port already used, 2 = unexpected error.
setlocal
set "tries=0"
type nul > "%~dp0startup.log"

:again
rem -ExecutionPolicy Bypass applies to this process only; it does not change the PC's setting.
powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0server.ps1" -Port %1 -ParentPid %2 >> "%~dp0startup.log" 2>&1
if errorlevel 2 goto failed
exit /b 0

:failed
set /a tries+=1
if %tries% GEQ 5 (
    echo Server stopped %tries% times; giving up. See server.log.>> "%~dp0startup.log"
    exit /b 2
)
echo Server stopped unexpectedly; starting it again.>> "%~dp0startup.log"
ping -n 4 127.0.0.1 > nul
goto again
