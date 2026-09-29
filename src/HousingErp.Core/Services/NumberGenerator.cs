using Microsoft.Data.SqlClient;
using HousingErp.Core.Data;

namespace HousingErp.Core.Services;

/// <summary>
/// 伝票番号の採番。
///
/// 「接頭辞 - 年 - 連番」の形で払い出す (例 : SC-2026-014)。
/// 連番は t_number_sequence を UPDLOCK で取ってから 1 つ進めるため、
/// 同じ接頭辞・同じ年での重複は起きない。
/// </summary>
public sealed class NumberGenerator
{
    private readonly Database _db;

    public NumberGenerator(Database db) => _db = db;

    /// <summary>単独のトランザクションで 1 件払い出す。</summary>
    public string Next(string prefix, DateTime? date = null)
        => _db.InTransaction((con, tx) => Next(con, tx, prefix, date));

    /// <summary>既に開いているトランザクションの中で払い出す。伝票登録と同じ単位にする。</summary>
    public static string Next(SqlConnection con, SqlTransaction tx, string prefix, DateTime? date = null)
    {
        var year = (date ?? DateTime.Today).Year;
        var key = $"{prefix}-{year}";

        // 行が無ければ作る。MERGE は同時実行時の癖があるため、素直に分けて書く。
        var current = Database.Scalar(con, tx,
            "SELECT LastNumber FROM dbo.t_number_sequence WITH (UPDLOCK, HOLDLOCK) WHERE SequenceKey = @key",
            ("@key", key));

        int next;
        if (current is null)
        {
            next = 1;
            Database.Execute(con, tx,
                "INSERT INTO dbo.t_number_sequence (SequenceKey, LastNumber) VALUES (@key, @n)",
                ("@key", key), ("@n", next));
        }
        else
        {
            next = Convert.ToInt32(current) + 1;
            Database.Execute(con, tx,
                "UPDATE dbo.t_number_sequence SET LastNumber = @n, UpdatedAt = SYSDATETIME() WHERE SequenceKey = @key",
                ("@n", next), ("@key", key));
        }

        return $"{prefix}-{year}-{next:000}";
    }
}
