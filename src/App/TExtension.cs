using System.Windows.Markup;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.App;

/// <summary>XAML access to translations: <c>Text="{l:T tb.open}"</c>. The language is fixed for the app's lifetime.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension(string key) : MarkupExtension
{
    public string Key { get; set; } = key;

    public override object ProvideValue(IServiceProvider serviceProvider) => Loc.T(Key);
}
