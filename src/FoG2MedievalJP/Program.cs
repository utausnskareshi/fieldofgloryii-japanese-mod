using FoG2MedievalJP.Core.Steam;

namespace FoG2MedievalJP;

internal static class Program
{
    public const string Title = "Field of Glory II: Medieval 日本語化パッチ（非公式）";

    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.ThreadException += (_, e) => ShowUnexpected(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ShowUnexpected(e.ExceptionObject as Exception);
        using var mutex = new Mutex(true, "FoG2MedievalJP.SingleInstance", out bool first);
        if (!first)
        {
            MessageBox.Show("日本語化パッチは既に起動しています。", Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 1;
        }

        GameInstall? game = null;
        int i = Array.FindIndex(args, a => a.Equals("--game-dir", StringComparison.OrdinalIgnoreCase));
        if (i >= 0 && i + 1 < args.Length) game = SteamLocator.FromDirectory(args[i + 1]);
        game ??= SteamLocator.Find();

        if (game == null)
        {
            MessageBox.Show(
                "Steam版「Field of Glory II: Medieval」がこのパソコンにインストールされていないため、終了します。\n\n" +
                "インストール済みの場合は、Steam で一度ゲームを起動してから、もう一度お試しください。",
                Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 2;
        }

        Application.Run(new MainForm(game, new EmbeddedAssets()));
        return 0;
    }

    private static void ShowUnexpected(Exception? e) =>
        MessageBox.Show($"予期しないエラーが発生しました。\n\n{e?.Message}", Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
}
