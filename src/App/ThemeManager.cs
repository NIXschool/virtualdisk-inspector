using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Rendering;
using Microsoft.Win32;

namespace VirtualDiskInspector.App;

/// <summary>
/// Light/dark appearance: swaps the Fluent theme and the own palette at runtime, follows the Windows setting
/// in "system" mode and colours the native title bars accordingly.
/// </summary>
internal static class ThemeManager
{
    public const string System = "system";
    public const string Light = "light";
    public const string Dark = "dark";

    private static string _mode = System;

    public static bool IsDark { get; private set; }

    public static string Mode => _mode;

    /// <summary>Raised after the theme changed (editors re-colour their syntax highlighting).</summary>
    public static event Action? Changed;

    public static void Init(string? mode)
    {
        _mode = mode is Light or Dark ? mode : System;
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (_mode == System && e.Category == UserPreferenceCategory.General)
            {
                Application.Current?.Dispatcher.BeginInvoke(Apply);
            }
        };

        // Every window (incl. dialogs) gets a matching title bar as soon as it has a handle.
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) => ApplyTitleBar((Window)s)));
        Apply();
    }

    public static void SetMode(string mode)
    {
        _mode = mode is Light or Dark ? mode : System;
        Apply();
    }

    private static bool SystemPrefersDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch
        {
            return false;
        }
    }

    private static void Apply()
    {
        var dark = _mode == Dark || (_mode == System && SystemPrefersDark());
        IsDark = dark;
        var variant = dark ? "Dark" : "Light";
        var merged = Application.Current.Resources.MergedDictionaries;
        merged[0] = new ResourceDictionary { Source = new Uri($"pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.{variant}.xaml") };
        merged[1] = new ResourceDictionary { Source = new Uri($"pack://application:,,,/VirtualDiskInspector;component/Themes/{variant}.xaml") };
        foreach (Window w in Application.Current.Windows)
        {
            ApplyTitleBar(w);
        }

        Changed?.Invoke();
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private static void ApplyTitleBar(Window w)
    {
        var handle = new WindowInteropHelper(w).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var value = IsDark ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref value, sizeof(int));
    }

    /// <summary>Sets syntax highlighting on an editor so that it adapts to dark mode.</summary>
    public static void SetHighlighting(TextEditor editor, IHighlightingDefinition? definition)
    {
        editor.SyntaxHighlighting = null;
        var transformers = editor.TextArea.TextView.LineTransformers;
        foreach (var old in transformers.OfType<ThemedColorizer>().ToList())
        {
            transformers.Remove(old);
        }

        if (definition != null)
        {
            transformers.Insert(0, new ThemedColorizer(definition));
        }
    }

    /// <summary>Lightens dark syntax colours (keeping their hue) when the dark theme is active.</summary>
    private sealed class ThemedColorizer(IHighlightingDefinition definition) : HighlightingColorizer(definition)
    {
        private readonly Dictionary<HighlightingColor, HighlightingColor> _dark = [];

        protected override void ApplyColorToElement(VisualLineElement element, HighlightingColor color)
        {
            if (IsDark)
            {
                if (!_dark.TryGetValue(color, out var adapted))
                {
                    adapted = color.Clone();
                    adapted.Background = null;
                    if (color.Foreground?.GetColor(null) is { } fg)
                    {
                        adapted.Foreground = new SimpleHighlightingBrush(ForDarkBackground(fg));
                    }

                    _dark[color] = adapted;
                }

                color = adapted;
            }

            base.ApplyColorToElement(element, color);
        }
    }

    /// <summary>Maps a colour designed for white backgrounds to one readable on dark backgrounds (same hue, higher lightness).</summary>
    public static Color ForDarkBackground(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2, h = 0, s = 0;
        if (max != min)
        {
            var d = max - min;
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
            h /= 6;
        }

        if (l >= 0.62)
        {
            return c;
        }

        l = Math.Min(0.86, 0.5 + (0.62 - l) * 0.6);
        s = Math.Min(1, s * 1.05);

        double Hue(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            return t < 1.0 / 6 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2.0 / 3 ? p + (q - p) * (2.0 / 3 - t) * 6 : p;
        }

        double rr, gg, bb;
        if (s == 0)
        {
            rr = gg = bb = l;
        }
        else
        {
            var q = l < 0.5 ? l * (1 + s) : l + s - l * s;
            var p = 2 * l - q;
            rr = Hue(p, q, h + 1.0 / 3);
            gg = Hue(p, q, h);
            bb = Hue(p, q, h - 1.0 / 3);
        }

        return Color.FromRgb((byte)Math.Round(rr * 255), (byte)Math.Round(gg * 255), (byte)Math.Round(bb * 255));
    }
}
