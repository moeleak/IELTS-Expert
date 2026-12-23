using System.ComponentModel;
using IELTSExpert.Core.Grading;
using IELTSExpert.Core.Model;

namespace IELTSExpert.Core.Practice;

/// <summary>An option that is dragged or picked. It carries its question group, so that it can't be put into another one.</summary>
/// <param name="Source">The original question when dragged out of a filled gap.</param>
public sealed record OptionPayload(string GroupID, string Label, int? Source = null);

public enum OptionMark
{
    None,
    /// <summary>A right answer, chosen or not.</summary>
    Correct,
    /// <summary>Chosen, but not right.</summary>
    Wrong,
}

/// <summary>Scrolls to and focuses a question. The serial number allows the same question to be requested again.</summary>
public readonly record struct FocusRequest(int? Number, int Serial);

/// <summary>The sentences to highlight in the text during review, from the first to the last index.</summary>
public sealed record EvidenceRequest(int First, int Last, int Serial)
{
    public bool Contains(int? sentence) => sentence >= First && sentence <= Last;
}

/// <summary>The state of an attempt or review. A practice has one unit, a mock exam three or four; question numbers are unique across the exam.</summary>
/// <remarks>It reports every change once, after the whole change is complete.</remarks>
public sealed class ExamSession : INotifyPropertyChanged
{
    private readonly Dictionary<int, string> responses;
    private readonly SortedSet<int> flagged;
    private readonly HashSet<string> changes = new(StringComparer.Ordinal);
    private int depth;
    private int? current;
    private OptionPayload? picked;

    public ExamSession(
        IReadOnlyList<ExamUnit> units, bool isMock = false, double? timeLimit = null, IReadOnlyDictionary<int, string>? responses = null, IEnumerable<int>? flagged = null, double elapsed = 0, bool isSubmitted = false)
    {
        Units = units;
        IsMock = isMock;
        TimeLimit = timeLimit;
        this.responses = responses?.ToDictionary() ?? [];
        this.flagged = [.. flagged ?? []];
        Elapsed = elapsed;
        Numbers = [.. units.SelectMany(unit => unit.Questions).Select(question => question.Number)];
        if (isSubmitted) Grade = Grader.Grade(units.SelectMany(unit => unit.Groups), this.responses);
        current = Numbers.Count > 0 ? Numbers[0] : null;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public IReadOnlyList<ExamUnit> Units { get; }
    public bool IsMock { get; }

    /// <summary>In seconds. The limit of a listening mock exam is known only after its audio is loaded.</summary>
    public double? TimeLimit { get; internal set; }

    public IReadOnlyDictionary<int, string> Responses => responses;
    public IReadOnlyCollection<int> Flagged => flagged;

    /// <summary>In seconds.</summary>
    public double Elapsed { get; private set; }

    /// <summary>Set after submitting, when the screen switches to review.</summary>
    public UnitGrade? Grade { get; private set; }
    public int UnitIndex { get; private set; }

    /// <summary>The current question; determines the selected number and what the explanation panel shows.</summary>
    public int? Current
    {
        get => current;
        set => Change(() => SetCurrent(value));
    }

    /// <summary>In the exam style, the option that was clicked and waits to be placed in a gap.</summary>
    public OptionPayload? Picked
    {
        get => picked;
        set => Change(() => SetPicked(value));
    }

    public FocusRequest FocusRequest { get; private set; }
    public EvidenceRequest? Evidence { get; private set; }

    public Subject Subject => Units[0].Subject;
    public ExamUnit Unit => Units[UnitIndex];
    public bool IsReview => Grade is not null;
    public IReadOnlyList<int> Numbers { get; }
    public int AnsweredCount => Numbers.Count(IsAnswered);
    public double? Remaining => TimeLimit is { } limit ? Math.Max(0, limit - Elapsed) : null;

    public Question? Question(int number) => Units.SelectMany(unit => unit.Questions).FirstOrDefault(question => question.Number == number);

    public string Response(int number) => responses.GetValueOrDefault(number) ?? "";

    // MARK: Answering

    public void Respond(int number, string? answer) => Edit(() =>
    {
        SetCurrent(number);
        Store(answer, number);
    });

    /// <summary>
    /// For the text fields of blanks. Text that didn't change is ignored, and the current question stays the same when the cursor is elsewhere:
    /// a field may finish the text of an input method only when it loses the cursor.
    /// </summary>
    public void Type(string text, int number, bool hasCursor) => Edit(() =>
    {
        if (text == Response(number)) return;
        if (hasCursor) SetCurrent(number);
        Store(text, number);
    });

    /// <summary>Puts an option into a gap. If it can be used only once, the gap that held it is cleared.</summary>
    public void Place(string label, int number, QuestionGroup group, bool isReusable) => Edit(() =>
    {
        if (!isReusable)
        {
            foreach (var question in group.Questions.Where(question => question.Number != number && Response(question.Number) == label)) Store(null, question.Number);
        }
        SetCurrent(number);
        Store(label, number);
    });

    /// <summary>Places a dragged or picked option; when it comes from another gap, that gap is cleared.</summary>
    public bool Place(OptionPayload payload, int number, QuestionGroup group, bool isReusable)
    {
        if (IsReview || payload.GroupID != group.Id) return false;
        Change(() =>
        {
            if (payload.Source is { } source && source != number) Store(null, source);
            Place(payload.Label, number, group, isReusable);
            SetPicked(null);
        });
        return true;
    }

    /// <summary>A click on a gap: puts the picked option down, or picks up the one in the gap to move it elsewhere.</summary>
    public void TapGap(int number, QuestionGroup group, bool isReusable) => Edit(() =>
    {
        if (picked is { } payload && Place(payload, number, group, isReusable)) return;
        SetPicked(IsAnswered(number) ? new OptionPayload(group.Id, Response(number), number) : null);
        SetCurrent(number);
    });

    /// <summary>A click on an option in the list: picks it, or puts it back.</summary>
    public void TapOption(string label, QuestionGroup group) => Edit(() => SetPicked(IsPicked(label, group) ? null : new OptionPayload(group.Id, label)));

    public bool IsPicked(string label, QuestionGroup group) => picked?.GroupID == group.Id && picked.Label == label;

    /// <summary>Dragging an option from a gap back to the list clears the gap.</summary>
    public bool CanReturn(OptionPayload payload, QuestionGroup group) => !IsReview && payload.GroupID == group.Id && payload.Source is not null;

    public void Return(OptionPayload payload, QuestionGroup group)
    {
        if (CanReturn(payload, group) && payload.Source is { } source) Respond(source, null);
    }

    /// <summary>Single choice, true/false and maps.</summary>
    /// <param name="canClear">The native appearance removes an answer with a second click; in the exam style nothing happens.</param>
    public void Choose(int number, string label, bool canClear) => Respond(number, canClear && Response(number) == label ? null : label);

    public IReadOnlySet<string> ChosenLabels(QuestionGroup group) => group.Questions.Select(question => Response(question.Number)).Where(label => label.Length > 0).ToHashSet(StringComparer.Ordinal);

    /// <summary>Multiple choice: clears a chosen option; does nothing once the maximum is chosen.</summary>
    public void Toggle(string label, QuestionGroup group) => Edit(() =>
    {
        if (group.Questions.FirstOrDefault(question => Response(question.Number) == label) is { } chosen) Respond(chosen.Number, null);
        else if (group.Questions.FirstOrDefault(question => !IsAnswered(question.Number)) is { } empty) Respond(empty.Number, label);
    });

    /// <summary>Multiple choice: once the maximum is chosen, the other options can't be used.</summary>
    public bool CanToggle(string label, QuestionGroup group)
    {
        var chosen = ChosenLabels(group);
        return !IsReview && (chosen.Contains(label) || chosen.Count < group.Questions.Count);
    }

    /// <summary>How an option is shown in a review. The answers of a multiple-choice question count in any order, so they belong to all of its numbers.</summary>
    public OptionMark Mark(string label, Question question, QuestionGroup group)
    {
        if (!IsReview) return OptionMark.None;
        var isMultiple = group.Body is QuestionBody.MultiChoice;
        if (isMultiple ? group.Questions.Any(other => other.Answers.Contains(label)) : question.Answers.Contains(label)) return OptionMark.Correct;
        return (isMultiple ? ChosenLabels(group).Contains(label) : Response(question.Number) == label) ? OptionMark.Wrong : OptionMark.None;
    }

    public void ToggleFlag(int number) => Edit(() =>
    {
        if (!flagged.Remove(number)) flagged.Add(number);
        changes.Add(nameof(Flagged));
    });

    // MARK: Navigation

    public void GoTo(int number) => Change(() =>
    {
        for (var index = 0; index < Units.Count; index++)
        {
            if (Units[index].Questions.All(question => question.Number != number)) continue;
            SetUnit(index);
            SetCurrent(number);
            FocusRequest = new FocusRequest(number, FocusRequest.Serial + 1);
            changes.Add(nameof(FocusRequest));
            return;
        }
    });

    public void ShowUnit(int index) => Change(() =>
    {
        if (index < 0 || index >= Units.Count || index == UnitIndex) return;
        SetUnit(index);
        SetCurrent(Units[index].Questions.FirstOrDefault()?.Number);
        SetPicked(null);
    });

    public void Move(int offset)
    {
        if (Current is { } number) Move(offset, number);
    }

    /// <summary>Goes to the question that is <paramref name="offset"/> questions after another one.</summary>
    public void Move(int offset, int number)
    {
        var index = Numbers.ToList().IndexOf(number);
        if (index >= 0 && index + offset >= 0 && index + offset < Numbers.Count) GoTo(Numbers[index + offset]);
    }

    /// <summary>The arrows of the exam style move between the cells of the navigation, so a multiple-choice question is one step.</summary>
    public void Step(int offset)
    {
        if (MarkerAt(offset) is { } target) GoTo(target.Id);
    }

    public bool CanStep(int offset) => MarkerAt(offset) is not null;

    public bool IsAnswered(int number) => Response(number).Length > 0;

    public bool IsAnswered(QuestionMarker marker) => marker.Numbers.All(IsAnswered);

    public int AnsweredCountIn(ExamUnit unit) => unit.Questions.Count(question => IsAnswered(question.Number));

    /// <summary>Highlights the sentences with the answer.</summary>
    public void Locate(Question question) => Change(() =>
    {
        if (question.EvidenceRange is not var (first, last)) return;
        Evidence = new EvidenceRequest(first, last, (Evidence?.Serial ?? 0) + 1);
        changes.Add(nameof(Evidence));
    });

    // MARK: Timing and submission

    /// <summary>Returns true when time is up.</summary>
    public bool Advance(double seconds)
    {
        if (IsReview) return false;
        Change(() =>
        {
            Elapsed += seconds;
            changes.Add(nameof(Elapsed));
        });
        return Remaining == 0;
    }

    public UnitGrade Submit()
    {
        if (Grade is { } known) return known;
        var grade = Grader.Grade(Units.SelectMany(unit => unit.Groups), responses);
        Change(() =>
        {
            Grade = grade;
            changes.Add(nameof(Grade));
        });
        return grade;
    }

    // MARK: Changes

    private QuestionMarker? MarkerAt(int offset)
    {
        var markers = Units.SelectMany(unit => unit.Markers()).ToList();
        var index = Current is { } number ? markers.FindIndex(marker => marker.Numbers.Contains(number)) : -1;
        return index >= 0 && index + offset >= 0 && index + offset < markers.Count ? markers[index + offset] : null;
    }

    private void SetUnit(int index)
    {
        if (index == UnitIndex) return;
        UnitIndex = index;
        changes.Add(nameof(UnitIndex));
        // It counts the sentences of the unit that was shown.
        if (Evidence is null) return;
        Evidence = null;
        changes.Add(nameof(Evidence));
    }

    private void SetCurrent(int? number)
    {
        if (current == number) return;
        current = number;
        changes.Add(nameof(Current));
    }

    private void SetPicked(OptionPayload? payload)
    {
        if (picked == payload) return;
        picked = payload;
        changes.Add(nameof(Picked));
    }

    private void Store(string? answer, int number)
    {
        if (Response(number) == (answer ?? "")) return;
        if (string.IsNullOrEmpty(answer)) responses.Remove(number);
        else responses[number] = answer;
        changes.Add(nameof(Responses));
    }

    /// <summary>Answers are final after submitting.</summary>
    private void Edit(Action edit)
    {
        if (!IsReview) Change(edit);
    }

    /// <summary>Reports what changed after the outermost change, because one action often consists of several changes.</summary>
    private void Change(Action change)
    {
        depth++;
        try { change(); }
        finally { depth--; }
        if (depth > 0 || changes.Count == 0) return;
        var names = changes.ToList();
        changes.Clear();
        foreach (var name in names) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
