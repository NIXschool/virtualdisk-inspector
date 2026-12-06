using System.Text;
using DiffPlex;
using DiffPlex.DiffBuilder;
using DiffPlex.DiffBuilder.Model;

namespace VirtualDiskInspector.Core.Diff;

public enum LineKind
{
    Same,
    Added,
    Removed,

    /// <summary>Placeholder for skipped unchanged lines ("… 120 unchanged lines …").</summary>
    Gap,
}

/// <param name="NumberA">Line number in A (null for added lines and gaps).</param>
/// <param name="NumberB">Line number in B (null for removed lines and gaps).</param>
public sealed record DiffLine(LineKind Kind, int? NumberA, int? NumberB, string Text);

/// <summary>Line-by-line comparison of a text file in two volumes (unified view with context).</summary>
public static class TextDiff
{
    public const int MaxBytes = 4 * 1024 * 1024;
    public const int Context = 3;

    public enum Outcome
    {
        Ok,
        Binary,
        TooLarge,
    }

    /// <summary>Reads the file from both sides (either may be null for added/removed files) and builds the diff.</summary>
    public static (Outcome Outcome, IReadOnlyList<DiffLine> Lines) Build(VolumeNode? a, VolumeNode? b, string unixPath)
    {
        var path = PathUtil.FromUnix(unixPath);
        string? textA = null, textB = null;
        foreach (var (vol, isA) in new[] { (a, true), (b, false) })
        {
            if (vol == null)
            {
                continue;
            }

            if (vol.Stat(path).Length > MaxBytes)
            {
                return (Outcome.TooLarge, []);
            }

            var bytes = vol.ReadPrefix(path, MaxBytes);
            if (!LooksLikeText(bytes))
            {
                return (Outcome.Binary, []);
            }

            var text = Decode(bytes);
            if (isA)
            {
                textA = text;
            }
            else
            {
                textB = text;
            }
        }

        // A final line break does not start another line.
        static string Trim(string? t) => t == null ? "" : t.EndsWith("\r\n", StringComparison.Ordinal) ? t[..^2] : t.EndsWith('\n') ? t[..^1] : t;
        var model = InlineDiffBuilder.Diff(new Differ(), Trim(textA), Trim(textB), ignoreWhiteSpace: false);
        var raw = new List<DiffLine>(model.Lines.Count);
        int na = 0, nb = 0;
        foreach (var l in model.Lines)
        {
            switch (l.Type)
            {
                case ChangeType.Inserted:
                    raw.Add(new DiffLine(LineKind.Added, null, ++nb, l.Text));
                    break;
                case ChangeType.Deleted:
                    raw.Add(new DiffLine(LineKind.Removed, ++na, null, l.Text));
                    break;
                case ChangeType.Imaginary:
                    break;
                default:
                    raw.Add(new DiffLine(LineKind.Same, ++na, ++nb, l.Text));
                    break;
            }
        }

        return (Outcome.Ok, Collapse(raw));
    }

    /// <summary>Keeps <see cref="Context"/> unchanged lines around each change and replaces longer runs by a gap.</summary>
    private static List<DiffLine> Collapse(List<DiffLine> lines)
    {
        var keep = new bool[lines.Count];
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Kind == LineKind.Same)
            {
                continue;
            }

            for (var j = Math.Max(0, i - Context); j <= Math.Min(lines.Count - 1, i + Context); j++)
            {
                keep[j] = true;
            }
        }

        var result = new List<DiffLine>();
        var skipped = 0;
        for (var i = 0; i < lines.Count; i++)
        {
            if (keep[i])
            {
                if (skipped > 0)
                {
                    result.Add(new DiffLine(LineKind.Gap, null, null, skipped.ToString()));
                    skipped = 0;
                }

                result.Add(lines[i]);
            }
            else
            {
                skipped++;
            }
        }

        if (skipped > 0)
        {
            result.Add(new DiffLine(LineKind.Gap, null, null, skipped.ToString()));
        }

        return result;
    }

    private static bool LooksLikeText(byte[] data)
    {
        var n = Math.Min(data.Length, 8192);
        for (var i = 0; i < n; i++)
        {
            if (data[i] == 0)
            {
                // UTF-16 with BOM is text as well
                return data.Length >= 2 && ((data[0] == 0xFF && data[1] == 0xFE) || (data[0] == 0xFE && data[1] == 0xFF));
            }
        }

        return true;
    }

    private static string Decode(byte[] data)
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
            var start = data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF ? 3 : 0;
            return new UTF8Encoding(false, true).GetString(data, start, data.Length - start);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(data);
        }
    }
}
