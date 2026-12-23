using System.Text.Json;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Grading;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Practice;

namespace IELTSExpert.Core.Tests.Model;

/// <summary>Reads everything in a real question pack. Set PACK_PATH to run it; packs never go to the repository or to GitHub Actions.</summary>
[TestClass]
public class RealPackTests
{
    public TestContext TestContext { get; set; } = null!;

    private async Task<PackReader> OpenAsync()
    {
        if (Environment.GetEnvironmentVariable("PACK_PATH") is not { Length: > 0 } path) Assert.Inconclusive("PACK_PATH isn't set");
        else return await PackReader.OpenAsync(path, TestContext.CancellationToken);
        throw new InvalidOperationException();
    }

    /// <summary>Writing what was read has to give the same JSON, or a field was lost or misunderstood.</summary>
    [TestMethod]
    public async Task EveryDocumentIsReadCompletely()
    {
        using var reader = await OpenAsync();
        var count = 0;
        await Parallel.ForEachAsync(reader.Index.Entries.Where(entry => entry.Kind == PackEntryKind.Json), TestContext.CancellationToken, async (entry, token) =>
        {
            var data = await reader.DataAsync(entry.Path, token);
            var copy = entry.Path.Split('/')[0] switch
            {
                PackPath.Manifest => Copy<PackManifest>(data),
                PackPath.Catalog => Copy<Catalog>(data),
                "units" => Copy<ExamUnit>(data),
                "transcripts" => Copy<Transcript>(data),
                "writing" => Copy<WritingTask>(data),
                "spelling" => Copy<SpellingSet>(data),
                "recall" => Copy<RecallDocument>(data),
                _ => throw new InvalidOperationException($"unknown document {entry.Path}"),
            };
            Assert.IsNotNull(copy, $"can't read {entry.Path}");
            using JsonDocument original = JsonDocument.Parse(data), written = JsonDocument.Parse(copy);
            Assert.IsTrue(JsonElement.DeepEquals(original.RootElement, written.RootElement), $"{entry.Path} changed");
            Interlocked.Increment(ref count);
        });
        TestContext.WriteLine($"{count} documents");
        Assert.IsGreaterThan(100, count);
    }

    private static byte[]? Copy<T>(byte[] data) where T : class => CoreJson.Read<T>(data) is { } value ? CoreJson.Write(value) : null;

    [TestMethod]
    public async Task AcceptedAnswersGetFullMarks()
    {
        using var reader = await OpenAsync();
        var questions = 0;
        foreach (var summary in (await reader.CatalogAsync(TestContext.CancellationToken)).Exams)
        {
            var unit = await reader.ExamAsync(summary.Id, TestContext.CancellationToken);
            Assert.AreEqual(summary.QuestionCount, unit.Questions.Count());
            foreach (var pick in new Func<IReadOnlyList<string>, string>[] { answers => answers[0], answers => answers[^1].ToUpperInvariant() + " " })
            {
                var grade = Grader.Grade(unit.Groups, unit.Questions.ToDictionary(question => question.Number, question => pick(question.Answers)));
                Assert.AreEqual(grade.Total, grade.Correct, unit.Id);
            }
            questions += summary.QuestionCount;
        }
        TestContext.WriteLine($"{questions} questions");
        Assert.AreEqual(reader.Manifest.Counts.Questions, questions);
    }

    [TestMethod]
    public async Task EverySoundHasADuration()
    {
        using var reader = await OpenAsync();
        var sounds = reader.Index.Entries.Where(entry => entry.Kind == PackEntryKind.Audio).ToList();
        await Parallel.ForEachAsync(sounds, TestContext.CancellationToken, async (entry, token) =>
        {
            var format = AudioFormat.Read(await reader.DataAsync(entry.Path, token));
            Assert.IsNotNull(format, entry.Path);
            Assert.IsGreaterThan(0.1, format.Value.Duration, entry.Path);
        });
        // The transcript ends with the recording.
        foreach (var summary in (await reader.CatalogAsync(TestContext.CancellationToken)).Exams.Where(exam => exam.Subject == Subject.Listening))
        {
            var unit = await reader.ExamAsync(summary.Id, TestContext.CancellationToken);
            var end = (await reader.TranscriptAsync(summary.Id, TestContext.CancellationToken)).Sentences.Max(sentence => sentence.End) / 1000.0;
            var duration = AudioFormat.Read(await reader.DataAsync(unit.Audio!, TestContext.CancellationToken))!.Value.Duration;
            Assert.IsTrue(duration > end - 1, $"{unit.Id} ends at {end}, but the sound at {duration}");
        }
        TestContext.WriteLine($"{sounds.Count} sounds");
    }
}
