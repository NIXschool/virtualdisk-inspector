using Avalonia;
using VirtualDiskInspector.Core;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Desktop;

internal static class Program
{
    public static string[] Args { get; private set; } = [];

    [STAThread]
    public static int Main(string[] args)
    {
        Args = args;

        // Non-interactive desktop integration (used by install.sh): application menu, "Open with", file manager menus.
        if (args.Length >= 1 && args[0] is "--register-desktop" or "--unregister-desktop")
        {
            var langArg = Array.IndexOf(args, "--lang");
            Loc.Init(langArg >= 0 && langArg + 1 < args.Length ? args[langArg + 1] : AppSettings.Load().Language);
            if (args[0] == "--register-desktop")
            {
                LinuxShell.RegisterDesktopEntry();
                Console.WriteLine(Loc.T("fm.registered", string.Join(", ", FileManagerMenus.Register(LinuxShell.ExecutablePath)) is { Length: > 0 } m ? m : "–"));
            }
            else
            {
                LinuxShell.UnregisterDesktopEntry();
                Console.WriteLine(Loc.T("linux.unregistered"));
            }

            return 0;
        }

        // Build helper for the .deb: write the system-wide file manager menus (no GUI needed).
        if (args.Length == 3 && args[0] == "--export-fm-files")
        {
            Loc.Init("en");
            FileManagerMenus.ExportSystemFiles(args[1], args[2]);
            return 0;
        }

        var lang = Array.IndexOf(args, "--lang");
        Loc.Init(lang >= 0 && lang + 1 < args.Length ? args[lang + 1] : AppSettings.Load().Language);
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();

    public static string? Arg(string name)
    {
        var i = Array.IndexOf(Args, name);
        return i >= 0 && i + 1 < Args.Length ? Args[i + 1] : null;
    }

    /// <summary>Image paths from the command line (everything that is not an option or option value).</summary>
    public static List<string> Files() =>
        Args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || Args[i - 1] is not ("--lang" or "--nav" or "--select" or "--search" or "--screenshot" or "--theme" or "--switch-theme" or "--compare" or "--extract-to" or "--extract-here" or "--compare-with" or "--tab"))).ToList();
}
