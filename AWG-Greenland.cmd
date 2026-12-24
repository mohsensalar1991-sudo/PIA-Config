@echo off
title AWG - Greenland
powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process powershell.exe -Verb RunAs -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-File','\"%~dp0AWG-Connect.ps1\"','-Name','Greenland'"
