using System.Diagnostics;
using Tetris.Core;
using Tetris.WinForms;

namespace Tetris.UiChecks;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        string output = Path.GetFullPath(args.Length == 1 ? args[0] : "artifacts/ui-checks");
        Directory.CreateDirectory(output);
        using var form = new CheckForm(new MemoryStore());
        form.Show(); Pump();
        Check(form.CurrentSnapshot.Status == GameStatus.Ready, "initial ready");
        Capture(form, Path.Combine(output, "ready.png"));
        form.Down(Keys.Enter); form.Down(Keys.Enter);
        Check(form.CurrentSnapshot.Status == GameStatus.Running, "Enter starts once");
        form.Up(Keys.Enter);
        form.Down(Keys.C); form.Up(Keys.C);
        Check(form.CurrentSnapshot.Held is null, "classic mode ignores C");
        var initial = form.CurrentSnapshot.Active;
        form.Down(Keys.Left); form.Up(Keys.Left);
        Check(form.CurrentSnapshot.Active.X == initial.X - 1, "quick left tap moves one cell");
        form.Down(Keys.Right); form.Up(Keys.Right);
        Check(form.CurrentSnapshot.Active.X == initial.X, "quick right tap moves one cell");
        form.Down(Keys.Down); form.Up(Keys.Down);
        Check(form.CurrentSnapshot.Active.Y == initial.Y + 1, "quick down tap moves one cell");
        form.Down(Keys.X); var rotated = form.CurrentSnapshot.Active;
        form.Down(Keys.X); form.Down(Keys.X);
        Check(form.CurrentSnapshot.Active == rotated, "held rotation fires once"); form.Up(Keys.X);
        form.Down(Keys.P); form.Down(Keys.P); form.Down(Keys.P);
        Check(form.CurrentSnapshot.Status == GameStatus.Paused, "held P remains paused"); form.Up(Keys.P);
        form.Down(Keys.P); form.Up(Keys.P);
        Check(form.CurrentSnapshot.Status == GameStatus.Running, "P release and press resumes");
        form.LoseFocusForCheck();
        Check(form.CurrentSnapshot.Status == GameStatus.Paused, "focus loss pauses");
        form.Down(Keys.P); form.Up(Keys.P);
        form.Down(Keys.Space); form.Up(Keys.Space);
        Capture(form, Path.Combine(output, "running.png"));
        form.LoseFocusForCheck();
        form.ClientSize = new(804, 621); Pump();
        Capture(form, Path.Combine(output, "small.png"));
        form.ClientSize = new(1600, 1000); Pump();
        Capture(form, Path.Combine(output, "large.png"));
        Check(form.CurrentSnapshot.Status == GameStatus.Paused, "resize keeps pause");
        form.Down(Keys.P); form.Up(Keys.P);
        for (int i = 0; i < GameState.Height && form.CurrentSnapshot.Status == GameStatus.Running; i++)
        {
            form.Down(Keys.Space); form.Up(Keys.Space);
        }
        var completed = form.CurrentSnapshot;
        Check(completed.Status == GameStatus.GameOver, "hard drops finish the round");
        var replay = form.Controls.OfType<Button>().SingleOrDefault(b => b.Visible && b.Text == "回放上一局");
        Check(replay is not null, "finished round offers replay");
        replay!.PerformClick();
        Check(form.CurrentSnapshot.Status == GameStatus.Running && form.CurrentSnapshot.Active == initial, "replay starts from the original piece");
        form.Down(Keys.Space); form.Up(Keys.Space);
        Check(form.CurrentSnapshot.Active == initial, "gameplay keys leave the replay unchanged");
        form.Down(Keys.Escape); form.Up(Keys.Escape);
        Check(form.CurrentSnapshot.Status == GameStatus.GameOver && form.CurrentSnapshot.Active == completed.Active,
            "exiting replay restores the completed game");
        replay.PerformClick();
        WaitUntil(() => form.CurrentSnapshot.Status == GameStatus.GameOver);
        Check(form.CurrentSnapshot.Active == completed.Active && form.CurrentSnapshot.Score == completed.Score,
            "replay reaches the original result");
        form.Close(); WaitUntil(() => form.IsDisposed);
        Console.WriteLine("PASS: initial state, Enter, rotation debounce, pause debounce, resume, focus loss, hard drop rendering, resize rendering, async close.");

        using var practice = new CheckForm(new MemoryStore());
        practice.Show(); Pump();
        practice.Controls.OfType<Button>().Single(b => b.Text == "切换到练习模式").PerformClick();
        Check(practice.CurrentSnapshot.Mode == GameMode.Practice, "practice mode can be selected before starting");
        Capture(practice, Path.Combine(output, "practice-ready.png"));
        practice.Down(Keys.Enter); practice.Up(Keys.Enter);
        var startingKind = practice.CurrentSnapshot.Active.Kind;
        practice.Down(Keys.C);
        Check(practice.CurrentSnapshot.Held == startingKind, "C holds the active piece");
        practice.Down(Keys.Space); practice.Up(Keys.Space);
        var afterDrop = practice.CurrentSnapshot.Active;
        practice.Down(Keys.C);
        Check(practice.CurrentSnapshot.Active == afterDrop, "holding C cannot swap the next piece after hard drop");
        practice.Up(Keys.C);
        practice.Down(Keys.C); practice.Up(Keys.C);
        Check(!practice.CurrentSnapshot.CanHold && practice.CurrentSnapshot.Active.Kind == startingKind,
            "pressing C again swaps the held piece");
        Capture(practice, Path.Combine(output, "practice-running.png"));
        for (int i = 0; i < GameState.Height && practice.CurrentSnapshot.Status == GameStatus.Running; i++)
        {
            practice.Down(Keys.Space); practice.Up(Keys.Space);
        }
        var practiceResult = practice.CurrentSnapshot;
        Check(practiceResult.Status == GameStatus.GameOver, "practice round finishes");
        var switchMode = practice.Controls.OfType<Button>().Single(b => b.Visible && b.Text == "切换到经典模式");
        var practiceReplay = practice.Controls.OfType<Button>().Single(b => b.Visible && b.Text == "回放上一局");
        Check(!switchMode.Bounds.IntersectsWith(practiceReplay.Bounds), "mode and replay controls do not overlap");
        practiceReplay.PerformClick();
        Check(practice.CurrentSnapshot.Status == GameStatus.Running && practice.CurrentSnapshot.Mode == GameMode.Practice,
            "practice replay starts in practice mode");
        WaitUntil(() => practice.CurrentSnapshot.Status == GameStatus.GameOver);
        Check(practice.CurrentSnapshot.Held == practiceResult.Held && practice.CurrentSnapshot.Next == practiceResult.Next,
            "practice replay reproduces hold and next piece");
        practice.Close(); WaitUntil(() => practice.IsDisposed);

        using var warning = new CheckForm(new MemoryStore(fail: true));
        warning.Show(); Pump();
        Check(warning.Controls.OfType<Button>().Any(b => b.Visible && b.Text == "重试保存"), "storage failure offers retry");
        warning.ClientSize = new(1040, 790);
        Capture(warning, Path.Combine(output, "storage-warning.png"));
        warning.Close(); WaitUntil(() => warning.IsDisposed);
        Console.WriteLine("PASS: storage failure is nonfatal, retry button visible, close handles failed save.");
    }

    private static void Check(bool pass, string description)
    {
        if (!pass) throw new InvalidOperationException("FAIL: " + description);
        Console.WriteLine("PASS: " + description);
    }

    private static void Pump()
    {
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < 100) { Application.DoEvents(); Thread.Sleep(1); }
    }

    private static void WaitUntil(Func<bool> condition)
    {
        var clock = Stopwatch.StartNew();
        while (!condition() && clock.ElapsedMilliseconds < 3000) { Application.DoEvents(); Thread.Sleep(1); }
        Check(condition(), "close completed within three seconds");
    }

    private static void Capture(Form form, string path)
    {
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }
}

internal sealed class CheckForm(IHighScoreStore store) : MainForm(store)
{
    protected override void OnLoad(EventArgs e)
    {
        ShowInTaskbar = false; Opacity = 0; Location = new(-32000, -32000);
        base.OnLoad(e);
    }
    public void Down(Keys key) { Message message = default; ProcessCmdKey(ref message, key); }
    public void Up(Keys key) => OnKeyUp(new KeyEventArgs(key));
    public void LoseFocusForCheck() => OnDeactivate(EventArgs.Empty);
}

internal sealed class MemoryStore(bool fail = false) : IHighScoreStore
{
    public StorageResult Load() => new(0, fail ? "存档无法读取（损坏、被占用或无权限）；本局仍可继续。" : null);
    public StorageResult Save(long score) => new(score, fail ? "高分暂未保存：文件被占用或目录不可写。解除后点击“重试保存”。" : null);
}
