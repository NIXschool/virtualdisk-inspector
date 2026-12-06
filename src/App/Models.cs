using System.IO;
using System.Text.Json;
using System.Windows.Media;
using VirtualDiskInspector.Core;
using VirtualDiskInspector.Core.Localization;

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
    public const string Unlock = "\uE785";
}

internal static class FileKinds
{
    /// <summary>Glyph, colour and localized type text for an entry (classification itself lives in Core).</summary>
    public static (string Glyph, Brush Brush, string Type) Classify(FsEntry e)
    {
        var (kind, type) = VirtualDiskInspector.Core.Preview.FileKinds.Classify(e);
        return kind switch
        {
            Core.Preview.FileKind.BrokenLink => (Glyphs.Link, Brushes.IndianRed, type),
            Core.Preview.FileKind.Error => (Glyphs.Warning, Brushes.IndianRed, type),
            Core.Preview.FileKind.Folder => (Glyphs.Folder, FolderBrush, type),
            Core.Preview.FileKind.Device => (Glyphs.Device, MutedBrush, type),
            Core.Preview.FileKind.Image => (Glyphs.Picture, ImageBrush, type),
            Core.Preview.FileKind.Archive => (Glyphs.Archive, ArchiveBrush, type),
            Core.Preview.FileKind.Code => (Glyphs.Code, CodeBrush, type),
            Core.Preview.FileKind.Text => (Glyphs.Text, TextBrush, type),
            Core.Preview.FileKind.Audio => (Glyphs.Music, MediaBrush, type),
            Core.Preview.FileKind.Video => (Glyphs.Video, MediaBrush, type),
            Core.Preview.FileKind.Pdf => (Glyphs.Pdf, ArchiveBrush, type),
            Core.Preview.FileKind.Executable => (Glyphs.Exe, MutedBrush, type),
            _ => (Glyphs.File, MutedBrush, type),
        };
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
        Name = VirtualDiskInspector.Core.Security.FileSafety.DisplayName(entry.Name);
        SizeText = entry.IsDirectory || entry.Error != null ? "" : PathUtil.FormatSize(entry.Length);
        DateText = entry.ModifiedUtc is { } d ? d.ToLocalTime().ToString("g") : "";
        ModeText = entry.ModeString;
        OwnerText = entry.OwnerString;
        FolderText = showFolder ? PathUtil.ToUnix(PathUtil.GetParent(entry.Path)) : "";
        ToolTip = entry.Error ?? entry.UnixPath;
    }

    public RowItem(VolumeNode volume)
    {
        Volume = volume;
        Glyph = volume.IsEncrypted ? Glyphs.Lock : Glyphs.Volume;
        GlyphBrush = volume.IsBrowsable ? FileKinds.VolumeBrush : FileKinds.MutedBrush;
        Name = volume.Title;
        SizeText = PathUtil.FormatSize(volume.Length);
        TypeText = volume.IsBrowsable ? Loc.T("type.volume") : Loc.T("type.volumeUnreadable");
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
