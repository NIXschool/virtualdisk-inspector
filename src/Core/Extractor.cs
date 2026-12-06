using System.Diagnostics;
using System.Text;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Core;

public enum OverwriteMode
{
    Overwrite,
    Skip,
    Rename,
}

public sealed class ExtractOptions
{
    /// <summary>Recreate the complete source path below the target (e.g. <c>target\var\www\...</c>).</summary>
    public bool PreserveFullPath { get; set; }

    public bool SetTimestamps { get; set; } = true;

    public OverwriteMode Overwrite { get; set; } = OverwriteMode.Overwrite;

    /// <summary>Rename entries that are invalid on Windows (default: only when running on Windows).</summary>
    public bool WindowsCompatibleNames { get; set; } = OperatingSystem.IsWindows();

    /// <summary>Apply the Unix permission bits (rwx) of the source (default: only on Linux/macOS).</summary>
    public bool ApplyUnixPermissions { get; set; } = !OperatingSystem.IsWindows();
}

public enum ExtractPhase
{
    Analyze,
    Extract,
    Done,
}

public sealed record ExtractProgress(ExtractPhase Phase, string? CurrentPath, int FilesDone, int FilesTotal, long BytesDone, long BytesTotal);

public sealed class ExtractResult
{
    public int Files { get; set; }

    public int Directories { get; set; }

    public long Bytes { get; set; }

    public int Skipped { get; set; }

    public TimeSpan Duration { get; set; }

    /// <summary>Entries whose names had to be changed for Windows (unix path → written path).</summary>
    public List<(string Source, string Target)> Renamed { get; } = [];

    public List<(string Source, string Message)> Errors { get; } = [];

    public List<string> SkippedSpecial { get; } = [];

    public List<string> BrokenLinks { get; } = [];

    public string BuildReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine(Loc.T("rep.summary", Files, Directories, PathUtil.FormatSize(Bytes), Duration.ToString(@"hh\:mm\:ss")));
        if (Skipped > 0)
        {
            sb.AppendLine(Loc.T("rep.skipped", Skipped));
        }

        if (Renamed.Count > 0)
        {
            sb.AppendLine().AppendLine(Loc.T("rep.renamed", Renamed.Count));
            foreach (var (s, t) in Renamed)
            {
                sb.AppendLine($"  {s}  ->  {t}");
            }
        }

        if (SkippedSpecial.Count > 0)
        {
            sb.AppendLine().AppendLine(Loc.T("rep.special", SkippedSpecial.Count));
            foreach (var s in SkippedSpecial)
            {
                sb.AppendLine("  " + s);
            }
        }

        if (BrokenLinks.Count > 0)
        {
            sb.AppendLine().AppendLine(Loc.T("rep.broken", BrokenLinks.Count));
            foreach (var s in BrokenLinks)
            {
                sb.AppendLine("  " + s);
            }
        }

        if (Errors.Count > 0)
        {
            sb.AppendLine().AppendLine(Loc.T("rep.errors", Errors.Count));
            foreach (var (s, m) in Errors)
            {
                sb.AppendLine($"  {s}: {m}");
            }
        }

        return sb.ToString();
    }
}

/// <summary>Copies files and directory trees out of a volume to the Windows file system.</summary>
public sealed class Extractor
{
    private const int BufferSize = 1 << 20;

    private sealed record PlanItem(FsEntry Entry, string TargetPath);

    private readonly VolumeNode _volume;
    private readonly ExtractOptions _options;
    private readonly NameMapper _names;

    // Mark of the Web travels with the content: files from a downloaded image keep "from the internet" (Windows)
    private readonly bool _markFromInternet;

    public Extractor(VolumeNode volume, ExtractOptions? options = null)
    {
        _volume = volume;
        _markFromInternet = Security.FileSafety.HasMarkOfTheWeb(volume.Session.SourcePath);
        _options = options ?? new ExtractOptions();
        _names = new NameMapper(_options.WindowsCompatibleNames);
    }

    public ExtractResult Extract(IEnumerable<FsEntry> items, string targetDir, IProgress<ExtractProgress>? progress = null, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var result = new ExtractResult();
        targetDir = Path.GetFullPath(targetDir);
        Directory.CreateDirectory(LongPath(targetDir));

        // Phase 1: build the plan (lets us show a real progress bar and resolve name collisions up front).
        var plan = new List<PlanItem>();
        long totalBytes = 0;
        var lastReport = Stopwatch.StartNew();
        foreach (var item in items)
        {
            var baseTarget = _options.PreserveFullPath
                ? MapPath(targetDir, PathUtil.GetParent(item.Path), result)
                : targetDir;
            AddToPlan(item, baseTarget, plan, new HashSet<long>(), result, ref totalBytes, progress, lastReport, ct);
        }

        var filesTotal = plan.Count(p => !p.Entry.IsDirectory);
        progress?.Report(new ExtractProgress(ExtractPhase.Extract, null, 0, filesTotal, 0, totalBytes));

        // Phase 2: copy.
        var buffer = new byte[BufferSize];
        long bytesDone = 0;
        var filesDone = 0;
        var dirTimes = new List<(string Path, DateTime Time)>();
        var dirModes = new List<(string Path, int Mode)>();
        foreach (var p in plan)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (p.Entry.IsDirectory)
                {
                    Directory.CreateDirectory(LongPath(p.TargetPath));
                    result.Directories++;
                    if (p.Entry.ModifiedUtc is { } dt)
                    {
                        dirTimes.Add((p.TargetPath, dt));
                    }

                    if (p.Entry.Mode is { } dm)
                    {
                        dirModes.Add((p.TargetPath, dm));
                    }

                    continue;
                }

                var target = p.TargetPath;
                if (File.Exists(LongPath(target)))
                {
                    if (_options.Overwrite == OverwriteMode.Skip)
                    {
                        result.Skipped++;
                        filesDone++;
                        bytesDone += p.Entry.Length;
                        continue;
                    }

                    if (_options.Overwrite == OverwriteMode.Rename)
                    {
                        target = UniqueFileName(target);
                    }
                }

                Directory.CreateDirectory(LongPath(Path.GetDirectoryName(target)!));
                var written = CopyFile(p.Entry, target, buffer, bytesDone, filesDone, filesTotal, totalBytes, progress, lastReport, ct);
                bytesDone += written;
                result.Bytes += written;
                result.Files++;
                filesDone++;
                if (_options.SetTimestamps && p.Entry.ModifiedUtc is { } mt)
                {
                    TrySetTime(() => File.SetLastWriteTimeUtc(LongPath(target), mt));
                }

                if (_markFromInternet)
                {
                    Security.FileSafety.MarkFromInternet(LongPath(target));
                }

                if (_options.ApplyUnixPermissions && p.Entry.Mode is { } fm && !OperatingSystem.IsWindows())
                {
                    TrySetTime(() => File.SetUnixFileMode(target, (UnixFileMode)(fm & 0x1FF) | UnixFileMode.UserRead));
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                result.Errors.Add((p.Entry.UnixPath, ex.Message));
                filesDone += p.Entry.IsDirectory ? 0 : 1;
            }
        }

        if (_options.SetTimestamps)
        {
            // Deepest first, so creating children does not bump parent timestamps afterwards.
            foreach (var (path, time) in dirTimes.OrderByDescending(d => d.Path.Length))
            {
                TrySetTime(() => Directory.SetLastWriteTimeUtc(LongPath(path), time));
            }
        }

        if (_options.ApplyUnixPermissions && !OperatingSystem.IsWindows())
        {
            // Directories last (and deepest first), so read-only folders do not block writing their content.
            // The owner keeps rwx, otherwise the extracted tree could not be cleaned up again.
            foreach (var (path, mode) in dirModes.OrderByDescending(d => d.Path.Length))
            {
                TrySetTime(() => File.SetUnixFileMode(path, (UnixFileMode)(mode & 0x1FF) | UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute));
            }
        }

        progress?.Report(new ExtractProgress(ExtractPhase.Done, null, filesDone, filesTotal, bytesDone, totalBytes));
        result.Duration = sw.Elapsed;
        return result;
    }

    /// <summary>Maximum folder depth (recursion; hostile archives can nest tens of thousands of levels).</summary>
    public const int MaxDepth = 512;

    private void AddToPlan(FsEntry entry, string parentTarget, List<PlanItem> plan, HashSet<long> chain, ExtractResult result,
        ref long totalBytes, IProgress<ExtractProgress>? progress, Stopwatch lastReport, CancellationToken ct, int depth = 0)
    {
        ct.ThrowIfCancellationRequested();
        if (depth > MaxDepth)
        {
            result.Errors.Add((entry.UnixPath, Loc.T("sec.tooDeep", MaxDepth)));
            return;
        }

        if (entry.IsBrokenLink)
        {
            result.BrokenLinks.Add(entry.UnixPath);
            return;
        }

        if (entry.Error != null)
        {
            result.Errors.Add((entry.UnixPath, entry.Error));
            return;
        }

        if (entry.IsSpecial)
        {
            result.SkippedSpecial.Add(entry.UnixPath);
            return;
        }

        var name = PathUtil.IsRoot(entry.Path) ? "root" : entry.Name;
        var target = Path.Combine(parentTarget, MapName(parentTarget, name, entry.UnixPath, result));

        if (!entry.IsDirectory)
        {
            plan.Add(new PlanItem(entry, target));
            totalBytes += entry.Length;
            if (lastReport.ElapsedMilliseconds > 200)
            {
                progress?.Report(new ExtractProgress(ExtractPhase.Analyze, entry.UnixPath, 0, plan.Count, 0, totalBytes));
                lastReport.Restart();
            }

            return;
        }

        if (entry.Inode is { } ino && !chain.Add(ino))
        {
            result.Errors.Add((entry.UnixPath, Loc.T("err.symlinkLoop")));
            return;
        }

        plan.Add(new PlanItem(entry, target));
        IReadOnlyList<FsEntry> children;
        try
        {
            children = _volume.List(entry.Path);
        }
        catch (Exception ex)
        {
            result.Errors.Add((entry.UnixPath, ex.Message));
            children = [];
        }

        foreach (var child in children.OrderBy(c => c.Name, StringComparer.Ordinal))
        {
            AddToPlan(child, target, plan, chain, result, ref totalBytes, progress, lastReport, ct, depth + 1);
        }

        if (entry.Inode is { } i)
        {
            chain.Remove(i);
        }
    }

    private long CopyFile(FsEntry entry, string target, byte[] buffer, long bytesBefore, int filesDone, int filesTotal, long totalBytes,
        IProgress<ExtractProgress>? progress, Stopwatch lastReport, CancellationToken ct)
    {
        long written = 0;
        try
        {
            using var src = _volume.OpenRead(entry.Path);
            using var dst = new FileStream(LongPath(target), FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
            int n;
            while ((n = src.Read(buffer, 0, buffer.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                dst.Write(buffer, 0, n);
                written += n;
                if (lastReport.ElapsedMilliseconds > 150)
                {
                    progress?.Report(new ExtractProgress(ExtractPhase.Extract, entry.UnixPath, filesDone, filesTotal, bytesBefore + written, totalBytes));
                    lastReport.Restart();
                }
            }
        }
        catch (OperationCanceledException)
        {
            TryDelete(target);
            throw;
        }

        return written;
    }

    private string MapPath(string targetDir, string sourceDir, ExtractResult result)
    {
        var current = targetDir;
        var sourceSoFar = "";
        foreach (var part in sourceDir.Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            sourceSoFar += "/" + part;
            current = Path.Combine(current, MapName(current, part, sourceSoFar, result));
        }

        return current;
    }

    private string MapName(string parentTarget, string name, string unixPath, ExtractResult result)
    {
        var mapped = _names.Map(parentTarget, name);
        if (mapped != name)
        {
            result.Renamed.Add((unixPath, mapped));
        }

        return mapped;
    }

    private static string UniqueFileName(string path)
    {
        var dir = Path.GetDirectoryName(path)!;
        var stem = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (var i = 2; ; i++)
        {
            var candidate = Path.Combine(dir, $"{stem} ({i}){ext}");
            if (!File.Exists(LongPath(candidate)))
            {
                return candidate;
            }
        }
    }

    /// <summary>Adds the <c>\\?\</c> prefix on Windows for paths beyond MAX_PATH.</summary>
    public static string LongPath(string path)
    {
        if (!OperatingSystem.IsWindows() || path.Length < 240 || path.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            return path;
        }

        return path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..] : @"\\?\" + path;
    }

    private static void TrySetTime(Action a)
    {
        try
        {
            a();
        }
        catch
        {
            // Out-of-range timestamps (e.g. 1970-01-01 on FAT targets) are not worth failing for.
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(LongPath(path));
        }
        catch
        {
            // best effort
        }
    }
}

/// <summary>
/// Maps Linux names to valid, collision-free Windows names – consistently for the same source name,
/// and case-insensitively unique per target directory (Linux allows <c>Makefile</c> and <c>makefile</c> side by side).
/// </summary>
public sealed class NameMapper
{
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private readonly Dictionary<(string Dir, string Name), string> _mapped = [];
    private readonly Dictionary<string, HashSet<string>> _used = new(StringComparer.OrdinalIgnoreCase);
    private readonly bool _windows;

    /// <param name="windowsNames">true: Windows rules (invalid characters, reserved names, case-insensitive);
    /// false: keep names as they are (only '/' and NUL are replaced), case-sensitive.</param>
    public NameMapper(bool windowsNames = true)
    {
        _windows = windowsNames;
    }

    public string Map(string targetDir, string name)
    {
        if (_mapped.TryGetValue((targetDir, name), out var existing))
        {
            return existing;
        }

        if (!_used.TryGetValue(targetDir, out var used))
        {
            used = new HashSet<string>(_windows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            _used[targetDir] = used;
        }

        var candidate = _windows ? Sanitize(name) : SanitizeUnix(name);
        if (used.Contains(candidate))
        {
            var stem = Path.GetFileNameWithoutExtension(candidate);
            var ext = Path.GetExtension(candidate);
            for (var i = 2; used.Contains(candidate); i++)
            {
                candidate = $"{stem} ({i}){ext}";
            }
        }

        used.Add(candidate);
        _mapped[(targetDir, name)] = candidate;
        return candidate;
    }

    /// <summary>
    /// Control characters and bidirectional overrides (U+202E "RIGHT-TO-LEFT OVERRIDE" turns "rechnung\u202Efdp.exe"
    /// into what looks like "rechnungexe.pdf") are replaced on both platforms – file names from images are untrusted.
    /// </summary>
    public static bool IsDeceptive(char c) =>
        c < 32 || c == 0x7F || c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069' or '\u200E' or '\u200F' or '\u061C';

    public static string SanitizeUnix(string name)
    {
        var chars = name.Select(c => c == '/' || IsDeceptive(c) ? '_' : c).ToArray();
        var result = new string(chars);
        return result is "" or "." or ".." ? "_" + result : result;
    }

    public static string Sanitize(string name)
    {
        var sb = new StringBuilder(name.Length);
        foreach (var c in name)
        {
            sb.Append(IsDeceptive(c) || c is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*' ? '_' : c);
        }

        // Trailing dots and spaces are silently stripped by Windows.
        var end = sb.Length;
        while (end > 0 && sb[end - 1] is '.' or ' ')
        {
            sb[--end] = '_';
        }

        var result = sb.ToString();
        if (result.Length == 0)
        {
            return "_";
        }

        var stem = result.Split('.')[0];
        return Reserved.Contains(stem) ? "_" + result : result;
    }
}
