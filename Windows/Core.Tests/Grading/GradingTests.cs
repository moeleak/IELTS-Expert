using IELTSExpert.Core.Grading;
using IELTSExpert.Core.Model;

namespace IELTSExpert.Core.Tests.Grading;

[TestClass]
public class GradingTests
{
    private static Question Question(int number, params string[] answers) => new() { Id = $"{number}", Number = number, Prompt = [], Options = [], Answers = answers, Explanations = [] };

    private static QuestionGroup Group(QuestionBody body, params Question[] questions) => new() { Id = "g", Range = "", Instructions = [], Body = body, Questions = questions };

    [TestMethod]
    public void MultiChoiceIgnoresTheOrderAndScoresEach()
    {
        var group = Group(new QuestionBody.MultiChoice { Stem = [], Options = [] }, Question(19, "B"), Question(20, "E"));
        Assert.AreEqual(2, Grader.Grade([group], new Dictionary<int, string> { [19] = "E", [20] = "B" }).Correct);
        var half = Grader.Grade([group], new Dictionary<int, string> { [19] = "E", [20] = "A" });
        Assert.IsFalse(half.Results[19]);
        Assert.IsTrue(half.Results[20]);
        Assert.AreEqual(1, Grader.Grade([group], new Dictionary<int, string> { [19] = "B", [20] = "B" }).Correct);
        Assert.AreEqual((0, 2), (Grader.Grade([group], new Dictionary<int, string>()).Correct, Grader.Grade([group], new Dictionary<int, string>()).Total));
    }

    [TestMethod]
    public void OtherQuestionsAreGradedByNumber()
    {
        var group = Group(new QuestionBody.SingleChoice { Judgement = true }, Question(1, "A"), Question(2, "C"));
        var grade = Grader.Grade([group], new Dictionary<int, string> { [1] = "A", [2] = "A" });
        Assert.AreEqual((1, 2), (grade.Correct, grade.Total));
    }
}
