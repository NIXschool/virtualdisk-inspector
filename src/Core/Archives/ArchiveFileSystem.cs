using DiscUtils;
using DiscUtils.Streams;
using SharpCompress.Archives;
using SharpCompress.Common;

namespace VirtualDiskInspector.Core.Archives;

/// <summary>
/// Read-only DiscUtils file system over an archive (ZIP, 7z, RAR, TAR, or a single decompressed file), so that browsing,
/// preview, search, extraction and comparison work exactly as for disk volumes.
/// Solid archives (7z, solid RAR) cannot seek to a single file; their content is extracted into a cache folder in one
/// sequential pass on first access. Other entries are read on demand (small ones into memory).
/// </summary>
internal class ArchiveFileSystem : DiscFileSystem
{
    private const long MemoryLimit = 32L << 20;

    internal sealed class Node
    {
        public required string Name { get; init; }

        public Node? Parent { get; init; }

        public bool IsDirectory { get; set; }

        public long Length { get; set; }

        public DateTime Modified { get; set; } = DateTime.UnixEpoch;

        public int? Mode { get; set; }

        public int Uid { get; set; }

        public int Gid { get; set; }

        public string? LinkTarget { get; set; }

        public IArchiveEntry? Entry { get; set; }

        /// <summary>Content already on disk (single decompressed file, or extracted into the cache).</summary>
        public string? FilePath { get; set; }

        public long Inode { get; init; }

        public Dictionary<string, Node> Children { get; } = new(StringComparer.Ordinal);
    }

    private readonly IArchive? _archive;
    private readonly string _cacheDir;
    private readonly Security.TempBudget _budget;
    private int _entries;
    private readonly string _label;
    private readonly Node _root = new() { Name = "", IsDirectory = true, Inode = 1 };
    private long _nextInode = 2;
    private bool _materialized;

    /// <summary>Archive with entries.</summary>
    internal ArchiveFileSystem(IArchive archive, string label, string cacheDir, Security.TempBudget budget)
        : base(new DiscFileSystemOptions())
    {
        _archive = archive;
        _label = label;
        _cacheDir = cacheDir;
        _budget = budget;
        foreach (var e in archive.Entries)
        {
            Add(e);
        }
    }

    /// <summary>Single file (content of a .gz/.bz2/.xz/.zst that is not a TAR).</summary>
    internal ArchiveFileSystem(string name, string file, DateTime modified, string label, string cacheDir, Security.TempBudget budget)
        : base(new DiscFileSystemOptions())
    {
        _label = label;
        _cacheDir = cacheDir;
        _budget = budget;
        _root.Children[name] = new Node
        {
            Name = name, Parent = _root, Length = new FileInfo(file).Length, Modified = modified, FilePath = file, Inode = _nextInode++,
        };
    }

    /// <summary>True when the archive carries Unix metadata (TAR, or ZIP/7z created on Unix).</summary>
    internal bool HasUnix { get; private set; }

    public override string FriendlyName => _label;

    public override string VolumeLabel => "";

    public override bool CanWrite => false;

    public override bool IsThreadSafe => false;

    public override long Size => _archive?.TotalUncompressedSize ?? _root.Children.Values.Sum(n => n.Length);

    public override long UsedSpace => Size;

    public override long AvailableSpace => 0;

    // ------------------------------------------------------------------ index

    private void Add(IArchiveEntry e)
    {
        var key = (e.Key ?? "").Replace('\\', '/');
        while (key.StartsWith("./", StringComparison.Ordinal))
        {
            key = key[2..];
        }

        // "." and ".." are never names: dropping them keeps every entry inside the archive root (zip slip)
        var parts = key.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(p => p is not ("." or "..")).ToArray();
        if (parts.Length == 0)
        {
            return;
        }

        if (++_entries > Security.Limits.MaxArchiveEntries)
        {
            throw new InvalidDataException(Localization.Loc.T("sec.tooManyEntries", Security.Limits.MaxArchiveEntries));
        }

        var dir = _root;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            dir = Child(dir, parts[i], isDirectory: true);
        }

        var node = Child(dir, parts[^1], e.IsDirectory);
        node.IsDirectory = e.IsDirectory;
        node.Modified = e.LastModifiedTime is { } t ? DateTime.SpecifyKind(t, t.Kind == DateTimeKind.Unspecified ? DateTimeKind.Utc : t.Kind).ToUniversalTime() : DateTime.UnixEpoch;
        if (!e.IsDirectory)
        {
            node.Entry = e;
            node.Length = e.Size;
        }

        if (e is SharpCompress.Common.Tar.TarEntry tar)
        {
            node.Uid = (int)tar.UserID;
            node.Gid = (int)tar.GroupId;
        }

        if (UnixMode(e) is { } m)
        {
            HasUnix = true;
            node.Mode = m & 0xFFF;
            if ((m & 0xF000) == 0xA000 && string.IsNullOrEmpty(e.LinkTarget) && !e.IsDirectory && e.Size < 4096)
            {
                // ZIP/7z store a symlink as a small file containing the target
                node.LinkTarget = ReadAllText(e);
            }
        }

        if (!string.IsNullOrEmpty(e.LinkTarget))
        {
            node.LinkTarget = e.LinkTarget;
        }
    }

    /// <summary>Unix st_mode of an entry: TAR header, or the high 16 bits of the ZIP/7z attributes; null if none.</summary>
    internal static int? UnixMode(IEntry e)
    {
        if (e is SharpCompress.Common.Tar.TarEntry tar)
        {
            // SharpCompress reports directories with an extra 01000 bit (0777 → 01777); the real sticky bit is lost with it
            var perm = (int)(tar.Mode & 0xFFF) & (e.IsDirectory ? ~0x200 : ~0);
            return perm | (e.IsDirectory ? 0x4000 : !string.IsNullOrEmpty(e.LinkTarget) ? 0xA000 : 0x8000);
        }

        // 7z sets 0x8000 (FILE_ATTRIBUTE_UNIX_EXTENSION) when the high word is a Unix mode
        if (e.Attrib is { } attr && ((uint)attr >> 16) != 0 && (e is not SharpCompress.Archives.SevenZip.SevenZipArchiveEntry || (attr & 0x8000) != 0))
        {
            return (int)((uint)attr >> 16);
        }

        return null;
    }

    /// <summary>Picks the Unix variant when the archive carries Unix metadata.</summary>
    internal static ArchiveFileSystem Create(IArchive archive, string label, string cacheDir, Security.TempBudget budget) =>
        archive.Type == ArchiveType.Tar || archive.Entries.Any(e => UnixMode(e) != null)
            ? new UnixArchiveFileSystem(archive, label, cacheDir, budget)
            : new ArchiveFileSystem(archive, label, cacheDir, budget);

    private Node Child(Node dir, string name, bool isDirectory)
    {
        if (!dir.Children.TryGetValue(name, out var c))
        {
            c = new Node { Name = name, Parent = dir, IsDirectory = isDirectory, Inode = _nextInode++ };
            dir.Children[name] = c;
        }

        return c;
    }

    private static string ReadAllText(IArchiveEntry e)
    {
        try
        {
            using var s = e.OpenEntryStream();
            var buf = new byte[4096];
            var n = s.ReadAtLeast(buf, buf.Length, throwOnEndOfStream: false);
            return System.Text.Encoding.UTF8.GetString(buf, 0, n);
        }
        catch
        {
            return "";
        }
    }

    // ------------------------------------------------------------------ path resolution

    private static string[] Split(string path) => path.Replace('/', '\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Finds a node; symbolic links are followed (the last component only if <paramref name="followLast"/>).</summary>
    internal Node? Find(string path, bool followLast = true) => Walk(_root, Split(path), followLast, 0);

    private Node? Walk(Node start, IReadOnlyList<string> parts, bool followLast, int depth)
    {
        if (depth > 40)
        {
            return null;
        }

        var node = start;
        for (var i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            if (part == ".")
            {
                continue;
            }

            if (part == "..")
            {
                node = node.Parent ?? _root;
                continue;
            }

            if (!node.Children.TryGetValue(part, out var next))
            {
                return null;
            }

            if (next.LinkTarget != null && (i < parts.Count - 1 || followLast))
            {
                var target = next.LinkTarget.Replace('\\', '/');
                var from = target.StartsWith('/') ? _root : node;
                next = Walk(from, target.Split('/', StringSplitOptions.RemoveEmptyEntries), true, depth + 1);
                if (next == null)
                {
                    return null;
                }
            }

            node = next;
        }

        return node;
    }

    private Node Get(string path)
    {
        var n = Find(path);
        if (n != null)
        {
            return n;
        }

        // keep the wording of DiscUtils for links whose target is missing (shown as "broken link")
        var raw = Find(path, followLast: false);
        throw raw?.LinkTarget != null
            ? new FileNotFoundException($"Unable to resolve symlink '{path}' -> '{raw.LinkTarget}'")
            : new FileNotFoundException("File not found", path);
    }

    internal string? ReadLink(string path) => Find(path, followLast: false)?.LinkTarget;

    // ------------------------------------------------------------------ queries

    public override bool DirectoryExists(string path) => Find(path) is { IsDirectory: true };

    public override bool FileExists(string path) => Find(path) is { IsDirectory: false };

    private static string Join(string dir, string name)
    {
        var d = dir.Replace('/', '\\').Trim('\\');
        return d.Length == 0 ? name : d + "\\" + name;
    }

    public override IEnumerable<string> GetFileSystemEntries(string path)
    {
        var n = Get(path);
        return n.IsDirectory ? n.Children.Keys.Select(k => Join(path, k)).ToList() : [];
    }

    public override IEnumerable<string> GetFileSystemEntries(string path, string searchPattern) =>
        GetFileSystemEntries(path, searchPattern, SearchOption.TopDirectoryOnly);

    public override IEnumerable<string> GetFileSystemEntries(string path, string searchPattern, SearchOption searchOption) =>
        Enumerate(path, searchPattern, searchOption, n => true);

    public override IEnumerable<string> GetDirectories(string path, string searchPattern, SearchOption searchOption) =>
        Enumerate(path, searchPattern, searchOption, n => n.IsDirectory);

    public override IEnumerable<string> GetFiles(string path, string searchPattern, SearchOption searchOption) =>
        Enumerate(path, searchPattern, searchOption, n => !n.IsDirectory);

    private List<string> Enumerate(string path, string pattern, SearchOption option, Func<Node, bool> filter)
    {
        var rx = new System.Text.RegularExpressions.Regex(
            "^" + System.Text.RegularExpressions.Regex.Escape(pattern ?? "*").Replace("\\*", ".*").Replace("\\?", ".") + "$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var result = new List<string>();
        void Visit(string p, Node dir, int depth)
        {
            foreach (var (name, raw) in dir.Children)
            {
                var full = Join(p, name);
                var n = raw.LinkTarget != null ? Find(full) ?? raw : raw;
                if (filter(n) && rx.IsMatch(name))
                {
                    result.Add(full);
                }

                if (option == SearchOption.AllDirectories && raw.LinkTarget == null && n.IsDirectory && depth < 128)
                {
                    Visit(full, n, depth + 1);
                }
            }
        }

        Visit(path, Get(path), 0);
        return result;
    }

    public override FileAttributes GetAttributes(string path)
    {
        var n = Get(path);
        return (n.IsDirectory ? FileAttributes.Directory : FileAttributes.Normal) | FileAttributes.ReadOnly;
    }

    public override DateTime GetCreationTimeUtc(string path) => Get(path).Modified;

    public override DateTime GetLastAccessTimeUtc(string path) => Get(path).Modified;

    public override DateTime GetLastWriteTimeUtc(string path) => Get(path).Modified;

    public override long GetFileLength(string path) => Get(path).Length;

    // ------------------------------------------------------------------ content

    public override SparseStream OpenFile(string path, FileMode mode, FileAccess access)
    {
        if (mode != FileMode.Open || access != FileAccess.Read)
        {
            throw new NotSupportedException("read-only");
        }

        var n = Get(path);
        if (n.IsDirectory)
        {
            throw new UnauthorizedAccessException(path);
        }

        return SparseStream.FromStream(OpenContent(n), Ownership.Dispose);
    }

    private Stream OpenContent(Node n)
    {
        if (n.FilePath == null && n.Entry != null && _archive is { IsSolid: true } && !_materialized)
        {
            Materialize();
        }

        if (n.FilePath != null)
        {
            return new FileStream(n.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        }

        if (n.Entry == null)
        {
            return new MemoryStream([], writable: false);
        }

        // the declared size is a header value: never read more than that (and fail if the data is larger)
        if (n.Length <= MemoryLimit)
        {
            var ms = new MemoryStream((int)Math.Max(0, n.Length));
            using (var s = n.Entry.OpenEntryStream())
            {
                new Security.TempBudget(long.MaxValue).Copy(s, ms, n.Length);
            }

            ms.Position = 0;
            return ms;
        }

        // large entry: extract once into the cache, then read it from there (seekable)
        var file = CacheFile();
        using (var s = n.Entry.OpenEntryStream())
        using (var f = File.Create(file))
        {
            _budget.Copy(s, f, n.Length);
        }

        n.FilePath = file;

        return new FileStream(n.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
    }

    /// <summary>Solid archive: decompress everything into the cache in one sequential pass.</summary>
    private void Materialize()
    {
        var byEntry = new Dictionary<string, Node>(StringComparer.Ordinal);
        void Collect(Node dir)
        {
            foreach (var c in dir.Children.Values)
            {
                if (c.Entry?.Key is { } k && c.LinkTarget == null)
                {
                    byEntry[k] = c;
                }

                Collect(c);
            }
        }

        Collect(_root);
        using var reader = _archive!.ExtractAllEntries();
        while (reader.MoveToNextEntry())
        {
            if (reader.Entry.IsDirectory || reader.Entry.Key is not { } key || !byEntry.TryGetValue(key, out var node))
            {
                continue;
            }

            var file = CacheFile();
            using (var f = File.Create(file))
            using (var s = reader.OpenEntryStream())
            {
                _budget.Copy(s, f, node.Length);
            }

            node.FilePath = file;
        }

        _materialized = true;
    }

    private string CacheFile()
    {
        Directory.CreateDirectory(_cacheDir);
        return Path.Combine(_cacheDir, Guid.NewGuid().ToString("N"));
    }

    // ------------------------------------------------------------------ not supported (read-only)

    public override void CopyFile(string sourceFile, string destinationFile, bool overwrite) => throw new NotSupportedException();

    public override void CreateDirectory(string path) => throw new NotSupportedException();

    public override void DeleteDirectory(string path) => throw new NotSupportedException();

    public override void DeleteFile(string path) => throw new NotSupportedException();

    public override void MoveDirectory(string sourceDirectoryName, string destinationDirectoryName) => throw new NotSupportedException();

    public override void MoveFile(string sourceName, string destinationName, bool overwrite) => throw new NotSupportedException();

    public override void SetAttributes(string path, FileAttributes newValue) => throw new NotSupportedException();

    public override void SetCreationTimeUtc(string path, DateTime newTime) => throw new NotSupportedException();

    public override void SetLastAccessTimeUtc(string path, DateTime newTime) => throw new NotSupportedException();

    public override void SetLastWriteTimeUtc(string path, DateTime newTime) => throw new NotSupportedException();

    public override Stream RawStream => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _archive?.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>Archive with Unix metadata (TAR, ZIP/7z from Unix): adds permissions, owners and inodes.</summary>
internal sealed class UnixArchiveFileSystem : ArchiveFileSystem, IUnixFileSystem
{
    internal UnixArchiveFileSystem(IArchive archive, string label, string cacheDir, Security.TempBudget budget)
        : base(archive, label, cacheDir, budget)
    {
    }

    public UnixFileSystemInfo GetUnixFileInfo(string path)
    {
        var n = Find(path) ?? throw new FileNotFoundException(path);
        return new UnixFileSystemInfo
        {
            FileType = n.IsDirectory ? UnixFileType.Directory : UnixFileType.Regular,
            Permissions = (UnixFilePermissions)(n.Mode ?? (n.IsDirectory ? 0x1ED : 0x1A4)),
            UserId = n.Uid,
            GroupId = n.Gid,
            Inode = n.Inode,
            LinkCount = 1,
        };
    }
}
