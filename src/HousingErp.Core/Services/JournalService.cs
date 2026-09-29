using Microsoft.Data.SqlClient;
using HousingErp.Core.Data;
using HousingErp.Core.Models;

namespace HousingErp.Core.Services;

/// <summary>
/// 仕訳。請求・入金・支払・原価計上から自動で起こすほか、手入力もできる。
/// 貸借が一致しない仕訳は登録できない。
/// </summary>
public sealed class JournalService
{
    private readonly Database _db;

    public JournalService(Database db) => _db = db;

    /*----------------------------------------------------------------
     * 登録
     *--------------------------------------------------------------*/

    public int Create(Journal journal) =>
        _db.InTransaction((con, tx) => Create(con, tx, journal));

    public static int Create(SqlConnection con, SqlTransaction tx, Journal journal)
    {
        if (journal.Lines.Count == 0)
            throw new InvalidOperationException("仕訳明細がありません。");

        var debit = journal.Lines.Where(l => l.DebitCredit == "D").Sum(l => l.Amount);
        var credit = journal.Lines.Where(l => l.DebitCredit == "C").Sum(l => l.Amount);
        if (debit != credit)
            throw new InvalidOperationException($"貸借が一致していません。借方 {debit:N0} 円 / 貸方 {credit:N0} 円");

        if (string.IsNullOrWhiteSpace(journal.JournalNo))
            journal.JournalNo = NumberGenerator.Next(con, tx, "JNL", journal.JournalDate);

        journal.TotalAmount = debit;

        var journalId = Database.InsertReturningId(con, tx,
            """
            INSERT INTO dbo.t_journal
                (JournalNo, JournalDate, SegmentCode, SourceType, SourceId, Summary, TotalAmount, Status, CreatedBy)
            VALUES
                (@no, @date, @seg, @srcType, @srcId, @summary, @total, @status, @by);
            SELECT SCOPE_IDENTITY();
            """,
            ("@no", journal.JournalNo), ("@date", journal.JournalDate), ("@seg", journal.SegmentCode),
            ("@srcType", journal.SourceType), ("@srcId", journal.SourceId), ("@summary", journal.Summary),
            ("@total", journal.TotalAmount), ("@status", journal.Status), ("@by", journal.CreatedBy));

        var lineNo = 0;
        foreach (var line in journal.Lines)
        {
            lineNo++;
            Database.Execute(con, tx,
                """
                INSERT INTO dbo.t_journal_line
                    (JournalId, LineNumber, DebitCredit, AccountId, Amount, TaxClassId, TaxAmount,
                     PartnerId, DepartmentId, Note)
                VALUES
                    (@jid, @lineNo, @dc, @account, @amount, @tax, @taxAmount, @partner, @dept, @note)
                """,
                ("@jid", journalId), ("@lineNo", lineNo), ("@dc", line.DebitCredit),
                ("@account", line.AccountId), ("@amount", line.Amount), ("@tax", line.TaxClassId),
                ("@taxAmount", line.TaxAmount), ("@partner", line.PartnerId),
                ("@dept", line.DepartmentId), ("@note", line.Note));
        }

        journal.JournalId = journalId;
        return journalId;
    }

    /// <summary>仕訳を取り消す。元の行は消さずに状態だけ変える。</summary>
    public void Cancel(int journalId) => _db.Execute(
        "UPDATE dbo.t_journal SET Status = N'CANCELED' WHERE JournalId = @id", ("@id", journalId));

    /*----------------------------------------------------------------
     * 参照
     *--------------------------------------------------------------*/

    public List<Journal> Search(DateTime? from, DateTime? to, string? segmentCode, string? keyword)
        => _db.Query(
            """
            SELECT TOP (1000) *
            FROM dbo.t_journal
            WHERE (@from IS NULL OR JournalDate >= @from)
              AND (@to   IS NULL OR JournalDate <= @to)
              AND (@seg  IS NULL OR SegmentCode = @seg)
              AND (@kw   IS NULL OR Summary LIKE @kw OR JournalNo LIKE @kw)
            ORDER BY JournalDate DESC, JournalId DESC
            """,
            MapJournal,
            ("@from", from), ("@to", to),
            ("@seg", string.IsNullOrWhiteSpace(segmentCode) ? null : segmentCode),
            ("@kw", string.IsNullOrWhiteSpace(keyword) ? null : $"%{keyword}%"));

    public Journal? Get(int journalId)
    {
        var journal = _db.QueryFirst("SELECT * FROM dbo.t_journal WHERE JournalId = @id",
                                     MapJournal, ("@id", journalId));
        if (journal is null) return null;
        journal.Lines = GetLines(journalId);
        return journal;
    }

    public List<JournalLine> GetLines(int journalId) => _db.Query(
        """
        SELECT l.*, a.AccountCode, a.AccountName
        FROM dbo.t_journal_line l
        INNER JOIN dbo.m_account a ON a.AccountId = l.AccountId
        WHERE l.JournalId = @id
        ORDER BY l.LineNumber
        """,
        r => new JournalLine
        {
            LineId = r.GetInt("LineId"),
            JournalId = r.GetInt("JournalId"),
            LineNumber = r.GetInt("LineNumber"),
            DebitCredit = r.GetStr("DebitCredit"),
            AccountId = r.GetInt("AccountId"),
            AccountCode = r.GetStr("AccountCode"),
            AccountName = r.GetStr("AccountName"),
            Amount = r.GetDec("Amount"),
            TaxClassId = r.GetIntOrNull("TaxClassId"),
            TaxAmount = r.GetDec("TaxAmount"),
            PartnerId = r.GetIntOrNull("PartnerId"),
            DepartmentId = r.GetIntOrNull("DepartmentId"),
            Note = r.GetStrOrNull("Note"),
        },
        ("@id", journalId));

    private static Journal MapJournal(SqlDataReader r) => new()
    {
        JournalId = r.GetInt("JournalId"),
        JournalNo = r.GetStr("JournalNo"),
        JournalDate = r.GetDate("JournalDate"),
        SegmentCode = r.GetStrOrNull("SegmentCode"),
        SourceType = r.GetStrOrNull("SourceType"),
        SourceId = r.GetIntOrNull("SourceId"),
        Summary = r.GetStr("Summary"),
        TotalAmount = r.GetDec("TotalAmount"),
        Status = r.GetStr("Status"),
        CreatedBy = r.GetIntOrNull("CreatedBy"),
        CreatedAt = r.GetDate("CreatedAt"),
    };

    /// <summary>試算表。期間内の科目別の借方・貸方合計。</summary>
    public List<(string AccountCode, string AccountName, string AccountType, decimal Debit, decimal Credit)>
        TrialBalance(DateTime from, DateTime to, string? segmentCode = null)
        => _db.Query(
            """
            SELECT a.AccountCode, a.AccountName, a.AccountType,
                   SUM(CASE WHEN l.DebitCredit = N'D' THEN l.Amount ELSE 0 END) AS Debit,
                   SUM(CASE WHEN l.DebitCredit = N'C' THEN l.Amount ELSE 0 END) AS Credit
            FROM dbo.t_journal j
            INNER JOIN dbo.t_journal_line l ON l.JournalId = j.JournalId
            INNER JOIN dbo.m_account a      ON a.AccountId = l.AccountId
            WHERE j.Status = N'FIXED'
              AND j.JournalDate BETWEEN @from AND @to
              AND (@seg IS NULL OR j.SegmentCode = @seg)
            GROUP BY a.AccountCode, a.AccountName, a.AccountType
            ORDER BY a.AccountCode
            """,
            r => (r.GetStr("AccountCode"), r.GetStr("AccountName"), r.GetStr("AccountType"),
                  r.GetDec("Debit"), r.GetDec("Credit")),
            ("@from", from), ("@to", to),
            ("@seg", string.IsNullOrWhiteSpace(segmentCode) ? null : segmentCode));
}
