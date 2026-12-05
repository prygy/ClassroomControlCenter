using System.Drawing;
using System.Diagnostics;
using System.ComponentModel;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.IO.Pipes;
using System.Text.Json;
using System.Windows.Forms;

namespace ClassroomAgentTray;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Защита от одновременного запуска службой и автозагрузкой Windows.
        // Local ограничивает mutex текущим пользовательским сеансом.
        using var singleInstance = new Mutex(
            initiallyOwned: true,
            name: @"Local\ClassroomAgentTray_SingleInstance",
            createdNew: out bool createdNew);

        if (!createdNew)
            return;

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
    private readonly CancellationTokenSource _pipeCts = new();
    private readonly Task _pipeTask;

    public TrayApplicationContext()
    {
        _currentIcon = CreateStatusIcon(Color.Gray);
        _icon = new NotifyIcon
        {
            Visible = true,
            Text = "ClassroomAgent: проверка...",
            Icon = _currentIcon
        };
        var contextMenu = new ContextMenuStrip();
        contextMenu.Items.Add("Перезапустить службу", null, async (_, _) => await RestartServiceAsync());
        _icon.ContextMenuStrip = contextMenu;
        _timer = new System.Windows.Forms.Timer { Interval = 5000 };
        _timer.Tick += async (_, _) => await CheckAgentAsync();
        _timer.Start();
        _ = CheckAgentAsync();
        _pipeTask = Task.Run(() => RunPipeServerAsync(_pipeCts.Token));
    }

    private async Task RestartServiceAsync()
    {
        try
        {
            string powerShell = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                "WindowsPowerShell", "v1.0", "powershell.exe");

            var startInfo = new ProcessStartInfo
            {
                FileName = powerShell,
                Arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -Command \"$ErrorActionPreference='Stop'; try { Restart-Service -Name 'ClassroomAgent' -Force -ErrorAction Stop; exit 0 } catch { exit 1 }\"",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                ShowRestartMessage("Не удалось запустить перезапуск службы.", ToolTipIcon.Error);
                return;
            }

            await process.WaitForExitAsync();
            if (process.ExitCode == 0)
                ShowRestartMessage("Служба ClassroomAgent перезапущена.", ToolTipIcon.Info);
            else
                ShowRestartMessage("Не удалось перезапустить службу. Проверьте права пользователя.", ToolTipIcon.Error);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            ShowRestartMessage("Перезапуск отменён в окне контроля учётных записей.", ToolTipIcon.Warning);
        }
        catch (Exception ex)
        {
            ShowRestartMessage("Ошибка перезапуска службы: " + ex.Message, ToolTipIcon.Error);
        }
    }

    private void ShowRestartMessage(string message, ToolTipIcon icon)
    {
        _icon.BalloonTipTitle = "ClassroomAgent";
        _icon.BalloonTipText = message.Length > 250 ? message[..250] : message;
        _icon.BalloonTipIcon = icon;
        _icon.ShowBalloonTip(4000);
    }

    private static async Task RunPipeServerAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(
                    "ClassroomAgentTray", PipeDirection.InOut, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

                await pipe.WaitForConnectionAsync(token);
                using var reader = new StreamReader(pipe, leaveOpen: true);
                using var writer = new StreamWriter(pipe, leaveOpen: true) { AutoFlush = true };

                string? request = await reader.ReadLineAsync(token);
                if (request == "CLOSE_WINDOWS")
                {
                    var counts = CloseTaskbarWindows();
                    int discovered = counts.Discovered;
                    int sent = counts.Sent;
                    await writer.WriteLineAsync($"OK|{discovered}|{sent}");
                }
                else
                {
                    await writer.WriteLineAsync("ERR|Неизвестная команда");
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                break;
            }
            catch
            {
                if (!token.IsCancellationRequested)
                    await Task.Delay(500, token);
            }
        }
    }

    private static (int Discovered, int Sent) CloseTaskbarWindows()
    {
        int discovered = 0;
        int sent = 0;
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window))
                return true;

            // Закрываем только самостоятельные видимые окна приложений,
            // которые обычно представлены кнопками на панели задач.
            IntPtr owner = GetWindow(window, 4); // GW_OWNER
            long styles = GetWindowLongPtr(window, -20).ToInt64(); // GWL_EXSTYLE
            const long WsExToolWindow = 0x00000080;
            const long WsExAppWindow = 0x00040000;
            if ((styles & WsExToolWindow) != 0)
                return true;

            // Окна с владельцем пропускаем, кроме явно помеченных как APPWINDOW:
            // такие окна Windows также выводит отдельной кнопкой на панели задач.
            if (owner != IntPtr.Zero && (styles & WsExAppWindow) == 0)
                return true;

            var title = new System.Text.StringBuilder(512);
            if (GetWindowText(window, title, title.Capacity) <= 0 ||
                string.IsNullOrWhiteSpace(title.ToString()))
                return true;

            discovered++;
            // Эмулируем команду закрытия из системного меню/кнопки X.
            // SC_CLOSE (WM_SYSCOMMAND) часто обрабатывается приложениями,
            // которые игнорируют прямой WM_CLOSE.
            IntPtr apiResult = SendMessageTimeout(
                window, 0x0112, new IntPtr(0xF060), IntPtr.Zero, 0x0002, 3000, out _); // WM_SYSCOMMAND / SC_CLOSE

            // Успех SendMessageTimeout определяется его BOOL-результатом,
            // а не LRESULT оконной процедуры.
            if (apiResult != IntPtr.Zero)
                sent++;

            return true;
        }, IntPtr.Zero);

        return (discovered, sent);
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint command);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder text, int maxCount);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern int GetWindowLong32(IntPtr hWnd, int index);

    private static IntPtr GetWindowLongPtr(IntPtr hWnd, int index) =>
        IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, index) : new IntPtr(GetWindowLong32(hWnd, index));

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam,
        uint flags, uint timeout, out IntPtr result);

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
        _pipeCts.Cancel();
        _pipeCts.Dispose();
        _timer.Stop();
        _timer.Dispose();
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        _currentIcon?.Dispose();
        _http.Dispose();
        base.ExitThreadCore();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
