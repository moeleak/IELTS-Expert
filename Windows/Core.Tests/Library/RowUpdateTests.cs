using System.Collections.ObjectModel;
using System.Collections.Specialized;
using IELTSExpert.Core.Library;

namespace IELTSExpert.Core.Tests.Library;

[TestClass]
public sealed class RowUpdateTests
{
    private sealed record Row(int Id, string Text);

    private static Row[] Rows(params int[] ids) => [.. ids.Select(id => new Row(id, $"{id}"))];

    private static bool Update(ObservableCollection<Row> shown, IReadOnlyList<Row> rows) => RowUpdate.TryApply(shown, rows, row => row.Id, (a, b) => a == b);

    [TestMethod]
    [DataRow(new[] { 1, 2, 3 }, new[] { 1, 2, 3 }, 0)]
    [DataRow(new[] { 1, 2, 3 }, new[] { 1, 3 }, 1)]
    [DataRow(new[] { 1, 3 }, new[] { 0, 1, 2, 3, 4 }, 3)]
    [DataRow(new[] { 1, 2, 3, 4 }, new[] { 5, 2, 6, 4 }, 4)]
    [DataRow(new int[0], new[] { 1, 2 }, 2)]
    [DataRow(new[] { 1, 2 }, new int[0], 2)]
    public void FewChangesAreMadeOneByOne(int[] before, int[] after, int changes)
    {
        var shown = new ObservableCollection<Row>(Rows(before));
        var made = 0;
        shown.CollectionChanged += (_, _) => made++;
        Assert.IsTrue(Update(shown, Rows(after)));
        Assert.AreSequenceEqual(Rows(after), shown);
        Assert.AreEqual(changes, made);
    }

    [TestMethod]
    public void ChangedRowsAreReplaced()
    {
        var shown = new ObservableCollection<Row>(Rows(1, 2, 3));
        var made = new List<NotifyCollectionChangedAction>();
        shown.CollectionChanged += (_, args) => made.Add(args.Action);
        Row[] rows = [new(1, "1"), new(2, "changed"), new(3, "3")];
        Assert.IsTrue(Update(shown, rows));
        Assert.AreSequenceEqual(rows, shown);
        Assert.AreSequenceEqual([NotifyCollectionChangedAction.Replace], made);
    }

    [TestMethod]
    public void OtherRowsAreLeftToTheList()
    {
        var shown = new ObservableCollection<Row>(Rows(1, 2, 3));
        Assert.IsFalse(Update(shown, Rows(3, 2, 1)), "another order");
        Assert.IsFalse(Update(shown, Rows([.. Enumerable.Range(1, 40)])), "many new rows");
        Assert.AreSequenceEqual(Rows(1, 2, 3), shown);
    }
}
