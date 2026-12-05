using System.IO;
using System.Windows.Media.Imaging;
using System.Xml;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using VirtualDiskInspector.Core;
using VirtualDiskInspector.Core.Preview;

namespace VirtualDiskInspector.App;

internal sealed class PreviewResult
{
    public PreviewKind Kind { get; init; }

    public BitmapSource? Image { get; init; }

    public string? Text { get; init; }

    public IHighlightingDefinition? Highlighting { get; init; }

    public string? Note { get; init; }
}

/// <summary>WPF adapter around <see cref="PreviewBuilderCore"/>: decodes images and resolves AvalonEdit highlighting.</summary>
internal static class PreviewBuilder
{
    private static readonly Lazy<IHighlightingDefinition?> ConfigHighlighting = new(LoadConfigHighlighting);

    public static PreviewResult Build(VolumeNode volume, FsEntry entry, CancellationToken ct)
    {
        var data = PreviewBuilderCore.Build(volume, entry, ct);
        if (data.Kind == PreviewKind.Image)
        {
            var img = TryDecodeImage(data.ImageBytes!);
            if (img != null)
            {
                return new PreviewResult { Kind = PreviewKind.Image, Image = img, Note = $"{img.PixelWidth} × {img.PixelHeight} px" };
            }

            data = PreviewBuilderCore.Build(volume, entry, ct, skipImage: true);
        }

        return new PreviewResult { Kind = data.Kind, Text = data.Text, Note = data.Note, Highlighting = Resolve(data.Highlighting) };
    }

    private static IHighlightingDefinition? Resolve(string? name) =>
        name == null ? null : name == "Config" ? ConfigHighlighting.Value : HighlightingManager.Instance.GetDefinition(name);

    private static BitmapSource? TryDecodeImage(byte[] bytes)
    {
        try
        {
            using var ms = new MemoryStream(bytes);
            var decoder = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            BitmapSource frame = decoder.Frames.OrderByDescending(f => f.PixelWidth).First();
            if (frame.CanFreeze)
            {
                frame.Freeze();
            }

            return frame;
        }
        catch
        {
            return null;
        }
    }

    private static IHighlightingDefinition? LoadConfigHighlighting()
    {
        try
        {
            using var s = PreviewBuilderCore.OpenConfigSyntax();
            if (s == null)
            {
                return null;
            }

            using var reader = XmlReader.Create(s);
            return HighlightingLoader.Load(reader, HighlightingManager.Instance);
        }
        catch
        {
            return null;
        }
    }
}
