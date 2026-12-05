using System.IO.Compression;
using System.Text;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Core.Preview;

public enum PreviewKind
{
    None,
    Image,
    Text,
    Hex,
    Message,
}

/// <summary>UI-independent preview content. Images are delivered as raw bytes; the front end decodes them.</summary>
public sealed class PreviewData
{
    public PreviewKind Kind { get; init; }

    public byte[]? ImageBytes { get; init; }

    public string? Text { get; init; }

    /// <summary>AvalonEdit/AvaloniaEdit highlighting name ("XML", "JavaScript", ...) or "Config" for the bundled config syntax.</summary>
    public string? Highlighting { get; init; }

    /// <summary>Short remark shown above the content (e.g. "first 2 MB", "decompressed from .gz").</summary>
    public string? Note { get; init; }
}

/// <summary>Builds previews (text detection, encodings, gzip, hex dump, syntax choice) for any front end.</summary>
public static class PreviewBuilderCore
{
    public const int TextLimit = 2 * 1024 * 1024;
    public const int HexLimit = 64 * 1024;
    public const long ImageLimit = 80L * 1024 * 1024;

    /// <summary>
    /// Builds the preview. For image files the raw bytes are returned (<see cref="PreviewKind.Image"/>);
    /// if the front end cannot decode them it calls again with <paramref name="skipImage"/> = true.
    /// </summary>
    public static PreviewData Build(VolumeNode volume, FsEntry entry, CancellationToken ct, bool skipImage = false)
    {
        if (entry.IsDirectory || entry.IsSpecial || entry.Error != null)
        {
            return new PreviewData { Kind = PreviewKind.None };
        }

        if (entry.Length == 0)
        {
            return new PreviewData { Kind = PreviewKind.Message, Text = Loc.T("pv.empty") };
        }

        var ext = entry.Extension;
        if (!skipImage && FileKinds.Images.Contains(ext) && entry.Length <= ImageLimit)
        {
            var bytes = volume.ReadPrefix(entry.Path, (int)entry.Length);
            ct.ThrowIfCancellationRequested();
            return new PreviewData { Kind = PreviewKind.Image, ImageBytes = bytes };
        }

        var prefix = volume.ReadPrefix(entry.Path, TextLimit);
        ct.ThrowIfCancellationRequested();

        if (ext == ".gz" && !entry.Name.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase))
        {
            var unpacked = TryGunzip(volume, entry.Path);
            if (unpacked != null && LooksLikeText(unpacked))
            {
                return new PreviewData
                {
                    Kind = PreviewKind.Text,
                    Text = Decode(unpacked),
                    Highlighting = PickHighlighting(entry.Name[..^3], unpacked),
                    Note = Loc.T("pv.gz") + (unpacked.Length >= TextLimit ? Loc.T("pv.first2mb") : ""),
                };
            }
        }

        if (LooksLikeText(prefix))
        {
            return new PreviewData
            {
                Kind = PreviewKind.Text,
                Text = Decode(prefix),
                Highlighting = PickHighlighting(entry.Name, prefix),
                Note = entry.Length > prefix.Length ? Loc.T("pv.partial", PathUtil.FormatSize(prefix.Length), PathUtil.FormatSize(entry.Length)) : null,
            };
        }

        var hexBytes = prefix.Length > HexLimit ? prefix[..HexLimit] : prefix;
        return new PreviewData
        {
            Kind = PreviewKind.Hex,
            Text = HexDump(hexBytes),
            Note = Loc.T("pv.binary") + (entry.Length > hexBytes.Length ? Loc.T("pv.firstN", PathUtil.FormatSize(hexBytes.Length)) : ""),
        };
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

        // Strict UTF-8 first; the buffer may end inside a multi-byte sequence, so allow trimming up to 3 bytes.
        var strict = new UTF8Encoding(false, true);
        for (var cut = 0; cut <= 3 && cut < data.Length; cut++)
        {
            try
            {
                return strict.GetString(data, 0, data.Length - cut).TrimStart('﻿');
            }
            catch (DecoderFallbackException)
            {
            }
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
                sb.Append(off + i < data.Length ? data[off + i].ToString("X2") + " " : "   ");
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

    /// <summary>Opens the bundled "Config" highlighting definition (xshd, shared by AvalonEdit and AvaloniaEdit).</summary>
    public static Stream? OpenConfigSyntax() => typeof(PreviewBuilderCore).Assembly.GetManifestResourceStream("Config.xshd");

    /// <summary>Chooses a highlighting definition name by file name and content (shebang, XML prolog).</summary>
    public static string? PickHighlighting(string name, byte[] head)
    {
        var ext = Path.GetExtension(name).ToLowerInvariant();
        switch (ext)
        {
            case ".json" or ".js" or ".mjs" or ".ts" or ".jsx" or ".tsx":
                return "JavaScript";
            case ".svg" or ".xaml" or ".plist" or ".xml" or ".xsd" or ".xsl" or ".csproj" or ".config":
                return "XML";
            case ".html" or ".htm" or ".vue" or ".twig" or ".tpl":
                return "HTML";
            case ".c" or ".h" or ".hpp" or ".cpp" or ".cc" or ".go" or ".rs":
                return "C++";
            case ".cs":
                return "C#";
            case ".css" or ".scss":
                return "CSS";
            case ".php":
                return "PHP";
            case ".py":
                return "Python";
            case ".java":
                return "Java";
            case ".sql":
                return "TSQL";
            case ".ps1" or ".psm1":
                return "PowerShell";
            case ".md" or ".markdown":
                return "MarkDown";
            case ".diff" or ".patch":
                return "Patch";
            case ".log" or ".txt" or ".csv" or ".tsv":
                return null;
        }

        if (head.Length > 2 && head[0] == '#' && head[1] == '!')
        {
            var line = Encoding.ASCII.GetString(head, 0, Math.Min(head.Length, 80));
            if (line.Contains("python")) return "Python";
            if (line.Contains("php")) return "PHP";
            if (line.Contains("node")) return "JavaScript";
            return "Config";
        }

        if (head.Length > 5 && Encoding.ASCII.GetString(head, 0, 5) == "<?xml")
        {
            return "XML";
        }

        return "Config";
    }
}
