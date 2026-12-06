using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Core.Diff;

/// <summary>Human-readable reports of a comparison: self-contained HTML and PDF (in the current UI language).</summary>
public static class DiffReport
{
    /// <summary>Maximum number of changes listed in the PDF (the HTML, CSV and JSON exports always contain all).</summary>
    public const int PdfRowLimit = 20000;

    private const string Font = "DejaVu Sans";
    private const string MonoFont = "DejaVu Sans Mono";

    private static readonly object FontLock = new();

    // ---------------------------------------------------------------- shared helpers

    private static string Now() => DateTime.Now.ToString("g", CultureInfo.CurrentCulture);

    private static string FileInfoText(string path)
    {
        try
        {
            var fi = new FileInfo(path);
            return $"{PathUtil.FormatSize(fi.Length)} · {fi.LastWriteTime.ToString("g", CultureInfo.CurrentCulture)}";
        }
        catch
        {
            return "";
        }
    }

    private static string ModeText(DiffResult r) => Loc.T(r.Mode == DiffMode.Thorough ? "diff.thorough" : "diff.quick");

    /// <summary>Changes per folder (first two levels, e.g. <c>/etc</c>, <c>/var/log</c>), most changes first.</summary>
    public static List<(string Folder, int Added, int Removed, int Modified, int Metadata)> TopFolders(DiffResult r, int count = 10)
    {
        static string Folder(string path)
        {
            var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var depth = Math.Min(2, parts.Length - 1);
            return depth <= 0 ? "/" : "/" + string.Join('/', parts.Take(depth));
        }

        return r.Items
            .GroupBy(i => Folder(i.Path))
            .Select(g => (g.Key,
                g.Count(i => i.Kind == DiffKind.Added),
                g.Count(i => i.Kind == DiffKind.Removed),
                g.Count(i => i.Kind == DiffKind.Modified),
                g.Count(i => i.Kind == DiffKind.MetadataChanged)))
            .OrderByDescending(f => f.Item2 + f.Item3 + f.Item4 + f.Item5)
            .ThenBy(f => f.Key, StringComparer.Ordinal)
            .Take(count)
            .ToList();
    }

    private static string ChangeText(DiffItem i) => i.Type == EntryType.Symlink && i.Kind == DiffKind.Modified
        ? $"{i.A?.LinkTarget} → {i.B?.LinkTarget}"
        : i.Type == EntryType.Symlink ? "→ " + (i.B ?? i.A)!.LinkTarget
        : DiffExport.AspectsLabel(i.Aspects);

    private static string SizeText(DiffItem i) => new DiffRow(i).SizeText;

    // ---------------------------------------------------------------- HTML

    public static void WriteHtml(DiffResult r, Stream output)
    {
        static string H(string? s) => WebUtility.HtmlEncode(s ?? "");
        var sb = new StringBuilder();
        var title = Loc.T("drep.title");
        sb.Append($$"""
            <!DOCTYPE html>
            <html lang="{{Loc.Language}}">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>{{H(title)}} – {{H(Path.GetFileName(r.ImageA))}} / {{H(Path.GetFileName(r.ImageB))}}</title>
            <style>
            :root { --bg:#fff; --fg:#1f2328; --muted:#6b7280; --line:#e3e5e8; --pane:#f7f8fa; --add:#2e7d32; --del:#c62828; --mod:#b7791f; --meta:#1565c0; --addbg:#e6f4ea; --delbg:#fce8e8; }
            @media (prefers-color-scheme: dark) { :root { --bg:#1e1f22; --fg:#e6e6e6; --muted:#9aa0a6; --line:#3a3d43; --pane:#26282c; --add:#66bb6a; --del:#ff7b7b; --mod:#e0a458; --meta:#6ea8fe; --addbg:#1f3a27; --delbg:#4a2323; } }
            * { box-sizing: border-box; }
            body { margin:0; background:var(--bg); color:var(--fg); font:14px/1.45 system-ui, -apple-system, "Segoe UI", Roboto, "Noto Sans", sans-serif; }
            main { max-width:1200px; margin:0 auto; padding:24px 16px 48px; }
            h1 { font-size:24px; margin:0 0 4px; } h2 { font-size:17px; margin:28px 0 10px; }
            .muted { color:var(--muted); }
            table { border-collapse:collapse; width:100%; }
            th, td { text-align:left; padding:6px 8px; border-bottom:1px solid var(--line); vertical-align:top; }
            th { font-weight:600; color:var(--muted); }
            .meta td:first-child { color:var(--muted); width:220px; }
            .cards { display:flex; flex-wrap:wrap; gap:10px; }
            .card { flex:1 1 150px; background:var(--pane); border:1px solid var(--line); border-radius:8px; padding:10px 14px; }
            .card b { display:block; font-size:22px; }
            .added { color:var(--add); } .removed { color:var(--del); } .modified { color:var(--mod); } .metadata { color:var(--meta); }
            .num { text-align:right; font-variant-numeric:tabular-nums; }
            .path { word-break:break-all; }
            .hash { font:11px ui-monospace, "Cascadia Mono", Consolas, monospace; color:var(--muted); word-break:break-all; }
            .tools { display:flex; flex-wrap:wrap; gap:8px; margin-bottom:10px; }
            .tools button { border:1px solid var(--line); background:var(--pane); color:var(--fg); border-radius:6px; padding:4px 12px; cursor:pointer; font:inherit; }
            .tools button.on { border-color:var(--meta); }
            .tools input { flex:1 1 220px; border:1px solid var(--line); background:var(--bg); color:var(--fg); border-radius:6px; padding:5px 10px; font:inherit; }
            .scroll { overflow-x:auto; }
            footer { margin-top:32px; color:var(--muted); font-size:12px; }
            </style>
            </head>
            <body><main>
            <h1>{{H(title)}}</h1>
            <div class="muted">{{H(Loc.T("drep.created", Now(), AppInfo.Version))}}</div>
            <div class="scroll"><table class="meta" style="margin-top:16px">
            """);
        void MetaRow(string label, string a, string b) =>
            sb.Append($"<tr><td>{H(label)}</td><td class=\"path\">{H(a)}</td><td class=\"path\">{H(b)}</td></tr>\n");
        sb.Append($"<tr><th></th><th>{H(Loc.T("cmp.sideA"))}</th><th>{H(Loc.T("cmp.sideB"))}</th></tr>\n");
        MetaRow(Loc.T("drep.image"), r.ImageA, r.ImageB);
        MetaRow(Loc.T("drep.fileInfo"), FileInfoText(r.ImageA), FileInfoText(r.ImageB));
        MetaRow(Loc.T("drep.volume"), r.VolumeA, r.VolumeB);
        MetaRow(Loc.T("drep.entries"), r.EntriesA.ToString("N0", CultureInfo.CurrentCulture), r.EntriesB.ToString("N0", CultureInfo.CurrentCulture));
        sb.Append("</table></div>\n<table class=\"meta\" style=\"margin-top:8px\">\n");
        void Meta2(string label, string v) => sb.Append($"<tr><td>{H(label)}</td><td>{H(v)}</td></tr>\n");
        Meta2(Loc.T("drep.method"), ModeText(r));
        Meta2(Loc.T("drep.duration"), DiffText.FormatDuration(r.Duration));
        if (r.Mode == DiffMode.Thorough)
        {
            Meta2(Loc.T("drep.hashed"), PathUtil.FormatSize(r.BytesHashed));
        }

        Meta2(Loc.T("drep.ignore"), r.Ignore.Count == 0 ? Loc.T("drep.none") : string.Join("  ", r.Ignore));
        sb.Append($"</table>\n<p class=\"muted\">{H(Loc.T(r.Mode == DiffMode.Thorough ? "drep.thoroughNote" : "drep.quickNote"))} {H(Loc.T("drep.legend"))}</p>\n");

        sb.Append($"<h2>{H(Loc.T("drep.summary"))}</h2>\n<div class=\"cards\">\n");
        void Card(string cls, string label, long n) =>
            sb.Append($"<div class=\"card\"><b class=\"{cls}\">{n.ToString("N0", CultureInfo.CurrentCulture)}</b>{H(label)}</div>\n");
        Card("added", DiffExport.KindLabel(DiffKind.Added), r.Count(DiffKind.Added));
        Card("removed", DiffExport.KindLabel(DiffKind.Removed), r.Count(DiffKind.Removed));
        Card("modified", DiffExport.KindLabel(DiffKind.Modified), r.Count(DiffKind.Modified));
        Card("metadata", DiffExport.KindLabel(DiffKind.MetadataChanged), r.Count(DiffKind.MetadataChanged));
        Card("", Loc.T("diff.unchanged"), r.Unchanged);
        sb.Append("</div>\n");

        var top = TopFolders(r);
        if (top.Count > 0)
        {
            sb.Append($"<h2>{H(Loc.T("drep.topDirs"))}</h2>\n<div class=\"scroll\"><table>\n<tr><th>{H(Loc.T("drep.folder"))}</th>"
                + $"<th class=\"num\">{H(DiffExport.KindLabel(DiffKind.Added))}</th><th class=\"num\">{H(DiffExport.KindLabel(DiffKind.Removed))}</th>"
                + $"<th class=\"num\">{H(DiffExport.KindLabel(DiffKind.Modified))}</th><th class=\"num\">{H(DiffExport.KindLabel(DiffKind.MetadataChanged))}</th></tr>\n");
            foreach (var (folder, ad, rm, md, mt) in top)
            {
                sb.Append($"<tr><td class=\"path\">{H(folder)}</td><td class=\"num added\">{ad:N0}</td><td class=\"num removed\">{rm:N0}</td><td class=\"num modified\">{md:N0}</td><td class=\"num metadata\">{mt:N0}</td></tr>\n");
            }

            sb.Append("</table></div>\n");
        }

        sb.Append($"<h2>{H(Loc.T("drep.changes"))}</h2>\n<div class=\"tools\">"
            + $"<button class=\"on\" data-k=\"\">{H(Loc.T("drep.all"))}</button>"
            + $"<button data-k=\"added\">{H(DiffExport.KindLabel(DiffKind.Added))}</button>"
            + $"<button data-k=\"removed\">{H(DiffExport.KindLabel(DiffKind.Removed))}</button>"
            + $"<button data-k=\"modified\">{H(DiffExport.KindLabel(DiffKind.Modified))}</button>"
            + $"<button data-k=\"metadata\">{H(DiffExport.KindLabel(DiffKind.MetadataChanged))}</button>"
            + $"<input id=\"q\" type=\"search\" placeholder=\"{H(Loc.T("cmp.filter"))}\"></div>\n");
        sb.Append($"<div class=\"scroll\"><table id=\"changes\">\n<tr><th>{H(Loc.T("diff.cStatus"))}</th><th>{H(Loc.T("diff.cPath"))}</th>"
            + $"<th>{H(Loc.T("diff.cChanged"))}</th><th>{H(Loc.T("diff.cSize"))}</th></tr>\n");
        foreach (var i in r.Items)
        {
            var cls = i.Kind switch { DiffKind.Added => "added", DiffKind.Removed => "removed", DiffKind.Modified => "modified", _ => "metadata" };
            sb.Append($"<tr data-k=\"{cls}\"><td class=\"{cls}\">{H(DiffExport.KindLabel(i.Kind))}</td><td class=\"path\">{H(i.Path + (i.IsDirectory ? "/" : ""))}");
            if (i.A?.Sha256 != null || i.B?.Sha256 != null)
            {
                if (i.A?.Sha256 != null)
                {
                    sb.Append($"<div class=\"hash\">A {i.A.Sha256}</div>");
                }

                if (i.B?.Sha256 != null && i.B.Sha256 != i.A?.Sha256)
                {
                    sb.Append($"<div class=\"hash\">B {i.B.Sha256}</div>");
                }
            }

            sb.Append($"</td><td>{H(ChangeText(i))}</td><td>{H(SizeText(i))}</td></tr>\n");
        }

        sb.Append("</table></div>\n");
        if (r.Errors.Count > 0)
        {
            sb.Append($"<h2>{H(Loc.T("drep.errors"))}</h2>\n<div class=\"scroll\"><table>\n");
            foreach (var (path, msg) in r.Errors)
            {
                sb.Append($"<tr><td class=\"path\">{H(path)}</td><td>{H(msg)}</td></tr>\n");
            }

            sb.Append("</table></div>\n");
        }

        sb.Append($$"""
            <footer>VirtualDisk Inspector {{H(AppInfo.Version)}} · NIXschool.com</footer>
            </main>
            <script>
            (function () {
              var kind = "", rows = document.querySelectorAll("#changes tr[data-k]"), q = document.getElementById("q");
              function apply() {
                var t = q.value.toLowerCase();
                rows.forEach(function (r) {
                  var ok = (!kind || r.getAttribute("data-k") === kind) && (!t || r.cells[1].textContent.toLowerCase().indexOf(t) >= 0);
                  r.style.display = ok ? "" : "none";
                });
              }
              document.querySelectorAll(".tools button").forEach(function (b) {
                b.addEventListener("click", function () {
                  document.querySelectorAll(".tools button").forEach(function (x) { x.classList.remove("on"); });
                  b.classList.add("on"); kind = b.getAttribute("data-k"); apply();
                });
              });
              q.addEventListener("input", apply);
            })();
            </script>
            </body>
            </html>
            """);
        using var w = new StreamWriter(output, new UTF8Encoding(false), leaveOpen: true);
        w.Write(sb.ToString());
    }

    // ---------------------------------------------------------------- PDF

    public static void WritePdf(DiffResult r, Stream output)
    {
        EnsureFonts();
        var doc = new Document();
        doc.Info.Title = Loc.T("drep.title");
        doc.Info.Author = "VirtualDisk Inspector " + AppInfo.Version;
        var normal = doc.Styles[StyleNames.Normal]!;
        normal.Font.Name = Font;
        normal.Font.Size = 8.5;
        var h1 = doc.Styles[StyleNames.Heading1]!;
        h1.Font.Size = 18;
        h1.Font.Bold = true;
        h1.ParagraphFormat.SpaceAfter = Unit.FromPoint(2);
        var h2 = doc.Styles[StyleNames.Heading2]!;
        h2.Font.Size = 12;
        h2.Font.Bold = true;
        h2.ParagraphFormat.SpaceBefore = Unit.FromPoint(14);
        h2.ParagraphFormat.SpaceAfter = Unit.FromPoint(6);
        h2.ParagraphFormat.KeepWithNext = true;

        var section = doc.AddSection();
        var ps = section.PageSetup;
        ps.PageFormat = PageFormat.A4;
        ps.TopMargin = ps.BottomMargin = Unit.FromCentimeter(1.7);
        ps.LeftMargin = ps.RightMargin = Unit.FromCentimeter(1.6);
        var width = Unit.FromCentimeter(21 - 3.2);

        // Footer: "VirtualDisk Inspector x.y · Page n of m"
        var footer = section.Footers.Primary.AddParagraph();
        footer.Format.Font.Size = 7;
        footer.Format.Font.Color = Colors.Gray;
        footer.AddText($"VirtualDisk Inspector {AppInfo.Version} · {Path.GetFileName(r.ImageA)} / {Path.GetFileName(r.ImageB)} · ");
        var pageText = Loc.T("drep.page");
        var p0 = pageText.IndexOf("{0}", StringComparison.Ordinal);
        var p1 = pageText.IndexOf("{1}", StringComparison.Ordinal);
        if (p0 >= 0 && p1 > p0)
        {
            footer.AddText(pageText[..p0]);
            footer.AddPageField();
            footer.AddText(pageText[(p0 + 3)..p1]);
            footer.AddNumPagesField();
            footer.AddText(pageText[(p1 + 3)..]);
        }

        section.AddParagraph(Loc.T("drep.title"), StyleNames.Heading1);
        var sub = section.AddParagraph(Loc.T("drep.created", Now(), AppInfo.Version));
        sub.Format.Font.Color = Colors.Gray;
        sub.Format.SpaceAfter = Unit.FromPoint(10);

        // Images and volumes
        var meta = NewTable(section, [width * 0.22, width * 0.39, width * 0.39]);
        var head = meta.AddRow();
        head.Cells[1].AddParagraph(Loc.T("cmp.sideA")).Format.Font.Bold = true;
        head.Cells[2].AddParagraph(Loc.T("cmp.sideB")).Format.Font.Bold = true;
        void MetaRow(string label, string a, string b)
        {
            var row = meta.AddRow();
            Muted(row.Cells[0].AddParagraph(label));
            row.Cells[1].AddParagraph(Breakable(a));
            row.Cells[2].AddParagraph(Breakable(b));
        }

        MetaRow(Loc.T("drep.image"), r.ImageA, r.ImageB);
        MetaRow(Loc.T("drep.fileInfo"), FileInfoText(r.ImageA), FileInfoText(r.ImageB));
        MetaRow(Loc.T("drep.volume"), r.VolumeA, r.VolumeB);
        MetaRow(Loc.T("drep.entries"), r.EntriesA.ToString("N0", CultureInfo.CurrentCulture), r.EntriesB.ToString("N0", CultureInfo.CurrentCulture));

        var info = NewTable(section, [width * 0.22, width * 0.78]);
        info.Format.SpaceBefore = Unit.FromPoint(4);
        void InfoRow(string label, string v)
        {
            var row = info.AddRow();
            Muted(row.Cells[0].AddParagraph(label));
            row.Cells[1].AddParagraph(Breakable(v));
        }

        InfoRow(Loc.T("drep.method"), ModeText(r));
        InfoRow(Loc.T("drep.duration"), DiffText.FormatDuration(r.Duration));
        if (r.Mode == DiffMode.Thorough)
        {
            InfoRow(Loc.T("drep.hashed"), PathUtil.FormatSize(r.BytesHashed));
        }

        InfoRow(Loc.T("drep.ignore"), r.Ignore.Count == 0 ? Loc.T("drep.none") : string.Join("   ", r.Ignore));
        var note = section.AddParagraph(Loc.T(r.Mode == DiffMode.Thorough ? "drep.thoroughNote" : "drep.quickNote") + " " + Loc.T("drep.legend"));
        note.Format.SpaceBefore = Unit.FromPoint(6);
        Muted(note);

        // Summary
        section.AddParagraph(Loc.T("drep.summary"), StyleNames.Heading2);
        var sum = NewTable(section, [width * 0.2, width * 0.2, width * 0.2, width * 0.2, width * 0.2]);
        var labels = sum.AddRow();
        var values = sum.AddRow();
        var kinds = new (string Label, long Count, Color Color)[]
        {
            (DiffExport.KindLabel(DiffKind.Added), r.Count(DiffKind.Added), AddColor),
            (DiffExport.KindLabel(DiffKind.Removed), r.Count(DiffKind.Removed), DelColor),
            (DiffExport.KindLabel(DiffKind.Modified), r.Count(DiffKind.Modified), ModColor),
            (DiffExport.KindLabel(DiffKind.MetadataChanged), r.Count(DiffKind.MetadataChanged), MetaColor),
            (Loc.T("diff.unchanged"), r.Unchanged, Colors.Gray),
        };
        for (var k = 0; k < kinds.Length; k++)
        {
            var v = values.Cells[k].AddParagraph(kinds[k].Count.ToString("N0", CultureInfo.CurrentCulture));
            v.Format.Font.Size = 16;
            v.Format.Font.Bold = true;
            v.Format.Font.Color = kinds[k].Color;
            Muted(labels.Cells[k].AddParagraph(kinds[k].Label));
        }

        sum.Rows[0].Borders.Bottom.Visible = false;

        // Top folders
        var top = TopFolders(r);
        if (top.Count > 0)
        {
            section.AddParagraph(Loc.T("drep.topDirs"), StyleNames.Heading2);
            var t = NewTable(section, [width * 0.44, width * 0.14, width * 0.14, width * 0.14, width * 0.14]);
            var hr = t.AddRow();
            hr.HeadingFormat = true;
            Muted(hr.Cells[0].AddParagraph(Loc.T("drep.folder")));
            for (var k = 0; k < 4; k++)
            {
                var hp = hr.Cells[k + 1].AddParagraph(kinds[k].Label);
                hp.Format.Alignment = ParagraphAlignment.Right;
                Muted(hp);
            }

            foreach (var (folder, ad, rm, md, mt) in top)
            {
                var row = t.AddRow();
                row.Cells[0].AddParagraph(Breakable(folder));
                int[] n = [ad, rm, md, mt];
                for (var k = 0; k < 4; k++)
                {
                    var p = row.Cells[k + 1].AddParagraph(n[k].ToString("N0", CultureInfo.CurrentCulture));
                    p.Format.Alignment = ParagraphAlignment.Right;
                    p.Format.Font.Color = kinds[k].Color;
                }
            }
        }

        // All changes
        section.AddParagraph(Loc.T("drep.changes"), StyleNames.Heading2);
        if (r.Items.Count > PdfRowLimit)
        {
            Muted(section.AddParagraph(Loc.T("drep.truncated", PdfRowLimit))).Format.SpaceAfter = Unit.FromPoint(4);
        }

        var ct = NewTable(section, [width * 0.19, width * 0.48, width * 0.18, width * 0.15]);
        var ch = ct.AddRow();
        ch.HeadingFormat = true;
        Muted(ch.Cells[0].AddParagraph(Loc.T("diff.cStatus")));
        Muted(ch.Cells[1].AddParagraph(Loc.T("diff.cPath")));
        Muted(ch.Cells[2].AddParagraph(Loc.T("diff.cChanged")));
        Muted(ch.Cells[3].AddParagraph(Loc.T("diff.cSize")));
        foreach (var i in r.Items.Take(PdfRowLimit))
        {
            var row = ct.AddRow();
            var st = row.Cells[0].AddParagraph(DiffExport.KindLabel(i.Kind));
            st.Format.Font.Color = i.Kind switch
            {
                DiffKind.Added => AddColor,
                DiffKind.Removed => DelColor,
                DiffKind.Modified => ModColor,
                _ => MetaColor,
            };
            st.Format.Font.Bold = true;
            row.Cells[1].AddParagraph(Breakable(i.Path + (i.IsDirectory ? "/" : "")));
            foreach (var (side, hash) in new[] { ("A", i.A?.Sha256), ("B", i.B?.Sha256 != i.A?.Sha256 ? i.B?.Sha256 : null) })
            {
                if (hash != null)
                {
                    var hp = row.Cells[1].AddParagraph($"{side} {hash}");
                    hp.Format.Font.Name = MonoFont;
                    hp.Format.Font.Size = 5.5;
                    hp.Format.Font.Color = Colors.Gray;
                }
            }

            row.Cells[2].AddParagraph(Breakable(ChangeText(i)));
            row.Cells[3].AddParagraph(SizeText(i));
        }

        if (r.Errors.Count > 0)
        {
            section.AddParagraph(Loc.T("drep.errors"), StyleNames.Heading2);
            var et = NewTable(section, [width * 0.5, width * 0.5]);
            foreach (var (path, msg) in r.Errors.Take(PdfRowLimit))
            {
                var row = et.AddRow();
                row.Cells[0].AddParagraph(Breakable(path));
                row.Cells[1].AddParagraph(Breakable(msg));
            }
        }

        AddGlyphPrimer(section);
        var renderer = new PdfDocumentRenderer { Document = doc };
        renderer.RenderDocument();
        renderer.PdfDocument.Save(output, false);
    }

    /// <summary>
    /// PDFsharp's font subsetting omits the components of composite glyphs (e.g. DejaVu "Ό" = Omicron + tonos), so such
    /// letters lose their base glyph unless it is used elsewhere. An invisible paragraph with all base letters and accents
    /// in both weights makes sure every component is part of the embedded subset.
    /// </summary>
    private static void AddGlyphPrimer(Section section)
    {
        const string primer = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyzıȷ ΑΒΓΔΕΖΗΘΙΚΛΜΝΞΟΠΡΣΤΥΦΧΨΩαβγδεζηθικλμνξοπρστυφχψω "
            + "`´¨^~¸˘ˇ˙˚˛˝¯΄΅ \u0300\u0301\u0302\u0303\u0304\u0306\u0307\u0308\u030A\u030B\u030C\u0327\u0328\u0342\u0344";
        var p = section.AddParagraph();
        p.Format.Font.Size = 1;
        p.Format.Font.Color = Colors.White;
        p.AddText(primer);
        p.AddFormattedText(primer, TextFormat.Bold);
    }

    private static readonly Color AddColor = new(0x2E, 0x7D, 0x32);
    private static readonly Color DelColor = new(0xC6, 0x28, 0x28);
    private static readonly Color ModColor = new(0xB7, 0x79, 0x1F);
    private static readonly Color MetaColor = new(0x15, 0x65, 0xC0);
    private static readonly Color LineColor = new(0xE3, 0xE5, 0xE8);

    private static Paragraph Muted(Paragraph p)
    {
        p.Format.Font.Color = Colors.Gray;
        return p;
    }

    private static Table NewTable(Section section, Unit[] widths)
    {
        var t = section.AddTable();
        t.Borders.Bottom.Color = LineColor;
        t.Borders.Bottom.Width = 0.5;
        t.TopPadding = t.BottomPadding = Unit.FromPoint(2.5);
        t.LeftPadding = Unit.FromPoint(2);
        t.RightPadding = Unit.FromPoint(4);
        foreach (var w in widths)
        {
            t.AddColumn(w);
        }

        return t;
    }

    /// <summary>MigraDoc only wraps at spaces: allow line breaks after path separators in long paths.</summary>
    private static string Breakable(string s) => s.Replace("/", "/​").Replace("\\", "\\​");

    // ---------------------------------------------------------------- fonts

    private static void EnsureFonts()
    {
        lock (FontLock)
        {
            if (GlobalFontSettings.FontResolver is not EmbeddedFontResolver)
            {
                GlobalFontSettings.FontResolver = new EmbeddedFontResolver();
            }
        }
    }

    /// <summary>Serves the embedded DejaVu fonts for every requested family (no system fonts needed, also on Linux).</summary>
    private sealed class EmbeddedFontResolver : IFontResolver
    {
        public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
            familyName.Contains("Mono", StringComparison.OrdinalIgnoreCase) ? new FontResolverInfo("DejaVuSansMono")
            : isBold ? new FontResolverInfo("DejaVuSans-Bold")
            : new FontResolverInfo("DejaVuSans", false, isItalic);

        public byte[]? GetFont(string faceName)
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Fonts.{faceName}.ttf");
            if (s == null)
            {
                return null;
            }

            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }
    }
}
