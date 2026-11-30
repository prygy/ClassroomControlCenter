using System.Diagnostics;
using ClassroomAgent.Commands;
using Microsoft.Win32;

namespace ClassroomAgent.Modules;

public sealed class PersonalizationModule
{
    private const string Policies = @"Software\Microsoft\Windows\CurrentVersion\Policies";
    private const string MenuKey = @"SOFTWARE\Classes\DesktopBackground\Shell\Personalize";
    private const string StateKey = @"SOFTWARE\ClassroomAgent";
    private const string StateValue = "PersonalizationBlocked";

    public void Apply(bool block)
    {
        // Сначала запоминаем желаемое состояние
        using (var state = Registry.LocalMachine.CreateSubKey(StateKey))
            state.SetValue(StateValue, block ? 1 : 0, RegistryValueKind.DWord);

        var root = Registry.LocalMachine;
        Set(root, "Explorer", "SettingsPageVisibility", block ? "hide:personalization" : null);
        Set(root, "ActiveDesktop", "NoChangingWallPaper", block ? 1 : null);
        Set(root, "System", "NoDispBackgroundPage", block ? 1 : null);
        Set(root, "Explorer", "NoViewContextMenu", block ? 0 : null);

        SyncUsers();
        SetMenu(block);

        foreach (var process in Process.GetProcessesByName("SystemSettings"))
            using (process)
            {
                try { process.Kill(); }
                catch (InvalidOperationException) { }
            }
    }

    // Приводит настройки вошедших пользователей к желаемому состоянию
    public void SyncUsers()
    {
        using var state = Registry.LocalMachine.OpenSubKey(StateKey);
        if (state?.GetValue(StateValue) is not int value) return; // команд ещё не было
        var block = value == 1;

        var users = Registry.Users.GetSubKeyNames()
            .Where(n => n.StartsWith("S-1-5-21-") && !n.EndsWith("_Classes"));

        foreach (var sid in users)
        {
            using var user = Registry.Users.OpenSubKey(sid, writable: true);
            if (user is null) continue;

            Set(user, "Explorer", "SettingsPageVisibility", block ? "hide:personalization" : null);
            Set(user, "ActiveDesktop", "NoChangingWallPaper", block ? 1 : null);
            Set(user, "Explorer", "NoThemesTab", block ? 1 : null);
            Set(user, "System", "NoDispBackgroundPage", block ? 1 : null);
        }
    }

    // value == null означает «удалить»
    private static void Set(RegistryKey root, string section, string name, object? value)
    {
        var path = $@"{Policies}\{section}";
        if (value is null)
        {
            using var existing = root.OpenSubKey(path, writable: true);
            existing?.DeleteValue(name, throwOnMissingValue: false);
            return;
        }
        using var key = root.CreateSubKey(path);
        key.SetValue(name, value);
    }

    private static void SetMenu(bool block)
    {
        try
        {
            if (block)
            {
                Registry.LocalMachine.DeleteSubKeyTree(MenuKey, throwOnMissingSubKey: false);
                return;
            }

            // При разблокировке сначала пытаемся создать ключ
            using var key = Registry.LocalMachine.CreateSubKey(MenuKey, writable: true);
            if (key is null) return;

            key.SetValue("", "@shell32.dll,-31575");
            key.SetValue("Icon", "imageres.dll,-115");
            key.SetValue("Position", "Bottom");
            key.SetValue("SubCommands",
                "SystemSettings.DesktopBackground;SystemSettings.Colors;" +
                "SystemSettings.Themes;SystemSettings.LockScreen");
        }
        catch (UnauthorizedAccessException)
        {
            // Нет прав на HKLM\SOFTWARE\Classes — просто пропускаем восстановление меню.
            // Политики и состояние уже применены выше.
        }
        catch (Exception)
        {
            // Любая другая ошибка тоже не должна ронять команду
        }
    }
}

public sealed class PersonalizationCommand(
    string name, bool block, PersonalizationModule module) : ICommandHandler
{
    public string Name => name;

    public IReadOnlySet<string> AllowedParameters { get; } = new HashSet<string>();

    public Task<CommandResult> ExecuteAsync(
        IReadOnlyDictionary<string, string> parameters, CancellationToken token)
    {
        module.Apply(block);
        return Task.FromResult(new CommandResult(true,
            block ? "Персонализация заблокирована" : "Персонализация разблокирована"));
    }
}