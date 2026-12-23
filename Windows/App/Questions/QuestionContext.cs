using System.ComponentModel;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Text;
using IELTSExpert.Exam.Computer;
using IELTSExpert.Shared;
using IELTSExpert.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace IELTSExpert.Questions;

/// <summary>The role of a text. The two appearances use different sizes for the same role.</summary>
internal enum TextRole
{
    Body,
    Bold,
    Instructions,
    Title,
    PassageTitle,
    Article,
    ArticleNote,
}

/// <summary>What the views of a unit share. It ends when the views are replaced, for example for the next part or another text size.</summary>
internal sealed class QuestionContext : IDisposable
{
    private static int count;

    private readonly List<Action<string?>> followers = [];
    private readonly List<IDisposable> kept = [];
    private readonly string name = $"questions-{++count}";

    /// <param name="theme">Null in the native appearance.</param>
    /// <param name="size">The size of the native appearance.</param>
    public QuestionContext(ExamRun run, PackReader reader, ExamTheme? theme, double size, ExamNotes? notes = null)
    {
        Run = run;
        Unit = run.Session.Unit;
        Reader = reader;
        Theme = theme;
        Size = theme?.Points ?? size;
        Annotations = new AnnotationScope(run.Store, Unit.Id, notes);
        Session.PropertyChanged += OnChanged;
        Follow(name => { if (name == nameof(ExamSession.FocusRequest) && Session.FocusRequest.Number is { } number) Reveal(number); });
    }

    public ExamRun Run { get; }
    public ExamSession Session => Run.Session;
    public ExamUnit Unit { get; }
    public PackReader Reader { get; }
    public ExamTheme? Theme { get; }
    /// <summary>The size of the text.</summary>
    public double Size { get; }
    public OptionDrag Drag { get; } = new();
    public AnnotationScope Annotations { get; }

    /// <summary>Where questions are on the page, by <see cref="ExamLayout.PlaceOf"/>.</summary>
    public Dictionary<int, FrameworkElement> Places { get; } = [];

    /// <summary>The text fields by question.</summary>
    public Dictionary<int, AnswerBox> Fields { get; } = [];

    /// <summary>The field gets the cursor back after the options were open, or in another text size. This must not change the current question.</summary>
    public bool IsRestoringFocus { get; set; }

    /// <summary>Keeps a control up to date. It is called at once, and then with the name of each property of the session that changed.</summary>
    public void Follow(Action<string?> update)
    {
        followers.Add(update);
        update(null);
    }

    /// <summary>Radio buttons with the same name exclude each other, also across the views of different parts.</summary>
    public string GroupName(string id) => $"{name}/{id}";

    public TextLook Look(TextRole role = TextRole.Body, bool isCentered = false)
    {
        var isExam = Theme is not null;
        var size = role switch
        {
            TextRole.Title => isExam ? Size * 1.1 : Size + 1,
            TextRole.PassageTitle => isExam ? Size * 1.1 : Size + 8,
            _ => Size,
        };
        return new TextLook(Theme, size)
        {
            IsBold = role is TextRole.Bold or TextRole.Title or TextRole.PassageTitle,
            IsCentered = isCentered,
            IsSecondary = role is TextRole.Instructions or TextRole.ArticleNote,
            IsArticle = role is TextRole.Article or TextRole.ArticleNote,
        };
    }

    /// <summary>A text that can be annotated.</summary>
    public AnnotatedText Text(TextContent content, string anchor, TextRole role = TextRole.Body, bool isCentered = false, Func<int, TextLook, FrameworkElement>? blank = null)
    {
        var look = Look(role, isCentered);
        var text = new AnnotatedText(content, look, anchor, blank is null ? null : number => blank(number, look));
        text.Identifier = anchor;
        Annotations.Register(text);
        return text;
    }

    /// <summary>Scrolls to a question and puts the cursor into its field, or the focus on its first option.</summary>
    public void Reveal(int number)
    {
        if (Unit.PlaceOf(number) is not { } key || !Places.TryGetValue(key, out var place)) return;
        place.WhenReady(() =>
        {
            var target = Fields.GetValueOrDefault(number) ?? place as Control ?? FocusManager.FindFirstFocusableElement(place) as Control;
            target?.Focus(FocusState.Programmatic);
            // After the focus, which scrolls only as far as necessary.
            place.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = true });
        });
    }

    /// <summary>Remembers the field with the cursor. The result puts the cursor into the field of the same question, also in views that have replaced these.</summary>
    public Action<QuestionContext>? RememberFocus()
    {
        if (Fields.FirstOrDefault(pair => pair.Value.HasCursor) is not { Value: { } field } focused) return null;
        var (number, restore) = (focused.Key, field.RememberCursor());
        return context =>
        {
            if (context.Fields.GetValueOrDefault(number) is not { } target) return;
            target.WhenReady(() =>
            {
                // The field reports later that it has the focus.
                void OnFocus(object sender, RoutedEventArgs args)
                {
                    target.GotFocus -= OnFocus;
                    context.IsRestoringFocus = false;
                }
                context.IsRestoringFocus = true;
                target.GotFocus += OnFocus;
                restore(target);
                if (!target.HasCursor) OnFocus(target, new RoutedEventArgs());
            });
        };
    }

    /// <summary>Ends something together with the views.</summary>
    public T Keep<T>(T item) where T : IDisposable
    {
        kept.Add(item);
        return item;
    }

    public void Dispose()
    {
        Session.PropertyChanged -= OnChanged;
        // While the old fields disappear, the focus can go from one to the next.
        IsRestoringFocus = true;
        followers.Clear();
        foreach (var item in kept) item.Dispose();
        Annotations.Dispose();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs args)
    {
        // A change can replace the views, which ends this context.
        foreach (var follower in followers.ToList()) follower(args.PropertyName);
    }
}
