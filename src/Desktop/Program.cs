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
        Args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || Args[i - 1] is not ("--lang" or "--nav" or "--select" or "--search" or "--screenshot" or "--theme" or "--switch-theme"))).ToList();
}
