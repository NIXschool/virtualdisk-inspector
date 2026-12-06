using Avalonia.Media;
using VirtualDiskInspector.Core;
using VirtualDiskInspector.Core.Localization;
using VirtualDiskInspector.Core.Preview;

namespace VirtualDiskInspector.Desktop;

internal static class Brushes2
{
    public static readonly IBrush Folder = new SolidColorBrush(Color.Parse("#E3A21A"));
    public static readonly IBrush Image = new SolidColorBrush(Color.Parse("#2E7D32"));
    public static readonly IBrush Archive = new SolidColorBrush(Color.Parse("#C62828"));
    public static readonly IBrush Code = new SolidColorBrush(Color.Parse("#5E35B1"));
    public static readonly IBrush Text = new SolidColorBrush(Color.Parse("#455A64"));
    public static readonly IBrush Media = new SolidColorBrush(Color.Parse("#00838F"));
    public static readonly IBrush Muted = new SolidColorBrush(Color.Parse("#78909C"));
    public static readonly IBrush Volume = new SolidColorBrush(Color.Parse("#1565C0"));
    public static readonly IBrush Error = new SolidColorBrush(Color.Parse("#CD5C5C"));

    public static (Geometry Icon, IBrush Brush) For(FileKind kind) => kind switch
    {
        FileKind.Folder => (Icons.Folder, Folder),
        FileKind.Image => (Icons.Picture, Image),
        FileKind.Archive => (Icons.Archive, Archive),
        FileKind.Code => (Icons.Code, Code),
        FileKind.Text => (Icons.Text, Text),
        FileKind.Audio => (Icons.Music, Media),
        FileKind.Video => (Icons.Video, Media),
        FileKind.Pdf => (Icons.Text, Archive),
        FileKind.Executable => (Icons.Terminal, Muted),
        FileKind.Device => (Icons.Device, Muted),
        FileKind.BrokenLink => (Icons.Link, Error),
        FileKind.Error => (Icons.Warning, Error),
        _ => (Icons.File, Muted),
    };
}

/// <summary>One row in the file list – a file system entry or (on the image level) a volume.</summary>
public sealed class RowItem
{
    public RowItem(FsEntry entry, bool showFolder)
    {
        Entry = entry;
        string type;
        (Kind, type) = FileKinds.Classify(entry);
        TypeText = type;
        (Icon, IconBrush) = Brushes2.For(Kind);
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
        Kind = FileKind.Folder;
        Icon = volume.IsEncrypted ? Icons.Lock : Icons.Volume;
        IconBrush = volume.IsBrowsable ? Brushes2.Volume : Brushes2.Muted;
        Name = volume.Title;
        SizeText = PathUtil.FormatSize(volume.Length);
        TypeText = volume.IsBrowsable ? Loc.T("type.volume") : Loc.T("type.volumeUnreadable");
        DateText = ModeText = OwnerText = FolderText = "";
        ToolTip = volume.Error ?? volume.Identity;
    }

    public FsEntry? Entry { get; }

    public VolumeNode? Volume { get; }

    public FileKind Kind { get; }

    public Geometry Icon { get; }

    public IBrush IconBrush { get; }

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
internal sealed record TreeTag(ImageSession Session, VolumeNode? Volume, string? Path, bool Loaded = false);
