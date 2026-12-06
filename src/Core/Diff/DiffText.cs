using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Core.Diff;

/// <summary>Localised progress texts shared by the command line and both GUIs.</summary>
public static class DiffText
{
    public static string Progress(DiffProgress p) => p.Phase switch
    {
        DiffPhase.ScanA => Loc.T("diff.phaseScanA", p.Entries),
        DiffPhase.ScanB => Loc.T("diff.phaseScanB", p.Entries),
        DiffPhase.Hash => HashProgress(p),
        _ => "",
    };

    public static string HashProgress(DiffProgress p)
    {
        var percent = p.BytesTotal > 0 ? (int)(p.BytesDone * 100 / p.BytesTotal) : 100;
        var left = "…";
        if (p.BytesDone > 0 && p.Elapsed.TotalSeconds >= 1)
        {
            var seconds = p.Elapsed.TotalSeconds * (p.BytesTotal - p.BytesDone) / p.BytesDone;
            left = FormatDuration(TimeSpan.FromSeconds(seconds));
        }

        return Loc.T("diff.phaseHash", PathUtil.FormatSize(p.BytesDone), PathUtil.FormatSize(p.BytesTotal), percent, left);
    }

    public static string FormatDuration(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes:00} min"
        : t.TotalMinutes >= 1 ? $"{(int)t.TotalMinutes} min {t.Seconds:00} s"
        : $"{Math.Max(1, (int)t.TotalSeconds)} s";
}
