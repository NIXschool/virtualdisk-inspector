using Avalonia.Markup.Xaml;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Desktop;

/// <summary>XAML access to translations: <c>Text="{l:T tb.open}"</c>.</summary>
public sealed class TExtension(string key) : MarkupExtension
{
    public string Key { get; set; } = key;

    public override object ProvideValue(IServiceProvider serviceProvider) => Loc.T(Key);
}
