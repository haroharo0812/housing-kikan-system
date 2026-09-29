using Microsoft.Data.SqlClient;
using HousingErp.Core.Data;
using HousingErp.Core.Models;

namespace HousingErp.Core.Services;

/// <summary>
/// ③ 賃貸事業。
///
/// 物件・部屋 → 入居申込・審査 → 賃貸借契約 → 月次賃料請求 → 入金 → 更新・解約、という流れ。
/// 住宅の家賃は消費税が非課税、駐車場使用料は課税という違いがあるため、請求明細で税区分を分ける。
/// </summary>
public sealed class RentalService
{
    private readonly Database _db;
    private readonly MasterService _master;
    private readonly ApprovalService _approval;
    private readonly InvoiceService _invoices;

    public RentalService(Database db, MasterService master, ApprovalService approval, InvoiceService invoices)
    {
        _db = db;
        _master = master;
        _approval = approval;
        _invoices = invoices;
    }

    public const string SegmentCode = "03";

    private static object? Nz(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    /*================ 建物・部屋 ================*/

    public List<RentalBuilding> GetBuildings(bool activeOnly = true) => _db.Query(
        $"""
        SELECT b.*, ISNULL(p.PartnerName, N'') AS OwnerName, ISNULL(u.UserName, N'') AS ManagerUserName,
               ISNULL(o.OccupiedCount, 0) AS OccupiedCount, ISNULL(o.VacantCount, 0) AS VacantCount,
               ISNULL(o.MonthlyRentTotal, 0) AS MonthlyRentTotal, ISNULL(o.PotentialRentTotal, 0) AS PotentialRentTotal
        FROM dbo.m_rental_building b
        LEFT JOIN dbo.m_partner p          ON p.PartnerId = b.OwnerPartnerId
        LEFT JOIN dbo.m_user u             ON u.UserId = b.ManagerUserId
        LEFT JOIN dbo.v_rental_occupancy o ON o.BuildingId = b.BuildingId
        {(activeOnly ? "WHERE b.IsActive = 1" : "")}
        ORDER BY b.BuildingCode
        """,
        r => new RentalBuilding
        {
            BuildingId = r.GetInt("BuildingId"),
            BuildingCode = r.GetStr("BuildingCode"),
            BuildingName = r.GetStr("BuildingName"),
            Address = r.GetStrOrNull("Address"),
            BuildingType = r.GetStr("BuildingType"),
            StructureName = r.GetStrOrNull("StructureName"),
            BuiltYear = r.GetInt("BuiltYear"),
            RoomCount = r.GetInt("RoomCount"),
            OwnerPartnerId = r.GetIntOrNull("OwnerPartnerId"),
            OwnerName = r.GetStr("OwnerName"),
            ManageType = r.GetStr("ManageType"),
            ManagerUserId = r.GetIntOrNull("ManagerUserId"),
            ManagerUserName = r.GetStr("ManagerUserName"),
            IsActive = r.GetBool("IsActive"),
            OccupiedCount = r.GetInt("OccupiedCount"),
            VacantCount = r.GetInt("VacantCount"),
            MonthlyRentTotal = r.GetDec("MonthlyRentTotal"),
            PotentialRentTotal = r.GetDec("PotentialRentTotal"),
        });

    public int SaveBuilding(RentalBuilding b)
    {
        if (b.BuildingId == 0)
        {
            return _db.InTransaction((con, tx) => Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.m_rental_building
                    (BuildingCode, BuildingName, Address, BuildingType, StructureName, BuiltYear,
                     RoomCount, OwnerPartnerId, ManageType, ManagerUserId, IsActive)
                VALUES (@code, @name, @addr, @type, @structure, @year, @rooms, @owner, @manage, @user, @active);
                SELECT SCOPE_IDENTITY();
                """,
                BuildingParams(b)));
        }

        _db.Execute(
            """
            UPDATE dbo.m_rental_building
            SET BuildingCode = @code, BuildingName = @name, Address = @addr, BuildingType = @type,
                StructureName = @structure, BuiltYear = @year, RoomCount = @rooms,
                OwnerPartnerId = @owner, ManageType = @manage, ManagerUserId = @user, IsActive = @active
            WHERE BuildingId = @id
            """,
            BuildingParams(b).Append(("@id", (object?)b.BuildingId)).ToArray());
        return b.BuildingId;
    }

    private static (string, object?)[] BuildingParams(RentalBuilding b) => new (string, object?)[]
    {
        ("@code", b.BuildingCode), ("@name", b.BuildingName), ("@addr", b.Address), ("@type", b.BuildingType),
        ("@structure", b.StructureName), ("@year", b.BuiltYear), ("@rooms", b.RoomCount),
        ("@owner", b.OwnerPartnerId), ("@manage", b.ManageType), ("@user", b.ManagerUserId), ("@active", b.IsActive),
    };

    public List<RentalOccupancy> GetOccupancy() => _db.Query(
        "SELECT * FROM dbo.v_rental_occupancy ORDER BY BuildingCode",
        r => new RentalOccupancy
        {
            BuildingId = r.GetInt("BuildingId"),
            BuildingCode = r.GetStr("BuildingCode"),
            BuildingName = r.GetStr("BuildingName"),
            RoomCount = r.GetInt("RoomCount"),
            OccupiedCount = r.GetInt("OccupiedCount"),
            VacantCount = r.GetInt("VacantCount"),
            OccupancyRate = r.GetDec("OccupancyRate"),
            MonthlyRentTotal = r.GetDec("MonthlyRentTotal"),
            PotentialRentTotal = r.GetDec("PotentialRentTotal"),
        });

    public List<RentalRoom> GetRooms(int? buildingId = null, string? status = null) => _db.Query(
        """
        SELECT r.*, b.BuildingName, ISNULL(p.PartnerName, N'') AS TenantName
        FROM dbo.m_rental_room r
        INNER JOIN dbo.m_rental_building b ON b.BuildingId = r.BuildingId
        OUTER APPLY (
            SELECT TOP (1) pt.PartnerName
            FROM dbo.t_lease_contract lc
            INNER JOIN dbo.m_partner pt ON pt.PartnerId = lc.PartnerId
            WHERE lc.RoomId = r.RoomId AND lc.Status = N'ACTIVE'
            ORDER BY lc.StartDate DESC
        ) p
        WHERE (@bld IS NULL OR r.BuildingId = @bld)
          AND (@status IS NULL OR r.Status = @status)
        ORDER BY b.BuildingCode, r.RoomNo
        """,
        r => new RentalRoom
        {
            RoomId = r.GetInt("RoomId"),
            BuildingId = r.GetInt("BuildingId"),
            BuildingName = r.GetStr("BuildingName"),
            RoomNo = r.GetStr("RoomNo"),
            FloorPlan = r.GetStrOrNull("FloorPlan"),
            Area = r.GetDec("Area"),
            FloorNo = r.GetInt("FloorNo"),
            Rent = r.GetDec("Rent"),
            CommonFee = r.GetDec("CommonFee"),
            ParkingFee = r.GetDec("ParkingFee"),
            DepositMonths = r.GetDec("DepositMonths"),
            KeyMoneyMonths = r.GetDec("KeyMoneyMonths"),
            Status = r.GetStr("Status"),
            Remarks = r.GetStrOrNull("Remarks"),
            TenantName = r.GetStr("TenantName"),
        },
        ("@bld", buildingId), ("@status", Nz(status)));

    public int SaveRoom(RentalRoom room)
    {
        if (room.RoomId == 0)
        {
            return _db.InTransaction((con, tx) => Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.m_rental_room
                    (BuildingId, RoomNo, FloorPlan, Area, FloorNo, Rent, CommonFee, ParkingFee,
                     DepositMonths, KeyMoneyMonths, Status, Remarks)
                VALUES (@bld, @no, @plan, @area, @floor, @rent, @cf, @parking, @dep, @keyMoney, @status, @remarks);
                SELECT SCOPE_IDENTITY();
                """,
                RoomParams(room)));
        }

        _db.Execute(
            """
            UPDATE dbo.m_rental_room
            SET RoomNo = @no, FloorPlan = @plan, Area = @area, FloorNo = @floor, Rent = @rent,
                CommonFee = @cf, ParkingFee = @parking, DepositMonths = @dep, KeyMoneyMonths = @keyMoney,
                Status = @status, Remarks = @remarks
            WHERE RoomId = @id
            """,
            RoomParams(room).Append(("@id", (object?)room.RoomId)).ToArray());
        return room.RoomId;
    }

    private static (string, object?)[] RoomParams(RentalRoom room) => new (string, object?)[]
    {
        ("@bld", room.BuildingId), ("@no", room.RoomNo), ("@plan", room.FloorPlan), ("@area", room.Area),
        ("@floor", room.FloorNo), ("@rent", room.Rent), ("@cf", room.CommonFee), ("@parking", room.ParkingFee),
        ("@dep", room.DepositMonths), ("@keyMoney", room.KeyMoneyMonths), ("@status", room.Status),
        ("@remarks", room.Remarks),
    };

    /*================ 入居申込・審査 ================*/

    public List<RentalApplication> GetApplications(string? screeningResult = null, int? buildingId = null)
        => _db.Query(
            """
            SELECT a.*, b.BuildingName, r.RoomNo, r.Rent AS RoomRent,
                   ISNULL(g.PartnerName, N'') AS GuaranteeCompanyName, ISNULL(u.UserName, N'') AS StaffUserName
            FROM dbo.t_rental_application a
            INNER JOIN dbo.m_rental_room r     ON r.RoomId = a.RoomId
            INNER JOIN dbo.m_rental_building b ON b.BuildingId = r.BuildingId
            LEFT  JOIN dbo.m_partner g         ON g.PartnerId = a.GuaranteeCompanyId
            LEFT  JOIN dbo.m_user u            ON u.UserId = a.StaffUserId
            WHERE (@result IS NULL OR a.ScreeningResult = @result)
              AND (@bld IS NULL OR b.BuildingId = @bld)
            ORDER BY a.ApplicationDate DESC, a.ApplicationId DESC
            """,
            r => new RentalApplication
            {
                ApplicationId = r.GetInt("ApplicationId"),
                ApplicationNo = r.GetStr("ApplicationNo"),
                RoomId = r.GetInt("RoomId"),
                BuildingName = r.GetStr("BuildingName"),
                RoomNo = r.GetStr("RoomNo"),
                ApplicantName = r.GetStr("ApplicantName"),
                ApplicantKana = r.GetStrOrNull("ApplicantKana"),
                Tel = r.GetStrOrNull("Tel"),
                Email = r.GetStrOrNull("Email"),
                Occupation = r.GetStrOrNull("Occupation"),
                AnnualIncome = r.GetDec("AnnualIncome"),
                GuarantorName = r.GetStrOrNull("GuarantorName"),
                GuaranteeCompanyId = r.GetIntOrNull("GuaranteeCompanyId"),
                GuaranteeCompanyName = r.GetStr("GuaranteeCompanyName"),
                ApplicationDate = r.GetDate("ApplicationDate"),
                DesiredMoveIn = r.GetDateOrNull("DesiredMoveIn"),
                ScreeningResult = r.GetStr("ScreeningResult"),
                ScreeningDate = r.GetDateOrNull("ScreeningDate"),
                ScreeningNote = r.GetStrOrNull("ScreeningNote"),
                StaffUserId = r.GetIntOrNull("StaffUserId"),
                StaffUserName = r.GetStr("StaffUserName"),
                RoomRent = r.GetDec("RoomRent"),
            },
            ("@result", Nz(screeningResult)), ("@bld", buildingId));

    public int SaveApplication(RentalApplication a) => _db.InTransaction((con, tx) =>
    {
        if (a.ApplicationId == 0)
        {
            if (string.IsNullOrWhiteSpace(a.ApplicationNo))
                a.ApplicationNo = NumberGenerator.Next(con, tx, "RA", a.ApplicationDate);

            var id = Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.t_rental_application
                    (ApplicationNo, RoomId, ApplicantName, ApplicantKana, Tel, Email, Occupation,
                     AnnualIncome, GuarantorName, GuaranteeCompanyId, ApplicationDate, DesiredMoveIn,
                     ScreeningResult, ScreeningDate, ScreeningNote, StaffUserId)
                VALUES
                    (@no, @room, @name, @kana, @tel, @mail, @job,
                     @income, @guarantor, @guarantee, @date, @moveIn,
                     @result, @screenDate, @note, @user);
                SELECT SCOPE_IDENTITY();
                """,
                ApplicationParams(a));

            // 申込が入った部屋は「申込あり」にして、他の案内を止める
            Database.Execute(con, tx,
                "UPDATE dbo.m_rental_room SET Status = N'RESERVED' WHERE RoomId = @id AND Status = N'VACANT'",
                ("@id", a.RoomId));

            a.ApplicationId = id;
            return id;
        }

        Database.Execute(con, tx,
            """
            UPDATE dbo.t_rental_application
            SET RoomId = @room, ApplicantName = @name, ApplicantKana = @kana, Tel = @tel, Email = @mail,
                Occupation = @job, AnnualIncome = @income, GuarantorName = @guarantor,
                GuaranteeCompanyId = @guarantee, ApplicationDate = @date, DesiredMoveIn = @moveIn,
                ScreeningResult = @result, ScreeningDate = @screenDate, ScreeningNote = @note, StaffUserId = @user
            WHERE ApplicationId = @id
            """,
            ApplicationParams(a).Append(("@id", (object?)a.ApplicationId)).ToArray());
        return a.ApplicationId;
    });

    private static (string, object?)[] ApplicationParams(RentalApplication a) => new (string, object?)[]
    {
        ("@no", a.ApplicationNo), ("@room", a.RoomId), ("@name", a.ApplicantName), ("@kana", a.ApplicantKana),
        ("@tel", a.Tel), ("@mail", a.Email), ("@job", a.Occupation), ("@income", a.AnnualIncome),
        ("@guarantor", a.GuarantorName), ("@guarantee", a.GuaranteeCompanyId), ("@date", a.ApplicationDate),
        ("@moveIn", a.DesiredMoveIn), ("@result", a.ScreeningResult), ("@screenDate", a.ScreeningDate),
        ("@note", a.ScreeningNote), ("@user", a.StaffUserId),
    };

    /// <summary>
    /// 入居審査の結果を登録する。否決なら部屋を空室に戻す。
    /// 年収に対する家賃負担率が 30% を超える場合は、参考として審査メモに残す。
    /// </summary>
    public void Screen(int applicationId, bool passed, string? note, int userId)
    {
        var app = GetApplications().FirstOrDefault(a => a.ApplicationId == applicationId)
                  ?? throw new InvalidOperationException("入居申込が見つかりません。");

        var memo = note;
        if (passed && app.RentBurdenRate > 30)
            memo = $"{note} (家賃負担率 {app.RentBurdenRate:0.0}% / 目安30%超)".Trim();

        _db.InTransaction((con, tx) =>
        {
            Database.Execute(con, tx,
                """
                UPDATE dbo.t_rental_application
                SET ScreeningResult = @result, ScreeningDate = @date, ScreeningNote = @note, StaffUserId = @user
                WHERE ApplicationId = @id
                """,
                ("@result", passed ? "PASSED" : "REJECTED"), ("@date", DateTime.Today),
                ("@note", memo), ("@user", userId), ("@id", applicationId));

            if (!passed)
            {
                Database.Execute(con, tx,
                    """
                    UPDATE r SET Status = N'VACANT'
                    FROM dbo.m_rental_room r
                    WHERE r.RoomId = @room AND r.Status = N'RESERVED'
                      AND NOT EXISTS (SELECT 1 FROM dbo.t_lease_contract lc
                                      WHERE lc.RoomId = r.RoomId AND lc.Status IN (N'ACTIVE', N'APPROVED'))
                    """,
                    ("@room", app.RoomId));
            }
        });
    }

    /*================ 賃貸借契約 ================*/

    public List<LeaseContract> GetLeases(string? status = null, int? buildingId = null, string? keyword = null)
        => _db.Query(
            """
            SELECT lc.*, b.BuildingName, r.RoomNo, p.PartnerName, ISNULL(u.UserName, N'') AS StaffUserName
            FROM dbo.t_lease_contract lc
            INNER JOIN dbo.m_rental_room r     ON r.RoomId = lc.RoomId
            INNER JOIN dbo.m_rental_building b ON b.BuildingId = r.BuildingId
            INNER JOIN dbo.m_partner p         ON p.PartnerId = lc.PartnerId
            LEFT  JOIN dbo.m_user u            ON u.UserId = lc.StaffUserId
            WHERE (@status IS NULL OR lc.Status = @status)
              AND (@bld IS NULL OR b.BuildingId = @bld)
              AND (@kw IS NULL OR p.PartnerName LIKE @kw OR lc.ContractNo LIKE @kw OR b.BuildingName LIKE @kw)
            ORDER BY b.BuildingCode, r.RoomNo
            """,
            MapLease, ("@status", Nz(status)), ("@bld", buildingId),
            ("@kw", string.IsNullOrWhiteSpace(keyword) ? null : $"%{keyword}%"));

    public LeaseContract? GetLease(int leaseId) => _db.QueryFirst(
        """
        SELECT lc.*, b.BuildingName, r.RoomNo, p.PartnerName, ISNULL(u.UserName, N'') AS StaffUserName
        FROM dbo.t_lease_contract lc
        INNER JOIN dbo.m_rental_room r     ON r.RoomId = lc.RoomId
        INNER JOIN dbo.m_rental_building b ON b.BuildingId = r.BuildingId
        INNER JOIN dbo.m_partner p         ON p.PartnerId = lc.PartnerId
        LEFT  JOIN dbo.m_user u            ON u.UserId = lc.StaffUserId
        WHERE lc.LeaseId = @id
        """,
        MapLease, ("@id", leaseId));

    private static LeaseContract MapLease(SqlDataReader r) => new()
    {
        LeaseId = r.GetInt("LeaseId"),
        ContractNo = r.GetStr("ContractNo"),
        RoomId = r.GetInt("RoomId"),
        BuildingName = r.GetStr("BuildingName"),
        RoomNo = r.GetStr("RoomNo"),
        ApplicationId = r.GetIntOrNull("ApplicationId"),
        PartnerId = r.GetInt("PartnerId"),
        PartnerName = r.GetStr("PartnerName"),
        ContractDate = r.GetDate("ContractDate"),
        StartDate = r.GetDate("StartDate"),
        EndDate = r.GetDate("EndDate"),
        ContractMonths = r.GetInt("ContractMonths"),
        Rent = r.GetDec("Rent"),
        CommonFee = r.GetDec("CommonFee"),
        ParkingFee = r.GetDec("ParkingFee"),
        DepositAmount = r.GetDec("DepositAmount"),
        KeyMoney = r.GetDec("KeyMoney"),
        PaymentDay = (byte)r.GetInt("PaymentDay"),
        RenewalCount = r.GetInt("RenewalCount"),
        Status = r.GetStr("Status"),
        StaffUserId = r.GetIntOrNull("StaffUserId"),
        StaffUserName = r.GetStr("StaffUserName"),
        Remarks = r.GetStrOrNull("Remarks"),
    };

    public int SaveLease(LeaseContract c, int? userId = null) => _db.InTransaction((con, tx) =>
    {
        if (c.LeaseId == 0)
        {
            if (string.IsNullOrWhiteSpace(c.ContractNo))
                c.ContractNo = NumberGenerator.Next(con, tx, "LC", c.ContractDate);

            var id = Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.t_lease_contract
                    (ContractNo, RoomId, ApplicationId, PartnerId, ContractDate, StartDate, EndDate,
                     ContractMonths, Rent, CommonFee, ParkingFee, DepositAmount, KeyMoney, PaymentDay,
                     RenewalCount, Status, StaffUserId, Remarks, CreatedBy)
                VALUES
                    (@no, @room, @app, @partner, @cdate, @start, @end,
                     @months, @rent, @cf, @parking, @deposit, @keyMoney, @payday,
                     @renewal, @status, @user, @remarks, @by);
                SELECT SCOPE_IDENTITY();
                """,
                LeaseParams(c).Append(("@by", (object?)userId)).ToArray());
            c.LeaseId = id;
            UpdateRoomStatus(con, tx, c.RoomId);
            return id;
        }

        Database.Execute(con, tx,
            """
            UPDATE dbo.t_lease_contract
            SET RoomId = @room, ApplicationId = @app, PartnerId = @partner, ContractDate = @cdate,
                StartDate = @start, EndDate = @end, ContractMonths = @months, Rent = @rent,
                CommonFee = @cf, ParkingFee = @parking, DepositAmount = @deposit, KeyMoney = @keyMoney,
                PaymentDay = @payday, RenewalCount = @renewal, Status = @status,
                StaffUserId = @user, Remarks = @remarks
            WHERE LeaseId = @id
            """,
            LeaseParams(c).Append(("@id", (object?)c.LeaseId)).ToArray());
        UpdateRoomStatus(con, tx, c.RoomId);
        return c.LeaseId;
    });

    private static (string, object?)[] LeaseParams(LeaseContract c) => new (string, object?)[]
    {
        ("@no", c.ContractNo), ("@room", c.RoomId), ("@app", c.ApplicationId), ("@partner", c.PartnerId),
        ("@cdate", c.ContractDate), ("@start", c.StartDate), ("@end", c.EndDate), ("@months", c.ContractMonths),
        ("@rent", c.Rent), ("@cf", c.CommonFee), ("@parking", c.ParkingFee), ("@deposit", c.DepositAmount),
        ("@keyMoney", c.KeyMoney), ("@payday", c.PaymentDay), ("@renewal", c.RenewalCount),
        ("@status", c.Status), ("@user", c.StaffUserId), ("@remarks", c.Remarks),
    };

    private static void UpdateRoomStatus(SqlConnection con, SqlTransaction tx, int roomId)
        => Database.Execute(con, tx,
            """
            UPDATE dbo.m_rental_room
            SET Status = CASE
                WHEN EXISTS (SELECT 1 FROM dbo.t_lease_contract lc
                             WHERE lc.RoomId = @id AND lc.Status = N'ACTIVE') THEN N'OCCUPIED'
                WHEN EXISTS (SELECT 1 FROM dbo.t_lease_contract lc
                             WHERE lc.RoomId = @id AND lc.Status IN (N'PENDING', N'APPROVED')) THEN N'RESERVED'
                WHEN EXISTS (SELECT 1 FROM dbo.t_rental_application a
                             WHERE a.RoomId = @id AND a.ScreeningResult = N'PENDING') THEN N'RESERVED'
                ELSE N'VACANT' END
            WHERE RoomId = @id
            """,
            ("@id", roomId));

    public void SubmitLease(int leaseId, int userId)
    {
        var c = GetLease(leaseId) ?? throw new InvalidOperationException("賃貸借契約が見つかりません。");

        _db.InTransaction((con, tx) =>
        {
            var routed = _approval.Submit(con, tx, "LEASE", leaseId, c.ContractNo,
                                          $"{c.BuildingName} {c.RoomNo} {c.PartnerName}様 月額 {c.MonthlyTotal:N0}円",
                                          c.MonthlyTotal, SegmentCode, userId);
            Database.Execute(con, tx, "UPDATE dbo.t_lease_contract SET Status = @status WHERE LeaseId = @id",
                             ("@status", routed ? "PENDING" : "ACTIVE"), ("@id", leaseId));
            UpdateRoomStatus(con, tx, c.RoomId);
        });
    }

    public void ApplyLeaseApproval(int leaseId, ApprovalOutcome outcome) => _db.InTransaction((con, tx) =>
    {
        var status = outcome switch
        {
            ApprovalOutcome.Completed => "ACTIVE",
            ApprovalOutcome.Rejected => "DRAFT",
            _ => "PENDING",
        };
        Database.Execute(con, tx, "UPDATE dbo.t_lease_contract SET Status = @status WHERE LeaseId = @id",
                         ("@status", status), ("@id", leaseId));

        var roomId = Database.Scalar(con, tx, "SELECT RoomId FROM dbo.t_lease_contract WHERE LeaseId = @id",
                                     ("@id", leaseId));
        if (roomId is not null) UpdateRoomStatus(con, tx, Convert.ToInt32(roomId));
    });

    /// <summary>更新満了が近い契約。既定は 90 日以内。</summary>
    public List<LeaseContract> GetRenewalDue(int withinDays = 90) =>
        GetLeases(status: "ACTIVE").Where(c => c.DaysToExpiry <= withinDays && c.DaysToExpiry >= 0).ToList();

    /// <summary>契約を更新する。期間を延長し、更新回数を 1 つ増やす。</summary>
    public void Renew(int leaseId, int months = 24)
    {
        var c = GetLease(leaseId) ?? throw new InvalidOperationException("賃貸借契約が見つかりません。");
        _db.Execute(
            """
            UPDATE dbo.t_lease_contract
            SET EndDate = @end, RenewalCount = RenewalCount + 1, ContractMonths = @months
            WHERE LeaseId = @id
            """,
            ("@end", c.EndDate.AddMonths(months)), ("@months", months), ("@id", leaseId));
    }

    /*================ 月次賃料請求 ================*/

    public List<LeaseBilling> GetBillings(string? billingYm = null, int? buildingId = null) => _db.Query(
        """
        SELECT lb.*, lc.ContractNo, p.PartnerName, b.BuildingName, r.RoomNo,
               ISNULL(i.InvoiceNo, N'') AS InvoiceNo, ISNULL(i.Status, N'') AS InvoiceStatus
        FROM dbo.t_lease_billing lb
        INNER JOIN dbo.t_lease_contract lc ON lc.LeaseId = lb.LeaseId
        INNER JOIN dbo.m_rental_room r     ON r.RoomId = lc.RoomId
        INNER JOIN dbo.m_rental_building b ON b.BuildingId = r.BuildingId
        INNER JOIN dbo.m_partner p         ON p.PartnerId = lc.PartnerId
        LEFT  JOIN dbo.t_invoice i         ON i.InvoiceId = lb.InvoiceId
        WHERE (@ym IS NULL OR lb.BillingYm = @ym)
          AND (@bld IS NULL OR b.BuildingId = @bld)
        ORDER BY lb.BillingYm DESC, b.BuildingCode, r.RoomNo
        """,
        r => new LeaseBilling
        {
            BillingId = r.GetInt("BillingId"),
            LeaseId = r.GetInt("LeaseId"),
            ContractNo = r.GetStr("ContractNo"),
            PartnerName = r.GetStr("PartnerName"),
            BuildingName = r.GetStr("BuildingName"),
            RoomNo = r.GetStr("RoomNo"),
            BillingYm = r.GetStr("BillingYm"),
            Rent = r.GetDec("Rent"),
            CommonFee = r.GetDec("CommonFee"),
            ParkingFee = r.GetDec("ParkingFee"),
            OtherAmount = r.GetDec("OtherAmount"),
            TotalAmount = r.GetDec("TotalAmount"),
            InvoiceId = r.GetIntOrNull("InvoiceId"),
            InvoiceNo = r.GetStr("InvoiceNo"),
            InvoiceStatus = r.GetStr("InvoiceStatus"),
            Note = r.GetStrOrNull("Note"),
        },
        ("@ym", Nz(billingYm)), ("@bld", buildingId));

    /// <summary>
    /// 指定月の賃料を、契約中のすべての部屋について請求する。
    ///
    /// 住宅としての家賃・共益費は非課税、駐車場使用料は課税として明細を分ける。
    /// 既に同じ月の請求がある契約は飛ばすので、何度実行しても二重にならない。
    /// </summary>
    public int CreateMonthlyBillings(string billingYm, DateTime invoiceDate, int? userId = null)
    {
        var taxes = _master.GetTaxClasses();
        var items = _master.GetItems(null, SegmentCode, false);
        var taxFree = taxes.First(t => t.TaxClassCode == "TFREE");
        var tax10 = taxes.First(t => t.TaxClassCode == "T10");
        var rentItem = items.FirstOrDefault(i => i.ItemCode == "RENT-HOME");
        var feeItem = items.FirstOrDefault(i => i.ItemCode == "RENT-CF");
        var parkItem = items.FirstOrDefault(i => i.ItemCode == "RENT-PARK");

        var leases = GetLeases(status: "ACTIVE");
        var created = 0;

        foreach (var lease in leases)
        {
            if (_invoices.Exists("LEASE", lease.LeaseId, billingYm)) continue;

            var invoice = new Invoice
            {
                InvoiceDate = invoiceDate,
                SegmentCode = SegmentCode,
                SourceType = "LEASE",
                SourceId = lease.LeaseId,
                PartnerId = lease.PartnerId,
                BillingYm = billingYm,
                Subject = $"{lease.BuildingName} {lease.RoomNo} {billingYm[..4]}年{billingYm[4..]}月分 賃料",
                DueDate = PaymentDueDate(billingYm, lease.PaymentDay),
            };

            invoice.Lines.Add(new InvoiceLine
            {
                ItemId = rentItem?.ItemId, ItemName = "賃料", Quantity = 1, UnitName = "月",
                UnitPrice = lease.Rent, Amount = lease.Rent,
                TaxClassId = taxFree.TaxClassId, AccountId = rentItem?.AccountId,
            });

            if (lease.CommonFee > 0)
            {
                invoice.Lines.Add(new InvoiceLine
                {
                    ItemId = feeItem?.ItemId, ItemName = "共益費", Quantity = 1, UnitName = "月",
                    UnitPrice = lease.CommonFee, Amount = lease.CommonFee,
                    TaxClassId = taxFree.TaxClassId, AccountId = feeItem?.AccountId,
                });
            }

            if (lease.ParkingFee > 0)
            {
                invoice.Lines.Add(new InvoiceLine
                {
                    ItemId = parkItem?.ItemId, ItemName = "駐車場使用料", Quantity = 1, UnitName = "月",
                    UnitPrice = lease.ParkingFee, Amount = lease.ParkingFee,
                    TaxClassId = tax10.TaxClassId, AccountId = parkItem?.AccountId,
                });
            }

            var invoiceId = _invoices.Create(invoice, userId);

            _db.Execute(
                """
                INSERT INTO dbo.t_lease_billing
                    (LeaseId, BillingYm, Rent, CommonFee, ParkingFee, OtherAmount, TotalAmount, InvoiceId)
                VALUES (@lease, @ym, @rent, @cf, @parking, 0, @total, @inv)
                """,
                ("@lease", lease.LeaseId), ("@ym", billingYm), ("@rent", lease.Rent),
                ("@cf", lease.CommonFee), ("@parking", lease.ParkingFee),
                ("@total", invoice.TotalAmount), ("@inv", invoiceId));

            created++;
        }

        return created;
    }

    /// <summary>賃料の支払期日。前月の指定日 (翌月分前払いが一般的) とする。</summary>
    private static DateTime PaymentDueDate(string billingYm, byte paymentDay)
    {
        var year = int.Parse(billingYm[..4]);
        var month = int.Parse(billingYm[4..]);
        var prev = new DateTime(year, month, 1).AddMonths(-1);
        var day = Math.Min(paymentDay <= 0 ? 27 : paymentDay, DateTime.DaysInMonth(prev.Year, prev.Month));
        return new DateTime(prev.Year, prev.Month, day);
    }

    /*================ 解約・敷金精算 ================*/

    public List<LeaseTermination> GetTerminations(string? status = null) => _db.Query(
        """
        SELECT t.*, lc.ContractNo, p.PartnerName, b.BuildingName, r.RoomNo
        FROM dbo.t_lease_termination t
        INNER JOIN dbo.t_lease_contract lc ON lc.LeaseId = t.LeaseId
        INNER JOIN dbo.m_rental_room r     ON r.RoomId = lc.RoomId
        INNER JOIN dbo.m_rental_building b ON b.BuildingId = r.BuildingId
        INNER JOIN dbo.m_partner p         ON p.PartnerId = lc.PartnerId
        WHERE (@status IS NULL OR t.Status = @status)
        ORDER BY t.MoveOutDate DESC
        """,
        r => new LeaseTermination
        {
            TerminationId = r.GetInt("TerminationId"),
            LeaseId = r.GetInt("LeaseId"),
            ContractNo = r.GetStr("ContractNo"),
            PartnerName = r.GetStr("PartnerName"),
            BuildingName = r.GetStr("BuildingName"),
            RoomNo = r.GetStr("RoomNo"),
            NoticeDate = r.GetDate("NoticeDate"),
            MoveOutDate = r.GetDate("MoveOutDate"),
            Reason = r.GetStrOrNull("Reason"),
            DepositAmount = r.GetDec("DepositAmount"),
            RestorationCost = r.GetDec("RestorationCost"),
            UnpaidAmount = r.GetDec("UnpaidAmount"),
            RefundAmount = r.GetDec("RefundAmount"),
            SettledDate = r.GetDateOrNull("SettledDate"),
            Status = r.GetStr("Status"),
            StaffUserId = r.GetIntOrNull("StaffUserId"),
            Remarks = r.GetStrOrNull("Remarks"),
        },
        ("@status", Nz(status)));

    /// <summary>解約予告を登録する。敷金は契約から引き継ぐ。</summary>
    public int RegisterTermination(LeaseTermination t)
    {
        if (t.DepositAmount == 0)
        {
            var lease = GetLease(t.LeaseId);
            if (lease is not null) t.DepositAmount = lease.DepositAmount;
        }
        t.RefundAmount = t.CalcRefund();

        if (t.TerminationId == 0)
        {
            return _db.InTransaction((con, tx) => Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.t_lease_termination
                    (LeaseId, NoticeDate, MoveOutDate, Reason, DepositAmount, RestorationCost,
                     UnpaidAmount, RefundAmount, SettledDate, Status, StaffUserId, Remarks)
                VALUES (@lease, @notice, @moveOut, @reason, @deposit, @restore,
                        @unpaid, @refund, @settled, @status, @user, @remarks);
                SELECT SCOPE_IDENTITY();
                """,
                TerminationParams(t)));
        }

        _db.Execute(
            """
            UPDATE dbo.t_lease_termination
            SET NoticeDate = @notice, MoveOutDate = @moveOut, Reason = @reason, DepositAmount = @deposit,
                RestorationCost = @restore, UnpaidAmount = @unpaid, RefundAmount = @refund,
                SettledDate = @settled, Status = @status, StaffUserId = @user, Remarks = @remarks
            WHERE TerminationId = @id
            """,
            TerminationParams(t).Append(("@id", (object?)t.TerminationId)).ToArray());
        return t.TerminationId;
    }

    private static (string, object?)[] TerminationParams(LeaseTermination t) => new (string, object?)[]
    {
        ("@lease", t.LeaseId), ("@notice", t.NoticeDate), ("@moveOut", t.MoveOutDate), ("@reason", t.Reason),
        ("@deposit", t.DepositAmount), ("@restore", t.RestorationCost), ("@unpaid", t.UnpaidAmount),
        ("@refund", t.RefundAmount), ("@settled", t.SettledDate), ("@status", t.Status),
        ("@user", t.StaffUserId), ("@remarks", t.Remarks),
    };

    /// <summary>
    /// 退去の確定。契約を解約済にし、部屋を原状回復中にする。
    /// 原状回復が終わったら部屋の状態を手で空室に戻す運用を想定している。
    /// </summary>
    public void CompleteMoveOut(int terminationId) => _db.InTransaction((con, tx) =>
    {
        var leaseId = Convert.ToInt32(Database.Scalar(con, tx,
            "SELECT LeaseId FROM dbo.t_lease_termination WHERE TerminationId = @id", ("@id", terminationId)));

        Database.Execute(con, tx,
            "UPDATE dbo.t_lease_termination SET Status = N'MOVEOUT' WHERE TerminationId = @id",
            ("@id", terminationId));

        Database.Execute(con, tx,
            "UPDATE dbo.t_lease_contract SET Status = N'TERMINATED' WHERE LeaseId = @id", ("@id", leaseId));

        Database.Execute(con, tx,
            """
            UPDATE r SET Status = N'REPAIR'
            FROM dbo.m_rental_room r
            INNER JOIN dbo.t_lease_contract lc ON lc.RoomId = r.RoomId
            WHERE lc.LeaseId = @id
            """,
            ("@id", leaseId));
    });

    /// <summary>敷金精算の確定。</summary>
    public void SettleDeposit(int terminationId, DateTime settledDate) => _db.Execute(
        """
        UPDATE dbo.t_lease_termination
        SET Status = N'SETTLED', SettledDate = @date,
            RefundAmount = DepositAmount - RestorationCost - UnpaidAmount
        WHERE TerminationId = @id
        """,
        ("@date", settledDate), ("@id", terminationId));
}
