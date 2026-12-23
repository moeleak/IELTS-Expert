using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Settings;
using IELTSExpert.Core.Text;
using IELTSExpert.Shared;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Windows.UI.Text;

namespace IELTSExpert.Exam.Computer;

/// <summary>The notes panel on the right: lists every note in the passage and questions, to edit or delete in place.</summary>
internal sealed partial class NotesPanel : UserControl, IDisposable
{
    public const double PanelWidth = 300;

    private readonly ExamTheme theme;
    private readonly ExamNotes notes;
    private readonly StackPanel list = new() { Spacing = 3, Padding = new Thickness(3, 3, 0, 3) };
    private readonly TextBlock hint;
    /// <summary>The rows stay the same while the notes around them change, because one of them may have the cursor.</summary>
    private readonly Dictionary<long, NoteRow> rows = [];

    public NotesPanel(ExamTheme theme, ExamNotes notes)
    {
        this.theme = theme;
        this.notes = notes;
        Width = PanelWidth;
        IsTabStop = false;
        AutomationProperties.SetAutomationId(this, "notes-panel");
        AutomationProperties.SetName(this, "Notes");
        hint = theme.Label("Select any text, then choose Note.", color: color => color.Faint);
        hint.TextWrapping = TextWrapping.Wrap;
        hint.TextAlignment = TextAlignment.Center;
        hint.Margin = new Thickness(24);
        var close = ExamTheme.Button(theme.Icon("\uE711", 14), "Close notes", () => notes.IsPresented = false, "close-notes");
        (close.Width, close.Height) = (32, 32);
        close.HorizontalAlignment = HorizontalAlignment.Right;
        var header = new Grid
        {
            Height = 56,
            Padding = new Thickness(16, 0, 16, 0),
            Background = theme[color => color.Background],
            BorderBrush = theme[color => color.Hairline],
            BorderThickness = new Thickness(0, 0, 0, 1),
            Children = { theme.FixedLabel("Notes", 17), close },
        };
        var body = new Grid { Background = theme[color => color.Sidebar], Children = { new ScrollViewer { Content = list, IsTabStop = false }, hint } };
        Grid.SetRow(body, 1);
        Content = new Grid
        {
            RowDefinitions = { new() { Height = GridLength.Auto }, new() },
            BorderBrush = theme[color => color.Hairline],
            BorderThickness = new Thickness(1, 0, 0, 0),
            Children = { header, body },
        };
        this.Follow(notes, name =>
        {
            if (name is null or nameof(ExamNotes.Items)) ShowItems();
            if (name is null or nameof(ExamNotes.Requested)) ShowRequested();
        });
    }

    /// <summary>Saves what is still being typed.</summary>
    public void Dispose()
    {
        foreach (var row in rows.Values) row.Save();
    }

    /// <summary>Remembers the note with the cursor. The result puts the cursor back, also in a panel that has replaced this one.</summary>
    public Action<NotesPanel>? RememberFocus()
    {
        if (rows.FirstOrDefault(pair => pair.Value.Field.HasCursor) is not { Value: { } row } focused) return null;
        var (id, restore) = (focused.Key, row.Field.RememberCursor());
        // A new panel gets its rows when it appears.
        return panel => panel.WhenReady(() => { if (panel.rows.GetValueOrDefault(id) is { } target) restore(target.Field); });
    }

    private void ShowItems()
    {
        var items = notes.Items;
        hint.Visibility = Controls.Visible(items.Count == 0);
        var known = items.Select(item => item.Annotation.Id).ToHashSet();
        foreach (var id in rows.Keys.Where(id => !known.Contains(id)).ToList())
        {
            list.Children.Remove(rows[id]);
            rows.Remove(id);
        }
        // Notes don't change their order, so a new one only has to be put into its place.
        foreach (var (index, item) in items.Index())
        {
            var id = item.Annotation.Id;
            if (rows.TryGetValue(id, out var row))
            {
                row.Show(item.Annotation.Note ?? "");
                continue;
            }
            rows[id] = row = new NoteRow(theme, item, text => notes.Write(id, text), () => notes.Delete(id));
            list.Children.Insert(index, row);
        }
    }

    private void ShowRequested()
    {
        if (notes.Requested is not { } id || !rows.TryGetValue(id, out var row)) return;
        row.WhenReady(() =>
        {
            row.TakeCursor();
            notes.Focused();
        });
    }
}

internal sealed partial class NoteRow : UserControl
{
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(700);

    private readonly Questions.AnswerBox field;
    private readonly Action<string> write;
    private readonly DispatcherTimer timer = new() { Interval = SaveDelay };

    public Questions.AnswerBox Field => @field;

    public NoteRow(ExamTheme theme, NoteList.Item item, Action<string> write, Action delete)
    {
        this.write = write;
        IsTabStop = false;
        var title = new TextBlock { FontFamily = ExamTheme.Font, FontSize = theme.Points, TextWrapping = TextWrapping.Wrap, MaxLines = 3, TextTrimming = TextTrimming.CharacterEllipsis };
        title.Inlines.Add(new Run { Text = $"Part {item.Part}", FontWeight = FontWeights.Bold });
        title.Inlines.Add(new Run { Text = $"  {item.Annotation.Quote}", FontStyle = FontStyle.Italic });
        field = new Questions.AnswerBox
        {
            Style = Styles.Find("ExamTextBoxStyle"),
            Text = item.Annotation.Note ?? "",
            PlaceholderText = "Start typing your note",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = ExamTheme.Font,
            FontSize = theme.Points,
            MinHeight = 46,
            Padding = new Thickness(6, 3, 6, 3),
            VerticalContentAlignment = VerticalAlignment.Top,
            SelectionHighlightColor = theme[color => color.Selection],
        };
        AutomationProperties.SetAutomationId(field, "note-field");
        AutomationProperties.SetName(field, "Note");
        var label = theme.Label("Delete");
        var remove = ExamTheme.Button(label, "Delete", delete, "delete-note");
        remove.HorizontalAlignment = HorizontalAlignment.Right;
        remove.Padding = ExamTheme.TextButtonPadding;
        var card = new Border { Child = new StackPanel { Spacing = 16, Children = { title, field, remove } }, Padding = new Thickness(15, 20, 15, 20), CornerRadius = new CornerRadius(3) };
        Content = card;

        void Paint(bool hasCursor)
        {
            // In dark contrasts, the field takes the colour of the note while it has the cursor.
            var isFilled = hasCursor && theme.Contrast != ExamContrast.BlackOnWhite;
            card.Background = theme[color => hasCursor ? color.Note : color.Background];
            title.Foreground = theme[color => hasCursor ? color.AnnotatedText : color.Text];
            label.Foreground = theme[color => hasCursor ? color.AnnotatedText : color.Link];
            field.Foreground = theme[color => isFilled ? color.AnnotatedText : color.Text];
            field.PlaceholderForeground = theme[color => isFilled ? color.AnnotatedText : color.Faint];
            field.Background = theme[color => isFilled ? color.Note : color.Background];
            field.BorderBrush = theme[color => hasCursor ? color.NoteFieldFocused : color.NoteField];
            field.BorderThickness = new Thickness(hasCursor ? 2 : 1);
        }
        Paint(false);
        field.GotFocus += (_, _) => Paint(true);
        field.LostFocus += (_, _) =>
        {
            Paint(false);
            Save();
        };
        field.TextChanged += (_, _) => { if (field.HasCursor) timer.Start(); };
        timer.Tick += (_, _) => Save();
    }

    /// <summary>While someone types, the field is ahead of the stored note.</summary>
    public void Show(string text)
    {
        if (!field.HasCursor && !timer.IsEnabled) field.Answer = text;
    }

    public void Save()
    {
        timer.Stop();
        write(field.Answer);
    }

    public void TakeCursor()
    {
        field.Focus(FocusState.Programmatic);
        field.Select(field.Text.Length, 0);
        StartBringIntoView();
    }
}
