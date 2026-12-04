using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ClassroomAgent.Modules;

/// <summary>
/// Keeps the per-user tray process alive in the active console session.
/// This is important after silent SYSTEM-context agent updates.
/// </summary>
public sealed class AgentTraySupervisor(ILogger<AgentTraySupervisor> logger) : BackgroundService
{
    private const uint CreateUnicodeEnvironment = 0x00000400;
    private const uint WtsActive = 0;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { EnsureTrayRunning(); }
            catch (Exception ex) { logger.LogWarning(ex, "Не удалось проверить запуск AgentTray"); }

            try { await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    private void EnsureTrayRunning()
    {
        uint sessionId = WTSGetActiveConsoleSessionId();
        if (sessionId == 0xFFFFFFFF) return;

        foreach (var process in Process.GetProcessesByName("ClassroomAgentTray"))
        {
            try
            {
                if ((uint)process.SessionId == sessionId && !process.HasExited)
                    return;
            }
            catch { }
            finally { process.Dispose(); }
        }

        string trayPath = Path.Combine(AppContext.BaseDirectory, "Tray", "ClassroomAgentTray.exe");
        if (!File.Exists(trayPath))
        {
            logger.LogWarning("AgentTray не найден: {Path}", trayPath);
            return;
        }

        if (!WTSQueryUserToken(sessionId, out IntPtr userToken))
        {
            logger.LogWarning("WTSQueryUserToken завершился ошибкой {Error}", Marshal.GetLastWin32Error());
            return;
        }

        IntPtr environment = IntPtr.Zero;
        try
        {
            if (!CreateEnvironmentBlock(out environment, userToken, false))
                environment = IntPtr.Zero;

            var startup = new STARTUPINFO
            {
                cb = Marshal.SizeOf<STARTUPINFO>(),
                lpDesktop = @"winsta0\default"
            };

            string commandLine = $"\\"{trayPath}\\"";
            if (!CreateProcessAsUser(
                userToken, trayPath, commandLine, IntPtr.Zero, IntPtr.Zero, false,
                CreateUnicodeEnvironment, environment, Path.GetDirectoryName(trayPath),
                ref startup, out PROCESS_INFORMATION processInfo))
            {
                logger.LogWarning("Не удалось запустить AgentTray в сеансе {SessionId}. Win32: {Error}",
                    sessionId, Marshal.GetLastWin32Error());
                return;
            }

            CloseHandle(processInfo.hThread);
            CloseHandle(processInfo.hProcess);
            logger.LogInformation("AgentTray запущен в пользовательском сеансе {SessionId}", sessionId);
        }
        finally
        {
            if (environment != IntPtr.Zero) DestroyEnvironmentBlock(environment);
            CloseHandle(userToken);
        }
    }

    [DllImport("kernel32.dll")]
    private static extern uint WTSGetActiveConsoleSessionId();

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSQueryUserToken(uint sessionId, out IntPtr token);

    [DllImport("userenv.dll", SetLastError = true)]
    private static extern bool CreateEnvironmentBlock(out IntPtr environment, IntPtr token, bool inherit);

    [DllImport("userenv.dll")]
    private static extern bool DestroyEnvironmentBlock(IntPtr environment);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessAsUser(
        IntPtr token, string applicationName, string commandLine,
        IntPtr processAttributes, IntPtr threadAttributes, bool inheritHandles,
        uint creationFlags, IntPtr environment, string? currentDirectory,
        ref STARTUPINFO startupInfo, out PROCESS_INFORMATION processInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars;
        public int dwFillAttribute;
        public int dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public IntPtr hProcess, hThread;
        public uint dwProcessId, dwThreadId;
    }
}
