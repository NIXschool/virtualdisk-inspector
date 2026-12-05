using DiscUtils;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Core.Preview;

/// <summary>UI-independent classification of a file system entry (icon choice is up to the front end).</summary>
public enum FileKind
{
    Folder,
    File,
    Text,
    Code,
    Image,
    Archive,
    Audio,
    Video,
    Pdf,
    Executable,
    Device,
    BrokenLink,
    Error,
}

public static class FileKinds
{
    public static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".jfif", ".gif", ".bmp", ".tif", ".tiff", ".ico", ".webp", ".heic", ".avif", ".jxr", ".wdp" };

    public static readonly HashSet<string> Archives = new(StringComparer.OrdinalIgnoreCase)
        { ".gz", ".tgz", ".zip", ".tar", ".bz2", ".xz", ".zst", ".7z", ".rar", ".deb", ".rpm", ".jar", ".war" };

    public static readonly HashSet<string> Code = new(StringComparer.OrdinalIgnoreCase)
    {
        ".sh", ".bash", ".zsh", ".py", ".php", ".js", ".mjs", ".ts", ".json", ".xml", ".html", ".htm", ".css", ".scss",
        ".conf", ".cfg", ".ini", ".yml", ".yaml", ".toml", ".service", ".timer", ".socket", ".rules", ".pl", ".rb",
        ".c", ".h", ".cpp", ".hpp", ".cs", ".java", ".go", ".rs", ".sql", ".lua", ".env", ".properties", ".ps1", ".bat", ".cmd",
        ".vue", ".jsx", ".tsx", ".twig", ".tpl", ".htaccess", ".svg",
    };

    public static readonly HashSet<string> Text = new(StringComparer.OrdinalIgnoreCase)
        { ".txt", ".log", ".md", ".csv", ".tsv", ".list", ".pem", ".crt", ".key", ".pub", ".asc", ".rst", ".nfo", ".diff", ".patch" };

    public static readonly HashSet<string> Audio = new(StringComparer.OrdinalIgnoreCase) { ".mp3", ".wav", ".ogg", ".flac", ".m4a", ".aac", ".opus" };

    public static readonly HashSet<string> Video = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mkv", ".avi", ".mov", ".webm", ".wmv", ".m4v" };

    public static readonly HashSet<string> Executables = new(StringComparer.OrdinalIgnoreCase) { ".exe", ".dll", ".so", ".bin", ".msi", ".ko" };

    /// <summary>Kind and localized type description of an entry.</summary>
    public static (FileKind Kind, string TypeText) Classify(FsEntry e)
    {
        if (e.IsBrokenLink) return (FileKind.BrokenLink, Loc.T("type.brokenLink"));
        if (e.Error != null) return (FileKind.Error, Loc.T("type.error"));
        if (e.IsDirectory) return (FileKind.Folder, Loc.T("type.folder"));
        if (e.IsSpecial)
        {
            return (FileKind.Device, e.UnixType switch
            {
                UnixFileType.Character => Loc.T("type.char"),
                UnixFileType.Block => Loc.T("type.block"),
                UnixFileType.Fifo => Loc.T("type.fifo"),
                _ => Loc.T("type.socket"),
            });
        }

        var ext = e.Extension;
        var extText = ext.Length > 1 ? Loc.T("type.extFile", ext.TrimStart('.').ToUpperInvariant()) : Loc.T("type.file");
        if (Images.Contains(ext)) return (FileKind.Image, Loc.T("type.image"));
        if (Archives.Contains(ext)) return (FileKind.Archive, Loc.T("type.archive"));
        if (Code.Contains(ext)) return (FileKind.Code, extText);
        if (Text.Contains(ext)) return (FileKind.Text, extText);
        if (Audio.Contains(ext)) return (FileKind.Audio, Loc.T("type.audio"));
        if (Video.Contains(ext)) return (FileKind.Video, Loc.T("type.video"));
        if (ext == ".pdf") return (FileKind.Pdf, "PDF");
        if (Executables.Contains(ext)) return (FileKind.Executable, Loc.T("type.exe"));
        return (FileKind.File, extText);
    }
}
