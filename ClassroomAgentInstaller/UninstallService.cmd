@echo off
setlocal

echo Остановка и удаление службы ClassroomAgent...
sc.exe stop ClassroomAgent >nul 2>&1
sc.exe delete ClassroomAgent >nul 2>&1

for /L %%I in (1,1,30) do (
    sc.exe query ClassroomAgent >nul 2>&1
    if errorlevel 1 goto ServiceRemoved
    timeout /t 1 /nobreak >nul
)

echo Служба помечена на удаление или еще завершает работу.
echo При необходимости перезагрузите компьютер.
goto Cleanup

:ServiceRemoved
echo Служба удалена.

:Cleanup
netsh.exe http delete urlacl url=http://+:5051/ >nul 2>&1
netsh.exe advfirewall firewall delete rule name="ClassroomAgent HTTP 5051" >nul 2>&1
netsh.exe advfirewall firewall delete rule name="ClassroomAgent TCP 5051" >nul 2>&1

echo.
echo Компоненты службы, URL reservation и правила брандмауэра удалены.
echo Журналы C:\ProgramData\ClassroomAgent и политики AppLocker/персонализации не удаляются.
exit /b 0
