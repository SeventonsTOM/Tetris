using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Data.Sqlite;
using Tetris.Core;

namespace Tetris.Tests;

internal static class CompletedGames
{
    public static ReplayRecording Record(GameMode mode = GameMode.Classic, int seed = 42)
    {
        var game = new RecordedGame(seed, mode); game.Start();
        game.Apply(GameCommand.Left);
        if (mode == GameMode.Practice) game.Apply(GameCommand.Hold);
        for (int i = 0; i < 4; i++) game.Advance(TimeSpan.FromMilliseconds(200));
        game.Apply(GameCommand.TogglePause); game.Advance(TimeSpan.FromDays(1)); game.Apply(GameCommand.TogglePause);
        for (int i = 0; i < 100 && game.Status == GameStatus.Running; i++) game.Apply(GameCommand.HardDrop);
        return game.CreateRecording() ?? throw new InvalidOperationException("未完成对局。");
    }
}

public sealed class ReplayFileTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "TetrisFinalReplayTests", Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(directory, "round.tetris.json");
    [Theory]
    [InlineData(GameMode.Classic)]
    [InlineData(GameMode.Practice)]
    public void FileRoundTripReplaysTheSameFinalState(GameMode mode)
    {
        var recording = CompletedGames.Record(mode);
        Assert.True(ReplayFileStore.Save(FilePath, recording).Success);
        var loaded = ReplayFileStore.Load(FilePath);
        Assert.True(loaded.Success, loaded.Warning);
        Assert.Equal(recording.Id, loaded.Value!.Id);
        Assert.Equal(mode, loaded.Value.Mode); Assert.Equal(recording.Duration, loaded.Value.Duration);
        var replay = new GameReplay(loaded.Value);
        replay.Advance(TimeSpan.MaxValue);
        Assert.True(replay.IsComplete); Assert.Equal(recording.Score, replay.Snapshot().Score);
        Assert.Equal(GameStatus.GameOver, replay.Snapshot().Status);
        Assert.Equal(recording.Document.FinalHash, loaded.Value.Document.FinalHash);
    }
    [Fact]
    public void PauseAndAllSpeedsPreserveTheFinalResult()
    {
        var recording = CompletedGames.Record();
        foreach (double speed in new[] { .25, .5, 1, 2, 4, 8 })
        {
            var replay = new GameReplay(recording) { Speed = speed, IsPaused = true };
            var initial = replay.Snapshot().Active;
            replay.Advance(TimeSpan.FromSeconds(10));
            Assert.Equal(initial, replay.Snapshot().Active); Assert.Equal(TimeSpan.Zero, replay.Position);
            replay.IsPaused = false;
            replay.Advance(TimeSpan.FromMilliseconds(400 / speed));
            Assert.Equal(TimeSpan.FromMilliseconds(400), replay.Position);
            Assert.False(replay.IsComplete);
            replay.Advance(TimeSpan.FromMilliseconds(400 / speed));
            Assert.True(replay.IsComplete); Assert.Equal(recording.Score, replay.Snapshot().Score);
            Assert.Equal(recording.Duration, replay.Position);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => new GameReplay(recording).Speed = double.NaN);
        Assert.Throws<ArgumentOutOfRangeException>(() => new GameReplay(recording).Speed = -1);
    }
    [Fact]
    public void RecordingCapacityDoesNotBreakGameplayOrLoseTheScoreResult()
    {
        var game = new RecordedGame(42); game.Start();
        for (int i = 0; i <= ReplayRecording.MaxSteps; i++) game.Advance(TimeSpan.FromTicks(1));
        Assert.False(game.RecordingAvailable);
        for (int i = 0; i < 100 && game.Status == GameStatus.Running; i++) game.Apply(GameCommand.HardDrop);
        Assert.Null(game.CreateRecording()); Assert.NotNull(game.CreateResult());
        Assert.Equal(GameStatus.GameOver, game.Status);
        Assert.Equal(TimeSpan.FromTicks(ReplayRecording.MaxSteps + 1), game.CreateResult()!.Duration);
    }
    [Theory]
    [InlineData("Version", "999")]
    [InlineData("RulesVersion", "999")]
    [InlineData("Mode", "999")]
    [InlineData("Seed", "123456")]
    [InlineData("FinalHash", "\"BAD\"")]
    [InlineData("Steps", "null")]
    [InlineData("Steps", "[]")]
    [InlineData("Steps", "[{\"ElapsedTicks\":-1}]")]
    [InlineData("Steps", "[{\"ElapsedTicks\":0,\"Command\":999}]")]
    public void InvalidOrTamperedReplayIsRejected(string property, string replacement)
    {
        ReplayFileStore.Save(FilePath, CompletedGames.Record());
        var json = JsonNode.Parse(File.ReadAllText(FilePath))!;
        json[property] = JsonNode.Parse(replacement); File.WriteAllText(FilePath, json.ToJsonString());
        Assert.False(ReplayFileStore.Load(FilePath).Success);
    }
    [Theory]
    [InlineData("")]
    [InlineData("broken")]
    [InlineData("null")]
    [InlineData("{}")]
    public void MalformedFilesFailGracefully(string json)
    {
        Directory.CreateDirectory(directory); File.WriteAllText(FilePath, json);
        Assert.False(ReplayFileStore.Load(FilePath).Success);
    }
    [Fact]
    public void MissingOversizedAndLockedFilesFailWithoutLeavingTemporaryFiles()
    {
        Assert.False(ReplayFileStore.Load(FilePath).Success);
        Directory.CreateDirectory(directory);
        using (var stream = File.Create(FilePath)) stream.SetLength(ReplayFileStore.MaxFileBytes + 1);
        Assert.False(ReplayFileStore.Load(FilePath).Success);
        var recording = CompletedGames.Record(); Assert.True(ReplayFileStore.Save(FilePath, recording).Success);
        using (var locked = new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.False(ReplayFileStore.Load(FilePath).Success);
            Assert.False(ReplayFileStore.Save(FilePath, recording).Success);
        }
        Assert.True(ReplayFileStore.Load(FilePath).Success);
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }
    [Fact]
    public void ReadonlyDestinationKeepsOriginalAndCanRetry()
    {
        var recording = CompletedGames.Record(); ReplayFileStore.Save(FilePath, recording);
        File.SetAttributes(FilePath, FileAttributes.ReadOnly);
        try { Assert.False(ReplayFileStore.Save(FilePath, CompletedGames.Record(seed: 7)).Success); }
        finally { File.SetAttributes(FilePath, FileAttributes.Normal); }
        Assert.Equal(recording.Id, ReplayFileStore.Load(FilePath).Value!.Id);
        Assert.True(ReplayFileStore.Save(FilePath, recording).Success);
    }
    [Fact]
    public void ReadonlyReplayDirectoryReportsFailureAndRecovers()
    {
        if (!OperatingSystem.IsWindows()) return;
        Directory.CreateDirectory(directory);
        var info = new DirectoryInfo(directory); var permissions = info.GetAccessControl();
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!,
            FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories, AccessControlType.Deny);
        permissions.AddAccessRule(rule); info.SetAccessControl(permissions);
        var recording = CompletedGames.Record();
        try { Assert.False(ReplayFileStore.Save(FilePath, recording).Success); }
        finally { permissions.RemoveAccessRuleSpecific(rule); info.SetAccessControl(permissions); }
        Assert.True(ReplayFileStore.Save(FilePath, recording).Success);
    }
    public void Dispose() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
}

public sealed class HistoryTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "TetrisFinalHistoryTests", Guid.NewGuid().ToString("N"));
    private string DbPath => Path.Combine(directory, "history.db");
    private SqliteGameHistoryStore Store => new(DbPath);
    private static GameResult Row(int lines, GameMode mode = GameMode.Classic, int day = 1) => new(Guid.NewGuid(), mode,
        lines * 100L, lines, Math.Min(20, 1 + lines / 10), TimeSpan.FromSeconds(30), new(2026, 12, day, 0, 0, 0, TimeSpan.Zero));
    [Fact]
    public void ScoresSurviveReopenAndRetryDoesNotDuplicateAGame()
    {
        Assert.Empty(Store.Query(new()).Value!.Items);
        var first = Row(5); Assert.True(Store.Save(first).Success); Assert.True(Store.Save(first).Success);
        Assert.True(Store.Save(Row(8)).Success);
        var page = new SqliteGameHistoryStore(DbPath).Query(new()).Value!;
        Assert.Equal(2, page.Total); Assert.Equal(800, page.Items[0].Score);
    }
    [Fact]
    public void ModeFilteringOrderingAndPagingAreConsistent()
    {
        Store.Save(Row(4, day: 1)); Store.Save(Row(4, day: 2)); Store.Save(Row(3, day: 3));
        Store.Save(Row(20, GameMode.Practice, day: 4));
        var top = Store.Query(new(Limit: 1)).Value!;
        Assert.Equal(3, top.Total); Assert.Equal(2, top.Items[0].CompletedAtUtc.Day);
        Assert.Equal(1, Store.Query(new(Offset: 1, Limit: 1)).Value!.Items[0].CompletedAtUtc.Day);
        Assert.Equal(3, Store.Query(new(RecentFirst: true)).Value!.Items[0].CompletedAtUtc.Day);
        Assert.Single(Store.Query(new(GameMode.Practice)).Value!.Items);
        Assert.Equal(4, Store.Query(new(null)).Value!.Total);
        Assert.Empty(Store.Query(new(Offset: 100)).Value!.Items);
    }
    [Fact]
    public void InvalidQueriesAndResultsAreRejected()
    {
        Assert.False(Store.Query(new(Limit: 0)).Success); Assert.False(Store.Query(new(Offset: -1)).Success);
        Assert.False(Store.Query(new((GameMode)99)).Success);
        Assert.False(Store.Save(Row(1) with { Score = -100 }).Success);
        Assert.False(Store.Save(Row(1) with { Level = 20 }).Success);
        Assert.False(Store.Save(Row(1) with { Score = 200 }).Success);
    }
    [Fact]
    public void CorruptDatabaseIsPreservedAndCanBeReplacedThenRetried()
    {
        Directory.CreateDirectory(directory); File.WriteAllText(DbPath, "damaged database");
        Assert.False(Store.Query(new()).Success); Assert.False(Store.Save(Row(1)).Success);
        Assert.Equal("damaged database", File.ReadAllText(DbPath));
        File.Move(DbPath, DbPath + ".damaged");
        Assert.True(Store.Save(Row(1)).Success);
    }
    [Fact]
    public void ExclusiveDatabaseLockTimesOutAndRecovers()
    {
        Store.Save(Row(1));
        using (var connection = new SqliteConnection($"Data Source={DbPath};Pooling=False"))
        {
            connection.Open(); using var command = connection.CreateCommand();
            command.CommandText = "BEGIN EXCLUSIVE"; command.ExecuteNonQuery();
            Assert.False(Store.Save(Row(2)).Success); Assert.False(Store.Query(new()).Success);
            command.CommandText = "ROLLBACK"; command.ExecuteNonQuery();
        }
        Assert.True(Store.Save(Row(2)).Success); Assert.Equal(2, Store.Query(new()).Value!.Total);
    }
    [Fact]
    public void ReadonlyDatabaseCannotLoseExistingScores()
    {
        Store.Save(Row(1)); File.SetAttributes(DbPath, FileAttributes.ReadOnly);
        try { Assert.False(Store.Save(Row(2)).Success); }
        finally { File.SetAttributes(DbPath, FileAttributes.Normal); }
        Assert.Equal(1, Store.Query(new()).Value!.Total); Assert.True(Store.Save(Row(2)).Success);
    }
    [Fact]
    public void UnsupportedSchemaAndInvalidDatabaseRowsFailGracefully()
    {
        Store.Save(Row(1));
        using (var connection = new SqliteConnection($"Data Source={DbPath};Pooling=False"))
        {
            connection.Open(); using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version=999"; command.ExecuteNonQuery();
            Assert.False(Store.Query(new()).Success);
            command.CommandText = "PRAGMA user_version=1; UPDATE GameResults SET CompletedAtUtc='bad'"; command.ExecuteNonQuery();
        }
        Assert.False(Store.Query(new()).Success);
    }
    [Fact]
    public void DirectoryInsteadOfDatabaseIsNonfatal()
    {
        Directory.CreateDirectory(DbPath); Assert.False(Store.Query(new()).Success); Assert.False(Store.Save(Row(1)).Success);
    }
    [Fact]
    public void DatabaseWithDamagedSchemaAndNullFieldsCannotCrashTheQuery()
    {
        Store.Save(Row(1));
        using (var connection = new SqliteConnection($"Data Source={DbPath};Pooling=False"))
        {
            connection.Open(); using var command = connection.CreateCommand();
            command.CommandText = """
                DROP TABLE GameResults;
                CREATE TABLE GameResults (Id TEXT, Mode INTEGER, Score INTEGER, Lines INTEGER, Level INTEGER, DurationTicks INTEGER, CompletedAtUtc TEXT);
                INSERT INTO GameResults VALUES (NULL,0,0,0,1,0,NULL);
                """;
            command.ExecuteNonQuery();
        }
        Assert.False(Store.Query(new()).Success);
    }
    [Fact]
    public void ReadonlyDatabaseDirectoryReportsFailureAndRecovers()
    {
        if (!OperatingSystem.IsWindows()) return;
        Directory.CreateDirectory(directory);
        var info = new DirectoryInfo(directory); var permissions = info.GetAccessControl();
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!,
            FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories, AccessControlType.Deny);
        permissions.AddAccessRule(rule); info.SetAccessControl(permissions);
        try { Assert.False(Store.Save(Row(1)).Success); Assert.False(Store.Query(new()).Success); }
        finally { permissions.RemoveAccessRuleSpecific(rule); info.SetAccessControl(permissions); }
        Assert.True(Store.Save(Row(1)).Success);
    }
    [Fact]
    public void ArchiveRecoversDatabaseFailureFromFilesAfterRestart()
    {
        Directory.CreateDirectory(directory); File.WriteAllText(DbPath, "broken");
        var recording = CompletedGames.Record(GameMode.Practice);
        var replays = Path.Combine(directory, "replays"); var archive = new GameArchive(Store, replays);
        Assert.NotNull(archive.Save(recording)); Assert.Equal(1, archive.PendingCount);
        Assert.True(File.Exists(archive.ReplayPath(recording.Id)));
        File.Move(DbPath, DbPath + ".damaged");
        var restarted = new GameArchive(Store, replays);
        Assert.Null(restarted.Recover());
        Assert.Single(Store.Query(new(GameMode.Practice)).Value!.Items);
        Assert.Null(archive.Retry()); Assert.Equal(0, archive.PendingCount);
        Assert.Equal(1, Store.Query(new(GameMode.Practice)).Value!.Total);
    }
    [Fact]
    public void ArchiveRetainsAllFailedGamesUntilReplayFolderIsWritable()
    {
        Directory.CreateDirectory(directory); string replays = Path.Combine(directory, "replays");
        File.WriteAllText(replays, "a file blocks this directory");
        var archive = new GameArchive(Store, replays);
        Assert.NotNull(archive.Save(CompletedGames.Record())); Assert.NotNull(archive.Save(CompletedGames.Record(seed: 7)));
        Assert.Equal(2, archive.PendingCount); Assert.Equal(2, Store.Query(new()).Value!.Total);
        File.Delete(replays); Assert.Null(archive.Retry()); Assert.Equal(0, archive.PendingCount);
        Assert.Equal(2, Directory.GetFiles(replays).Length);
    }
    public void Dispose() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
}
