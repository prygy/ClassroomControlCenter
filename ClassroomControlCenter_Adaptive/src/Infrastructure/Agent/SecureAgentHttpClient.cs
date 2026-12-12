using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace test1;

/// <summary>
/// Клиент отдельного HMAC-защищённого канала. Старые методы AgentHttpClient не затрагиваются.
/// </summary>
public static class SecureAgentHttpClient
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly object KeyLock = new();
    private static readonly string KeyPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "ClassroomControlCenter", "secure-command.key");
    private static byte[]? _key;

    private static readonly HashSet<string> AllowedCommands = new(StringComparer.Ordinal)
    {
        "Agent.GetStatus",
        "Personalization.Block",
        "Personalization.Unblock",
        "AppLocker.Block",
        "AppLocker.Unblock",
        "Experimental.CloseWindows"
    };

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
        if (string.IsNullOrWhiteSpace(ipOrHost))
            return (false, "Не указан IP/имя компьютера");
        if (!AllowedCommands.Contains(commandName))
            return (false, "Команда не разрешена для защищённого канала.");

        try
        {
            string secret = GetOrCreateSharedSecret();
            byte[] key = Convert.FromBase64String(secret);
            byte[] body = JsonSerializer.SerializeToUtf8Bytes(new { name = commandName });
            string timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
            string nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            byte[] prefix = Encoding.UTF8.GetBytes(timestamp + "\n" + nonce + "\n");
            byte[] message = new byte[prefix.Length + body.Length];
            Buffer.BlockCopy(prefix, 0, message, 0, prefix.Length);
            Buffer.BlockCopy(body, 0, message, prefix.Length, body.Length);
            string signature = Convert.ToHexString(HMACSHA256.HashData(key, message)).ToLowerInvariant();

            using var request = new HttpRequestMessage(HttpMethod.Post, $"http://{ipOrHost.Trim()}:{port}/secure-command");
            request.Content = new ByteArrayContent(body);
            request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
            request.Headers.TryAddWithoutValidation("X-CCC-Timestamp", timestamp);
            request.Headers.TryAddWithoutValidation("X-CCC-Nonce", nonce);
            request.Headers.TryAddWithoutValidation("X-CCC-Signature", signature);

            using var response = await Http.SendAsync(request, ct);
            string responseBody = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
                return (false, $"Защищённый запрос отклонён: HTTP {(int)response.StatusCode}. {responseBody}");
            using var document = JsonDocument.Parse(responseBody);
            bool success = document.RootElement.TryGetProperty("success", out var value) && value.GetBoolean();
            string messageText = document.RootElement.TryGetProperty("message", out var msg) ? msg.GetString() ?? "" : "";
            return (success, messageText);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (false, "Таймаут защищённого запроса");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }
}
