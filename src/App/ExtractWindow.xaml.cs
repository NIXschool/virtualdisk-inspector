using System.IO;
using System.Windows;
using Microsoft.Win32;
using VirtualDiskInspector.Core;

namespace VirtualDiskInspector.App;

public partial class ExtractWindow : Window
{
    internal ExtractWindow(AppSettings settings, string summary, string sourceInfo, string exampleSourcePath, string defaultTarget)
    {
        InitializeComponent();
        Summary.Text = summary;
        SourceInfo.Text = sourceInfo;
        TargetBox.Text = defaultTarget;
        FullPathBox.IsChecked = settings.PreserveFullPath;
        FullPathExample.Text = $"(z. B. Ziel\\{exampleSourcePath.Trim('/').Replace('/', '\\')})";
        OpenAfterBox.IsChecked = settings.OpenFolderAfterExtract;
        (settings.Overwrite switch
        {
            OverwriteMode.Skip => SkipRadio,
            OverwriteMode.Rename => RenameRadio,
            _ => OverwriteRadio,
        }).IsChecked = true;
        Loaded += (_, _) =>
        {
            TargetBox.Focus();
            TargetBox.SelectAll();
        };
    }

    public string TargetDirectory => TargetBox.Text.Trim();

    public ExtractOptions Options => new()
    {
        PreserveFullPath = FullPathBox.IsChecked == true,
        Overwrite = SkipRadio.IsChecked == true ? OverwriteMode.Skip : RenameRadio.IsChecked == true ? OverwriteMode.Rename : OverwriteMode.Overwrite,
    };

    public bool OpenAfter => OpenAfterBox.IsChecked == true;

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Zielordner wählen" };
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
            MessageBox.Show(this, "Bitte einen vollständigen Zielpfad angeben (z. B. D:\\Export).", Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        DialogResult = true;
    }
}
