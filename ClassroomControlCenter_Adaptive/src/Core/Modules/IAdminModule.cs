namespace test1;

public interface IAdminModule
    {
        string ModuleTitle { get; }
        string ModuleSubtitle { get; }
        void ApplyTheme();
        Task OnClassroomChangedAsync();
    }
