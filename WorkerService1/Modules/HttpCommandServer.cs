
using System.Net;
using System.Text;
using System.Text.Json;
using ClassroomAgent.Commands;
using ClassroomAgent.Security;

namespace ClassroomAgent.Modules;

public sealed class HttpCommandServer : BackgroundService
{
    private readonly ILogger<HttpCommandServer> _logger;
    private readonly CommandDispatcher _dispatcher;
    private readonly int _port;
    private HttpListener? _listener;

    public HttpCommandServer(
        ILogger<HttpCommandServer> logger,
        CommandDispatcher dispatcher,
        IConfiguration config)
    {
        _logger = logger;
        _dispatcher = dispatcher;
        _port = config.GetValue("HttpCommandPort", 5051);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            _logger.LogInformation("HTTP: начинаем запуск сервера");

            _listener = new HttpListener();

            string prefix = $"http://+:{_port}/";
            _logger.LogInformation("HTTP: добавляем адрес {Prefix}", prefix);

            _listener.Prefixes.Add(prefix);

            _logger.LogInformation("HTTP: вызываем Start()");
            _listener.Start();

            _logger.LogInformation(
                "HTTP: сервер успешно запущен. Порт {Port}", _port);

            while (!stoppingToken.IsCancellationRequested)
            {
                var context = await _listener
                    .GetContextAsync()
                    .WaitAsync(stoppingToken);

                _ = Task.Run(() => HandleRequestAsync(context));
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("HTTP: получена команда остановки");
        }
        catch (HttpListenerException ex)
        {
            _logger.LogError(ex,
                "HTTP: ошибка HttpListener. Код Windows: {ErrorCode}. " +
                "Описание: {Message}",
                ex.NativeErrorCode, ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "HTTP: критическая ошибка запуска или работы сервера");
        }
        finally
        {
            try
            {
                _listener?.Stop();
                _listener?.Close();
            }
            catch { }

            _logger.LogInformation("HTTP: сервер остановлен");
        }
    }

    private async Task HandleRequestAsync(HttpListenerContext context)
    {
        var request = context.Request;
        var response = context.Response;

        try
        {
            response.Headers.Add("Access-Control-Allow-Origin", "*");
            response.Headers.Add("Access-Control-Allow-Methods", "GET, POST, OPTIONS");
            response.Headers.Add("Access-Control-Allow-Headers", "Content-Type, X-CCC-Timestamp, X-CCC-Nonce, X-CCC-Signature");

            if (request.HttpMethod == "OPTIONS")
            {
                response.StatusCode = 204;
                response.Close();
                return;
            }

            string path = request.Url?.AbsolutePath.TrimEnd('/') ?? "";
            CommandResult result;

            if (path.Equals("/secure-command", StringComparison.OrdinalIgnoreCase))
            {
                result = await ExecuteSecureCommandAsync(request);
            }
            else if (path.Equals("/command", StringComparison.OrdinalIgnoreCase) ||
                path.Equals("/run", StringComparison.OrdinalIgnoreCase))
            {
                result = await ExecuteCommandAsync(request);
            }
            else if (path.Equals("/status", StringComparison.OrdinalIgnoreCase) ||
                     path.Equals("/", StringComparison.OrdinalIgnoreCase))
            {
                result = await _dispatcher.DispatchAsync(
                    "Agent.GetStatus",
                    new Dictionary<string, string>(),
                    CancellationToken.None);
            }
            else
            {
                result = new CommandResult(false, "Неизвестный путь");
                response.StatusCode = 404;
            }

            var json = JsonSerializer.Serialize(result, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                WriteIndented = true
            });

            var buffer = Encoding.UTF8.GetBytes(json);

            response.ContentType = "application/json; charset=utf-8";
            response.ContentLength64 = buffer.Length;

            if (response.StatusCode != 404)
                response.StatusCode = result.Success ? 200 : 400;

            await response.OutputStream.WriteAsync(buffer);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "HTTP: ошибка обработки {Path}",
                request.Url?.AbsolutePath);
        }
        finally
        {
            try { response.Close(); } catch { }
        }
    }

    private async Task<CommandResult> ExecuteSecureCommandAsync(HttpListenerRequest request)
    {
        if (!request.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase))
            return new(false, "Требуется POST.");

        if (request.ContentLength64 > 256 * 1024)
            return new(false, "Слишком большой запрос.");

        using var buffer = new MemoryStream();
        byte[] chunk = new byte[4096];
        int read;
        while ((read = await request.InputStream.ReadAsync(chunk.AsMemory())) > 0)
        {
            if (buffer.Length + read > 256 * 1024)
                return new(false, "Слишком большой запрос.");
            buffer.Write(chunk, 0, read);
        }
        byte[] body = buffer.ToArray();

        if (!SecureCommandSecurity.Verify(
            request.Headers["X-CCC-Timestamp"],
            request.Headers["X-CCC-Nonce"],
            request.Headers["X-CCC-Signature"],
            body))
        {
            _logger.LogWarning("Отклонён запрос к защищённому каналу: неверная подпись, время или повтор nonce.");
            return new(false, "Запрос не прошёл проверку подлинности.");
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("name", out var nameElement) ||
                nameElement.ValueKind != JsonValueKind.String)
                return new(false, "Некорректный формат команды.");

            string name = nameElement.GetString() ?? "";

            if (name.Equals("PowerShell.Execute", StringComparison.Ordinal))
            {
                if (!root.TryGetProperty("script", out var scriptElement) ||
                    scriptElement.ValueKind != JsonValueKind.String)
                    return new(false, "Не указан PowerShell-код.");
                if (!root.TryGetProperty("timeoutSeconds", out var timeoutElement) ||
                    timeoutElement.ValueKind != JsonValueKind.Number ||
                    !timeoutElement.TryGetInt32(out int timeoutSeconds))
                    return new(false, "Не указан корректный лимит времени.");

                string runAs = root.TryGetProperty("runAs", out var runAsElement) &&
                    runAsElement.ValueKind == JsonValueKind.String
                    ? runAsElement.GetString() ?? "LocalSystem"
                    : "LocalSystem";

                var execution = runAs.Equals("InteractiveUser", StringComparison.OrdinalIgnoreCase)
                    ? await InteractivePowerShellExecutionService.ExecuteAsync(
                        scriptElement.GetString() ?? "",
                        timeoutSeconds,
                        request.RemoteEndPoint?.Address.ToString() ?? "unknown",
                        _logger)
                    : runAs.Equals("LocalSystem", StringComparison.OrdinalIgnoreCase)
                        ? await PowerShellExecutionService.ExecuteAsync(
                            scriptElement.GetString() ?? "",
                            timeoutSeconds,
                            request.RemoteEndPoint?.Address.ToString() ?? "unknown",
                            _logger)
                        : (Success: false, Message: "Неизвестный режим выполнения PowerShell.", Data: (object)new { });
                return new CommandResult(execution.Success, execution.Message, execution.Data);
            }

            string[] allowed =
            [
                "Agent.GetStatus",
                "Personalization.Block",
                "Personalization.Unblock",
                "AppLocker.Block",
                "AppLocker.Unblock",
                "Experimental.CloseWindows"
            ];

            if (!allowed.Contains(name, StringComparer.Ordinal))
                return new(false, "Команда не разрешена для защищённого канала.");

            var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (root.TryGetProperty("parameters", out var parametersElement))
            {
                if (parametersElement.ValueKind != JsonValueKind.Object ||
                    parametersElement.EnumerateObject().Any())
                    return new(false, "Защищённый канал не принимает параметры для этой команды.");
            }

            _logger.LogInformation("Принята аутентифицированная команда {Command}", name);
            return await _dispatcher.DispatchAsync(name, parameters, CancellationToken.None);
        }
        catch (JsonException)
        {
            return new(false, "Некорректный JSON.");
        }
    }

    private async Task<CommandResult> ExecuteCommandAsync(
        HttpListenerRequest request)
    {
        string? commandName =
            request.QueryString["name"] ??
            request.QueryString["command"];

        var parameters =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (request.HasEntityBody)
        {
            using var reader = new StreamReader(
                request.InputStream, request.ContentEncoding);

            var body = await reader.ReadToEndAsync();

            if (!string.IsNullOrWhiteSpace(body))
            {
                try
                {
                    using var doc = JsonDocument.Parse(body);
                    var root = doc.RootElement;

                    if (root.TryGetProperty("name", out var nameProp) ||
                        root.TryGetProperty("Name", out nameProp) ||
                        root.TryGetProperty("command", out nameProp))
                    {
                        commandName = nameProp.GetString();
                    }

                    if (root.TryGetProperty("parameters", out var paramsProp) ||
                        root.TryGetProperty("Parameters", out paramsProp))
                    {
                        foreach (var p in paramsProp.EnumerateObject())
                            parameters[p.Name] = p.Value.ToString();
                    }
                }
                catch (JsonException ex)
                {
                    _logger.LogWarning(ex, "HTTP: некорректный JSON");
                }
            }
        }

        if (string.IsNullOrWhiteSpace(commandName))
            return new CommandResult(false, "Не указано имя команды");

        _logger.LogInformation("HTTP: выполняется команда {Command}", commandName);

        return await _dispatcher.DispatchAsync(
            commandName, parameters, CancellationToken.None);
    }
}
