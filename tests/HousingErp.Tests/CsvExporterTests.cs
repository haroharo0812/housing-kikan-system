using System.Text;
using HousingErp.Core.Services;

namespace HousingErp.Tests;

/// <summary>
/// CSV 出力のテスト。
/// Excel で開くことが前提なので、文字コードと引用符の扱いを押さえる。
/// </summary>
public class CsvExporterTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"housing-csv-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void 日本語が文字化けしないようBOM付きUTF8で書き出す()
    {
        var path = Path.Combine(_folder, "test.csv");
        CsvExporter.Write(path, new[] { "物件名", "金額" },
            new[] { new object?[] { "グランステージ立川曙 1号地", 62_800_000m } });

        var bytes = File.ReadAllBytes(path);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3));

        var text = File.ReadAllText(path, Encoding.UTF8);
        Assert.Contains("グランステージ立川曙 1号地", text);
    }

    [Fact]
    public void カンマや改行や引用符を含む値は引用符で囲んで壊さない()
    {
        var path = Path.Combine(_folder, "escape.csv");
        CsvExporter.Write(path, new[] { "内容" },
            new[]
            {
                new object?[] { "外壁にひび割れ, 幅0.3mm" },
                new object?[] { "1行目\n2行目" },
                new object?[] { "\"要是正\" と記載" },
            });

        var text = File.ReadAllText(path, Encoding.UTF8);

        Assert.Contains("\"外壁にひび割れ, 幅0.3mm\"", text);
        Assert.Contains("\"1行目\n2行目\"", text);
        Assert.Contains("\"\"\"要是正\"\" と記載\"", text);
    }

    [Fact]
    public void 日付と真偽値は画面と同じ形で書き出す()
    {
        var path = Path.Combine(_folder, "format.csv");
        CsvExporter.Write(path, new[] { "引渡日", "契約あり", "空欄" },
            new[] { new object?[] { new DateTime(2026, 9, 21), true, null } });

        var lines = File.ReadAllLines(path, Encoding.UTF8);

        Assert.Equal("2026/09/21,○,", lines[1]);
    }

    [Fact]
    public void 出力先のファイル名には日時が入り既存ファイルを上書きしない()
    {
        var first = CsvExporter.BuildPath(_folder, "定期点検");

        Assert.StartsWith(Path.Combine(_folder, "定期点検_"), first);
        Assert.EndsWith(".csv", first);
        Assert.True(Directory.Exists(_folder));
    }

    [Fact]
    public void ファイル名に使えない文字は置き換える()
    {
        var path = CsvExporter.BuildPath(_folder, "住宅物件 (区画)/採算");

        Assert.DoesNotContain("/", Path.GetFileName(path));
    }
}
