using System.Text;

namespace HousingErp.Core.Services;

/// <summary>
/// 一覧を CSV に書き出す。
///
/// 出力先は Excel で開かれることが前提のため、UTF-8 の BOM 付きで書く
/// (BOM が無いと日本語が文字化けする)。値の中の改行・カンマ・引用符は
/// RFC 4180 に沿って引用符で囲む。
/// </summary>
public static class CsvExporter
{
    public static void Write(string path, IEnumerable<string> headers, IEnumerable<IEnumerable<object?>> rows)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        using var writer = new StreamWriter(path, false, new UTF8Encoding(true));
        writer.WriteLine(string.Join(",", headers.Select(Escape)));
        foreach (var row in rows)
        {
            writer.WriteLine(string.Join(",", row.Select(Format)));
        }
    }

    private static string Format(object? value) => value switch
    {
        null => "",
        DateTime d => Escape(d.TimeOfDay == TimeSpan.Zero ? d.ToString("yyyy/MM/dd") : d.ToString("yyyy/MM/dd HH:mm")),
        decimal m => m.ToString("0.##"),
        bool b => b ? "○" : "",
        _ => Escape(value.ToString() ?? ""),
    };

    private static string Escape(string value)
    {
        if (value.Contains('"') || value.Contains(',') || value.Contains('\n') || value.Contains('\r'))
            return $"\"{value.Replace("\"", "\"\"")}\"";
        return value;
    }

    /// <summary>出力先フォルダに、重複しないファイル名を作る。</summary>
    public static string BuildPath(string folder, string name)
    {
        Directory.CreateDirectory(folder);
        var safe = string.Join("_", name.Split(Path.GetInvalidFileNameChars()));
        return Path.Combine(folder, $"{safe}_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
    }
}
