using System.Diagnostics;
using VirtualDiskInspector.Core;
using VirtualDiskInspector.Core.Crypto;
using VirtualDiskInspector.Core.Diff;
using VirtualDiskInspector.Core.Localization;

// vdinspect – command line front end of VirtualDisk Inspector (also used for automated tests).


Console.OutputEncoding = System.Text.Encoding.UTF8;
var langIndex = Array.IndexOf(args, "--lang");
Loc.Init(langIndex >= 0 && langIndex + 1 < args.Length ? args[langIndex + 1] : null);
if (langIndex >= 0)
{
    args = args.Where((_, i) => i != langIndex && i != langIndex + 1).ToArray();
}

var Usage = Loc.T("cli.usage") + "\n\n  --ask-password | --password-stdin | --keyfile <file>   unlock LUKS/BitLocker volumes";

// Key options for encrypted volumes (removed from args so positional parsing stays unchanged).
var keyfile = TakeOption(ref args, "--keyfile");
var askPassword = TakeFlag(ref args, "--ask-password");
var passwordStdin = TakeFlag(ref args, "--password-stdin");

// diff options
var thorough = TakeFlag(ref args, "--thorough");
var preset = TakeOption(ref args, "--preset") ?? "auto";
var jsonOut = TakeOption(ref args, "--json");
var csvOut = TakeOption(ref args, "--csv");
var reportOut = TakeOption(ref args, "--report");
var ignores = new List<string>();
while (TakeOption(ref args, "--ignore") is { } ig)
{
    ignores.Add(ig);
}

// Read a piped passphrase once – "diff" may need it for two images.
byte[]? stdinSecret = passwordStdin ? System.Text.Encoding.UTF8.GetBytes(Console.In.ReadLine() ?? "") : null;

if (args.Length < 2)
{
    Console.WriteLine(Usage);
    return 1;
}

try
{
    using var session = ImageSession.Open(args[1]);
    if (keyfile != null || askPassword || passwordStdin)
    {
        var exit = UnlockAll(session, keyfile, askPassword, stdinSecret);
        if (exit != 0)
        {
            return exit;
        }
    }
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
                if (v.EncryptionDetails != null)
                {
                    Console.WriteLine($"  [{i + 1}] {v.Title}  ({v.EncryptionDetails}{(v.UnlockUnsupportedReason != null ? "; " + v.UnlockUnsupportedReason : "")})");
                    continue;
                }

                Console.WriteLine($"  [{i + 1}] {v.Title}{(v.IsBrowsable ? "" : "  " + Loc.T("cli.notBrowsable"))}{(v.Error != null ? "  " + Loc.T("cli.error", v.Error) : "")}");
            }

            foreach (var w in session.Warnings)
            {
                Console.WriteLine("  " + Loc.T("cli.note", w));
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

            Console.Error.WriteLine(Loc.T("cli.hits", n));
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
                throw new ArgumentException(Loc.T("cli.noTarget"));
            }

            var sources = args.Skip(3).Take(oi - 3).Where(a => !a.StartsWith("--")).Select(a => vol.Stat(PathUtil.FromUnix(a))).ToList();
            var lastLine = Stopwatch.StartNew();
            var progress = new SyncProgress(p =>
            {
                if (lastLine.ElapsedMilliseconds < 1000 && p.Phase != ExtractPhase.Done) return;
                lastLine.Restart();
                var phase = Loc.T(p.Phase switch { ExtractPhase.Analyze => "phase.analyze", ExtractPhase.Extract => "phase.extract", _ => "phase.done" });
                Console.Error.WriteLine(Loc.T("cli.progress", phase, p.FilesDone, p.FilesTotal, PathUtil.FormatSize(p.BytesDone), PathUtil.FormatSize(p.BytesTotal)));
            });
            var result = new Extractor(vol, opts).Extract(sources, args[oi + 1], progress);
            Console.WriteLine(result.BuildReport());
            return result.Errors.Count == 0 ? 0 : 2;
        }

        case "export-disk":
        {
            if (args.Length < 4 || !int.TryParse(args[2], out var diskNo) || diskNo < 1 || diskNo > session.Disks.Count)
            {
                throw new ArgumentException(Loc.T("cli.badDisk", session.Disks.Count));
            }

            using var src = session.OpenDiskContent(diskNo - 1);
            using var dst = File.Create(args[3]);
            src.CopyTo(dst, 1 << 20);
            Console.WriteLine(Loc.T("cli.written", PathUtil.FormatSize(dst.Length)));
            return 0;
        }

        case "diff":
        {
            if (args.Length < 5)
            {
                Console.WriteLine(Usage);
                return 1;
            }

            using var sessionB = ImageSession.Open(args[3]);
            if (keyfile != null || askPassword || passwordStdin)
            {
                var exitB = UnlockAll(sessionB, keyfile, askPassword, stdinSecret);
                if (exitB != 0)
                {
                    return exitB;
                }
            }

            var volA = GetVolume(session, args, 2);
            var volB = GetVolume(sessionB, args, 4);
            var patterns = new List<string>(preset switch
            {
                "none" => [],
                "linux" => DiffFilter.LinuxPreset,
                "windows" => DiffFilter.WindowsPreset,
                _ => volA.HasUnixMetadata || volB.HasUnixMetadata ? DiffFilter.LinuxPreset : DiffFilter.WindowsPreset,
            });
            patterns.AddRange(ignores);

            var interactive = !Console.IsErrorRedirected;
            var width = interactive ? Math.Max(20, Console.WindowWidth - 1) : 0;
            var progress = new SyncProgress<DiffProgress>(p =>
            {
                if (interactive)
                {
                    var text = DiffText.Progress(p);
                    Console.Error.Write("\r" + (text.Length > width ? text[..width] : text.PadRight(width)));
                }
            });
            var result = DiffEngine.Compare(volA, volB, new DiffOptions { Mode = thorough ? DiffMode.Thorough : DiffMode.Quick, Ignore = patterns }, progress);
            if (interactive)
            {
                Console.Error.Write("\r" + new string(' ', width) + "\r");
            }

            foreach (var i in result.Items)
            {
                var mark = i.Kind switch { DiffKind.Added => "+", DiffKind.Removed => "-", DiffKind.Modified => "M", _ => "m" };
                var extra = i.Aspects != DiffAspects.None ? $"  ({DiffExport.AspectsLabel(i.Aspects)})" : "";
                var link = i.Type == EntryType.Symlink ? $"  -> {(i.A?.LinkTarget != null && i.B?.LinkTarget != null ? i.A.LinkTarget + " => " + i.B.LinkTarget : (i.B ?? i.A)!.LinkTarget)}" : "";
                Console.WriteLine($"{mark} {i.Path}{(i.IsDirectory ? "/" : "")}{link}{extra}");
            }

            Console.Error.WriteLine(Loc.T("diff.summary", result.Count(DiffKind.Added), result.Count(DiffKind.Removed),
                result.Count(DiffKind.Modified), result.Count(DiffKind.MetadataChanged), result.Unchanged)
                + $"  [{(thorough ? Loc.T("diff.thorough") : Loc.T("diff.quick"))}, {result.Duration.TotalSeconds:0.0} s]");
            if (result.Errors.Count > 0)
            {
                Console.Error.WriteLine(Loc.T("diff.errors", result.Errors.Count));
            }

            if (jsonOut != null)
            {
                using (var f = File.Create(jsonOut))
                {
                    DiffExport.WriteJson(result, f);
                }

                Console.Error.WriteLine(Loc.T("diff.written", jsonOut));
            }

            if (csvOut != null)
            {
                using (var f = File.Create(csvOut))
                {
                    DiffExport.WriteCsv(result, f);
                }

                Console.Error.WriteLine(Loc.T("diff.written", csvOut));
            }

            if (reportOut != null)
            {
                using (var f = File.Create(reportOut))
                {
                    if (reportOut.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                    {
                        DiffReport.WritePdf(result, f);
                    }
                    else
                    {
                        DiffReport.WriteHtml(result, f);
                    }
                }

                Console.Error.WriteLine(Loc.T("diff.written", reportOut));
            }

            return result.Errors.Count > 0 ? 2 : 0;
        }

        case "pack":
        {
            // Save paths of a volume as one archive file: pack <image> <vol> <path>... -o <file.tar.gz|.tar.zst|.tar|.zip> [--full-path]
            var vol = GetVolume(session, args, 2);
            var oi = Array.IndexOf(args, "-o");
            if (oi < 0 || oi + 1 >= args.Length)
            {
                throw new ArgumentException(Loc.T("cli.noTarget"));
            }

            var target = Path.GetFullPath(args[oi + 1]);
            var sources = args.Skip(3).Take(oi - 3).Where(a => !a.StartsWith("--")).Select(a => vol.Stat(PathUtil.FromUnix(a))).ToList();
            var result = VirtualDiskInspector.Core.Archives.ArchiveWriter.Pack(vol, sources, target,
                VirtualDiskInspector.Core.Archives.ArchiveWriter.FromFileName(target), args.Contains("--full-path"));
            Console.WriteLine(Loc.T("rep.target", target));
            Console.WriteLine(result.BuildReport());
            return result.Errors.Count == 0 ? 0 : 2;
        }

        case "extract-all":
        {
            // Like "Extract to folder next to it" in the file manager: all readable volumes, one sub-folder each.
            var oi = Array.IndexOf(args, "-o");
            var target = oi >= 0 && oi + 1 < args.Length ? Path.GetFullPath(args[oi + 1]) : QuickExtract.DefaultTarget(args[1]);
            var volumes = QuickExtract.DefaultVolumes(session);
            if (volumes.Count == 0)
            {
                throw new InvalidOperationException(Loc.T("qx.nothing"));
            }

            var opts = new ExtractOptions { Overwrite = args.Contains("--skip") ? OverwriteMode.Skip : args.Contains("--rename") ? OverwriteMode.Rename : OverwriteMode.Overwrite };
            var lastLine = Stopwatch.StartNew();
            var progress = new SyncProgress<QuickExtractProgress>(q =>
            {
                var p = q.Inner;
                if (lastLine.ElapsedMilliseconds < 1000 && p.Phase != ExtractPhase.Done) return;
                lastLine.Restart();
                var phase = Loc.T(p.Phase switch { ExtractPhase.Analyze => "phase.analyze", ExtractPhase.Extract => "phase.extract", _ => "phase.done" });
                Console.Error.WriteLine($"[{q.Volume}/{q.Volumes}] " + Loc.T("cli.progress", phase, p.FilesDone, p.FilesTotal, PathUtil.FormatSize(p.BytesDone), PathUtil.FormatSize(p.BytesTotal)));
            });
            var result = QuickExtract.Run(volumes, target, opts, progress);
            Console.WriteLine(Loc.T("rep.target", target));
            Console.WriteLine(result.BuildReport());
            return result.Errors.Count == 0 ? 0 : 2;
        }

        case "export-volume":
        {
            var vol = GetVolume(session, args, 2, requireFs: false);
            using var src = vol.OpenRawVolume();
            using var dst = File.Create(args[3]);
            src.CopyTo(dst, 1 << 20);
            Console.WriteLine(Loc.T("cli.written", PathUtil.FormatSize(dst.Length)));
            return 0;
        }

        default:
            Console.WriteLine(Usage);
            return 1;
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine(Loc.T("cli.fail", ex.Message));
    return 3;
}

static int UnlockAll(ImageSession session, string? keyfile, bool ask, byte[]? stdinSecret)
{
    var rc = 0;
    foreach (var vol in session.Volumes.Where(v => v.CanUnlock).ToList())
    {
        var label = $"[{session.Volumes.IndexOf(vol) + 1}] {vol.Title}";
        byte[] secret = keyfile != null ? File.ReadAllBytes(keyfile)
            : stdinSecret != null ? (byte[])stdinSecret.Clone()
            : System.Text.Encoding.UTF8.GetBytes(ReadHidden(Loc.T("cli.askPassword", label)));
        try
        {
            session.Unlock(vol, secret);
            Console.Error.WriteLine(Loc.T("cli.unlocked", label));
        }
        catch (WrongKeyException ex)
        {
            Console.Error.WriteLine(label + ": " + Loc.T("unlock.wrong", ex.Failures) + " " + Loc.T("unlock.wait", (int)Math.Ceiling(ex.Delay.TotalSeconds)));
            rc = 4;
        }
        catch (UnlockThrottledException ex)
        {
            Console.Error.WriteLine(label + ": " + Loc.T("unlock.wait", (int)Math.Ceiling(ex.Remaining.TotalSeconds)));
            rc = 5;
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(secret);
        }
    }

    return rc;
}

static string ReadHidden(string prompt)
{
    Console.Error.Write(prompt);
    if (Console.IsInputRedirected)
    {
        return Console.In.ReadLine() ?? "";
    }

    var sb = new System.Text.StringBuilder();
    while (true)
    {
        var k = Console.ReadKey(intercept: true);
        if (k.Key == ConsoleKey.Enter)
        {
            break;
        }

        if (k.Key == ConsoleKey.Backspace)
        {
            if (sb.Length > 0) sb.Length--;
        }
        else if (!char.IsControl(k.KeyChar))
        {
            sb.Append(k.KeyChar);
        }
    }

    Console.Error.WriteLine();
    return sb.ToString();
}

static string? TakeOption(ref string[] a, string name)
{
    var i = Array.IndexOf(a, name);
    if (i < 0 || i + 1 >= a.Length)
    {
        return null;
    }

    var v = a[i + 1];
    a = a.Where((_, j) => j != i && j != i + 1).ToArray();
    return v;
}

static bool TakeFlag(ref string[] a, string name)
{
    if (!a.Contains(name))
    {
        return false;
    }

    a = a.Where(x => x != name).ToArray();
    return true;
}

static VolumeNode GetVolume(ImageSession session, string[] args, int index, bool requireFs = true)
{
    if (args.Length <= index || !int.TryParse(args[index], out var n) || n < 1 || n > session.Volumes.Count)
    {
        throw new ArgumentException(Loc.T("cli.badVolume", session.Volumes.Count));
    }

    var vol = session.Volumes[n - 1];
    if (requireFs && !vol.IsBrowsable)
    {
        throw new InvalidOperationException(Loc.T("cli.volNoFs", n, vol.FileSystemType ?? Loc.T("vol.unknown")));
    }

    return vol;
}

/// <summary>Synchronous IProgress for any type.</summary>
internal sealed class SyncProgress<T>(Action<T> action) : IProgress<T>
{
    public void Report(T value) => action(value);
}

/// <summary>Synchronous IProgress (the default Progress&lt;T&gt; posts to the thread pool).</summary>
internal sealed class SyncProgress(Action<ExtractProgress> action) : IProgress<ExtractProgress>
{
    public void Report(ExtractProgress value) => action(value);
}
