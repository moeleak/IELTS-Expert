using System.Globalization;
using System.Text;

namespace IELTSExpert.Core.Localization;

/// <summary>
/// Interface texts. The code contains the English text, and the string catalogs shared with the Mac app contain the translations.
/// Placeholders are written as in the catalogs: <c>L.T("Question %lld", number)</c>.
/// </summary>
public static class L
{
    public const string English = "en";
    public const string Chinese = "zh-Hans";

    private static readonly StringCatalog App = StringCatalog.Load("Localizable.xcstrings");
    private static readonly StringCatalog Windows = StringCatalog.Load("Windows.xcstrings");
    private static readonly StringCatalog Errors = StringCatalog.Load("PackError.xcstrings");

    /// <summary>The language of the interface; set once, before the first window opens.</summary>
    public static string Language { get; set; } = English;

    /// <summary>The culture for dates, numbers and sorting that fits the interface language.</summary>
    public static CultureInfo Culture => CultureInfo.GetCultureInfo(Language == Chinese ? "zh-CN" : "en-US");

    public static string T(string key, params object?[] arguments) => Format(Windows.Find(key, Language, arguments) ?? App.Find(key, Language, arguments) ?? key, arguments);

    /// <summary>A message of the core library.</summary>
    public static string Error(string key, params object?[] arguments) => Format(Windows.Find(key, Language, arguments) ?? Errors.Find(key, Language, arguments) ?? key, arguments);

    /// <summary>Chooses the interface language for a language of Windows, such as zh-CN.</summary>
    public static string ClosestLanguage(IEnumerable<string> preferred)
    {
        foreach (var name in preferred)
        {
            if (name.StartsWith("zh", StringComparison.OrdinalIgnoreCase)) return Chinese;
            if (name.StartsWith("en", StringComparison.OrdinalIgnoreCase)) return English;
        }
        return English;
    }

    /// <summary>"A, B, C" in the interface language.</summary>
    public static string List(IEnumerable<string> items) => string.Join(Language == Chinese ? "、" : ", ", items);

    private static string Format(string format, object?[] arguments)
    {
        if (arguments.Length == 0) return format;
        var result = new StringBuilder();
        var next = 0;
        for (var index = 0; index < format.Length; index++)
        {
            var length = StringCatalog.PlaceholderLength(format, index);
            if (length == 0 || next >= arguments.Length)
            {
                result.Append(format[index]);
                continue;
            }
            // Numbers are grouped as on the Mac: 1,234 words.
            var isNumber = format[index + length - 1] == 'd';
            result.Append(arguments[next++] switch
            {
                int number when isNumber => number.ToString("N0", Culture),
                long number when isNumber => number.ToString("N0", Culture),
                var argument => Convert.ToString(argument, Culture),
            });
            index += length - 1;
        }
        return result.ToString();
    }
}
