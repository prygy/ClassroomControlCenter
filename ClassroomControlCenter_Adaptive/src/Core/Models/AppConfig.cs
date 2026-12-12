namespace test1;

public class AppConfig
    {
        public string ServerRootPath { get; set; } = @"\\Server\группы";
        public int SelectedClassroomIndex { get; set; } = 0;
        public List<ClassroomConfig> Classrooms { get; set; } = new List<ClassroomConfig>();
        public List<CustomCommandConfig> CustomCommands { get; set; } = new();
    }
