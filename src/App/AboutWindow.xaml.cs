using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using VirtualDiskInspector.Core;
using VirtualDiskInspector.Core.About;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.App;

/// <summary>About window: overview with system information, licenses of all components, disclaimer.</summary>
public partial class AboutWindow : Window
{
    private readonly List<ThirdPartyComponent> _components = [Licenses.Self, .. Licenses.Shared, .. Licenses.Windows];

    public AboutWindow()
    {
        InitializeComponent();
        VersionPill.Text = Loc.T("about.rowVersion") + " " + AppInfo.Version;
        PlatformPill.Text = SystemInfo.Platform;
        RuntimePill.Text = SystemInfo.Runtime;
        SourceButton.Tag = Licenses.ProjectUrl;
        SourceButton.ToolTip = Licenses.ProjectUrl;
        CopyrightText.Text = $"© {DateTime.Now.Year} David Moes & Gerard Grommek · NIXschool.com";

        foreach (var (label, value) in SystemInfo.Rows())
        {
            var row = SystemGrid.RowDefinitions.Count;
            SystemGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var l = new TextBlock { Text = label, Foreground = (Brush)FindResource("MutedBrush"), Margin = new Thickness(0, 3, 20, 3) };

            // read-only TextBox: values can be selected and copied individually
            var v = new TextBox
            {
                Text = value,
                IsReadOnly = true,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Foreground = (Brush)FindResource("TextBrush"),
                Padding = new Thickness(0),
                Margin = new Thickness(0, 3, 0, 3),
                MinHeight = 0,
                TextWrapping = TextWrapping.Wrap,
            };
            Grid.SetRow(l, row);
            Grid.SetRow(v, row);
            Grid.SetColumn(v, 1);
            SystemGrid.Children.Add(l);
            SystemGrid.Children.Add(v);
        }

        ApplySearch();
    }

    /// <summary>Test hook: open a specific tab (overview, licenses, disclaimer).</summary>
    internal void ShowTab(string? tab) =>
        (tab switch { "licenses" => TabLicenses, "disclaimer" => TabDisclaimer, _ => TabOverview }).IsChecked = true;

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (OverviewPanel == null)
        {
            return; // during InitializeComponent
        }

        OverviewPanel.Visibility = TabOverview.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        LicensesPanel.Visibility = TabLicenses.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        DisclaimerPanel.Visibility = TabDisclaimer.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Search_Changed(object sender, TextChangedEventArgs e) => ApplySearch();

    private void ApplySearch()
    {
        if (ComponentList == null)
        {
            return;
        }

        var q = SearchBox.Text.Trim();
        SearchHint.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var items = _components.Where(c => q.Length == 0 || c.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
            || c.Purpose.Contains(q, StringComparison.OrdinalIgnoreCase) || c.License.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        ComponentList.ItemsSource = items;
        CountText.Text = Loc.T("about.components", items.Count);
        if (items.Count > 0)
        {
            ComponentList.SelectedIndex = 0;
        }
    }

    private void ComponentList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ComponentList.SelectedItem is not ThirdPartyComponent c)
        {
            return;
        }

        ComponentTitle.Text = c.Header;
        ComponentMeta.Text = $"{c.License} · {c.Purpose}";
        ProjectButton.Tag = c.Url;
        ProjectButton.ToolTip = c.Url;
        LicenseBox.Text = c.LicenseText;
        LicenseBox.ScrollToHome();
    }

    private void Link_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string url })
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch
            {
                // no browser / mail client configured
            }
        }
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(SystemInfo.ToText());
            CopyText.Text = Loc.T("about.copied");
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += (_, _) =>
            {
                CopyText.Text = Loc.T("about.copy");
                timer.Stop();
            };
            timer.Start();
        }
        catch
        {
            // clipboard busy
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
