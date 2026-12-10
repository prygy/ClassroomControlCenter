using System.Text.Json;

namespace test1;

/// <summary>Проверка и восстановление задания DownloadScript на компьютерах кабинета.</summary>
public sealed class DownloadScriptModuleControl : UserControl, IAdminModule
{
    private readonly DataGridView _grid = new();
    private readonly Button _checkSelectedButton = new();
    private readonly Button _checkAllButton = new();
    private readonly Button _setupButton = new();
    private readonly Label _summary = new();
    private readonly Label _hint = new();
    private bool _busy;
    private int _viewGeneration;
    private readonly System.Windows.Forms.Timer _statusTimer = new() { Interval = 15000 };

    public string ModuleTitle => "Планировщик заданий";
    public string ModuleSubtitle => "Проверка и настройка автоматической очистки на ученических компьютерах";

    public DownloadScriptModuleControl()
    {
        BuildUi();
        ApplyTheme();
        _statusTimer.Tick += async (_, _) =>
        {
            if (Visible && !IsDisposed && !_busy) await CheckAllAsync();
        };
        VisibleChanged += async (_, _) =>
        {
            if (Visible && !IsDisposed)
            {
                _statusTimer.Start();
                await CheckAllAsync();
            }
            else
            {
                _viewGeneration++;
                _statusTimer.Stop();
            }
        };
        Disposed += (_, _) => { _viewGeneration++; _statusTimer.Stop(); };
    }

    private void BuildUi()
    {
        BackColor = ThemeManager.BgMain;
        Padding = new Padding(18);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.Transparent };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));

        var header = new Panel { Dock = DockStyle.Fill, BackColor = ThemeManager.BgCard, Padding = new Padding(16, 10, 16, 8) };
        var title = new Label { Text = "Задание DownloadScript", AutoSize = true, Font = new Font("Segoe UI", 12, FontStyle.Bold), Location = new Point(14, 8) };
        _hint.Text = "Запуск при входе пользователя. Если задание отсутствует, его можно восстановить одной кнопкой.";
        _hint.AutoSize = true;
        _hint.Location = new Point(15, 36);
        _hint.Font = new Font("Segoe UI", 8.5f);
        header.Controls.Add(title);
        header.Controls.Add(_hint);

        _grid.Dock = DockStyle.Fill;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.ReadOnly = false;
        _grid.RowHeadersVisible = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.MultiSelect = true;
        _grid.EditMode = DataGridViewEditMode.EditOnEnter;
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Selected", HeaderText = "Выбрать", FillWeight = 12, ReadOnly = false });
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.BackgroundColor = ThemeManager.BgCard;
        _grid.BorderStyle = BorderStyle.None;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Computer", HeaderText = "Компьютер", FillWeight = 30, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Ip", HeaderText = "IP-адрес", FillWeight = 22, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "DownloadScript", FillWeight = 25, ReadOnly = true });

        var footer = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        _summary.Text = "Компьютеров: 0 | Найдено: 0 | Не настроено: 0 | Недоступно: 0";
        _summary.AutoSize = true;
        _summary.Location = new Point(2, 5);
        _checkSelectedButton.Text = "Проверить выбранные";
        _checkSelectedButton.Size = new Size(170, 38);
        _checkSelectedButton.Location = new Point(2, 32);
        _checkSelectedButton.Click += async (_, _) => await CheckSelectedAsync();
        _checkAllButton.Text = "Проверить все";
        _checkAllButton.Size = new Size(135, 38);
        _checkAllButton.Location = new Point(180, 32);
        _checkAllButton.Click += async (_, _) => await CheckAllAsync();
        _setupButton.Text = "Настроить отсутствующие";
        _setupButton.Size = new Size(205, 38);
        _setupButton.Location = new Point(323, 32);
        _setupButton.Click += async (_, _) => await SetupMissingAsync();
        footer.Controls.Add(_summary);
        footer.Controls.Add(_checkSelectedButton);
        footer.Controls.Add(_checkAllButton);
        footer.Controls.Add(_setupButton);

        root.Controls.Add(header, 0, 0);
        root.Controls.Add(_grid, 0, 1);
        root.Controls.Add(footer, 0, 2);
        Controls.Add(root);
    }

    public async Task OnClassroomChangedAsync()
    {
        _grid.Rows.Clear();
        var classroom = ConfigService.GetSelectedClassroom();
        if (classroom == null) { UpdateSummary(); return; }
        foreach (var pc in classroom.Computers)
        {
            int row = _grid.Rows.Add(false, pc.DisplayName, pc.IpAddress, "Не проверено");
            _grid.Rows[row].Tag = pc;
        }
        UpdateSummary();
        await Task.CompletedTask;
    }

    public void ApplyTheme()
    {
        BackColor = ThemeManager.BgMain;
        ThemeManager.StyleDataGridView(_grid);
        _summary.ForeColor = ThemeManager.TextPrimary;
        _hint.ForeColor = ThemeManager.TextSecondary;
        ThemeManager.StyleButton(_checkSelectedButton, ThemeManager.BgCard, ThemeManager.TextPrimary);
        ThemeManager.StyleButton(_checkAllButton, ThemeManager.AccentBlue, Color.White);
        ThemeManager.StyleButton(_setupButton, ThemeManager.BgCard, ThemeManager.TextPrimary);
        foreach (Control c in Controls) ApplyChild(c);
    }

    private static void ApplyChild(Control parent)
    {
        foreach (Control c in parent.Controls)
        {
            if (c is Panel p) p.BackColor = ThemeManager.BgCard;
            if (c is Label l) l.ForeColor = l.Font.Bold ? ThemeManager.TextPrimary : ThemeManager.TextSecondary;
            ApplyChild(c);
        }
    }

    private Task CheckSelectedAsync()
    {
        var selected = _grid.Rows.Cast<DataGridViewRow>()
            .Where(r => r.Tag is ComputerEntry && r.Cells["Selected"].Value is true)
            .ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show("Отметьте флажками компьютеры, которые нужно проверить.", "Проверка DownloadScript", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return Task.CompletedTask;
        }
        return CheckRowsAsync(selected);
    }

    private Task CheckAllAsync() => CheckRowsAsync(_grid.Rows.Cast<DataGridViewRow>().ToList());

    private Task CheckRowsAsync(List<DataGridViewRow> rows)
    {
        if (_busy || rows.Count == 0) return Task.CompletedTask;
        return RunForRowsAsync(async (pc, row) =>
        {
            var result = await AgentHttpClient.SendCommandDetailedAsync(pc.IpAddress, "Maintenance.CheckDownloadScript");
            if (!result.Ok)
            {
                SetRow(row, "Недоступен", result.Message, false);
                return;
            }
            bool configured = false;
            if (result.Data is JsonElement data)
            {
                configured = IsTrue(data, "exists") && IsTrue(data, "enabled")
                    && IsTrue(data, "scriptExists") && IsTrue(data, "actionCorrect");
            }
            string details = result.Data?.ToString() ?? result.Message;
            SetRow(row, configured ? "Найдено" : "Не настроено", details, configured);
        }, rows);
    }

    private static bool IsTrue(JsonElement data, string property) =>
        data.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True;

    private async Task SetupMissingAsync()
    {
        if (_busy) return;
        // Если пользователь ещё не проверял компьютеры, сначала выполняем проверку.
        if (_grid.Rows.Cast<DataGridViewRow>().Any(r => Convert.ToString(r.Cells["Status"].Value) == "Не проверено"))
            await CheckAllAsync();

        var missing = _grid.Rows.Cast<DataGridViewRow>()
            .Where(r => r.Tag is ComputerEntry && Convert.ToString(r.Cells["Status"].Value)?.StartsWith("Не настроено", StringComparison.OrdinalIgnoreCase) == true)
            .ToList();
        if (missing.Count == 0)
        {
            MessageBox.Show("Все компьютеры уже настроены. Сначала выполните проверку, если состояние неизвестно.", "Планировщик", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var confirm = MessageBox.Show($"Создать или восстановить задание DownloadScript на {missing.Count} компьютерах?\n\nСкрипт будет запускаться при входе пользователя и переносить файлы рабочего стола и старые загрузки в C:\\Backup.", "Подтверждение настройки", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes) return;

        await RunForRowsAsync(async (pc, row) =>
        {
            var result = await AgentHttpClient.SendCommandDetailedAsync(pc.IpAddress, "Maintenance.SetupDownloadScript");
            SetRow(row, result.Ok ? "Настроено, проверка..." : "Ошибка настройки", result.Message, result.Ok);
            if (result.Ok)
            {
                var verify = await AgentHttpClient.SendCommandDetailedAsync(pc.IpAddress, "Maintenance.CheckDownloadScript");
                bool configured = verify.Ok && verify.Data is JsonElement d
                    && IsTrue(d, "exists") && IsTrue(d, "enabled")
                    && IsTrue(d, "scriptExists") && IsTrue(d, "actionCorrect");
                SetRow(row, configured ? "Найдено" : "Не настроено", verify.Data?.ToString() ?? verify.Message, configured);
            }
        }, missing);
    }

    private async Task RunForRowsAsync(Func<ComputerEntry, DataGridViewRow, Task> action, List<DataGridViewRow>? rows = null)
    {
        _busy = true;
        int generation = _viewGeneration;
        _checkSelectedButton.Enabled = false;
        _checkAllButton.Enabled = false;
        _setupButton.Enabled = false;
        try
        {
            // Проверяем не более четырёх компьютеров одновременно — так же,
            // как в модулях персонализации и AppLocker. Это ускоряет обход кабинета,
            // не создавая чрезмерное количество одновременных HTTP-запросов.
            var targets = (rows ?? _grid.Rows.Cast<DataGridViewRow>().ToList())
                .Where(row => row.Tag is ComputerEntry)
                .ToList();

            using var semaphore = new SemaphoreSlim(4, 4);
            var tasks = targets.Select(async row =>
            {
                if (generation != Volatile.Read(ref _viewGeneration) || IsDisposed)
                    return;

                if (row.Tag is not ComputerEntry pc)
                    return;

                await semaphore.WaitAsync();
                try
                {
                    if (generation != Volatile.Read(ref _viewGeneration) || IsDisposed)
                        return;

                    SetRow(row, "Выполняется...", "", false, generation);
                    try
                    {
                        await action(pc, row);
                    }
                    catch (Exception ex)
                    {
                        SetRow(row, "Ошибка", ex.Message, false, generation);
                    }
                }
                finally
                {
                    semaphore.Release();
                }
            }).ToArray();

            await Task.WhenAll(tasks);
        }
        finally
        {
            _busy = false;
            if (!IsDisposed && IsHandleCreated)
            {
                _checkSelectedButton.Enabled = true;
                _checkAllButton.Enabled = true;
                _setupButton.Enabled = true;
                UpdateSummary();
            }
        }
    }

    private bool CanUpdateRow(DataGridViewRow row, int generation) =>
        !IsDisposed && IsHandleCreated && Visible && generation == _viewGeneration
        && row.DataGridView == _grid && !row.IsNewRow && _grid.Columns.Contains("Status");

    private void SetRow(DataGridViewRow row, string status, string details, bool success, int? generation = null)
    {
        if (IsDisposed || !IsHandleCreated) return;
        int expectedGeneration = generation ?? _viewGeneration;
        if (InvokeRequired)
        {
            try { BeginInvoke((Action)(() => SetRow(row, status, details, success, expectedGeneration))); }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
            return;
        }
        if (!CanUpdateRow(row, expectedGeneration)) return;
        row.Cells[_grid.Columns["Status"].Index].Value = status;
        row.DefaultCellStyle.ForeColor = success ? ThemeManager.AccentGreen : (status.StartsWith("Ошибка") ? ThemeManager.AccentRed : ThemeManager.TextPrimary);
    }

    private void UpdateSummary()
    {
        int total = _grid.Rows.Count;
        int found = _grid.Rows.Cast<DataGridViewRow>().Count(r => Convert.ToString(r.Cells["Status"].Value) == "Найдено");
        int missing = _grid.Rows.Cast<DataGridViewRow>().Count(r => Convert.ToString(r.Cells["Status"].Value)?.StartsWith("Не настроено") == true);
        int unavailable = _grid.Rows.Cast<DataGridViewRow>().Count(r => Convert.ToString(r.Cells["Status"].Value)?.StartsWith("Недоступен") == true);
        _summary.Text = $"Компьютеров: {total} | Найдено: {found} | Не настроено: {missing} | Недоступно: {unavailable}";
    }
}
