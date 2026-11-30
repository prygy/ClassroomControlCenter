namespace test1;

public static class ConfigService
    {
        private static string ConfigFilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ClassroomControlCenter",
            "config.json");

        public static AppConfig Current { get; private set; }

        static ConfigService()
        {
            Load();
        }

        public static void Load()
        {
            try
            {
                if (File.Exists(ConfigFilePath))
                {
                    string json = File.ReadAllText(ConfigFilePath);
                    Current = JsonSerializer.Deserialize<AppConfig>(json);
                    // Rewrite legacy config without obsolete WinRM credentials.
                    if (Current != null)
                        Save();
                }
            }
            catch { }

            if (Current == null || Current.Classrooms == null || Current.Classrooms.Count == 0)
            {
                List<string> defaultGroups = new List<string>
                {
                    "ПН 9 00", "ПН 18 30",
                    "ВТ 9 00", "ВТ 18 30",
                    "СР 9 00", "СР 18 30",
                    "ЧТ 9 00", "ЧТ 18 30",
                    "ПТ 9 00", "ПТ 16 15", "ПТ 18 30",
                    "СБ 9 00", "СБ 11 15", "СБ 13 30", "СБ 16 00", "СБ 18 15",
                    "ВС 9 00", "ВС 11 15", "ВС 13 30", "ВС 16 00", "ВС 18 15"
                };

                Current = new AppConfig
                {
                    ServerRootPath = @"\\Server\группы",
                    SelectedClassroomIndex = 0,
                    Classrooms = new List<ClassroomConfig>
                    {
                        new ClassroomConfig
                        {
                            Name = "Кабинет 204",
                            ServerFolderName = "Группы_резидентов_204",
                            ServerGroups = new List<string>(defaultGroups),
                            Computers = GenerateDefaultComputers("204", 15)
                        },
                        new ClassroomConfig
                        {
                            Name = "Кабинет 219",
                            ServerFolderName = "группы_резидентов_219",
                            ServerGroups = new List<string>(defaultGroups),
                            Computers = GenerateDefaultComputers("219", 15)
                        },
                        new ClassroomConfig
                        {
                            Name = "Кабинет 519",
                            ServerFolderName = "группы_резидентов_519",
                            ServerGroups = new List<string>(defaultGroups),
                            Computers = GenerateDefaultComputers("519", 15)
                        }
                    }
                };
                Save();
            }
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
                // В кабинете 204 шестой компьютер имеет отдельный адрес .226.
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

        public static void Save()
        {
            try
            {
                string dir = Path.GetDirectoryName(ConfigFilePath);
                if (!Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                string json = JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(ConfigFilePath, json);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка сохранения конфигурации: {ex.Message}", "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        public static ClassroomConfig GetSelectedClassroom()
        {
            if (Current.Classrooms == null || Current.Classrooms.Count == 0) return null;
            int idx = Math.Max(0, Math.Min(Current.SelectedClassroomIndex, Current.Classrooms.Count - 1));
            return Current.Classrooms[idx];
        }
    }
