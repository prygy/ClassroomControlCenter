using System.Text.Json;

namespace test1;

/// <summary>Запрашивает у выбранных агентов немедленную проверку опубликованной версии.</summary>
public sealed class AgentUpdateDialog : Form
{
    private readonly CheckedListBox computers = new();
    private readonly TextBox log = new();
    private readonly Button startButton = new();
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

        startButton.Text = "Проверить обновления выбранных ПК";
        startButton.Dock = DockStyle.Right;
        startButton.Width = 280;
        startButton.Height = 38;
        startButton.BackColor = Color.FromArgb(37, 99, 235);
        startButton.ForeColor = Color.White;
        startButton.FlatStyle = FlatStyle.Flat;
        startButton.FlatAppearance.BorderSize = 0;
        startButton.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        startButton.Click += async (_, _) => await CheckUpdatesAsync();
        root.Controls.Add(startButton, 0, 3);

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
        using var response = await http.GetAsync(
            "https://raw.githubusercontent.com/prygy/ClassroomControlCenter/feature/automatic-updates/updates/agent/latest.json");
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        return await JsonSerializer.DeserializeAsync<LatestAgentManifest>(
            stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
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
