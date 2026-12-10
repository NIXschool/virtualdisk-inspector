using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;
using VirtualDiskInspector.Core;
using VirtualDiskInspector.Core.Diff;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.App;

/// <summary>
/// Compares two volumes (of the same or different images) and shows added, removed and changed entries with details and
/// a line diff for text files. Uses the sessions of the main window and may open further images of its own.
/// </summary>
public partial class CompareWindow : Window
{
    private readonly List<ImageSession> _shared;
    private readonly List<ImageSession> _own = [];
    private readonly List<DiffRow> _rows = [];
    private CancellationTokenSource? _cts;
    private CancellationTokenSource? _detailCts;
    private DiffResult? _result;
    private VolumeNode? _resultA;
    private VolumeNode? _resultB;
    private bool _updating;

    /// <summary>A volume as shown in the A/B selection.</summary>
    private sealed class Choice(VolumeNode volume)
    {
        public VolumeNode Volume { get; } = volume;

        public string Display
        {
            get
            {
                var text = $"{Path.GetFileName(Volume.Session.SourcePath)} · {Volume.Title}";
                return Volume.CanUnlock ? Loc.T("cmp.locked", text) : text;
            }
        }
    }

    internal CompareWindow(IEnumerable<ImageSession> sessions, VolumeNode? current)
    {
        InitializeComponent();
        _shared = sessions.ToList();
        FillChoices(current, null);
        UpdatePresetText();
        Closed += (_, _) =>
        {
            _cts?.Cancel();
            _detailCts?.Cancel();
            foreach (var s in _own)
            {
                s.Dispose();
            }
        };
    }

    private IEnumerable<ImageSession> Sessions => _shared.Concat(_own);

    /// <summary>Browsable volumes and volumes that can still be unlocked.</summary>
    private List<Choice> AllChoices() => Sessions
        .SelectMany(s => s.Volumes)
        .Where(v => v.IsBrowsable || v.CanUnlock)
        .Select(v => new Choice(v))
        .ToList();

    private void FillChoices(VolumeNode? selectA, VolumeNode? selectB)
    {
        _updating = true;
        try
        {
            selectA ??= (VolumeA.SelectedItem as Choice)?.Volume;
            selectB ??= (VolumeB.SelectedItem as Choice)?.Volume;
            var choices = AllChoices();
            VolumeA.ItemsSource = choices;
            VolumeB.ItemsSource = choices;
            VolumeA.SelectedItem = choices.FirstOrDefault(c => c.Volume == selectA)
                ?? choices.FirstOrDefault(c => c.Volume.IsBrowsable);

            // B: explicit choice, else the same volume position in another image, else the next browsable volume
            var a = (VolumeA.SelectedItem as Choice)?.Volume;
            VolumeB.SelectedItem = choices.FirstOrDefault(c => c.Volume == selectB)
                ?? choices.FirstOrDefault(c => a != null && c.Volume.Session != a.Session && c.Volume.Title == a.Title)
                ?? choices.FirstOrDefault(c => a != null && c.Volume.Session != a.Session && c.Volume.IsBrowsable)
                ?? choices.FirstOrDefault(c => c.Volume != a && c.Volume.IsBrowsable);
        }
        finally
        {
            _updating = false;
        }

        UpdatePresetText();
    }

    private void UpdatePresetText()
    {
        var unix = new[] { VolumeA.SelectedItem, VolumeB.SelectedItem }.OfType<Choice>().Any(c => c.Volume.HasUnixMetadata);
        IgnoreSystemBox.Content = Loc.T("cmp.ignoreSystem", Loc.T(unix ? "cmp.presetLinux" : "cmp.presetWindows"));
    }

    private void Volume_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || sender is not ComboBox box || box.SelectedItem is not Choice choice)
        {
            return;
        }

        if (choice.Volume.CanUnlock)
        {
            var dlg = new UnlockWindow(choice.Volume) { Owner = this };
            var unlocked = dlg.ShowDialog() == true ? dlg.Result.FirstOrDefault(v => v.IsBrowsable) : null;
            if (box == VolumeA)
            {
                FillChoices(unlocked, null);
            }
            else
            {
                FillChoices(null, unlocked);
            }

            if (unlocked == null)
            {
                box.SelectedItem = null;
            }
        }

        UpdatePresetText();
    }

    private void Swap_Click(object sender, RoutedEventArgs e)
    {
        var a = (VolumeA.SelectedItem as Choice)?.Volume;
        var b = (VolumeB.SelectedItem as Choice)?.Volume;
        _updating = true;
        VolumeA.SelectedItem = ((List<Choice>)VolumeA.ItemsSource).FirstOrDefault(c => c.Volume == b);
        VolumeB.SelectedItem = ((List<Choice>)VolumeB.ItemsSource).FirstOrDefault(c => c.Volume == a);
        _updating = false;
    }

    private async void AddImage_Click(object sender, RoutedEventArgs e) => await AddImageAsync();

    /// <summary>Asks for another image and selects it as B.</summary>
    internal async Task AddImageAsync()
    {
        var dlg = new OpenFileDialog
        {
            Title = Loc.T("cmp.addImage").TrimEnd('…'),
            Filter = Loc.T("open.filter") + "|" + string.Join(";", ShellIntegration.ImageExtensions.Select(x => "*" + x)) + ";*.vma.lzo|" + Loc.T("open.allFiles") + "|*.*",
        };
        if (dlg.ShowDialog(this) != true)
        {
            return;
        }

        var existing = Sessions.FirstOrDefault(s => string.Equals(s.SourcePath, Path.GetFullPath(dlg.FileName), StringComparison.OrdinalIgnoreCase));
        if (existing == null)
        {
            try
            {
                StatusText.Text = dlg.FileName;
                existing = await Task.Run(() => ImageSession.Open(dlg.FileName));
                _own.Add(existing);
                StatusText.Text = "";
            }
            catch (Exception ex)
            {
                StatusText.Text = ex.Message;
                return;
            }
        }

        // A new image is usually the "after" state: select it as B.
        var target = existing.Volumes.FirstOrDefault(v => v.IsBrowsable) ?? existing.Volumes.FirstOrDefault(v => v.CanUnlock);
        FillChoices(null, target);
    }

    private async void Start_Click(object sender, RoutedEventArgs e) => await StartAsync();

    /// <summary>Test hook: runs the comparison and selects an entry (for automated screenshots).</summary>
    internal async Task RunTestAsync(bool thorough, string? select)
    {
        ThoroughRadio.IsChecked = thorough;
        if (select == "-")
        {
            return; // only the setup view
        }

        await StartAsync();
        var row = _rows.FirstOrDefault(r => r.Item.Path == select) ?? _rows.FirstOrDefault(r => r.Kind == DiffKind.Modified);
        if (row != null)
        {
            ResultList.SelectedItem = row;
            ResultList.ScrollIntoView(row);
            await Task.Delay(800);
        }
    }

    private async Task StartAsync()
    {
        var a = (VolumeA.SelectedItem as Choice)?.Volume;
        var b = (VolumeB.SelectedItem as Choice)?.Volume;
        if (a is not { IsBrowsable: true } || b is not { IsBrowsable: true })
        {
            StatusText.Text = Loc.T("cmp.selectBoth");
            return;
        }

        if (a == b)
        {
            StatusText.Text = Loc.T("cmp.same");
            return;
        }

        var patterns = new List<string>();
        if (IgnoreSystemBox.IsChecked == true)
        {
            patterns.AddRange(a.HasUnixMetadata || b.HasUnixMetadata ? DiffFilter.LinuxPreset : DiffFilter.WindowsPreset);
        }

        patterns.AddRange(IgnoreBox.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        var options = new DiffOptions { Mode = ThoroughRadio.IsChecked == true ? DiffMode.Thorough : DiffMode.Quick, Ignore = patterns };

        _cts = new CancellationTokenSource();
        SetRunning(true);
        var progress = new Progress<DiffProgress>(p =>
        {
            StatusText.Text = DiffText.Progress(p);
            if (p.Phase == DiffPhase.Hash && p.BytesTotal > 0)
            {
                Progress.IsIndeterminate = false;
                Progress.Value = p.BytesDone * 1000.0 / p.BytesTotal;
            }
        });
        try
        {
            var ct = _cts.Token;
            var result = await Task.Run(() => DiffEngine.Compare(a, b, options, progress, ct), ct);
            ShowResult(result, a, b);
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = Loc.T("cmp.cancelled");
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
        }
        finally
        {
            SetRunning(false);
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();

    private void SetRunning(bool running)
    {
        StartButton.IsEnabled = !running;
        CancelButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        Progress.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        Progress.IsIndeterminate = true;
        SetupExpander.IsEnabled = !running;
    }

    private void ShowResult(DiffResult result, VolumeNode a, VolumeNode b)
    {
        _result = result;
        _resultA = a;
        _resultB = b;
        _rows.Clear();
        _rows.AddRange(result.Items.Select(i => new DiffRow(i)));
        ShowAdded.Content = $"{DiffExport.KindLabel(DiffKind.Added)} ({result.Count(DiffKind.Added):N0})";
        ShowRemoved.Content = $"{DiffExport.KindLabel(DiffKind.Removed)} ({result.Count(DiffKind.Removed):N0})";
        ShowModified.Content = $"{DiffExport.KindLabel(DiffKind.Modified)} ({result.Count(DiffKind.Modified):N0})";
        ShowMetadata.Content = $"{DiffExport.KindLabel(DiffKind.MetadataChanged)} ({result.Count(DiffKind.MetadataChanged):N0})";
        ResultList.ItemsSource = _rows;
        CollectionViewSource.GetDefaultView(_rows).Filter = Matches;
        ResultPanel.Visibility = Visibility.Visible;
        SetupExpander.IsExpanded = false;

        var summary = Loc.T("diff.summary", result.Count(DiffKind.Added), result.Count(DiffKind.Removed),
            result.Count(DiffKind.Modified), result.Count(DiffKind.MetadataChanged), result.Unchanged);
        var mode = Loc.T(result.Mode == DiffMode.Thorough ? "diff.thorough" : "diff.quick");
        StatusText.Text = (result.Items.Count == 0 ? Loc.T("cmp.noChanges") + " · " : "")
            + Loc.T("cmp.duration", summary + " · " + mode, DiffText.FormatDuration(result.Duration))
            + (result.Errors.Count > 0 ? " · " + Loc.T("cmp.errorsShort", result.Errors.Count) : "");
        ClearDetail();
    }

    private bool Matches(object o)
    {
        if (o is not DiffRow r)
        {
            return false;
        }

        var visible = r.Kind switch
        {
            DiffKind.Added => ShowAdded.IsChecked == true,
            DiffKind.Removed => ShowRemoved.IsChecked == true,
            DiffKind.Modified => ShowModified.IsChecked == true,
            _ => ShowMetadata.IsChecked == true,
        };
        var filter = FilterBox.Text.Trim();
        return visible && (filter.Length == 0 || r.PathText.Contains(filter, StringComparison.OrdinalIgnoreCase));
    }

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        if (FilterHint != null)
        {
            FilterHint.Visibility = FilterBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        if (ResultList.ItemsSource != null)
        {
            CollectionViewSource.GetDefaultView(_rows).Refresh();
        }
    }

    private void ClearDetail()
    {
        DetailTitle.Text = Loc.T("cmp.selectItem");
        DetailStatus.Text = "";
        DetailGrid.Children.Clear();
        DetailGrid.RowDefinitions.Clear();
        LineInfo.Text = "";
        LineList.ItemsSource = null;
    }

    private async void ResultList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _detailCts?.Cancel();
        if (ResultList.SelectedItem is not DiffRow row)
        {
            ClearDetail();
            return;
        }

        var item = row.Item;
        DetailTitle.Text = row.PathText;
        DetailStatus.Text = row.StatusText + (row.ChangeText.Length > 0 ? " · " + row.ChangeText : "");
        DetailGrid.Children.Clear();
        DetailGrid.RowDefinitions.Clear();
        AddDetailRow("", "A", "B", false, header: true);
        foreach (var (label, va, vb, differs) in DiffDetails.Rows(item))
        {
            AddDetailRow(label, va, vb, differs);
        }

        LineList.ItemsSource = null;
        LineInfo.Text = "";
        if (item.Type != EntryType.File || item.Kind == DiffKind.MetadataChanged)
        {
            return;
        }

        var cts = _detailCts = new CancellationTokenSource();
        var a = item.A != null ? _resultA : null;
        var b = item.B != null ? _resultB : null;
        try
        {
            var (outcome, lines) = await Task.Run(() => TextDiff.Build(a, b, item.Path), cts.Token);
            if (cts.IsCancellationRequested)
            {
                return;
            }

            LineInfo.Text = outcome switch
            {
                TextDiff.Outcome.Binary => Loc.T("cmp.binary"),
                TextDiff.Outcome.TooLarge => Loc.T("cmp.tooLarge"),
                _ => "",
            };
            LineList.ItemsSource = lines.Select(l => new DiffLineRow(l)).ToList();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            LineInfo.Text = ex.Message;
        }
    }

    private void AddDetailRow(string label, string a, string b, bool differs, bool header = false)
    {
        var row = DetailGrid.RowDefinitions.Count;
        DetailGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var weight = header || differs ? FontWeights.SemiBold : FontWeights.Normal;
        var cells = new[]
        {
            new TextBlock { Text = label, Style = (Style)FindResource("Label") },
            new TextBlock { Text = a, Style = (Style)FindResource("Value"), FontWeight = weight },
            new TextBlock { Text = b, Style = (Style)FindResource("Value"), FontWeight = weight },
        };
        if (label == "SHA-256")
        {
            cells[1].FontFamily = cells[2].FontFamily = (System.Windows.Media.FontFamily)FindResource("MonoFont");
            cells[1].FontSize = cells[2].FontSize = 11;
            cells[1].TextWrapping = cells[2].TextWrapping = TextWrapping.Wrap;
        }

        for (var c = 0; c < 3; c++)
        {
            Grid.SetRow(cells[c], row);
            Grid.SetColumn(cells[c], c);
            DetailGrid.Children.Add(cells[c]);
        }
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.PlacementTarget = button;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }

    private void ExportPdf_Click(object sender, RoutedEventArgs e) => Export("pdf", "PDF|*.pdf", (r, s) => DiffReport.WritePdf(r, s));

    private void ExportHtml_Click(object sender, RoutedEventArgs e) => Export("html", "HTML|*.html", (r, s) => DiffReport.WriteHtml(r, s));

    private void ExportCsv_Click(object sender, RoutedEventArgs e) => Export("csv", "CSV|*.csv", DiffExport.WriteCsv);

    private void ExportJson_Click(object sender, RoutedEventArgs e) => Export("json", "JSON|*.json", DiffExport.WriteJson);

    private async void Export(string ext, string filter, Action<DiffResult, Stream> write)
    {
        if (_result is not { } result)
        {
            return;
        }

        var name = $"{Path.GetFileNameWithoutExtension(result.ImageA)}-vs-{Path.GetFileNameWithoutExtension(result.ImageB)}.{ext}";
        var dlg = new SaveFileDialog { FileName = name, Filter = filter + "|" + Loc.T("open.allFiles") + "|*.*", DefaultExt = ext };
        if (dlg.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            await Task.Run(() =>
            {
                using var f = File.Create(dlg.FileName);
                write(result, f);
            });
            StatusText.Text = Loc.T("cmp.exported", dlg.FileName);
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
        }
    }
}
