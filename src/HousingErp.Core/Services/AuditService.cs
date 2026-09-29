using Microsoft.Data.SqlClient;
using HousingErp.Core.Data;
using HousingErp.Core.Models;

namespace HousingErp.Core.Services;

/// <summary>
/// 操作ログ。
/// 業務の成否に影響させたくないので、書き込みに失敗しても例外は投げない。
/// </summary>
public sealed class AuditService
{
    private readonly Database _db;
    private readonly AuthService _auth;

    public AuditService(Database db, AuthService auth)
    {
        _db = db;
        _auth = auth;
    }

    public void Log(string action, string? featureCode = null, string? targetType = null,
                    int? targetId = null, string? detail = null)
    {
        try
        {
            var u = _auth.CurrentUser;
            _db.Execute(
                """
                INSERT INTO dbo.t_audit_log (UserId, LoginId, FeatureCode, Action, TargetType, TargetId, Detail)
                VALUES (@userId, @loginId, @feature, @action, @targetType, @targetId, @detail)
                """,
                ("@userId", u?.UserId), ("@loginId", u?.LoginId), ("@feature", featureCode),
                ("@action", action), ("@targetType", targetType), ("@targetId", targetId),
                ("@detail", Truncate(detail, 1000)));
        }
        catch (SqlException)
        {
            // ログが残らなくても業務は続ける
        }
    }

    private static string? Truncate(string? s, int max) =>
        s is null || s.Length <= max ? s : s[..max];

    public List<AuditLog> Search(DateTime? from, DateTime? to, string? loginId, string? action, int maxRows = 500)
        => _db.Query(
            """
            SELECT TOP (@max) *
            FROM dbo.t_audit_log
            WHERE (@from IS NULL OR LoggedAt >= @from)
              AND (@to   IS NULL OR LoggedAt <  DATEADD(DAY, 1, @to))
              AND (@loginId IS NULL OR LoginId = @loginId)
              AND (@action  IS NULL OR Action  = @action)
            ORDER BY LoggedAt DESC
            """,
            r => new AuditLog
            {
                LogId = r.GetLong("LogId"),
                LoggedAt = r.GetDate("LoggedAt"),
                UserId = r.GetIntOrNull("UserId"),
                LoginId = r.GetStrOrNull("LoginId"),
                FeatureCode = r.GetStrOrNull("FeatureCode"),
                Action = r.GetStr("Action"),
                TargetType = r.GetStrOrNull("TargetType"),
                TargetId = r.GetIntOrNull("TargetId"),
                Detail = r.GetStrOrNull("Detail"),
            },
            ("@max", maxRows), ("@from", from), ("@to", to),
            ("@loginId", string.IsNullOrWhiteSpace(loginId) ? null : loginId),
            ("@action", string.IsNullOrWhiteSpace(action) ? null : action));
}
