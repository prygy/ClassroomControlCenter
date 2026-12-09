using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ClassroomAgent.Commands;

/// <summary>
/// Downloads a signed-by-hash ClassroomAgent installer from this repository's GitHub Releases
/// and starts it outside the service process. The installer itself stops/replaces/restarts service.
/// </summary>
public sealed class AgentUpdateCommand(ILogger<AgentUpdateCommand> logger) : ICommandHandler
{
    private const string UpdatesDirectory = @"C:\ProgramData\ClassroomAgent\Updates";
    private const string InstallerFileName = "ClassroomAgent-Setup.exe";
    private const string AllowedReleasePrefix =
        "https://github.com/prygy/ClassroomControlCenter/releases/download/";

    private static readonly HttpClient Http = new(new HttpClientHandler
    {
        AllowAutoRedirect = true
    })
    {
        Timeout = TimeSpan.FromMinutes(10)
    };

    public string Name => "Agent.Update";
    public IReadOnlySet<string> AllowedParameters { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "downloadUrl", "sha256", "version", "force"
        };

    public async Task<CommandResult> ExecuteAsync(
        IReadOnlyDictionary<string, string> parameters, CancellationToken token)
    {
        if (!parameters.TryGetValue("downloadUrl", out string? downloadUrl) ||
            !Uri.TryCreate(downloadUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
            !uri.AbsolutePath.StartsWith("/prygy/ClassroomControlCenter/releases/download/",
                StringComparison.OrdinalIgnoreCase))
            return new(false, "Разрешены только HTTPS-ссылки на релизы ClassroomControlCenter в GitHub.");

        if (!parameters.TryGetValue("sha256", out string? expectedHash) ||
            !Regex.IsMatch(expectedHash ?? "", "^[a-fA-F0-9]{64}$"))
            return new(false, "Не указан корректный SHA-256 установщика.");

        if (!parameters.TryGetValue("version", out string? versionText) ||
            !Version.TryParse(versionText, out var targetVersion))
            return new(false, "Не указана корректная версия обновления.");

        bool force = parameters.TryGetValue("force", out string? forceText) &&
            bool.TryParse(forceText, out bool forceValue) && forceValue;

        Version currentVersion = typeof(AgentUpdateCommand).Assembly.GetName().Version ?? new Version(0, 0);
        if (targetVersion < currentVersion)
            return new(false, $"Нельзя установить более старую версию {targetVersion}; уже установлена {currentVersion}.");
        if (targetVersion == currentVersion && !force)
            return new(false, $"Установлена версия {currentVersion}. Для принудительной переустановки передайте force=true.");

        Directory.CreateDirectory(UpdatesDirectory);
        string installerPath = Path.Combine(UpdatesDirectory, InstallerFileName);
        string tempPath = installerPath + ".download";

        try
        {
            using (var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token))
            {
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength is long length && length > 500L * 1024 * 1024)
                    return new(false, "Размер установщика превышает допустимые 500 МБ.");

                await using var source = await response.Content.ReadAsStreamAsync(token);
                await using var destination = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None);
                await source.CopyToAsync(destination, token);
            }

            string actualHash;
            await using (var file = File.OpenRead(tempPath))
                actualHash = Convert.ToHexString(await SHA256.HashDataAsync(file, token));

            if (!CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(actualHash),
                Convert.FromHexString(expectedHash)))
            {
                File.Delete(tempPath);
                return new(false, "SHA-256 установщика не совпадает. Обновление отменено.");
            }

            if (File.Exists(installerPath))
                File.Delete(installerPath);
            File.Move(tempPath, installerPath);

            string scriptPath = Path.Combine(UpdatesDirectory, "install-agent-update.cmd");
            string logPath = Path.Combine(UpdatesDirectory, "install-agent-update.log");
            string script = $@"@echo off
setlocal
set ""LOG={logPath}""
echo [%date% %time%] Starting ClassroomAgent update to {targetVersion}>>""%LOG%""
timeout /t 3 /nobreak >nul
sc.exe stop ClassroomAgent >>""%LOG%"" 2>&1
for /L %%i in (1,1,30) do (
  sc.exe query ClassroomAgent | findstr /I ""STOPPED"" >nul
  if not errorlevel 1 goto install
  timeout /t 1 /nobreak >nul
)
echo [%date% %time%] Service did not stop in time.>>""%LOG%""
exit /b 10
:install
""{installerPath}"" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS >>""%LOG%"" 2>&1
set ""RC=%errorlevel%""
echo [%date% %time%] Installer exit code: %RC%>>""%LOG%""
exit /b %RC%
";
            await File.WriteAllTextAsync(scriptPath, script, new UTF8Encoding(false), token);

            var startInfo = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"),
                Arguments = $"/c \"\"{scriptPath}\"\"",
                WorkingDirectory = UpdatesDirectory,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            Process.Start(startInfo);
            logger.LogInformation("Начато обновление ClassroomAgent до версии {Version}", targetVersion);
            return new(true, $"Установщик версии {targetVersion} загружен и проверен. Служба будет перезапущена для установки.");
        }
        catch (Exception ex)
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            logger.LogError(ex, "Не удалось подготовить обновление ClassroomAgent");
            return new(false, "Не удалось подготовить обновление. Подробности находятся в журнале агента.");
        }
    }
}
