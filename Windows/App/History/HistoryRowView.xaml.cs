using IELTSExpert.Core.Library;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Practice;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.History;

public sealed partial class HistoryRowView : UserControl
{
    public HistoryRowView()
    {
        InitializeComponent();
        foreach (var column in CreateColumns()) Columns.ColumnDefinitions.Add(column);
    }

    /// <summary>The titles get most of the room that is left. All columns fit into the smallest window.</summary>
    internal static IReadOnlyList<ColumnDefinition> CreateColumns() =>
    [
        new() { Width = new GridLength(148) },
        new() { Width = new GridLength(4, GridUnitType.Star), MinWidth = 120 },
        new() { Width = new GridLength(1, GridUnitType.Star), MinWidth = 80, MaxWidth = 180 },
        new() { Width = new GridLength(108) },
        new() { Width = new GridLength(56) },
        new() { Width = new GridLength(60) },
    ];

    /// <summary>Everything that the row shows, for assistive technologies.</summary>
    internal static string Describe(HistoryRow row)
    {
        IEnumerable<string> parts = [row.Title, row.Kind, row.Result, row.Band.Length == 0 ? "" : $"{L.T("Band")} {row.Band}", Labels.ShortDate(row.Date), Clock.Text(row.Elapsed)];
        return string.Join(", ", parts.Where(part => part.Length > 0));
    }

    /// <summary>Whether two rows look the same.</summary>
    internal static bool AreEqual(HistoryRow a, HistoryRow b) => (a.Date, a.Title, a.Kind, a.Result, a.Band, a.Elapsed) == (b.Date, b.Title, b.Kind, b.Result, b.Band, b.Elapsed);

    internal void Show(HistoryRow row)
    {
        DateText.Text = Labels.ShortDate(row.Date);
        TitleText.Text = row.Title;
        KindText.Text = row.Kind;
        ResultText.Text = row.Result;
        BandText.Text = row.Band;
        TimeText.Text = Clock.Text(row.Elapsed);
    }
}
