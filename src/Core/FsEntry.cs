using DiscUtils;

namespace VirtualDiskInspector.Core;

/// <summary>Metadata for one file system object inside a volume.</summary>
public sealed class FsEntry
{
    /// <summary>DiscUtils-style path, backslash separated, e.g. <c>\etc\hosts</c>.</summary>
    public required string Path { get; init; }

    public required string Name { get; init; }

    public bool IsDirectory { get; init; }

    public long Length { get; init; }

    public DateTime? ModifiedUtc { get; init; }

    public UnixFileType? UnixType { get; init; }

    public int? Mode { get; init; }

    public int? Uid { get; init; }

    public int? Gid { get; init; }

    public long? Inode { get; init; }

    public string? Owner { get; init; }

    public string? Group { get; init; }

    /// <summary>Target of a symbolic link as stored in the file system (null for other entries or if unknown).</summary>
    public string? LinkTarget { get; init; }

    /// <summary>Set when the entry could not be read (e.g. a broken symbolic link).</summary>
    public string? Error { get; init; }

    /// <summary>Symbolic link whose target does not exist inside this volume (e.g. <c>/etc/mtab</c> → <c>/proc/...</c>).</summary>
    public bool IsBrokenLink { get; init; }

    /// <summary>Device nodes, FIFOs and sockets: listed, but never extracted.</summary>
    public bool IsSpecial => UnixType is UnixFileType.Character or UnixFileType.Block or UnixFileType.Fifo or UnixFileType.Socket;

    public string UnixPath => PathUtil.ToUnix(Path);

    public string Extension => System.IO.Path.GetExtension(Name).ToLowerInvariant();

    /// <summary>ls-style mode string, e.g. <c>drwxr-xr-x</c>; empty when the file system has no Unix metadata.</summary>
    public string ModeString => Mode is { } m ? PathUtil.FormatMode(m, UnixType, IsDirectory) : "";

    public string OwnerString => Uid is null ? "" : $"{Owner ?? Uid.ToString()}:{Group ?? Gid.ToString()}";
}

public static class PathUtil
{
    public const string Root = "\\";

    /// <summary>DiscUtils returns platform-specific separators; internally we always use backslashes.</summary>
    public static string Normalize(string path)
    {
        var p = path.Replace('/', '\\');
        return p.StartsWith('\\') ? p : "\\" + p;
    }

    public static string Combine(string dir, string name) => dir.TrimEnd('\\') + "\\" + name;

    public static string ToUnix(string path)
    {
        var p = path.Replace('\\', '/');
        return p.StartsWith('/') ? p : "/" + p;
    }

    public static string FromUnix(string path)
    {
        var p = path.Trim().Replace('/', '\\').TrimEnd('\\');
        return p.Length == 0 ? Root : (p.StartsWith('\\') ? p : "\\" + p);
    }

    public static string GetParent(string path)
    {
        var p = path.TrimEnd('\\');
        var i = p.LastIndexOf('\\');
        return i <= 0 ? Root : p[..i];
    }

    public static string GetName(string path)
    {
        var p = path.TrimEnd('\\');
        return p[(p.LastIndexOf('\\') + 1)..];
    }

    public static bool IsRoot(string path) => path.Trim('\\').Length == 0;

    public static string FormatMode(int mode, UnixFileType? type, bool isDir)
    {
        var c = type switch
        {
            UnixFileType.Directory => 'd',
            UnixFileType.Link => 'l',
            UnixFileType.Character => 'c',
            UnixFileType.Block => 'b',
            UnixFileType.Fifo => 'p',
            UnixFileType.Socket => 's',
            _ => isDir ? 'd' : '-',
        };
        Span<char> s = stackalloc char[10];
        s[0] = c;
        var rwx = "rwxrwxrwx";
        for (var i = 0; i < 9; i++)
        {
            s[i + 1] = (mode & (1 << (8 - i))) != 0 ? rwx[i] : '-';
        }

        if ((mode & 0x800) != 0) s[3] = s[3] == 'x' ? 's' : 'S';
        if ((mode & 0x400) != 0) s[6] = s[6] == 'x' ? 's' : 'S';
        if ((mode & 0x200) != 0) s[9] = s[9] == 'x' ? 't' : 'T';
        return new string(s);
    }

    public static string FormatSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double v = bytes;
        var u = 0;
        while (v >= 1024 && u < units.Length - 1)
        {
            v /= 1024;
            u++;
        }

        return u == 0 ? $"{bytes} B" : $"{v:0.#} {units[u]}";
    }
}
