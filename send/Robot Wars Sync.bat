@echo off
title Robot Wars Sync
if not exist "%~dp0Tools\SyncGui.ps1" goto missing
echo Robot Wars Sync is running. Keep this window open while you use it.
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -STA -ExecutionPolicy Bypass -File "%~dp0Tools\SyncGui.ps1" && exit /b 0 || goto failed

:missing
echo.
echo This file only works inside the Robot Wars project folder.
echo It could not find: "%~dp0Tools\SyncGui.ps1"
echo.
echo If you opened it from a ZIP or were sent only this file, clone the
echo project with GitHub Desktop and open it from that folder instead.
echo.
pause
exit /b 1

:failed
echo.
echo Robot Wars Sync could not start. Send a photo of this window to get help.
echo.
pause
exit /b 1
