using System.Security.Cryptography;
using System.IO.Compression;

namespace test1;

internal sealed record CccUpdateInfo(
    Version CurrentVersion,
    Version LatestVersion,
    string DownloadUrl,
    string Sha256);

internal static class CccUpdateService
{
    private const string ManifestUrl =
        "https://raw.githubusercontent.com/prygy/ClassroomControlCenter/main/updates/ccc/latest.json";

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(20)
    };

    private sealed class UpdateManifest
    {
        public bool Enabled { get; set; }
        public string Version { get; set; } = "";
        public string DownloadUrl { get; set; } = "";
        public string Sha256 { get; set; } = "";
    }

    public static Version CurrentVersion =>
        typeof(CccUpdateService).Assembly.GetName().Version ?? new Version(1, 0, 0, 0);

    public static async Task<CccUpdateInfo?> CheckAsync(CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ManifestUrl);
        request.Headers.UserAgent.ParseAdd("ClassroomControlCenter-Updater/1.0");

        using var response = await Http.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        var manifest = JsonSerializer.Deserialize<UpdateManifest>(
            json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        if (manifest == null || !manifest.Enabled)
            return null;

        if (!Version.TryParse(manifest.Version, out var latestVersion))
            throw new InvalidDataException("В манифесте указана некорректная версия CCC.");

        if (latestVersion <= CurrentVersion)
            return null;

        if (!Uri.TryCreate(manifest.DownloadUrl, UriKind.Absolute, out var downloadUri) ||
            downloadUri.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(downloadUri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Ссылка на обновление CCC недействительна.");

        if (string.IsNullOrWhiteSpace(manifest.Sha256) ||
            manifest.Sha256.Length != 64 ||
            manifest.Sha256.Any(c => !Uri.IsHexDigit(c)))
            throw new InvalidDataException("Контрольная сумма обновления CCC отсутствует или некорректна.");

        return new CccUpdateInfo(CurrentVersion, latestVersion, manifest.DownloadUrl, manifest.Sha256);
    }

    public static async Task DownloadAndLaunchAsync(
        CccUpdateInfo update, CancellationToken cancellationToken = default)
    {
        var currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe) || !File.Exists(currentExe))
            throw new InvalidOperationException("Не удалось определить путь к запущенному файлу CCC.");

        var updateRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClassroomControlCenter", "Updates", update.LatestVersion.ToString());

        Directory.CreateDirectory(updateRoot);

        var archivePath = Path.Combine(updateRoot, "ClassroomControlCenter.zip");
        var extractPath = Path.Combine(updateRoot, "package");

        if (Directory.Exists(extractPath))
            Directory.Delete(extractPath, recursive: true);
        Directory.CreateDirectory(extractPath);

        using (var response = await Http.GetAsync(
            update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
        {
            response.EnsureSuccessStatusCode();
            await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using var output = new FileStream(
                archivePath, FileMode.Create, FileAccess.Write, FileShare.None);
            await input.CopyToAsync(output, cancellationToken);
        }

        await using (var archiveStream = File.OpenRead(archivePath))
        {
            var hash = await SHA256.HashDataAsync(archiveStream, cancellationToken);
            var actualHash = Convert.ToHexString(hash);
            if (!actualHash.Equals(update.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(
                    "Контрольная сумма архива CCC не совпадает. Установка отменена.");
        }

        ZipFile.ExtractToDirectory(archivePath, extractPath, overwriteFiles: true);

        // Сохраняем исходное имя EXE: это позволяет обновлять и существующие сборки test1.exe.
        var executableName = Path.GetFileName(currentExe);
        var newExe = Path.Combine(extractPath, executableName);
        if (!File.Exists(newExe))
            throw new InvalidDataException(
                $"В архиве обновления не найден файл {executableName}.");

        static string PsQuote(string value) => "'" + value.Replace("'", "''") + "'";

        var scriptPath = Path.Combine(updateRoot, "apply-update.ps1");
        var logPath = Path.Combine(updateRoot, "apply-update.log");
        var script = $@"
$ErrorActionPreference = 'Stop'
$pidToWait = {Environment.ProcessId}
$source = {PsQuote(newExe)}
$target = {PsQuote(currentExe)}
$log = {PsQuote(logPath)}
try {{
    while (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue) {{
        Start-Sleep -Seconds 1
    }}
    Copy-Item -LiteralPath $source -Destination $target -Force
    Start-Process -FilePath $target
    'CCC updated successfully' | Set-Content -LiteralPath $log
}} catch {{
    $_ | Out-String | Set-Content -LiteralPath $log
}}";

        await File.WriteAllTextAsync(
            scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellationToken);

        var startInfo = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = updateRoot
        };

        if (Process.Start(startInfo) == null)
            throw new InvalidOperationException("Не удалось запустить помощник установки обновления CCC.");
    }
}
