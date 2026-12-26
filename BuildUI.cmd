@echo off
setlocal
cd /d "%~dp0frontend"
where npm.cmd >nul 2>nul
if errorlevel 1 set "PATH=%ProgramFiles%\Microsoft Visual Studio\18\Community\MSBuild\Microsoft\VisualStudio\NodeJs;%PATH%"
where npm.cmd >nul 2>nul
if errorlevel 1 (
  echo Install Node.js 22.12 or newer with npm.
  exit /b 1
)
if not exist node_modules\.bin\vite.cmd (
  call npm.cmd install --ignore-scripts --no-audit --no-fund
  if errorlevel 1 exit /b 1
)
call npm.cmd run build
exit /b %errorlevel%
