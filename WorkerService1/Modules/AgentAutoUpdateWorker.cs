using System.Text.Json;
using ClassroomAgent.Commands;

namespace ClassroomAgent.Modules;

/// <summary>
/// Периодически проверяет манифест и предоставляет команду немедленной проверки.
/// </summary>
public sealed class AgentAutoUpdateWorker(
    ILogger<AgentAutoUpdateWorker> logger,
    IServiceProvider services) : BackgroundService
{
    private const string ManifestUrl =
        "https://raw.githubusercontent.com/prygy/ClassroomControlCenter/main/updates/agent/latest.json";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private static readonly JsonSerializerOptions JsonOptions = new()
        { PropertyNameCaseInsensitive = true };

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(Random.Shared.Next(20, 181)), stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromHours(6));
            do { await CheckForUpdateNowAsync(stoppingToken); }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    public async Task<CommandResult> CheckForUpdateNowAsync(CancellationToken token)
    {
        try
        {
            logger.LogInformation("Автообновление: проверка манифеста {ManifestUrl}", ManifestUrl);
            // GitHub raw/CDN can briefly serve a stale manifest. Use a unique URL and explicit no-cache headers.
            string freshManifestUrl = $"{ManifestUrl}?nocache={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{Guid.NewGuid():N}";
            using var request = new HttpRequestMessage(HttpMethod.Get, freshManifestUrl);
            request.Headers.TryAddWithoutValidation("Cache-Control", "no-cache, no-store, max-age=0");
            request.Headers.TryAddWithoutValidation("Pragma", "no-cache");
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            if (!response.IsSuccessStatusCode)
                return new(false, $"Манифест обновлений недоступен: HTTP {(int)response.StatusCode}");

            await using var stream = await response.Content.ReadAsStreamAsync(token);
            var manifest = await JsonSerializer.DeserializeAsync<AgentUpdateManifest>(stream, JsonOptions, token);
            if (manifest is null) return new(false, "Манифест пуст или имеет неверный формат");
            if (!manifest.Enabled) return new(true, "Публикация обновлений отключена");

            if (!Version.TryParse(manifest.Version, out var targetVersion))
                return new(false, "В манифесте указана некорректная версия");

            var currentVersion = typeof(AgentAutoUpdateWorker).Assembly.GetName().Version ?? new Version(0, 0);
            if (targetVersion <= currentVersion)
                return new(true, $"Установлена актуальная версия {currentVersion}");

            if (string.IsNullOrWhiteSpace(manifest.DownloadUrl) ||
                string.IsNullOrWhiteSpace(manifest.Sha256))
                return new(false, $"Манифест версии {targetVersion} не содержит URL или SHA-256");

            var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["version"] = targetVersion.ToString(),
                ["downloadUrl"] = manifest.DownloadUrl,
                ["sha256"] = manifest.Sha256
            };
            var dispatcher = services.GetRequiredService<CommandDispatcher>();
            var result = await dispatcher.DispatchAsync("Agent.Update", parameters, token);
            if (result.Success)
                return new(true, $"Найдена версия {targetVersion}. {result.Message}");

            return new(false, $"Найдена версия {targetVersion}, но запуск обновления не удался: {result.Message}");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "Ошибка проверки обновлений ClassroomAgent");
            return new(false, "Не удалось проверить обновления. Подробности в журнале агента.");
        }
    }

    private sealed class AgentUpdateManifest
    {
        public bool Enabled { get; set; }
        public string Version { get; set; } = "";
        public string DownloadUrl { get; set; } = "";
        public string Sha256 { get; set; } = "";
        public string ReleaseNotes { get; set; } = "";
    }
}
