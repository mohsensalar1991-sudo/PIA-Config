@echo off
title PIA - Reset to defaults
set "PIA_SCRIPT=%~dp0Reset-PIA-Defaults.ps1"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; try { $q=[char]34; $a=@('-NoProfile','-ExecutionPolicy','Bypass','-File',($q+$env:PIA_SCRIPT+$q)); Start-Process powershell.exe -Verb RunAs -ArgumentList $a -ErrorAction Stop } catch { Write-Host $_.Exception.Message; Read-Host 'Press Enter to close' }"
