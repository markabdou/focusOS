@echo off
cd /d "%~dp0"
call code.cmd -n FocusOS.code-workspace frontend\App.tsx backend\Modes.cs backend\Api.cs
if errorlevel 1 pause
