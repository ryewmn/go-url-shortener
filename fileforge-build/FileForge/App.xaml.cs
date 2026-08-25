using System.Windows;

namespace FileForge;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Length >= 2 && string.Equals(e.Args[0], "--selftest", StringComparison.OrdinalIgnoreCase))
        {
            var marker = e.Args[1];
            try
            {
                SelfTest.Run();
                File.WriteAllText(marker, "OK");
                Shutdown(0);
            }
            catch (Exception ex)
            {
                File.WriteAllText(marker, "FAIL\n" + ex);
                Shutdown(2);
            }
            return;
        }

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }
}
