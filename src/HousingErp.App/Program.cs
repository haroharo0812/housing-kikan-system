using HousingErp.App.Forms;
using HousingErp.Core.Data;

namespace HousingErp.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Ui.ShowError(null, e.Exception);

        AppSettings settings;
        try
        {
            settings = AppSettings.Load();
        }
        catch (Exception ex)
        {
            Ui.Error(null, ex.Message);
            return 1;
        }

        var services = AppServices.Initialize(settings);

        // つながらないまま進むと、どの画面を開いてもエラーになるので、ここで止める
        var error = services.Db.TestConnection();
        if (error is not null)
        {
            var message =
                $"データベースに接続できません。\n\n接続先 : {settings.DescribeConnection()}\n{error}\n\n" +
                "・SQL Server (SQLEXPRESS) が起動しているか\n" +
                "・setup-database.cmd を実行してデータベースを作成したか\n" +
                "を確認してください。接続設定はログイン画面から変更できます。";
            MessageBox.Show(message, "接続エラー", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        // 画面の自己点検 (--selftest) は、ログイン画面を出さずに全画面を開いて確認する
        if (args.Contains("--selftest")) return SelfTest.Run(args);

        using var login = new LoginForm();
        if (login.ShowDialog() != DialogResult.OK) return 0;

        Application.Run(new MainForm());
        return 0;
    }
}
