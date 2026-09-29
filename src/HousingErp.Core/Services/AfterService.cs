using Microsoft.Data.SqlClient;
using HousingErp.Core.Data;
using HousingErp.Core.Models;

namespace HousingErp.Core.Services;

/// <summary>
/// ⑤ アフター定期メンテナンス事業。
///
/// 引渡し (①) を起点に、物件台帳・保証・定期点検の予定を作る。
/// そこから 不具合受付 → 補修工事 → (有償なら) 請求 へつなぐ。
/// 保証範囲内かどうかで無償・有償が変わるため、受付時点で保証の有効期限を確認できるようにしている。
/// </summary>
public sealed class AfterService
{
    private readonly Database _db;
    private readonly MasterService _master;
    private readonly ApprovalService _approval;
    private readonly InvoiceService _invoices;

    public AfterService(Database db, MasterService master, ApprovalService approval, InvoiceService invoices)
    {
        _db = db;
        _master = master;
        _approval = approval;
        _invoices = invoices;
    }

    public const string SegmentCode = "05";

    private static object? Nz(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    /*================ 引渡し物件台帳 ================*/

    public List<DeliveredProperty> GetProperties(string? keyword = null, bool activeOnly = true) => _db.Query(
        $"""
        SELECT d.*, p.PartnerName AS OwnerName, p.Tel AS OwnerTel, ISNULL(u.UserName, N'') AS ChargeUserName,
               ISNULL(x.OpenDefectCount, 0) AS OpenDefectCount, y.NextInspectionDate
        FROM dbo.t_delivered_property d
        INNER JOIN dbo.m_partner p ON p.PartnerId = d.OwnerPartnerId
        LEFT  JOIN dbo.m_user u    ON u.UserId = d.ChargeUserId
        OUTER APPLY (
            SELECT COUNT(*) AS OpenDefectCount FROM dbo.t_defect df
            WHERE df.PropertyId = d.PropertyId AND df.Status IN (N'RECEIVED', N'SURVEY', N'REPAIRING')
        ) x
        OUTER APPLY (
            SELECT MIN(i.ScheduledDate) AS NextInspectionDate FROM dbo.t_inspection i
            WHERE i.PropertyId = d.PropertyId AND i.Status IN (N'SCHEDULED', N'CONTACTED')
        ) y
        WHERE (@kw IS NULL OR d.PropertyName LIKE @kw OR d.PropertyNo LIKE @kw
               OR d.Address LIKE @kw OR p.PartnerName LIKE @kw)
          {(activeOnly ? "AND d.Status = N'ACTIVE'" : "")}
        ORDER BY d.DeliveryDate DESC
        """,
        MapProperty, ("@kw", string.IsNullOrWhiteSpace(keyword) ? null : $"%{keyword}%"));

    public DeliveredProperty? GetProperty(int propertyId) => _db.QueryFirst(
        """
        SELECT d.*, p.PartnerName AS OwnerName, p.Tel AS OwnerTel, ISNULL(u.UserName, N'') AS ChargeUserName,
               0 AS OpenDefectCount, NULL AS NextInspectionDate
        FROM dbo.t_delivered_property d
        INNER JOIN dbo.m_partner p ON p.PartnerId = d.OwnerPartnerId
        LEFT  JOIN dbo.m_user u    ON u.UserId = d.ChargeUserId
        WHERE d.PropertyId = @id
        """,
        MapProperty, ("@id", propertyId));

    private static DeliveredProperty MapProperty(SqlDataReader r) => new()
    {
        PropertyId = r.GetInt("PropertyId"),
        PropertyNo = r.GetStr("PropertyNo"),
        LotId = r.GetIntOrNull("LotId"),
        HandoverId = r.GetIntOrNull("HandoverId"),
        PropertyName = r.GetStr("PropertyName"),
        Address = r.GetStrOrNull("Address"),
        OwnerPartnerId = r.GetInt("OwnerPartnerId"),
        OwnerName = r.GetStr("OwnerName"),
        OwnerTel = r.GetStrOrNull("OwnerTel"),
        DeliveryDate = r.GetDate("DeliveryDate"),
        BuildingArea = r.GetDec("BuildingArea"),
        FloorPlan = r.GetStrOrNull("FloorPlan"),
        ChargeUserId = r.GetIntOrNull("ChargeUserId"),
        ChargeUserName = r.GetStr("ChargeUserName"),
        MaintenanceFee = r.GetDec("MaintenanceFee"),
        IsUnderContract = r.GetBool("IsUnderContract"),
        Status = r.GetStr("Status"),
        Remarks = r.GetStrOrNull("Remarks"),
        OpenDefectCount = r.GetInt("OpenDefectCount"),
        NextInspectionDate = r.GetDateOrNull("NextInspectionDate"),
    };

    public int SaveProperty(DeliveredProperty p) => _db.InTransaction((con, tx) =>
    {
        if (p.PropertyId == 0)
        {
            if (string.IsNullOrWhiteSpace(p.PropertyNo))
                p.PropertyNo = NumberGenerator.Next(con, tx, "PR", p.DeliveryDate);

            var id = Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.t_delivered_property
                    (PropertyNo, LotId, HandoverId, PropertyName, Address, OwnerPartnerId, DeliveryDate,
                     BuildingArea, FloorPlan, ChargeUserId, MaintenanceFee, IsUnderContract, Status, Remarks)
                VALUES
                    (@no, @lot, @handover, @name, @addr, @owner, @date,
                     @area, @plan, @user, @fee, @contract, @status, @remarks);
                SELECT SCOPE_IDENTITY();
                """,
                PropertyParams(p));
            p.PropertyId = id;
            return id;
        }

        Database.Execute(con, tx,
            """
            UPDATE dbo.t_delivered_property
            SET PropertyName = @name, Address = @addr, OwnerPartnerId = @owner, DeliveryDate = @date,
                BuildingArea = @area, FloorPlan = @plan, ChargeUserId = @user, MaintenanceFee = @fee,
                IsUnderContract = @contract, Status = @status, Remarks = @remarks
            WHERE PropertyId = @id
            """,
            PropertyParams(p).Append(("@id", (object?)p.PropertyId)).ToArray());
        return p.PropertyId;
    });

    private static (string, object?)[] PropertyParams(DeliveredProperty p) => new (string, object?)[]
    {
        ("@no", p.PropertyNo), ("@lot", p.LotId), ("@handover", p.HandoverId), ("@name", p.PropertyName),
        ("@addr", p.Address), ("@owner", p.OwnerPartnerId), ("@date", p.DeliveryDate),
        ("@area", p.BuildingArea), ("@plan", p.FloorPlan), ("@user", p.ChargeUserId),
        ("@fee", p.MaintenanceFee), ("@contract", p.IsUnderContract), ("@status", p.Status),
        ("@remarks", p.Remarks),
    };

    /// <summary>
    /// 引渡し (①) からアフター管理の対象を作る。
    /// 物件台帳・保証・定期点検の予定を、この 1 回でまとめて用意する。
    /// 既に登録済みの引渡しなら、その物件 ID をそのまま返す。
    /// </summary>
    public int RegisterDeliveredProperty(int handoverId, int? chargeUserId = null)
    {
        var existing = _db.Scalar(
            "SELECT PropertyId FROM dbo.t_delivered_property WHERE HandoverId = @id", ("@id", handoverId));
        if (existing is not null) return Convert.ToInt32(existing);

        var source = _db.QueryFirst(
            """
            SELECT h.HandoverId, h.HandoverNo, h.HandoverDate, h.LotId,
                   l.LotName, l.Address, l.BuildingArea, l.FloorPlan, c.PartnerId
            FROM dbo.t_handover h
            INNER JOIN dbo.t_house_lot l      ON l.LotId = h.LotId
            INNER JOIN dbo.t_sales_contract c ON c.ContractId = h.ContractId
            WHERE h.HandoverId = @id
            """,
            r => new
            {
                HandoverDate = r.GetDate("HandoverDate"),
                LotId = r.GetInt("LotId"),
                LotName = r.GetStr("LotName"),
                Address = r.GetStrOrNull("Address"),
                BuildingArea = r.GetDec("BuildingArea"),
                FloorPlan = r.GetStrOrNull("FloorPlan"),
                PartnerId = r.GetInt("PartnerId"),
            },
            ("@id", handoverId)) ?? throw new InvalidOperationException("引渡しが見つかりません。");

        var property = new DeliveredProperty
        {
            LotId = source.LotId,
            HandoverId = handoverId,
            PropertyName = source.LotName,
            Address = source.Address,
            OwnerPartnerId = source.PartnerId,
            DeliveryDate = source.HandoverDate,
            BuildingArea = source.BuildingArea,
            FloorPlan = source.FloorPlan,
            ChargeUserId = chargeUserId,
            Status = "ACTIVE",
        };

        var propertyId = SaveProperty(property);
        CreateWarranties(propertyId);
        GenerateInspectionSchedule(propertyId);
        return propertyId;
    }

    /*================ 保証 ================*/

    public List<Warranty> GetWarranties(int propertyId) => _db.Query(
        """
        SELECT w.*, d.PropertyName, t.WarrantyName, t.IsStatutory
        FROM dbo.t_warranty w
        INNER JOIN dbo.t_delivered_property d ON d.PropertyId = w.PropertyId
        INNER JOIN dbo.m_warranty_type t      ON t.WarrantyTypeId = w.WarrantyTypeId
        WHERE w.PropertyId = @id
        ORDER BY t.WarrantyTypeId
        """,
        r => new Warranty
        {
            WarrantyId = r.GetInt("WarrantyId"),
            PropertyId = r.GetInt("PropertyId"),
            PropertyName = r.GetStr("PropertyName"),
            WarrantyTypeId = r.GetInt("WarrantyTypeId"),
            WarrantyName = r.GetStr("WarrantyName"),
            IsStatutory = r.GetBool("IsStatutory"),
            StartDate = r.GetDate("StartDate"),
            EndDate = r.GetDate("EndDate"),
            CertificateNo = r.GetStrOrNull("CertificateNo"),
            InsurerName = r.GetStrOrNull("InsurerName"),
            Note = r.GetStrOrNull("Note"),
        },
        ("@id", propertyId));

    /// <summary>
    /// 標準の保証を付ける。引渡し日を起点に、保証種別ごとの期間で満了日を決める。
    /// 構造と雨水の 10 年保証は品確法に基づく法定の保証。
    /// </summary>
    public int CreateWarranties(int propertyId)
    {
        var property = GetProperty(propertyId) ?? throw new InvalidOperationException("物件が見つかりません。");
        var types = _master.GetWarrantyTypes();

        return _db.InTransaction((con, tx) =>
        {
            var created = 0;
            foreach (var t in types)
            {
                var exists = Database.Scalar(con, tx,
                    "SELECT COUNT(*) FROM dbo.t_warranty WHERE PropertyId = @p AND WarrantyTypeId = @t",
                    ("@p", propertyId), ("@t", t.WarrantyTypeId));
                if (exists is int c && c > 0) continue;

                Database.Execute(con, tx,
                    """
                    INSERT INTO dbo.t_warranty
                        (PropertyId, WarrantyTypeId, StartDate, EndDate, CertificateNo, InsurerName)
                    VALUES (@p, @t, @start, @end, @cert, @insurer)
                    """,
                    ("@p", propertyId), ("@t", t.WarrantyTypeId),
                    ("@start", property.DeliveryDate),
                    ("@end", property.DeliveryDate.AddMonths(t.WarrantyMonths)),
                    ("@cert", $"W-{property.PropertyNo}-{t.WarrantyCode}"),
                    ("@insurer", t.IsStatutory ? "住宅保証機構 (デモ)" : null));
                created++;
            }
            return created;
        });
    }

    /// <summary>
    /// ある日付の時点で、その部位の保証が生きているか。
    /// 不具合を無償対応にするかどうかの判断に使う。
    /// </summary>
    public Warranty? FindValidWarranty(int propertyId, int warrantyTypeId, DateTime? asOf = null)
    {
        var date = asOf ?? DateTime.Today;
        return GetWarranties(propertyId)
            .FirstOrDefault(w => w.WarrantyTypeId == warrantyTypeId && w.StartDate <= date && w.EndDate >= date);
    }

    /*================ 定期点検 ================*/

    public List<Inspection> GetInspections(string? status = null, DateTime? from = null, DateTime? to = null,
                                           int? propertyId = null, bool overdueOnly = false)
        => _db.Query(
            $"""
            SELECT * FROM dbo.v_inspection_due
            WHERE (@status IS NULL OR Status = @status)
              AND (@from IS NULL OR ScheduledDate >= @from)
              AND (@to   IS NULL OR ScheduledDate <= @to)
              AND (@prop IS NULL OR PropertyId = @prop)
              {(overdueOnly ? "AND Status IN (N'SCHEDULED', N'CONTACTED') AND ScheduledDate < CAST(SYSDATETIME() AS DATE)" : "")}
            ORDER BY ScheduledDate
            """,
            r => new Inspection
            {
                InspectionId = r.GetInt("InspectionId"),
                InspectionNo = r.GetStr("InspectionNo"),
                PropertyId = r.GetInt("PropertyId"),
                PropertyNo = r.GetStr("PropertyNo"),
                PropertyName = r.GetStr("PropertyName"),
                Address = r.GetStrOrNull("Address"),
                OwnerName = r.GetStr("OwnerName"),
                OwnerTel = r.GetStrOrNull("OwnerTel"),
                PlanName = r.GetStr("PlanName"),
                ScheduledDate = r.GetDate("ScheduledDate"),
                ActualDate = r.GetDateOrNull("ActualDate"),
                Status = r.GetStr("Status"),
                DefectFound = r.GetInt("DefectFound"),
                StaffName = r.GetStr("StaffName"),
            },
            ("@status", Nz(status)), ("@from", from), ("@to", to), ("@prop", propertyId));

    public Inspection? GetInspection(int inspectionId)
    {
        var insp = _db.QueryFirst(
            """
            SELECT i.*, d.PropertyNo, d.PropertyName, d.Address, p.PartnerName AS OwnerName, p.Tel AS OwnerTel,
                   pl.PlanName, ISNULL(u.UserName, N'') AS StaffName
            FROM dbo.t_inspection i
            INNER JOIN dbo.t_delivered_property d ON d.PropertyId = i.PropertyId
            INNER JOIN dbo.m_partner p            ON p.PartnerId = d.OwnerPartnerId
            INNER JOIN dbo.m_inspection_plan pl   ON pl.PlanId = i.PlanId
            LEFT  JOIN dbo.m_user u               ON u.UserId = i.StaffUserId
            WHERE i.InspectionId = @id
            """,
            r => new Inspection
            {
                InspectionId = r.GetInt("InspectionId"),
                InspectionNo = r.GetStr("InspectionNo"),
                PropertyId = r.GetInt("PropertyId"),
                PropertyNo = r.GetStr("PropertyNo"),
                PropertyName = r.GetStr("PropertyName"),
                Address = r.GetStrOrNull("Address"),
                OwnerName = r.GetStr("OwnerName"),
                OwnerTel = r.GetStrOrNull("OwnerTel"),
                PlanId = r.GetInt("PlanId"),
                PlanName = r.GetStr("PlanName"),
                ScheduledDate = r.GetDate("ScheduledDate"),
                ActualDate = r.GetDateOrNull("ActualDate"),
                StaffUserId = r.GetIntOrNull("StaffUserId"),
                StaffName = r.GetStr("StaffName"),
                Status = r.GetStr("Status"),
                ResultSummary = r.GetStrOrNull("ResultSummary"),
                DefectFound = r.GetInt("DefectFound"),
                FeeAmount = r.GetDec("FeeAmount"),
                InvoiceId = r.GetIntOrNull("InvoiceId"),
            },
            ("@id", inspectionId));

        if (insp is null) return null;
        insp.Items = GetInspectionItems(inspectionId);
        return insp;
    }

    public List<InspectionItem> GetInspectionItems(int inspectionId) => _db.Query(
        "SELECT * FROM dbo.t_inspection_item WHERE InspectionId = @id ORDER BY LineNumber",
        r => new InspectionItem
        {
            ItemId = r.GetInt("ItemId"),
            InspectionId = r.GetInt("InspectionId"),
            LineNumber = r.GetInt("LineNumber"),
            PartName = r.GetStr("PartName"),
            CheckResult = r.GetStr("CheckResult"),
            Note = r.GetStrOrNull("Note"),
        },
        ("@id", inspectionId));

    /// <summary>標準の点検項目。</summary>
    public static readonly string[] StandardCheckParts =
    {
        "基礎・構造", "外壁・屋根", "床・建具", "内装仕上げ", "給排水設備", "電気設備", "防蟻",
    };

    /// <summary>
    /// 引渡し日を起点に、定期点検の予定をまとめて作る。
    /// 既に同じ点検 (物件 × 点検計画) がある場合は作らないので、何度呼んでも増えない。
    /// </summary>
    public int GenerateInspectionSchedule(int propertyId)
    {
        var property = GetProperty(propertyId) ?? throw new InvalidOperationException("物件が見つかりません。");
        var plans = _master.GetInspectionPlans();

        return _db.InTransaction((con, tx) =>
        {
            var created = 0;
            foreach (var plan in plans)
            {
                var exists = Database.Scalar(con, tx,
                    "SELECT COUNT(*) FROM dbo.t_inspection WHERE PropertyId = @p AND PlanId = @plan",
                    ("@p", propertyId), ("@plan", plan.PlanId));
                if (exists is int c && c > 0) continue;

                Database.Execute(con, tx,
                    """
                    INSERT INTO dbo.t_inspection
                        (InspectionNo, PropertyId, PlanId, ScheduledDate, Status, FeeAmount)
                    VALUES (@no, @p, @plan, @date, N'SCHEDULED', @fee)
                    """,
                    ("@no", $"INS-{property.PropertyNo}-{plan.PlanCode}"),
                    ("@p", propertyId), ("@plan", plan.PlanId),
                    ("@date", property.DeliveryDate.AddMonths(plan.ElapsedMonths)),
                    ("@fee", plan.IsFree ? 0m : plan.StandardFee));
                created++;
            }
            return created;
        });
    }

    /// <summary>まだ予定が作られていない物件について、点検予定をまとめて生成する。</summary>
    public int GenerateAllInspectionSchedules()
    {
        var properties = GetProperties();
        return properties.Sum(p => GenerateInspectionSchedule(p.PropertyId));
    }

    /// <summary>訪問日程が決まったときに状態だけを進める。</summary>
    public void SetContacted(int inspectionId, DateTime scheduledDate, int? staffUserId) => _db.Execute(
        """
        UPDATE dbo.t_inspection
        SET Status = N'CONTACTED', ScheduledDate = @date, StaffUserId = @user
        WHERE InspectionId = @id AND Status IN (N'SCHEDULED', N'CONTACTED')
        """,
        ("@date", scheduledDate), ("@user", staffUserId), ("@id", inspectionId));

    /// <summary>
    /// 点検の実施を記録する。
    /// 要是正の項目があれば、その件数を不具合発見数として残す。有償点検なら請求も起こす。
    /// </summary>
    public int CompleteInspection(int inspectionId, DateTime actualDate, int staffUserId,
                                  IEnumerable<InspectionItem> items, string? summary, int? billingUserId = null)
    {
        var inspection = GetInspection(inspectionId) ?? throw new InvalidOperationException("点検が見つかりません。");
        var itemList = items.ToList();
        var ngCount = itemList.Count(i => i.IsNg);

        _db.InTransaction((con, tx) =>
        {
            Database.Execute(con, tx, "DELETE FROM dbo.t_inspection_item WHERE InspectionId = @id",
                             ("@id", inspectionId));

            var lineNo = 0;
            foreach (var item in itemList)
            {
                lineNo++;
                Database.Execute(con, tx,
                    """
                    INSERT INTO dbo.t_inspection_item (InspectionId, LineNumber, PartName, CheckResult, Note)
                    VALUES (@id, @lineNo, @part, @result, @note)
                    """,
                    ("@id", inspectionId), ("@lineNo", lineNo), ("@part", item.PartName),
                    ("@result", item.CheckResult), ("@note", item.Note));
            }

            Database.Execute(con, tx,
                """
                UPDATE dbo.t_inspection
                SET Status = N'DONE', ActualDate = @date, StaffUserId = @user,
                    ResultSummary = @summary, DefectFound = @ng
                WHERE InspectionId = @id
                """,
                ("@date", actualDate), ("@user", staffUserId), ("@summary", summary),
                ("@ng", ngCount), ("@id", inspectionId));
        });

        // 有償点検は請求する
        if (inspection.FeeAmount > 0 && inspection.InvoiceId is null)
        {
            var property = GetProperty(inspection.PropertyId)!;
            var tax10 = _master.GetTaxClasses().First(t => t.TaxClassCode == "T10");
            var item = _master.GetItems(null, SegmentCode, false).FirstOrDefault(i => i.ItemCode == "AF-INSP");

            var invoice = new Invoice
            {
                InvoiceDate = actualDate,
                SegmentCode = SegmentCode,
                SourceType = "INSPECTION",
                SourceId = inspectionId,
                PartnerId = property.OwnerPartnerId,
                Subject = $"{property.PropertyName} {inspection.PlanName}",
                DueDate = InvoiceService.EndOfNextMonth(actualDate),
            };
            invoice.Lines.Add(new InvoiceLine
            {
                ItemId = item?.ItemId, ItemName = inspection.PlanName, Quantity = 1, UnitName = "回",
                UnitPrice = inspection.FeeAmount, Amount = inspection.FeeAmount,
                TaxClassId = tax10.TaxClassId, AccountId = item?.AccountId,
            });

            var invoiceId = _invoices.Create(invoice, billingUserId ?? staffUserId);
            _db.Execute("UPDATE dbo.t_inspection SET InvoiceId = @inv WHERE InspectionId = @id",
                        ("@inv", invoiceId), ("@id", inspectionId));
        }

        return ngCount;
    }

    /*================ 不具合受付 ================*/

    public List<Defect> GetDefects(string? status = null, int? propertyId = null, bool openOnly = false,
                                   string? keyword = null)
        => _db.Query(
            $"""
            SELECT df.*, d.PropertyNo, d.PropertyName, p.PartnerName AS OwnerName,
                   ISNULL(w.WarrantyName, N'') AS WarrantyName,
                   ISNULL(ru.UserName, N'') AS ReceivedByName, ISNULL(cu.UserName, N'') AS ChargeUserName
            FROM dbo.t_defect df
            INNER JOIN dbo.t_delivered_property d ON d.PropertyId = df.PropertyId
            INNER JOIN dbo.m_partner p            ON p.PartnerId = d.OwnerPartnerId
            LEFT  JOIN dbo.m_warranty_type w      ON w.WarrantyTypeId = df.WarrantyTypeId
            LEFT  JOIN dbo.m_user ru              ON ru.UserId = df.ReceivedBy
            LEFT  JOIN dbo.m_user cu              ON cu.UserId = df.ChargeUserId
            WHERE (@status IS NULL OR df.Status = @status)
              AND (@prop IS NULL OR df.PropertyId = @prop)
              AND (@kw IS NULL OR df.Description LIKE @kw OR d.PropertyName LIKE @kw OR df.DefectNo LIKE @kw)
              {(openOnly ? "AND df.Status IN (N'RECEIVED', N'SURVEY', N'REPAIRING')" : "")}
            ORDER BY df.ReceivedDate DESC, df.DefectId DESC
            """,
            MapDefect, ("@status", Nz(status)), ("@prop", propertyId),
            ("@kw", string.IsNullOrWhiteSpace(keyword) ? null : $"%{keyword}%"));

    public Defect? GetDefect(int defectId) => GetDefects().FirstOrDefault(d => d.DefectId == defectId);

    private static Defect MapDefect(SqlDataReader r) => new()
    {
        DefectId = r.GetInt("DefectId"),
        DefectNo = r.GetStr("DefectNo"),
        PropertyId = r.GetInt("PropertyId"),
        PropertyNo = r.GetStr("PropertyNo"),
        PropertyName = r.GetStr("PropertyName"),
        OwnerName = r.GetStr("OwnerName"),
        InspectionId = r.GetIntOrNull("InspectionId"),
        ReceivedDate = r.GetDate("ReceivedDate"),
        ReceivedBy = r.GetIntOrNull("ReceivedBy"),
        ReceivedByName = r.GetStr("ReceivedByName"),
        ReceiveType = r.GetStr("ReceiveType"),
        PartName = r.GetStrOrNull("PartName"),
        Description = r.GetStr("Description"),
        Severity = r.GetStr("Severity"),
        IsWarranty = r.GetBool("IsWarranty"),
        WarrantyTypeId = r.GetIntOrNull("WarrantyTypeId"),
        WarrantyName = r.GetStr("WarrantyName"),
        Status = r.GetStr("Status"),
        ChargeUserId = r.GetIntOrNull("ChargeUserId"),
        ChargeUserName = r.GetStr("ChargeUserName"),
        DueDate = r.GetDateOrNull("DueDate"),
        ClosedDate = r.GetDateOrNull("ClosedDate"),
        Remarks = r.GetStrOrNull("Remarks"),
    };

    /// <summary>
    /// 不具合を受け付ける。
    /// 部位に対応する保証が生きていれば、無償対応 (保証内) として登録する。
    /// 対応期限は緊急度から決める (高: 3 日 / 中: 14 日 / 低: 30 日)。
    /// </summary>
    public int RegisterDefect(Defect d)
    {
        if (d.WarrantyTypeId.HasValue && d.DefectId == 0)
        {
            var warranty = FindValidWarranty(d.PropertyId, d.WarrantyTypeId.Value, d.ReceivedDate);
            d.IsWarranty = warranty is not null;
        }

        d.DueDate ??= d.ReceivedDate.AddDays(d.Severity switch
        {
            "HIGH" => 3,
            "LOW" => 30,
            _ => 14,
        });

        return _db.InTransaction((con, tx) =>
        {
            if (d.DefectId == 0)
            {
                if (string.IsNullOrWhiteSpace(d.DefectNo))
                    d.DefectNo = NumberGenerator.Next(con, tx, "DF", d.ReceivedDate);

                var id = Database.InsertReturningId(con, tx,
                    """
                    INSERT INTO dbo.t_defect
                        (DefectNo, PropertyId, InspectionId, ReceivedDate, ReceivedBy, ReceiveType, PartName,
                         Description, Severity, IsWarranty, WarrantyTypeId, Status, ChargeUserId,
                         DueDate, ClosedDate, Remarks)
                    VALUES
                        (@no, @prop, @insp, @date, @by, @type, @part,
                         @desc, @sev, @warranty, @warrantyType, @status, @charge,
                         @due, @closed, @remarks);
                    SELECT SCOPE_IDENTITY();
                    """,
                    DefectParams(d));
                d.DefectId = id;
                return id;
            }

            Database.Execute(con, tx,
                """
                UPDATE dbo.t_defect
                SET PropertyId = @prop, InspectionId = @insp, ReceivedDate = @date, ReceivedBy = @by,
                    ReceiveType = @type, PartName = @part, Description = @desc, Severity = @sev,
                    IsWarranty = @warranty, WarrantyTypeId = @warrantyType, Status = @status,
                    ChargeUserId = @charge, DueDate = @due, ClosedDate = @closed, Remarks = @remarks
                WHERE DefectId = @id
                """,
                DefectParams(d).Append(("@id", (object?)d.DefectId)).ToArray());
            return d.DefectId;
        });
    }

    private static (string, object?)[] DefectParams(Defect d) => new (string, object?)[]
    {
        ("@no", d.DefectNo), ("@prop", d.PropertyId), ("@insp", d.InspectionId), ("@date", d.ReceivedDate),
        ("@by", d.ReceivedBy), ("@type", d.ReceiveType), ("@part", d.PartName), ("@desc", d.Description),
        ("@sev", d.Severity), ("@warranty", d.IsWarranty), ("@warrantyType", d.WarrantyTypeId),
        ("@status", d.Status), ("@charge", d.ChargeUserId), ("@due", d.DueDate),
        ("@closed", d.ClosedDate), ("@remarks", d.Remarks),
    };

    public void CloseDefect(int defectId, DateTime closedDate) => _db.Execute(
        "UPDATE dbo.t_defect SET Status = N'DONE', ClosedDate = @date WHERE DefectId = @id",
        ("@date", closedDate), ("@id", defectId));

    /*================ 補修工事 ================*/

    public List<RepairOrder> GetRepairs(string? status = null, int? propertyId = null, bool openOnly = false)
        => _db.Query(
            $"""
            SELECT ro.*, ISNULL(df.DefectNo, N'') AS DefectNo, d.PropertyName, p.PartnerName AS OwnerName,
                   ISNULL(s.PartnerName, N'') AS SubconName
            FROM dbo.t_repair_order ro
            INNER JOIN dbo.t_delivered_property d ON d.PropertyId = ro.PropertyId
            INNER JOIN dbo.m_partner p            ON p.PartnerId = d.OwnerPartnerId
            LEFT  JOIN dbo.t_defect df            ON df.DefectId = ro.DefectId
            LEFT  JOIN dbo.m_partner s            ON s.PartnerId = ro.SubconId
            WHERE (@status IS NULL OR ro.Status = @status)
              AND (@prop IS NULL OR ro.PropertyId = @prop)
              {(openOnly ? "AND ro.Status IN (N'DRAFT', N'PENDING', N'APPROVED', N'WORKING')" : "")}
            ORDER BY ro.OrderDate DESC, ro.RepairOrderId DESC
            """,
            MapRepair, ("@status", Nz(status)), ("@prop", propertyId));

    public RepairOrder? GetRepair(int repairOrderId) =>
        GetRepairs().FirstOrDefault(r => r.RepairOrderId == repairOrderId);

    private static RepairOrder MapRepair(SqlDataReader r) => new()
    {
        RepairOrderId = r.GetInt("RepairOrderId"),
        RepairNo = r.GetStr("RepairNo"),
        DefectId = r.GetIntOrNull("DefectId"),
        DefectNo = r.GetStr("DefectNo"),
        PropertyId = r.GetInt("PropertyId"),
        PropertyName = r.GetStr("PropertyName"),
        OwnerName = r.GetStr("OwnerName"),
        OrderDate = r.GetDate("OrderDate"),
        SubconId = r.GetIntOrNull("SubconId"),
        SubconName = r.GetStr("SubconName"),
        Description = r.GetStr("Description"),
        PlannedDate = r.GetDateOrNull("PlannedDate"),
        CompletedDate = r.GetDateOrNull("CompletedDate"),
        IsChargeable = r.GetBool("IsChargeable"),
        EstimateAmount = r.GetDec("EstimateAmount"),
        CostAmount = r.GetDec("CostAmount"),
        BillingAmount = r.GetDec("BillingAmount"),
        InvoiceId = r.GetIntOrNull("InvoiceId"),
        Status = r.GetStr("Status"),
        ChargeUserId = r.GetIntOrNull("ChargeUserId"),
        Remarks = r.GetStrOrNull("Remarks"),
    };

    public int SaveRepair(RepairOrder ro, int? userId = null) => _db.InTransaction((con, tx) =>
    {
        if (ro.RepairOrderId == 0)
        {
            if (string.IsNullOrWhiteSpace(ro.RepairNo))
                ro.RepairNo = NumberGenerator.Next(con, tx, "RP", ro.OrderDate);

            var id = Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.t_repair_order
                    (RepairNo, DefectId, PropertyId, OrderDate, SubconId, Description, PlannedDate,
                     CompletedDate, IsChargeable, EstimateAmount, CostAmount, BillingAmount,
                     Status, ChargeUserId, Remarks, CreatedBy)
                VALUES
                    (@no, @defect, @prop, @date, @subcon, @desc, @planned,
                     @completed, @chargeable, @estimate, @cost, @billing,
                     @status, @charge, @remarks, @by);
                SELECT SCOPE_IDENTITY();
                """,
                RepairParams(ro).Append(("@by", (object?)userId)).ToArray());

            ro.RepairOrderId = id;

            if (ro.DefectId.HasValue)
            {
                Database.Execute(con, tx,
                    "UPDATE dbo.t_defect SET Status = N'REPAIRING' WHERE DefectId = @id AND Status IN (N'RECEIVED', N'SURVEY')",
                    ("@id", ro.DefectId.Value));
            }
            return id;
        }

        Database.Execute(con, tx,
            """
            UPDATE dbo.t_repair_order
            SET DefectId = @defect, OrderDate = @date, SubconId = @subcon, Description = @desc,
                PlannedDate = @planned, CompletedDate = @completed, IsChargeable = @chargeable,
                EstimateAmount = @estimate, CostAmount = @cost, BillingAmount = @billing,
                Status = @status, ChargeUserId = @charge, Remarks = @remarks
            WHERE RepairOrderId = @id
            """,
            RepairParams(ro).Append(("@id", (object?)ro.RepairOrderId)).ToArray());
        return ro.RepairOrderId;
    });

    private static (string, object?)[] RepairParams(RepairOrder ro) => new (string, object?)[]
    {
        ("@no", ro.RepairNo), ("@defect", ro.DefectId), ("@prop", ro.PropertyId), ("@date", ro.OrderDate),
        ("@subcon", ro.SubconId), ("@desc", ro.Description), ("@planned", ro.PlannedDate),
        ("@completed", ro.CompletedDate), ("@chargeable", ro.IsChargeable), ("@estimate", ro.EstimateAmount),
        ("@cost", ro.CostAmount), ("@billing", ro.BillingAmount), ("@status", ro.Status),
        ("@charge", ro.ChargeUserId), ("@remarks", ro.Remarks),
    };

    /// <summary>
    /// 補修工事の申請。有償工事は金額に応じて承認を回す。
    /// 無償 (保証内) の工事も、課長承認だけは通す運用を想定している。
    /// </summary>
    public void SubmitRepair(int repairOrderId, int userId)
    {
        var ro = GetRepair(repairOrderId) ?? throw new InvalidOperationException("補修工事が見つかりません。");
        var amount = ro.IsChargeable ? ro.BillingAmount : ro.CostAmount;

        _db.InTransaction((con, tx) =>
        {
            var routed = _approval.Submit(con, tx, "REPAIR", repairOrderId, ro.RepairNo,
                                          $"{ro.PropertyName} {ro.ChargeName} {amount:N0}円",
                                          amount, SegmentCode, userId);
            Database.Execute(con, tx, "UPDATE dbo.t_repair_order SET Status = @status WHERE RepairOrderId = @id",
                             ("@status", routed ? "PENDING" : "APPROVED"), ("@id", repairOrderId));
        });
    }

    public void ApplyRepairApproval(int repairOrderId, ApprovalOutcome outcome) => _db.Execute(
        "UPDATE dbo.t_repair_order SET Status = @status WHERE RepairOrderId = @id",
        ("@status", outcome switch
        {
            ApprovalOutcome.Completed => "APPROVED",
            ApprovalOutcome.Rejected => "DRAFT",
            _ => "PENDING",
        }),
        ("@id", repairOrderId));

    /// <summary>
    /// 補修工事の完了。元の不具合を完了にし、有償なら請求を起こす。
    /// </summary>
    public int? CompleteRepair(int repairOrderId, DateTime completedDate, decimal costAmount, int? userId = null)
    {
        var ro = GetRepair(repairOrderId) ?? throw new InvalidOperationException("補修工事が見つかりません。");

        _db.InTransaction((con, tx) =>
        {
            Database.Execute(con, tx,
                """
                UPDATE dbo.t_repair_order
                SET Status = N'COMPLETED', CompletedDate = @date, CostAmount = @cost
                WHERE RepairOrderId = @id
                """,
                ("@date", completedDate), ("@cost", costAmount), ("@id", repairOrderId));

            if (ro.DefectId.HasValue)
            {
                Database.Execute(con, tx,
                    "UPDATE dbo.t_defect SET Status = N'DONE', ClosedDate = @date WHERE DefectId = @id",
                    ("@date", completedDate), ("@id", ro.DefectId.Value));
            }
        });

        if (!ro.IsChargeable || ro.BillingAmount <= 0 || ro.InvoiceId.HasValue) return null;

        var property = GetProperty(ro.PropertyId)!;
        var tax10 = _master.GetTaxClasses().First(t => t.TaxClassCode == "T10");
        var item = _master.GetItems(null, SegmentCode, false).FirstOrDefault(i => i.ItemCode == "AF-REPAIR");

        var invoice = new Invoice
        {
            InvoiceDate = completedDate,
            SegmentCode = SegmentCode,
            SourceType = "REPAIR",
            SourceId = repairOrderId,
            PartnerId = property.OwnerPartnerId,
            Subject = $"{property.PropertyName} 補修工事 ({ro.RepairNo})",
            DueDate = InvoiceService.EndOfNextMonth(completedDate),
        };
        invoice.Lines.Add(new InvoiceLine
        {
            ItemId = item?.ItemId, ItemName = ro.Description, Quantity = 1, UnitName = "式",
            UnitPrice = ro.BillingAmount, Amount = ro.BillingAmount,
            TaxClassId = tax10.TaxClassId, AccountId = item?.AccountId,
        });

        var invoiceId = _invoices.Create(invoice, userId);
        _db.Execute("UPDATE dbo.t_repair_order SET InvoiceId = @inv WHERE RepairOrderId = @id",
                    ("@inv", invoiceId), ("@id", repairOrderId));
        return invoiceId;
    }
}
