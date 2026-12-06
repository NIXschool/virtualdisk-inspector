using System.IO;
using System.Windows;
using Microsoft.Win32;
using VirtualDiskInspector.Core;
using VirtualDiskInspector.Core.Archives;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.App;

public partial class ExtractWindow : Window
{
    private static readonly (PackFormat Format, string Key)[] Formats =
    [
        (PackFormat.TarGz, "pack.fmtTarGz"), (PackFormat.TarZst, "pack.fmtTarZst"), (PackFormat.Tar, "pack.fmtTar"), (PackFormat.Zip, "pack.fmtZip"),
    ];

    private readonly string _folderTarget;
    private readonly string _archiveBase;
    private bool _ready;

    /// <param name="archiveBaseName">File name (without extension) suggested when saving as an archive.</param>
    internal ExtractWindow(AppSettings settings, string summary, string sourceInfo, string exampleSourcePath, string defaultTarget, string archiveBaseName)
    {
        InitializeComponent();
        _folderTarget = defaultTarget;
        _archiveBase = NameMapper.Sanitize(archiveBaseName);
        FormatBox.ItemsSource = Formats.Select(f => Loc.T(f.Key)).ToList();
        FormatBox.SelectedIndex = Math.Max(0, Array.FindIndex(Formats, f => f.Format == settings.PackFormat));
        Summary.Text = summary;
        SourceInfo.Text = sourceInfo;
        TargetBox.Text = defaultTarget;
        FullPathBox.IsChecked = settings.PreserveFullPath;
        FullPathExample.Text = Loc.T("dlg.extract.example", exampleSourcePath.Trim('/').Replace('/', '\\'));
        OpenAfterBox.IsChecked = settings.OpenFolderAfterExtract;
        (settings.Overwrite switch
        {
            OverwriteMode.Skip => SkipRadio,
            OverwriteMode.Rename => RenameRadio,
            _ => OverwriteRadio,
        }).IsChecked = true;
        _ready = true;
        (settings.SaveAsArchive ? AsArchiveRadio : AsFilesRadio).IsChecked = true;
        Loaded += (_, _) =>
        {
            TargetBox.Focus();
            TargetBox.SelectAll();
        };
    }

    public string TargetDirectory => TargetBox.Text.Trim();

    public bool AsArchive => AsArchiveRadio.IsChecked == true;

    public PackFormat Format => Formats[Math.Max(0, FormatBox.SelectedIndex)].Format;

    private void Mode_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready)
        {
            return;
        }

        var archive = AsArchive;
        FormatBox.Visibility = archive ? Visibility.Visible : Visibility.Collapsed;
        ExistsLabel.Visibility = ExistsPanel.Visibility = archive ? Visibility.Collapsed : Visibility.Visible;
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

    private void Format_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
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

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        if (AsArchive)
        {
            var ext = ArchiveWriter.Extension(Format);
            var save = new SaveFileDialog
            {
                Title = Loc.T("pack.chooseFile"),
                FileName = Path.GetFileName(TargetDirectory),
                Filter = $"{ext}|*{ext}",
                DefaultExt = ext,
                AddExtension = false,
            };
            if (Path.GetDirectoryName(TargetDirectory) is { } d && Directory.Exists(d))
            {
                save.InitialDirectory = d;
            }

            if (save.ShowDialog(this) == true)
            {
                TargetBox.Text = save.FileName.EndsWith(ext, StringComparison.OrdinalIgnoreCase) ? save.FileName : save.FileName + ext;
            }

            return;
        }

        var dlg = new OpenFolderDialog { Title = Loc.T("dlg.extract.chooseFolder") };
        if (Directory.Exists(TargetDirectory))
        {
            dlg.InitialDirectory = TargetDirectory;
        }

        if (dlg.ShowDialog(this) == true)
        {
            TargetBox.Text = dlg.FolderName;
        }
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TargetDirectory) || !Path.IsPathFullyQualified(TargetDirectory))
        {
            MessageBox.Show(this, Loc.T("dlg.extract.needPath"), Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (AsArchive && File.Exists(TargetDirectory)
            && MessageBox.Show(this, Loc.T("pack.exists", Path.GetFileName(TargetDirectory)), Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        DialogResult = true;
    }
}
