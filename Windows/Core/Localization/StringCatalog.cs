using System.Globalization;
using System.Text.Json;

namespace IELTSExpert.Core.Localization;

/// <summary>A string catalog of Xcode (.xcstrings).</summary>
public sealed class StringCatalog
{
    /// <summary>English has a separate text for one; Chinese doesn't.</summary>
    private readonly record struct Entry(string? One, string Other);

    private readonly Dictionary<(string Key, string Language), Entry> entries = [];

    public static StringCatalog Load(string resource)
    {
        using var stream = typeof(StringCatalog).Assembly.GetManifestResourceStream(resource) ?? throw new InvalidOperationException($"Missing resource {resource}");
        return new StringCatalog(stream);
    }

    public StringCatalog(Stream json)
    {
        using var document = JsonDocument.Parse(json);
        var keys = new List<string>();
        foreach (var item in document.RootElement.GetProperty("strings").EnumerateObject())
        {
            keys.Add(item.Name);
            if (!item.Value.TryGetProperty("localizations", out var localizations)) continue;
            foreach (var language in localizations.EnumerateObject())
            {
                if (Text(language.Value) is { } text)
                {
                    entries[(item.Name, language.Name)] = new Entry(null, text);
                }
                else if (language.Value.TryGetProperty("variations", out var variations) && variations.TryGetProperty("plural", out var plural))
                {
                    var other = plural.TryGetProperty("other", out var many) ? Text(many) : null;
                    entries[(item.Name, language.Name)] = new Entry(plural.TryGetProperty("one", out var one) ? Text(one) : null, other ?? item.Name);
                }
            }
        }
        Keys = keys;
    }

    public IReadOnlyList<string> Keys { get; }

    public bool Has(string key, string language) => entries.ContainsKey((key, language));

    /// <summary>The text for a key. The first number among the arguments decides between singular and plural.</summary>
    public string? Find(string key, string language, IReadOnlyList<object?> arguments)
    {
        if (!entries.TryGetValue((key, language), out var entry)) return null;
        var isOne = arguments.FirstOrDefault(argument => argument is int or long) is { } number && Convert.ToInt64(number, CultureInfo.InvariantCulture) == 1;
        return isOne ? entry.One ?? entry.Other : entry.Other;
    }

    /// <summary>The length of the placeholder at an index of a format; 0 when there is none.</summary>
    public static int PlaceholderLength(string format, int index) =>
        string.CompareOrdinal(format, index, "%lld", 0, 4) == 0 ? 4 : string.CompareOrdinal(format, index, "%@", 0, 2) == 0 ? 2 : 0;

    private static string? Text(JsonElement element) => element.TryGetProperty("stringUnit", out var unit) ? unit.GetProperty("value").GetString() : null;
}
