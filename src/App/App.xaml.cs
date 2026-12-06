using System.Windows;
using System.Windows.Threading;
using VirtualDiskInspector.Core;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.App;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;
        var langArg = Array.IndexOf(e.Args, "--lang");
        var settings = AppSettings.Load();
        Loc.Init(langArg >= 0 && langArg + 1 < e.Args.Length ? e.Args[langArg + 1] : settings.Language);
        var themeArg = Array.IndexOf(e.Args, "--theme");
        ThemeManager.Init(themeArg >= 0 && themeArg + 1 < e.Args.Length ? e.Args[themeArg + 1] : settings.Theme);

        var args = e.Args;
        if (Arg(args, "--screenshot") == null)
        {
            ShellIntegration.SaveUiLanguage(Loc.Language);
        }

        // Explorer context menu: "Extract to…" / "Extract to folder next to it" open only the small extraction window.
        var quickImage = Arg(args, "--extract-to") ?? Arg(args, "--extract-here");
        if (quickImage != null)
        {
            var quick = new QuickExtractWindow(quickImage, fast: Arg(args, "--extract-here") != null);
            MainWindow = quick;
            var shotPath = Arg(args, "--screenshot");
            if (shotPath != null)
            {
                // Test: no Explorer window, render the finished dialog to PNG.
                quick.TestMode = true;
                quick.WindowStartupLocation = WindowStartupLocation.Manual;
                quick.Left = -30000;
                quick.ShowActivated = false;
                quick.Completed += async () =>
                {
                    await Task.Delay(600);
                    VirtualDiskInspector.App.MainWindow.SaveScreenshot(quick, shotPath);
                    Shutdown();
                };
            }

            quick.Show();
            return;
        }

        var window = new MainWindow();
        MainWindow = window;

        // Test hook: VirtualDiskInspector.exe --screenshot out.png image [--nav /path] [--select name] [--search pattern]
        if (args.Length >= 2 && args[0] == "--screenshot")
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -30000;
            window.Top = 0;
            window.ShowActivated = false;
            window.ShowInTaskbar = false;
            window.Show();
            try
            {
                var image = args.Length > 2 && !args[2].StartsWith("--", StringComparison.Ordinal) ? args[2] : null;
                await window.RunScreenshotAsync(args[1], image, Arg(args, "--nav"), Arg(args, "--select"), Arg(args, "--search"), args.Contains("--about"));
            }
            catch (Exception ex)
            {
                System.IO.File.WriteAllText(args[1] + ".error.txt", ex.ToString());
            }

            Shutdown();
            return;
        }

        window.Show();
        if (Arg(args, "--compare-with") is { } compareImage)
        {
            await window.OpenCompareWithAsync(compareImage);
            return;
        }

        var files = args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || args[i - 1] is not ("--lang" or "--theme"))).ToList();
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
        MessageBox.Show(MainWindow, Loc.T("app.unexpected", e.Exception.Message), "VirtualDisk Inspector", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
