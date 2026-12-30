@echo off
rem Installs Nightglass from C:\NightglassSetup, then restarts into Gaming Mode.
rem "auto" is used by the first sign-in of a fresh installation. Without it, you are asked before anything changes.
setlocal
set "setup=%~dp0Nightglass.Setup.exe"
set "icon=%PUBLIC%\Desktop\Install Nightglass.cmd"
if /i "%~1"=="auto" goto auto

fltmc >nul 2>&1
if errorlevel 1 (
  powershell -NoProfile -Command "Start-Process -Verb RunAs -FilePath '%~f0'"
  exit /b
)
"%setup%" install
if errorlevel 1 (
  echo.
  echo Nightglass was not installed. The log is C:\ProgramData\Nightglass\logs\setup.log
  pause
  exit /b 1
)
if exist "%icon%" del "%icon%"
echo Press a key to restart now, or close this window to restart later.
pause >nul
shutdown /r /t 3
exit /b 0

:auto
"%setup%" install --quiet --auto-sign-in >"%~dp0install.log" 2>&1
if errorlevel 1 (
  echo Nightglass setup ended with an error. >>"%~dp0install.log"
  >"%icon%" echo @"%~f0"
  exit /b 1
)
if exist "%icon%" del "%icon%"
shutdown /r /t 3
exit /b 0
