using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using DiscUtils;

namespace VirtualDiskInspector.Core.Diff;

/// <summary>Quick: metadata only (size, time, permissions). Thorough: additionally SHA-256 of the file contents.</summary>
public enum DiffMode
{
    Quick,
    Thorough,
}

public enum DiffKind
{
    Added,
    Removed,
    Modified,

    /// <summary>Content identical (or not checked in quick mode with equal size and time), only metadata differs.</summary>
    MetadataChanged,
}

/// <summary>What differs between the two versions of an entry.</summary>
[Flags]
public enum DiffAspects
{
    None = 0,
    Content = 1,
    Size = 2,
    Time = 4,
    Permissions = 8,
    Owner = 16,
    LinkTarget = 32,
    Type = 64,
}

public enum EntryType
{
    File,
    Directory,
    Symlink,
    Special,
}

/// <summary>One side of a compared entry.</summary>
/// <param name="Owner">For display: names if known (from /etc/passwd), else IDs.</param>
/// <param name="OwnerId">Numeric "uid:gid" – compared, so that names vs. IDs (archive without /etc/passwd) are no difference.</param>
public sealed record DiffSide(EntryType Type, long Length, DateTime? ModifiedUtc, string Mode, string Owner, string? LinkTarget, string? Sha256, string OwnerId = "");

public sealed class DiffItem
{
    /// <summary>Unix-style path, e.g. <c>/etc/hosts</c>.</summary>
    public required string Path { get; init; }

    public required DiffKind Kind { get; init; }

    public DiffAspects Aspects { get; init; }

    public DiffSide? A { get; init; }

    public DiffSide? B { get; init; }

    public EntryType Type => (B ?? A)!.Type;

    public bool IsDirectory => Type == EntryType.Directory;
}

public sealed class DiffOptions
{
    public DiffMode Mode { get; init; } = DiffMode.Quick;

    /// <summary>Ignore patterns, see <see cref="DiffFilter"/>.</summary>
    public IReadOnlyList<string> Ignore { get; init; } = [];
}

public enum DiffPhase
{
    ScanA,
    ScanB,
    Compare,
    Hash,
}

/// <param name="Elapsed">Time spent in the current phase (for the remaining-time estimate while hashing).</param>
public sealed record DiffProgress(DiffPhase Phase, long Entries, long BytesDone, long BytesTotal, string? Current, TimeSpan Elapsed = default);

public sealed class DiffResult
{
    public required string ImageA { get; init; }

    public required string ImageB { get; init; }

    public required string VolumeA { get; init; }

    public required string VolumeB { get; init; }

    public required DiffMode Mode { get; init; }

    public required IReadOnlyList<string> Ignore { get; init; }

    public required DateTime StartedUtc { get; init; }

    public required TimeSpan Duration { get; init; }

    public required long EntriesA { get; init; }

    public required long EntriesB { get; init; }

    public required long Unchanged { get; init; }

    public required long BytesHashed { get; init; }

    public required IReadOnlyList<DiffItem> Items { get; init; }

    /// <summary>Entries that could not be read (path → message).</summary>
    public required IReadOnlyList<(string Path, string Message)> Errors { get; init; }

    public int Count(DiffKind kind) => Items.Count(i => i.Kind == kind);
}

/// <summary>
/// Ignore patterns. A pattern starting with <c>/</c> is matched against the whole path (<c>/tmp</c>, <c>/var/log/*.gz</c>,
/// <c>/home/*/.cache</c>); otherwise against the name (<c>*.pyc</c>). <c>*</c> and <c>?</c> stay within one path segment,
/// <c>**</c> spans segments. Matching is case-insensitive; a matching directory excludes everything below it.
/// </summary>
public sealed class DiffFilter
{
    public static readonly string[] LinuxPreset =
    [
        "/proc", "/sys", "/dev", "/run", "/tmp", "/var/tmp", "/var/cache", "/var/log/journal", "/lost+found",
        "/var/lib/apt/lists", "/var/lib/systemd/random-seed", "*.pyc", "*.swp",
    ];

    public static readonly string[] WindowsPreset =
    [
        "/pagefile.sys", "/hiberfil.sys", "/swapfile.sys", "/$Recycle.Bin", "/System Volume Information",
        "/Windows/Temp", "/Windows/Prefetch", "/Windows/SoftwareDistribution/Download", "/Windows/Logs",
        "/Users/*/AppData/Local/Temp", "/ProgramData/Microsoft/Windows/WER", "*.etl", "ntuser.dat.LOG*", "UsrClass.dat.LOG*",
    ];

    private readonly List<Regex> _path = [];
    private readonly List<Regex> _name = [];

    public DiffFilter(IEnumerable<string> patterns)
    {
        foreach (var raw in patterns)
        {
            var p = raw.Trim().Replace('\\', '/');
            if (p.Length == 0)
            {
                continue;
            }

            var anchored = p.StartsWith('/');
            var rx = "^" + Regex.Escape(anchored ? p.TrimEnd('/') : p)
                .Replace(@"\*\*", "\u0001").Replace(@"\*", "[^/]*").Replace(@"\?", "[^/]").Replace("\u0001", ".*") + "$";
            (anchored ? _path : _name).Add(new Regex(rx, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
        }
    }

    public bool IsIgnored(string unixPath, string name) =>
        _path.Any(r => r.IsMatch(unixPath)) || _name.Any(r => r.IsMatch(name));
}

/// <summary>Compares the file trees of two volumes (of the same or of different images).</summary>
public static class DiffEngine
{
    private sealed record Node(FsEntry Entry, EntryType Type);

    public static DiffResult Compare(VolumeNode a, VolumeNode b, DiffOptions options, IProgress<DiffProgress>? progress = null,
        CancellationToken ct = default)
    {
        var started = DateTime.UtcNow;
        var sw = Stopwatch.StartNew();
        var filter = new DiffFilter(options.Ignore);
        var errors = new List<(string, string)>();

        // Windows file systems are case-insensitive; Unix ones are not.
        var comparer = a.HasUnixMetadata || b.HasUnixMetadata ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        var treeA = Scan(a, filter, comparer, DiffPhase.ScanA, errors, progress, ct);
        var treeB = Scan(b, filter, comparer, DiffPhase.ScanB, errors, progress, ct);

        progress?.Report(new DiffProgress(DiffPhase.Compare, treeA.Count + treeB.Count, 0, 0, null));
        var pending = new List<(string Path, Node? A, Node? B)>();
        long unchanged = 0;
        foreach (var (path, na) in treeA)
        {
            treeB.TryGetValue(path, out var nb);
            pending.Add((path, na, nb));
        }

        foreach (var (path, nb) in treeB)
        {
            if (!treeA.ContainsKey(path))
            {
                pending.Add((path, null, nb));
            }
        }

        // Thorough mode: hash files with equal size (content unknown) and all added/removed/changed files (for the report).
        var hashA = new Dictionary<string, string>(comparer);
        var hashB = new Dictionary<string, string>(comparer);
        long bytesHashed = 0;
        if (options.Mode == DiffMode.Thorough)
        {
            var jobs = new List<(VolumeNode Vol, FsEntry Entry, Dictionary<string, string> Target)>();
            foreach (var (path, na, nb) in pending)
            {
                if (na?.Type == EntryType.File)
                {
                    jobs.Add((a, na.Entry, hashA));
                }

                if (nb?.Type == EntryType.File)
                {
                    jobs.Add((b, nb.Entry, hashB));
                }
            }

            var total = jobs.Sum(j => j.Entry.Length);
            long done = 0;
            var lastReport = Stopwatch.StartNew();
            var hashWatch = Stopwatch.StartNew();
            foreach (var (vol, entry, target) in jobs)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    target[entry.UnixPath] = Hash(vol, entry, n =>
                    {
                        done += n;
                        if (lastReport.ElapsedMilliseconds >= 200)
                        {
                            lastReport.Restart();
                            progress?.Report(new DiffProgress(DiffPhase.Hash, jobs.Count, done, total, entry.UnixPath, hashWatch.Elapsed));
                        }
                    }, ct);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    errors.Add((entry.UnixPath, ex.Message));
                }
            }

            bytesHashed = done;
            progress?.Report(new DiffProgress(DiffPhase.Hash, jobs.Count, done, total, null, hashWatch.Elapsed));
        }

        var items = new List<DiffItem>();
        foreach (var (path, na, nb) in pending)
        {
            var sa = na == null ? null : Side(na, hashA);
            var sb = nb == null ? null : Side(nb, hashB);
            if (sa == null)
            {
                items.Add(new DiffItem { Path = path, Kind = DiffKind.Added, B = sb });
                continue;
            }

            if (sb == null)
            {
                items.Add(new DiffItem { Path = path, Kind = DiffKind.Removed, A = sa });
                continue;
            }

            var aspects = Differences(sa, sb, options.Mode);
            if (aspects == DiffAspects.None)
            {
                unchanged++;
                continue;
            }

            const DiffAspects contentAspects = DiffAspects.Content | DiffAspects.Size | DiffAspects.LinkTarget | DiffAspects.Type;

            // Quick mode cannot see the content: a changed modification time of a file counts as "modified".
            var modified = (aspects & contentAspects) != 0
                || (options.Mode == DiffMode.Quick && sa.Type == EntryType.File && aspects.HasFlag(DiffAspects.Time));
            items.Add(new DiffItem
            {
                Path = path,
                Kind = modified ? DiffKind.Modified : DiffKind.MetadataChanged,
                Aspects = aspects,
                A = sa,
                B = sb,
            });
        }

        items.Sort((x, y) => string.CompareOrdinal(x.Path, y.Path));
        return new DiffResult
        {
            ImageA = a.Session.SourcePath,
            ImageB = b.Session.SourcePath,
            VolumeA = a.Title,
            VolumeB = b.Title,
            Mode = options.Mode,
            Ignore = options.Ignore,
            StartedUtc = started,
            Duration = sw.Elapsed,
            EntriesA = treeA.Count,
            EntriesB = treeB.Count,
            Unchanged = unchanged,
            BytesHashed = bytesHashed,
            Items = items,
            Errors = errors,
        };
    }

    private static DiffAspects Differences(DiffSide a, DiffSide b, DiffMode mode)
    {
        var d = DiffAspects.None;
        if (a.Type != b.Type)
        {
            return DiffAspects.Type;
        }

        switch (a.Type)
        {
            case EntryType.Symlink:
                if (!string.Equals(a.LinkTarget, b.LinkTarget, StringComparison.Ordinal))
                {
                    d |= DiffAspects.LinkTarget;
                }

                break;
            case EntryType.File:
                if (a.Length != b.Length)
                {
                    d |= DiffAspects.Size | DiffAspects.Content;
                }
                else if (mode == DiffMode.Thorough && a.Sha256 != null && b.Sha256 != null && a.Sha256 != b.Sha256)
                {
                    d |= DiffAspects.Content;
                }

                if (!SameTime(a.ModifiedUtc, b.ModifiedUtc))
                {
                    d |= DiffAspects.Time;
                }

                break;
        }

        // Directory times change with every file operation inside – not reported, would only be noise.
        if (a.Mode != b.Mode)
        {
            d |= DiffAspects.Permissions;
        }

        if (a.OwnerId != b.OwnerId)
        {
            d |= DiffAspects.Owner;
        }

        return d;
    }

    // FAT stores times with 2 s resolution; anything below that is not a real difference.
    private static bool SameTime(DateTime? a, DateTime? b) =>
        a == b || (a is { } x && b is { } y && Math.Abs((x - y).TotalSeconds) < 2);

    private static DiffSide Side(Node n, Dictionary<string, string> hashes)
    {
        var e = n.Entry;
        hashes.TryGetValue(e.UnixPath, out var sha);
        if (n.Type == EntryType.Symlink)
        {
            // DiscUtils reports the metadata of the link target – only the target path belongs to the link itself.
            return new DiffSide(n.Type, 0, null, "", "", e.LinkTarget ?? "?", null);
        }

        return new DiffSide(n.Type, n.Type == EntryType.File ? e.Length : 0, e.ModifiedUtc,
            e.Mode is { } m ? PathUtil.FormatMode(m, null, n.Type == EntryType.Directory)[1..] : "",
            e.OwnerString, null, sha, e.Uid is null ? "" : $"{e.Uid}:{e.Gid}");
    }

    private static Dictionary<string, Node> Scan(VolumeNode vol, DiffFilter filter, StringComparer comparer, DiffPhase phase,
        List<(string, string)> errors, IProgress<DiffProgress>? progress, CancellationToken ct)
    {
        var map = new Dictionary<string, Node>(comparer);
        var stack = new Stack<(string Dir, int Depth)>();
        stack.Push((PathUtil.Root, 0));
        var lastReport = Stopwatch.StartNew();
        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var (dir, depth) = stack.Pop();
            IReadOnlyList<FsEntry> children;
            try
            {
                children = vol.List(dir);
            }
            catch (Exception ex)
            {
                errors.Add((PathUtil.ToUnix(dir), ex.Message));
                continue;
            }

            foreach (var e in children)
            {
                var unix = e.UnixPath;
                if (filter.IsIgnored(unix, e.Name))
                {
                    continue;
                }

                if (e.Error != null && e.LinkTarget == null && !e.IsBrokenLink)
                {
                    errors.Add((unix, e.Error));
                    continue;
                }

                var type = e.LinkTarget != null || e.IsBrokenLink ? EntryType.Symlink
                    : e.IsDirectory ? EntryType.Directory
                    : e.IsSpecial ? EntryType.Special
                    : EntryType.File;
                map[unix] = new Node(e, type);

                // Links are compared by target and never followed (/lib → usr/lib would otherwise be listed twice).
                if (type == EntryType.Directory && depth < Extractor.MaxDepth)
                {
                    stack.Push((e.Path, depth + 1));
                }
                else if (type == EntryType.Directory)
                {
                    errors.Add((unix, Localization.Loc.T("sec.tooDeep", Extractor.MaxDepth)));
                }
            }

            if (lastReport.ElapsedMilliseconds >= 200)
            {
                lastReport.Restart();
                progress?.Report(new DiffProgress(phase, map.Count, 0, 0, PathUtil.ToUnix(dir)));
            }
        }

        progress?.Report(new DiffProgress(phase, map.Count, 0, 0, null));
        return map;
    }

    private static string Hash(VolumeNode vol, FsEntry entry, Action<int> advance, CancellationToken ct)
    {
        using var s = vol.OpenRead(entry.Path);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buf = new byte[1 << 20];
        int n;
        while ((n = s.Read(buf, 0, buf.Length)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            sha.AppendData(buf, 0, n);
            advance(n);
        }

        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }
}
