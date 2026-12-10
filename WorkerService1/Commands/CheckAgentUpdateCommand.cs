namespace ClassroomAgent.Commands;

public sealed class CheckAgentUpdateCommand(
    ClassroomAgent.Modules.AgentAutoUpdateWorker updateWorker) : ICommandHandler
{
    public string Name => "Agent.CheckForUpdate";
    public IReadOnlySet<string> AllowedParameters { get; } = new HashSet<string>();

    public Task<CommandResult> ExecuteAsync(
        IReadOnlyDictionary<string, string> parameters, CancellationToken token) =>
        updateWorker.CheckForUpdateNowAsync(token);
}
