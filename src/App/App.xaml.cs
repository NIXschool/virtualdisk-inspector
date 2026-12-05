using System.Windows;
using System.Windows.Threading;

namespace VirtualDiskInspector.App;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        var args = e.Args;
        var window = new MainWindow();
        MainWindow = window;

        // Test hook: VirtualDiskInspector.exe --screenshot out.png image [--nav /path] [--select name] [--search pattern]
        if (args.Length >= 3 && args[0] == "--screenshot")
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -30000;
            window.Top = 0;
            window.ShowActivated = false;
            window.ShowInTaskbar = false;
            window.Show();
            try
            {
                await window.RunScreenshotAsync(args[1], args[2], Arg(args, "--nav"), Arg(args, "--select"), Arg(args, "--search"));
            }
            catch (Exception ex)
            {
                System.IO.File.WriteAllText(args[1] + ".error.txt", ex.ToString());
            }

            Shutdown();
            return;
        }

        window.Show();
        var files = args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToList();
        if (files.Count > 0)
        {
            await window.OpenImagesAsync(files);
        }
    }

    private static string? Arg(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(MainWindow, "Unerwarteter Fehler:\n\n" + e.Exception.Message, "VirtualDisk Inspector", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
