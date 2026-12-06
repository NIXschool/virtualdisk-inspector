namespace VirtualDiskInspector.Core.Security;

/// <summary>Rules for files that come out of (untrusted) images: executables, Mark of the Web, display of names.</summary>
public static class FileSafety
{
    // Programs, scripts, shortcuts and installers that Windows or a Linux desktop would run on double-click
    private static readonly HashSet<string> RunnableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".com", ".scr", ".pif", ".bat", ".cmd", ".ps1", ".psm1", ".psd1", ".ps1xml", ".vbs", ".vbe", ".vb", ".js", ".jse",
        ".wsf", ".wsh", ".wsc", ".ws", ".msc", ".msi", ".msp", ".mst", ".hta", ".cpl", ".jar", ".reg", ".lnk", ".url", ".scf",
        ".inf", ".application", ".appref-ms", ".appx", ".appxbundle", ".msix", ".msixbundle", ".gadget", ".chm", ".hlp", ".shb",
        ".shs", ".sct", ".settingcontent-ms", ".library-ms", ".search-ms", ".xll", ".diagcab", ".msh", ".mshxml",
        ".desktop", ".sh", ".bash", ".zsh", ".csh", ".ksh", ".run", ".appimage", ".flatpakref", ".py", ".pyw", ".pl", ".rb",
    };

    // Data types a Linux desktop opens in a viewer even when the execute bit is set (common on FAT/NTFS/drvfs: 0777)
    private static readonly HashSet<string> DataExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".log", ".md", ".conf", ".cfg", ".ini", ".json", ".xml", ".yaml", ".yml", ".csv", ".htm", ".html", ".pdf", ".png",
        ".jpg", ".jpeg", ".gif", ".bmp", ".svg", ".webp", ".ico", ".tif", ".tiff", ".mp3", ".mp4", ".mkv", ".avi", ".mov", ".wav",
        ".flac", ".ogg", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".odt", ".ods", ".odp", ".rtf", ".zip", ".7z", ".rar",
        ".tar", ".gz", ".bz2", ".xz", ".zst", ".iso", ".img", ".bin", ".dat", ".db", ".sqlite",
    };

    /// <summary>
    /// True if double-clicking the file would start code: a program/script extension, or on Linux the execute bit
    /// (except for well-known data types).
    /// </summary>
    public static bool IsRunnable(FsEntry entry)
    {
        var ext = Path.GetExtension(entry.Name);
        if (RunnableExtensions.Contains(ext))
        {
            return true;
        }

        return OperatingSystem.IsLinux() && !entry.IsDirectory && entry.Mode is { } m && (m & 0x49) != 0 && !DataExtensions.Contains(ext);
    }

    /// <summary>Name with control/bidi characters made visible (lists, previews) – they could disguise the real extension.</summary>
    public static string DisplayName(string name) =>
        name.Any(NameMapper.IsDeceptive) ? new string(name.Select(c => NameMapper.IsDeceptive(c) ? '�' : c).ToArray()) : name;

    private const string ZoneText = "[ZoneTransfer]\r\nZoneId=3\r\n";

    /// <summary>Windows: marks a file as "from the internet" (Office opens it in Protected View, SmartScreen checks it).</summary>
    public static void MarkFromInternet(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            File.WriteAllText(path + ":Zone.Identifier", ZoneText);
        }
        catch
        {
            // FAT/exFAT or network drives without alternate data streams
        }
    }

    /// <summary>Windows: true if <paramref name="path"/> carries a Mark of the Web (zone 3 or 4).</summary>
    public static bool HasMarkOfTheWeb(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            var text = File.ReadAllText(path + ":Zone.Identifier");
            return text.Contains("ZoneId=3", StringComparison.Ordinal) || text.Contains("ZoneId=4", StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }
}
