using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using System.Xml;
using VirtualDiskInspector.Core;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.App;

internal enum PreviewKind
{
    None,
    Image,
    Text,
    Hex,
    Message,
}

internal sealed class PreviewResult
{
    public PreviewKind Kind { get; init; }

    public BitmapSource? Image { get; init; }

    public string? Text { get; init; }

    public IHighlightingDefinition? Highlighting { get; init; }

    /// <summary>Short remark shown above the content (e.g. "erste 2 MB", "aus .gz entpackt").</summary>
    public string? Note { get; init; }
}

/// <summary>Builds previews off the UI thread: images, text (with highlighting) and hex dumps.</summary>
internal static class PreviewBuilder
{
    private const int TextLimit = 2 * 1024 * 1024;
    private const int HexLimit = 64 * 1024;
    private const long ImageLimit = 80L * 1024 * 1024;

    private static readonly Lazy<IHighlightingDefinition?> ConfigHighlighting = new(LoadConfigHighlighting);

    public static PreviewResult Build(VolumeNode volume, FsEntry entry, CancellationToken ct)
    {
        if (entry.IsDirectory || entry.IsSpecial || entry.Error != null)
        {
            return new PreviewResult { Kind = PreviewKind.None };
        }

        if (entry.Length == 0)
        {
            return new PreviewResult { Kind = PreviewKind.Message, Text = Loc.T("pv.empty") };
        }

        var ext = entry.Extension;
        if (FileKinds.Images.Contains(ext) && entry.Length <= ImageLimit)
        {
            var bytes = volume.ReadPrefix(entry.Path, (int)entry.Length);
            ct.ThrowIfCancellationRequested();
            var img = TryDecodeImage(bytes);
            if (img != null)
            {
                return new PreviewResult { Kind = PreviewKind.Image, Image = img, Note = $"{img.PixelWidth} × {img.PixelHeight} px" };
            }
        }

        var prefix = volume.ReadPrefix(entry.Path, TextLimit);
        ct.ThrowIfCancellationRequested();

        if (ext == ".gz" && !entry.Name.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase))
        {
            var unpacked = TryGunzip(volume, entry.Path);
            if (unpacked != null && LooksLikeText(unpacked))
            {
                var inner = entry.Name[..^3];
                return new PreviewResult
                {
                    Kind = PreviewKind.Text,
                    Text = Decode(unpacked),
                    Highlighting = PickHighlighting(inner, unpacked),
                    Note = Loc.T("pv.gz") + (unpacked.Length >= TextLimit ? Loc.T("pv.first2mb") : ""),
                };
            }
        }

        if (LooksLikeText(prefix))
        {
            return new PreviewResult
            {
                Kind = PreviewKind.Text,
                Text = Decode(prefix),
                Highlighting = PickHighlighting(entry.Name, prefix),
                Note = entry.Length > prefix.Length ? Loc.T("pv.partial", PathUtil.FormatSize(prefix.Length), PathUtil.FormatSize(entry.Length)) : null,
            };
        }

        var hexBytes = prefix.Length > HexLimit ? prefix[..HexLimit] : prefix;
        return new PreviewResult
        {
            Kind = PreviewKind.Hex,
            Text = HexDump(hexBytes),
            Note = Loc.T("pv.binary") + (entry.Length > hexBytes.Length ? Loc.T("pv.firstN", PathUtil.FormatSize(hexBytes.Length)) : ""),
        };
    }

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

    private static byte[]? TryGunzip(VolumeNode volume, string path)
    {
        try
        {
            using var s = volume.OpenRead(path);
            using var gz = new GZipStream(s, CompressionMode.Decompress);
            var buf = new byte[TextLimit];
            var n = gz.ReadAtLeast(buf, buf.Length, throwOnEndOfStream: false);
            return buf[..n];
        }
        catch
        {
            return null;
        }
    }

    public static bool LooksLikeText(byte[] data)
    {
        if (data.Length == 0)
        {
            return true;
        }

        if (data.Length >= 2 && ((data[0] == 0xFF && data[1] == 0xFE) || (data[0] == 0xFE && data[1] == 0xFF)))
        {
            return true; // UTF-16 BOM
        }

        var n = Math.Min(data.Length, 16 * 1024);
        var control = 0;
        for (var i = 0; i < n; i++)
        {
            var b = data[i];
            if (b == 0)
            {
                return false;
            }

            if (b < 32 && b is not (9 or 10 or 13 or 12 or 27 or 8))
            {
                control++;
            }
        }

        return control * 100 / n < 5;
    }

    public static string Decode(byte[] data)
    {
        if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(data, 2, data.Length - 2);
        }

        if (data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(data, 2, data.Length - 2);
        }

        try
        {
            // Strict UTF-8 first; the last bytes may be a cut-off multi-byte sequence, so trim up to 3.
            var strict = new UTF8Encoding(false, true);
            for (var cut = 0; cut <= 3 && cut < data.Length; cut++)
            {
                try
                {
                    return strict.GetString(data, 0, data.Length - cut).TrimStart('﻿');
                }
                catch (DecoderFallbackException) when (cut < 3)
                {
                }
            }
        }
        catch (DecoderFallbackException)
        {
        }

        return Encoding.Latin1.GetString(data);
    }

    public static string HexDump(byte[] data)
    {
        var sb = new StringBuilder(data.Length * 4 + 64);
        for (var off = 0; off < data.Length; off += 16)
        {
            sb.Append(off.ToString("X8")).Append("  ");
            for (var i = 0; i < 16; i++)
            {
                if (off + i < data.Length)
                {
                    sb.Append(data[off + i].ToString("X2")).Append(' ');
                }
                else
                {
                    sb.Append("   ");
                }

                if (i == 7)
                {
                    sb.Append(' ');
                }
            }

            sb.Append(" |");
            for (var i = 0; i < 16 && off + i < data.Length; i++)
            {
                var b = data[off + i];
                sb.Append(b is >= 32 and < 127 ? (char)b : '.');
            }

            sb.Append("|\n");
        }

        return sb.ToString();
    }

    private static IHighlightingDefinition? PickHighlighting(string name, byte[] head)
    {
        var ext = Path.GetExtension(name).ToLowerInvariant();
        var hm = HighlightingManager.Instance;
        switch (ext)
        {
            case ".json":
            case ".mjs":
            case ".ts":
            case ".jsx":
            case ".tsx":
                return hm.GetDefinition("JavaScript");
            case ".svg":
            case ".xaml":
            case ".plist":
                return hm.GetDefinition("XML");
            case ".vue":
            case ".twig":
            case ".tpl":
                return hm.GetDefinition("HTML");
            case ".c":
            case ".h":
            case ".hpp":
            case ".go":
            case ".rs":
                return hm.GetDefinition("C++");
        }

        var byExt = ext.Length > 0 ? hm.GetDefinitionByExtension(ext) : null;
        if (byExt != null)
        {
            return byExt;
        }

        // Shebang scripts
        if (head.Length > 2 && head[0] == '#' && head[1] == '!')
        {
            var line = Encoding.ASCII.GetString(head, 0, Math.Min(head.Length, 80));
            if (line.Contains("python")) return hm.GetDefinition("Python");
            if (line.Contains("php")) return hm.GetDefinition("PHP");
            if (line.Contains("node")) return hm.GetDefinition("JavaScript");
            return ConfigHighlighting.Value;
        }

        if (head.Length > 5 && Encoding.ASCII.GetString(head, 0, 5) == "<?xml")
        {
            return hm.GetDefinition("XML");
        }

        // Extensionless /etc files, config formats, logs etc.
        return ext is ".log" or ".txt" or ".md" or ".csv" ? null : ConfigHighlighting.Value;
    }

    private static IHighlightingDefinition? LoadConfigHighlighting()
    {
        try
        {
            using var s = typeof(PreviewBuilder).Assembly.GetManifestResourceStream("Config.xshd");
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
