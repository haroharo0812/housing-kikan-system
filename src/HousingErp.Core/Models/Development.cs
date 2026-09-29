namespace HousingErp.Core.Models;

/*====================================================================
 * ② 大型モール開発事業
 *==================================================================*/

public sealed class DevProject
{
    public int DevProjectId { get; set; }
    public string ProjectNo { get; set; } = "";
    public string ProjectName { get; set; } = "";
    public string? Prefecture { get; set; }
    public string? Address { get; set; }
    public decimal SiteArea { get; set; }
    public decimal TotalFloorArea { get; set; }
    public decimal LeasableArea { get; set; }
    public DateTime? PlannedOpenDate { get; set; }
    public DateTime? ActualOpenDate { get; set; }
    public decimal TotalInvestment { get; set; }
    public decimal ActualCost { get; set; }
    public decimal TargetNoi { get; set; }
    public string Status { get; set; } = "PLAN";
    public int? ManagerUserId { get; set; }
    public string ManagerUserName { get; set; } = "";
    public int? DepartmentId { get; set; }
    public string? Remarks { get; set; }
    public List<DevPhase> Phases { get; set; } = new();

    /// <summary>投資額に対する原価の消化率 (%)。</summary>
    public decimal CostRate =>
        TotalInvestment <= 0 ? 0 : Math.Round(ActualCost / TotalInvestment * 100, 1);

    /// <summary>目標 NOI に対する投資利回り (%)。開発段階の採算判断に使う。</summary>
    public decimal TargetYield =>
        TotalInvestment <= 0 ? 0 : Math.Round(TargetNoi / TotalInvestment * 100, 2);

    public string StatusName => Codes.DevStatusName(Status);
    public override string ToString() => $"{ProjectNo} {ProjectName}";
}

public sealed class DevPhase
{
    public int PhaseId { get; set; }
    public int DevProjectId { get; set; }
    public int StepNo { get; set; }
    public string PhaseName { get; set; } = "";
    public DateTime? PlannedStart { get; set; }
    public DateTime? PlannedEnd { get; set; }
    public DateTime? ActualStart { get; set; }
    public DateTime? ActualEnd { get; set; }
    public decimal BudgetAmount { get; set; }
    public decimal ActualAmount { get; set; }
    public decimal ProgressRate { get; set; }
    public string Status { get; set; } = "PLAN";
    public string? Note { get; set; }

    public bool IsDone => Status == "DONE";
    public decimal Variance => BudgetAmount - ActualAmount;
}

public sealed class DevFunding
{
    public int FundingId { get; set; }
    public int DevProjectId { get; set; }
    public string ProjectName { get; set; } = "";
    public string FundingType { get; set; } = "LOAN";
    public int? PartnerId { get; set; }
    public string PartnerName { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal InterestRate { get; set; }
    public DateTime? ExecuteDate { get; set; }
    public DateTime? RepayStartDate { get; set; }
    public int RepayMonths { get; set; }
    public string Status { get; set; } = "PLAN";
    public string? Note { get; set; }

    /// <summary>元利均等の概算月次返済額。金利 0 なら元金の均等割り。</summary>
    public decimal MonthlyRepayment
    {
        get
        {
            if (RepayMonths <= 0) return 0;
            if (InterestRate <= 0) return Math.Round(Amount / RepayMonths, 0);
            var r = (double)InterestRate / 12.0;
            var n = RepayMonths;
            var p = (double)Amount;
            var v = p * r * Math.Pow(1 + r, n) / (Math.Pow(1 + r, n) - 1);
            return Math.Round((decimal)v, 0);
        }
    }

    public string FundingTypeName => Codes.FundingTypeName(FundingType);
}

/// <summary>開発プロジェクト別の投資消化状況 (v_dev_project_cost)。</summary>
public sealed class DevProjectCost
{
    public int DevProjectId { get; set; }
    public string ProjectNo { get; set; } = "";
    public string ProjectName { get; set; } = "";
    public string Status { get; set; } = "";
    public decimal TotalInvestment { get; set; }
    public decimal ActualCost { get; set; }
    public decimal RemainingBudget { get; set; }
    public decimal CostRate { get; set; }
    public decimal FundingAmount { get; set; }
    public int TenantCount { get; set; }
    public decimal MonthlyRent { get; set; }
    public decimal TargetNoi { get; set; }

    /// <summary>現在のテナント賃料を年換算した額。</summary>
    public decimal AnnualRent => MonthlyRent * 12;
    public string StatusName => Codes.DevStatusName(Status);
}

public sealed class Mall
{
    public int MallId { get; set; }
    public string MallCode { get; set; } = "";
    public string MallName { get; set; } = "";
    public int? DevProjectId { get; set; }
    public string ProjectName { get; set; } = "";
    public string? Address { get; set; }
    public DateTime? OpenDate { get; set; }
    public int FloorCount { get; set; }
    public decimal LeasableArea { get; set; }
    public int ParkingCount { get; set; }
    public int? ManagerUserId { get; set; }
    public string ManagerUserName { get; set; } = "";
    public bool IsActive { get; set; } = true;

    /* 一覧用の集計 */
    public int UnitCount { get; set; }
    public int OccupiedCount { get; set; }
    public decimal MonthlyRent { get; set; }

    public decimal OccupancyRate =>
        UnitCount <= 0 ? 0 : Math.Round(100m * OccupiedCount / UnitCount, 1);
    public override string ToString() => MallName;
}

public sealed class MallUnit
{
    public int UnitId { get; set; }
    public int MallId { get; set; }
    public string MallName { get; set; } = "";
    public string UnitCode { get; set; } = "";
    public string UnitName { get; set; } = "";
    public string? FloorNo { get; set; }
    public decimal Area { get; set; }
    public string? CategoryName { get; set; }
    public decimal BaseRentPerSqm { get; set; }
    public string Status { get; set; } = "VACANT";

    public string ShopName { get; set; } = "";
    public decimal StandardRent => Math.Round(Area * BaseRentPerSqm, 0);
    public string StatusName => Codes.UnitStatusName(Status);
    public override string ToString() => $"{UnitCode} {UnitName}";
}

public sealed class TenantContract
{
    public int TenantContractId { get; set; }
    public string ContractNo { get; set; } = "";
    public int UnitId { get; set; }
    public string UnitCode { get; set; } = "";
    public string MallName { get; set; } = "";
    public decimal UnitArea { get; set; }
    public int PartnerId { get; set; }
    public string PartnerName { get; set; } = "";
    public string ShopName { get; set; } = "";
    public DateTime ContractDate { get; set; } = DateTime.Today;
    public DateTime StartDate { get; set; } = DateTime.Today;
    public DateTime? EndDate { get; set; }
    public DateTime? OpenDate { get; set; }
    public decimal BaseRent { get; set; }
    public decimal CommonFee { get; set; }
    public decimal SalesRatePct { get; set; }
    public decimal MinGuaranteeRent { get; set; }
    public decimal DepositAmount { get; set; }
    public decimal KeyMoney { get; set; }
    public string Status { get; set; } = "DRAFT";
    public DateTime? TerminateDate { get; set; }
    public string? Remarks { get; set; }

    public decimal MonthlyTotal => BaseRent + CommonFee;
    public bool IsPercentageRent => SalesRatePct > 0;
    public string StatusName => Codes.TenantStatusName(Status);

    /// <summary>
    /// 売上に応じた賃料を求める。歩合賃料が固定賃料を上回ればその額、
    /// 下回れば固定賃料 (最低保証)。歩合率 0 の契約は常に固定賃料。
    /// </summary>
    public decimal CalcRent(decimal monthlySales)
    {
        if (SalesRatePct <= 0) return BaseRent;
        var percentage = Math.Round(monthlySales * SalesRatePct / 100m, 0);
        var floor = MinGuaranteeRent > 0 ? MinGuaranteeRent : BaseRent;
        return Math.Max(percentage, floor);
    }

    public override string ToString() => $"{ContractNo} {ShopName}";
}

public sealed class TenantSales
{
    public int SalesId { get; set; }
    public int TenantContractId { get; set; }
    public string ShopName { get; set; } = "";
    public string UnitCode { get; set; } = "";
    public string SalesYm { get; set; } = "";
    public decimal SalesAmount { get; set; }
    public DateTime? ReportedDate { get; set; }
    public decimal RentAmount { get; set; }
    public int? InvoiceId { get; set; }
    public string? Note { get; set; }

    public string SalesYmDisplay =>
        SalesYm.Length == 6 ? $"{SalesYm[..4]}年{SalesYm[4..]}月" : SalesYm;
}
