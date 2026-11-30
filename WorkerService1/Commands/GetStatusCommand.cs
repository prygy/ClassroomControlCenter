using System.Diagnostics;

namespace ClassroomAgent.Commands;

public sealed class GetStatusCommand : ICommandHandler
{
    public string Name => "Agent.GetStatus";

    public IReadOnlySet<string> AllowedParameters { get; } = new HashSet<string>();

    public Task<CommandResult> ExecuteAsync(
        IReadOnlyDictionary<string, string> parameters, CancellationToken token)
    {
        var data = new
        {
            Version = typeof(GetStatusCommand).Assembly.GetName().Version?.ToString(),
            StartedAt = Process.GetCurrentProcess().StartTime,
            User = Environment.UserName,
            Modules = new[] { "Personalization", "AppLocker", "DownloadScriptScheduler" }
        };
        return Task.FromResult(new CommandResult(true, "Агент работает", data));
    }
}