using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace test1;

/// <summary>Клиент HMAC-защищённого канала. Старый AgentHttpClient не изменяется.</summary>
public static class SecureAgentHttpClient
{
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private static readonly object KeyLock = new();
    private static readonly string KeyPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "ClassroomControlCenter", "secure-command.key");
    private static byte[]? _key;

    private static readonly HashSet<string> AllowedCommands = new(StringComparer.Ordinal)
    {
        "Agent.GetStatus", "Personalization.Block", "Personalization.Unblock",
        "AppLocker.Block", "AppLocker.Unblock", "Experimental.CloseWindows",
        "PowerShell.Execute"
    };

    public sealed record PowerShellResult(
        int? ExitCode, bool TimedOut, string Stdout, string Stderr, string ScriptSha256, string RunAs);

    public static string GetOrCreateSharedSecret()
    {
        lock (KeyLock)
        {
            if (_key is null)
            {
                if (File.Exists(KeyPath))
                {
                    try
                    {
                        _key = ProtectedData.Unprotect(File.ReadAllBytes(KeyPath), null, DataProtectionScope.CurrentUser);
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException("Не удалось расшифровать сохранённый ключ CCC. Он не будет автоматически заменён.", ex);
                    }
                    if (_key.Length < 32)
                        throw new InvalidOperationException("Сохранённый ключ CCC имеет недопустимую длину.");
                }
                else
                {
                    _key = RandomNumberGenerator.GetBytes(32);
                    byte[] protectedKey = ProtectedData.Protect(_key, null, DataProtectionScope.CurrentUser);
                    Directory.CreateDirectory(Path.GetDirectoryName(KeyPath)!);
                    File.WriteAllBytes(KeyPath, protectedKey);
                }
            }
            return Convert.ToBase64String(_key);
        }
    }

    public static async Task<(bool Ok, string Message)> SendCommandAsync(
        string ipOrHost, string commandName, int port = AgentHttpClient.DefaultPort,
        CancellationToken ct = default)
    {
        var result = await SendSignedJsonAsync(ipOrHost, commandName,
            JsonSerializer.SerializeToUtf8Bytes(new { name = commandName }),
            port, TimeSpan.FromSeconds(15), ct);
        return (result.Ok, result.Message);
    }

    public static async Task<(bool Ok, string Message, PowerShellResult? Data)> ExecutePowerShellAsync(
        string ipOrHost, string script, int timeoutSeconds, string runAs = "InteractiveUser", int port = AgentHttpClient.DefaultPort,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(script))
            return (false, "PowerShell-код пуст.", null);
        if (script.Length > 64 * 1024)
            return (false, "Скрипт превышает допустимый размер 64 КБ.", null);

        byte[] body = JsonSerializer.SerializeToUtf8Bytes(new
        {
            name = "PowerShell.Execute",
            script,
            timeoutSeconds,
            runAs
        });
        return await SendSignedJsonAsync(ipOrHost, "PowerShell.Execute", body, port,
            TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 1, 300) + 20), ct);
    }

    private static async Task<(bool Ok, string Message, PowerShellResult? Data)> SendSignedJsonAsync(
        string ipOrHost, string commandName, byte[] body, int port, TimeSpan timeout, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(ipOrHost))
            return (false, "Не указан IP/имя компьютера", null);
        if (!AllowedCommands.Contains(commandName))
            return (false, "Команда не разрешена для защищённого канала.", null);

        try
        {
            byte[] key = Convert.FromBase64String(GetOrCreateSharedSecret());
            string timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
            string nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            byte[] prefix = Encoding.UTF8.GetBytes(timestamp + "\n" + nonce + "\n");
            byte[] message = new byte[prefix.Length + body.Length];
            Buffer.BlockCopy(prefix, 0, message, 0, prefix.Length);
            Buffer.BlockCopy(body, 0, message, prefix.Length, body.Length);
            string signature = Convert.ToHexString(HMACSHA256.HashData(key, message)).ToLowerInvariant();
            CryptographicOperations.ZeroMemory(message);

            using var request = new HttpRequestMessage(HttpMethod.Post, $"http://{ipOrHost.Trim()}:{port}/secure-command");
            request.Content = new ByteArrayContent(body);
            request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
            request.Headers.TryAddWithoutValidation("X-CCC-Timestamp", timestamp);
            request.Headers.TryAddWithoutValidation("X-CCC-Nonce", nonce);
            request.Headers.TryAddWithoutValidation("X-CCC-Signature", signature);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeout);
            using var response = await Http.SendAsync(request, timeoutCts.Token);
            string responseBody = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            using var document = JsonDocument.Parse(responseBody);
            var root = document.RootElement;
            bool success = response.IsSuccessStatusCode &&
                root.TryGetProperty("success", out var value) && value.GetBoolean();
            string messageText = root.TryGetProperty("message", out var msg)
                ? msg.GetString() ?? "" : $"HTTP {(int)response.StatusCode}";
            PowerShellResult? data = null;

            if (root.TryGetProperty("data", out var dataElement) && dataElement.ValueKind == JsonValueKind.Object)
            {
                int? exitCode = dataElement.TryGetProperty("exitCode", out var exit) && exit.ValueKind == JsonValueKind.Number
                    ? exit.GetInt32() : null;
                bool timedOut = dataElement.TryGetProperty("timedOut", out var timed) && timed.ValueKind == JsonValueKind.True;
                string stdout = dataElement.TryGetProperty("stdout", out var output) ? output.GetString() ?? "" : "";
                string stderr = dataElement.TryGetProperty("stderr", out var error) ? error.GetString() ?? "" : "";
                string hash = dataElement.TryGetProperty("scriptSha256", out var hashElement) ? hashElement.GetString() ?? "" : "";
                string runAs = dataElement.TryGetProperty("runAs", out var runAsElement) ? runAsElement.GetString() ?? "" : "";
                data = new PowerShellResult(exitCode, timedOut, stdout, stderr, hash, runAs);
            }
            return (success, messageText, data);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (false, "Истёк лимит ожидания ответа агента.", null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message, null);
        }
    }
}
