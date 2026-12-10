namespace test1;

/// <summary>
/// Модуль управления доступом к папкам групп на сервере.
/// Полностью адаптивная вёрстка на TableLayoutPanel — карточки растягиваются
/// вместе с окном, пустого пространства справа/снизу больше нет.
/// </summary>
public class ServerFoldersModuleControl : UserControl, IAdminModule
{
    public string ModuleTitle => "Доступ к папкам групп на сервере";
    public string ModuleSubtitle => $"Сетевой каталог: {GetCurrentBaseSharePath()}";

    public class FolderItem
    {
        public string RawFolderName { get; set; } = "";
        public string TimeText { get; set; } = "";
        public string DayCode { get; set; } = "";
        public string DayNameFull { get; set; } = "";
        public bool? HasEveryoneAccess { get; set; } = null;

        public override string ToString()
        {
            if (!string.IsNullOrEmpty(TimeText))
                return $"{DayCode}  {TimeText.Replace(" ", ":")}";
            return RawFolderName;
        }
    }

    // UI
    private TableLayoutPanel rootLayout = null!;
    private Panel cardDays = null!, cardSchedule = null!, cardActions = null!, cardBottom = null!;
    private ListBox listBoxDays = null!, listBoxSchedule = null!;
    private Label lblDaysTitle = null!, lblScheduleTitle = null!, lblActionTitle = null!, lblSummaryHeader = null!;
    private Panel pnlStatusBadge = null!;
    private Label lblStatusTitle = null!, lblStatusValue = null!;
    private Button btnUnlock = null!, btnLock = null!;
    private Panel tileTotal = null!, tileUnlocked = null!, tileLocked = null!;
    private Label lblTileTotalTitle = null!, lblStatTotalNum = null!;
    private Label lblTileUnlockedTitle = null!, lblStatUnlockedNum = null!;
    private Label lblTileLockedTitle = null!, lblStatLockedNum = null!;
    private Button btnUnlockAll = null!, btnLockAll = null!;
    private ProgressBar progressBarBulk = null!;
    private Label lblProgressStatus = null!;

    // Data
    private Dictionary<string, List<FolderItem>> scheduleData = new();
    private bool isUpdatingSelection = false;
    private bool isBusy = false;

    public ServerFoldersModuleControl()
    {
        DoubleBuffered = true;
        BuildAdaptiveUI();
    }

    private string GetCurrentBaseSharePath()
    {
        var current = ConfigService.GetSelectedClassroom();
        if (current == null) return ConfigService.Current.ServerRootPath;
        if (!string.IsNullOrWhiteSpace(current.ServerPath)) return current.ServerPath;
        if (string.IsNullOrWhiteSpace(current.ServerFolderName)) return ConfigService.Current.ServerRootPath;
        return Path.Combine(ConfigService.Current.ServerRootPath.TrimEnd('\\'), current.ServerFolderName.Trim('\\'));
    }

    // =========================================================================
    // ADAPTIVE UI
    // =========================================================================

    private void BuildAdaptiveUI()
    {
        SuspendLayout();
        BackColor = ThemeManager.BgMain;
        Padding = new Padding(14);
        MinimumSize = new Size(780, 520);

        // Корневой layout: 2 строки (верхние 3 карточки + нижняя сводка)
        rootLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 58F));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 42F));
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        // ---- Верхний ряд: 3 карточки ----
        var topRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22F));   // Дни
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43F));   // Группы
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35F));   // Статус + кнопки
        topRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        cardDays = CreateCard();
        cardDays.Margin = new Padding(0, 0, 8, 8);
        BuildDaysCard(cardDays);
        topRow.Controls.Add(cardDays, 0, 0);

        cardSchedule = CreateCard();
        cardSchedule.Margin = new Padding(4, 0, 8, 8);
        BuildScheduleCard(cardSchedule);
        topRow.Controls.Add(cardSchedule, 1, 0);

        cardActions = CreateCard();
        cardActions.Margin = new Padding(4, 0, 0, 8);
        BuildActionsCard(cardActions);
        topRow.Controls.Add(cardActions, 2, 0);

        rootLayout.Controls.Add(topRow, 0, 0);

        // ---- Нижняя карточка: сводка + массовые действия ----
        cardBottom = CreateCard();
        cardBottom.Margin = new Padding(0, 4, 0, 0);
        BuildBottomCard(cardBottom);
        rootLayout.Controls.Add(cardBottom, 0, 1);

        Controls.Add(rootLayout);
        ResumeLayout(true);
    }

    private Panel CreateCard()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeManager.BgCard,
            Padding = new Padding(12)
        };
        panel.Paint += (_, e) => ThemeManager.PaintCard(panel, e.Graphics, 10);
        return panel;
    }

    private void BuildDaysCard(Panel parent)
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = new Padding(4)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        lblDaysTitle = new Label
        {
            Text = "ДЕНЬ НЕДЕЛИ",
            Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = ThemeManager.TextSecondary
        };
        layout.Controls.Add(lblDaysTitle, 0, 0);

        listBoxDays = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            Font = new Font("Segoe UI", 10F),
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 34,
            IntegralHeight = false
        };
        string[] orderedDays = { "Понедельник", "Вторник", "Среда", "Четверг", "Пятница", "Суббота", "Воскресенье" };
        listBoxDays.Items.AddRange(orderedDays);
        listBoxDays.DrawItem += ListBoxDays_DrawItem;
        listBoxDays.SelectedIndexChanged += ListBoxDays_SelectedIndexChanged;
        layout.Controls.Add(listBoxDays, 0, 1);

        parent.Controls.Add(layout);
    }

    private void BuildScheduleCard(Panel parent)
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = new Padding(4)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        lblScheduleTitle = new Label
        {
            Text = "ГРУППЫ ПО РАСПИСАНИЮ",
            Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = ThemeManager.TextSecondary
        };
        layout.Controls.Add(lblScheduleTitle, 0, 0);

        listBoxSchedule = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 40,
            IntegralHeight = false
        };
        listBoxSchedule.DrawItem += ListBoxSchedule_DrawItem;
        listBoxSchedule.SelectedIndexChanged += ListBoxSchedule_SelectedIndexChanged;
        layout.Controls.Add(listBoxSchedule, 0, 1);

        parent.Controls.Add(layout);
    }

    private void BuildActionsCard(Panel parent)
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = new Padding(4)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 45F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52F));

        lblActionTitle = new Label
        {
            Text = "ТЕКУЩИЙ СТАТУС",
            Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = ThemeManager.TextSecondary
        };
        layout.Controls.Add(lblActionTitle, 0, 0);

        pnlStatusBadge = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 8),
            Padding = new Padding(12, 10, 12, 10)
        };
        pnlStatusBadge.Paint += (s, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            ThemeManager.DrawRoundedBox(
                e.Graphics,
                new Rectangle(0, 0, pnlStatusBadge.Width - 1, pnlStatusBadge.Height - 1),
                8,
                pnlStatusBadge.BackColor,
                ThemeManager.BorderSubtle);
        };

        var badgeLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent
        };
        badgeLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20F));
        badgeLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        lblStatusTitle = new Label
        {
            Text = "Группа 'Все' (Everyone):",
            Font = new Font("Segoe UI", 8.5F),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        lblStatusValue = new Label
        {
            Text = "Выберите папку",
            Font = new Font("Segoe UI", 11F, FontStyle.Bold),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        badgeLayout.Controls.Add(lblStatusTitle, 0, 0);
        badgeLayout.Controls.Add(lblStatusValue, 0, 1);
        pnlStatusBadge.Controls.Add(badgeLayout);
        layout.Controls.Add(pnlStatusBadge, 0, 1);

        btnUnlock = ThemeManager.CreateActionButton("🔓  Открыть доступ", Point.Empty, Size.Empty);
        btnUnlock.Dock = DockStyle.Fill;
        btnUnlock.Margin = new Padding(0, 0, 0, 6);
        btnUnlock.Enabled = false;
        btnUnlock.Click += BtnUnlock_Click;
        layout.Controls.Add(btnUnlock, 0, 2);

        btnLock = ThemeManager.CreateActionButton("🔒  Заблокировать", Point.Empty, Size.Empty);
        btnLock.Dock = DockStyle.Fill;
        btnLock.Margin = new Padding(0, 0, 0, 0);
        btnLock.Enabled = false;
        btnLock.Click += BtnLock_Click;
        layout.Controls.Add(btnLock, 0, 3);

        parent.Controls.Add(layout);
    }

    private void BuildBottomCard(Panel parent)
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = new Padding(8, 6, 8, 6)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 55F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));

        lblSummaryHeader = new Label
        {
            Text = "ОБЩАЯ СВОДКА И МАССОВЫЕ ДЕЙСТВИЯ",
            Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = ThemeManager.TextSecondary
        };
        layout.Controls.Add(lblSummaryHeader, 0, 0);

        var tilesRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 4, 0, 8)
        };
        tilesRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        tilesRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        tilesRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34F));
        tilesRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        CreateStatTile(tilesRow, 0, "ВСЕГО ПАПОК", out tileTotal, out lblTileTotalTitle, out lblStatTotalNum);
        CreateStatTile(tilesRow, 1, "ОТКРЫТ ДОСТУП", out tileUnlocked, out lblTileUnlockedTitle, out lblStatUnlockedNum);
        CreateStatTile(tilesRow, 2, "ЗАБЛОКИРОВАНО", out tileLocked, out lblTileLockedTitle, out lblStatLockedNum);

        layout.Controls.Add(tilesRow, 0, 1);

        var buttonsRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 4)
        };
        buttonsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        buttonsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        buttonsRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        btnUnlockAll = ThemeManager.CreateActionButton("🔓  Разблокировать ВСЕ папки кабинета", Point.Empty, Size.Empty);
        btnUnlockAll.Dock = DockStyle.Fill;
        btnUnlockAll.Margin = new Padding(0, 0, 6, 0);
        btnUnlockAll.Click += async (s, e) =>
        {
            var current = ConfigService.GetSelectedClassroom();
            if (current == null) return;
            if (MessageBox.Show($"Открыть доступ КО ВСЕМ папкам расписания для «{current.Name}»?", "Массовое открытие", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            await RunBulkActionAsync(unlock: true);
        };
        buttonsRow.Controls.Add(btnUnlockAll, 0, 0);

        btnLockAll = ThemeManager.CreateActionButton("🔒  Заблокировать ВСЕ папки кабинета", Point.Empty, Size.Empty);
        btnLockAll.Dock = DockStyle.Fill;
        btnLockAll.Margin = new Padding(6, 0, 0, 0);
        btnLockAll.Click += async (s, e) =>
        {
            var current = ConfigService.GetSelectedClassroom();
            if (current == null) return;
            if (MessageBox.Show($"Заблокировать ДОСТУП КО ВСЕМ папкам расписания для «{current.Name}»?", "Массовая блокировка", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;
            await RunBulkActionAsync(unlock: false);
        };
        buttonsRow.Controls.Add(btnLockAll, 1, 0);

        layout.Controls.Add(buttonsRow, 0, 2);

        var progressRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent
        };
        progressRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55F));
        progressRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45F));
        progressRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        lblProgressStatus = new Label
        {
            Text = "",
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Visible = false
        };
        progressRow.Controls.Add(lblProgressStatus, 0, 0);

        progressBarBulk = new ProgressBar
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(8, 6, 0, 6),
            Visible = false
        };
        progressRow.Controls.Add(progressBarBulk, 1, 0);

        layout.Controls.Add(progressRow, 0, 3);
        parent.Controls.Add(layout);
    }

    private void CreateStatTile(TableLayoutPanel parent, int col, string title,
        out Panel tile, out Label lblTitle, out Label lblValue)
    {
        // Локальная переменная нужна, чтобы лямбда не захватывала out-параметр (CS1628)
        var localTile = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(col == 0 ? 0 : 4, 0, col == 2 ? 0 : 4, 0),
            Padding = new Padding(12, 8, 12, 8)
        };
        localTile.Paint += (s, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            ThemeManager.DrawRoundedBox(
                e.Graphics,
                new Rectangle(0, 0, localTile.Width - 1, localTile.Height - 1),
                8,
                localTile.BackColor,
                ThemeManager.BorderSubtle);
        };

        var inner = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent
        };
        inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 18F));
        inner.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        lblTitle = new Label
        {
            Text = title,
            Font = new Font("Segoe UI", 7.5F, FontStyle.Bold),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        lblValue = new Label
        {
            Text = "0",
            Font = new Font("Segoe UI", 18F, FontStyle.Bold),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        inner.Controls.Add(lblTitle, 0, 0);
        inner.Controls.Add(lblValue, 0, 1);
        localTile.Controls.Add(inner);
        parent.Controls.Add(localTile, col, 0);
        tile = localTile;
    }

    // =========================================================================
    // THEME
    // =========================================================================

    public void ApplyTheme()
    {
        BackColor = ThemeManager.BgMain;

        foreach (var c in new[] { cardDays, cardSchedule, cardActions, cardBottom })
        {
            c.BackColor = ThemeManager.BgCard;
            c.Invalidate();
        }

        lblDaysTitle.ForeColor = ThemeManager.TextSecondary;
        lblScheduleTitle.ForeColor = ThemeManager.TextSecondary;
        lblActionTitle.ForeColor = ThemeManager.TextSecondary;
        lblSummaryHeader.ForeColor = ThemeManager.TextSecondary;
        lblProgressStatus.ForeColor = ThemeManager.AccentBlue;

        listBoxDays.BackColor = ThemeManager.BgCard;
        listBoxDays.ForeColor = ThemeManager.TextPrimary;
        listBoxDays.Invalidate();

        listBoxSchedule.BackColor = ThemeManager.BgCard;
        listBoxSchedule.Invalidate();

        tileTotal.BackColor = ThemeManager.BgMain;
        lblTileTotalTitle.ForeColor = ThemeManager.TextSecondary;
        lblStatTotalNum.ForeColor = ThemeManager.TextPrimary;

        tileUnlocked.BackColor = ThemeManager.AccentGreenBg;
        lblTileUnlockedTitle.ForeColor = ThemeManager.AccentGreenText;
        lblStatUnlockedNum.ForeColor = ThemeManager.AccentGreenText;

        tileLocked.BackColor = ThemeManager.AccentRedBg;
        lblTileLockedTitle.ForeColor = ThemeManager.AccentRedText;
        lblStatLockedNum.ForeColor = ThemeManager.AccentRedText;

        ThemeManager.StyleButton(btnUnlock, ThemeManager.AccentGreen, Color.White);
        ThemeManager.StyleButton(btnLock, ThemeManager.AccentRed, Color.White);
        ThemeManager.StyleButton(btnUnlockAll, ThemeManager.AccentGreenBg, ThemeManager.AccentGreenText);
        ThemeManager.StyleButton(btnLockAll, ThemeManager.AccentRedBg, ThemeManager.AccentRedText);

        UpdateFolderStatus();
    }

    // =========================================================================
    // DATA / LOGIC
    // =========================================================================

    public async Task OnClassroomChangedAsync()
    {
        var current = ConfigService.GetSelectedClassroom();
        SetBusyState(true, "Сканирование папок кабинета на сервере...", 0);

        if (current != null)
        {
            try
            {
                string basePath = GetCurrentBaseSharePath();
                var scannedGroups = await Task.Run(() => ScanGroupFolders(basePath));
                current.ServerGroups = scannedGroups;
                ConfigService.Save();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Не удалось прочитать папки кабинета с сервера:\n{ex.Message}",
                    "Ошибка сканирования",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        BuildScheduleFromClassroom(current);
        await UpdateSummaryStatsAsync();
        SetBusyState(false);

        int prevDayIndex = listBoxDays.SelectedIndex >= 0 ? listBoxDays.SelectedIndex : 0;
        listBoxDays.SelectedIndex = -1;
        if (listBoxDays.Items.Count > 0)
            listBoxDays.SelectedIndex = Math.Min(prevDayIndex, listBoxDays.Items.Count - 1);
    }

    private static List<string> ScanGroupFolders(string basePath)
    {
        var found = new List<string>();
        if (string.IsNullOrWhiteSpace(basePath) || !Directory.Exists(basePath))
            return found;

        string[] days =
        {
            "Понедельник", "Вторник", "Среда", "Четверг",
            "Пятница", "Суббота", "Воскресенье"
        };

        foreach (string dayName in days)
        {
            string dayPath = Path.Combine(basePath, dayName);
            if (!Directory.Exists(dayPath))
                continue;

            foreach (string groupPath in Directory.GetDirectories(dayPath, "*", SearchOption.TopDirectoryOnly))
            {
                string folderName = Path.GetFileName(groupPath);
                if (!string.IsNullOrWhiteSpace(folderName) &&
                    !found.Contains(folderName, StringComparer.OrdinalIgnoreCase))
                    found.Add(folderName);
            }
        }

        return found;
    }

    private void BuildScheduleFromClassroom(ClassroomConfig? classroom)
    {
        scheduleData = new Dictionary<string, List<FolderItem>>();
        string[] allDays = { "ПН", "ВТ", "СР", "ЧТ", "ПТ", "СБ", "ВС" };
        foreach (var day in allDays) scheduleData[day] = new List<FolderItem>();

        if (classroom?.ServerGroups == null) return;

        foreach (var raw in classroom.ServerGroups)
        {
            string trimmed = raw.Trim();
            if (trimmed.Length < 2) continue;

            string dayCode = trimmed.Substring(0, 2).ToUpper();
            string timeStr = trimmed.Length > 3 ? trimmed.Substring(3).Trim() : "";
            string dayFull = GetFullDayName(dayCode);

            if (scheduleData.ContainsKey(dayCode))
            {
                scheduleData[dayCode].Add(new FolderItem
                {
                    RawFolderName = trimmed,
                    TimeText = timeStr,
                    DayCode = dayCode,
                    DayNameFull = dayFull
                });
            }
        }

        // Сохраняем исходную сортировку расписания по времени.
        foreach (var day in allDays)
        {
            scheduleData[day] = scheduleData[day]
                .OrderBy(x => TimeSpan.TryParse(x.TimeText.Replace(" ", ":"), out TimeSpan ts) ? ts : TimeSpan.MaxValue)
                .ThenBy(x => x.RawFolderName)
                .ToList();
        }
    }

    private void ListBoxDays_DrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        e.DrawBackground();
        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        Color bg = selected ? ThemeManager.SelectBg : ThemeManager.BgCard;
        Color fg = selected ? ThemeManager.AccentBlue : ThemeManager.TextPrimary;

        using var bgBrush = new SolidBrush(bg);
        e.Graphics.FillRectangle(bgBrush, e.Bounds);

        string text = listBoxDays.Items[e.Index]?.ToString() ?? "";
        using var textBrush = new SolidBrush(fg);
        var sf = new StringFormat { LineAlignment = StringAlignment.Center };
        e.Graphics.DrawString(text, e.Font ?? Font, textBrush, new Rectangle(e.Bounds.X + 10, e.Bounds.Y, e.Bounds.Width - 12, e.Bounds.Height), sf);
    }

    private void ListBoxSchedule_DrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= listBoxSchedule.Items.Count) return;
        e.DrawBackground();

        var item = listBoxSchedule.Items[e.Index] as FolderItem;
        if (item == null) return;

        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        Color bg = selected ? ThemeManager.SelectBg : ThemeManager.BgCard;
        using var bgBrush = new SolidBrush(bg);
        e.Graphics.FillRectangle(bgBrush, e.Bounds);

        string title = string.IsNullOrEmpty(item.TimeText) ? item.RawFolderName : item.TimeText.Replace(" ", ":");
        using var titleBrush = new SolidBrush(ThemeManager.TextPrimary);
        e.Graphics.DrawString(title, new Font("Segoe UI", 10F, FontStyle.Bold), titleBrush, e.Bounds.X + 10, e.Bounds.Y + 6);

        string badgeText;
        Color badgeBg, badgeFg;
        if (item.HasEveryoneAccess == true)
        {
            badgeText = "ОТКРЫТО";
            badgeBg = ThemeManager.AccentGreenBg;
            badgeFg = ThemeManager.AccentGreenText;
        }
        else if (item.HasEveryoneAccess == false)
        {
            badgeText = "ЗАКРЫТО";
            badgeBg = ThemeManager.AccentRedBg;
            badgeFg = ThemeManager.AccentRedText;
        }
        else
        {
            badgeText = "—";
            badgeBg = ThemeManager.BgMain;
            badgeFg = ThemeManager.TextSecondary;
        }

        var badgeRect = new Rectangle(e.Bounds.Right - 78, e.Bounds.Y + 10, 68, 20);
        using var badgeBrush = new SolidBrush(badgeBg);
        using var badgeTextBrush = new SolidBrush(badgeFg);
        using var badgeFont = new Font("Segoe UI", 7.5F, FontStyle.Bold);
        e.Graphics.FillRectangle(badgeBrush, badgeRect);
        var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        e.Graphics.DrawString(badgeText, badgeFont, badgeTextBrush, badgeRect, sf);
    }

    private string GetGroupFolderPath(FolderItem item)
    {
        return Path.Combine(GetCurrentBaseSharePath(), item.DayNameFull, item.RawFolderName);
    }

    private void ListBoxDays_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (listBoxDays.SelectedItem == null) return;
        string dayCode = GetDayCode(listBoxDays.SelectedItem.ToString() ?? "");
        listBoxSchedule.Items.Clear();

        if (scheduleData != null && scheduleData.TryGetValue(dayCode, out var items))
        {
            foreach (var item in items)
            {
                string folderPath = GetGroupFolderPath(item);
                if (Directory.Exists(folderPath))
                {
                    try { item.HasEveryoneAccess = CheckEveryonePermissions(folderPath); }
                    catch { item.HasEveryoneAccess = false; }
                    listBoxSchedule.Items.Add(item);
                }
            }
        }

        SetStatusBadge("Выберите папку", ThemeManager.BgMain, ThemeManager.TextPrimary);
        btnUnlock.Enabled = false;
        btnLock.Enabled = false;
    }

    private void ListBoxSchedule_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (isUpdatingSelection) return;
        UpdateFolderStatus();
    }

    private void SetStatusBadge(string statusText, Color backColor, Color foreColor)
    {
        pnlStatusBadge.BackColor = backColor;
        lblStatusValue.Text = statusText;
        lblStatusValue.ForeColor = foreColor;
        lblStatusTitle.ForeColor = foreColor == ThemeManager.TextPrimary ? ThemeManager.TextSecondary : foreColor;
        pnlStatusBadge.Invalidate();
    }

    private void UpdateFolderStatus()
    {
        if (listBoxSchedule.SelectedItem is FolderItem selectedItem)
        {
            string folderPath = GetGroupFolderPath(selectedItem);
            try
            {
                selectedItem.HasEveryoneAccess = CheckEveryonePermissions(folderPath);
                isUpdatingSelection = true;
                int index = listBoxSchedule.SelectedIndex;
                if (index != -1)
                {
                    listBoxSchedule.Items[index] = selectedItem;
                    listBoxSchedule.SelectedIndex = index;
                }
                isUpdatingSelection = false;
                listBoxSchedule.Invalidate();

                if (selectedItem.HasEveryoneAccess == true)
                    SetStatusBadge("ДОСТУП ЕСТЬ", ThemeManager.AccentGreenBg, ThemeManager.AccentGreenText);
                else
                    SetStatusBadge("ДОСТУП ЗАКРЫТ", ThemeManager.AccentRedBg, ThemeManager.AccentRedText);

                if (!isBusy)
                {
                    btnUnlock.Enabled = true;
                    btnLock.Enabled = true;
                }
            }
            catch
            {
                SetStatusBadge("Нет доступа / не найдена", ThemeManager.AccentAmberBg, ThemeManager.AccentAmberText);
            }
        }
        else
        {
            SetStatusBadge("Выберите папку", ThemeManager.BgMain, ThemeManager.TextPrimary);
            btnUnlock.Enabled = false;
            btnLock.Enabled = false;
        }
    }

    private async Task UpdateSummaryStatsAsync()
    {
        if (scheduleData == null) return;
        var itemsSnapshot = scheduleData.Values.SelectMany(list => list).ToList();
        string basePath = GetCurrentBaseSharePath();

        var stats = await Task.Run(() =>
        {
            int total = 0, locked = 0, unlocked = 0;
            foreach (var item in itemsSnapshot)
            {
                string folderPath = Path.Combine(basePath, item.DayNameFull, item.RawFolderName);
                if (!Directory.Exists(folderPath)) continue;
                total++;
                try
                {
                    if (CheckEveryonePermissions(folderPath)) unlocked++;
                    else locked++;
                }
                catch { locked++; }
            }
            return (total, unlocked, locked);
        });

        lblStatTotalNum.Text = stats.total.ToString();
        lblStatUnlockedNum.Text = stats.unlocked.ToString();
        lblStatLockedNum.Text = stats.locked.ToString();
    }

    private async void BtnUnlock_Click(object? sender, EventArgs e)
    {
        if (listBoxSchedule.SelectedItem is not FolderItem item) return;
        await ApplyPermissionAsync(item, unlock: true);
    }

    private async void BtnLock_Click(object? sender, EventArgs e)
    {
        if (listBoxSchedule.SelectedItem is not FolderItem item) return;
        await ApplyPermissionAsync(item, unlock: false);
    }

    private async Task ApplyPermissionAsync(FolderItem item, bool unlock)
    {
        string path = GetGroupFolderPath(item);
        SetBusyState(true, unlock ? "Открываю доступ..." : "Блокирую доступ...", 0);

        var result = await Task.Run(() => ApplyFolderAcl(path, unlock));

        await UpdateSummaryStatsAsync();
        UpdateFolderStatus();
        SetBusyState(false);

        if (!result.Success)
        {
            MessageBox.Show(
                $"Не удалось {(unlock ? "открыть" : "заблокировать")} папку полностью.\n\n{result.Error}",
                "Ошибка изменения доступа",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private async Task RunBulkActionAsync(bool unlock)
    {
        if (scheduleData == null) return;

        var allItems = scheduleData.Values.SelectMany(x => x).ToList();
        if (allItems.Count == 0) return;

        SetBusyState(true, unlock ? "Разблокировка всех папок..." : "Блокировка всех папок...", 0);

        int done = 0;
        var failures = new List<string>();
        foreach (var item in allItems)
        {
            string path = GetGroupFolderPath(item);
            if (!Directory.Exists(path)) continue;

            var result = await Task.Run(() => ApplyFolderAcl(path, unlock));
            if (!result.Success)
                failures.Add($"{item.RawFolderName}: {result.Error}");

            done++;
            int percent = (int)(done * 100.0 / allItems.Count);
            SetBusyState(true, $"{(unlock ? "Разблокировка" : "Блокировка")}... {done}/{allItems.Count}", percent);
        }

        await UpdateSummaryStatsAsync();
        if (listBoxDays.SelectedIndex >= 0)
            ListBoxDays_SelectedIndexChanged(listBoxDays, EventArgs.Empty);

        SetBusyState(false);

        if (failures.Count > 0)
        {
            string details = string.Join(Environment.NewLine, failures.Take(10));
            if (failures.Count > 10)
                details += Environment.NewLine + $"... и ещё {failures.Count - 10} ошибок.";

            MessageBox.Show(
                $"Не удалось обработать папок: {failures.Count} из {done}.\n\n{details}",
                "Ошибки массового изменения доступа",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private void SetBusyState(bool busy, string message = "", int progress = 0)
    {
        isBusy = busy;
        btnUnlock.Enabled = !busy && listBoxSchedule.SelectedItem != null;
        btnLock.Enabled = !busy && listBoxSchedule.SelectedItem != null;
        btnUnlockAll.Enabled = !busy;
        btnLockAll.Enabled = !busy;
        listBoxDays.Enabled = !busy;
        listBoxSchedule.Enabled = !busy;

        lblProgressStatus.Visible = busy;
        progressBarBulk.Visible = busy;
        lblProgressStatus.Text = message;
        progressBarBulk.Value = Math.Max(0, Math.Min(100, progress));
    }

    private bool CheckEveryonePermissions(string path)
    {
        if (!Directory.Exists(path)) return false;
        try
        {
            DirectorySecurity acl = new DirectoryInfo(path).GetAccessControl(AccessControlSections.Access);
            AuthorizationRuleCollection rules = acl.GetAccessRules(true, true, typeof(SecurityIdentifier));
            SecurityIdentifier everyoneSid = new SecurityIdentifier(WellKnownSidType.WorldSid, null);

            foreach (AuthorizationRule rule in rules)
            {
                if (rule is FileSystemAccessRule fsRule &&
                    fsRule.AccessControlType == AccessControlType.Allow &&
                    fsRule.IdentityReference.Equals(everyoneSid))
                {
                    if ((fsRule.FileSystemRights & FileSystemRights.FullControl) == FileSystemRights.FullControl ||
                        (fsRule.FileSystemRights & FileSystemRights.Modify) == FileSystemRights.Modify ||
                        (fsRule.FileSystemRights & FileSystemRights.ReadAndExecute) == FileSystemRights.ReadAndExecute)
                        return true;
                }
            }
        }
        catch { }
        return false;
    }

    /// <summary>
    /// Та же последовательность ACL, что и в BAT-файлах:
    /// блокировка — рекурсивно удалить разрешение группы "Все";
    /// разблокировка — рекурсивно сбросить ACL и выдать полный доступ.
    /// </summary>
    private (bool Success, string Error) ApplyFolderAcl(string path, bool unlock)
    {
        if (!Directory.Exists(path))
            return (false, $"Папка не найдена: {path}");

        if (unlock)
        {
            // BAT разблокировки: /reset /T, затем /grant "Все":(OI)(CI)F /T.
            var reset = RunIcaclsCommand($"\"{path}\" /reset /T /C /Q");
            if (!reset.Success)
                return (false, $"Сброс ACL не выполнен (код {reset.ExitCode}). {reset.Output}");

            var grant = RunIcaclsCommand($"\"{path}\" /grant \"Все\":(OI)(CI)F /T /C /Q");
            if (!grant.Success)
                grant = RunIcaclsCommand($"\"{path}\" /grant Everyone:(OI)(CI)F /T /C /Q");

            return grant.Success
                ? (true, "")
                : (false, $"Не удалось выдать полный доступ группе «Все/Everyone» (код {grant.ExitCode}). {grant.Output}");
        }

        // BAT блокировки: /remove:g "Все" /T. Для английской Windows есть fallback.
        var remove = RunIcaclsCommand($"\"{path}\" /remove:g \"Все\" /T /C /Q");
        if (!remove.Success)
            remove = RunIcaclsCommand($"\"{path}\" /remove:g Everyone /T /C /Q");

        return remove.Success
            ? (true, "")
            : (false, $"Не удалось удалить разрешение группы «Все/Everyone» (код {remove.ExitCode}). {remove.Output}");
    }

    private (bool Success, int ExitCode, string Output) RunIcaclsCommand(string arguments)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "icacls.exe",
                Arguments = arguments,
                WindowStyle = ProcessWindowStyle.Hidden,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using var proc = Process.Start(psi);
            if (proc == null)
                return (false, -1, "Не удалось запустить icacls.exe.");

            var stdoutTask = proc.StandardOutput.ReadToEndAsync();
            var stderrTask = proc.StandardError.ReadToEndAsync();
            proc.WaitForExit();
            Task.WaitAll(stdoutTask, stderrTask);

            string output = string.Join(Environment.NewLine,
                new[] { stdoutTask.Result, stderrTask.Result }
                    .Where(x => !string.IsNullOrWhiteSpace(x)));

            return (proc.ExitCode == 0, proc.ExitCode, output.Trim());
        }
        catch (Exception ex)
        {
            return (false, -1, ex.Message);
        }
    }

    private string GetDayCode(string dayName) => dayName switch
    {
        "Понедельник" => "ПН",
        "Вторник" => "ВТ",
        "Среда" => "СР",
        "Четверг" => "ЧТ",
        "Пятница" => "ПТ",
        "Суббота" => "СБ",
        "Воскресенье" => "ВС",
        _ => ""
    };

    private string GetFullDayName(string dayCode) => dayCode switch
    {
        "ПН" => "Понедельник",
        "ВТ" => "Вторник",
        "СР" => "Среда",
        "ЧТ" => "Четверг",
        "ПТ" => "Пятница",
        "СБ" => "Суббота",
        "ВС" => "Воскресенье",
        _ => "Разное"
    };
}
