using System.Globalization;
using System.Text;
using System.Text.Json;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Core.Diff;

/// <summary>Writes a <see cref="DiffResult"/> as JSON (stable English schema) or CSV (localised, for spreadsheets).</summary>
public static class DiffExport
{
    public static string KindLabel(DiffKind k) => Loc.T(k switch
    {
        DiffKind.Added => "diff.added",
        DiffKind.Removed => "diff.removed",
        DiffKind.Modified => "diff.modified",
        _ => "diff.metadata",
    });

    public static string TypeLabel(EntryType t) => Loc.T(t switch
    {
        EntryType.Directory => "diff.tDir",
        EntryType.Symlink => "diff.tLink",
        EntryType.Special => "diff.tSpecial",
        _ => "diff.tFile",
    });

    /// <summary>Localised, comma separated list, e.g. "Inhalt, Größe, Rechte".</summary>
    public static string AspectsLabel(DiffAspects a)
    {
        var parts = new List<string>();
        void Add(DiffAspects flag, string key)
        {
            if (a.HasFlag(flag))
            {
                parts.Add(Loc.T(key));
            }
        }

        Add(DiffAspects.Type, "diff.aType");
        Add(DiffAspects.Content, "diff.aContent");
        Add(DiffAspects.Size, "diff.aSize");
        Add(DiffAspects.LinkTarget, "diff.aLink");
        Add(DiffAspects.Time, "diff.aTime");
        Add(DiffAspects.Permissions, "diff.aPerm");
        Add(DiffAspects.Owner, "diff.aOwner");
        return string.Join(", ", parts);
    }

    public static void WriteJson(DiffResult r, Stream output)
    {
        using var w = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true });
        w.WriteStartObject();
        w.WriteString("tool", "VirtualDisk Inspector " + AppInfo.Version);
        w.WriteString("started", r.StartedUtc);
        w.WriteNumber("durationSeconds", Math.Round(r.Duration.TotalSeconds, 1));
        w.WriteString("mode", r.Mode == DiffMode.Thorough ? "thorough" : "quick");
        w.WriteStartObject("a");
        w.WriteString("image", r.ImageA);
        w.WriteString("volume", r.VolumeA);
        w.WriteNumber("entries", r.EntriesA);
        w.WriteEndObject();
        w.WriteStartObject("b");
        w.WriteString("image", r.ImageB);
        w.WriteString("volume", r.VolumeB);
        w.WriteNumber("entries", r.EntriesB);
        w.WriteEndObject();
        w.WriteStartArray("ignore");
        foreach (var p in r.Ignore)
        {
            w.WriteStringValue(p);
        }

        w.WriteEndArray();
        w.WriteStartObject("summary");
        w.WriteNumber("added", r.Count(DiffKind.Added));
        w.WriteNumber("removed", r.Count(DiffKind.Removed));
        w.WriteNumber("modified", r.Count(DiffKind.Modified));
        w.WriteNumber("metadataChanged", r.Count(DiffKind.MetadataChanged));
        w.WriteNumber("unchanged", r.Unchanged);
        w.WriteNumber("bytesHashed", r.BytesHashed);
        w.WriteNumber("errors", r.Errors.Count);
        w.WriteEndObject();
        w.WriteStartArray("changes");
        foreach (var i in r.Items)
        {
            w.WriteStartObject();
            w.WriteString("path", i.Path);
            w.WriteString("status", i.Kind switch
            {
                DiffKind.Added => "added",
                DiffKind.Removed => "removed",
                DiffKind.Modified => "modified",
                _ => "metadata",
            });
            w.WriteString("type", i.Type.ToString().ToLowerInvariant());
            if (i.Aspects != DiffAspects.None)
            {
                w.WriteStartArray("changed");
                foreach (var f in Enum.GetValues<DiffAspects>().Where(f => f != DiffAspects.None && i.Aspects.HasFlag(f)))
                {
                    w.WriteStringValue(JsonNamingPolicy.CamelCase.ConvertName(f.ToString()));
                }

                w.WriteEndArray();
            }

            WriteSide(w, "a", i.A);
            WriteSide(w, "b", i.B);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteStartArray("errors");
        foreach (var (path, msg) in r.Errors)
        {
            w.WriteStartObject();
            w.WriteString("path", path);
            w.WriteString("message", msg);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteEndObject();
    }

    private static void WriteSide(Utf8JsonWriter w, string name, DiffSide? s)
    {
        if (s == null)
        {
            return;
        }

        w.WriteStartObject(name);
        if (s.Type == EntryType.File)
        {
            w.WriteNumber("size", s.Length);
        }

        if (s.ModifiedUtc is { } t)
        {
            w.WriteString("modified", DateTime.SpecifyKind(t, DateTimeKind.Utc));
        }

        if (s.Mode.Length > 0)
        {
            w.WriteString("mode", s.Mode);
        }

        if (s.Owner.Length > 0)
        {
            w.WriteString("owner", s.Owner);
        }

        if (s.LinkTarget != null)
        {
            w.WriteString("target", s.LinkTarget);
        }

        if (s.Sha256 != null)
        {
            w.WriteString("sha256", s.Sha256);
        }

        w.WriteEndObject();
    }

    /// <summary>CSV with the list separator of the current culture (what spreadsheet programs expect), UTF-8 with BOM.</summary>
    public static void WriteCsv(DiffResult r, Stream output)
    {
        var sep = CultureInfo.CurrentCulture.TextInfo.ListSeparator;
        if (sep.Length != 1)
        {
            sep = ",";
        }

        using var w = new StreamWriter(output, new UTF8Encoding(true), leaveOpen: true);
        string Q(string? v) => v == null ? "" : v.Contains(sep) || v.Contains('"') || v.Contains('\n') ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
        void Row(params string?[] cells) => w.WriteLine(string.Join(sep, cells.Select(Q)));
        string T(DateTime? t) => t is { } x ? DateTime.SpecifyKind(x, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : "";
        string S(DiffSide? s) => s?.Type == EntryType.File ? s.Length.ToString(CultureInfo.InvariantCulture) : "";

        Row(Loc.T("diff.cStatus"), Loc.T("diff.cPath"), Loc.T("diff.cType"), Loc.T("diff.cChanged"),
            Loc.T("diff.cSize") + " A", Loc.T("diff.cSize") + " B", Loc.T("diff.cTime") + " A", Loc.T("diff.cTime") + " B",
            Loc.T("diff.cMode") + " A", Loc.T("diff.cMode") + " B", Loc.T("diff.cOwner") + " A", Loc.T("diff.cOwner") + " B",
            Loc.T("diff.cTarget") + " A", Loc.T("diff.cTarget") + " B", "SHA-256 A", "SHA-256 B");
        foreach (var i in r.Items)
        {
            Row(KindLabel(i.Kind), i.Path, TypeLabel(i.Type), AspectsLabel(i.Aspects),
                S(i.A), S(i.B), T(i.A?.ModifiedUtc), T(i.B?.ModifiedUtc),
                i.A?.Mode, i.B?.Mode, i.A?.Owner, i.B?.Owner, i.A?.LinkTarget, i.B?.LinkTarget, i.A?.Sha256, i.B?.Sha256);
        }
    }
}
