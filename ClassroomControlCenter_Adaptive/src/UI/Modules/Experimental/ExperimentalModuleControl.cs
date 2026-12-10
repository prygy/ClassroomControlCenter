namespace test1;

/// <summary>Экспериментальные функции управления интерактивным сеансом пользователя.</summary>
public sealed class ExperimentalModuleControl : BulkActionModuleControl
{
    protected override bool ShowComputerStatusColumn => false;
    public ExperimentalModuleControl()
        : base(
            "Экспериментальные функции",
            "Дополнительные функции агента, которые пока проходят проверку",
            "ЗАКРЫТИЕ ОТКРЫТЫХ ОКОН",
            "Отправляет штатный запрос закрытия окон через AgentTray в активном пользовательском сеансе. Приложения могут отменить закрытие, например при несохранённых документах.",
            "Закрыть у выбранных",
            "Закрыть во всём кабинете")
    {
        SetActionHandler(CloseWindowsAsync);
    }

    private async Task<(int Success, int Failed)> CloseWindowsAsync(
        List<ComputerEntry> selectedPcs, bool selectedOnly)
    {
        List<ComputerEntry> targets;
        if (selectedOnly)
        {
            targets = selectedPcs;
        }
        else
        {
            targets = AllComputers.ToList();
            var confirm = MessageBox.Show(
                $"Отправить запрос на закрытие всех открытых окон на {targets.Count} компьютерах текущего кабинета?\n\nНесохранённые документы могут запросить подтверждение, а приложения — отменить закрытие.",
                "Подтверждение массовой операции",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (confirm != DialogResult.Yes)
            {
                AppendLog("Массовая операция отменена.", ThemeManager.TextSecondary);
                return (0, 0);
            }
        }

        if (targets.Count == 0)
        {
            AppendLog("В выбранном кабинете нет компьютеров.", ThemeManager.AccentAmber);
            return (0, 0);
        }

        AppendLog($"Отправка команды Experimental.CloseWindows. Компьютеров: {targets.Count}.", ThemeManager.AccentBlue);
        int success = 0;
        int failed = 0;

        for (int i = 0; i < targets.Count; i++)
        {
            var pc = targets[i];
            string target = !string.IsNullOrWhiteSpace(pc.IpAddress) ? pc.IpAddress : pc.HostName;
            ReportProgress(i + 1, targets.Count, $"Обработка [{i + 1}/{targets.Count}]: {pc.DisplayName}");

            var result = await AgentHttpClient.SendCommandAsync(target, "Experimental.CloseWindows");
            if (result.Ok)
            {
                success++;
                AppendLog($"КОМАНДА ПРИНЯТА · {pc.DisplayName} ({target}): {result.Message}", ThemeManager.AccentGreen);
            }
            else
            {
                failed++;
                AppendLog($"НЕ ВЫПОЛНЕНО · {pc.DisplayName} ({target}): {result.Message}", ThemeManager.AccentRed);
            }
        }

        ReportProgress(targets.Count, targets.Count, $"Завершено: команда принята на {success}, ошибок {failed}");
        return (success, failed);
    }
}
