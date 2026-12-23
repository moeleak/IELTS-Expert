using IELTSExpert.Core.Format;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Navigation;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Source;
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
        if (Plan(activity) is var (paths, load)) LoadAsync(paths, load);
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

    private async void LoadAsync(IReadOnlyList<string> paths, Func<CancellationToken, Task<FrameworkElement>> load)
    {
        var loading = new LoadingView(model.Navigator.Close);
        Content = loading;
        var cancellation = closing.Token;
        try
        {
            await model.Library.PrepareAsync(paths, new Progress<DownloadProgress>(loading.Show), cancellation);
            var view = await load(cancellation);
            if (cancellation.IsCancellationRequested)
            {
                (view as IDisposable)?.Dispose();
                return;
            }
            screen = view as IDisposable;
            Content = view;
        }
        catch (OperationCanceledException) { }
        catch (PackException error)
        {
            if (cancellation.IsCancellationRequested) return;
            var isStreaming = model.Library.IsStreaming;
            Content = new MessageView(
                isStreaming ? NoConnection : Warning,
                L.T("Can’t Load"),
                isStreaming ? L.T("%@\nThis content hasn’t been downloaded yet. Connect to the internet to load it.", error.Message) : error.Message,
                Controls.Button(L.T("Try Again"), () => LoadAsync(paths, load), isProminent: true, "try-again"),
                BackButton());
        }
    }

    /// <summary>What has to be downloaded for an activity, and how its screen is created. Null when it no longer exists.</summary>
    private (IReadOnlyList<string> Paths, Func<CancellationToken, Task<FrameworkElement>> Load)? Plan(Activity activity)
    {
        var content = context.Content;
        var reader = content.Reader;
        switch (activity)
        {
            case Activity.Exercise(var id):
                return (content.Paths(id), async cancellation => Screen(await ExamRun.ExerciseAsync(id, context, cancellation)));
            case Activity.Practice(var id):
                return (content.Paths(id), async cancellation => Screen(await ExamRun.PracticeAsync(id, context, cancellation)));
            case Activity.Resume(var id):
                if (context.Store.Attempt(id) is not { } attempt) return null;
                return (ExamRun.Paths(attempt, content), async cancellation => Screen(await ExamRun.ResumeAsync(attempt, context, cancellation)));
            case Activity.Mock(var subject, var ids):
                return ([.. ids.SelectMany(content.Paths), .. content.GuidancePaths(subject)], async cancellation => Screen(await ExamRun.MockAsync(subject, ids, context, cancellation)));
            case Activity.Mistake(var id, var number, var response):
                return (content.Paths(id), async cancellation => Screen(await ExamRun.MistakeAsync(id, number, response, context, cancellation)));
            case Activity.Writing(var id):
                return ([PackPath.Writing(id)], async cancellation => Screen(new WritingRun([await reader.WritingAsync(id, cancellation)], isMock: false, context)));
            case Activity.WritingMock(var ids):
                return ([.. ids.Select(PackPath.Writing)], async cancellation =>
                {
                    var tasks = new List<WritingTask>();
                    foreach (var id in ids) tasks.Add(await reader.WritingAsync(id, cancellation));
                    return Screen(new WritingRun(tasks, isMock: true, context));
                });
            case Activity.Intensive(var id):
                return (content.Paths(id), async cancellation => Screen(await IntensiveRun.OpenAsync(id, context, cancellation)));
            case Activity.Spelling(var id):
                return ([PackPath.Spelling(id)], async cancellation => Screen(await SpellingRun.OpenAsync(id, context, cancellation)));
            case Activity.SpellingMistakes:
                return ([], async cancellation => Screen(await SpellingRun.MistakesAsync(context, cancellation)));
            case Activity.Recall(var id):
                return ([PackPath.Recall(id)], async cancellation => Screen(await reader.RecallAsync(id, cancellation)));
            default: throw new ArgumentOutOfRangeException(nameof(activity));
        }
    }

    private FrameworkElement Screen(object run) => run switch
    {
        ExamRun exam => new ExamScreen(exam, context.Content.Reader, model.Settings, model.Navigator),
        WritingRun writing => new WritingScreen(writing, context.Content.Reader, model.Settings, model.Navigator.Close),
        SpellingRun spelling => new SpellingScreen(spelling, model.Library, model.Navigator.Close),
        RecallDocument document => new RecallScreen(document, model.Settings, model.Navigator.Close),
        IntensiveRun intensive => new IntensiveScreen(intensive, model.Settings, model.Navigator.Close),
        _ => throw new ArgumentOutOfRangeException(nameof(run)),
    };
}
