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
        CheckFinalVersion(output);
    }

    private static void CheckFinalVersion(string output)
    {
        string directory = Path.Combine(Path.GetTempPath(), "TetrisFinalUiChecks", Guid.NewGuid().ToString("N"));
        try
        {
            var history = new SqliteGameHistoryStore(Path.Combine(directory, "history.db"));
            var archive = new GameArchive(history, Path.Combine(directory, "replays"));
            using (var recorded = new CheckForm(new MemoryStore(), archive))
            {
                recorded.Show(); Pump();
                recorded.Down(Keys.Enter); recorded.Up(Keys.Enter); Pump();
                for (int i = 0; i < 100 && recorded.CurrentSnapshot.Status == GameStatus.Running; i++)
                { recorded.Down(Keys.Space); recorded.Up(Keys.Space); }
                WaitUntil(() => recorded.PendingArchiveWork.IsCompleted);
                var page = history.Query(new()).Value!;
                Check(page.Total == 1, "completed game is archived exactly once in SQLite");
                Check(File.Exists(archive.ReplayPath(page.Items[0].Id)), "completed game writes a replay file automatically");
                Capture(recorded, Path.Combine(output, "final-finished.png"));
                recorded.Close(); WaitUntil(() => recorded.IsDisposed);
            }
            using var reopened = new CheckForm(new MemoryStore(), new GameArchive(history, archive.ReplayDirectory));
            reopened.Show(); Pump();
            var row = history.Query(new()).Value!.Items[0];
            var load = reopened.LoadReplayAsync(archive.ReplayPath(row.Id));
            WaitUntil(() => load.IsCompleted);
            Check(load.Result && reopened.CurrentReplay is not null, "new window loads saved replay after restart");
            reopened.Down(Keys.P); reopened.Down(Keys.P);
            Check(reopened.CurrentReplay!.IsPaused, "replay pause key is debounced");
            reopened.Up(Keys.P);
            var paused = reopened.CurrentSnapshot.Active; Pump();
            Check(reopened.CurrentSnapshot.Active == paused, "paused replay does not advance");
            var speed = reopened.Controls.OfType<ComboBox>().Single(); speed.SelectedIndex = 5;
            Check(reopened.CurrentReplay.Speed == 8, "replay speed selector applies eight times speed");
            Capture(reopened, Path.Combine(output, "final-replay-paused.png"));
            reopened.Down(Keys.P); reopened.Up(Keys.P);
            WaitUntil(() => reopened.CurrentReplay.IsComplete);
            Check(reopened.CurrentSnapshot.Score == row.Score, "file replay at eight times speed reaches original score");
            Check(history.Query(new()).Value!.Total == 1, "replaying does not create a second leaderboard entry");
            reopened.Down(Keys.Escape); reopened.Up(Keys.Escape);
            Check(reopened.CurrentSnapshot.Status == GameStatus.Ready, "file replay restores underlying ready session on exit");
            var broken = reopened.LoadReplayAsync(Path.Combine(directory, "missing.json"));
            WaitUntil(() => broken.IsCompleted);
            Check(!broken.Result && reopened.CurrentSnapshot.Status == GameStatus.Ready, "bad replay is nonfatal and preserves game");
            reopened.Close(); WaitUntil(() => reopened.IsDisposed);
            for (int i = 1; i <= 25; i++)
                history.Save(new(Guid.NewGuid(), GameMode.Classic, i * 100, i, 1 + i / 10,
                    TimeSpan.FromSeconds(i * 10), DateTimeOffset.UtcNow));
            using (var leaderboard = new HistoryForm(archive))
            {
                leaderboard.ShowInTaskbar = false; leaderboard.Opacity = 0; leaderboard.StartPosition = FormStartPosition.Manual;
                leaderboard.Location = new(-32000, -32000); leaderboard.Show();
                var grid = leaderboard.Controls.OfType<DataGridView>().Single();
                WaitUntil(() => grid.Rows.Count == 20);
                Check(grid.Rows[0].Cells[2].Value?.ToString() == "0x9C4", "leaderboard displays highest score in hexadecimal");
                Capture(leaderboard, Path.Combine(output, "final-leaderboard.png"));
                var bottom = leaderboard.Controls.OfType<FlowLayoutPanel>().Single(p => p.Dock == DockStyle.Bottom);
                bottom.Controls.OfType<Button>().Single(b => b.Text == "下一页").PerformClick();
                WaitUntil(() => grid.Rows.Count == 6);
                Check(grid.Rows[0].Cells[0].Value?.ToString() == "21", "leaderboard next page preserves ranking offset");
                var top = leaderboard.Controls.OfType<FlowLayoutPanel>().Single(p => p.Dock == DockStyle.Top);
                var mode = top.Controls.OfType<ComboBox>().First(); mode.SelectedIndex = 1;
                WaitUntil(() => mode.Enabled);
                Check(grid.Rows.Count == 0, "leaderboard practice filter excludes classic scores");
                leaderboard.Close();
            }
            string blocked = Path.Combine(directory, "blocked"); File.WriteAllText(blocked, "blocks data directory");
            var failedArchive = new GameArchive(new SqliteGameHistoryStore(Path.Combine(blocked, "history.db")), Path.Combine(blocked, "replays"));
            using var failed = new CheckForm(new MemoryStore(), failedArchive);
            failed.Show(); Pump(); failed.Down(Keys.Enter); failed.Up(Keys.Enter);
            for (int i = 0; i < 100 && failed.CurrentSnapshot.Status == GameStatus.Running; i++)
            { failed.Down(Keys.Space); failed.Up(Keys.Space); }
            WaitUntil(() => failed.PendingArchiveWork.IsCompleted);
            Check(failed.PendingArchives == 1, "database failure retains completed game for retry");
            var retry = failed.Controls.OfType<Button>().Single(b => b.Text == "重试成绩和回放保存");
            Check(retry.Visible && retry.Enabled, "archive failure offers an enabled retry button");
            Capture(failed, Path.Combine(output, "final-database-warning.png"));
            File.Delete(blocked); retry.PerformClick();
            WaitUntil(() => failed.PendingArchiveWork.IsCompleted);
            Check(failed.PendingArchives == 0 && failedArchive.History.Query(new()).Value!.Total == 1,
                "archive retry after repairing directory saves the pending game");
            failed.Close(); WaitUntil(() => failed.IsDisposed);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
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

internal sealed class CheckForm(IHighScoreStore store, GameArchive? archive = null) : MainForm(store, archive)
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
