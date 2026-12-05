using System.IO;
using System.Text.Json;
using System.Windows.Media;
using VirtualDiskInspector.Core;

namespace VirtualDiskInspector.App;

/// <summary>Icon glyphs (Segoe Fluent Icons / Segoe MDL2 Assets, both shipped with Windows).</summary>
internal static class Glyphs
{
    public const string Open = "\uED25";
    public const string Back = "\uE72B";
    public const string Forward = "\uE72A";
    public const string Up = "\uE74A";
    public const string Extract = "\uE896";
    public const string Search = "\uE721";
    public const string Cancel = "\uE711";
    public const string Folder = "\uE8B7";
    public const string File = "\uE7C3";
    public const string Text = "\uE8A5";
    public const string Picture = "\uEB9F";
    public const string Code = "\uE943";
    public const string Archive = "\uE7B8";
    public const string Volume = "\uEDA2";
    public const string Image = "\uE7B8";
    public const string Lock = "\uE72E";
    public const string Link = "\uE71B";
    public const string Warning = "\uE7BA";
    public const string Music = "\uE8D6";
    public const string Video = "\uE714";
    public const string Pdf = "\uEA90";
    public const string Exe = "\uE756";
    public const string Device = "\uE772";
    public const string Close = "\uE8BB";
    public const string Disk = "\uE8CE";
}

internal static class FileKinds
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

    public static readonly HashSet<string> Exe = new(StringComparer.OrdinalIgnoreCase) { ".exe", ".dll", ".so", ".bin", ".msi", ".ko" };

    public static (string Glyph, Brush Brush, string Type) Classify(FsEntry e)
    {
        if (e.IsBrokenLink) return (Glyphs.Link, Brushes.IndianRed, "Symlink (defekt)");
        if (e.Error != null) return (Glyphs.Warning, Brushes.IndianRed, "Fehler");
        if (e.IsDirectory) return (Glyphs.Folder, FolderBrush, "Ordner");
        if (e.IsSpecial) return (Glyphs.Device, MutedBrush, e.UnixType switch
        {
            DiscUtils.UnixFileType.Character => "Zeichengerät",
            DiscUtils.UnixFileType.Block => "Blockgerät",
            DiscUtils.UnixFileType.Fifo => "FIFO",
            _ => "Socket",
        });

        var ext = e.Extension;
        if (Images.Contains(ext)) return (Glyphs.Picture, ImageBrush, "Bild");
        if (Archives.Contains(ext)) return (Glyphs.Archive, ArchiveBrush, "Archiv");
        if (Code.Contains(ext)) return (Glyphs.Code, CodeBrush, ext.TrimStart('.').ToUpperInvariant() + "-Datei");
        if (Text.Contains(ext)) return (Glyphs.Text, TextBrush, ext.TrimStart('.').ToUpperInvariant() + "-Datei");
        if (Audio.Contains(ext)) return (Glyphs.Music, MediaBrush, "Audio");
        if (Video.Contains(ext)) return (Glyphs.Video, MediaBrush, "Video");
        if (ext == ".pdf") return (Glyphs.Pdf, ArchiveBrush, "PDF");
        if (Exe.Contains(ext)) return (Glyphs.Exe, MutedBrush, "Programm/Bibliothek");
        return (Glyphs.File, MutedBrush, ext.Length > 1 ? ext.TrimStart('.').ToUpperInvariant() + "-Datei" : "Datei");
    }

    private static SolidColorBrush Freeze(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    public static readonly Brush FolderBrush = Freeze("#E3A21A");
    public static readonly Brush ImageBrush = Freeze("#2E7D32");
    public static readonly Brush ArchiveBrush = Freeze("#C62828");
    public static readonly Brush CodeBrush = Freeze("#5E35B1");
    public static readonly Brush TextBrush = Freeze("#455A64");
    public static readonly Brush MediaBrush = Freeze("#00838F");
    public static readonly Brush MutedBrush = Freeze("#78909C");
    public static readonly Brush VolumeBrush = Freeze("#1565C0");
}

/// <summary>One row in the file list – either a file system entry or (on the image level) a volume.</summary>
internal sealed class RowItem
{
    public RowItem(FsEntry entry, bool showFolder)
    {
        Entry = entry;
        (Glyph, GlyphBrush, TypeText) = FileKinds.Classify(entry);
        Name = entry.Name;
        SizeText = entry.IsDirectory || entry.Error != null ? "" : PathUtil.FormatSize(entry.Length);
        DateText = entry.ModifiedUtc is { } d ? d.ToLocalTime().ToString("dd.MM.yyyy HH:mm") : "";
        ModeText = entry.ModeString;
        OwnerText = entry.OwnerString;
        FolderText = showFolder ? PathUtil.ToUnix(PathUtil.GetParent(entry.Path)) : "";
        ToolTip = entry.Error ?? entry.UnixPath;
    }

    public RowItem(VolumeNode volume)
    {
        Volume = volume;
        Glyph = volume.IsBrowsable ? Glyphs.Volume : (volume.FileSystemType?.Contains("verschl") == true ? Glyphs.Lock : Glyphs.Volume);
        GlyphBrush = volume.IsBrowsable ? FileKinds.VolumeBrush : FileKinds.MutedBrush;
        Name = volume.Title;
        SizeText = PathUtil.FormatSize(volume.Length);
        TypeText = volume.IsBrowsable ? "Volume" : "Volume (nicht lesbar)";
        DateText = ModeText = OwnerText = FolderText = "";
        ToolTip = volume.Error ?? volume.Identity;
    }

    public FsEntry? Entry { get; }

    public VolumeNode? Volume { get; }

    public string Glyph { get; }

    public Brush GlyphBrush { get; }

    public string Name { get; }

    public string SizeText { get; }

    public string DateText { get; }

    public string TypeText { get; }

    public string ModeText { get; }

    public string OwnerText { get; }

    public string FolderText { get; }

    public string ToolTip { get; }

    public bool IsDirectory => Entry?.IsDirectory ?? true;

    public long SortSize => Entry?.Length ?? Volume?.Length ?? 0;

    public DateTime SortDate => Entry?.ModifiedUtc ?? DateTime.MinValue;
}

/// <summary>Payload of a tree item.</summary>
internal sealed record TreeTag(ImageSession Session, VolumeNode? Volume, string? Path);

internal sealed class AppSettings
{
    private static readonly string FilePath = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VirtualDiskInspector", "settings.json");

    public string? LastExtractDir { get; set; }

    public bool PreserveFullPath { get; set; }

    public OverwriteMode Overwrite { get; set; } = OverwriteMode.Overwrite;

    public bool OpenFolderAfterExtract { get; set; } = true;

    public string? LastOpenDir { get; set; }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
            }
        }
        catch
        {
            // corrupt settings → defaults
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // settings are a convenience only
        }
    }
}
