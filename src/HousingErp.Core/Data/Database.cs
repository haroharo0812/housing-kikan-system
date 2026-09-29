using Microsoft.Data.SqlClient;

namespace HousingErp.Core.Data;

/// <summary>
/// ADO.NET の薄いラッパー。
/// 受け付けるのはパラメータ化クエリだけで、値を文字列連結して SQL を組み立てることはしない。
/// </summary>
public sealed class Database
{
    private readonly string _connectionString;

    public Database(string connectionString)
    {
        _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
    }

    public string ConnectionString => _connectionString;

    public SqlConnection OpenConnection()
    {
        var con = new SqlConnection(_connectionString);
        con.Open();
        return con;
    }

    /// <summary>接続確認。つながれば null、だめなら理由を返す。</summary>
    public string? TestConnection()
    {
        try
        {
            using var con = OpenConnection();
            using var cmd = new SqlCommand("SELECT 1", con);
            cmd.ExecuteScalar();
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    public static SqlCommand CreateCommand(SqlConnection con, string sql, SqlTransaction? tx,
                                           params (string Name, object? Value)[] parameters)
    {
        var cmd = new SqlCommand(sql, con, tx) { CommandTimeout = 120 };
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }
        return cmd;
    }

    /*----------------------------------------------------------------
     * 接続を内部で開閉する簡易 API
     *--------------------------------------------------------------*/

    public List<T> Query<T>(string sql, Func<SqlDataReader, T> map, params (string, object?)[] parameters)
    {
        using var con = OpenConnection();
        return Query(con, null, sql, map, parameters);
    }

    public T? QueryFirst<T>(string sql, Func<SqlDataReader, T> map, params (string, object?)[] parameters)
    {
        using var con = OpenConnection();
        return QueryFirst(con, null, sql, map, parameters);
    }

    public int Execute(string sql, params (string, object?)[] parameters)
    {
        using var con = OpenConnection();
        using var cmd = CreateCommand(con, sql, null, parameters);
        return cmd.ExecuteNonQuery();
    }

    public object? Scalar(string sql, params (string, object?)[] parameters)
    {
        using var con = OpenConnection();
        return Scalar(con, null, sql, parameters);
    }

    /// <summary>1 つのトランザクションでまとめて処理する。戻り値を返したい場合に使う。</summary>
    public T InTransaction<T>(Func<SqlConnection, SqlTransaction, T> action)
    {
        using var con = OpenConnection();
        using var tx = con.BeginTransaction();
        try
        {
            var result = action(con, tx);
            tx.Commit();
            return result;
        }
        catch
        {
            try { tx.Rollback(); } catch (InvalidOperationException) { /* 既に終了している */ }
            throw;
        }
    }

    public void InTransaction(Action<SqlConnection, SqlTransaction> action)
    {
        InTransaction<object?>((con, tx) => { action(con, tx); return null; });
    }

    /*----------------------------------------------------------------
     * 既存の接続 / トランザクションを使う API
     *--------------------------------------------------------------*/

    public static List<T> Query<T>(SqlConnection con, SqlTransaction? tx, string sql,
                                   Func<SqlDataReader, T> map, params (string, object?)[] parameters)
    {
        var list = new List<T>();
        using var cmd = CreateCommand(con, sql, tx, parameters);
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) list.Add(map(reader));
        return list;
    }

    public static T? QueryFirst<T>(SqlConnection con, SqlTransaction? tx, string sql,
                                   Func<SqlDataReader, T> map, params (string, object?)[] parameters)
    {
        using var cmd = CreateCommand(con, sql, tx, parameters);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? map(reader) : default;
    }

    public static int Execute(SqlConnection con, SqlTransaction? tx, string sql,
                              params (string, object?)[] parameters)
    {
        using var cmd = CreateCommand(con, sql, tx, parameters);
        return cmd.ExecuteNonQuery();
    }

    public static object? Scalar(SqlConnection con, SqlTransaction? tx, string sql,
                                 params (string, object?)[] parameters)
    {
        using var cmd = CreateCommand(con, sql, tx, parameters);
        var value = cmd.ExecuteScalar();
        return value == DBNull.Value ? null : value;
    }

    /// <summary>INSERT の直後に採番された ID を取る。SQL 側は SELECT SCOPE_IDENTITY() を付けておく。</summary>
    public static int InsertReturningId(SqlConnection con, SqlTransaction? tx, string sql,
                                        params (string, object?)[] parameters)
    {
        var value = Scalar(con, tx, sql, parameters);
        return value is null ? 0 : Convert.ToInt32(value);
    }
}

/// <summary>SqlDataReader から NULL を含む値を安全に取り出すための拡張。</summary>
public static class ReaderExtensions
{
    public static string GetStr(this SqlDataReader r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? "" : r.GetString(i);
    }

    public static string? GetStrOrNull(this SqlDataReader r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? null : r.GetString(i);
    }

    public static int GetInt(this SqlDataReader r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? 0 : Convert.ToInt32(r.GetValue(i));
    }

    public static int? GetIntOrNull(this SqlDataReader r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i));
    }

    public static long GetLong(this SqlDataReader r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? 0L : Convert.ToInt64(r.GetValue(i));
    }

    public static decimal GetDec(this SqlDataReader r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? 0m : Convert.ToDecimal(r.GetValue(i));
    }

    public static bool GetBool(this SqlDataReader r, string name)
    {
        var i = r.GetOrdinal(name);
        return !r.IsDBNull(i) && Convert.ToBoolean(r.GetValue(i));
    }

    public static DateTime? GetDateOrNull(this SqlDataReader r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? null : Convert.ToDateTime(r.GetValue(i));
    }

    public static DateTime GetDate(this SqlDataReader r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? default : Convert.ToDateTime(r.GetValue(i));
    }

    public static TimeSpan? GetTimeOrNull(this SqlDataReader r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? null : (TimeSpan)r.GetValue(i);
    }

    /// <summary>結果セットにその列があるか。ビューと実テーブルを共用するときに使う。</summary>
    public static bool HasColumn(this SqlDataReader r, string name)
    {
        for (var i = 0; i < r.FieldCount; i++)
        {
            if (string.Equals(r.GetName(i), name, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
