using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace VirtualDiskInspector.App;

/// <summary>Windows shell helpers: temp folder, opening files/folders, "Open with" registration (per user, no admin).</summary>
internal static class ShellIntegration
{
    public static readonly string[] ImageExtensions = [".vmdk", ".ova", ".ovf", ".vhd", ".vhdx", ".avhdx", ".vdi", ".qcow2", ".qcow", ".img", ".iso", ".dmg", ".xva"];

    private const string ProgId = "VirtualDiskInspector.Image";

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

    public static void ShowInExplorer(string folder)
    {
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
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
            using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ext}\OpenWithProgids");
            key.SetValue(ProgId, Array.Empty<byte>(), RegistryValueKind.None);
        }

        NotifyShell();
    }

    public static void UnregisterOpenWith()
    {
        Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\{ProgId}", false);
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\Applications\VirtualDiskInspector.exe", false);
        foreach (var ext in ImageExtensions)
        {
            using var key = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{ext}\OpenWithProgids", writable: true);
            key?.DeleteValue(ProgId, false);
        }

        NotifyShell();
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    private static void NotifyShell() => SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
}
