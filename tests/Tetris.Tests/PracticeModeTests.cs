using Tetris.Core;

namespace Tetris.Tests;

public class PracticeModeTests
{
    [Fact]
    public void EachPracticeBagContainsEveryKindExactlyOnce()
    {
        var state = new GameState(42, GameMode.Practice);
        var draws = new List<Tetromino> { state.Active.Kind, state.Next };
        while (draws.Count < 70) draws.Add(state.DrawKind());

        foreach (var bag in draws.Chunk(7))
            Assert.Equal(Enum.GetValues<Tetromino>(), bag.Order());
    }

    [Fact]
    public void PracticeSnapshotKeepsTheHoldAndFutureBagsIndependent()
    {
        var game = new GameSession(42, GameMode.Practice);
        game.Start();
        Assert.True(game.Apply(GameCommand.Hold));
        var snapshot = game.Snapshot();
        var copy = new GameSession(snapshot);
        Assert.Equal(snapshot.Held, copy.Snapshot().Held);
        Assert.False(copy.Apply(GameCommand.Hold));

        var original = snapshot.Clone();
        var expected = Enumerable.Range(0, 30).Select(_ => original.DrawKind()).ToArray();
        Assert.Equal(expected, Enumerable.Range(0, 30).Select(_ => snapshot.DrawKind()));
    }

    [Fact]
    public void FirstHoldConsumesNextAndLaterSwapDoesNot()
    {
        var initial = new GameState(42, GameMode.Practice)
        {
            Status = GameStatus.Running,
            Active = new(Tetromino.T, 1, 1, 5)
        };
        var nextAfterFirstHold = initial.Clone().DrawKind();
        var game = new GameSession(initial);

        Assert.True(game.Apply(GameCommand.Hold));
        var first = game.Snapshot();
        Assert.Equal(Tetromino.T, first.Held);
        Assert.Equal(GameState.Spawn(initial.Next), first.Active);
        Assert.Equal(nextAfterFirstHold, first.Next);
        Assert.False(game.Apply(GameCommand.Hold));

        game.Apply(GameCommand.Left);
        game.Apply(GameCommand.HardDrop);
        var afterDrop = game.Snapshot();
        Assert.True(afterDrop.CanHold);
        Assert.True(game.Apply(GameCommand.Hold));
        var swapped = game.Snapshot();
        Assert.Equal(GameState.Spawn(Tetromino.T), swapped.Active);
        Assert.Equal(afterDrop.Active.Kind, swapped.Held);
        Assert.Equal(afterDrop.Next, swapped.Next);
        Assert.Equal(afterDrop.Score, swapped.Score);
    }

    [Fact]
    public void HoldIsUnavailableInClassicAndOutsideActivePlay()
    {
        var classic = new GameSession(42);
        classic.Start();
        Assert.False(classic.Apply(GameCommand.Hold));
        Assert.Null(classic.Snapshot().Held);

        var practice = new GameSession(42, GameMode.Practice);
        Assert.False(practice.Apply(GameCommand.Hold));
        practice.Start();
        practice.Apply(GameCommand.TogglePause);
        Assert.False(practice.Apply(GameCommand.Hold));
        Assert.Null(practice.Snapshot().Held);
    }

    [Fact]
    public void HoldEndsTheGameWhenTheIncomingPieceCannotSpawn()
    {
        var initial = new GameState(42, GameMode.Practice)
        {
            Status = GameStatus.Running,
            Held = Tetromino.I,
            Active = new(Tetromino.O, 0, 0, 8)
        };
        initial.SetCell(4, 1, (byte)Tetromino.J);
        var game = new GameSession(initial);

        Assert.True(game.Apply(GameCommand.Hold));
        Assert.Equal(GameStatus.GameOver, game.Snapshot().Status);
        Assert.Equal(initial.Next, game.Snapshot().Next);
        Assert.False(game.Apply(GameCommand.Hold));
    }
}
