using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using VirtualDiskInspector.Core;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.App;

/// <summary>
/// Extraction straight from the Explorer context menu: "Extract to…" (choose volumes, folder and options) or
/// "Extract to folder next to it" (starts immediately into a folder named after the image).
/// </summary>
public partial class QuickExtractWindow : Window
{
    private readonly string _imagePath;
    private readonly bool _fast;
    private readonly AppSettings _settings = AppSettings.Load();
    private readonly Dictionary<VolumeNode, CheckBox> _checks = [];
    private ImageSession? _session;
    private CancellationTokenSource? _cts;
    private ExtractResult? _result;
    private string? _target;

    /// <summary>Test hook: no Explorer window, never closes by itself.</summary>
    internal bool TestMode { get; set; }

    /// <summary>Raised when the extraction finished (or failed) – used by the screenshot test.</summary>
    internal event Action? Completed;

    internal QuickExtractWindow(string imagePath, bool fast)
    {
        InitializeComponent();
        _imagePath = Path.GetFullPath(imagePath);
        _fast = fast;
        Title = Loc.T("qx.title", Path.GetFileName(_imagePath));
        ImageName.Text = Path.GetFileName(_imagePath);
        ImageInfo.Text = _imagePath;
        OverwriteRadio.IsChecked = _settings.Overwrite == OverwriteMode.Overwrite;
        SkipRadio.IsChecked = _settings.Overwrite == OverwriteMode.Skip;
        RenameRadio.IsChecked = _settings.Overwrite == OverwriteMode.Rename;
        OpenAfterBox.IsChecked = _settings.OpenFolderAfterExtract;
        TargetBox.Text = QuickExtract.DefaultTarget(_imagePath);
        if (fast)
        {
            OptionsPanel.Visibility = Visibility.Collapsed;
            StartButton.Visibility = Visibility.Collapsed;
        }

        Loaded += async (_, _) => await LoadAsync();
        Closed += (_, _) =>
        {
            _cts?.Cancel();
            _session?.Dispose();
        };
    }

    private async Task LoadAsync()
    {
        StatusText.Text = Loc.T("qx.opening", Path.GetFileName(_imagePath));
        try
        {
            _session = await Task.Run(() => ImageSession.Open(_imagePath));
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
            CloseButton.Content = Loc.T("qx.close");
            return;
        }

        StatusText.Text = "";
        ImageInfo.Text = string.Join(" · ", _session.Disks.Select(d => $"{d.Format} {PathUtil.FormatSize(d.Capacity)}")) + " · " + Path.GetDirectoryName(_imagePath);

        if (_fast)
        {
            // Ask for keys of encrypted volumes first (cancel = skip that volume), then start right away.
            foreach (var vol in _session.Volumes.Where(v => v.CanUnlock).ToList())
            {
                new UnlockWindow(vol) { Owner = this }.ShowDialog();
            }

            await StartAsync(QuickExtract.DefaultVolumes(_session), QuickExtract.DefaultTarget(_imagePath), OverwriteMode.Rename, openAfter: true);
            return;
        }

        BuildRows();
        StartButton.IsEnabled = true;
        if (TestMode)
        {
            Completed?.Invoke(); // screenshot of the dialog
        }
    }

    private void BuildRows()
    {
        VolumeRows.Children.Clear();
        _checks.Clear();
        foreach (var vol in _session!.Volumes.Where(v => !v.IsUnlocked))
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            if (vol.CanUnlock)
            {
                var unlock = new Button { Content = Loc.T("qx.unlock"), Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(8, 0, 0, 0) };
                unlock.Click += (_, _) =>
                {
                    var dlg = new UnlockWindow(vol) { Owner = this };
                    if (dlg.ShowDialog() == true)
                    {
                        BuildRows();
                    }
                };
                DockPanel.SetDock(unlock, Dock.Right);
                row.Children.Add(unlock);
            }

            var check = new CheckBox
            {
                Content = new TextBlock { Text = vol.Title + (vol.IsBrowsable ? "" : vol.IsEncrypted ? "" : "  – " + Loc.T("tree.notBrowsable", vol.FileSystemType ?? Loc.T("tree.unknownFs"))), TextTrimming = TextTrimming.CharacterEllipsis },
                IsChecked = vol.IsBrowsable,
                IsEnabled = vol.IsBrowsable,
                VerticalAlignment = VerticalAlignment.Center,
            };
            check.Click += (_, _) => UpdateHint();
            row.Children.Add(check);
            VolumeRows.Children.Add(row);
            if (vol.IsBrowsable)
            {
                _checks[vol] = check;
            }
        }

        if (_checks.Count == 0 && !_session.Volumes.Any(v => v.CanUnlock))
        {
            StatusText.Text = Loc.T("qx.nothing");
        }

        UpdateHint();
    }

    private List<VolumeNode> Selected => _checks.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList();

    private void UpdateHint() => MultiHint.Visibility = Selected.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = Loc.T("qx.chooseFolder") };
        var parent = Path.GetDirectoryName(TargetBox.Text);
        if (parent != null && Directory.Exists(parent))
        {
            dlg.InitialDirectory = parent;
        }

        if (dlg.ShowDialog(this) == true)
        {
            TargetBox.Text = dlg.FolderName;
        }
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        var volumes = Selected;
        if (volumes.Count == 0)
        {
            StatusText.Text = Loc.T("qx.none");
            return;
        }

        var target = TargetBox.Text.Trim();
        if (!Path.IsPathFullyQualified(target))
        {
            StatusText.Text = Loc.T("dlg.extract.needPath");
            return;
        }

        var mode = SkipRadio.IsChecked == true ? OverwriteMode.Skip : RenameRadio.IsChecked == true ? OverwriteMode.Rename : OverwriteMode.Overwrite;
        _settings.Overwrite = mode;
        _settings.OpenFolderAfterExtract = OpenAfterBox.IsChecked == true;
        _settings.LastExtractDir = target;
        _settings.Save();
        await StartAsync(volumes, target, mode, OpenAfterBox.IsChecked == true);
    }

    private async Task StartAsync(List<VolumeNode> volumes, string target, OverwriteMode mode, bool openAfter)
    {
        if (volumes.Count == 0)
        {
            StatusText.Text = Loc.T("qx.nothing");
            Finish(showFolder: false);
            return;
        }

        _target = target;
        OptionsPanel.IsEnabled = false;
        StartButton.IsEnabled = false;
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressTitle.Text = target;
        StatusText.Text = "";
        Progress.IsIndeterminate = true;
        _cts = new CancellationTokenSource();
        var progress = new Progress<QuickExtractProgress>(p =>
        {
            var inner = p.Inner;
            ProgressTitle.Text = Loc.T("qx.progress", p.Volume, p.Volumes, p.VolumeTitle);
            if (inner.Phase == ExtractPhase.Analyze)
            {
                Progress.IsIndeterminate = true;
                ProgressText.Text = Loc.T("ex.analyzingN", inner.FilesTotal, PathUtil.FormatSize(inner.BytesTotal));
                return;
            }

            Progress.IsIndeterminate = false;
            Progress.Value = inner.BytesTotal > 0 ? inner.BytesDone * 1000.0 / inner.BytesTotal : inner.FilesTotal > 0 ? inner.FilesDone * 1000.0 / inner.FilesTotal : 0;
            ProgressText.Text = Loc.T("ex.progress", inner.FilesDone, inner.FilesTotal, PathUtil.FormatSize(inner.BytesDone), PathUtil.FormatSize(inner.BytesTotal));
            CurrentText.Text = inner.CurrentPath ?? "";
        });

        var options = new ExtractOptions { Overwrite = mode };
        try
        {
            var ct = _cts.Token;
            _result = await Task.Run(() => QuickExtract.Run(volumes, target, options, progress, ct), ct);
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = Loc.T("ex.cancelled");
            Finish(showFolder: Directory.Exists(target));
            return;
        }
        catch (Exception ex)
        {
            StatusText.Text = Loc.T("ex.failed") + " " + ex.Message;
            Finish(showFolder: Directory.Exists(target));
            return;
        }

        Progress.IsIndeterminate = false;
        Progress.Value = 1000;
        CurrentText.Text = "";
        ProgressTitle.Text = target;
        var r = _result;
        var issues = r.Errors.Count + r.Renamed.Count + r.SkippedSpecial.Count + r.BrokenLinks.Count;
        StatusText.Text = Loc.T("qx.done", r.Files, PathUtil.FormatSize(r.Bytes), r.Duration.ToString(@"mm\:ss"))
            + (issues > 0 ? "\n" + Loc.T("qx.doneDetails", r.Errors.Count, r.Renamed.Count, r.SkippedSpecial.Count + r.BrokenLinks.Count) : "");
        if (openAfter && !TestMode)
        {
            ShellIntegration.ShowInExplorer(target);
        }

        // Fast mode without anything to report: done, the folder is open.
        if (_fast && openAfter && issues == 0 && !TestMode)
        {
            Close();
            return;
        }

        Finish(showFolder: true);
        LogButton.Visibility = issues > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Finish(bool showFolder)
    {
        _cts = null;
        Completed?.Invoke();
        CloseButton.Content = Loc.T("qx.close");
        OpenFolderButton.Visibility = showFolder ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        if (_cts != null)
        {
            _cts.Cancel(); // first click cancels a running extraction
            return;
        }

        Close();
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_target != null && Directory.Exists(_target))
        {
            ShellIntegration.ShowInExplorer(_target);
        }
    }

    private void Log_Click(object sender, RoutedEventArgs e)
    {
        if (_result == null)
        {
            return;
        }

        var box = new TextBox
        {
            Text = Loc.T("rep.target", _target) + "\n" + _result.BuildReport(),
            IsReadOnly = true,
            FontFamily = (System.Windows.Media.FontFamily)FindResource("MonoFont"),
            FontSize = 12,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            BorderThickness = new Thickness(0),
        };
        new Window
        {
            Title = _result.Errors.Count > 0 ? Loc.T("ex.finishedErrors", _result.Errors.Count) : Loc.T("ex.finished"),
            Owner = this,
            Width = 820,
            Height = 520,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (System.Windows.Media.Brush)FindResource("ContentBrush"),
            Content = box,
        }.Show();
    }
}
