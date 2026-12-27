@echo off
rem Builds the Windows program and makes the zip to attach to a GitHub release.
rem To change the version, edit the Version line in CardPayoffPlanner\CardPayoffPlanner.csproj.
setlocal
title Card Payoff Planner - Build Release
cd /d "%~dp0"
set "EXE=CardPayoffPlanner\bin\Release\net48\CardPayoffPlanner.exe"
set "ZIP=CardPayoffPlanner_exe.zip"
if exist "%EXE%" del /q "%EXE%"
if exist "%EXE%" goto inuse

echo Building...
where dotnet >nul 2>nul
if errorlevel 1 goto visualstudio
dotnet build CardPayoffPlanner.sln -c Release --nologo
if errorlevel 1 goto failed
goto pack

:visualstudio
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
set "MSBUILD="
if not exist "%VSWHERE%" goto notools
for /f "usebackq delims=" %%M in (`"%VSWHERE%" -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) do set "MSBUILD=%%M"
if not defined MSBUILD goto notools
"%MSBUILD%" CardPayoffPlanner.sln -restore -p:Configuration=Release -v:minimal -nologo
if errorlevel 1 goto failed

:pack
if not exist "%EXE%" goto failed
set "VERSION="
for /f "tokens=3 delims=<>" %%V in ('findstr /c:"<Version>" "CardPayoffPlanner\CardPayoffPlanner.csproj"') do set "VERSION=%%V"
if not defined VERSION goto failed
set "OUT=Release files\v%VERSION%"
if not exist "%OUT%" mkdir "%OUT%"
copy /y "%EXE%" "%OUT%" >nul
if errorlevel 1 goto failed
powershell -NoProfile -Command "Compress-Archive -LiteralPath '%EXE%' -DestinationPath '%OUT%\%ZIP%' -Force"
if errorlevel 1 goto failed
if not exist "%OUT%\%ZIP%" goto failed

echo.
echo Done. Version %VERSION% is in "%OUT%".
echo.
echo   1. Open CardPayoffPlanner.exe there and check that it works.
echo   2. On GitHub, make a release tagged v%VERSION%.
echo   3. Attach %ZIP%.
echo.
start "" explorer "%OUT%"
pause
exit /b 0

:inuse
echo Card Payoff Planner is open. Close it, then run this again.
pause
exit /b 1

:notools
echo The build tools weren't found. Install Visual Studio with the ".NET desktop development" workload.
pause
exit /b 1

:failed
echo.
echo The build didn't finish. The reason is in the messages above.
pause
exit /b 1
