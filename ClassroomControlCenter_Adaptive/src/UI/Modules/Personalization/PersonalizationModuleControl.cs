namespace test1;

public sealed class PersonalizationModuleControl : BulkActionModuleControl
{
    protected override string StatusPropertyName => "PersonalizationBlocked";
    public PersonalizationModuleControl()
        : base(
            "Персонализация ПК",
            "Блокировка смены обоев, тем оформления и параметров рабочего стола",
            "УПРАВЛЕНИЕ ПЕРСОНАЛИЗАЦИЕЙ",
            "Отправляет команды Personalization.Block / Unblock агенту ClassroomAgent по HTTP (порт 5051).",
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