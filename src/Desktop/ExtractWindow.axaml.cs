using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using VirtualDiskInspector.Core;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Desktop;

public partial class ExtractWindow : Window
{
    public ExtractWindow()
    {
        InitializeComponent();
    }

    internal ExtractWindow(AppSettings settings, string summary, string sourceInfo, string exampleSourcePath, string defaultTarget) : this()
    {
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
        Opened += (_, _) =>
        {
            TargetBox.Focus();
            TargetBox.SelectAll();
        };
    }

    public string TargetDirectory => (TargetBox.Text ?? "").Trim();

    public ExtractOptions Options => new()
    {
        PreserveFullPath = FullPathBox.IsChecked == true,
        Overwrite = SkipRadio.IsChecked == true ? OverwriteMode.Skip : RenameRadio.IsChecked == true ? OverwriteMode.Rename : OverwriteMode.Overwrite,
    };

    public bool OpenAfter => OpenAfterBox.IsChecked == true;

    private async void Browse_Click(object? sender, RoutedEventArgs e)
    {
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

        Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}
