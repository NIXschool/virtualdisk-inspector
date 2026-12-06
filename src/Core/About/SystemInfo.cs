using System.Runtime.InteropServices;
using System.Text;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Core.About;

/// <summary>Version and environment facts for the About window ("copy for a bug report").</summary>
public static class SystemInfo
{
    public static string Platform => (OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsLinux() ? "Linux" : RuntimeInformation.OSDescription)
        + " " + RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant();

    public static string Runtime => ".NET " + Environment.Version.ToString(3);

    /// <summary>e.g. "Windows 11 Pro 24H2 (Build 26100.4351)" or "Debian GNU/Linux 12 (bookworm)".</summary>
    public static string OperatingSystemName
    {
        get
        {
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                    var product = key?.GetValue("ProductName") as string ?? "Windows";
                    var build = key?.GetValue("CurrentBuildNumber") as string ?? Environment.OSVersion.Version.Build.ToString();
                    var ubr = key?.GetValue("UBR") is int u ? "." + u : "";
                    var display = key?.GetValue("DisplayVersion") as string;

                    // Windows 11 still reports "Windows 10" in ProductName
                    if (int.TryParse(build, out var b) && b >= 22000)
                    {
                        product = product.Replace("Windows 10", "Windows 11");
                    }

                    return $"{product}{(display != null ? " " + display : "")} (Build {build}{ubr})";
                }

                if (File.Exists("/etc/os-release"))
                {
                    var pretty = File.ReadLines("/etc/os-release").FirstOrDefault(l => l.StartsWith("PRETTY_NAME=", StringComparison.Ordinal));
                    if (pretty != null)
                    {
                        return pretty[12..].Trim('"') + " · Kernel " + Environment.OSVersion.Version;
                    }
                }
            }
            catch
            {
                // fall through
            }

            return RuntimeInformation.OSDescription;
        }
    }

    public static string SettingsFolder => Anonymize(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VirtualDiskInspector"));

    public static string ProgramFolder => Anonymize(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));

    /// <summary>The text is meant for bug reports: replace the user's own folders (they contain the account name).</summary>
    private static string Anonymize(string path)
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            if (appData.Length > 0 && path.StartsWith(appData, StringComparison.OrdinalIgnoreCase))
            {
                return "%APPDATA%" + path[appData.Length..];
            }

            if (home.Length > 0 && path.StartsWith(home, StringComparison.OrdinalIgnoreCase))
            {
                return "%USERPROFILE%" + path[home.Length..];
            }
        }
        else if (home.Length > 1 && path.StartsWith(home, StringComparison.Ordinal))
        {
            return "~" + path[home.Length..];
        }

        return path;
    }

    public static List<(string Label, string Value)> Rows() =>
    [
        (Loc.T("about.rowVersion"), AppInfo.Version),
        (Loc.T("about.rowOs"), OperatingSystemName),
        (Loc.T("about.rowRuntime"), $"{Runtime} · {RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()}"),
        (Loc.T("about.rowLanguage"), Loc.NativeNames[Array.IndexOf(Loc.Languages, Loc.Language)]),
        (Loc.T("about.rowProgram"), ProgramFolder),
        (Loc.T("about.rowSettings"), SettingsFolder),
    ];

    /// <summary>Plain text for the clipboard.</summary>
    public static string ToText()
    {
        var sb = new StringBuilder("VirtualDisk Inspector\n");
        foreach (var (label, value) in Rows())
        {
            sb.Append(label).Append(": ").AppendLine(value);
        }

        return sb.ToString();
    }
}
