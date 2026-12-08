using Tetris.Core;

namespace Tetris.Tests;

public class GameTests
{
    private static GameState Running(Piece? piece = null)
    {
        var state = new GameState(42) { Status = GameStatus.Running };
        if (piece.HasValue) state.Active = piece.Value;
        return state;
    }

    [Fact]
    public void BoardIsExactly12By16AndStartsEmpty()
    {
        Assert.Equal(12, GameState.Width); Assert.Equal(16, GameState.Height);
        var state = new GameState();
        for (int y = 0; y < 16; y++) for (int x = 0; x < 12; x++) Assert.Equal(0, state.CellAt(x, y));
        Assert.Equal(GameStatus.Ready, state.Status);
    }

    [Fact]
    public void CollisionRejectsWallsFloorAndOccupiedCells()
    {
        var state = Running(); state.SetCell(5, 5, 2);
        var game = new GameSession(state);
        Assert.False(game.Fits(new(Tetromino.O, 0, -2, 0)));
        Assert.False(game.Fits(new(Tetromino.O, 0, 10, 0)));
        Assert.False(game.Fits(new(Tetromino.O, 0, 0, 15)));
        Assert.False(game.Fits(new(Tetromino.O, 0, 4, 4)));
        Assert.True(game.Fits(new(Tetromino.O, 0, 0, 0)));
    }

    [Theory]
    [InlineData(Tetromino.I)] [InlineData(Tetromino.O)] [InlineData(Tetromino.T)]
    [InlineData(Tetromino.S)] [InlineData(Tetromino.Z)] [InlineData(Tetromino.J)] [InlineData(Tetromino.L)]
    public void FourRotationsRestoreOriginalCells(Tetromino kind)
    {
        var game = new GameSession(Running(new(kind, 0, 4, 4)));
        var original = game.Snapshot().Active.Cells();
        for (int i = 0; i < 4; i++) Assert.True(game.Apply(GameCommand.RotateClockwise));
        Assert.Equal(original, game.Snapshot().Active.Cells());
    }

    [Fact]
    public void RotationKicksAwayFromRightWall()
    {
        var game = new GameSession(Running(new(Tetromino.I, 1, 9, 4)));
        Assert.True(game.Apply(GameCommand.RotateClockwise));
        Assert.True(game.Fits(game.Snapshot().Active));
        Assert.True(game.Snapshot().Active.X < 9);
    }

    [Fact]
    public void FailedRotationLeavesStateUnchanged()
    {
        var state = Running(new(Tetromino.T, 0, 4, 5));
        for (int y = 0; y < 16; y++) for (int x = 0; x < 12; x++) state.SetCell(x, y, 1);
        foreach (var c in state.Active.Cells()) state.SetCell(c.X, c.Y, 0);
        var game = new GameSession(state);
        Assert.False(game.Apply(GameCommand.RotateClockwise));
        Assert.Equal(state.Active, game.Snapshot().Active);
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    public void ClearsConsecutiveRowsAndAwardsExactly100PerRow(int rows)
    {
        var state = Running(new(Tetromino.I, 1, 3, 0)); // 竖直 I 位于第5列。
        for (int y = 16 - rows; y < 16; y++)
            for (int x = 0; x < 12; x++) if (x != 5) state.SetCell(x, y, 2);
        var game = new GameSession(state);
        game.Apply(GameCommand.HardDrop);
        var result = game.Snapshot();
        Assert.Equal(rows, result.Lines);
        Assert.Equal(100L * rows, result.Score);
        Assert.Equal($"0x{100 * rows:X}", result.HexScore);
        for (int x = 0; x < 12; x++) Assert.Equal(0, result.CellAt(x, 0));
    }

    [Fact]
    public void RowCompactionPreservesCellsAboveClearedRows()
    {
        var state = Running(new(Tetromino.I, 1, 3, 0));
        for (int x = 0; x < 12; x++) if (x != 5) state.SetCell(x, 15, 1);
        state.SetCell(0, 14, 7);
        var game = new GameSession(state); game.Apply(GameCommand.HardDrop);
        Assert.Equal(7, game.Snapshot().CellAt(0, 15));
        Assert.Equal(0, game.Snapshot().CellAt(0, 14));
    }

    [Fact]
    public void NonAdjacentFullRowsAreBothRemoved()
    {
        var state = Running(new(Tetromino.O, 0, 3, 0));
        for (int x = 0; x < 12; x++) { state.SetCell(x, 15, 1); state.SetCell(x, 13, 1); }
        state.SetCell(0, 14, 7);
        var game = new GameSession(state); game.Apply(GameCommand.HardDrop);
        Assert.Equal(2, game.Snapshot().Lines);
        Assert.Equal(7, game.Snapshot().CellAt(0, 15));
    }

    [Fact]
    public void LevelIncreasesAtTenLinesAndSpeedsUp()
    {
        var state = Running(new(Tetromino.I, 1, 3, 0)); state.Lines = 9; state.Score = 900;
        for (int x = 0; x < 12; x++) if (x != 5) state.SetCell(x, 15, 1);
        var game = new GameSession(state); game.Apply(GameCommand.HardDrop);
        Assert.Equal(2, game.Snapshot().Level);
        Assert.Equal(760, game.Snapshot().DropIntervalMs);
        Assert.Equal(1000, game.Snapshot().Score);
    }

    [Fact]
    public void HardAndSoftDropNeverGiveExtraPoints()
    {
        var game = new GameSession(Running());
        game.Apply(GameCommand.SoftDrop); game.Apply(GameCommand.HardDrop);
        Assert.Equal(0, game.Snapshot().Score);
    }

    [Fact]
    public void GravityMovesOnlyAfterInterval()
    {
        var game = new GameSession(Running()); int y = game.Snapshot().Active.Y;
        for (int i = 0; i < 3; i++) game.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Equal(y, game.Snapshot().Active.Y);
        game.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Equal(y + 1, game.Snapshot().Active.Y);
    }

    [Fact]
    public void PauseFreezesInputAndTime()
    {
        var game = new GameSession(Running()); game.Apply(GameCommand.TogglePause);
        var before = game.Snapshot();
        Assert.False(game.Apply(GameCommand.HardDrop));
        for (int i = 0; i < 20; i++) game.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(before.Active, game.Snapshot().Active);
        game.Apply(GameCommand.TogglePause);
        Assert.Equal(GameStatus.Running, game.Snapshot().Status);
    }

    [Fact]
    public void SpawnCollisionEndsGameAndFurtherInputIsIgnored()
    {
        var state = Running(new(Tetromino.O, 0, 0, 12)); state.Next = Tetromino.O;
        state.SetCell(5, 0, 1);
        var game = new GameSession(state); game.Apply(GameCommand.HardDrop);
        Assert.Equal(GameStatus.GameOver, game.Snapshot().Status);
        Assert.False(game.Apply(GameCommand.Left)); Assert.False(game.Apply(GameCommand.TogglePause));
    }

    [Fact]
    public void SnapshotDeepCopiesBoardAndFutureRandomSequence()
    {
        var original = new GameSession(Running()); var snapshot = original.Snapshot();
        var copy = new GameSession(snapshot);
        snapshot.SetCell(0, 15, 7);
        Assert.Equal(0, original.Snapshot().CellAt(0, 15));
        Assert.Equal(0, copy.Snapshot().CellAt(0, 15));
        for (int i = 0; i < 5; i++)
        {
            original.Apply(GameCommand.HardDrop); copy.Apply(GameCommand.HardDrop);
            Assert.Equal(original.Snapshot().Active, copy.Snapshot().Active);
            Assert.Equal(original.Snapshot().Next, copy.Snapshot().Next);
        }
        copy.Snapshot().SetCell(0, 0, 7);
        Assert.Equal(0, original.Snapshot().CellAt(0, 0));
    }

    [Fact]
    public void GhostStopsOnFloorWithoutChangingActivePiece()
    {
        var game = new GameSession(Running(new(Tetromino.O, 0, 4, 0)));
        Assert.Equal(14, game.Ghost().Y);
        Assert.Equal(0, game.Snapshot().Active.Y);
    }

    [Fact]
    public void InvalidCommandsAndNegativeTimeHaveNoEffect()
    {
        var game = new GameSession(Running()); var before = game.Snapshot();
        Assert.False(game.Apply((GameCommand)999));
        game.Advance(TimeSpan.FromDays(-1));
        Assert.Equal(before.Active, game.Snapshot().Active);
    }

    [Fact]
    public void LongStallDoesNotDropManyRowsAtOnce()
    {
        var game = new GameSession(Running());
        game.Advance(TimeSpan.FromDays(1));
        Assert.Equal(0, game.Snapshot().Active.Y);
    }

    [Fact]
    public void SimultaneousLeftRightCancelAndClearRemovesHeldKeys()
    {
        var input = new InputRepeater(); var commands = new List<GameCommand>();
        Assert.True(input.Press(GameCommand.Left)); Assert.False(input.Press(GameCommand.Left));
        input.Press(GameCommand.Right);
        for (int i = 0; i < 100; i++) input.Advance(16, commands.Add);
        Assert.Empty(commands);
        input.Release(GameCommand.Right); input.Advance(16, commands.Add);
        Assert.Equal([GameCommand.Left], commands);
        input.Clear(); input.Advance(500, commands.Add);
        Assert.Single(commands);
    }

    [Fact]
    public void InputRepeatIsRateLimitedAndRejectsNonFiniteTime()
    {
        var input = new InputRepeater(); var commands = new List<GameCommand>();
        input.Press(GameCommand.Left);
        for (int i = 0; i < 60; i++) input.Advance(16, commands.Add);
        Assert.InRange(commands.Count, 12, 18);
        int count = commands.Count;
        input.Advance(double.NaN, commands.Add); input.Advance(double.PositiveInfinity, commands.Add);
        Assert.Equal(count, commands.Count);
    }

    [Fact]
    public void RapidRandomInputsMaintainBoardAndCollisionInvariants()
    {
        var random = new Random(79); var game = new GameSession(123); game.Start();
        for (int i = 0; i < 50_000; i++)
        {
            game.Apply((GameCommand)random.Next(0, 7));
            game.Advance(TimeSpan.FromMilliseconds(random.Next(0, 100)));
            var state = game.Snapshot();
            if (state.Status == GameStatus.GameOver) { game = new GameSession(i); game.Start(); continue; }
            Assert.True(game.Fits(state.Active));
            Assert.Equal(0, state.Score % 100);
            for (int y = 0; y < 16; y++) for (int x = 0; x < 12; x++) Assert.InRange(state.CellAt(x, y), (byte)0, (byte)7);
        }
    }
}
