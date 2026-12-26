@echo off
setlocal
cd /d "%~dp0"
call BuildUI.cmd
if errorlevel 1 goto failed
dotnet run --project desktop
if not errorlevel 1 exit /b 0
:failed
echo Check the error above. You can also debug the backend separately with dotnet run --project backend.
pause
exit /b 1
