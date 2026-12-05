using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Desktop;

/// <summary>Simple message box (Avalonia has none built in).</summary>
internal sealed class MessageDialog : Window
{
    private bool _result;

    private MessageDialog(string title, string message, bool yesNo)
    {
        Title = title;
        Width = 520;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 18, 0, 0) };
        if (yesNo)
        {
            var yes = new Button { Content = Loc.T("msg.yes"), IsDefault = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
            yes.Click += (_, _) => { _result = true; Close(); };
            var no = new Button { Content = Loc.T("msg.no"), IsCancel = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
            no.Click += (_, _) => Close();
            buttons.Children.Add(yes);
            buttons.Children.Add(no);
        }
        else
        {
            var ok = new Button { Content = Loc.T("msg.ok"), IsDefault = true, IsCancel = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
            ok.Click += (_, _) => { _result = true; Close(); };
            buttons.Children.Add(ok);
        }

        Content = new StackPanel
        {
            Margin = new Thickness(22, 18),
            Children =
            {
                new SelectableTextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxHeight = 420 },
                buttons,
            },
        };
    }

    public static async Task ShowAsync(Window owner, string message, string? title = null) =>
        await new MessageDialog(title ?? "VirtualDisk Inspector", message, false).ShowDialog(owner);

    public static async Task<bool> AskAsync(Window owner, string message, string? title = null)
    {
        var dlg = new MessageDialog(title ?? "VirtualDisk Inspector", message, true);
        await dlg.ShowDialog(owner);
        return dlg._result;
    }

    /// <summary>Read-only scrollable text window (extraction report).</summary>
    public static void ShowText(Window owner, string title, string text)
    {
        var w = new Window
        {
            Title = title,
            Width = 820,
            Height = 520,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new TextBox
            {
                Text = text,
                IsReadOnly = true,
                AcceptsReturn = true,
                FontFamily = (FontFamily)Application.Current!.FindResource("MonoFont")!,
                FontSize = 12,
                Margin = new Thickness(10),
            },
        };
        w.Show(owner);
    }
}
