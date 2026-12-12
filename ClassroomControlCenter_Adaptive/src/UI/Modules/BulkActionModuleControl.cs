using System.Text.Json;

namespace test1;

/// <summary>
/// Общая современная оболочка для модулей массовых операций:
/// единый список компьютеров, выбор, действия, прогресс и журнал.
/// Конкретные модули передают сюда только свою рабочую операцию.
/// </summary>
public abstract class BulkActionModuleControl : UserControl, IAdminModule
{
    private readonly List<ComputerEntry> _allComputers = new();
    private readonly HashSet<string> _selectedKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _computerStatuses = new(StringComparer.OrdinalIgnoreCase);
    private Func<List<ComputerEntry>, bool, Task<(int Success, int Failed)>>? _actionHandler;

    private Panel cardComputers = null!;
    private Panel cardActions = null!;
    private Label lblComputerCount = null!;
    private Label lblActionTitle = null!;
    private Label lblActionHint = null!;
    private Label lblProgress = null!;
    private Label lblModuleStatus = null!;
    private DataGridView gridComputers = null!;
    private bool _refreshingComputerList;
    private Button btnSelectAll = null!;
    private Button btnClear = null!;
    private Button btnPrimary = null!;
    private Button btnSecondary = null!;
    private ProgressBar progressBar = null!;
    private RichTextBox txtLog = null!;
    private Panel panelActionButtons = null!;
    private readonly System.Windows.Forms.Timer _statusTimer = new() { Interval = 15000 };
    private bool _statusCheckRunning;
    private bool _statusCheckRestartRequested;
    private bool _statusReadyForActions;
    private bool _actionRunning;
    private string _loadedClassroomSignature = string.Empty;
    private CancellationTokenSource? _statusCheckCts;
    private DateTime _lastCompleteStatusCheck = DateTime.MinValue;
    private int _classroomVersion;

    protected string PrimaryActionText { get; }
    protected string SecondaryActionText { get; }
    protected IReadOnlyList<ComputerEntry> AllComputers => _allComputers;
    protected virtual string StatusPropertyName => string.Empty;
    protected virtual bool ShowComputerStatusColumn => true;

    public string ModuleTitle { get; }
    public string ModuleSubtitle { get; }

    protected BulkActionModuleControl(
        string title,
        string subtitle,
        string actionTitle,
        string actionHint,
        string primaryActionText,
        string secondaryActionText)
    {
        ModuleTitle = title;
        ModuleSubtitle = subtitle;
        PrimaryActionText = primaryActionText;
        SecondaryActionText = secondaryActionText;
        BuildInterface(actionTitle, actionHint);
        ComputerAvailabilityService.AvailabilityChanged += HandleAvailabilityChanged;
        _statusTimer.Tick += async (_, _) =>
        {
            if (Visible && !string.IsNullOrEmpty(StatusPropertyName))
                await RefreshModuleStatusAsync();
        };
        VisibleChanged += async (_, _) =>
        {
            if (Visible)
            {
                // Экспериментальная вкладка не использует фоновую проверку состояния.
                if (!string.IsNullOrEmpty(StatusPropertyName))
                {
                    _statusTimer.Start();
                    await RefreshModuleStatusAsync();
                }
            }
            else
            {
                // Проверка продолжается в фоне и завершается даже при переходе на другую вкладку.
                _statusTimer.Stop();
            }
        };
        Disposed += (_, _) =>
        {
            _statusTimer.Stop();
            ComputerAvailabilityService.AvailabilityChanged -= HandleAvailabilityChanged;
            _statusCheckCts?.Cancel();
            _statusCheckCts?.Dispose();
        };
    }

    protected void SetActionHandler(Func<List<ComputerEntry>, bool, Task<(int Success, int Failed)>> handler)
    {
        _actionHandler = handler;
        UpdateActionButtonsState();
        ApplyTheme();
    }

    private void BuildInterface(string actionTitle, string actionHint)
    {
        SuspendLayout();
        BackColor = ThemeManager.BgMain;
        Padding = new Padding(14);
        MinimumSize = new Size(640, 420);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58F));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        // Левая карточка: компьютеры кабинета.
        cardComputers = CreateCard(new Padding(16));
        cardComputers.Margin = new Padding(0, 0, 8, 0);

        var computerHeader = new Panel { Dock = DockStyle.Top, Height = 108, BackColor = Color.Transparent };
        var lblComputerTitle = new Label
        {
            Text = "КОМПЬЮТЕРЫ КАБИНЕТА",
            AutoSize = true,
            Location = new Point(0, 0),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
        };
        lblComputerCount = new Label
        {
            Text = "Выбрано: 0 из 0",
            AutoSize = true,
            Location = new Point(0, 25),
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
        };

        var selectionButtons = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 34,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
        };
        selectionButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        selectionButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));

        btnSelectAll = CreateButton("Выбрать все", Color.Empty, Color.Empty);
        btnSelectAll.Height = 30;
        btnSelectAll.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
        btnSelectAll.Margin = new Padding(2, 1, 1, 1);
        btnSelectAll.Click += (_, _) => SetAllChecked(true);
        btnClear = CreateButton("Очистить выбор", Color.Empty, Color.Empty);
        btnClear.Height = 30;
        btnClear.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
        btnClear.Margin = new Padding(1, 1, 2, 1);
        btnClear.Click += (_, _) => SetAllChecked(false);
        selectionButtons.Controls.Add(btnSelectAll, 0, 0);
        selectionButtons.Controls.Add(btnClear, 1, 0);

        computerHeader.Controls.Add(lblComputerTitle);
        computerHeader.Controls.Add(lblComputerCount);
        computerHeader.Controls.Add(selectionButtons);
        gridComputers = new DataGridView
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackgroundColor = ThemeManager.BgInput,
            GridColor = ThemeManager.BgCard,
            Font = new Font("Segoe UI", 9.5F),
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            ReadOnly = true,
            MultiSelect = true,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            RowHeadersVisible = false,
            AutoGenerateColumns = false,
            ColumnHeadersHeight = 36,
        };
        gridComputers.RowTemplate.Height = 32;
        var computerColumns = new List<DataGridViewColumn>
        {
            new DataGridViewTextBoxColumn
            {
                Name = "Computer",
                HeaderText = "Компьютер",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                FillWeight = 58,
                SortMode = DataGridViewColumnSortMode.NotSortable,
            }
        };
        if (ShowComputerStatusColumn)
        {
            computerColumns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Status",
                HeaderText = "Статус",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                FillWeight = 42,
                SortMode = DataGridViewColumnSortMode.NotSortable,
            });
        }
        gridComputers.Columns.AddRange(computerColumns.ToArray());
        gridComputers.SelectionChanged += (_, _) =>
        {
            if (_refreshingComputerList) return;
            foreach (DataGridViewRow row in gridComputers.Rows)
            {
                if (row.Tag is not ComputerEntry pc) continue;
                string key = GetComputerKey(pc);
                if (row.Selected) _selectedKeys.Add(key);
                else _selectedKeys.Remove(key);
            }
            UpdateSelectedCounter();
        };

        cardComputers.Controls.Add(gridComputers);
        cardComputers.Controls.Add(computerHeader);

        // Правая карточка: действия и журнал.
        cardActions = CreateCard(new Padding(16));
        cardActions.Margin = new Padding(8, 0, 0, 0);

        var actionHeader = new Panel { Dock = DockStyle.Top, Height = 214, BackColor = Color.Transparent };
        lblActionTitle = new Label
        {
            Text = actionTitle,
            AutoSize = true,
            Location = new Point(0, 0),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
        };
        lblActionHint = new Label
        {
            Text = actionHint,
            Location = new Point(0, 27),
            Height = 48,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            Font = new Font("Segoe UI", 9F),
        };

        panelActionButtons = new Panel
        {
            Location = new Point(0, 82),
            Height = 42,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };
        btnPrimary = CreateButton(PrimaryActionText, ThemeManager.AccentRed, Color.White);
        btnPrimary.Click += async (_, _) => await RunActionAsync(true);
        btnSecondary = CreateButton(SecondaryActionText, ThemeManager.AccentGreen, Color.White);
        btnSecondary.Click += async (_, _) => await RunActionAsync(false);
        panelActionButtons.Controls.Add(btnPrimary);
        panelActionButtons.Controls.Add(btnSecondary);
        panelActionButtons.Resize += (_, _) => LayoutActionButtons();

        lblProgress = new Label
        {
            Text = "Готово к выполнению",
            Location = new Point(0, 137),
            Height = 20,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
        };
        progressBar = new ProgressBar
        {
            Location = new Point(0, 163),
            Height = 10,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            Style = ProgressBarStyle.Continuous,
        };
        lblModuleStatus = new Label
        {
            Text = "Статус: ожидает проверки",
            Location = new Point(0, 184),
            Height = 22,
            AutoEllipsis = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
        };

        txtLog = new RichTextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            ReadOnly = true,
            DetectUrls = false,
            WordWrap = true,
            Font = new Font("Consolas", 9F),
            Margin = Padding.Empty,
        };

        actionHeader.Controls.Add(lblActionTitle);
        actionHeader.Controls.Add(lblActionHint);
        actionHeader.Controls.Add(panelActionButtons);
        actionHeader.Controls.Add(lblProgress);
        actionHeader.Controls.Add(progressBar);
        actionHeader.Controls.Add(lblModuleStatus);
        cardActions.Controls.Add(txtLog);
        cardActions.Controls.Add(actionHeader);

        layout.Controls.Add(cardComputers, 0, 0);
        layout.Controls.Add(cardActions, 1, 0);
        Controls.Add(layout);
        ResumeLayout(true);

        // Если в текущем модуле ещё нет реального обработчика, не показываем
        // кнопки как доступные и не имитируем успешное выполнение.
        btnPrimary.Enabled = false;
        btnSecondary.Enabled = false;
        AppendLog("Ожидание выбора операции.", ThemeManager.TextSecondary);
        LayoutActionButtons();
        ApplyTheme();
    }

    private Panel CreateCard(Padding padding)
    {
        var panel = new Panel { Dock = DockStyle.Fill, Padding = padding, BackColor = ThemeManager.BgCard };
        panel.Paint += (_, e) => ThemeManager.PaintCard(panel, e.Graphics, 12);
        return panel;
    }

    private Button CreateButton(string text, Color backColor, Color foreColor)
    {
        var button = new Button
        {
            Text = text,
            Dock = DockStyle.None,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
            BackColor = backColor == Color.Empty ? ThemeManager.SelectBg : backColor,
            ForeColor = foreColor == Color.Empty ? ThemeManager.TextPrimary : foreColor,
        };
        button.FlatAppearance.BorderSize = 0;
        return button;
    }

    private void LayoutActionButtons()
    {
        if (panelActionButtons == null || btnPrimary == null || btnSecondary == null) return;
        int gap = 10;
        int half = Math.Max(80, (panelActionButtons.ClientSize.Width - gap) / 2);
        btnPrimary.SetBounds(0, 0, half, panelActionButtons.ClientSize.Height);
        btnSecondary.SetBounds(half + gap, 0, Math.Max(80, panelActionButtons.ClientSize.Width - half - gap), panelActionButtons.ClientSize.Height);
    }

    private bool CanUpdateStatusUi =>
        !IsDisposed && !Disposing && IsHandleCreated &&
        gridComputers != null && !gridComputers.IsDisposed &&
        lblModuleStatus != null && !lblModuleStatus.IsDisposed;

    private void HandleAvailabilityChanged(ComputerEntry computer, bool online)
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            try { BeginInvoke((Action)(() => HandleAvailabilityChanged(computer, online))); } catch { }
            return;
        }

        if (_allComputers.Any(pc => string.Equals(GetComputerKey(pc),
            GetComputerKey(computer), StringComparison.OrdinalIgnoreCase)))
        {
            if (ShowComputerStatusColumn && gridComputers.Columns.Contains("Status"))
            {
                foreach (DataGridViewRow row in gridComputers.Rows)
                {
                    if (row.Tag is not ComputerEntry pc ||
                        !string.Equals(GetComputerKey(pc), GetComputerKey(computer), StringComparison.OrdinalIgnoreCase))
                        continue;

                    row.Cells["Status"].Value = !online
                        ? "НЕДОСТУПЕН"
                        : (_computerStatuses.TryGetValue(GetComputerKey(pc), out var status) ? status : "ПРОВЕРКА…");
                    break;
                }
            }
            UpdateActionButtonsState();
        }
    }

    private async Task RefreshModuleStatusAsync()
    {
        if (_statusCheckRunning || !CanUpdateStatusUi || !Visible ||
            string.IsNullOrEmpty(StatusPropertyName)) return;
        if (DateTime.UtcNow - _lastCompleteStatusCheck < TimeSpan.FromMinutes(1)) return;
        if (_allComputers.Count == 0)
        {
            lblModuleStatus.Text = "Статус: в кабинете нет компьютеров";
            return;
        }

        _statusCheckRunning = true;
        UpdateActionButtonsState();
        _statusCheckCts?.Dispose();
        _statusCheckCts = new CancellationTokenSource();
        var checkToken = _statusCheckCts.Token;
        lblModuleStatus.Text = "Статус: проверка компьютеров…";

        // Снимок защищает от смены кабинета во время сетевых запросов.
        var computersToCheck = _allComputers.ToList();
        int classroomVersion = _classroomVersion;

        try
        {
            // Все компьютеры проверяются одновременно.
            var checks = computersToCheck.Select(async pc =>
            {
                string target = !string.IsNullOrWhiteSpace(pc.IpAddress) ? pc.IpAddress : pc.HostName;
                try
                {
                        var result = await AgentHttpClient.SendCommandDetailedAsync(
                            target, "Agent.GetStatus", ct: checkToken, timeoutMs: 3000);

                        bool? state = null;
                        if (result.Ok && result.Data is JsonElement data && data.ValueKind == JsonValueKind.Object)
                        {
                            foreach (var property in data.EnumerateObject())
                            {
                                if (!string.Equals(property.Name, StatusPropertyName, StringComparison.OrdinalIgnoreCase))
                                    continue;

                                if (property.Value.ValueKind == JsonValueKind.True) state = true;
                                else if (property.Value.ValueKind == JsonValueKind.False) state = false;
                                break;
                            }
                        }

                        return (Computer: pc, RequestOk: result.Ok, State: state);
                    }
                    catch (OperationCanceledException) when (checkToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch
                    {
                        return (Computer: pc, RequestOk: false, State: (bool?)null);
                    }
            }).ToArray();

            var results = await Task.WhenAll(checks);
            checkToken.ThrowIfCancellationRequested();

            if (CanUpdateStatusUi && classroomVersion == _classroomVersion)
            {
                int blocked = 0, unblocked = 0, unavailable = 0, noData = 0;
                foreach (var item in results)
                {
                    string statusText = !item.RequestOk ? "НЕДОСТУПЕН" :
                        item.State == true ? "ЗАБЛОКИРОВАН" :
                        item.State == false ? "РАЗБЛОКИРОВАН" : "НЕТ ДАННЫХ";

                    _computerStatuses[GetComputerKey(item.Computer)] = statusText;
                    ComputerAvailabilityService.SetStatus(item.Computer, item.RequestOk, item.RequestOk ? "Агент отвечает" : "Агент недоступен");

                    if (item.State == true) blocked++;
                    else if (item.State == false) unblocked++;
                    else if (!item.RequestOk) unavailable++;
                    else noData++;
                }

                RefreshComputerList();
                _lastCompleteStatusCheck = DateTime.UtcNow;
                _statusReadyForActions = true;
                lblModuleStatus.Text = $"Состояние ПК: заблокировано {blocked} · разблокировано {unblocked} · недоступно {unavailable} · нет данных {noData}";
            }
        }
        catch (OperationCanceledException) when (checkToken.IsCancellationRequested)
        {
            // Вкладка скрыта или кабинет изменён: проверка не считается завершённой.
        }
        catch (Exception ex)
        {
            _statusReadyForActions = false;
            if (CanUpdateStatusUi) lblModuleStatus.Text = $"Статус: ошибка проверки — {ex.Message}";
        }
        finally
        {
            _statusCheckRunning = false;
            UpdateActionButtonsState();
            _statusCheckCts?.Dispose();
            _statusCheckCts = null;

            if (_statusCheckRestartRequested)
            {
                _statusCheckRestartRequested = false;
                if (Visible) _ = RefreshModuleStatusAsync();
            }
        }
    }
    /// <summary>
    /// После операции перечитывает фактическое состояние только затронутых компьютеров.
    /// Проверка не зависит от минутного интервала фонового обновления.
    /// </summary>
    private async Task RefreshSelectedComputerStatusesAsync(IReadOnlyList<ComputerEntry> computers)
    {
        if (string.IsNullOrEmpty(StatusPropertyName) || computers.Count == 0) return;

        // Не допускаем одновременного изменения одной и той же таблицы двумя проверками.
        if (_statusCheckRunning)
        {
            _statusCheckCts?.Cancel();
            while (_statusCheckRunning && !IsDisposed)
                await Task.Delay(50);
        }
        if (IsDisposed || Disposing) return;

        _statusCheckRunning = true;
        _statusCheckCts?.Dispose();
        _statusCheckCts = new CancellationTokenSource();
        var token = _statusCheckCts.Token;
        int classroomVersion = _classroomVersion;

        try
        {
            await Task.Delay(500, token); // Даём агенту применить команду до чтения состояния.
            var checks = computers.Select(async pc =>
            {
                try
                {
                    string target = !string.IsNullOrWhiteSpace(pc.IpAddress) ? pc.IpAddress : pc.HostName;
                    var result = await AgentHttpClient.SendCommandDetailedAsync(
                        target, "Agent.GetStatus", ct: token, timeoutMs: 3000);

                    bool? state = null;
                    if (result.Ok && result.Data is JsonElement data && data.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var property in data.EnumerateObject())
                        {
                            if (!string.Equals(property.Name, StatusPropertyName, StringComparison.OrdinalIgnoreCase))
                                continue;

                            if (property.Value.ValueKind == JsonValueKind.True) state = true;
                            else if (property.Value.ValueKind == JsonValueKind.False) state = false;
                            break;
                        }
                    }

                    return (Computer: pc, RequestOk: result.Ok, State: state);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch
                {
                    return (Computer: pc, RequestOk: false, State: (bool?)null);
                }
            }).ToArray();

            var results = await Task.WhenAll(checks);
            token.ThrowIfCancellationRequested();

            if (CanUpdateStatusUi && classroomVersion == _classroomVersion)
            {
                foreach (var item in results)
                {
                    string status = !item.RequestOk ? "НЕДОСТУПЕН" :
                        item.State == true ? "ЗАБЛОКИРОВАН" :
                        item.State == false ? "РАЗБЛОКИРОВАН" : "НЕТ ДАННЫХ";
                    _computerStatuses[GetComputerKey(item.Computer)] = status;
                    ComputerAvailabilityService.SetStatus(item.Computer, item.RequestOk, item.RequestOk ? "Агент отвечает" : "Агент недоступен");
                }

                RefreshComputerList();
                int confirmed = results.Count(x => x.RequestOk && x.State.HasValue);
                lblModuleStatus.Text = $"Статус обновлён: {confirmed} из {results.Length} компьютеров подтверждено";
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Проверка отменена при смене кабинета или скрытии вкладки.
        }
        finally
        {
            _statusCheckRunning = false;
            UpdateActionButtonsState();
            _statusCheckCts?.Dispose();
            _statusCheckCts = null;

            if (_statusCheckRestartRequested)
            {
                _statusCheckRestartRequested = false;
                if (Visible) _ = RefreshModuleStatusAsync();
            }
        }
    }

    private void SetAllChecked(bool state)
    {
        foreach (var pc in _allComputers)
        {
            string key = GetComputerKey(pc);
            if (state) _selectedKeys.Add(key);
            else _selectedKeys.Remove(key);
        }
        RefreshComputerList();
    }

    private void RefreshComputerList()
    {
        // Асинхронная проверка может завершиться уже после закрытия вкладки/формы.
        // Не обращаемся к WinForms-контролам, которые начали освобождаться.
        if (!CanUpdateStatusUi) return;
        _refreshingComputerList = true;
        gridComputers.SuspendLayout();
        gridComputers.Rows.Clear();
        foreach (var pc in _allComputers)
        {
            string key = GetComputerKey(pc);
            string status = ComputerAvailabilityService.TryGetStatus(pc, out bool online) && !online
                ? "НЕДОСТУПЕН"
                : (_computerStatuses.TryGetValue(key, out var currentStatus) ? currentStatus : "ПРОВЕРКА…");
            int index = ShowComputerStatusColumn
                ? gridComputers.Rows.Add(pc.DisplayName, status)
                : gridComputers.Rows.Add(pc.DisplayName);
            var row = gridComputers.Rows[index];
            row.Tag = pc;
            row.Selected = _selectedKeys.Contains(key);
        }
        gridComputers.ClearSelection();
        foreach (DataGridViewRow row in gridComputers.Rows)
            if (row.Tag is ComputerEntry pc && _selectedKeys.Contains(GetComputerKey(pc)))
                row.Selected = true;
        gridComputers.ResumeLayout();
        _refreshingComputerList = false;
        UpdateSelectedCounter();
    }

    private void UpdateSelectedCounter()
    {
        if (!IsDisposed && !Disposing && lblComputerCount != null && !lblComputerCount.IsDisposed)
            lblComputerCount.Text = $"Выбрано: {_selectedKeys.Count} из {_allComputers.Count}";
    }

    private static string GetComputerKey(ComputerEntry pc) =>
        !string.IsNullOrWhiteSpace(pc.IpAddress) ? pc.IpAddress.Trim() : pc.HostName.Trim();

    public virtual Task OnClassroomChangedAsync()
    {
        var classroom = ConfigService.GetSelectedClassroom();
        string signature = $"{ConfigService.Current.SelectedClassroomIndex}|" +
            string.Join("|", classroom?.Computers.Select(GetComputerKey) ?? Enumerable.Empty<string>());

        // Повторное открытие той же вкладки не прерывает уже идущую проверку.
        if (string.Equals(signature, _loadedClassroomSignature, StringComparison.OrdinalIgnoreCase))
        {
            if (Visible) _ = RefreshModuleStatusAsync();
            return Task.CompletedTask;
        }

        _loadedClassroomSignature = signature;
        _classroomVersion++;
        if (_statusCheckRunning)
            _statusCheckRestartRequested = true;
        _statusCheckCts?.Cancel();
        _lastCompleteStatusCheck = DateTime.MinValue;
        _statusReadyForActions = false;
        _allComputers.Clear();
        _selectedKeys.Clear();
        _computerStatuses.Clear();
        if (classroom != null)
        {
            _allComputers.AddRange(classroom.Computers);
            foreach (var pc in _allComputers)
                _selectedKeys.Add(GetComputerKey(pc));
        }
        RefreshComputerList();
        lblModuleStatus.Text = _allComputers.Count == 0 ? "Статус: в кабинете нет компьютеров" : "Статус: ожидание проверки";
        UpdateActionButtonsState();
        if (Visible) _ = RefreshModuleStatusAsync();
        return Task.CompletedTask;
    }

    public virtual void ApplyTheme()
    {
        BackColor = ThemeManager.BgMain;
        cardComputers.BackColor = ThemeManager.BgCard;
        cardActions.BackColor = ThemeManager.BgCard;
        cardComputers.Invalidate();
        cardActions.Invalidate();

        foreach (Control control in cardComputers.Controls)
            if (control is Panel panel) panel.BackColor = ThemeManager.BgCard;
        foreach (Control control in cardActions.Controls)
            if (control is Panel panel) panel.BackColor = ThemeManager.BgCard;

        foreach (Control control in cardComputers.Controls)
            ApplyChildTheme(control);
        foreach (Control control in cardActions.Controls)
            ApplyChildTheme(control);

        gridComputers.BackgroundColor = ThemeManager.BgInput;
        gridComputers.ForeColor = ThemeManager.TextPrimary;
        gridComputers.GridColor = ThemeManager.BgCard;
        gridComputers.EnableHeadersVisualStyles = false;
        gridComputers.ColumnHeadersDefaultCellStyle.BackColor = ThemeManager.BgCard;
        gridComputers.ColumnHeadersDefaultCellStyle.ForeColor = ThemeManager.TextSecondary;
        gridComputers.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
        gridComputers.DefaultCellStyle.BackColor = ThemeManager.BgInput;
        gridComputers.DefaultCellStyle.ForeColor = ThemeManager.TextPrimary;
        gridComputers.DefaultCellStyle.SelectionBackColor = ThemeManager.SelectBg;
        gridComputers.DefaultCellStyle.SelectionForeColor = ThemeManager.TextPrimary;
        gridComputers.AlternatingRowsDefaultCellStyle.BackColor = ThemeManager.BgCard;
        txtLog.BackColor = ThemeManager.BgInput;
        txtLog.ForeColor = ThemeManager.TextPrimary;

        ThemeManager.StyleButton(btnSelectAll, ThemeManager.SelectBg, ThemeManager.AccentBlue);
        ThemeManager.StyleButton(btnClear, ThemeManager.BgCard, ThemeManager.TextSecondary);
        ThemeManager.StyleButton(btnPrimary, ThemeManager.AccentRed, Color.White);
        ThemeManager.StyleButton(btnSecondary, ThemeManager.AccentGreen, Color.White);
        lblComputerCount.ForeColor = ThemeManager.AccentBlue;
        lblProgress.ForeColor = ThemeManager.TextPrimary;
        lblModuleStatus.ForeColor = ThemeManager.AccentBlue;
        UpdateActionButtonsState();
        cardComputers.Invalidate();
        cardActions.Invalidate();
    }

    private static void ApplyChildTheme(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (child is Label label)
            {
                // Secondary captions are usually smaller / bold section headers
                if (label.Font.Size <= 9F && label.Font.Bold)
                    label.ForeColor = ThemeManager.TextSecondary;
                else
                    label.ForeColor = ThemeManager.TextPrimary;
            }
            else if (child is Panel panel)
                panel.BackColor = ThemeManager.BgCard;
            ApplyChildTheme(child);
        }
    }

    protected void AppendLog(string message, Color color)
    {
        if (txtLog == null || txtLog.IsDisposed) return;
        if (txtLog.InvokeRequired)
        {
            txtLog.BeginInvoke((Action)(() => AppendLog(message, color)));
            return;
        }
        txtLog.SelectionStart = txtLog.TextLength;
        txtLog.SelectionLength = 0;
        txtLog.SelectionColor = ThemeManager.TextSecondary;
        txtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] ");
        txtLog.SelectionColor = color;
        txtLog.AppendText(message + Environment.NewLine);
        txtLog.ScrollToCaret();
    }

    protected void ReportProgress(int current, int total, string message)
    {
        if (InvokeRequired)
        {
            BeginInvoke((Action)(() => ReportProgress(current, total, message)));
            return;
        }
        progressBar.Maximum = Math.Max(1, total);
        progressBar.Value = Math.Clamp(current, 0, progressBar.Maximum);
        lblProgress.Text = message;
    }

    private void UpdateActionButtonsState()
    {
        if (btnPrimary == null || btnSecondary == null || IsDisposed) return;

        bool hasHandler = _actionHandler != null;
        bool statusFresh = string.IsNullOrEmpty(StatusPropertyName) ||
            (_statusReadyForActions &&
             DateTime.UtcNow - _lastCompleteStatusCheck < TimeSpan.FromMinutes(1));

        bool enabled = hasHandler && statusFresh && !_statusCheckRunning && !_actionRunning;
        btnPrimary.Enabled = enabled;
        btnSecondary.Enabled = enabled;
    }

    private async Task RunActionAsync(bool primaryAction)
    {
        if (_actionHandler == null)
        {
            AppendLog("Операция не запущена: исполнитель для этого модуля ещё не подключён.", ThemeManager.AccentAmber);
            lblProgress.Text = "Исполнитель не подключён";
            return;
        }

        if (!string.IsNullOrEmpty(StatusPropertyName) &&
            (!_statusReadyForActions || DateTime.UtcNow - _lastCompleteStatusCheck >= TimeSpan.FromMinutes(1)))
        {
            lblModuleStatus.Text = "Сначала дождитесь завершения проверки компьютеров.";
            _ = RefreshModuleStatusAsync();
            return;
        }

        var selected = _allComputers.Where(pc => _selectedKeys.Contains(GetComputerKey(pc))).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show("Выберите хотя бы один компьютер.", "Нет выбранных ПК", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _actionRunning = true;
        UpdateActionButtonsState();
        txtLog.Clear();
        progressBar.Value = 0;
        progressBar.Maximum = selected.Count;
        lblProgress.Text = $"Подготовка операции для {selected.Count} ПК...";
        AppendLog($"Начало операции. Выбрано компьютеров: {selected.Count}.", ThemeManager.AccentBlue);

        try
        {
            var result = await _actionHandler(selected, primaryAction);
            lblProgress.Text = $"Завершено: успешно {result.Success}, ошибок {result.Failed}";
            AppendLog($"Итог: успешно {result.Success}, ошибок {result.Failed}.", result.Failed == 0 ? ThemeManager.AccentGreen : ThemeManager.AccentAmber);

            if (!string.IsNullOrEmpty(StatusPropertyName))
            {
                lblProgress.Text = "Проверка фактического состояния изменённых компьютеров…";
                await RefreshSelectedComputerStatusesAsync(selected);
                lblProgress.Text = $"Завершено: успешно {result.Success}, ошибок {result.Failed}";
            }
        }
        catch (Exception ex)
        {
            lblProgress.Text = "Операция завершилась с ошибкой";
            AppendLog($"Ошибка выполнения: {ex.Message}", ThemeManager.AccentRed);
        }
        finally
        {
            _actionRunning = false;
            UpdateActionButtonsState();
        }
    }


}
