using System.Drawing;
using Tetris.Core;

namespace Tetris.WinForms;

public partial class MainForm
{
    private readonly GameArchive? archive;
    private readonly Button openReplay = new(), exportReplay = new(), historyButton = new(), retryArchive = new(),
        pauseReplay = new(), replayAgain = new();
    private readonly ComboBox replaySpeed = new();
    private readonly ToolTip featureTips = new();
    private Task archiveWork = Task.CompletedTask, fileWork = Task.CompletedTask;
    private string? archiveWarning, featureNotice;
    private int archiveOperations, pendingArchiveCount;
    private bool fileBusy;
    internal GameReplay? CurrentReplay => playback;
    internal Task PendingArchiveWork => archiveWork;
    internal int PendingArchives => pendingArchiveCount;

    private void InitializeFeatures()
    {
        foreach (var (button, title) in new[]
        {
            (openReplay, "打开回放文件"), (exportReplay, "导出回放文件"), (historyButton, "历史成绩 / 排行榜"),
            (retryArchive, "重试成绩和回放保存"), (pauseReplay, "暂停回放  P"), (replayAgain, "从头播放")
        }) ConfigureButton(button, title, Color.FromArgb(40, 56, 77), Color.White);
        replaySpeed.DropDownStyle = ComboBoxStyle.DropDownList;
        replaySpeed.AccessibleName = "回放倍速";
        replaySpeed.Items.AddRange(["0.25×", "0.5×", "1×", "2×", "4×", "8×"]);
        replaySpeed.SelectedIndex = 2;
        Controls.Add(replaySpeed);
        replaySpeed.SelectedIndexChanged += (_, _) =>
        {
            if (playback is not null) playback.Speed = new[] { .25, .5, 1, 2, 4, 8 }[replaySpeed.SelectedIndex];
            lastTick = clock.Elapsed.TotalMilliseconds;
        };
        pauseReplay.Click += (_, _) => ToggleReplayPause();
        replayAgain.Click += (_, _) =>
        {
            playback?.Restart(); lastTick = clock.Elapsed.TotalMilliseconds; ClearInput(); RefreshView();
        };
        openReplay.Click += (_, _) => fileWork = ChooseReplayAsync();
        exportReplay.Click += (_, _) => fileWork = ChooseExportAsync();
        retryArchive.Click += (_, _) =>
        {
            if (archive is not null) QueueArchive(() => archive.Retry() ?? archive.Recover());
        };
        historyButton.Click += (_, _) => ShowHistory();
        if (archive is not null) QueueArchive(archive.Recover);
        RefreshFeatures();
    }
    private void PositionFeatures()
    {
        SetBounds(openReplay, 510, 722, 222, 36); SetBounds(exportReplay, 748, 722, 222, 36);
        SetBounds(historyButton, 510, 770, 222, 36); SetBounds(retryArchive, 748, 770, 222, 36);
        SetBounds(pauseReplay, 510, 674, 145, 36); SetBounds(replaySpeed, 665, 676, 125, 34);
        SetBounds(replayAgain, 800, 674, 170, 36); SetBounds(retry, 839, 890, 131, 32);
    }
    private void RefreshFeatures()
    {
        bool replaying = playback is not null;
        primary.Enabled = restart.Enabled = !closing && !fileBusy;
        if (replaying) restart.Enabled = false;
        mode.Enabled = !closing && !fileBusy;
        pauseReplay.Visible = replayAgain.Visible = replaySpeed.Visible = replaying;
        pauseReplay.Enabled = playback is { IsComplete: false };
        pauseReplay.Text = playback is { IsPaused: true } ? "继续回放  P" : "暂停回放  P";
        openReplay.Enabled = !fileBusy && !closing;
        exportReplay.Enabled = !fileBusy && !closing && ExportRecording is not null;
        historyButton.Enabled = archive is not null && !closing;
        retryArchive.Visible = archive is not null && archiveWarning is not null;
        retryArchive.Enabled = archiveOperations == 0 && !closing;
        retryArchive.AccessibleDescription = archiveWarning;
        featureTips.SetToolTip(retryArchive, archiveWarning);
    }
    private ReplayRecording? ExportRecording => playback?.Recording ?? lastReplay?.Recording;
    private void ToggleReplayPause()
    {
        if (playback is not { IsComplete: false } replay) return;
        replay.IsPaused = !replay.IsPaused;
        lastTick = clock.Elapsed.TotalMilliseconds; RefreshView();
    }
    private void QueueArchive(Func<string?> operation)
    {
        Task previous = archiveWork;
        archiveOperations++;
        archiveWork = RunArchiveAsync(previous, operation);
    }
    private async Task RunArchiveAsync(Task previous, Func<string?> operation)
    {
        await previous;
        archiveWarning = await Task.Run(operation);
        archiveOperations--;
        pendingArchiveCount = archive!.PendingCount;
        if (!IsDisposed) { RefreshFeatures(); Invalidate(); }
    }
    private async Task ChooseReplayAsync()
    {
        PauseForFocusLoss();
        using var dialog = new OpenFileDialog
        {
            Title = "打开整局回放", Filter = "俄罗斯方块回放 (*.tetris.json)|*.tetris.json|JSON文件 (*.json)|*.json",
            CheckFileExists = true, RestoreDirectory = true
        };
        if (archive is not null && Directory.Exists(archive.ReplayDirectory)) dialog.InitialDirectory = archive.ReplayDirectory;
        if (dialog.ShowDialog(this) == DialogResult.OK) await LoadReplayAsync(dialog.FileName);
    }
    internal async Task<bool> LoadReplayAsync(string path)
    {
        if (fileBusy || closing) return false;
        PauseForFocusLoss(); fileBusy = true; featureNotice = "正在校验回放文件…"; RefreshFeatures(); Invalidate();
        var result = await Task.Run(() => ReplayFileStore.Load(path));
        fileBusy = false; featureNotice = result.Warning;
        if (result.Success && !closing)
        {
            playback = new(result.Value!);
            playback.Speed = new[] { .25, .5, 1, 2, 4, 8 }[replaySpeed.SelectedIndex];
            ClearInput(); lastTick = clock.Elapsed.TotalMilliseconds;
        }
        if (!IsDisposed) RefreshView();
        return result.Success;
    }
    private async Task ChooseExportAsync()
    {
        PauseForFocusLoss();
        if (ExportRecording is not { } recording) return;
        using var dialog = new SaveFileDialog
        {
            Title = "导出整局回放", Filter = "俄罗斯方块回放 (*.tetris.json)|*.tetris.json",
            DefaultExt = "tetris.json", AddExtension = true, RestoreDirectory = true,
            FileName = $"俄罗斯方块-{recording.CompletedAtUtc.ToLocalTime():yyyyMMdd-HHmmss}.tetris.json"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        fileBusy = true; RefreshFeatures();
        var result = await Task.Run(() => ReplayFileStore.Save(dialog.FileName, recording));
        fileBusy = false; featureNotice = result.Warning ?? "回放文件已导出。";
        if (!IsDisposed) { RefreshFeatures(); Invalidate(); }
    }
    private void ShowHistory()
    {
        if (archive is null) return;
        PauseForFocusLoss();
        using var dialog = new HistoryForm(archive);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.ReplayFile is { } path)
            fileWork = LoadReplayAsync(path);
    }
    private void DrawFeatureStatus(Graphics g)
    {
        if (playback is { } replay)
        {
            var position = replay.Position; var total = replay.Recording.Duration;
            TextAt(g, $"{StatusText()} · {replay.Speed:0.##}× · {(int)position.TotalMinutes:00}:{position.Seconds:00} / {(int)total.TotalMinutes:00}:{total.Seconds:00}", 514, 821, 11, Accent, false, 455);
            Fill(g, PanelColor, 510, 857, 460, 5);
            float ratio = total.Ticks == 0 ? (replay.IsComplete ? 1 : 0) : (float)(position.TotalSeconds / total.TotalSeconds);
            Fill(g, Accent, 510, 857, 460 * ratio, 5);
        }
        string? warning = archiveWarning is null ? null : pendingArchiveCount > 0
            ? $"有 {pendingArchiveCount} 局成绩或回放尚未保存。检查数据目录、文件占用或权限后重试；鼠标停在重试按钮上可查看原因。"
            : "部分历史数据暂不可用。原文件已保留，修复后可重试；鼠标停在重试按钮上可查看原因。";
        string text = archiveOperations > 0 ? "正在后台保存成绩和回放…" : warning ?? featureNotice ??
            "每局结束自动保存成绩与回放 · 排行榜可分别查看经典和练习成绩";
        TextAt(g, text, 48, 935, 10, archiveWarning is null ? Muted : Color.FromArgb(249, 207, 92), false, 922);
    }
}
