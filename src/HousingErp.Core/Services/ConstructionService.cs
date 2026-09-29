using Microsoft.Data.SqlClient;
using HousingErp.Core.Data;
using HousingErp.Core.Models;

namespace HousingErp.Core.Services;

/// <summary>
/// 工事・実行予算・発注・原価。
/// 戸建 (①) の新築工事だけでなく、モール開発 (②) の施工や補修工事 (⑤) の外注も同じ仕組みで扱う。
/// </summary>
public sealed class ConstructionService
{
    private readonly Database _db;
    private readonly MasterService _master;
    private readonly ApprovalService _approval;
    private readonly PayableService _payables;

    public ConstructionService(Database db, MasterService master, ApprovalService approval, PayableService payables)
    {
        _db = db;
        _master = master;
        _approval = approval;
        _payables = payables;
    }

    /*================ 工事 ================*/

    public List<Construction> Search(string? segmentCode = null, string? status = null, string? keyword = null)
        => _db.Query(
            """
            SELECT c.*, ISNULL(l.LotName, N'') AS LotName, ISNULL(p.PartnerName, N'') AS ContractorName,
                   ISNULL(u.UserName, N'') AS SiteManagerName
            FROM dbo.t_construction c
            LEFT JOIN dbo.t_house_lot l ON l.LotId = c.LotId
            LEFT JOIN dbo.m_partner p   ON p.PartnerId = c.ContractorId
            LEFT JOIN dbo.m_user u      ON u.UserId = c.SiteManagerId
            WHERE (@seg IS NULL OR c.SegmentCode = @seg)
              AND (@status IS NULL OR c.Status = @status)
              AND (@kw IS NULL OR c.ConstructionName LIKE @kw OR c.ConstructionNo LIKE @kw)
            ORDER BY c.PlannedStart DESC, c.ConstructionId DESC
            """,
            MapConstruction,
            ("@seg", Nz(segmentCode)), ("@status", Nz(status)),
            ("@kw", string.IsNullOrWhiteSpace(keyword) ? null : $"%{keyword}%"));

    public Construction? Get(int constructionId)
    {
        var c = _db.QueryFirst(
            """
            SELECT c.*, ISNULL(l.LotName, N'') AS LotName, ISNULL(p.PartnerName, N'') AS ContractorName,
                   ISNULL(u.UserName, N'') AS SiteManagerName
            FROM dbo.t_construction c
            LEFT JOIN dbo.t_house_lot l ON l.LotId = c.LotId
            LEFT JOIN dbo.m_partner p   ON p.PartnerId = c.ContractorId
            LEFT JOIN dbo.m_user u      ON u.UserId = c.SiteManagerId
            WHERE c.ConstructionId = @id
            """,
            MapConstruction, ("@id", constructionId));

        if (c is null) return null;
        c.Steps = GetProgress(constructionId);
        return c;
    }

    private static object? Nz(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    private static Construction MapConstruction(SqlDataReader r) => new()
    {
        ConstructionId = r.GetInt("ConstructionId"),
        ConstructionNo = r.GetStr("ConstructionNo"),
        SegmentCode = r.GetStr("SegmentCode"),
        LotId = r.GetIntOrNull("LotId"),
        LotName = r.GetStr("LotName"),
        DevProjectId = r.GetIntOrNull("DevProjectId"),
        ConstructionName = r.GetStr("ConstructionName"),
        ContractorId = r.GetIntOrNull("ContractorId"),
        ContractorName = r.GetStr("ContractorName"),
        PlannedStart = r.GetDateOrNull("PlannedStart"),
        PlannedEnd = r.GetDateOrNull("PlannedEnd"),
        ActualStart = r.GetDateOrNull("ActualStart"),
        ActualEnd = r.GetDateOrNull("ActualEnd"),
        BudgetAmount = r.GetDec("BudgetAmount"),
        ActualCost = r.GetDec("ActualCost"),
        ProgressRate = r.GetDec("ProgressRate"),
        Status = r.GetStr("Status"),
        SiteManagerId = r.GetIntOrNull("SiteManagerId"),
        SiteManagerName = r.GetStr("SiteManagerName"),
        Remarks = r.GetStrOrNull("Remarks"),
    };

    public int Save(Construction c)
    {
        if (c.ConstructionId == 0)
        {
            return _db.InTransaction((con, tx) =>
            {
                if (string.IsNullOrWhiteSpace(c.ConstructionNo))
                    c.ConstructionNo = NumberGenerator.Next(con, tx, "CON", c.PlannedStart ?? DateTime.Today);

                var id = Database.InsertReturningId(con, tx,
                    """
                    INSERT INTO dbo.t_construction
                        (ConstructionNo, SegmentCode, LotId, DevProjectId, ConstructionName, ContractorId,
                         PlannedStart, PlannedEnd, ActualStart, ActualEnd, BudgetAmount, ActualCost,
                         ProgressRate, Status, SiteManagerId, Remarks)
                    VALUES
                        (@no, @seg, @lot, @dev, @name, @contractor,
                         @pstart, @pend, @astart, @aend, @budget, @actual,
                         @rate, @status, @manager, @remarks);
                    SELECT SCOPE_IDENTITY();
                    """,
                    ConstructionParams(c));
                c.ConstructionId = id;
                return id;
            });
        }

        _db.Execute(
            """
            UPDATE dbo.t_construction
            SET ConstructionNo = @no, SegmentCode = @seg, LotId = @lot, DevProjectId = @dev,
                ConstructionName = @name, ContractorId = @contractor, PlannedStart = @pstart,
                PlannedEnd = @pend, ActualStart = @astart, ActualEnd = @aend, BudgetAmount = @budget,
                ActualCost = @actual, ProgressRate = @rate, Status = @status,
                SiteManagerId = @manager, Remarks = @remarks
            WHERE ConstructionId = @id
            """,
            ConstructionParams(c).Append(("@id", (object?)c.ConstructionId)).ToArray());
        return c.ConstructionId;
    }

    private static (string, object?)[] ConstructionParams(Construction c) => new (string, object?)[]
    {
        ("@no", c.ConstructionNo), ("@seg", c.SegmentCode), ("@lot", c.LotId), ("@dev", c.DevProjectId),
        ("@name", c.ConstructionName), ("@contractor", c.ContractorId), ("@pstart", c.PlannedStart),
        ("@pend", c.PlannedEnd), ("@astart", c.ActualStart), ("@aend", c.ActualEnd),
        ("@budget", c.BudgetAmount), ("@actual", c.ActualCost), ("@rate", c.ProgressRate),
        ("@status", c.Status), ("@manager", c.SiteManagerId), ("@remarks", c.Remarks),
    };

    /*================ 工程 ================*/

    /// <summary>木造戸建の標準工程。着工日からの経過日数で予定日を置く。</summary>
    public static readonly (int StepNo, string StepName, int OffsetDays, decimal Rate)[] StandardSteps =
    {
        (1, "地盤調査・改良",       0,   10.0m),
        (2, "基礎工事",            10,  25.0m),
        (3, "建方・上棟",          35,  45.0m),
        (4, "屋根・外壁",          55,  60.0m),
        (5, "サッシ・断熱",        70,  70.0m),
        (6, "内装造作",            90,  85.0m),
        (7, "設備・電気",         105,  93.0m),
        (8, "完了検査・引渡準備", 118, 100.0m),
    };

    public List<ConstructionProgress> GetProgress(int constructionId) => _db.Query(
        """
        SELECT p.*, ISNULL(u.UserName, N'') AS CheckedByName
        FROM dbo.t_construction_progress p
        LEFT JOIN dbo.m_user u ON u.UserId = p.CheckedBy
        WHERE p.ConstructionId = @id
        ORDER BY p.StepNo
        """,
        r => new ConstructionProgress
        {
            ProgressId = r.GetInt("ProgressId"),
            ConstructionId = r.GetInt("ConstructionId"),
            StepNo = r.GetInt("StepNo"),
            StepName = r.GetStr("StepName"),
            PlannedDate = r.GetDateOrNull("PlannedDate"),
            ActualDate = r.GetDateOrNull("ActualDate"),
            ProgressRate = r.GetDec("ProgressRate"),
            CheckedBy = r.GetIntOrNull("CheckedBy"),
            CheckedByName = r.GetStr("CheckedByName"),
            Note = r.GetStrOrNull("Note"),
        },
        ("@id", constructionId));

    /// <summary>標準工程を作る。既に工程がある場合は何もしない。</summary>
    public int CreateStandardProgress(int constructionId)
    {
        var c = Get(constructionId) ?? throw new InvalidOperationException("工事が見つかりません。");
        if (c.Steps.Count > 0) return 0;

        var baseDate = c.ActualStart ?? c.PlannedStart ?? DateTime.Today;

        return _db.InTransaction((con, tx) =>
        {
            foreach (var (stepNo, stepName, offset, rate) in StandardSteps)
            {
                Database.Execute(con, tx,
                    """
                    INSERT INTO dbo.t_construction_progress
                        (ConstructionId, StepNo, StepName, PlannedDate, ProgressRate)
                    VALUES (@cid, @step, @name, @date, @rate)
                    """,
                    ("@cid", constructionId), ("@step", stepNo), ("@name", stepName),
                    ("@date", baseDate.AddDays(offset)), ("@rate", rate));
            }
            return StandardSteps.Length;
        });
    }

    /// <summary>
    /// 工程の実績を記録し、工事の進捗率を「実績が入っている最後の工程の率」に合わせる。
    /// 最終工程まで終われば、工事を完成にする。
    /// </summary>
    public void CompleteStep(int progressId, DateTime actualDate, int userId, string? note = null)
        => _db.InTransaction((con, tx) =>
        {
            Database.Execute(con, tx,
                """
                UPDATE dbo.t_construction_progress
                SET ActualDate = @date, CheckedBy = @by, Note = ISNULL(@note, Note)
                WHERE ProgressId = @id
                """,
                ("@date", actualDate), ("@by", userId), ("@note", note), ("@id", progressId));

            var constructionId = Convert.ToInt32(Database.Scalar(con, tx,
                "SELECT ConstructionId FROM dbo.t_construction_progress WHERE ProgressId = @id",
                ("@id", progressId)));

            RecalcProgress(con, tx, constructionId);
        });

    private static void RecalcProgress(SqlConnection con, SqlTransaction tx, int constructionId)
    {
        var rate = Database.Scalar(con, tx,
            """
            SELECT MAX(ProgressRate) FROM dbo.t_construction_progress
            WHERE ConstructionId = @id AND ActualDate IS NOT NULL
            """,
            ("@id", constructionId));

        var progressRate = rate is null ? 0m : Convert.ToDecimal(rate);

        Database.Execute(con, tx,
            """
            UPDATE dbo.t_construction
            SET ProgressRate = @rate,
                Status = CASE WHEN @rate >= 100 THEN N'COMPLETED'
                              WHEN @rate > 0    THEN N'STARTED'
                              ELSE Status END,
                ActualStart = CASE WHEN ActualStart IS NULL AND @rate > 0
                                   THEN (SELECT MIN(ActualDate) FROM dbo.t_construction_progress
                                         WHERE ConstructionId = @id AND ActualDate IS NOT NULL)
                                   ELSE ActualStart END,
                ActualEnd = CASE WHEN @rate >= 100
                                 THEN (SELECT MAX(ActualDate) FROM dbo.t_construction_progress
                                       WHERE ConstructionId = @id AND ActualDate IS NOT NULL)
                                 ELSE ActualEnd END
            WHERE ConstructionId = @id
            """,
            ("@rate", progressRate), ("@id", constructionId));

        // 戸建の場合、着工したら区画を建築中にする
        Database.Execute(con, tx,
            """
            UPDATE l SET Status = N'BUILDING'
            FROM dbo.t_house_lot l
            INNER JOIN dbo.t_construction c ON c.LotId = l.LotId
            WHERE c.ConstructionId = @id AND c.ProgressRate > 0 AND l.Status = N'CONTRACTED'
            """,
            ("@id", constructionId));
    }

    /*================ 実行予算 ================*/

    public List<Budget> GetBudgets(string? segmentCode = null, string? status = null) => _db.Query(
        """
        SELECT b.*, ISNULL(c.ConstructionName, N'') AS ConstructionName
        FROM dbo.t_budget b
        LEFT JOIN dbo.t_construction c ON c.ConstructionId = b.ConstructionId
        WHERE (@seg IS NULL OR b.SegmentCode = @seg)
          AND (@status IS NULL OR b.Status = @status)
        ORDER BY b.BudgetId DESC
        """,
        MapBudget, ("@seg", Nz(segmentCode)), ("@status", Nz(status)));

    public Budget? GetBudget(int budgetId)
    {
        var b = _db.QueryFirst(
            """
            SELECT b.*, ISNULL(c.ConstructionName, N'') AS ConstructionName
            FROM dbo.t_budget b
            LEFT JOIN dbo.t_construction c ON c.ConstructionId = b.ConstructionId
            WHERE b.BudgetId = @id
            """,
            MapBudget, ("@id", budgetId));

        if (b is null) return null;
        b.Lines = GetBudgetLines(budgetId);
        return b;
    }

    private static Budget MapBudget(SqlDataReader r) => new()
    {
        BudgetId = r.GetInt("BudgetId"),
        BudgetNo = r.GetStr("BudgetNo"),
        SegmentCode = r.GetStr("SegmentCode"),
        ConstructionId = r.GetIntOrNull("ConstructionId"),
        ConstructionName = r.GetStr("ConstructionName"),
        DevProjectId = r.GetIntOrNull("DevProjectId"),
        BudgetName = r.GetStr("BudgetName"),
        TotalAmount = r.GetDec("TotalAmount"),
        Version = r.GetInt("Version"),
        Status = r.GetStr("Status"),
    };

    public List<BudgetLine> GetBudgetLines(int budgetId) => _db.Query(
        """
        SELECT l.*, ISNULL(p.PartnerName, N'') AS SupplierName
        FROM dbo.t_budget_line l
        LEFT JOIN dbo.m_partner p ON p.PartnerId = l.SupplierId
        WHERE l.BudgetId = @id
        ORDER BY l.LineNumber
        """,
        r => new BudgetLine
        {
            LineId = r.GetInt("LineId"),
            BudgetId = r.GetInt("BudgetId"),
            LineNumber = r.GetInt("LineNumber"),
            CostType = r.GetStr("CostType"),
            Description = r.GetStr("Description"),
            Quantity = r.GetDec("Quantity"),
            UnitName = r.GetStrOrNull("UnitName"),
            UnitPrice = r.GetDec("UnitPrice"),
            Amount = r.GetDec("Amount"),
            SupplierId = r.GetIntOrNull("SupplierId"),
            SupplierName = r.GetStr("SupplierName"),
        },
        ("@id", budgetId));

    /// <summary>実行予算の登録。明細の合計を予算総額とする。</summary>
    public int SaveBudget(Budget b, int? userId = null) => _db.InTransaction((con, tx) =>
    {
        foreach (var line in b.Lines)
        {
            if (line.Amount == 0) line.Amount = Math.Round(line.Quantity * line.UnitPrice, 0);
        }
        b.TotalAmount = b.Lines.Sum(l => l.Amount);

        int budgetId;
        if (b.BudgetId == 0)
        {
            if (string.IsNullOrWhiteSpace(b.BudgetNo))
                b.BudgetNo = NumberGenerator.Next(con, tx, "BGT");

            budgetId = Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.t_budget
                    (BudgetNo, SegmentCode, ConstructionId, DevProjectId, BudgetName, TotalAmount,
                     Version, Status, CreatedBy)
                VALUES (@no, @seg, @con, @dev, @name, @total, @ver, @status, @by);
                SELECT SCOPE_IDENTITY();
                """,
                ("@no", b.BudgetNo), ("@seg", b.SegmentCode), ("@con", b.ConstructionId),
                ("@dev", b.DevProjectId), ("@name", b.BudgetName), ("@total", b.TotalAmount),
                ("@ver", b.Version), ("@status", b.Status), ("@by", userId));
        }
        else
        {
            budgetId = b.BudgetId;
            Database.Execute(con, tx,
                """
                UPDATE dbo.t_budget
                SET BudgetName = @name, TotalAmount = @total, Version = @ver, Status = @status
                WHERE BudgetId = @id
                """,
                ("@name", b.BudgetName), ("@total", b.TotalAmount), ("@ver", b.Version),
                ("@status", b.Status), ("@id", budgetId));

            Database.Execute(con, tx, "DELETE FROM dbo.t_budget_line WHERE BudgetId = @id", ("@id", budgetId));
        }

        var lineNo = 0;
        foreach (var line in b.Lines)
        {
            lineNo++;
            Database.Execute(con, tx,
                """
                INSERT INTO dbo.t_budget_line
                    (BudgetId, LineNumber, CostType, Description, Quantity, UnitName, UnitPrice, Amount, SupplierId)
                VALUES (@bid, @lineNo, @type, @desc, @qty, @unit, @price, @amount, @supplier)
                """,
                ("@bid", budgetId), ("@lineNo", lineNo), ("@type", line.CostType),
                ("@desc", line.Description), ("@qty", line.Quantity), ("@unit", line.UnitName),
                ("@price", line.UnitPrice), ("@amount", line.Amount), ("@supplier", line.SupplierId));
        }

        b.BudgetId = budgetId;
        return budgetId;
    });

    public void SubmitBudget(int budgetId, int userId)
    {
        var b = GetBudget(budgetId) ?? throw new InvalidOperationException("実行予算が見つかりません。");

        _db.InTransaction((con, tx) =>
        {
            var routed = _approval.Submit(con, tx, "BUDGET", budgetId, b.BudgetNo,
                                          $"{b.BudgetName} {b.TotalAmount:N0}円",
                                          b.TotalAmount, b.SegmentCode, userId);
            Database.Execute(con, tx, "UPDATE dbo.t_budget SET Status = @status WHERE BudgetId = @id",
                             ("@status", routed ? "PENDING" : "APPROVED"), ("@id", budgetId));
        });
    }

    public void ApplyBudgetApproval(int budgetId, ApprovalOutcome outcome) => _db.Execute(
        "UPDATE dbo.t_budget SET Status = @status WHERE BudgetId = @id",
        ("@status", outcome switch
        {
            ApprovalOutcome.Completed => "APPROVED",
            ApprovalOutcome.Rejected => "DRAFT",
            _ => "PENDING",
        }),
        ("@id", budgetId));

    /*================ 発注 ================*/

    public List<PurchaseOrder> GetOrders(string? segmentCode = null, string? status = null,
                                         int? constructionId = null, int? supplierId = null)
        => _db.Query(
            """
            SELECT o.*, p.PartnerName AS SupplierName, ISNULL(c.ConstructionName, N'') AS ConstructionName
            FROM dbo.t_purchase_order o
            INNER JOIN dbo.m_partner p     ON p.PartnerId = o.SupplierId
            LEFT  JOIN dbo.t_construction c ON c.ConstructionId = o.ConstructionId
            WHERE (@seg IS NULL OR o.SegmentCode = @seg)
              AND (@status IS NULL OR o.Status = @status)
              AND (@con IS NULL OR o.ConstructionId = @con)
              AND (@supplier IS NULL OR o.SupplierId = @supplier)
            ORDER BY o.OrderDate DESC, o.OrderId DESC
            """,
            MapOrder, ("@seg", Nz(segmentCode)), ("@status", Nz(status)),
            ("@con", constructionId), ("@supplier", supplierId));

    public PurchaseOrder? GetOrder(int orderId)
    {
        var o = _db.QueryFirst(
            """
            SELECT o.*, p.PartnerName AS SupplierName, ISNULL(c.ConstructionName, N'') AS ConstructionName
            FROM dbo.t_purchase_order o
            INNER JOIN dbo.m_partner p     ON p.PartnerId = o.SupplierId
            LEFT  JOIN dbo.t_construction c ON c.ConstructionId = o.ConstructionId
            WHERE o.OrderId = @id
            """,
            MapOrder, ("@id", orderId));

        if (o is null) return null;
        o.Lines = _db.Query(
            "SELECT * FROM dbo.t_purchase_order_line WHERE OrderId = @id ORDER BY LineNumber",
            r => new PurchaseOrderLine
            {
                LineId = r.GetInt("LineId"),
                OrderId = r.GetInt("OrderId"),
                LineNumber = r.GetInt("LineNumber"),
                CostType = r.GetStr("CostType"),
                Description = r.GetStr("Description"),
                Quantity = r.GetDec("Quantity"),
                UnitName = r.GetStrOrNull("UnitName"),
                UnitPrice = r.GetDec("UnitPrice"),
                Amount = r.GetDec("Amount"),
            },
            ("@id", orderId));
        return o;
    }

    private static PurchaseOrder MapOrder(SqlDataReader r) => new()
    {
        OrderId = r.GetInt("OrderId"),
        OrderNo = r.GetStr("OrderNo"),
        OrderDate = r.GetDate("OrderDate"),
        SegmentCode = r.GetStr("SegmentCode"),
        ConstructionId = r.GetIntOrNull("ConstructionId"),
        ConstructionName = r.GetStr("ConstructionName"),
        DevProjectId = r.GetIntOrNull("DevProjectId"),
        RepairOrderId = r.GetIntOrNull("RepairOrderId"),
        SupplierId = r.GetInt("SupplierId"),
        SupplierName = r.GetStr("SupplierName"),
        Subject = r.GetStr("Subject"),
        Amount = r.GetDec("Amount"),
        TaxAmount = r.GetDec("TaxAmount"),
        TotalAmount = r.GetDec("TotalAmount"),
        DeliveryDate = r.GetDateOrNull("DeliveryDate"),
        Status = r.GetStr("Status"),
    };

    public int SaveOrder(PurchaseOrder o, int? userId = null) => _db.InTransaction((con, tx) =>
    {
        foreach (var line in o.Lines)
        {
            if (line.Amount == 0) line.Amount = Math.Round(line.Quantity * line.UnitPrice, 0);
        }
        if (o.Lines.Count > 0) o.Amount = o.Lines.Sum(l => l.Amount);
        o.TaxAmount = TaxCalculator.TaxOf(o.Amount, 0.10m);
        o.TotalAmount = o.Amount + o.TaxAmount;

        int orderId;
        if (o.OrderId == 0)
        {
            if (string.IsNullOrWhiteSpace(o.OrderNo))
                o.OrderNo = NumberGenerator.Next(con, tx, "PO", o.OrderDate);

            orderId = Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.t_purchase_order
                    (OrderNo, OrderDate, SegmentCode, ConstructionId, DevProjectId, RepairOrderId,
                     SupplierId, Subject, Amount, TaxAmount, TotalAmount, DeliveryDate, Status, CreatedBy)
                VALUES
                    (@no, @date, @seg, @con, @dev, @repair,
                     @supplier, @subject, @amount, @tax, @total, @delivery, @status, @by);
                SELECT SCOPE_IDENTITY();
                """,
                ("@no", o.OrderNo), ("@date", o.OrderDate), ("@seg", o.SegmentCode),
                ("@con", o.ConstructionId), ("@dev", o.DevProjectId), ("@repair", o.RepairOrderId),
                ("@supplier", o.SupplierId), ("@subject", o.Subject), ("@amount", o.Amount),
                ("@tax", o.TaxAmount), ("@total", o.TotalAmount), ("@delivery", o.DeliveryDate),
                ("@status", o.Status), ("@by", userId));
        }
        else
        {
            orderId = o.OrderId;
            Database.Execute(con, tx,
                """
                UPDATE dbo.t_purchase_order
                SET OrderDate = @date, SupplierId = @supplier, Subject = @subject, Amount = @amount,
                    TaxAmount = @tax, TotalAmount = @total, DeliveryDate = @delivery, Status = @status
                WHERE OrderId = @id
                """,
                ("@date", o.OrderDate), ("@supplier", o.SupplierId), ("@subject", o.Subject),
                ("@amount", o.Amount), ("@tax", o.TaxAmount), ("@total", o.TotalAmount),
                ("@delivery", o.DeliveryDate), ("@status", o.Status), ("@id", orderId));

            Database.Execute(con, tx, "DELETE FROM dbo.t_purchase_order_line WHERE OrderId = @id",
                             ("@id", orderId));
        }

        var lineNo = 0;
        foreach (var line in o.Lines)
        {
            lineNo++;
            Database.Execute(con, tx,
                """
                INSERT INTO dbo.t_purchase_order_line
                    (OrderId, LineNumber, CostType, Description, Quantity, UnitName, UnitPrice, Amount)
                VALUES (@oid, @lineNo, @type, @desc, @qty, @unit, @price, @amount)
                """,
                ("@oid", orderId), ("@lineNo", lineNo), ("@type", line.CostType),
                ("@desc", line.Description), ("@qty", line.Quantity), ("@unit", line.UnitName),
                ("@price", line.UnitPrice), ("@amount", line.Amount));
        }

        o.OrderId = orderId;
        return orderId;
    });

    public void SubmitOrder(int orderId, int userId)
    {
        var o = GetOrder(orderId) ?? throw new InvalidOperationException("発注が見つかりません。");

        _db.InTransaction((con, tx) =>
        {
            var routed = _approval.Submit(con, tx, "PURCHASE", orderId, o.OrderNo,
                                          $"{o.SupplierName} {o.Subject} {o.TotalAmount:N0}円",
                                          o.TotalAmount, o.SegmentCode, userId);
            Database.Execute(con, tx, "UPDATE dbo.t_purchase_order SET Status = @status WHERE OrderId = @id",
                             ("@status", routed ? "PENDING" : "APPROVED"), ("@id", orderId));
        });
    }

    public void ApplyOrderApproval(int orderId, ApprovalOutcome outcome) => _db.Execute(
        "UPDATE dbo.t_purchase_order SET Status = @status WHERE OrderId = @id",
        ("@status", outcome switch
        {
            ApprovalOutcome.Completed => "APPROVED",
            ApprovalOutcome.Rejected => "DRAFT",
            _ => "PENDING",
        }),
        ("@id", orderId));

    /*================ 原価実績 ================*/

    public List<CostActual> GetCosts(int? constructionId = null, int? lotId = null,
                                     int? devProjectId = null, int? repairOrderId = null)
        => _db.Query(
            """
            SELECT c.*, ISNULL(p.PartnerName, N'') AS SupplierName
            FROM dbo.t_cost_actual c
            LEFT JOIN dbo.m_partner p ON p.PartnerId = c.SupplierId
            WHERE (@con IS NULL OR c.ConstructionId = @con)
              AND (@lot IS NULL OR c.LotId = @lot)
              AND (@dev IS NULL OR c.DevProjectId = @dev)
              AND (@repair IS NULL OR c.RepairOrderId = @repair)
            ORDER BY c.CostDate DESC, c.CostId DESC
            """,
            r => new CostActual
            {
                CostId = r.GetInt("CostId"),
                CostNo = r.GetStr("CostNo"),
                CostDate = r.GetDate("CostDate"),
                SegmentCode = r.GetStr("SegmentCode"),
                ConstructionId = r.GetIntOrNull("ConstructionId"),
                DevProjectId = r.GetIntOrNull("DevProjectId"),
                LotId = r.GetIntOrNull("LotId"),
                OrderId = r.GetIntOrNull("OrderId"),
                RepairOrderId = r.GetIntOrNull("RepairOrderId"),
                CostType = r.GetStr("CostType"),
                SupplierId = r.GetIntOrNull("SupplierId"),
                SupplierName = r.GetStr("SupplierName"),
                Description = r.GetStr("Description"),
                Amount = r.GetDec("Amount"),
                TaxAmount = r.GetDec("TaxAmount"),
                PayableId = r.GetIntOrNull("PayableId"),
            },
            ("@con", constructionId), ("@lot", lotId), ("@dev", devProjectId), ("@repair", repairOrderId));

    /// <summary>
    /// 出来高・請求受領による原価計上。
    /// 同時に買掛金を立て、工事の実際原価にも反映する。
    /// </summary>
    public int RegisterCost(CostActual cost, int? userId = null, bool createPayable = true)
    {
        var costId = _db.InTransaction((con, tx) =>
        {
            if (string.IsNullOrWhiteSpace(cost.CostNo))
                cost.CostNo = NumberGenerator.Next(con, tx, "CST", cost.CostDate);

            if (cost.TaxAmount == 0) cost.TaxAmount = TaxCalculator.TaxOf(cost.Amount, 0.10m);

            var id = Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.t_cost_actual
                    (CostNo, CostDate, SegmentCode, ConstructionId, DevProjectId, LotId, OrderId,
                     RepairOrderId, CostType, SupplierId, Description, Amount, TaxAmount, CreatedBy)
                VALUES
                    (@no, @date, @seg, @con, @dev, @lot, @order,
                     @repair, @type, @supplier, @desc, @amount, @tax, @by);
                SELECT SCOPE_IDENTITY();
                """,
                ("@no", cost.CostNo), ("@date", cost.CostDate), ("@seg", cost.SegmentCode),
                ("@con", cost.ConstructionId), ("@dev", cost.DevProjectId), ("@lot", cost.LotId),
                ("@order", cost.OrderId), ("@repair", cost.RepairOrderId), ("@type", cost.CostType),
                ("@supplier", cost.SupplierId), ("@desc", cost.Description), ("@amount", cost.Amount),
                ("@tax", cost.TaxAmount), ("@by", userId));

            cost.CostId = id;

            if (cost.ConstructionId.HasValue) RecalcActualCost(con, tx, cost.ConstructionId.Value);
            if (cost.DevProjectId.HasValue) RecalcDevCost(con, tx, cost.DevProjectId.Value);

            return id;
        });

        if (createPayable && cost.SupplierId.HasValue)
        {
            var payable = new Payable
            {
                PayableDate = cost.CostDate,
                PartnerId = cost.SupplierId.Value,
                SegmentCode = cost.SegmentCode,
                SourceType = "COST",
                SourceId = costId,
                Subject = cost.Description,
                Amount = cost.Amount,
                TaxAmount = cost.TaxAmount,
            };
            var payableId = _payables.Create(payable, userId);
            _db.Execute("UPDATE dbo.t_cost_actual SET PayableId = @p WHERE CostId = @id",
                        ("@p", payableId), ("@id", costId));
        }

        return costId;
    }

    private static void RecalcActualCost(SqlConnection con, SqlTransaction tx, int constructionId)
        => Database.Execute(con, tx,
            """
            UPDATE dbo.t_construction
            SET ActualCost = ISNULL((SELECT SUM(Amount) FROM dbo.t_cost_actual WHERE ConstructionId = @id), 0)
            WHERE ConstructionId = @id
            """,
            ("@id", constructionId));

    private static void RecalcDevCost(SqlConnection con, SqlTransaction tx, int devProjectId)
        => Database.Execute(con, tx,
            """
            UPDATE dbo.t_dev_project
            SET ActualCost = ISNULL((SELECT SUM(Amount) FROM dbo.t_cost_actual WHERE DevProjectId = @id), 0)
            WHERE DevProjectId = @id
            """,
            ("@id", devProjectId));
}
