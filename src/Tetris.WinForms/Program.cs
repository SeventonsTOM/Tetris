namespace Tetris.WinForms;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        string? savePath = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--save-path" && i + 1 < args.Length) savePath = args[++i];
            else
            {
                MessageBox.Show("参数无效。支持：Tetris.exe --save-path <XML文件路径>", "启动提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
        }
        try
        {
            savePath ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CourseTetris", "highscore.xml");
            Application.Run(new MainForm(new Tetris.Core.XmlHighScoreStore(savePath)));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            MessageBox.Show("存档路径无效，请检查 --save-path 参数。", "启动提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
