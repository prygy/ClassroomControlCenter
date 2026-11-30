namespace ClassroomAgent.Commands;

public sealed record CommandResult(bool Success, string Message, object? Data = null);

public interface ICommandHandler
{
    string Name { get; }
    IReadOnlySet<string> AllowedParameters { get; }
    Task<CommandResult> ExecuteAsync(
        IReadOnlyDictionary<string, string> parameters, CancellationToken token);
}

public sealed class CommandDispatcher(
    IEnumerable<ICommandHandler> handlers, ILogger<CommandDispatcher> logger)
{
    // Список разрешённых команд: только зарегистрированные обработчики
    private readonly Dictionary<string, ICommandHandler> _handlers =
        handlers.ToDictionary(h => h.Name, StringComparer.Ordinal);

    public async Task<CommandResult> DispatchAsync(string name,
        IReadOnlyDictionary<string, string> parameters, CancellationToken token = default)
    {
        if (!_handlers.TryGetValue(name, out var handler))
        {
            logger.LogWarning("Отклонена неизвестная команда");
            return new(false, "Неизвестная команда");
        }

        if (parameters.Keys.Any(key => !handler.AllowedParameters.Contains(key)))
        {
            logger.LogWarning("Недопустимые параметры команды {Command}", handler.Name);
            return new(false, "Недопустимые параметры");
        }

        try
        {
            var result = await handler.ExecuteAsync(parameters, token);
            logger.LogInformation("Команда {Command}, успех: {Success}",
                handler.Name, result.Success);
            return result;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Ошибка команды {Command}", handler.Name);
            return new(false, "Ошибка выполнения, подробности в журнале");
        }
    }
}