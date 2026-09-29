using Microsoft.Data.SqlClient;
using HousingErp.Core.Data;
using HousingErp.Core.Models;

namespace HousingErp.Core.Services;

/// <summary>
/// 請求。5 事業すべての売上請求をここに集約する。
///
/// 明細から税額と合計を組み立て、同時に売上の仕訳 (売掛金 / 売上高・仮受消費税) を起こす。
/// 入金の消込は ReceiptService が行い、その結果が ReceivedAmount と Status に返ってくる。
/// </summary>
public sealed class InvoiceService
{
    private readonly Database _db;
    private readonly MasterService _master;

    public InvoiceService(Database db, MasterService master)
    {
        _db = db;
        _master = master;
    }

    /*----------------------------------------------------------------
     * 登録
     *--------------------------------------------------------------*/

    /// <summary>請求を登録し、売上の仕訳を起こす。戻り値は請求 ID。</summary>
    public int Create(Invoice invoice, int? createdBy = null, bool createJournal = true)
        => _db.InTransaction((con, tx) => Create(con, tx, invoice, _master.GetTaxClasses(),
                                                 _master.GetAccounts(false), createdBy, createJournal));

    public static int Create(SqlConnection con, SqlTransaction tx, Invoice invoice,
                             IReadOnlyList<TaxClass> taxClasses, IReadOnlyList<Account> accounts,
                             int? createdBy, bool createJournal)
    {
        if (invoice.Lines.Count == 0)
            throw new InvalidOperationException("請求明細がありません。");

        FillTotals(invoice, taxClasses);

        if (string.IsNullOrWhiteSpace(invoice.InvoiceNo))
            invoice.InvoiceNo = NumberGenerator.Next(con, tx, "INV", invoice.InvoiceDate);

        invoice.DueDate ??= EndOfNextMonth(invoice.InvoiceDate);

        var invoiceId = Database.InsertReturningId(con, tx,
            """
            INSERT INTO dbo.t_invoice
                (InvoiceNo, InvoiceDate, SegmentCode, SourceType, SourceId, PartnerId, BillingYm,
                 Subject, SubTotal, TaxAmount, TotalAmount, ReceivedAmount, DueDate, Status, Remarks, CreatedBy)
            VALUES
                (@no, @date, @seg, @srcType, @srcId, @partner, @ym,
                 @subject, @sub, @tax, @total, 0, @due, N'OPEN', @remarks, @by);
            SELECT SCOPE_IDENTITY();
            """,
            ("@no", invoice.InvoiceNo), ("@date", invoice.InvoiceDate), ("@seg", invoice.SegmentCode),
            ("@srcType", invoice.SourceType), ("@srcId", invoice.SourceId), ("@partner", invoice.PartnerId),
            ("@ym", invoice.BillingYm), ("@subject", invoice.Subject), ("@sub", invoice.SubTotal),
            ("@tax", invoice.TaxAmount), ("@total", invoice.TotalAmount), ("@due", invoice.DueDate),
            ("@remarks", invoice.Remarks), ("@by", createdBy));

        invoice.InvoiceId = invoiceId;

        var lineNo = 0;
        foreach (var line in invoice.Lines)
        {
            lineNo++;
            line.LineNumber = lineNo;
            Database.Execute(con, tx,
                """
                INSERT INTO dbo.t_invoice_line
                    (InvoiceId, LineNumber, ItemId, ItemName, Quantity, UnitName, UnitPrice,
                     Amount, TaxClassId, TaxAmount, AccountId, Note)
                VALUES
                    (@iid, @lineNo, @item, @name, @qty, @unit, @price, @amount, @tax, @taxAmount, @account, @note)
                """,
                ("@iid", invoiceId), ("@lineNo", lineNo), ("@item", line.ItemId), ("@name", line.ItemName),
                ("@qty", line.Quantity), ("@unit", line.UnitName), ("@price", line.UnitPrice),
                ("@amount", line.Amount), ("@tax", line.TaxClassId), ("@taxAmount", line.TaxAmount),
                ("@account", line.AccountId), ("@note", line.Note));
        }

        if (createJournal)
        {
            var journalId = CreateSalesJournal(con, tx, invoice, accounts, createdBy);
            Database.Execute(con, tx, "UPDATE dbo.t_invoice SET JournalId = @jid WHERE InvoiceId = @id",
                             ("@jid", journalId), ("@id", invoiceId));
            invoice.JournalId = journalId;
        }

        return invoiceId;
    }

    /// <summary>明細から税抜合計・消費税・税込合計を埋める。税率ごとに 1 回だけ端数処理する。</summary>
    public static void FillTotals(Invoice invoice, IReadOnlyList<TaxClass> taxClasses)
    {
        var map = taxClasses.ToDictionary(t => t.TaxClassId);

        foreach (var line in invoice.Lines)
        {
            if (line.Amount == 0) line.Amount = Math.Round(line.Quantity * line.UnitPrice, 0);
        }

        var breakdown = TaxCalculator.Calculate(invoice.Lines.Select(l =>
            (l.Amount, Tax: l.TaxClassId.HasValue && map.TryGetValue(l.TaxClassId.Value, out var t) ? t : null)));

        // 明細ごとの税額は内訳の按分として持たせる (合計は必ず税率単位の税額と一致させる)
        foreach (var group in breakdown)
        {
            var lines = invoice.Lines.Where(l =>
            {
                var rate = l.TaxClassId.HasValue && map.TryGetValue(l.TaxClassId.Value, out var t) && !t.IsNonTaxable
                    ? t.TaxRate : 0m;
                return rate == group.TaxRate;
            }).ToList();

            if (lines.Count == 0) continue;

            var remaining = group.TaxAmount;
            for (var i = 0; i < lines.Count; i++)
            {
                if (i == lines.Count - 1)
                {
                    lines[i].TaxAmount = remaining;
                }
                else
                {
                    var share = group.TaxableAmount == 0
                        ? 0
                        : Math.Truncate(group.TaxAmount * lines[i].Amount / group.TaxableAmount);
                    lines[i].TaxAmount = share;
                    remaining -= share;
                }
            }
        }

        invoice.SubTotal = invoice.Lines.Sum(l => l.Amount);
        invoice.TaxAmount = breakdown.Sum(b => b.TaxAmount);
        invoice.TotalAmount = invoice.SubTotal + invoice.TaxAmount;
    }

    /// <summary>請求の支払期日。既定は翌月末。</summary>
    public static DateTime EndOfNextMonth(DateTime baseDate)
    {
        var next = baseDate.AddMonths(1);
        return new DateTime(next.Year, next.Month, DateTime.DaysInMonth(next.Year, next.Month));
    }

    /// <summary>売上計上の仕訳。借方 : 売掛金 / 貸方 : 各売上科目 + 仮受消費税。</summary>
    private static int CreateSalesJournal(SqlConnection con, SqlTransaction tx, Invoice invoice,
                                          IReadOnlyList<Account> accounts, int? createdBy)
    {
        var receivable = accounts.First(a => a.AccountCode == "1130");   // 売掛金
        var taxPayable = accounts.First(a => a.AccountCode == "2410");   // 仮受消費税
        var defaultSales = accounts.First(a => a.AccountCode == "4110"); // 不動産売上高

        var journal = new Journal
        {
            JournalDate = invoice.InvoiceDate,
            SegmentCode = invoice.SegmentCode,
            SourceType = "INVOICE",
            SourceId = invoice.InvoiceId,
            Summary = $"{invoice.Subject} ({invoice.InvoiceNo})",
            CreatedBy = createdBy,
        };

        journal.Lines.Add(new JournalLine
        {
            DebitCredit = "D",
            AccountId = receivable.AccountId,
            Amount = invoice.TotalAmount,
            PartnerId = invoice.PartnerId,
            Note = invoice.Subject,
        });

        foreach (var group in invoice.Lines.GroupBy(l => l.AccountId ?? defaultSales.AccountId))
        {
            journal.Lines.Add(new JournalLine
            {
                DebitCredit = "C",
                AccountId = group.Key,
                Amount = group.Sum(l => l.Amount),
                PartnerId = invoice.PartnerId,
                Note = invoice.Subject,
            });
        }

        if (invoice.TaxAmount > 0)
        {
            journal.Lines.Add(new JournalLine
            {
                DebitCredit = "C",
                AccountId = taxPayable.AccountId,
                Amount = invoice.TaxAmount,
                PartnerId = invoice.PartnerId,
                Note = "消費税",
            });
        }

        return JournalService.Create(con, tx, journal);
    }

    /*----------------------------------------------------------------
     * 参照
     *--------------------------------------------------------------*/

    public List<Invoice> Search(string? segmentCode = null, string? status = null, int? partnerId = null,
                                string? billingYm = null, DateTime? from = null, DateTime? to = null,
                                string? keyword = null, bool unpaidOnly = false)
        => _db.Query(
            """
            SELECT TOP (1000) i.*, p.PartnerName, g.SegmentName
            FROM dbo.t_invoice i
            INNER JOIN dbo.m_partner p ON p.PartnerId  = i.PartnerId
            INNER JOIN dbo.m_segment g ON g.SegmentCode = i.SegmentCode
            WHERE (@seg IS NULL OR i.SegmentCode = @seg)
              AND (@status IS NULL OR i.Status = @status)
              AND (@partner IS NULL OR i.PartnerId = @partner)
              AND (@ym IS NULL OR i.BillingYm = @ym)
              AND (@from IS NULL OR i.InvoiceDate >= @from)
              AND (@to   IS NULL OR i.InvoiceDate <= @to)
              AND (@kw IS NULL OR i.Subject LIKE @kw OR i.InvoiceNo LIKE @kw OR p.PartnerName LIKE @kw)
              AND (@unpaid = 0 OR i.Status IN (N'OPEN', N'PARTIAL'))
            ORDER BY i.InvoiceDate DESC, i.InvoiceId DESC
            """,
            MapInvoice,
            ("@seg", Nz(segmentCode)), ("@status", Nz(status)), ("@partner", partnerId),
            ("@ym", Nz(billingYm)), ("@from", from), ("@to", to),
            ("@kw", string.IsNullOrWhiteSpace(keyword) ? null : $"%{keyword}%"),
            ("@unpaid", unpaidOnly));

    private static object? Nz(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    public Invoice? Get(int invoiceId)
    {
        var invoice = _db.QueryFirst(
            """
            SELECT i.*, p.PartnerName, g.SegmentName
            FROM dbo.t_invoice i
            INNER JOIN dbo.m_partner p ON p.PartnerId  = i.PartnerId
            INNER JOIN dbo.m_segment g ON g.SegmentCode = i.SegmentCode
            WHERE i.InvoiceId = @id
            """,
            MapInvoice, ("@id", invoiceId));

        if (invoice is null) return null;
        invoice.Lines = GetLines(invoiceId);
        return invoice;
    }

    public List<InvoiceLine> GetLines(int invoiceId) => _db.Query(
        "SELECT * FROM dbo.t_invoice_line WHERE InvoiceId = @id ORDER BY LineNumber",
        r => new InvoiceLine
        {
            LineId = r.GetInt("LineId"),
            InvoiceId = r.GetInt("InvoiceId"),
            LineNumber = r.GetInt("LineNumber"),
            ItemId = r.GetIntOrNull("ItemId"),
            ItemName = r.GetStr("ItemName"),
            Quantity = r.GetDec("Quantity"),
            UnitName = r.GetStrOrNull("UnitName"),
            UnitPrice = r.GetDec("UnitPrice"),
            Amount = r.GetDec("Amount"),
            TaxClassId = r.GetIntOrNull("TaxClassId"),
            TaxAmount = r.GetDec("TaxAmount"),
            AccountId = r.GetIntOrNull("AccountId"),
            Note = r.GetStrOrNull("Note"),
        },
        ("@id", invoiceId));

    internal static Invoice MapInvoice(SqlDataReader r) => new()
    {
        InvoiceId = r.GetInt("InvoiceId"),
        InvoiceNo = r.GetStr("InvoiceNo"),
        InvoiceDate = r.GetDate("InvoiceDate"),
        SegmentCode = r.GetStr("SegmentCode"),
        SegmentName = r.HasColumn("SegmentName") ? r.GetStr("SegmentName") : "",
        SourceType = r.GetStr("SourceType"),
        SourceId = r.GetIntOrNull("SourceId"),
        PartnerId = r.GetInt("PartnerId"),
        PartnerName = r.HasColumn("PartnerName") ? r.GetStr("PartnerName") : "",
        BillingYm = r.GetStrOrNull("BillingYm"),
        Subject = r.GetStr("Subject"),
        SubTotal = r.GetDec("SubTotal"),
        TaxAmount = r.GetDec("TaxAmount"),
        TotalAmount = r.GetDec("TotalAmount"),
        ReceivedAmount = r.GetDec("ReceivedAmount"),
        DueDate = r.GetDateOrNull("DueDate"),
        Status = r.GetStr("Status"),
        JournalId = r.GetIntOrNull("JournalId"),
        Remarks = r.GetStrOrNull("Remarks"),
    };

    /// <summary>滞納一覧 (支払期日を過ぎた未入金)。</summary>
    public List<ArrearsRow> GetArrears(string? segmentCode = null, int minOverdueDays = 1) => _db.Query(
        """
        SELECT * FROM dbo.v_arrears
        WHERE (@seg IS NULL OR SegmentCode = @seg)
          AND OverdueDays >= @days
        ORDER BY OverdueDays DESC, UnpaidAmount DESC
        """,
        r => new ArrearsRow
        {
            InvoiceId = r.GetInt("InvoiceId"),
            InvoiceNo = r.GetStr("InvoiceNo"),
            SegmentCode = r.GetStr("SegmentCode"),
            SegmentName = r.GetStr("SegmentName"),
            PartnerId = r.GetInt("PartnerId"),
            PartnerName = r.GetStr("PartnerName"),
            BillingYm = r.GetStrOrNull("BillingYm"),
            Subject = r.GetStr("Subject"),
            TotalAmount = r.GetDec("TotalAmount"),
            ReceivedAmount = r.GetDec("ReceivedAmount"),
            UnpaidAmount = r.GetDec("UnpaidAmount"),
            DueDate = r.GetDateOrNull("DueDate"),
            OverdueDays = r.GetInt("OverdueDays"),
        },
        ("@seg", Nz(segmentCode)), ("@days", minOverdueDays));

    /// <summary>請求の取消。入金が付いている請求は取り消せない。</summary>
    public void Cancel(int invoiceId) => _db.InTransaction((con, tx) =>
    {
        var received = Database.Scalar(con, tx,
            "SELECT ReceivedAmount FROM dbo.t_invoice WHERE InvoiceId = @id", ("@id", invoiceId));
        if (received is not null && Convert.ToDecimal(received) > 0)
            throw new InvalidOperationException("入金済の請求は取り消せません。先に入金を取り消してください。");

        Database.Execute(con, tx, "UPDATE dbo.t_invoice SET Status = N'CANCELED' WHERE InvoiceId = @id",
                         ("@id", invoiceId));
        Database.Execute(con, tx,
            """
            UPDATE j SET Status = N'CANCELED'
            FROM dbo.t_journal j
            INNER JOIN dbo.t_invoice i ON i.JournalId = j.JournalId
            WHERE i.InvoiceId = @id
            """,
            ("@id", invoiceId));
    });

    /// <summary>月次請求をまとめて作るときに、二重作成を避けるための存在チェック。</summary>
    public bool Exists(string sourceType, int sourceId, string billingYm)
        => _db.Scalar(
            """
            SELECT COUNT(*) FROM dbo.t_invoice
            WHERE SourceType = @type AND SourceId = @id AND BillingYm = @ym AND Status <> N'CANCELED'
            """,
            ("@type", sourceType), ("@id", sourceId), ("@ym", billingYm)) is int c && c > 0;
}
