using Microsoft.Data.SqlClient;
using HousingErp.Core.Data;
using HousingErp.Core.Models;

namespace HousingErp.Core.Services;

/// <summary>
/// 入金と消込。
///
/// 入金 1 件を、未入金の請求へ充当していく。手で選ぶこともできるし、
/// 取引先の古い請求から自動で充てることもできる (賃料や施設利用料のように
/// 毎月同じ金額が振り込まれる事業では自動消込が現実的)。
/// </summary>
public sealed class ReceiptService
{
    private readonly Database _db;
    private readonly MasterService _master;

    public ReceiptService(Database db, MasterService master)
    {
        _db = db;
        _master = master;
    }

    /*----------------------------------------------------------------
     * 登録と消込
     *--------------------------------------------------------------*/

    /// <summary>
    /// 入金を登録し、指定された請求へ充当する。
    /// applications が空なら、その取引先の古い請求から自動で充てる。
    /// </summary>
    public int Create(Receipt receipt, IEnumerable<(int InvoiceId, decimal Amount)>? applications = null,
                      int? createdBy = null, bool createJournal = true)
    {
        var accounts = _master.GetAccounts(false);

        return _db.InTransaction((con, tx) =>
        {
            if (string.IsNullOrWhiteSpace(receipt.ReceiptNo))
                receipt.ReceiptNo = NumberGenerator.Next(con, tx, "RCP", receipt.ReceiptDate);

            var receiptId = Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.t_receipt
                    (ReceiptNo, ReceiptDate, PartnerId, PayerName, Amount, AppliedAmount,
                     Method, BankName, SegmentCode, Remarks, CreatedBy)
                VALUES
                    (@no, @date, @partner, @payer, @amount, 0, @method, @bank, @seg, @remarks, @by);
                SELECT SCOPE_IDENTITY();
                """,
                ("@no", receipt.ReceiptNo), ("@date", receipt.ReceiptDate), ("@partner", receipt.PartnerId),
                ("@payer", receipt.PayerName), ("@amount", receipt.Amount), ("@method", receipt.Method),
                ("@bank", receipt.BankName), ("@seg", receipt.SegmentCode),
                ("@remarks", receipt.Remarks), ("@by", createdBy));

            receipt.ReceiptId = receiptId;

            var targets = applications?.ToList()
                          ?? AutoMatch(con, tx, receipt.PartnerId, receipt.Amount);

            var applied = 0m;
            foreach (var (invoiceId, amount) in targets)
            {
                if (amount <= 0) continue;
                Apply(con, tx, receiptId, invoiceId, amount);
                applied += amount;
            }

            Database.Execute(con, tx,
                "UPDATE dbo.t_receipt SET AppliedAmount = @applied WHERE ReceiptId = @id",
                ("@applied", applied), ("@id", receiptId));
            receipt.AppliedAmount = applied;

            if (createJournal)
            {
                var journalId = CreateReceiptJournal(con, tx, receipt, accounts, createdBy);
                Database.Execute(con, tx, "UPDATE dbo.t_receipt SET JournalId = @jid WHERE ReceiptId = @id",
                                 ("@jid", journalId), ("@id", receiptId));
                receipt.JournalId = journalId;
            }

            return receiptId;
        });
    }

    /// <summary>取引先の未入金の請求を、期日の古い順に埋めていく。</summary>
    private static List<(int InvoiceId, decimal Amount)> AutoMatch(
        SqlConnection con, SqlTransaction tx, int partnerId, decimal amount)
    {
        var open = Database.Query(con, tx,
            """
            SELECT InvoiceId, TotalAmount - ReceivedAmount AS Unpaid
            FROM dbo.t_invoice
            WHERE PartnerId = @partner AND Status IN (N'OPEN', N'PARTIAL')
            ORDER BY ISNULL(DueDate, InvoiceDate), InvoiceId
            """,
            r => (InvoiceId: r.GetInt("InvoiceId"), Unpaid: r.GetDec("Unpaid")),
            ("@partner", partnerId));

        var result = new List<(int, decimal)>();
        var remaining = amount;
        foreach (var (invoiceId, unpaid) in open)
        {
            if (remaining <= 0) break;
            var apply = Math.Min(remaining, unpaid);
            if (apply <= 0) continue;
            result.Add((invoiceId, apply));
            remaining -= apply;
        }
        return result;
    }

    /// <summary>消込 1 件分。請求側の入金額と状態も更新する。</summary>
    private static void Apply(SqlConnection con, SqlTransaction tx, int receiptId, int invoiceId, decimal amount)
    {
        Database.Execute(con, tx,
            "INSERT INTO dbo.t_receipt_detail (ReceiptId, InvoiceId, AppliedAmount) VALUES (@r, @i, @a)",
            ("@r", receiptId), ("@i", invoiceId), ("@a", amount));

        Database.Execute(con, tx,
            """
            UPDATE dbo.t_invoice
            SET ReceivedAmount = ReceivedAmount + @a,
                Status = CASE WHEN ReceivedAmount + @a >= TotalAmount THEN N'PAID'
                              WHEN ReceivedAmount + @a > 0            THEN N'PARTIAL'
                              ELSE Status END
            WHERE InvoiceId = @i
            """,
            ("@a", amount), ("@i", invoiceId));

        // 戸建の資金計画に紐づく請求なら、入金実績も合わせて更新する
        Database.Execute(con, tx,
            """
            UPDATE s
            SET ReceivedAmount = i.ReceivedAmount,
                ReceivedDate   = CASE WHEN i.Status = N'PAID' THEN CAST(SYSDATETIME() AS DATE) ELSE s.ReceivedDate END,
                Status         = CASE WHEN i.Status = N'PAID' THEN N'RECEIVED' ELSE N'BILLED' END
            FROM dbo.t_contract_schedule s
            INNER JOIN dbo.t_invoice i ON i.InvoiceId = s.InvoiceId
            WHERE s.InvoiceId = @i
            """,
            ("@i", invoiceId));
    }

    /// <summary>入金の仕訳。借方 : 普通預金 / 貸方 : 売掛金。</summary>
    private static int CreateReceiptJournal(SqlConnection con, SqlTransaction tx, Receipt receipt,
                                            IReadOnlyList<Account> accounts, int? createdBy)
    {
        var bank = accounts.First(a => a.AccountCode == (receipt.Method == "CASH" ? "1110" : "1120"));
        var receivable = accounts.First(a => a.AccountCode == "1130");

        var journal = new Journal
        {
            JournalDate = receipt.ReceiptDate,
            SegmentCode = receipt.SegmentCode,
            SourceType = "RECEIPT",
            SourceId = receipt.ReceiptId,
            Summary = $"入金 {receipt.PayerName ?? receipt.PartnerName} ({receipt.ReceiptNo})",
            CreatedBy = createdBy,
        };

        journal.Lines.Add(new JournalLine
        {
            DebitCredit = "D", AccountId = bank.AccountId, Amount = receipt.Amount,
            PartnerId = receipt.PartnerId, Note = receipt.PayerName,
        });
        journal.Lines.Add(new JournalLine
        {
            DebitCredit = "C", AccountId = receivable.AccountId, Amount = receipt.Amount,
            PartnerId = receipt.PartnerId, Note = "売掛金の回収",
        });

        return JournalService.Create(con, tx, journal);
    }

    /// <summary>入金の取消。消込も戻す。</summary>
    public void Cancel(int receiptId) => _db.InTransaction((con, tx) =>
    {
        var details = Database.Query(con, tx,
            "SELECT InvoiceId, AppliedAmount FROM dbo.t_receipt_detail WHERE ReceiptId = @id",
            r => (InvoiceId: r.GetInt("InvoiceId"), Amount: r.GetDec("AppliedAmount")),
            ("@id", receiptId));

        foreach (var (invoiceId, amount) in details)
        {
            Database.Execute(con, tx,
                """
                UPDATE dbo.t_invoice
                SET ReceivedAmount = ReceivedAmount - @a,
                    Status = CASE WHEN ReceivedAmount - @a <= 0 THEN N'OPEN'
                                  WHEN ReceivedAmount - @a < TotalAmount THEN N'PARTIAL'
                                  ELSE N'PAID' END
                WHERE InvoiceId = @i
                """,
                ("@a", amount), ("@i", invoiceId));
        }

        Database.Execute(con, tx,
            """
            UPDATE j SET Status = N'CANCELED'
            FROM dbo.t_journal j
            INNER JOIN dbo.t_receipt rc ON rc.JournalId = j.JournalId
            WHERE rc.ReceiptId = @id
            """,
            ("@id", receiptId));

        Database.Execute(con, tx, "DELETE FROM dbo.t_receipt WHERE ReceiptId = @id", ("@id", receiptId));
    });

    /*----------------------------------------------------------------
     * 参照
     *--------------------------------------------------------------*/

    public List<Receipt> Search(DateTime? from = null, DateTime? to = null, int? partnerId = null,
                                string? segmentCode = null, bool unappliedOnly = false)
        => _db.Query(
            """
            SELECT TOP (1000) r.*, p.PartnerName
            FROM dbo.t_receipt r
            INNER JOIN dbo.m_partner p ON p.PartnerId = r.PartnerId
            WHERE (@from IS NULL OR r.ReceiptDate >= @from)
              AND (@to   IS NULL OR r.ReceiptDate <= @to)
              AND (@partner IS NULL OR r.PartnerId = @partner)
              AND (@seg IS NULL OR r.SegmentCode = @seg)
              AND (@unapplied = 0 OR r.AppliedAmount < r.Amount)
            ORDER BY r.ReceiptDate DESC, r.ReceiptId DESC
            """,
            r => new Receipt
            {
                ReceiptId = r.GetInt("ReceiptId"),
                ReceiptNo = r.GetStr("ReceiptNo"),
                ReceiptDate = r.GetDate("ReceiptDate"),
                PartnerId = r.GetInt("PartnerId"),
                PartnerName = r.GetStr("PartnerName"),
                PayerName = r.GetStrOrNull("PayerName"),
                Amount = r.GetDec("Amount"),
                AppliedAmount = r.GetDec("AppliedAmount"),
                Method = r.GetStr("Method"),
                BankName = r.GetStrOrNull("BankName"),
                SegmentCode = r.GetStrOrNull("SegmentCode"),
                JournalId = r.GetIntOrNull("JournalId"),
                Remarks = r.GetStrOrNull("Remarks"),
            },
            ("@from", from), ("@to", to), ("@partner", partnerId),
            ("@seg", string.IsNullOrWhiteSpace(segmentCode) ? null : segmentCode),
            ("@unapplied", unappliedOnly));

    public List<ReceiptDetail> GetDetails(int receiptId) => _db.Query(
        """
        SELECT d.*, i.InvoiceNo
        FROM dbo.t_receipt_detail d
        INNER JOIN dbo.t_invoice i ON i.InvoiceId = d.InvoiceId
        WHERE d.ReceiptId = @id
        ORDER BY d.DetailId
        """,
        r => new ReceiptDetail
        {
            DetailId = r.GetInt("DetailId"),
            ReceiptId = r.GetInt("ReceiptId"),
            InvoiceId = r.GetInt("InvoiceId"),
            InvoiceNo = r.GetStr("InvoiceNo"),
            AppliedAmount = r.GetDec("AppliedAmount"),
        },
        ("@id", receiptId));
}
