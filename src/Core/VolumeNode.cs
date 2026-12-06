using System.Text;
using System.Text.RegularExpressions;
using DiscUtils;
using VirtualDiskInspector.Core.Crypto;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Core;

/// <summary>
/// One logical volume (partition, LVM logical volume or whole disk) and – if recognised – its file system.
/// All methods are thread-safe; they serialise on the owning session's lock.
/// </summary>
public sealed class VolumeNode
{
    private readonly LogicalVolumeInfo? _info;
    private readonly string? _identity;
    private DiscFileSystem? _fs;
    private Dictionary<int, string>? _users;
    private Dictionary<int, string>? _groups;

    internal VolumeNode(ImageSession session, LogicalVolumeInfo info, string kind, string? diskLabel)
    {
        Session = session;
        _info = info;
        Kind = kind;
        DiskLabel = diskLabel;
        Length = info.Length;
    }

    /// <summary>Archive (ZIP, 7z, RAR, TAR …) – a file system without partition underneath.</summary>
    internal VolumeNode(ImageSession session, Archives.ArchiveSource archive, Archives.ArchiveFileSystem? fs, string kind, long length)
    {
        Session = session;
        Archive = archive;
        Kind = kind;
        Length = length;
        _identity = "archive:" + archive.SourcePath + (fs == null ? "" : ":open");
        if (fs != null)
        {
            _fs = fs;
            FileSystemType = archive.Label;
            LoadAccountNames();
        }
        else
        {
            IsEncrypted = true;
            CanUnlock = true;
            EncryptionDetails = archive.EncryptionDetails;
            FileSystemType = Loc.T("arc.locked", archive.Label);
        }
    }

    /// <summary>Set for archive volumes.</summary>
    internal Archives.ArchiveSource? Archive { get; }

    public bool IsArchive => Archive != null;

    /// <summary>Raw export ("save as .img") only makes sense for real volumes.</summary>
    public bool CanExportRaw => _info != null;

    public ImageSession Session { get; }

    public string Kind { get; }

    public string? DiskLabel { get; }

    public long Length { get; }

    public string? FileSystemType { get; private set; }

    public string? VolumeLabel { get; private set; }

    public string? Error { get; private set; }

    public bool IsBrowsable => _fs != null;

    /// <summary>LUKS or BitLocker detected.</summary>
    public bool IsEncrypted { get; private set; }

    /// <summary>Encryption details, e.g. "LUKS2 · aes-xts-plain64 · argon2id" (null if not encrypted).</summary>
    public string? EncryptionDetails { get; private set; }

    /// <summary>True if this volume can be unlocked with a passphrase or key file.</summary>
    public bool CanUnlock { get; private set; }

    /// <summary>Why an encrypted volume cannot be unlocked (unsupported cipher, BitLocker, ...).</summary>
    public string? UnlockUnsupportedReason { get; private set; }

    public bool IsUnlocked { get; private set; }

    /// <summary>BitLocker volume (password, recovery password or .BEK key file) rather than LUKS.</summary>
    public bool IsBitLocker { get; private set; }

    /// <summary>The encrypted volume this one was decrypted from (null for normal volumes).</summary>
    public VolumeNode? Parent { get; internal set; }

    /// <summary>Volumes found inside this encrypted volume after unlocking.</summary>
    public List<VolumeNode> Children { get; } = [];

    internal Stream OpenRawStream() => (_info ?? throw new NotSupportedException()).Open();

    /// <summary>Set for the placeholder of an encrypted QCOW2 disk: unlocking decrypts the whole disk.</summary>
    internal (VirtualDisk Disk, Formats.Qcow2Stream Qcow, int DiskIndex)? EncryptedQcow { get; set; }

    internal void MarkUnlocked(IEnumerable<VolumeNode> children)
    {
        IsUnlocked = true;
        CanUnlock = false;
        FileSystemType = IsArchive ? Loc.T("arc.unlocked", Archive!.Label) : Loc.T(IsBitLocker ? "fs.bitlockerUnlocked" : "fs.luksUnlocked");
        Children.AddRange(children);
    }

    public bool HasUnixMetadata => _fs is IUnixFileSystem;

    public string Identity => _identity ?? _info!.Identity;

    /// <summary>Full title including the disk name (for lists and dialogs).</summary>
    public string Title => DiskLabel != null ? $"{DiskLabel} · {ShortTitle}" : ShortTitle;

    /// <summary>Title without the disk name (for the tree, where volumes sit below their disk).</summary>
    public string ShortTitle
    {
        get
        {
            var sb = new StringBuilder();
            sb.Append(Kind);
            if (!string.IsNullOrWhiteSpace(VolumeLabel))
            {
                sb.Append($" „{VolumeLabel}“");
            }

            sb.Append(" · ").Append(FileSystemType ?? Loc.T("vol.unknown"));
            sb.Append(" · ").Append(PathUtil.FormatSize(Length));
            return sb.ToString();
        }
    }

    internal void Initialize()
    {
        if (_info == null)
        {
            return; // archives are initialised in their constructor
        }

        lock (Session.Sync)
        {
            try
            {
                // BitLocker To Go volumes carry a valid FAT boot sector – check for BitLocker first.
                List<DiscUtils.FileSystemInfo> detected = IsBitLockerVolume() ? [] : Guarded(() => FileSystemManager.DetectFileSystems(_info!).ToList());
                if (detected.Count == 0)
                {
                    FileSystemType = SniffUnsupported() ?? (_info!.BiosType == 0x82 ? "Linux swap" : null);
                    return;
                }

                FileSystemType = detected[0].Name;
                if (FileSystemType.Equals("swap", StringComparison.OrdinalIgnoreCase))
                {
                    FileSystemType = "Linux swap";
                    return;
                }

                _fs = Guarded(() => detected[0].Open(_info!));
                try
                {
                    VolumeLabel = _fs.VolumeLabel;
                }
                catch
                {
                    // label is cosmetic
                }

                Guarded(() =>
                {
                    LoadAccountNames();
                    return 0;
                });
            }
            catch (Exception ex)
            {
                _fs = null;
                Error = ex.Message;
            }
        }
    }

    private bool IsBitLockerVolume()
    {
        try
        {
            using var s = _info!.Open();
            var head = new byte[512];
            return s.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) == head.Length && BitLockerVolume.IsBitLocker(head);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Recognises common volume types DiscUtils cannot open, so the user gets a meaningful label.</summary>
    private string? SniffUnsupported()
    {
        try
        {
            using var s = _info!.Open();
            var head = new byte[4096];
            var n = s.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            string Ascii(int offset, int len) => n >= offset + len ? Encoding.ASCII.GetString(head, offset, len) : "";
            if (LuksHeader.IsLuks(head))
            {
                IsEncrypted = true;
                try
                {
                    var luks = LuksHeader.Read(s);
                    EncryptionDetails = (EncryptedQcow != null ? "QCOW2 · " : "") + luks.Description;
                    CanUnlock = SectorCipher.IsSupported(luks.Cipher, out var reason) && luks.ActiveKeySlots > 0;
                    UnlockUnsupportedReason = CanUnlock ? null : (luks.ActiveKeySlots == 0 ? "no active key slot" : reason);
                }
                catch (Exception ex)
                {
                    UnlockUnsupportedReason = ex.Message;
                }

                return Loc.T("fs.luks");
            }
            if (BitLockerVolume.IsBitLocker(head.AsSpan(0, n)))
            {
                IsEncrypted = true;
                IsBitLocker = true;
                EncryptionDetails = "BitLocker";
                try
                {
                    var bl = BitLockerVolume.Read(s);
                    var protectors = bl.Protectors.Select(BitLockerProtectorName).ToList();
                    EncryptionDetails = $"BitLocker · {BitLockerVolume.MethodName(bl.Method)} · {string.Join(", ", protectors)}";
                    var usable = bl.Protectors.Any(p => p is BitLockerProtector.Password or BitLockerProtector.RecoveryPassword
                        or BitLockerProtector.StartupKey or BitLockerProtector.ClearKey);
                    CanUnlock = usable && BitLockerVolume.IsSupportedMethod(bl.Method);
                    UnlockUnsupportedReason = CanUnlock ? null
                        : !usable ? Loc.T("unlock.blNoProtector") : BitLockerVolume.MethodName(bl.Method);
                }
                catch (Exception ex)
                {
                    UnlockUnsupportedReason = ex.Message;
                }

                return Loc.T("fs.bitlocker");
            }
            if (Ascii(4086, 10) is "SWAPSPACE2" or "SWAP-SPACE") return "Linux swap";
            if (Ascii(512, 8) == "LABELONE") return Loc.T("fs.lvmpv");
            if (Ascii(3, 4) == "ReFS") return Loc.T("fs.refs");
            if (Ascii(0, 4) == "XFSB") return Loc.T("fs.xfsOld");
            if (n >= 0x10 && head.Take(0x10).All(b => b == 0) && head.All(b => b == 0)) return Loc.T("fs.empty");
            return null;
        }
        catch
        {
            return null;
        }
    }

    private static string BitLockerProtectorName(BitLockerProtector p) => p switch
    {
        BitLockerProtector.Password => Loc.T("bl.password"),
        BitLockerProtector.RecoveryPassword => Loc.T("bl.recovery"),
        BitLockerProtector.StartupKey => Loc.T("bl.keyFile"),
        BitLockerProtector.ClearKey => Loc.T("bl.clearKey"),
        BitLockerProtector.Tpm or BitLockerProtector.TpmPin => "TPM",
        BitLockerProtector.SmartCard => Loc.T("bl.smartCard"),
        _ => $"0x{(int)p:x4}",
    };

    internal void DisposeFileSystem()
    {
        _fs?.Dispose();
        _fs = null;
    }

    private DiscFileSystem Fs => _fs ?? throw new InvalidOperationException(Loc.T("err.noFs"));

    private bool _hung;

    /// <summary>Runs a parser call with the session's time limit; a volume whose parser hung is not touched again.</summary>
    private T Guarded<T>(Func<T> call)
    {
        if (_hung)
        {
            throw new Security.FileSystemHangException();
        }

        try
        {
            return Session.Guard.Run(call);
        }
        catch (Security.FileSystemHangException)
        {
            _hung = true;
            Error = Loc.T("sec.fsHang");
            throw;
        }
    }

    /// <summary>Opens the raw volume content (for exporting a whole partition as image).</summary>
    public Stream OpenRawVolume()
    {
        lock (Session.Sync)
        {
            return new LockedStream((_info ?? throw new NotSupportedException()).Open(), Session.Sync);
        }
    }

    public IReadOnlyList<FsEntry> List(string dir)
    {
        lock (Session.Sync)
        {
            return Guarded(() =>
            {
                var result = new List<FsEntry>();
                foreach (var p in Fs.GetFileSystemEntries(dir))
                {
                    result.Add(StatUnlocked(PathUtil.Normalize(p)));
                }

                return result;
            });
        }
    }

    public IReadOnlyList<FsEntry> ListDirectories(string dir)
    {
        lock (Session.Sync)
        {
            return Guarded(() =>
            {
                var result = new List<FsEntry>();
                foreach (var p in Fs.GetDirectories(dir))
                {
                    result.Add(StatUnlocked(PathUtil.Normalize(p)));
                }

                return result;
            });
        }
    }

    public FsEntry Stat(string path)
    {
        lock (Session.Sync)
        {
            return Guarded(() =>
            {
                return StatUnlocked(path);
            });
        }
    }

    public bool DirectoryExists(string path)
    {
        lock (Session.Sync)
        {
            return Guarded(() =>
            {
                return PathUtil.IsRoot(path) || Fs.DirectoryExists(path);
            });
        }
    }

    private FsEntry StatUnlocked(string path)
    {
        var name = PathUtil.GetName(path);
        if (PathUtil.IsRoot(path))
        {
            return new FsEntry { Path = PathUtil.Root, Name = "/", IsDirectory = true };
        }

        try
        {
            var attrs = _fs!.GetAttributes(path);
            var isDir = attrs.HasFlag(FileAttributes.Directory);
            UnixFileSystemInfo? u = null;
            if (_fs is IUnixFileSystem ufs)
            {
                try
                {
                    u = ufs.GetUnixFileInfo(path);
                }
                catch
                {
                    // optional metadata
                }
            }

            var special = u?.FileType is UnixFileType.Character or UnixFileType.Block or UnixFileType.Fifo or UnixFileType.Socket;
            DateTime? mtime = null;
            try
            {
                mtime = _fs.GetLastWriteTimeUtc(path);
            }
            catch
            {
                // optional metadata
            }

            return new FsEntry
            {
                Path = path,
                Name = name,
                LinkTarget = _fs is IUnixFileSystem ? SymlinkReader.ReadTarget(_fs, path) : null,
                IsDirectory = isDir,
                Length = isDir || special ? 0 : _fs.GetFileLength(path),
                ModifiedUtc = mtime,
                UnixType = u?.FileType,
                Mode = u == null ? null : (int)u.Permissions,
                Uid = u?.UserId,
                Gid = u?.GroupId,
                Inode = u?.Inode,
                Owner = u != null && _users != null && _users.TryGetValue(u.UserId, out var un) ? un : null,
                Group = u != null && _groups != null && _groups.TryGetValue(u.GroupId, out var gn) ? gn : null,
            };
        }
        catch (Exception ex)
        {
            var broken = ex.Message.Contains("symlink", StringComparison.OrdinalIgnoreCase);
            var msg = broken ? Loc.T("err.brokenLink") : Loc.T("err.unreadable", ex.Message);
            return new FsEntry
            {
                Path = path,
                Name = name,
                Error = msg,
                IsBrokenLink = broken,
                LinkTarget = broken ? SymlinkReader.ReadTarget(_fs!, path) : null,
            };
        }
    }

    /// <summary>Opens a file for reading. The returned stream may be used from any thread.</summary>
    public Stream OpenRead(string path)
    {
        lock (Session.Sync)
        {
            var file = Guarded(() => Fs.OpenFile(path, FileMode.Open, FileAccess.Read));
            return new LockedStream(file, Session.Sync, guard: Session.Guard);
        }
    }

    /// <summary>Reads at most <paramref name="max"/> bytes from the start of a file.</summary>
    public byte[] ReadPrefix(string path, int max)
    {
        using var s = OpenRead(path);
        var len = (int)Math.Min(max, s.Length);
        var buf = new byte[len];
        var read = s.ReadAtLeast(buf, len, throwOnEndOfStream: false);
        return read == len ? buf : buf[..read];
    }

    /// <summary>
    /// Recursively enumerates the tree below <paramref name="dir"/>. Symbolic links are already resolved by DiscUtils,
    /// so directory cycles are detected via the inode chain of the current path.
    /// </summary>
    public IEnumerable<FsEntry> Walk(string dir, CancellationToken ct = default)
    {
        var start = Stat(dir);
        var chain = new HashSet<long>();
        return WalkCore(start, chain, 0, ct);
    }

    private IEnumerable<FsEntry> WalkCore(FsEntry dir, HashSet<long> chain, int depth, CancellationToken ct)
    {
        if (depth > Extractor.MaxDepth || (dir.Inode is { } ino && !chain.Add(ino)))
        {
            yield break;
        }

        IReadOnlyList<FsEntry> children;
        try
        {
            children = List(dir.Path);
        }
        catch
        {
            children = [];
        }

        foreach (var child in children)
        {
            ct.ThrowIfCancellationRequested();
            yield return child;
            if (child.IsDirectory)
            {
                foreach (var sub in WalkCore(child, chain, depth + 1, ct))
                {
                    yield return sub;
                }
            }
        }

        if (dir.Inode is { } i)
        {
            chain.Remove(i);
        }
    }

    /// <summary>Searches names matching a wildcard pattern (<c>*</c>, <c>?</c>; case-insensitive) or a plain substring.</summary>
    public IEnumerable<FsEntry> Search(string dir, string pattern, CancellationToken ct = default)
    {
        var regex = WildcardToRegex(pattern);
        foreach (var e in Walk(dir, ct))
        {
            if (regex.IsMatch(e.Name))
            {
                yield return e;
            }
        }
    }

    public static Regex WildcardToRegex(string pattern)
    {
        var p = pattern.Trim();
        if (!p.Contains('*') && !p.Contains('?'))
        {
            p = "*" + p + "*";
        }

        var rx = "^" + Regex.Escape(p).Replace("\\*", ".*").Replace("\\?", ".") + "$";
        return new Regex(rx, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private void LoadAccountNames()
    {
        if (_fs is not IUnixFileSystem)
        {
            return;
        }

        _users = ReadIdFile("\\etc\\passwd");
        _groups = ReadIdFile("\\etc\\group");
    }

    private Dictionary<int, string>? ReadIdFile(string path)
    {
        try
        {
            if (!_fs!.FileExists(path))
            {
                return null;
            }

            using var s = _fs.OpenFile(path, FileMode.Open, FileAccess.Read);
            using var r = new StreamReader(s, Encoding.UTF8);
            var map = new Dictionary<int, string>();
            while (r.ReadLine() is { } line)
            {
                var parts = line.Split(':');
                if (parts.Length >= 3 && int.TryParse(parts[2], out var id))
                {
                    map.TryAdd(id, parts[0]);
                }
            }

            return map;
        }
        catch
        {
            return null;
        }
    }
}
