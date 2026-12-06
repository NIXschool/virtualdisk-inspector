namespace VirtualDiskInspector.Core;

/// <summary>Progress of a whole-image extraction: which volume (1-based) of how many, and the progress inside it.</summary>
public sealed record QuickExtractProgress(int Volume, int Volumes, string VolumeTitle, ExtractProgress Inner);

/// <summary>
/// "Extract the whole image" as offered in the file manager context menu: all selected volumes are extracted into one
/// target folder – directly when there is only one volume, otherwise into one sub-folder per volume.
/// </summary>
public static class QuickExtract
{
    /// <summary>Folder next to the image, named after it; "name (2)" etc. if that already exists and is not empty.</summary>
    public static string DefaultTarget(string imagePath)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(imagePath))!;
        var name = Path.GetFileNameWithoutExtension(imagePath);
        var target = Path.Combine(dir, name);
        for (var n = 2; Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any(); n++)
        {
            target = Path.Combine(dir, $"{name} ({n})");
        }

        return target;
    }

    /// <summary>Volumes that are extracted by default: everything with a readable file system.</summary>
    public static List<VolumeNode> DefaultVolumes(ImageSession session) => session.Volumes.Where(v => v.IsBrowsable).ToList();

    /// <summary>Sub-folder name for a volume, e.g. "Partition 1 - boot" or "LVM vg0-root".</summary>
    public static string FolderName(VolumeNode v)
    {
        var name = string.IsNullOrWhiteSpace(v.VolumeLabel) ? v.Kind : $"{v.Kind} - {v.VolumeLabel}";
        if (v.DiskLabel != null)
        {
            name = $"{Path.GetFileNameWithoutExtension(v.DiskLabel)} - {name}";
        }

        return OperatingSystem.IsWindows() ? NameMapper.Sanitize(name) : NameMapper.SanitizeUnix(name);
    }

    public static ExtractResult Run(IReadOnlyList<VolumeNode> volumes, string target, ExtractOptions options,
        IProgress<QuickExtractProgress>? progress = null, CancellationToken ct = default)
    {
        var total = new ExtractResult();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var started = DateTime.UtcNow;
        for (var i = 0; i < volumes.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var vol = volumes[i];
            var dir = target;
            if (volumes.Count > 1)
            {
                var name = FolderName(vol);
                var unique = name;
                for (var n = 2; !used.Add(unique); n++)
                {
                    unique = $"{name} ({n})";
                }

                dir = Path.Combine(target, unique);
            }

            Directory.CreateDirectory(dir);
            var index = i + 1;
            var inner = progress == null ? null : new SyncProgress<ExtractProgress>(p => progress.Report(new QuickExtractProgress(index, volumes.Count, vol.Title, p)));
            var items = vol.List(PathUtil.Root);
            var r = new Extractor(vol, options).Extract(items, dir, inner, ct);
            total.Files += r.Files;
            total.Directories += r.Directories;
            total.Bytes += r.Bytes;
            total.Skipped += r.Skipped;
            total.Renamed.AddRange(r.Renamed);
            total.Errors.AddRange(r.Errors);
            total.SkippedSpecial.AddRange(r.SkippedSpecial);
            total.BrokenLinks.AddRange(r.BrokenLinks);
        }

        total.Duration = DateTime.UtcNow - started;
        return total;
    }

    /// <summary>Synchronous progress forwarder (Progress&lt;T&gt; would post to another thread).</summary>
    private sealed class SyncProgress<T>(Action<T> action) : IProgress<T>
    {
        public void Report(T value) => action(value);
    }
}
