using System.Windows.Markup;

namespace HymnProjector.Services;

/// <summary>XAML usage: Content="{loc:Loc OpenFile}" (xmlns:loc="clr-namespace:HymnProjector.Services").</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class LocExtension : MarkupExtension
{
    public LocExtension() { }
    public LocExtension(string key) { Key = key; }

    [ConstructorArgument("key")]
    public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) => I18n.T(Key);
}
