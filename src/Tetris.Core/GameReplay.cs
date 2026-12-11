namespace Tetris.Core;

internal readonly record struct ReplayStep(TimeSpan Elapsed, GameCommand? Command = null);

/// <summary>记录一局实际交给核心逻辑的命令和计时，暂停期间不累计等待。</summary>
public sealed class RecordedGame(int seed, GameMode mode)
{
    private readonly GameSession session = new(seed, mode);
    private readonly List<ReplayStep> steps = [];

    public RecordedGame(int seed) : this(seed, GameMode.Classic) { }

    public GameStatus Status => session.Status;
    public GameState Snapshot() => session.Snapshot();
    public Piece Ghost() => session.Ghost();
    public void Start() => session.Start();

    public void Apply(GameCommand command)
    {
        if (session.Apply(command)) steps.Add(new(TimeSpan.Zero, command));
    }

    public void Advance(TimeSpan elapsed)
    {
        if (Status != GameStatus.Running || elapsed <= TimeSpan.Zero) return;
        session.Advance(elapsed);
        steps.Add(new(elapsed));
    }

    public GameReplay? CreateReplay() => Status == GameStatus.GameOver ? new(seed, mode, [.. steps]) : null;
}

/// <summary>用独立的游戏会话重播已结束的一局。</summary>
public sealed class GameReplay
{
    private readonly int seed;
    private readonly GameMode mode;
    private readonly ReplayStep[] steps;
    private GameSession session;
    private int nextStep;
    private long availableTicks;

    internal GameReplay(int seed, GameMode mode, ReplayStep[] steps)
    {
        this.seed = seed;
        this.mode = mode;
        this.steps = steps;
        session = StartSession();
    }

    public bool IsComplete => nextStep == steps.Length;
    public GameState Snapshot() => session.Snapshot();
    public Piece Ghost() => session.Ghost();

    public void Restart()
    {
        session = StartSession();
        nextStep = 0;
        availableTicks = 0;
    }

    public void Advance(TimeSpan elapsed)
    {
        if (IsComplete || elapsed < TimeSpan.Zero) return;
        availableTicks += Math.Min(elapsed.Ticks, long.MaxValue - availableTicks);
        while (!IsComplete && steps[nextStep].Elapsed.Ticks <= availableTicks)
        {
            var step = steps[nextStep++];
            availableTicks -= step.Elapsed.Ticks;
            if (step.Command is { } command) session.Apply(command);
            else session.Advance(step.Elapsed);
        }
    }

    private GameSession StartSession()
    {
        var game = new GameSession(seed, mode);
        game.Start();
        return game;
    }
}
