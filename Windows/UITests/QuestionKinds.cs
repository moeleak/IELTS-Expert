using IELTSExpert.Core;

namespace IELTSExpert.UITests;

internal static class QuestionKinds
{
    extension(QuestionGroup group)
    {
        /// <summary>The tests choose their examples by it.</summary>
        public QuestionKind Kind => group.Body switch
        {
            QuestionBody.SingleChoice { Judgement: true } => QuestionKind.Judgement,
            QuestionBody.SingleChoice => QuestionKind.SingleChoice,
            QuestionBody.MultiChoice => QuestionKind.MultiChoice,
            QuestionBody.Matching { Content.Headings: true } => QuestionKind.Headings,
            QuestionBody.Matching => QuestionKind.Matching,
            QuestionBody.Labelling { Image: null } => QuestionKind.ParagraphLocating,
            QuestionBody.Labelling => QuestionKind.Labelling,
            _ => QuestionKind.Completion,
        };
    }
}
