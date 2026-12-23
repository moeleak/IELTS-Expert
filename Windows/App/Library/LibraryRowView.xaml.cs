using IELTSExpert.Core.Library;
using IELTSExpert.Core.Localization;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Library;

/// <summary>The columns that are not always there.</summary>
internal readonly record struct OptionalColumns(bool Accuracy, bool Downloads)
{
    private const double SmallestWidth = 552, AccuracyWidth = 128, DownloadsWidth = 88;

    /// <summary>The average accuracy needs room that a small window doesn't have.</summary>
    public static OptionalColumns For(double width, bool downloads) => new(width >= SmallestWidth + AccuracyWidth + (downloads ? DownloadsWidth : 0), downloads);

    public void Show(ColumnDefinitionCollection columns)
    {
        columns[(int)LibraryColumn.Accuracy].Width = new GridLength(Accuracy ? AccuracyWidth : 0);
        columns[^1].Width = new GridLength(Downloads ? DownloadsWidth : 0);
    }
}

public sealed partial class LibraryRowView : UserControl
{
    public LibraryRowView()
    {
        InitializeComponent();
        foreach (var column in CreateColumns()) Columns.ColumnDefinitions.Add(column);
        InProgressText.Text = LibraryRow.StatusLabel(RowStatus.InProgress);
        DoneText.Text = LibraryRow.StatusLabel(RowStatus.Done);
    }

    /// <summary>The titles get all the room that is left, so the other columns stay in place when the sidebar opens.</summary>
    internal static IReadOnlyList<ColumnDefinition> CreateColumns() =>
    [
        new() { Width = new GridLength(3, GridUnitType.Star), MinWidth = 160 },
        new() { Width = new GridLength(72) },
        new() { Width = new GridLength(1, GridUnitType.Star), MinWidth = 88, MaxWidth = 200 },
        new() { Width = new GridLength(0) },
        new() { Width = new GridLength(144) },
        new() { Width = new GridLength(0) },
    ];

    /// <summary>The part, or a dash when the pack doesn't say.</summary>
    private static string Part(LibraryRow row) => row.Part == 0 ? "—" : row.Part.ToString(L.Culture);

    private static string Accuracy(LibraryRow row) => row.Accuracy is { } accuracy ? (accuracy / 100).ToString("P0", L.Culture) : "—";

    /// <summary>Everything that the row shows, for assistive technologies.</summary>
    internal static string Describe(LibraryRow row, string partTitle)
    {
        IEnumerable<string> parts = [row.Title, row.TitleZh, row.Part == 0 ? "" : $"{partTitle} {row.Part}", row.KindsLabel, LibraryRow.StatusLabel(row.Status), row.Result];
        return string.Join(", ", parts.Where(part => part.Length > 0));
    }

    /// <summary>Whether two rows look the same.</summary>
    internal static bool AreEqual(LibraryRow a, LibraryRow b) => (a.Id, a.Title, a.Status, a.Result, a.Accuracy, a.IsDownloaded) == (b.Id, b.Title, b.Status, b.Result, b.Accuracy, b.IsDownloaded);

    internal void Show(LibraryRow row, OptionalColumns columns)
    {
        TitleText.Text = row.Title;
        ChineseText.Text = row.TitleZh;
        ChineseText.Visibility = Controls.Visible(row.TitleZh.Length > 0);
        PartText.Text = Part(row);
        KindText.Text = row.KindsLabel;
        AccuracyText.Text = Accuracy(row);
        AccuracyText.Visibility = Controls.Visible(columns.Accuracy);
        NewText.Visibility = Controls.Visible(row.Status == RowStatus.New);
        InProgressIcon.Visibility = InProgressText.Visibility = Controls.Visible(row.Status == RowStatus.InProgress);
        DoneIcon.Visibility = DoneText.Visibility = Controls.Visible(row.Status == RowStatus.Done);
        ResultText.Text = row.Result;
        DownloadedIcon.Visibility = Controls.Visible(columns.Downloads && row.IsDownloaded);
        columns.Show(Columns.ColumnDefinitions);
    }
}
