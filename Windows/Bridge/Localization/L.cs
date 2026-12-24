using System.Globalization;

namespace IELTSExpert.Core;

/// <summary>
/// Interface texts. The code contains the English text, and the string catalogs contain the translations.
/// Placeholders are written as in the catalogs: <c>L.T("Question %lld", number)</c>.
/// </summary>
public static class L
{
    public const string English = "en";
    public const string Chinese = "zh-Hans";

    static L()
    {
        using var reader = new StreamReader(typeof(L).Assembly.GetManifestResourceStream("Windows.xcstrings")!);
        CoreMethods.RegisterCatalog(reader.ReadToEnd());
    }

    /// <summary>The language of the interface, also for the texts of the library. Set it before anything else asks for a text, which also adds the texts of this app.</summary>
    public static string Language
    {
        get => Name(CoreMethods.Language());
        set => CoreMethods.SetLanguage(value == Chinese ? Core.Language.Chinese : Core.Language.English);
    }

    /// <summary>The culture for dates and numbers that fits the interface language.</summary>
    public static CultureInfo Culture => CultureInfo.GetCultureInfo(Language == Chinese ? "zh-CN" : "en-US");

    public static string T(string key, params ReadOnlySpan<TextArgument> arguments)
    {
        var values = new LocalizedArgument[arguments.Length];
        for (var index = 0; index < values.Length; index++) values[index] = arguments[index].Value;
        return CoreMethods.Translate(key, values);
    }

    /// <summary>Chooses the interface language for the languages of Windows, such as zh-CN.</summary>
    public static string ClosestLanguage(IEnumerable<string> preferred) => Name(CoreMethods.ClosestLanguage([.. preferred]));

    private static string Name(Language language) => language == Core.Language.Chinese ? Chinese : English;
}

/// <summary>What takes the place of a placeholder. Texts and numbers become one by themselves.</summary>
public readonly struct TextArgument
{
    private readonly LocalizedArgument? value;

    private TextArgument(LocalizedArgument value) => this.value = value;

    internal LocalizedArgument Value => value ?? new LocalizedArgument.Text("");

    public static implicit operator TextArgument(string? text) => new(new LocalizedArgument.Text(text ?? ""));

    /// <summary>The first whole number decides between singular and plural.</summary>
    public static implicit operator TextArgument(long number) => new(new LocalizedArgument.Integer(number));

    public static implicit operator TextArgument(double number) => new(new LocalizedArgument.Number(number));
}
