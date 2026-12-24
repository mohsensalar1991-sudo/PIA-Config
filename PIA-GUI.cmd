@echo off
title PIA VPN Control Panel
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\Start-PIA-GUI.ps1"
