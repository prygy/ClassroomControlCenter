namespace test1;

public sealed class PersonalizationModuleControl : BulkActionModuleControl
{
    protected override string StatusPropertyName => "PersonalizationBlocked";
    public PersonalizationModuleControl()
        : base(
            "Персонализация ПК",
            "Блокировка смены обоев, тем оформления и параметров рабочего стола",
            "УПРАВЛЕНИЕ ПЕРСОНАЛИЗАЦИЕЙ",
            "Настройка параметров рабочего стола выбранных компьютеров.",
            "Заблокировать",
            "Разблокировать")
    {
        SetActionHandler(ExecutePersonalizationBulkAsync);
    }

    private async Task<(int Success, int Failed)> ExecutePersonalizationBulkAsync(
        List<ComputerEntry> selectedPcs, bool lockPersonalization)
    {
        string command = lockPersonalization ? "Personalization.Block" : "Personalization.Unblock";
        string actionLabel = lockPersonalization ? "БЛОКИРОВКА" : "РАЗБЛОКИРОВКА";

        AppendLog($"Начато: {actionLabel}. Отправка одновременно на {selectedPcs.Count} ПК.",
            ThemeManager.AccentBlue);

        int completed = 0;
        int successCount = 0;
        int failCount = 0;
        int total = selectedPcs.Count;

        // Отправляем команду каждому агенту независимо: медленный ПК не задерживает остальных.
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
