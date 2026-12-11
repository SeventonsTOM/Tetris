using Tetris.Core;

namespace Tetris.Tests;

public class ReplayTests
{
    [Fact]
    public void PracticeReplayReproducesHoldSwapsAndTheFinalBoard()
    {
        var game = new RecordedGame(42, GameMode.Practice);
        game.Start();
        var initial = game.Snapshot();
        game.Apply(GameCommand.Hold);
        Assert.Equal(initial.Active.Kind, game.Snapshot().Held);
        game.Apply(GameCommand.HardDrop);
        game.Apply(GameCommand.Hold);
        Assert.Equal(initial.Active, game.Snapshot().Active);

        for (int i = 0; i < GameState.Height && game.Status == GameStatus.Running; i++)
            game.Apply(GameCommand.HardDrop);
        var expected = game.Snapshot();
        var replay = game.CreateReplay();
        Assert.NotNull(replay);
        Assert.Equal(GameMode.Practice, replay.Snapshot().Mode);

        replay.Advance(TimeSpan.Zero);
        Assert.True(replay.IsComplete);
        var actual = replay.Snapshot();
        Assert.Equal(expected.Status, actual.Status);
        Assert.Equal(expected.Active, actual.Active);
        Assert.Equal(expected.Next, actual.Next);
        Assert.Equal(expected.Held, actual.Held);
        Assert.Equal(expected.HoldUsed, actual.HoldUsed);
        for (int y = 0; y < GameState.Height; y++)
            for (int x = 0; x < GameState.Width; x++)
                Assert.Equal(expected.CellAt(x, y), actual.CellAt(x, y));
    }

    [Fact]
    public void CompletedRoundReplaysTimedMovesAndReachesTheSameFinalBoard()
    {
        var game = new RecordedGame(42);
        game.Start();
        var initial = game.Snapshot();
        Assert.Null(game.CreateReplay());

        game.Apply(GameCommand.Left);
        game.Apply(GameCommand.TogglePause);
        game.Advance(TimeSpan.FromSeconds(5));
        game.Apply(GameCommand.TogglePause);
        for (int i = 0; i < 4; i++) game.Advance(TimeSpan.FromMilliseconds(200));
        var afterGravity = game.Snapshot();
        Assert.Equal(initial.Active.Y + 1, afterGravity.Active.Y);

        game.Advance(TimeSpan.FromMilliseconds(50));
        for (int i = 0; i < GameState.Height * 2 && game.Status == GameStatus.Running; i++)
            game.Apply(GameCommand.HardDrop);
        var expected = game.Snapshot();
        Assert.Equal(GameStatus.GameOver, expected.Status);

        var replay = game.CreateReplay();
        Assert.NotNull(replay);
        Assert.Equal(initial.Active, replay.Snapshot().Active);

        replay.Advance(TimeSpan.FromMilliseconds(799));
        Assert.Equal(initial.Active.X - 1, replay.Snapshot().Active.X);
        Assert.Equal(initial.Active.Y, replay.Snapshot().Active.Y);
        replay.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(afterGravity.Active, replay.Snapshot().Active);
        Assert.False(replay.IsComplete);

        replay.Advance(TimeSpan.FromMilliseconds(50));
        Assert.True(replay.IsComplete);
        var actual = replay.Snapshot();
        Assert.Equal(expected.Status, actual.Status);
        Assert.Equal(expected.Score, actual.Score);
        Assert.Equal(expected.Lines, actual.Lines);
        Assert.Equal(expected.Active, actual.Active);
        Assert.Equal(expected.Next, actual.Next);
        for (int y = 0; y < GameState.Height; y++)
            for (int x = 0; x < GameState.Width; x++)
                Assert.Equal(expected.CellAt(x, y), actual.CellAt(x, y));

        replay.Restart();
        Assert.False(replay.IsComplete);
        Assert.Equal(initial.Active, replay.Snapshot().Active);
    }
}
