using Tetris.Core;

namespace Tetris.WinForms;

internal sealed class HistoryForm : Form
{
    private readonly GameArchive archive;
    private readonly ComboBox modes = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly ComboBox order = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    private readonly Button refresh = new() { Text = "刷新 / 重试", AutoSize = true };
    private readonly Button previous = new() { Text = "上一页", AutoSize = true }, next = new() { Text = "下一页", AutoSize = true };
    private readonly Button replay = new() { Text = "回放选中对局", AutoSize = true };
    private readonly Label status = new() { AutoSize = true, MaximumSize = new(750, 0) };
    private readonly DataGridView grid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoGenerateColumns = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, RowHeadersVisible = false
    };
    private int offset;
    private bool busy;
    public string? ReplayFile { get; private set; }
    public HistoryForm(GameArchive archive)
    {
        this.archive = archive;
        Text = "历史成绩与排行榜"; ClientSize = new(850, 530); MinimumSize = new(700, 440);
        StartPosition = FormStartPosition.CenterParent; Font = new("Microsoft YaHei UI", 10);
        modes.Items.AddRange(["经典模式", "练习模式", "全部模式"]); modes.SelectedIndex = 0;
        order.Items.AddRange(["按得分排名", "按最近完成"]); order.SelectedIndex = 0;
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new(8), WrapContents = false };
        top.Controls.AddRange([modes, order, refresh]);
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 86, Padding = new(8) };
        bottom.Controls.AddRange([previous, next, replay, status]);
        foreach (string title in new[] { "序号", "模式", "得分 HEX", "得分 DEC", "消行", "等级", "有效时长", "结束时间" })
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = title, SortMode = DataGridViewColumnSortMode.NotSortable });
        int[] weights = [70, 60, 100, 80, 55, 55, 90, 230];
        for (int i = 0; i < weights.Length; i++) grid.Columns[i].FillWeight = weights[i];
        Controls.Add(grid); Controls.Add(top); Controls.Add(bottom);
        modes.SelectedIndexChanged += async (_, _) => { offset = 0; await LoadPageAsync(); };
        order.SelectedIndexChanged += async (_, _) => { offset = 0; await LoadPageAsync(); };
        refresh.Click += async (_, _) => await LoadPageAsync();
        previous.Click += async (_, _) => { offset = Math.Max(0, offset - 20); await LoadPageAsync(); };
        next.Click += async (_, _) => { offset += 20; await LoadPageAsync(); };
        grid.SelectionChanged += (_, _) => UpdateReplayButton();
        replay.Click += (_, _) =>
        {
            if (grid.CurrentRow?.Tag is not GameResult result) return;
            string path = archive.ReplayPath(result.Id);
            if (!File.Exists(path)) { status.Text = "该局回放文件不存在，可用“打开回放文件”读取导出的副本。"; return; }
            ReplayFile = path; DialogResult = DialogResult.OK; Close();
        };
        Shown += async (_, _) => await LoadPageAsync();
    }
    private void UpdateReplayButton() => replay.Enabled = !busy && grid.CurrentRow?.Tag is GameResult;
    private async Task LoadPageAsync()
    {
        if (busy) return;
        busy = true; modes.Enabled = order.Enabled = refresh.Enabled = previous.Enabled = next.Enabled = false;
        UpdateReplayButton(); status.Text = "正在查询…";
        var query = new HistoryQuery(modes.SelectedIndex == 2 ? null : (GameMode)modes.SelectedIndex,
            order.SelectedIndex == 1, offset);
        var result = await Task.Run(() => archive.History.Query(query));
        if (IsDisposed) return;
        grid.Rows.Clear(); busy = false; modes.Enabled = order.Enabled = refresh.Enabled = true;
        if (!result.Success) { status.Text = result.Warning; UpdateReplayButton(); return; }
        var page = result.Value!;
        for (int i = 0; i < page.Items.Count; i++)
        {
            var item = page.Items[i];
            int row = grid.Rows.Add(offset + i + 1, item.Mode == GameMode.Classic ? "经典" : "练习", $"0x{item.Score:X}", item.Score,
                item.Lines, item.Level, $"{(int)item.Duration.TotalMinutes:00}:{item.Duration.Seconds:00}",
                item.CompletedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"));
            grid.Rows[row].Tag = item;
        }
        status.Text = page.Total == 0 ? "暂无已完成的对局。" : $"共 {page.Total} 局 · 第 {offset / 20 + 1} 页";
        previous.Enabled = offset > 0; next.Enabled = offset + page.Items.Count < page.Total;
        UpdateReplayButton();
    }
}
