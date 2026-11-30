namespace test1
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            ApplicationConfiguration.Initialize();
            // Явно указываем, что запускаем Form1 из нашего пространства имен test1
            Application.Run(new test1.Form1());
        }
    }
}