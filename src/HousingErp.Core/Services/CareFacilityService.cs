using Microsoft.Data.SqlClient;
using HousingErp.Core.Data;
using HousingErp.Core.Models;

namespace HousingErp.Core.Services;

/// <summary>
/// ④ 高齢者施設管理事業。
///
/// 施設・居室 → 入居者 → 入居契約 → 介護サービス利用 → 月次請求、という流れ。
/// 請求は「家賃 (非課税) + 管理費 (課税) + 食費 (軽減税率) + 介護サービス自己負担 (不課税)」で
/// 税区分が分かれるため、明細ごとに税区分を持たせている。
/// </summary>
public sealed class CareFacilityService
{
    private readonly Database _db;
    private readonly MasterService _master;
    private readonly ApprovalService _approval;
    private readonly InvoiceService _invoices;

    public CareFacilityService(Database db, MasterService master, ApprovalService approval, InvoiceService invoices)
    {
        _db = db;
        _master = master;
        _approval = approval;
        _invoices = invoices;
    }

    public const string SegmentCode = "04";

    private static object? Nz(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    /*================ 施設・居室 ================*/

    public List<CareFacility> GetFacilities(bool activeOnly = true) => _db.Query(
        $"""
        SELECT f.*, ISNULL(u.UserName, N'') AS ManagerUserName,
               ISNULL(o.RoomCount, 0) AS RoomCount, ISNULL(o.OccupiedCount, 0) AS OccupiedCount
        FROM dbo.m_care_facility f
        LEFT JOIN dbo.m_user u           ON u.UserId = f.ManagerUserId
        LEFT JOIN dbo.v_care_occupancy o ON o.FacilityId = f.FacilityId
        {(activeOnly ? "WHERE f.IsActive = 1" : "")}
        ORDER BY f.FacilityCode
        """,
        r => new CareFacility
        {
            FacilityId = r.GetInt("FacilityId"),
            FacilityCode = r.GetStr("FacilityCode"),
            FacilityName = r.GetStr("FacilityName"),
            FacilityType = r.GetStr("FacilityType"),
            Address = r.GetStrOrNull("Address"),
            Tel = r.GetStrOrNull("Tel"),
            OpenDate = r.GetDateOrNull("OpenDate"),
            Capacity = r.GetInt("Capacity"),
            StaffCount = r.GetInt("StaffCount"),
            LicenseNo = r.GetStrOrNull("LicenseNo"),
            ManagerUserId = r.GetIntOrNull("ManagerUserId"),
            ManagerUserName = r.GetStr("ManagerUserName"),
            IsActive = r.GetBool("IsActive"),
            RoomCount = r.GetInt("RoomCount"),
            OccupiedCount = r.GetInt("OccupiedCount"),
        });

    public int SaveFacility(CareFacility f)
    {
        if (f.FacilityId == 0)
        {
            return _db.InTransaction((con, tx) => Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.m_care_facility
                    (FacilityCode, FacilityName, FacilityType, Address, Tel, OpenDate, Capacity,
                     StaffCount, LicenseNo, ManagerUserId, IsActive)
                VALUES (@code, @name, @type, @addr, @tel, @open, @capacity, @staff, @license, @user, @active);
                SELECT SCOPE_IDENTITY();
                """,
                FacilityParams(f)));
        }

        _db.Execute(
            """
            UPDATE dbo.m_care_facility
            SET FacilityCode = @code, FacilityName = @name, FacilityType = @type, Address = @addr,
                Tel = @tel, OpenDate = @open, Capacity = @capacity, StaffCount = @staff,
                LicenseNo = @license, ManagerUserId = @user, IsActive = @active
            WHERE FacilityId = @id
            """,
            FacilityParams(f).Append(("@id", (object?)f.FacilityId)).ToArray());
        return f.FacilityId;
    }

    private static (string, object?)[] FacilityParams(CareFacility f) => new (string, object?)[]
    {
        ("@code", f.FacilityCode), ("@name", f.FacilityName), ("@type", f.FacilityType),
        ("@addr", f.Address), ("@tel", f.Tel), ("@open", f.OpenDate), ("@capacity", f.Capacity),
        ("@staff", f.StaffCount), ("@license", f.LicenseNo), ("@user", f.ManagerUserId), ("@active", f.IsActive),
    };

    public List<CareOccupancy> GetOccupancy() => _db.Query(
        "SELECT * FROM dbo.v_care_occupancy ORDER BY FacilityCode",
        r => new CareOccupancy
        {
            FacilityId = r.GetInt("FacilityId"),
            FacilityCode = r.GetStr("FacilityCode"),
            FacilityName = r.GetStr("FacilityName"),
            FacilityType = r.GetStr("FacilityType"),
            Capacity = r.GetInt("Capacity"),
            RoomCount = r.GetInt("RoomCount"),
            OccupiedCount = r.GetInt("OccupiedCount"),
            OccupancyRate = r.GetDec("OccupancyRate"),
            StaffCount = r.GetInt("StaffCount"),
        });

    public List<CareRoom> GetRooms(int? facilityId = null, string? status = null) => _db.Query(
        """
        SELECT cr.*, f.FacilityName, ISNULL(res.ResidentName, N'') AS ResidentName
        FROM dbo.m_care_room cr
        INNER JOIN dbo.m_care_facility f ON f.FacilityId = cr.FacilityId
        OUTER APPLY (
            SELECT TOP (1) r.ResidentName
            FROM dbo.t_care_contract cc
            INNER JOIN dbo.t_resident r ON r.ResidentId = cc.ResidentId
            WHERE cc.CareRoomId = cr.CareRoomId AND cc.Status = N'ACTIVE'
            ORDER BY cc.MoveInDate DESC
        ) res
        WHERE (@fac IS NULL OR cr.FacilityId = @fac)
          AND (@status IS NULL OR cr.Status = @status)
        ORDER BY f.FacilityCode, cr.RoomNo
        """,
        r => new CareRoom
        {
            CareRoomId = r.GetInt("CareRoomId"),
            FacilityId = r.GetInt("FacilityId"),
            FacilityName = r.GetStr("FacilityName"),
            RoomNo = r.GetStr("RoomNo"),
            RoomType = r.GetStr("RoomType"),
            FloorNo = r.GetInt("FloorNo"),
            Area = r.GetDec("Area"),
            Rent = r.GetDec("Rent"),
            CommonFee = r.GetDec("CommonFee"),
            MealFee = r.GetDec("MealFee"),
            Status = r.GetStr("Status"),
            ResidentName = r.GetStr("ResidentName"),
        },
        ("@fac", facilityId), ("@status", Nz(status)));

    public int SaveRoom(CareRoom room)
    {
        if (room.CareRoomId == 0)
        {
            return _db.InTransaction((con, tx) => Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.m_care_room (FacilityId, RoomNo, RoomType, FloorNo, Area, Rent, CommonFee, MealFee, Status)
                VALUES (@fac, @no, @type, @floor, @area, @rent, @cf, @meal, @status);
                SELECT SCOPE_IDENTITY();
                """,
                ("@fac", room.FacilityId), ("@no", room.RoomNo), ("@type", room.RoomType),
                ("@floor", room.FloorNo), ("@area", room.Area), ("@rent", room.Rent),
                ("@cf", room.CommonFee), ("@meal", room.MealFee), ("@status", room.Status)));
        }

        _db.Execute(
            """
            UPDATE dbo.m_care_room
            SET RoomNo = @no, RoomType = @type, FloorNo = @floor, Area = @area,
                Rent = @rent, CommonFee = @cf, MealFee = @meal, Status = @status
            WHERE CareRoomId = @id
            """,
            ("@no", room.RoomNo), ("@type", room.RoomType), ("@floor", room.FloorNo), ("@area", room.Area),
            ("@rent", room.Rent), ("@cf", room.CommonFee), ("@meal", room.MealFee),
            ("@status", room.Status), ("@id", room.CareRoomId));
        return room.CareRoomId;
    }

    /*================ 入居者 ================*/

    public List<Resident> GetResidents(string? status = null, string? careLevel = null, string? keyword = null)
        => _db.Query(
            """
            SELECT r.*, ISNULL(p.PartnerName, N'') AS PartnerName,
                   ISNULL(x.FacilityName, N'') AS FacilityName, ISNULL(x.RoomNo, N'') AS RoomNo
            FROM dbo.t_resident r
            LEFT JOIN dbo.m_partner p ON p.PartnerId = r.PartnerId
            OUTER APPLY (
                SELECT TOP (1) f.FacilityName, cr.RoomNo
                FROM dbo.t_care_contract cc
                INNER JOIN dbo.m_care_room cr     ON cr.CareRoomId = cc.CareRoomId
                INNER JOIN dbo.m_care_facility f  ON f.FacilityId = cr.FacilityId
                WHERE cc.ResidentId = r.ResidentId AND cc.Status = N'ACTIVE'
                ORDER BY cc.MoveInDate DESC
            ) x
            WHERE (@status IS NULL OR r.Status = @status)
              AND (@level IS NULL OR r.CareLevel = @level)
              AND (@kw IS NULL OR r.ResidentName LIKE @kw OR r.ResidentKana LIKE @kw OR r.ResidentNo LIKE @kw)
            ORDER BY r.ResidentNo
            """,
            MapResident, ("@status", Nz(status)), ("@level", Nz(careLevel)),
            ("@kw", string.IsNullOrWhiteSpace(keyword) ? null : $"%{keyword}%"));

    public Resident? GetResident(int residentId) => _db.QueryFirst(
        """
        SELECT r.*, ISNULL(p.PartnerName, N'') AS PartnerName, N'' AS FacilityName, N'' AS RoomNo
        FROM dbo.t_resident r
        LEFT JOIN dbo.m_partner p ON p.PartnerId = r.PartnerId
        WHERE r.ResidentId = @id
        """,
        MapResident, ("@id", residentId));

    private static Resident MapResident(SqlDataReader r) => new()
    {
        ResidentId = r.GetInt("ResidentId"),
        ResidentNo = r.GetStr("ResidentNo"),
        ResidentName = r.GetStr("ResidentName"),
        ResidentKana = r.GetStrOrNull("ResidentKana"),
        Gender = r.GetStrOrNull("Gender"),
        BirthDate = r.GetDateOrNull("BirthDate"),
        CareLevel = r.GetStr("CareLevel"),
        InsuranceNo = r.GetStrOrNull("InsuranceNo"),
        CopayRate = r.GetDec("CopayRate"),
        FamilyName = r.GetStrOrNull("FamilyName"),
        FamilyTel = r.GetStrOrNull("FamilyTel"),
        FamilyRelation = r.GetStrOrNull("FamilyRelation"),
        PartnerId = r.GetIntOrNull("PartnerId"),
        PartnerName = r.GetStr("PartnerName"),
        Status = r.GetStr("Status"),
        Remarks = r.GetStrOrNull("Remarks"),
        FacilityName = r.GetStr("FacilityName"),
        RoomNo = r.GetStr("RoomNo"),
    };

    public int SaveResident(Resident res) => _db.InTransaction((con, tx) =>
    {
        if (res.ResidentId == 0)
        {
            if (string.IsNullOrWhiteSpace(res.ResidentNo))
                res.ResidentNo = NumberGenerator.Next(con, tx, "RS");

            var id = Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.t_resident
                    (ResidentNo, ResidentName, ResidentKana, Gender, BirthDate, CareLevel, InsuranceNo,
                     CopayRate, FamilyName, FamilyTel, FamilyRelation, PartnerId, Status, Remarks)
                VALUES
                    (@no, @name, @kana, @gender, @birth, @level, @insurance,
                     @copay, @family, @familyTel, @relation, @partner, @status, @remarks);
                SELECT SCOPE_IDENTITY();
                """,
                ResidentParams(res));
            res.ResidentId = id;
            return id;
        }

        Database.Execute(con, tx,
            """
            UPDATE dbo.t_resident
            SET ResidentName = @name, ResidentKana = @kana, Gender = @gender, BirthDate = @birth,
                CareLevel = @level, InsuranceNo = @insurance, CopayRate = @copay, FamilyName = @family,
                FamilyTel = @familyTel, FamilyRelation = @relation, PartnerId = @partner,
                Status = @status, Remarks = @remarks
            WHERE ResidentId = @id
            """,
            ResidentParams(res).Append(("@id", (object?)res.ResidentId)).ToArray());
        return res.ResidentId;
    });

    private static (string, object?)[] ResidentParams(Resident r) => new (string, object?)[]
    {
        ("@no", r.ResidentNo), ("@name", r.ResidentName), ("@kana", r.ResidentKana), ("@gender", r.Gender),
        ("@birth", r.BirthDate), ("@level", r.CareLevel), ("@insurance", r.InsuranceNo),
        ("@copay", r.CopayRate), ("@family", r.FamilyName), ("@familyTel", r.FamilyTel),
        ("@relation", r.FamilyRelation), ("@partner", r.PartnerId), ("@status", r.Status), ("@remarks", r.Remarks),
    };

    /*================ 入居契約 ================*/

    public List<CareContract> GetContracts(string? status = null, int? facilityId = null, string? keyword = null)
        => _db.Query(
            """
            SELECT cc.*, r.ResidentName, r.CareLevel, r.CopayRate, r.PartnerId AS BillingPartnerId,
                   ISNULL(p.PartnerName, N'') AS BillingPartnerName, f.FacilityName, cr.RoomNo
            FROM dbo.t_care_contract cc
            INNER JOIN dbo.t_resident r       ON r.ResidentId = cc.ResidentId
            INNER JOIN dbo.m_care_room cr     ON cr.CareRoomId = cc.CareRoomId
            INNER JOIN dbo.m_care_facility f  ON f.FacilityId = cr.FacilityId
            LEFT  JOIN dbo.m_partner p        ON p.PartnerId = r.PartnerId
            WHERE (@status IS NULL OR cc.Status = @status)
              AND (@fac IS NULL OR f.FacilityId = @fac)
              AND (@kw IS NULL OR r.ResidentName LIKE @kw OR cc.ContractNo LIKE @kw)
            ORDER BY f.FacilityCode, cr.RoomNo
            """,
            MapContract, ("@status", Nz(status)), ("@fac", facilityId),
            ("@kw", string.IsNullOrWhiteSpace(keyword) ? null : $"%{keyword}%"));

    public CareContract? GetContract(int contractId) => _db.QueryFirst(
        """
        SELECT cc.*, r.ResidentName, r.CareLevel, r.CopayRate, r.PartnerId AS BillingPartnerId,
               ISNULL(p.PartnerName, N'') AS BillingPartnerName, f.FacilityName, cr.RoomNo
        FROM dbo.t_care_contract cc
        INNER JOIN dbo.t_resident r       ON r.ResidentId = cc.ResidentId
        INNER JOIN dbo.m_care_room cr     ON cr.CareRoomId = cc.CareRoomId
        INNER JOIN dbo.m_care_facility f  ON f.FacilityId = cr.FacilityId
        LEFT  JOIN dbo.m_partner p        ON p.PartnerId = r.PartnerId
        WHERE cc.CareContractId = @id
        """,
        MapContract, ("@id", contractId));

    private static CareContract MapContract(SqlDataReader r) => new()
    {
        CareContractId = r.GetInt("CareContractId"),
        ContractNo = r.GetStr("ContractNo"),
        ResidentId = r.GetInt("ResidentId"),
        ResidentName = r.GetStr("ResidentName"),
        CareLevel = r.GetStr("CareLevel"),
        CopayRate = r.GetDec("CopayRate"),
        BillingPartnerId = r.GetIntOrNull("BillingPartnerId"),
        BillingPartnerName = r.GetStr("BillingPartnerName"),
        CareRoomId = r.GetInt("CareRoomId"),
        FacilityName = r.GetStr("FacilityName"),
        RoomNo = r.GetStr("RoomNo"),
        ContractDate = r.GetDate("ContractDate"),
        MoveInDate = r.GetDate("MoveInDate"),
        MoveOutDate = r.GetDateOrNull("MoveOutDate"),
        EntranceFee = r.GetDec("EntranceFee"),
        Rent = r.GetDec("Rent"),
        CommonFee = r.GetDec("CommonFee"),
        MealFee = r.GetDec("MealFee"),
        Status = r.GetStr("Status"),
        StaffUserId = r.GetIntOrNull("StaffUserId"),
        Remarks = r.GetStrOrNull("Remarks"),
    };

    public int SaveContract(CareContract c, int? userId = null) => _db.InTransaction((con, tx) =>
    {
        if (c.CareContractId == 0)
        {
            if (string.IsNullOrWhiteSpace(c.ContractNo))
                c.ContractNo = NumberGenerator.Next(con, tx, "CC", c.ContractDate);

            var id = Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.t_care_contract
                    (ContractNo, ResidentId, CareRoomId, ContractDate, MoveInDate, MoveOutDate,
                     EntranceFee, Rent, CommonFee, MealFee, Status, StaffUserId, Remarks, CreatedBy)
                VALUES
                    (@no, @resident, @room, @cdate, @moveIn, @moveOut,
                     @entrance, @rent, @cf, @meal, @status, @user, @remarks, @by);
                SELECT SCOPE_IDENTITY();
                """,
                ContractParams(c).Append(("@by", (object?)userId)).ToArray());
            c.CareContractId = id;
            UpdateRoomStatus(con, tx, c.CareRoomId);
            return id;
        }

        Database.Execute(con, tx,
            """
            UPDATE dbo.t_care_contract
            SET ResidentId = @resident, CareRoomId = @room, ContractDate = @cdate, MoveInDate = @moveIn,
                MoveOutDate = @moveOut, EntranceFee = @entrance, Rent = @rent, CommonFee = @cf,
                MealFee = @meal, Status = @status, StaffUserId = @user, Remarks = @remarks
            WHERE CareContractId = @id
            """,
            ContractParams(c).Append(("@id", (object?)c.CareContractId)).ToArray());
        UpdateRoomStatus(con, tx, c.CareRoomId);
        return c.CareContractId;
    });

    private static (string, object?)[] ContractParams(CareContract c) => new (string, object?)[]
    {
        ("@no", c.ContractNo), ("@resident", c.ResidentId), ("@room", c.CareRoomId),
        ("@cdate", c.ContractDate), ("@moveIn", c.MoveInDate), ("@moveOut", c.MoveOutDate),
        ("@entrance", c.EntranceFee), ("@rent", c.Rent), ("@cf", c.CommonFee), ("@meal", c.MealFee),
        ("@status", c.Status), ("@user", c.StaffUserId), ("@remarks", c.Remarks),
    };

    private static void UpdateRoomStatus(SqlConnection con, SqlTransaction tx, int careRoomId)
        => Database.Execute(con, tx,
            """
            UPDATE dbo.m_care_room
            SET Status = CASE
                WHEN EXISTS (SELECT 1 FROM dbo.t_care_contract cc
                             WHERE cc.CareRoomId = @id AND cc.Status = N'ACTIVE') THEN N'OCCUPIED'
                WHEN EXISTS (SELECT 1 FROM dbo.t_care_contract cc
                             WHERE cc.CareRoomId = @id AND cc.Status IN (N'PENDING', N'APPROVED')) THEN N'RESERVED'
                ELSE N'VACANT' END
            WHERE CareRoomId = @id
            """,
            ("@id", careRoomId));

    public void SubmitContract(int contractId, int userId)
    {
        var c = GetContract(contractId) ?? throw new InvalidOperationException("入居契約が見つかりません。");

        _db.InTransaction((con, tx) =>
        {
            var routed = _approval.Submit(con, tx, "CARE", contractId, c.ContractNo,
                                          $"{c.FacilityName} {c.RoomNo} {c.ResidentName} 月額 {c.MonthlyBase:N0}円",
                                          c.MonthlyBase, SegmentCode, userId);
            Database.Execute(con, tx, "UPDATE dbo.t_care_contract SET Status = @status WHERE CareContractId = @id",
                             ("@status", routed ? "PENDING" : "ACTIVE"), ("@id", contractId));
            UpdateRoomStatus(con, tx, c.CareRoomId);
        });
    }

    public void ApplyContractApproval(int contractId, ApprovalOutcome outcome) => _db.InTransaction((con, tx) =>
    {
        var status = outcome switch
        {
            ApprovalOutcome.Completed => "ACTIVE",
            ApprovalOutcome.Rejected => "DRAFT",
            _ => "PENDING",
        };
        Database.Execute(con, tx, "UPDATE dbo.t_care_contract SET Status = @status WHERE CareContractId = @id",
                         ("@status", status), ("@id", contractId));

        var roomId = Database.Scalar(con, tx,
            "SELECT CareRoomId FROM dbo.t_care_contract WHERE CareContractId = @id", ("@id", contractId));
        if (roomId is not null) UpdateRoomStatus(con, tx, Convert.ToInt32(roomId));
    });

    /// <summary>退居。居室を空きに戻す。</summary>
    public void MoveOut(int contractId, DateTime moveOutDate, string residentStatus = "LEFT")
        => _db.InTransaction((con, tx) =>
        {
            Database.Execute(con, tx,
                """
                UPDATE dbo.t_care_contract
                SET Status = N'TERMINATED', MoveOutDate = @date
                WHERE CareContractId = @id
                """,
                ("@date", moveOutDate), ("@id", contractId));

            Database.Execute(con, tx,
                """
                UPDATE r SET Status = @status
                FROM dbo.t_resident r
                INNER JOIN dbo.t_care_contract cc ON cc.ResidentId = r.ResidentId
                WHERE cc.CareContractId = @id
                """,
                ("@status", residentStatus), ("@id", contractId));

            var roomId = Database.Scalar(con, tx,
                "SELECT CareRoomId FROM dbo.t_care_contract WHERE CareContractId = @id", ("@id", contractId));
            if (roomId is not null) UpdateRoomStatus(con, tx, Convert.ToInt32(roomId));
        });

    /*================ 介護サービス利用 ================*/

    public List<CareUsage> GetUsages(string? billingYm = null, int? contractId = null) => _db.Query(
        """
        SELECT u.*, r.ResidentName, s.ServiceName, s.ServiceType
        FROM dbo.t_care_usage u
        INNER JOIN dbo.t_care_contract cc ON cc.CareContractId = u.CareContractId
        INNER JOIN dbo.t_resident r       ON r.ResidentId = cc.ResidentId
        INNER JOIN dbo.m_care_service s   ON s.CareServiceId = u.CareServiceId
        WHERE (@ym IS NULL OR u.BillingYm = @ym)
          AND (@cid IS NULL OR u.CareContractId = @cid)
        ORDER BY u.UsageDate DESC, u.UsageId DESC
        """,
        r => new CareUsage
        {
            UsageId = r.GetInt("UsageId"),
            CareContractId = r.GetInt("CareContractId"),
            ResidentName = r.GetStr("ResidentName"),
            CareServiceId = r.GetInt("CareServiceId"),
            ServiceName = r.GetStr("ServiceName"),
            ServiceType = r.GetStr("ServiceType"),
            UsageDate = r.GetDate("UsageDate"),
            Quantity = r.GetDec("Quantity"),
            Points = r.GetInt("Points"),
            Amount = r.GetDec("Amount"),
            BillingYm = r.GetStr("BillingYm"),
            InvoiceId = r.GetIntOrNull("InvoiceId"),
            StaffUserId = r.GetIntOrNull("StaffUserId"),
            Note = r.GetStrOrNull("Note"),
        },
        ("@ym", Nz(billingYm)), ("@cid", contractId));

    /// <summary>
    /// サービス利用の記録。自己負担額は入居者の負担割合から計算する。
    /// 介護保険のサービスは「単位数 × 10 円 × 負担割合」、自費サービスは単価をそのまま使う。
    /// </summary>
    public int RegisterUsage(int contractId, int careServiceId, DateTime usageDate,
                             decimal quantity = 1, int? staffUserId = null, string? note = null)
    {
        var contract = GetContract(contractId) ?? throw new InvalidOperationException("入居契約が見つかりません。");
        var service = _master.GetCareServices(false).FirstOrDefault(s => s.CareServiceId == careServiceId)
                      ?? throw new InvalidOperationException("サービス品目が見つかりません。");

        var unitAmount = service.CalcCopay(contract.CopayRate);
        var amount = Math.Round(unitAmount * quantity, 0);

        return _db.InTransaction((con, tx) => Database.InsertReturningId(con, tx,
            """
            INSERT INTO dbo.t_care_usage
                (CareContractId, CareServiceId, UsageDate, Quantity, Points, Amount, BillingYm, StaffUserId, Note)
            VALUES (@cid, @sid, @date, @qty, @points, @amount, @ym, @user, @note);
            SELECT SCOPE_IDENTITY();
            """,
            ("@cid", contractId), ("@sid", careServiceId), ("@date", usageDate), ("@qty", quantity),
            ("@points", (int)(service.UnitPoint * quantity)), ("@amount", amount),
            ("@ym", usageDate.ToString("yyyyMM")), ("@user", staffUserId), ("@note", note)));
    }

    public void DeleteUsage(int usageId) =>
        _db.Execute("DELETE FROM dbo.t_care_usage WHERE UsageId = @id AND InvoiceId IS NULL", ("@id", usageId));

    /*================ 月次請求 ================*/

    /// <summary>
    /// 指定月の施設利用料を請求する。
    /// 家賃は非課税、管理費は課税 10%、食費は軽減税率 8%、介護サービスの自己負担は不課税。
    /// </summary>
    public int CreateMonthlyInvoices(string billingYm, DateTime invoiceDate, int? userId = null)
    {
        var taxes = _master.GetTaxClasses();
        var items = _master.GetItems(null, SegmentCode, false);
        var taxFree = taxes.First(t => t.TaxClassCode == "TFREE");
        var tax10 = taxes.First(t => t.TaxClassCode == "T10");
        var tax8 = taxes.First(t => t.TaxClassCode == "T08");
        var noTax = taxes.First(t => t.TaxClassCode == "T00");

        var rentItem = items.FirstOrDefault(i => i.ItemCode == "CARE-RENT");
        var feeItem = items.FirstOrDefault(i => i.ItemCode == "CARE-CF");
        var mealItem = items.FirstOrDefault(i => i.ItemCode == "CARE-MEAL");
        var svcItem = items.FirstOrDefault(i => i.ItemCode == "CARE-SVC");

        var contracts = GetContracts(status: "ACTIVE");
        var created = 0;

        foreach (var c in contracts)
        {
            if (_invoices.Exists("CARE", c.CareContractId, billingYm)) continue;
            if (c.BillingPartnerId is null) continue;   // 請求先が未設定の契約は飛ばす

            var usages = GetUsages(billingYm, c.CareContractId);
            var serviceAmount = usages.Sum(u => u.Amount);

            var invoice = new Invoice
            {
                InvoiceDate = invoiceDate,
                SegmentCode = SegmentCode,
                SourceType = "CARE",
                SourceId = c.CareContractId,
                PartnerId = c.BillingPartnerId.Value,
                BillingYm = billingYm,
                Subject = $"{c.FacilityName} {c.RoomNo} {c.ResidentName} {billingYm[..4]}年{billingYm[4..]}月分",
                DueDate = InvoiceService.EndOfNextMonth(invoiceDate),
            };

            invoice.Lines.Add(new InvoiceLine
            {
                ItemId = rentItem?.ItemId, ItemName = "居室家賃", Quantity = 1, UnitName = "月",
                UnitPrice = c.Rent, Amount = c.Rent,
                TaxClassId = taxFree.TaxClassId, AccountId = rentItem?.AccountId,
            });

            if (c.CommonFee > 0)
            {
                invoice.Lines.Add(new InvoiceLine
                {
                    ItemId = feeItem?.ItemId, ItemName = "管理費", Quantity = 1, UnitName = "月",
                    UnitPrice = c.CommonFee, Amount = c.CommonFee,
                    TaxClassId = tax10.TaxClassId, AccountId = feeItem?.AccountId,
                });
            }

            if (c.MealFee > 0)
            {
                invoice.Lines.Add(new InvoiceLine
                {
                    ItemId = mealItem?.ItemId, ItemName = "食費", Quantity = 1, UnitName = "月",
                    UnitPrice = c.MealFee, Amount = c.MealFee,
                    TaxClassId = tax8.TaxClassId, AccountId = mealItem?.AccountId,
                });
            }

            if (serviceAmount > 0)
            {
                invoice.Lines.Add(new InvoiceLine
                {
                    ItemId = svcItem?.ItemId,
                    ItemName = $"介護サービス自己負担額 ({c.CopayRate * 100:0}割 / {usages.Count}件)",
                    Quantity = 1, UnitName = "月",
                    UnitPrice = serviceAmount, Amount = serviceAmount,
                    TaxClassId = noTax.TaxClassId, AccountId = svcItem?.AccountId,
                });
            }

            var invoiceId = _invoices.Create(invoice, userId);

            _db.Execute(
                "UPDATE dbo.t_care_usage SET InvoiceId = @inv WHERE CareContractId = @cid AND BillingYm = @ym",
                ("@inv", invoiceId), ("@cid", c.CareContractId), ("@ym", billingYm));

            created++;
        }

        return created;
    }

    /*================ 職員シフト ================*/

    public List<StaffShift> GetShifts(int facilityId, DateTime from, DateTime to) => _db.Query(
        """
        SELECT s.*, f.FacilityName, u.UserName
        FROM dbo.t_staff_shift s
        INNER JOIN dbo.m_care_facility f ON f.FacilityId = s.FacilityId
        INNER JOIN dbo.m_user u          ON u.UserId = s.UserId
        WHERE s.FacilityId = @fac AND s.ShiftDate BETWEEN @from AND @to
        ORDER BY s.ShiftDate, u.UserName
        """,
        r => new StaffShift
        {
            ShiftId = r.GetInt("ShiftId"),
            FacilityId = r.GetInt("FacilityId"),
            FacilityName = r.GetStr("FacilityName"),
            ShiftDate = r.GetDate("ShiftDate"),
            UserId = r.GetInt("UserId"),
            UserName = r.GetStr("UserName"),
            ShiftType = r.GetStr("ShiftType"),
            StartTime = r.GetTimeOrNull("StartTime"),
            EndTime = r.GetTimeOrNull("EndTime"),
            JobType = r.GetStrOrNull("JobType"),
            Note = r.GetStrOrNull("Note"),
        },
        ("@fac", facilityId), ("@from", from), ("@to", to));

    /// <summary>シフトの登録。同じ施設・同じ日・同じ職員の行は上書きする。</summary>
    public void SaveShift(StaffShift s) => _db.Execute(
        """
        UPDATE dbo.t_staff_shift
        SET ShiftType = @type, StartTime = @start, EndTime = @end, JobType = @job, Note = @note
        WHERE FacilityId = @fac AND ShiftDate = @date AND UserId = @user;

        IF @@ROWCOUNT = 0
        INSERT INTO dbo.t_staff_shift (FacilityId, ShiftDate, UserId, ShiftType, StartTime, EndTime, JobType, Note)
        VALUES (@fac, @date, @user, @type, @start, @end, @job, @note);
        """,
        ("@fac", s.FacilityId), ("@date", s.ShiftDate), ("@user", s.UserId), ("@type", s.ShiftType),
        ("@start", s.StartTime), ("@end", s.EndTime), ("@job", s.JobType), ("@note", s.Note));

    public void DeleteShift(int shiftId) =>
        _db.Execute("DELETE FROM dbo.t_staff_shift WHERE ShiftId = @id", ("@id", shiftId));
}
