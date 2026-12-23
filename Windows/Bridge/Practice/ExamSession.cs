namespace IELTSExpert.Core;

/// <summary>The state of an attempt or review. A practice has one unit, a mock exam three or four; question numbers are unique across the exam.</summary>
public sealed class ExamSession : CoreMirror<CoreExamSession, ExamSessionState>
{
    private readonly HalfTexts<int> halves = new();
    private readonly QuestionMarker[][] markers;
    private readonly HeadingGap[][] headingGaps;

    internal ExamSession(CoreExamSession core, SyncGroup group) : base(group, core, core => core.Revision(), core => core.State())
    {
        Units = core.Units();
        Numbers = core.Numbers();
        IsMock = core.IsMock();
        markers = [.. Units.Select((_, index) => core.Markers(index))];
        headingGaps = [.. Units.Select((_, index) => core.HeadingGaps(index))];
    }

    public IReadOnlyList<ExamUnit> Units { get; }

    /// <summary>The numbers of all questions, in their order.</summary>
    public IReadOnlyList<int> Numbers { get; }
    public bool IsMock { get; }

    /// <summary>Without unanswered questions. For the text of a field, see <see cref="Response"/>.</summary>
    public IReadOnlyDictionary<int, string> Responses => State.Responses;
    public IReadOnlyCollection<int> Flagged => State.Flagged;
    public int AnsweredCount => State.AnsweredCount;

    /// <summary>In seconds.</summary>
    public double Elapsed => State.Elapsed;

    /// <summary>In seconds; null without a limit.</summary>
    public double? Remaining => State.Remaining;

    /// <summary>Set after submitting, when the screen switches to review.</summary>
    public UnitGrade? Grade => State.Grade;
    public bool IsReview => State.IsReview;
    public int UnitIndex => State.UnitIndex;

    /// <summary>The current question; determines the selected number and what the explanation panel shows.</summary>
    public int? Current { get => State.Current; set => Call(core => core.SetCurrent(value)); }

    /// <summary>In the exam style, the option that was clicked and waits to be placed in a gap.</summary>
    public OptionPayload? Picked { get => State.Picked; set => Call(core => core.SetPicked(value)); }

    public FocusRequest FocusRequest => State.FocusRequest;

    /// <summary>The sentences to highlight in the text during review.</summary>
    public EvidenceRequest? Evidence => State.Evidence;

    public Subject Subject => Units[0].Subject;
    public ExamUnit Unit => Units[UnitIndex];

    public Question? Question(int number) => Units.SelectMany(unit => unit.Groups).SelectMany(group => group.Questions).FirstOrDefault(question => question.Number == number);

    public string Response(int number) => halves.Typed(number, Responses.GetValueOrDefault(number) ?? "");

    // MARK: Answering

    /// <param name="answer">Null removes the answer.</param>
    public void Respond(int number, string? answer) => Call(core => core.Respond(number, answer));

    /// <summary>For the text fields of blanks. The current question stays the same when the cursor is elsewhere, because a field may finish the text of an input method only when it loses the cursor.</summary>
    public void Type(string text, int number, bool hasCursor)
    {
        halves.Remember(number, text);
        Call(core => core.TypeText(text, number, hasCursor));
    }

    /// <summary>Puts an option into a gap. If it can be used only once, the gap that held it is cleared.</summary>
    public void Place(string label, int number) => Call(core => core.Place(label, number));

    /// <summary>Places a dragged or picked option; when it comes from another gap, that gap is cleared. Returns false when it can't be put there.</summary>
    public bool Place(OptionPayload payload, int number)
    {
        var isPlaced = false;
        Call(core => isPlaced = core.PlaceOption(payload, number));
        return isPlaced;
    }

    /// <summary>Whether <see cref="Place(OptionPayload, int)"/> would work.</summary>
    public bool CanPlace(OptionPayload payload, int number) => Ask(core => core.CanPlace(payload, number), false);

    /// <summary>A click on a gap: puts the picked option down, or picks up the one in the gap to move it elsewhere.</summary>
    public void TapGap(int number) => Call(core => core.TapGap(number));

    /// <summary>A click on an option in the list: picks it, or puts it back.</summary>
    public void TapOption(string label, QuestionGroup group) => Call(core => core.TapOption(label, group.Id));

    public bool IsPicked(string label, QuestionGroup group) => Ask(core => core.IsPicked(label, group.Id), false);

    /// <summary>Dragging an option from a gap back to the list clears the gap.</summary>
    public bool CanReturn(OptionPayload payload, QuestionGroup group) => Ask(core => core.CanReturn(payload, group.Id), false);

    public void Return(OptionPayload payload, QuestionGroup group) => Call(core => core.ReturnOption(payload, group.Id));

    /// <summary>Single choice, true/false and maps.</summary>
    /// <param name="canClear">The native appearance removes an answer with a second click; in the exam style nothing happens.</param>
    public void Choose(int number, string label, bool canClear) => Call(core => core.Choose(number, label, canClear));

    /// <summary>The options of a multiple-choice question that are chosen, in alphabetical order.</summary>
    public IReadOnlyList<string> ChosenLabels(QuestionGroup group) => Ask(core => core.ChosenLabels(group.Id), []);

    /// <summary>Multiple choice: clears a chosen option; does nothing once the maximum is chosen.</summary>
    public void Toggle(string label, QuestionGroup group) => Call(core => core.Toggle(label, group.Id));

    /// <summary>Multiple choice: once the maximum is chosen, the other options can't be used.</summary>
    public bool CanToggle(string label, QuestionGroup group) => Ask(core => core.CanToggle(label, group.Id), false);

    /// <summary>How an option is shown in a review.</summary>
    public OptionMark Mark(string label, Question question) => Ask(core => core.Mark(label, question.Number), OptionMark.None);

    public void ToggleFlag(int number) => Call(core => core.ToggleFlag(number));

    // MARK: Navigation

    /// <summary>Shows a question and puts the cursor into it.</summary>
    public void GoTo(int number) => Call(core => core.GoTo(number));

    public void ShowUnit(int index) => Call(core => core.ShowUnit(index));

    /// <summary>Goes to the question that is <paramref name="offset"/> questions after the current one.</summary>
    public void Move(int offset) => Call(core => core.MoveBy(offset));

    /// <summary>Goes to the question that is <paramref name="offset"/> questions after another one.</summary>
    public void Move(int offset, int number) => Call(core => core.MoveFrom(number, offset));

    /// <summary>The arrows of the exam style move between the cells of the navigation, so a multiple-choice question is one step.</summary>
    public void Step(int offset) => Call(core => core.Step(offset));

    public bool CanStep(int offset) => Ask(core => core.CanStep(offset), false);

    public bool IsAnswered(int number) => Ask(core => core.IsAnswered(number), false);

    /// <summary>Whether all numbers of a cell of the navigation are answered.</summary>
    public bool IsAnswered(QuestionMarker marker) => Ask(core => core.IsMarkerAnswered(marker), false);

    public int AnsweredCountIn(int unitIndex) => Ask(core => core.AnsweredCountIn(unitIndex), 0);

    // MARK: Layout

    /// <summary>The cells of the exam-style navigation for one of the units.</summary>
    public IReadOnlyList<QuestionMarker> Markers(int unitIndex) => markers[unitIndex];

    /// <summary>The gaps of heading questions in the passage of one of the units.</summary>
    public IReadOnlyList<HeadingGap> HeadingGaps(int unitIndex) => headingGaps[unitIndex];

    /// <summary>The number under which a question is found on the page: the numbers of a multiple-choice question share one place.</summary>
    public int? PlaceOf(int number) => Ask(core => core.PlaceOf(number), null);

    /// <summary>Whether the exam style shows the letters of the options.</summary>
    public bool ShowsOptionLetters(QuestionGroup group) => Ask(core => core.ShowsOptionLetters(group.Id), false);

    /// <summary>Whether the gaps of a group are in the passage, so that its questions only show the list of headings.</summary>
    public bool IsInPassage(QuestionGroup group) => Ask(core => core.IsInPassage(group.Id), false);

    /// <summary>It ends with its run.</summary>
    internal void Release() => Close();
}
