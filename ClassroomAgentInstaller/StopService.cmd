@echo off
setlocal

rem Close the tray process before replacing its executable.
taskkill.exe /F /IM ClassroomAgentTray.exe >nul 2>&1

sc.exe query ClassroomAgent >nul 2>&1
if errorlevel 1 exit /b 0

sc.exe stop ClassroomAgent >nul 2>&1

for /L %%I in (1,1,30) do (
    sc.exe query ClassroomAgent | findstr /C:"STOPPED" >nul
    if not errorlevel 1 exit /b 0
    timeout /t 1 /nobreak >nul
)

echo Не удалось остановить ClassroomAgent за 30 секунд.
exit /b 1
