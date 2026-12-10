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
using VirtualDiskInspector.Core.Localization;
using PreviewKind = VirtualDiskInspector.Core.Preview.PreviewKind;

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
    private string _sortKey = "col.name";
    private bool _sortDesc;
    private CancellationTokenSource? _previewCts;
    private CancellationTokenSource? _opCts;
    private Point _dragStart;
    private bool _dragArmed;
    private bool _searchRunning;

    public MainWindow()
    {
        InitializeComponent();
        string[] keys = ["col.name", "col.size", "col.modified", "col.type", "col.mode", "col.owner"];
        for (var i = 0; i < Columns.Columns.Count; i++)
        {
            _columnTitles[Columns.Columns[i]] = keys[i];
        }

        _folderColumn = new GridViewColumn { Header = Loc.T("col.folder"), Width = 260, DisplayMemberBinding = new System.Windows.Data.Binding(nameof(RowItem.FolderText)) };
        _columnTitles[_folderColumn] = "col.folder";
        BuildLanguageMenu();
        BuildThemeMenu();
        ThemeManager.Changed += () => PreviewText.TextArea.TextView.Redraw();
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

            SetStatus(Loc.T("open.status", Path.GetFileName(path)));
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
                    MessageBox.Show(this, string.Join(Environment.NewLine, session.Warnings), Loc.T("open.warnings"), MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                SetStatus(Loc.T("open.failed"));
                MessageBox.Show(this, Loc.T("open.failedMsg", Path.GetFileName(path), ex.Message), "VirtualDisk Inspector", MessageBoxButton.OK, MessageBoxImage.Warning);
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
            Title = Loc.T("open.dialogTitle"),
            Multiselect = true,
            Filter = Loc.T("open.filter") + "|" + string.Join(";", ShellIntegration.ImageExtensions.Select(x => "*" + x)) + ";*.vma.lzo|" + Loc.T("open.allFiles") + "|*.*",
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
        var closeItem = new MenuItem { Header = Loc.T("menu.closeImage") };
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
        var glyph = vol.IsUnlocked ? Glyphs.Unlock : vol.IsEncrypted ? Glyphs.Lock : Glyphs.Volume;
        var brush = vol.IsBrowsable ? FileKinds.VolumeBrush : vol.IsEncrypted ? FileKinds.FolderBrush : FileKinds.MutedBrush;
        var item = MakeTreeItem(glyph, brush, text, new TreeTag(vol.Session, vol, PathUtil.Root), vol.IsBrowsable);
        item.ToolTip = vol.Error ?? vol.EncryptionDetails ?? (vol.IsBrowsable ? vol.Identity : Loc.T("tree.notBrowsable", vol.FileSystemType ?? Loc.T("tree.unknownFs")));
        var menu = new ContextMenu();
        if (vol.CanUnlock)
        {
            var unlock = new MenuItem { Header = Loc.T("menu.unlock"), FontWeight = FontWeights.SemiBold };
            unlock.Click += (_, _) => UnlockVolume(vol);
            menu.Items.Add(unlock);
            item.MouseDoubleClick += (_, e) =>
            {
                if (item.IsSelected && vol.CanUnlock)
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

    /// <summary>Finds the tree item of a volume (searches session, disk and volume levels, not folders).</summary>
    private TreeViewItem? FindVolumeItem(VolumeNode vol)
    {
        IEnumerable<TreeViewItem> Walk(ItemCollection items)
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

    private void UnlockVolume(VolumeNode vol)
    {
        if (!vol.CanUnlock)
        {
            if (vol.UnlockUnsupportedReason != null)
            {
                MessageBox.Show(this, Loc.T("unlock.unsupported", vol.UnlockUnsupportedReason), Title, MessageBoxButton.OK, MessageBoxImage.Information);
            }

            return;
        }

        var dlg = new UnlockWindow(vol) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            ApplyUnlocked(vol, dlg.Result);
        }
    }

    private void ApplyUnlocked(VolumeNode vol, IReadOnlyList<VolumeNode> result)
    {
        // Replace the tree item (new icon, menu) and show the volumes found inside.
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

    private void PreviewUnlock_Click(object sender, RoutedEventArgs e)
    {
        if (PreviewUnlockButton.Tag is VolumeNode vol)
        {
            UnlockVolume(vol);
        }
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
            SetStatus(Loc.T("nav.folderError", ex.Message));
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
            MessageBox.Show(this, Loc.T("busy.finishFirst"), Title);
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
            SetStatus(Loc.T("nav.error", ex.Message));
            MessageBox.Show(this, Loc.T("nav.folderErrorMsg", ex.Message), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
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
                    SetStatus(Loc.T("nav.notFound", PathUtil.ToUnix(path)));
                }
            }
        }
        catch (Exception ex)
        {
            SetStatus(Loc.T("nav.notFound", ex.Message));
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
            "col.size" => r => r.SortSize,
            "col.modified" => r => r.SortDate,
            "col.type" => r => r.TypeText,
            "col.mode" => r => r.ModeText,
            "col.owner" => r => r.OwnerText,
            "col.folder" => r => r.FolderText,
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
        foreach (var (col, key) in _columnTitles)
        {
            var title = Loc.T(key);
            col.Header = key == _sortKey ? $"{title} {(_sortDesc ? "▼" : "▲")}" : title;
        }
    }

    private List<RowItem> SelectedRows() => List.SelectedItems.OfType<RowItem>().ToList();

    private List<FsEntry> SelectedEntries() => SelectedRows().Where(r => r.Entry != null).Select(r => r.Entry!).ToList();

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var rows = SelectedRows();
        UpdateButtons();
        ExtractButtonText.Text = rows.Count > 0 ? Loc.T("tb.extractN", rows.Count) : Loc.T("tb.extract");
        if (rows.Count == 0)
        {
            UpdateListStatus();
            ShowLocationPreview();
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
        var files = _items.Count - dirs;
        var size = _items.Where(r => r.Entry is { IsDirectory: false }).Sum(r => r.Entry!.Length);
        SetStatus(Loc.T("status.folder", _items.Count, dirs, files, PathUtil.FormatSize(size)));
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

        // never start programs or scripts from an (untrusted) image by double-click
        if (!withDialog && VirtualDiskInspector.Core.Security.FileSafety.IsRunnable(entry) && !ImageSession.IsSupportedFile(entry.Name))
        {
            MessageBox.Show(this, Loc.T("sec.blockedExec", entry.Name), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (entry.Length > VirtualDiskInspector.Core.Security.Limits.TempBudget(ShellIntegration.TempRoot))
        {
            MessageBox.Show(this, Loc.T("sec.tempNoSpace", PathUtil.FormatSize(entry.Length)), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SetStatus(Loc.T("open.status", entry.Name));
        try
        {
            var dir = ShellIntegration.NewTempDir();
            await Task.Run(() => new Extractor(vol).Extract([entry], dir));
            var file = Directory.EnumerateFiles(dir).FirstOrDefault();
            if (file == null)
            {
                throw new IOException(Loc.T("status.extractFailedFile"));
            }

            // temporary copies count as "from the internet": Office Protected View, SmartScreen
            VirtualDiskInspector.Core.Security.FileSafety.MarkFromInternet(file);

            if (!withDialog && ImageSession.IsSupportedFile(file))
            {
                // disk image or archive inside the volume: open it here as a further level
                await OpenImagesAsync([file]);
                return;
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

            SetStatus(Loc.T("status.opened", entry.Name));
        }
        catch (Exception ex)
        {
            SetStatus(Loc.T("open.failed"));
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
            SetStatus(paths.Count == 1 ? Loc.T("status.copied", paths[0]) : Loc.T("status.copiedN", paths.Count));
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
        SetPreviewHeader(Glyphs.Search, FileKinds.VolumeBrush, Loc.T("search.title", pattern),
            Loc.T("search.info", PathUtil.ToUnix(root)));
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
                        Dispatcher.BeginInvoke(() => FlushSearch(buffer));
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
        if (IsBusy && _searchRunning)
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
        PreviewUnlockButton.Visibility = Visibility.Collapsed;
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
                "\n\n" + Loc.T("pv.sessionInfo", s.Volumes.Count));
            return;
        }

        var v = _current.Volume;
        SetPreviewHeader(Glyphs.Folder, FileKinds.FolderBrush, PathUtil.IsRoot(_current.Path) ? v.Title : PathUtil.GetName(_current.Path),
            Loc.T("pv.folderInfo", PathUtil.ToUnix(_current.Path), v.Title));
    }

    private void ShowVolumePreview(VolumeNode v)
    {
        ClearPreview();
        SetPreviewHeader(v.IsBrowsable ? Glyphs.Volume : Glyphs.Lock, v.IsBrowsable ? FileKinds.VolumeBrush : FileKinds.MutedBrush, v.Title,
            Loc.T("pv.volType", v.Kind) + "\n" + Loc.T("pv.volFs", v.FileSystemType ?? Loc.T("vol.unknown")) + "\n" + Loc.T("pv.size", PathUtil.FormatSize(v.Length), v.Length) +
            (v.VolumeLabel is { Length: > 0 } l ? "\n" + Loc.T("pv.label", l) : "") + "\n" + Loc.T("pv.identity", v.Identity) +
            (v.EncryptionDetails != null ? "\n" + Loc.T("unlock.encryption", v.EncryptionDetails) : "") +
            (v.Error != null ? "\n\n" + Loc.T("pv.error", v.Error) : "") +
            (v.IsBrowsable || v.IsUnlocked ? "" : "\n\n" + (v.CanUnlock ? Loc.T("pv.unlockHint") : v.UnlockUnsupportedReason ?? Loc.T("pv.notBrowsable"))));
        PreviewUnlockButton.Tag = v;
        PreviewUnlockButton.Visibility = v.CanUnlock ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowMultiPreview(List<RowItem> rows)
    {
        ClearPreview();
        var files = rows.Where(r => r.Entry is { IsDirectory: false }).ToList();
        var dirs = rows.Count(r => r.IsDirectory);
        SetPreviewHeader(Glyphs.Extract, FileKinds.ImageBrush, Loc.T("pv.multiTitle", rows.Count),
            Loc.T("pv.multiInfo", dirs, files.Count, PathUtil.FormatSize(files.Sum(f => f.Entry!.Length))));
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
            await Task.Delay(90, cts.Token); // debounce fast arrow-key scrolling
            ShowContent(PreviewKind.Message, Loc.T("pv.loading"));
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

    private void Compare_Click(object sender, RoutedEventArgs e)
    {
        var win = new CompareWindow(_sessions, CurrentVolume) { Owner = this };
        win.Show();
    }

    private void Extract_Click(object sender, RoutedEventArgs e)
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

        ShowExtractDialog(vol, items, Loc.T("ex.volume"), vol.Title);
    }

    private void ShowExtractDialog(VolumeNode vol, List<FsEntry> items, string summary, string? sourceOverride)
    {
        var baseName = Path.GetFileNameWithoutExtension(vol.Session.DisplayName);
        var defaultRoot = _settings.LastExtractDir is { } last && Directory.Exists(last)
            ? last
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VirtualDisk Inspector");
        var defaultTarget = _settings.LastExtractDir is { } l2 && Directory.Exists(l2) ? l2 : Path.Combine(defaultRoot, NameMapper.Sanitize(baseName));
        var source = sourceOverride ?? string.Join(", ", items.Take(5).Select(i => i.UnixPath)) + (items.Count > 5 ? $" … (+{items.Count - 5})" : "");
        var parentName = PathUtil.GetName(PathUtil.GetParent(items[0].Path));
        var archiveName = items.Count == 1 ? Path.GetFileNameWithoutExtension(items[0].Name) is { Length: > 0 } n ? n : items[0].Name
            : sourceOverride == null && parentName.Length > 0 ? parentName : baseName;
        var dlg = new ExtractWindow(_settings, summary, Loc.T("ex.from", vol.Session.DisplayName, source), items[0].UnixPath, defaultTarget, archiveName) { Owner = this };
        if (dlg.ShowDialog() != true)
        {
            return;
        }

        _settings.SaveAsArchive = dlg.AsArchive;
        if (dlg.AsArchive)
        {
            _settings.PackFormat = dlg.Format;
            _settings.LastExtractDir = Path.GetDirectoryName(dlg.TargetDirectory);
            _settings.PreserveFullPath = dlg.Options.PreserveFullPath;
            _settings.OpenFolderAfterExtract = dlg.OpenAfter;
            _settings.Save();
            _ = RunPackAsync(vol, items, dlg.TargetDirectory, dlg.Format, dlg.Options.PreserveFullPath, dlg.OpenAfter);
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
            ShowExtractResult(result, file);
            if (openAfter)
            {
                ShellIntegration.SelectInExplorer(file);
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
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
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
            ShowExtractResult(result, target);
            if (openAfter)
            {
                ShellIntegration.ShowInExplorer(target);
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

        var report = Loc.T("rep.target", target) + "\n" + result.BuildReport();
        var win = new Window
        {
            Title = result.Errors.Count > 0 ? Loc.T("ex.finishedErrors", result.Errors.Count) : Loc.T("ex.finished"),
            Owner = this,
            Width = 820,
            Height = 520,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (Brush)FindResource("ContentBrush"),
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
            Title = Loc.T("raw.title"),
            FileName = NameMapper.Sanitize($"{Path.GetFileNameWithoutExtension(vol.Session.DisplayName)}-{vol.Kind}.img"),
            Filter = Loc.T("raw.filter") + "|" + Loc.T("open.allFiles") + "|*.*",
        };
        if (dlg.ShowDialog(this) != true)
        {
            return;
        }

        _ = RunRawExportAsync(vol, dlg.FileName);
    }

    private async Task RunRawExportAsync(VolumeNode vol, string file)
    {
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
            SetStatus(Loc.T("raw.saved", file));
        }
        catch (OperationCanceledException)
        {
            try { File.Delete(file); } catch { /* best effort */ }
            SetStatus(Loc.T("raw.cancelled"));
        }
        catch (Exception ex)
        {
            SetStatus(Loc.T("raw.failed"));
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
                    Loc.T("drag.tooBig", PathUtil.FormatSize(DragByteLimit), DragFileLimit),
                    Title, MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
        }

        string[] paths;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            SetStatus(Loc.T("drag.preparing", files));
            var dir = ShellIntegration.NewTempDir();
            new Extractor(vol).Extract(items, dir);
            foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                VirtualDiskInspector.Core.Security.FileSafety.MarkFromInternet(file); // dropped copies count as "from the internet"
            }

            paths = Directory.EnumerateFileSystemEntries(dir).ToArray();
        }
        catch (Exception ex)
        {
            SetStatus(Loc.T("drag.failed", ex.Message));
            return;
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }

        var data = new DataObject(DataFormats.FileDrop, paths);
        var result = DragDrop.DoDragDrop(List, data, DragDropEffects.Copy);
        SetStatus(result == DragDropEffects.None ? Loc.T("drag.cancelled") : Loc.T("drag.copied", items.Count));
    }

    // ───────────────────────────── Menu / misc ─────────────────────────────

    private void Menu_Click(object sender, RoutedEventArgs e)
    {
        MainMenu.PlacementTarget = (UIElement)sender;
        MainMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        MainMenu.IsOpen = true;
    }

    private void BuildThemeMenu()
    {
        ThemeMenu.Items.Clear();
        foreach (var (mode, key) in new[] { (ThemeManager.System, "theme.system"), (ThemeManager.Light, "theme.light"), (ThemeManager.Dark, "theme.dark") })
        {
            var item = new MenuItem { Header = Loc.T(key), IsCheckable = true, IsChecked = ThemeManager.Mode == mode };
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
        var item = new MenuItem { Header = header, IsCheckable = true, IsChecked = string.Equals(_settings.Language ?? "", code ?? "", StringComparison.OrdinalIgnoreCase) };
        item.Click += (_, _) => ChangeLanguage(code);
        LanguageMenu.Items.Add(item);
    }

    /// <summary>Stores the language and offers a restart (open images are reopened).</summary>
    private void ChangeLanguage(string? code)
    {
        var changed = Loc.Resolve(code) != Loc.Language;
        _settings.Language = code;
        ShellIntegration.SaveUiLanguage(Loc.Resolve(code));
        _settings.Save();
        BuildLanguageMenu();
        if (!changed)
        {
            return;
        }

        var target = Loc.Resolve(code);
        if (MessageBox.Show(this, Loc.TIn(target, "lang.restart"), "VirtualDisk Inspector", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        var args = string.Join(" ", _sessions.Select(s => $"\"{s.SourcePath}\""));
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, args) { UseShellExecute = false });
        Application.Current.Shutdown();
    }

    private void RegisterOpenWith_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ShellIntegration.RegisterOpenWith();
            MessageBox.Show(this,
                Loc.T("win.registered"),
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
            SetStatus(Loc.T("win.unregistered"));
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
            var tabArgs = Environment.GetCommandLineArgs();
            var tabIndex = Array.IndexOf(tabArgs, "--tab");
            win.ShowTab(tabIndex >= 0 && tabIndex + 1 < tabArgs.Length ? tabArgs[tabIndex + 1] : null);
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
        var encrypted = _sessions.LastOrDefault()?.Volumes.FirstOrDefault(v => v.CanUnlock);
        if (encrypted != null && Environment.GetCommandLineArgs().Contains("--unlock-dialog"))
        {
            var dlg = new UnlockWindow(encrypted) { Owner = this, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = 0, ShowActivated = false };
            dlg.Show();
            await Task.Delay(1500);
            SaveElement((FrameworkElement)dlg.Content, dlg, output);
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
        var cmdArgs = Environment.GetCommandLineArgs();
        var cmp = Array.IndexOf(cmdArgs, "--compare");
        if (cmp >= 0 && cmp + 1 < cmdArgs.Length)
        {
            var first = _sessions[0].Volumes.First(v => v.IsBrowsable);
            await OpenImagesAsync([cmdArgs[cmp + 1]]);
            var win = new CompareWindow(_sessions, first) { Owner = this, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = 0, ShowActivated = false };
            win.Show();
            await win.RunTestAsync(cmdArgs.Contains("--thorough"), select);
            await Task.Delay(1200);
            SaveElement((FrameworkElement)win.Content, win, output);
            win.Close();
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

        var args = Environment.GetCommandLineArgs();
        if (args.Contains("--extract-dialog") && CurrentVolume is { } dv)
        {
            // Test: extract dialog in "archive file" mode for the selection
            var sel = SelectedRows().Where(r => r.Entry != null).Select(r => r.Entry!).ToList();
            if (sel.Count == 0)
            {
                sel = dv.List(_current!.Path).ToList();
            }

            _settings.SaveAsArchive = true;
            var dlg = new ExtractWindow(_settings, Loc.T("ex.many", sel.Count), Loc.T("ex.from", dv.Session.DisplayName, sel[0].UnixPath), sel[0].UnixPath,
                @"C:\Users\Demo\Documents\VirtualDisk Inspector", sel.Count == 1 ? sel[0].Name : "export")
            { Owner = this, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = 0, ShowActivated = false };
            dlg.Show();
            await Task.Delay(1200);
            SaveElement((FrameworkElement)dlg.Content, dlg, output);
            dlg.Close();
            return;
        }

        var sw = Array.IndexOf(args, "--switch-theme");
        if (sw >= 0 && sw + 1 < args.Length)
        {
            await Task.Delay(800);
            ThemeManager.SetMode(args[sw + 1]);
        }

        await Task.Delay(1500);
        SaveElement((FrameworkElement)Content, this, output);
    }

    internal static void SaveScreenshot(Window w, string output) => SaveElement((FrameworkElement)w.Content, w, output);

    /// <summary>Explorer "Compare with…": opens the image, then the comparison window asking for image B.</summary>
    internal async Task OpenCompareWithAsync(string image)
    {
        await OpenImagesAsync([image]);
        var session = _sessions.FirstOrDefault(s => string.Equals(s.SourcePath, Path.GetFullPath(image), StringComparison.OrdinalIgnoreCase));
        if (session == null)
        {
            return;
        }

        var first = session.Volumes.FirstOrDefault(v => v.IsBrowsable);
        var win = new CompareWindow(_sessions, first) { Owner = this };
        win.Show();
        await win.AddImageAsync();
    }

    private static void SaveElement(FrameworkElement root, Window owner, string output)
    {
        owner.UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(owner);

        // ActualWidth/Height exclude the element's own margin, but rendering includes the offset.
        var width = root.ActualWidth + root.Margin.Left + root.Margin.Right;
        var height = root.ActualHeight + root.Margin.Top + root.Margin.Bottom;
        var bmp = new RenderTargetBitmap((int)(width * dpi.DpiScaleX), (int)(height * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var bg = new DrawingVisual();
        using (var dc = bg.RenderOpen())
        {
            dc.DrawRectangle(owner.Background ?? Brushes.White, null, new Rect(0, 0, width, height));
        }

        bmp.Render(bg);
        bmp.Render(root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(output);
        enc.Save(fs);
    }
}
