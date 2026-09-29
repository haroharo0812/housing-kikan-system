using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.SqlClient;

namespace HousingErp.Core.Data;

/// <summary>
/// appsettings.json の内容。実行ファイルと同じフォルダに置く。
/// ファイルが無ければ既定値で作る。
/// </summary>
public sealed class AppSettings
{
    [JsonPropertyName("connectionString")]
    public string ConnectionString { get; set; } =
        @"Server=.\SQLEXPRESS;Database=HousingErpDb;Integrated Security=True;TrustServerCertificate=True;Encrypt=False;";

    /// <summary>CSV 帳票の出力先。空なら実行フォルダ配下の export。</summary>
    [JsonPropertyName("exportFolder")]
    public string ExportFolder { get; set; } = "";

    /// <summary>一覧画面が 1 度に読む最大件数。</summary>
    [JsonPropertyName("listPageSize")]
    public int ListPageSize { get; set; } = 500;

    private const string FileName = "appsettings.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string SettingsPath => Path.Combine(AppContext.BaseDirectory, FileName);

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var s = JsonSerializer.Deserialize<AppSettings>(json, Options);
                if (s != null)
                {
                    s.Normalize();
                    return s;
                }
            }
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"設定ファイルの読み込みに失敗しました: {SettingsPath}\n{ex.Message}", ex);
        }

        var created = new AppSettings();
        created.Normalize();
        created.Save();
        return created;
    }

    public void Save() => File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, Options));

    private void Normalize()
    {
        if (ListPageSize <= 0) ListPageSize = 500;
        if (string.IsNullOrWhiteSpace(ExportFolder))
            ExportFolder = Path.Combine(AppContext.BaseDirectory, "export");
        Directory.CreateDirectory(ExportFolder);
    }

    /// <summary>画面やログに出す短い説明。資格情報は含めない。</summary>
    public string DescribeConnection()
    {
        var b = new SqlConnectionStringBuilder(ConnectionString);
        return $"{b.DataSource} / {b.InitialCatalog}";
    }

    /// <summary>データベース名だけを差し替えた接続文字列。</summary>
    public string WithDatabase(string database)
    {
        var b = new SqlConnectionStringBuilder(ConnectionString) { InitialCatalog = database };
        return b.ConnectionString;
    }

    /// <summary>接続文字列に書かれているデータベース名。</summary>
    public string DatabaseName => new SqlConnectionStringBuilder(ConnectionString).InitialCatalog;
}
