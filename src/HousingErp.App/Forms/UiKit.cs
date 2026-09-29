using System.Globalization;

namespace HousingErp.App.Forms;

/// <summary>画面で共通に使う色と寸法。</summary>
public static class Ui
{
    public static readonly Color Accent = Color.FromArgb(0, 90, 158);
    public static readonly Color AccentLight = Color.FromArgb(232, 240, 248);
    public static readonly Color Alert = Color.FromArgb(192, 32, 32);
    public static readonly Color AlertBack = Color.FromArgb(255, 238, 238);
    public static readonly Color GridAlt = Color.FromArgb(247, 249, 252);
    public static readonly Color Border = Color.FromArgb(214, 219, 226);
    public static readonly Color Muted = Color.FromArgb(110, 118, 128);

    public static readonly Font Heading = new("Meiryo UI", 13F, FontStyle.Bold);
    public static readonly Font SubHeading = new("Meiryo UI", 10F, FontStyle.Bold);
    public static readonly Font Body = new("Meiryo UI", 9F);
    public static readonly Font Big = new("Meiryo UI", 17F, FontStyle.Bold);

    /// <summary>コンボボックスに入れる「コード + 表示名」の組。</summary>
    public sealed record Choice(string Value, string Text)
    {
        public override string ToString() => Text;
    }

    public static List<Choice> Choices(IReadOnlyDictionary<string, string> table, string? allLabel = "(すべて)")
    {
        var list = new List<Choice>();
        if (allLabel is not null) list.Add(new Choice("", allLabel));
        list.AddRange(table.Select(kv => new Choice(kv.Key, kv.Value)));
        return list;
    }

    /// <summary>メッセージボックスの薄いラッパー。文言を揃えるために使う。</summary>
    public static void Info(IWin32Window? owner, string message) =>
        MessageBox.Show(owner, message, "確認", MessageBoxButtons.OK, MessageBoxIcon.Information);

    public static void Warn(IWin32Window? owner, string message) =>
        MessageBox.Show(owner, message, "確認", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    public static void Error(IWin32Window? owner, string message) =>
        MessageBox.Show(owner, message, "エラー", MessageBoxButtons.OK, MessageBoxIcon.Error);

    public static bool Confirm(IWin32Window? owner, string message) =>
        MessageBox.Show(owner, message, "確認", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;

    /// <summary>例外の内容を、利用者に見せられる文言へ整える。</summary>
    public static void ShowError(IWin32Window? owner, Exception ex) =>
        Error(owner, ex is Microsoft.Data.SqlClient.SqlException
            ? $"データベースの処理に失敗しました。\n\n{ex.Message}"
            : ex.Message);

    public static string Yen(decimal value) => value.ToString("#,##0", CultureInfo.InvariantCulture);
}
