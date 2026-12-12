using System.Text.Json;

namespace test1;

/// <summary>
/// Главная панель мониторинга кабинета.
/// Проверяет доступность компьютеров и ClassroomAgent, отправляет команды через агента.
/// </summary>
public sealed class DashboardModuleControl : UserControl, IAdminModule
{
    public string ModuleTitle => "Обзор кабинета";
    public string ModuleSubtitle
    {
        get
        {
            var classroom = ConfigService.GetSelectedClassroom();
            return classroom != null
                ? $"{classroom.Name} · {classroom.Computers.Count} рабочих мест"
                : "Выберите кабинет в верхней панели";
        }
    }

    private readonly Panel root = new();
    private readonly Panel statsPanel = new();
    private readonly Panel tableCard = new();
    private readonly Panel tableHeader = new();
    private readonly Panel actionBar = new();
    private readonly DataGridView grid = new();
    private readonly ComboBox cmbFilter = new();
    private readonly Button btnRefresh = new();
    private readonly Button btnAgentUpdate = new();
    private readonly Button btnAgentInstall = new();
    private readonly Button btnLock = new();
    private readonly Button btnUnlock = new();
    private readonly ProgressBar progress = new();
    private readonly Label lblScanState = new();
    private readonly Label lblSelected = new();

    private Label lblTotal = new();
    private Label lblOnline = new();
    private Label lblAgent = new();
    private Label lblOffline = new();
    private Label lblTotalCaption = new();
    private Label lblOnlineCaption = new();
    private Label lblAgentCaption = new();
    private Label lblOfflineCaption = new();

    private bool isScanning;
    private bool isRunningAction;
    private bool isCheckingAgentUpdates;

    public DashboardModuleControl()
    {
        DoubleBuffered = true;
        Dock = DockStyle.Fill;
        Padding = new Padding(20);
        BuildLayout();
        ApplyTheme();
        ComputerAvailabilityService.AvailabilityChanged += HandleAvailabilityChanged;
        Disposed += (_, _) => ComputerAvailabilityService.AvailabilityChanged -= HandleAvailabilityChanged;
    }

    private void HandleAvailabilityChanged(ComputerEntry computer, bool online)
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            try { BeginInvoke((Action)(() => HandleAvailabilityChanged(computer, online))); } catch { }
            return;
        }

        foreach (DataGridViewRow row in grid.Rows)
        {
            if (row.Tag is not ComputerEntry pc) continue;
            string key = !string.IsNullOrWhiteSpace(pc.IpAddress) ? pc.IpAddress : pc.HostName;
            string changedKey = !string.IsNullOrWhiteSpace(computer.IpAddress) ? computer.IpAddress : computer.HostName;
            if (!string.Equals(key, changedKey, StringComparison.OrdinalIgnoreCase)) continue;

            if (!online || (Convert.ToString(row.Cells["colAgent"].Value) ?? "")
                .Contains("недоступен", StringComparison.OrdinalIgnoreCase))
            {
                row.Cells["colAgent"].Value = online ? "Агент доступен" : "Агент недоступен";
                row.Cells["colAgent"].Style.ForeColor = online ? ThemeManager.AccentGreen : ThemeManager.AccentRed;
            }
            UpdateSelectedComputer();
            break;
        }
    }

    private TableLayoutPanel? toolsPanelRef;
    private TableLayoutPanel? statsGridRef;

    private sealed class LatestAgentManifest
    {
        public bool Enabled { get; set; }
        public string Version { get; set; } = "";
        public string DownloadUrl { get; set; } = "";
        public string Sha256 { get; set; } = "";
    }

    private void BuildLayout()
    {
        root.Dock = DockStyle.Fill;
        root.BackColor = Color.Transparent;
        root.Padding = Padding.Empty;
        Controls.Add(root);

        // Toolbar: title row + tools row. Controls remain visible on narrow windows.
        var toolbar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 112,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = new Padding(0, 0, 0, 8)
        };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        toolbar.RowStyles.Add(new RowStyle(SizeType.Absolute, 43F));
        toolbar.RowStyles.Add(new RowStyle(SizeType.Absolute, 53F));

        var heading = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };

        var title = new Label
        {
            Text = "Состояние компьютеров",
            Dock = DockStyle.Top,
            Height = 27,
            Font = new Font("Segoe UI", 13F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };

        lblScanState.Text = "Статус сети ещё не обновлялся";
        lblScanState.Dock = DockStyle.Bottom;
        lblScanState.Height = 18;
        lblScanState.Font = new Font("Segoe UI", 8.5F);
        heading.Controls.Add(lblScanState);
        heading.Controls.Add(title);

        // Spacer | agent update | refresh
        var toolsPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        toolsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        toolsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170F));
        toolsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190F));
        toolsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 135F));
        toolsPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        toolsPanelRef = toolsPanel;

        btnRefresh.Text = "↻  Обновить";
        btnRefresh.Dock = DockStyle.Fill;
        btnRefresh.Margin = new Padding(0, 4, 0, 4);
        btnRefresh.FlatStyle = FlatStyle.Flat;
        btnRefresh.FlatAppearance.BorderSize = 0;
        btnRefresh.UseVisualStyleBackColor = false;
        btnRefresh.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        btnRefresh.Cursor = Cursors.Hand;
        btnRefresh.MinimumSize = new Size(42, 0);
        btnRefresh.Click += async (_, _) => await RefreshComputersStatusAsync();

        btnAgentUpdate.Text = "⇧  Обновить агенты";
        btnAgentUpdate.Dock = DockStyle.Fill;
        btnAgentUpdate.Margin = new Padding(0, 4, 8, 4);
        btnAgentUpdate.FlatStyle = FlatStyle.Flat;
        btnAgentUpdate.FlatAppearance.BorderSize = 1;
        btnAgentUpdate.FlatAppearance.BorderColor = ThemeManager.BorderSubtle;
        btnAgentUpdate.UseVisualStyleBackColor = false;
        btnAgentUpdate.BackColor = ThemeManager.BgCard;
        btnAgentUpdate.ForeColor = ThemeManager.TextPrimary;
        btnAgentUpdate.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
        btnAgentUpdate.Cursor = Cursors.Hand;
        btnAgentUpdate.Click += async (_, _) => await CheckAgentUpdatesAsync();

        btnAgentInstall.Text = "↓  Установить Agent";
        btnAgentInstall.Dock = DockStyle.Fill;
        btnAgentInstall.Margin = new Padding(0, 4, 8, 4);
        btnAgentInstall.FlatStyle = FlatStyle.Flat;
        btnAgentInstall.FlatAppearance.BorderSize = 1;
        btnAgentInstall.FlatAppearance.BorderColor = ThemeManager.BorderSubtle;
        btnAgentInstall.UseVisualStyleBackColor = false;
        btnAgentInstall.BackColor = ThemeManager.BgCard;
        btnAgentInstall.ForeColor = ThemeManager.TextPrimary;
        btnAgentInstall.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
        btnAgentInstall.Cursor = Cursors.Hand;
        btnAgentInstall.Click += (_, _) => OpenManualAgentUpdateDialog();

        toolsPanel.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent }, 0, 0);
        toolsPanel.Controls.Add(btnAgentUpdate, 1, 0);
        toolsPanel.Controls.Add(btnAgentInstall, 2, 0);
        toolsPanel.Controls.Add(btnRefresh, 3, 0);
        toolbar.Controls.Add(heading, 0, 0);
        toolbar.Controls.Add(toolsPanel, 0, 1);

        root.SizeChanged += (_, _) => AdjustToolbarForWidth();

        // Stats cards — percent columns, last card has no right margin
        statsPanel.Dock = DockStyle.Top;
        statsPanel.Height = 112;
        statsPanel.Padding = new Padding(0, 4, 0, 12);
        statsPanel.BackColor = Color.Transparent;
        statsPanel.MinimumSize = new Size(0, 96);

        var statsGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        for (int i = 0; i < 4; i++)
            statsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
        statsGridRef = statsGrid;

        statsGrid.Controls.Add(CreateStatCard("ВСЕГО", "0", out lblTotal, out lblTotalCaption, StatKind.Neutral), 0, 0);
        statsGrid.Controls.Add(CreateStatCard("В СЕТИ", "0", out lblOnline, out lblOnlineCaption, StatKind.Success), 1, 0);
        statsGrid.Controls.Add(CreateStatCard("АГЕНТ", "0", out lblAgent, out lblAgentCaption, StatKind.Info), 2, 0);
        statsGrid.Controls.Add(CreateStatCard("НЕ В СЕТИ", "0", out lblOffline, out lblOfflineCaption, StatKind.Danger, isLast: true), 3, 0);
        statsPanel.Controls.Add(statsGrid);

        tableCard.Dock = DockStyle.Fill;
        tableCard.Padding = new Padding(16, 13, 16, 12);
        tableCard.Paint += (_, e) => PaintCard(tableCard, e.Graphics);

        tableHeader.Dock = DockStyle.Top;
        tableHeader.Height = 48;
        tableHeader.BackColor = Color.Transparent;

        var tableTitle = new Label
        {
            Text = "Рабочие места",
            Dock = DockStyle.Left,
            Width = 220,
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };

        cmbFilter.DropDownStyle = ComboBoxStyle.DropDownList;
        cmbFilter.Width = 175;
        cmbFilter.Dock = DockStyle.Right;
        cmbFilter.Margin = new Padding(0, 7, 0, 7);
        cmbFilter.Items.AddRange(new object[]
        {
            "Все компьютеры", "В сети", "Не в сети",
            "Агент доступен", "Агент недоступен"
        });
        cmbFilter.SelectedIndex = 0;
        cmbFilter.SelectedIndexChanged += (_, _) => ApplyGridFilter();

        tableHeader.Controls.Add(cmbFilter);
        tableHeader.Controls.Add(tableTitle);

        ConfigureGrid();

        actionBar.Dock = DockStyle.Bottom;
        actionBar.Height = 58;
        actionBar.Padding = new Padding(0, 10, 0, 0);
        actionBar.BackColor = Color.Transparent;

        lblSelected.Text = "Выберите компьютер для просмотра состояния";
        lblSelected.Dock = DockStyle.Fill;
        lblSelected.TextAlign = ContentAlignment.MiddleLeft;
        lblSelected.Font = new Font("Segoe UI", 8.5F);
        lblSelected.AutoEllipsis = true;

        btnUnlock.Text = "Снять блокировку";
        btnUnlock.Size = new Size(150, 36);
        btnUnlock.Dock = DockStyle.Right;
        btnUnlock.Enabled = false;
        btnUnlock.Click += async (_, _) => await RunQuickActionOnSelectedAsync(false);

        var actionGap = new Panel
        {
            Dock = DockStyle.Right,
            Width = 8,
            BackColor = Color.Transparent
        };

        btnLock.Text = "Заблокировать";
        btnLock.Size = new Size(145, 36);
        btnLock.Dock = DockStyle.Right;
        btnLock.Enabled = false;
        btnLock.Click += async (_, _) => await RunQuickActionOnSelectedAsync(true);

        actionBar.Controls.Add(lblSelected);

        progress.Dock = DockStyle.Bottom;
        progress.Height = 4;
        progress.Visible = false;
        progress.Style = ProgressBarStyle.Marquee;
        progress.MarqueeAnimationSpeed = 25;

        tableCard.Controls.Add(grid);
        tableCard.Controls.Add(actionBar);
        tableCard.Controls.Add(tableHeader);
        tableCard.Controls.Add(progress);

        root.Controls.Add(tableCard);
        root.Controls.Add(statsPanel);
        root.Controls.Add(toolbar);
    }

    private Control CreateStatCard(string caption, string value, out Label valueLabel, out Label captionLabel, StatKind kind, bool isLast = false)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = isLast ? new Padding(0) : new Padding(0, 0, 10, 0),
            Padding = new Padding(14, 10, 10, 8),
            MinimumSize = new Size(90, 0),
            Tag = kind,
        };
        card.Paint += (_, e) => ThemeManager.PaintCard(card, e.Graphics, 12);

        var accent = new Panel { Dock = DockStyle.Left, Width = 3, Margin = new Padding(0, 2, 10, 2), Tag = kind };
        accent.Paint += (_, e) =>
        {
            Color color = GetStatAccent(kind);
            using var brush = new SolidBrush(color);
            e.Graphics.FillRectangle(brush, 0, 0, accent.Width, accent.Height);
        };

        captionLabel = new Label
        {
            Text = caption,
            Dock = DockStyle.Top,
            Height = 20,
            Font = new Font("Segoe UI", 7.5F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
        valueLabel = new Label
        {
            Text = value,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 20F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
        card.Controls.Add(valueLabel);
        card.Controls.Add(captionLabel);
        card.Controls.Add(accent);
        return card;
    }

    private void AdjustToolbarForWidth()
    {
        if (toolsPanelRef == null || root.Width <= 0) return;

        int available = root.ClientSize.Width - Padding.Horizontal;
        if (available < 500)
        {
            toolsPanelRef.ColumnStyles[1].Width = 42;
            toolsPanelRef.ColumnStyles[2].Width = 42;
            toolsPanelRef.ColumnStyles[3].Width = 42;
            btnAgentUpdate.Text = "⇧";
            btnAgentInstall.Text = "↓";
            btnRefresh.Text = "↻";
        }
        else if (available < 680)
        {
            toolsPanelRef.ColumnStyles[1].Width = 42;
            toolsPanelRef.ColumnStyles[2].Width = 42;
            toolsPanelRef.ColumnStyles[3].Width = 125;
            btnAgentUpdate.Text = "⇧";
            btnAgentInstall.Text = "↓";
            btnRefresh.Text = "↻  Обновить";
        }
        else
        {
            toolsPanelRef.ColumnStyles[1].Width = 170;
            toolsPanelRef.ColumnStyles[2].Width = 190;
            toolsPanelRef.ColumnStyles[3].Width = 135;
            btnAgentUpdate.Text = "⇧  Обновить агенты";
            btnAgentInstall.Text = "↓  Установить Agent";
            btnRefresh.Text = "↻  Обновить";
        }
    }

    private Color GetStatAccent(StatKind kind) => kind switch
    {
        StatKind.Success => ThemeManager.AccentGreen,
        StatKind.Info => ThemeManager.AccentBlue,
        StatKind.Danger => ThemeManager.AccentRed,
        _ => ThemeManager.TextSecondary,
    };

    private enum StatKind { Neutral, Success, Info, Danger }

    private void ConfigureGrid()
    {
        grid.Dock = DockStyle.Fill;
        grid.BackgroundColor = ThemeManager.BgCard;
        grid.BorderStyle = BorderStyle.None;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.ReadOnly = true;
        grid.RowHeadersVisible = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.MultiSelect = false;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersHeight = 42;
        grid.RowTemplate.Height = 39;
        grid.Font = new Font("Segoe UI", 9F);
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        grid.SelectionChanged += (_, _) => UpdateSelectedComputer();

        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colNum", HeaderText = "№", FillWeight = 5, MinimumWidth = 42 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colName", HeaderText = "КОМПЬЮТЕР", FillWeight = 24, MinimumWidth = 130 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colIp", HeaderText = "IP-АДРЕС", FillWeight = 20, MinimumWidth = 115 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStatus", HeaderText = "СЕТЬ", FillWeight = 15, MinimumWidth = 100, Visible = false });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colPing", HeaderText = "ОТКЛИК", FillWeight = 10, MinimumWidth = 75, Visible = false });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colAgent", HeaderText = "АГЕНТ / ВЕРСИЯ", FillWeight = 26, MinimumWidth = 150 });
    }

    private void PaintCard(Control card, Graphics graphics) =>
        ThemeManager.PaintCard(card, graphics, 12);

    public void ApplyTheme()
    {
        BackColor = ThemeManager.BgMain;
        root.BackColor = ThemeManager.BgMain;
        statsPanel.BackColor = ThemeManager.BgMain;
        if (statsGridRef != null)
            statsGridRef.BackColor = ThemeManager.BgMain;
        tableCard.BackColor = ThemeManager.BgMain;
        tableHeader.BackColor = ThemeManager.BgCard;
        actionBar.BackColor = ThemeManager.BgCard;

        foreach (Control control in root.Controls)
            control.Invalidate();
        tableCard.Invalidate();
        statsPanel.Invalidate();

        if (statsPanel.Controls.Count > 0)
        {
            foreach (Control card in statsPanel.Controls[0].Controls)
            {
                card.BackColor = ThemeManager.BgCard;
                foreach (Control child in card.Controls)
                {
                    if (child is Label label)
                    {
                        bool isValue = label.Font.Size >= 15;
                        label.ForeColor = isValue && card.Tag is StatKind kind
                            ? GetStatAccent(kind)
                            : (isValue ? ThemeManager.TextPrimary : ThemeManager.TextSecondary);
                    }
                    else child.Invalidate();
                }
                card.Invalidate();
            }
        }

        foreach (Control control in tableHeader.Controls)
        {
            if (control is Label label) label.ForeColor = ThemeManager.TextPrimary;
        }
        lblScanState.ForeColor = ThemeManager.TextSecondary;
        lblSelected.ForeColor = ThemeManager.TextSecondary;

        cmbFilter.BackColor = ThemeManager.BgInput;
        cmbFilter.ForeColor = ThemeManager.TextPrimary;

        ThemeManager.StyleButton(btnRefresh, ThemeManager.AccentBlue, Color.White);
        ThemeManager.StyleButton(btnLock, ThemeManager.AccentRed, Color.White);
        btnAgentInstall.BackColor = ThemeManager.BgCard;
        btnAgentInstall.ForeColor = ThemeManager.TextPrimary;
        btnAgentInstall.FlatAppearance.BorderColor = ThemeManager.BorderSubtle;
        btnAgentInstall.FlatAppearance.MouseOverBackColor = ThemeManager.BgHover;
        ThemeManager.StyleButton(btnUnlock, ThemeManager.AccentGreen, Color.White);
        btnAgentUpdate.BackColor = ThemeManager.BgCard;
        btnAgentUpdate.ForeColor = ThemeManager.TextPrimary;
        btnAgentUpdate.FlatAppearance.BorderColor = ThemeManager.BorderSubtle;
        btnAgentUpdate.FlatAppearance.MouseOverBackColor = ThemeManager.BgHover;

        ThemeManager.StyleDataGridView(grid);
        grid.ColumnHeadersDefaultCellStyle.BackColor = ThemeManager.BgHeader;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = ThemeManager.TextSecondary;
    }

    public async Task OnClassroomChangedAsync()
    {
        await RefreshComputersStatusAsync();
    }

    private async Task RefreshComputersStatusAsync()
    {
        if (isScanning) return;
        var classroom = ConfigService.GetSelectedClassroom();
        if (classroom == null)
        {
            grid.Rows.Clear();
            SetStats(0, 0, 0, 0);
            lblScanState.Text = "Кабинет не выбран";
            return;
        }

        isScanning = true;
        SetBusyState(true);
        grid.Rows.Clear();
        SetStats(classroom.Computers.Count, 0, 0, classroom.Computers.Count);

        for (int i = 0; i < classroom.Computers.Count; i++)
        {
            var pc = classroom.Computers[i];
            int rowIndex = grid.Rows.Add(i + 1, pc.DisplayName, pc.IpAddress, "Проверка…", "—", "Ожидание…");
            grid.Rows[rowIndex].Tag = pc;
        }

        lblScanState.Text = $"Проверяем {classroom.Computers.Count} компьютеров…";
        var started = DateTime.Now;

        try
        {
            string? latestAgentVersion = await AgentHttpClient.GetLatestVersionAsync();
            var tasks = classroom.Computers.Select(async (pc, index) =>
            {
                string target = !string.IsNullOrWhiteSpace(pc.IpAddress) ? pc.IpAddress : pc.HostName;
                var pingResult = await PingHostAsync(pc.HostName, pc.IpAddress);
                var agentTimer = System.Diagnostics.Stopwatch.StartNew();
                var agentResult = await AgentHttpClient.GetVersionAsync(target, AgentHttpClient.DefaultPort, 1800);
                ComputerAvailabilityService.SetStatus(pc, agentResult.Ok,
                    agentResult.Ok ? "Агент отвечает" : agentResult.Message);
                agentTimer.Stop();
                long agentResponseMs = agentResult.Ok ? agentTimer.ElapsedMilliseconds : 0;
                bool isOnline = pingResult.online || agentResult.Ok;
                bool updateAvailable = agentResult.Ok && Version.TryParse(agentResult.Version, out var installedVersion)
                    && Version.TryParse(latestAgentVersion, out var latestVersion) && installedVersion < latestVersion;
                return (index, isOnline, pingResult.ms, agentResult.Ok, agentResult.Version, agentResult.Message, updateAvailable, agentResponseMs);
            }).ToList();

            var results = await Task.WhenAll(tasks);
            int onlineCount = 0;
            int agentCount = 0;

            foreach (var result in results)
            {
                if (result.isOnline) onlineCount++;
                if (result.Ok) agentCount++;

                var row = grid.Rows[result.index];
                row.Cells["colStatus"].Value = result.isOnline ? "● В сети" : "○ Не в сети";
                row.Cells["colStatus"].Style.ForeColor = result.isOnline ? ThemeManager.AccentGreen : ThemeManager.AccentRed;
                row.Cells["colStatus"].Style.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
                row.Cells["colPing"].Value = result.ms > 0 ? $"{result.ms} мс" : "—";

                row.Cells["colAgent"].Value = result.Ok
                    ? (result.updateAvailable
                        ? $"Отклик {result.agentResponseMs} мс · версия {result.Version} · обновить до {latestAgentVersion}"
                        : $"Отклик {result.agentResponseMs} мс · версия {result.Version}")
                    : (result.isOnline ? "Агент не отвечает" : "Компьютер недоступен");
                row.Cells["colAgent"].Style.ForeColor = result.Ok
                    ? (result.updateAvailable ? ThemeManager.AccentAmber : ThemeManager.AccentGreen)
                    : (result.isOnline ? ThemeManager.AccentAmber : ThemeManager.TextSecondary);
            }

            SetStats(classroom.Computers.Count, onlineCount, agentCount, classroom.Computers.Count - onlineCount);
            lblScanState.Text = $"Последняя проверка: {DateTime.Now:HH:mm:ss} · {Math.Max(1, (int)(DateTime.Now - started).TotalSeconds)} сек.";
            ApplyGridFilter();
        }
        catch (Exception ex)
        {
            lblScanState.Text = "Не удалось завершить проверку сети";
            MessageBox.Show($"Ошибка проверки состояния компьютеров:\n\n{ex.Message}", "Мониторинг сети", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            isScanning = false;
            SetBusyState(false);
            UpdateSelectedComputer();
        }
    }

    private void OpenManualAgentUpdateDialog()
    {
        var classroom = ConfigService.GetSelectedClassroom();
        if (classroom == null || classroom.Computers.Count == 0)
        {
            MessageBox.Show(this, "В выбранном кабинете нет компьютеров.", "Установка Agent",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dialog = new AgentUpdateDialog(classroom.Computers);
        dialog.ShowDialog(this);
    }

    private async Task CheckAgentUpdatesAsync()
    {
        if (isCheckingAgentUpdates || isScanning || isRunningAction)
            return;

        var classroom = ConfigService.GetSelectedClassroom();
        if (classroom == null || classroom.Computers.Count == 0)
        {
            MessageBox.Show(this, "В выбранном кабинете нет компьютеров.", "Обновление агентов",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        // Используем уже загруженные на странице версии: отправляем запрос только агентам,
        // для которых отображается доступное обновление.
        var outdatedComputers = grid.Rows
            .Cast<DataGridViewRow>()
            .Where(row => row.Tag is ComputerEntry &&
                (Convert.ToString(row.Cells["colAgent"].Value) ?? "")
                    .Contains("обновить до", StringComparison.OrdinalIgnoreCase))
            .Select(row => (ComputerEntry)row.Tag!)
            .ToList();

        if (outdatedComputers.Count == 0)
        {
            MessageBox.Show(this,
                "По данным текущей страницы обновление ни одному доступному агенту не требуется. Сначала обновите состояние компьютеров.",
                "Обновление агентов", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        isCheckingAgentUpdates = true;
        btnAgentUpdate.Enabled = false;
        btnAgentUpdate.Text = "Проверка…";
        int accepted = 0;
        int failed = 0;

        try
        {
            for (int i = 0; i < outdatedComputers.Count; i++)
            {
                var pc = outdatedComputers[i];
                string target = string.IsNullOrWhiteSpace(pc.IpAddress) ? pc.HostName : pc.IpAddress;
                lblScanState.Text = $"Проверка обновлений: {i + 1} из {outdatedComputers.Count} · {pc.DisplayName}";

                try
                {
                    var result = await AgentHttpClient.SendCommandAsync(target, "Agent.CheckForUpdate");
                    if (!result.Ok && result.Message.Contains("Неизвестная команда", StringComparison.OrdinalIgnoreCase))
                    {
                        var manifest = await ReadLatestManifestAsync();
                        if (manifest is null || !manifest.Enabled ||
                            !Version.TryParse(manifest.Version, out _) ||
                            string.IsNullOrWhiteSpace(manifest.DownloadUrl) ||
                            string.IsNullOrWhiteSpace(manifest.Sha256))
                        {
                            failed++;
                            continue;
                        }

                        var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                        {
                            ["version"] = manifest.Version,
                            ["downloadUrl"] = manifest.DownloadUrl,
                            ["sha256"] = manifest.Sha256
                        };
                        result = await AgentHttpClient.SendCommandWithParametersAsync(target, "Agent.Update", parameters);
                    }

                    if (result.Ok) accepted++;
                    else failed++;
                }
                catch
                {
                    failed++;
                }

                if (i < outdatedComputers.Count - 1)
                    await Task.Delay(Random.Shared.Next(1000, 2001));
            }

            lblScanState.Text = $"Проверка обновлений завершена · обработано {outdatedComputers.Count} устаревших агентов";
            MessageBox.Show(this,
                $"Запросы отправлены только агентам с устаревшей версией.\nУстаревших: {outdatedComputers.Count}. Принято: {accepted}. Ошибок: {failed}.",
                "Проверка обновлений завершена",
                MessageBoxButtons.OK,
                failed == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        finally
        {
            isCheckingAgentUpdates = false;
            btnAgentUpdate.Enabled = true;
            AdjustToolbarForWidth();
        }
    }

    private static async Task<LatestAgentManifest?> ReadLatestManifestAsync()
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        using var response = await http.GetAsync(
            "https://raw.githubusercontent.com/prygy/ClassroomControlCenter/main/updates/agent/latest.json");
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        return await JsonSerializer.DeserializeAsync<LatestAgentManifest>(
            stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
    }

    private void SetStats(int total, int online, int agent, int offline)
    {
        lblTotal.Text = total.ToString();
        lblOnline.Text = online.ToString();
        lblAgent.Text = agent.ToString();
        lblOffline.Text = offline.ToString();
    }

    private void SetBusyState(bool busy)
    {
        btnRefresh.Enabled = !busy;
        btnRefresh.Text = busy ? "Проверка сети…" : "↻  Обновить сеть";
        progress.Visible = busy;
        if (busy)
        {
            btnLock.Enabled = false;
            btnUnlock.Enabled = false;
        }
    }

    private void ApplyGridFilter()
    {
        string filter = cmbFilter.SelectedItem?.ToString() ?? "Все компьютеры";

        foreach (DataGridViewRow row in grid.Rows)
        {
            string status = Convert.ToString(row.Cells["colStatus"].Value) ?? "";
            string agent = Convert.ToString(row.Cells["colAgent"].Value) ?? "";

            bool matchesFilter = filter switch
            {
                "В сети" => status.StartsWith("● В сети", StringComparison.OrdinalIgnoreCase),
                "Не в сети" => status.StartsWith("○ Не в сети", StringComparison.OrdinalIgnoreCase),
                "Агент доступен" => agent.Contains("Доступен", StringComparison.OrdinalIgnoreCase),
                "Агент недоступен" => !agent.Contains("Доступен", StringComparison.OrdinalIgnoreCase),
                _ => true,
            };
            row.Visible = matchesFilter;
        }

        if (grid.Rows.Count > 0)
        {
            for (int i = 0; i < grid.Rows.Count; i++)
            {
                if (grid.Rows[i].Visible)
                {
                    try { grid.FirstDisplayedScrollingRowIndex = i; } catch { }
                    break;
                }
            }
        }
    }

    private void UpdateSelectedComputer()
    {
        if (grid.CurrentRow?.Tag is ComputerEntry pc)
        {
            lblSelected.Text = $"Выбран: {pc.DisplayName}  ·  {pc.IpAddress}";
            bool canRun = !isScanning && !isRunningAction && !isCheckingAgentUpdates;
            btnLock.Enabled = canRun;
            btnUnlock.Enabled = canRun;
        }
        else
        {
            lblSelected.Text = "Выберите компьютер, чтобы выполнить быстрое действие";
            btnLock.Enabled = false;
            btnUnlock.Enabled = false;
        }
    }

    private async Task RunQuickActionOnSelectedAsync(bool lockPersonalization)
    {
        if (isRunningAction || isScanning || isCheckingAgentUpdates || grid.CurrentRow?.Tag is not ComputerEntry pc)
            return;

        string target = !string.IsNullOrWhiteSpace(pc.IpAddress) ? pc.IpAddress : pc.HostName;
        string commandName = lockPersonalization
            ? "Personalization.Block"
            : "Personalization.Unblock";

        isRunningAction = true;
        UpdateSelectedComputer();
        lblSelected.Text = $"Выполняется на {pc.DisplayName}…";

        try
        {
            var result = await ComputerAvailabilityService.SendCommandIfOnlineAsync(pc, commandName);

            if (result.Ok)
            {
                lblSelected.Text = $"Готово: {pc.DisplayName} · персонализация {(lockPersonalization ? "заблокирована" : "разблокирована")}";
            }
            else
            {
                lblSelected.Text = $"Ошибка выполнения на {pc.DisplayName}";
                MessageBox.Show($"Агент на {pc.DisplayName} ({target}) вернул ошибку:\n\n{result.Message}",
                    "Ошибка ClassroomAgent", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        catch (Exception ex)
        {
            lblSelected.Text = $"Ошибка выполнения на {pc.DisplayName}";
            MessageBox.Show($"Не удалось связаться с агентом на {pc.DisplayName}:\n\n{ex.Message}",
                "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            isRunningAction = false;
            UpdateSelectedComputer();
        }
    }

    private async Task<(bool online, long ms)> PingHostAsync(string host, string ip)
    {
        string target = !string.IsNullOrWhiteSpace(ip) ? ip : host;
        if (string.IsNullOrWhiteSpace(target)) return (false, 0);
        try
        {
            using var ping = new Ping();
            PingReply reply = await ping.SendPingAsync(target, 500);
            return reply.Status == IPStatus.Success ? (true, reply.RoundtripTime) : (false, 0);
        }
        catch
        {
            return (false, 0);
        }
    }

    private async Task<bool> CheckTcpPortAsync(string host, int port, int timeoutMs)
    {
        try
        {
            using var client = new System.Net.Sockets.TcpClient();
            Task connectTask = client.ConnectAsync(host, port);
            Task completed = await Task.WhenAny(connectTask, Task.Delay(timeoutMs));
            if (completed != connectTask) return false;
            await connectTask;
            return client.Connected;
        }
        catch
        {
            return false;
        }
    }
}
