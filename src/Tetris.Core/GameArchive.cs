namespace Tetris.Core;

/// <summary>串行归档队列。回放文件与数据库独立保存，失败项留待重试，ID保证重试不重复计分。</summary>
public sealed class GameArchive(IGameHistoryStore history, string replayDirectory)
{
    public IGameHistoryStore History { get; } = history;
    public string ReplayDirectory { get; } = Path.GetFullPath(replayDirectory);
    private readonly Dictionary<Guid, (GameResult Result, ReplayRecording? Recording)> pending = [];
    public int PendingCount => pending.Count;
    public string ReplayPath(Guid id) => Path.Combine(ReplayDirectory, id.ToString("D") + ".tetris.json");
    public string? Save(ReplayRecording recording)
    {
        pending[recording.Id] = (GameResult.FromRecording(recording), recording);
        return Retry();
    }
    public string? SaveResult(GameResult result)
    {
        pending[result.Id] = (result, null);
        return Retry();
    }
    public string? Retry()
    {
        var warnings = new List<string>();
        foreach (var item in pending.Values.ToArray())
        {
            var file = item.Recording is { } recording ? ReplayFileStore.Save(ReplayPath(recording.Id), recording) : new DataResult<string>(null);
            var row = History.Save(item.Result);
            if (file.Success && row.Success) pending.Remove(item.Result.Id);
            else
            {
                if (file.Warning is { } a) warnings.Add(a);
                if (row.Warning is { } b) warnings.Add(b);
            }
        }
        return warnings.Count == 0 ? null : string.Join(" ", warnings.Distinct());
    }
    // 数据库故障时已保存的文件，重启后仍可补入排行榜；不删除损坏文件或数据库。
    public string? Recover()
    {
        try
        {
            var initialized = History.Query(new(Limit: 1));
            if (!initialized.Success) return initialized.Warning;
            if (!Directory.Exists(ReplayDirectory)) return null;
            bool unreadable = false;
            foreach (string path in Directory.EnumerateFiles(ReplayDirectory, "*.tetris.json"))
            {
                var result = ReplayFileStore.Load(path);
                if (!result.Success) { unreadable = true; continue; }
                var recording = result.Value!;
                var saved = History.Save(GameResult.FromRecording(recording));
                if (!saved.Success) return saved.Warning;
            }
            return Retry() ?? (unreadable ? "部分本地回放无法读取，原文件已保留；其他有效对局已恢复。" : null);
        }
        catch (Exception ex) when (ReplayFileStore.Expected(ex)) { return "无法扫描本地回放，检查目录权限后可重试。"; }
    }
}
