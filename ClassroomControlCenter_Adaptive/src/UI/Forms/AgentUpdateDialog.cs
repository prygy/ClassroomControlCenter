using System.Text.Json;

namespace test1;

/// <summary>Запрашивает у выбранных агентов немедленную проверку опубликованной версии.</summary>
public sealed class AgentUpdateDialog : Form
{
    private readonly CheckedListBox computers = new();
    private readonly TextBox log = new();
    private readonly Button startButton = new();
    private readonly Button forceButton = new();
    private readonly CheckBox selectAll = new();

    public AgentUpdateDialog(IReadOnlyList<ComputerEntry> classroomComputers)
    {
        Text = "Проверка обновлений ClassroomAgent";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(720, 560);
        Size = new Size(820, 650);
        Font = new Font("Segoe UI", 9F);
        BackColor = Color.FromArgb(246, 248, 251);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1,
            RowCount = 5, BackColor = BackColor
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        Controls.Add(root);

        root.Controls.Add(new Label
        {
            Text = "Проверка новых версий агента",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 15F, FontStyle.Bold),
            ForeColor = Color.FromArgb(30, 41, 59),
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);

        selectAll.Text = "Выбрать все компьютеры кабинета";
        selectAll.Dock = DockStyle.Fill;
        selectAll.CheckedChanged += (_, _) =>
        {
            for (int i = 0; i < computers.Items.Count; i++)
                computers.SetItemChecked(i, selectAll.Checked);
        };
        root.Controls.Add(selectAll, 0, 1);

        computers.Dock = DockStyle.Fill;
        computers.CheckOnClick = true;
        computers.DisplayMember = nameof(ComputerEntry.DisplayName);
        computers.BorderStyle = BorderStyle.FixedSingle;
        computers.BackColor = Color.White;
        computers.Items.AddRange(classroomComputers.Cast<object>().ToArray());
        root.Controls.Add(computers, 0, 2);

        var buttonsPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 4, 0, 4)
        };

        startButton.Text = "Проверить обновления";
        startButton.Width = 230;
        startButton.Height = 38;
        startButton.BackColor = Color.FromArgb(37, 99, 235);
        startButton.ForeColor = Color.White;
        startButton.FlatStyle = FlatStyle.Flat;
        startButton.FlatAppearance.BorderSize = 0;
        startButton.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        startButton.Margin = new Padding(6, 0, 0, 0);
        startButton.Click += async (_, _) => await CheckUpdatesAsync();

        forceButton.Text = "Скачать и установить актуальную версию";
        forceButton.Width = 310;
        forceButton.Height = 38;
        forceButton.BackColor = Color.FromArgb(22, 163, 74);
        forceButton.ForeColor = Color.White;
        forceButton.FlatStyle = FlatStyle.Flat;
        forceButton.FlatAppearance.BorderSize = 0;
        forceButton.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        forceButton.Margin = new Padding(6, 0, 0, 0);
        forceButton.Click += async (_, _) => await ForceInstallLatestAsync();

        buttonsPanel.Controls.Add(startButton);
        buttonsPanel.Controls.Add(forceButton);
        root.Controls.Add(buttonsPanel, 0, 3);

        log.Dock = DockStyle.Fill;
        log.Multiline = true;
        log.ReadOnly = true;
        log.ScrollBars = ScrollBars.Vertical;
        log.Font = new Font("Consolas", 9F);
        log.BackColor = Color.White;
        root.Controls.Add(log, 0, 4);
    }

    private sealed class LatestAgentManifest
    {
        public bool Enabled { get; set; }
        public string Version { get; set; } = "";
        public string DownloadUrl { get; set; } = "";
        public string Sha256 { get; set; } = "";
    }

    private static async Task<LatestAgentManifest?> ReadLatestManifestAsync()
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        const string manifestUrl = "https://raw.githubusercontent.com/prygy/ClassroomControlCenter/main/updates/agent/latest.json";
        string freshManifestUrl = $"{manifestUrl}?nocache={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{Guid.NewGuid():N}";
        using var request = new HttpRequestMessage(HttpMethod.Get, freshManifestUrl);
        request.Headers.TryAddWithoutValidation("Cache-Control", "no-cache, no-store, max-age=0");
        request.Headers.TryAddWithoutValidation("Pragma", "no-cache");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        return await JsonSerializer.DeserializeAsync<LatestAgentManifest>(
            stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
    }


    private async Task ForceInstallLatestAsync()
    {
        var selected = computers.CheckedItems.Cast<ComputerEntry>().ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "Выберите хотя бы один компьютер.", "Установка Agent",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        LatestAgentManifest? manifest;
        try
        {
            manifest = await ReadLatestManifestAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Не удалось получить манифест обновлений:\n{ex.Message}",
                "Установка Agent", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (manifest is null || !manifest.Enabled ||
            !Version.TryParse(manifest.Version, out _) ||
            string.IsNullOrWhiteSpace(manifest.DownloadUrl) ||
            string.IsNullOrWhiteSpace(manifest.Sha256))
        {
            MessageBox.Show(this, "Манифест обновлений отключён или содержит некорректные данные.",
                "Установка Agent", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var confirm = MessageBox.Show(this,
            $"Принудительно скачать и установить ClassroomAgent {manifest.Version} на {selected.Count} выбранных ПК?\n\n" +
            "Даже если установлена эта же версия, агент будет переустановлен. Во время установки служба ClassroomAgent перезапустится.",
            "Подтверждение переустановки",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (confirm != DialogResult.Yes) return;

        startButton.Enabled = false;
        forceButton.Enabled = false;
        selectAll.Enabled = false;
        computers.Enabled = false;
        log.Clear();

        int accepted = 0;
        int failed = 0;
        try
        {
            for (int i = 0; i < selected.Count; i++)
            {
                var pc = selected[i];
                string target = string.IsNullOrWhiteSpace(pc.IpAddress) ? pc.HostName : pc.IpAddress;
                log.AppendText($"[{DateTime.Now:HH:mm:ss}] {pc.DisplayName} ({target}) — отправка установки {manifest.Version}...\r\n");

                var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["version"] = manifest.Version,
                    ["downloadUrl"] = manifest.DownloadUrl,
                    ["sha256"] = manifest.Sha256,
                    ["force"] = "true"
                };

                var result = await AgentHttpClient.SendCommandWithParametersAsync(
                    target, "Agent.Update", parameters);

                // Старые агенты ещё не знают параметр force. Если для них версия новее,
                // повторяем обычную установку без force — это всё равно обновит их.
                if (!result.Ok &&
                    result.Message.Contains("Недопустимые параметры", StringComparison.OrdinalIgnoreCase))
                {
                    parameters.Remove("force");
                    result = await AgentHttpClient.SendCommandWithParametersAsync(
                        target, "Agent.Update", parameters);
                    if (result.Ok)
                        log.AppendText("    Совместимый режим: старая версия агента приняла обычное обновление.\r\n");
                }

                if (result.Ok)
                {
                    accepted++;
                    log.AppendText($"    ПРИНЯТО: {result.Message}\r\n");
                }
                else
                {
                    failed++;
                    string hint = result.Message.Contains("Неизвестная команда", StringComparison.OrdinalIgnoreCase)
                        ? " (эта версия агента не поддерживает удалённое обновление)"
                        : result.Message.Contains("Установлена версия", StringComparison.OrdinalIgnoreCase)
                            ? " (для переустановки той же версии нужен агент с поддержкой force)"
                            : "";
                    log.AppendText($"    ОШИБКА: {result.Message}{hint}\r\n");
                }

                if (i < selected.Count - 1)
                    await Task.Delay(Random.Shared.Next(1000, 2001));
            }

            log.AppendText($"\r\nЗапросы завершены. Принято агентами: {accepted}; ошибок: {failed}.\r\n");
            log.AppendText("Принятый запрос означает, что агент начал подготовку установки, а не подтверждение её завершения. После перезапуска проверьте версии на вкладке обзора.\r\n");
        }
        catch (Exception ex)
        {
            log.AppendText($"\r\nОШИБКА: {ex.Message}\r\n");
        }
        finally
        {
            startButton.Enabled = true;
            forceButton.Enabled = true;
            selectAll.Enabled = true;
            computers.Enabled = true;
        }
    }

    private async Task CheckUpdatesAsync()
    {
        var selected = computers.CheckedItems.Cast<ComputerEntry>().ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "Выберите хотя бы один компьютер.", "Проверка обновлений",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var confirm = MessageBox.Show(this,
            $"Отправить запрос на проверку обновлений {selected.Count} компьютерам?\n\n" +
            "Если будет найдена новая версия, агент автоматически скачает и установит её. Во время установки служба перезапустится.",
            "Подтверждение проверки",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes) return;

        startButton.Enabled = false;
        selectAll.Enabled = false;
        computers.Enabled = false;
        log.Clear();

        int success = 0;
        foreach (var pc in selected)
        {
            string target = string.IsNullOrWhiteSpace(pc.IpAddress) ? pc.HostName : pc.IpAddress;
            log.AppendText($"[{DateTime.Now:HH:mm:ss}] {pc.DisplayName} ({target}) — запрос проверки...\r\n");
            try
            {
                var result = await AgentHttpClient.SendCommandAsync(target, "Agent.CheckForUpdate");
                if (!result.Ok && result.Message.Contains("Неизвестная команда", StringComparison.OrdinalIgnoreCase))
                {
                    // Совместимость с предыдущими версиями агента: они ещё не знают
                    // Agent.CheckForUpdate, но поддерживают Agent.Update.
                    var manifest = await ReadLatestManifestAsync();
                    if (manifest is null || !manifest.Enabled ||
                        !Version.TryParse(manifest.Version, out _) ||
                        string.IsNullOrWhiteSpace(manifest.DownloadUrl) ||
                        string.IsNullOrWhiteSpace(manifest.Sha256))
                    {
                        log.AppendText("    ОШИБКА: некорректный манифест обновлений.\r\n");
                        continue;
                    }

                    var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["version"] = manifest.Version,
                        ["downloadUrl"] = manifest.DownloadUrl,
                        ["sha256"] = manifest.Sha256
                    };
                    result = await AgentHttpClient.SendCommandWithParametersAsync(target, "Agent.Update", parameters);
                    log.AppendText(result.Ok
                        ? $"    СТАРЫЙ АГЕНТ: отправлено обновление {manifest.Version}. {result.Message}\r\n"
                        : $"    ОШИБКА СОВМЕСТИМОСТИ: {result.Message}\r\n");
                }
                else
                {
                    log.AppendText(result.Ok
                        ? $"    ОТВЕТ АГЕНТА: {result.Message}\r\n"
                        : $"    ОШИБКА: {result.Message}\r\n");
                }

                if (result.Ok) success++;
            }
            catch (Exception ex)
            {
                log.AppendText($"    ОШИБКА СВЯЗИ: {ex.Message}\r\n");
            }
        }

        log.AppendText($"\r\nГотово: проверка выполнена/принята на {success} из {selected.Count} ПК.\r\n");
        startButton.Enabled = true;
        selectAll.Enabled = true;
        computers.Enabled = true;
    }
}
