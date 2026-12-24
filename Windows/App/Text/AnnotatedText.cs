using IELTSExpert.Core;
using IELTSExpert.Questions;
using IELTSExpert.Shared;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;
using Windows.UI.Text;

namespace IELTSExpert.Text;

/// <summary>
/// Text that can be selected, highlighted and annotated, with blanks between the words. Passages, questions and options all use it.
/// </summary>
/// <remarks>
/// It is a RichTextBlock with a single paragraph. Don't add empty paragraphs or spans to it: WinUI crashes when it measures them (microsoft-ui-xaml #13365).
/// </remarks>
public sealed partial class AnnotatedText : UserControl
{
    /// <summary>A shorter movement of the pointer is a click.</summary>
    private const double ClickDistance = 4;

    private readonly RichTextBlock block = new() { IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap, IsTabStop = false, SelectionFlyout = null };
    private readonly List<TextElement> elements = [];
    private readonly Paragraph paragraph;
    private readonly List<FrameworkElement> inline = [];
    /// <summary>The text fields, which are above the text.</summary>
    private readonly Canvas fields = new();
    private readonly List<FrameworkElement> leading = [];
    private readonly TextLook look;
    private TextMap? map;
    private IReadOnlyList<AnnotationMark> marks = [];
    private TextSpan? evidence;
    /// <summary>The text of a note that is being written. The control doesn't draw its selection while the note has the focus.</summary>
    private TextSpan? pending;
    private Point? pressed;
    private TextSpan selectionBefore = new(0, 0);
    private IClosable? popover;
    private InputCursor? cursor;

    /// <summary>Where the pointer is in the window, while it is above the text and not above a control in it.</summary>
    private Point? hovered;

    /// <param name="content">The text.</param>
    /// <param name="look">Font and colours.</param>
    /// <param name="anchor">Where annotations of this text are stored.</param>
    /// <param name="blank">Creates the control for the blank with a number. Place it with <see cref="TextLook.PutInLine"/>.</param>
    public AnnotatedText(TextContent content, TextLook look, string anchor = "", Func<int, FrameworkElement>? blank = null)
    {
        Source = content;
        this.look = look;
        Anchor = anchor;
        IsTabStop = false;
        paragraph = new Paragraph { FontFamily = look.Font, FontSize = look.Size, TextAlignment = look.IsCentered ? TextAlignment.Center : TextAlignment.Start };
        InlineUIContainer Blank(int number)
        {
            var child = blank?.Invoke(number) ?? new TextBlock { Text = "____" };
            if (child is IInlineControl control) control.HeightChanged += FitLines;
            this.inline.Add(child);
            return new InlineUIContainer { Child = child is IGrowingField ? new FieldRoom(child, fields) : child };
        }
        foreach (var part in content.Parts)
        {
            Microsoft.UI.Xaml.Documents.Inline inline = part.Inline switch
            {
                Core.Inline.Text text => Run(text),
                Core.Inline.Blank { Number: var number } => Blank(number),
                _ => new LineBreak(),
            };
            elements.Add(inline);
            paragraph.Inlines.Add(inline);
        }
        // With the other strategies, a line comes too close to a blank above it.
        paragraph.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        // Most of the extra room is above the line, but there should be none above the first one.
        block.Margin = new Thickness(0, -look.LineSpacing, 0, 0);
        FitLines();
        if (elements.Count > 0) block.Blocks.Add(paragraph);
        Content = fields.Children.Count == 0 ? block : new Grid { Children = { block, fields } };
        ApplyColors();

        block.ContextFlyout = CreateContextMenu();
        // The control marks these events as handled.
        block.AddHandler(PointerPressedEvent, new PointerEventHandler(OnPressed), true);
        block.AddHandler(PointerReleasedEvent, new PointerEventHandler(OnReleased), true);
        // Already on entering, because WinUI shows the cursor of the control before it reports the first movement.
        block.PointerEntered += (sender, args) =>
        {
            ShowCursor(sender, args);
            block.EffectiveViewportChanged += OnMoved;
        };
        block.AddHandler(PointerMovedEvent, new PointerEventHandler(ShowCursor), true);
        block.PointerExited += (_, _) =>
        {
            block.EffectiveViewportChanged -= OnMoved;
            hovered = null;
            ShowCursor(isText: false);
        };
        Loaded += (_, _) => ShowCursor(isText: false);
        // The control gives up the pointer just before it reports that the button was released.
        block.PointerCaptureLost += (_, _) =>
        {
            var lost = pressed;
            DispatcherQueue.TryEnqueue(() => { if (pressed == lost) pressed = null; });
        };
        // Each piece of text has its own selection. Clear it when the focus moves away, so that only one is visible at a time.
        block.LostFocus += (_, _) => { if (block.ContextFlyout?.IsOpen != true) ClearSelection(); };
        ActualThemeChanged += (_, _) => { ApplyColors(); Paint(); };
        Unloaded += (_, _) => popover?.Close();
    }

    public TextContent Source { get; }

    /// <summary>Where annotations of this text are stored.</summary>
    public string Anchor { get; }

    /// <summary>The name for tests. It has to be on the text itself, because assistive apps don't see the control around it.</summary>
    public string Identifier { set => Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(block, value); }

    /// <summary>Null where text can't be annotated.</summary>
    public IAnnotationActions? Annotations { get; set; }

    /// <summary>A click that selects nothing, such as choosing the option that this text belongs to.</summary>
    public Action? Clicked { get; set; }

    /// <summary>Whether this text belongs to an option. The pointer is the same above the whole row then, because the text is only a part of what can be clicked.</summary>
    public bool IsOption { get; set; }

    /// <summary>The distance from the top of this control to the middle of its first line.</summary>
    public double FirstLineMiddle { get; private set; }

    /// <summary>The height of a line without the room between lines.</summary>
    public double LineHeight => look.Line.Height;

    /// <summary>The current selection in stored offsets.</summary>
    public TextSpan Selection => block.SelectionStart is { } start && block.SelectionEnd is { } end ? Map.StoredSpan(start.Offset, end.Offset) : new TextSpan(0, 0);

    /// <summary>The offsets of the elements exist only once the control has all of its text.</summary>
    private TextMap Map => map ??= new TextMap(Source, [.. elements.Select(element => element is Run
        ? new TextMap.Placement(element.ContentStart.Offset, element.ContentEnd.Offset)
        : new TextMap.Placement(element.ElementStart.Offset, element.ElementEnd.Offset))]);

    /// <summary>Shows the annotations, and the sentence with the answer during review. Neither changes the layout.</summary>
    public void Show(IReadOnlyList<AnnotationMark> marks, TextSpan? evidence = null)
    {
        if (this.marks.SequenceEqual(marks) && this.evidence == evidence) return;
        this.marks = marks;
        this.evidence = evidence;
        Paint();
    }

    /// <summary>Puts a control in front of the text, such as a bullet or a question number, level with the first line.</summary>
    /// <param name="control">Needs a fixed height.</param>
    public Grid WithLeading(FrameworkElement control, double spacing)
    {
        control.VerticalAlignment = VerticalAlignment.Top;
        leading.Add(control);
        FitLines();
        Grid.SetColumn(this, 1);
        return new Grid { ColumnSpacing = spacing, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() }, Children = { control, this } };
    }

    // MARK: Display

    /// <summary>Every line is as high as the highest control in the text.</summary>
    private void FitLines()
    {
        var tallest = inline.Select(control => control.Height).Where(height => !double.IsNaN(height)).Append(look.Line.Height).Max();
        paragraph.LineHeight = tallest + look.LineSpacing;
        var (height, baseline) = look.Line;
        // WinUI divides the room of a line above and below the baseline in the same ratio as the font does.
        var middle = paragraph.LineHeight * baseline / height - look.LineSpacing - baseline + height / 2;
        FirstLineMiddle = middle;
        foreach (var control in leading) control.Margin = new Thickness(0, middle - control.Height / 2, 0, 0);
    }

    private Run Run(Core.Inline.Text text)
    {
        var run = new Run { Text = text.Value };
        if (look.IsBold || text.Style.Bold) run.FontWeight = FontWeights.Bold;
        if (text.Style.Italic) run.FontStyle = FontStyle.Italic;
        if (text.Style.Underline) run.TextDecorations = TextDecorations.Underline;
        return run;
    }

    private void ApplyColors()
    {
        if (look.Theme is not { } theme)
        {
            // Style resources follow the theme of the control, unlike a brush that was looked up once.
            if (look.IsSecondary) block.Style = (Style)Application.Current.Resources["SecondaryRichTextStyle"];
            return;
        }
        block.Foreground = theme[color => color.Text];
        block.SelectionHighlightColor = theme[color => color.Selection];
    }

    private void Paint()
    {
        block.TextHighlighters.Clear();
        foreach (var mark in marks)
        {
            if (look.Theme is { } theme) Highlight(mark.Range, theme[color => mark.Note is null ? color.Highlight : color.Note], theme[color => color.AnnotatedText]);
            // Highlighters can't underline, so notes have another colour than plain highlights.
            else Highlight(mark.Range, mark.Note is null ? HighlightBrush : NoteBrush, block.Foreground);
        }
        // Later highlighters cover earlier ones.
        if (evidence is { } sentence) Highlight(sentence, EvidenceBrush, block.Foreground);
        if (pending is { } selection) Highlight(selection, block.SelectionHighlightColor, new SolidColorBrush(Colors.White));
    }

    private static readonly SolidColorBrush HighlightBrush = new(Color.FromArgb(0x70, 0xFF, 0xCC, 0x00));
    private static readonly SolidColorBrush NoteBrush = new(Color.FromArgb(0x80, 0xFF, 0x8C, 0x00));
    private static readonly SolidColorBrush EvidenceBrush = new(Color.FromArgb(0x58, 0x34, 0xC7, 0x59));

    private void Highlight(TextSpan range, Brush background, Brush foreground)
    {
        if (Source.HighlighterSpan(range) is not { } span) return;
        // Without a foreground the text would become black.
        block.TextHighlighters.Add(new TextHighlighter { Background = background, Foreground = foreground, Ranges = { new TextRange(span.Start, span.Length) } });
    }

    // MARK: Interaction

    private void OnPressed(object sender, PointerRoutedEventArgs args)
    {
        // Blanks are inside the control and send their events through it.
        if (args.OriginalSource is not (null or RichTextBlock) || !args.GetCurrentPoint(block).Properties.IsLeftButtonPressed) return;
        pressed = args.GetCurrentPoint(block).Position;
        selectionBefore = Selection;
    }

    private void OnReleased(object sender, PointerRoutedEventArgs args)
    {
        if (pressed is not { } start) return;
        pressed = null;
        var end = args.GetCurrentPoint(block).Position;
        var selection = Selection;
        var hasMoved = Math.Abs(end.X - start.X) >= ClickDistance || Math.Abs(end.Y - start.Y) >= ClickDistance;
        // A double click selects a word without moving the pointer.
        if (!selection.IsEmpty && (hasMoved || selection != selectionBefore))
        {
            // The popover goes below the selected text, also when it was selected from its end.
            var isUpwards = start.Y - end.Y > look.Line.Height / 2;
            if (Annotations is not null) AfterClick(() => ShowActions(selection, isUpwards ? start : end));
        }
        else if (Clicked is not null)
        {
            Clicked();
        }
        else if (MarkAt(end) is { } mark)
        {
            AfterClick(() => ShowActions(mark, end));
        }
    }

    /// <summary>At the end of a click, WinUI gives the focus to this text. A note that is already open by then sometimes closes again before anyone sees it.</summary>
    private void AfterClick(Action show) => DispatcherQueue.TryEnqueue(() => { if (IsLoaded) show(); });

    /// <summary>The control has the cursor for text everywhere, also in the empty space after a line.</summary>
    private void ShowCursor(object sender, PointerRoutedEventArgs args)
    {
        // Selecting goes on outside of the text. Controls inside the text that don't have a cursor of their own show this one, too.
        var isSelecting = pressed is not null && !Selection.IsEmpty;
        hovered = args.OriginalSource is null or RichTextBlock ? args.GetCurrentPoint(null).Position : null;
        ShowCursor(isText: isSelecting || (hovered is not null && !IsOption && IsText(args.GetCurrentPoint(block).Position)));
    }

    /// <summary>WinUI doesn't report a movement when the page scrolls below the pointer.</summary>
    private void OnMoved(FrameworkElement sender, EffectiveViewportChangedEventArgs args)
    {
        if (hovered is { } point && pressed is null && !IsOption) ShowCursor(isText: IsText(block.TransformToVisual(null).Inverse.TransformPoint(point)));
    }

    private void ShowCursor(bool isText)
    {
        var next = isText ? Cursors.Text : Cursors.Arrow;
        if (ReferenceEquals(next, cursor)) return;
        cursor = next;
        block.ShowCursor(next);
    }

    /// <summary>Whether there is a letter at a point. The room between two lines belongs to both.</summary>
    private bool IsText(Point point)
    {
        if (Source.Text.Length == 0) return false;
        var offset = Map.StoredOffset(block.GetPositionFromPoint(point).Offset);
        return new[] { offset, offset - 1 }.Any(index =>
        {
            // A blank to click has the pointer of a button, which should not change just above it. One to type in has the cursor for text itself.
            if (index < 0 || index >= Source.Text.Length || (Source.Text[index] == TextContent.BlankCharacter && inline[Source.Text.AsSpan(0, index).Count(TextContent.BlankCharacter)] is not (TextBox or ExamBlank))) return false;
            var letter = CharacterRect(index);
            return point.X >= letter.Left && point.X <= letter.Right && point.Y >= letter.Top - look.LineSpacing && point.Y <= letter.Bottom + look.LineSpacing;
        });
    }

    private void ClearSelection()
    {
        if (block.SelectionStart is { } start && block.SelectionEnd is { } end && start.Offset != end.Offset) block.Select(block.ContentStart, block.ContentStart);
    }

    private AnnotationMark? MarkAt(Point point)
    {
        if (marks.Count == 0) return null;
        var offset = Map.StoredOffset(block.GetPositionFromPoint(point).Offset);
        // The position is the nearest gap between two characters, so look at the character on either side.
        return marks.LastOrDefault(mark => new[] { offset, offset - 1 }.Any(index => mark.Range.Contains(index) && CharacterRect(index).Contains(point)));
    }

    private Rect CharacterRect(int offset)
    {
        var start = Pointer(offset).GetCharacterRect(LogicalDirection.Forward);
        var end = Pointer(offset + 1).GetCharacterRect(LogicalDirection.Backward);
        return new Rect(new Point(start.Left, start.Top), new Point(Math.Max(start.Left, end.Right), start.Bottom));
    }

    private TextPointer Pointer(int offset) => block.ContentStart.GetPositionAtOffset(Map.PointerOffset(offset) - block.ContentStart.Offset, LogicalDirection.Forward) ?? block.ContentEnd;

    /// <summary>The place in a range that is closest to the pointer, so that the popover appears right where the mouse was released.</summary>
    private Rect LineRect(TextSpan range, Point point)
    {
        var offset = Math.Clamp(Map.StoredOffset(block.GetPositionFromPoint(point).Offset), range.Start, range.End);
        var character = offset == range.End ? Pointer(offset).GetCharacterRect(LogicalDirection.Backward) : Pointer(offset).GetCharacterRect(LogicalDirection.Forward);
        return new Rect(character.X, character.Y, 1, character.Height);
    }

    private MenuFlyout CreateContextMenu()
    {
        var menu = new MenuFlyout();
        Point? place = null;
        block.ContextRequested += (_, args) => place = args.TryGetPosition(block, out var point) ? point : null;
        menu.Opening += (_, _) =>
        {
            menu.Items.Clear();
            var selection = Selection;
            var isEnglish = look.Theme is not null;
            if (Annotations is not null)
            {
                if (!selection.IsEmpty) AddItem(menu, isEnglish ? "Highlight" : L.T("Highlight"), "annotate-menu-highlight", () => Add(selection, null));
                if (place is { } point && MarkAt(point) is { } mark) AddItem(menu, DeleteTitle([mark]).Replace('\n', ' '), "annotate-menu-delete", () => Annotations?.Delete(mark.Id));
                if (menu.Items.Count > 0) menu.Items.Add(new MenuFlyoutSeparator());
            }
            AddItem(menu, isEnglish ? "Copy" : L.T("Copy"), "copy", () => Copy(selection)).IsEnabled = !selection.IsEmpty;
            AddItem(menu, isEnglish ? "Select All" : L.T("Select All"), "select-all", block.SelectAll);
        };
        return menu;
    }

    private static MenuFlyoutItem AddItem(MenuFlyout menu, string title, string id, Action perform)
    {
        var item = new MenuFlyoutItem { Text = title };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(item, id);
        item.Click += (_, _) => perform();
        menu.Items.Add(item);
        return item;
    }

    private void Copy(TextSpan selection) => Copying.Copy(Source.Quote(selection));

    private void Add(TextSpan range, string? note) => Annotations?.Add(Anchor, range, Source, note);

    private string DeleteTitle(IEnumerable<AnnotationMark> marks)
    {
        var hasNote = marks.Any(mark => mark.Note is not null);
        if (look.Theme is not null) return hasNote ? "Delete\nNote" : "Delete\nHighlight";
        return hasNote ? L.T("Delete Note") : L.T("Remove Highlight");
    }

    // MARK: Popovers

    private void ShowActions(TextSpan selection, Point point)
    {
        var line = LineRect(selection, point);
        var touched = marks.Where(mark => !mark.Range.Intersect(selection).IsEmpty).ToList();
        void AddNote(string? note)
        {
            popover?.Close();
            Add(selection, note);
            ClearSelection();
        }
        var isEnglish = look.Theme is not null;
        List<AnnotationAction> actions =
        [
            // In the exam style notes are written in the panel on the right.
            new(AnnotationActionKind.Note, isEnglish ? "Note" : L.T("Note"), () => { if (isEnglish) AddNote(""); else Edit("", selection, line, AddNote, null); }),
            new(AnnotationActionKind.Highlight, isEnglish ? "Highlight" : L.T("Highlight"), () => AddNote(null)),
        ];
        // A click on option text chooses the answer, so existing annotations are deleted from here.
        if (touched.Count > 0)
        {
            actions.Add(new(AnnotationActionKind.Delete, DeleteTitle(touched), () =>
            {
                popover?.Close();
                foreach (var mark in touched) Annotations?.Delete(mark.Id);
            }));
        }
        Present(actions, line);
    }

    private void ShowActions(AnnotationMark mark, Point point)
    {
        if (look.Theme is not null && mark.Note is not null)
        {
            Annotations?.Open(mark.Id);
            return;
        }
        var line = LineRect(mark.Range, point);
        void Delete()
        {
            popover?.Close();
            Annotations?.Delete(mark.Id);
        }
        void EditNote() => Edit(mark.Note ?? "", mark.Range, line, note => { popover?.Close(); Annotations?.Update(mark.Id, note); }, Delete);
        var delete = new AnnotationAction(AnnotationActionKind.Delete, DeleteTitle([mark]), Delete);
        if (look.Theme is not null) Present([delete], line);
        else if (mark.Note is not null) EditNote();
        else Present([new(AnnotationActionKind.Note, L.T("Note"), EditNote), delete], line);
    }

    private void Present(IReadOnlyList<AnnotationAction> actions, Rect line)
    {
        popover?.Close();
        popover = look.Theme is { } theme ? new Exam.Computer.ExamPopover(actions, theme, block, line) : new AnnotationFlyout(actions, block, line);
    }

    private void Edit(string note, TextSpan range, Rect line, Action<string?> save, Action? delete)
    {
        popover?.Close();
        pending = range;
        Paint();
        var editor = new NoteFlyout(note, block, line, save, delete);
        editor.Closed += () => { pending = null; Paint(); };
        popover = editor;
    }
}

/// <summary>A control between the words whose height can change.</summary>
internal interface IInlineControl
{
    event Action? HeightChanged;
}

/// <summary>One of the small windows next to the text.</summary>
internal interface IClosable
{
    void Close();
}
