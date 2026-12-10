namespace test1;

public class ClassroomConfig
    {
        public string Name { get; set; }
        public string ServerFolderName { get; set; }
        public string ServerPath { get; set; } = string.Empty;
        public List<string> ServerGroups { get; set; } = new List<string>();
        public List<ComputerEntry> Computers { get; set; } = new List<ComputerEntry>();

        public override string ToString() => Name;
    }
