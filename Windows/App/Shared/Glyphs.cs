using IELTSExpert.Core.Model;

namespace IELTSExpert.Shared;

internal static class Glyphs
{
    extension(Subject subject)
    {
        /// <summary>The icon in the font of Windows.</summary>
        public string Glyph => subject switch
        {
            Subject.Listening => "\uE7F6",
            Subject.Reading => "\uE736",
            _ => "\uE70F",
        };
    }
}
