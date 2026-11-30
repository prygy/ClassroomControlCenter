namespace test1;

/// <summary>
/// Централизованная палитра и хелперы оформления.
/// Все цвета UI берутся отсюда — модули не должны хардкодить RGB.
/// </summary>
public static class ThemeManager
{
    public static bool IsDarkMode { get; private set; }
    private const string RegistryPath = @"Software\ClassroomControlCenter";

    // --- Surfaces ---
    public static Color BgMain { get; private set; }
    public static Color BgSidebar { get; private set; }
    public static Color BgCard { get; private set; }
    public static Color BgAlt { get; private set; }          // alternating rows / secondary surface
    public static Color BgHeader { get; private set; }       // grid headers, table headers
    public static Color BgInput { get; private set; }        // textboxes, comboboxes
    public static Color BgHover { get; private set; }        // nav / list hover
    public static Color BorderSubtle { get; private set; }

    // --- Text ---
    public static Color TextPrimary { get; private set; }
    public static Color TextSecondary { get; private set; }
    public static Color TextMuted { get; private set; }

    // --- Selection / disabled ---
    public static Color SelectBg { get; private set; }
    public static Color DisabledBg { get; private set; }
    public static Color DisabledFg { get; private set; }

    // --- Accents ---
    public static Color AccentGreen { get; private set; }
    public static Color AccentGreenBg { get; private set; }
    public static Color AccentGreenText { get; private set; }

    public static Color AccentRed { get; private set; }
    public static Color AccentRedBg { get; private set; }
    public static Color AccentRedText { get; private set; }

    public static Color AccentBlue { get; private set; }
    public static Color AccentBlueBg { get; private set; }

    public static Color AccentAmber { get; private set; }
    public static Color AccentAmberBg { get; private set; }
    public static Color AccentAmberText { get; private set; }

    public static event Action? ThemeChanged;

    static ThemeManager()
    {
        LoadPreference();
        ApplyPalette(IsDarkMode);
    }

    public static void SetTheme(bool dark)
    {
        if (IsDarkMode == dark) return;
        IsDarkMode = dark;
        ApplyPalette(dark);
        SavePreference();
        ThemeChanged?.Invoke();
    }

    public static void Toggle() => SetTheme(!IsDarkMode);

    private static void ApplyPalette(bool dark)
    {
        if (dark)
        {
            BgMain = Color.FromArgb(15, 23, 42);
            BgSidebar = Color.FromArgb(20, 29, 47);
            BgCard = Color.FromArgb(30, 41, 59);
            BgAlt = Color.FromArgb(34, 46, 65);
            BgHeader = Color.FromArgb(22, 32, 51);
            BgInput = Color.FromArgb(30, 41, 59);
            BgHover = Color.FromArgb(37, 49, 68);
            BorderSubtle = Color.FromArgb(51, 65, 85);

            TextPrimary = Color.FromArgb(248, 250, 252);
            TextSecondary = Color.FromArgb(148, 163, 184);
            TextMuted = Color.FromArgb(100, 116, 139);

            SelectBg = Color.FromArgb(30, 58, 138);
            DisabledBg = Color.FromArgb(51, 65, 85);
            DisabledFg = Color.FromArgb(100, 116, 139);

            AccentGreen = Color.FromArgb(16, 185, 129);
            AccentGreenBg = Color.FromArgb(6, 78, 59);
            AccentGreenText = Color.FromArgb(110, 231, 183);

            AccentRed = Color.FromArgb(239, 68, 68);
            AccentRedBg = Color.FromArgb(127, 29, 29);
            AccentRedText = Color.FromArgb(252, 165, 165);

            AccentBlue = Color.FromArgb(96, 165, 250);
            AccentBlueBg = Color.FromArgb(30, 58, 138);

            AccentAmber = Color.FromArgb(245, 158, 11);
            AccentAmberBg = Color.FromArgb(120, 53, 15);
            AccentAmberText = Color.FromArgb(253, 230, 138);
        }
        else
        {
            BgMain = Color.FromArgb(243, 244, 246);
            BgSidebar = Color.FromArgb(255, 255, 255);
            BgCard = Color.FromArgb(255, 255, 255);
            BgAlt = Color.FromArgb(249, 250, 251);
            BgHeader = Color.FromArgb(249, 250, 251);
            BgInput = Color.FromArgb(255, 255, 255);
            BgHover = Color.FromArgb(246, 248, 251);
            BorderSubtle = Color.FromArgb(229, 231, 235);

            TextPrimary = Color.FromArgb(17, 24, 39);
            TextSecondary = Color.FromArgb(107, 114, 128);
            TextMuted = Color.FromArgb(156, 163, 175);

            SelectBg = Color.FromArgb(239, 246, 255);
            DisabledBg = Color.FromArgb(229, 231, 235);
            DisabledFg = Color.FromArgb(156, 163, 175);

            AccentGreen = Color.FromArgb(16, 185, 129);
            AccentGreenBg = Color.FromArgb(209, 250, 229);
            AccentGreenText = Color.FromArgb(6, 95, 70);

            AccentRed = Color.FromArgb(239, 68, 68);
            AccentRedBg = Color.FromArgb(254, 226, 226);
            AccentRedText = Color.FromArgb(153, 27, 27);

            AccentBlue = Color.FromArgb(59, 130, 246);
            AccentBlueBg = Color.FromArgb(219, 234, 254);

            AccentAmber = Color.FromArgb(245, 158, 11);
            AccentAmberBg = Color.FromArgb(254, 243, 199);
            AccentAmberText = Color.FromArgb(146, 64, 14);
        }
    }

    private static void LoadPreference()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistryPath);
            if (key != null && int.TryParse(key.GetValue("IsDarkMode")?.ToString(), out int val))
                IsDarkMode = val == 1;
        }
        catch { /* ignore */ }
    }

    private static void SavePreference()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RegistryPath);
            key?.SetValue("IsDarkMode", IsDarkMode ? 1 : 0);
        }
        catch { /* ignore */ }
    }

    // -------------------------------------------------------------------------
    // Drawing helpers
    // -------------------------------------------------------------------------

    public static void DrawRoundedBox(Graphics g, Rectangle rect, int radius, Color fillColor, Color borderColor)
    {
        if (rect.Width <= 0 || rect.Height <= 0) return;
        if (rect.Width <= radius * 2 || rect.Height <= radius * 2)
        {
            using var brush = new SolidBrush(fillColor);
            g.FillRectangle(brush, rect);
            using var pen = new Pen(borderColor, 1);
            g.DrawRectangle(pen, rect.X, rect.Y, Math.Max(0, rect.Width - 1), Math.Max(0, rect.Height - 1));
            return;
        }

        using var path = new GraphicsPath();
        using var fillBrush = new SolidBrush(fillColor);
        using var pen2 = new Pen(borderColor, 1);
        int d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        g.FillPath(fillBrush, path);
        g.DrawPath(pen2, path);
    }

    /// <summary>
    /// Фон «за» скруглённой карточкой. Transparent в GDI+ даёт чёрный —
    /// поднимаемся по родителям, пока не найдём непрозрачный цвет.
    /// </summary>
    public static Color ResolveSurfaceColor(Control? control)
    {
        var c = control;
        while (c != null)
        {
            var bg = c.BackColor;
            if (bg.A == 255 && bg != Color.Transparent)
                return bg;
            c = c.Parent;
        }
        return BgMain;
    }

    public static void PaintCard(Control card, Graphics g, int radius = 12)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(ResolveSurfaceColor(card.Parent));
        DrawRoundedBox(g,
            new Rectangle(0, 0, Math.Max(0, card.Width - 1), Math.Max(0, card.Height - 1)),
            radius, BgCard, BorderSubtle);
    }

    public static Panel CreateCardPanel(Point location, Size size)
    {
        var panel = new Panel { Location = location, Size = size };
        panel.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            PaintCard(panel, e.Graphics);
        };
        return panel;
    }

    public static Button CreateActionButton(string text, Point location, Size size)
    {
        var btn = new Button
        {
            Text = text,
            Location = location,
            Size = size,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderSize = 0;

        btn.MouseEnter += (_, _) =>
        {
            if (btn.Enabled && btn.Tag is ValueTuple<Color, Color> c)
                btn.BackColor = IsDarkMode
                    ? ControlPaint.Light(c.Item1, 0.08f)
                    : ControlPaint.Dark(c.Item1, 0.05f);
        };
        btn.MouseLeave += (_, _) =>
        {
            if (btn.Enabled && btn.Tag is ValueTuple<Color, Color> c)
                btn.BackColor = c.Item1;
        };
        btn.EnabledChanged += (_, _) =>
        {
            if (btn.Tag is ValueTuple<Color, Color> c)
                StyleButton(btn, c.Item1, c.Item2);
        };
        return btn;
    }

    public static void StyleButton(Button btn, Color bg, Color fg)
    {
        btn.Tag = (bg, fg);
        if (btn.Enabled)
        {
            btn.BackColor = bg;
            btn.ForeColor = fg;
        }
        else
        {
            btn.BackColor = DisabledBg;
            btn.ForeColor = DisabledFg;
        }
    }

    /// <summary>
    /// Универсальная покраска DataGridView под текущую тему.
    /// </summary>
    public static void StyleDataGridView(DataGridView grid)
    {
        grid.BackgroundColor = BgCard;
        grid.GridColor = BorderSubtle;
        grid.EnableHeadersVisualStyles = false;
        grid.BorderStyle = BorderStyle.None;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;

        grid.ColumnHeadersDefaultCellStyle.BackColor = BgHeader;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = TextSecondary;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = BgHeader;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = TextSecondary;
        grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 8F, FontStyle.Bold);

        grid.DefaultCellStyle.BackColor = BgCard;
        grid.DefaultCellStyle.ForeColor = TextPrimary;
        grid.DefaultCellStyle.SelectionBackColor = SelectBg;
        grid.DefaultCellStyle.SelectionForeColor = TextPrimary;

        grid.AlternatingRowsDefaultCellStyle.BackColor = BgAlt;
        grid.AlternatingRowsDefaultCellStyle.ForeColor = TextPrimary;
        grid.AlternatingRowsDefaultCellStyle.SelectionBackColor = SelectBg;
        grid.AlternatingRowsDefaultCellStyle.SelectionForeColor = TextPrimary;

        grid.RowsDefaultCellStyle.BackColor = BgCard;
        grid.Invalidate();
    }

    /// <summary>
    /// Рекурсивно применяет базовые цвета к типичным контролам.
    /// Модули могут вызывать это как основу, а потом донастроить специфику.
    /// </summary>
    public static void ApplyToTree(Control root)
    {
        foreach (Control c in root.Controls)
        {
            switch (c)
            {
                case Label lbl:
                    // leave explicit colors set by module; only touch if default
                    if (lbl.ForeColor == SystemColors.ControlText || lbl.ForeColor == Color.Black)
                        lbl.ForeColor = TextPrimary;
                    break;
                case TextBox tb:
                    tb.BackColor = BgInput;
                    tb.ForeColor = TextPrimary;
                    break;
                case ComboBox cb:
                    cb.BackColor = BgInput;
                    cb.ForeColor = TextPrimary;
                    break;
                // CheckedListBox : ListBox — более конкретный тип должен быть выше
                case CheckedListBox clb:
                    clb.BackColor = BgInput;
                    clb.ForeColor = TextPrimary;
                    break;
                case ListBox lb:
                    lb.BackColor = BgInput;
                    lb.ForeColor = TextPrimary;
                    break;
                case RichTextBox rtb:
                    rtb.BackColor = BgInput;
                    rtb.ForeColor = TextPrimary;
                    break;
                case DataGridView dgv:
                    StyleDataGridView(dgv);
                    break;
            }

            if (c.HasChildren)
                ApplyToTree(c);
        }
    }
}
