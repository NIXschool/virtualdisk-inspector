using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using VirtualDiskInspector.Core;

namespace VirtualDiskInspector.App;

public partial class MainWindow : Window
{
    private sealed record Location(ImageSession Session, VolumeNode? Volume, string Path);

    private const long DragByteLimit = 500L * 1024 * 1024;
    private const int DragFileLimit = 5000;

    private readonly List<ImageSession> _sessions = [];
    private readonly AppSettings _settings = AppSettings.Load();
    private readonly Stack<Location> _back = new();
    private readonly Stack<Location> _forward = new();
    private readonly Dictionary<GridViewColumn, string> _columnTitles = [];
    private readonly GridViewColumn _folderColumn;

    private ObservableCollection<RowItem> _items = [];
    private Location? _current;
    private bool _searchMode;
    private int _navVersion;
    private bool _suppressTreeNav;
    private string _sortKey = "Name";
    private bool _sortDesc;
    private CancellationTokenSource? _previewCts;
    private CancellationTokenSource? _opCts;
    private Point _dragStart;
    private bool _dragArmed;

    public MainWindow()
    {
        InitializeComponent();
        foreach (var c in Columns.Columns)
        {
            _columnTitles[c] = (string)c.Header;
        }

        _folderColumn = new GridViewColumn { Header = "Ordner", Width = 260, DisplayMemberBinding = new System.Windows.Data.Binding(nameof(RowItem.FolderText)) };
        _columnTitles[_folderColumn] = "Ordner";
        List.ItemsSource = _items;
        SearchBox.TextChanged += (_, _) => SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        PreviewKeyDown += Window_PreviewKeyDown;
        PreviewMouseUp += Window_PreviewMouseUp;
        PreviewMouseDown += (_, e) => e.Handled |= e.ChangedButton is MouseButton.XButton1 or MouseButton.XButton2;
        Closing += Window_Closing;
        UpdateSortHeaders();
    }

    private VolumeNode? CurrentVolume => _current?.Volume;

    private bool IsBusy => _opCts != null;

    // ───────────────────────────── Opening images ─────────────────────────────

    public async Task OpenImagesAsync(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            var existing = _sessions.FirstOrDefault(s => string.Equals(s.SourcePath, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                await NavigateAsync(DefaultLocation(existing));
                continue;
            }

            SetStatus($"Öffne {Path.GetFileName(path)} …");
            Mouse.OverrideCursor = Cursors.AppStarting;
            try
            {
                var session = await Task.Run(() => ImageSession.Open(path));
                _sessions.Add(session);
                AddSessionToTree(session);
                WelcomePanel.Visibility = Visibility.Collapsed;
                _settings.LastOpenDir = Path.GetDirectoryName(session.SourcePath);
                await NavigateAsync(DefaultLocation(session));
                if (session.Warnings.Count > 0)
                {
                    MessageBox.Show(this, string.Join(Environment.NewLine, session.Warnings), "Hinweise beim Öffnen", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                SetStatus("Öffnen fehlgeschlagen.");
                MessageBox.Show(this, $"{Path.GetFileName(path)} konnte nicht geöffnet werden:\n\n{ex.Message}", "VirtualDisk Inspector", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                Mouse.OverrideCursor = null;
            }
        }
    }

    /// <summary>Single readable volume → straight into it; otherwise show the volume overview.</summary>
    private static Location DefaultLocation(ImageSession s)
    {
        var browsable = s.Volumes.Where(v => v.IsBrowsable).ToList();
        if (browsable.Count == 0)
        {
            return new Location(s, null, "");
        }

        // Prefer the volume that looks like a root file system.
        var root = browsable.FirstOrDefault(v => SafeExists(v, "\\etc") && SafeExists(v, "\\usr"))
                   ?? browsable.FirstOrDefault(v => SafeExists(v, "\\Windows"));
        return browsable.Count == 1 ? new Location(s, browsable[0], PathUtil.Root)
            : root != null ? new Location(s, root, PathUtil.Root)
            : new Location(s, null, "");
    }

    private static bool SafeExists(VolumeNode v, string path)
    {
        try
        {
            return v.DirectoryExists(path);
        }
        catch
        {
            return false;
        }
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Virtuelle Festplatte öffnen",
            Multiselect = true,
            Filter = "Virtuelle Festplatten|" + string.Join(";", ShellIntegration.ImageExtensions.Select(x => "*" + x)) + "|Alle Dateien|*.*",
        };
        if (_settings.LastOpenDir != null && Directory.Exists(_settings.LastOpenDir))
        {
            dlg.InitialDirectory = _settings.LastOpenDir;
        }

        if (dlg.ShowDialog(this) == true)
        {
            _ = OpenImagesAsync(dlg.FileNames);
        }
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = GetDroppedImages(e).Count > 0 ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        var files = GetDroppedImages(e);
        if (files.Count > 0)
        {
            _ = OpenImagesAsync(files);
        }
    }

    private static List<string> GetDroppedImages(DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetData(DataFormats.FileDrop) is not string[] files)
        {
            return [];
        }

        // Ignore our own drag-out (temp files) being dropped back onto the window.
        return files.Where(f => File.Exists(f) && !f.StartsWith(ShellIntegration.TempRoot, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    // ───────────────────────────── Tree ─────────────────────────────

    private static readonly string PlaceholderHeader = "…";

    private void AddSessionToTree(ImageSession session)
    {
        var root = MakeTreeItem(Glyphs.Image, FileKinds.ArchiveBrush, session.DisplayName, new TreeTag(session, null, null), lazy: false);
        root.ToolTip = session.SourcePath + Environment.NewLine + string.Join(Environment.NewLine, session.Disks.Select(d => $"{d.Label} [{d.Format}] {PathUtil.FormatSize(d.Capacity)}"));
        var closeItem = new MenuItem { Header = "Image schließen" };
        closeItem.Click += (_, _) => CloseSession(session);
        root.ContextMenu = new ContextMenu { Items = { closeItem } };

        // Several disks (e.g. OVF with two VMDKs): group partitions below their disk; LVM volumes stay on top level.
        var diskItems = new Dictionary<string, TreeViewItem>();
        if (session.Disks.Count > 1)
        {
            foreach (var d in session.Disks)
            {
                var di = MakeTreeItem(Glyphs.Disk, FileKinds.MutedBrush, $"{d.Label} · {PathUtil.FormatSize(d.Capacity)}", new TreeTag(session, null, null), lazy: false);
                di.ToolTip = $"{d.Label} [{d.Format}] {PathUtil.FormatSize(d.Capacity)}";
                di.IsExpanded = true;
                diskItems[d.Label] = di;
                root.Items.Add(di);
            }
        }

        foreach (var vol in session.Volumes)
        {
            var glyph = vol.IsBrowsable ? Glyphs.Volume : vol.FileSystemType?.Contains("verschl") == true ? Glyphs.Lock : Glyphs.Volume;
            var parent = vol.DiskLabel != null && diskItems.TryGetValue(vol.DiskLabel, out var dItem) ? dItem : root;
            var item = MakeTreeItem(glyph, vol.IsBrowsable ? FileKinds.VolumeBrush : FileKinds.MutedBrush,
                parent == root ? vol.Title : vol.ShortTitle, new TreeTag(session, vol, PathUtil.Root), vol.IsBrowsable);
            item.ToolTip = vol.Error ?? (vol.IsBrowsable ? vol.Identity : $"{vol.FileSystemType ?? "Unbekanntes Dateisystem"} – Inhalt nicht durchsuchbar");
            var menu = new ContextMenu();
            if (vol.IsBrowsable)
            {
                var extractAll = new MenuItem { Header = "Komplettes Volume entpacken…" };
                extractAll.Click += (_, _) => ExtractWholeVolume(vol);
                menu.Items.Add(extractAll);
            }

            var raw = new MenuItem { Header = "Als Rohabbild (.img) speichern…" };
            raw.Click += (_, _) => ExportRawVolume(vol);
            menu.Items.Add(raw);
            item.ContextMenu = menu;
            parent.Items.Add(item);
        }

        root.IsExpanded = true;
        Tree.Items.Add(root);
    }

    private TreeViewItem MakeTreeItem(string glyph, Brush brush, string text, TreeTag tag, bool lazy)
    {
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(new TextBlock { Text = glyph, Foreground = brush, Style = (Style)FindResource("Glyph"), Margin = new Thickness(0, 0, 7, 0) });
        header.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        var item = new TreeViewItem { Header = header, Tag = tag };
        if (lazy)
        {
            item.Items.Add(new TreeViewItem { Header = PlaceholderHeader });
            item.Expanded += TreeItem_Expanded;
        }

        return item;
    }

    private void TreeItem_Expanded(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, sender))
        {
            EnsureTreeChildren((TreeViewItem)sender);
        }
    }

    private void EnsureTreeChildren(TreeViewItem item)
    {
        if (item.Items.Count != 1 || item.Items[0] is not TreeViewItem { Tag: null } || item.Tag is not TreeTag { Volume: { } vol, Path: { } path } tag)
        {
            return;
        }

        item.Items.Clear();
        try
        {
            foreach (var dir in vol.ListDirectories(path).OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
            {
                item.Items.Add(MakeTreeItem(Glyphs.Folder, FileKinds.FolderBrush, dir.Name, tag with { Path = dir.Path }, lazy: true));
            }
        }
        catch (Exception ex)
        {
            SetStatus("Ordner konnte nicht gelesen werden: " + ex.Message);
        }
    }

    private void Tree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (_suppressTreeNav || e.NewValue is not TreeViewItem { Tag: TreeTag tag })
        {
            return;
        }

        if (tag.Volume is { IsBrowsable: false })
        {
            ShowVolumePreview(tag.Volume);
            return;
        }

        _ = NavigateAsync(new Location(tag.Session, tag.Volume, tag.Path ?? ""), revealInTree: false);
    }

    private void RevealInTree(Location loc)
    {
        var sessionItem = Tree.Items.OfType<TreeViewItem>().FirstOrDefault(i => i.Tag is TreeTag t && t.Session == loc.Session);
        if (sessionItem == null)
        {
            return;
        }

        var target = sessionItem;
        if (loc.Volume != null)
        {
            target = sessionItem.Items.OfType<TreeViewItem>()
                .SelectMany(i => i.Tag is TreeTag { Volume: null } ? i.Items.OfType<TreeViewItem>().Prepend(i) : [i])
                .FirstOrDefault(i => i.Tag is TreeTag t && t.Volume == loc.Volume) ?? sessionItem;
            if (target != sessionItem && !PathUtil.IsRoot(loc.Path))
            {
                var acc = "";
                foreach (var part in loc.Path.Split('\\', StringSplitOptions.RemoveEmptyEntries))
                {
                    acc += "\\" + part;
                    EnsureTreeChildren(target);
                    target.IsExpanded = true;
                    var next = target.Items.OfType<TreeViewItem>().FirstOrDefault(i => i.Tag is TreeTag t && t.Path == acc);
                    if (next == null)
                    {
                        break;
                    }

                    target = next;
                }
            }
        }

        _suppressTreeNav = true;
        try
        {
            target.IsSelected = true;
        }
        finally
        {
            _suppressTreeNav = false;
        }

        Dispatcher.BeginInvoke(() => target.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void CloseSession(ImageSession session)
    {
        if (IsBusy)
        {
            MessageBox.Show(this, "Bitte zuerst den laufenden Vorgang beenden.", Title);
            return;
        }

        var item = Tree.Items.OfType<TreeViewItem>().FirstOrDefault(i => i.Tag is TreeTag t && t.Session == session);
        if (item != null)
        {
            Tree.Items.Remove(item);
        }

        _sessions.Remove(session);
        Purge(_back, session);
        Purge(_forward, session);
        if (_current?.Session == session)
        {
            _current = null;
            _items = [];
            List.ItemsSource = _items;
            PathBox.Text = "";
            ClearPreview();
            if (_sessions.Count > 0)
            {
                _ = NavigateAsync(DefaultLocation(_sessions[0]));
            }
        }

        session.Dispose();
        WelcomePanel.Visibility = _sessions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateButtons();
        SetStatus("Bereit");
    }

    private static void Purge(Stack<Location> stack, ImageSession session)
    {
        var keep = stack.Where(l => l.Session != session).Reverse().ToList();
        stack.Clear();
        foreach (var l in keep)
        {
            stack.Push(l);
        }
    }

    private void CloseAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var s in _sessions.ToList())
        {
            CloseSession(s);
        }
    }

    // ───────────────────────────── Navigation ─────────────────────────────

    private async Task NavigateAsync(Location loc, bool addHistory = true, bool revealInTree = true, string? selectName = null)
    {
        var version = ++_navVersion;
        ExitSearchMode();
        List<RowItem> rows;
        try
        {
            if (loc.Volume == null)
            {
                rows = loc.Session.Volumes.Select(v => new RowItem(v)).ToList();
            }
            else
            {
                var vol = loc.Volume;
                var entries = await Task.Run(() => vol.List(loc.Path));
                rows = entries.Select(e => new RowItem(e, false)).ToList();
            }
        }
        catch (Exception ex)
        {
            SetStatus("Fehler: " + ex.Message);
            MessageBox.Show(this, "Ordner konnte nicht gelesen werden:\n\n" + ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (version != _navVersion)
        {
            return;
        }

        if (addHistory && _current != null && _current != loc)
        {
            _back.Push(_current);
            _forward.Clear();
        }

        _current = loc;
        _items = new ObservableCollection<RowItem>(Sort(rows));
        List.ItemsSource = _items;
        PathBox.Text = loc.Volume == null ? loc.Session.DisplayName : PathUtil.ToUnix(loc.Path);
        Title = $"{(loc.Volume == null ? loc.Session.DisplayName : PathUtil.ToUnix(loc.Path))} – VirtualDisk Inspector";
        UpdateButtons();
        UpdateListStatus();
        if (revealInTree)
        {
            RevealInTree(loc);
        }

        var select = selectName != null ? _items.FirstOrDefault(r => r.Name == selectName) : null;
        if (select != null)
        {
            List.SelectedItem = select;
            List.ScrollIntoView(select);
            (List.ItemContainerGenerator.ContainerFromItem(select) as ListViewItem)?.Focus();
        }
        else
        {
            if (_items.Count > 0)
            {
                List.ScrollIntoView(_items[0]);
            }

            ShowLocationPreview();
        }
    }

    private void UpdateButtons()
    {
        BackButton.IsEnabled = _back.Count > 0;
        ForwardButton.IsEnabled = _forward.Count > 0;
        UpButton.IsEnabled = _current != null && (_current.Volume != null);
        ExtractButton.IsEnabled = _current?.Volume != null || List.SelectedItems.OfType<RowItem>().Any(r => r.Volume?.IsBrowsable == true);
    }

    private void Back_Click(object sender, RoutedEventArgs e) => GoBack();

    private void Forward_Click(object sender, RoutedEventArgs e) => GoForward();

    private void Up_Click(object sender, RoutedEventArgs e) => GoUp();

    private void GoBack()
    {
        if (_back.Count == 0 || _current == null) return;
        _forward.Push(_current);
        _ = NavigateAsync(_back.Pop(), addHistory: false);
    }

    private void GoForward()
    {
        if (_forward.Count == 0 || _current == null) return;
        _back.Push(_current);
        _ = NavigateAsync(_forward.Pop(), addHistory: false);
    }

    private void GoUp()
    {
        if (_current?.Volume == null)
        {
            return;
        }

        if (_searchMode)
        {
            _ = NavigateAsync(_current, addHistory: false);
            return;
        }

        if (PathUtil.IsRoot(_current.Path))
        {
            _ = NavigateAsync(_current with { Volume = null, Path = "" });
            return;
        }

        var name = PathUtil.GetName(_current.Path);
        _ = NavigateAsync(_current with { Path = PathUtil.GetParent(_current.Path) }, selectName: name);
    }

    private void PathBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _current != null)
        {
            PathBox.Text = _current.Volume == null ? _current.Session.DisplayName : PathUtil.ToUnix(_current.Path);
            List.Focus();
            return;
        }

        if (e.Key != Key.Enter || _current == null)
        {
            return;
        }

        var vol = _current.Volume ?? _current.Session.Volumes.FirstOrDefault(v => v.IsBrowsable);
        if (vol == null)
        {
            return;
        }

        var path = PathUtil.FromUnix(PathBox.Text);
        try
        {
            if (vol.DirectoryExists(path))
            {
                _ = NavigateAsync(new Location(_current.Session, vol, path));
            }
            else
            {
                var entry = vol.Stat(path);
                if (entry.Error == null)
                {
                    _ = NavigateAsync(new Location(_current.Session, vol, PathUtil.GetParent(path)), selectName: entry.Name);
                }
                else
                {
                    SetStatus($"Pfad nicht gefunden: {PathUtil.ToUnix(path)}");
                }
            }
        }
        catch (Exception ex)
        {
            SetStatus($"Pfad nicht gefunden: {ex.Message}");
        }
    }

    /// <summary>
    /// Mouse back/forward buttons: back follows the history (last jump), or goes one folder up when there is none.
    /// </summary>
    private void Window_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.XButton1)
        {
            if (_searchMode || _back.Count == 0)
            {
                GoUp();
            }
            else
            {
                GoBack();
            }

            e.Handled = true;
        }
        else if (e.ChangedButton == MouseButton.XButton2)
        {
            GoForward();
            e.Handled = true;
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (mods == ModifierKeys.Alt && key == Key.Left) { GoBack(); e.Handled = true; }
        else if (mods == ModifierKeys.Alt && key == Key.Right) { GoForward(); e.Handled = true; }
        else if (mods == ModifierKeys.Alt && key == Key.Up) { GoUp(); e.Handled = true; }
        else if (mods == ModifierKeys.Control && key == Key.F) { SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; }
        else if (mods == ModifierKeys.Control && key == Key.L) { PathBox.Focus(); PathBox.SelectAll(); e.Handled = true; }
        else if (mods == ModifierKeys.Control && key == Key.E) { Extract_Click(this, new RoutedEventArgs()); e.Handled = true; }
        else if (key == Key.BrowserBack) { if (_back.Count > 0) GoBack(); else GoUp(); e.Handled = true; }
        else if (key == Key.BrowserForward) { GoForward(); e.Handled = true; }
        else if (key == Key.F1) { About_Click(this, new RoutedEventArgs()); e.Handled = true; }
        else if (key == Key.F5 && _current != null) { _ = NavigateAsync(_current, addHistory: false); e.Handled = true; }
        else if (key == Key.Escape && IsBusy) { _opCts?.Cancel(); e.Handled = true; }
    }

    // ───────────────────────────── List ─────────────────────────────

    private IEnumerable<RowItem> Sort(IEnumerable<RowItem> rows)
    {
        Func<RowItem, object> key = _sortKey switch
        {
            "Größe" => r => r.SortSize,
            "Geändert" => r => r.SortDate,
            "Typ" => r => r.TypeText,
            "Rechte" => r => r.ModeText,
            "Besitzer" => r => r.OwnerText,
            "Ordner" => r => r.FolderText,
            _ => r => r.Name,
        };
        IComparer<object> cmp = Comparer<object>.Create((a, b) =>
            a is string sa && b is string sb ? StringComparer.CurrentCultureIgnoreCase.Compare(sa, sb) : Comparer<object>.Default.Compare(a, b));
        var dirsFirst = rows.OrderByDescending(r => r.IsDirectory);
        return _sortDesc ? dirsFirst.ThenByDescending(key, cmp) : dirsFirst.ThenBy(key, cmp);
    }

    private void ListHeader_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not GridViewColumnHeader { Column: { } column } || !_columnTitles.TryGetValue(column, out var title))
        {
            return;
        }

        _sortDesc = _sortKey == title && !_sortDesc;
        _sortKey = title;
        UpdateSortHeaders();
        var selected = List.SelectedItems.OfType<RowItem>().ToList();
        _items = new ObservableCollection<RowItem>(Sort(_items));
        List.ItemsSource = _items;
        foreach (var s in selected)
        {
            List.SelectedItems.Add(s);
        }
    }

    private void UpdateSortHeaders()
    {
        foreach (var (col, title) in _columnTitles)
        {
            col.Header = title == _sortKey ? $"{title} {(_sortDesc ? "▼" : "▲")}" : title;
        }
    }

    private List<RowItem> SelectedRows() => List.SelectedItems.OfType<RowItem>().ToList();

    private List<FsEntry> SelectedEntries() => SelectedRows().Where(r => r.Entry != null).Select(r => r.Entry!).ToList();

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var rows = SelectedRows();
        UpdateButtons();
        ExtractButtonText.Text = rows.Count > 0 ? $"Entpacken ({rows.Count})…" : "Entpacken…";
        if (rows.Count == 0)
        {
            UpdateListStatus();
            ShowLocationPreview();
            return;
        }

        var files = rows.Where(r => r.Entry is { IsDirectory: false }).ToList();
        SetStatus($"{rows.Count} markiert" + (files.Count > 0 ? $" · {PathUtil.FormatSize(files.Sum(f => f.Entry!.Length))} in {files.Count} Datei(en)" : ""));
        if (rows.Count == 1)
        {
            _ = ShowPreviewAsync(rows[0]);
        }
        else
        {
            ShowMultiPreview(rows);
        }
    }

    private void UpdateListStatus()
    {
        if (_current == null)
        {
            SetStatus("Bereit");
            return;
        }

        if (_current.Volume == null)
        {
            SetStatus($"{_current.Session.DisplayName}: {_current.Session.Disks.Count} Disk(s), {_current.Session.Volumes.Count} Volume(s)");
            return;
        }

        var dirs = _items.Count(r => r.IsDirectory);
        var files = _items.Count - dirs;
        var size = _items.Where(r => r.Entry is { IsDirectory: false }).Sum(r => r.Entry!.Length);
        SetStatus($"{_items.Count} Elemente · {dirs} Ordner · {files} Dateien ({PathUtil.FormatSize(size)})");
    }

    private void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject) is { DataContext: RowItem row })
        {
            Activate(row);
        }
    }

    private void List_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && List.SelectedItem is RowItem row)
        {
            Activate(row);
            e.Handled = true;
        }
        else if (e.Key == Key.Back)
        {
            GoUp();
            e.Handled = true;
        }
    }

    private void Activate(RowItem row)
    {
        if (_current == null)
        {
            return;
        }

        if (row.Volume != null)
        {
            if (row.Volume.IsBrowsable)
            {
                _ = NavigateAsync(new Location(_current.Session, row.Volume, PathUtil.Root));
            }

            return;
        }

        var entry = row.Entry!;
        if (entry.IsDirectory)
        {
            _ = NavigateAsync(_current with { Path = entry.Path });
        }
        else if (entry.Error == null && !entry.IsSpecial)
        {
            _ = OpenEntryAsync(entry, withDialog: false);
        }
    }

    private async Task OpenEntryAsync(FsEntry entry, bool withDialog)
    {
        var vol = CurrentVolume;
        if (vol == null)
        {
            return;
        }

        SetStatus($"Öffne {entry.Name} …");
        try
        {
            var dir = ShellIntegration.NewTempDir();
            await Task.Run(() => new Extractor(vol).Extract([entry], dir));
            var file = Directory.EnumerateFiles(dir).FirstOrDefault();
            if (file == null)
            {
                throw new IOException("Datei konnte nicht entpackt werden.");
            }

            if (withDialog)
            {
                ShellIntegration.OpenWithDialog(file);
            }
            else
            {
                try
                {
                    ShellIntegration.OpenWithDefaultApp(file);
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    ShellIntegration.OpenWithDialog(file); // no associated program
                }
            }

            SetStatus($"{entry.Name} geöffnet (temporäre Kopie).");
        }
        catch (Exception ex)
        {
            SetStatus("Öffnen fehlgeschlagen.");
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ListMenu_Opened(object sender, RoutedEventArgs e)
    {
        var rows = SelectedRows();
        var single = rows.Count == 1 ? rows[0] : null;
        MenuOpen.IsEnabled = single != null;
        MenuOpenWith.IsEnabled = single?.Entry is { IsDirectory: false, Error: null };
        MenuExtract.IsEnabled = ExtractButton.IsEnabled;
        MenuShowFolder.Visibility = _searchMode ? Visibility.Visible : Visibility.Collapsed;
    }

    private void MenuOpen_Click(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is RowItem row)
        {
            Activate(row);
        }
    }

    private void MenuOpenWith_Click(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is RowItem { Entry: { IsDirectory: false } entry })
        {
            _ = OpenEntryAsync(entry, withDialog: true);
        }
    }

    private void MenuShowFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_current != null && List.SelectedItem is RowItem { Entry: { } entry })
        {
            _ = NavigateAsync(_current with { Path = PathUtil.GetParent(entry.Path) }, selectName: entry.Name);
        }
    }

    private void MenuCopyPath_Click(object sender, RoutedEventArgs e)
    {
        var paths = SelectedEntries().Select(x => x.UnixPath).ToList();
        if (paths.Count > 0)
        {
            Clipboard.SetText(string.Join(Environment.NewLine, paths));
            SetStatus(paths.Count == 1 ? $"Kopiert: {paths[0]}" : $"{paths.Count} Pfade kopiert.");
        }
    }

    // ───────────────────────────── Search ─────────────────────────────

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            SearchBox.Text = "";
            if (_searchMode && _current != null)
            {
                _opCts?.Cancel();
                _ = NavigateAsync(_current, addHistory: false);
            }

            List.Focus();
        }
        else if (e.Key == Key.Enter)
        {
            var text = SearchBox.Text.Trim();
            if (text.Length == 0)
            {
                if (_searchMode && _current != null)
                {
                    _ = NavigateAsync(_current, addHistory: false);
                }

                return;
            }

            _ = RunSearchAsync(text);
        }
    }

    private async Task RunSearchAsync(string pattern)
    {
        var vol = CurrentVolume;
        if (vol == null || _current == null)
        {
            SetStatus("Zum Suchen zuerst ein Volume öffnen.");
            return;
        }

        if (IsBusy)
        {
            _opCts!.Cancel();
            await Task.Delay(100);
            if (IsBusy) return;
        }

        var root = _current.Path;
        _navVersion++;
        EnterSearchMode();
        _items = [];
        List.ItemsSource = _items;
        ClearPreview();
        SetPreviewHeader(Glyphs.Search, FileKinds.VolumeBrush, $"Suche: {pattern}",
            $"Rekursiv unter {PathUtil.ToUnix(root)}\n\nTreffer anklicken für Vorschau. Rechtsklick → „Im Ordner anzeigen“ springt zum Fundort.\nEsc oder ↑ beendet die Suche.");
        var cts = BeginOperation($"Suche „{pattern}“ …");
        var hits = 0;
        try
        {
            var buffer = new List<FsEntry>();
            var lastFlush = Environment.TickCount64;
            await Task.Run(() =>
            {
                foreach (var hit in vol.Search(root, pattern, cts.Token))
                {
                    lock (buffer)
                    {
                        buffer.Add(hit);
                    }

                    if (Environment.TickCount64 - lastFlush > 250)
                    {
                        lastFlush = Environment.TickCount64;
                        Dispatcher.BeginInvoke(() => FlushSearch(buffer));
                    }

                    if (++hits >= 20000)
                    {
                        break;
                    }
                }
            }, cts.Token);
            FlushSearch(buffer);
            SetStatus($"{_items.Count:N0} Treffer für „{pattern}“ unter {PathUtil.ToUnix(root)}" + (hits >= 20000 ? " (abgebrochen bei 20.000)" : ""));
        }
        catch (OperationCanceledException)
        {
            SetStatus($"Suche abgebrochen – {_items.Count} Treffer.");
        }
        catch (Exception ex)
        {
            SetStatus("Suche fehlgeschlagen: " + ex.Message);
        }
        finally
        {
            EndOperation(cts);
        }
    }

    private void FlushSearch(List<FsEntry> buffer)
    {
        List<FsEntry> batch;
        lock (buffer)
        {
            batch = [.. buffer];
            buffer.Clear();
        }

        if (!_searchMode)
        {
            return;
        }

        foreach (var e in batch)
        {
            _items.Add(new RowItem(e, true));
        }

        ProgressText.Text = $"{_items.Count:N0} Treffer …";
    }

    private void EnterSearchMode()
    {
        _searchMode = true;
        if (!Columns.Columns.Contains(_folderColumn))
        {
            Columns.Columns.Insert(1, _folderColumn);
        }

        UpButton.IsEnabled = true;
    }

    private void ExitSearchMode()
    {
        if (!_searchMode)
        {
            return;
        }

        _searchMode = false;
        Columns.Columns.Remove(_folderColumn);
        if (IsBusy && ProgressText.Text.Contains("Treffer"))
        {
            _opCts?.Cancel();
        }
    }

    // ───────────────────────────── Preview ─────────────────────────────

    private void ClearPreview()
    {
        _previewCts?.Cancel();
        PreviewGlyph.Text = "";
        PreviewTitle.Text = "";
        PreviewInfo.Text = "";
        PreviewNote.Visibility = Visibility.Collapsed;
        PreviewButtons.Visibility = Visibility.Collapsed;
        ShowContent(PreviewKind.None);
    }

    private void ShowContent(PreviewKind kind, string? message = null)
    {
        ImageHost.Visibility = kind == PreviewKind.Image ? Visibility.Visible : Visibility.Collapsed;
        TextHost.Visibility = kind is PreviewKind.Text or PreviewKind.Hex ? Visibility.Visible : Visibility.Collapsed;
        PreviewMessage.Visibility = kind == PreviewKind.Message ? Visibility.Visible : Visibility.Collapsed;
        PreviewMessage.Text = message ?? "";
        if (kind != PreviewKind.Image)
        {
            PreviewImage.Source = null;
        }

        if (kind is not (PreviewKind.Text or PreviewKind.Hex))
        {
            PreviewText.Text = "";
        }
    }

    private void SetPreviewHeader(string glyph, Brush brush, string title, string info)
    {
        PreviewGlyph.Text = glyph;
        PreviewGlyph.Foreground = brush;
        PreviewTitle.Text = title;
        PreviewTitle.ToolTip = title;
        PreviewInfo.Text = info;
    }

    private void SetNote(string? note)
    {
        PreviewNote.Text = note ?? "";
        PreviewNote.Visibility = string.IsNullOrEmpty(note) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShowLocationPreview()
    {
        ClearPreview();
        if (_current == null)
        {
            return;
        }

        if (_current.Volume == null)
        {
            var s = _current.Session;
            SetPreviewHeader(Glyphs.Image, FileKinds.ArchiveBrush, s.DisplayName,
                $"{s.SourcePath}\n\n" + string.Join("\n", s.Disks.Select(d => $"Disk: {d.Label}  [{d.Format}]  {PathUtil.FormatSize(d.Capacity)}")) +
                $"\n\n{s.Volumes.Count} Volume(s) – Doppelklick zum Öffnen.");
            return;
        }

        var v = _current.Volume;
        SetPreviewHeader(Glyphs.Folder, FileKinds.FolderBrush, PathUtil.IsRoot(_current.Path) ? v.Title : PathUtil.GetName(_current.Path),
            $"Pfad: {PathUtil.ToUnix(_current.Path)}\nVolume: {v.Title}\n\nDatei anklicken für Vorschau, Doppelklick zum Öffnen.\nMarkieren und „Entpacken“ oder in den Explorer ziehen.");
    }

    private void ShowVolumePreview(VolumeNode v)
    {
        ClearPreview();
        SetPreviewHeader(v.IsBrowsable ? Glyphs.Volume : Glyphs.Lock, v.IsBrowsable ? FileKinds.VolumeBrush : FileKinds.MutedBrush, v.Title,
            $"Typ: {v.Kind}\nDateisystem: {v.FileSystemType ?? "unbekannt"}\nGröße: {PathUtil.FormatSize(v.Length)} ({v.Length:N0} Bytes)" +
            (v.VolumeLabel is { Length: > 0 } l ? $"\nBezeichnung: {l}" : "") + $"\nKennung: {v.Identity}" +
            (v.Error != null ? $"\n\nFehler: {v.Error}" : "") +
            (v.IsBrowsable ? "" : "\n\nDer Inhalt kann nicht durchsucht werden. Über das Kontextmenü im Baum lässt sich das Volume als Rohabbild (.img) speichern."));
    }

    private void ShowMultiPreview(List<RowItem> rows)
    {
        ClearPreview();
        var files = rows.Where(r => r.Entry is { IsDirectory: false }).ToList();
        var dirs = rows.Count(r => r.IsDirectory);
        SetPreviewHeader(Glyphs.Extract, FileKinds.ImageBrush, $"{rows.Count} Elemente markiert",
            $"{dirs} Ordner, {files.Count} Dateien ({PathUtil.FormatSize(files.Sum(f => f.Entry!.Length))} ohne Ordnerinhalte)\n\n„Entpacken“ oder in den Explorer ziehen.");
        PreviewButtons.Visibility = Visibility.Collapsed;
    }

    private async Task ShowPreviewAsync(RowItem row)
    {
        _previewCts?.Cancel();
        var cts = _previewCts = new CancellationTokenSource();
        if (row.Volume != null)
        {
            ShowVolumePreview(row.Volume);
            return;
        }

        var entry = row.Entry!;
        var vol = CurrentVolume;
        SetPreviewHeader(row.Glyph, row.GlyphBrush, entry.Name, BuildInfo(entry, row));
        SetNote(null);
        PreviewButtons.Visibility = entry.Error == null && !entry.IsSpecial ? Visibility.Visible : Visibility.Collapsed;

        if (entry.Error != null || entry.IsSpecial)
        {
            ShowContent(PreviewKind.Message, entry.Error ?? "Gerätedatei / FIFO / Socket – hat keinen Inhalt.");
            return;
        }

        if (entry.IsDirectory)
        {
            ShowContent(PreviewKind.Message, "Ordner – Doppelklick zum Öffnen.");
            if (vol != null)
            {
                try
                {
                    var children = await Task.Run(() => vol.List(entry.Path), cts.Token);
                    if (cts.IsCancellationRequested) return;
                    var d = children.Count(c => c.IsDirectory);
                    PreviewInfo.Text += $"\nInhalt: {d} Ordner, {children.Count - d} Dateien";
                }
                catch
                {
                    // informational only
                }
            }

            return;
        }

        if (vol == null)
        {
            return;
        }

        try
        {
            await Task.Delay(90, cts.Token); // debounce fast arrow-key scrolling
            ShowContent(PreviewKind.Message, "Lade Vorschau …");
            var result = await Task.Run(() => PreviewBuilder.Build(vol, entry, cts.Token), cts.Token);
            if (cts.IsCancellationRequested)
            {
                return;
            }

            SetNote(result.Note);
            switch (result.Kind)
            {
                case PreviewKind.Image:
                    PreviewImage.Source = result.Image;
                    ShowContent(PreviewKind.Image);
                    break;
                case PreviewKind.Text:
                case PreviewKind.Hex:
                    PreviewText.SyntaxHighlighting = result.Highlighting;
                    PreviewText.WordWrap = false;
                    PreviewText.Text = result.Text ?? "";
                    PreviewText.ScrollToHome();
                    ShowContent(result.Kind);
                    break;
                case PreviewKind.Message:
                    ShowContent(PreviewKind.Message, result.Text);
                    break;
                default:
                    ShowContent(PreviewKind.None);
                    break;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!cts.IsCancellationRequested)
            {
                ShowContent(PreviewKind.Message, "Vorschau nicht möglich: " + ex.Message);
            }
        }
    }

    private static string BuildInfo(FsEntry e, RowItem row)
    {
        var lines = new List<string> { $"Typ: {row.TypeText}" };
        if (!e.IsDirectory && e.Error == null)
        {
            lines.Add($"Größe: {PathUtil.FormatSize(e.Length)} ({e.Length:N0} Bytes)");
        }

        if (e.ModifiedUtc is { } m)
        {
            lines.Add($"Geändert: {m.ToLocalTime():dd.MM.yyyy HH:mm:ss}");
        }

        if (e.Mode is { } mode)
        {
            lines.Add($"Rechte: {e.ModeString}  ({Convert.ToString(mode & 0xFFF, 8).PadLeft(4, '0')})");
            lines.Add($"Besitzer: {e.OwnerString}  (UID {e.Uid}, GID {e.Gid})");
        }

        lines.Add($"Pfad: {e.UnixPath}");
        return string.Join("\n", lines);
    }

    // ───────────────────────────── Extraction ─────────────────────────────

    private void Extract_Click(object sender, RoutedEventArgs e)
    {
        if (_current == null || IsBusy)
        {
            if (IsBusy) SetStatus("Es läuft bereits ein Vorgang.");
            return;
        }

        var rows = SelectedRows();
        var volumeRows = rows.Where(r => r.Volume?.IsBrowsable == true).ToList();
        if (volumeRows.Count > 0)
        {
            ExtractWholeVolume(volumeRows[0].Volume!);
            return;
        }

        var vol = CurrentVolume;
        if (vol == null)
        {
            return;
        }

        List<FsEntry> items;
        string summary;
        if (rows.Count > 0)
        {
            items = SelectedEntries();
            summary = items.Count == 1 ? $"„{items[0].Name}“ entpacken" : $"{items.Count} Elemente entpacken";
        }
        else if (PathUtil.IsRoot(_current.Path))
        {
            ExtractWholeVolume(vol);
            return;
        }
        else
        {
            items = [vol.Stat(_current.Path)];
            summary = $"Ordner „{items[0].Name}“ entpacken";
        }

        if (items.Count == 0)
        {
            return;
        }

        ShowExtractDialog(vol, items, summary, null);
    }

    private void ExtractWholeVolume(VolumeNode vol)
    {
        if (IsBusy) return;
        List<FsEntry> items;
        try
        {
            items = vol.List(PathUtil.Root).ToList();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ShowExtractDialog(vol, items, $"Komplettes Volume entpacken", vol.Title);
    }

    private void ShowExtractDialog(VolumeNode vol, List<FsEntry> items, string summary, string? sourceOverride)
    {
        var baseName = Path.GetFileNameWithoutExtension(vol.Session.DisplayName);
        var defaultRoot = _settings.LastExtractDir is { } last && Directory.Exists(last)
            ? last
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VirtualDisk Inspector");
        var defaultTarget = _settings.LastExtractDir is { } l2 && Directory.Exists(l2) ? l2 : Path.Combine(defaultRoot, NameMapper.Sanitize(baseName));
        var source = sourceOverride ?? string.Join(", ", items.Take(5).Select(i => i.UnixPath)) + (items.Count > 5 ? $" … (+{items.Count - 5})" : "");
        var dlg = new ExtractWindow(_settings, summary, $"Aus {vol.Session.DisplayName}: {source}", items[0].UnixPath, defaultTarget) { Owner = this };
        if (dlg.ShowDialog() != true)
        {
            return;
        }

        var options = dlg.Options;
        _settings.LastExtractDir = dlg.TargetDirectory;
        _settings.PreserveFullPath = options.PreserveFullPath;
        _settings.Overwrite = options.Overwrite;
        _settings.OpenFolderAfterExtract = dlg.OpenAfter;
        _settings.Save();
        _ = RunExtractionAsync(vol, items, dlg.TargetDirectory, options, dlg.OpenAfter);
    }

    private async Task RunExtractionAsync(VolumeNode vol, List<FsEntry> items, string target, ExtractOptions options, bool openAfter)
    {
        var cts = BeginOperation("Analysiere …");
        var progress = new Progress<ExtractProgress>(p =>
        {
            if (p.Phase == "Analysiere")
            {
                ProgressBar.IsIndeterminate = true;
                ProgressText.Text = $"Analysiere … {p.FilesTotal:N0} Dateien, {PathUtil.FormatSize(p.BytesTotal)}";
                return;
            }

            ProgressBar.IsIndeterminate = false;
            ProgressBar.Value = p.BytesTotal > 0 ? p.BytesDone * 1000.0 / p.BytesTotal : p.FilesTotal > 0 ? p.FilesDone * 1000.0 / p.FilesTotal : 0;
            ProgressText.Text = $"{p.FilesDone:N0}/{p.FilesTotal:N0} Dateien · {PathUtil.FormatSize(p.BytesDone)} von {PathUtil.FormatSize(p.BytesTotal)}";
            if (p.CurrentPath != null)
            {
                StatusText.Text = "Entpacke " + p.CurrentPath;
            }
        });

        try
        {
            var result = await Task.Run(() => new Extractor(vol, options).Extract(items, target, progress, cts.Token), cts.Token);
            EndOperation(cts);
            SetStatus($"Fertig: {result.Files:N0} Dateien ({PathUtil.FormatSize(result.Bytes)}) nach {target} entpackt in {result.Duration:mm\\:ss}.");
            ShowExtractResult(result, target);
            if (openAfter)
            {
                ShellIntegration.ShowInExplorer(target);
            }
        }
        catch (OperationCanceledException)
        {
            EndOperation(cts);
            SetStatus("Entpacken abgebrochen.");
        }
        catch (Exception ex)
        {
            EndOperation(cts);
            SetStatus("Entpacken fehlgeschlagen.");
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ShowExtractResult(ExtractResult result, string target)
    {
        var hasDetails = result.Errors.Count > 0 || result.Renamed.Count > 0 || result.SkippedSpecial.Count > 0 || result.BrokenLinks.Count > 0;
        if (!hasDetails)
        {
            return;
        }

        var report = $"Ziel: {target}\n{result.BuildReport()}";
        var win = new Window
        {
            Title = result.Errors.Count > 0 ? $"Entpacken abgeschlossen – {result.Errors.Count} Fehler" : "Entpacken abgeschlossen",
            Owner = this,
            Width = 820,
            Height = 520,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new TextBox
            {
                Text = report,
                IsReadOnly = true,
                FontFamily = (FontFamily)FindResource("MonoFont"),
                FontSize = 12,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Margin = new Thickness(10),
            },
        };
        win.Show();
    }

    private void ExportRawVolume(VolumeNode vol)
    {
        if (IsBusy) return;
        var dlg = new SaveFileDialog
        {
            Title = "Volume als Rohabbild speichern",
            FileName = NameMapper.Sanitize($"{Path.GetFileNameWithoutExtension(vol.Session.DisplayName)}-{vol.Kind}.img"),
            Filter = "Rohabbild (*.img)|*.img|Alle Dateien|*.*",
        };
        if (dlg.ShowDialog(this) != true)
        {
            return;
        }

        _ = RunRawExportAsync(vol, dlg.FileName);
    }

    private async Task RunRawExportAsync(VolumeNode vol, string file)
    {
        var cts = BeginOperation("Exportiere Volume …");
        var progress = new Progress<long>(done =>
        {
            ProgressBar.IsIndeterminate = false;
            ProgressBar.Value = vol.Length > 0 ? done * 1000.0 / vol.Length : 0;
            ProgressText.Text = $"{PathUtil.FormatSize(done)} von {PathUtil.FormatSize(vol.Length)}";
        });
        try
        {
            await Task.Run(() =>
            {
                using var src = vol.OpenRawVolume();
                using var dst = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
                var buf = new byte[4 << 20];
                long done = 0;
                var last = Environment.TickCount64;
                int n;
                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                {
                    cts.Token.ThrowIfCancellationRequested();
                    dst.Write(buf, 0, n);
                    done += n;
                    if (Environment.TickCount64 - last > 200)
                    {
                        last = Environment.TickCount64;
                        ((IProgress<long>)progress).Report(done);
                    }
                }
            }, cts.Token);
            SetStatus($"Volume gespeichert: {file}");
        }
        catch (OperationCanceledException)
        {
            try { File.Delete(file); } catch { /* best effort */ }
            SetStatus("Export abgebrochen.");
        }
        catch (Exception ex)
        {
            SetStatus("Export fehlgeschlagen.");
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            EndOperation(cts);
        }
    }

    private CancellationTokenSource BeginOperation(string text)
    {
        var cts = new CancellationTokenSource();
        _opCts = cts;
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressBar.IsIndeterminate = true;
        ProgressBar.Value = 0;
        ProgressText.Text = text;
        ExtractButton.IsEnabled = false;
        return cts;
    }

    private void EndOperation(CancellationTokenSource cts)
    {
        if (_opCts != cts)
        {
            return;
        }

        _opCts = null;
        ProgressPanel.Visibility = Visibility.Collapsed;
        ProgressBar.IsIndeterminate = false;
        UpdateButtons();
        cts.Dispose();
    }

    private void CancelOperation_Click(object sender, RoutedEventArgs e) => _opCts?.Cancel();

    // ───────────────────────────── Drag & drop to Explorer ─────────────────────────────

    private void List_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(null);
        _dragArmed = FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject) != null;
    }

    private void List_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragArmed || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var pos = e.GetPosition(null);
        if (Math.Abs(pos.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _dragArmed = false;
        StartDragOut();
    }

    /// <summary>
    /// Explorer needs real files for a drop, so the selection is extracted to a temp folder first.
    /// Large selections are refused (UI would block) – the extract dialog handles those with progress.
    /// </summary>
    private void StartDragOut()
    {
        var vol = CurrentVolume;
        var items = SelectedEntries().Where(x => x.Error == null && !x.IsSpecial).ToList();
        if (vol == null || items.Count == 0 || IsBusy)
        {
            return;
        }

        long bytes = 0;
        var files = 0;
        foreach (var item in items)
        {
            if (item.IsDirectory)
            {
                foreach (var e in vol.Walk(item.Path))
                {
                    files++;
                    bytes += e.Length;
                    if (files > DragFileLimit || bytes > DragByteLimit) break;
                }
            }
            else
            {
                files++;
                bytes += item.Length;
            }

            if (files > DragFileLimit || bytes > DragByteLimit)
            {
                MessageBox.Show(this,
                    $"Die Auswahl ist für Drag & Drop zu groß (über {PathUtil.FormatSize(DragByteLimit)} bzw. {DragFileLimit:N0} Dateien).\n\nBitte „Entpacken…“ verwenden – das zeigt den Fortschritt an und kann abgebrochen werden.",
                    Title, MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
        }

        string[] paths;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            SetStatus($"Bereite {files:N0} Datei(en) für Drag & Drop vor …");
            var dir = ShellIntegration.NewTempDir();
            new Extractor(vol).Extract(items, dir);
            paths = Directory.EnumerateFileSystemEntries(dir).ToArray();
        }
        catch (Exception ex)
        {
            SetStatus("Drag & Drop fehlgeschlagen: " + ex.Message);
            return;
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }

        var data = new DataObject(DataFormats.FileDrop, paths);
        var result = DragDrop.DoDragDrop(List, data, DragDropEffects.Copy);
        SetStatus(result == DragDropEffects.None ? "Drag & Drop abgebrochen." : $"{items.Count} Element(e) kopiert.");
    }

    // ───────────────────────────── Menu / misc ─────────────────────────────

    private void Menu_Click(object sender, RoutedEventArgs e)
    {
        MainMenu.PlacementTarget = (UIElement)sender;
        MainMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        MainMenu.IsOpen = true;
    }

    private void RegisterOpenWith_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ShellIntegration.RegisterOpenWith();
            MessageBox.Show(this,
                "VirtualDisk Inspector steht jetzt bei " + string.Join(", ", ShellIntegration.ImageExtensions) +
                " im Rechtsklick-Menü unter „Öffnen mit“ zur Verfügung.\n\nAls Standardprogramm festlegen: Rechtsklick → Öffnen mit → Andere App auswählen → „Immer diese App verwenden“.\n\nHinweis: Die Eintragung verweist auf den aktuellen Speicherort der EXE.",
                Title, MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void UnregisterOpenWith_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ShellIntegration.UnregisterOpenWith();
            SetStatus("Eintrag aus „Öffnen mit“ entfernt.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void About_Click(object sender, RoutedEventArgs e) => new AboutWindow { Owner = this }.ShowDialog();

    private void Link_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch
        {
            // no browser configured
        }

        e.Handled = true;
    }

    private void SetStatus(string text) => StatusText.Text = text;

    private static T? FindAncestor<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null && d is not T)
        {
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }

        return d as T;
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        _opCts?.Cancel();
        _previewCts?.Cancel();
        _settings.Save();
        foreach (var s in _sessions)
        {
            s.Dispose();
        }

        ShellIntegration.CleanupTemp();
    }

    // ───────────────────────────── Automated screenshot (for testing) ─────────────────────────────

    /// <summary>Opens an image, navigates, selects an entry, waits for the preview and saves the window as PNG.</summary>
    internal async Task RunScreenshotAsync(string output, string? image, string? nav, string? select, string? search, bool about = false)
    {
        if (about)
        {
            var win = new AboutWindow { Owner = this, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = 0, ShowActivated = false };
            win.Show();
            await Task.Delay(1200);
            SaveElement((FrameworkElement)win.Content, win, output);
            win.Close();
            return;
        }

        if (image == null)
        {
            await Task.Delay(1200);
            SaveElement((FrameworkElement)Content, this, output);
            return;
        }

        await OpenImagesAsync([image]);
        if (_current != null && nav != null)
        {
            var vol = _current.Volume ?? _current.Session.Volumes.First(v => v.IsBrowsable);
            await NavigateAsync(new Location(_current.Session, vol, PathUtil.FromUnix(nav)), selectName: select);
        }

        if (search != null)
        {
            SearchBox.Text = search;
            await RunSearchAsync(search);
        }

        await Task.Delay(1500);
        SaveElement((FrameworkElement)Content, this, output);
    }

    private static void SaveElement(FrameworkElement root, Window owner, string output)
    {
        owner.UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(owner);
        var bmp = new RenderTargetBitmap((int)(root.ActualWidth * dpi.DpiScaleX), (int)(root.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var bg = new DrawingVisual();
        using (var dc = bg.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        }

        bmp.Render(bg);
        bmp.Render(root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(output);
        enc.Save(fs);
    }
}
