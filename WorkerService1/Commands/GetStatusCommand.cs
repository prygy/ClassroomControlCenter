using System.Diagnostics;
using Microsoft.Win32;

namespace ClassroomAgent.Commands;

public sealed class GetStatusCommand : ICommandHandler
{
    public string Name => "Agent.GetStatus";

    public IReadOnlySet<string> AllowedParameters { get; } = new HashSet<string>();

    private static bool? ReadFlag(string name)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\ClassroomAgent");
            return key?.GetValue(name) is int value ? value == 1 : null;
        }
        catch { return null; }
    }

    public Task<CommandResult> ExecuteAsync(
        IReadOnlyDictionary<string, string> parameters, CancellationToken token)
    {
        var data = new
        {
            Version = typeof(GetStatusCommand).Assembly.GetName().Version?.ToString(),
            StartedAt = Process.GetCurrentProcess().StartTime,
            User = Environment.UserName,
            PersonalizationBlocked = ReadFlag("PersonalizationBlocked"),
            AppLockerBlocked = ReadFlag("AppLockerBlocked"),
            Modules = new[] { "Personalization", "AppLocker", "DownloadScriptScheduler" }
        };
        return Task.FromResult(new CommandResult(true, "Агент работает", data));
    }
}