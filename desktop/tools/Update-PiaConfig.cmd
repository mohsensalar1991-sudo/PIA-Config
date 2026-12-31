@echo off
setlocal DisableDelayedExpansion
set "SCRIPT=%~dp0Update-PiaConfig.ps1"
set "ZIPARG=%~1"
net session >nul 2>&1
if errorlevel 1 (
  echo Administrator access is required. Requesting elevation...
  if defined ZIPARG (
    powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath '%~f0' -ArgumentList '\"%~1\"' -Verb RunAs"
  ) else (
    powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  )
  exit /b 0
)
if defined ZIPARG (
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%SCRIPT%" -ZipPath "%ZIPARG%"
) else (
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%SCRIPT%"
)
set "RC=%ERRORLEVEL%"
echo.
pause
exit /b %RC%
