using System.Text.Json;

namespace VirtualDiskInspector.Core;

/// <summary>Per-user settings (Windows: %APPDATA%, Linux: ~/.config) shared by both front ends.</summary>
public sealed class AppSettings
{
    private static readonly string FilePath = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VirtualDiskInspector", "settings.json");

    public string? LastExtractDir { get; set; }

    public bool PreserveFullPath { get; set; }

    public OverwriteMode Overwrite { get; set; } = OverwriteMode.Overwrite;

    public bool OpenFolderAfterExtract { get; set; } = true;

    /// <summary>Last choice in the extract dialog: save as one archive file instead of single files.</summary>
    public bool SaveAsArchive { get; set; }

    public Archives.PackFormat PackFormat { get; set; } = Archives.PackFormat.TarGz;

    public string? LastOpenDir { get; set; }

    /// <summary>UI language code (en, de, fr, es, it, el) or null for the Windows language.</summary>
    public string? Language { get; set; }

    /// <summary>Appearance: "system" (follow OS), "light" or "dark".</summary>
    public string Theme { get; set; } = "system";

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
            }
        }
        catch
        {
            // corrupt settings → defaults
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // settings are a convenience only
        }
    }
}
