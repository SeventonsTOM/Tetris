using System.Security.Cryptography;
using System.Text;

namespace Tetris.Core;

internal readonly record struct ReplayStep(long ElapsedTicks, GameCommand? Command = null);
internal sealed record ReplayDocument(int Version, int RulesVersion, Guid Id, int Seed, GameMode Mode,
    DateTimeOffset CompletedAtUtc, ReplayStep[] Steps, string FinalHash);

/// <summary>完整对局的只读记录；文件读入时通过规则重演及终局校验。</summary>
public sealed class ReplayRecording
{
    public const int MaxSteps = 1_000_000;
    internal ReplayDocument Document { get; }
    public Guid Id => Document.Id;
    public int Seed => Document.Seed;
    public GameMode Mode => Document.Mode;
    public DateTimeOffset CompletedAtUtc => Document.CompletedAtUtc;
    public TimeSpan Duration { get; }
    public long Score { get; }
    public int Lines { get; }
    public int Level => Math.Min(20, 1 + Lines / 10);
    private ReplayRecording(ReplayDocument document, GameState final)
    {
        Document = document;
        Duration = TimeSpan.FromTicks(document.Steps.Sum(s => s.ElapsedTicks));
        Score = final.Score; Lines = final.Lines;
    }
    internal static ReplayRecording Create(Guid id, int seed, GameMode mode, ReplayStep[] steps, GameState final, DateTimeOffset completedAtUtc) =>
        new(new(1, 1, id, seed, mode, completedAtUtc, steps, Fingerprint(final)), final);
    internal static ReplayRecording Validate(ReplayDocument data)
    {
        if (data.Version != 1 || data.RulesVersion != 1) throw new InvalidDataException("不支持的回放或规则版本。");
        if (data.Id == Guid.Empty || !Enum.IsDefined(data.Mode) || data.CompletedAtUtc == default ||
            data.Steps is null || data.Steps.Length is 0 or > MaxSteps || data.FinalHash is null || data.FinalHash.Length != 64)
            throw new InvalidDataException("回放信息不完整。");
        var game = new GameSession(data.Seed, data.Mode); game.Start();
        foreach (var step in data.Steps)
        {
            if (game.Status == GameStatus.GameOver) throw new InvalidDataException("终局后仍有操作。");
            if (step.Command is { } command)
            {
                if (step.ElapsedTicks != 0 || !Enum.IsDefined(command) || !game.Apply(command))
                    throw new InvalidDataException("包含无效操作。");
            }
            else
            {
                if (game.Status != GameStatus.Running || step.ElapsedTicks <= 0 || step.ElapsedTicks > TimeSpan.TicksPerMillisecond * 250)
                    throw new InvalidDataException("包含无效计时。");
                game.Advance(TimeSpan.FromTicks(step.ElapsedTicks));
            }
        }
        var final = game.Snapshot();
        if (final.Status != GameStatus.GameOver || Fingerprint(final) != data.FinalHash)
            throw new InvalidDataException("回放终局校验失败。");
        return new(data, final);
    }
    private static string Fingerprint(GameState state)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write((int)state.Mode); writer.Write((int)state.Status);
            writer.Write(state.Score); writer.Write(state.Lines); writer.Write(state.RandomState);
            writer.Write((int)state.Active.Kind); writer.Write(state.Active.Rotation);
            writer.Write(state.Active.X); writer.Write(state.Active.Y); writer.Write((int)state.Next);
            writer.Write(state.Held is { } held ? (int)held : 0); writer.Write(state.HoldUsed);
            for (int y = 0; y < GameState.Height; y++)
                for (int x = 0; x < GameState.Width; x++) writer.Write(state.CellAt(x, y));
        }
        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }
}

/// <summary>只记录生效命令及核心接收的时间，暂停等待不累计。</summary>
public sealed class RecordedGame(int seed, GameMode mode)
{
    private readonly GameSession session = new(seed, mode);
    private readonly List<ReplayStep> steps = [];
    private readonly Guid id = Guid.NewGuid();
    private ReplayRecording? completed;
    private GameResult? result;
    private long elapsedTicks;
    public RecordedGame(int seed) : this(seed, GameMode.Classic) { }
    public bool RecordingAvailable { get; private set; } = true;
    public GameStatus Status => session.Status;
    public GameState Snapshot() => session.Snapshot();
    public Piece Ghost() => session.Ghost();
    public void Start() => session.Start();
    public void Apply(GameCommand command)
    {
        if (session.Apply(command)) Record(new(0, command));
    }
    public void Advance(TimeSpan elapsed)
    {
        if (Status != GameStatus.Running || elapsed <= TimeSpan.Zero) return;
        elapsed = TimeSpan.FromTicks(Math.Min(elapsed.Ticks, 250 * TimeSpan.TicksPerMillisecond));
        session.Advance(elapsed); elapsedTicks += Math.Min(elapsed.Ticks, long.MaxValue - elapsedTicks);
        Record(new(elapsed.Ticks));
    }
    private void Record(ReplayStep step)
    {
        if (!RecordingAvailable) return;
        if (steps.Count == ReplayRecording.MaxSteps) { RecordingAvailable = false; steps.Clear(); return; }
        steps.Add(step);
    }
    public ReplayRecording? CreateRecording() => Status != GameStatus.GameOver || !RecordingAvailable ? null :
        completed ??= ReplayRecording.Create(id, seed, mode, [.. steps], session.Snapshot(), CreateResult()!.CompletedAtUtc);
    public GameResult? CreateResult()
    {
        if (Status != GameStatus.GameOver) return null;
        var final = session.Snapshot();
        return result ??= new(id, mode, final.Score, final.Lines, final.Level, TimeSpan.FromTicks(elapsedTicks), DateTimeOffset.UtcNow);
    }
    public GameReplay? CreateReplay() => CreateRecording() is { } recording ? new(recording) : null;
}

/// <summary>速度只影响回放时钟，不改变原始逻辑步长。</summary>
public sealed class GameReplay
{
    public ReplayRecording Recording { get; }
    private GameSession session;
    private int nextStep;
    private long availableTicks, consumedTicks;
    private double speed = 1;
    public bool IsPaused { get; set; }
    public double Speed
    {
        get => speed;
        set
        {
            if (value is not (0.25 or 0.5 or 1 or 2 or 4 or 8)) throw new ArgumentOutOfRangeException(nameof(value));
            speed = value;
        }
    }
    public GameReplay(ReplayRecording recording)
    {
        Recording = recording ?? throw new ArgumentNullException(nameof(recording)); session = StartSession();
    }
    public bool IsComplete => nextStep == Recording.Document.Steps.Length;
    public TimeSpan Position => TimeSpan.FromTicks(Math.Min(Recording.Duration.Ticks, consumedTicks + Math.Min(availableTicks, Recording.Duration.Ticks - consumedTicks)));
    public GameState Snapshot() => session.Snapshot();
    public Piece Ghost() => session.Ghost();
    public void Restart()
    {
        session = StartSession(); nextStep = 0; availableTicks = consumedTicks = 0; IsPaused = false;
    }
    public void Advance(TimeSpan elapsed)
    {
        if (IsComplete || IsPaused || elapsed < TimeSpan.Zero) return;
        long ticks = (long)Math.Min(elapsed.Ticks * speed, Recording.Duration.Ticks);
        availableTicks = Math.Min(Recording.Duration.Ticks, availableTicks + ticks);
        int budget = 4096;
        var steps = Recording.Document.Steps;
        while (!IsComplete && budget-- > 0 && steps[nextStep].ElapsedTicks <= availableTicks)
        {
            var step = steps[nextStep++];
            availableTicks -= step.ElapsedTicks; consumedTicks += step.ElapsedTicks;
            if (step.Command is { } command) session.Apply(command);
            else session.Advance(TimeSpan.FromTicks(step.ElapsedTicks));
        }
    }
    private GameSession StartSession()
    {
        var game = new GameSession(Recording.Seed, Recording.Mode); game.Start(); return game;
    }
}
