namespace test1;

/// <summary>
/// Редактор библиотеки пользовательских PowerShell-команд.
/// Не выполняет код и не отправляет его на компьютеры.
/// </summary>
public sealed class CustomCommandsModuleControl : UserControl, IAdminModule
{
    private readonly ListBox _commands = new();
    private readonly TextBox _name = new();
    private readonly TextBox _description = new();
    private readonly TextBox _script = new();
    private readonly NumericUpDown _timeout = new();
    private readonly ComboBox _runAs = new();
    private readonly Button _save = new();
    private readonly Button _delete = new();
    private readonly Button _new = new();
    private readonly Button _secureKey = new();
    private readonly Button _run = new();
    private readonly Button _selectAll = new();
    private readonly CheckedListBox _computers = new();
    private readonly RichTextBox _log = new();
    private bool _loading;
    private bool _running;

    public string ModuleTitle => "Команды";
    public string ModuleSubtitle => "Готовые и пользовательские PowerShell-сценарии";

    public CustomCommandsModuleControl()
    {
        EnsureDefaultCommands();
        BuildUi();
        ReloadList();
        if (_commands.Items.Count > 0) _commands.SelectedIndex = 0;
        else ClearEditor();
        ReloadComputers();
    }

    private void BuildUi()
    {
        Dock = DockStyle.Fill;
        Padding = new Padding(16);
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = ThemeManager.BgMain, Padding = Padding.Empty };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 250));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var left = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 12, 0) };
        _commands.Dock = DockStyle.Fill;
        _commands.IntegralHeight = false;
        _commands.SelectedIndexChanged += (_, _) => LoadSelected();
        _commands.DoubleClick += async (_, _) => await RunSelectedAsync();
        _new.Text = "+ Создать";
        _new.Dock = DockStyle.Bottom;
        _new.Height = 36;
        _new.Click += (_, _) => CreateNew();
        _secureKey.Text = "Ключ защищённого доступа";
        _secureKey.Dock = DockStyle.Bottom;
        _secureKey.Height = 36;
        _secureKey.Click += (_, _) =>
        {
            try
            {
                string secret = SecureAgentHttpClient.GetOrCreateSharedSecret();
                Clipboard.SetText(secret);
                MessageBox.Show(this,
                    "Общий ключ создан (или загружен) и скопирован в буфер обмена.\n\n" +
                    "На каждом компьютере с агентом запустите ClassroomAgent.exe от имени администратора " +
                    "с параметром --provision-secure-key и вставьте этот ключ в консоль.\n\n" +
                    "Ключ хранится в CCC отдельно от config.json и защищён DPAPI.",
                    "Защищённый доступ", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Не удалось подготовить ключ: " + ex.Message,
                    "Защищённый доступ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };
        left.Controls.Add(_commands);
        left.Controls.Add(_secureKey);
        left.Controls.Add(_new);

        var editor = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 10, Padding = new Padding(12), BackColor = ThemeManager.BgCard };
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        editor.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 132));
        editor.RowStyles.Add(new RowStyle(SizeType.Percent, 28));

        editor.Controls.Add(MakeLabel("Название"), 0, 0);
        _name.Dock = DockStyle.Fill;
        editor.Controls.Add(_name, 0, 1);
        editor.Controls.Add(MakeLabel("Описание"), 0, 2);
        _description.Dock = DockStyle.Fill;
        _description.Multiline = true;
        _description.ScrollBars = ScrollBars.Vertical;
        editor.Controls.Add(_description, 0, 3);
        editor.Controls.Add(MakeLabel("PowerShell-код"), 0, 4);
        _script.Dock = DockStyle.Fill;
        _script.Multiline = true;
        _script.AcceptsReturn = true;
        _script.AcceptsTab = true;
        _script.ScrollBars = ScrollBars.Both;
        _script.WordWrap = false;
        _script.Font = new Font("Consolas", 9F);
        editor.Controls.Add(_script, 0, 5);

        var timeoutRow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight };
        timeoutRow.Controls.Add(new Label { Text = "Лимит времени (сек.):", AutoSize = true, Padding = new Padding(0, 8, 8, 0) });
        _timeout.Minimum = 1;
        _timeout.Maximum = 300;
        _timeout.Value = 60;
        _timeout.Width = 80;
        timeoutRow.Controls.Add(_timeout);
        timeoutRow.Controls.Add(new Label { Text = "Выполнять от:", AutoSize = true, Padding = new Padding(12, 8, 6, 0) });
        _runAs.DropDownStyle = ComboBoxStyle.DropDownList;
        _runAs.Width = 170;
        _runAs.Items.AddRange(new object[] { "Пользователь Windows", "LocalSystem" });
        _runAs.SelectedIndex = 0;
        timeoutRow.Controls.Add(_runAs);
        editor.Controls.Add(timeoutRow, 0, 6);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        _save.Text = "Сохранить";
        _save.Width = 110;
        _save.Height = 32;
        _save.Click += (_, _) => SaveSelected();
        _delete.Text = "Удалить";
        _delete.Width = 90;
        _delete.Height = 32;
        _delete.Click += (_, _) => DeleteSelected();
        _run.Text = "▶ Выполнить";
        _run.Width = 118;
        _run.Height = 32;
        _run.Click += async (_, _) => await RunSelectedAsync();
        actions.Controls.Add(_run);
        actions.Controls.Add(_save);
        actions.Controls.Add(_delete);
        editor.Controls.Add(actions, 0, 7);

        var targetGroup = new GroupBox { Text = "Компьютеры выбранного кабинета", Dock = DockStyle.Fill, Padding = new Padding(6) };
        var targets = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        targets.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        targets.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));
        _computers.Dock = DockStyle.Fill;
        _computers.CheckOnClick = true;
        _computers.IntegralHeight = false;
        _computers.DisplayMember = nameof(ComputerEntry.DisplayName);
        targets.Controls.Add(_computers, 0, 0);
        var targetActions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        _selectAll.Text = "Все ПК";
        _selectAll.Width = 96;
        _selectAll.Height = 30;
        _selectAll.Click += (_, _) => SetAllComputers(true);
        var selectNone = new Button { Text = "Снять выбор", Width = 96, Height = 30 };
        selectNone.Click += (_, _) => SetAllComputers(false);
        targetActions.Controls.Add(_selectAll);
        targetActions.Controls.Add(selectNone);
        targets.Controls.Add(targetActions, 1, 0);
        targetGroup.Controls.Add(targets);
        editor.Controls.Add(targetGroup, 0, 8);

        _log.Dock = DockStyle.Fill;
        _log.ReadOnly = true;
        _log.WordWrap = true;
        _log.Font = new Font("Consolas", 8.5F);
        editor.Controls.Add(_log, 0, 9);

        root.Controls.Add(left, 0, 0);
        root.Controls.Add(editor, 1, 0);
        Controls.Add(root);
        ApplyTheme();
    }

    private static Label MakeLabel(string text) => new()
    {
        Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
        Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = ThemeManager.TextPrimary
    };

    private static void EnsureDefaultCommands()
    {
        if (ConfigService.Current.CustomCommands.Count != 0) return;
        ConfigService.Current.CustomCommands.AddRange(new[]
        {
            new CustomCommandConfig
            {
                Name = "Сведения о компьютере",
                Description = "Основные сведения о Windows и компьютере.",
                Script = "Get-ComputerInfo | Select-Object CsName, WindowsProductName, WindowsVersion, OsArchitecture | Format-List",
                SortOrder = 0
            },
            new CustomCommandConfig
            {
                Name = "Свободное место на дисках",
                Description = "Свободное и общее место на локальных дисках.",
                Script = "Get-CimInstance Win32_LogicalDisk -Filter \"DriveType=3\" | Select-Object DeviceID, @{Name='FreeGB';Expression={[math]::Round($_.FreeSpace / 1GB, 2)}}, @{Name='SizeGB';Expression={[math]::Round($_.Size / 1GB, 2)}} | Format-Table -AutoSize",
                SortOrder = 1
            },
            new CustomCommandConfig
            {
                Name = "Сбросить DNS",
                Description = "Очищает кэш DNS-клиента Windows.",
                Script = "Clear-DnsClientCache\nipconfig /flushdns",
                SortOrder = 2
            },
            new CustomCommandConfig
            {
                Name = "Очистить системный Temp",
                Description = "Удаляет временные файлы системной учётной записи.",
                Script = "Get-ChildItem -LiteralPath $env:TEMP -Force -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue\nWrite-Output \"Очистка системного TEMP завершена.\"",
                SortOrder = 3
            }
        });
        ConfigService.Save();
    }

    private void ReloadComputers()
    {
        _computers.Items.Clear();
        var classroom = ConfigService.GetSelectedClassroom();
        if (classroom == null) return;
        foreach (var pc in classroom.Computers)
            _computers.Items.Add(pc, false);
    }

    private void SetAllComputers(bool check)
    {
        for (int i = 0; i < _computers.Items.Count; i++)
            _computers.SetItemChecked(i, check);
    }

    private async Task RunSelectedAsync()
    {
        if (_running || _commands.SelectedItem is not CustomCommandConfig item) return;
        item.Name = _name.Text.Trim();
        item.Description = _description.Text.Trim();
        item.Script = _script.Text;
        item.TimeoutSeconds = (int)_timeout.Value;
        item.RunAs = _runAs.SelectedIndex == 1 ? "LocalSystem" : "InteractiveUser";
        if (string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.Script))
        {
            MessageBox.Show(this, "Укажите название и PowerShell-код сценария.", "Команды", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (!ConfigService.Save()) return;

        var targets = _computers.CheckedItems.Cast<ComputerEntry>().ToList();
        if (targets.Count == 0)
        {
            MessageBox.Show(this, "Отметьте хотя бы один компьютер.", "Команды", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string executionMode = item.RunAs == "LocalSystem" ? "LocalSystem (полные системные права)" : "пользователя Windows в активном сеансе";
        if (MessageBox.Show(this,
            $"Запустить сценарий «{item.Name}» на {targets.Count} ПК от имени {executionMode}?\\n\\n" +
            "Выполняйте только доверенный код. Режим пользователя использует его текущий токен Windows и не обходит UAC.",
            "Подтверждение запуска", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;

        _running = true;
        _run.Enabled = false;
        AppendLog($"Запуск «{item.Name}» на {targets.Count} ПК от {(item.RunAs == "LocalSystem" ? "LocalSystem" : "пользователя Windows")}.");
        int succeeded = 0, failed = 0, completed = 0;
        try
        {
            var tasks = targets.Select(async pc =>
            {
                string address = !string.IsNullOrWhiteSpace(pc.IpAddress) ? pc.IpAddress : pc.HostName;
                try
                {
                    if (!await ComputerAvailabilityService.CheckOnlineAsync(pc, 1500))
                    {
                        Interlocked.Increment(ref failed);
                        AppendLog($"ПРОПУСК · {pc.DisplayName}: агент недоступен, команда не отправлена.");
                        return;
                    }

                    var result = await SecureAgentHttpClient.ExecutePowerShellAsync(address, item.Script, item.TimeoutSeconds, item.RunAs);
                    if (result.Ok) Interlocked.Increment(ref succeeded);
                    else Interlocked.Increment(ref failed);
                    AppendLog($"{(result.Ok ? "УСПЕШНО" : "ОШИБКА")} · {pc.DisplayName} ({address}): {result.Message}");
                    if (result.Data is { } data)
                    {
                        if (!string.IsNullOrWhiteSpace(data.Stdout)) AppendLog($"STDOUT · {pc.DisplayName}:\n{data.Stdout.TrimEnd()}");
                        if (!string.IsNullOrWhiteSpace(data.Stderr)) AppendLog($"STDERR · {pc.DisplayName}:\n{data.Stderr.TrimEnd()}");
                        if (!string.IsNullOrWhiteSpace(data.ScriptSha256)) AppendLog($"SHA256 · {pc.DisplayName}: {data.ScriptSha256} ({data.RunAs})");
                    }
                }
                catch (Exception ex)
                {
                    Interlocked.Increment(ref failed);
                    AppendLog($"ОШИБКА · {pc.DisplayName}: {ex.Message}");
                }
                finally
                {
                    int done = Interlocked.Increment(ref completed);
                    AppendLog($"Прогресс: {done}/{targets.Count}");
                }
            }).ToArray();

            await Task.WhenAll(tasks);
            AppendLog($"Завершено. Успешно: {succeeded}; ошибок/пропусков: {failed}.");
        }
        finally
        {
            _running = false;
            _run.Enabled = true;
        }
    }

    private void AppendLog(string message)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(() => AppendLog(message))); } catch { }
            return;
        }
        _log.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
        _log.SelectionStart = _log.TextLength;
        _log.ScrollToCaret();
    }

    private void ReloadList()
    {
        _loading = true;
        try
        {
            _commands.Items.Clear();
            foreach (var item in ConfigService.Current.CustomCommands.OrderBy(x => x.SortOrder).ThenBy(x => x.Name))
                _commands.Items.Add(item);
        }
        finally { _loading = false; }
    }

    private void LoadSelected()
    {
        if (_loading || _commands.SelectedItem is not CustomCommandConfig item) return;
        _loading = true;
        try
        {
            _name.Text = item.Name;
            _description.Text = item.Description;
            _script.Text = item.Script;
            _timeout.Value = Math.Clamp(item.TimeoutSeconds, 1, 300);
            _runAs.SelectedIndex = item.RunAs == "LocalSystem" ? 1 : 0;
        }
        finally { _loading = false; }
    }

    private void CreateNew()
    {
        var item = new CustomCommandConfig
        {
            SortOrder = ConfigService.Current.CustomCommands.Count == 0 ? 0 : ConfigService.Current.CustomCommands.Max(x => x.SortOrder) + 1
        };
        ConfigService.Current.CustomCommands.Add(item);
        ReloadList();
        _commands.SelectedItem = item;
        _name.Focus();
        _name.SelectAll();
    }

    private void SaveSelected()
    {
        if (_commands.SelectedItem is not CustomCommandConfig item) return;
        if (string.IsNullOrWhiteSpace(_name.Text))
        {
            MessageBox.Show(this, "Укажите название команды.", "Команды", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (string.IsNullOrWhiteSpace(_script.Text))
        {
            MessageBox.Show(this, "Вставьте PowerShell-код команды.", "Команды", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        item.Name = _name.Text.Trim();
        item.Description = _description.Text.Trim();
        item.Script = _script.Text;
        item.TimeoutSeconds = (int)_timeout.Value;
        item.RunAs = _runAs.SelectedIndex == 1 ? "LocalSystem" : "InteractiveUser";
        if (!ConfigService.Save())
        {
            MessageBox.Show(this, "Не удалось сохранить команду в config.json.", "Команды", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        ReloadList();
        _commands.SelectedItem = item;
    }

    private void DeleteSelected()
    {
        if (_commands.SelectedItem is not CustomCommandConfig item) return;
        if (MessageBox.Show(this, $"Удалить команду «{item.Name}»?", "Подтверждение", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        ConfigService.Current.CustomCommands.Remove(item);
        if (!ConfigService.Save())
        {
            MessageBox.Show(this, "Не удалось сохранить изменения.", "Команды", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        ReloadList();
        if (_commands.Items.Count > 0) _commands.SelectedIndex = 0;
        else ClearEditor();
    }

    private void ClearEditor()
    {
        _name.Clear();
        _description.Clear();
        _script.Clear();
        _timeout.Value = 60;
        _runAs.SelectedIndex = 0;
    }

    public void ApplyTheme()
    {
        BackColor = ThemeManager.BgMain;
        _commands.BackColor = ThemeManager.BgInput;
        _commands.ForeColor = ThemeManager.TextPrimary;
        foreach (var box in new[] { _name, _description, _script })
        {
            box.BackColor = ThemeManager.BgInput;
            box.ForeColor = ThemeManager.TextPrimary;
        }
        _computers.BackColor = ThemeManager.BgInput;
        _computers.ForeColor = ThemeManager.TextPrimary;
        _log.BackColor = ThemeManager.BgInput;
        _log.ForeColor = ThemeManager.TextPrimary;
        foreach (var button in new[] { _new, _secureKey, _save, _delete, _run, _selectAll })
        {
            button.FlatStyle = FlatStyle.Flat;
            button.BackColor = button == _save || button == _run ? ThemeManager.AccentBlue : ThemeManager.BgCard;
            button.ForeColor = button == _save || button == _run ? Color.White : ThemeManager.TextPrimary;
            button.FlatAppearance.BorderColor = ThemeManager.BorderSubtle;
            button.Cursor = Cursors.Hand;
        }
    }

    public Task OnClassroomChangedAsync()
    {
        ReloadComputers();
        return Task.CompletedTask;
    }
}
