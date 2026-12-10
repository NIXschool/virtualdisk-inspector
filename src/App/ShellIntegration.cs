using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.App;

/// <summary>Windows shell helpers: temp folder, opening files/folders, "Open with" registration (per user, no admin).</summary>
internal static class ShellIntegration
{
    public static readonly string[] DiskImageExtensions = [".vmdk", ".ova", ".ovf", ".vhd", ".vhdx", ".avhdx", ".vdi", ".qcow2", ".qcow", ".img", ".iso", ".dmg", ".xva", ".vma"];

    /// <summary>Disk images and archives (open dialog, "Open with", right-click menu). Never registered as default program.</summary>
    public static readonly string[] ImageExtensions = [.. DiskImageExtensions, .. VirtualDiskInspector.Core.Archives.ArchiveFormats.Extensions];

    private const string ProgId = "VirtualDiskInspector.Image";

    private const string MenuKey = "VirtualDiskInspector";

    public static string TempRoot { get; } = Path.Combine(Path.GetTempPath(), "VirtualDiskInspector", Environment.ProcessId.ToString());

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
            if (Directory.Exists(TempRoot))
            {
                Directory.Delete(TempRoot, recursive: true);
            }
        }
        catch
        {
            // files may still be open in another program; leftovers are harmless
        }
    }

    public static void OpenWithDefaultApp(string path)
    {
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    public static void OpenWithDialog(string path)
    {
        Process.Start(new ProcessStartInfo("rundll32.exe", $"shell32.dll,OpenAs_RunDLL \"{path}\"") { UseShellExecute = false });
    }

    /// <summary>Opens Explorer with the file selected.</summary>
    public static void SelectInExplorer(string file)
    {
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true });
    }

    public static void ShowInExplorer(string folder)
    {
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    }

    /// <summary>UI language for the installer and uninstaller (they use it instead of asking).</summary>
    public static void SaveUiLanguage(string code)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(@"Software\VirtualDiskInspector");
            key.SetValue("UiLanguage", code);
        }
        catch
        {
            // optional
        }
    }

    public static void RegisterOpenWith()
    {
        var exe = Environment.ProcessPath!;
        using (var prog = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}"))
        {
            prog.SetValue("", VirtualDiskInspector.Core.Localization.Loc.T("shell.progIdName"));
            using (var icon = prog.CreateSubKey("DefaultIcon"))
            {
                icon.SetValue("", $"\"{exe}\",0");
            }

            using var cmd = prog.CreateSubKey(@"shell\open\command");
            cmd.SetValue("", $"\"{exe}\" \"%1\"");
        }

        using (var app = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Applications\VirtualDiskInspector.exe"))
        {
            app.SetValue("FriendlyAppName", "VirtualDisk Inspector");
            using var cmd = app.CreateSubKey(@"shell\open\command");
            cmd.SetValue("", $"\"{exe}\" \"%1\"");
        }

        foreach (var ext in ImageExtensions)
        {
            using (var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ext}\OpenWithProgids"))
            {
                key.SetValue(ProgId, Array.Empty<byte>(), RegistryValueKind.None);
            }

            if (Windows11PackageActive)
            {
                // the packaged menu already appears in both context menus – a classic entry would show up twice
                Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\SystemFileAssociations\{ext}\shell\{MenuKey}", false);
            }
            else
            {
                RegisterContextMenu(ext, exe);
            }
        }

        NotifyShell();
    }

    /// <summary>Installed version on Windows 11: the installer registered the sparse package with the modern menu.</summary>
    private static bool Windows11PackageActive =>
        Environment.OSVersion.Version.Build >= 22000
        && File.Exists(Path.Combine(AppContext.BaseDirectory, "VirtualDiskInspector-shell.msix"));

    /// <summary>
    /// Right-click submenu "VirtualDisk Inspector" for one extension (classic Explorer menu; Windows 11 lists it under
    /// "Show more options"). SystemFileAssociations applies regardless of which program owns the extension.
    /// </summary>
    private static void RegisterContextMenu(string ext, string exe)
    {
        using var menu = Registry.CurrentUser.CreateSubKey($@"Software\Classes\SystemFileAssociations\{ext}\shell\{MenuKey}");
        menu.SetValue("MUIVerb", "VirtualDisk Inspector");
        menu.SetValue("Icon", $"\"{exe}\",0");
        menu.SetValue("SubCommands", "");
        (string Key, string Label, string Args, bool SeparatorBefore)[] items =
        [
            ("1open", Loc.T("ctx.open"), "\"%1\"", false),
            ("2extractTo", Loc.T("ctx.extractTo"), "--extract-to \"%1\"", true),
            ("3extractHere", Loc.T("ctx.extractHere"), "--extract-here \"%1\"", false),
            ("4compare", Loc.T("ctx.compare"), "--compare-with \"%1\"", true),
        ];
        foreach (var (key, label, args, separator) in items)
        {
            using var item = menu.CreateSubKey($@"shell\{key}");
            item.SetValue("MUIVerb", label);
            if (separator)
            {
                item.SetValue("CommandFlags", 0x20, RegistryValueKind.DWord); // ECF_SEPARATORBEFORE
            }

            using var cmd = item.CreateSubKey("command");
            cmd.SetValue("", $"\"{exe}\" {args}");
        }
    }

    public static void UnregisterOpenWith()
    {
        Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\{ProgId}", false);
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\Applications\VirtualDiskInspector.exe", false);
        foreach (var ext in ImageExtensions)
        {
            using var key = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{ext}\OpenWithProgids", writable: true);
            key?.DeleteValue(ProgId, false);
            Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\SystemFileAssociations\{ext}\shell\{MenuKey}", false);
        }

        NotifyShell();
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    private static void NotifyShell() => SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
}
