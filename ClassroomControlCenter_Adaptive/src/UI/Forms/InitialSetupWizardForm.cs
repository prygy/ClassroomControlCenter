namespace test1;

public sealed class InitialSetupWizardForm : Form
{
    private readonly int _existingIndex;
    private readonly ClassroomConfig? _existingClassroom;
    private readonly TextBox txtRoomName;
    private readonly NumericUpDown numComputerCount;
    private readonly TextBox txtIpPrefix;
    private readonly TextBox txtServerPath;
    private readonly DataGridView dgvComputers;

    public InitialSetupWizardForm(
        ClassroomConfig? existingClassroom = null,
        string? serverRootPath = null,
        int existingIndex = -1)
    {
        _existingClassroom = existingClassroom;
        _existingIndex = existingIndex;

        Text = "Первоначальная настройка кабинета — Classroom Control Center";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = true;
        Size = new Size(980, 720);
        MinimumSize = new Size(900, 650);
        Font = new Font("Segoe UI", 9F);
        BackColor = ThemeManager.BgMain;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18),
            ColumnCount = 1,
            RowCount = 4,
            BackColor = ThemeManager.BgMain
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 132));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));

        var header = new Panel { Dock = DockStyle.Fill };
        var title = new Label
        {
            Text = existingClassroom == null ? "Настройка кабинета" : "Настройка кабинета",
            Font = new Font("Segoe UI", 17F, FontStyle.Bold),
            ForeColor = ThemeManager.TextPrimary,
            Location = new Point(0, 0),
            Size = new Size(700, 32)
        };
        var subtitle = new Label
        {
            Text = "Укажите сеть, количество ученических ПК и полный путь к папке кабинета",
            Font = new Font("Segoe UI", 9F),
            ForeColor = ThemeManager.TextSecondary,
            Location = new Point(2, 36),
            Size = new Size(800, 22)
        };
        header.Controls.Add(title);
        header.Controls.Add(subtitle);

        var fields = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 2,
            Padding = new Padding(0, 4, 0, 4)
        };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34F));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28F));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
        fields.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
        fields.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));

        txtRoomName = AddField(fields, "Название кабинета", 0, 0);
        numComputerCount = new NumericUpDown
        {
            Minimum = 1,
            Maximum = 200,
            Value = Math.Max(1, Math.Min(200,
                existingClassroom?.Computers?.Count > 0 ? existingClassroom.Computers.Count : 15)),
            Dock = DockStyle.Top,
            Font = new Font("Segoe UI", 10F)
        };
        fields.Controls.Add(CreateFieldPanel("Количество ученических ПК", numComputerCount), 1, 0);

        txtIpPrefix = AddField(fields, "Префикс IPv4 (можно изменить)", 2, 0);
        txtServerPath = AddField(fields, "Полный путь к папке кабинета (внутри папки дней недели)", 0, 1, 3);

        txtRoomName.Text = existingClassroom?.Name ?? "204";
        txtServerPath.Text = !string.IsNullOrWhiteSpace(existingClassroom?.ServerPath)
            ? existingClassroom.ServerPath
            : !string.IsNullOrWhiteSpace(existingClassroom?.ServerFolderName)
                ? Path.Combine(serverRootPath ?? @"\\Server\группы", existingClassroom.ServerFolderName)
                : serverRootPath ?? @"\\Server\группы\Группы_резидентов_204";
        txtIpPrefix.Text = DetectActiveIpv4Prefix();

        if (existingClassroom?.Computers?.FirstOrDefault()?.IpAddress is string firstIp)
        {
            var parts = firstIp.Split('.');
            if (parts.Length == 4)
                txtIpPrefix.Text = string.Join(".", parts.Take(3)) + ".";
        }

        dgvComputers = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            EnableHeadersVisualStyles = false,
            ColumnHeadersHeight = 32,
            RowTemplate = { Height = 28 },
            Font = new Font("Segoe UI", 9F),
            BackgroundColor = ThemeManager.BgCard,
            BorderStyle = BorderStyle.FixedSingle
        };
        dgvComputers.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "display", HeaderText = "Имя в CCC", FillWeight = 36
        });
        dgvComputers.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "host", HeaderText = "Имя компьютера (HostName)", FillWeight = 38
        });
        dgvComputers.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "lastOctet", HeaderText = "Последний октет IP", FillWeight = 26
        });
        dgvComputers.DefaultCellStyle.BackColor = ThemeManager.BgInput;
        dgvComputers.DefaultCellStyle.ForeColor = ThemeManager.TextPrimary;
        dgvComputers.ColumnHeadersDefaultCellStyle.BackColor = ThemeManager.BgCard;
        dgvComputers.ColumnHeadersDefaultCellStyle.ForeColor = ThemeManager.TextPrimary;

        if (existingClassroom?.Computers?.Count > 0)
        {
            foreach (var pc in existingClassroom.Computers)
            {
                string last = pc.IpAddress?.Split('.').LastOrDefault() ?? "";
                dgvComputers.Rows.Add(pc.DisplayName, pc.HostName, last);
            }
        }
        NormalizeExistingRows();
        ResizeComputerRows((int)numComputerCount.Value);
        numComputerCount.ValueChanged += (_, _) => ResizeComputerRows((int)numComputerCount.Value);

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(0, 10, 0, 0)
        };
        var btnSave = new Button
        {
            Text = "Сохранить настройки",
            Width = 170,
            Height = 34,
            FlatStyle = FlatStyle.Flat,
            BackColor = ThemeManager.AccentBlue,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            DialogResult = DialogResult.None
        };
        btnSave.FlatAppearance.BorderSize = 0;
        btnSave.Click += (_, _) => SaveWizard();
        var btnCancel = new Button
        {
            Text = "Отмена",
            Width = 100,
            Height = 34,
            FlatStyle = FlatStyle.Flat,
            BackColor = ThemeManager.BgCard,
            ForeColor = ThemeManager.TextPrimary,
            DialogResult = DialogResult.Cancel
        };
        footer.Controls.Add(btnSave);
        footer.Controls.Add(btnCancel);

        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(fields, 0, 1);
        layout.Controls.Add(dgvComputers, 0, 2);
        layout.Controls.Add(footer, 0, 3);
        Controls.Add(layout);

        AcceptButton = btnSave;
        CancelButton = btnCancel;
    }

    private static Panel CreateFieldPanel(string labelText, Control editor)
    {
        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 10, 5) };
        var label = new Label
        {
            Text = labelText,
            Dock = DockStyle.Top,
            Height = 23,
            ForeColor = ThemeManager.TextSecondary,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
        };
        editor.Dock = DockStyle.Top;
        panel.Controls.Add(editor);
        panel.Controls.Add(label);
        return panel;
    }

    private static TextBox AddField(TableLayoutPanel layout, string label, int column, int row, int columnSpan = 1)
    {
        var textBox = new TextBox { Font = new Font("Segoe UI", 10F) };
        layout.Controls.Add(CreateFieldPanel(label, textBox), column, row);
        if (columnSpan > 1)
            layout.SetColumnSpan(layout.Controls[layout.Controls.Count - 1], columnSpan);
        return textBox;
    }

    private void ResizeComputerRows(int count)
    {
        if (dgvComputers.IsCurrentCellInEditMode)
            dgvComputers.EndEdit();

        // Не перенумеровываем существующие строки: новые получают первые свободные имена и IP.
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedOctets = new HashSet<int>();
        foreach (DataGridViewRow row in dgvComputers.Rows)
        {
            string display = row.Cells["display"].Value?.ToString()?.Trim() ?? "";
            string host = row.Cells["host"].Value?.ToString()?.Trim() ?? "";
            if (!string.IsNullOrWhiteSpace(display)) usedNames.Add(display);
            if (!string.IsNullOrWhiteSpace(host)) usedNames.Add(host);
            if (int.TryParse(row.Cells["lastOctet"].Value?.ToString(), out int octet)) usedOctets.Add(octet);
        }

        while (dgvComputers.Rows.Count > count)
            dgvComputers.Rows.RemoveAt(dgvComputers.Rows.Count - 1);

        while (dgvComputers.Rows.Count < count)
        {
            string name = NextStudentName(usedNames);
            int octet = NextFreeOctet(usedOctets);
            if (octet < 0)
            {
                MessageBox.Show("В выбранной подсети закончились свободные IP-адреса.", "Недостаточно IP-адресов", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                break;
            }
            usedNames.Add(name);
            usedOctets.Add(octet);
            dgvComputers.Rows.Add(name, name, octet.ToString());
        }
        NormalizeExistingRows();
    }

    private void NormalizeExistingRows()
    {
        var usedDisplay = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedOctets = new HashSet<int>();
        foreach (DataGridViewRow row in dgvComputers.Rows)
        {
            string display = row.Cells["display"].Value?.ToString()?.Trim() ?? "";
            string host = row.Cells["host"].Value?.ToString()?.Trim() ?? "";
            string lastText = row.Cells["lastOctet"].Value?.ToString()?.Trim() ?? "";
            bool displayDuplicate = string.IsNullOrWhiteSpace(display) || usedDisplay.Contains(display);
            bool hostDuplicate = string.IsNullOrWhiteSpace(host) || usedHosts.Contains(host);

            if (displayDuplicate || hostDuplicate)
            {
                if (string.Equals(display, host, StringComparison.OrdinalIgnoreCase) ||
                    string.IsNullOrWhiteSpace(display) || string.IsNullOrWhiteSpace(host))
                {
                    string uniqueName = NextStudentName(new HashSet<string>(
                        usedDisplay.Concat(usedHosts), StringComparer.OrdinalIgnoreCase));
                    display = uniqueName;
                    host = uniqueName;
                }
                else
                {
                    if (displayDuplicate)
                        display = NextStudentName(new HashSet<string>(usedDisplay.Concat(usedHosts), StringComparer.OrdinalIgnoreCase));
                    if (hostDuplicate)
                        host = NextStudentName(new HashSet<string>(usedDisplay.Concat(usedHosts).Append(display), StringComparer.OrdinalIgnoreCase));
                }
                row.Cells["display"].Value = display;
                row.Cells["host"].Value = host;
            }

            usedDisplay.Add(display);
            usedHosts.Add(host);
            if (!int.TryParse(lastText, out int octet) || octet < 1 || octet > 254 || !usedOctets.Add(octet))
            {
                octet = NextFreeOctet(usedOctets);
                if (octet < 0) continue;
                usedOctets.Add(octet);
                row.Cells["lastOctet"].Value = octet.ToString();
            }
        }
    }

    private static string NextStudentName(HashSet<string> usedNames)
    {
        int maxNumber = usedNames
            .Select(name => name.StartsWith("Student", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(name.Substring(7), out int number) ? number : 0)
            .DefaultIfEmpty(0)
            .Max();
        for (int number = maxNumber + 1; number <= 999; number++)
        {
            string candidate = $"Student{number:D2}";
            if (!usedNames.Contains(candidate)) return candidate;
        }
        throw new InvalidOperationException("Не удалось подобрать уникальное имя компьютера.");
    }
    private static int NextFreeOctet(HashSet<int> usedOctets)
    {
        int start = Math.Max(21, usedOctets.DefaultIfEmpty(20).Max() + 1);
        for (int octet = start; octet <= 254; octet++)
            if (!usedOctets.Contains(octet)) return octet;
        for (int octet = 21; octet < start && octet <= 254; octet++)
            if (!usedOctets.Contains(octet)) return octet;
        return -1;
    }
    private void SaveWizard()
    {
        string roomName = txtRoomName.Text.Trim();
        string root = txtServerPath.Text.Trim().TrimEnd('\\', '/');
        string prefix = txtIpPrefix.Text.Trim();

        if (string.IsNullOrWhiteSpace(roomName) || string.IsNullOrWhiteSpace(root))
        {
            MessageBox.Show("Заполните название кабинета и полный путь к папке кабинета.",
                "Проверка настроек", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (!prefix.EndsWith('.'))
            prefix += ".";
        var octets = prefix.TrimEnd('.').Split('.');
        if (octets.Length != 3 || octets.Any(x =>
            !byte.TryParse(x, out _)))
        {
            MessageBox.Show("Укажите первые три октета IPv4 через точку, например 192.168.0. или 192.168.1.",
                "Проверка IP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        dgvComputers.EndEdit();
        if (dgvComputers.Rows.Count != (int)numComputerCount.Value)
        {
            ResizeComputerRows((int)numComputerCount.Value);
            dgvComputers.EndEdit();
        }
        var computers = new List<ComputerEntry>();
        var usedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedIps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (DataGridViewRow row in dgvComputers.Rows)
        {
            string display = row.Cells["display"].Value?.ToString()?.Trim() ?? "";
            string host = row.Cells["host"].Value?.ToString()?.Trim() ?? "";
            string last = row.Cells["lastOctet"].Value?.ToString()?.Trim() ?? "";

            if (string.IsNullOrWhiteSpace(display) || string.IsNullOrWhiteSpace(host) ||
                !byte.TryParse(last, out byte lastOctet) || lastOctet == 0 || lastOctet == 255)
            {
                MessageBox.Show("Проверьте имена компьютеров и последние числа IP-адресов (1–254).",
                    "Проверка списка ПК", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string ip = prefix + lastOctet;
            if (!usedHosts.Add(host) || !usedIps.Add(ip))
            {
                MessageBox.Show("Имена компьютеров и IP-адреса должны быть уникальными.",
                    "Проверка списка ПК", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            computers.Add(new ComputerEntry
            {
                DisplayName = display,
                HostName = host,
                IpAddress = ip
            });
        }

        if (!Directory.Exists(root))
        {
            if (MessageBox.Show(
                $"Папка не найдена:\\n{root}\\n\\nСохранить этот путь всё равно?",
                "Проверка папки работ", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
        }

        var classroom = new ClassroomConfig
        {
            Name = roomName,
            ServerFolderName = string.Empty,
            ServerPath = root,
            ServerGroups = _existingClassroom?.ServerGroups != null
                ? new List<string>(_existingClassroom.ServerGroups)
                : new List<string>(),
            Computers = computers
        };

        try
        {
            ConfigService.SaveWizardResult(root, classroom, _existingIndex);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Не удалось сохранить настройки кабинета:\n{ex.Message}",
                "Ошибка сохранения", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static string ExtractRoomCode(string value)
    {
        string digits = new string(value.Where(char.IsDigit).ToArray());
        return string.IsNullOrWhiteSpace(digits) ? "new" : digits;
    }

    private static bool IsPrivateIpv4(System.Net.IPAddress address)
    {
        byte[] b = address.GetAddressBytes();
        return b.Length == 4 && (b[0] == 10 ||
            (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
            (b[0] == 192 && b[1] == 168));
    }

    private static string DetectActiveIpv4Prefix()
    {
        try
        {
            var candidates = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                    (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                     n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211))
                .SelectMany(n =>
                {
                    var properties = n.GetIPProperties();
                    bool hasGateway = properties.GatewayAddresses.Any(g =>
                        g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
                        !g.Address.Equals(System.Net.IPAddress.Any));
                    return properties.UnicastAddresses
                        .Where(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                        .Select(a => new { Address = a.Address, HasGateway = hasGateway, Type = n.NetworkInterfaceType });
                })
                .Where(x => !System.Net.IPAddress.IsLoopback(x.Address) &&
                    !x.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal) &&
                    IsPrivateIpv4(x.Address))
                .OrderByDescending(x => x.Address.ToString().StartsWith("192.168.", StringComparison.Ordinal))
                .ThenByDescending(x => x.HasGateway)
                .ThenBy(x => x.Type == NetworkInterfaceType.Ethernet ? 0 : 1)
                .ToList();

            if (candidates.Count > 0)
            {
                var parts = candidates[0].Address.ToString().Split('.');
                if (parts.Length == 4)
                    return string.Join(".", parts.Take(3)) + ".";
            }
        }
        catch { }

        return "192.168.1.";
    }
}
