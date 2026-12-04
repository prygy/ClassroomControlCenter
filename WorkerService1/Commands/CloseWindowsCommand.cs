using System.IO.Pipes;

namespace ClassroomAgent.Commands;

/// <summary>
/// Передаёт запрос на штатное закрытие окон интерактивному AgentTray.
/// Служба работает в Session 0 и не пытается управлять окнами напрямую.
/// </summary>
public sealed class CloseWindowsCommand(ILogger<CloseWindowsCommand> logger) : ICommandHandler
{
    private const string PipeName = "ClassroomAgentTray";

    public string Name => "Experimental.CloseWindows";
    public IReadOnlySet<string> AllowedParameters { get; } = new HashSet<string>();

    public async Task<CommandResult> ExecuteAsync(
        IReadOnlyDictionary<string, string> parameters, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));

        try
        {
            await using var pipe = new NamedPipeClientStream(
                ".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);

            await pipe.ConnectAsync(timeout.Token);
            using var writer = new StreamWriter(pipe, leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(pipe, leaveOpen: true);

            await writer.WriteLineAsync("CLOSE_WINDOWS");
            string? response = await reader.ReadLineAsync(timeout.Token);

            if (string.IsNullOrWhiteSpace(response))
                return new(false, "AgentTray не вернул результат");

            if (!response.StartsWith("OK|", StringComparison.Ordinal))
                return new(false, response.StartsWith("ERR|", StringComparison.Ordinal)
                    ? response[4..] : "Некорректный ответ AgentTray");

            string[] parts = response.Split('|');
            int discovered = parts.Length > 1 && int.TryParse(parts[1], out int d) ? d : 0;
            int sent = parts.Length > 2 && int.TryParse(parts[2], out int s) ? s : 0;
            logger.LogInformation("AgentTray: обнаружено окон {Discovered}, запросов WM_CLOSE отправлено {Sent}",
                discovered, sent);

            return new(true,
                $"Найдено окон: {discovered}; запрос WM_CLOSE отправлен: {sent}. Приложения могут отменить закрытие.");
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return new(false, "AgentTray не ответил: таймаут или трей не запущен");
        }
        catch (IOException ex)
        {
            logger.LogWarning(ex, "Не удалось связаться с AgentTray");
            return new(false, "AgentTray недоступен. Проверьте, запущен ли трей в пользовательском сеансе.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Ошибка команды закрытия окон");
            return new(false, "Ошибка взаимодействия с AgentTray");
        }
    }
}
