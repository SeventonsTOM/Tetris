using System.Diagnostics;
using System.Drawing.Drawing2D;
using Tetris.Core;

namespace Tetris.WinForms;

public partial class MainForm : Form
{
    private const int DesignWidth = 1040, DesignHeight = 970;
    private static readonly Color Background = Color.FromArgb(13, 21, 35);
    private static readonly Color PanelColor = Color.FromArgb(23, 34, 52);
    private static readonly Color Muted = Color.FromArgb(150, 168, 192);
    private static readonly Color Accent = Color.FromArgb(91, 231, 193);
    private static readonly Color[] Colors = [Color.Empty, Color.FromArgb(70, 207, 232), Color.FromArgb(249, 207, 92),
        Color.FromArgb(177, 137, 248), Color.FromArgb(99, 216, 153), Color.FromArgb(248, 119, 137),
        Color.FromArgb(107, 155, 246), Color.FromArgb(250, 167, 99)];
    private readonly IHighScoreStore store;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly InputRepeater input;
    private readonly HashSet<Keys> pressed = [];
    private readonly Button primary = new(), restart = new(), retry = new(), mode = new(), replayLast = new();
    private RecordedGame session = new(Random.Shared.Next());
    private GameReplay? lastReplay;
    private GameReplay? playback;
    private GameState view;
    private long highScore;
    private long savedScore;
    private bool storageBusy = true;
    private bool loaded;
    private bool closing;
    private bool allowClose;
    private string? storageWarning;
    private double lastTick;
    private float scale = 1, offsetX, offsetY;
    private readonly Dictionary<Control, Font> scaledFonts = [];
    internal GameState CurrentSnapshot => view.Clone();

    public MainForm(IHighScoreStore store, GameArchive? archive = null)
    {
        this.store = store;
        this.archive = archive;
        input = new(command => session.Apply(command));
        view = session.Snapshot();
        Text = "俄罗斯方块 · C# 课程设计";
        ClientSize = new(DesignWidth, DesignHeight);
        MinimumSize = new(820, 790);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Background;
        ForeColor = Color.White;
        DoubleBuffered = true;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new("Microsoft YaHei UI", 10);
        AccessibleName = "12列16行俄罗斯方块";
        ConfigureButton(primary, "开始游戏", Accent, Color.FromArgb(13, 30, 33));
        ConfigureButton(restart, "重新开始  R", Color.FromArgb(40, 56, 77), Color.White);
        ConfigureButton(mode, "切换到练习模式", Color.FromArgb(40, 56, 77), Color.White);
        ConfigureButton(retry, "重试保存", Color.FromArgb(40, 56, 77), Color.White);
        ConfigureButton(replayLast, "回放上一局", Color.FromArgb(40, 56, 77), Color.White);
        replayLast.Visible = false;
        primary.Click += (_, _) => TogglePlay();
        restart.Click += (_, _) => Restart();
        mode.Click += (_, _) => SwitchMode();
        retry.Click += async (_, _) => await SaveBestAsync(true);
        replayLast.Click += (_, _) => StartReplay();
        timer.Tick += (_, _) => TickGame();
        Resize += (_, _) => { PositionControls(); Invalidate(); };
        Deactivate += (_, _) => PauseForFocusLoss();
        ResizeBegin += (_, _) => PauseForFocusLoss();
        Shown += async (_, _) =>
        {
            PositionControls();
            var result = await Task.Run(store.Load);
            highScore = Math.Max(highScore, result.Score);
            savedScore = result.Success ? result.Score : 0;
            storageWarning = result.Warning;
            storageBusy = false;
            loaded = true;
            RefreshView();
        };
        FormClosing += HandleClosing;
        InitializeFeatures();
        PositionControls();
        timer.Start();
    }

    private void ConfigureButton(Button button, string text, Color back, Color fore)
    {
        button.Text = text; button.BackColor = back; button.ForeColor = fore;
        button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderSize = 0;
        button.Cursor = Cursors.Hand; button.TabStop = true;
        button.Paint += (_, e) =>
        {
            if (button.Enabled) return;
            using var brush = new SolidBrush(button.BackColor);
            e.Graphics.FillRectangle(brush, button.ClientRectangle);
            TextRenderer.DrawText(e.Graphics, button.Text, button.Font, button.ClientRectangle, Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        };
        Controls.Add(button);
    }

    private void PositionControls()
    {
        scale = Math.Min(ClientSize.Width / (float)DesignWidth, ClientSize.Height / (float)DesignHeight);
        offsetX = (ClientSize.Width - DesignWidth * scale) / 2;
        offsetY = (ClientSize.Height - DesignHeight * scale) / 2;
        SetBounds(primary, 510, 615, 222, 48);
        SetBounds(restart, 748, 615, 222, 48);
        SetBounds(mode, 510, 674, 222, 36);
        SetBounds(replayLast, 748, 674, 222, 36);
        SetBounds(retry, 839, 718, 131, 32);
        PositionFeatures();
    }

    private void SetBounds(Control c, int x, int y, int width, int height)
    {
        c.SetBounds((int)(offsetX + x * scale), (int)(offsetY + y * scale), Math.Max(1, (int)(width * scale)), Math.Max(1, (int)(height * scale)));
        float pixels = Math.Max(10, 14 * scale);
        if (scaledFonts.TryGetValue(c, out var old) && Math.Abs(old.Size - pixels) < .1f) return;
        var font = new Font("Microsoft YaHei UI", pixels, FontStyle.Regular, GraphicsUnit.Pixel);
        c.Font = font; scaledFonts[c] = font; old?.Dispose();
    }

    private void TickGame()
    {
        double now = clock.Elapsed.TotalMilliseconds;
        double elapsed = Math.Clamp(now - lastTick, 0, 50);
        lastTick = now;
        if (playback is { } replay)
        {
            if (!replay.IsComplete)
            {
                replay.Advance(TimeSpan.FromMilliseconds(elapsed));
                RefreshView();
            }
            return;
        }
        if (view.Status == GameStatus.Running)
        {
            input.Advance(elapsed);
            session.Advance(TimeSpan.FromMilliseconds(elapsed));
            RefreshView();
        }
    }

    private void RefreshView()
    {
        bool wasFinished = view.Status == GameStatus.GameOver;
        view = playback?.Snapshot() ?? session.Snapshot();
        if (playback is null)
        {
            if (view.Mode == GameMode.Classic) highScore = Math.Max(highScore, view.Score);
            if (view.Status == GameStatus.GameOver)
            {
                if (!wasFinished)
                {
                    lastReplay = session.CreateReplay();
                    if (lastReplay is { } recorded && archive is not null)
                        QueueArchive(() => archive.Save(recorded.Recording));
                    else if (archive is not null && session.CreateResult() is { } result)
                        QueueArchive(() => archive.SaveResult(result));
                    if (!session.RecordingAvailable) featureNotice = "本局录制达到容量上限，未生成回放；基础游戏仍可继续。";
                }
                ClearInput();
            }
            if (loaded && highScore > savedScore && !storageBusy && storageWarning is null) _ = SaveBestAsync(false);
        }
        primary.Text = playback is not null ? "退出回放  Esc" : view.Status switch
        {
            GameStatus.Ready => "开始游戏  Enter",
            GameStatus.Running => "暂停游戏  P",
            GameStatus.Paused => "继续游戏  P",
            _ => "再来一局  Enter"
        };
        restart.Enabled = playback is null;
        mode.Visible = playback is null && view.Status is (GameStatus.Ready or GameStatus.GameOver);
        mode.Text = view.Mode == GameMode.Classic ? "切换到练习模式" : "切换到经典模式";
        replayLast.Visible = playback is null && lastReplay is not null && view.Status == GameStatus.GameOver;
        retry.Visible = storageWarning is not null;
        retry.Enabled = !storageBusy;
        AccessibleDescription = $"{ModeText()}，分数 {view.HexScore}（十进制 {view.Score}），等级 {view.Level}，消行 {view.Lines}，状态 {StatusText()}";
        RefreshFeatures();
        Invalidate();
    }

    private async Task SaveBestAsync(bool force)
    {
        if (storageBusy || !loaded || (!force && highScore <= savedScore)) return;
        storageBusy = true;
        retry.Enabled = false;
        long requested = highScore;
        var result = await Task.Run(() => store.Save(requested));
        highScore = Math.Max(highScore, result.Score);
        if (result.Success) savedScore = result.Score;
        storageWarning = result.Warning;
        storageBusy = false;
        if (!IsDisposed) RefreshView();
    }

    private async void HandleClosing(object? sender, FormClosingEventArgs e)
    {
        if (allowClose) return;
        e.Cancel = true;
        if (closing) return;
        closing = true;
        PauseForFocusLoss();
        // 等待已有写入，随后补存最新分数；IO 在后台，窗口仍能响应重绘。
        while (storageBusy) await Task.Delay(25);
        await SaveBestAsync(storageWarning is not null);
        await archiveWork;
        await fileWork;
        allowClose = true;
        Close();
    }

    private void TogglePlay()
    {
        if (playback is not null)
        {
            ExitReplay();
            return;
        }
        if (view.Status == GameStatus.GameOver) session = new(Random.Shared.Next(), view.Mode);
        if (session.Status == GameStatus.Ready) session.Start();
        else session.Apply(GameCommand.TogglePause);
        ClearInput(); lastTick = clock.Elapsed.TotalMilliseconds;
        RefreshView();
    }

    private void StartReplay()
    {
        if (playback is not null || lastReplay is not { } replay || view.Status != GameStatus.GameOver) return;
        replay.Restart();
        playback = replay;
        playback.Speed = new[] { .25, .5, 1, 2, 4, 8 }[replaySpeed.SelectedIndex];
        ClearInput();
        lastTick = clock.Elapsed.TotalMilliseconds;
        RefreshView();
    }

    private void ExitReplay()
    {
        playback = null;
        view = session.Snapshot();
        ClearInput();
        RefreshView();
    }

    private void Restart()
    {
        if (playback is not null) return;
        if (view.Status is GameStatus.Running or GameStatus.Paused)
        {
            PauseForFocusLoss();
            if (MessageBox.Show(this, "放弃当前这一局并重新开始？", "重新开始", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        }
        session = new(Random.Shared.Next(), view.Mode); session.Start();
        ClearInput(); RefreshView();
    }

    private void SwitchMode()
    {
        if (playback is not null || view.Status is not (GameStatus.Ready or GameStatus.GameOver)) return;
        var nextMode = view.Mode == GameMode.Classic ? GameMode.Practice : GameMode.Classic;
        session = new(Random.Shared.Next(), nextMode);
        ClearInput();
        RefreshView();
    }

    private void ClearInput() { input.Clear(); pressed.Clear(); }
    private void PauseForFocusLoss()
    {
        if (playback is null && view.Status == GameStatus.Running) session.Apply(GameCommand.TogglePause);
        if (playback is not null && !playback.IsComplete) playback.IsPaused = true;
        ClearInput(); RefreshView();
    }

    private static GameCommand? MapKey(Keys key) => key switch
    {
        Keys.Left or Keys.A => GameCommand.Left,
        Keys.Right or Keys.D => GameCommand.Right,
        Keys.Down or Keys.S => GameCommand.SoftDrop,
        Keys.Up or Keys.X => GameCommand.RotateClockwise,
        Keys.Z => GameCommand.RotateCounterclockwise,
        Keys.Space => GameCommand.HardDrop,
        Keys.C => GameCommand.Hold,
        _ => null
    };

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        Keys key = keyData & Keys.KeyCode;
        if ((keyData & Keys.Modifiers) != Keys.None) return base.ProcessCmdKey(ref msg, keyData);
        if (closing || fileBusy)
            return MapKey(key) is not null || key is Keys.P or Keys.Escape or Keys.Enter or Keys.R || base.ProcessCmdKey(ref msg, keyData);
        if (playback is not null)
        {
            if (key == Keys.Escape)
            {
                ExitReplay();
                pressed.Add(key);
                return true;
            }
            if (key is Keys.P or Keys.Space)
            {
                if (pressed.Add(key)) ToggleReplayPause();
                return true;
            }
            if (MapKey(key) is not null || key is Keys.P or Keys.Enter or Keys.R) return true;
        }
        if (MapKey(key) is { } command)
        {
            if (pressed.Add(key) && view.Status == GameStatus.Running)
            {
                input.Press(command);
                RefreshView();
            }
            return true;
        }
        if (key is Keys.P or Keys.Escape or Keys.Enter or Keys.R)
        {
            if (pressed.Add(key))
            {
                if (key == Keys.R) Restart();
                else if (key != Keys.Enter || view.Status is GameStatus.Ready or GameStatus.GameOver) TogglePlay();
                // 清理输入后保留本键，避免操作系统连发反复切换暂停。
                pressed.Add(key);
            }
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        pressed.Remove(e.KeyCode);
        if (MapKey(e.KeyCode) is { } command)
        {
            if (playback is null && view.Status == GameStatus.Running && !pressed.Any(k => MapKey(k) == command))
            {
                input.Release(command);
                RefreshView();
            }
            e.Handled = true;
        }
        base.OnKeyUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.TranslateTransform(offsetX, offsetY); g.ScaleTransform(scale, scale);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        TextAt(g, "BLOCK / 俄罗斯方块", 46, 34, 30, Color.White, true);
        TextAt(g, ModeText(), 48, 84, 12, Muted);
        Fill(g, PanelColor, 842, 43, 128, 32);
        TextAt(g, "12 列 × 16 行", 854, 49, 11, Accent);
        TextAt(g, "游戏区域", 48, 125, 11, Muted);
        TextAt(g, StatusText(), 302, 125, 11, Accent);
        DrawBoard(g);
        Fill(g, PanelColor, 510, 128, 460, 138);
        TextAt(g, "本局得分 / HEX", 532, 146, 11, Muted);
        TextAt(g, view.HexScore, 530, 172, 30, Accent, true);
        using (var divider = new Pen(Color.FromArgb(45, 61, 81)))
            g.DrawLine(divider, 712, 146, 712, 228);
        TextAt(g, "十进制 / DEC", 736, 146, 11, Muted);
        TextAt(g, view.Score.ToString(), 734, 172, 30, Color.White, true);
        string best = view.Mode == GameMode.Classic ? $"历史最高  0x{highScore:X}（{highScore}）" : "练习成绩不计入经典高分";
        TextAt(g, best, 534, 235, 11, Muted);
        Fill(g, PanelColor, 510, 280, 222, 92);
        Fill(g, PanelColor, 748, 280, 222, 92);
        TextAt(g, "等级 LEVEL", 532, 293, 11, Muted);
        TextAt(g, view.Level.ToString("D2"), 530, 317, 25, Color.White, true);
        TextAt(g, "已消行 LINES", 770, 293, 11, Muted);
        TextAt(g, view.Lines.ToString("D2"), 768, 317, 25, Color.White, true);
        DrawPreviews(g);
        TextAt(g, "← → / A D    移动       ↑ / X    顺时针旋转", 514, 516, 11, Color.FromArgb(210, 220, 235));
        TextAt(g, "↓ / S    加速下落       Z    逆时针旋转", 514, 545, 11, Color.FromArgb(210, 220, 235));
        TextAt(g, playback is null ? "Space    直接落地       P / Esc    暂停或继续" : "P / Space    暂停回放       Esc    退出回放", 514, 574, 11, Color.FromArgb(210, 220, 235));
        TextAt(g, "每消一行获得 100 分。", 48, 690, 11, Muted);
        if (view.Mode == GameMode.Practice && playback is null && !replayLast.Visible)
            TextAt(g, "C  暂存或交换方块", 750, 684, 11, Accent);
        using var line = new Pen(Color.FromArgb(45, 61, 81));
        g.DrawLine(line, 48, 882, 970, 882);
        string status = !loaded ? "正在读取本地高分…" : storageBusy ? "正在保存高分…" : storageWarning ?? "本地 XML 存档已就绪 · 切换窗口时自动暂停";
        TextAt(g, status, 48, 900, 10, storageWarning is null ? Muted : Color.FromArgb(249, 207, 92), false, 778);
        DrawFeatureStatus(g);
    }

    private string ModeText() => view.Mode == GameMode.Classic ? "经典模式" : "练习模式 · 七袋随机";

    private void DrawPreviews(Graphics g)
    {
        bool practice = view.Mode == GameMode.Practice;
        Fill(g, PanelColor, 510, 386, practice ? 222 : 460, 110);
        TextAt(g, "下一个 NEXT", 532, 399, 11, Muted);
        DrawPreview(g, view.Next, practice ? 585 : 756, 424);
        TextAt(g, $"下落间隔 {view.DropIntervalMs:0} ms", 532, 470, 10, Muted);
        if (!practice) return;

        Fill(g, PanelColor, 748, 386, 222, 110);
        TextAt(g, "暂存 HOLD", 770, 399, 11, Muted);
        if (view.Held is { } held) DrawPreview(g, held, 822, 424);
        else TextAt(g, "空", 849, 432, 12, Muted);
        if (view.HoldUsed) TextAt(g, "落地后可再次暂存", 770, 470, 10, Muted);
    }

    private static void DrawPreview(Graphics g, Tetromino kind, int x, int y)
    {
        const int size = 20;
        foreach (var cell in new Piece(kind, 0, 0, 0).Cells())
            Block(g, x + cell.X * size, y + cell.Y * size, size, (int)kind);
    }

    private string StatusText() => playback is { } replay ? (replay.IsComplete ? "回放结束" : replay.IsPaused ? "回放已暂停" : "正在回放") : view.Status switch
    {
        GameStatus.Ready => "准备开始",
        GameStatus.Running => "游戏中",
        GameStatus.Paused => "已暂停",
        _ => "本局结束"
    };

    private void DrawBoard(Graphics g)
    {
        const int left = 48, top = 158, cell = 32;
        Fill(g, Color.FromArgb(9, 16, 28), left, top, cell * GameState.Width, cell * GameState.Height);
        using var grid = new Pen(Color.FromArgb(25, 39, 58));
        for (int x = 0; x <= GameState.Width; x++) g.DrawLine(grid, left + x * cell, top, left + x * cell, top + cell * GameState.Height);
        for (int y = 0; y <= GameState.Height; y++) g.DrawLine(grid, left, top + y * cell, left + cell * GameState.Width, top + y * cell);
        for (int y = 0; y < GameState.Height; y++)
            for (int x = 0; x < GameState.Width; x++)
                if (view.CellAt(x, y) != 0) Block(g, left + x * cell, top + y * cell, cell, view.CellAt(x, y));
        if (view.Status is GameStatus.Running or GameStatus.Paused)
        {
            var ghost = playback?.Ghost() ?? session.Ghost();
            using var pen = new Pen(Color.FromArgb(95, Colors[(int)view.Active.Kind]), 2);
            foreach (var c in ghost.Cells())
                g.DrawRectangle(pen, left + c.X * cell + 4, top + c.Y * cell + 4, cell - 8, cell - 8);
            foreach (var c in view.Active.Cells()) Block(g, left + c.X * cell, top + c.Y * cell, cell, (int)view.Active.Kind);
        }
        if (playback is null && view.Status != GameStatus.Running)
        {
            Fill(g, Color.FromArgb(205, 9, 16, 28), left, top, 384, 512);
            string title = view.Status switch { GameStatus.Ready => "准备好了吗？", GameStatus.Paused => "游戏已暂停", _ => "本局结束" };
            TextAt(g, title, left + 57, top + 187, 25, Color.White, true);
            string hint = view.Status == GameStatus.Paused ? "按 P 或点击继续游戏" : "按 Enter 或点击右侧按钮开始";
            TextAt(g, hint, left + 58, top + 244, 12, Accent);
            TextAt(g, "12 × 16 / 七种方块 / 无尽挑战", left + 58, top + 292, 10, Muted);
        }
    }

    private static void Block(Graphics g, float x, float y, float size, int kind)
    {
        Fill(g, Colors[kind], x + 2, y + 2, size - 4, size - 4);
        Fill(g, Color.FromArgb(65, Color.White), x + 4, y + 3, size - 8, 3);
    }

    private static void Fill(Graphics g, Color color, float x, float y, float w, float h)
    {
        using var brush = new SolidBrush(color); g.FillRectangle(brush, x, y, w, h);
    }

    private static void TextAt(Graphics g, string text, float x, float y, float size, Color color, bool bold = false, float width = 950)
    {
        // 棋盘使用设计像素坐标；避免 Point 字体再按系统 DPI 放大一次。
        using var font = new Font("Microsoft YaHei UI", size * 96f / 72f, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color);
        using var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        g.DrawString(text, font, brush, new RectangleF(x, y, width, size * 2.2f), format);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            featureTips.Dispose();
            foreach (var font in scaledFonts.Values) font.Dispose();
            scaledFonts.Clear();
        }
        base.Dispose(disposing);
    }
}
