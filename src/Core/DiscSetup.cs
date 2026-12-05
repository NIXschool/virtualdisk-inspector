using System.Reflection;
using DiscUtils.Setup;

namespace VirtualDiskInspector.Core;

/// <summary>
/// Registers all DiscUtils plug-in assemblies (disk formats, volume managers, file systems).
/// DiscUtils discovers factories via attributes, which on .NET Core must be registered explicitly.
/// </summary>
internal static class DiscSetup
{
    private static int _done;

    private static readonly string[] PluginAssemblies =
    [
        "DiscUtils.Vmdk", "DiscUtils.Vhd", "DiscUtils.Vhdx", "DiscUtils.Vdi", "DiscUtils.Dmg",
        "DiscUtils.Xva", "DiscUtils.OpticalDisk", "DiscUtils.Lvm",
        "DiscUtils.Ext", "DiscUtils.Xfs", "DiscUtils.Btrfs", "DiscUtils.Ntfs", "DiscUtils.Fat",
        "DiscUtils.HfsPlus", "DiscUtils.SquashFs", "DiscUtils.Iso9660", "DiscUtils.Udf", "DiscUtils.Swap",
    ];

    public static void EnsureRegistered()
    {
        if (Interlocked.Exchange(ref _done, 1) == 1)
        {
            return;
        }

        foreach (var name in PluginAssemblies)
        {
            try
            {
                SetupHelper.RegisterAssembly(Assembly.Load(name));
            }
            catch
            {
                // A missing optional plug-in only reduces format coverage; never fatal.
            }
        }
    }
}
