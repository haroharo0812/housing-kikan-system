using Microsoft.Data.SqlClient;
using HousingErp.Core.Data;
using HousingErp.Core.Models;

namespace HousingErp.Core.Services;

/// <summary>
/// ② 大型モール開発事業。
///
/// 開発プロジェクト (用地取得〜開業) の投資管理と、開業後のテナント運営 (リーシング・歩合賃料) を扱う。
/// 施工そのものは ConstructionService と同じ仕組みを使い、DevProjectId で紐づける。
/// </summary>
public sealed class DevelopmentService
{
    private readonly Database _db;
    private readonly MasterService _master;
    private readonly ApprovalService _approval;
    private readonly InvoiceService _invoices;

    public DevelopmentService(Database db, MasterService master, ApprovalService approval, InvoiceService invoices)
    {
        _db = db;
        _master = master;
        _approval = approval;
        _invoices = invoices;
    }

    public const string SegmentCode = "02";

    /*================ 開発プロジェクト ================*/

    public List<DevProject> GetProjects(string? status = null) => _db.Query(
        """
        SELECT d.*, ISNULL(u.UserName, N'') AS ManagerUserName
        FROM dbo.t_dev_project d
        LEFT JOIN dbo.m_user u ON u.UserId = d.ManagerUserId
        WHERE (@status IS NULL OR d.Status = @status)
        ORDER BY d.ProjectNo
        """,
        MapProject, ("@status", Nz(status)));

    public DevProject? GetProject(int projectId)
    {
        var p = _db.QueryFirst(
            """
            SELECT d.*, ISNULL(u.UserName, N'') AS ManagerUserName
            FROM dbo.t_dev_project d
            LEFT JOIN dbo.m_user u ON u.UserId = d.ManagerUserId
            WHERE d.DevProjectId = @id
            """,
            MapProject, ("@id", projectId));

        if (p is null) return null;
        p.Phases = GetPhases(projectId);
        return p;
    }

    private static object? Nz(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    private static DevProject MapProject(SqlDataReader r) => new()
    {
        DevProjectId = r.GetInt("DevProjectId"),
        ProjectNo = r.GetStr("ProjectNo"),
        ProjectName = r.GetStr("ProjectName"),
        Prefecture = r.GetStrOrNull("Prefecture"),
        Address = r.GetStrOrNull("Address"),
        SiteArea = r.GetDec("SiteArea"),
        TotalFloorArea = r.GetDec("TotalFloorArea"),
        LeasableArea = r.GetDec("LeasableArea"),
        PlannedOpenDate = r.GetDateOrNull("PlannedOpenDate"),
        ActualOpenDate = r.GetDateOrNull("ActualOpenDate"),
        TotalInvestment = r.GetDec("TotalInvestment"),
        ActualCost = r.GetDec("ActualCost"),
        TargetNoi = r.GetDec("TargetNoi"),
        Status = r.GetStr("Status"),
        ManagerUserId = r.GetIntOrNull("ManagerUserId"),
        ManagerUserName = r.GetStr("ManagerUserName"),
        DepartmentId = r.GetIntOrNull("DepartmentId"),
        Remarks = r.GetStrOrNull("Remarks"),
    };

    public int SaveProject(DevProject p, int? userId = null)
    {
        if (p.DevProjectId == 0)
        {
            return _db.InTransaction((con, tx) =>
            {
                if (string.IsNullOrWhiteSpace(p.ProjectNo))
                    p.ProjectNo = NumberGenerator.Next(con, tx, "DEV");

                var id = Database.InsertReturningId(con, tx,
                    """
                    INSERT INTO dbo.t_dev_project
                        (ProjectNo, ProjectName, Prefecture, Address, SiteArea, TotalFloorArea, LeasableArea,
                         PlannedOpenDate, ActualOpenDate, TotalInvestment, ActualCost, TargetNoi, Status,
                         ManagerUserId, DepartmentId, Remarks, CreatedBy)
                    VALUES
                        (@no, @name, @pref, @addr, @site, @gfa, @gla,
                         @plannedOpen, @actualOpen, @investment, @cost, @noi, @status,
                         @manager, @dept, @remarks, @by);
                    SELECT SCOPE_IDENTITY();
                    """,
                    ProjectParams(p).Append(("@by", (object?)userId)).ToArray());
                p.DevProjectId = id;
                return id;
            });
        }

        _db.Execute(
            """
            UPDATE dbo.t_dev_project
            SET ProjectName = @name, Prefecture = @pref, Address = @addr, SiteArea = @site,
                TotalFloorArea = @gfa, LeasableArea = @gla, PlannedOpenDate = @plannedOpen,
                ActualOpenDate = @actualOpen, TotalInvestment = @investment, ActualCost = @cost,
                TargetNoi = @noi, Status = @status, ManagerUserId = @manager, DepartmentId = @dept,
                Remarks = @remarks
            WHERE DevProjectId = @id
            """,
            ProjectParams(p).Append(("@id", (object?)p.DevProjectId)).ToArray());
        return p.DevProjectId;
    }

    private static (string, object?)[] ProjectParams(DevProject p) => new (string, object?)[]
    {
        ("@no", p.ProjectNo), ("@name", p.ProjectName), ("@pref", p.Prefecture), ("@addr", p.Address),
        ("@site", p.SiteArea), ("@gfa", p.TotalFloorArea), ("@gla", p.LeasableArea),
        ("@plannedOpen", p.PlannedOpenDate), ("@actualOpen", p.ActualOpenDate),
        ("@investment", p.TotalInvestment), ("@cost", p.ActualCost), ("@noi", p.TargetNoi),
        ("@status", p.Status), ("@manager", p.ManagerUserId), ("@dept", p.DepartmentId),
        ("@remarks", p.Remarks),
    };

    /// <summary>
    /// 開発プロジェクトの投資決裁を申請する。
    /// 金額が大きいため、承認ルートは事業部長 → 取締役会決議の 2 段階を想定している。
    /// </summary>
    public void SubmitProject(int projectId, int userId)
    {
        var p = GetProject(projectId) ?? throw new InvalidOperationException("プロジェクトが見つかりません。");

        _db.InTransaction((con, tx) =>
        {
            var routed = _approval.Submit(con, tx, "DEVELOP", projectId, p.ProjectNo,
                                          $"{p.ProjectName} 投資額 {p.TotalInvestment:N0}円 (目標NOI利回り {p.TargetYield:0.00}%)",
                                          p.TotalInvestment, SegmentCode, userId);
            Database.Execute(con, tx, "UPDATE dbo.t_dev_project SET Status = @status WHERE DevProjectId = @id",
                             ("@status", routed ? "PENDING" : "APPROVED"), ("@id", projectId));
        });
    }

    public void ApplyProjectApproval(int projectId, ApprovalOutcome outcome) => _db.Execute(
        "UPDATE dbo.t_dev_project SET Status = @status WHERE DevProjectId = @id",
        ("@status", outcome switch
        {
            ApprovalOutcome.Completed => "APPROVED",
            ApprovalOutcome.Rejected => "PLAN",
            _ => "PENDING",
        }),
        ("@id", projectId));

    public List<DevProjectCost> GetProjectCosts() => _db.Query(
        "SELECT * FROM dbo.v_dev_project_cost ORDER BY ProjectNo",
        r => new DevProjectCost
        {
            DevProjectId = r.GetInt("DevProjectId"),
            ProjectNo = r.GetStr("ProjectNo"),
            ProjectName = r.GetStr("ProjectName"),
            Status = r.GetStr("Status"),
            TotalInvestment = r.GetDec("TotalInvestment"),
            ActualCost = r.GetDec("ActualCost"),
            RemainingBudget = r.GetDec("RemainingBudget"),
            CostRate = r.GetDec("CostRate"),
            FundingAmount = r.GetDec("FundingAmount"),
            TenantCount = r.GetInt("TenantCount"),
            MonthlyRent = r.GetDec("MonthlyRent"),
            TargetNoi = r.GetDec("TargetNoi"),
        });

    /*================ フェーズ ================*/

    /// <summary>大規模商業施設開発の標準フェーズ。開業予定日からの月数で予定を置く。</summary>
    public static readonly (int StepNo, string PhaseName, int StartOffset, int EndOffset, decimal Ratio)[] StandardPhases =
    {
        (1, "用地取得",           -48, -42, 0.42m),
        (2, "基本設計",           -42, -36, 0.03m),
        (3, "実施設計・確認申請", -36, -30, 0.04m),
        (4, "造成・基礎工事",     -30, -20, 0.12m),
        (5, "本体施工",           -20,  -6, 0.32m),
        (6, "テナント工事",        -6,  -1, 0.05m),
        (7, "開業準備",            -3,   0, 0.02m),
    };

    public List<DevPhase> GetPhases(int projectId) => _db.Query(
        "SELECT * FROM dbo.t_dev_phase WHERE DevProjectId = @id ORDER BY StepNo",
        r => new DevPhase
        {
            PhaseId = r.GetInt("PhaseId"),
            DevProjectId = r.GetInt("DevProjectId"),
            StepNo = r.GetInt("StepNo"),
            PhaseName = r.GetStr("PhaseName"),
            PlannedStart = r.GetDateOrNull("PlannedStart"),
            PlannedEnd = r.GetDateOrNull("PlannedEnd"),
            ActualStart = r.GetDateOrNull("ActualStart"),
            ActualEnd = r.GetDateOrNull("ActualEnd"),
            BudgetAmount = r.GetDec("BudgetAmount"),
            ActualAmount = r.GetDec("ActualAmount"),
            ProgressRate = r.GetDec("ProgressRate"),
            Status = r.GetStr("Status"),
            Note = r.GetStrOrNull("Note"),
        },
        ("@id", projectId));

    /// <summary>標準フェーズを作る。既にフェーズがある場合は何もしない。</summary>
    public int CreateStandardPhases(int projectId)
    {
        var p = GetProject(projectId) ?? throw new InvalidOperationException("プロジェクトが見つかりません。");
        if (p.Phases.Count > 0) return 0;

        var openDate = p.PlannedOpenDate ?? DateTime.Today.AddYears(2);

        return _db.InTransaction((con, tx) =>
        {
            foreach (var (stepNo, name, startOffset, endOffset, ratio) in StandardPhases)
            {
                Database.Execute(con, tx,
                    """
                    INSERT INTO dbo.t_dev_phase
                        (DevProjectId, StepNo, PhaseName, PlannedStart, PlannedEnd, BudgetAmount, Status)
                    VALUES (@pid, @step, @name, @start, @end, @budget, N'PLAN')
                    """,
                    ("@pid", projectId), ("@step", stepNo), ("@name", name),
                    ("@start", openDate.AddMonths(startOffset)), ("@end", openDate.AddMonths(endOffset)),
                    ("@budget", Math.Round(p.TotalInvestment * ratio, 0)));
            }
            return StandardPhases.Length;
        });
    }

    public void SavePhase(DevPhase phase) => _db.Execute(
        """
        UPDATE dbo.t_dev_phase
        SET PhaseName = @name, PlannedStart = @pstart, PlannedEnd = @pend, ActualStart = @astart,
            ActualEnd = @aend, BudgetAmount = @budget, ActualAmount = @actual, ProgressRate = @rate,
            Status = @status, Note = @note
        WHERE PhaseId = @id
        """,
        ("@name", phase.PhaseName), ("@pstart", phase.PlannedStart), ("@pend", phase.PlannedEnd),
        ("@astart", phase.ActualStart), ("@aend", phase.ActualEnd), ("@budget", phase.BudgetAmount),
        ("@actual", phase.ActualAmount), ("@rate", phase.ProgressRate), ("@status", phase.Status),
        ("@note", phase.Note), ("@id", phase.PhaseId));

    /*================ 資金調達 ================*/

    public List<DevFunding> GetFundings(int? projectId = null) => _db.Query(
        """
        SELECT f.*, d.ProjectName, ISNULL(p.PartnerName, N'') AS PartnerName
        FROM dbo.t_dev_funding f
        INNER JOIN dbo.t_dev_project d ON d.DevProjectId = f.DevProjectId
        LEFT  JOIN dbo.m_partner p     ON p.PartnerId = f.PartnerId
        WHERE (@pid IS NULL OR f.DevProjectId = @pid)
        ORDER BY f.DevProjectId, f.FundingId
        """,
        r => new DevFunding
        {
            FundingId = r.GetInt("FundingId"),
            DevProjectId = r.GetInt("DevProjectId"),
            ProjectName = r.GetStr("ProjectName"),
            FundingType = r.GetStr("FundingType"),
            PartnerId = r.GetIntOrNull("PartnerId"),
            PartnerName = r.GetStr("PartnerName"),
            Amount = r.GetDec("Amount"),
            InterestRate = r.GetDec("InterestRate"),
            ExecuteDate = r.GetDateOrNull("ExecuteDate"),
            RepayStartDate = r.GetDateOrNull("RepayStartDate"),
            RepayMonths = r.GetInt("RepayMonths"),
            Status = r.GetStr("Status"),
            Note = r.GetStrOrNull("Note"),
        },
        ("@pid", projectId));

    public int SaveFunding(DevFunding f)
    {
        if (f.FundingId == 0)
        {
            return _db.InTransaction((con, tx) => Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.t_dev_funding
                    (DevProjectId, FundingType, PartnerId, Amount, InterestRate, ExecuteDate,
                     RepayStartDate, RepayMonths, Status, Note)
                VALUES (@pid, @type, @partner, @amount, @rate, @exec, @repayStart, @months, @status, @note);
                SELECT SCOPE_IDENTITY();
                """,
                FundingParams(f)));
        }

        _db.Execute(
            """
            UPDATE dbo.t_dev_funding
            SET FundingType = @type, PartnerId = @partner, Amount = @amount, InterestRate = @rate,
                ExecuteDate = @exec, RepayStartDate = @repayStart, RepayMonths = @months,
                Status = @status, Note = @note
            WHERE FundingId = @id
            """,
            FundingParams(f).Append(("@id", (object?)f.FundingId)).ToArray());
        return f.FundingId;
    }

    private static (string, object?)[] FundingParams(DevFunding f) => new (string, object?)[]
    {
        ("@pid", f.DevProjectId), ("@type", f.FundingType), ("@partner", f.PartnerId),
        ("@amount", f.Amount), ("@rate", f.InterestRate), ("@exec", f.ExecuteDate),
        ("@repayStart", f.RepayStartDate), ("@months", f.RepayMonths), ("@status", f.Status), ("@note", f.Note),
    };

    /*================ モール・区画 ================*/

    public List<Mall> GetMalls() => _db.Query(
        """
        SELECT m.*, ISNULL(d.ProjectName, N'') AS ProjectName, ISNULL(u.UserName, N'') AS ManagerUserName,
               ISNULL(x.UnitCount, 0) AS UnitCount, ISNULL(x.OccupiedCount, 0) AS OccupiedCount,
               ISNULL(x.MonthlyRent, 0) AS MonthlyRent
        FROM dbo.m_mall m
        LEFT JOIN dbo.t_dev_project d ON d.DevProjectId = m.DevProjectId
        LEFT JOIN dbo.m_user u        ON u.UserId = m.ManagerUserId
        OUTER APPLY (
            SELECT COUNT(*) AS UnitCount,
                   SUM(CASE WHEN u2.Status = N'OCCUPIED' THEN 1 ELSE 0 END) AS OccupiedCount,
                   (SELECT ISNULL(SUM(tc.BaseRent + tc.CommonFee), 0)
                    FROM dbo.t_tenant_contract tc
                    INNER JOIN dbo.m_mall_unit u3 ON u3.UnitId = tc.UnitId
                    WHERE u3.MallId = m.MallId AND tc.Status = N'ACTIVE') AS MonthlyRent
            FROM dbo.m_mall_unit u2 WHERE u2.MallId = m.MallId
        ) x
        ORDER BY m.MallCode
        """,
        r => new Mall
        {
            MallId = r.GetInt("MallId"),
            MallCode = r.GetStr("MallCode"),
            MallName = r.GetStr("MallName"),
            DevProjectId = r.GetIntOrNull("DevProjectId"),
            ProjectName = r.GetStr("ProjectName"),
            Address = r.GetStrOrNull("Address"),
            OpenDate = r.GetDateOrNull("OpenDate"),
            FloorCount = r.GetInt("FloorCount"),
            LeasableArea = r.GetDec("LeasableArea"),
            ParkingCount = r.GetInt("ParkingCount"),
            ManagerUserId = r.GetIntOrNull("ManagerUserId"),
            ManagerUserName = r.GetStr("ManagerUserName"),
            IsActive = r.GetBool("IsActive"),
            UnitCount = r.GetInt("UnitCount"),
            OccupiedCount = r.GetInt("OccupiedCount"),
            MonthlyRent = r.GetDec("MonthlyRent"),
        });

    public List<MallUnit> GetUnits(int? mallId = null, string? status = null) => _db.Query(
        """
        SELECT u.*, m.MallName, ISNULL(tc.ShopName, N'') AS ShopName
        FROM dbo.m_mall_unit u
        INNER JOIN dbo.m_mall m ON m.MallId = u.MallId
        OUTER APPLY (
            SELECT TOP (1) x.ShopName FROM dbo.t_tenant_contract x
            WHERE x.UnitId = u.UnitId AND x.Status IN (N'ACTIVE', N'APPROVED')
            ORDER BY x.StartDate DESC
        ) tc
        WHERE (@mall IS NULL OR u.MallId = @mall)
          AND (@status IS NULL OR u.Status = @status)
        ORDER BY u.MallId, u.UnitCode
        """,
        r => new MallUnit
        {
            UnitId = r.GetInt("UnitId"),
            MallId = r.GetInt("MallId"),
            MallName = r.GetStr("MallName"),
            UnitCode = r.GetStr("UnitCode"),
            UnitName = r.GetStr("UnitName"),
            FloorNo = r.GetStrOrNull("FloorNo"),
            Area = r.GetDec("Area"),
            CategoryName = r.GetStrOrNull("CategoryName"),
            BaseRentPerSqm = r.GetDec("BaseRentPerSqm"),
            Status = r.GetStr("Status"),
            ShopName = r.GetStr("ShopName"),
        },
        ("@mall", mallId), ("@status", Nz(status)));

    public int SaveUnit(MallUnit u)
    {
        if (u.UnitId == 0)
        {
            return _db.InTransaction((con, tx) => Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.m_mall_unit (MallId, UnitCode, UnitName, FloorNo, Area, CategoryName, BaseRentPerSqm, Status)
                VALUES (@mall, @code, @name, @floor, @area, @cat, @rent, @status);
                SELECT SCOPE_IDENTITY();
                """,
                ("@mall", u.MallId), ("@code", u.UnitCode), ("@name", u.UnitName), ("@floor", u.FloorNo),
                ("@area", u.Area), ("@cat", u.CategoryName), ("@rent", u.BaseRentPerSqm), ("@status", u.Status)));
        }

        _db.Execute(
            """
            UPDATE dbo.m_mall_unit
            SET UnitCode = @code, UnitName = @name, FloorNo = @floor, Area = @area,
                CategoryName = @cat, BaseRentPerSqm = @rent, Status = @status
            WHERE UnitId = @id
            """,
            ("@code", u.UnitCode), ("@name", u.UnitName), ("@floor", u.FloorNo), ("@area", u.Area),
            ("@cat", u.CategoryName), ("@rent", u.BaseRentPerSqm), ("@status", u.Status), ("@id", u.UnitId));
        return u.UnitId;
    }

    /*================ テナント契約 ================*/

    public List<TenantContract> GetTenantContracts(int? mallId = null, string? status = null, string? keyword = null)
        => _db.Query(
            """
            SELECT tc.*, u.UnitCode, u.Area AS UnitArea, m.MallName, p.PartnerName
            FROM dbo.t_tenant_contract tc
            INNER JOIN dbo.m_mall_unit u ON u.UnitId = tc.UnitId
            INNER JOIN dbo.m_mall m      ON m.MallId = u.MallId
            INNER JOIN dbo.m_partner p   ON p.PartnerId = tc.PartnerId
            WHERE (@mall IS NULL OR m.MallId = @mall)
              AND (@status IS NULL OR tc.Status = @status)
              AND (@kw IS NULL OR tc.ShopName LIKE @kw OR p.PartnerName LIKE @kw OR tc.ContractNo LIKE @kw)
            ORDER BY m.MallCode, u.UnitCode
            """,
            MapTenantContract, ("@mall", mallId), ("@status", Nz(status)),
            ("@kw", string.IsNullOrWhiteSpace(keyword) ? null : $"%{keyword}%"));

    public TenantContract? GetTenantContract(int contractId) => _db.QueryFirst(
        """
        SELECT tc.*, u.UnitCode, u.Area AS UnitArea, m.MallName, p.PartnerName
        FROM dbo.t_tenant_contract tc
        INNER JOIN dbo.m_mall_unit u ON u.UnitId = tc.UnitId
        INNER JOIN dbo.m_mall m      ON m.MallId = u.MallId
        INNER JOIN dbo.m_partner p   ON p.PartnerId = tc.PartnerId
        WHERE tc.TenantContractId = @id
        """,
        MapTenantContract, ("@id", contractId));

    private static TenantContract MapTenantContract(SqlDataReader r) => new()
    {
        TenantContractId = r.GetInt("TenantContractId"),
        ContractNo = r.GetStr("ContractNo"),
        UnitId = r.GetInt("UnitId"),
        UnitCode = r.GetStr("UnitCode"),
        UnitArea = r.GetDec("UnitArea"),
        MallName = r.GetStr("MallName"),
        PartnerId = r.GetInt("PartnerId"),
        PartnerName = r.GetStr("PartnerName"),
        ShopName = r.GetStr("ShopName"),
        ContractDate = r.GetDate("ContractDate"),
        StartDate = r.GetDate("StartDate"),
        EndDate = r.GetDateOrNull("EndDate"),
        OpenDate = r.GetDateOrNull("OpenDate"),
        BaseRent = r.GetDec("BaseRent"),
        CommonFee = r.GetDec("CommonFee"),
        SalesRatePct = r.GetDec("SalesRatePct"),
        MinGuaranteeRent = r.GetDec("MinGuaranteeRent"),
        DepositAmount = r.GetDec("DepositAmount"),
        KeyMoney = r.GetDec("KeyMoney"),
        Status = r.GetStr("Status"),
        TerminateDate = r.GetDateOrNull("TerminateDate"),
        Remarks = r.GetStrOrNull("Remarks"),
    };

    public int SaveTenantContract(TenantContract c, int? userId = null)
    {
        if (c.TenantContractId == 0)
        {
            return _db.InTransaction((con, tx) =>
            {
                if (string.IsNullOrWhiteSpace(c.ContractNo))
                    c.ContractNo = NumberGenerator.Next(con, tx, "TC", c.ContractDate);

                var id = Database.InsertReturningId(con, tx,
                    """
                    INSERT INTO dbo.t_tenant_contract
                        (ContractNo, UnitId, PartnerId, ShopName, ContractDate, StartDate, EndDate, OpenDate,
                         BaseRent, CommonFee, SalesRatePct, MinGuaranteeRent, DepositAmount, KeyMoney,
                         Status, TerminateDate, Remarks, CreatedBy)
                    VALUES
                        (@no, @unit, @partner, @shop, @cdate, @start, @end, @open,
                         @rent, @cf, @rate, @min, @deposit, @keyMoney,
                         @status, @terminate, @remarks, @by);
                    SELECT SCOPE_IDENTITY();
                    """,
                    TenantParams(c).Append(("@by", (object?)userId)).ToArray());
                c.TenantContractId = id;
                return id;
            });
        }

        _db.Execute(
            """
            UPDATE dbo.t_tenant_contract
            SET UnitId = @unit, PartnerId = @partner, ShopName = @shop, ContractDate = @cdate,
                StartDate = @start, EndDate = @end, OpenDate = @open, BaseRent = @rent, CommonFee = @cf,
                SalesRatePct = @rate, MinGuaranteeRent = @min, DepositAmount = @deposit, KeyMoney = @keyMoney,
                Status = @status, TerminateDate = @terminate, Remarks = @remarks
            WHERE TenantContractId = @id
            """,
            TenantParams(c).Append(("@id", (object?)c.TenantContractId)).ToArray());
        return c.TenantContractId;
    }

    private static (string, object?)[] TenantParams(TenantContract c) => new (string, object?)[]
    {
        ("@no", c.ContractNo), ("@unit", c.UnitId), ("@partner", c.PartnerId), ("@shop", c.ShopName),
        ("@cdate", c.ContractDate), ("@start", c.StartDate), ("@end", c.EndDate), ("@open", c.OpenDate),
        ("@rent", c.BaseRent), ("@cf", c.CommonFee), ("@rate", c.SalesRatePct), ("@min", c.MinGuaranteeRent),
        ("@deposit", c.DepositAmount), ("@keyMoney", c.KeyMoney), ("@status", c.Status),
        ("@terminate", c.TerminateDate), ("@remarks", c.Remarks),
    };

    public void SubmitTenantContract(int contractId, int userId)
    {
        var c = GetTenantContract(contractId) ?? throw new InvalidOperationException("テナント契約が見つかりません。");

        _db.InTransaction((con, tx) =>
        {
            var routed = _approval.Submit(con, tx, "TENANT", contractId, c.ContractNo,
                                          $"{c.MallName} {c.UnitCode} {c.ShopName} 月額 {c.MonthlyTotal:N0}円",
                                          c.MonthlyTotal, SegmentCode, userId);
            Database.Execute(con, tx,
                "UPDATE dbo.t_tenant_contract SET Status = @status WHERE TenantContractId = @id",
                ("@status", routed ? "PENDING" : "APPROVED"), ("@id", contractId));
            UpdateUnitStatus(con, tx, c.UnitId);
        });
    }

    public void ApplyTenantApproval(int contractId, ApprovalOutcome outcome) => _db.InTransaction((con, tx) =>
    {
        var status = outcome switch
        {
            ApprovalOutcome.Completed => "APPROVED",
            ApprovalOutcome.Rejected => "DRAFT",
            _ => "PENDING",
        };
        Database.Execute(con, tx, "UPDATE dbo.t_tenant_contract SET Status = @status WHERE TenantContractId = @id",
                         ("@status", status), ("@id", contractId));

        var unitId = Database.Scalar(con, tx,
            "SELECT UnitId FROM dbo.t_tenant_contract WHERE TenantContractId = @id", ("@id", contractId));
        if (unitId is not null) UpdateUnitStatus(con, tx, Convert.ToInt32(unitId));
    });

    /// <summary>契約開始日が来た契約を「契約中」にし、区画を入居中にする。</summary>
    public int ActivateStartedContracts(DateTime? asOf = null)
    {
        var today = asOf ?? DateTime.Today;
        return _db.InTransaction((con, tx) =>
        {
            var count = Database.Execute(con, tx,
                """
                UPDATE dbo.t_tenant_contract
                SET Status = N'ACTIVE'
                WHERE Status = N'APPROVED' AND StartDate <= @today
                """,
                ("@today", today));

            Database.Execute(con, tx,
                """
                UPDATE u SET Status = N'OCCUPIED'
                FROM dbo.m_mall_unit u
                WHERE EXISTS (SELECT 1 FROM dbo.t_tenant_contract tc
                              WHERE tc.UnitId = u.UnitId AND tc.Status = N'ACTIVE')
                """);
            return count;
        });
    }

    private static void UpdateUnitStatus(SqlConnection con, SqlTransaction tx, int unitId)
        => Database.Execute(con, tx,
            """
            UPDATE dbo.m_mall_unit
            SET Status = CASE
                WHEN EXISTS (SELECT 1 FROM dbo.t_tenant_contract tc
                             WHERE tc.UnitId = @id AND tc.Status = N'ACTIVE') THEN N'OCCUPIED'
                WHEN EXISTS (SELECT 1 FROM dbo.t_tenant_contract tc
                             WHERE tc.UnitId = @id AND tc.Status IN (N'PENDING', N'APPROVED')) THEN N'RESERVED'
                ELSE N'VACANT' END
            WHERE UnitId = @id
            """,
            ("@id", unitId));

    /// <summary>テナントの解約。区画を空きに戻す。</summary>
    public void TerminateTenantContract(int contractId, DateTime terminateDate) => _db.InTransaction((con, tx) =>
    {
        Database.Execute(con, tx,
            """
            UPDATE dbo.t_tenant_contract
            SET Status = N'TERMINATED', TerminateDate = @date
            WHERE TenantContractId = @id
            """,
            ("@date", terminateDate), ("@id", contractId));

        var unitId = Database.Scalar(con, tx,
            "SELECT UnitId FROM dbo.t_tenant_contract WHERE TenantContractId = @id", ("@id", contractId));
        if (unitId is not null) UpdateUnitStatus(con, tx, Convert.ToInt32(unitId));
    });

    /*================ テナント売上と歩合賃料 ================*/

    public List<TenantSales> GetTenantSales(string? salesYm = null, int? contractId = null) => _db.Query(
        """
        SELECT s.*, tc.ShopName, u.UnitCode
        FROM dbo.t_tenant_sales s
        INNER JOIN dbo.t_tenant_contract tc ON tc.TenantContractId = s.TenantContractId
        INNER JOIN dbo.m_mall_unit u        ON u.UnitId = tc.UnitId
        WHERE (@ym IS NULL OR s.SalesYm = @ym)
          AND (@cid IS NULL OR s.TenantContractId = @cid)
        ORDER BY s.SalesYm DESC, u.UnitCode
        """,
        r => new TenantSales
        {
            SalesId = r.GetInt("SalesId"),
            TenantContractId = r.GetInt("TenantContractId"),
            ShopName = r.GetStr("ShopName"),
            UnitCode = r.GetStr("UnitCode"),
            SalesYm = r.GetStr("SalesYm"),
            SalesAmount = r.GetDec("SalesAmount"),
            ReportedDate = r.GetDateOrNull("ReportedDate"),
            RentAmount = r.GetDec("RentAmount"),
            InvoiceId = r.GetIntOrNull("InvoiceId"),
            Note = r.GetStrOrNull("Note"),
        },
        ("@ym", Nz(salesYm)), ("@cid", contractId));

    /// <summary>
    /// テナントの売上報告を登録し、確定賃料 (固定賃料と歩合賃料の高い方) を計算する。
    /// 同じ月の報告があれば上書きする。
    /// </summary>
    public decimal ReportSales(int tenantContractId, string salesYm, decimal salesAmount, DateTime? reportedDate = null)
    {
        var contract = GetTenantContract(tenantContractId)
                       ?? throw new InvalidOperationException("テナント契約が見つかりません。");

        var rent = contract.CalcRent(salesAmount);

        _db.Execute(
            """
            UPDATE dbo.t_tenant_sales
            SET SalesAmount = @sales, ReportedDate = @date, RentAmount = @rent
            WHERE TenantContractId = @cid AND SalesYm = @ym;

            IF @@ROWCOUNT = 0
            INSERT INTO dbo.t_tenant_sales (TenantContractId, SalesYm, SalesAmount, ReportedDate, RentAmount)
            VALUES (@cid, @ym, @sales, @date, @rent);
            """,
            ("@cid", tenantContractId), ("@ym", salesYm), ("@sales", salesAmount),
            ("@date", reportedDate ?? DateTime.Today), ("@rent", rent));

        return rent;
    }

    /// <summary>
    /// 指定月のテナント賃料を請求にする。
    /// 売上報告があればその確定賃料を、無ければ固定賃料を使う。共益費は別明細で立てる。
    /// </summary>
    public int CreateMonthlyInvoices(string billingYm, DateTime invoiceDate, int? userId = null)
    {
        var taxes = _master.GetTaxClasses();
        var items = _master.GetItems(null, SegmentCode, false);
        var tax10 = taxes.First(t => t.TaxClassCode == "T10");
        var rentItem = items.FirstOrDefault(i => i.ItemCode == "MALL-RENT");
        var feeItem = items.FirstOrDefault(i => i.ItemCode == "MALL-CF");

        var contracts = GetTenantContracts(status: "ACTIVE");
        var created = 0;

        foreach (var c in contracts)
        {
            if (_invoices.Exists("TENANT", c.TenantContractId, billingYm)) continue;

            var sales = GetTenantSales(billingYm, c.TenantContractId).FirstOrDefault();
            var rent = sales?.RentAmount > 0 ? sales.RentAmount : c.BaseRent;

            var invoice = new Invoice
            {
                InvoiceDate = invoiceDate,
                SegmentCode = SegmentCode,
                SourceType = "TENANT",
                SourceId = c.TenantContractId,
                PartnerId = c.PartnerId,
                BillingYm = billingYm,
                Subject = $"{c.MallName} {c.UnitCode} {c.ShopName} {billingYm[..4]}年{billingYm[4..]}月分",
                DueDate = InvoiceService.EndOfNextMonth(invoiceDate),
            };

            invoice.Lines.Add(new InvoiceLine
            {
                ItemId = rentItem?.ItemId,
                ItemName = sales is not null && c.IsPercentageRent ? "テナント賃料 (歩合精算後)" : "テナント賃料",
                Quantity = 1, UnitName = "月", UnitPrice = rent, Amount = rent,
                TaxClassId = tax10.TaxClassId,
                AccountId = rentItem?.AccountId,
                Note = sales is not null ? $"報告売上 {sales.SalesAmount:N0}円 / 歩合率 {c.SalesRatePct:0.0}%" : null,
            });

            if (c.CommonFee > 0)
            {
                invoice.Lines.Add(new InvoiceLine
                {
                    ItemId = feeItem?.ItemId,
                    ItemName = "共益費",
                    Quantity = 1, UnitName = "月", UnitPrice = c.CommonFee, Amount = c.CommonFee,
                    TaxClassId = tax10.TaxClassId,
                    AccountId = feeItem?.AccountId,
                });
            }

            var invoiceId = _invoices.Create(invoice, userId);

            if (sales is not null)
            {
                _db.Execute("UPDATE dbo.t_tenant_sales SET InvoiceId = @inv WHERE SalesId = @id",
                            ("@inv", invoiceId), ("@id", sales.SalesId));
            }
            created++;
        }

        return created;
    }
}
