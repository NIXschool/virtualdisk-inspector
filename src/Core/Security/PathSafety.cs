using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Core.Security;

/// <summary>A reference inside an image (OVF href, VMDK extent, QCOW2 backing file, VHD/VHDX parent) was refused.</summary>
public sealed class UnsafeReferenceException(string reference, string reason)
    : IOException(Loc.T("sec.unsafeRef", reference, reason))
{
    public string Reference { get; } = reference;
}

/// <summary>
/// Checks file references that come from inside an image before anything touches them.
/// Images are untrusted input: a reference to a network share (<c>\\server\share\…</c>) makes Windows connect to that
/// server and send the user's NTLM credentials, device paths (<c>\\.\PhysicalDrive0</c>, <c>/dev/zero</c>) can hang or
/// read raw devices, and absolute paths can make the program read unrelated local files as disk content.
/// </summary>
public static class PathSafety
{
    /// <summary>UNC, device, URL and other non-local forms – refused everywhere.</summary>
    public static bool IsRemoteOrDevice(string path)
    {
        var p = path.Trim();
        if (p.StartsWith(@"\\?\Volume{", StringComparison.OrdinalIgnoreCase))
        {
            return false; // local volume GUID path (VHDX parent locators) – no network access
        }

        return p.StartsWith(@"\\", StringComparison.Ordinal)
            || p.StartsWith("//", StringComparison.Ordinal)
            || p.StartsWith(@"\/", StringComparison.Ordinal)
            || p.StartsWith(@"/\", StringComparison.Ordinal)
            || p.Contains("://", StringComparison.Ordinal)
            || p.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            || p.Contains('\0');
    }

    /// <summary>Unix pseudo file systems and device trees.</summary>
    private static bool IsSystemPath(string fullPath) =>
        !OperatingSystem.IsWindows() && (fullPath == "/dev" || fullPath.StartsWith("/dev/", StringComparison.Ordinal)
            || fullPath.StartsWith("/proc/", StringComparison.Ordinal) || fullPath.StartsWith("/sys/", StringComparison.Ordinal)
            || fullPath.StartsWith("/run/", StringComparison.Ordinal));

    /// <summary>
    /// Resolves a reference from an image located in <paramref name="baseDir"/>. Relative references must stay inside
    /// that folder; absolute local paths are allowed only with <paramref name="allowAbsolute"/> (and never to devices).
    /// Throws <see cref="UnsafeReferenceException"/> for anything else.
    /// </summary>
    public static string Resolve(string baseDir, string reference, bool allowAbsolute)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            throw new UnsafeReferenceException(reference, Loc.T("sec.empty"));
        }

        if (IsRemoteOrDevice(reference))
        {
            throw new UnsafeReferenceException(reference, Loc.T("sec.remote"));
        }

        var rooted = Path.IsPathRooted(reference) || (reference.Length >= 2 && reference[1] == ':');
        string full;
        if (rooted)
        {
            if (!allowAbsolute)
            {
                throw new UnsafeReferenceException(reference, Loc.T("sec.absolute"));
            }

            full = Path.GetFullPath(reference);
        }
        else
        {
            var root = Path.GetFullPath(baseDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            full = Path.GetFullPath(Path.Combine(root, reference.Replace('\\', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            {
                throw new UnsafeReferenceException(reference, Loc.T("sec.outside"));
            }
        }

        if (IsSystemPath(full) || IsRemoteOrDevice(full))
        {
            throw new UnsafeReferenceException(reference, Loc.T("sec.device"));
        }

        return full;
    }

    /// <summary>Like <see cref="Resolve"/> but returns null instead of throwing.</summary>
    public static string? TryResolve(string baseDir, string reference, bool allowAbsolute, out string? reason)
    {
        try
        {
            reason = null;
            return Resolve(baseDir, reference, allowAbsolute);
        }
        catch (UnsafeReferenceException ex)
        {
            reason = ex.Message;
            return null;
        }
    }
}

/// <summary>Resource limits for untrusted input.</summary>
public static class Limits
{
    /// <summary>Space that always stays free on the temp drive (at most 10 % of a small drive).</summary>
    public const long TempReserve = 2L << 30;

    /// <summary>Upper bound for in-memory buffers derived from header values.</summary>
    public const long MaxMemoryBuffer = 256L << 20;

    public const int MaxArchiveEntries = 2_000_000;

    /// <summary>
    /// Bytes that may still be written into <paramref name="dir"/>'s drive: free space minus the reserve.
    /// The environment variable <c>VDI_TEMP_LIMIT</c> (bytes) lowers it – used by the security tests.
    /// </summary>
    public static long TempBudget(string dir)
    {
        long budget;
        try
        {
            Directory.CreateDirectory(dir);
            var root = Path.GetPathRoot(Path.GetFullPath(dir))!;
            var drive = DriveInfo.GetDrives()
                .Where(d => Path.GetFullPath(dir).StartsWith(d.RootDirectory.FullName, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(d => d.RootDirectory.FullName.Length)
                .FirstOrDefault() ?? new DriveInfo(root);
            // keep 2 GiB free – on small drives (RAM disks, small tmpfs) 10 % of their size
            var reserve = Math.Min(TempReserve, drive.TotalSize / 10);
            budget = Math.Max(0, drive.AvailableFreeSpace - reserve);
        }
        catch
        {
            budget = long.MaxValue;
        }

        if (long.TryParse(Environment.GetEnvironmentVariable("VDI_TEMP_LIMIT"), out var test) && test >= 0)
        {
            budget = Math.Min(budget, test);
        }

        return budget;
    }
}

/// <summary>Counts bytes written into temporary files and stops before the budget is exceeded (decompression bombs).</summary>
public sealed class TempBudget(long limit)
{
    private long _used;

    public long Used => _used;

    public void Add(long bytes)
    {
        if ((_used += bytes) > limit)
        {
            throw new IOException(Loc.T("sec.tempFull", PathUtil.FormatSize(limit)));
        }
    }

    /// <summary>Copies at most <paramref name="max"/> bytes and fails if the source holds more (header lied about the size).</summary>
    public long Copy(Stream src, Stream dst, long max = long.MaxValue, CancellationToken ct = default)
    {
        var buf = new byte[1 << 20];
        long total = 0;
        int n;
        while ((n = src.Read(buf, 0, buf.Length)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            if (total + n > max)
            {
                throw new InvalidDataException(Loc.T("sec.sizeMismatch", PathUtil.FormatSize(max)));
            }

            Add(n);
            dst.Write(buf, 0, n);
            total += n;
        }

        return total;
    }
}
