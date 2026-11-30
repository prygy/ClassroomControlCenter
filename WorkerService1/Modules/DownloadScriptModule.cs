using System.Diagnostics;
using System.Text;
using System.Text.Json;
using ClassroomAgent.Commands;

namespace ClassroomAgent.Modules;

/// <summary>Создаёт и проверяет задание DownloadScript.</summary>
public sealed class DownloadScriptModule
{
    private const string TaskName = "DownloadScript";
    private static readonly string ScriptDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "ClassroomAgent", "Scripts");
    private static readonly string ScriptPath = Path.Combine(ScriptDirectory, "desktop_download.bat");

    // BAT встроен в агент. На ученический компьютер он записывается автоматически.
    private const string BatchScript = """
@echo off
chcp 65001 >nul
setlocal enabledelayedexpansion

:: Профиль текущего вошедшего пользователя
set "DesktopPath=%USERPROFILE%\Desktop"
set "DownloadsPath=%USERPROFILE%\Downloads"
set "DaysToKeep=30"

:: Независимый от региональных настроек формат даты
for /f %%I in ('powershell -NoProfile -Command "Get-Date -Format yyyy-MM-dd"') do set "DateStamp=%%I"
set "TargetFolder=C:\Backup\SystemCleanup_%DateStamp%_%USERNAME%"
set "LogFile=%TargetFolder%\Cleanup.log"

set "DesktopCount=0"
set "DownloadsFileCount=0"
set "DownloadsFolderCount=0"

if not exist "%TargetFolder%" mkdir "%TargetFolder%"
if errorlevel 1 exit /b 1

echo ================================================== > "%LogFile%"
echo [%DATE% %TIME%] Старт автоматической очистки >> "%LogFile%"
echo Папка бэкапа: "%TargetFolder%" >> "%LogFile%"
echo ================================================== >> "%LogFile%"
echo. >> "%LogFile%"

echo ---> Очистка Рабочего стола... >> "%LogFile%"

:: Файлы рабочего стола, кроме ярлыков .lnk
for %%F in ("%DesktopPath%\*") do (
    if exist "%%~fF" if /i not "%%~xF"==".lnk" if not exist "%%~fF\*" (
        echo [Desktop] Перенос файла: %%~nxF >> "%LogFile%"
        move /y "%%~fF" "%TargetFolder%" >nul
        if not errorlevel 1 set /a "DesktopCount+=1"
    )
)

:: Папки рабочего стола
for /d %%D in ("%DesktopPath%\*") do (
    if exist "%%~fD\NUL" (
        echo [Desktop] Перенос папки: %%~nxD >> "%LogFile%"
        move /y "%%~fD" "%TargetFolder%" >nul
        if not errorlevel 1 set /a "DesktopCount+=1"
    )
)

echo. >> "%LogFile%"
echo ---> Очистка Загрузок (старше %DaysToKeep% дней)... >> "%LogFile%"

:: Старые файлы из Загрузок
for /f "delims=" %%F in ('powershell -NoProfile -Command "Get-ChildItem -LiteralPath '%DownloadsPath%' -File -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-%DaysToKeep%) } | Select-Object -ExpandProperty FullName"') do (
    echo [Downloads] Перенос файла: %%~nxF >> "%LogFile%"
    move /y "%%F" "%TargetFolder%" >nul
    if not errorlevel 1 set /a "DownloadsFileCount+=1"
)

:: Старые папки из Загрузок, снизу вверх
for /f "delims=" %%D in ('dir "%DownloadsPath%\*" /ad /b /s 2^>nul ^| sort /r') do (
    powershell -NoProfile -Command "$p='%%D'; if (Test-Path -LiteralPath $p) { $i=Get-Item -LiteralPath $p -ErrorAction SilentlyContinue; if ($i -and $i.LastWriteTime -lt (Get-Date).AddDays(-%DaysToKeep%)) { exit 0 } }; exit 1" >nul 2>&1
    if not errorlevel 1 (
        echo [Downloads] Перенос папки: %%~nxD >> "%LogFile%"
        move /y "%%D" "%TargetFolder%" >nul
        if not errorlevel 1 set /a "DownloadsFolderCount+=1"
    )
)

set /a "TotalMoved=DesktopCount + DownloadsFileCount + DownloadsFolderCount"
echo. >> "%LogFile%"
echo ================================================== >> "%LogFile%"
echo ИТОГИ ПЕРЕНОСА: >> "%LogFile%"
echo - С Рабочего стола перенесено: !DesktopCount! объектов >> "%LogFile%"
echo - Из Загрузок перенесено файлов: !DownloadsFileCount! >> "%LogFile%"
echo - Из Загрузок перенесено папок: !DownloadsFolderCount! >> "%LogFile%"
echo - Всего объектов в бэкапе: !TotalMoved! >> "%LogFile%"
echo ================================================== >> "%LogFile%"

exit /b 0
""";

    public Task<CommandResult> CheckAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var result = RunPowerShell(BuildCheckCommand());
        if (!result.Success)
            return Task.FromResult(new CommandResult(false, result.Error));

        try
        {
            using var doc = JsonDocument.Parse(result.Output);
            var root = doc.RootElement;
            bool exists = root.GetProperty("exists").GetBoolean();
            bool enabled = root.GetProperty("enabled").GetBoolean();
            bool scriptExists = File.Exists(ScriptPath);
            bool actionCorrect = root.GetProperty("actionCorrect").GetBoolean();
            string state = root.TryGetProperty("state", out var s) ? s.GetString() ?? "Unknown" : "Unknown";
            bool configured = exists && enabled && scriptExists && actionCorrect;
            return Task.FromResult(new CommandResult(true,
                configured ? "Задание DownloadScript настроено" : "Задание DownloadScript отсутствует или настроено неправильно",
                new { Exists = exists, Enabled = enabled, ScriptExists = scriptExists, ActionCorrect = actionCorrect, State = state, ScriptPath }));
        }
        catch (Exception ex)
        {
            return Task.FromResult(new CommandResult(false, "Не удалось разобрать результат проверки: " + ex.Message));
        }
    }

    public Task<CommandResult> SetupAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            Directory.CreateDirectory(ScriptDirectory);
            string normalizedScript = BatchScript
    .Replace("\r\n", "\n")
    .Replace("\n", "\r\n");

            File.WriteAllText(
                ScriptPath,
                normalizedScript,
                new UTF8Encoding(true)
            );
            string ps = $@"
$ErrorActionPreference = 'Stop'
$taskName = '{TaskName}'
$scriptPath = '{ScriptPath}'
$backupPath = 'C:\Backup'
New-Item -ItemType Directory -Path $backupPath -Force | Out-Null
& icacls.exe $backupPath /grant '*S-1-5-32-545:(OI)(CI)(M)' /T /C | Out-Null
if ($LASTEXITCODE -ne 0) {{ throw 'Не удалось настроить права на C:\Backup' }}
$action = New-ScheduledTaskAction -Execute $env:ComSpec -Argument ('/d /c ""' + $scriptPath + '""')
$trigger = New-ScheduledTaskTrigger -AtLogOn
$principal = New-ScheduledTaskPrincipal -GroupId 'S-1-5-32-545' -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Description 'Автоматическая очистка рабочего стола и старых загрузок Classroom' -Force | Out-Null
Write-Output 'TASK_CREATED'
";
            var result = RunPowerShell(ps);
            if (!result.Success)
                return Task.FromResult(new CommandResult(false, "Ошибка настройки задания: " + result.Error));

            return Task.FromResult(new CommandResult(true, "Задание DownloadScript создано или обновлено", new { TaskName, ScriptPath, Trigger = "При входе любого пользователя", RunAs = "Вошедший пользователь", BackupPath = @"C:\Backup" }));
        }
        catch (Exception ex)
        {
            return Task.FromResult(new CommandResult(false, "Ошибка подготовки задания: " + ex.Message));
        }
    }

    private string BuildCheckCommand()
    {
        string task = TaskName.Replace("'", "''");
        string script = ScriptPath.Replace("'", "''");
        return $@"
$ErrorActionPreference = 'Stop'
$t = Get-ScheduledTask -TaskName '{task}' -ErrorAction SilentlyContinue
if ($null -eq $t) {{ [pscustomobject]@{{exists=$false; enabled=$false; actionCorrect=$false; state='Missing'}} | ConvertTo-Json -Compress; exit 0 }}
$a = ($t.Actions | ForEach-Object {{ $_.Execute + ' ' + $_.Arguments }}) -join ';'
[pscustomobject]@{{exists=$true; enabled=[bool]$t.Settings.Enabled; actionCorrect=($a -like '*{script}*'); state=[string]$t.State}} | ConvertTo-Json -Compress
";
    }

    private static (bool Success, string Output, string Error) RunPowerShell(string script)
    {
        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        var start = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "WindowsPowerShell", "v1.0", "powershell.exe"),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-ExecutionPolicy");
        start.ArgumentList.Add("Bypass");
        start.ArgumentList.Add("-EncodedCommand");
        start.ArgumentList.Add(encoded);

        using var process = Process.Start(start);
        if (process == null) return (false, "", "Не удалось запустить PowerShell");
        Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
        Task<string> errorTask = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(30000))
        {
            try { process.Kill(true); } catch { }
            return (false, "", "Превышено время ожидания PowerShell");
        }
        string output = outputTask.GetAwaiter().GetResult();
        string error = errorTask.GetAwaiter().GetResult();
        return process.ExitCode == 0
            ? (true, output.Trim(), "")
            : (false, output.Trim(), string.IsNullOrWhiteSpace(error) ? output.Trim() : error.Trim());
    }
}

public sealed class DownloadScriptCommand : ICommandHandler
{
    private readonly DownloadScriptModule _module;
    private readonly bool _setup;
    public DownloadScriptCommand(DownloadScriptModule module, bool setup) { _module = module; _setup = setup; }
    public string Name => _setup ? "Maintenance.SetupDownloadScript" : "Maintenance.CheckDownloadScript";
    public IReadOnlySet<string> AllowedParameters { get; } = new HashSet<string>();
    public Task<CommandResult> ExecuteAsync(IReadOnlyDictionary<string, string> parameters, CancellationToken token) =>
        _setup ? _module.SetupAsync(token) : _module.CheckAsync(token);
}
