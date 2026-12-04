namespace test1;

public sealed class SecurityLockModuleControl : BulkActionModuleControl
{
    protected override string StatusPropertyName => "AppLockerBlocked";
    public SecurityLockModuleControl(string title, string subtitle, string policyShortName)
        : base(
            title,
            subtitle,
            "УПРАВЛЕНИЕ ПОЛИТИКОЙ APPLOCKER",
            "Отправляет команды AppLocker.Block / Unblock агенту ClassroomAgent по HTTP (порт 5051).",
            "Включить блокировку",
            "Отключить блокировку")
    {
        SetActionHandler(ExecuteAppLockerBulkAsync);
        AppendLog($"Модуль «{policyShortName}» подключён к агенту через HTTP.", ThemeManager.AccentBlue);
    }

    private async Task<(int Success, int Failed)> ExecuteAppLockerBulkAsync(
        List<ComputerEntry> selectedPcs, bool enableLock)
    {
        string command = enableLock ? "AppLocker.Block" : "AppLocker.Unblock";
        string actionLabel = enableLock ? "ВКЛЮЧЕНИЕ APPLOCKER" : "ОТКЛЮЧЕНИЕ APPLOCKER";

        AppendLog($"Запуск {actionLabel} через агент (HTTP :5051).", ThemeManager.AccentBlue);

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