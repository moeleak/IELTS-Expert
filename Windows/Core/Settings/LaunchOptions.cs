namespace IELTSExpert.Core.Settings;

/// <summary>
/// The command line. The file association passes the path of a question pack.
/// Preview builds also accept options such as <c>-PackPath sample.ieltspack -Language zh-Hans</c>, which replace settings during tests.
/// </summary>
public sealed class LaunchOptions
{
    private readonly Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);

    public LaunchOptions(IReadOnlyList<string> arguments, bool acceptsOptions)
    {
        for (var index = 0; index < arguments.Count; index++)
        {
            var argument = arguments[index];
            if (argument.StartsWith('-'))
            {
                if (index + 1 >= arguments.Count) break;
                index++;
                if (acceptsOptions) values[argument[1..]] = arguments[index];
            }
            else
            {
                File ??= argument;
            }
        }
    }

    /// <summary>A question pack to open.</summary>
    public string? File { get; }

    public string? this[string name] => values.GetValueOrDefault(name);

    public bool IsOn(string name) => this[name] is "1" or "true" or "YES";
}
