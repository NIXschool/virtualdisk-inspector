using System.Globalization;
using System.IO.Compression;
using System.Text;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Core.Archives;

public enum PackFormat
{
    TarGz,
    TarZst,
    Tar,
    Zip,
}

/// <summary>
/// Saves files and folders of a volume directly as one archive file ("extract as .tar.gz"). TAR keeps Unix permissions,
/// owners (with names), modification times and symbolic links as links; it is written here (ustar + PAX records for long
/// or non-ASCII names) so that nothing is lost. ZIP is meant for Windows recipients.
/// </summary>
public static class ArchiveWriter
{
    public static string Extension(PackFormat f) => f switch
    {
        PackFormat.TarGz => ".tar.gz",
        PackFormat.TarZst => ".tar.zst",
        PackFormat.Tar => ".tar",
        _ => ".zip",
    };

    public static PackFormat FromFileName(string path)
    {
        var p = path.ToLowerInvariant();
        return p.EndsWith(".zip", StringComparison.Ordinal) ? PackFormat.Zip
            : p.EndsWith(".tar.zst", StringComparison.Ordinal) || p.EndsWith(".tzst", StringComparison.Ordinal) ? PackFormat.TarZst
            : p.EndsWith(".tar", StringComparison.Ordinal) ? PackFormat.Tar
            : PackFormat.TarGz;
    }

    /// <param name="Owner">For symlinks: the containing folder (DiscUtils only reports the metadata of the link target).</param>
    private sealed record Item(FsEntry Entry, string ArchiveName, FsEntry? Owner = null);

    public static ExtractResult Pack(VolumeNode volume, IEnumerable<FsEntry> items, string targetFile, PackFormat format, bool fullPath,
        IProgress<ExtractProgress>? progress = null, CancellationToken ct = default)
    {
        var started = DateTime.UtcNow;
        var result = new ExtractResult();

        // 1. collect (links are stored as links and never followed)
        var list = new List<Item>();
        foreach (var e in items)
        {
            var name = fullPath ? e.UnixPath.TrimStart('/') : e.Name;
            FsEntry? parent = null;
            try
            {
                parent = volume.Stat(PathUtil.GetParent(e.Path));
            }
            catch
            {
                // root or unreadable
            }

            Collect(volume, e, name, list, result, 0, ct, parent);
            progress?.Report(new ExtractProgress(ExtractPhase.Analyze, null, 0, list.Count, 0, list.Sum(i => i.Entry.Length)));
        }

        var files = list.Count(i => IsFile(i.Entry));
        var total = list.Where(i => IsFile(i.Entry)).Sum(i => i.Entry.Length);
        progress?.Report(new ExtractProgress(ExtractPhase.Analyze, null, 0, files, 0, total));

        // 2. write into a temporary file next to the target, rename at the end
        var temp = targetFile + ".partial";
        try
        {
            using (var fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
            {
                if (format == PackFormat.Zip)
                {
                    WriteZip(volume, list, fs, result, files, total, progress, ct);
                }
                else
                {
                    Stream output = format switch
                    {
                        PackFormat.TarGz => new GZipStream(fs, CompressionLevel.Optimal, leaveOpen: true),
                        PackFormat.TarZst => new ZstdSharp.CompressionStream(fs, 9, leaveOpen: true),
                        _ => fs,
                    };
                    try
                    {
                        WriteTar(volume, list, output, result, files, total, progress, ct);
                    }
                    finally
                    {
                        if (output != fs)
                        {
                            output.Dispose();
                        }
                    }
                }
            }

            File.Move(temp, targetFile, overwrite: true);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }

        result.Duration = DateTime.UtcNow - started;
        progress?.Report(new ExtractProgress(ExtractPhase.Done, null, result.Files, files, result.Bytes, total));
        return result;
    }

    private static bool IsFile(FsEntry e) => !e.IsDirectory && e.LinkTarget == null && !e.IsSpecial && e.Error == null;

    private static void Collect(VolumeNode vol, FsEntry e, string name, List<Item> list, ExtractResult result, int depth, CancellationToken ct, FsEntry? parent)
    {
        ct.ThrowIfCancellationRequested();
        if (e.LinkTarget != null)
        {
            list.Add(new Item(e, name, parent));
            return;
        }

        if (e.Error != null)
        {
            if (e.IsBrokenLink)
            {
                result.BrokenLinks.Add(e.UnixPath);
            }
            else
            {
                result.Errors.Add((e.UnixPath, e.Error));
            }

            return;
        }

        if (e.IsSpecial)
        {
            result.SkippedSpecial.Add(e.UnixPath);
            return;
        }

        list.Add(new Item(e, name));
        if (e.IsDirectory && depth >= Extractor.MaxDepth)
        {
            result.Errors.Add((e.UnixPath, Loc.T("sec.tooDeep", Extractor.MaxDepth)));
            return;
        }

        if (e.IsDirectory)
        {
            IReadOnlyList<FsEntry> children;
            try
            {
                children = vol.List(e.Path);
            }
            catch (Exception ex)
            {
                result.Errors.Add((e.UnixPath, ex.Message));
                return;
            }

            foreach (var c in children.OrderBy(c => c.Name, StringComparer.Ordinal))
            {
                Collect(vol, c, name.Length == 0 ? c.Name : name + "/" + c.Name, list, result, depth + 1, ct, e);
            }
        }
    }

    // ------------------------------------------------------------------ TAR

    private static void WriteTar(VolumeNode vol, List<Item> items, Stream output, ExtractResult result, int files, long total,
        IProgress<ExtractProgress>? progress, CancellationToken ct)
    {
        var buf = new byte[1 << 20];
        var lastReport = DateTime.UtcNow;
        foreach (var (e, rawName, parent) in items)
        {
            ct.ThrowIfCancellationRequested();
            var name = rawName.Length == 0 ? "." : rawName;
            var isLink = e.LinkTarget != null;
            var isDir = !isLink && e.IsDirectory;
            var size = isDir || isLink ? 0 : e.Length;
            var mode = isLink ? 0x1FF : e.Mode ?? (isDir ? 0x1ED : 0x1A4); // links 0777; 0755 / 0644 without Unix metadata
            var owner = isLink && parent != null ? parent : e;
            var header = new TarHeader
            {
                Name = isDir ? name.TrimEnd('/') + "/" : name,
                Mode = mode & 0xFFF,
                Uid = owner.Uid ?? 0,
                Gid = owner.Gid ?? 0,
                Size = size,
                MTime = e.ModifiedUtc is { } t ? new DateTimeOffset(DateTime.SpecifyKind(t, DateTimeKind.Utc)).ToUnixTimeSeconds() : 0,
                Type = isLink ? '2' : isDir ? '5' : '0',
                LinkName = e.LinkTarget ?? "",
                UName = owner.Owner ?? "",
                GName = owner.Group ?? "",
            };
            header.Write(output);

            if (isDir)
            {
                result.Directories++;
                continue;
            }

            if (isLink)
            {
                continue;
            }

            long written = 0;
            try
            {
                using var s = vol.OpenRead(e.Path);
                int n;
                while (written < size && (n = s.Read(buf, 0, (int)Math.Min(buf.Length, size - written))) > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    output.Write(buf, 0, n);
                    written += n;
                    result.Bytes += n;
                    if ((DateTime.UtcNow - lastReport).TotalMilliseconds > 200)
                    {
                        lastReport = DateTime.UtcNow;
                        progress?.Report(new ExtractProgress(ExtractPhase.Extract, e.UnixPath, result.Files, files, result.Bytes, total));
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                result.Errors.Add((e.UnixPath, ex.Message));
            }

            // the header announced the size: pad a short read with zeros to keep the archive valid
            if (written < size)
            {
                Array.Clear(buf);
                for (var left = size - written; left > 0; left -= Math.Min(left, buf.Length))
                {
                    output.Write(buf, 0, (int)Math.Min(left, buf.Length));
                }
            }

            var pad = (int)((512 - size % 512) % 512);
            output.Write(new byte[pad]);
            result.Files++;
            progress?.Report(new ExtractProgress(ExtractPhase.Extract, e.UnixPath, result.Files, files, result.Bytes, total));
        }

        output.Write(new byte[1024]); // end of archive
    }

    private sealed class TarHeader
    {
        public required string Name { get; init; }

        public int Mode { get; init; }

        public int Uid { get; init; }

        public int Gid { get; init; }

        public long Size { get; init; }

        public long MTime { get; init; }

        public char Type { get; init; }

        public string LinkName { get; init; } = "";

        public string UName { get; init; } = "";

        public string GName { get; init; } = "";

        private static bool FitsAscii(string s, int max) => s.Length <= max && s.All(c => c is >= ' ' and < (char)127);

        public void Write(Stream s)
        {
            // PAX extended header for anything ustar cannot hold exactly
            var pax = new List<(string Key, string Value)>();
            var name = Name;
            var prefix = "";
            if (!FitsAscii(name, 100))
            {
                var split = name.Length <= 255 && name.All(c => c is >= ' ' and < (char)127) ? name.LastIndexOf('/', Math.Min(name.Length - 1, 155)) : -1;
                if (split > 0 && name.Length - split - 1 <= 100)
                {
                    prefix = name[..split];
                    name = name[(split + 1)..];
                }
                else
                {
                    pax.Add(("path", Name));
                    name = Ascii(Name, 100);
                }
            }

            if (!FitsAscii(LinkName, 100))
            {
                pax.Add(("linkpath", LinkName));
            }

            if (Size > 077777777777L)
            {
                pax.Add(("size", Size.ToString(CultureInfo.InvariantCulture)));
            }

            if (!FitsAscii(UName, 32))
            {
                pax.Add(("uname", UName));
            }

            if (!FitsAscii(GName, 32))
            {
                pax.Add(("gname", GName));
            }

            if (pax.Count > 0)
            {
                var body = new StringBuilder();
                foreach (var (k, v) in pax)
                {
                    body.Append(PaxRecord(k, v));
                }

                var data = Encoding.UTF8.GetBytes(body.ToString());
                WriteBlock(s, "PaxHeaders/" + Ascii(PathTail(Name), 80), 0x1A4, 0, 0, data.Length, MTime, 'x', "", "", "", "");
                s.Write(data);
                s.Write(new byte[(512 - data.Length % 512) % 512]);
            }

            WriteBlock(s, name, Mode, Uid, Gid, Size > 077777777777L ? 0 : Size, MTime, Type, Ascii(LinkName, 100), Ascii(UName, 32), Ascii(GName, 32), prefix);
        }

        private static string PathTail(string p)
        {
            var t = p.TrimEnd('/');
            return t[(t.LastIndexOf('/') + 1)..];
        }

        /// <summary>"len key=value\n" where len counts the whole record including its own digits.</summary>
        private static string PaxRecord(string key, string value)
        {
            var payload = $" {key}={value}\n";
            var bytes = Encoding.UTF8.GetByteCount(payload);
            var len = bytes + 1;
            while (len.ToString(CultureInfo.InvariantCulture).Length + bytes != len)
            {
                len = len.ToString(CultureInfo.InvariantCulture).Length + bytes;
            }

            return len.ToString(CultureInfo.InvariantCulture) + payload;
        }

        private static string Ascii(string s, int max)
        {
            var a = new string(s.Select(c => c is >= ' ' and < (char)127 ? c : '_').ToArray());
            return a.Length <= max ? a : a[..max];
        }

        private static void WriteBlock(Stream s, string name, int mode, int uid, int gid, long size, long mtime, char type, string link,
            string uname, string gname, string prefix)
        {
            var h = new byte[512];
            void Str(int off, int len, string v) => Encoding.ASCII.GetBytes(v.Length > len ? v[..len] : v).CopyTo(h, off);
            void Oct(int off, int len, long v) => Str(off, len, Convert.ToString(Math.Max(0, v), 8).PadLeft(len - 1, '0'));
            Str(0, 100, name);
            Oct(100, 8, mode);
            Oct(108, 8, Math.Min(uid, 07777777));
            Oct(116, 8, Math.Min(gid, 07777777));
            Oct(124, 12, size);
            Oct(136, 12, mtime);
            h[156] = (byte)type;
            Str(157, 100, link);
            Str(257, 6, "ustar");
            Str(263, 2, "00");
            Str(265, 32, uname);
            Str(297, 32, gname);
            Str(345, 155, prefix);
            Array.Fill(h, (byte)' ', 148, 8);
            var sum = h.Sum(b => b);
            Str(148, 7, Convert.ToString(sum, 8).PadLeft(6, '0') + "\0");
            h[155] = (byte)' ';
            s.Write(h);
        }
    }

    // ------------------------------------------------------------------ ZIP

    private static void WriteZip(VolumeNode vol, List<Item> items, Stream fs, ExtractResult result, int files, long total,
        IProgress<ExtractProgress>? progress, CancellationToken ct)
    {
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: true, Encoding.UTF8);
        var buf = new byte[1 << 20];
        var lastReport = DateTime.UtcNow;
        foreach (var (e, name, _) in items)
        {
            ct.ThrowIfCancellationRequested();
            if (name.Length == 0)
            {
                continue;
            }

            var isLink = e.LinkTarget != null;
            var isDir = !isLink && e.IsDirectory;
            var entry = zip.CreateEntry(isDir ? name.TrimEnd('/') + "/" : name, isDir || isLink ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
            if (e.ModifiedUtc is { } t)
            {
                var local = DateTime.SpecifyKind(t, DateTimeKind.Utc).ToLocalTime();
                entry.LastWriteTime = local.Year < 1980 ? new DateTime(1980, 1, 1) : local.Year > 2107 ? new DateTime(2107, 12, 31) : local;
            }

            // Unix mode in the high word of the external attributes (Info-ZIP convention)
            var mode = isLink ? 0x1FF : e.Mode ?? (isDir ? 0x1ED : 0x1A4);
            var type = isLink ? 0xA000 : isDir ? 0x4000 : 0x8000;
            entry.ExternalAttributes = ((mode & 0xFFF) | type) << 16 | (isDir ? 0x10 : 0);
            if (isDir)
            {
                result.Directories++;
                continue;
            }

            using var dst = entry.Open();
            if (isLink)
            {
                dst.Write(Encoding.UTF8.GetBytes(e.LinkTarget!));
                continue;
            }

            try
            {
                using var src = vol.OpenRead(e.Path);
                int n;
                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    dst.Write(buf, 0, n);
                    result.Bytes += n;
                    if ((DateTime.UtcNow - lastReport).TotalMilliseconds > 200)
                    {
                        lastReport = DateTime.UtcNow;
                        progress?.Report(new ExtractProgress(ExtractPhase.Extract, e.UnixPath, result.Files, files, result.Bytes, total));
                    }
                }

                result.Files++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                result.Errors.Add((e.UnixPath, ex.Message));
            }
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch
        {
            // best effort
        }
    }
}
