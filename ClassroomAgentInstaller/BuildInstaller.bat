@echo off
setlocal
title Build ClassroomAgent Installer

echo.
echo ==========================================
echo   Building ClassroomAgent installer
echo ==========================================
echo.

set "PROJECT=%~dp0..\WorkerService1\WorkerService1.csproj"
set "PUBLISH=%~dp0publish"
set "TRAY_PROJECT=%~dp0..\AgentTray\ClassroomAgentTray.csproj"
set "TRAY_PUBLISH=%~dp0TrayPublish"
if exist "%PUBLISH%" rmdir /s /q "%PUBLISH%"
if exist "%TRAY_PUBLISH%" rmdir /s /q "%TRAY_PUBLISH%"
mkdir "%PUBLISH%"
mkdir "%TRAY_PUBLISH%"
set "ISCC="

if not exist "%PROJECT%" (
    echo ERROR: Project file was not found:
    echo "%PROJECT%"
    echo.
    echo Check that ClassroomAgentInstaller and WorkerService1
    echo are next to each other, and that the project file is named
    echo WorkerService1.csproj.
    pause
    exit /b 1
)

where dotnet >nul 2>&1
if errorlevel 1 (
    echo ERROR: .NET SDK was not found. Install the .NET 10 SDK.
    pause
    exit /b 1
)

if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not defined ISCC if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"
if not defined ISCC if exist "%ProgramFiles(x86)%\Inno Setup 7\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup 7\ISCC.exe"
if not defined ISCC if exist "%ProgramFiles%\Inno Setup 7\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup 7\ISCC.exe"

if not defined ISCC (
    echo ERROR: Inno Setup compiler ISCC.exe was not found.
    echo Install Inno Setup 6 or 7, then run this file again.
    pause
    exit /b 1
)

echo Project: "%PROJECT%"
echo.
echo [1/3] Publishing ClassroomAgent...
dotnet publish "%PROJECT%" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o "%PUBLISH%"
if errorlevel 1 (
    echo.
    echo ERROR: dotnet publish failed.
    pause
    exit /b 1
)

if not exist "%PUBLISH%\ClassroomAgent.exe" (
    echo ERROR: ClassroomAgent.exe was not created:
    echo "%PUBLISH%\ClassroomAgent.exe"
    pause
    exit /b 1
)

echo.
echo [2/3] Publishing ClassroomAgentTray...
if not exist "%TRAY_PROJECT%" (
    echo ERROR: Tray project was not found:
    echo "%TRAY_PROJECT%"
    pause
    exit /b 1
)
dotnet publish "%TRAY_PROJECT%" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o "%TRAY_PUBLISH%"
if errorlevel 1 (
    echo.
    echo ERROR: ClassroomAgentTray publish failed.
    pause
    exit /b 1
)
if not exist "%TRAY_PUBLISH%\ClassroomAgentTray.exe" (
    echo ERROR: ClassroomAgentTray.exe was not created.
    pause
    exit /b 1
)

echo.
echo [3/3] Creating one combined setup EXE...
"%ISCC%" "%~dp0ClassroomAgent.iss"
if errorlevel 1 (
    echo.
    echo ERROR: Inno Setup compilation failed.
    pause
    exit /b 1
)

echo.
echo SUCCESS. Combined Agent + Tray installer should be here:
echo "%~dp0Output\ClassroomAgent-Setup.exe"
echo.
pause
exit /b 0
