using Microsoft.Data.SqlClient;
using HousingErp.Core.Data;
using HousingErp.Core.Models;

namespace HousingErp.Core.Services;

/// <summary>
/// ① 戸建住宅販売事業の契約まわり。
///
/// 契約 → 承認 → 資金計画 (手付金・中間金・最終金) → 請求 → 入金 → 引渡し、という流れ。
/// 契約が承認されると区画の状態が「契約済」に変わり、引渡しで「引渡し済」になる。
/// </summary>
public sealed class SalesContractService
{
    private readonly Database _db;
    private readonly MasterService _master;
    private readonly ApprovalService _approval;
    private readonly InvoiceService _invoices;

    public SalesContractService(Database db, MasterService master, ApprovalService approval, InvoiceService invoices)
    {
        _db = db;
        _master = master;
        _approval = approval;
        _invoices = invoices;
    }

    public const string TargetType = "CONTRACT";
    public const string SegmentCode = "01";

    /*================ 参照 ================*/

    public List<SalesContract> Search(string? status = null, int? salesUserId = null, string? keyword = null,
                                      DateTime? from = null, DateTime? to = null)
        => _db.Query(
            """
            SELECT c.*, l.LotNo, l.LotName, p.PartnerName,
                   ISNULL(b.PartnerName, N'') AS LoanBankName, ISNULL(u.UserName, N'') AS SalesUserName
            FROM dbo.t_sales_contract c
            INNER JOIN dbo.t_house_lot l ON l.LotId = c.LotId
            INNER JOIN dbo.m_partner p   ON p.PartnerId = c.PartnerId
            LEFT  JOIN dbo.m_partner b   ON b.PartnerId = c.LoanBankId
            LEFT  JOIN dbo.m_user u      ON u.UserId = c.SalesUserId
            WHERE (@status IS NULL OR c.Status = @status)
              AND (@user IS NULL OR c.SalesUserId = @user)
              AND (@from IS NULL OR c.ContractDate >= @from)
              AND (@to   IS NULL OR c.ContractDate <= @to)
              AND (@kw IS NULL OR c.ContractNo LIKE @kw OR p.PartnerName LIKE @kw OR l.LotName LIKE @kw)
            ORDER BY c.ContractDate DESC, c.ContractId DESC
            """,
            MapContract,
            ("@status", Nz(status)), ("@user", salesUserId), ("@from", from), ("@to", to),
            ("@kw", string.IsNullOrWhiteSpace(keyword) ? null : $"%{keyword}%"));

    public SalesContract? Get(int contractId)
    {
        var c = _db.QueryFirst(
            """
            SELECT c.*, l.LotNo, l.LotName, p.PartnerName,
                   ISNULL(b.PartnerName, N'') AS LoanBankName, ISNULL(u.UserName, N'') AS SalesUserName
            FROM dbo.t_sales_contract c
            INNER JOIN dbo.t_house_lot l ON l.LotId = c.LotId
            INNER JOIN dbo.m_partner p   ON p.PartnerId = c.PartnerId
            LEFT  JOIN dbo.m_partner b   ON b.PartnerId = c.LoanBankId
            LEFT  JOIN dbo.m_user u      ON u.UserId = c.SalesUserId
            WHERE c.ContractId = @id
            """,
            MapContract, ("@id", contractId));

        if (c is null) return null;
        c.Schedules = GetSchedules(contractId);
        return c;
    }

    private static object? Nz(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    private static SalesContract MapContract(SqlDataReader r) => new()
    {
        ContractId = r.GetInt("ContractId"),
        ContractNo = r.GetStr("ContractNo"),
        ContractDate = r.GetDate("ContractDate"),
        LotId = r.GetInt("LotId"),
        LotNo = r.GetStr("LotNo"),
        LotName = r.GetStr("LotName"),
        LeadId = r.GetIntOrNull("LeadId"),
        PartnerId = r.GetInt("PartnerId"),
        PartnerName = r.GetStr("PartnerName"),
        ContractType = r.GetStr("ContractType"),
        LandPrice = r.GetDec("LandPrice"),
        BuildingPrice = r.GetDec("BuildingPrice"),
        OptionPrice = r.GetDec("OptionPrice"),
        TaxAmount = r.GetDec("TaxAmount"),
        TotalAmount = r.GetDec("TotalAmount"),
        DepositAmount = r.GetDec("DepositAmount"),
        LoanAmount = r.GetDec("LoanAmount"),
        LoanBankId = r.GetIntOrNull("LoanBankId"),
        LoanBankName = r.GetStr("LoanBankName"),
        LoanApproved = r.GetBool("LoanApproved"),
        PlannedHandover = r.GetDateOrNull("PlannedHandover"),
        SalesUserId = r.GetIntOrNull("SalesUserId"),
        SalesUserName = r.GetStr("SalesUserName"),
        Status = r.GetStr("Status"),
        CancelReason = r.GetStrOrNull("CancelReason"),
        Remarks = r.GetStrOrNull("Remarks"),
    };

    public List<ContractSchedule> GetSchedules(int contractId) => _db.Query(
        "SELECT * FROM dbo.t_contract_schedule WHERE ContractId = @id ORDER BY SeqNo",
        r => new ContractSchedule
        {
            ScheduleId = r.GetInt("ScheduleId"),
            ContractId = r.GetInt("ContractId"),
            SeqNo = r.GetInt("SeqNo"),
            PaymentType = r.GetStr("PaymentType"),
            PlannedDate = r.GetDate("PlannedDate"),
            PlannedAmount = r.GetDec("PlannedAmount"),
            InvoiceId = r.GetIntOrNull("InvoiceId"),
            ReceivedAmount = r.GetDec("ReceivedAmount"),
            ReceivedDate = r.GetDateOrNull("ReceivedDate"),
            Status = r.GetStr("Status"),
            Note = r.GetStrOrNull("Note"),
        },
        ("@id", contractId));

    /*================ 登録 ================*/

    /// <summary>
    /// 契約の登録・更新。
    /// 消費税は建物価格とオプションにのみ掛かる (土地の譲渡は非課税)。
    /// </summary>
    public int Save(SalesContract c, int? userId = null)
    {
        CalcAmounts(c);

        if (c.ContractId == 0)
        {
            return _db.InTransaction((con, tx) =>
            {
                if (string.IsNullOrWhiteSpace(c.ContractNo))
                    c.ContractNo = NumberGenerator.Next(con, tx, "SC", c.ContractDate);

                var id = Database.InsertReturningId(con, tx,
                    """
                    INSERT INTO dbo.t_sales_contract
                        (ContractNo, ContractDate, LotId, LeadId, PartnerId, ContractType,
                         LandPrice, BuildingPrice, OptionPrice, TaxAmount, TotalAmount, DepositAmount,
                         LoanAmount, LoanBankId, LoanApproved, PlannedHandover, SalesUserId, Status,
                         CancelReason, Remarks, CreatedBy)
                    VALUES
                        (@no, @date, @lot, @lead, @partner, @type,
                         @land, @bldg, @opt, @tax, @total, @deposit,
                         @loan, @bank, @loanOk, @handover, @user, @status,
                         @cancel, @remarks, @by);
                    SELECT SCOPE_IDENTITY();
                    """,
                    ContractParams(c).Append(("@by", (object?)userId)).ToArray());

                c.ContractId = id;
                return id;
            });
        }

        _db.Execute(
            """
            UPDATE dbo.t_sales_contract
            SET ContractNo = @no, ContractDate = @date, LotId = @lot, LeadId = @lead, PartnerId = @partner,
                ContractType = @type, LandPrice = @land, BuildingPrice = @bldg, OptionPrice = @opt,
                TaxAmount = @tax, TotalAmount = @total, DepositAmount = @deposit, LoanAmount = @loan,
                LoanBankId = @bank, LoanApproved = @loanOk, PlannedHandover = @handover,
                SalesUserId = @user, Status = @status, CancelReason = @cancel, Remarks = @remarks
            WHERE ContractId = @id
            """,
            ContractParams(c).Append(("@id", (object?)c.ContractId)).ToArray());
        return c.ContractId;
    }

    /// <summary>建物・オプションにのみ消費税を掛け、総額を組み立てる。</summary>
    public static void CalcAmounts(SalesContract c)
    {
        var taxable = c.BuildingPrice + c.OptionPrice;
        c.TaxAmount = TaxCalculator.TaxOf(taxable, 0.10m);
        c.TotalAmount = c.LandPrice + taxable + c.TaxAmount;
    }

    private static (string, object?)[] ContractParams(SalesContract c) => new (string, object?)[]
    {
        ("@no", c.ContractNo), ("@date", c.ContractDate), ("@lot", c.LotId), ("@lead", c.LeadId),
        ("@partner", c.PartnerId), ("@type", c.ContractType), ("@land", c.LandPrice),
        ("@bldg", c.BuildingPrice), ("@opt", c.OptionPrice), ("@tax", c.TaxAmount),
        ("@total", c.TotalAmount), ("@deposit", c.DepositAmount), ("@loan", c.LoanAmount),
        ("@bank", c.LoanBankId), ("@loanOk", c.LoanApproved), ("@handover", c.PlannedHandover),
        ("@user", c.SalesUserId), ("@status", c.Status), ("@cancel", c.CancelReason), ("@remarks", c.Remarks),
    };

    /*================ 資金計画 ================*/

    /// <summary>
    /// 標準の資金計画を作る。手付金 → 着工金 → 上棟金 → 最終金の 4 回。
    /// 既に明細がある場合は作り直さない。
    /// </summary>
    public int CreateStandardSchedule(int contractId)
    {
        var contract = Get(contractId) ?? throw new InvalidOperationException("契約が見つかりません。");
        if (contract.Schedules.Count > 0) return 0;

        var plan = new (string Type, int Days, decimal Ratio, string Note)[]
        {
            ("DEPOSIT", 0,   0.10m, "契約時手付金"),
            ("INTERIM", 45,  0.30m, "着工金"),
            ("INTERIM", 105, 0.30m, "上棟金"),
            ("FINAL",   170, 0.30m, "引渡し時最終金 (ローン実行)"),
        };

        return _db.InTransaction((con, tx) =>
        {
            var seq = 0;
            var remaining = contract.TotalAmount;
            foreach (var (type, days, ratio, note) in plan)
            {
                seq++;
                var amount = seq == plan.Length ? remaining : Math.Round(contract.TotalAmount * ratio, 0);
                remaining -= amount;

                Database.Execute(con, tx,
                    """
                    INSERT INTO dbo.t_contract_schedule
                        (ContractId, SeqNo, PaymentType, PlannedDate, PlannedAmount, Status, Note)
                    VALUES (@cid, @seq, @type, @date, @amount, N'PLAN', @note)
                    """,
                    ("@cid", contractId), ("@seq", seq), ("@type", type),
                    ("@date", contract.ContractDate.AddDays(days)), ("@amount", amount), ("@note", note));
            }
            return seq;
        });
    }

    public int SaveSchedule(ContractSchedule s)
    {
        if (s.ScheduleId == 0)
        {
            return _db.InTransaction((con, tx) => Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.t_contract_schedule
                    (ContractId, SeqNo, PaymentType, PlannedDate, PlannedAmount, InvoiceId,
                     ReceivedAmount, ReceivedDate, Status, Note)
                VALUES (@cid, @seq, @type, @date, @amount, @inv, @recv, @recvDate, @status, @note);
                SELECT SCOPE_IDENTITY();
                """,
                ScheduleParams(s)));
        }

        _db.Execute(
            """
            UPDATE dbo.t_contract_schedule
            SET SeqNo = @seq, PaymentType = @type, PlannedDate = @date, PlannedAmount = @amount,
                InvoiceId = @inv, ReceivedAmount = @recv, ReceivedDate = @recvDate, Status = @status, Note = @note
            WHERE ScheduleId = @id
            """,
            ScheduleParams(s).Append(("@id", (object?)s.ScheduleId)).ToArray());
        return s.ScheduleId;
    }

    private static (string, object?)[] ScheduleParams(ContractSchedule s) => new (string, object?)[]
    {
        ("@cid", s.ContractId), ("@seq", s.SeqNo), ("@type", s.PaymentType), ("@date", s.PlannedDate),
        ("@amount", s.PlannedAmount), ("@inv", s.InvoiceId), ("@recv", s.ReceivedAmount),
        ("@recvDate", s.ReceivedDate), ("@status", s.Status), ("@note", s.Note),
    };

    /// <summary>
    /// 資金計画の 1 回分を請求にする。
    /// 契約時に消費税を計算済みのため、ここでは総額をそのまま 1 明細で起票する。
    /// </summary>
    public int BillSchedule(int scheduleId, int? userId = null)
    {
        var schedule = _db.QueryFirst("SELECT * FROM dbo.t_contract_schedule WHERE ScheduleId = @id",
            r => new ContractSchedule
            {
                ScheduleId = r.GetInt("ScheduleId"),
                ContractId = r.GetInt("ContractId"),
                SeqNo = r.GetInt("SeqNo"),
                PaymentType = r.GetStr("PaymentType"),
                PlannedDate = r.GetDate("PlannedDate"),
                PlannedAmount = r.GetDec("PlannedAmount"),
                InvoiceId = r.GetIntOrNull("InvoiceId"),
                Status = r.GetStr("Status"),
                Note = r.GetStrOrNull("Note"),
            },
            ("@id", scheduleId)) ?? throw new InvalidOperationException("資金計画が見つかりません。");

        if (schedule.InvoiceId.HasValue)
            throw new InvalidOperationException("この回は既に請求済です。");

        var contract = Get(schedule.ContractId) ?? throw new InvalidOperationException("契約が見つかりません。");
        var account = _master.GetAccountByCode(contract.ContractType == "BUILD" ? "4120" : "4110");
        var noTax = _master.GetTaxClasses().First(t => t.TaxClassCode == "T00");

        var invoice = new Invoice
        {
            InvoiceDate = schedule.PlannedDate,
            SegmentCode = SegmentCode,
            SourceType = "CONTRACT",
            SourceId = contract.ContractId,
            PartnerId = contract.PartnerId,
            Subject = $"{contract.LotName} {schedule.PaymentTypeName}",
            DueDate = schedule.PlannedDate,
            Remarks = schedule.Note,
        };
        invoice.Lines.Add(new InvoiceLine
        {
            ItemName = $"{contract.ContractNo} {schedule.PaymentTypeName}",
            Quantity = 1,
            UnitName = "式",
            UnitPrice = schedule.PlannedAmount,
            Amount = schedule.PlannedAmount,
            TaxClassId = noTax.TaxClassId,   // 契約総額に消費税を含めているため、ここでは課税しない
            AccountId = account?.AccountId,
        });

        var invoiceId = _invoices.Create(invoice, userId);

        _db.Execute(
            "UPDATE dbo.t_contract_schedule SET InvoiceId = @inv, Status = N'BILLED' WHERE ScheduleId = @id",
            ("@inv", invoiceId), ("@id", scheduleId));

        return invoiceId;
    }

    /*================ 承認 ================*/

    /// <summary>契約を申請する。承認ルートが無ければその場で承認済にする。</summary>
    public void Submit(int contractId, int userId)
    {
        var c = Get(contractId) ?? throw new InvalidOperationException("契約が見つかりません。");
        if (c.Status is not ("DRAFT" or "PENDING"))
            throw new InvalidOperationException("作成中の契約だけが申請できます。");

        _db.InTransaction((con, tx) =>
        {
            var routed = _approval.Submit(con, tx, TargetType, contractId, c.ContractNo,
                                          $"{c.LotName} {c.PartnerName}様 {c.TotalAmount:N0}円",
                                          c.TotalAmount, SegmentCode, userId);

            Database.Execute(con, tx,
                "UPDATE dbo.t_sales_contract SET Status = @status WHERE ContractId = @id",
                ("@status", routed ? "PENDING" : "APPROVED"), ("@id", contractId));

            if (!routed) MarkLotContracted(con, tx, c.LotId);
        });
    }

    /// <summary>承認結果を契約へ反映する。承認一覧の画面から呼ぶ。</summary>
    public void ApplyApproval(int contractId, ApprovalOutcome outcome)
    {
        var status = outcome switch
        {
            ApprovalOutcome.Completed => "APPROVED",
            ApprovalOutcome.Rejected => "DRAFT",
            _ => "PENDING",
        };

        _db.InTransaction((con, tx) =>
        {
            Database.Execute(con, tx,
                "UPDATE dbo.t_sales_contract SET Status = @status WHERE ContractId = @id",
                ("@status", status), ("@id", contractId));

            if (outcome == ApprovalOutcome.Completed)
            {
                var lotId = Database.Scalar(con, tx,
                    "SELECT LotId FROM dbo.t_sales_contract WHERE ContractId = @id", ("@id", contractId));
                if (lotId is not null) MarkLotContracted(con, tx, Convert.ToInt32(lotId));
            }
        });
    }

    /// <summary>区画を契約済にする。既に建築中・引渡し済のものは触らない。</summary>
    private static void MarkLotContracted(SqlConnection con, SqlTransaction tx, int lotId)
        => Database.Execute(con, tx,
            """
            UPDATE dbo.t_house_lot SET Status = N'CONTRACTED'
            WHERE LotId = @id AND Status IN (N'PLAN', N'SELLING', N'RESERVED')
            """,
            ("@id", lotId));

    /// <summary>契約の解約。区画は販売中に戻す。</summary>
    public void CancelContract(int contractId, string reason, int userId) => _db.InTransaction((con, tx) =>
    {
        Database.Execute(con, tx,
            "UPDATE dbo.t_sales_contract SET Status = N'CANCELED', CancelReason = @reason WHERE ContractId = @id",
            ("@reason", reason), ("@id", contractId));

        Database.Execute(con, tx,
            """
            UPDATE l SET Status = N'SELLING'
            FROM dbo.t_house_lot l
            INNER JOIN dbo.t_sales_contract c ON c.LotId = l.LotId
            WHERE c.ContractId = @id AND l.Status IN (N'CONTRACTED', N'RESERVED')
            """,
            ("@id", contractId));

        _approval.Cancel(con, tx, TargetType, contractId, userId, reason);
    });

    /*================ 引渡し ================*/

    public List<Handover> GetHandovers(DateTime? from = null, DateTime? to = null) => _db.Query(
        """
        SELECT h.*, c.ContractNo, l.LotName, p.PartnerName, ISNULL(u.UserName, N'') AS StaffUserName
        FROM dbo.t_handover h
        INNER JOIN dbo.t_sales_contract c ON c.ContractId = h.ContractId
        INNER JOIN dbo.t_house_lot l      ON l.LotId = h.LotId
        INNER JOIN dbo.m_partner p        ON p.PartnerId = c.PartnerId
        LEFT  JOIN dbo.m_user u           ON u.UserId = h.StaffUserId
        WHERE (@from IS NULL OR h.HandoverDate >= @from)
          AND (@to   IS NULL OR h.HandoverDate <= @to)
        ORDER BY h.HandoverDate DESC
        """,
        r => new Handover
        {
            HandoverId = r.GetInt("HandoverId"),
            HandoverNo = r.GetStr("HandoverNo"),
            ContractId = r.GetInt("ContractId"),
            ContractNo = r.GetStr("ContractNo"),
            LotId = r.GetInt("LotId"),
            LotName = r.GetStr("LotName"),
            PartnerName = r.GetStr("PartnerName"),
            HandoverDate = r.GetDate("HandoverDate"),
            InspectionDate = r.GetDateOrNull("InspectionDate"),
            DefectCount = r.GetInt("DefectCount"),
            StaffUserId = r.GetIntOrNull("StaffUserId"),
            StaffUserName = r.GetStr("StaffUserName"),
            KeyCount = r.GetInt("KeyCount"),
            Status = r.GetStr("Status"),
            Remarks = r.GetStrOrNull("Remarks"),
        },
        ("@from", from), ("@to", to));

    /// <summary>
    /// 引渡しを登録する。契約と区画の状態を「引渡し済」に進める。
    /// このあと AfterService.RegisterDeliveredProperty を呼ぶと、
    /// アフター事業側の物件台帳・保証・定期点検の予定が作られる。
    /// </summary>
    public int RegisterHandover(Handover h) => _db.InTransaction((con, tx) =>
    {
        if (string.IsNullOrWhiteSpace(h.HandoverNo))
            h.HandoverNo = NumberGenerator.Next(con, tx, "HO", h.HandoverDate);

        int handoverId;
        if (h.HandoverId == 0)
        {
            handoverId = Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.t_handover
                    (HandoverNo, ContractId, LotId, HandoverDate, InspectionDate, DefectCount,
                     StaffUserId, KeyCount, Status, Remarks)
                VALUES (@no, @cid, @lot, @date, @inspect, @defect, @user, @keys, @status, @remarks);
                SELECT SCOPE_IDENTITY();
                """,
                ("@no", h.HandoverNo), ("@cid", h.ContractId), ("@lot", h.LotId), ("@date", h.HandoverDate),
                ("@inspect", h.InspectionDate), ("@defect", h.DefectCount), ("@user", h.StaffUserId),
                ("@keys", h.KeyCount), ("@status", h.Status), ("@remarks", h.Remarks));
        }
        else
        {
            handoverId = h.HandoverId;
            Database.Execute(con, tx,
                """
                UPDATE dbo.t_handover
                SET HandoverDate = @date, InspectionDate = @inspect, DefectCount = @defect,
                    StaffUserId = @user, KeyCount = @keys, Status = @status, Remarks = @remarks
                WHERE HandoverId = @id
                """,
                ("@date", h.HandoverDate), ("@inspect", h.InspectionDate), ("@defect", h.DefectCount),
                ("@user", h.StaffUserId), ("@keys", h.KeyCount), ("@status", h.Status),
                ("@remarks", h.Remarks), ("@id", handoverId));
        }

        if (h.Status == "DONE")
        {
            Database.Execute(con, tx,
                "UPDATE dbo.t_sales_contract SET Status = N'DELIVERED' WHERE ContractId = @id AND Status = N'APPROVED'",
                ("@id", h.ContractId));
            Database.Execute(con, tx,
                "UPDATE dbo.t_house_lot SET Status = N'DELIVERED' WHERE LotId = @id",
                ("@id", h.LotId));
        }

        h.HandoverId = handoverId;
        return handoverId;
    });
}
