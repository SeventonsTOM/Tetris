using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Tetris.Core;

public sealed record GameResult(Guid Id, GameMode Mode, long Score, int Lines, int Level,
    TimeSpan Duration, DateTimeOffset CompletedAtUtc)
{
    public static GameResult FromRecording(ReplayRecording recording) => new(recording.Id, recording.Mode,
        recording.Score, recording.Lines, recording.Level, recording.Duration, recording.CompletedAtUtc);
    internal bool IsValid => Id != Guid.Empty && Enum.IsDefined(Mode) && Score >= 0 && Lines >= 0 &&
        Score == 100L * Lines && Level == Math.Min(20, 1 + Lines / 10) && Duration >= TimeSpan.Zero && CompletedAtUtc != default;
}
public sealed record HistoryQuery(GameMode? Mode = GameMode.Classic, bool RecentFirst = false, int Offset = 0, int Limit = 20);
public sealed record HistoryPage(IReadOnlyList<GameResult> Items, long Total);
public interface IGameHistoryStore
{
    DataResult<bool> Save(GameResult result);
    DataResult<HistoryPage> Query(HistoryQuery query);
}

/// <summary>每次操作独立连接；参数化查询、事务写入、唯一对局ID防重复及有限锁等待。</summary>
public sealed class SqliteGameHistoryStore(string path) : IGameHistoryStore
{
    public string FilePath { get; } = Path.GetFullPath(path);
    private SqliteConnection Open()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = FilePath, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false, DefaultTimeout = 1
        }.ToString());
        try
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version";
            long version = (long)command.ExecuteScalar()!;
            if (version is not (0 or 1)) throw new InvalidDataException("不支持的数据库版本。");
            if (version == 0)
            {
                using var transaction = connection.BeginTransaction();
                command.Transaction = transaction;
                command.CommandText = """
                    CREATE TABLE IF NOT EXISTS GameResults (
                        Id TEXT PRIMARY KEY NOT NULL,
                        Mode INTEGER NOT NULL CHECK(Mode IN (0,1)),
                        Score INTEGER NOT NULL CHECK(Score >= 0),
                        Lines INTEGER NOT NULL CHECK(Lines >= 0 AND Score = 100 * Lines),
                        Level INTEGER NOT NULL CHECK(Level BETWEEN 1 AND 20),
                        DurationTicks INTEGER NOT NULL CHECK(DurationTicks >= 0),
                        CompletedAtUtc TEXT NOT NULL
                    );
                    CREATE INDEX IF NOT EXISTS IX_GameResults_Score ON GameResults(Mode, Score DESC, CompletedAtUtc DESC, Id);
                    CREATE INDEX IF NOT EXISTS IX_GameResults_Date ON GameResults(CompletedAtUtc DESC, Id);
                    PRAGMA user_version = 1;
                    """;
                command.ExecuteNonQuery(); transaction.Commit();
            }
            return connection;
        }
        catch { connection.Dispose(); throw; }
    }
    private static bool Expected(Exception ex) => ex is SqliteException or InvalidDataException or InvalidOperationException or FormatException or
        InvalidCastException or OverflowException || ReplayFileStore.Expected(ex);
    private static string Warning(Exception ex) => ex is SqliteException { SqliteErrorCode: 5 or 6 }
        ? "成绩数据库正被占用，请稍后重试；游戏仍可继续。"
        : "成绩数据库暂不可用（损坏、只读、无权限或版本不支持）。原文件已保留，修复后可重试；游戏仍可继续。";

    public DataResult<bool> Save(GameResult result)
    {
        if (!result.IsValid) return new(false, "成绩数据无效，未写入数据库。");
        try
        {
            using var connection = Open();
            using var transaction = connection.BeginTransaction();
            using var command = connection.CreateCommand(); command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO GameResults (Id, Mode, Score, Lines, Level, DurationTicks, CompletedAtUtc)
                VALUES ($id,$mode,$score,$lines,$level,$duration,$completed)
                ON CONFLICT(Id) DO NOTHING;
                """;
            command.Parameters.AddWithValue("$id", result.Id.ToString("D"));
            command.Parameters.AddWithValue("$mode", (int)result.Mode);
            command.Parameters.AddWithValue("$score", result.Score);
            command.Parameters.AddWithValue("$lines", result.Lines);
            command.Parameters.AddWithValue("$level", result.Level);
            command.Parameters.AddWithValue("$duration", result.Duration.Ticks);
            command.Parameters.AddWithValue("$completed", result.CompletedAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
            command.ExecuteNonQuery(); transaction.Commit(); return new(true);
        }
        catch (Exception ex) when (Expected(ex)) { return new(false, Warning(ex)); }
    }
    public DataResult<HistoryPage> Query(HistoryQuery query)
    {
        if (query.Offset < 0 || query.Limit is < 1 or > 100 || (query.Mode is { } mode && !Enum.IsDefined(mode)))
            return new(null, "查询条件无效。");
        try
        {
            using var connection = Open();
            using var transaction = connection.BeginTransaction(deferred: true);
            using var command = connection.CreateCommand(); command.Transaction = transaction;
            command.Parameters.AddWithValue("$mode", query.Mode is { } selected ? (object)(int)selected : DBNull.Value);
            const string filter = " WHERE ($mode IS NULL OR Mode = $mode)";
            command.CommandText = "SELECT COUNT(*) FROM GameResults" + filter;
            long total = (long)command.ExecuteScalar()!;
            string order = query.RecentFirst ? "CompletedAtUtc DESC, Id" : "Score DESC, CompletedAtUtc DESC, Id";
            command.CommandText = "SELECT Id,Mode,Score,Lines,Level,DurationTicks,CompletedAtUtc FROM GameResults" + filter + " ORDER BY " + order + " LIMIT $limit OFFSET $offset";
            command.Parameters.AddWithValue("$limit", query.Limit); command.Parameters.AddWithValue("$offset", query.Offset);
            var items = new List<GameResult>();
            using (var reader = command.ExecuteReader())
                while (reader.Read())
                {
                    var result = new GameResult(Guid.Parse(reader.GetString(0)), (GameMode)reader.GetInt32(1), reader.GetInt64(2),
                        reader.GetInt32(3), reader.GetInt32(4), TimeSpan.FromTicks(reader.GetInt64(5)),
                        DateTimeOffset.ParseExact(reader.GetString(6), "O", CultureInfo.InvariantCulture));
                    if (!result.IsValid) throw new InvalidDataException("数据库含非法成绩。");
                    items.Add(result);
                }
            transaction.Commit(); return new(new(items.AsReadOnly(), total));
        }
        catch (Exception ex) when (Expected(ex)) { return new(null, Warning(ex)); }
    }
}
