using IELTSExpert.Core.Localization;
using Microsoft.UI.Xaml.Markup;

namespace IELTSExpert.Shared;

/// <summary>A text in the interface language, for XAML: <c>{ui:Localized Text='Try Again'}</c>.</summary>
[MarkupExtensionReturnType(ReturnType = typeof(string))]
public sealed partial class LocalizedExtension : MarkupExtension
{
    public string Text { get; set; } = "";

    protected override object ProvideValue() => L.T(Text);
}
