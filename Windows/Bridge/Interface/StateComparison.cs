using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;

namespace IELTSExpert.Core;

/// <summary>Compares two copies of a state by their content. The records of the library compare arrays and dictionaries only by identity.</summary>
internal static class StateComparison
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> Parts = new();

    /// <summary>The names of the parts that are different.</summary>
    public static IEnumerable<string> Changes(object before, object after) =>
        PartsOf(before.GetType()).Where(part => !AreEqual(part.GetValue(before), part.GetValue(after))).Select(part => part.Name);

    public static bool AreEqual(object? first, object? second)
    {
        if (Equals(first, second)) return true;
        if (first is null || second is null || first.GetType() != second.GetType()) return false;
        return (first, second) switch
        {
            (IDictionary one, IDictionary other) => one.Count == other.Count && one.Keys.Cast<object>().All(key => other.Contains(key) && AreEqual(one[key], other[key])),
            (IList one, IList other) => one.Count == other.Count && one.Cast<object?>().Zip(other.Cast<object?>()).All(pair => AreEqual(pair.First, pair.Second)),
            _ => IsRecord(first.GetType()) && PartsOf(first.GetType()).All(part => AreEqual(part.GetValue(first), part.GetValue(second))),
        };
    }

    private static bool IsRecord(Type type) => type.IsClass && type.Assembly == typeof(StateComparison).Assembly;

    private static PropertyInfo[] PartsOf(Type type) => Parts.GetOrAdd(type, type => type.GetProperties());
}
