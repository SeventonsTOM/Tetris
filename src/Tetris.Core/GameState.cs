namespace Tetris.Core;

public enum GameStatus { Ready, Running, Paused, GameOver }

/// <summary>不依赖界面的状态。棋盘与随机数状态均深复制，快照不会反向修改游戏。</summary>
public sealed class GameState
{
    public const int Width = 12;
    public const int Height = 16;
    private readonly byte[,] board;
    internal uint RandomState { get; set; }
    internal double GravityElapsed { get; set; }
    public Piece Active { get; internal set; }
    public Tetromino Next { get; internal set; }
    public GameStatus Status { get; internal set; } = GameStatus.Ready;
    public long Score { get; internal set; }
    public int Lines { get; internal set; }
    public int Level => Math.Min(20, 1 + Lines / 10);
    public double DropIntervalMs => Math.Max(80, 800 - (Level - 1) * 40);
    public string HexScore => $"0x{Score:X}";

    public GameState(int seed = 1)
    {
        board = new byte[Height, Width];
        RandomState = unchecked((uint)seed);
        if (RandomState == 0) RandomState = 0xA341316C;
        Active = Spawn(DrawKind());
        Next = DrawKind();
    }

    private GameState(GameState source)
    {
        board = (byte[,])source.board.Clone();
        RandomState = source.RandomState;
        GravityElapsed = source.GravityElapsed;
        Active = source.Active;
        Next = source.Next;
        Status = source.Status;
        Score = source.Score;
        Lines = source.Lines;
    }

    public byte CellAt(int x, int y)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height)
            throw new ArgumentOutOfRangeException(nameof(x), "坐标必须位于 12×16 棋盘内。");
        return board[y, x];
    }

    internal void SetCell(int x, int y, byte value) => board[y, x] = value;
    public GameState Clone() => new(this);
    internal static Piece Spawn(Tetromino kind) => new(kind, 0, (Width - 4) / 2, 0);

    // 显式存储随机状态，使克隆后的未来方块序列也保持一致。
    internal Tetromino DrawKind()
    {
        uint x = RandomState;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        RandomState = x;
        return (Tetromino)(1 + x % 7);
    }
}
