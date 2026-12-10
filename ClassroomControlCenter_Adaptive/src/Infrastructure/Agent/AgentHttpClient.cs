using System.Text;
using System.Text.Json;

namespace test1;

public static class AgentHttpClient
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(25)
    };

    public const int DefaultPort = 5051;

    public sealed class AgentResponse
    {
        public bool Success { get; set; }
        public string Message { get; set; } = "";
        public object? Data { get; set; }
    }

    /// <summary>
    /// Проверяет доступность ClassroomAgent через его endpoint /status.
    /// </summary>
    public static async Task<(bool Ok, string Message)> CheckStatusAsync(
        string ipOrHost,
        int port = DefaultPort,
        int timeoutMs = 1800,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ipOrHost))
            return (false, "Не указан IP/имя компьютера");

        string url = $"http://{ipOrHost.Trim()}:{port}/status";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(timeoutMs);

        try
        {
            using var response = await Http.GetAsync(url, timeout.Token);
            string body = await response.Content.ReadAsStringAsync(timeout.Token);
            if (!response.IsSuccessStatusCode)
                return (false, $"HTTP {(int)response.StatusCode}");

            var result = JsonSerializer.Deserialize<AgentResponse>(body, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            return result?.Success == true
                ? (true, result.Message)
                : (false, result?.Message ?? "Агент вернул некорректный ответ");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (false, "Таймаут проверки агента");
        }
        catch (HttpRequestException ex)
        {
            return (false, ex.Message);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    /// <summary>Получает версию агента из /status.</summary>
    public static async Task<(bool Ok, string Version, string Message)> GetVersionAsync(
        string ipOrHost, int port = DefaultPort, int timeoutMs = 1800, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ipOrHost))
            return (false, "", "Не указан IP/имя компьютера");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(timeoutMs);
        try
        {
            using var response = await Http.GetAsync($"http://{ipOrHost.Trim()}:{port}/status", timeout.Token);
            if (!response.IsSuccessStatusCode)
                return (false, "", $"HTTP {(int)response.StatusCode}");
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
            var root = doc.RootElement;
            if (!root.TryGetProperty("success", out var success) || !success.GetBoolean())
                return (false, "", "Агент вернул ошибку");
            if (root.TryGetProperty("data", out var data) &&
                data.ValueKind == JsonValueKind.Object &&
                data.TryGetProperty("version", out var version))
                return (true, version.ToString(), "");
            return (false, "", "Версия не передана агентом");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { return (false, "", "Таймаут проверки агента"); }
        catch (Exception ex) { return (false, "", ex.Message); }
    }

    /// <summary>Читает актуальную версию из опубликованного манифеста.</summary>
    public static async Task<string?> GetLatestVersionAsync(CancellationToken ct = default)
    {
        try
        {
            const string manifestUrl = "https://raw.githubusercontent.com/prygy/ClassroomControlCenter/main/updates/agent/latest.json";
            string freshManifestUrl = $"{manifestUrl}?nocache={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{Guid.NewGuid():N}";
            using var request = new HttpRequestMessage(HttpMethod.Get, freshManifestUrl);
            request.Headers.TryAddWithoutValidation("Cache-Control", "no-cache, no-store, max-age=0");
            request.Headers.TryAddWithoutValidation("Pragma", "no-cache");
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return doc.RootElement.TryGetProperty("version", out var version) ? version.GetString() : null;
        }
        catch { return null; }
    }

    /// <summary>
    /// Отправляет команду агенту на указанный IP.
    /// </summary>
    public static async Task<(bool Ok, string Message)> SendCommandAsync(
        string ipOrHost,
        string commandName,
        int port = DefaultPort,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ipOrHost))
            return (false, "Не указан IP/имя компьютера");

        string url = $"http://{ipOrHost.Trim()}:{port}/command";

        try
        {
            var payload = new { name = commandName };
            using var content = new StringContent(
                JsonSerializer.Serialize(payload),
                Encoding.UTF8,
                "application/json");

            using var response = await Http.PostAsync(url, content, ct);
            string body = await response.Content.ReadAsStringAsync(ct);

            if (string.IsNullOrWhiteSpace(body))
                return (response.IsSuccessStatusCode, response.IsSuccessStatusCode ? "OK" : $"HTTP {(int)response.StatusCode}");

            try
            {
                var result = JsonSerializer.Deserialize<AgentResponse>(body, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                if (result != null)
                    return (result.Success, result.Message ?? "");
            }
            catch
            {
                // не JSON — вернём сырой текст
            }

            return (response.IsSuccessStatusCode, body.Length > 200 ? body[..200] : body);
        }
        catch (TaskCanceledException)
        {
            return (false, "Таймаут ожидания ответа агента");
        }
        catch (HttpRequestException ex)
        {
            return (false, $"Нет связи с агентом: {ex.Message}");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    /// <summary>Отправляет команду агенту и возвращает также структурированные данные.</summary>
    public static async Task<(bool Ok, string Message, JsonElement? Data)> SendCommandDetailedAsync(
        string ipOrHost, string commandName, int port = DefaultPort, CancellationToken ct = default,
        int timeoutMs = 3000)
    {
        if (string.IsNullOrWhiteSpace(ipOrHost))
            return (false, "Не указан IP/имя компьютера", null);
        string url = $"http://{ipOrHost.Trim()}:{port}/command";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(timeoutMs);
        try
        {
            var payload = new { name = commandName };
            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var response = await Http.PostAsync(url, content, timeout.Token);
            string body = await response.Content.ReadAsStringAsync(timeout.Token);
            if (string.IsNullOrWhiteSpace(body))
                return (false, $"Пустой ответ агента (HTTP {(int)response.StatusCode})", null);
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            bool success = root.TryGetProperty("success", out var successValue) && successValue.GetBoolean();
            string message = root.TryGetProperty("message", out var messageValue) ? messageValue.GetString() ?? "" : "";
            JsonElement? data = root.TryGetProperty("data", out var dataValue) ? dataValue.Clone() : null;
            if (!response.IsSuccessStatusCode && success) success = false;
            return (success, message, data);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (false, $"Таймаут ожидания ответа агента ({timeoutMs} мс)", null);
        }
        catch (HttpRequestException ex) { return (false, $"Нет связи с агентом: {ex.Message}", null); }
        catch (Exception ex) { return (false, ex.Message, null); }
    }


    /// <summary>Отправляет команду с параметрами (например, для обновления агента).</summary>
    public static async Task<(bool Ok, string Message)> SendCommandWithParametersAsync(
        string ipOrHost,
        string commandName,
        IReadOnlyDictionary<string, string> parameters,
        int port = DefaultPort,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ipOrHost))
            return (false, "Не указан IP/имя компьютера");

        string url = $"http://{ipOrHost.Trim()}:{port}/command";
        try
        {
            var payload = new { name = commandName, parameters };
            using var content = new StringContent(
                JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var response = await Http.PostAsync(url, content, ct);
            string body = await response.Content.ReadAsStringAsync(ct);
            if (string.IsNullOrWhiteSpace(body))
                return (false, $"Пустой ответ агента (HTTP {(int)response.StatusCode})");

            var result = JsonSerializer.Deserialize<AgentResponse>(body, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
            return (response.IsSuccessStatusCode && result?.Success == true,
                result?.Message ?? $"HTTP {(int)response.StatusCode}");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return (false, "Таймаут ожидания ответа агента");
        }
        catch (HttpRequestException ex)
        {
            return (false, $"Нет связи с агентом: {ex.Message}");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

}
