@echo off
setlocal DisableDelayedExpansion
set "SCRIPT=%~dp0Update-PiaConfig.ps1"
set "ZIPARG=%~1"
if not defined ZIPARG if exist "%~dp0PiaConfig-HotUpdate.zip" set "ZIPARG=%~dp0PiaConfig-HotUpdate.zip"
if not exist "%SCRIPT%" (
  echo Update-PiaConfig.ps1 was not found next to this file.
  echo.
  pause
  exit /b 5
)
call powershell -NoProfile -ExecutionPolicy Bypass -Command "if (([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { exit 0 } else { exit 1 }" >nul 2>&1
if errorlevel 1 goto :elevate
goto :run
:elevate
echo Administrator access is required. Requesting elevation...
call powershell -NoProfile -ExecutionPolicy Bypass -File "%SCRIPT%" -Elevate -CmdPath "%~f0" -ZipPath "%ZIPARG%"
set "ELEVATE_RC=%ERRORLEVEL%"
if "%ELEVATE_RC%"=="0" exit /b 0
echo.
echo Elevation was cancelled or failed ^(error %ELEVATE_RC%^).
echo The update was not applied. Run this file as Administrator to try again.
echo.
pause
exit /b %ELEVATE_RC%
:run
if defined ZIPARG (
  call powershell -NoProfile -ExecutionPolicy Bypass -File "%SCRIPT%" -ZipPath "%ZIPARG%"
) else (
  call powershell -NoProfile -ExecutionPolicy Bypass -File "%SCRIPT%"
)
set "RC=%ERRORLEVEL%"
echo.
pause
exit /b %RC%
