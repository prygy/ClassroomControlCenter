namespace test1
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            ApplicationConfiguration.Initialize();

            if (ConfigService.NeedsInitialSetup)
            {
                using var wizard = new InitialSetupWizardForm();
                if (wizard.ShowDialog() != DialogResult.OK)
                    return;
            }

            Application.Run(new test1.Form1());
        }
    }
}