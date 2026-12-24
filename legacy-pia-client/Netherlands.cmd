@echo off
title PIA - Netherlands
powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process powershell.exe -Verb RunAs -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-File','\"%~dp0Apply-PIA-Config.ps1\"','-Profile','Netherlands'"
