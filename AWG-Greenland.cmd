@echo off
title AWG - Greenland
set "PIA_SCRIPT=%~dp0scripts\AWG-Connect.ps1"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; try { $q=[char]34; $a=@('-NoProfile','-ExecutionPolicy','Bypass','-File',($q+$env:PIA_SCRIPT+$q),'-Name','Greenland'); Start-Process powershell.exe -Verb RunAs -ArgumentList $a -ErrorAction Stop } catch { Write-Host $_.Exception.Message; Read-Host 'Press Enter to close' }"
