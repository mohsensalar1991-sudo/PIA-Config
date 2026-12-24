@echo off
title AWG - US Texas
powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process powershell.exe -Verb RunAs -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-File','\"%~dp0AWG-Connect.ps1\"','-Name','US-Texas'"
