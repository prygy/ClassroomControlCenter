using System.Security.Cryptography;

namespace test1;

/// <summary>Окно адресного обновления ClassroomAgent на выбранных компьютерах кабинета.</summary>
public sealed class AgentUpdateDialog : Form
{
    private readonly CheckedListBox computers = new();
    private readonly TextBox version = new();
    private readonly TextBox downloadUrl = new();
    private readonly TextBox sha256 = new();
    private readonly TextBox log = new();
    private readonly Button startButton = new();
    private readonly CheckBox selectAll = new();

    public AgentUpdateDialog(IReadOnlyList<ComputerEntry> classroomComputers)
    {
        Text = "Обновление ClassroomAgent";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(720, 600);
        Size = new Size(820, 690);
        Font = new Font("Segoe UI", 9F);
        BackColor = Color.FromArgb(246, 248, 251);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18),
            ColumnCount = 1,
            RowCount = 6,
            BackColor = BackColor
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 150));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 52));
        Controls.Add(root);

        var heading = new Label
        {
            Text = "Развёртывание обновления агента",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 15F, FontStyle.Bold),
            ForeColor = Color.FromArgb(30, 41, 59),
            TextAlign = ContentAlignment.MiddleLeft
        };
        root.Controls.Add(heading, 0, 0);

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

        var fields = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 3,
            Padding = new Padding(0, 10, 0, 0)
        };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 125));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 3; i++)
            fields.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33F));

        AddField(fields, 0, "Новая версия", version, "1.0.1.0");
        AddField(fields, 1, "URL установщика", downloadUrl, "https://github.com/prygy/ClassroomControlCenter/releases/download/...");
        AddField(fields, 2, "SHA-256", sha256, "64 шестнадцатеричных символа");
        root.Controls.Add(fields, 0, 3);

        startButton.Text = "Начать обновление выбранных ПК";
        startButton.Dock = DockStyle.Right;
        startButton.Width = 260;
        startButton.Height = 36;
        startButton.BackColor = Color.FromArgb(37, 99, 235);
        startButton.ForeColor = Color.White;
        startButton.FlatStyle = FlatStyle.Flat;
        startButton.FlatAppearance.BorderSize = 0;
        startButton.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        startButton.Click += async (_, _) => await StartUpdateAsync();
        root.Controls.Add(startButton, 0, 4);

        log.Dock = DockStyle.Fill;
        log.Multiline = true;
        log.ReadOnly = true;
        log.ScrollBars = ScrollBars.Vertical;
        log.Font = new Font("Consolas", 9F);
        log.BackColor = Color.White;
        root.Controls.Add(log, 0, 5);
    }

    private static void AddField(TableLayoutPanel panel, int row, string caption, TextBox input, string placeholder)
    {
        var label = new Label
        {
            Text = caption,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Color.FromArgb(51, 65, 85)
        };
        input.Dock = DockStyle.Fill;
        input.Margin = new Padding(0, 4, 0, 4);
        input.PlaceholderText = placeholder;
        panel.Controls.Add(label, 0, row);
        panel.Controls.Add(input, 1, row);
    }

    private async Task StartUpdateAsync()
    {
        var selected = computers.CheckedItems.Cast<ComputerEntry>().ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "Выберите хотя бы один компьютер.", "Обновление",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (!Version.TryParse(version.Text.Trim(), out _) ||
            !Uri.TryCreate(downloadUrl.Text.Trim(), UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
            !uri.AbsolutePath.StartsWith("/prygy/ClassroomControlCenter/releases/download/",
                StringComparison.OrdinalIgnoreCase) ||
            !System.Text.RegularExpressions.Regex.IsMatch(sha256.Text.Trim(), "^[a-fA-F0-9]{64}$"))
        {
            MessageBox.Show(this,
                "Проверьте версию, HTTPS-ссылку на GitHub Release и SHA-256.",
                "Некорректные данные", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var confirm = MessageBox.Show(this,
            $"Отправить обновление ClassroomAgent {version.Text.Trim()} на {selected.Count} ПК?\n\n" +
            "Во время установки служба ClassroomAgent будет перезапущена.",
            "Подтверждение обновления", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes) return;

        startButton.Enabled = false;
        selectAll.Enabled = false;
        computers.Enabled = false;
        log.Clear();

        var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["version"] = version.Text.Trim(),
            ["downloadUrl"] = downloadUrl.Text.Trim(),
            ["sha256"] = sha256.Text.Trim()
        };

        int success = 0;
        foreach (var pc in selected)
        {
            string target = string.IsNullOrWhiteSpace(pc.IpAddress) ? pc.HostName : pc.IpAddress;
            log.AppendText($"[{DateTime.Now:HH:mm:ss}] {pc.DisplayName} ({target}) — отправка...\r\n");
            var result = await AgentHttpClient.SendCommandWithParametersAsync(
                target, "Agent.Update", parameters);
            if (result.Ok)
            {
                success++;
                log.AppendText($"    ПРИНЯТО: {result.Message}\r\n");
            }
            else
            {
                log.AppendText($"    ОШИБКА: {result.Message}\r\n");
            }
        }

        log.AppendText($"\r\nГотово: команда принята {success} из {selected.Count} ПК.\r\n");
        startButton.Enabled = true;
        selectAll.Enabled = true;
        computers.Enabled = true;
    }
}
