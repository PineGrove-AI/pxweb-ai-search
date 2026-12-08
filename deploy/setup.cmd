@echo off
rem Starts PxWeb with AI search, and sets it up on the first start (setup.ps1). Double-click it, or run
rem it from a command prompt.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0setup.ps1" %*
if "%~1"=="" pause
