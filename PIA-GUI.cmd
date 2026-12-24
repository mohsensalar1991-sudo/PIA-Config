@echo off
title PIA VPN Control Panel
powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath 'C:\Users\MoEtE\AppData\Local\Programs\Python\Python312\pythonw.exe' -ArgumentList '\"%~dp0GUI\PIA-GUI.py\"'"
