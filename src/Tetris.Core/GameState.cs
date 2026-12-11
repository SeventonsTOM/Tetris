namespace Tetris.Core;

public enum GameStatus { Ready, Running, Paused, GameOver }
public enum GameMode { Classic, Practice }

/// <summary>不依赖界面的状态。棋盘与随机数状态均深复制，快照不会反向修改游戏。</summary>
public sealed class GameState
{
    public const int Width = 12;
    public const int Height = 16;
    private const int KindCount = 7;
    private readonly byte[,] board;
    private readonly Tetromino[]? bag;
    private int bagIndex = KindCount;
    internal uint RandomState { get; set; }
    internal double GravityElapsed { get; set; }
    public GameMode Mode { get; }
    public Piece Active { get; internal set; }
    public Tetromino Next { get; internal set; }
    public Tetromino? Held { get; internal set; }
    public bool HoldUsed { get; internal set; }
    public bool CanHold => Mode == GameMode.Practice && Status == GameStatus.Running && !HoldUsed;
    public GameStatus Status { get; internal set; } = GameStatus.Ready;
    public long Score { get; internal set; }
    public int Lines { get; internal set; }
    public int Level => Math.Min(20, 1 + Lines / 10);
    public double DropIntervalMs => Math.Max(80, 800 - (Level - 1) * 40);
    public string HexScore => $"0x{Score:X}";

    public GameState(int seed = 1) : this(seed, GameMode.Classic) { }

    public GameState(int seed, GameMode mode)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        board = new byte[Height, Width];
        Mode = mode;
        if (mode == GameMode.Practice) bag = new Tetromino[KindCount];
        RandomState = unchecked((uint)seed);
        if (RandomState == 0) RandomState = 0xA341316C;
        Active = Spawn(DrawKind());
        Next = DrawKind();
    }

    private GameState(GameState source)
    {
        board = (byte[,])source.board.Clone();
        bag = source.bag is null ? null : (Tetromino[])source.bag.Clone();
        bagIndex = source.bagIndex;
        RandomState = source.RandomState;
        GravityElapsed = source.GravityElapsed;
        Mode = source.Mode;
        Active = source.Active;
        Next = source.Next;
        Held = source.Held;
        HoldUsed = source.HoldUsed;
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

    internal Tetromino DrawKind()
    {
        if (bag is null) return (Tetromino)(1 + NextRandom() % KindCount);
        if (bagIndex == KindCount)
        {
            for (int i = 0; i < KindCount; i++) bag[i] = (Tetromino)(i + 1);
            for (int i = KindCount - 1; i > 0; i--)
            {
                int j = (int)(NextRandom() % (uint)(i + 1));
                (bag[i], bag[j]) = (bag[j], bag[i]);
            }
            bagIndex = 0;
        }
        return bag[bagIndex++];
    }

    // 显式存储随机状态，使克隆后的未来方块序列也保持一致。
    private uint NextRandom()
    {
        uint x = RandomState;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        RandomState = x;
        return x;
    }
}
