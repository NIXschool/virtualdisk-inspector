using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace VirtualDiskInspector.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        ThemeManager.Init(Program.Arg("--theme") ?? Core.AppSettings.Load().Theme);
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            desktop.MainWindow = window;
            var shot = Program.Arg("--screenshot");
            if (shot != null)
            {
                // Test hook: render the window to PNG and exit (used with xvfb-run).
                window.Opened += async (_, _) =>
                {
                    try
                    {
                        await window.RunScreenshotAsync(shot, Program.Files().FirstOrDefault(), Program.Arg("--nav"), Program.Arg("--select"), Program.Arg("--search"), Program.Args.Contains("--about"));
                    }
                    catch (Exception ex)
                    {
                        File.WriteAllText(shot + ".error.txt", ex.ToString());
                    }

                    desktop.Shutdown();
                };
            }
            else
            {
                window.Opened += async (_, _) =>
                {
                    var files = Program.Files();
                    if (files.Count > 0)
                    {
                        await window.OpenImagesAsync(files);
                    }
                };
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
