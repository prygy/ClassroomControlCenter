using System.Collections.Concurrent;

namespace test1;

/// <summary>
/// Единый кэш доступности компьютеров для всех вкладок CCC.
/// </summary>
public static class ComputerAvailabilityService
{
    private sealed record Status(bool Online, DateTime CheckedUtc, string Message);
    private static readonly ConcurrentDictionary<string, Status> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim RefreshGate = new(1, 1);

    public static event Action<ComputerEntry, bool>? AvailabilityChanged;

    private static string Key(ComputerEntry pc) =>
        !string.IsNullOrWhiteSpace(pc.IpAddress) ? pc.IpAddress.Trim() : (pc.HostName ?? "").Trim();

    public static bool TryGetStatus(ComputerEntry pc, out bool online, TimeSpan? maxAge = null)
    {
        online = false;
        string key = Key(pc);
        if (string.IsNullOrWhiteSpace(key) || !Cache.TryGetValue(key, out var status))
            return false;

        if (DateTime.UtcNow - status.CheckedUtc > (maxAge ?? TimeSpan.FromSeconds(30)))
            return false;

        online = status.Online;
        return true;
    }

    public static void SetStatus(ComputerEntry pc, bool online, string message = "")
    {
        string key = Key(pc);
        if (string.IsNullOrWhiteSpace(key)) return;
        Cache[key] = new Status(online, DateTime.UtcNow, message);
        AvailabilityChanged?.Invoke(pc, online);
    }

    public static async Task<bool> CheckOnlineAsync(
        ComputerEntry pc, int timeoutMs = 1000, CancellationToken ct = default)
    {
        string target = !string.IsNullOrWhiteSpace(pc.IpAddress) ? pc.IpAddress : pc.HostName;
        var result = await AgentHttpClient.CheckStatusAsync(
            target, AgentHttpClient.DefaultPort, timeoutMs, ct);
        SetStatus(pc, result.Ok, result.Message);
        return result.Ok;
    }

    /// <summary>Проверяет все ПК кабинета параллельно, не запуская дублирующий цикл.</summary>
    public static async Task RefreshAsync(
        IReadOnlyCollection<ComputerEntry> computers, CancellationToken ct = default)
    {
        if (computers.Count == 0 || !await RefreshGate.WaitAsync(0, ct)) return;
        try
        {
            await Task.WhenAll(computers.Select(async pc =>
            {
                try { await CheckOnlineAsync(pc, 1000, ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch { SetStatus(pc, false, "Ошибка проверки"); }
            }));
        }
        finally
        {
            RefreshGate.Release();
        }
    }

    /// <summary>Сначала подтверждает доступность агента и только затем отправляет команду.</summary>
    public static async Task<(bool Ok, string Message)> SendCommandIfOnlineAsync(
        ComputerEntry pc, string commandName, CancellationToken ct = default)
    {
        string target = !string.IsNullOrWhiteSpace(pc.IpAddress) ? pc.IpAddress : pc.HostName;
        bool online = await CheckOnlineAsync(pc, 1000, ct);
        if (!online)
            return (false, "Компьютер оффлайн или ClassroomAgent недоступен. Команда не отправлена.");

        var result = await AgentHttpClient.SendCommandDetailedAsync(
            target, commandName, ct: ct, timeoutMs: 3500);
        if (!result.Ok && (result.Message.Contains("таймаут", StringComparison.OrdinalIgnoreCase) ||
                           result.Message.Contains("нет связи", StringComparison.OrdinalIgnoreCase)))
            SetStatus(pc, false, result.Message);

        return (result.Ok, result.Message);
    }
}
