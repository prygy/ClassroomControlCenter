using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace ClassroomAgent.Security;

/// <summary>
/// Runs an explicitly requested script in the ClassroomAgent service identity.
/// The agent service is installed as LocalSystem; the executor refuses other identities.
/// </summary>
public static class PowerShellExecutionService
{
    private const int MaxScriptChars = 64 * 1024;
    private const int MaxOutputChars = 16 * 1024;
    private static readonly SemaphoreSlim ExecutionGate = new(1, 1);

    public static async Task<(bool Success, string Message, object Data)> ExecuteAsync(
        string script, int timeoutSeconds, string remoteAddress, ILogger logger)
    {
        if (!WindowsIdentity.GetCurrent().IsSystem)
            return (false, "Запуск разрешён только из службы ClassroomAgent под LocalSystem.", new { });
        if (string.IsNullOrWhiteSpace(script))
            return (false, "PowerShell-код пуст.", new { });
        if (script.Length > MaxScriptChars)
            return (false, "Скрипт превышает допустимый размер 64 КБ.", new { });
        if (timeoutSeconds is < 1 or > 300)
            return (false, "Лимит времени должен быть от 1 до 300 секунд.", new { });
        if (!await ExecutionGate.WaitAsync(0))
            return (false, "На этом компьютере уже выполняется PowerShell-команда. Повторите позже.", new { });

        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(script))).ToLowerInvariant();
        logger.LogWarning("PowerShell.Execute от {RemoteAddress}; SHA256={ScriptHash}; timeout={TimeoutSeconds}s; identity=LocalSystem",
            remoteAddress, hash, timeoutSeconds);

        try
        {
            string powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                "WindowsPowerShell", "v1.0", "powershell.exe");
            if (!File.Exists(powershell))
                return (false, "Windows PowerShell не найден.", new { });

            var startInfo = new ProcessStartInfo
            {
                FileName = powershell,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System)
            };
            startInfo.ArgumentList.Add("-NoLogo");
            startInfo.ArgumentList.Add("-NoProfile");
            startInfo.ArgumentList.Add("-NonInteractive");
            startInfo.ArgumentList.Add("-ExecutionPolicy");
            startInfo.ArgumentList.Add("Bypass");
            startInfo.ArgumentList.Add("-EncodedCommand");
            startInfo.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));

            using var process = new Process { StartInfo = startInfo };
            if (!process.Start())
                return (false, "Не удалось запустить powershell.exe.", new { });

            Task<string> stdoutTask = ReadLimitedAsync(process.StandardOutput, MaxOutputChars);
            Task<string> stderrTask = ReadLimitedAsync(process.StandardError, MaxOutputChars);
            bool timedOut = false;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                timedOut = true;
                try { process.Kill(entireProcessTree: true); } catch { }
                await process.WaitForExitAsync();
            }

            string stdout = await stdoutTask;
            string stderr = await stderrTask;
            int exitCode = process.ExitCode;
            bool success = !timedOut && exitCode == 0;
            string message = timedOut
                ? $"Превышен лимит времени ({timeoutSeconds} сек.). Процесс остановлен."
                : success ? $"Выполнено успешно (код {exitCode})." : $"Скрипт завершился с кодом {exitCode}.";

            logger.LogInformation("PowerShell.Execute завершён: success={Success}, exitCode={ExitCode}, timedOut={TimedOut}, SHA256={ScriptHash}",
                success, exitCode, timedOut, hash);

            return (success, message, new
            {
                exitCode,
                timedOut,
                stdout,
                stderr,
                scriptSha256 = hash,
                runAs = "LocalSystem"
            });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Ошибка выполнения PowerShell.Execute; SHA256={ScriptHash}", hash);
            return (false, "Ошибка запуска PowerShell: " + ex.Message, new { scriptSha256 = hash });
        }
        finally
        {
            ExecutionGate.Release();
        }
    }

    private static async Task<string> ReadLimitedAsync(StreamReader reader, int maxChars)
    {
        var result = new StringBuilder(Math.Min(maxChars, 4096));
        char[] buffer = new char[2048];
        bool truncated = false;
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory())) > 0)
        {
            int remaining = maxChars - result.Length;
            if (remaining > 0)
                result.Append(buffer, 0, Math.Min(read, remaining));
            if (read > remaining)
                truncated = true;
        }
        if (truncated)
            result.AppendLine().Append("[Вывод обрезан: превышен лимит 16 КБ.]");
        return result.ToString();
    }
}
