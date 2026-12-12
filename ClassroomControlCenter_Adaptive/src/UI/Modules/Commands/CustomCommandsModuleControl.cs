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
    private readonly Button _save = new();
    private readonly Button _delete = new();
    private readonly Button _new = new();
    private readonly Button _secureKey = new();
    private bool _loading;

    public string ModuleTitle => "Команды";
    public string ModuleSubtitle => "Создание и редактирование пользовательских PowerShell-команд";

    public CustomCommandsModuleControl()
    {
        BuildUi();
        ReloadList();
        if (_commands.Items.Count > 0) _commands.SelectedIndex = 0;
        else ClearEditor();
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

        var editor = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8, Padding = new Padding(12), BackColor = ThemeManager.BgCard };
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        editor.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));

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
        actions.Controls.Add(_save);
        actions.Controls.Add(_delete);
        editor.Controls.Add(actions, 0, 7);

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
        foreach (var button in new[] { _new, _secureKey, _save, _delete })
        {
            button.FlatStyle = FlatStyle.Flat;
            button.BackColor = button == _save ? ThemeManager.AccentBlue : ThemeManager.BgCard;
            button.ForeColor = button == _save ? Color.White : ThemeManager.TextPrimary;
            button.FlatAppearance.BorderColor = ThemeManager.BorderSubtle;
            button.Cursor = Cursors.Hand;
        }
    }

    public Task OnClassroomChangedAsync() => Task.CompletedTask;
}
