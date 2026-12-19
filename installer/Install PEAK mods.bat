@echo off
title PEAK mods
if not exist "%~dp0files\install.ps1" (
    echo The other files are missing.
    echo.
    echo Right-click the zip, choose "Extract All...", then open the
    echo extracted folder and double-click this file again.
    echo.
    pause
    exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0files\install.ps1"
echo.
pause
