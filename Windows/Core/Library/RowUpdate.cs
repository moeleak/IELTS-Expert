using System.Collections.ObjectModel;

namespace IELTSExpert.Core.Library;

/// <summary>Brings the rows of a list up to date. Few changes are made one by one, because the list then keeps its place.</summary>
public static class RowUpdate
{
    private const int MostChanges = 20;

    /// <param name="shown">The rows that the list shows.</param>
    /// <param name="id">What stays the same when a row changes; no two rows have the same.</param>
    /// <param name="areEqual">Whether two rows with the same id look the same.</param>
    /// <returns>False when the list should get new rows instead: many come or go, or their order is different. Nothing has changed then.</returns>
    public static bool TryApply<T, TId>(ObservableCollection<T> shown, IReadOnlyList<T> rows, Func<T, TId> id, Func<T, T, bool> areEqual) where TId : notnull
    {
        var (before, after) = (shown.Select(id).ToHashSet(), rows.Select(id).ToHashSet());
        if (before.Count(item => !after.Contains(item)) + after.Count(item => !before.Contains(item)) > MostChanges) return false;
        if (!shown.Select(id).Where(after.Contains).SequenceEqual(rows.Select(id).Where(before.Contains))) return false;

        for (var index = shown.Count - 1; index >= 0; index--)
        {
            if (!after.Contains(id(shown[index]))) shown.RemoveAt(index);
        }
        for (var index = 0; index < rows.Count; index++)
        {
            if (!before.Contains(id(rows[index]))) shown.Insert(index, rows[index]);
            else if (!areEqual(shown[index], rows[index])) shown[index] = rows[index];
        }
        return true;
    }
}
