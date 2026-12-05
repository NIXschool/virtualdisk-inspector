using System.Xml;
using Avalonia.Media.Imaging;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;
using VirtualDiskInspector.Core;
using VirtualDiskInspector.Core.Preview;

namespace VirtualDiskInspector.Desktop;

internal sealed class PreviewResult
{
    public PreviewKind Kind { get; init; }

    public Bitmap? Image { get; init; }

    public string? Text { get; init; }

    public IHighlightingDefinition? Highlighting { get; init; }

    public string? Note { get; init; }
}

/// <summary>Avalonia adapter around <see cref="PreviewBuilderCore"/>: decodes images (Skia) and resolves AvaloniaEdit highlighting.</summary>
internal static class Preview
{
    private static readonly Lazy<IHighlightingDefinition?> ConfigHighlighting = new(() =>
    {
        try
        {
            using var s = PreviewBuilderCore.OpenConfigSyntax();
            if (s == null) return null;
            using var reader = XmlReader.Create(s);
            return HighlightingLoader.Load(reader, HighlightingManager.Instance);
        }
        catch
        {
            return null;
        }
    });

    public static PreviewResult Build(VolumeNode volume, FsEntry entry, CancellationToken ct)
    {
        var data = PreviewBuilderCore.Build(volume, entry, ct);
        if (data.Kind == PreviewKind.Image)
        {
            try
            {
                using var ms = new MemoryStream(data.ImageBytes!);
                var bmp = new Bitmap(ms);
                return new PreviewResult { Kind = PreviewKind.Image, Image = bmp, Note = $"{bmp.PixelSize.Width} × {bmp.PixelSize.Height} px" };
            }
            catch
            {
                data = PreviewBuilderCore.Build(volume, entry, ct, skipImage: true);
            }
        }

        return new PreviewResult { Kind = data.Kind, Text = data.Text, Note = data.Note, Highlighting = Resolve(data.Highlighting) };
    }

    private static IHighlightingDefinition? Resolve(string? name) =>
        name == null ? null : name == "Config" ? ConfigHighlighting.Value : HighlightingManager.Instance.GetDefinition(name);
}
