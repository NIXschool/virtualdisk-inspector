using Avalonia.Controls;
using Avalonia.Interactivity;
using VirtualDiskInspector.Core.About;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Desktop;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        var version = typeof(AboutWindow).Assembly.GetName().Version?.ToString(3) ?? "?";
        VersionText.Text = Loc.T("about.platformLinux", version, Environment.Version.ToString(2), System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant());
        CopyrightText.Text = $"© {DateTime.Now.Year} David Moes & Gerard Grommek · NIXschool.com · " + Loc.T("about.license");
        ComponentList.ItemsSource = Licenses.Shared.Concat(Licenses.Linux).ToList();
        ComponentList.SelectedIndex = 0;
    }

    private void ComponentList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ComponentList.SelectedItem is not ThirdPartyComponent c)
        {
            return;
        }

        LicenseBox.Text = c.LicenseText;
        ComponentLink.Content = c.Url;
        ComponentLink.NavigateUri = new Uri(c.Url);
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
