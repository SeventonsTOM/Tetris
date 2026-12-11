namespace Tetris.Core;

public enum GameCommand { Left, Right, SoftDrop, RotateClockwise, RotateCounterclockwise, HardDrop, TogglePause, Hold }

/// <summary>所有状态转换均为同步纯逻辑，不访问时钟、窗口或文件。</summary>
public sealed class GameSession
{
    private readonly GameState state;
    public GameSession(int seed) : this(new GameState(seed)) { }
    public GameSession(int seed, GameMode mode) => state = new GameState(seed, mode);
    public GameSession(GameState initial) => state = (initial ?? throw new ArgumentNullException(nameof(initial))).Clone();
    public GameStatus Status => state.Status;
    public GameState Snapshot() => state.Clone();

    public void Start()
    {
        if (state.Status == GameStatus.Ready) state.Status = GameStatus.Running;
    }

    public bool Fits(Piece piece)
    {
        Span<Cell> cells = stackalloc Cell[Piece.CellCount];
        piece.CopyCells(cells);
        foreach (var cell in cells)
            if (cell.X < 0 || cell.X >= GameState.Width || cell.Y < 0 || cell.Y >= GameState.Height ||
                state.CellAt(cell.X, cell.Y) != 0) return false;
        return true;
    }

    public bool Apply(GameCommand command)
    {
        if (command == GameCommand.TogglePause)
        {
            if (state.Status == GameStatus.Running) state.Status = GameStatus.Paused;
            else if (state.Status == GameStatus.Paused) state.Status = GameStatus.Running;
            else return false;
            state.GravityElapsed = 0;
            return true;
        }
        if (state.Status != GameStatus.Running) return false;
        return command switch
        {
            GameCommand.Left => TryMove(-1, 0),
            GameCommand.Right => TryMove(1, 0),
            GameCommand.SoftDrop => StepDown(),
            GameCommand.RotateClockwise => Rotate(1),
            GameCommand.RotateCounterclockwise => Rotate(-1),
            GameCommand.HardDrop => HardDrop(),
            GameCommand.Hold => Hold(),
            _ => false
        };
    }

    public void Advance(TimeSpan elapsed)
    {
        if (state.Status != GameStatus.Running || elapsed <= TimeSpan.Zero) return;
        // 卡顿后丢弃多余时间，避免窗口拖动或断点后瞬间连续落地。
        state.GravityElapsed += Math.Min(250, elapsed.TotalMilliseconds);
        if (state.GravityElapsed >= state.DropIntervalMs)
        {
            state.GravityElapsed -= state.DropIntervalMs;
            StepDown();
        }
    }

    public Piece Ghost()
    {
        var piece = state.Active;
        while (Fits(piece with { Y = piece.Y + 1 })) piece = piece with { Y = piece.Y + 1 };
        return piece;
    }

    private bool TryMove(int dx, int dy)
    {
        var candidate = state.Active with { X = state.Active.X + dx, Y = state.Active.Y + dy };
        if (!Fits(candidate)) return false;
        state.Active = candidate;
        return true;
    }

    private bool Rotate(int direction)
    {
        if (state.Active.Kind == Tetromino.O) return true;
        var candidate = state.Active with { Rotation = (state.Active.Rotation + direction + 4) % 4 };
        // 简单踢墙：不宣称 SRS；失败时整个旋转回滚，不挤出棋盘或覆盖已有方块。
        Cell[] kicks = [new(0, 0), new(-1, 0), new(1, 0), new(-2, 0), new(2, 0), new(0, -1), new(0, -2)];
        foreach (var kick in kicks)
        {
            var moved = candidate with { X = candidate.X + kick.X, Y = candidate.Y + kick.Y };
            if (!Fits(moved)) continue;
            state.Active = moved;
            return true;
        }
        return false;
    }

    private bool StepDown()
    {
        if (TryMove(0, 1)) return true;
        LockAndSpawn();
        return true;
    }

    private bool HardDrop()
    {
        state.Active = Ghost();
        LockAndSpawn();
        return true;
    }

    private bool Hold()
    {
        if (!state.CanHold) return false;
        var incoming = state.Held;
        state.Held = state.Active.Kind;
        state.HoldUsed = true;
        Spawn(incoming ?? TakeNext());
        return true;
    }

    private void LockAndSpawn()
    {
        foreach (var c in state.Active.Cells()) state.SetCell(c.X, c.Y, (byte)state.Active.Kind);
        int write = GameState.Height - 1;
        int cleared = 0;
        for (int read = GameState.Height - 1; read >= 0; read--)
        {
            bool full = true;
            for (int x = 0; x < GameState.Width; x++) full &= state.CellAt(x, read) != 0;
            if (full) { cleared++; continue; }
            for (int x = 0; x < GameState.Width; x++) state.SetCell(x, write, state.CellAt(x, read));
            write--;
        }
        for (; write >= 0; write--)
            for (int x = 0; x < GameState.Width; x++) state.SetCell(x, write, 0);

        state.Lines = (int)Math.Min(int.MaxValue, (long)state.Lines + cleared);
        state.Score = Math.Min(long.MaxValue - 100L * cleared, state.Score) + 100L * cleared;
        state.HoldUsed = false;
        Spawn(TakeNext());
    }

    private Tetromino TakeNext()
    {
        var next = state.Next;
        state.Next = state.DrawKind();
        return next;
    }

    private void Spawn(Tetromino kind)
    {
        state.Active = GameState.Spawn(kind);
        state.GravityElapsed = 0;
        if (!Fits(state.Active)) state.Status = GameStatus.GameOver;
    }
}
