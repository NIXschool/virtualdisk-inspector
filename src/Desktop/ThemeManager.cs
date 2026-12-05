using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using AvaloniaEdit;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Rendering;

namespace VirtualDiskInspector.Desktop;

/// <summary>Light/dark appearance for the Avalonia front end ("system" follows the desktop's colour scheme).</summary>
internal static class ThemeManager
{
    public const string System = "system";
    public const string Light = "light";
    public const string Dark = "dark";

    public static string Mode { get; private set; } = System;

    public static bool IsDark => Application.Current?.ActualThemeVariant == ThemeVariant.Dark;

    public static event Action? Changed;

    public static void Init(string? mode)
    {
        if (Application.Current is { } app)
        {
            app.ActualThemeVariantChanged += (_, _) => Changed?.Invoke();
        }

        SetMode(mode);
    }

    public static void SetMode(string? mode)
    {
        Mode = mode is Light or Dark ? mode : System;
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = Mode switch
            {
                Light => ThemeVariant.Light,
                Dark => ThemeVariant.Dark,
                _ => ThemeVariant.Default,
            };
        }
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

    /// <summary>Maps a colour designed for white backgrounds to one readable on dark backgrounds (same hue).</summary>
    public static Color ForDarkBackground(Color c)
    {
        var hsl = c.ToHsl();
        if (hsl.L >= 0.62)
        {
            return c;
        }

        var l = Math.Min(0.86, 0.5 + (0.62 - hsl.L) * 0.6);
        return new HslColor(hsl.A, hsl.H, Math.Min(1, hsl.S * 1.05), l).ToRgb();
    }
}
