using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace IELTSExpert.Shared;

internal static class Styles
{
    /// <summary>A style by its name. Colours belong into styles, because only those follow a change between light and dark.</summary>
    public static Style Find(string name) => (Style)Application.Current.Resources[name];

    /// <summary>The font with the icons, for icons in the colour of a text style.</summary>
    public static FontFamily Symbols => (FontFamily)Application.Current.Resources["SymbolThemeFontFamily"];
}
