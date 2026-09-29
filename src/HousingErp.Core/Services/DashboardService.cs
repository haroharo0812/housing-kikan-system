using HousingErp.Core.Data;
using HousingErp.Core.Models;

namespace HousingErp.Core.Services;

/// <summary>
/// ダッシュボード。5 事業の状況を 1 画面で見るための集計。
/// 一覧画面を開かなくても「今日どこに手を打つべきか」が分かることを狙っている。
/// </summary>
public sealed class DashboardService
{
    private readonly Database _db;

    public DashboardService(Database db) => _db = db;

    /// <summary>セグメント別の損益 (請求ベースの売上と原価実績)。</summary>
    public List<SegmentPl> GetSegmentPl() => _db.Query(
        "SELECT * FROM dbo.v_segment_pl ORDER BY SegmentCode",
        r => new SegmentPl
        {
            SegmentCode = r.GetStr("SegmentCode"),
            SegmentName = r.GetStr("SegmentName"),
            SalesAmount = r.GetDec("SalesAmount"),
            CostAmount = r.GetDec("CostAmount"),
            GrossProfit = r.GetDec("GrossProfit"),
            InvoiceCount = r.GetInt("InvoiceCount"),
            UnpaidAmount = r.GetDec("UnpaidAmount"),
        });

    /// <summary>事業ごとの主要指標。</summary>
    public List<KpiItem> GetKpis()
    {
        var list = new List<KpiItem>();

        /*---- ① 戸建 ----*/
        var lot = _db.QueryFirst(
            """
            SELECT
                SUM(CASE WHEN Status = N'SELLING'    THEN 1 ELSE 0 END) AS Selling,
                SUM(CASE WHEN Status = N'CONTRACTED' THEN 1 ELSE 0 END) AS Contracted,
                SUM(CASE WHEN Status = N'BUILDING'   THEN 1 ELSE 0 END) AS Building,
                SUM(CASE WHEN Status = N'DELIVERED'  THEN 1 ELSE 0 END) AS Delivered,
                SUM(CASE WHEN Status = N'SELLING'    THEN ListPrice ELSE 0 END) AS SellingPrice
            FROM dbo.t_house_lot
            """,
            r => (Selling: r.GetInt("Selling"), Contracted: r.GetInt("Contracted"),
                  Building: r.GetInt("Building"), Delivered: r.GetInt("Delivered"),
                  SellingPrice: r.GetDec("SellingPrice")));

        if (lot != default)
        {
            list.Add(new KpiItem("① 戸建", "販売中の区画", $"{lot.Selling} 区画",
                                 $"販売価格合計 {lot.SellingPrice:N0} 円"));
            list.Add(new KpiItem("① 戸建", "契約済 / 建築中", $"{lot.Contracted} / {lot.Building} 区画",
                                 $"引渡し済 {lot.Delivered} 区画"));
        }

        var lead = _db.QueryFirst(
            """
            SELECT COUNT(*) AS Total,
                   SUM(CASE WHEN Status IN (N'OPEN', N'NEGOTIATE') THEN 1 ELSE 0 END) AS Active,
                   SUM(CASE WHEN Status = N'CONTRACTED' THEN 1 ELSE 0 END) AS Contracted
            FROM dbo.t_lead
            """,
            r => (Total: r.GetInt("Total"), Active: r.GetInt("Active"), Contracted: r.GetInt("Contracted")));

        if (lead != default && lead.Total > 0)
        {
            var rate = Math.Round(100m * lead.Contracted / lead.Total, 1);
            list.Add(new KpiItem("① 戸建", "追客中の見込客", $"{lead.Active} 件", $"通算成約率 {rate:0.0}%"));
        }

        var delayed = _db.Scalar(
            """
            SELECT COUNT(*) FROM dbo.t_construction_progress p
            INNER JOIN dbo.t_construction c ON c.ConstructionId = p.ConstructionId
            WHERE p.ActualDate IS NULL AND p.PlannedDate < CAST(SYSDATETIME() AS DATE)
              AND c.Status IN (N'PLAN', N'STARTED')
            """);
        var delayedCount = delayed is null ? 0 : Convert.ToInt32(delayed);
        list.Add(new KpiItem("① 戸建", "遅延している工程", $"{delayedCount} 件",
                             delayedCount > 0 ? "工事進捗の画面で確認してください" : "予定どおり", delayedCount > 0));

        /*---- ② モール開発 ----*/
        var dev = _db.QueryFirst(
            """
            SELECT COUNT(*) AS Total,
                   SUM(CASE WHEN Status = N'OPENED' THEN 1 ELSE 0 END) AS Opened,
                   SUM(TotalInvestment) AS Investment,
                   SUM(ActualCost) AS Cost
            FROM dbo.t_dev_project
            """,
            r => (Total: r.GetInt("Total"), Opened: r.GetInt("Opened"),
                  Investment: r.GetDec("Investment"), Cost: r.GetDec("Cost")));

        if (dev != default)
        {
            list.Add(new KpiItem("② モール", "開発プロジェクト", $"{dev.Total} 件", $"うち開業済 {dev.Opened} 件"));
            var rate = dev.Investment == 0 ? 0 : Math.Round(100m * dev.Cost / dev.Investment, 1);
            list.Add(new KpiItem("② モール", "投資消化", $"{dev.Cost:N0} 円",
                                 $"計画 {dev.Investment:N0} 円 ({rate:0.0}%)"));
        }

        var unit = _db.QueryFirst(
            """
            SELECT COUNT(*) AS Total,
                   SUM(CASE WHEN Status = N'OCCUPIED' THEN 1 ELSE 0 END) AS Occupied
            FROM dbo.m_mall_unit
            """,
            r => (Total: r.GetInt("Total"), Occupied: r.GetInt("Occupied")));

        if (unit != default && unit.Total > 0)
        {
            var rate = Math.Round(100m * unit.Occupied / unit.Total, 1);
            list.Add(new KpiItem("② モール", "テナント区画の稼働", $"{rate:0.0}%",
                                 $"{unit.Occupied} / {unit.Total} 区画", rate < 80));
        }

        /*---- ③ 賃貸 ----*/
        var room = _db.QueryFirst(
            """
            SELECT COUNT(*) AS Total,
                   SUM(CASE WHEN Status = N'OCCUPIED' THEN 1 ELSE 0 END) AS Occupied,
                   SUM(CASE WHEN Status = N'OCCUPIED' THEN Rent + CommonFee ELSE 0 END) AS MonthlyRent,
                   SUM(Rent + CommonFee) AS Potential
            FROM dbo.m_rental_room
            """,
            r => (Total: r.GetInt("Total"), Occupied: r.GetInt("Occupied"),
                  MonthlyRent: r.GetDec("MonthlyRent"), Potential: r.GetDec("Potential")));

        if (room != default && room.Total > 0)
        {
            var rate = Math.Round(100m * room.Occupied / room.Total, 1);
            list.Add(new KpiItem("③ 賃貸", "入居率", $"{rate:0.0}%",
                                 $"{room.Occupied} / {room.Total} 室", rate < 90));
            list.Add(new KpiItem("③ 賃貸", "月額賃料収入", $"{room.MonthlyRent:N0} 円",
                                 $"満室想定 {room.Potential:N0} 円 (空室損 {room.Potential - room.MonthlyRent:N0} 円)"));
        }

        var renewal = _db.Scalar(
            """
            SELECT COUNT(*) FROM dbo.t_lease_contract
            WHERE Status = N'ACTIVE' AND EndDate BETWEEN CAST(SYSDATETIME() AS DATE)
                                                     AND DATEADD(DAY, 90, CAST(SYSDATETIME() AS DATE))
            """);
        var renewalCount = renewal is null ? 0 : Convert.ToInt32(renewal);
        list.Add(new KpiItem("③ 賃貸", "90日以内に更新期限", $"{renewalCount} 件",
                             renewalCount > 0 ? "更新案内の対象です" : "", renewalCount > 0));

        /*---- ④ 高齢者施設 ----*/
        var care = _db.QueryFirst(
            """
            SELECT COUNT(*) AS Total,
                   SUM(CASE WHEN Status = N'OCCUPIED' THEN 1 ELSE 0 END) AS Occupied
            FROM dbo.m_care_room
            """,
            r => (Total: r.GetInt("Total"), Occupied: r.GetInt("Occupied")));

        if (care != default && care.Total > 0)
        {
            var rate = Math.Round(100m * care.Occupied / care.Total, 1);
            list.Add(new KpiItem("④ 施設", "入居率", $"{rate:0.0}%",
                                 $"{care.Occupied} / {care.Total} 室", rate < 85));
        }

        var careLevel = _db.Scalar(
            """
            SELECT COUNT(*) FROM dbo.t_resident
            WHERE Status = N'ACTIVE' AND CareLevel IN (N'CARE3', N'CARE4', N'CARE5')
            """);
        list.Add(new KpiItem("④ 施設", "要介護3以上の入居者",
                             $"{(careLevel is null ? 0 : Convert.ToInt32(careLevel))} 名", "人員配置の目安に使います"));

        /*---- ⑤ アフター ----*/
        var inspection = _db.QueryFirst(
            """
            SELECT
                SUM(CASE WHEN Status IN (N'SCHEDULED', N'CONTACTED')
                          AND ScheduledDate BETWEEN CAST(SYSDATETIME() AS DATE)
                                                AND DATEADD(DAY, 30, CAST(SYSDATETIME() AS DATE))
                     THEN 1 ELSE 0 END) AS Upcoming,
                SUM(CASE WHEN Status IN (N'SCHEDULED', N'CONTACTED')
                          AND ScheduledDate < CAST(SYSDATETIME() AS DATE)
                     THEN 1 ELSE 0 END) AS Overdue
            FROM dbo.t_inspection
            """,
            r => (Upcoming: r.GetInt("Upcoming"), Overdue: r.GetInt("Overdue")));

        if (inspection != default)
        {
            list.Add(new KpiItem("⑤ アフター", "30日以内の点検予定", $"{inspection.Upcoming} 件"));
            list.Add(new KpiItem("⑤ アフター", "期日を過ぎた点検", $"{inspection.Overdue} 件",
                                 inspection.Overdue > 0 ? "日程調整が必要です" : "", inspection.Overdue > 0));
        }

        var defect = _db.QueryFirst(
            """
            SELECT COUNT(*) AS OpenCount,
                   SUM(CASE WHEN DueDate < CAST(SYSDATETIME() AS DATE) THEN 1 ELSE 0 END) AS Overdue
            FROM dbo.t_defect
            WHERE Status IN (N'RECEIVED', N'SURVEY', N'REPAIRING')
            """,
            r => (Open: r.GetInt("OpenCount"), Overdue: r.GetInt("Overdue")));

        if (defect != default)
        {
            list.Add(new KpiItem("⑤ アフター", "対応中の不具合", $"{defect.Open} 件",
                                 defect.Overdue > 0 ? $"うち期限超過 {defect.Overdue} 件" : "", defect.Overdue > 0));
        }

        /*---- 会計 ----*/
        var arrears = _db.QueryFirst(
            "SELECT COUNT(*) AS Cnt, ISNULL(SUM(UnpaidAmount), 0) AS Amount FROM dbo.v_arrears",
            r => (Cnt: r.GetInt("Cnt"), Amount: r.GetDec("Amount")));

        if (arrears != default)
        {
            list.Add(new KpiItem("会計", "滞納 (期日超過の未入金)", $"{arrears.Cnt} 件",
                                 $"{arrears.Amount:N0} 円", arrears.Cnt > 0));
        }

        var payable = _db.QueryFirst(
            """
            SELECT COUNT(*) AS Cnt, ISNULL(SUM(TotalAmount - PaidAmount), 0) AS Amount
            FROM dbo.t_payable
            WHERE Status IN (N'OPEN', N'PARTIAL')
              AND DueDate <= DATEADD(DAY, 30, CAST(SYSDATETIME() AS DATE))
            """,
            r => (Cnt: r.GetInt("Cnt"), Amount: r.GetDec("Amount")));

        if (payable != default)
        {
            list.Add(new KpiItem("会計", "30日以内の支払予定", $"{payable.Cnt} 件", $"{payable.Amount:N0} 円"));
        }

        return list;
    }

    /// <summary>
    /// 期日が迫っている・過ぎている仕事を、事業をまたいで 1 本のリストにする。
    /// 画面ではこの行をダブルクリックして該当機能へ飛ぶ。
    /// </summary>
    public List<TodoItem> GetTodos(int userId, string roleCode, int limit = 100)
    {
        var list = new List<TodoItem>();

        list.AddRange(_db.Query(
            """
            SELECT TOP (30) t.TaskId, t.TargetType, t.TargetId, t.TargetNo, t.Title, t.RequestedAt
            FROM dbo.t_approval_task t
            WHERE t.Status = N'PENDING'
              AND (t.ApproverUserId = @userId OR (t.ApproverUserId IS NULL AND t.ApproverRole = @role))
            ORDER BY t.RequestedAt
            """,
            r => new TodoItem
            {
                FeatureCode = "APPROVAL",
                Category = "承認",
                Title = $"{Codes.TargetTypeName(r.GetStr("TargetType"))} {r.GetStr("TargetNo")}",
                Detail = r.GetStr("Title"),
                DueDate = r.GetDate("RequestedAt"),
                IsOverdue = (DateTime.Today - r.GetDate("RequestedAt")).TotalDays > 3,
                TargetId = r.GetInt("TaskId"),
            },
            ("@userId", userId), ("@role", roleCode)));

        list.AddRange(_db.Query(
            """
            SELECT TOP (30) i.InspectionId, i.InspectionNo, d.PropertyName, pl.PlanName, i.ScheduledDate
            FROM dbo.t_inspection i
            INNER JOIN dbo.t_delivered_property d ON d.PropertyId = i.PropertyId
            INNER JOIN dbo.m_inspection_plan pl   ON pl.PlanId = i.PlanId
            WHERE i.Status IN (N'SCHEDULED', N'CONTACTED')
              AND i.ScheduledDate <= DATEADD(DAY, 30, CAST(SYSDATETIME() AS DATE))
            ORDER BY i.ScheduledDate
            """,
            r => new TodoItem
            {
                FeatureCode = "INSPECTION",
                Category = "⑤ 定期点検",
                Title = $"{r.GetStr("PropertyName")} {r.GetStr("PlanName")}",
                Detail = r.GetStr("InspectionNo"),
                DueDate = r.GetDate("ScheduledDate"),
                IsOverdue = r.GetDate("ScheduledDate") < DateTime.Today,
                TargetId = r.GetInt("InspectionId"),
            }));

        list.AddRange(_db.Query(
            """
            SELECT TOP (30) df.DefectId, df.DefectNo, d.PropertyName, df.Description, df.DueDate, df.Severity
            FROM dbo.t_defect df
            INNER JOIN dbo.t_delivered_property d ON d.PropertyId = df.PropertyId
            WHERE df.Status IN (N'RECEIVED', N'SURVEY', N'REPAIRING')
            ORDER BY df.DueDate
            """,
            r => new TodoItem
            {
                FeatureCode = "DEFECT",
                Category = "⑤ 不具合対応",
                Title = $"{r.GetStr("PropertyName")} [{Codes.SeverityName(r.GetStr("Severity"))}]",
                Detail = r.GetStr("Description"),
                DueDate = r.GetDateOrNull("DueDate"),
                IsOverdue = r.GetDateOrNull("DueDate") is DateTime d && d < DateTime.Today,
                TargetId = r.GetInt("DefectId"),
            }));

        list.AddRange(_db.Query(
            """
            SELECT TOP (20) InvoiceId, InvoiceNo, PartnerName, Subject, DueDate, UnpaidAmount, SegmentName
            FROM dbo.v_arrears
            ORDER BY OverdueDays DESC
            """,
            r => new TodoItem
            {
                FeatureCode = "RECEIPT",
                Category = "滞納督促",
                Title = $"{r.GetStr("PartnerName")} {r.GetDec("UnpaidAmount"):N0} 円",
                Detail = $"{r.GetStr("SegmentName")} {r.GetStr("Subject")}",
                DueDate = r.GetDateOrNull("DueDate"),
                IsOverdue = true,
                TargetId = r.GetInt("InvoiceId"),
            }));

        list.AddRange(_db.Query(
            """
            SELECT TOP (20) lc.LeaseId, lc.ContractNo, p.PartnerName, b.BuildingName, r.RoomNo, lc.EndDate
            FROM dbo.t_lease_contract lc
            INNER JOIN dbo.m_rental_room r     ON r.RoomId = lc.RoomId
            INNER JOIN dbo.m_rental_building b ON b.BuildingId = r.BuildingId
            INNER JOIN dbo.m_partner p         ON p.PartnerId = lc.PartnerId
            WHERE lc.Status = N'ACTIVE'
              AND lc.EndDate BETWEEN CAST(SYSDATETIME() AS DATE) AND DATEADD(DAY, 90, CAST(SYSDATETIME() AS DATE))
            ORDER BY lc.EndDate
            """,
            r => new TodoItem
            {
                FeatureCode = "LEASE",
                Category = "③ 更新案内",
                Title = $"{r.GetStr("BuildingName")} {r.GetStr("RoomNo")} {r.GetStr("PartnerName")}",
                Detail = $"契約満了 {r.GetDate("EndDate"):yyyy/MM/dd}",
                DueDate = r.GetDate("EndDate"),
                IsOverdue = false,
                TargetId = r.GetInt("LeaseId"),
            }));

        list.AddRange(_db.Query(
            """
            SELECT TOP (20) s.ScheduleId, c.ContractNo, p.PartnerName, s.PaymentType, s.PlannedDate, s.PlannedAmount
            FROM dbo.t_contract_schedule s
            INNER JOIN dbo.t_sales_contract c ON c.ContractId = s.ContractId
            INNER JOIN dbo.m_partner p        ON p.PartnerId = c.PartnerId
            WHERE s.Status = N'PLAN'
              AND s.PlannedDate <= DATEADD(DAY, 14, CAST(SYSDATETIME() AS DATE))
              AND c.Status IN (N'APPROVED', N'DELIVERED')
            ORDER BY s.PlannedDate
            """,
            r => new TodoItem
            {
                FeatureCode = "SALES_CONTRACT",
                Category = "① 入金予定",
                Title = $"{r.GetStr("PartnerName")} {Codes.ScheduleTypeName(r.GetStr("PaymentType"))} {r.GetDec("PlannedAmount"):N0} 円",
                Detail = r.GetStr("ContractNo"),
                DueDate = r.GetDate("PlannedDate"),
                IsOverdue = r.GetDate("PlannedDate") < DateTime.Today,
                TargetId = r.GetInt("ScheduleId"),
            }));

        return list
            .OrderByDescending(t => t.IsOverdue)
            .ThenBy(t => t.DueDate ?? DateTime.MaxValue)
            .Take(limit)
            .ToList();
    }

    /// <summary>直近 12 か月の、事業別の請求金額 (税抜)。グラフ代わりの推移表に使う。</summary>
    public List<(string BillingMonth, string SegmentName, decimal Amount)> MonthlySales(int months = 12)
        => _db.Query(
            """
            SELECT FORMAT(i.InvoiceDate, N'yyyy/MM') AS BillingMonth, g.SegmentName,
                   SUM(i.SubTotal) AS Amount
            FROM dbo.t_invoice i
            INNER JOIN dbo.m_segment g ON g.SegmentCode = i.SegmentCode
            WHERE i.Status <> N'CANCELED'
              AND i.InvoiceDate >= DATEADD(MONTH, -@months, CAST(SYSDATETIME() AS DATE))
            GROUP BY FORMAT(i.InvoiceDate, N'yyyy/MM'), g.SegmentName
            ORDER BY BillingMonth, g.SegmentName
            """,
            r => (r.GetStr("BillingMonth"), r.GetStr("SegmentName"), r.GetDec("Amount")),
            ("@months", months));
}
