using Microsoft.Data.SqlClient;
using HousingErp.Core.Data;
using HousingErp.Core.Models;

namespace HousingErp.Core.Services;

/// <summary>
/// ① 戸建住宅販売事業のうち、物件と販売活動まわり。
/// 用地仕入 → 分譲地 → 区画 → 見込客・商談、という前半の流れを扱う。
/// </summary>
public sealed class HousingService
{
    private readonly Database _db;

    public HousingService(Database db) => _db = db;

    /*================ 分譲地 ================*/

    public List<Subdivision> GetSubdivisions(string? status = null) => _db.Query(
        """
        SELECT s.*,
               ISNULL(l.LotCount, 0)       AS LotCount,
               ISNULL(l.SoldCount, 0)      AS SoldCount,
               ISNULL(l.TotalListPrice, 0) AS TotalListPrice
        FROM dbo.m_subdivision s
        OUTER APPLY (
            SELECT COUNT(*) AS LotCount,
                   SUM(CASE WHEN x.Status IN (N'CONTRACTED', N'BUILDING', N'DELIVERED') THEN 1 ELSE 0 END) AS SoldCount,
                   SUM(x.ListPrice) AS TotalListPrice
            FROM dbo.t_house_lot x WHERE x.SubdivisionId = s.SubdivisionId
        ) l
        WHERE (@status IS NULL OR s.Status = @status)
        ORDER BY s.SubdivisionCode
        """,
        r => new Subdivision
        {
            SubdivisionId = r.GetInt("SubdivisionId"),
            SubdivisionCode = r.GetStr("SubdivisionCode"),
            SubdivisionName = r.GetStr("SubdivisionName"),
            Prefecture = r.GetStrOrNull("Prefecture"),
            Address = r.GetStrOrNull("Address"),
            TotalLots = r.GetInt("TotalLots"),
            SalesStartDate = r.GetDateOrNull("SalesStartDate"),
            Status = r.GetStr("Status"),
            DepartmentId = r.GetIntOrNull("DepartmentId"),
            Remarks = r.GetStrOrNull("Remarks"),
            LotCount = r.GetInt("LotCount"),
            SoldCount = r.GetInt("SoldCount"),
            TotalListPrice = r.GetDec("TotalListPrice"),
        },
        ("@status", string.IsNullOrWhiteSpace(status) ? null : status));

    public int SaveSubdivision(Subdivision s)
    {
        if (s.SubdivisionId == 0)
        {
            return _db.InTransaction((con, tx) => Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.m_subdivision
                    (SubdivisionCode, SubdivisionName, Prefecture, Address, TotalLots, SalesStartDate,
                     Status, DepartmentId, Remarks)
                VALUES (@code, @name, @pref, @addr, @lots, @start, @status, @dept, @remarks);
                SELECT SCOPE_IDENTITY();
                """,
                SubdivisionParams(s)));
        }

        _db.Execute(
            """
            UPDATE dbo.m_subdivision
            SET SubdivisionCode = @code, SubdivisionName = @name, Prefecture = @pref, Address = @addr,
                TotalLots = @lots, SalesStartDate = @start, Status = @status, DepartmentId = @dept, Remarks = @remarks
            WHERE SubdivisionId = @id
            """,
            SubdivisionParams(s).Append(("@id", (object?)s.SubdivisionId)).ToArray());
        return s.SubdivisionId;
    }

    private static (string, object?)[] SubdivisionParams(Subdivision s) => new (string, object?)[]
    {
        ("@code", s.SubdivisionCode), ("@name", s.SubdivisionName), ("@pref", s.Prefecture),
        ("@addr", s.Address), ("@lots", s.TotalLots), ("@start", s.SalesStartDate),
        ("@status", s.Status), ("@dept", s.DepartmentId), ("@remarks", s.Remarks),
    };

    /*================ 用地仕入 ================*/

    public List<LandAcquisition> GetLands(string? status = null) => _db.Query(
        """
        SELECT l.*, ISNULL(s.SubdivisionName, N'') AS SubdivisionName, ISNULL(p.PartnerName, N'') AS SellerName
        FROM dbo.t_land_acquisition l
        LEFT JOIN dbo.m_subdivision s ON s.SubdivisionId = l.SubdivisionId
        LEFT JOIN dbo.m_partner p     ON p.PartnerId     = l.SellerPartnerId
        WHERE (@status IS NULL OR l.Status = @status)
        ORDER BY l.LandNo DESC
        """,
        MapLand, ("@status", string.IsNullOrWhiteSpace(status) ? null : status));

    public LandAcquisition? GetLand(int landId) => _db.QueryFirst(
        """
        SELECT l.*, ISNULL(s.SubdivisionName, N'') AS SubdivisionName, ISNULL(p.PartnerName, N'') AS SellerName
        FROM dbo.t_land_acquisition l
        LEFT JOIN dbo.m_subdivision s ON s.SubdivisionId = l.SubdivisionId
        LEFT JOIN dbo.m_partner p     ON p.PartnerId     = l.SellerPartnerId
        WHERE l.LandId = @id
        """,
        MapLand, ("@id", landId));

    private static LandAcquisition MapLand(SqlDataReader r) => new()
    {
        LandId = r.GetInt("LandId"),
        LandNo = r.GetStr("LandNo"),
        SubdivisionId = r.GetIntOrNull("SubdivisionId"),
        SubdivisionName = r.GetStr("SubdivisionName"),
        LandName = r.GetStr("LandName"),
        Address = r.GetStrOrNull("Address"),
        LandArea = r.GetDec("LandArea"),
        SellerPartnerId = r.GetIntOrNull("SellerPartnerId"),
        SellerName = r.GetStr("SellerName"),
        ContractDate = r.GetDateOrNull("ContractDate"),
        SettlementDate = r.GetDateOrNull("SettlementDate"),
        LandPrice = r.GetDec("LandPrice"),
        BrokerFee = r.GetDec("BrokerFee"),
        OtherCost = r.GetDec("OtherCost"),
        TotalCost = r.GetDec("TotalCost"),
        Status = r.GetStr("Status"),
        Remarks = r.GetStrOrNull("Remarks"),
    };

    public int SaveLand(LandAcquisition l, int? userId = null)
    {
        if (l.LandId == 0)
        {
            return _db.InTransaction((con, tx) =>
            {
                if (string.IsNullOrWhiteSpace(l.LandNo))
                    l.LandNo = NumberGenerator.Next(con, tx, "LND", l.ContractDate ?? DateTime.Today);

                return Database.InsertReturningId(con, tx,
                    """
                    INSERT INTO dbo.t_land_acquisition
                        (LandNo, SubdivisionId, LandName, Address, LandArea, SellerPartnerId,
                         ContractDate, SettlementDate, LandPrice, BrokerFee, OtherCost, Status, Remarks, CreatedBy)
                    VALUES
                        (@no, @sub, @name, @addr, @area, @seller,
                         @cdate, @sdate, @price, @broker, @other, @status, @remarks, @by);
                    SELECT SCOPE_IDENTITY();
                    """,
                    LandParams(l).Append(("@by", (object?)userId)).ToArray());
            });
        }

        _db.Execute(
            """
            UPDATE dbo.t_land_acquisition
            SET LandNo = @no, SubdivisionId = @sub, LandName = @name, Address = @addr, LandArea = @area,
                SellerPartnerId = @seller, ContractDate = @cdate, SettlementDate = @sdate,
                LandPrice = @price, BrokerFee = @broker, OtherCost = @other, Status = @status, Remarks = @remarks
            WHERE LandId = @id
            """,
            LandParams(l).Append(("@id", (object?)l.LandId)).ToArray());
        return l.LandId;
    }

    private static (string, object?)[] LandParams(LandAcquisition l) => new (string, object?)[]
    {
        ("@no", l.LandNo), ("@sub", l.SubdivisionId), ("@name", l.LandName), ("@addr", l.Address),
        ("@area", l.LandArea), ("@seller", l.SellerPartnerId), ("@cdate", l.ContractDate),
        ("@sdate", l.SettlementDate), ("@price", l.LandPrice), ("@broker", l.BrokerFee),
        ("@other", l.OtherCost), ("@status", l.Status), ("@remarks", l.Remarks),
    };

    /// <summary>
    /// 用地の取得原価を、その用地に属する区画へ土地面積で按分する。
    /// 分譲地の造成後、区画ごとの採算を見るために使う。
    /// </summary>
    public int AllocateLandCost(int landId)
    {
        var land = GetLand(landId) ?? throw new InvalidOperationException("用地が見つかりません。");

        return _db.InTransaction((con, tx) =>
        {
            var lots = Database.Query(con, tx,
                "SELECT LotId, LandArea FROM dbo.t_house_lot WHERE LandId = @id ORDER BY LotId",
                r => (LotId: r.GetInt("LotId"), Area: r.GetDec("LandArea")), ("@id", landId));

            if (lots.Count == 0) return 0;

            var totalArea = lots.Sum(l => l.Area);
            if (totalArea <= 0) return 0;

            var remaining = land.TotalCost;
            for (var i = 0; i < lots.Count; i++)
            {
                var cost = i == lots.Count - 1
                    ? remaining
                    : Math.Round(land.TotalCost * lots[i].Area / totalArea, 0);
                remaining -= cost;

                Database.Execute(con, tx,
                    "UPDATE dbo.t_house_lot SET LandCost = @cost WHERE LotId = @id",
                    ("@cost", cost), ("@id", lots[i].LotId));
            }
            return lots.Count;
        });
    }

    /*================ 区画 (住宅物件) ================*/

    public List<HouseLot> GetLots(int? subdivisionId = null, string? status = null,
                                  string? saleType = null, string? keyword = null)
        => _db.Query(
            """
            SELECT l.*, ISNULL(s.SubdivisionName, N'') AS SubdivisionName,
                   ISNULL(i.ItemName, N'') AS PlanName, ISNULL(u.UserName, N'') AS SalesUserName
            FROM dbo.t_house_lot l
            LEFT JOIN dbo.m_subdivision s ON s.SubdivisionId = l.SubdivisionId
            LEFT JOIN dbo.m_item i        ON i.ItemId        = l.PlanItemId
            LEFT JOIN dbo.m_user u        ON u.UserId        = l.SalesUserId
            WHERE (@sub IS NULL OR l.SubdivisionId = @sub)
              AND (@status IS NULL OR l.Status = @status)
              AND (@saleType IS NULL OR l.SaleType = @saleType)
              AND (@kw IS NULL OR l.LotName LIKE @kw OR l.LotNo LIKE @kw OR l.Address LIKE @kw)
            ORDER BY l.LotNo
            """,
            MapLot,
            ("@sub", subdivisionId), ("@status", Nz(status)), ("@saleType", Nz(saleType)),
            ("@kw", string.IsNullOrWhiteSpace(keyword) ? null : $"%{keyword}%"));

    public HouseLot? GetLot(int lotId) => _db.QueryFirst(
        """
        SELECT l.*, ISNULL(s.SubdivisionName, N'') AS SubdivisionName,
               ISNULL(i.ItemName, N'') AS PlanName, ISNULL(u.UserName, N'') AS SalesUserName
        FROM dbo.t_house_lot l
        LEFT JOIN dbo.m_subdivision s ON s.SubdivisionId = l.SubdivisionId
        LEFT JOIN dbo.m_item i        ON i.ItemId        = l.PlanItemId
        LEFT JOIN dbo.m_user u        ON u.UserId        = l.SalesUserId
        WHERE l.LotId = @id
        """,
        MapLot, ("@id", lotId));

    private static object? Nz(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    private static HouseLot MapLot(SqlDataReader r) => new()
    {
        LotId = r.GetInt("LotId"),
        LotNo = r.GetStr("LotNo"),
        SubdivisionId = r.GetIntOrNull("SubdivisionId"),
        SubdivisionName = r.GetStr("SubdivisionName"),
        LandId = r.GetIntOrNull("LandId"),
        LotName = r.GetStr("LotName"),
        SaleType = r.GetStr("SaleType"),
        Address = r.GetStrOrNull("Address"),
        LandArea = r.GetDec("LandArea"),
        BuildingArea = r.GetDec("BuildingArea"),
        FloorPlan = r.GetStrOrNull("FloorPlan"),
        PlanItemId = r.GetIntOrNull("PlanItemId"),
        PlanName = r.GetStr("PlanName"),
        ListPrice = r.GetDec("ListPrice"),
        LandCost = r.GetDec("LandCost"),
        BuildingBudget = r.GetDec("BuildingBudget"),
        Status = r.GetStr("Status"),
        SalesUserId = r.GetIntOrNull("SalesUserId"),
        SalesUserName = r.GetStr("SalesUserName"),
        CompletionDate = r.GetDateOrNull("CompletionDate"),
        Remarks = r.GetStrOrNull("Remarks"),
    };

    public int SaveLot(HouseLot l)
    {
        if (l.LotId == 0)
        {
            return _db.InTransaction((con, tx) =>
            {
                if (string.IsNullOrWhiteSpace(l.LotNo))
                    l.LotNo = NumberGenerator.Next(con, tx, "LOT");

                return Database.InsertReturningId(con, tx,
                    """
                    INSERT INTO dbo.t_house_lot
                        (LotNo, SubdivisionId, LandId, LotName, SaleType, Address, LandArea, BuildingArea,
                         FloorPlan, PlanItemId, ListPrice, LandCost, BuildingBudget, Status, SalesUserId,
                         CompletionDate, Remarks)
                    VALUES
                        (@no, @sub, @land, @name, @saleType, @addr, @larea, @barea,
                         @plan, @item, @price, @lcost, @budget, @status, @user, @comp, @remarks);
                    SELECT SCOPE_IDENTITY();
                    """,
                    LotParams(l));
            });
        }

        _db.Execute(
            """
            UPDATE dbo.t_house_lot
            SET LotNo = @no, SubdivisionId = @sub, LandId = @land, LotName = @name, SaleType = @saleType,
                Address = @addr, LandArea = @larea, BuildingArea = @barea, FloorPlan = @plan,
                PlanItemId = @item, ListPrice = @price, LandCost = @lcost, BuildingBudget = @budget,
                Status = @status, SalesUserId = @user, CompletionDate = @comp, Remarks = @remarks
            WHERE LotId = @id
            """,
            LotParams(l).Append(("@id", (object?)l.LotId)).ToArray());
        return l.LotId;
    }

    private static (string, object?)[] LotParams(HouseLot l) => new (string, object?)[]
    {
        ("@no", l.LotNo), ("@sub", l.SubdivisionId), ("@land", l.LandId), ("@name", l.LotName),
        ("@saleType", l.SaleType), ("@addr", l.Address), ("@larea", l.LandArea), ("@barea", l.BuildingArea),
        ("@plan", l.FloorPlan), ("@item", l.PlanItemId), ("@price", l.ListPrice), ("@lcost", l.LandCost),
        ("@budget", l.BuildingBudget), ("@status", l.Status), ("@user", l.SalesUserId),
        ("@comp", l.CompletionDate), ("@remarks", l.Remarks),
    };

    /// <summary>区画別の採算 (売上 - 土地原価 - 実際原価)。</summary>
    public List<LotProfit> GetLotProfits(int? subdivisionId = null) => _db.Query(
        """
        SELECT v.*
        FROM dbo.v_lot_profit v
        LEFT JOIN dbo.t_house_lot l ON l.LotId = v.LotId
        WHERE (@sub IS NULL OR l.SubdivisionId = @sub)
        ORDER BY v.LotNo
        """,
        r => new LotProfit
        {
            LotId = r.GetInt("LotId"),
            LotNo = r.GetStr("LotNo"),
            LotName = r.GetStr("LotName"),
            Status = r.GetStr("Status"),
            SubdivisionName = r.GetStr("SubdivisionName"),
            ListPrice = r.GetDec("ListPrice"),
            ContractId = r.GetIntOrNull("ContractId"),
            ContractNo = r.GetStr("ContractNo"),
            ContractAmount = r.GetDec("ContractAmount"),
            LandCost = r.GetDec("LandCost"),
            ActualCost = r.GetDec("ActualCost"),
            TotalCost = r.GetDec("TotalCost"),
            GrossProfit = r.GetDec("GrossProfit"),
        },
        ("@sub", subdivisionId));

    /*================ 見込客・商談 ================*/

    public List<Lead> GetLeads(string? status = null, int? salesUserId = null, string? keyword = null)
        => _db.Query(
            """
            SELECT l.*, ISNULL(u.UserName, N'') AS SalesUserName,
                   ISNULL(v.VisitCount, 0) AS VisitCount, v.LastVisitDate
            FROM dbo.t_lead l
            LEFT JOIN dbo.m_user u ON u.UserId = l.SalesUserId
            OUTER APPLY (
                SELECT COUNT(*) AS VisitCount, MAX(x.VisitDate) AS LastVisitDate
                FROM dbo.t_visit_log x WHERE x.LeadId = l.LeadId
            ) v
            WHERE (@status IS NULL OR l.Status = @status)
              AND (@user IS NULL OR l.SalesUserId = @user)
              AND (@kw IS NULL OR l.LeadName LIKE @kw OR l.LeadKana LIKE @kw OR l.Tel LIKE @kw)
            ORDER BY l.InquiryDate DESC
            """,
            MapLead, ("@status", Nz(status)), ("@user", salesUserId),
            ("@kw", string.IsNullOrWhiteSpace(keyword) ? null : $"%{keyword}%"));

    public Lead? GetLead(int leadId) => _db.QueryFirst(
        """
        SELECT l.*, ISNULL(u.UserName, N'') AS SalesUserName, 0 AS VisitCount, NULL AS LastVisitDate
        FROM dbo.t_lead l
        LEFT JOIN dbo.m_user u ON u.UserId = l.SalesUserId
        WHERE l.LeadId = @id
        """,
        MapLead, ("@id", leadId));

    private static Lead MapLead(SqlDataReader r) => new()
    {
        LeadId = r.GetInt("LeadId"),
        LeadNo = r.GetStr("LeadNo"),
        LeadName = r.GetStr("LeadName"),
        LeadKana = r.GetStrOrNull("LeadKana"),
        Tel = r.GetStrOrNull("Tel"),
        Email = r.GetStrOrNull("Email"),
        Address = r.GetStrOrNull("Address"),
        SourceType = r.GetStr("SourceType"),
        InquiryDate = r.GetDate("InquiryDate"),
        DesiredArea = r.GetStrOrNull("DesiredArea"),
        BudgetAmount = r.GetDec("BudgetAmount"),
        FamilySize = r.GetInt("FamilySize"),
        Rank = r.GetStr("Rank"),
        Status = r.GetStr("Status"),
        SalesUserId = r.GetIntOrNull("SalesUserId"),
        SalesUserName = r.GetStr("SalesUserName"),
        PartnerId = r.GetIntOrNull("PartnerId"),
        LostReason = r.GetStrOrNull("LostReason"),
        Remarks = r.GetStrOrNull("Remarks"),
        VisitCount = r.HasColumn("VisitCount") ? r.GetInt("VisitCount") : 0,
        LastVisitDate = r.HasColumn("LastVisitDate") ? r.GetDateOrNull("LastVisitDate") : null,
    };

    public int SaveLead(Lead l)
    {
        if (l.LeadId == 0)
        {
            return _db.InTransaction((con, tx) =>
            {
                if (string.IsNullOrWhiteSpace(l.LeadNo))
                    l.LeadNo = NumberGenerator.Next(con, tx, "LD", l.InquiryDate);

                return Database.InsertReturningId(con, tx,
                    """
                    INSERT INTO dbo.t_lead
                        (LeadNo, LeadName, LeadKana, Tel, Email, Address, SourceType, InquiryDate,
                         DesiredArea, BudgetAmount, FamilySize, Rank, Status, SalesUserId, PartnerId,
                         LostReason, Remarks)
                    VALUES
                        (@no, @name, @kana, @tel, @mail, @addr, @src, @date,
                         @area, @budget, @family, @rank, @status, @user, @partner, @lost, @remarks);
                    SELECT SCOPE_IDENTITY();
                    """,
                    LeadParams(l));
            });
        }

        _db.Execute(
            """
            UPDATE dbo.t_lead
            SET LeadNo = @no, LeadName = @name, LeadKana = @kana, Tel = @tel, Email = @mail, Address = @addr,
                SourceType = @src, InquiryDate = @date, DesiredArea = @area, BudgetAmount = @budget,
                FamilySize = @family, Rank = @rank, Status = @status, SalesUserId = @user,
                PartnerId = @partner, LostReason = @lost, Remarks = @remarks
            WHERE LeadId = @id
            """,
            LeadParams(l).Append(("@id", (object?)l.LeadId)).ToArray());
        return l.LeadId;
    }

    private static (string, object?)[] LeadParams(Lead l) => new (string, object?)[]
    {
        ("@no", l.LeadNo), ("@name", l.LeadName), ("@kana", l.LeadKana), ("@tel", l.Tel),
        ("@mail", l.Email), ("@addr", l.Address), ("@src", l.SourceType), ("@date", l.InquiryDate),
        ("@area", l.DesiredArea), ("@budget", l.BudgetAmount), ("@family", l.FamilySize),
        ("@rank", l.Rank), ("@status", l.Status), ("@user", l.SalesUserId), ("@partner", l.PartnerId),
        ("@lost", l.LostReason), ("@remarks", l.Remarks),
    };

    public List<VisitLog> GetVisits(int? leadId = null, DateTime? from = null, DateTime? to = null)
        => _db.Query(
            """
            SELECT v.*, ISNULL(l.LeadName, N'') AS LeadName, ISNULL(lot.LotName, N'') AS LotName,
                   ISNULL(u.UserName, N'') AS StaffUserName
            FROM dbo.t_visit_log v
            INNER JOIN dbo.t_lead l      ON l.LeadId = v.LeadId
            LEFT  JOIN dbo.t_house_lot lot ON lot.LotId = v.LotId
            LEFT  JOIN dbo.m_user u      ON u.UserId = v.StaffUserId
            WHERE (@lead IS NULL OR v.LeadId = @lead)
              AND (@from IS NULL OR v.VisitDate >= @from)
              AND (@to   IS NULL OR v.VisitDate <= @to)
            ORDER BY v.VisitDate DESC, v.VisitId DESC
            """,
            r => new VisitLog
            {
                VisitId = r.GetInt("VisitId"),
                LeadId = r.GetInt("LeadId"),
                LeadName = r.GetStr("LeadName"),
                VisitDate = r.GetDate("VisitDate"),
                VisitType = r.GetStr("VisitType"),
                LotId = r.GetIntOrNull("LotId"),
                LotName = r.GetStr("LotName"),
                StaffUserId = r.GetIntOrNull("StaffUserId"),
                StaffUserName = r.GetStr("StaffUserName"),
                Content = r.GetStr("Content"),
                NextAction = r.GetStrOrNull("NextAction"),
                NextActionDate = r.GetDateOrNull("NextActionDate"),
            },
            ("@lead", leadId), ("@from", from), ("@to", to));

    public int SaveVisit(VisitLog v)
    {
        if (v.VisitId == 0)
        {
            return _db.InTransaction((con, tx) => Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.t_visit_log
                    (LeadId, VisitDate, VisitType, LotId, StaffUserId, Content, NextAction, NextActionDate)
                VALUES (@lead, @date, @type, @lot, @user, @content, @next, @nextDate);
                SELECT SCOPE_IDENTITY();
                """,
                VisitParams(v)));
        }

        _db.Execute(
            """
            UPDATE dbo.t_visit_log
            SET LeadId = @lead, VisitDate = @date, VisitType = @type, LotId = @lot, StaffUserId = @user,
                Content = @content, NextAction = @next, NextActionDate = @nextDate
            WHERE VisitId = @id
            """,
            VisitParams(v).Append(("@id", (object?)v.VisitId)).ToArray());
        return v.VisitId;
    }

    private static (string, object?)[] VisitParams(VisitLog v) => new (string, object?)[]
    {
        ("@lead", v.LeadId), ("@date", v.VisitDate), ("@type", v.VisitType), ("@lot", v.LotId),
        ("@user", v.StaffUserId), ("@content", v.Content), ("@next", v.NextAction), ("@nextDate", v.NextActionDate),
    };

    /// <summary>
    /// 反響元ごとの成約率。販促費の配分を見直すときの材料になる。
    /// </summary>
    public List<(string SourceType, int Total, int Contracted, decimal Rate)> LeadConversionBySource()
        => _db.Query(
            """
            SELECT SourceType,
                   COUNT(*) AS Total,
                   SUM(CASE WHEN Status = N'CONTRACTED' THEN 1 ELSE 0 END) AS Contracted
            FROM dbo.t_lead
            GROUP BY SourceType
            ORDER BY COUNT(*) DESC
            """,
            r =>
            {
                var total = r.GetInt("Total");
                var contracted = r.GetInt("Contracted");
                var rate = total == 0 ? 0m : Math.Round(100m * contracted / total, 1);
                return (r.GetStr("SourceType"), total, contracted, rate);
            });
}
