using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using VirtualDiskInspector.Core;
using VirtualDiskInspector.Core.Archives;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Desktop;

public partial class ExtractWindow : Window
{
    private static readonly (PackFormat Format, string Key)[] Formats =
    [
        (PackFormat.TarGz, "pack.fmtTarGz"), (PackFormat.TarZst, "pack.fmtTarZst"), (PackFormat.Tar, "pack.fmtTar"), (PackFormat.Zip, "pack.fmtZip"),
    ];

    private readonly string _folderTarget = "";
    private readonly string _archiveBase = "";
    private bool _ready;

    public ExtractWindow()
    {
        InitializeComponent();
    }

    /// <param name="archiveBaseName">File name (without extension) suggested when saving as an archive.</param>
    internal ExtractWindow(AppSettings settings, string summary, string sourceInfo, string exampleSourcePath, string defaultTarget, string archiveBaseName) : this()
    {
        _folderTarget = defaultTarget;
        _archiveBase = NameMapper.SanitizeUnix(archiveBaseName);
        FormatBox.ItemsSource = Formats.Select(f => Loc.T(f.Key)).ToList();
        FormatBox.SelectedIndex = Math.Max(0, Array.FindIndex(Formats, f => f.Format == settings.PackFormat));
        Summary.Text = summary;
        SourceInfo.Text = sourceInfo;
        TargetBox.Text = defaultTarget;
        FullPathBox.IsChecked = settings.PreserveFullPath;
        FullPathExample.Text = Loc.T("dlg.extract.example", exampleSourcePath.Trim('/')).Replace('\\', '/');
        OpenAfterBox.IsChecked = settings.OpenFolderAfterExtract;
        (settings.Overwrite switch
        {
            OverwriteMode.Skip => SkipRadio,
            OverwriteMode.Rename => RenameRadio,
            _ => OverwriteRadio,
        }).IsChecked = true;
        _ready = true;
        (settings.SaveAsArchive ? AsArchiveRadio : AsFilesRadio).IsChecked = true;
        Opened += (_, _) =>
        {
            TargetBox.Focus();
            TargetBox.SelectAll();
        };
    }

    public string TargetDirectory => (TargetBox.Text ?? "").Trim();

    public bool AsArchive => AsArchiveRadio.IsChecked == true;

    public PackFormat Format => Formats[Math.Max(0, FormatBox.SelectedIndex)].Format;

    private void Mode_Changed(object? sender, RoutedEventArgs e)
    {
        if (!_ready || sender is RadioButton { IsChecked: not true })
        {
            return;
        }

        var archive = AsArchive;
        FormatBox.IsVisible = archive;
        ExistsLabel.IsVisible = ExistsPanel.IsVisible = !archive;
        TargetLabel.Text = Loc.T(archive ? "dlg.extract.archiveFile" : "dlg.extract.target");
        OkButton.Content = Loc.T(archive ? "dlg.extract.okArchive" : "dlg.extract.ok");
        if (archive)
        {
            var dir = Directory.Exists(TargetDirectory) ? TargetDirectory : Path.GetDirectoryName(TargetDirectory) ?? "";
            TargetBox.Text = Path.Combine(dir, _archiveBase + ArchiveWriter.Extension(Format));
        }
        else
        {
            TargetBox.Text = _folderTarget;
        }
    }

    private void Format_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (!_ready || !AsArchive)
        {
            return;
        }

        var file = TargetDirectory;
        var dir = Path.GetDirectoryName(file) ?? "";
        var name = Path.GetFileName(file);
        foreach (var ext in new[] { ".tar.gz", ".tar.zst", ".tgz", ".tar", ".zip" })
        {
            if (name.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
            {
                name = name[..^ext.Length];
                break;
            }
        }

        TargetBox.Text = Path.Combine(dir, (name.Length > 0 ? name : _archiveBase) + ArchiveWriter.Extension(Format));
    }

    public ExtractOptions Options => new()
    {
        PreserveFullPath = FullPathBox.IsChecked == true,
        Overwrite = SkipRadio.IsChecked == true ? OverwriteMode.Skip : RenameRadio.IsChecked == true ? OverwriteMode.Rename : OverwriteMode.Overwrite,
    };

    public bool OpenAfter => OpenAfterBox.IsChecked == true;

    private async void Browse_Click(object? sender, RoutedEventArgs e)
    {
        if (AsArchive)
        {
            var ext = ArchiveWriter.Extension(Format);
            var save = new FilePickerSaveOptions
            {
                Title = Loc.T("pack.chooseFile"),
                SuggestedFileName = Path.GetFileName(TargetDirectory),
                FileTypeChoices = [new FilePickerFileType(ext) { Patterns = ["*" + ext] }],
            };
            if (Path.GetDirectoryName(TargetDirectory) is { } d && Directory.Exists(d))
            {
                save.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(d);
            }

            if ((await StorageProvider.SaveFilePickerAsync(save))?.TryGetLocalPath() is { } file)
            {
                TargetBox.Text = file.EndsWith(ext, StringComparison.OrdinalIgnoreCase) ? file : file + ext;
            }

            return;
        }

        var options = new FolderPickerOpenOptions { Title = Loc.T("dlg.extract.chooseFolder") };
        if (Directory.Exists(TargetDirectory))
        {
            options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(TargetDirectory);
        }

        var folders = await StorageProvider.OpenFolderPickerAsync(options);
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
        {
            TargetBox.Text = path;
        }
    }

    private async void Ok_Click(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TargetDirectory) || !Path.IsPathFullyQualified(TargetDirectory))
        {
            await MessageDialog.ShowAsync(this, Loc.T("dlg.extract.needPath").Replace("D:\\Export", "/home/user/export"));
            return;
        }

        if (AsArchive && File.Exists(TargetDirectory) && !await MessageDialog.AskAsync(this, Loc.T("pack.exists", Path.GetFileName(TargetDirectory))))
        {
            return;
        }

        Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}
