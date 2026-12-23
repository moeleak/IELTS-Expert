using System.Globalization;

namespace IELTSExpert.Core.Settings;

/// <summary>
/// The command line. The file association passes the path of a question pack.
/// Preview builds also accept options such as <c>-PackPath sample.ieltspack -Language zh-Hans</c>, which replace settings during tests.
/// </summary>
public sealed class LaunchOptions
{
    private const string PredecessorOption = "-After";

    private readonly IReadOnlyList<string> arguments;
    private readonly Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);

    public LaunchOptions(IReadOnlyList<string> arguments, bool acceptsOptions)
    {
        this.arguments = arguments;
        for (var index = 0; index < arguments.Count; index++)
        {
            var argument = arguments[index];
            if (argument.StartsWith('-'))
            {
                if (index + 1 >= arguments.Count) break;
                index++;
                if (argument == PredecessorOption) Predecessor = int.TryParse(arguments[index], NumberStyles.None, CultureInfo.InvariantCulture, out var process) ? process : null;
                else if (acceptsOptions) values[argument[1..]] = arguments[index];
            }
            else
            {
                File ??= argument;
            }
        }
    }

    /// <summary>A question pack to open.</summary>
    public string? File { get; }

    /// <summary>The process of the app that started this one again. Both must not use the same files, so wait for its end.</summary>
    public int? Predecessor { get; }

    public string? this[string name] => values.GetValueOrDefault(name);

    public bool IsOn(string name) => this[name] is "1" or "true" or "YES";

    /// <summary>The arguments for starting the app again with the same options, but without the file.</summary>
    public IReadOnlyList<string> Relaunch(int process)
    {
        var result = new List<string>();
        for (var index = 0; index + 1 < arguments.Count; index++)
        {
            if (!arguments[index].StartsWith('-')) continue;
            if (arguments[index] != PredecessorOption) result.AddRange([arguments[index], arguments[index + 1]]);
            index++;
        }
        return [.. result, PredecessorOption, process.ToString(CultureInfo.InvariantCulture)];
    }
}
