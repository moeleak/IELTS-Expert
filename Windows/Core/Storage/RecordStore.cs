using IELTSExpert.Core.Grading;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Text;
using Microsoft.Data.Sqlite;

namespace IELTSExpert.Core.Storage;

/// <summary>Reads and writes the records of one question pack.</summary>
public sealed class RecordStore(RecordDatabase database, string packID, TimeProvider? time = null)
{
    private const string AnnotationsOfUnit = "SELECT * FROM annotations WHERE pack_id = $pack AND unit_id = $unit ORDER BY created_at, id";

    private readonly TimeProvider time = time ?? TimeProvider.System;

    public string PackID => packID;

    public event Action<RecordKinds>? Changed
    {
        add => database.Changed += value;
        remove => database.Changed -= value;
    }

    private long Now => time.GetUtcNow().ToUnixTimeMilliseconds();

    // MARK: Answering

    /// <summary>The latest first.</summary>
    public IReadOnlyList<Attempt> Attempts() => database.Read("SELECT * FROM attempts WHERE pack_id = $pack ORDER BY updated_at DESC, id", ReadAttempt, ("$pack", packID));

    public Attempt? Attempt(Guid id) => database.Read("SELECT * FROM attempts WHERE pack_id = $pack AND id = $id", ReadAttempt, ("$pack", packID), ("$id", Text(id))).FirstOrDefault();

    /// <summary>The unsubmitted attempt of a practice.</summary>
    public Attempt? UnfinishedPractice(string unitID) => Practices(unitID).FirstOrDefault(attempt => !attempt.IsSubmitted);

    /// <summary>The last practice that was submitted.</summary>
    public Attempt? SubmittedPractice(string unitID) => Practices(unitID).Where(attempt => attempt.IsSubmitted).MaxBy(attempt => attempt.SubmittedAt);

    private IEnumerable<Attempt> Practices(string unitID) => Attempts().Where(attempt => !attempt.IsMock && attempt.UnitIDs is [var only] && only == unitID);

    /// <summary>Adds or replaces an attempt.</summary>
    public bool Save(Attempt attempt) => database.Write(RecordKinds.Attempts, () => Put(attempt));

    /// <summary>Saves a submitted attempt together with its mistakes.</summary>
    public bool Submit(Attempt attempt, IEnumerable<ExamUnit> units, UnitGrade grade) => database.Write(RecordKinds.Attempts | RecordKinds.Mistakes, () =>
    {
        Put(attempt);
        foreach (var unit in units)
        {
            foreach (var question in unit.Questions) Record(unit, question.Number, grade.Results.GetValueOrDefault(question.Number), attempt.Responses.GetValueOrDefault(question.Number) ?? "");
        }
    });

    public bool DeleteAttempt(Guid id) => database.Write(RecordKinds.Attempts, () => database.Execute("DELETE FROM attempts WHERE id = $id", ("$id", Text(id))));

    // MARK: Mistakes

    /// <summary>The latest first.</summary>
    public IReadOnlyList<Mistake> Mistakes() => database.Read("SELECT * FROM mistakes WHERE pack_id = $pack ORDER BY last_wrong_at DESC, id", ReadMistake, ("$pack", packID));

    public int OpenMistakeCount() => (int)database.Read("SELECT count(*) FROM mistakes WHERE pack_id = $pack AND mastered_at IS NULL", reader => reader.GetInt64(0), ("$pack", packID)).FirstOrDefault();

    public bool SetMastered(long mistakeID, bool isMastered) => database.Write(RecordKinds.Mistakes, () =>
        database.Execute("UPDATE mistakes SET mastered_at = $time WHERE id = $id", ("$id", mistakeID), ("$time", isMastered ? Now : null)));

    // MARK: Annotations

    /// <summary>In the order they were made.</summary>
    public IReadOnlyList<Annotation> Annotations(string unitID) => database.Read(AnnotationsOfUnit, ReadAnnotation, ("$pack", packID), ("$unit", unitID));

    /// <summary>Merges with overlapping highlights that have no note; those with a note stay separate.</summary>
    /// <returns>The id of the new annotation; null when it couldn't be saved.</returns>
    public long? Annotate(string unitID, string anchor, TextSpan range, TextContent content, string? note)
    {
        long? id = null;
        var isSaved = database.Write(RecordKinds.Annotations, () =>
        {
            var merged = range;
            foreach (var annotation in database.Query(AnnotationsOfUnit, ReadAnnotation, ("$pack", packID), ("$unit", unitID)).Where(item => item.Anchor == anchor && item.Note is null && !item.Range.Intersect(range).IsEmpty))
            {
                if (note is null) merged = merged.Union(annotation.Range);
                database.Execute("DELETE FROM annotations WHERE id = $id", ("$id", annotation.Id));
            }
            id = database.Query(
                "INSERT INTO annotations (pack_id, unit_id, anchor, location, length, note, quote, created_at) VALUES ($pack, $unit, $anchor, $location, $length, $note, $quote, $time) RETURNING id",
                reader => reader.GetInt64(0),
                ("$pack", packID), ("$unit", unitID), ("$anchor", anchor), ("$location", merged.Start), ("$length", merged.Length), ("$note", note), ("$quote", content.Quote(merged)), ("$time", Now))[0];
        });
        return isSaved ? id : null;
    }

    public bool UpdateNote(long annotationID, string? note) => database.Write(RecordKinds.Annotations, () =>
        database.Execute("UPDATE annotations SET note = $note WHERE id = $id", ("$id", annotationID), ("$note", note)));

    public bool DeleteAnnotation(long id) => database.Write(RecordKinds.Annotations, () => database.Execute("DELETE FROM annotations WHERE id = $id", ("$id", id)));

    // MARK: Writing

    /// <summary>The latest first.</summary>
    public IReadOnlyList<Essay> Essays() => database.Read("SELECT * FROM essays WHERE pack_id = $pack ORDER BY updated_at DESC, id", ReadEssay, ("$pack", packID));

    public Essay? Draft(string unitID) => Essays().FirstOrDefault(essay => essay.UnitID == unitID && !essay.IsSubmitted && !essay.IsMock);

    /// <summary>Adds or replaces essays.</summary>
    public bool Save(IReadOnlyCollection<Essay> essays) => essays.Count == 0 || database.Write(RecordKinds.Essays, () =>
    {
        foreach (var essay in essays)
        {
            database.Execute(
                """
                INSERT INTO essays VALUES ($id, $pack, $unit, $text, $started, $updated, $submitted, $elapsed, $mock)
                ON CONFLICT (id) DO UPDATE SET text = $text, updated_at = $updated, submitted_at = $submitted, elapsed = $elapsed
                """,
                ("$id", Text(essay.Id)), ("$pack", essay.PackID), ("$unit", essay.UnitID), ("$text", essay.Text), ("$started", essay.StartedAt.ToUnixTimeMilliseconds()),
                ("$updated", essay.UpdatedAt.ToUnixTimeMilliseconds()), ("$submitted", essay.SubmittedAt?.ToUnixTimeMilliseconds()), ("$elapsed", essay.Elapsed), ("$mock", essay.IsMock));
        }
    });

    public bool DeleteEssays(IReadOnlyCollection<Guid> ids) => ids.Count == 0 || database.Write(RecordKinds.Essays, () =>
    {
        foreach (var id in ids) database.Execute("DELETE FROM essays WHERE id = $id", ("$id", Text(id)));
    });

    // MARK: Spelling

    public IReadOnlyList<SpellingRecord> Spelling() => database.Read(
        "SELECT unit_id, item_id, attempts, mistakes, is_mastered FROM spelling WHERE pack_id = $pack ORDER BY unit_id, item_id",
        reader => new SpellingRecord(reader.GetString(0), reader.GetString(1), reader.GetInt32(2), reader.GetInt32(3), reader.GetBoolean(4)), ("$pack", packID));

    public bool RecordSpelling(string unitID, string itemID, bool isCorrect) => database.Write(RecordKinds.Spelling, () => database.Execute(
        """
        INSERT INTO spelling VALUES ($pack, $item, $unit, 1, $wrong, $correct, $time)
        ON CONFLICT (pack_id, item_id) DO UPDATE SET attempts = attempts + 1, mistakes = mistakes + $wrong, is_mastered = $correct, updated_at = $time
        """,
        ("$pack", packID), ("$item", itemID), ("$unit", unitID), ("$wrong", isCorrect ? 0 : 1), ("$correct", isCorrect), ("$time", Now)));

    /// <summary>Unit → words not yet spelled correctly.</summary>
    public IReadOnlyDictionary<string, IReadOnlySet<string>> SpellingMistakes() => Spelling().Where(record => !record.IsMastered)
        .GroupBy(record => record.UnitID, StringComparer.Ordinal).ToDictionary(group => group.Key, IReadOnlySet<string> (group) => group.Select(record => record.ItemID).ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);

    // MARK: Rows

    private void Put(Attempt attempt) => database.Execute(
        """
        INSERT INTO attempts VALUES ($id, $pack, $subject, $mock, $title, $units, $started, $updated, $submitted, $elapsed, $responses, $flagged, $correct, $total)
        ON CONFLICT (id) DO UPDATE SET updated_at = $updated, submitted_at = $submitted, elapsed = $elapsed, responses = $responses, flagged = $flagged, correct = $correct, total = $total
        """,
        ("$id", Text(attempt.Id)), ("$pack", attempt.PackID), ("$subject", attempt.Subject.ToString()), ("$mock", attempt.IsMock), ("$title", attempt.Title), ("$units", Json(attempt.UnitIDs.ToList())),
        ("$started", attempt.StartedAt.ToUnixTimeMilliseconds()), ("$updated", attempt.UpdatedAt.ToUnixTimeMilliseconds()), ("$submitted", attempt.SubmittedAt?.ToUnixTimeMilliseconds()),
        ("$elapsed", attempt.Elapsed), ("$responses", Json(attempt.Responses.ToDictionary())), ("$flagged", Json(attempt.Flagged.ToList())), ("$correct", attempt.Correct), ("$total", attempt.Total));

    private void Record(ExamUnit unit, int number, bool isCorrect, string response)
    {
        if (isCorrect)
        {
            database.Execute(
                "UPDATE mistakes SET mastered_at = $time WHERE pack_id = $pack AND unit_id = $unit AND number = $number AND mastered_at IS NULL",
                ("$pack", packID), ("$unit", unit.Id), ("$number", number), ("$time", Now));
            return;
        }
        database.Execute(
            """
            INSERT INTO mistakes (pack_id, unit_id, number, subject, wrong_count, last_wrong_at, last_response) VALUES ($pack, $unit, $number, $subject, 1, $time, $response)
            ON CONFLICT (pack_id, unit_id, number) DO UPDATE SET wrong_count = wrong_count + 1, last_wrong_at = $time, mastered_at = NULL, last_response = $response
            """,
            ("$pack", packID), ("$unit", unit.Id), ("$number", number), ("$subject", unit.Subject.ToString()), ("$time", Now), ("$response", response));
    }

    private static Attempt ReadAttempt(SqliteDataReader row) => new()
    {
        Id = Guid.Parse(row.GetString(0)),
        PackID = row.GetString(1),
        Subject = Subject(row.GetString(2)),
        IsMock = row.GetBoolean(3),
        Title = row.GetString(4),
        UnitIDs = Read<List<string>>(row.GetString(5)),
        StartedAt = Date(row, 6),
        UpdatedAt = Date(row, 7),
        SubmittedAt = row.IsDBNull(8) ? null : Date(row, 8),
        Elapsed = row.GetDouble(9),
        Responses = Read<Dictionary<int, string>>(row.GetString(10)),
        Flagged = Read<List<int>>(row.GetString(11)),
        Correct = row.GetInt32(12),
        Total = row.GetInt32(13),
    };

    private static Mistake ReadMistake(SqliteDataReader row) => new()
    {
        Id = row.GetInt64(0),
        UnitID = row.GetString(2),
        Number = row.GetInt32(3),
        Subject = Subject(row.GetString(4)),
        WrongCount = row.GetInt32(5),
        LastWrongAt = Date(row, 6),
        MasteredAt = row.IsDBNull(7) ? null : Date(row, 7),
        LastResponse = row.GetString(8),
    };

    private static Annotation ReadAnnotation(SqliteDataReader row) => new()
    {
        Id = row.GetInt64(0),
        UnitID = row.GetString(2),
        Anchor = row.GetString(3),
        Range = new TextSpan(row.GetInt32(4), row.GetInt32(5)),
        Note = row.IsDBNull(6) ? null : row.GetString(6),
        Quote = row.GetString(7),
        CreatedAt = Date(row, 8),
    };

    private static Essay ReadEssay(SqliteDataReader row) => new()
    {
        Id = Guid.Parse(row.GetString(0)),
        PackID = row.GetString(1),
        UnitID = row.GetString(2),
        Text = row.GetString(3),
        StartedAt = Date(row, 4),
        UpdatedAt = Date(row, 5),
        SubmittedAt = row.IsDBNull(6) ? null : Date(row, 6),
        Elapsed = row.GetDouble(7),
        IsMock = row.GetBoolean(8),
    };

    private static string Text(Guid id) => id.ToString("D");
    private static DateTimeOffset Date(SqliteDataReader row, int column) => DateTimeOffset.FromUnixTimeMilliseconds(row.GetInt64(column));
    private static Subject Subject(string name) => Enum.TryParse<Subject>(name, out var subject) ? subject : Model.Subject.Reading;
    private static string Json<T>(T value) => System.Text.Encoding.UTF8.GetString(CoreJson.Write(value));

    /// <summary>A record that can't be read appears empty instead of hiding all others.</summary>
    private static T Read<T>(string json) where T : class, new() => CoreJson.Read<T>(System.Text.Encoding.UTF8.GetBytes(json)) ?? new T();
}
