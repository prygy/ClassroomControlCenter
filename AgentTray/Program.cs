using System.Drawing;
using System.Diagnostics;
using System.ComponentModel;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;

namespace ClassroomAgentTray;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApplicationContext());
    }
}

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly NotifyIcon _icon;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(2) };
    private bool _checking;
    private Icon? _currentIcon;

    public TrayApplicationContext()
    {
        _currentIcon = CreateStatusIcon(Color.Gray);
        var menu = new ContextMenuStrip();
        var restartItem = new ToolStripMenuItem("Перезапустить службу");
        restartItem.Click += (_, _) => RestartService();
        menu.Items.Add(restartItem);

        _icon = new NotifyIcon
        {
            Visible = true,
            Text = "ClassroomAgent: проверка...",
            Icon = _currentIcon,
            ContextMenuStrip = menu
        };
        _timer = new System.Windows.Forms.Timer { Interval = 5000 };
        _timer.Tick += async (_, _) => await CheckAgentAsync();
        _timer.Start();
        _ = CheckAgentAsync();
    }

    private void RestartService()
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -WindowStyle Hidden -Command \"Restart-Service -Name 'ClassroomAgent' -Force -ErrorAction Stop\"",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };

            Process.Start(startInfo);
            _icon.ShowBalloonTip(
                3000,
                "ClassroomAgent",
                "Запрошен перезапуск службы. Подтвердите запрос UAC, если он появится.",
                ToolTipIcon.Info);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            _icon.ShowBalloonTip(3000, "ClassroomAgent", "Перезапуск отменён пользователем.", ToolTipIcon.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Не удалось запустить перезапуск службы ClassroomAgent.\n\n{ex.Message}",
                "ClassroomAgent",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private async Task CheckAgentAsync()
    {
        if (_checking) return;
        _checking = true;
        bool running = false;
        string version = "неизвестна";
        try
        {
            using var response = await _http.GetAsync("http://127.0.0.1:5051/status");
            if (response.IsSuccessStatusCode)
            {
                await using var stream = await response.Content.ReadAsStreamAsync();
                using var json = await JsonDocument.ParseAsync(stream);
                var root = json.RootElement;

                if (root.TryGetProperty("success", out var success) && success.ValueKind == JsonValueKind.True)
                {
                    running = true;

                    if (root.TryGetProperty("data", out var data) &&
                        data.TryGetProperty("version", out var versionElement) &&
                        versionElement.ValueKind == JsonValueKind.String)
                    {
                        var reportedVersion = versionElement.GetString();
                        if (!string.IsNullOrWhiteSpace(reportedVersion))
                            version = reportedVersion;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
        }
        finally { _checking = false; }

        var newIcon = CreateStatusIcon(running ? Color.FromArgb(34, 170, 95) : Color.FromArgb(205, 70, 70));
        var oldIcon = _currentIcon;
        _currentIcon = newIcon;
        _icon.Icon = newIcon;
        oldIcon?.Dispose();

        var tooltip = running
            ? $"ClassroomAgent {version} — работает"
            : $"ClassroomAgent — не отвечает; версия: {version}";
        _icon.Text = tooltip.Length > 63 ? tooltip[..63] : tooltip;


    }

    private static Icon CreateStatusIcon(Color color)
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            using var brush = new SolidBrush(color);
            using var pen = new Pen(Color.White, 2);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.FillEllipse(brush, 3, 3, 26, 26);
            g.DrawEllipse(pen, 3, 3, 26, 26);
            using var font = new Font("Segoe UI", 15, FontStyle.Bold, GraphicsUnit.Pixel);
            var size = g.MeasureString("C", font);
            g.DrawString("C", font, Brushes.White, (32 - size.Width) / 2, (32 - size.Height) / 2 - 1);
        }
        IntPtr handle = bitmap.GetHicon();
        try { return (Icon)Icon.FromHandle(handle).Clone(); }
        finally { DestroyIcon(handle); }
    }

    protected override void ExitThreadCore()
    {
        _timer.Stop();
        _timer.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
        _currentIcon?.Dispose();
        _http.Dispose();
        base.ExitThreadCore();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
