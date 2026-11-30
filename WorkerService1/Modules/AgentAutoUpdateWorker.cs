using System.Text.Json;
using ClassroomAgent.Commands;

namespace ClassroomAgent.Modules;

/// <summary>
/// Самостоятельно проверяет опубликованный манифест обновлений агента.
/// Не зависит от запущенного Classroom Control Center на компьютере преподавателя.
/// </summary>
public sealed class AgentAutoUpdateWorker(
    ILogger<AgentAutoUpdateWorker> logger,
    CommandDispatcher dispatcher) : BackgroundService
{
    private const string ManifestUrl =
        "https://raw.githubusercontent.com/prygy/ClassroomControlCenter/feature/automatic-updates/updates/agent/latest.json";

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Разносим запросы компьютеров кабинета по времени после перезагрузки.
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(Random.Shared.Next(20, 181)), stoppingToken);

            using var timer = new PeriodicTimer(TimeSpan.FromHours(6));
            do
            {
                await CheckForUpdateAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Нормальная остановка службы, в том числе во время установки обновления.
        }
    }

    private async Task CheckForUpdateAsync(CancellationToken token)
    {
        try
        {
            logger.LogInformation("Автообновление: начата проверка манифеста {ManifestUrl}", ManifestUrl);
            using var response = await Http.GetAsync(
                ManifestUrl, HttpCompletionOption.ResponseHeadersRead, token);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Автообновление: манифест недоступен, HTTP {StatusCode}",
                    (int)response.StatusCode);
                return;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(token);
            var manifest = await JsonSerializer.DeserializeAsync<AgentUpdateManifest>(
                stream, JsonOptions, token);

            if (manifest is null)
            {
                logger.LogWarning("Автообновление: манифест пуст или имеет неверный формат");
                return;
            }

            if (!manifest.Enabled)
            {
                logger.LogInformation("Автообновление: публикация обновлений отключена в манифесте");
                return;
            }

            var machineName = Environment.MachineName;
            if (manifest.TargetComputers.Length == 0 ||
                !manifest.TargetComputers.Contains(machineName, StringComparer.OrdinalIgnoreCase))
            {
                logger.LogInformation(
                    "Автообновление: компьютер {MachineName} отсутствует в списке разрешённых компьютеров",
                    machineName);
                return;
            }

            if (!Version.TryParse(manifest.Version, out var targetVersion))
            {
                logger.LogWarning("Автообновление: в latest.json указана некорректная версия");
                return;
            }

            var currentVersion = typeof(AgentAutoUpdateWorker).Assembly.GetName().Version
                ?? new Version(0, 0);

            if (targetVersion <= currentVersion)
            {
                logger.LogInformation("Автообновление: установлена актуальная версия {CurrentVersion}", currentVersion);
                return;
            }

            if (string.IsNullOrWhiteSpace(manifest.DownloadUrl) ||
                string.IsNullOrWhiteSpace(manifest.Sha256))
            {
                logger.LogWarning("Автообновление: манифест версии {Version} не содержит URL или SHA-256",
                    targetVersion);
                return;
            }

            logger.LogInformation(
                "Найдена новая версия ClassroomAgent: {CurrentVersion} -> {TargetVersion}",
                currentVersion, targetVersion);

            var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["version"] = targetVersion.ToString(),
                ["downloadUrl"] = manifest.DownloadUrl,
                ["sha256"] = manifest.Sha256
            };

            var result = await dispatcher.DispatchAsync("Agent.Update", parameters, token);
            if (result.Success)
            {
                logger.LogInformation("Автообновление: {Message}", result.Message);
            }
            else
            {
                logger.LogWarning("Автообновление не запущено: {Message}", result.Message);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Сбой проверки обновления не должен останавливать остальные функции агента.
            logger.LogError(ex, "Ошибка автоматической проверки обновлений ClassroomAgent");
        }
    }

    private sealed class AgentUpdateManifest
    {
        public bool Enabled { get; set; }
        public string[] TargetComputers { get; set; } = [];
        public string Version { get; set; } = "";
        public string DownloadUrl { get; set; } = "";
        public string Sha256 { get; set; } = "";
        public string ReleaseNotes { get; set; } = "";
    }
}
