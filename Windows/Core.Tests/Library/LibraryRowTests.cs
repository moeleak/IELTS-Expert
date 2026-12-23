using IELTSExpert.Core.Library;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Navigation;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Storage;

namespace IELTSExpert.Core.Tests.Library;

[TestClass]
public class LibraryRowTests
{
    private static LibraryRow Row(string title, int part = 1, string titleZh = "", double? accuracy = null, RowStatus status = RowStatus.New) => new() { Id = title, Title = title, TitleZh = titleZh, Part = part, Accuracy = accuracy, Status = status, Kinds = ["Matching"], Albums = new HashSet<string> { "a" } };

    private static string Sorted(LibraryOrder order, params LibraryRow[] rows) => string.Join(", ", rows.Order(order).Select(row => row.Title));

    [TestMethod]
    public void RowsAreSortedAsPeopleExpect()
    {
        LibraryRow[] rows = [Row("Test 10"), Row("test 9"), Row("Zoo", part: 1, accuracy: 50), Row("Ärger", part: 2, accuracy: 70), Row("Bus", part: 2)];
        Assert.AreEqual("test 9, Test 10, Zoo, Ärger, Bus", Sorted(new LibraryOrder(), rows));
        Assert.AreEqual("Ärger, Bus, test 9, Test 10, Zoo", Sorted(new LibraryOrder(IsDescending: true), rows), "rows of the same part stay in order");
        Assert.AreEqual("Ärger, Bus, test 9, Test 10, Zoo", Sorted(new LibraryOrder(LibraryColumn.Title), rows));
        Assert.AreEqual("Ärger, Zoo, test 9, Test 10, Bus", Sorted(new LibraryOrder(LibraryColumn.Accuracy, IsDescending: true), rows));
        Assert.AreEqual(new LibraryOrder(LibraryColumn.Title), new LibraryOrder().Clicked(LibraryColumn.Title));
        Assert.AreEqual(new LibraryOrder(LibraryColumn.Title, IsDescending: true), new LibraryOrder(LibraryColumn.Title).Clicked(LibraryColumn.Title));
    }

    [TestMethod]
    [DataRow("cafe", true)]
    [DataRow("CAFÉ", true)]
    [DataRow("咖啡", true)]
    [DataRow("", true)]
    [DataRow("tea", false)]
    public void SearchIgnoresCaseAndAccents(string query, bool isFound) => Assert.AreEqual(isFound, new LibraryFilter { Query = query }.Includes(Row("A café in town", titleZh: "镇上的咖啡馆")));

    [TestMethod]
    public void FiltersCombine()
    {
        var row = Row("Test", part: 2, status: RowStatus.Done);
        Assert.IsTrue(new LibraryFilter { Album = "a", Part = 2, Kind = "Matching", Status = RowStatus.Done }.Includes(row));
        foreach (var filter in new LibraryFilter[] { new() { Album = "b" }, new() { Part = 1 }, new() { Kind = "Completion" }, new() { Status = RowStatus.New } })
        {
            Assert.IsTrue(filter.IsActive);
            Assert.IsFalse(filter.Includes(row));
            Assert.IsTrue((filter with { Query = "test" }).Cleared().Includes(row));
        }
        Assert.IsFalse(new LibraryFilter { Query = "x" }.IsActive);
    }

    [TestMethod]
    public async Task StatusComesFromTheRecords()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        IReadOnlyList<LibraryRow> Rows(SidebarSection section) => LibraryRows.Read(section, fixture.Content, fixture.Store, new HashSet<string> { "r2" });
        string Status(SidebarSection section) => string.Join(' ', Rows(section).Select(row => $"{row.Id}:{row.Status}{row.Result}"));
        Assert.AreEqual("r1:New r2:New", Status(SidebarSection.Reading));
        Assert.AreEqual("l1:New l2:New", Status(SidebarSection.Intensive));
        Assert.IsTrue(Rows(SidebarSection.Reading)[1].IsDownloaded && Rows(SidebarSection.Reading)[1].Albums.Contains("a1"));

        using (var run = await ExamRun.PracticeAsync("r1", fixture.Context))
        {
            run.Session.Respond(1, "tea");
            Assert.AreEqual("r1:InProgress r2:New", Status(SidebarSection.Reading));
            run.Submit();
        }
        // Mock exams don't count, and the latest attempt decides.
        using (var mock = await ExamRun.MockAsync(Subject.Reading, ["r1", "r2"], fixture.Context)) mock.Start();
        Assert.AreEqual("r1:Done1/2 r2:New", Status(SidebarSection.Reading));

        using (var writing = new WritingRun([await fixture.Content.Reader.WritingAsync("w1")], false, fixture.Context))
        {
            writing.Write("Text", 0);
            writing.Submit();
            Assert.AreEqual("w1:Done w2:New", Status(SidebarSection.Writing));
            writing.StartNewDraft(keepsText: true);
            writing.Save();
            Assert.AreEqual("w1:InProgress w2:New", Status(SidebarSection.Writing));
        }

        fixture.Store.RecordSpelling("s1", "France", true);
        Assert.AreEqual("s1:InProgress1/2", Status(SidebarSection.Spelling));
        fixture.Store.RecordSpelling("s1", "director", true);
        Assert.AreEqual("s1:Done2/2", Status(SidebarSection.Spelling));
        Assert.AreEqual("c1:New", Status(SidebarSection.Recall));

        var history = HistoryRow.Read(fixture.Content, fixture.Store);
        Assert.HasCount(4, history);
        CollectionAssert.AreEquivalent(new[] { "1 / 2", "Not submitted", "1 word", "Draft" }, history.Select(row => row.Result).ToList());
        Assert.AreEqual("Unit r1 · Unit r2", history.Single(row => row.Attempt?.IsMock == true).Title);
        Assert.AreEqual("Task 1: A chart", history.First(row => row.Essay is not null).Title);
    }

    [TestMethod]
    public async Task MistakesAreGroupedByUnit()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        foreach (var unit in new[] { "r2", "l1" })
        {
            fixture.Time.Advance(10);
            using var run = await ExamRun.PracticeAsync(unit, fixture.Context);
            run.Submit();
        }
        string Groups(Subject? subject = null, bool includesMastered = false) =>
            string.Join(' ', MistakeGroup.Read(fixture.Content, fixture.Store, subject, includesMastered).Select(group => $"{group.Unit.Id}:{string.Join(',', group.Mistakes.Select(mistake => mistake.Number))}"));
        Assert.AreEqual("l1:1,2 r2:3,4", Groups());
        Assert.AreEqual("r2:3,4", Groups(Subject.Reading));
        fixture.Store.SetMastered(fixture.Store.Mistakes().Single(mistake => mistake.Number == 3).Id, true);
        Assert.AreEqual("l1:1,2 r2:4", Groups());
        Assert.AreEqual("l1:1,2 r2:3,4", Groups(includesMastered: true));
    }

    [TestMethod]
    [DataRow(0L, "0 KB")]
    [DataRow(1536L, "1.5 KB")]
    [DataRow(1_048_575L, "1 MB")]
    [DataRow(12_900_000L, "12.3 MB")]
    [DataRow(3_457_052_506L, "3.22 GB")]
    public void SizesLookLikeInTheExplorer(long bytes, string expected) => Assert.AreEqual(expected, Labels.FileSize(bytes));

    [TestMethod]
    public void EverySectionOpensItsOwnActivity()
    {
        Assert.AreEqual(new Activity.Practice("u"), Activity.ForUnit("u", SidebarSection.Reading));
        Assert.AreEqual(new Activity.Writing("u"), Activity.ForUnit("u", SidebarSection.Writing));
        Assert.AreEqual("sidebar-reading", SidebarSection.Reading.Identifier);
        var navigator = new Navigator();
        var log = new ChangeLog(navigator);
        navigator.Open(new Activity.Intensive("u"));
        navigator.Close();
        Assert.AreEqual("Activity Activity", log.Take());
    }
}
