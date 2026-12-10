using System.Text;
using System.Xml.Linq;
using DiscUtils;
using DiscUtils.Streams;
using VirtualDiskInspector.Core.Crypto;
using VirtualDiskInspector.Core.Formats;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Core;

/// <summary>Description of one virtual disk inside an opened image.</summary>
public sealed record DiskInfo(string Label, string Format, long Capacity);

/// <summary>
/// An opened image file (.vmdk, .vhd(x), .vdi, .img, .iso, .ova, .ovf, .vma, ...) with all disks and volumes it contains.
/// All DiscUtils access of this session is serialised through <see cref="Sync"/>.
/// </summary>
public sealed class ImageSession : IDisposable
{
    private static readonly string[] DiskExtensions =
        [".vmdk", ".vhd", ".vhdx", ".avhdx", ".vdi", ".img", ".raw", ".dd", ".bin", ".iso", ".dmg", ".xva", ".qcow", ".qcow2", ".vma"];

    private readonly List<IDisposable> _owned = [];
    private readonly List<VirtualDisk> _disks = [];

    private ImageSession(string path)
    {
        SourcePath = path;
    }

    public string SourcePath { get; }

    public string DisplayName => Path.GetFileName(SourcePath);

    public object Sync { get; } = new();

    /// <summary>Time limit for file system parser calls (endless loops on crafted metadata).</summary>
    internal Security.Watchdog Guard { get; } = new();

    public List<DiskInfo> Disks { get; } = [];

    public List<VolumeNode> Volumes { get; } = [];

    /// <summary>Non-fatal problems found while opening (missing OVF references, unreadable volumes, ...).</summary>
    public List<string> Warnings { get; } = [];

    /// <summary>Disk images and archives that VirtualDisk Inspector opens itself (also nested inside a volume).</summary>
    public static bool IsSupportedFile(string name)
    {
        var ext = Path.GetExtension(name).ToLowerInvariant();
        return ext is ".ova" or ".ovf" || (DiskExtensions.Contains(ext) && ext is not (".bin" or ".dd" or ".raw"))
            || Archives.ArchiveFormats.HasArchiveExtension(name) || IsCompressedVma(name);
    }

    /// <summary>Compressed Proxmox backup (vzdump-qemu-….vma.zst/.lzo/.gz), opened as disks rather than as an archive.</summary>
    private static bool IsCompressedVma(string name)
    {
        var lower = name.ToLowerInvariant();
        return lower.EndsWith(".vma.zst", StringComparison.Ordinal) || lower.EndsWith(".vma.lzo", StringComparison.Ordinal)
            || lower.EndsWith(".vma.gz", StringComparison.Ordinal);
    }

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

    /// <summary>Temporary files of this session (decompressed archive content, caches); removed on dispose.</summary>
    private string TempDir { get; } = Path.Combine(Path.GetTempPath(), "VirtualDiskInspector", Environment.ProcessId.ToString(), "s-" + Guid.NewGuid().ToString("N")[..8]);

    /// <summary>True when the file is an archive (ZIP, 7z, RAR, TAR, .gz …) rather than a disk image.</summary>
    public bool IsArchive { get; private set; }

    private void Load()
    {
        var ext = Path.GetExtension(SourcePath).ToLowerInvariant();
        if (!IsCompressedVma(SourcePath) && (Archives.ArchiveFormats.HasArchiveExtension(SourcePath)
            || (!DiskExtensions.Contains(ext) && ext is not (".ova" or ".ovf") && IsArchiveFile(SourcePath))))
        {
            LoadArchive();
            return;
        }

        switch (ext)
        {
            case ".zst" or ".lzo" or ".gz" when IsCompressedVma(SourcePath):
                LoadCompressedVma(SourcePath);
                break;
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
            throw new InvalidDataException(Loc.T("err.noDisk") + details);
        }

        BuildVolumes();
    }

    private static bool IsArchiveFile(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            return Archives.ArchiveFormats.Detect(fs) is not null and not Archives.ArchiveKind.Tar;
        }
        catch
        {
            return false;
        }
    }

    private void LoadArchive()
    {
        IsArchive = true;
        var archive = Archives.ArchiveSource.Open(SourcePath, TempDir);
        var fs = archive.NeedsPassword ? null : archive.CreateFileSystem(null);
        var node = new VolumeNode(this, archive, fs, Loc.T("vol.archive"), fs?.Size ?? new FileInfo(SourcePath).Length);
        Volumes.Add(node);
    }

    private void LoadOva(string path)
    {
        var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
        _owned.Add(fs);
        if (!TarReader.LooksLikeTar(fs))
        {
            throw new InvalidDataException(Loc.T("err.ovaNotTar"));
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
                Warnings.Add(Loc.T("warn.truncated", name, PathUtil.FormatSize(Math.Max(0, fs.Length - entry.DataOffset)), PathUtil.FormatSize(entry.Size)));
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
            // the OVF is untrusted: only files inside its own folder (no network shares, no absolute or ../ paths)
            var file = Security.PathSafety.TryResolve(dir, href!, allowAbsolute: false, out var unsafeReason);
            if (file == null)
            {
                Warnings.Add(unsafeReason!);
                continue;
            }

            if (!File.Exists(file))
            {
                Warnings.Add(Loc.T("warn.ovfMissing", href));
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
        if (ext == ".vma" || HasVmaSignature(file))
        {
            var vmaFile = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
            _owned.Add(vmaFile);
            LoadVma(vmaFile);
            return;
        }

        if (ext is ".vmdk" or ".vhd" or ".vhdx" or ".avhdx" or ".vdi" or ".dmg" or ".xva" or ".iso")
        {
            // references to other files (extents, parents) are checked before DiscUtils follows them;
            // self-contained images are read through a guarded stream (truncated files must not spin forever)
            if (Security.ReferenceCheck.Check(file))
            {
                var guarded = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
                _owned.Add(guarded);
                AddDisk(OpenDiskStream(guarded, file), Path.GetFileName(file));
                return;
            }

            try
            {
                // Path-based open supports multi-file images (descriptor + extents, differencing chains).
                disk = VirtualDisk.OpenDisk(file, FileAccess.Read);
            }
            catch (Exception ex) when (ext != ".vmdk")
            {
                Warnings.Add(Loc.T("warn.tryDetect", Path.GetFileName(file), ex.Message));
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

    private static bool HasVmaSignature(string file)
    {
        try
        {
            using var fs = File.OpenRead(file);
            Span<byte> head = stackalloc byte[4];
            return fs.ReadAtLeast(head, 4, throwOnEndOfStream: false) == 4 && VmaArchive.IsVma(head);
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>Proxmox backup: every disk image in the archive becomes a disk of this session.</summary>
    private void LoadVma(Stream file)
    {
        var vma = VmaArchive.Open(file, ownsFile: false);
        _owned.Add(vma);
        Warnings.AddRange(vma.Warnings);
        VmConfig = vma.Configs.Select(c => (c.Name, c.Data)).ToList();
        foreach (var dev in vma.Devices)
        {
            if (dev.MissingClusters > 0)
            {
                Warnings.Add(Loc.T("warn.vmaMissing", dev.Name, PathUtil.FormatSize(dev.MissingClusters * VmaArchive.ClusterSize)));
            }

            var disk = new DiscUtils.Raw.Disk(SparseStream.FromStream(dev.Open(), Ownership.Dispose), Ownership.Dispose);
            _formatLabels[disk] = "Proxmox VMA";
            AddDisk(disk, dev.Name);
        }
    }

    /// <summary>
    /// .vma.zst/.lzo/.gz cannot be read at random positions: the archive is decompressed into the session's temp folder
    /// once (within the temp budget, so a compression bomb cannot fill the drive) and opened from there.
    /// </summary>
    private void LoadCompressedVma(string path)
    {
        Directory.CreateDirectory(TempDir);
        var budget = new Security.TempBudget(Security.Limits.TempBudget(TempDir));
        var tmp = Path.Combine(TempDir, "backup.vma");
        using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16))
        using (var output = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20))
        {
            var head = new byte[16];
            var n = input.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            input.Position = 0;
            if (Lzop.IsLzop(head.AsSpan(0, n)))
            {
                Lzop.Decompress(input, output, budget);
            }
            else if (Archives.ArchiveFormats.Detect(input) is { } kind && Archives.ArchiveFormats.IsCompressedStream(kind))
            {
                Archives.ArchiveFormats.Decompress(kind, input, output, budget);
            }
            else
            {
                throw new InvalidDataException(Loc.T("err.vmaCompression", Path.GetFileName(path)));
            }
        }

        var fs = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 16);
        _owned.Add(fs);
        LoadVma(fs);
    }

    /// <summary>Configuration files of a Proxmox backup (qemu-server.conf …); empty for other images.</summary>
    public List<(string Name, byte[] Data)> VmConfig { get; private set; } = [];

    /// <summary>Format labels for disks that DiscUtils sees as raw (e.g. QCOW2, decoded by our own reader).</summary>
    private readonly Dictionary<VirtualDisk, string> _formatLabels = [];
    private readonly Dictionary<VirtualDisk, Qcow2Stream> _encryptedQcow = [];

    /// <summary>Opens a disk from a stream, choosing the format by content signature first, then by name.</summary>
    private VirtualDisk OpenDiskStream(Stream s, string name)
    {
        s = new Security.EofGuardStream(s);
        var head = new byte[512];
        s.Position = 0;
        var n = s.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        s.Position = 0;
        var sig = Encoding.ASCII.GetString(head, 0, Math.Min(n, 8));

        if (Qcow2Stream.IsQcow2(head))
        {
            try
            {
                var qcow = Qcow2Stream.Open(s, ownsFile: false, File.Exists(name) ? name : null);
                var disk = new DiscUtils.Raw.Disk(SparseStream.FromStream(qcow, Ownership.Dispose), Ownership.Dispose);
                _formatLabels[disk] = qcow.Description;
                if (qcow.IsEncrypted)
                {
                    _encryptedQcow[disk] = qcow;
                }

                return disk;
            }
            catch (NotSupportedException ex)
            {
                throw new NotSupportedException(Loc.T("err.qcowUnsupported", Path.GetFileName(name), ex.Message), ex);
            }
            catch (FileNotFoundException ex)
            {
                throw new FileNotFoundException(Loc.T("err.qcowBacking", Path.GetFileName(name), ex.FileName), ex.FileName, ex);
            }
        }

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
        var format = _formatLabels.TryGetValue(disk, out var custom) ? custom : type == null ? "?" : $"{type.Name}";
        Disks.Add(new DiskInfo(label, format, disk.Capacity));
    }

    private void BuildVolumes()
    {
        // Partitions are enumerated per disk (unambiguous disk association, even for cloned disks with equal signatures);
        // LVM logical volumes come from a combined manager, because a volume group may span several disks.
        for (var i = 0; i < _disks.Count; i++)
        {
            if (_encryptedQcow.TryGetValue(_disks[i], out var qcow))
            {
                // Encrypted QCOW2: the disk content is unreadable until unlocked. Present the embedded LUKS header as an
                // encrypted "volume", so the normal unlock flow (dialog, brute-force brake) applies.
                var disk = _disks[i];
                var info = new LogicalVolumeInfo(Guid.NewGuid(), null!, () => SparseStream.FromStream(qcow.OpenLuksRegion(), Ownership.Dispose),
                    qcow.Length, 0, LogicalVolumeStatus.Healthy, "QCOW2-LUKS:" + Disks[i].Label); // length shown = disk size
                var node = new VolumeNode(this, info, Loc.T("vol.qcowEncrypted"), _disks.Count > 1 ? Disks[i].Label : null) { EncryptedQcow = (disk, qcow, i) };
                node.Initialize();
                Volumes.Add(node);
                continue;
            }

            var partitionNo = 0;
            foreach (var lv in new VolumeManager(_disks[i]).GetLogicalVolumes().Where(v => v.PhysicalVolume != null))
            {
                var kind = lv.PhysicalVolume!.VolumeType == PhysicalVolumeType.EntireDisk ? Loc.T("vol.wholeDisk") : Loc.T("vol.partition", ++partitionNo);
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
            AddVolume(lv, Loc.T("vol.lvm"), null);
        }
    }

    private void AddVolume(LogicalVolumeInfo lv, string kind, string? diskLabel)
    {
        var node = new VolumeNode(this, lv, kind, diskLabel);
        node.Initialize();
        Volumes.Add(node);
    }

    /// <summary>
    /// Unlocks an encrypted (LUKS) volume with a passphrase or key file content. On success the volumes inside it
    /// (file system, partitions or LVM) are added to <see cref="Volumes"/> right after it and returned.
    /// Failed attempts are throttled by <see cref="UnlockGuard"/>: throws <see cref="UnlockThrottledException"/> while locked
    /// and <see cref="WrongKeyException"/> for a wrong key. The caller should zero <paramref name="secret"/> afterwards.
    /// </summary>
    public IReadOnlyList<VolumeNode> Unlock(VolumeNode volume, byte[] secret, CancellationToken ct = default)
    {
        if (!volume.CanUnlock)
        {
            throw new NotSupportedException(volume.UnlockUnsupportedReason ?? Loc.T("unlock.notEncrypted"));
        }

        var guardKey = UnlockGuard.KeyFor(SourcePath, volume.Identity);
        var remaining = UnlockGuard.Remaining(guardKey);
        if (remaining > TimeSpan.Zero)
        {
            throw new UnlockThrottledException(remaining);
        }

        if (volume.IsBitLocker)
        {
            return UnlockBitLocker(volume, secret, guardKey, ct);
        }

        if (volume.Archive is { } archive)
        {
            return UnlockArchive(volume, archive, secret, guardKey, ct);
        }

        LuksHeader header;
        List<byte[]> material;
        lock (Sync)
        {
            using var s = volume.OpenRawStream();
            header = LuksHeader.Read(s);
            material = header.ReadKeyMaterial(s);
        }

        // The key derivation (PBKDF2/Argon2) takes seconds – run it without holding the session lock.
        LuksPayload? payload;
        try
        {
            payload = header.TryUnlock(secret, material, ct);
        }
        finally
        {
            foreach (var m in material)
            {
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(m);
            }
        }

        if (payload == null)
        {
            var (delay, failures) = UnlockGuard.RegisterFailure(guardKey);
            throw new WrongKeyException(delay, failures);
        }

        UnlockGuard.RegisterSuccess(guardKey);
        if (volume.EncryptedQcow is { } enc)
        {
            using (payload)
            lock (Sync)
            {
                enc.Qcow.SetDecryption(SectorCipher.Create(payload.Cipher, payload.MasterKey));
                var qcowChildren = new List<VolumeNode>();
                var partNo = 0;
                var label = _disks.Count > 1 ? Disks[enc.DiskIndex].Label : null;
                foreach (var lv in new VolumeManager(enc.Disk).GetLogicalVolumes())
                {
                    var kind = lv.PhysicalVolume == null ? Loc.T("vol.lvm")
                        : lv.PhysicalVolume.VolumeType == PhysicalVolumeType.EntireDisk ? Loc.T("vol.wholeDisk")
                        : Loc.T("vol.partition", ++partNo);
                    var node = new VolumeNode(this, lv, kind, label) { Parent = volume };
                    node.Initialize();
                    qcowChildren.Add(node);
                }

                Volumes.InsertRange(Volumes.IndexOf(volume) + 1, qcowChildren);
                volume.MarkUnlocked(qcowChildren);
                return qcowChildren;
            }
        }

        using (payload)
        lock (Sync)
        {
            var cipher = SectorCipher.Create(payload.Cipher, payload.MasterKey);
            return AddDecrypted(volume, new DecryptingStream(volume.OpenRawStream(), cipher, payload.Offset, payload.Length, payload.SectorSize, payload.IvTweak));
        }
    }

    private IReadOnlyList<VolumeNode> UnlockBitLocker(VolumeNode volume, byte[] secret, string guardKey, CancellationToken ct)
    {
        BitLockerVolume bl;
        lock (Sync)
        {
            using var s = volume.OpenRawStream();
            bl = BitLockerVolume.Read(s);
        }

        // Key stretching (2^20 SHA-256 rounds per protector) runs without holding the session lock.
        var keys = bl.TryUnlock(secret, ct);
        if (keys == null)
        {
            var (delay, failures) = UnlockGuard.RegisterFailure(guardKey);
            throw new WrongKeyException(delay, failures);
        }

        UnlockGuard.RegisterSuccess(guardKey);
        using (keys)
        lock (Sync)
        {
            return AddDecrypted(volume, new BitLockerStream(volume.OpenRawStream(), bl, keys));
        }
    }

    private IReadOnlyList<VolumeNode> UnlockArchive(VolumeNode volume, Archives.ArchiveSource archive, byte[] secret, string guardKey, CancellationToken ct)
    {
        var password = System.Text.Encoding.UTF8.GetString(secret).TrimEnd('\r', '\n');
        var fs = archive.CreateFileSystem(password, ct);
        if (fs == null)
        {
            var (delay, failures) = UnlockGuard.RegisterFailure(guardKey);
            throw new WrongKeyException(delay, failures);
        }

        UnlockGuard.RegisterSuccess(guardKey);
        lock (Sync)
        {
            var child = new VolumeNode(this, archive, fs, Loc.T("vol.decrypted"), fs.Size) { Parent = volume };
            Volumes.Insert(Volumes.IndexOf(volume) + 1, child);
            volume.MarkUnlocked([child]);
            return [child];
        }
    }

    /// <summary>Adds the volumes found in a decrypted stream below <paramref name="volume"/>. Caller holds the lock.</summary>
    private IReadOnlyList<VolumeNode> AddDecrypted(VolumeNode volume, Stream plain)
    {
        var sparse = SparseStream.FromStream(plain, Ownership.Dispose);
        _owned.Add(sparse);

        var children = new List<VolumeNode>();
        var partitionNo = 0;
        var found = new VolumeManager(sparse).GetLogicalVolumes();
        var hasLvm = found.Any(v => v.PhysicalVolume == null);
        foreach (var lv in found)
        {
            // With LVM inside, the whole-disk entry is just the physical volume – hide it.
            if (hasLvm && lv.PhysicalVolume?.VolumeType == PhysicalVolumeType.EntireDisk)
            {
                continue;
            }

            var kind = lv.PhysicalVolume == null ? Loc.T("vol.lvm")
                : lv.PhysicalVolume.VolumeType == PhysicalVolumeType.EntireDisk ? Loc.T("vol.decrypted")
                : Loc.T("vol.partition", ++partitionNo);
            var node = new VolumeNode(this, lv, kind, volume.DiskLabel) { Parent = volume };
            node.Initialize();
            children.Add(node);
        }

        if (children.Count == 0)
        {
            // Nothing recognised inside – still show the decrypted volume, so it can be exported raw.
            var whole = new LogicalVolumeInfo(Guid.NewGuid(), null!, () => new SubStream(sparse, Ownership.None, 0, sparse.Length),
                sparse.Length, 0, LogicalVolumeStatus.Healthy, volume.Identity + ":decrypted");
            var node = new VolumeNode(this, whole, Loc.T("vol.decrypted"), volume.DiskLabel) { Parent = volume };
            node.Initialize();
            children.Add(node);
        }

        var index = Volumes.IndexOf(volume);
        Volumes.InsertRange(index + 1, children);
        volume.MarkUnlocked(children);
        return children;
    }

    /// <summary>Opens the complete content of disk <paramref name="index"/> (e.g. to convert it into a raw image).</summary>
    public Stream OpenDiskContent(int index)
    {
        lock (Sync)
        {
            return new LockedStream(_disks[index].Content, Sync, ownPosition: true);
        }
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

        try
        {
            if (Directory.Exists(TempDir))
            {
                Directory.Delete(TempDir, recursive: true);
            }
        }
        catch
        {
            // files may still be open elsewhere; the app removes its temp root on exit
        }
    }
}
