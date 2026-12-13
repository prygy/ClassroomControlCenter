using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace ClassroomAgent.Security;

/// <summary>
/// Runs PowerShell in the currently logged-on interactive Windows user's session.
/// It deliberately uses the user's existing token and does not bypass UAC.
/// </summary>
public static class InteractivePowerShellExecutionService
{
    private const int MaxScriptChars = 64 * 1024;
    private const int MaxOutputChars = 16 * 1024;
    private const uint TokenAllAccess = 0x000F01FF;
    private const uint CreateUnicodeEnvironment = 0x00000400;
    private const uint CreateNoWindow = 0x08000000;
    private const uint StartfUseShowWindow = 0x00000001;
    private const ushort SwHide = 0;

    public static async Task<(bool Success, string Message, object Data)> ExecuteAsync(
        string script, int timeoutSeconds, string remoteAddress, ILogger logger)
    {
        if (!WindowsIdentity.GetCurrent().IsSystem)
            return (false, "Запуск интерактивной команды разрешён только службе LocalSystem.", new { });
        if (string.IsNullOrWhiteSpace(script))
            return (false, "PowerShell-код пуст.", new { });
        if (script.Length > MaxScriptChars)
            return (false, "Скрипт превышает допустимый размер 64 КБ.", new { });
        if (timeoutSeconds is < 1 or > 300)
            return (false, "Лимит времени должен быть от 1 до 300 секунд.", new { });

        string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(script))).ToLowerInvariant();
        uint sessionId = WTSGetActiveConsoleSessionId();
        if (sessionId == uint.MaxValue)
            return (false, "Не найдена активная интерактивная сессия Windows.", new { });

        IntPtr userToken = IntPtr.Zero;
        IntPtr primaryToken = IntPtr.Zero;
        IntPtr environment = IntPtr.Zero;
        IntPtr processHandle = IntPtr.Zero;
        IntPtr threadHandle = IntPtr.Zero;
        string? workDirectory = null;

        try
        {
            if (!WTSQueryUserToken(sessionId, out userToken))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Не удалось получить токен вошедшего пользователя.");
            if (!DuplicateTokenEx(userToken, TokenAllAccess, IntPtr.Zero,
                    SecurityImpersonationLevel.SecurityImpersonation, TokenType.TokenPrimary, out primaryToken))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Не удалось подготовить токен пользователя.");
            if (!CreateEnvironmentBlock(out environment, primaryToken, false))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Не удалось получить окружение пользователя.");

            string? userProfile = ReadEnvironmentValue(environment, "USERPROFILE");
            string? localAppData = ReadEnvironmentValue(environment, "LOCALAPPDATA");
            if (string.IsNullOrWhiteSpace(userProfile) || string.IsNullOrWhiteSpace(localAppData))
                return (false, "Не удалось определить профиль вошедшего пользователя.", new { });

            string userName;
            using (var identity = new WindowsIdentity(primaryToken))
                userName = identity.Name ?? "unknown";

            workDirectory = Path.Combine(localAppData, "Temp", "ClassroomAgent", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workDirectory);
            string scriptPath = Path.Combine(workDirectory, "command.ps1");
            string outputPath = Path.Combine(workDirectory, "output.txt");

            string wrapper = "$ErrorActionPreference = 'Stop'\r\n" +
                "$ProgressPreference = 'SilentlyContinue'\r\n" +
                "try {\r\n" +
                "& {\r\n" + script + "\r\n" +
                "} *>&1 | Out-String -Width 4096 | Set-Content -LiteralPath '" + EscapeSingleQuoted(outputPath) + "' -Encoding UTF8\r\n" +
                "exit 0\r\n" +
                "} catch {\r\n" +
                "$_ | Out-String -Width 4096 | Set-Content -LiteralPath '" + EscapeSingleQuoted(outputPath) + "' -Encoding UTF8\r\n" +
                "exit 1\r\n" +
                "}\r\n";
            await File.WriteAllTextAsync(scriptPath, wrapper, new UTF8Encoding(true));

            string powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                "WindowsPowerShell", "v1.0", "powershell.exe");
            if (!File.Exists(powershell))
                return (false, "Windows PowerShell не найден.", new { });

            var startup = new StartupInfo
            {
                cb = Marshal.SizeOf<StartupInfo>(),
                lpDesktop = @"winsta0\default",
                dwFlags = StartfUseShowWindow,
                wShowWindow = SwHide
            };
            var commandLine = new StringBuilder(
                "\"" + powershell + "\" -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + scriptPath + "\"");

            logger.LogWarning("PowerShell.Execute от {RemoteAddress}; SHA256={ScriptHash}; session={SessionId}; user={User}",
                remoteAddress, hash, sessionId, userName);

            if (!CreateProcessAsUser(primaryToken, null, commandLine, IntPtr.Zero, IntPtr.Zero,
                    false, CreateUnicodeEnvironment | CreateNoWindow, environment, userProfile,
                    ref startup, out var processInfo))
                throw new Win32Exception(Marshal.GetLastWin32Error(),
                    "Не удалось запустить PowerShell в интерактивной сессии пользователя.");

            processHandle = processInfo.hProcess;
            threadHandle = processInfo.hThread;
            uint wait = WaitForSingleObject(processHandle, checked((uint)timeoutSeconds * 1000));
            bool timedOut = wait == 0x00000102;
            if (timedOut)
            {
                TerminateProcess(processHandle, 124);
                WaitForSingleObject(processHandle, 5000);
            }
            if (wait == 0xFFFFFFFF)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Ошибка ожидания PowerShell.");

            GetExitCodeProcess(processHandle, out uint exitCode);
            string output = File.Exists(outputPath) ? await File.ReadAllTextAsync(outputPath) : string.Empty;
            if (output.Length > MaxOutputChars)
                output = output[..MaxOutputChars] + Environment.NewLine + "[Вывод обрезан: превышен лимит 16 КБ.]";

            bool success = !timedOut && exitCode == 0;
            string message = timedOut
                ? $"Превышен лимит времени ({timeoutSeconds} сек.). Процесс остановлен."
                : success ? $"Выполнено в сеансе {userName} (код 0)." : $"Скрипт завершился с кодом {exitCode} в сеансе {userName}.";

            logger.LogInformation("PowerShell интерактивный запуск завершён: success={Success}, exitCode={ExitCode}, user={User}, SHA256={ScriptHash}",
                success, exitCode, userName, hash);

            return (success, message, new
            {
                exitCode,
                timedOut,
                stdout = output,
                stderr = string.Empty,
                scriptSha256 = hash,
                runAs = userName,
                sessionId
            });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Ошибка интерактивного запуска PowerShell; SHA256={ScriptHash}", hash);
            return (false, "Ошибка запуска в сеансе пользователя: " + ex.Message, new { scriptSha256 = hash });
        }
        finally
        {
            if (threadHandle != IntPtr.Zero) CloseHandle(threadHandle);
            if (processHandle != IntPtr.Zero) CloseHandle(processHandle);
            if (environment != IntPtr.Zero) DestroyEnvironmentBlock(environment);
            if (primaryToken != IntPtr.Zero) CloseHandle(primaryToken);
            if (userToken != IntPtr.Zero) CloseHandle(userToken);
            if (workDirectory is not null)
            {
                try { Directory.Delete(workDirectory, true); } catch { }
            }
        }
    }

    private static string? ReadEnvironmentValue(IntPtr environment, string name)
    {
        IntPtr current = environment;
        while (true)
        {
            string? entry = Marshal.PtrToStringUni(current);
            if (string.IsNullOrEmpty(entry)) return null;
            int separator = entry.IndexOf('=');
            if (separator > 0 && entry[..separator].Equals(name, StringComparison.OrdinalIgnoreCase))
                return entry[(separator + 1)..];
            current = IntPtr.Add(current, (entry.Length + 1) * 2);
        }
    }

    private static string EscapeSingleQuoted(string value) => value.Replace("'", "''", StringComparison.Ordinal);

    private enum SecurityImpersonationLevel { SecurityAnonymous, SecurityIdentification, SecurityImpersonation, SecurityDelegation }
    private enum TokenType { TokenPrimary, TokenImpersonation }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public uint dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public ushort wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr hProcess, hThread;
        public uint dwProcessId, dwThreadId;
    }

    [DllImport("kernel32.dll")]
    private static extern uint WTSGetActiveConsoleSessionId();

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSQueryUserToken(uint sessionId, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool DuplicateTokenEx(IntPtr existingToken, uint desiredAccess, IntPtr tokenAttributes,
        SecurityImpersonationLevel impersonationLevel, TokenType tokenType, out IntPtr newToken);

    [DllImport("userenv.dll", SetLastError = true)]
    private static extern bool CreateEnvironmentBlock(out IntPtr environment, IntPtr token, bool inherit);

    [DllImport("userenv.dll")]
    private static extern bool DestroyEnvironmentBlock(IntPtr environment);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessAsUser(IntPtr token, string? applicationName, StringBuilder commandLine,
        IntPtr processAttributes, IntPtr threadAttributes, bool inheritHandles, uint creationFlags,
        IntPtr environment, string currentDirectory, ref StartupInfo startupInfo, out ProcessInformation processInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(IntPtr process, out uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(IntPtr process, uint exitCode);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
}
