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

        AppendLog($"Начато: {actionLabel}.", ThemeManager.AccentBlue);

        int successCount = 0;
        int failCount = 0;

        for (int i = 0; i < selectedPcs.Count; i++)
        {
            var pc = selectedPcs[i];
            string target = !string.IsNullOrWhiteSpace(pc.IpAddress) ? pc.IpAddress : pc.HostName;

            ReportProgress(i, selectedPcs.Count, $"Выполнение [{i + 1}/{selectedPcs.Count}]: {pc.DisplayName}");

            var (ok, message) = await AgentHttpClient.SendCommandAsync(target, command);

            if (ok)
            {
                successCount++;
                AppendLog($"УСПЕШНО · {pc.DisplayName} ({target}): {message}", ThemeManager.AccentGreen);
            }
            else
            {
                failCount++;
                AppendLog($"ОШИБКА · {pc.DisplayName} ({target}): {message}", ThemeManager.AccentRed);
            }

            ReportProgress(i + 1, selectedPcs.Count, $"Обработано {i + 1} из {selectedPcs.Count}");
        }

        return (successCount, failCount);
    }
}