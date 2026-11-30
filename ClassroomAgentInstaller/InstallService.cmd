@echo off
setlocal
set "APPDIR=%~dp0"
set "EXE=%APPDIR%ClassroomAgent.exe"

if not exist "%EXE%" (
    echo Не найден ClassroomAgent.exe
    exit /b 10
)

echo Остановка и удаление предыдущей версии службы...
sc.exe stop ClassroomAgent >nul 2>&1
sc.exe delete ClassroomAgent >nul 2>&1

for /L %%I in (1,1,30) do (
    sc.exe query ClassroomAgent >nul 2>&1
    if errorlevel 1 goto ServiceRemoved
    timeout /t 1 /nobreak >nul
)

echo Не удалось удалить предыдущую службу ClassroomAgent.
exit /b 11

:ServiceRemoved
echo Настройка URL reservation для HTTP.sys...
netsh.exe http delete urlacl url=http://+:5051/ >nul 2>&1
netsh.exe http add urlacl url=http://+:5051/ user="NT AUTHORITY\SYSTEM" >nul
if errorlevel 1 (
    echo Не удалось зарегистрировать URL http://+:5051/
    exit /b 12
)

echo Настройка правила брандмауэра...
rem Удаляем оба прежних имени, чтобы не оставлять дубликаты после обновления.
netsh.exe advfirewall firewall delete rule name="ClassroomAgent TCP 5051" >nul 2>&1
netsh.exe advfirewall firewall delete rule name="ClassroomAgent HTTP 5051" >nul 2>&1
netsh.exe advfirewall firewall add rule name="ClassroomAgent HTTP 5051" dir=in action=allow protocol=TCP localport=5051 profile=any >nul
if errorlevel 1 (
    echo Не удалось добавить правило брандмауэра.
    exit /b 13
)

 echo Создание службы Windows...
sc.exe create ClassroomAgent binPath= "\"%EXE%\"" start= auto obj= LocalSystem DisplayName= "Classroom Agent"
if errorlevel 1 (
    echo Не удалось создать службу ClassroomAgent.
    exit /b 14
)

sc.exe description ClassroomAgent "Classroom Control background agent" >nul 2>&1
sc.exe failure ClassroomAgent reset= 86400 actions= restart/5000/restart/10000/restart/30000 >nul 2>&1

echo Запуск службы...
sc.exe start ClassroomAgent >nul 2>&1
for /L %%I in (1,1,20) do (
    sc.exe query ClassroomAgent | findstr /C:"RUNNING" >nul
    if not errorlevel 1 goto ServiceRunning
    timeout /t 1 /nobreak >nul
)

echo Служба создана, но не перешла в состояние RUNNING.
exit /b 15

:ServiceRunning
echo.
echo ClassroomAgent успешно установлен и запущен.
echo Служба: LocalSystem, автоматический запуск.
echo Брандмауэр: входящий TCP 5051 разрешен.
exit /b 0
