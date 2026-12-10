using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using VirtualDiskInspector.Core;
using VirtualDiskInspector.Core.Localization;
using VirtualDiskInspector.Core.Preview;

namespace VirtualDiskInspector.Desktop;

public partial class MainWindow : Window
{
    private sealed record Location(ImageSession Session, VolumeNode? Volume, string Path);

    private readonly List<ImageSession> _sessions = [];
    private readonly AppSettings _settings = AppSettings.Load();
    private readonly Stack<Location> _back = new();
    private readonly Stack<Location> _forward = new();
    private readonly Dictionary<DataGridColumn, string> _columnKeys = [];

    private ObservableCollection<RowItem> _items = [];
    private Location? _current;
    private bool _searchMode;
    private bool _searchRunning;
    private int _navVersion;
    private bool _suppressTreeNav;
    private string _sortKey = "col.name";
    private bool _sortDesc;
    private CancellationTokenSource? _previewCts;
    private CancellationTokenSource? _opCts;
    private PointerPressedEventArgs? _dragPress;
    private Point _dragStart;
    private const long DragByteLimit = 500L * 1024 * 1024;
    private const int DragFileLimit = 5000;

    // DataGrid columns are not name-scoped controls; access them by position (see MainWindow.axaml).
    private DataGridColumn ColName => List.Columns[0];

    private DataGridColumn ColFolder => List.Columns[1];

    private DataGridColumn ColSize => List.Columns[2];

    private DataGridColumn ColDate => List.Columns[3];

    private DataGridColumn ColType => List.Columns[4];

    private DataGridColumn ColMode => List.Columns[5];

    private DataGridColumn ColOwner => List.Columns[6];

    public MainWindow()
    {
        InitializeComponent();
        _columnKeys[ColName] = "col.name";
        _columnKeys[ColFolder] = "col.folder";
        _columnKeys[ColSize] = "col.size";
        _columnKeys[ColDate] = "col.modified";
        _columnKeys[ColType] = "col.type";
        _columnKeys[ColMode] = "col.mode";
        _columnKeys[ColOwner] = "col.owner";
        List.ItemsSource = _items;
        CreditsText.Text = Loc.T("app.ideaBy") + "David Moes" + Loc.T("app.and") + "Gerard Grommek · NIXschool.com";
        BuildLanguageMenu();
        BuildThemeMenu();
        ThemeManager.Changed += () => PreviewText.TextArea.TextView.Redraw();
        UpdateSortHeaders();

        AddHandler(KeyDownEvent, Window_KeyDown, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, Window_PointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(DragDrop.DragOverEvent, Window_DragOver);
        List.AddHandler(PointerPressedEvent, List_PointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        List.AddHandler(PointerMovedEvent, List_PointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(DragDrop.DropEvent, Window_Drop);
        Closing += (_, _) =>
        {
            _opCts?.Cancel();
            _previewCts?.Cancel();
            _settings.Save();
            foreach (var s in _sessions)
            {
                s.Dispose();
            }

            LinuxShell.CleanupTemp();
        };
    }

    private VolumeNode? CurrentVolume => _current?.Volume;

    private bool IsBusy => _opCts != null;

    // ───────────────────────────── Opening images ─────────────────────────────

    public async Task OpenImagesAsync(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            var full = System.IO.Path.GetFullPath(path);
            var existing = _sessions.FirstOrDefault(s => s.SourcePath == full);
            if (existing != null)
            {
                await NavigateAsync(DefaultLocation(existing));
                continue;
            }

            SetStatus(Loc.T("open.status", System.IO.Path.GetFileName(path)));
            Cursor = new Cursor(StandardCursorType.AppStarting);
            try
            {
                var session = await Task.Run(() => ImageSession.Open(full));
                _sessions.Add(session);
                AddSessionToTree(session);
                WelcomePanel.IsVisible = false;
                _settings.LastOpenDir = System.IO.Path.GetDirectoryName(session.SourcePath);
                await NavigateAsync(DefaultLocation(session));
                if (session.Warnings.Count > 0)
                {
                    await MessageDialog.ShowAsync(this, string.Join(Environment.NewLine, session.Warnings), Loc.T("open.warnings"));
                }
            }
            catch (Exception ex)
            {
                SetStatus(Loc.T("open.failed"));
                await MessageDialog.ShowAsync(this, Loc.T("open.failedMsg", System.IO.Path.GetFileName(path), ex.Message));
            }
            finally
            {
                Cursor = Cursor.Default;
            }
        }
    }

    private static Location DefaultLocation(ImageSession s)
    {
        var browsable = s.Volumes.Where(v => v.IsBrowsable).ToList();
        if (browsable.Count == 0)
        {
            return new Location(s, null, "");
        }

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

    private async void Open_Click(object? sender, RoutedEventArgs e)
    {
        var options = new FilePickerOpenOptions
        {
            Title = Loc.T("open.dialogTitle"),
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType(Loc.T("open.filter")) { Patterns = [.. LinuxShell.ImageExtensions.Select(x => "*" + x), "*.vma.lzo"] },
                new FilePickerFileType(Loc.T("open.allFiles")) { Patterns = ["*"] },
            ],
        };
        if (_settings.LastOpenDir != null && Directory.Exists(_settings.LastOpenDir))
        {
            options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(_settings.LastOpenDir);
        }

        var files = await StorageProvider.OpenFilePickerAsync(options);
        var paths = files.Select(f => f.TryGetLocalPath()).Where(p => p != null).Cast<string>().ToList();
        if (paths.Count > 0)
        {
            await OpenImagesAsync(paths);
        }
    }

    private void Window_DragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = GetDroppedImages(e).Count > 0 ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private async void Window_Drop(object? sender, DragEventArgs e)
    {
        var files = GetDroppedImages(e);
        if (files.Count > 0)
        {
            await OpenImagesAsync(files);
        }
    }

    private static List<string> GetDroppedImages(DragEventArgs e) =>
        (e.DataTransfer.TryGetFiles() ?? []).Select(f => f.TryGetLocalPath()).Where(p => p != null && File.Exists(p) && !p.StartsWith(LinuxShell.TempRoot)).Cast<string>().ToList();

    // ───────────────────────────── Tree ─────────────────────────────

    private void AddSessionToTree(ImageSession session)
    {
        var root = MakeTreeItem(Icons.Package, Brushes2.Archive, session.DisplayName, new TreeTag(session, null, null), lazy: false);
        ToolTip.SetTip(root, session.SourcePath + Environment.NewLine + string.Join(Environment.NewLine, session.Disks.Select(d => $"{d.Label} [{d.Format}] {PathUtil.FormatSize(d.Capacity)}")));
        var close = new MenuItem { Header = Loc.T("menu.closeImage") };
        close.Click += (_, _) => CloseSession(session);
        root.ContextMenu = new ContextMenu { Items = { close } };

        var diskItems = new Dictionary<string, TreeViewItem>();
        if (session.Disks.Count > 1)
        {
            foreach (var d in session.Disks)
            {
                var di = MakeTreeItem(Icons.Disk, Brushes2.Muted, $"{d.Label} · {PathUtil.FormatSize(d.Capacity)}", new TreeTag(session, null, null), lazy: false);
                di.IsExpanded = true;
                diskItems[d.Label] = di;
                root.Items.Add(di);
            }
        }

        foreach (var vol in session.Volumes.Where(v => v.Parent == null))
        {
            var parent = vol.DiskLabel != null && diskItems.TryGetValue(vol.DiskLabel, out var dItem) ? dItem : root;
            parent.Items.Add(MakeVolumeItem(vol, parent == root ? vol.Title : vol.ShortTitle));
        }

        root.IsExpanded = true;
        Tree.Items.Add(root);
    }

    /// <summary>Tree item for a volume, incl. context menu (unlock / extract / raw export) and unlocked children.</summary>
    private TreeViewItem MakeVolumeItem(VolumeNode vol, string text)
    {
        var icon = vol.IsUnlocked ? Icons.Unlocked : vol.IsEncrypted ? Icons.Lock : Icons.Volume;
        var brush = vol.IsBrowsable ? Brushes2.Volume : vol.IsEncrypted ? Brushes2.Folder : Brushes2.Muted;
        var item = MakeTreeItem(icon, brush, text, new TreeTag(vol.Session, vol, PathUtil.Root), vol.IsBrowsable);
        ToolTip.SetTip(item, vol.Error ?? vol.EncryptionDetails ?? (vol.IsBrowsable ? vol.Identity : Loc.T("tree.notBrowsable", vol.FileSystemType ?? Loc.T("tree.unknownFs"))));
        var menu = new ContextMenu();
        if (vol.CanUnlock)
        {
            var unlock = new MenuItem { Header = Loc.T("menu.unlock"), FontWeight = FontWeight.SemiBold };
            unlock.Click += (_, _) => UnlockVolume(vol);
            menu.Items.Add(unlock);
            item.DoubleTapped += (_, e) =>
            {
                if (vol.CanUnlock)
                {
                    e.Handled = true;
                    UnlockVolume(vol);
                }
            };
        }

        if (vol.IsBrowsable)
        {
            var extractAll = new MenuItem { Header = Loc.T("menu.extractVolume") };
            extractAll.Click += (_, _) => ExtractWholeVolume(vol);
            menu.Items.Add(extractAll);
        }

        if (vol.CanExportRaw)
        {
            var raw = new MenuItem { Header = Loc.T("menu.exportRaw") };
            raw.Click += (_, _) => ExportRawVolume(vol);
            menu.Items.Add(raw);
        }

        item.ContextMenu = menu;
        foreach (var child in vol.Children)
        {
            item.Items.Add(MakeVolumeItem(child, child.ShortTitle));
        }

        item.IsExpanded = vol.Children.Count > 0;
        return item;
    }

    /// <summary>Finds the tree item of a volume (session, disk and volume levels; folders are not searched).</summary>
    private TreeViewItem? FindVolumeItem(VolumeNode vol)
    {
        IEnumerable<TreeViewItem> Walk(IEnumerable<object?> items)
        {
            foreach (var i in items.OfType<TreeViewItem>())
            {
                if (i.Tag is not TreeTag t || (t.Path != null && !PathUtil.IsRoot(t.Path)))
                {
                    continue;
                }

                yield return i;
                foreach (var c in Walk(i.Items))
                {
                    yield return c;
                }
            }
        }

        return Walk(Tree.Items).FirstOrDefault(i => i.Tag is TreeTag t && t.Volume == vol && t.Path != null);
    }

    private async void UnlockVolume(VolumeNode vol)
    {
        if (!vol.CanUnlock)
        {
            if (vol.UnlockUnsupportedReason != null)
            {
                await MessageDialog.ShowAsync(this, Loc.T("unlock.unsupported", vol.UnlockUnsupportedReason));
            }

            return;
        }

        var dlg = new UnlockWindow(vol);
        if (await dlg.ShowDialog<bool>(this))
        {
            ApplyUnlocked(vol, dlg.Result);
        }
    }

    private void ApplyUnlocked(VolumeNode vol, IReadOnlyList<VolumeNode> result)
    {
        var old = FindVolumeItem(vol);
        if (old?.Parent is ItemsControl parent)
        {
            var index = parent.Items.IndexOf(old);
            var text = vol.Parent == null && vol.Session.Disks.Count == 1 ? vol.Title : vol.ShortTitle;
            parent.Items.RemoveAt(index);
            var replacement = MakeVolumeItem(vol, text);
            parent.Items.Insert(index, replacement);
            replacement.IsExpanded = true;
        }

        SetStatus(Loc.T("unlock.done", vol.ShortTitle, result.Count));
        var target = result.FirstOrDefault(v => v.IsBrowsable && SafeExists(v, "\\etc")) ?? result.FirstOrDefault(v => v.IsBrowsable);
        _ = target != null
            ? NavigateAsync(new Location(vol.Session, target, PathUtil.Root))
            : NavigateAsync(new Location(vol.Session, null, ""));
    }

    private void PreviewUnlock_Click(object? sender, RoutedEventArgs e)
    {
        if (PreviewUnlockButton.Tag is VolumeNode vol)
        {
            UnlockVolume(vol);
        }
    }

    private TreeViewItem MakeTreeItem(Geometry icon, IBrush brush, string text, TreeTag tag, bool lazy)
    {
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
        header.Children.Add(new PathIcon { Data = icon, Foreground = brush, Width = 16, Height = 16 });
        header.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        var item = new TreeViewItem { Header = header, Tag = tag };
        if (lazy)
        {
            item.Items.Add(new TreeViewItem { Header = "…" });
            item.PropertyChanged += (_, e) =>
            {
                if (e.Property == TreeViewItem.IsExpandedProperty && item.IsExpanded)
                {
                    EnsureTreeChildren(item);
                }
            };
        }

        return item;
    }

    private void EnsureTreeChildren(TreeViewItem item)
    {
        if (item.Tag is not TreeTag { Volume: { } vol, Path: { } path, Loaded: false } tag)
        {
            return;
        }

        item.Tag = tag with { Loaded = true };
        item.Items.Clear();
        try
        {
            foreach (var dir in vol.ListDirectories(path).OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
            {
                item.Items.Add(MakeTreeItem(Icons.Folder, Brushes2.Folder, dir.Name, new TreeTag(tag.Session, vol, dir.Path), lazy: true));
            }
        }
        catch (Exception ex)
        {
            SetStatus(Loc.T("nav.folderError", ex.Message));
        }
    }

    private void Tree_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressTreeNav || Tree.SelectedItem is not TreeViewItem { Tag: TreeTag tag })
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
            target = FindVolumeItem(loc.Volume) ?? sessionItem;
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
            Tree.SelectedItem = target;
        }
        finally
        {
            _suppressTreeNav = false;
        }

        Dispatcher.UIThread.Post(() => target.BringIntoView(), DispatcherPriority.Background);
    }

    private async void CloseSession(ImageSession session)
    {
        if (IsBusy)
        {
            await MessageDialog.ShowAsync(this, Loc.T("busy.finishFirst"));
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
        WelcomePanel.IsVisible = _sessions.Count == 0;
        UpdateButtons();
        SetStatus(Loc.T("app.ready"));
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

    private void CloseAll_Click(object? sender, RoutedEventArgs e)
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
            SetStatus(Loc.T("nav.error", ex.Message));
            await MessageDialog.ShowAsync(this, Loc.T("nav.folderErrorMsg", ex.Message));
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
            Dispatcher.UIThread.Post(() => List.ScrollIntoView(select, null), DispatcherPriority.Loaded);
        }
        else
        {
            if (_items.Count > 0)
            {
                List.ScrollIntoView(_items[0], null);
            }

            ShowLocationPreview();
        }
    }

    private void UpdateButtons()
    {
        BackButton.IsEnabled = _back.Count > 0;
        ForwardButton.IsEnabled = _forward.Count > 0;
        UpButton.IsEnabled = _current?.Volume != null;
        ExtractButton.IsEnabled = !IsBusy && (_current?.Volume != null || SelectedRows().Any(r => r.Volume?.IsBrowsable == true));
    }

    private void Back_Click(object? sender, RoutedEventArgs e) => GoBack();

    private void Forward_Click(object? sender, RoutedEventArgs e) => GoForward();

    private void Up_Click(object? sender, RoutedEventArgs e) => GoUp();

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

    private void PathBox_KeyDown(object? sender, KeyEventArgs e)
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

        e.Handled = true;
        var vol = _current.Volume ?? _current.Session.Volumes.FirstOrDefault(v => v.IsBrowsable);
        if (vol == null)
        {
            return;
        }

        var path = PathUtil.FromUnix(PathBox.Text ?? "/");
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
                    SetStatus(Loc.T("nav.notFound", PathUtil.ToUnix(path)));
                }
            }
        }
        catch (Exception ex)
        {
            SetStatus(Loc.T("nav.notFound", ex.Message));
        }
    }

    /// <summary>Mouse back/forward buttons: back follows the history, or goes one folder up when there is none.</summary>
    private void Window_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.XButton1)
        {
            if (_searchMode || _back.Count == 0) GoUp();
            else GoBack();
            e.Handled = true;
        }
        else if (e.InitialPressMouseButton == MouseButton.XButton2)
        {
            GoForward();
            e.Handled = true;
        }
    }

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        var mods = e.KeyModifiers;
        if (mods == KeyModifiers.Alt && e.Key == Key.Left) { GoBack(); e.Handled = true; }
        else if (mods == KeyModifiers.Alt && e.Key == Key.Right) { GoForward(); e.Handled = true; }
        else if (mods == KeyModifiers.Alt && e.Key == Key.Up) { GoUp(); e.Handled = true; }
        else if (e.Key == Key.BrowserBack) { if (_back.Count > 0) GoBack(); else GoUp(); e.Handled = true; }
        else if (e.Key == Key.BrowserForward) { GoForward(); e.Handled = true; }
        else if (mods == KeyModifiers.Control && e.Key == Key.O) { Open_Click(this, new RoutedEventArgs()); e.Handled = true; }
        else if (mods == KeyModifiers.Control && e.Key == Key.F) { SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; }
        else if (mods == KeyModifiers.Control && e.Key == Key.L) { PathBox.Focus(); PathBox.SelectAll(); e.Handled = true; }
        else if (mods == KeyModifiers.Control && e.Key == Key.E) { Extract_Click(this, new RoutedEventArgs()); e.Handled = true; }
        else if (e.Key == Key.F1) { About_Click(this, new RoutedEventArgs()); e.Handled = true; }
        else if (e.Key == Key.F5 && _current != null) { _ = NavigateAsync(_current, addHistory: false); e.Handled = true; }
        else if (e.Key == Key.Escape && IsBusy) { _opCts?.Cancel(); e.Handled = true; }
    }

    // ───────────────────────────── List ─────────────────────────────

    private IEnumerable<RowItem> Sort(IEnumerable<RowItem> rows)
    {
        Func<RowItem, object> key = _sortKey switch
        {
            "col.size" => r => r.SortSize,
            "col.modified" => r => r.SortDate,
            "col.type" => r => r.TypeText,
            "col.mode" => r => r.ModeText,
            "col.owner" => r => r.OwnerText,
            "col.folder" => r => r.FolderText,
            _ => r => r.Name,
        };
        var cmp = Comparer<object>.Create((a, b) =>
            a is string sa && b is string sb ? StringComparer.CurrentCultureIgnoreCase.Compare(sa, sb) : Comparer<object>.Default.Compare(a, b));
        var dirsFirst = rows.OrderByDescending(r => r.IsDirectory);
        return _sortDesc ? dirsFirst.ThenByDescending(key, cmp) : dirsFirst.ThenBy(key, cmp);
    }

    /// <summary>Own sorting (folders always first), so the DataGrid's built-in sorting is suppressed.</summary>
    private void List_Sorting(object? sender, DataGridColumnEventArgs e)
    {
        e.Handled = true;
        if (!_columnKeys.TryGetValue(e.Column, out var key))
        {
            return;
        }

        _sortDesc = _sortKey == key && !_sortDesc;
        _sortKey = key;
        UpdateSortHeaders();
        var selected = SelectedRows();
        _items = new ObservableCollection<RowItem>(Sort(_items));
        List.ItemsSource = _items;
        foreach (var s in selected)
        {
            List.SelectedItems.Add(s);
        }
    }

    private void UpdateSortHeaders()
    {
        foreach (var (col, key) in _columnKeys)
        {
            var title = Loc.T(key);
            col.Header = key == _sortKey ? $"{title} {(_sortDesc ? "▼" : "▲")}" : title;
        }
    }

    private List<RowItem> SelectedRows() => List.SelectedItems.OfType<RowItem>().ToList();

    private List<FsEntry> SelectedEntries() => SelectedRows().Where(r => r.Entry != null).Select(r => r.Entry!).ToList();

    private void List_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        var rows = SelectedRows();
        UpdateButtons();
        ExtractButtonText.Text = rows.Count > 0 ? Loc.T("tb.extractN", rows.Count) : Loc.T("tb.extract");
        if (rows.Count == 0)
        {
            UpdateListStatus();
            if (!_searchMode)
            {
                ShowLocationPreview();
            }

            return;
        }

        var files = rows.Where(r => r.Entry is { IsDirectory: false }).ToList();
        SetStatus(Loc.T("status.selected", rows.Count) + (files.Count > 0 ? Loc.T("status.selectedFiles", PathUtil.FormatSize(files.Sum(f => f.Entry!.Length)), files.Count) : ""));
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
            SetStatus(Loc.T("app.ready"));
            return;
        }

        if (_current.Volume == null)
        {
            SetStatus(Loc.T("status.session", _current.Session.DisplayName, _current.Session.Disks.Count, _current.Session.Volumes.Count));
            return;
        }

        var dirs = _items.Count(r => r.IsDirectory);
        var size = _items.Where(r => r.Entry is { IsDirectory: false }).Sum(r => r.Entry!.Length);
        SetStatus(Loc.T("status.folder", _items.Count, dirs, _items.Count - dirs, PathUtil.FormatSize(size)));
    }

    private void List_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (List.SelectedItem is RowItem row)
        {
            Activate(row);
        }
    }

    private void List_KeyDown(object? sender, KeyEventArgs e)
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
            else if (row.Volume.CanUnlock)
            {
                UnlockVolume(row.Volume);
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
            _ = OpenEntryAsync(entry);
        }
    }

    private async Task OpenEntryAsync(FsEntry entry)
    {
        var vol = CurrentVolume;
        if (vol == null)
        {
            return;
        }

        // never start programs or scripts from an (untrusted) image by double-click
        if (VirtualDiskInspector.Core.Security.FileSafety.IsRunnable(entry) && !ImageSession.IsSupportedFile(entry.Name))
        {
            await MessageDialog.ShowAsync(this, Loc.T("sec.blockedExecLinux", entry.Name));
            return;
        }

        if (entry.Length > VirtualDiskInspector.Core.Security.Limits.TempBudget(LinuxShell.TempRoot))
        {
            await MessageDialog.ShowAsync(this, Loc.T("sec.tempNoSpace", PathUtil.FormatSize(entry.Length)));
            return;
        }

        SetStatus(Loc.T("open.status", entry.Name));
        try
        {
            var dir = LinuxShell.NewTempDir();
            await Task.Run(() => new Extractor(vol).Extract([entry], dir));
            var file = Directory.EnumerateFiles(dir).FirstOrDefault() ?? throw new IOException(Loc.T("status.extractFailedFile"));
            if (ImageSession.IsSupportedFile(file))
            {
                // disk image or archive inside the volume: open it here as a further level
                await OpenImagesAsync([file]);
                return;
            }

            LinuxShell.Open(file);
            SetStatus(Loc.T("status.opened", entry.Name));
        }
        catch (Exception ex)
        {
            SetStatus(Loc.T("open.failed"));
            await MessageDialog.ShowAsync(this, ex.Message);
        }
    }

    private void ListMenu_Opening(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        var rows = SelectedRows();
        MenuOpen.IsEnabled = rows.Count == 1;
        MenuExtract.IsEnabled = ExtractButton.IsEnabled;
        MenuShowFolder.IsVisible = _searchMode;
    }

    private void MenuOpen_Click(object? sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is RowItem row)
        {
            Activate(row);
        }
    }

    private void MenuShowFolder_Click(object? sender, RoutedEventArgs e)
    {
        if (_current != null && List.SelectedItem is RowItem { Entry: { } entry })
        {
            _ = NavigateAsync(_current with { Path = PathUtil.GetParent(entry.Path) }, selectName: entry.Name);
        }
    }

    private async void MenuCopyPath_Click(object? sender, RoutedEventArgs e)
    {
        var paths = SelectedEntries().Select(x => x.UnixPath).ToList();
        if (paths.Count > 0 && Clipboard != null)
        {
            await Clipboard.SetTextAsync(string.Join(Environment.NewLine, paths));
            SetStatus(paths.Count == 1 ? Loc.T("status.copied", paths[0]) : Loc.T("status.copiedN", paths.Count));
        }
    }

    // ───────────────────────────── Search ─────────────────────────────

    private void SearchBox_KeyDown(object? sender, KeyEventArgs e)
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
            e.Handled = true;
            var text = (SearchBox.Text ?? "").Trim();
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
            SetStatus(Loc.T("search.needVolume"));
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
        SetPreviewHeader(Icons.Search, Brushes2.Volume, Loc.T("search.title", pattern), Loc.T("search.info", PathUtil.ToUnix(root)));
        var cts = BeginOperation(Loc.T("search.running", pattern));
        var hits = 0;
        _searchRunning = true;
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
                        Dispatcher.UIThread.Post(() => FlushSearch(buffer));
                    }

                    if (++hits >= 20000)
                    {
                        break;
                    }
                }
            }, cts.Token);
            FlushSearch(buffer);
            SetStatus(Loc.T("search.done", _items.Count, pattern, PathUtil.ToUnix(root)) + (hits >= 20000 ? Loc.T("search.limit") : ""));
        }
        catch (OperationCanceledException)
        {
            SetStatus(Loc.T("search.cancelled", _items.Count));
        }
        catch (Exception ex)
        {
            SetStatus(Loc.T("search.failed", ex.Message));
        }
        finally
        {
            _searchRunning = false;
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

        ProgressText.Text = Loc.T("search.progress", _items.Count);
    }

    private void EnterSearchMode()
    {
        _searchMode = true;
        ColFolder.IsVisible = true;
        UpButton.IsEnabled = true;
    }

    private void ExitSearchMode()
    {
        if (!_searchMode)
        {
            return;
        }

        _searchMode = false;
        ColFolder.IsVisible = false;
        if (IsBusy && _searchRunning)
        {
            _opCts?.Cancel();
        }
    }

    // ───────────────────────────── Preview ─────────────────────────────

    private void ClearPreview()
    {
        _previewCts?.Cancel();
        PreviewIcon.IsVisible = false;
        PreviewTitle.Text = "";
        PreviewInfo.Text = "";
        PreviewNote.IsVisible = false;
        PreviewButtons.IsVisible = false;
        PreviewUnlockButton.IsVisible = false;
        ShowContent(PreviewKind.None);
    }

    private void ShowContent(PreviewKind kind, string? message = null)
    {
        ImageHost.IsVisible = kind == PreviewKind.Image;
        TextHost.IsVisible = kind is PreviewKind.Text or PreviewKind.Hex;
        PreviewMessage.IsVisible = kind == PreviewKind.Message;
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

    private void SetPreviewHeader(Geometry icon, IBrush brush, string title, string info)
    {
        PreviewIcon.Data = icon;
        PreviewIcon.Foreground = brush;
        PreviewIcon.IsVisible = true;
        PreviewTitle.Text = title;
        ToolTip.SetTip(PreviewTitle, title);
        PreviewInfo.Text = info;
    }

    private void SetNote(string? note)
    {
        PreviewNote.Text = note ?? "";
        PreviewNote.IsVisible = !string.IsNullOrEmpty(note);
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
            SetPreviewHeader(Icons.Package, Brushes2.Archive, s.DisplayName,
                $"{s.SourcePath}\n\n" + string.Join("\n", s.Disks.Select(d => $"Disk: {d.Label}  [{d.Format}]  {PathUtil.FormatSize(d.Capacity)}")) +
                "\n\n" + Loc.T("pv.sessionInfo", s.Volumes.Count));
            return;
        }

        var v = _current.Volume;
        SetPreviewHeader(Icons.Folder, Brushes2.Folder, PathUtil.IsRoot(_current.Path) ? v.Title : PathUtil.GetName(_current.Path),
            Loc.T("pv.folderInfoLinux", PathUtil.ToUnix(_current.Path), v.Title));
    }

    private void ShowVolumePreview(VolumeNode v)
    {
        ClearPreview();
        SetPreviewHeader(v.IsEncrypted ? Icons.Lock : Icons.Volume, v.IsBrowsable ? Brushes2.Volume : Brushes2.Muted, v.Title,
            Loc.T("pv.volType", v.Kind) + "\n" + Loc.T("pv.volFs", v.FileSystemType ?? Loc.T("vol.unknown")) + "\n" + Loc.T("pv.size", PathUtil.FormatSize(v.Length), v.Length) +
            (v.VolumeLabel is { Length: > 0 } l ? "\n" + Loc.T("pv.label", l) : "") + "\n" + Loc.T("pv.identity", v.Identity) +
            (v.EncryptionDetails != null ? "\n" + Loc.T("unlock.encryption", v.EncryptionDetails) : "") +
            (v.Error != null ? "\n\n" + Loc.T("pv.error", v.Error) : "") +
            (v.IsBrowsable || v.IsUnlocked ? "" : "\n\n" + (v.CanUnlock ? Loc.T("pv.unlockHint") : v.UnlockUnsupportedReason ?? Loc.T("pv.notBrowsable"))));
        PreviewUnlockButton.Tag = v;
        PreviewUnlockButton.IsVisible = v.CanUnlock;
    }

    private void ShowMultiPreview(List<RowItem> rows)
    {
        ClearPreview();
        var files = rows.Where(r => r.Entry is { IsDirectory: false }).ToList();
        var dirs = rows.Count(r => r.IsDirectory);
        SetPreviewHeader(Icons.Extract, Brushes2.Image, Loc.T("pv.multiTitle", rows.Count),
            Loc.T("pv.multiInfoLinux", dirs, files.Count, PathUtil.FormatSize(files.Sum(f => f.Entry!.Length))));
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
        SetPreviewHeader(row.Icon, row.IconBrush, entry.Name, BuildInfo(entry, row));
        SetNote(null);
        PreviewButtons.IsVisible = entry.Error == null && !entry.IsSpecial;

        if (entry.Error != null || entry.IsSpecial)
        {
            ShowContent(PreviewKind.Message, entry.Error ?? Loc.T("pv.special"));
            return;
        }

        if (entry.IsDirectory)
        {
            ShowContent(PreviewKind.Message, Loc.T("pv.folder"));
            if (vol != null)
            {
                try
                {
                    var children = await Task.Run(() => vol.List(entry.Path), cts.Token);
                    if (cts.IsCancellationRequested) return;
                    var d = children.Count(c => c.IsDirectory);
                    PreviewInfo.Text += "\n" + Loc.T("pv.folderContent", d, children.Count - d);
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
            await Task.Delay(90, cts.Token);
            ShowContent(PreviewKind.Message, Loc.T("pv.loading"));
            var result = await Task.Run(() => Preview.Build(vol, entry, cts.Token), cts.Token);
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
                    ThemeManager.SetHighlighting(PreviewText, result.Highlighting);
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
                ShowContent(PreviewKind.Message, Loc.T("pv.failed", ex.Message));
            }
        }
    }

    private static string BuildInfo(FsEntry e, RowItem row)
    {
        var lines = new List<string> { Loc.T("pv.type", row.TypeText) };
        if (!e.IsDirectory && e.Error == null)
        {
            lines.Add(Loc.T("pv.size", PathUtil.FormatSize(e.Length), e.Length));
        }

        if (e.ModifiedUtc is { } m)
        {
            lines.Add(Loc.T("pv.modified", m.ToLocalTime().ToString("G")));
        }

        if (e.Mode is { } mode)
        {
            lines.Add(Loc.T("pv.mode", e.ModeString, Convert.ToString(mode & 0xFFF, 8).PadLeft(4, '0')));
            lines.Add(Loc.T("pv.owner", e.OwnerString, e.Uid, e.Gid));
        }

        lines.Add(Loc.T("pv.path", e.UnixPath));
        return string.Join("\n", lines);
    }

    // ───────────────────────────── Extraction ─────────────────────────────

    private void Compare_Click(object? sender, RoutedEventArgs e)
    {
        new CompareWindow(_sessions, CurrentVolume).Show(this);
    }

    private void Extract_Click(object? sender, RoutedEventArgs e)
    {
        if (_current == null || IsBusy)
        {
            if (IsBusy) SetStatus(Loc.T("busy.running"));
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
            summary = items.Count == 1 ? Loc.T("ex.one", items[0].Name) : Loc.T("ex.many", items.Count);
        }
        else if (PathUtil.IsRoot(_current.Path))
        {
            ExtractWholeVolume(vol);
            return;
        }
        else
        {
            items = [vol.Stat(_current.Path)];
            summary = Loc.T("ex.folder", items[0].Name);
        }

        if (items.Count > 0)
        {
            ShowExtractDialog(vol, items, summary, null);
        }
    }

    private async void ExtractWholeVolume(VolumeNode vol)
    {
        if (IsBusy) return;
        try
        {
            var items = vol.List(PathUtil.Root).ToList();
            ShowExtractDialog(vol, items, Loc.T("ex.volume"), vol.Title);
        }
        catch (Exception ex)
        {
            await MessageDialog.ShowAsync(this, ex.Message);
        }
    }

    private async void ShowExtractDialog(VolumeNode vol, List<FsEntry> items, string summary, string? sourceOverride)
    {
        var baseName = System.IO.Path.GetFileNameWithoutExtension(vol.Session.DisplayName);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var defaultTarget = _settings.LastExtractDir is { } last && Directory.Exists(last)
            ? last
            : System.IO.Path.Combine(home, "VirtualDisk Inspector", NameMapper.SanitizeUnix(baseName));
        var source = sourceOverride ?? string.Join(", ", items.Take(5).Select(i => i.UnixPath)) + (items.Count > 5 ? $" … (+{items.Count - 5})" : "");
        var parentName = PathUtil.GetName(PathUtil.GetParent(items[0].Path));
        var archiveName = items.Count == 1 ? System.IO.Path.GetFileNameWithoutExtension(items[0].Name) is { Length: > 0 } n ? n : items[0].Name
            : sourceOverride == null && parentName.Length > 0 ? parentName : baseName;
        var dlg = new ExtractWindow(_settings, summary, Loc.T("ex.from", vol.Session.DisplayName, source), items[0].UnixPath, defaultTarget, archiveName);
        if (await dlg.ShowDialog<bool>(this) != true)
        {
            return;
        }

        _settings.SaveAsArchive = dlg.AsArchive;
        if (dlg.AsArchive)
        {
            _settings.PackFormat = dlg.Format;
            _settings.LastExtractDir = System.IO.Path.GetDirectoryName(dlg.TargetDirectory);
            _settings.PreserveFullPath = dlg.Options.PreserveFullPath;
            _settings.OpenFolderAfterExtract = dlg.OpenAfter;
            _settings.Save();
            await RunPackAsync(vol, items, dlg.TargetDirectory, dlg.Format, dlg.Options.PreserveFullPath, dlg.OpenAfter);
            return;
        }

        var options = dlg.Options;
        _settings.LastExtractDir = dlg.TargetDirectory;
        _settings.PreserveFullPath = options.PreserveFullPath;
        _settings.Overwrite = options.Overwrite;
        _settings.OpenFolderAfterExtract = dlg.OpenAfter;
        _settings.Save();
        await RunExtractionAsync(vol, items, dlg.TargetDirectory, options, dlg.OpenAfter);
    }

    /// <summary>Saves the selection as one archive file (.tar.gz, .tar.zst, .tar, .zip).</summary>
    private async Task RunPackAsync(VolumeNode vol, List<FsEntry> items, string file, VirtualDiskInspector.Core.Archives.PackFormat format, bool fullPath, bool openAfter)
    {
        var cts = BeginOperation(Loc.T("ex.analyzing"));
        var progress = ExtractProgressReporter();
        try
        {
            var result = await Task.Run(() => VirtualDiskInspector.Core.Archives.ArchiveWriter.Pack(vol, items, file, format, fullPath, progress, cts.Token), cts.Token);
            EndOperation(cts);
            SetStatus(Loc.T("pack.done", result.Files, file, PathUtil.FormatSize(new FileInfo(file).Length), result.Duration.ToString(@"mm\:ss")));
            if (result.Errors.Count > 0 || result.SkippedSpecial.Count > 0 || result.BrokenLinks.Count > 0)
            {
                MessageDialog.ShowText(this, result.Errors.Count > 0 ? Loc.T("ex.finishedErrors", result.Errors.Count) : Loc.T("ex.finished"),
                    Loc.T("rep.target", file) + "\n" + result.BuildReport());
            }

            if (openAfter && System.IO.Path.GetDirectoryName(file) is { } dir)
            {
                LinuxShell.Open(dir);
            }
        }
        catch (OperationCanceledException)
        {
            EndOperation(cts);
            SetStatus(Loc.T("ex.cancelled"));
        }
        catch (Exception ex)
        {
            EndOperation(cts);
            SetStatus(Loc.T("ex.failed"));
            await MessageDialog.ShowAsync(this, ex.Message);
        }
    }

    private Progress<ExtractProgress> ExtractProgressReporter() => new(p =>
        {
            if (p.Phase == ExtractPhase.Analyze)
            {
                ProgressBar.IsIndeterminate = true;
                ProgressText.Text = Loc.T("ex.analyzingN", p.FilesTotal, PathUtil.FormatSize(p.BytesTotal));
                return;
            }

            ProgressBar.IsIndeterminate = false;
            ProgressBar.Value = p.BytesTotal > 0 ? p.BytesDone * 1000.0 / p.BytesTotal : p.FilesTotal > 0 ? p.FilesDone * 1000.0 / p.FilesTotal : 0;
            ProgressText.Text = Loc.T("ex.progress", p.FilesDone, p.FilesTotal, PathUtil.FormatSize(p.BytesDone), PathUtil.FormatSize(p.BytesTotal));
            if (p.CurrentPath != null)
            {
                StatusText.Text = Loc.T("ex.current", p.CurrentPath);
            }
        });

    private async Task RunExtractionAsync(VolumeNode vol, List<FsEntry> items, string target, ExtractOptions options, bool openAfter)
    {
        var cts = BeginOperation(Loc.T("ex.analyzing"));
        var progress = ExtractProgressReporter();
        try
        {
            var result = await Task.Run(() => new Extractor(vol, options).Extract(items, target, progress, cts.Token), cts.Token);
            EndOperation(cts);
            SetStatus(Loc.T("ex.done", result.Files, PathUtil.FormatSize(result.Bytes), target, result.Duration.ToString(@"mm\:ss")));
            if (result.Errors.Count > 0 || result.Renamed.Count > 0 || result.SkippedSpecial.Count > 0 || result.BrokenLinks.Count > 0)
            {
                MessageDialog.ShowText(this, result.Errors.Count > 0 ? Loc.T("ex.finishedErrors", result.Errors.Count) : Loc.T("ex.finished"),
                    Loc.T("rep.target", target) + "\n" + result.BuildReport());
            }

            if (openAfter)
            {
                LinuxShell.Open(target);
            }
        }
        catch (OperationCanceledException)
        {
            EndOperation(cts);
            SetStatus(Loc.T("ex.cancelled"));
        }
        catch (Exception ex)
        {
            EndOperation(cts);
            SetStatus(Loc.T("ex.failed"));
            await MessageDialog.ShowAsync(this, ex.Message);
        }
    }

    private async void ExportRawVolume(VolumeNode vol)
    {
        if (IsBusy) return;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Loc.T("raw.title"),
            SuggestedFileName = NameMapper.SanitizeUnix($"{System.IO.Path.GetFileNameWithoutExtension(vol.Session.DisplayName)}-{vol.Kind}.img").Replace(' ', '_'),
            DefaultExtension = "img",
        });
        var path = file?.TryGetLocalPath();
        if (path == null)
        {
            return;
        }

        var cts = BeginOperation(Loc.T("raw.running"));
        var progress = new Progress<long>(done =>
        {
            ProgressBar.IsIndeterminate = false;
            ProgressBar.Value = vol.Length > 0 ? done * 1000.0 / vol.Length : 0;
            ProgressText.Text = Loc.T("raw.progress", PathUtil.FormatSize(done), PathUtil.FormatSize(vol.Length));
        });
        try
        {
            await Task.Run(() =>
            {
                using var src = vol.OpenRawVolume();
                using var dst = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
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
            SetStatus(Loc.T("raw.saved", path));
        }
        catch (OperationCanceledException)
        {
            try { File.Delete(path); } catch { /* best effort */ }
            SetStatus(Loc.T("raw.cancelled"));
        }
        catch (Exception ex)
        {
            SetStatus(Loc.T("raw.failed"));
            await MessageDialog.ShowAsync(this, ex.Message);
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
        ProgressPanel.IsVisible = true;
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
        ProgressPanel.IsVisible = false;
        ProgressBar.IsIndeterminate = false;
        UpdateButtons();
        cts.Dispose();
    }

    private void CancelOperation_Click(object? sender, RoutedEventArgs e) => _opCts?.Cancel();

    // ───────────────────────────── Drag & drop to the file manager ─────────────────────────────

    private void List_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var props = e.GetCurrentPoint(List).Properties;
        var onRow = (e.Source as Visual)?.FindAncestorOfType<DataGridRow>() != null;
        _dragPress = props.IsLeftButtonPressed && onRow ? e : null;
        _dragStart = e.GetPosition(List);
    }

    private void List_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragPress == null || !e.GetCurrentPoint(List).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var p = e.GetPosition(List);
        if (Math.Abs(p.X - _dragStart.X) < 6 && Math.Abs(p.Y - _dragStart.Y) < 6)
        {
            return;
        }

        var press = _dragPress;
        _dragPress = null;
        _ = StartDragOutAsync(press);
    }

    /// <summary>
    /// File managers need real files, so the selection is extracted to a temp folder first and then offered via XDND
    /// (text/uri-list). Large selections are refused – the extract dialog handles those with progress.
    /// </summary>
    private async Task StartDragOutAsync(PointerPressedEventArgs press)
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
                await MessageDialog.ShowAsync(this, Loc.T("drag.tooBig", PathUtil.FormatSize(DragByteLimit), DragFileLimit));
                return;
            }
        }

        var data = new DataTransfer();
        try
        {
            SetStatus(Loc.T("drag.preparing", files));
            var dir = LinuxShell.NewTempDir();
            new Extractor(vol).Extract(items, dir);
            foreach (var path in Directory.EnumerateFileSystemEntries(dir))
            {
                IStorageItem? storageItem = Directory.Exists(path)
                    ? await StorageProvider.TryGetFolderFromPathAsync(path)
                    : await StorageProvider.TryGetFileFromPathAsync(path);
                if (storageItem != null)
                {
                    data.Add(DataTransferItem.CreateFile(storageItem));
                }
            }
        }
        catch (Exception ex)
        {
            SetStatus(Loc.T("drag.failed", ex.Message));
            return;
        }

        var result = await DragDrop.DoDragDropAsync(press, data, DragDropEffects.Copy);
        SetStatus(result == DragDropEffects.None ? Loc.T("drag.cancelled") : Loc.T("drag.copied", items.Count));
    }

    // ───────────────────────────── Menu / misc ─────────────────────────────

    private void BuildThemeMenu()
    {
        ThemeMenu.Items.Clear();
        foreach (var (mode, key) in new[] { (ThemeManager.System, "theme.system"), (ThemeManager.Light, "theme.light"), (ThemeManager.Dark, "theme.dark") })
        {
            var item = new MenuItem { Header = Loc.T(key), ToggleType = MenuItemToggleType.Radio, IsChecked = ThemeManager.Mode == mode };
            item.Click += (_, _) =>
            {
                ThemeManager.SetMode(mode);
                _settings.Theme = mode;
                _settings.Save();
                BuildThemeMenu();
            };
            ThemeMenu.Items.Add(item);
        }
    }

    private void BuildLanguageMenu()
    {
        LanguageMenu.Items.Clear();
        AddLanguageItem(null, Loc.T("menu.languageAuto"));
        LanguageMenu.Items.Add(new Separator());
        for (var i = 0; i < Loc.Languages.Length; i++)
        {
            AddLanguageItem(Loc.Languages[i], Loc.NativeNames[i]);
        }
    }

    private void AddLanguageItem(string? code, string header)
    {
        var item = new MenuItem
        {
            Header = header,
            ToggleType = MenuItemToggleType.Radio,
            IsChecked = string.Equals(_settings.Language ?? "", code ?? "", StringComparison.OrdinalIgnoreCase),
        };
        item.Click += (_, _) => ChangeLanguage(code);
        LanguageMenu.Items.Add(item);
    }

    private async void ChangeLanguage(string? code)
    {
        var changed = Loc.Resolve(code) != Loc.Language;
        _settings.Language = code;
        _settings.Save();
        BuildLanguageMenu();
        if (!changed || !await MessageDialog.AskAsync(this, Loc.TIn(Loc.Resolve(code), "lang.restart")))
        {
            return;
        }

        var psi = new System.Diagnostics.ProcessStartInfo(LinuxShell.ExecutablePath) { UseShellExecute = false };
        foreach (var s in _sessions)
        {
            psi.ArgumentList.Add(s.SourcePath);
        }

        System.Diagnostics.Process.Start(psi);
        Close();
    }

    private async void RegisterDesktop_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            LinuxShell.RegisterDesktopEntry();
            var managers = FileManagerMenus.Register(LinuxShell.ExecutablePath);
            await MessageDialog.ShowAsync(this, Loc.T("fm.registered", managers.Count > 0 ? string.Join(", ", managers) : "–"));
        }
        catch (Exception ex)
        {
            await MessageDialog.ShowAsync(this, ex.Message);
        }
    }

    private void UnregisterDesktop_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            LinuxShell.UnregisterDesktopEntry();
            SetStatus(Loc.T("linux.unregistered"));
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message);
        }
    }

    private async void About_Click(object? sender, RoutedEventArgs e) => await new AboutWindow().ShowDialog(this);

    private void SetStatus(string text) => StatusText.Text = text;

    // ───────────────────────────── Automated screenshot (for testing) ─────────────────────────────

    internal async Task RunScreenshotAsync(string output, string? image, string? nav, string? select, string? search, bool about)
    {
        if (about)
        {
            var win = new AboutWindow();
            win.ShowTab(Program.Arg("--tab"));
            _ = win.ShowDialog(this);
            await Task.Delay(1500);
            Save(win, output);
            win.Close();
            return;
        }

        if (image != null)
        {
            await OpenImagesAsync([image]);
            var encrypted = _sessions.LastOrDefault()?.Volumes.FirstOrDefault(v => v.CanUnlock);
            if (encrypted != null && Program.Args.Contains("--unlock-dialog"))
            {
                var dlg = new UnlockWindow(encrypted);
                _ = dlg.ShowDialog(this);
                await Task.Delay(1500);
                Save(dlg, output);
                dlg.Close();
                return;
            }

            // Test only: unlock with a password from the environment (never from the command line).
            if (encrypted != null && Environment.GetEnvironmentVariable("VDI_TEST_PASSWORD") is { Length: > 0 } pw)
            {
                var children = await Task.Run(() => encrypted.Session.Unlock(encrypted, System.Text.Encoding.UTF8.GetBytes(pw)));
                ApplyUnlocked(encrypted, children);
                await Task.Delay(800);
            }

            // Test: compare with a second image (--compare imageB [--thorough] [--select /path])
            if (Program.Arg("--compare") is { } imageB)
            {
                var first = _sessions[0].Volumes.First(v => v.IsBrowsable);
                await OpenImagesAsync([imageB]);
                var cmp = new CompareWindow(_sessions, first);
                cmp.Show(this);
                await cmp.RunTestAsync(Program.Args.Contains("--thorough"), select);
                await Task.Delay(1500);
                Save(cmp, output);
                cmp.Close();
                return;
            }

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
        }

        if (Program.Args.Contains("--extract-dialog") && CurrentVolume is { } dv && _current != null)
        {
            // Test: extract dialog in "archive file" mode for the selection
            var sel = SelectedRows().Where(r => r.Entry != null).Select(r => r.Entry!).ToList();
            if (sel.Count == 0)
            {
                sel = dv.List(_current.Path).ToList();
            }

            _settings.SaveAsArchive = true;
            var dlg = new ExtractWindow(_settings, Loc.T("ex.many", sel.Count), Loc.T("ex.from", dv.Session.DisplayName, sel[0].UnixPath), sel[0].UnixPath,
                "/home/demo/VirtualDisk Inspector", sel.Count == 1 ? sel[0].Name : "export");
            _ = dlg.ShowDialog(this);
            await Task.Delay(1500);
            Save(dlg, output);
            dlg.Close();
            return;
        }

        if (Program.Arg("--switch-theme") is { } mode)
        {
            await Task.Delay(800);
            ThemeManager.SetMode(mode);
        }

        await Task.Delay(1800);
        Save(this, output);
    }

    internal static void SaveScreenshot(Window w, string output) => Save(w, output);

    /// <summary>File manager "Compare with…": opens the image, then the comparison window asking for image B.</summary>
    internal async Task OpenCompareWithAsync(string image)
    {
        await OpenImagesAsync([image]);
        var session = _sessions.FirstOrDefault(s => s.SourcePath == Path.GetFullPath(image));
        if (session == null)
        {
            return;
        }

        var win = new CompareWindow(_sessions, session.Volumes.FirstOrDefault(v => v.IsBrowsable));
        win.Show(this);
        await win.AddImageAsync();
    }

    private static void Save(Window w, string output)
    {
        var size = new PixelSize((int)w.Bounds.Width, (int)w.Bounds.Height);
        using var rtb = new RenderTargetBitmap(size, new Vector(96, 96));
        rtb.Render(w);
        rtb.Save(output);
    }
}
