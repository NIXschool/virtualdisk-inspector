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
            // File manager context menu: "Extract to…" / "Extract to folder next to it" open only the extraction window.
            var quickImage = Program.Arg("--extract-to") ?? Program.Arg("--extract-here");
            if (quickImage != null)
            {
                var quick = new QuickExtractWindow(quickImage, fast: Program.Arg("--extract-here") != null);
                desktop.MainWindow = quick;
                if (Program.Arg("--screenshot") is { } quickShot)
                {
                    quick.TestMode = true;
                    quick.Completed += async () =>
                    {
                        await Task.Delay(800);
                        MainWindow.SaveScreenshot(quick, quickShot);
                        desktop.Shutdown();
                    };
                }

                base.OnFrameworkInitializationCompleted();
                return;
            }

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
                    if (Program.Arg("--compare-with") is { } compareImage)
                    {
                        await window.OpenCompareWithAsync(compareImage);
                        return;
                    }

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
