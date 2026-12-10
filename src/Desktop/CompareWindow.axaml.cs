using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using VirtualDiskInspector.Core;
using VirtualDiskInspector.Core.Diff;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Desktop;

/// <summary>
/// Compares two volumes (of the same or different images) and shows added, removed and changed entries with details and
/// a line diff for text files. Uses the sessions of the main window and may open further images of its own.
/// </summary>
public partial class CompareWindow : Window
{
    private readonly List<ImageSession> _shared = [];
    private readonly List<ImageSession> _own = [];
    private readonly List<DiffRow> _rows = [];
    private CancellationTokenSource? _cts;
    private CancellationTokenSource? _detailCts;
    private DiffResult? _result;
    private VolumeNode? _resultA;
    private VolumeNode? _resultB;
    private bool _updating;

    /// <summary>A volume as shown in the A/B selection.</summary>
    public sealed class Choice(VolumeNode volume)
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

    public CompareWindow()
    {
        InitializeComponent();
    }

    internal CompareWindow(IEnumerable<ImageSession> sessions, VolumeNode? current)
        : this()
    {
        _shared.AddRange(sessions);
        FillChoices(current, null);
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

    private async void Volume_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_updating || sender is not ComboBox box || box.SelectedItem is not Choice choice)
        {
            return;
        }

        if (choice.Volume.CanUnlock)
        {
            var dlg = new UnlockWindow(choice.Volume);
            var unlocked = await dlg.ShowDialog<bool>(this) ? dlg.Result.FirstOrDefault(v => v.IsBrowsable) : null;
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

    private void Swap_Click(object? sender, RoutedEventArgs e)
    {
        var a = VolumeA.SelectedItem;
        var b = VolumeB.SelectedItem;
        _updating = true;
        VolumeA.SelectedItem = b;
        VolumeB.SelectedItem = a;
        _updating = false;
    }

    private async void AddImage_Click(object? sender, RoutedEventArgs e) => await AddImageAsync();

    /// <summary>Asks for another image and selects it as B.</summary>
    internal async Task AddImageAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Loc.T("cmp.addImage").TrimEnd('…'),
            FileTypeFilter =
            [
                new FilePickerFileType(Loc.T("open.filter")) { Patterns = [.. LinuxShell.ImageExtensions.Select(x => "*" + x), "*.vma.lzo"] },
                new FilePickerFileType(Loc.T("open.allFiles")) { Patterns = ["*"] },
            ],
        });
        var path = files.Select(f => f.TryGetLocalPath()).FirstOrDefault(p => p != null);
        if (path == null)
        {
            return;
        }

        var existing = Sessions.FirstOrDefault(s => s.SourcePath == Path.GetFullPath(path));
        if (existing == null)
        {
            try
            {
                StatusText.Text = path;
                existing = await Task.Run(() => ImageSession.Open(path));
                _own.Add(existing);
                StatusText.Text = "";
            }
            catch (Exception ex)
            {
                StatusText.Text = ex.Message;
                return;
            }
        }

        var target = existing.Volumes.FirstOrDefault(v => v.IsBrowsable) ?? existing.Volumes.FirstOrDefault(v => v.CanUnlock);
        FillChoices(null, target);
    }

    private async void Start_Click(object? sender, RoutedEventArgs e) => await StartAsync();

    /// <summary>Test hook: runs the comparison and selects an entry (for automated screenshots).</summary>
    internal async Task RunTestAsync(bool thorough, string? select)
    {
        ThoroughRadio.IsChecked = thorough;
        QuickRadio.IsChecked = !thorough;
        if (select == "-")
        {
            return;
        }

        await StartAsync();
        var row = _rows.FirstOrDefault(r => r.Item.Path == select) ?? _rows.FirstOrDefault(r => r.Kind == DiffKind.Modified);
        if (row != null)
        {
            ResultList.SelectedItem = row;
            ResultList.ScrollIntoView(row, null);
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

        patterns.AddRange((IgnoreBox.Text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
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

    private void Cancel_Click(object? sender, RoutedEventArgs e) => _cts?.Cancel();

    private void SetRunning(bool running)
    {
        StartButton.IsEnabled = !running;
        CancelButton.IsVisible = running;
        Progress.IsVisible = running;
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
        ApplyFilter();
        ResultPanel.IsVisible = true;
        SetupExpander.IsExpanded = false;

        var summary = Loc.T("diff.summary", result.Count(DiffKind.Added), result.Count(DiffKind.Removed),
            result.Count(DiffKind.Modified), result.Count(DiffKind.MetadataChanged), result.Unchanged);
        var mode = Loc.T(result.Mode == DiffMode.Thorough ? "diff.thorough" : "diff.quick");
        StatusText.Text = (result.Items.Count == 0 ? Loc.T("cmp.noChanges") + " · " : "")
            + Loc.T("cmp.duration", summary + " · " + mode, DiffText.FormatDuration(result.Duration))
            + (result.Errors.Count > 0 ? " · " + Loc.T("cmp.errorsShort", result.Errors.Count) : "");
        ClearDetail();
    }

    private void ApplyFilter()
    {
        var filter = (FilterBox.Text ?? "").Trim();
        ResultList.ItemsSource = _rows.Where(r => (r.Kind switch
            {
                DiffKind.Added => ShowAdded.IsChecked == true,
                DiffKind.Removed => ShowRemoved.IsChecked == true,
                DiffKind.Modified => ShowModified.IsChecked == true,
                _ => ShowMetadata.IsChecked == true,
            }) && (filter.Length == 0 || r.PathText.Contains(filter, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    private void Filter_Click(object? sender, RoutedEventArgs e) => ApplyFilter();

    private void Filter_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_result != null)
        {
            ApplyFilter();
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

    private async void ResultList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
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
        AddDetailRow("", "A", "B", true);
        foreach (var (label, va, vb, differs) in DiffDetails.Rows(item))
        {
            AddDetailRow(label, va, vb, differs, mono: label == "SHA-256");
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

    private void AddDetailRow(string label, string a, string b, bool bold, bool mono = false)
    {
        var row = DetailGrid.RowDefinitions.Count;
        DetailGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var cells = new[]
        {
            new TextBlock { Text = label, Classes = { "label" } },
            new TextBlock { Text = a, Classes = { "value" }, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal },
            new TextBlock { Text = b, Classes = { "value" }, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal },
        };
        if (mono && this.TryFindResource("MonoFont", out var font) && font is FontFamily ff)
        {
            cells[1].FontFamily = cells[2].FontFamily = ff;
            cells[1].FontSize = cells[2].FontSize = 11;
        }

        for (var c = 0; c < 3; c++)
        {
            Grid.SetRow(cells[c], row);
            Grid.SetColumn(cells[c], c);
            cells[c].VerticalAlignment = VerticalAlignment.Top;
            DetailGrid.Children.Add(cells[c]);
        }
    }

    private void ExportPdf_Click(object? sender, RoutedEventArgs e) => Export("pdf", "PDF", DiffReport.WritePdf);

    private void ExportHtml_Click(object? sender, RoutedEventArgs e) => Export("html", "HTML", DiffReport.WriteHtml);

    private void ExportCsv_Click(object? sender, RoutedEventArgs e) => Export("csv", "CSV", DiffExport.WriteCsv);

    private void ExportJson_Click(object? sender, RoutedEventArgs e) => Export("json", "JSON", DiffExport.WriteJson);

    private async void Export(string ext, string typeName, Action<DiffResult, Stream> write)
    {
        if (_result is not { } result)
        {
            return;
        }

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Loc.T("cmp.export"),
            SuggestedFileName = $"{Path.GetFileNameWithoutExtension(result.ImageA)}-vs-{Path.GetFileNameWithoutExtension(result.ImageB)}.{ext}",
            DefaultExtension = ext,
            FileTypeChoices = [new FilePickerFileType(typeName) { Patterns = ["*." + ext] }],
        });
        var path = file?.TryGetLocalPath();
        if (path == null)
        {
            return;
        }

        try
        {
            await Task.Run(() =>
            {
                using var f = File.Create(path);
                write(result, f);
            });
            StatusText.Text = Loc.T("cmp.exported", path);
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
        }
    }
}
