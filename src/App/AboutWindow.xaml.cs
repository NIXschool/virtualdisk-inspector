using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using VirtualDiskInspector.Core.About;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.App;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        var version = typeof(AboutWindow).Assembly.GetName().Version?.ToString(3) ?? "?";
        VersionText.Text = Loc.T("about.version", version, Environment.Version.ToString(2));
        CopyrightText.Text = $"© {DateTime.Now.Year} David Moes & Gerard Grommek · NIXschool.com · " + Loc.T("about.license");
        ComponentList.ItemsSource = Licenses.Shared.Concat(Licenses.Windows).ToList();
        ComponentList.SelectedIndex = 0;
    }

    private void ComponentList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ComponentList.SelectedItem is not ThirdPartyComponent c)
        {
            return;
        }

        LicenseBox.Text = c.LicenseText;
        LicenseBox.ScrollToHome();
        ComponentLinkText.Text = c.Url;
        ComponentLink.NavigateUri = new Uri(c.Url);
    }

    private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch
        {
            // no browser configured
        }

        e.Handled = true;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
