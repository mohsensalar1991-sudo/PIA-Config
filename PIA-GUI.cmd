@echo off
title PIA VPN Control Panel
powershell -NoProfile -ExecutionPolicy Bypass -Command "$s = Join-Path '%~dp0' 'GUI\PIA-GUI.py'; $exe = $null; foreach ($n in @('pythonw.exe','python.exe','pyw.exe')) { $g = Get-Command $n -ErrorAction SilentlyContinue; if ($g) { $exe = $g.Source; break } }; if (-not $exe) { Write-Host 'Python 3 not found. Install Python 3.12 (python.org) and try again.'; Start-Sleep -Seconds 5; exit 1 }; Start-Process -FilePath $exe -ArgumentList ('\"' + $s + '\"') -WindowStyle Hidden"
