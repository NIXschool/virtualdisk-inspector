using System.Diagnostics;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Desktop;

/// <summary>Desktop integration on Linux: temp folder, xdg-open, application menu entry with MIME types.</summary>
internal static class LinuxShell
{
    public static readonly string[] ImageExtensions = [".vmdk", ".ova", ".ovf", ".vhd", ".vhdx", ".avhdx", ".vdi", ".qcow2", ".qcow", ".img", ".iso", ".dmg", ".xva", ".vma", ".raw", .. VirtualDiskInspector.Core.Archives.ArchiveFormats.Extensions];

    // Current shared-mime-info names (x-vmdk-disk, x-vhdx-disk, …) plus the older VirtualBox ones.
    internal static readonly string[] MimeTypes =
    [
        "application/x-vmdk-disk", "application/x-vhd-disk", "application/x-vhdx-disk", "application/x-vdi-disk",
        "application/x-qemu-disk", "application/ovf", "application/x-raw-disk-image", "application/x-cd-image",
        "application/x-apple-diskimage",
        "application/zip", "application/x-7z-compressed", "application/vnd.rar", "application/x-rar", "application/x-tar",
        "application/x-compressed-tar", "application/x-bzip-compressed-tar", "application/x-xz-compressed-tar", "application/x-zstd-compressed-tar",
        "application/gzip", "application/x-bzip", "application/x-bzip2", "application/x-xz", "application/zstd",
        "application/x-virtualbox-vmdk", "application/x-virtualbox-vdi", "application/x-virtualbox-vhd", "application/x-virtualbox-vhdx",
        "application/x-virtualbox-ova", "application/x-virtualbox-ovf", "application/x-vmdk", "application/x-ovf",
    ];

    public static string TempRoot { get; } = Path.Combine(Path.GetTempPath(), "VirtualDiskInspector", Environment.ProcessId.ToString());

    private static string DesktopFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share", "applications", "virtualdisk-inspector.desktop");

    private static string IconFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share", "icons", "hicolor", "256x256", "apps", "virtualdisk-inspector.png");

    /// <summary>Path of the program as the user started it (AppImage file instead of its mount point).</summary>
    public static string ExecutablePath => Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } appImage ? appImage : Environment.ProcessPath!;

    public static string NewTempDir()
    {
        var dir = Path.Combine(TempRoot, Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static void CleanupTemp()
    {
        try
        {
            if (Directory.Exists(TempRoot)) Directory.Delete(TempRoot, recursive: true);
        }
        catch
        {
            // files may still be open
        }
    }

    public static void Open(string path) => Process.Start(new ProcessStartInfo("xdg-open", [path]) { UseShellExecute = false });

    public static void RegisterDesktopEntry()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(DesktopFile)!);
        Directory.CreateDirectory(Path.GetDirectoryName(IconFile)!);
        using (var src = typeof(LinuxShell).Assembly.GetManifestResourceStream("logo.png"))
        using (var dst = File.Create(IconFile))
        {
            src?.CopyTo(dst);
        }

        File.WriteAllText(DesktopFile, $"""
            [Desktop Entry]
            Type=Application
            Name=VirtualDisk Inspector
            Comment={Loc.T("app.tagline")}
            Exec="{ExecutablePath}" %F
            Icon=virtualdisk-inspector
            Terminal=false
            Categories=System;Utility;FileTools;
            MimeType={string.Join(";", MimeTypes)};
            Keywords=vmdk;ova;ovf;vhd;vhdx;vdi;disk;image;virtual;
            """);
        TryRun("update-desktop-database", Path.GetDirectoryName(DesktopFile)!);
    }

    public static void UnregisterDesktopEntry()
    {
        if (File.Exists(DesktopFile)) File.Delete(DesktopFile);
        if (File.Exists(IconFile)) File.Delete(IconFile);
        TryRun("update-desktop-database", Path.GetDirectoryName(DesktopFile)!);
        FileManagerMenus.Unregister();
    }

    internal static bool OnPath(string program) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':').Any(d => d.Length > 0 && File.Exists(Path.Combine(d, program)));

    private static void TryRun(string cmd, string arg)
    {
        try
        {
            Process.Start(new ProcessStartInfo(cmd, [arg]) { UseShellExecute = false, RedirectStandardError = true })?.WaitForExit(5000);
        }
        catch
        {
            // optional tool
        }
    }
}
