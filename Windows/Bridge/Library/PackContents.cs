namespace IELTSExpert.Core;

/// <summary>Reads parts of a question pack.</summary>
public static class PackContents
{
    extension(LibraryContent content)
    {
        /// <summary>A picture or a sound.</summary>
        /// <exception cref="PackException">It is missing or damaged, or can't be downloaded.</exception>
        /// <exception cref="OperationCanceledException">It was stopped, or the pack was closed in the meantime.</exception>
        public Task<byte[]> DataAsync(string path, CancellationToken cancellation = default) => Cancelling.RunAsync(stop => content.Data(path, stop), cancellation);
    }

    extension(ExamUnit unit)
    {
        /// <summary>The questions of all groups in their order.</summary>
        public IEnumerable<Question> Questions => unit.Groups.SelectMany(group => group.Questions);
    }

    extension(QuestionGroup group)
    {
        /// <summary>The picture above or beside the questions.</summary>
        public string? Image => group.Body switch
        {
            QuestionBody.Completion completion => completion.Image,
            QuestionBody.Labelling labelling => labelling.Image,
            QuestionBody.Matching matching => matching.Content.Image,
            _ => null,
        };
    }

    extension(Transcript transcript)
    {
        /// <summary>The sentences of all speakers in their order.</summary>
        public IEnumerable<TranscriptSentence> Sentences => transcript.Segments.SelectMany(segment => segment.Sentences);
    }

    extension(Option option)
    {
        /// <summary>The label and text of an option.</summary>
        public string FullTitle() => option.ExamTitle(showsLetter: true);

        /// <summary>The exam usually shows only the text of an option.</summary>
        public string ExamTitle(bool showsLetter) => CoreMethods.OptionTitle(option, showsLetter);
    }
}
