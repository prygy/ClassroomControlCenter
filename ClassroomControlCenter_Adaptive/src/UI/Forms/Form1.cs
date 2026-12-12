namespace test1;

/// <summary>
/// Главное окно приложения. Оболочка: навигация, верхняя панель и контейнер модулей.
/// </summary>
public partial class Form1 : Form
{
    private const int SidebarExpandedWidth = 264;
    private const int SidebarCollapsedWidth = 72;

    private TableLayoutPanel rootLayout = null!;
    private Panel pnlSidebar = null!;
    private TableLayoutPanel sidebarLayout = null!;
    private Panel pnlBrand = null!;
    private FlowLayoutPanel pnlNavigation = null!;
    private Panel pnlSidebarFooter = null!;

    private Panel pnlMain = null!;
    private TableLayoutPanel mainLayout = null!;
    private Panel pnlTopBar = null!;
    private TableLayoutPanel topBarLayout = null!;
    private Panel pnlContentHost = null!;
    private FlowLayoutPanel pnlTopActions = null!;

    private Label lblLogo = null!;
    private Label lblAppBrand = null!;
    private Label lblAppSubBrand = null!;
    private Label lblPageTitle = null!;
    private Label lblPageSubtitle = null!;
    private Label lblVersion = null!;
    private ComboBox cmbGlobalClassroom = null!;
    private Button btnGlobalTheme = null!;
    private Button btnCccUpdates = null!;
    private Button btnToggleSidebar = null!;

    private readonly List<Button> navButtons = new();
    private readonly Dictionary<string, (string Glyph, string Title)> navMeta = new();
    private readonly Dictionary<string, UserControl> modules = new();
    private string activeModuleKey = "dashboard";
    private bool isUpdatingClassroom;
    private bool sidebarCollapsed;
    private readonly System.Windows.Forms.Timer availabilityTimer = new() { Interval = 15000 };
    private bool availabilityRefreshRunning;

    public Form1()
    {
        Text = "Classroom Control Center";
        Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(960, 640);
        Size = new Size(1360, 850);
        Font = new Font("Segoe UI", 9.5F, FontStyle.Regular);
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.Dpi;

        BuildShell();
        PopulateClassrooms();
        RegisterModules();
        SwitchModule("dashboard");
        ApplyGlobalTheme();
        availabilityTimer.Tick += async (_, _) => await RefreshSharedAvailabilityAsync();
        Shown += async (_, _) =>
        {
            await RefreshSharedAvailabilityAsync();
            availabilityTimer.Start();
            await CheckForCccUpdatesAsync(showNoUpdate: false);
        };

        FormClosing += (_, _) =>
        {
            availabilityTimer.Stop();
            if (modules.TryGetValue("settings", out var settingsControl) &&
                settingsControl is SettingsModuleControl settings)
                settings.PersistSettingsOnExit();
            else
                ConfigService.Save();
        };

        ThemeManager.ThemeChanged += () =>
        {
            if (IsHandleCreated && !IsDisposed)
                BeginInvoke(ApplyGlobalTheme);
        };
    }

    private void BuildShell()
    {
        rootLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = ThemeManager.BgMain
        };
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, SidebarExpandedWidth));
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        BuildSidebar();
        BuildMainArea();

        rootLayout.Controls.Add(pnlSidebar, 0, 0);
        rootLayout.Controls.Add(pnlMain, 1, 0);
        Controls.Add(rootLayout);
    }

    private void BuildSidebar()
    {
        pnlSidebar = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeManager.BgSidebar,
            Padding = new Padding(14, 16, 14, 12)
        };
        pnlSidebar.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeManager.BorderSubtle);
            e.Graphics.DrawLine(pen, pnlSidebar.Width - 1, 0, pnlSidebar.Width - 1, pnlSidebar.Height);
        };

        sidebarLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = Color.Transparent
        };
        sidebarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        sidebarLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 82F));
        sidebarLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        sidebarLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));

        BuildBrand();
        BuildNavigation();
        BuildSidebarFooter();

        sidebarLayout.Controls.Add(pnlBrand, 0, 0);
        sidebarLayout.Controls.Add(pnlNavigation, 0, 1);
        sidebarLayout.Controls.Add(pnlSidebarFooter, 0, 2);
        pnlSidebar.Controls.Add(sidebarLayout);
    }

    private void BuildBrand()
    {
        pnlBrand = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };

        lblLogo = new Label
        {
            Text = "CC",
            Size = new Size(42, 42),
            Location = new Point(2, 5),
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 12F, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = ThemeManager.AccentBlue,
            Cursor = Cursors.Hand
        };
        // Click logo also toggles sidebar (convenient when collapsed)
        lblLogo.Click += (_, _) => ToggleSidebar();

        lblAppBrand = new Label
        {
            Text = "Classroom Control",
            AutoSize = false,
            Location = new Point(54, 5),
            Size = new Size(158, 25),
            Font = new Font("Segoe UI", 11F, FontStyle.Bold),
            ForeColor = ThemeManager.TextPrimary,
            TextAlign = ContentAlignment.MiddleLeft
        };

        lblAppSubBrand = new Label
        {
            Text = "Управление классами",
            AutoSize = false,
            Location = new Point(55, 30),
            Size = new Size(160, 20),
            Font = new Font("Segoe UI", 7.2F, FontStyle.Bold),
            ForeColor = ThemeManager.TextSecondary,
            TextAlign = ContentAlignment.MiddleLeft
        };

        pnlBrand.Controls.Add(lblLogo);
        pnlBrand.Controls.Add(lblAppBrand);
        pnlBrand.Controls.Add(lblAppSubBrand);

        // Keep the brand mark centered in the actual available sidebar area.
        pnlBrand.SizeChanged += (_, _) => CenterBrandLogo();
    }

    private void BuildNavigation()
    {
        pnlNavigation = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(0, 8, 0, 8),
            Margin = Padding.Empty,
            BackColor = Color.Transparent
        };

        AddNavButton("dashboard", "▦", "Обзор кабинетов");
        AddNavButton("personalization", "◐", "Персонализация ПК");
        AddNavButton("applocker", "▣", "Блокировка программ");
        AddNavButton("server_folders", "▤", "Папки на сервере");
        AddNavButton("scheduler", "◷", "Планировщик");
        AddNavButton("commands", "⌘", "Команды");
        AddNavButton("experimental", "⚗", "Экспериментальные");

        var separator = new Panel
        {
            Height = 1,
            Width = 210,
            Margin = new Padding(4, 14, 4, 12),
            BackColor = ThemeManager.BorderSubtle,
            Tag = "separator"
        };
        pnlNavigation.Controls.Add(separator);
        AddNavButton("settings", "⚙", "Настройки кабинета");

        pnlNavigation.SizeChanged += (_, _) => ResizeNavigationButtons();
    }

    private void AddNavButton(string key, string glyph, string title)
    {
        navMeta[key] = (glyph, title);

        var button = new Button
        {
            Tag = key,
            Text = $"{glyph}  {title}",
            Width = 236,
            Height = 44,
            Margin = new Padding(0, 3, 0, 3),
            Padding = new Padding(8, 0, 4, 0),
            FlatStyle = FlatStyle.Flat,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 8.8F, FontStyle.Regular),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
            BackColor = ThemeManager.BgSidebar,
            ForeColor = ThemeManager.TextSecondary
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseDownBackColor = ThemeManager.SelectBg;
        button.Click += (_, _) => SwitchModule(key);
        button.MouseEnter += (_, _) =>
        {
            if (button.Tag?.ToString() != activeModuleKey)
                button.BackColor = ThemeManager.BgHover;
        };
        button.MouseLeave += (_, _) => UpdateSidebarHighlight();

        // Tooltip for collapsed mode
        var tip = new ToolTip { ShowAlways = true };
        tip.SetToolTip(button, title);

        navButtons.Add(button);
        pnlNavigation.Controls.Add(button);
    }

    private void ResizeNavigationButtons()
    {
        int width = Math.Max(44, pnlNavigation.ClientSize.Width - (sidebarCollapsed ? 8 : 22));
        foreach (Control control in pnlNavigation.Controls)
        {
            if (control is Button button)
                button.Width = width;
            else if (control is Panel panel)
                panel.Width = Math.Max(20, width);
        }
    }

    private void BuildSidebarFooter()
    {
        pnlSidebarFooter = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        var line = new Panel
        {
            Dock = DockStyle.Top,
            Height = 1,
            BackColor = ThemeManager.BorderSubtle,
            Tag = "separator"
        };
        lblVersion = new Label
        {
            Text = $"CCC  •  v{CccUpdateService.CurrentVersion}",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 7F, FontStyle.Bold),
            ForeColor = ThemeManager.TextSecondary,
            Padding = new Padding(3, 5, 0, 0)
        };
        pnlSidebarFooter.Controls.Add(lblVersion);
        pnlSidebarFooter.Controls.Add(line);
    }

    private void BuildMainArea()
    {
        pnlMain = new Panel { Dock = DockStyle.Fill, BackColor = ThemeManager.BgMain };
        mainLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = ThemeManager.BgMain
        };
        mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 92F));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        BuildTopBar();
        pnlContentHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeManager.BgMain,
            Padding = Padding.Empty,
            Margin = Padding.Empty
        };

        mainLayout.Controls.Add(pnlTopBar, 0, 0);
        mainLayout.Controls.Add(pnlContentHost, 0, 1);
        pnlMain.Controls.Add(mainLayout);
    }

    private void BuildTopBar()
    {
        pnlTopBar = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeManager.BgSidebar,
            Padding = new Padding(18, 12, 18, 12)
        };
        pnlTopBar.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeManager.BorderSubtle);
            e.Graphics.DrawLine(pen, 0, pnlTopBar.Height - 1, pnlTopBar.Width, pnlTopBar.Height - 1);
        };

        topBarLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = Color.Transparent
        };
        topBarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        // Reserve enough room for both controls so the theme button cannot be clipped.
        topBarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 236F));

        var titlePanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };

        btnToggleSidebar = new Button
        {
            Text = "☰",
            Width = 36,
            Height = 34,
            Location = new Point(0, 14),
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 12F, FontStyle.Bold),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false
        };
        btnToggleSidebar.FlatAppearance.BorderSize = 1;
        btnToggleSidebar.Click += (_, _) => ToggleSidebar();
        var tipToggle = new ToolTip();
        tipToggle.SetToolTip(btnToggleSidebar, "Свернуть / развернуть меню");

        lblPageTitle = new Label
        {
            Text = "Обзор кабинетов",
            Location = new Point(44, 7),
            Size = new Size(560, 30),
            Font = new Font("Segoe UI", 16F, FontStyle.Bold),
            ForeColor = ThemeManager.TextPrimary,
            AutoEllipsis = true
        };
        lblPageSubtitle = new Label
        {
            Text = "Состояние компьютеров и управление классами",
            Location = new Point(45, 39),
            Size = new Size(560, 22),
            Font = new Font("Segoe UI", 8.8F, FontStyle.Regular),
            ForeColor = ThemeManager.TextSecondary,
            AutoEllipsis = true
        };
        titlePanel.Controls.Add(btnToggleSidebar);
        titlePanel.Controls.Add(lblPageTitle);
        titlePanel.Controls.Add(lblPageSubtitle);

        pnlTopActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            AutoSize = false,
            Padding = new Padding(0, 12, 0, 0),
            Margin = Padding.Empty,
            BackColor = Color.Transparent
        };

        cmbGlobalClassroom = new ComboBox
        {
            Visible = false,
            Width = 178,
            Height = 34,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = new Font("Segoe UI", 9F, FontStyle.Regular),
            IntegralHeight = false,
            DropDownHeight = 260,
            Margin = new Padding(0, 0, 8, 0),
            Cursor = Cursors.Hand
        };
        cmbGlobalClassroom.SelectedIndexChanged += async (_, _) =>
        {
            if (isUpdatingClassroom) return;

            ConfigService.Current.SelectedClassroomIndex = cmbGlobalClassroom.SelectedIndex;
            ConfigService.Save();

            if (modules.TryGetValue(activeModuleKey, out var control) && control is IAdminModule module)
            {
                lblPageSubtitle.Text = module.ModuleSubtitle;
                await module.OnClassroomChangedAsync();
            }
            await RefreshSharedAvailabilityAsync();
        };

        btnGlobalTheme = new Button
        {
            Width = 40,
            Height = 34,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 12F, FontStyle.Regular),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
            Margin = new Padding(0),
            TextAlign = ContentAlignment.MiddleCenter,
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        btnGlobalTheme.FlatAppearance.BorderSize = 1;
        btnGlobalTheme.Click += (_, _) => ThemeManager.Toggle();
        var tipTheme = new ToolTip();
        tipTheme.SetToolTip(btnGlobalTheme, "Переключить светлую / тёмную тему");

        btnCccUpdates = new Button
        {
            Text = "Обновления",
            Width = 112,
            Height = 34,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
            Margin = new Padding(0, 0, 8, 0)
        };
        btnCccUpdates.FlatAppearance.BorderSize = 1;
        btnCccUpdates.Click += async (_, _) => await CheckForCccUpdatesAsync(showNoUpdate: true);
        var tipUpdates = new ToolTip();
        tipUpdates.SetToolTip(btnCccUpdates, "Проверить обновления Classroom Control Center");

        pnlTopActions.Controls.Add(btnCccUpdates);
        pnlTopActions.Controls.Add(cmbGlobalClassroom);
        pnlTopActions.Controls.Add(btnGlobalTheme);
        topBarLayout.Controls.Add(titlePanel, 0, 0);
        topBarLayout.Controls.Add(pnlTopActions, 1, 0);
        pnlTopBar.Controls.Add(topBarLayout);
    }

    private async Task CheckForCccUpdatesAsync(bool showNoUpdate)
    {
        if (btnCccUpdates != null)
            btnCccUpdates.Enabled = false;

        try
        {
            var update = await CccUpdateService.CheckAsync();
            if (update == null)
            {
                if (showNoUpdate)
                    MessageBox.Show(this,
                        $"Установлена актуальная версия CCC {CccUpdateService.CurrentVersion}.",
                        "Обновления CCC", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var answer = MessageBox.Show(this,
                $"Доступна новая версия Classroom Control Center: {update.LatestVersion}.\n" +
                $"Установлена версия: {update.CurrentVersion}.\n\n" +
                "Скачать обновление и установить его сейчас? CCC закроется и запустится заново.\n" +
                "Без вашего подтверждения загрузка и установка не выполняются.",
                "Доступно обновление CCC", MessageBoxButtons.YesNo, MessageBoxIcon.Information);

            if (answer != DialogResult.Yes)
                return;

            btnCccUpdates.Text = "Загрузка…";
            await CccUpdateService.DownloadAndLaunchAsync(update);
            Close();
        }
        catch (Exception ex)
        {
            if (showNoUpdate)
                MessageBox.Show(this,
                    $"Не удалось проверить или установить обновление CCC.\n\n{ex.Message}",
                    "Обновление CCC", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            if (!IsDisposed && btnCccUpdates != null)
            {
                btnCccUpdates.Enabled = true;
                btnCccUpdates.Text = "Обновления";
            }
        }
    }

    private void ToggleSidebar()
    {
        sidebarCollapsed = !sidebarCollapsed;
        int target = sidebarCollapsed ? SidebarCollapsedWidth : SidebarExpandedWidth;
        rootLayout.ColumnStyles[0].Width = target;

        pnlSidebar.Padding = sidebarCollapsed
            ? new Padding(8, 16, 8, 12)
            : new Padding(14, 16, 14, 12);

        lblAppBrand.Visible = !sidebarCollapsed;
        lblAppSubBrand.Visible = !sidebarCollapsed;
        lblVersion.Visible = !sidebarCollapsed;

        // Reposition logo centered when collapsed
        if (sidebarCollapsed)
        {
            sidebarLayout.RowStyles[0].Height = 64;
            CenterBrandLogo();
        }
        else
        {
            sidebarLayout.RowStyles[0].Height = 82;
            lblLogo.Location = new Point(2, 5);
        }

        foreach (var btn in navButtons)
        {
            string key = btn.Tag?.ToString() ?? "";
            if (!navMeta.TryGetValue(key, out var meta)) continue;

            if (sidebarCollapsed)
            {
                btn.Text = meta.Glyph;
                btn.TextAlign = ContentAlignment.MiddleCenter;
                btn.Padding = new Padding(0);
                btn.Height = 44;
            }
            else
            {
                btn.Text = $"{meta.Glyph}  {meta.Title}";
                btn.TextAlign = ContentAlignment.MiddleLeft;
                btn.Padding = new Padding(8, 0, 4, 0);
                btn.Height = 44;
            }
        }

        // Hide separator text width when collapsed
        foreach (Control c in pnlNavigation.Controls)
        {
            if (c is Panel p && p.Tag is string s && s == "separator")
                p.Visible = !sidebarCollapsed;
        }

        ResizeNavigationButtons();
        UpdateSidebarHighlight();
        pnlSidebar.Invalidate();
        CenterBrandLogo();
    }

    private void CenterBrandLogo()
    {
        if (lblLogo == null || pnlBrand == null || !sidebarCollapsed)
            return;

        int x = Math.Max(0, (pnlBrand.ClientSize.Width - lblLogo.Width) / 2);
        lblLogo.Location = new Point(x, 10);
    }

    private void RefreshSettingsHeader()
    {
        PopulateClassrooms();
        if (activeModuleKey == "settings" &&
            modules.TryGetValue("settings", out var settings) &&
            settings is IAdminModule module)
            lblPageSubtitle.Text = module.ModuleSubtitle;
    }

    private void PopulateClassrooms()
    {
        isUpdatingClassroom = true;
        cmbGlobalClassroom.Items.Clear();

        foreach (var classroom in ConfigService.Current.Classrooms)
            cmbGlobalClassroom.Items.Add(classroom);

        if (cmbGlobalClassroom.Items.Count > 0)
        {
            int selectedIndex = Math.Clamp(
                ConfigService.Current.SelectedClassroomIndex,
                0,
                cmbGlobalClassroom.Items.Count - 1);
            cmbGlobalClassroom.SelectedIndex = selectedIndex;
        }

        isUpdatingClassroom = false;
    }

    private void RegisterModules()
    {
        modules["dashboard"] = new DashboardModuleControl();
        modules["personalization"] = new PersonalizationModuleControl();
        modules["applocker"] = new SecurityLockModuleControl(
            "Блокировка приложений (AppLocker)",
            "Управление политиками запуска программ и игр на компьютерах выбранного кабинета",
            "приложений (AppLocker)");
        modules["server_folders"] = new ServerFoldersModuleControl();
        modules["scheduler"] = new DownloadScriptModuleControl();
        modules["commands"] = new CustomCommandsModuleControl();
        modules["experimental"] = new ExperimentalModuleControl();
        modules["settings"] = new SettingsModuleControl(RefreshSettingsHeader);

        foreach (var control in modules.Values)
            control.Dock = DockStyle.Fill;
    }

    private async void SwitchModule(string key)
    {
        if (!modules.TryGetValue(key, out UserControl? targetControl))
            return;

        activeModuleKey = key;
        pnlContentHost.SuspendLayout();
        pnlContentHost.Controls.Clear();
        pnlContentHost.Controls.Add(targetControl);
        pnlContentHost.ResumeLayout(true);

        if (targetControl is IAdminModule adminModule)
        {
            lblPageTitle.Text = adminModule.ModuleTitle;
            lblPageSubtitle.Text = adminModule.ModuleSubtitle;
            adminModule.ApplyTheme();
            await adminModule.OnClassroomChangedAsync();
        }

        UpdateSidebarHighlight();
    }

    private async Task RefreshSharedAvailabilityAsync()
    {
        if (availabilityRefreshRunning || IsDisposed || Disposing) return;
        var classroom = ConfigService.GetSelectedClassroom();
        if (classroom == null || classroom.Computers.Count == 0) return;

        availabilityRefreshRunning = true;
        try
        {
            await ComputerAvailabilityService.RefreshAsync(classroom.Computers);
        }
        finally
        {
            availabilityRefreshRunning = false;
        }
    }

    private void UpdateSidebarHighlight()
    {
        foreach (Button button in navButtons)
        {
            bool selected = button.Tag?.ToString() == activeModuleKey;
            button.BackColor = selected ? ThemeManager.SelectBg : ThemeManager.BgSidebar;
            button.ForeColor = selected ? ThemeManager.AccentBlue : ThemeManager.TextSecondary;
            button.Font = new Font("Segoe UI", 9.2F, selected ? FontStyle.Bold : FontStyle.Regular);
            button.FlatAppearance.MouseOverBackColor = selected
                ? ThemeManager.SelectBg
                : ThemeManager.BgHover;
        }
    }

    private void ApplyGlobalTheme()
    {
        BackColor = ThemeManager.BgMain;
        rootLayout.BackColor = ThemeManager.BgMain;
        pnlSidebar.BackColor = ThemeManager.BgSidebar;
        pnlMain.BackColor = ThemeManager.BgMain;
        pnlTopBar.BackColor = ThemeManager.BgSidebar;
        pnlContentHost.BackColor = ThemeManager.BgMain;

        lblLogo.BackColor = ThemeManager.AccentBlue;
        lblLogo.ForeColor = Color.White;
        lblAppBrand.ForeColor = ThemeManager.TextPrimary;
        lblAppSubBrand.ForeColor = ThemeManager.TextSecondary;
        lblVersion.ForeColor = ThemeManager.TextSecondary;
        lblPageTitle.ForeColor = ThemeManager.TextPrimary;
        lblPageSubtitle.ForeColor = ThemeManager.TextSecondary;

        cmbGlobalClassroom.BackColor = ThemeManager.BgInput;
        cmbGlobalClassroom.ForeColor = ThemeManager.TextPrimary;

        // Компактная иконка вместо длинной кнопки — не «торчит» в top bar
        btnGlobalTheme.Text = ThemeManager.IsDarkMode ? "☀" : "☾";
        btnGlobalTheme.BackColor = ThemeManager.BgSidebar;
        btnGlobalTheme.ForeColor = ThemeManager.TextPrimary;
        btnGlobalTheme.FlatAppearance.BorderColor = ThemeManager.BorderSubtle;
        btnGlobalTheme.FlatAppearance.MouseOverBackColor = ThemeManager.BgHover;
        btnGlobalTheme.FlatAppearance.MouseDownBackColor = ThemeManager.SelectBg;

        btnCccUpdates.BackColor = ThemeManager.BgCard;
        btnCccUpdates.ForeColor = ThemeManager.TextPrimary;
        btnCccUpdates.FlatAppearance.BorderColor = ThemeManager.BorderSubtle;
        btnCccUpdates.FlatAppearance.MouseOverBackColor = ThemeManager.BgHover;
        btnCccUpdates.FlatAppearance.MouseDownBackColor = ThemeManager.SelectBg;

        btnToggleSidebar.BackColor = ThemeManager.BgCard;
        btnToggleSidebar.ForeColor = ThemeManager.TextPrimary;
        btnToggleSidebar.FlatAppearance.BorderColor = ThemeManager.BorderSubtle;
        btnToggleSidebar.FlatAppearance.MouseOverBackColor = ThemeManager.SelectBg;

        // Update separators
        foreach (Control c in pnlNavigation.Controls)
        {
            if (c is Panel p && p.Tag is string s && s == "separator")
                p.BackColor = ThemeManager.BorderSubtle;
        }
        foreach (Control c in pnlSidebarFooter.Controls)
        {
            if (c is Panel p)
                p.BackColor = ThemeManager.BorderSubtle;
        }

        UpdateSidebarHighlight();

        // Apply theme to ALL modules so switching later is already themed
        foreach (var control in modules.Values)
        {
            if (control is IAdminModule module)
                module.ApplyTheme();
        }

        pnlSidebar.Invalidate();
        pnlTopBar.Invalidate();
        pnlSidebarFooter.Invalidate();
        Invalidate(true);
    }
}
