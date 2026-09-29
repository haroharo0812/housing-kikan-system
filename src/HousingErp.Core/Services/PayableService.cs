using Microsoft.Data.SqlClient;
using HousingErp.Core.Data;
using HousingErp.Core.Models;

namespace HousingErp.Core.Services;

/// <summary>
/// 支払管理。原価計上 (協力業者からの請求) を買掛金として立て、支払日にまとめて消し込む。
/// 支払条件 (締日・支払月数・支払日) は取引先マスタから取る。
/// </summary>
public sealed class PayableService
{
    private readonly Database _db;
    private readonly MasterService _master;

    public PayableService(Database db, MasterService master)
    {
        _db = db;
        _master = master;
    }

    /*----------------------------------------------------------------
     * 債務の計上
     *--------------------------------------------------------------*/

    public int Create(Payable payable, int? createdBy = null, bool createJournal = true)
    {
        var accounts = _master.GetAccounts(false);
        var partner = _master.GetPartner(payable.PartnerId);

        return _db.InTransaction((con, tx) =>
        {
            if (string.IsNullOrWhiteSpace(payable.PayableNo))
                payable.PayableNo = NumberGenerator.Next(con, tx, "PAY", payable.PayableDate);

            payable.TotalAmount = payable.Amount + payable.TaxAmount;
            payable.DueDate ??= CalcDueDate(payable.PayableDate, partner);

            var payableId = Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.t_payable
                    (PayableNo, PayableDate, PartnerId, SegmentCode, SourceType, SourceId, Subject,
                     Amount, TaxAmount, TotalAmount, PaidAmount, DueDate, Status, CreatedBy)
                VALUES
                    (@no, @date, @partner, @seg, @srcType, @srcId, @subject,
                     @amount, @tax, @total, 0, @due, N'OPEN', @by);
                SELECT SCOPE_IDENTITY();
                """,
                ("@no", payable.PayableNo), ("@date", payable.PayableDate), ("@partner", payable.PartnerId),
                ("@seg", payable.SegmentCode), ("@srcType", payable.SourceType), ("@srcId", payable.SourceId),
                ("@subject", payable.Subject), ("@amount", payable.Amount), ("@tax", payable.TaxAmount),
                ("@total", payable.TotalAmount), ("@due", payable.DueDate), ("@by", createdBy));

            payable.PayableId = payableId;

            if (createJournal)
            {
                var journalId = CreateCostJournal(con, tx, payable, accounts, createdBy);
                Database.Execute(con, tx, "UPDATE dbo.t_payable SET JournalId = @jid WHERE PayableId = @id",
                                 ("@jid", journalId), ("@id", payableId));
                payable.JournalId = journalId;
            }

            return payableId;
        });
    }

    /// <summary>
    /// 支払期日。取引先の「締日 → 何か月後 → 支払日」で決める。
    /// 締日を過ぎていれば翌月締めとして扱う。
    /// </summary>
    public static DateTime CalcDueDate(DateTime baseDate, Partner? partner)
    {
        var closingDay = partner?.ClosingDay ?? 31;
        var months = partner?.PaymentMonths ?? 1;
        var payDay = partner?.PaymentDay ?? 31;

        var closing = DayInMonth(baseDate.Year, baseDate.Month, closingDay);
        if (baseDate > closing) closing = closing.AddMonths(1);

        var target = closing.AddMonths(months);
        return DayInMonth(target.Year, target.Month, payDay);
    }

    private static DateTime DayInMonth(int year, int month, int day)
    {
        var last = DateTime.DaysInMonth(year, month);
        return new DateTime(year, month, Math.Min(day <= 0 ? last : day, last));
    }

    /// <summary>原価計上の仕訳。借方 : 原価科目 + 仮払消費税 / 貸方 : 買掛金。</summary>
    private static int CreateCostJournal(SqlConnection con, SqlTransaction tx, Payable payable,
                                         IReadOnlyList<Account> accounts, int? createdBy)
    {
        var payableAccount = accounts.First(a => a.AccountCode == "2110"); // 買掛金
        var taxAccount = accounts.First(a => a.AccountCode == "1410");     // 仮払消費税
        var costAccount = accounts.First(a => a.AccountCode == CostAccountCode(payable.SegmentCode));

        var journal = new Journal
        {
            JournalDate = payable.PayableDate,
            SegmentCode = payable.SegmentCode,
            SourceType = "COST",
            SourceId = payable.PayableId,
            Summary = $"{payable.Subject} ({payable.PayableNo})",
            CreatedBy = createdBy,
        };

        journal.Lines.Add(new JournalLine
        {
            DebitCredit = "D", AccountId = costAccount.AccountId, Amount = payable.Amount,
            PartnerId = payable.PartnerId, Note = payable.Subject,
        });

        if (payable.TaxAmount > 0)
        {
            journal.Lines.Add(new JournalLine
            {
                DebitCredit = "D", AccountId = taxAccount.AccountId, Amount = payable.TaxAmount,
                PartnerId = payable.PartnerId, Note = "消費税",
            });
        }

        journal.Lines.Add(new JournalLine
        {
            DebitCredit = "C", AccountId = payableAccount.AccountId, Amount = payable.TotalAmount,
            PartnerId = payable.PartnerId, Note = payable.Subject,
        });

        return JournalService.Create(con, tx, journal);
    }

    /// <summary>事業ごとの原価科目。</summary>
    private static string CostAccountCode(string? segmentCode) => segmentCode switch
    {
        "01" => "5120", // 完成工事原価
        "02" => "5130", // 外注費 (開発)
        "03" => "5160", // 賃貸原価
        "04" => "5170", // 施設運営原価
        "05" => "6140", // 修繕費
        _ => "5130",
    };

    /*----------------------------------------------------------------
     * 支払
     *--------------------------------------------------------------*/

    /// <summary>支払を登録し、指定された債務を消し込む。</summary>
    public int Pay(Payment payment, IEnumerable<int> payableIds, int? createdBy = null, bool createJournal = true)
    {
        var accounts = _master.GetAccounts(false);

        return _db.InTransaction((con, tx) =>
        {
            if (string.IsNullOrWhiteSpace(payment.PaymentNo))
                payment.PaymentNo = NumberGenerator.Next(con, tx, "PMT", payment.PaymentDate);

            var paymentId = Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.t_payment (PaymentNo, PaymentDate, PartnerId, Amount, Method, Remarks, CreatedBy)
                VALUES (@no, @date, @partner, @amount, @method, @remarks, @by);
                SELECT SCOPE_IDENTITY();
                """,
                ("@no", payment.PaymentNo), ("@date", payment.PaymentDate), ("@partner", payment.PartnerId),
                ("@amount", payment.Amount), ("@method", payment.Method),
                ("@remarks", payment.Remarks), ("@by", createdBy));

            payment.PaymentId = paymentId;

            var remaining = payment.Amount;
            foreach (var payableId in payableIds)
            {
                if (remaining <= 0) break;

                var unpaid = Database.Scalar(con, tx,
                    "SELECT TotalAmount - PaidAmount FROM dbo.t_payable WHERE PayableId = @id",
                    ("@id", payableId));
                if (unpaid is null) continue;

                var apply = Math.Min(remaining, Convert.ToDecimal(unpaid));
                if (apply <= 0) continue;

                Database.Execute(con, tx,
                    "INSERT INTO dbo.t_payment_detail (PaymentId, PayableId, AppliedAmount) VALUES (@p, @pa, @a)",
                    ("@p", paymentId), ("@pa", payableId), ("@a", apply));

                Database.Execute(con, tx,
                    """
                    UPDATE dbo.t_payable
                    SET PaidAmount = PaidAmount + @a,
                        Status = CASE WHEN PaidAmount + @a >= TotalAmount THEN N'PAID'
                                      WHEN PaidAmount + @a > 0            THEN N'PARTIAL'
                                      ELSE Status END
                    WHERE PayableId = @id
                    """,
                    ("@a", apply), ("@id", payableId));

                remaining -= apply;
            }

            if (createJournal)
            {
                var bank = accounts.First(a => a.AccountCode == (payment.Method == "CASH" ? "1110" : "1120"));
                var payableAccount = accounts.First(a => a.AccountCode == "2110");

                var journal = new Journal
                {
                    JournalDate = payment.PaymentDate,
                    SourceType = "PAYMENT",
                    SourceId = paymentId,
                    Summary = $"支払 ({payment.PaymentNo})",
                    CreatedBy = createdBy,
                };
                journal.Lines.Add(new JournalLine
                {
                    DebitCredit = "D", AccountId = payableAccount.AccountId,
                    Amount = payment.Amount, PartnerId = payment.PartnerId,
                });
                journal.Lines.Add(new JournalLine
                {
                    DebitCredit = "C", AccountId = bank.AccountId,
                    Amount = payment.Amount, PartnerId = payment.PartnerId,
                });

                var journalId = JournalService.Create(con, tx, journal);
                Database.Execute(con, tx, "UPDATE dbo.t_payment SET JournalId = @jid WHERE PaymentId = @id",
                                 ("@jid", journalId), ("@id", paymentId));
            }

            return paymentId;
        });
    }

    /*----------------------------------------------------------------
     * 参照
     *--------------------------------------------------------------*/

    public List<Payable> Search(string? segmentCode = null, int? partnerId = null, bool unpaidOnly = false,
                                DateTime? dueTo = null)
        => _db.Query(
            """
            SELECT TOP (1000) p.*, pt.PartnerName
            FROM dbo.t_payable p
            INNER JOIN dbo.m_partner pt ON pt.PartnerId = p.PartnerId
            WHERE (@seg IS NULL OR p.SegmentCode = @seg)
              AND (@partner IS NULL OR p.PartnerId = @partner)
              AND (@unpaid = 0 OR p.Status IN (N'OPEN', N'PARTIAL'))
              AND (@dueTo IS NULL OR p.DueDate <= @dueTo)
            ORDER BY p.DueDate, p.PayableId
            """,
            r => new Payable
            {
                PayableId = r.GetInt("PayableId"),
                PayableNo = r.GetStr("PayableNo"),
                PayableDate = r.GetDate("PayableDate"),
                PartnerId = r.GetInt("PartnerId"),
                PartnerName = r.GetStr("PartnerName"),
                SegmentCode = r.GetStrOrNull("SegmentCode"),
                SourceType = r.GetStrOrNull("SourceType"),
                SourceId = r.GetIntOrNull("SourceId"),
                Subject = r.GetStr("Subject"),
                Amount = r.GetDec("Amount"),
                TaxAmount = r.GetDec("TaxAmount"),
                TotalAmount = r.GetDec("TotalAmount"),
                PaidAmount = r.GetDec("PaidAmount"),
                DueDate = r.GetDateOrNull("DueDate"),
                Status = r.GetStr("Status"),
                JournalId = r.GetIntOrNull("JournalId"),
            },
            ("@seg", string.IsNullOrWhiteSpace(segmentCode) ? null : segmentCode),
            ("@partner", partnerId), ("@unpaid", unpaidOnly), ("@dueTo", dueTo));

    public List<Payment> SearchPayments(DateTime? from = null, DateTime? to = null, int? partnerId = null)
        => _db.Query(
            """
            SELECT TOP (500) p.*, pt.PartnerName
            FROM dbo.t_payment p
            INNER JOIN dbo.m_partner pt ON pt.PartnerId = p.PartnerId
            WHERE (@from IS NULL OR p.PaymentDate >= @from)
              AND (@to   IS NULL OR p.PaymentDate <= @to)
              AND (@partner IS NULL OR p.PartnerId = @partner)
            ORDER BY p.PaymentDate DESC, p.PaymentId DESC
            """,
            r => new Payment
            {
                PaymentId = r.GetInt("PaymentId"),
                PaymentNo = r.GetStr("PaymentNo"),
                PaymentDate = r.GetDate("PaymentDate"),
                PartnerId = r.GetInt("PartnerId"),
                PartnerName = r.GetStr("PartnerName"),
                Amount = r.GetDec("Amount"),
                Method = r.GetStr("Method"),
                JournalId = r.GetIntOrNull("JournalId"),
                Remarks = r.GetStrOrNull("Remarks"),
            },
            ("@from", from), ("@to", to), ("@partner", partnerId));
}
