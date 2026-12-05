using System.Text;
using System.Xml.Linq;
using DiscUtils;
using DiscUtils.Streams;

namespace VirtualDiskInspector.Core;

/// <summary>Description of one virtual disk inside an opened image.</summary>
public sealed record DiskInfo(string Label, string Format, long Capacity);

/// <summary>
/// An opened image file (.vmdk, .vhd(x), .vdi, .img, .iso, .ova, .ovf, ...) with all disks and volumes it contains.
/// All DiscUtils access of this session is serialised through <see cref="Sync"/>.
/// </summary>
public sealed class ImageSession : IDisposable
{
    private static readonly string[] DiskExtensions =
        [".vmdk", ".vhd", ".vhdx", ".avhdx", ".vdi", ".img", ".raw", ".dd", ".bin", ".iso", ".dmg", ".xva", ".qcow"];

    private readonly List<IDisposable> _owned = [];
    private readonly List<VirtualDisk> _disks = [];

    private ImageSession(string path)
    {
        SourcePath = path;
    }

    public string SourcePath { get; }

    public string DisplayName => Path.GetFileName(SourcePath);

    public object Sync { get; } = new();

    public List<DiskInfo> Disks { get; } = [];

    public List<VolumeNode> Volumes { get; } = [];

    /// <summary>Non-fatal problems found while opening (missing OVF references, unreadable volumes, ...).</summary>
    public List<string> Warnings { get; } = [];

    public static ImageSession Open(string path)
    {
        DiscSetup.EnsureRegistered();
        var session = new ImageSession(Path.GetFullPath(path));
        try
        {
            session.Load();
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    private void Load()
    {
        var ext = Path.GetExtension(SourcePath).ToLowerInvariant();
        switch (ext)
        {
            case ".ova":
                LoadOva(SourcePath);
                break;
            case ".ovf":
                LoadOvf(SourcePath);
                break;
            default:
                OpenDiskFile(SourcePath);
                break;
        }

        if (_disks.Count == 0)
        {
            var details = Warnings.Count > 0 ? Environment.NewLine + string.Join(Environment.NewLine, Warnings) : "";
            throw new InvalidDataException("Keine lesbare virtuelle Festplatte gefunden." + details);
        }

        BuildVolumes();
    }

    private void LoadOva(string path)
    {
        var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
        _owned.Add(fs);
        if (!TarReader.LooksLikeTar(fs))
        {
            throw new InvalidDataException("Die OVA-Datei ist kein gültiges tar-Archiv.");
        }

        LoadTar(fs);
    }

    private void LoadTar(FileStream fs)
    {
        foreach (var entry in TarReader.ReadIndex(fs).Where(e => IsDiskName(e.Name)))
        {
            var name = Path.GetFileName(entry.Name);
            if (entry.DataOffset + entry.Size > fs.Length)
            {
                Warnings.Add($"{name}: Archiv ist abgeschnitten (nur {PathUtil.FormatSize(Math.Max(0, fs.Length - entry.DataOffset))} von {PathUtil.FormatSize(entry.Size)} vorhanden) – Download unvollständig?");
                continue;
            }

            TryAdd(name, () => OpenDiskStream(new SubStream(fs, entry.DataOffset, entry.Size), entry.Name));
        }
    }

    private void TryAdd(string label, Func<VirtualDisk> open)
    {
        try
        {
            AddDisk(open(), label);
        }
        catch (Exception ex)
        {
            Warnings.Add($"{label}: {ex.Message}");
        }
    }

    private void LoadOvf(string path)
    {
        var dir = Path.GetDirectoryName(path)!;
        var doc = XDocument.Load(path);
        var hrefs = doc.Descendants()
            .Where(e => e.Name.LocalName == "File")
            .Select(e => e.Attributes().FirstOrDefault(a => a.Name.LocalName == "href")?.Value)
            .Where(h => !string.IsNullOrEmpty(h))
            .ToList();

        foreach (var href in hrefs)
        {
            var file = Path.Combine(dir, href!);
            if (!File.Exists(file))
            {
                Warnings.Add($"In der OVF referenzierte Datei fehlt: {href}");
                continue;
            }

            if (IsDiskName(file))
            {
                try
                {
                    OpenDiskFile(file);
                }
                catch (Exception ex)
                {
                    Warnings.Add($"{href}: {ex.Message}");
                }
            }
        }
    }

    private void OpenDiskFile(string file)
    {
        VirtualDisk? disk = null;
        var ext = Path.GetExtension(file).ToLowerInvariant();
        if (ext is ".vmdk" or ".vhd" or ".vhdx" or ".avhdx" or ".vdi" or ".dmg" or ".xva" or ".iso")
        {
            try
            {
                // Path-based open supports multi-file images (descriptor + extents, differencing chains).
                disk = VirtualDisk.OpenDisk(file, FileAccess.Read);
            }
            catch (Exception ex) when (ext != ".vmdk")
            {
                Warnings.Add($"{Path.GetFileName(file)}: {ex.Message} – versuche Formaterkennung.");
            }
        }

        if (disk == null)
        {
            var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
            _owned.Add(fs);
            if (TarReader.LooksLikeTar(fs))
            {
                LoadTar(fs);
                return;
            }

            disk = OpenDiskStream(fs, file);
        }

        AddDisk(disk, Path.GetFileName(file));
    }

    /// <summary>Opens a disk from a stream, choosing the format by content signature first, then by name.</summary>
    private static VirtualDisk OpenDiskStream(Stream s, string name)
    {
        var head = new byte[512];
        s.Position = 0;
        var n = s.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        s.Position = 0;
        var sig = Encoding.ASCII.GetString(head, 0, Math.Min(n, 8));

        if (sig.StartsWith("KDMV", StringComparison.Ordinal) || sig.StartsWith("# Disk", StringComparison.Ordinal))
        {
            return new DiscUtils.Vmdk.Disk(s, Ownership.None);
        }

        if (sig == "vhdxfile")
        {
            return new DiscUtils.Vhdx.Disk(s, Ownership.None);
        }

        if (sig == "conectix")
        {
            return new DiscUtils.Vhd.Disk(s, Ownership.None);
        }

        if (n >= 0x44 && BitConverter.ToUInt32(head, 0x40) == 0xBEDA107F)
        {
            return new DiscUtils.Vdi.Disk(s, Ownership.None);
        }

        if (s.Length >= 512)
        {
            // Fixed VHD: footer at the end only.
            var footer = new byte[8];
            s.Position = s.Length - 512;
            s.ReadExactly(footer);
            s.Position = 0;
            if (Encoding.ASCII.GetString(footer) == "conectix")
            {
                return new DiscUtils.Vhd.Disk(s, Ownership.None);
            }
        }

        if (sig.StartsWith("QFI", StringComparison.Ordinal))
        {
            throw new NotSupportedException($"{Path.GetFileName(name)}: QCOW2 wird nicht unterstützt – bitte vorher mit qemu-img konvertieren.");
        }

        return new DiscUtils.Raw.Disk(s, Ownership.None);
    }

    private static bool IsDiskName(string name)
    {
        var ext = Path.GetExtension(name).ToLowerInvariant();
        return DiskExtensions.Contains(ext) || ext.Length == 0;
    }

    private void AddDisk(VirtualDisk disk, string label)
    {
        _disks.Add(disk);
        _owned.Add(disk);
        var type = disk.DiskTypeInfo;
        var format = type == null ? "?" : $"{type.Name}";
        Disks.Add(new DiskInfo(label, format, disk.Capacity));
    }

    private void BuildVolumes()
    {
        // Partitions are enumerated per disk (unambiguous disk association, even for cloned disks with equal signatures);
        // LVM logical volumes come from a combined manager, because a volume group may span several disks.
        for (var i = 0; i < _disks.Count; i++)
        {
            var partitionNo = 0;
            foreach (var lv in new VolumeManager(_disks[i]).GetLogicalVolumes().Where(v => v.PhysicalVolume != null))
            {
                var kind = lv.PhysicalVolume!.VolumeType == PhysicalVolumeType.EntireDisk ? "Ganze Disk" : $"Partition {++partitionNo}";
                AddVolume(lv, kind, _disks.Count > 1 ? Disks[i].Label : null);
            }
        }

        var combined = new VolumeManager();
        foreach (var d in _disks)
        {
            combined.AddDisk(d);
        }

        foreach (var lv in combined.GetLogicalVolumes().Where(v => v.PhysicalVolume == null))
        {
            AddVolume(lv, "LVM-Volume", null);
        }
    }

    private void AddVolume(LogicalVolumeInfo lv, string kind, string? diskLabel)
    {
        var node = new VolumeNode(this, lv, kind, diskLabel);
        node.Initialize();
        Volumes.Add(node);
    }

    public void Dispose()
    {
        lock (Sync)
        {
            foreach (var v in Volumes)
            {
                v.DisposeFileSystem();
            }

            for (var i = _owned.Count - 1; i >= 0; i--)
            {
                try
                {
                    _owned[i].Dispose();
                }
                catch
                {
                    // ignore on shutdown
                }
            }

            _owned.Clear();
        }
    }
}
