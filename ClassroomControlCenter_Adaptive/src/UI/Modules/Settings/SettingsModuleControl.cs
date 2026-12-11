namespace test1;

public class SettingsModuleControl : UserControl, IAdminModule
    {
        public string ModuleTitle => "Настройка кабинета";
        public string ModuleSubtitle => $"Сеть, {GetCurrentComputerCount()} компьютеров";

        private readonly Action _onConfigSaved;

        private Panel cardGeneral;
        private TextBox txtServerRoot;

        private Panel cardRooms;
        private ListBox lstClassrooms;
        private TextBox txtRoomName;
        private Button btnAddRoom;
        private Button btnRemoveRoom;

        private TabControl tabRoomDetails;
        private TabPage tabComputers;

        private DataGridView dgvRoomComputers;
        private Panel pnlCompBottom;
        private Button btnAddPc;
        private Button btnRemovePc;


        private Button btnSaveAll;
        private Button btnWizard;
        private Button btnExport;
        private Button btnImport;
        private Button btnMore;
        private bool isLoadingRoom = false;

        public SettingsModuleControl(Action onConfigSaved)
        {
            _onConfigSaved = onConfigSaved;
            SetupUI();
        }

        private void SetupUI()
        {
            this.Padding = new Padding(14);

            // --- 1. ВЕРХНЯЯ КАРТОЧКА ОБЩИХ ПАРАМЕТРОВ ---
            cardGeneral = new Panel
            {
                Dock = DockStyle.Top,
                Height = 72,
                Padding = new Padding(10, 8, 10, 8)
            };
            cardGeneral.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                ThemeManager.DrawRoundedBox(e.Graphics, new Rectangle(0, 0, cardGeneral.Width - 1, cardGeneral.Height - 1), 10, ThemeManager.BgCard, ThemeManager.BorderSubtle);
            };

            var topGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Color.Transparent
            };
            topGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58F));
            topGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42F));
            topGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            topGrid.Controls.Add(CreateFieldCell("Путь к папке кабинета:", out txtServerRoot), 0, 0);

            var pnlSaveWrap = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(2, 10, 0, 0),
                Margin = Padding.Empty
            };
            btnSaveAll = new VisibleTextButton { Text = "Сохранить", TextAlign = ContentAlignment.MiddleCenter, AutoSize = false, AutoEllipsis = false, UseMnemonic = false, FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false, BackColor = ThemeManager.AccentBlue, ForeColor = Color.White, Font = new Font("Segoe UI", 9F, FontStyle.Bold), Cursor = Cursors.Hand, FlatAppearance = { BorderSize = 0, MouseOverBackColor = ThemeManager.AccentBlue, MouseDownBackColor = ThemeManager.AccentBlue } };
            btnSaveAll.Size = new Size(82, 34);
            btnSaveAll.Margin = new Padding(0, 0, 3, 0);
            btnSaveAll.Click += (s, e) =>
            {
                CommitCurrentComputersGrid();

                ConfigService.Current.ServerRootPath = txtServerRoot.Text.Trim();
                if (ConfigService.GetSelectedClassroom() is ClassroomConfig saveRoom)
                {
                    saveRoom.ServerPath = txtServerRoot.Text.Trim();
                    saveRoom.ServerFolderName = string.Empty;
                }
                ConfigService.Save();
                _onConfigSaved?.Invoke();
                MessageBox.Show("Настройки и списки ПК сохранены!", "Сохранено", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            btnWizard = ThemeManager.CreateActionButton("Мастер", Point.Empty, new Size(64, 34));
            btnWizard.Margin = new Padding(0, 0, 3, 0);
            btnWizard.Click += (_, _) => RunSetupWizard();

            btnExport = ThemeManager.CreateActionButton("Экспорт", Point.Empty, new Size(84, 34));
            btnExport.Margin = new Padding(0, 0, 3, 0);
            btnExport.Click += (_, _) => ExportConfiguration();

            btnImport = ThemeManager.CreateActionButton("Импорт", Point.Empty, new Size(78, 34));
            btnImport.Margin = Padding.Empty;
            btnImport.Click += (_, _) => ImportConfiguration();

            pnlSaveWrap.Controls.Add(btnSaveAll);

            btnMore = ThemeManager.CreateActionButton("Дополнительные настройки ▾", Point.Empty, new Size(190, 34));
            btnMore.Margin = Padding.Empty;
            var advancedMenu = new ContextMenuStrip();
            advancedMenu.Items.Add("Мастер настройки", null, (_, _) => RunSetupWizard());
            advancedMenu.Items.Add("Экспорт конфигурации", null, (_, _) => ExportConfiguration());
            advancedMenu.Items.Add("Импорт конфигурации", null, (_, _) => ImportConfiguration());
            btnMore.Click += (_, _) => advancedMenu.Show(btnMore, new Point(0, btnMore.Height));
            pnlSaveWrap.Controls.Add(btnMore);
            topGrid.Controls.Add(pnlSaveWrap, 1, 0);

            cardGeneral.Controls.Add(topGrid);

            var spacer = new Panel { Dock = DockStyle.Top, Height = 10 };

            // --- 2. НИЖНЯЯ КАРТОЧКА КАБИНЕТОВ ---
            cardRooms = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(10)
            };
            cardRooms.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                ThemeManager.DrawRoundedBox(e.Graphics, new Rectangle(0, 0, cardRooms.Width - 1, cardRooms.Height - 1), 10, ThemeManager.BgCard, ThemeManager.BorderSubtle);
            };

            // Левая колонка выбора кабинета
            var pnlLeftRoom = new Panel
            {
                Dock = DockStyle.Top,
                Height = 52,
                Padding = new Padding(0, 0, 0, 4)
            };

            Label lblCab = new Label
            {
                Text = "КАБИНЕТЫ",
                Dock = DockStyle.Top,
                Height = 20,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold)
            };

            lstClassrooms = new ListBox
            {
                Dock = DockStyle.Top,
                Height = 115
            };
            lstClassrooms.SelectedIndexChanged += LstClassrooms_SelectedIndexChanged;

            var pnlRoomBtns = new Panel
            {
                Dock = DockStyle.Top,
                Height = 34,
                Padding = new Padding(0, 4, 0, 2)
            };

            btnAddRoom = ThemeManager.CreateActionButton("+ Кабинет", new Point(0, 4), new Size(80, 26));
            btnAddRoom.Click += (s, e) =>
            {
                var newRoom = new ClassroomConfig
                {
                    Name = $"Кабинет {ConfigService.Current.Classrooms.Count + 1}",
                    ServerFolderName = "Группы_резидентов_new",
                    ServerGroups = new List<string>(),
                    Computers = new List<ComputerEntry>()
                };
                ConfigService.Current.Classrooms.Add(newRoom);
                lstClassrooms.Items.Add(newRoom);
                lstClassrooms.SelectedItem = newRoom;
            };

            btnRemoveRoom = ThemeManager.CreateActionButton("Удалить", new Point(85, 4), new Size(80, 26));
            btnRemoveRoom.Click += (s, e) =>
            {
                if (lstClassrooms.SelectedItem is ClassroomConfig c && ConfigService.Current.Classrooms.Count > 1)
                {
                    if (MessageBox.Show($"Удалить «{c.Name}»?", "Подтверждение", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    {
                        ConfigService.Current.Classrooms.Remove(c);
                        lstClassrooms.Items.Remove(c);
                        lstClassrooms.SelectedIndex = 0;
                    }
                }
            };
            pnlRoomBtns.Controls.Add(btnAddRoom);
            pnlRoomBtns.Controls.Add(btnRemoveRoom);

            var pnlRoomName = CreateFieldCell("Название кабинета:", out txtRoomName);
            pnlRoomName.Dock = DockStyle.Top;
            pnlRoomName.Height = 48;
            txtRoomName.TextChanged += (s, e) =>
            {
                if (isLoadingRoom) return;
                if (lstClassrooms.SelectedItem is ClassroomConfig c)
                {
                    c.Name = txtRoomName.Text;
                    int idx = lstClassrooms.SelectedIndex;
                    lstClassrooms.Items[idx] = c;
                }
            };

            pnlLeftRoom.Controls.Add(pnlRoomName);
            lstClassrooms.Visible = false;
            pnlRoomBtns.Visible = false;
            lblCab.Visible = false;

            // Правая часть с вкладками
            tabRoomDetails = new TabControl
            {
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };

            tabComputers = new TabPage("🖥️ Компьютеры") { Padding = new Padding(6) };
            SetupComputersTab(tabComputers);
            tabRoomDetails.TabPages.Add(tabComputers);

            cardRooms.Controls.Add(tabRoomDetails);
            cardRooms.Controls.Add(pnlLeftRoom);

            this.Controls.Add(cardRooms);
            this.Controls.Add(spacer);
            this.Controls.Add(cardGeneral);
        }

        private Panel CreateFieldCell(string labelText, out TextBox box)
        {
            var p = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 6, 0) };
            var lbl = new Label
            {
                Text = labelText,
                Dock = DockStyle.Top,
                Height = 18,
                Font = new Font("Segoe UI", 7.8F, FontStyle.Bold)
            };
            box = new TextBox { Dock = DockStyle.Top };
            p.Controls.Add(box);
            p.Controls.Add(lbl);
            return p;
        }

        private void SetupComputersTab(TabPage page)
        {
            pnlCompBottom = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 36,
                Padding = new Padding(0, 6, 0, 0)
            };

            btnAddPc = ThemeManager.CreateActionButton("+ ПК", new Point(0, 6), new Size(70, 28));
            btnAddPc.Visible = true;
            btnAddPc.Click += (s, e) => AddComputerRowToGrid();
            pnlCompBottom.Controls.Add(btnAddPc);

            btnRemovePc = ThemeManager.CreateActionButton("Удалить", new Point(76, 6), new Size(80, 28));
            btnRemovePc.Visible = true;
            btnRemovePc.Click += (s, e) =>
            {
                if (dgvRoomComputers.CurrentRow == null || dgvRoomComputers.CurrentRow.IsNewRow) return;
                int index = dgvRoomComputers.CurrentRow.Index;
                dgvRoomComputers.Rows.RemoveAt(index);
                RenumberComputerRows();
                _onConfigSaved?.Invoke();
            };
            pnlCompBottom.Controls.Add(btnRemovePc);

            dgvRoomComputers = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                EnableHeadersVisualStyles = false,
                ColumnHeadersHeight = 28,
                RowTemplate = { Height = 23 },
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular)
            };

            var colNum = new DataGridViewTextBoxColumn
            {
                Name = "colNum",
                HeaderText = "№",
                ReadOnly = true,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                Width = 34
            };
            var colDisp = new DataGridViewTextBoxColumn { Name = "colDisplay", HeaderText = "Имя в списке", FillWeight = 34 };
            var colIp = new DataGridViewTextBoxColumn { Name = "colIp", HeaderText = "IP-адрес", FillWeight = 52 };

            dgvRoomComputers.Columns.AddRange(colNum, colDisp, colIp);

            page.Controls.Add(dgvRoomComputers);
            page.Controls.Add(pnlCompBottom);
        }

        public void PersistSettingsOnExit()
        {
            try
            {
                if (txtServerRoot != null && !string.IsNullOrWhiteSpace(txtServerRoot.Text))
                    ConfigService.Current.ServerRootPath = txtServerRoot.Text.Trim();
                if (ConfigService.GetSelectedClassroom() is ClassroomConfig currentRoom)
                {
                    currentRoom.ServerPath = txtServerRoot.Text.Trim();
                    currentRoom.ServerFolderName = string.Empty;
                }
                if (lstClassrooms != null && lstClassrooms.SelectedIndex >= 0)
                    ConfigService.Current.SelectedClassroomIndex = lstClassrooms.SelectedIndex;
                ConfigService.Save();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Не удалось сохранить настройки при выходе: {ex.Message}",
                    "Ошибка сохранения", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        public void ApplyTheme()
        {
            this.BackColor = ThemeManager.BgMain;
            cardGeneral.BackColor = ThemeManager.BgMain;
            cardGeneral.Invalidate();
            cardRooms.BackColor = ThemeManager.BgMain;
            cardRooms.Invalidate();

            tabComputers.BackColor = ThemeManager.BgCard;
            pnlCompBottom.BackColor = ThemeManager.BgCard;

            ApplyThemeToContainer(cardGeneral);
            ApplyThemeToContainer(cardRooms);

            ThemeManager.StyleDataGridView(dgvRoomComputers);
            dgvRoomComputers.BackgroundColor = ThemeManager.BgInput;
            dgvRoomComputers.DefaultCellStyle.BackColor = ThemeManager.BgInput;
            dgvRoomComputers.DefaultCellStyle.SelectionForeColor = ThemeManager.AccentBlue;

            ThemeManager.StyleButton(btnSaveAll, ThemeManager.AccentBlue, Color.White);
            ThemeManager.StyleButton(btnWizard, ThemeManager.SelectBg, ThemeManager.AccentBlue);
            ThemeManager.StyleButton(btnExport, ThemeManager.SelectBg, ThemeManager.AccentBlue);
            ThemeManager.StyleButton(btnImport, ThemeManager.SelectBg, ThemeManager.AccentBlue);
            btnSaveAll.Text = "Сохранить";
            btnSaveAll.UseVisualStyleBackColor = false;
            btnSaveAll.BackColor = ThemeManager.AccentBlue;
            btnSaveAll.ForeColor = Color.White;
            btnSaveAll.FlatStyle = FlatStyle.Flat;
            btnSaveAll.FlatAppearance.BorderSize = 0;
            btnSaveAll.TextAlign = ContentAlignment.MiddleCenter;
            btnSaveAll.AutoEllipsis = false;
            btnSaveAll.UseMnemonic = false;
            btnSaveAll.Invalidate();
            ThemeManager.StyleButton(btnAddRoom, ThemeManager.AccentGreen, Color.White);
            ThemeManager.StyleButton(btnRemoveRoom, ThemeManager.AccentRed, Color.White);

            ThemeManager.StyleButton(btnAddPc, ThemeManager.AccentGreen, Color.White);
            ThemeManager.StyleButton(btnRemovePc, ThemeManager.AccentRed, Color.White);

            ThemeManager.StyleButton(btnMore, ThemeManager.SelectBg, ThemeManager.AccentBlue);
        }

        private void ApplyThemeToContainer(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is Label l) l.ForeColor = ThemeManager.TextSecondary;
                else if (c is TextBox t) { t.BackColor = ThemeManager.BgInput; t.ForeColor = ThemeManager.TextPrimary; }
                else if (c is ListBox lb) { lb.BackColor = ThemeManager.BgInput; lb.ForeColor = ThemeManager.TextPrimary; }
                else if (c is TabControl tc)
                {
                    tc.BackColor = ThemeManager.BgCard;
                    foreach (TabPage page in tc.TabPages)
                    {
                        page.BackColor = ThemeManager.BgCard;
                        ApplyThemeToContainer(page);
                    }
                }
                else if (c.HasChildren) ApplyThemeToContainer(c);
            }
        }

        private void RunSetupWizard()
        {
                var configuredRoom = ConfigService.GetSelectedClassroom();
                bool hasExistingSettings = configuredRoom != null &&
                    (configuredRoom.Computers?.Count > 0 ||
                     !string.IsNullOrWhiteSpace(configuredRoom.ServerPath) ||
                     !string.IsNullOrWhiteSpace(configuredRoom.ServerFolderName));

                if (hasExistingSettings &&
                    MessageBox.Show(
                        "Первоначальная настройка уже выполнена.\n\nПовторный запуск мастера заменит текущие настройки кабинета: список компьютеров, IP-адреса и путь к папке. Продолжить?",
                        "Повторная настройка кабинета",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;

                int selectedIndex = lstClassrooms.SelectedIndex;
                var selectedRoom = ConfigService.GetSelectedClassroom();
                string currentPath = selectedRoom == null ? txtServerRoot.Text.Trim() : GetClassroomPath(selectedRoom);
                using var wizard = new InitialSetupWizardForm(
                    selectedRoom, currentPath, selectedIndex);
                if (wizard.ShowDialog(FindForm()) == DialogResult.OK)
                {
                    _ = OnClassroomChangedAsync();
                    _onConfigSaved?.Invoke();
                }
            
        }

        private void ExportConfiguration()
        {
                CommitCurrentComputersGrid();
                ConfigService.Current.ServerRootPath = txtServerRoot.Text.Trim();
                if (ConfigService.GetSelectedClassroom() is ClassroomConfig exportRoom)
                {
                    exportRoom.ServerPath = txtServerRoot.Text.Trim();
                    exportRoom.ServerFolderName = string.Empty;
                }
                using var dialog = new SaveFileDialog
                {
                    Title = "Экспорт конфигурации CCC",
                    Filter = "Конфигурация CCC (*.json)|*.json",
                    FileName = "ClassroomControlCenter-config.json",
                    AddExtension = true,
                    DefaultExt = "json"
                };
                if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
                    ConfigService.ExportToFile(dialog.FileName);
            
        }

        private void ImportConfiguration()
        {
                using var dialog = new OpenFileDialog
                {
                    Title = "Импорт конфигурации CCC",
                    Filter = "Конфигурация CCC (*.json)|*.json|Все файлы (*.*)|*.*",
                    CheckFileExists = true
                };
                if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;

                AppConfig? imported;
                try
                {
                    imported = ConfigService.ReadConfigFile(dialog.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Не удалось прочитать файл конфигурации:\n{ex.Message}",
                        "Импорт", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                if (imported == null)
                {
                    MessageBox.Show("Файл не содержит корректную конфигурацию кабинета.",
                        "Импорт", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                string roomNames = string.Join(", ", imported.Classrooms.Select(c => c.Name));
                if (MessageBox.Show(
                    $"В файле найдены настройки: {roomNames}.\n\nЗаменить текущую конфигурацию CCC?",
                    "Подтверждение импорта", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;

                try
                {
                    CommitCurrentComputersGrid();
                    ConfigService.Current.ServerRootPath = txtServerRoot.Text.Trim();
                    if (!ConfigService.Save()) return;

                    string backupPath = ConfigService.CreateBackup();
                    ConfigService.ReplaceCurrent(imported);
                    _onConfigSaved?.Invoke();
                    _ = OnClassroomChangedAsync();
                    MessageBox.Show($"Конфигурация импортирована.\nРезервная копия сохранена:\n{backupPath}",
                        "Импорт завершён", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Импорт не выполнен: {ex.Message}",
                        "Ошибка импорта", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            
        }

        private int GetCurrentComputerCount()
        {
            if (dgvRoomComputers != null && lstClassrooms?.SelectedItem is ClassroomConfig)
                return dgvRoomComputers.Rows.Count;
            return ConfigService.GetSelectedClassroom()?.Computers?.Count ?? 0;
        }

        public Task OnClassroomChangedAsync()
        {
            lstClassrooms.Items.Clear();
            foreach (var c in ConfigService.Current.Classrooms)
                lstClassrooms.Items.Add(c);

            if (lstClassrooms.Items.Count > 0)
                lstClassrooms.SelectedIndex = Math.Max(0, Math.Min(ConfigService.Current.SelectedClassroomIndex, lstClassrooms.Items.Count - 1));
            else
                txtServerRoot.Text = ConfigService.Current.ServerRootPath;

            return Task.CompletedTask;
        }

        private void LstClassrooms_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (!isLoadingRoom && lstClassrooms.SelectedIndex >= 0)
                ConfigService.Current.SelectedClassroomIndex = lstClassrooms.SelectedIndex;

            if (lstClassrooms.SelectedItem is ClassroomConfig c)
            {
                isLoadingRoom = true;
                txtRoomName.Text = c.Name;
                txtServerRoot.Text = GetClassroomPath(c);
                RefreshComputersGrid(c);
                isLoadingRoom = false;
            }
        }

        private static string GetClassroomPath(ClassroomConfig c)
        {
            if (!string.IsNullOrWhiteSpace(c.ServerPath)) return c.ServerPath;
            if (string.IsNullOrWhiteSpace(c.ServerFolderName)) return ConfigService.Current.ServerRootPath;
            return Path.Combine(ConfigService.Current.ServerRootPath.TrimEnd('\\'), c.ServerFolderName.Trim('\\'));
        }

        private void RefreshComputersGrid(ClassroomConfig c)
        {
            string prefix = c.Computers.FirstOrDefault()?.IpAddress;
            prefix = prefix != null && prefix.Split('.').Length == 4
                ? string.Join(".", prefix.Split('.').Take(3)) + "."
                : "192.168.1.";
            dgvRoomComputers.Rows.Clear();
            tabComputers.Text = $"🖥️ Компьютеры ({c.Computers.Count} ПК)";
            for (int i = 0; i < c.Computers.Count; i++)
            {
                var pc = c.Computers[i];
                int rowIndex = dgvRoomComputers.Rows.Add(i + 1, pc.DisplayName, pc.IpAddress);
                dgvRoomComputers.Rows[rowIndex].Tag = pc.HostName;
            }
        }

        private void AddComputerRowToGrid()
        {
            if (dgvRoomComputers == null) return;

            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var usedOctets = new HashSet<int>();
            string prefix = "192.168.1.";

            foreach (DataGridViewRow row in dgvRoomComputers.Rows)
            {
                string display = row.Cells["colDisplay"].Value?.ToString()?.Trim() ?? "";
                string host = row.Tag?.ToString()?.Trim() ?? "";
                string ip = row.Cells["colIp"].Value?.ToString()?.Trim() ?? "";
                if (!string.IsNullOrWhiteSpace(display)) usedNames.Add(display);
                if (!string.IsNullOrWhiteSpace(host)) usedNames.Add(host);
                var parts = ip.Split('.');
                if (parts.Length == 4)
                {
                    prefix = string.Join(".", parts.Take(3)) + ".";
                    if (int.TryParse(parts[3], out int octet)) usedOctets.Add(octet);
                }
            }

            int nextNumber = 1;
            foreach (string name in usedNames)
                if (name.StartsWith("Student", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(name.Substring(7), out int parsed))
                    nextNumber = Math.Max(nextNumber, parsed + 1);

            string newName;
            do { newName = $"Student{nextNumber++:D2}"; } while (usedNames.Contains(newName));

            int nextOctet = usedOctets.DefaultIfEmpty(20).Max() + 1;
            if (nextOctet > 254)
            {
                nextOctet = Enumerable.Range(21, 234).FirstOrDefault(value => !usedOctets.Contains(value));
                if (nextOctet == 0)
                {
                    MessageBox.Show("В выбранной подсети нет свободных IP-адресов.",
                        "Добавление компьютера", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }

            int rowIndex = dgvRoomComputers.Rows.Add(dgvRoomComputers.Rows.Count + 1, newName, prefix + nextOctet);
            dgvRoomComputers.Rows[rowIndex].Tag = newName;
            dgvRoomComputers.ClearSelection();
            dgvRoomComputers.Rows[rowIndex].Selected = true;
            RenumberComputerRows();
            _onConfigSaved?.Invoke();
        }

        private void RenumberComputerRows()
        {
            for (int i = 0; i < dgvRoomComputers.Rows.Count; i++)
                dgvRoomComputers.Rows[i].Cells["colNum"].Value = i + 1;

            tabComputers.Text = $"🖥️ Компьютеры ({dgvRoomComputers.Rows.Count} ПК)";
        }

        private void CommitCurrentComputersGrid()
        {
            if (isLoadingRoom) return;
            if (!(lstClassrooms.SelectedItem is ClassroomConfig c)) return;

            dgvRoomComputers.EndEdit();
            var updated = new List<ComputerEntry>();
            foreach (DataGridViewRow row in dgvRoomComputers.Rows)
            {
                if (row.IsNewRow) continue;
                string display = row.Cells["colDisplay"].Value?.ToString()?.Trim() ?? "";
                string host = row.Tag?.ToString()?.Trim() ?? "";
                string ip = row.Cells["colIp"].Value?.ToString()?.Trim() ?? "";

                int number = updated.Count + 1;
                string fallbackName = $"Student{number:D2}";
                if (string.IsNullOrWhiteSpace(host)) host = fallbackName;
                if (string.IsNullOrWhiteSpace(display)) display = host;
                if (string.IsNullOrWhiteSpace(ip))
                {
                    string firstIp = c.Computers.FirstOrDefault()?.IpAddress ?? "192.168.1.21";
                    string[] octets = firstIp.Split('.');
                    string prefix = octets.Length == 4 ? string.Join(".", octets.Take(3)) + "." : "192.168.1.";
                    ip = prefix + (20 + number);
                }
                updated.Add(new ComputerEntry { DisplayName = display, HostName = host, IpAddress = ip });
            }
            c.Computers = updated;
        }

    }
