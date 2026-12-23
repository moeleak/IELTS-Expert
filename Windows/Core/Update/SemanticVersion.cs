using System.Globalization;

namespace IELTSExpert.Core.Update;

/// <summary>A dotted version such as 1.2.0, v1.10 or 2026.12.22, compared numerically.</summary>
public sealed class SemanticVersion : IComparable<SemanticVersion>, IEquatable<SemanticVersion>
{
    private readonly long[] parts;
    private readonly string text;

    private SemanticVersion(long[] parts, string text)
    {
        this.parts = parts;
        this.text = text;
    }

    /// <summary>Null when the text isn't a version.</summary>
    public static SemanticVersion? Parse(string text)
    {
        var body = text.Trim();
        if (body.StartsWith('v') || body.StartsWith('V')) body = body[1..];
        var numbers = new List<long>();
        foreach (var piece in body.Split('.'))
        {
            if (!piece.All(char.IsAsciiDigit) || !long.TryParse(piece, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) return null;
            numbers.Add(number);
        }
        // Trailing zeros don't matter: 1.2 equals 1.2.0.
        while (numbers.Count > 0 && numbers[^1] == 0) numbers.RemoveAt(numbers.Count - 1);
        return new SemanticVersion([.. numbers], body);
    }

    /// <summary>False when one of them isn't a version.</summary>
    public static bool IsNewer(string candidate, string than) => Parse(candidate) is { } a && Parse(than) is { } b && a.CompareTo(b) > 0;

    public int CompareTo(SemanticVersion? other) => other is null ? 1 : parts.AsSpan().SequenceCompareTo(other.parts);
    public bool Equals(SemanticVersion? other) => other is not null && CompareTo(other) == 0;
    public override bool Equals(object? obj) => Equals(obj as SemanticVersion);
    public override int GetHashCode() => parts.Aggregate(17, HashCode.Combine);
    public override string ToString() => text;
}
