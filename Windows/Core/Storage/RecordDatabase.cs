using IELTSExpert.Core.Localization;
using Microsoft.Data.Sqlite;

namespace IELTSExpert.Core.Storage;

/// <summary>
/// The file with all records, for every question pack. It is used by the thread of the interface only.
/// </summary>
/// <remarks>A database that can't be opened is never replaced, so that the user's records are not wiped.</remarks>
public sealed class RecordDatabase : IDisposable
{
    public const string FileName = "Records.sqlite";

    /// <summary>Each step brings the file from one version to the next. Never change a step that was released; add another one.</summary>
    private static readonly string[] Migrations =
    [
        """
        CREATE TABLE attempts (
            id TEXT PRIMARY KEY, pack_id TEXT NOT NULL, subject TEXT NOT NULL, is_mock INTEGER NOT NULL, title TEXT NOT NULL, unit_ids TEXT NOT NULL,
            started_at INTEGER NOT NULL, updated_at INTEGER NOT NULL, submitted_at INTEGER, elapsed REAL NOT NULL, responses TEXT NOT NULL, flagged TEXT NOT NULL,
            correct INTEGER NOT NULL, total INTEGER NOT NULL) WITHOUT ROWID;
        CREATE INDEX attempts_by_pack ON attempts (pack_id, updated_at);
        CREATE TABLE mistakes (
            id INTEGER PRIMARY KEY, pack_id TEXT NOT NULL, unit_id TEXT NOT NULL, number INTEGER NOT NULL, subject TEXT NOT NULL, wrong_count INTEGER NOT NULL,
            last_wrong_at INTEGER NOT NULL, mastered_at INTEGER, last_response TEXT NOT NULL, UNIQUE (pack_id, unit_id, number));
        CREATE TABLE annotations (
            id INTEGER PRIMARY KEY AUTOINCREMENT, pack_id TEXT NOT NULL, unit_id TEXT NOT NULL, anchor TEXT NOT NULL, location INTEGER NOT NULL, length INTEGER NOT NULL,
            note TEXT, quote TEXT NOT NULL, created_at INTEGER NOT NULL);
        CREATE INDEX annotations_by_unit ON annotations (pack_id, unit_id);
        CREATE TABLE essays (
            id TEXT PRIMARY KEY, pack_id TEXT NOT NULL, unit_id TEXT NOT NULL, text TEXT NOT NULL, started_at INTEGER NOT NULL, updated_at INTEGER NOT NULL,
            submitted_at INTEGER, elapsed REAL NOT NULL, is_mock INTEGER NOT NULL) WITHOUT ROWID;
        CREATE INDEX essays_by_pack ON essays (pack_id, updated_at);
        CREATE TABLE spelling (
            pack_id TEXT NOT NULL, item_id TEXT NOT NULL, unit_id TEXT NOT NULL, attempts INTEGER NOT NULL, mistakes INTEGER NOT NULL, is_mastered INTEGER NOT NULL,
            updated_at INTEGER NOT NULL, PRIMARY KEY (pack_id, item_id)) WITHOUT ROWID;
        """,
    ];

    private readonly SqliteConnection connection;
    private bool hasReadFailed;

    /// <param name="path">The file, which is created together with its folder; ":memory:" for tests.</param>
    public RecordDatabase(string path)
    {
        if (path != ":memory:" && Path.GetDirectoryName(path) is { Length: > 0 } directory) Directory.CreateDirectory(directory);
        // A pooled connection would keep the file open after Dispose. The timeout is the time that the window stands still when another program locks the file.
        connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false, DefaultTimeout = 1 }.ToString());
        try
        {
            connection.Open();
            // Answers are saved with every change, so writing has to be quick.
            Execute("PRAGMA journal_mode = WAL");
            Execute("PRAGMA synchronous = NORMAL");
            Migrate();
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    public event Action<RecordKinds>? Changed;

    /// <summary>Records could not be saved, for example because the disk is full. The message is in the interface language.</summary>
    public event Action<string>? WriteFailed;

    /// <summary>Records could not be read, for example because a part of the file is damaged. Reported once. The message is in the interface language.</summary>
    public event Action<string>? ReadFailed;

    public void Dispose() => connection.Dispose();

    /// <summary>Runs changes in one transaction. A failure must not interrupt an exam, so it is only reported.</summary>
    internal bool Write(RecordKinds kinds, Action changes)
    {
        try
        {
            using var transaction = connection.BeginTransaction();
            changes();
            transaction.Commit();
        }
        catch (SqliteException error)
        {
            WriteFailed?.Invoke(L.T("Can’t save your records: %@", error.Message));
            return false;
        }
        Changed?.Invoke(kinds);
        return true;
    }

    /// <summary>Reads outside of a transaction. Records that can't be read appear empty, so that the question pack stays usable.</summary>
    internal List<T> Read<T>(string sql, Func<SqliteDataReader, T> read, params ReadOnlySpan<(string Name, object? Value)> parameters)
    {
        try { return Query(sql, read, parameters); }
        catch (SqliteException error)
        {
            if (!hasReadFailed) ReadFailed?.Invoke(L.T("Can’t read your records: %@", error.Message));
            hasReadFailed = true;
            return [];
        }
    }

    internal void Execute(string sql, params ReadOnlySpan<(string Name, object? Value)> parameters)
    {
        using var command = Command(sql, parameters);
        command.ExecuteNonQuery();
    }

    internal List<T> Query<T>(string sql, Func<SqliteDataReader, T> read, params ReadOnlySpan<(string Name, object? Value)> parameters)
    {
        using var command = Command(sql, parameters);
        using var reader = command.ExecuteReader();
        var result = new List<T>();
        while (reader.Read()) result.Add(read(reader));
        return result;
    }

    private SqliteCommand Command(string sql, ReadOnlySpan<(string Name, object? Value)> parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }

    private void Migrate()
    {
        var version = (int)Query("PRAGMA user_version", reader => reader.GetInt64(0))[0];
        if (version > Migrations.Length) throw new InvalidOperationException(L.T("They were saved by a newer version of the app. Update the app first."));
        for (; version < Migrations.Length; version++)
        {
            using var transaction = connection.BeginTransaction();
            Execute(Migrations[version]);
            Execute(FormattableString.Invariant($"PRAGMA user_version = {version + 1}"));
            transaction.Commit();
        }
    }
}
