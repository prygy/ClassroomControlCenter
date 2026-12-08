namespace test1;

public static class ConfigService
{
    private static string ConfigFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "ClassroomControlCenter",
        "config.json");

    public static AppConfig Current { get; private set; } = new();
    public static bool NeedsInitialSetup { get; private set; }

    static ConfigService() => Load();

    public static void Load()
    {
        NeedsInitialSetup = false;
        try
        {
            if (File.Exists(ConfigFilePath))
            {
                string json = File.ReadAllText(ConfigFilePath);
                var loaded = JsonSerializer.Deserialize<AppConfig>(json,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (loaded?.Classrooms != null && loaded.Classrooms.Count > 0)
                {
                    Current = loaded;
                    Current.SelectedClassroomIndex = Math.Clamp(
                        Current.SelectedClassroomIndex, 0, Current.Classrooms.Count - 1);
                    return;
                }
            }
        }
        catch
        {
            // A damaged or incompatible file must not be silently overwritten.
        }

        Current = new AppConfig
        {
            ServerRootPath = @"\\Server\группы",
            SelectedClassroomIndex = 0,
            Classrooms = new List<ClassroomConfig>()
        };
        NeedsInitialSetup = true;
    }

    public static List<ComputerEntry> GenerateDefaultComputers(string roomCode, int count)
    {
        int firstIp;
        int actualCount;

        switch (roomCode)
        {
            case "204":
                firstIp = 21;
                actualCount = 13;
                break;
            case "219":
                firstIp = 41;
                actualCount = 15;
                break;
            case "519":
                firstIp = 201;
                actualCount = 15;
                break;
            default:
                firstIp = 21;
                actualCount = count;
                break;
        }

        var list = new List<ComputerEntry>();
        for (int i = 1; i <= actualCount; i++)
        {
            string num = i.ToString("D2");
            int lastOctet = firstIp + i - 1;
            if (roomCode == "204" && i == 6)
                lastOctet = 226;

            list.Add(new ComputerEntry
            {
                HostName = $"Student{num}",
                DisplayName = $"Student{num}",
                IpAddress = $"192.168.1.{lastOctet}"
            });
        }
        return list;
    }

    public static void SaveWizardResult(string serverRootPath, ClassroomConfig classroom, int existingIndex = -1)
    {
        if (NeedsInitialSetup)
        {
            if (File.Exists(ConfigFilePath))
                CreateBackup();
            Current.Classrooms = new List<ClassroomConfig> { classroom };
            Current.SelectedClassroomIndex = 0;
        }
        else if (existingIndex >= 0 && existingIndex < Current.Classrooms.Count)
        {
            Current.Classrooms[existingIndex] = classroom;
            Current.SelectedClassroomIndex = existingIndex;
        }
        else
        {
            Current.Classrooms.Add(classroom);
            Current.SelectedClassroomIndex = Current.Classrooms.Count - 1;
        }

        Current.ServerRootPath = serverRootPath;
        if (!Save())
            throw new IOException("Не удалось сохранить настройки кабинета.");
        NeedsInitialSetup = false;
    }

    public static bool Save()
    {
        try
        {
            string dir = Path.GetDirectoryName(ConfigFilePath)!;
            Directory.CreateDirectory(dir);
            string json = JsonSerializer.Serialize(Current,
                new JsonSerializerOptions { WriteIndented = true });
            string tempPath = ConfigFilePath + ".tmp";
            File.WriteAllText(tempPath, json, new UTF8Encoding(false));
            File.Move(tempPath, ConfigFilePath, true);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Ошибка сохранения конфигурации: {ex.Message}",
                "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }

    public static string CreateBackup()
    {
        string backupDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ClassroomControlCenter", "Backups");
        Directory.CreateDirectory(backupDirectory);
        string backupPath = Path.Combine(backupDirectory,
            $"config-backup-{DateTime.Now:yyyyMMdd-HHmmss}.json");

        if (File.Exists(ConfigFilePath))
            File.Copy(ConfigFilePath, backupPath, false);
        else
            File.WriteAllText(backupPath,
                JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }),
                new UTF8Encoding(false));

        return backupPath;
    }

    public static bool ExportToFile(string path)
    {
        try
        {
            string json = JsonSerializer.Serialize(Current,
                new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(path, json, new UTF8Encoding(false));
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Не удалось экспортировать настройки: {ex.Message}",
                "Экспорт", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    public static AppConfig? ReadConfigFile(string path)
    {
        var config = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (config?.Classrooms == null || config.Classrooms.Count == 0)
            return null;
        if (config.Classrooms.Any(c => c == null || string.IsNullOrWhiteSpace(c.Name) ||
            c.Computers == null || c.ServerGroups == null))
            return null;
        return config;
    }

    public static void ReplaceCurrent(AppConfig config)
    {
        Current = config;
        Current.SelectedClassroomIndex = Math.Clamp(
            Current.SelectedClassroomIndex, 0, Current.Classrooms.Count - 1);
        NeedsInitialSetup = false;
        if (!Save())
            throw new IOException("Не удалось сохранить импортированную конфигурацию.");
    }

    public static ClassroomConfig? GetSelectedClassroom()
    {
        if (Current.Classrooms == null || Current.Classrooms.Count == 0) return null;
        int idx = Math.Clamp(Current.SelectedClassroomIndex, 0, Current.Classrooms.Count - 1);
        return Current.Classrooms[idx];
    }
}
