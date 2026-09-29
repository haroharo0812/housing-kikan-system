using HousingErp.Core.Data;

namespace HousingErp.App.Forms;

/// <summary>ログイン画面。接続先の確認と変更もここで行う。</summary>
public sealed class LoginForm : Form
{
    private readonly TextBox _loginId = new() { Width = 220 };
    private readonly TextBox _password = new() { Width = 220, UseSystemPasswordChar = true };
    private readonly Label _message = new()
    {
        AutoSize = false, Width = 320, Height = 34, ForeColor = Ui.Alert, TextAlign = ContentAlignment.MiddleLeft,
    };
    private readonly Label _connection = new() { AutoSize = false, Width = 320, Height = 18, ForeColor = Ui.Muted };

    public LoginForm()
    {
        Text = "ログイン - 住宅総合販売基幹システム";
        Font = Ui.Body;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(420, 290);
        BackColor = Color.White;

        var title = new Label
        {
            Text = "住宅総合販売基幹システム",
            Font = Ui.Big,
            ForeColor = Ui.Accent,
            AutoSize = false,
            Bounds = new Rectangle(24, 22, 380, 34),
        };
        var subtitle = new Label
        {
            Text = "戸建 / モール開発 / 賃貸 / 高齢者施設 / アフターメンテナンス",
            ForeColor = Ui.Muted,
            AutoSize = false,
            Bounds = new Rectangle(26, 56, 380, 20),
        };

        var idLabel = new Label { Text = "ログインID", Bounds = new Rectangle(26, 100, 80, 22) };
        var pwLabel = new Label { Text = "パスワード", Bounds = new Rectangle(26, 134, 80, 22) };
        _loginId.Location = new Point(120, 97);
        _password.Location = new Point(120, 131);

        var login = new Button { Text = "ログイン", Bounds = new Rectangle(120, 172, 100, 32) };
        var settings = new Button { Text = "接続設定", Bounds = new Rectangle(232, 172, 100, 32) };
        var exit = new Button { Text = "終了", Bounds = new Rectangle(26, 172, 80, 32) };

        _message.Location = new Point(26, 210);
        _connection.Location = new Point(26, 248);
        _connection.Text = $"接続先 : {AppServices.Current.Settings.DescribeConnection()}";

        login.Click += (_, _) => TryLogin();
        settings.Click += (_, _) => EditConnection();
        exit.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };

        AcceptButton = login;

        Controls.AddRange(new Control[]
        {
            title, subtitle, idLabel, pwLabel, _loginId, _password, login, settings, exit, _message, _connection,
        });

        Shown += (_, _) => _loginId.Focus();
    }

    private void TryLogin()
    {
        _message.Text = "";

        try
        {
            var (ok, error) = AppServices.Current.Auth.Login(_loginId.Text.Trim(), _password.Text);
            if (!ok)
            {
                _message.Text = error;
                _password.SelectAll();
                _password.Focus();
                return;
            }

            AppServices.Current.Audit.Log("LOGIN", detail: $"{_loginId.Text} がログインしました。");
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            _message.Text = "データベースに接続できません。接続設定を確認してください。";
            Ui.ShowError(this, ex);
        }
    }

    /// <summary>接続文字列をその場で変更する。設定ファイルにも書き戻す。</summary>
    private void EditConnection()
    {
        var settings = AppServices.Current.Settings;

        var dialog = new EditDialog("接続設定", 640);
        var connection = dialog.AddMemo("接続文字列", settings.ConnectionString, 80);
        dialog.AddReadOnly("設定ファイル", AppSettings.SettingsPath);
        dialog.Require("接続文字列", () => !string.IsNullOrWhiteSpace(connection.Text));

        if (!dialog.Ask(this)) return;

        settings.ConnectionString = connection.Text.Trim();
        settings.Save();

        var error = new Database(settings.ConnectionString).TestConnection();
        if (error is null)
        {
            Ui.Info(this, "接続できました。アプリケーションを再起動すると設定が反映されます。");
        }
        else
        {
            Ui.Error(this, $"接続できません。\n\n{error}");
        }

        _connection.Text = $"接続先 : {settings.DescribeConnection()}";
    }
}
