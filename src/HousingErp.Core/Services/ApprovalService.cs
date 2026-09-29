using Microsoft.Data.SqlClient;
using HousingErp.Core.Data;
using HousingErp.Core.Models;

namespace HousingErp.Core.Services;

/// <summary>承認の結果。呼び出した業務側が伝票の状態を更新するために使う。</summary>
public enum ApprovalOutcome
{
    /// <summary>次の承認者へ回った。伝票はまだ承認待ち。</summary>
    NextStep,
    /// <summary>最終承認まで終わった。伝票を承認済にしてよい。</summary>
    Completed,
    /// <summary>否認された。</summary>
    Rejected,
}

/// <summary>
/// 5 事業に共通する承認ワークフロー。
///
/// m_approval_rule に「対象種別 × 事業 × 金額帯」で承認段階を定義しておき、
/// 申請時にその金額に当てはまる段を 1 段目から順に回す。
/// 業務側の伝票 (売買契約・発注・補修工事など) は TargetType + TargetId で紐づく。
/// </summary>
public sealed class ApprovalService
{
    private readonly Database _db;
    private readonly AuthService _auth;

    public ApprovalService(Database db, AuthService auth)
    {
        _db = db;
        _auth = auth;
    }

    /*----------------------------------------------------------------
     * 承認ルート
     *--------------------------------------------------------------*/

    /// <summary>
    /// 金額と事業に当てはまる承認段階を、1 段目から順に返す。
    /// 事業別のルールがあればそれを使い、無ければ事業を問わないルールを使う。
    /// </summary>
    public List<ApprovalRule> GetRoute(string targetType, string? segmentCode, decimal amount)
    {
        var rules = _db.Query(
            """
            SELECT *
            FROM dbo.m_approval_rule
            WHERE TargetType = @type
              AND (SegmentCode = @seg OR SegmentCode IS NULL)
              AND AmountFrom <= @amount
              AND (AmountTo IS NULL OR @amount < AmountTo)
            ORDER BY StepNo
            """,
            MapRule, ("@type", targetType), ("@seg", segmentCode), ("@amount", amount));

        var specific = rules.Where(r => r.SegmentCode == segmentCode).ToList();
        return specific.Count > 0 ? specific : rules.Where(r => r.SegmentCode is null).ToList();
    }

    private static ApprovalRule MapRule(SqlDataReader r) => new()
    {
        RuleId = r.GetInt("RuleId"),
        TargetType = r.GetStr("TargetType"),
        SegmentCode = r.GetStrOrNull("SegmentCode"),
        AmountFrom = r.GetDec("AmountFrom"),
        AmountTo = r.IsDBNull(r.GetOrdinal("AmountTo")) ? null : r.GetDec("AmountTo"),
        StepNo = r.GetInt("StepNo"),
        ApproverRole = r.GetStr("ApproverRole"),
        ApproverUserId = r.GetIntOrNull("ApproverUserId"),
        StepName = r.GetStr("StepName"),
    };

    /*----------------------------------------------------------------
     * 申請
     *--------------------------------------------------------------*/

    /// <summary>
    /// 承認を申請する。1 段目のタスクだけを作り、承認されるごとに次段を作る。
    /// 承認ルートが定義されていない場合は false を返し、業務側で即時承認として扱う。
    /// </summary>
    public bool Submit(SqlConnection con, SqlTransaction tx, string targetType, int targetId,
                       string targetNo, string title, decimal amount, string? segmentCode, int requestedBy)
    {
        var route = GetRoute(targetType, segmentCode, amount);
        if (route.Count == 0) return false;

        // 申請し直しの場合、前回の未処理タスクは取り下げる
        Database.Execute(con, tx,
            """
            UPDATE dbo.t_approval_task
            SET Status = N'CANCELED', DecidedAt = SYSDATETIME()
            WHERE TargetType = @type AND TargetId = @id AND Status = N'PENDING'
            """,
            ("@type", targetType), ("@id", targetId));

        CreateTask(con, tx, route[0], targetType, targetId, targetNo, title, amount, segmentCode, requestedBy);

        Database.Execute(con, tx,
            """
            INSERT INTO dbo.t_approval_history (TargetType, TargetId, StepNo, Action, ActedBy, Comment)
            VALUES (@type, @id, 0, N'REQUEST', @by, @comment)
            """,
            ("@type", targetType), ("@id", targetId), ("@by", requestedBy), ("@comment", title));

        return true;
    }

    public bool Submit(string targetType, int targetId, string targetNo, string title,
                       decimal amount, string? segmentCode, int requestedBy)
        => _db.InTransaction((con, tx) =>
            Submit(con, tx, targetType, targetId, targetNo, title, amount, segmentCode, requestedBy));

    private static void CreateTask(SqlConnection con, SqlTransaction tx, ApprovalRule rule,
                                   string targetType, int targetId, string targetNo, string title,
                                   decimal amount, string? segmentCode, int requestedBy)
    {
        Database.Execute(con, tx,
            """
            INSERT INTO dbo.t_approval_task
                (TargetType, TargetId, TargetNo, Title, Amount, SegmentCode,
                 StepNo, StepName, ApproverUserId, ApproverRole, Status, RequestedBy)
            VALUES
                (@type, @id, @no, @title, @amount, @seg,
                 @step, @stepName, @approver, @role, N'PENDING', @by)
            """,
            ("@type", targetType), ("@id", targetId), ("@no", targetNo), ("@title", title),
            ("@amount", amount), ("@seg", segmentCode), ("@step", rule.StepNo),
            ("@stepName", rule.StepName), ("@approver", rule.ApproverUserId),
            ("@role", rule.ApproverRole), ("@by", requestedBy));
    }

    /*----------------------------------------------------------------
     * 承認 / 否認
     *--------------------------------------------------------------*/

    /// <summary>承認する。最終段まで終わったら Completed を返す。</summary>
    public ApprovalOutcome Approve(int taskId, int userId, string? comment = null)
        => _db.InTransaction((con, tx) =>
        {
            var task = LoadTask(con, tx, taskId)
                       ?? throw new InvalidOperationException("承認タスクが見つかりません。");

            if (task.Status != "PENDING")
                throw new InvalidOperationException("この申請は既に処理されています。");

            Database.Execute(con, tx,
                """
                UPDATE dbo.t_approval_task
                SET Status = N'APPROVED', DecidedBy = @by, DecidedAt = SYSDATETIME(), Comment = @comment
                WHERE TaskId = @id
                """,
                ("@by", userId), ("@comment", comment), ("@id", taskId));

            WriteHistory(con, tx, task.TargetType, task.TargetId, task.StepNo, "APPROVE", userId, comment);

            var route = GetRoute(task.TargetType, task.SegmentCode, task.Amount);
            var next = route.FirstOrDefault(r => r.StepNo > task.StepNo);
            if (next is null) return ApprovalOutcome.Completed;

            CreateTask(con, tx, next, task.TargetType, task.TargetId, task.TargetNo,
                       task.Title, task.Amount, task.SegmentCode, task.RequestedBy);
            return ApprovalOutcome.NextStep;
        });

    /// <summary>否認する。以降の段は作らない。</summary>
    public ApprovalOutcome Reject(int taskId, int userId, string? comment = null)
        => _db.InTransaction((con, tx) =>
        {
            var task = LoadTask(con, tx, taskId)
                       ?? throw new InvalidOperationException("承認タスクが見つかりません。");

            if (task.Status != "PENDING")
                throw new InvalidOperationException("この申請は既に処理されています。");

            Database.Execute(con, tx,
                """
                UPDATE dbo.t_approval_task
                SET Status = N'REJECTED', DecidedBy = @by, DecidedAt = SYSDATETIME(), Comment = @comment
                WHERE TaskId = @id
                """,
                ("@by", userId), ("@comment", comment), ("@id", taskId));

            WriteHistory(con, tx, task.TargetType, task.TargetId, task.StepNo, "REJECT", userId, comment);
            return ApprovalOutcome.Rejected;
        });

    /// <summary>申請の取下げ。未処理のタスクをまとめて取り消す。</summary>
    public void Cancel(SqlConnection con, SqlTransaction tx, string targetType, int targetId,
                       int userId, string? comment = null)
    {
        Database.Execute(con, tx,
            """
            UPDATE dbo.t_approval_task
            SET Status = N'CANCELED', DecidedBy = @by, DecidedAt = SYSDATETIME(), Comment = @comment
            WHERE TargetType = @type AND TargetId = @id AND Status = N'PENDING'
            """,
            ("@by", userId), ("@comment", comment), ("@type", targetType), ("@id", targetId));

        WriteHistory(con, tx, targetType, targetId, 0, "CANCEL", userId, comment);
    }

    private static void WriteHistory(SqlConnection con, SqlTransaction tx, string targetType, int targetId,
                                     int stepNo, string action, int userId, string? comment)
    {
        Database.Execute(con, tx,
            """
            INSERT INTO dbo.t_approval_history (TargetType, TargetId, StepNo, Action, ActedBy, Comment)
            VALUES (@type, @id, @step, @action, @by, @comment)
            """,
            ("@type", targetType), ("@id", targetId), ("@step", stepNo),
            ("@action", action), ("@by", userId), ("@comment", comment));
    }

    /*----------------------------------------------------------------
     * 参照
     *--------------------------------------------------------------*/

    private static ApprovalTask? LoadTask(SqlConnection con, SqlTransaction tx, int taskId)
        => Database.QueryFirst(con, tx, "SELECT * FROM dbo.t_approval_task WHERE TaskId = @id",
                               MapTask, ("@id", taskId));

    internal static ApprovalTask MapTask(SqlDataReader r) => new()
    {
        TaskId = r.GetInt("TaskId"),
        TargetType = r.GetStr("TargetType"),
        TargetId = r.GetInt("TargetId"),
        TargetNo = r.GetStr("TargetNo"),
        Title = r.GetStr("Title"),
        Amount = r.GetDec("Amount"),
        SegmentCode = r.GetStrOrNull("SegmentCode"),
        StepNo = r.GetInt("StepNo"),
        StepName = r.GetStr("StepName"),
        ApproverUserId = r.GetIntOrNull("ApproverUserId"),
        ApproverRole = r.GetStrOrNull("ApproverRole"),
        Status = r.GetStr("Status"),
        RequestedBy = r.GetInt("RequestedBy"),
        RequestedByName = r.HasColumn("RequestedByName") ? r.GetStr("RequestedByName") : "",
        RequestedAt = r.GetDate("RequestedAt"),
        DecidedBy = r.GetIntOrNull("DecidedBy"),
        DecidedAt = r.GetDateOrNull("DecidedAt"),
        Comment = r.GetStrOrNull("Comment"),
    };

    /// <summary>自分が処理すべき承認待ちの一覧。個人指定か、役職指定のどちらかで回ってくる。</summary>
    public List<ApprovalTask> MyPendingTasks()
    {
        var u = _auth.CurrentUser;
        if (u is null) return new List<ApprovalTask>();

        return _db.Query(
            """
            SELECT t.*, ISNULL(ru.UserName, N'') AS RequestedByName
            FROM dbo.t_approval_task t
            LEFT JOIN dbo.m_user ru ON ru.UserId = t.RequestedBy
            WHERE t.Status = N'PENDING'
              AND (t.ApproverUserId = @userId OR (t.ApproverUserId IS NULL AND t.ApproverRole = @role))
            ORDER BY t.RequestedAt
            """,
            MapTask, ("@userId", u.UserId), ("@role", u.RoleCode));
    }

    /// <summary>自分が出した申請の一覧。</summary>
    public List<ApprovalTask> MyRequests(bool pendingOnly = false)
    {
        var u = _auth.CurrentUser;
        if (u is null) return new List<ApprovalTask>();

        return _db.Query(
            $"""
            SELECT t.*, ISNULL(ru.UserName, N'') AS RequestedByName
            FROM dbo.t_approval_task t
            LEFT JOIN dbo.m_user ru ON ru.UserId = t.RequestedBy
            WHERE t.RequestedBy = @userId
              {(pendingOnly ? "AND t.Status = N'PENDING'" : "")}
            ORDER BY t.RequestedAt DESC
            """,
            MapTask, ("@userId", u.UserId));
    }

    /// <summary>伝票 1 件分の承認履歴。</summary>
    public List<ApprovalHistory> GetHistory(string targetType, int targetId)
        => _db.Query(
            """
            SELECT h.*, ISNULL(u.UserName, N'') AS ActedByName
            FROM dbo.t_approval_history h
            LEFT JOIN dbo.m_user u ON u.UserId = h.ActedBy
            WHERE h.TargetType = @type AND h.TargetId = @id
            ORDER BY h.HistoryId
            """,
            r => new ApprovalHistory
            {
                HistoryId = r.GetInt("HistoryId"),
                TargetType = r.GetStr("TargetType"),
                TargetId = r.GetInt("TargetId"),
                StepNo = r.GetInt("StepNo"),
                Action = r.GetStr("Action"),
                ActedBy = r.GetInt("ActedBy"),
                ActedByName = r.GetStr("ActedByName"),
                ActedAt = r.GetDate("ActedAt"),
                Comment = r.GetStrOrNull("Comment"),
            },
            ("@type", targetType), ("@id", targetId));

    /// <summary>伝票 1 件について、いま承認待ちのタスク。無ければ null。</summary>
    public ApprovalTask? GetPendingTask(string targetType, int targetId)
        => _db.QueryFirst(
            """
            SELECT TOP (1) t.*, ISNULL(ru.UserName, N'') AS RequestedByName
            FROM dbo.t_approval_task t
            LEFT JOIN dbo.m_user ru ON ru.UserId = t.RequestedBy
            WHERE t.TargetType = @type AND t.TargetId = @id AND t.Status = N'PENDING'
            ORDER BY t.StepNo
            """,
            MapTask, ("@type", targetType), ("@id", targetId));
}
