using IELTSExpert.Core;
using IELTSExpert.Exam;
using IELTSExpert.Intensive;
using IELTSExpert.Recall;
using IELTSExpert.Shared;
using IELTSExpert.Spelling;
using IELTSExpert.Writing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Shell;

/// <summary>Loads what an activity needs, then shows its screen.</summary>
public sealed partial class ActivityView : UserControl, IDisposable
{
    private const string Warning = "\uE7BA", NoConnection = "\uF384";

    private readonly AppModel model;
    private readonly PracticeContext context;
    private readonly CancellationTokenSource closing = new();
    private readonly IDisposable lease;
    private IDisposable? screen;

    public ActivityView(AppModel model, PracticeContext context, Activity activity)
    {
        Activity = activity;
        // An update can replace the pack during the exercise.
        lease = context.Content.Lease();
        this.model = model;
        this.context = context;
        if (context.Paths(activity) is { } paths) LoadAsync(paths);
        else Content = new MessageView(Warning, L.T("Can’t Open"), L.T("This attempt no longer exists."), BackButton());
    }

    public Activity Activity { get; }

    /// <summary>Leaving saves the exercise.</summary>
    public void Dispose()
    {
        closing.Cancel();
        screen?.Dispose();
        screen = null;
        lease.Dispose();
    }

    private Button BackButton() => Controls.Button(L.T("Back"), model.Navigator.Close, id: "close-activity");

    /// <param name="paths">What has to be downloaded first.</param>
    private async void LoadAsync(IReadOnlyList<string> paths)
    {
        var loading = new LoadingView(model.Navigator.Close);
        Content = loading;
        var cancellation = closing.Token;
        try
        {
            await model.Library.PrepareAsync(paths, new Progress<DownloadProgress>(loading.Show), cancellation);
            var view = await OpenAsync(cancellation);
            if (cancellation.IsCancellationRequested)
            {
                (view as IDisposable)?.Dispose();
                return;
            }
            screen = view as IDisposable;
            Content = view;
        }
        catch (OperationCanceledException)
        {
            // The library has changed to another question pack at the same moment.
            if (!cancellation.IsCancellationRequested) model.Navigator.Close();
        }
        catch (PackException error)
        {
            if (cancellation.IsCancellationRequested) return;
            var isStreaming = model.Library.IsStreaming;
            Content = new MessageView(
                isStreaming ? NoConnection : Warning,
                L.T("Can’t Load"),
                isStreaming ? L.T("%@\nThis content hasn’t been downloaded yet. Connect to the internet to load it.", error.Message) : error.Message,
                Controls.Button(L.T("Try Again"), () => LoadAsync(paths), isProminent: true, "try-again"),
                BackButton());
        }
    }

    private async Task<FrameworkElement> OpenAsync(CancellationToken cancellation) => Activity switch
    {
        Activity.Exercise(var id) => Screen(await context.ExerciseAsync(id, cancellation)),
        Activity.Practice(var id) => Screen(await context.PracticeAsync(id, cancellation)),
        Activity.Resume(var id) => Screen(await context.ResumeAsync(id, cancellation)),
        Activity.Mock(var subject, var ids) => Screen(await context.MockAsync(subject, ids, cancellation)),
        Activity.Mistake(var id, var number, var response) => Screen(await context.MistakeAsync(id, number, response, cancellation)),
        Activity.Writing(var id) => Screen(await context.WritingAsync([id], isMock: false, cancellation)),
        Activity.WritingMock(var ids) => Screen(await context.WritingAsync(ids, isMock: true, cancellation)),
        Activity.Intensive(var id) => Screen(await context.IntensiveAsync(id, cancellation)),
        Activity.Spelling(var id) => Screen(await context.SpellingAsync(id, cancellation)),
        Activity.SpellingMistakes => Screen(await context.SpellingMistakesAsync(cancellation)),
        Activity.Recall(var id) => Screen(await context.RecallAsync(id, cancellation)),
        _ => throw new InvalidOperationException($"There is no screen for {Activity}"),
    };

    private FrameworkElement Screen(object run) => run switch
    {
        ExamRun exam => new ExamScreen(exam, context.Content, model.Settings, model.Navigator),
        WritingRun writing => new WritingScreen(writing, context.Content, model.Settings, model.Navigator.Close),
        SpellingRun spelling => new SpellingScreen(spelling, model.Library, model.Navigator.Close),
        RecallDocument document => new RecallScreen(document, model.Settings, model.Navigator.Close),
        IntensiveRun intensive => new IntensiveScreen(intensive, model.Settings, model.Navigator.Close),
        _ => throw new ArgumentOutOfRangeException(nameof(run)),
    };
}
