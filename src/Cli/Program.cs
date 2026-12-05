using System.Diagnostics;
using VirtualDiskInspector.Core;

// vdinspect – command line front end of VirtualDisk Inspector (also used for automated tests).
const string Usage = """
VirtualDisk Inspector – Kommandozeile

  vdinspect info    <image>
  vdinspect ls      <image> <vol> [pfad]
  vdinspect cat     <image> <vol> <pfad>
  vdinspect find    <image> <vol> <muster> [pfad]
  vdinspect extract <image> <vol> <pfad>... -o <ziel> [--full-path] [--skip|--rename]
  vdinspect export-volume <image> <vol> <ziel.img>

  <vol>  Volume-Nummer aus 'info' (1, 2, ...)
  pfade  Unix-Schreibweise, z. B. /etc/nginx
""";

Console.OutputEncoding = System.Text.Encoding.UTF8;

if (args.Length < 2)
{
    Console.WriteLine(Usage);
    return 1;
}

try
{
    using var session = ImageSession.Open(args[1]);
    switch (args[0])
    {
        case "info":
            Console.WriteLine($"Image: {session.SourcePath}");
            foreach (var d in session.Disks)
            {
                Console.WriteLine($"  Disk: {d.Label}  [{d.Format}]  {PathUtil.FormatSize(d.Capacity)}");
            }

            for (var i = 0; i < session.Volumes.Count; i++)
            {
                var v = session.Volumes[i];
                Console.WriteLine($"  [{i + 1}] {v.Title}{(v.IsBrowsable ? "" : "  (nicht durchsuchbar)")}{(v.Error != null ? "  FEHLER: " + v.Error : "")}");
            }

            foreach (var w in session.Warnings)
            {
                Console.WriteLine("  Hinweis: " + w);
            }

            return 0;

        case "ls":
        {
            var vol = GetVolume(session, args, 2);
            var path = PathUtil.FromUnix(args.Length > 3 ? args[3] : "/");
            foreach (var e in vol.List(path).OrderByDescending(e => e.IsDirectory).ThenBy(e => e.Name, StringComparer.Ordinal))
            {
                Console.WriteLine($"{e.ModeString,-10} {e.OwnerString,-15} {(e.IsDirectory ? "" : e.Length.ToString()),12} {e.ModifiedUtc:yyyy-MM-dd HH:mm}  {e.Name}{(e.IsDirectory ? "/" : "")}{(e.Error != null ? "  !! " + e.Error : "")}");
            }

            return 0;
        }

        case "cat":
        {
            var vol = GetVolume(session, args, 2);
            using var s = vol.OpenRead(PathUtil.FromUnix(args[3]));
            using var stdout = Console.OpenStandardOutput();
            s.CopyTo(stdout);
            return 0;
        }

        case "find":
        {
            var vol = GetVolume(session, args, 2);
            var root = PathUtil.FromUnix(args.Length > 4 ? args[4] : "/");
            var n = 0;
            foreach (var e in vol.Search(root, args[3]))
            {
                Console.WriteLine($"{e.UnixPath}{(e.IsDirectory ? "/" : "")}");
                n++;
            }

            Console.Error.WriteLine($"{n} Treffer");
            return 0;
        }

        case "extract":
        {
            var vol = GetVolume(session, args, 2);
            var opts = new ExtractOptions
            {
                PreserveFullPath = args.Contains("--full-path"),
                Overwrite = args.Contains("--skip") ? OverwriteMode.Skip : args.Contains("--rename") ? OverwriteMode.Rename : OverwriteMode.Overwrite,
            };
            var oi = Array.IndexOf(args, "-o");
            if (oi < 0 || oi + 1 >= args.Length)
            {
                throw new ArgumentException("Ziel fehlt (-o <ziel>).");
            }

            var sources = args.Skip(3).Take(oi - 3).Where(a => !a.StartsWith("--")).Select(a => vol.Stat(PathUtil.FromUnix(a))).ToList();
            var lastLine = Stopwatch.StartNew();
            var progress = new SyncProgress(p =>
            {
                if (lastLine.ElapsedMilliseconds < 1000 && p.Phase != "Fertig") return;
                lastLine.Restart();
                Console.Error.WriteLine($"{p.Phase}: {p.FilesDone}/{p.FilesTotal} Dateien, {PathUtil.FormatSize(p.BytesDone)}/{PathUtil.FormatSize(p.BytesTotal)}");
            });
            var result = new Extractor(vol, opts).Extract(sources, args[oi + 1], progress);
            Console.WriteLine(result.BuildReport());
            return result.Errors.Count == 0 ? 0 : 2;
        }

        case "export-volume":
        {
            var vol = GetVolume(session, args, 2);
            using var src = vol.OpenRawVolume();
            using var dst = File.Create(args[3]);
            src.CopyTo(dst, 1 << 20);
            Console.WriteLine($"{PathUtil.FormatSize(dst.Length)} geschrieben.");
            return 0;
        }

        default:
            Console.WriteLine(Usage);
            return 1;
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine("Fehler: " + ex.Message);
    return 3;
}

static VolumeNode GetVolume(ImageSession session, string[] args, int index)
{
    if (args.Length <= index || !int.TryParse(args[index], out var n) || n < 1 || n > session.Volumes.Count)
    {
        throw new ArgumentException($"Ungültige Volume-Nummer. Verfügbar: 1..{session.Volumes.Count}");
    }

    var vol = session.Volumes[n - 1];
    if (!vol.IsBrowsable)
    {
        throw new InvalidOperationException($"Volume {n} hat kein lesbares Dateisystem ({vol.FileSystemType ?? "unbekannt"}).");
    }

    return vol;
}

/// <summary>Synchronous IProgress (the default Progress&lt;T&gt; posts to the thread pool).</summary>
internal sealed class SyncProgress(Action<ExtractProgress> action) : IProgress<ExtractProgress>
{
    public void Report(ExtractProgress value) => action(value);
}
