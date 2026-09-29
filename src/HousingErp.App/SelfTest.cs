using System.Drawing.Imaging;
using System.Text;
using HousingErp.App.Forms;

namespace HousingErp.App;

/// <summary>
/// 画面の自己点検。
///
/// HousingErp.App.exe --selftest [出力フォルダ] [--user ID] [--password パスワード]
/// で実行すると、ログインしてすべての業務画面を順に開き、例外が出ないかを確かめる。
/// 画面ごとのスクリーンショットも保存するので、導入後の動作確認や
/// 環境を移したときの確認に使える。
///
/// 利用者を指定しない場合は admin / Password1! を使う。
/// パスワードを変更した後は --user / --password で指定すること。
/// </summary>
internal static class SelfTest
{
    public static int Run(string[] args)
    {
        var outputDir = Option(args, "--selftest")
                        ?? Path.Combine(AppServices.Current.Settings.ExportFolder, "selftest");
        var loginId = Option(args, "--user") ?? "admin";
        var password = Option(args, "--password") ?? "Password1!";
        Directory.CreateDirectory(outputDir);

        var log = new StringBuilder();
        void Write(string line)
        {
            Console.WriteLine(line);
            log.AppendLine(line);
        }

        Write("=====================================================");
        Write(" 住宅総合販売基幹システム 画面の自己点検");
        Write("=====================================================");
        Write($" 接続先   : {AppServices.Current.Settings.DescribeConnection()}");
        Write($" 出力先   : {outputDir}");
        Write("");

        var (ok, error) = AppServices.Current.Auth.Login(loginId, password);
        if (!ok)
        {
            Write($"[失敗] {loginId} でログインできません : {error}");
            Write("       パスワードを変更している場合は --user / --password で指定してください。");
            return 1;
        }
        Write($" ログイン : {AppServices.Current.UserName}");
        Write("");

        var failures = 0;
        var main = new MainForm();
        main.Show();
        Application.DoEvents();

        foreach (var feature in AppServices.Current.Auth.VisibleFeatures)
        {
            try
            {
                main.OpenFeature(feature.FeatureCode);
                for (var i = 0; i < 5; i++) Application.DoEvents();

                Capture(main, Path.Combine(outputDir, $"{feature.SortOrder:00}_{feature.FeatureCode}.png"));
                Write($"  OK   {feature.FeatureCode,-16} {feature.FeatureName}");
            }
            catch (Exception ex)
            {
                failures++;
                Write($"  NG   {feature.FeatureCode,-16} {feature.FeatureName}  : {ex.Message}");
            }
        }

        main.OpenFeature("DASHBOARD");
        for (var i = 0; i < 5; i++) Application.DoEvents();
        Capture(main, Path.Combine(outputDir, "00_main.png"));

        Write("");
        if (!CheckDashboardNavigation(main, Write)) failures++;

        Write("");
        Write(failures == 0
            ? $" すべての画面が開けました ({AppServices.Current.Auth.VisibleFeatures.Count} 画面)"
            : $" {failures} 件のエラーがあります");

        File.WriteAllText(Path.Combine(outputDir, "selftest.log"), log.ToString(), new UTF8Encoding(true));
        main.Close();
        return failures == 0 ? 0 : 1;
    }

    /// <summary>
    /// 「--名前 値」の形の引数を取り出す。次が別のオプションなら値なしとして null。
    /// </summary>
    private static string? Option(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        if (index < 0 || index + 1 >= args.Length) return null;

        var value = args[index + 1];
        return value.StartsWith("--", StringComparison.Ordinal) ? null : value;
    }

    /// <summary>
    /// ダッシュボードの「今日やること」から、対応する業務画面へ移れるかを確かめる。
    /// 画面の中に埋め込んだ画面から親を辿れず、移動できない不具合を出したことがあるため、
    /// 実際に選択して開くところまでを点検する。
    /// </summary>
    private static bool CheckDashboardNavigation(MainForm main, Action<string> write)
    {
        if (main.OpenedForm("DASHBOARD") is not DashboardForm dashboard)
        {
            write("  NG   ダッシュボードが開けていません");
            return false;
        }

        if (!dashboard.HasSelectedTodo)
        {
            write("  --   「今日やること」が 0 件のため、画面移動の確認は省略しました");
            return true;
        }

        string? requested = null;
        void OnNavigate(object? sender, string code) => requested = code;

        dashboard.NavigateRequested += OnNavigate;
        try
        {
            dashboard.OpenSelectedTodo();
            for (var i = 0; i < 5; i++) Application.DoEvents();
        }
        finally
        {
            dashboard.NavigateRequested -= OnNavigate;
        }

        if (requested is null)
        {
            write("  NG   「今日やること」から業務画面へ移動できません");
            return false;
        }

        write($"  OK   「今日やること」から {requested} の画面へ移動できました");
        return true;
    }

    /// <summary>
    /// ウィンドウの見た目をそのまま画像に保存する。
    /// 画面を写し取る方式なので、他のウィンドウが前に出ていると
    /// そちらが写ってしまう。撮る直前に必ず最前面へ出す。
    /// </summary>
    private static void Capture(Form form, string path)
    {
        var wasTopMost = form.TopMost;
        form.TopMost = true;
        form.Activate();
        form.BringToFront();
        for (var i = 0; i < 5; i++) Application.DoEvents();

        try
        {
            var bounds = form.Bounds;
            if (bounds.Width <= 0 || bounds.Height <= 0) return;

            using var bitmap = new Bitmap(bounds.Width, bounds.Height);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
            }
            bitmap.Save(path, ImageFormat.Png);
        }
        finally
        {
            form.TopMost = wasTopMost;
        }
    }
}
