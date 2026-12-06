using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using VirtualDiskInspector.Core;
using VirtualDiskInspector.Core.About;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Desktop;

/// <summary>About window: overview with system information, licenses of all components, disclaimer.</summary>
public partial class AboutWindow : Window
{
    private readonly List<ThirdPartyComponent> _components = [Licenses.Self, .. Licenses.Shared, .. Licenses.Linux];

    public AboutWindow()
    {
        InitializeComponent();
        VersionPill.Text = Loc.T("about.rowVersion") + " " + AppInfo.Version;
        PlatformPill.Text = SystemInfo.Platform;
        RuntimePill.Text = SystemInfo.Runtime;
        SourceButton.Tag = Licenses.ProjectUrl;
        ToolTip.SetTip(SourceButton, Licenses.ProjectUrl);
        CopyrightText.Text = $"© {DateTime.Now.Year} David Moes & Gerard Grommek · NIXschool.com";

        foreach (var (label, value) in SystemInfo.Rows())
        {
            var row = SystemGrid.RowDefinitions.Count;
            SystemGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var l = new TextBlock { Text = label, Margin = new Thickness(0, 3, 20, 3), Classes = { "muted" } };
            var v = new SelectableTextBlock { Text = value, Margin = new Thickness(0, 3, 0, 3), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
            Grid.SetRow(l, row);
            Grid.SetRow(v, row);
            Grid.SetColumn(v, 1);
            SystemGrid.Children.Add(l);
            SystemGrid.Children.Add(v);
        }

        ApplySearch();
    }

    /// <summary>Test hook: open a specific tab (overview, licenses, disclaimer).</summary>
    internal void ShowTab(string? tab) => Tabs.SelectedIndex = tab switch { "licenses" => 1, "disclaimer" => 2, _ => 0 };

    private void Search_Changed(object? sender, TextChangedEventArgs e) => ApplySearch();

    private void ApplySearch()
    {
        var q = (SearchBox.Text ?? "").Trim();
        var items = _components.Where(c => q.Length == 0 || c.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
            || c.Purpose.Contains(q, StringComparison.OrdinalIgnoreCase) || c.License.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        ComponentList.ItemsSource = items;
        CountText.Text = Loc.T("about.components", items.Count);
        if (items.Count > 0)
        {
            ComponentList.SelectedIndex = 0;
        }
    }

    private void ComponentList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ComponentList.SelectedItem is not ThirdPartyComponent c)
        {
            return;
        }

        ComponentTitle.Text = c.Header;
        ComponentMeta.Text = $"{c.License} · {c.Purpose}";
        ProjectButton.Tag = c.Url;
        ToolTip.SetTip(ProjectButton, c.Url);
        LicenseBox.Text = c.LicenseText;
    }

    private async void Link_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string url })
        {
            try
            {
                await Launcher.LaunchUriAsync(new Uri(url));
            }
            catch
            {
                // no browser / mail client configured
            }
        }
    }

    private async void Copy_Click(object? sender, RoutedEventArgs e)
    {
        if (Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(SystemInfo.ToText());
            CopyText.Text = Loc.T("about.copied");
            DispatcherTimer.RunOnce(() => CopyText.Text = Loc.T("about.copy"), TimeSpan.FromSeconds(2));
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
