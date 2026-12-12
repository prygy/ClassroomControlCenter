namespace test1;

public sealed class SecurityLockModuleControl : BulkActionModuleControl
{
    protected override string StatusPropertyName => "AppLockerBlocked";
    public SecurityLockModuleControl(string title, string subtitle, string policyShortName)
        : base(
            title,
            subtitle,
            "УПРАВЛЕНИЕ БЛОКИРОВКОЙ ПРОГРАММ",
            "Настройка ограничений запуска программ на выбранных компьютерах.",
            "Включить блокировку",
            "Отключить блокировку")
    {
        SetActionHandler(ExecuteAppLockerBulkAsync);
        AppendLog($"Модуль «{policyShortName}» готов к работе.", ThemeManager.AccentBlue);
    }

    private async Task<(int Success, int Failed)> ExecuteAppLockerBulkAsync(
        List<ComputerEntry> selectedPcs, bool enableLock)
    {
        string command = enableLock ? "AppLocker.Block" : "AppLocker.Unblock";
        string actionLabel = enableLock ? "ВКЛЮЧЕНИЕ APPLOCKER" : "ОТКЛЮЧЕНИЕ APPLOCKER";

        AppendLog($"Начато: {actionLabel}. Отправка одновременно на {selectedPcs.Count} ПК.",
            ThemeManager.AccentBlue);

        int completed = 0;
        int successCount = 0;
        int failCount = 0;
        int total = selectedPcs.Count;

        // Каждый компьютер получает собственный HTTP-запрос одновременно с остальными.
        // Ожидание ответа одного агента не задерживает отправку остальным.
        var requests = selectedPcs.Select(async pc =>
        {
            string target = !string.IsNullOrWhiteSpace(pc.IpAddress)
                ? pc.IpAddress
                : pc.HostName;

            try
            {
                var (ok, message) = await ComputerAvailabilityService.SendCommandIfOnlineAsync(pc, command);

                if (ok)
                {
                    Interlocked.Increment(ref successCount);
                    AppendLog($"УСПЕШНО · {pc.DisplayName} ({target}): {message}",
                        ThemeManager.AccentGreen);
                }
                else
                {
                    Interlocked.Increment(ref failCount);
                    AppendLog($"{(message.Contains("Команда не отправлена", StringComparison.OrdinalIgnoreCase) ? "ПРОПУСК" : "ОШИБКА")} · {pc.DisplayName} ({target}): {message}",
                        ThemeManager.AccentRed);
                }
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref failCount);
                AppendLog($"ОШИБКА · {pc.DisplayName} ({target}): {ex.Message}",
                    ThemeManager.AccentRed);
            }
            finally
            {
                int done = Interlocked.Increment(ref completed);
                ReportProgress(done, total, $"Получены ответы: {done} из {total}");
            }
        }).ToArray();

        await Task.WhenAll(requests);

        AppendLog($"Рассылка завершена. Успешно: {successCount}, ошибок: {failCount}.",
            failCount == 0 ? ThemeManager.AccentGreen : ThemeManager.AccentAmber);

        return (successCount, failCount);
    }
}
