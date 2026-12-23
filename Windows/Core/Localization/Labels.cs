using IELTSExpert.Core.Model;

namespace IELTSExpert.Core.Localization;

/// <summary>The names of subjects, question types and so on.</summary>
public static class Labels
{
    extension(Subject subject)
    {
        public string Label => subject switch
        {
            Subject.Listening => L.T("Listening"),
            Subject.Reading => L.T("Reading"),
            _ => L.T("Writing"),
        };

        /// <summary>English in every language.</summary>
        public string PartName => subject switch
        {
            Subject.Reading => "Passage",
            Subject.Writing => "Task",
            _ => "Part",
        };

        public string MockTitle => subject switch
        {
            Subject.Listening => L.T("Listening Mock Exam"),
            Subject.Reading => L.T("Reading Mock Exam"),
            _ => L.T("Writing Mock Exam"),
        };
    }

    extension(QuestionKind kind)
    {
        public string Label => kind switch
        {
            QuestionKind.Completion => L.T("Completion"),
            QuestionKind.SingleChoice => L.T("Multiple Choice"),
            QuestionKind.Judgement => L.T("True/False/Not Given"),
            QuestionKind.MultiChoice => L.T("Multiple Answers"),
            QuestionKind.Matching => L.T("Matching"),
            QuestionKind.Headings => L.T("Headings"),
            QuestionKind.Labelling => L.T("Map Labelling"),
            _ => L.T("Paragraph Matching"),
        };
    }

    extension(WritingCategory category)
    {
        public string Label => category switch
        {
            WritingCategory.DataChart => L.T("Chart"),
            WritingCategory.Map => L.T("Map"),
            WritingCategory.Process => L.T("Process"),
            WritingCategory.Diagram => L.T("Diagram"),
            WritingCategory.Opinion => L.T("Opinion"),
            WritingCategory.Discussion => L.T("Discussion"),
            WritingCategory.Report => L.T("Problem and Solution"),
            WritingCategory.Mixed => L.T("Mixed"),
            WritingCategory.Comparison => L.T("Comparison"),
            _ => L.T("Advantages and Disadvantages"),
        };
    }

    extension(ExplanationKind kind)
    {
        public string Label => kind switch
        {
            ExplanationKind.Analysis => L.T("Explanation"),
            ExplanationKind.Quote => L.T("Quote"),
            _ => L.T("Distractor"),
        };
    }

    /// <summary>How the state of a question is described to assistive technologies.</summary>
    public static string AnswerState(bool isAnswered, bool isFlagged) => (isAnswered, isFlagged) switch
    {
        (true, false) => L.T("Answered"),
        (true, true) => L.T("Answered, flagged"),
        (false, false) => L.T("Unanswered"),
        (false, true) => L.T("Unanswered, flagged"),
    };

    /// <summary>A size as the Explorer shows it, such as "3.21 GB".</summary>
    public static string FileSize(long bytes)
    {
        string[] units = ["KB", "MB", "GB", "TB"];
        var value = bytes / 1024.0;
        var unit = 0;
        // Three digits are enough: 999.6 KB is 0.98 MB.
        for (; value >= 999.5 && unit < units.Length - 1; unit++) value /= 1024;
        return value.ToString(value >= 99.95 ? "0" : value >= 9.995 ? "0.#" : "0.##", L.Culture) + " " + units[unit];
    }

    /// <summary>Day and time in the time zone of the computer.</summary>
    public static string ShortDate(DateTimeOffset date) => date.ToLocalTime().ToString("g", L.Culture);

    public static string LongDate(DateTimeOffset date) => date.ToLocalTime().ToString("f", L.Culture);

    public static string Band(double band) => band.ToString("0.0", L.Culture);

    public static string DateAndTime(DateTimeOffset date) => date.ToLocalTime().ToString(L.Language == L.Chinese ? "yyyy年M月d日 HH:mm" : "d MMM yyyy HH:mm", L.Culture);
}
