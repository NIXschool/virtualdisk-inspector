using System.Globalization;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Core.Diff;

/// <summary>Display model of one changed entry (shared by the WPF and Avalonia comparison windows).</summary>
public sealed class DiffRow(DiffItem item)
{
    public DiffItem Item { get; } = item;

    public DiffKind Kind => Item.Kind;

    // Flags for style classes (Avalonia)
    public bool IsAdded => Kind == DiffKind.Added;

    public bool IsRemoved => Kind == DiffKind.Removed;

    public bool IsModified => Kind == DiffKind.Modified;

    public bool IsMetadata => Kind == DiffKind.MetadataChanged;

    public string StatusText { get; } = DiffExport.KindLabel(item.Kind);

    public string PathText { get; } = item.Path + (item.IsDirectory ? "/" : "");

    public string TypeText { get; } = DiffExport.TypeLabel(item.Type);

    public string ChangeText { get; } = item.Type == EntryType.Symlink && item.Kind == DiffKind.Modified
        ? $"{item.A?.LinkTarget} → {item.B?.LinkTarget}"
        : DiffExport.AspectsLabel(item.Aspects);

    public string SizeText { get; } = item.Type != EntryType.File ? ""
        : item.A != null && item.B != null && item.A.Length != item.B.Length
            ? $"{PathUtil.FormatSize(item.A.Length)} → {PathUtil.FormatSize(item.B.Length)}"
            : PathUtil.FormatSize((item.B ?? item.A)!.Length);

    public string ToolTip => PathText;
}

/// <summary>Display model of one line of a text diff.</summary>
public sealed class DiffLineRow(DiffLine line)
{
    public LineKind Kind { get; } = line.Kind;

    public bool IsAdded => Kind == LineKind.Added;

    public bool IsRemoved => Kind == LineKind.Removed;

    public bool IsGap => Kind == LineKind.Gap;

    public string NumberA { get; } = line.NumberA?.ToString(CultureInfo.InvariantCulture) ?? "";

    public string NumberB { get; } = line.NumberB?.ToString(CultureInfo.InvariantCulture) ?? "";

    public string Sign { get; } = line.Kind switch { LineKind.Added => "+", LineKind.Removed => "−", _ => "" };

    public string Text { get; } = line.Kind == LineKind.Gap ? Loc.T("cmp.gap", line.Text) : line.Text.Replace("\t", "    ");
}

public static class DiffDetails
{
    /// <summary>Label, value in A, value in B – only the properties that exist on at least one side.</summary>
    public static List<(string Label, string A, string B, bool Differs)> Rows(DiffItem i)
    {
        var rows = new List<(string, string, string, bool)>();
        void Add(string key, Func<DiffSide, string> get)
        {
            var a = i.A == null ? "—" : get(i.A);
            var b = i.B == null ? "—" : get(i.B);
            if (a.Length == 0 && b.Length == 0)
            {
                return;
            }

            rows.Add((Loc.T(key), a, b, i.A != null && i.B != null && a != b));
        }

        string Time(DiffSide s) => s.ModifiedUtc is { } t
            ? DateTime.SpecifyKind(t, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : "";

        Add("diff.cType", s => DiffExport.TypeLabel(s.Type));
        Add("diff.cSize", s => s.Type == EntryType.File ? s.Length.ToString("N0", CultureInfo.CurrentCulture) + " B" : "");
        Add("diff.cTime", Time);
        Add("diff.cMode", s => s.Mode);
        Add("diff.cOwner", s => s.Owner);
        Add("diff.cTarget", s => s.LinkTarget ?? "");
        Add("SHA-256", s => s.Sha256 ?? "");
        return rows;
    }
}
