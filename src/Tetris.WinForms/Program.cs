namespace Tetris.WinForms;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        string? savePath = null;
        string? dataDirectory = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--save-path" && i + 1 < args.Length) savePath = args[++i];
            else if (args[i] == "--data-dir" && i + 1 < args.Length) dataDirectory = args[++i];
            else
            {
                MessageBox.Show("参数无效。支持：Tetris.exe [--save-path <XML文件路径>] [--data-dir <数据目录>]", "启动提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
        }
        try
        {
            dataDirectory ??= savePath is null
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CourseTetris")
                : Path.GetDirectoryName(Path.GetFullPath(savePath))!;
            savePath ??= Path.Combine(dataDirectory, "highscore.xml");
            var history = new Tetris.Core.SqliteGameHistoryStore(Path.Combine(dataDirectory, "history.db"));
            var archive = new Tetris.Core.GameArchive(history, Path.Combine(dataDirectory, "replays"));
            Application.Run(new MainForm(new Tetris.Core.XmlHighScoreStore(savePath), archive));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            MessageBox.Show("存档路径无效，请检查 --save-path 或 --data-dir 参数。", "启动提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
